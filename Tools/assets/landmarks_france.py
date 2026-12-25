#!/usr/bin/env python3
"""Generates the base game's landmarks of France.

    python3 Tools/assets/landmarks_france.py [--list]

core.landmarks-france: unique landmarks that stand for real structures in
France, each placeable once per map ([landmark] unique) and carrying its
real-world position ([location]), so a map made from that place puts it where
it stands. See docs/ASSETS.md, "Landmarks, real-world location and
broadcasting", and docs/LANDMARKS.md for the backlog (entries 27, 42, 43, 56,
57, 58, 77, 92 and 98). Built the way landmarks_spain.py builds the Spanish ones;
the models are original and stylised, true to the scale of the figures below,
never traced from drawings or photographs.

Figures and where they come from (Wikipedia's English and French articles, the
Friends of Notre-Dame site, the Cordouan lighthouse site and the OpenStreetMap
data, read on 6 December 2026; a figure marked "memory" is from memory and
approximate; "stylised" is mine):

- Eiffel Tower (Gustave Eiffel's company, 1889): 330 m
  with the antennas (the DAB antenna of March 2022 included), 300 m
  architectural height, floors at 57.63, 115.73 and 276.13 m (a "fourth" level
  at 279.11 m), sides of 70.69, 40.96 and 18.65 m and areas of 4,200, 1,650 and 350 m2, a base 124.90 m across
  outside and 74.24 m between the legs inside (so each leg's footprint is
  (124.9 - 74.24) / 2 = 25.33 m; the masonry bases are 25 m square and 4 m high), sixteen corner posts
  (four per leg) leaning 54 degrees from the ground, four decorative arches 39 m high and 74 m across, 72
  scientists' names on the first floor's girders, 1,665 steps (fr.wikipedia). The outer profile is a monotone
  cubic through the logarithm of the published half-widths (so it is smooth and close to the exponential of the
  real one), its foot leaning as the posts do: taking the 54 degrees along the diagonal, the half-width falls
  1 / (tan 54 x sqrt 2) = 0.514 m per metre at the ground. Above the third floor the shaft is 11 m across at
  276 m and 5 m at 300 m (stylised: the third floor's platform overhangs it). A leg's side is 25.33 / 62.45 of
  the half-width at the foot (published) and 0.43, 0.47 and 0.45 of it at the first, second and third floors
  (stylised, from photographs), so the legs stand apart up to the second floor and above it become the shaft's
  four corner columns. Every leg and column is a lattice of four posts with a rung and bracing on each face per
  panel, the panels about 0.6 of the leg's side high (2.4 to 3 above the second floor), so the bracing gets
  finer as the legs narrow: St Andrew's crosses on the outer faces of the legs, zigzags on the inner ones and
  on the columns; the shaft's faces carry a great cross every two panels. The arches are arcs of a 37 m radius
  with their crown at 39 m, a lattice band 3.2 m deep with braced spandrels up to the first floor's belt (7 m
  deep, stylised) with a gilded strip for the names; the floors' open wells come from their areas
  (sqrt(70.69^2 - 4200) = 28.2 m and sqrt(40.96^2 - 1650) = 5.3 m across). Stylised: the members' sizes,
  the balustrades, the glazed pavilions of the first floor and the kiosks of the second, the second floor's
  upper deck, the campanile, the lantern, the red and white antenna, and the lifts and stairs, which are hints
  only: a curved track and a cabin in every leg, a flight of stairs zigzagging up every leg to the first
  floor and two guides with cabins in the shaft (the real lifts run in the north, east and west legs, a
  private one in the south leg, the public stairs in the east leg). The OSM way 5013364 (the tower and its pavilions; fetched again 6 December
  2026) gives the square's orientation: its minimum bounding box is 123.4 by 123.6 m, turned 44.2 degrees,
  which is the heading: the sides of the model's square face 44.2, 134.2, 224.2 and 314.2 degrees, square to
  the Champ-de-Mars, and its legs point to the four compass points (the tower is four-fold symmetric, so any of
  them is the same model). Origin: the middle of that box. Rights (the dagger of docs/LANDMARKS.md): only the
  night lighting is protected; none is modelled (the [lights] carry only an aviation beacon at the mast, an
  estimate). Broadcast: paris.fr (via TDF) says the tower sends about 30 TV channels (about 6
  multiplexes: an estimate) and 32 radios over about 70 km; the antenna height
  (325 m) is the top less a few metres. Ticket EUR 37 (36.70 for the lift to the summit, third-party listings
  of the official price), hours 9:30 to 23:00 (listings differ with the season), capacity an
  estimate (7 million visitors a year, Wikipedia).
- Arc de Triomphe (1806 to 1836): 49.54 m high, 44.82 m wide, 22.21 m deep, the great
  arch 29.19 m high and 14.62 m wide through the depth, the small arches 18.68 m
  by 8.44 m through the width (Wikipedia); 30 shields on the attic; 284 steps
  to the terrace. The OSM way 226413508 (its outline with the plinth: 50.4 m by 28.1 m)
  has its long sides at 25.3 degrees; the great arch is along the other
  axis, 295.3 / 115.3 degrees (the Axe historique), and the heading is 115.3 degrees: the
  model's +Z faces the Champs-Elysees. The cornice level (38 m), the
  springing of the arches, the plinth and the sculptural groups' sizes are
  stylised (the groups and reliefs are plain blocks). Ticket (EUR 16) and hours
  (10:00 to 22:30) are from memory and estimates.
- Notre-Dame de Paris: 128 m long, 48 m across the transept (14 m wide), the west front 43.5 m
  wide and 45 m high without the towers, towers 69 m, nave 13 m wide with 5.9 m aisles (two
  each side), vault 33 m, roof ridge 43 m, choir 38 m, west rose 9.7 m (Friends of Notre-Dame:
  friendsofnotredamedeparis.org), the flèche rebuilt in 2023 to 96 m with its cross (the Ministry
  of Culture; one source says 93 m for the spire alone). OSM way 201611261 (133 by 114 m
  with the buttresses and chapels) has its long axis at 116.6 / 296.6 degrees; the front faces
  west-north-west, so the heading is 296.6 and the origin is the middle of the outline's minimum box. Stylised:
  the aisles' roof levels (22 and 14 m), the buttress arcs, the apse's shape (a half
  cylinder), the transept's roof, the front's gallery heights (28.5 and 43.4 m), the tower
  tops (flat), the flèche's stages. Judged symmetric (the two towers and the sides
  are alike at this level), so there is no mirror. Free to enter (it is a
  place of worship; the estimate of 40,000 visitors a day is from 12 to 14 million a year).
  Three stages (#1667; en.wikipedia.org/wiki/Notre-Dame_de_Paris and Notre-Dame_fire, fr.wikipedia.org/wiki/Fleche_de_Notre-Dame_de_Paris):
  `notre-dame-de-paris-1864`, as the restoration of Lassus and Viollet-le-Duc left it (1844 to 1864, the fleche of 1859);
  `notre-dame-de-paris-2019`, what the fire of 15 April 2019 left: no roof, no fleche, the hole of the crossing and one in the nave's
  vault, the gables standing alone; the melted scaffolding over the crossing, the timber under the flying buttresses and the crane of
  84 m are those of the months after it (drawn from the articles' text; their places, sizes and shapes are stylised); and today's,
  reopened on 7 December 2024. The first and the last are the same model but for the cock on the fleche: the old one was of beaten
  copper, green with age, the new one (16 December 2023) is gilded. The sixteen copper statues round the fleche's foot are drawn in
  neither. The visitors before the fire: about 12 million a year (en.wikipedia), 33,000 a day. The restoration cost about 700 million
  euros (Rebatir Notre-Dame de Paris, in the news of 2023 and 2024).
- Millau Viaduct (Michel Virlogeux and Norman Foster, 2004): 2,460 m, spans 204 + 6 x 342 + 204 m,
  seven piers of 94.50, 244.96, 221.05, 144.21, 136.42, 111.94 and 77.56 m to the deck (P1 to
  P7, Wikipedia), seven masts of 87 m with eleven pairs of stays each (154 in all), a steel
  deck 32.05 m wide and 4.2 m deep, 2 x 2 lanes, speed limit 110 km/h (OSM: maxspeed 110, lit=no), curve radius
  20 km in plan, gradient 3.025 percent rising from north to south, 270 m above the Tarn at the
  highest point, 343 m in all. The OSM ways 4296812 and 4296813 (the two carriageways) give the two ends and
  the heading: the chord from (44.0910205, 3.0211525) to (44.068972, 3.024602) bears 173.6 degrees and the model's
  +Z runs along it from the north end to the south end, with the deck bulging 37.8 m (= 2460^2 / (8 x 20 000))
  to its right. Heights are above the sea (datum = "sea"): the deck level at the north end (591 m above the
  sea) is an ESTIMATE from the EU-DEM ground read through opentopodata (the Tarn at 344 m under the bridge, 270 m below
  the deck, the gradient's 74 m rise), checked against the published pier heights (every pier's foot comes out within
  about 15 m of the ground there). Stylised: the pier sections (27 m to 10 m across, as Wikipedia says
  for P2, 15 m to 7 m along; the real piers are hollow and split in two on the upper 90 m, drawn as two columns), the single mast
  (the real masts are inverted Vs), the stays' anchors (every 12.5 m from 44 m out) and the wind screens, the
  abutments. One piece (2.5 km: under the 5 km limit; the earth's curve is 0.1 m over it).
  Not verified: the lanes' width (3.5 m) and the abutments' levels. Beacons (7, one on each mast, an estimate). No
  [attraction] (a viaduct; no visit figures found).
- Pont du Gard (Roman, about the 1st century AD): 48.77 m above the Gardon at low water, three tiers of
  21.87, 19.50 and 7.40 m, 6, 11 and 35 arches, 142.35, 242.55 and 275 m long and 6.36, 4.56
  and 3.06 m thick, the upper arches 16 Roman feet (4.75 m) wide on piers of 3 m, the channel 1.8 by
  1.2 m (Wikipedia, French). The individual spans of the lower tier are NOT in the sources: they are
  stylised to add up (7 piers of 5 m + 100.35 m of arches = 142.35 m; the 24.5 m for the largest is memory),
  the middle tier repeats them then adds five of 15.0 m (12 piers of 5 m + 182.55 m = 242.55 m), the
  upper arcade is regular (pitch 7.77 m). Which end the tiers stop at, and the banks' blocks, are stylised.
  The OSM way 143771287 gives the axis (264 m long, bearing 131.9 / 311.9 degrees), the heading,
  and the origin (the middle of its box). Heights are above the ground at the origin (the river), not the sea.
  Open to visitors on foot (800,000 a year, Wikipedia: 3,000 a day and the hours are estimates; no ticket on foot).
- Strasbourg Cathedral: 142.11 m (the OSM tag; Wikipedia: 142 m) to the tip of the spire on the north tower,
  112 m long, a nave 61.5 m long, 16 m wide with aisles of 10.41 m, 32.6 m under the vaults, a west
  front 51.5 m wide with a rose of 14 m, the crossing tower 58 m (Wikipedia, English and French). The platform
  of the west front at 66 m is from memory. The south tower was never built. The OSM relation 3541088 (outline: a
  minimum box of 111.3 by 79.5 m with its long axis at 60.4 / 240.4 degrees; opening hours Mo-Sa
  8:30-11:15 and 12:45-17:45, Su 13:30-17:30; fee = no) fixes the heading (240.4, the west front) and the origin. Stylised: the aisles'
  heights, the transept (55 m long is the Romanesque one), the choir, the openwork spire's stages (the real one is a
  pierced pyramid with four stair turrets, drawn as eight ribs and rings). Drawn in real axes (the north tower is
  at +X) and mirrored, like the Sagrada Familia.
- Cordouan lighthouse: 67.5 m (OSM tag; the lighthouse site says 68 m), a base 16 m across, the
  enceinte 41 m across, six storeys and a lantern, the focal plane 60 m up, 301 steps, 24,000 visitors a year
  (2020), at most 30 people at once above (French Wikipedia and the lighthouse's own site). The
  stages' diameters and heights are stylised. Round: no heading needed (0), no mirror. The OSM way 100219438
  is the 16 m tower; the rock is its own relation (12922164). A warm light at the lantern (60 m, the focal plane). The
  ticket (EUR 39) includes the boat from Royan and is an unconfirmed listing; the capacity (150 a day, from
  24,000 over about 160 days) and the hours are estimates (the visit follows the tide).
- Grande Arche de la Defense (Johan Otto von Spreckelsen, 1989): 112 m long, 106.9 m wide and 110.9 m high, four
  prestressed concrete frames clad in white stone, the two side walls ("piles") of 36 storeys of offices with
  largely glazed outer faces, a roof terrace of over a hectare with gardens and a belvedere, the central opening
  "as wide as the Champs-Elysees" with a steel lattice tower carrying four panoramic lifts from the socle to the
  roof (the Merimee notice of the Ministry of Culture, POP ACR0000683; Wikipedia: about 110 m each way, turned
  6.33 degrees from the Axe historique). The Champs-Elysees are 70 m wide (fr.wikipedia), so the opening is 70 m
  and each wall (106.9 - 70) / 2 = 18.4 m thick (one guide says 19 m). The opening's height (90 m, from a forum,
  unverified) sets its floor at 2.4 m and its top at 92.4 m, under a roof slab of 17 m. The OSM way 19441489
  (outline 106.8 by 112.1 m, sides at 32.1 and 122.1 degrees; fetched again 6 December 2026) gives the size,
  the heading (122.1: +Z toward Paris; the bearing to the Arc de Triomphe is 115.8, plus the 6.3 degree turn)
  and the origin. RIGHTS: it is a work of 1989 under its architect's copyright (docs/LANDMARKS.md, Rights,
  dagger). What keeps the model stylised: only the published overall dimensions and the documented parts are
  used (the frame, the walls, the opening, the roof terrace, the lift tower); the faces carry generic ribbons of
  windows, one per storey (the real ends and inner faces have a grid of square panels and windows, 2.80 m,
  which is not drawn), the outer faces a generic curtain wall (spandrels per storey, mullions every 7.8 m), a
  plain raised border round each end and round the opening; the roof's belvedere and garden beds, the steps
  of the socle and the lift tower's place (the middle of the opening), size and bracing are generic; the
  "Cloud" canopy, the forecourt and the monumental stairs are not drawn. Symmetric. The ticket (EUR 15) and the
  hours of the roof are estimates (its roof reopened in 2017).
- Mont-Saint-Michel: the island is 280.8 by 235.3 m (OSM way 211285890), about 960 m round, about 80 m high (the
  infobox; the text says 92 m: sources differ), the spire and its statue 155 or 156 m above the sea (a search, 156 m
  taken), the sands about 5 m above the sea, the commune 400 ha, 3 million visitors a year (Wikipedia). The model
  stacks the real outline (20 points from the way's convex hull) in five terraces up to the abbey's platform
  (73 m above the sands: stylised), with a rampart and its towers round the foot, about 80 houses, La Merveille (three storeys
  on the north side) and the abbey church (nave 36 by 13 m, transept 30 m, choir 26 m with an apse, a crossing tower
  and the spire): the church's size and layout are stylised, not read from a plan. Heading 176.5 degrees (a right
  angle to the island's long axis, bearing 86.5), +Z toward the mainland. Drawn in real axes and mirrored. The ticket (EUR
  14) and the hours (9:30 to 18:00) are from memory; the capacity an estimate. Two pieces (#1682): the abbey on its rock, which
  keeps the id, the ticket and the island's outline, and the village with its ramparts and the Porte du Roy (OSM way 41667871, the gate's
  building), open day and night and free; together they are the one model they were. The 12,000 visitors a day are shared 5,000 and
  7,000, the 250 jobs 80 and 170 (estimates). The footbridge of 2014 (en.wikipedia) and the car park are not drawn.

Heading: heading_deg is where the model's front (+Z) faces, clockwise from north. For the Eiffel Tower it is the
square's side (44.2); for the Arc, the Axe historique toward the Champs-Elysees (115.3); Notre-Dame and
Strasbourg their west fronts (296.6 and 240.4); the Millau Viaduct and the Pont du Gard run along +Z (173.6 and
131.9); the Grande Arche faces Paris along its axis (122.1); Mont-Saint-Michel faces the mainland (176.5);
Cordouan is round (0).

X mirror: the game negates glTF's X (docs/ASSETS.md). The Eiffel Tower, the Arc de Triomphe, Notre-Dame, the
Grande Arche and Cordouan are symmetric about their own centre lines (I judged the two towers of Notre-Dame alike) and need none. The
Millau Viaduct (its curve), the Pont du Gard (its lower tier), Strasbourg (its one spire) and Mont-Saint-Michel
(its island) are asymmetric: they are drawn in real axes about the OSM point (+Z the heading, +X a right angle clockwise from
it), mirrored by to_game_axes (also their beacons, [clearance] and deck points), then moved so that the middle of
their bounds is on their origin; their [location] is that point moved by the same offset (origin_at). Each model
was looked at from at least three sides in a WebGL view of the file itself.

Original work, MIT like the rest of the repository. Writes
Assets/StreamingAssets/Packages/core.landmarks-france/ the same way as
europe_city.py: true 1:1 metric scale, the same bytes on every run.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from landmark_kit import Kit, coord, game_origin, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
import release_hold  # noqa: E402
import generic_landmarks  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

# Colours of this pack (the base palette has no bronze-brown).
lowpoly.MATERIALS.update({
    "eiffel_dark": (0.36, 0.27, 0.20, 0.3, 0.6),     # "Eiffel Tower brown": darker at the foot,
    "eiffel_mid": (0.46, 0.36, 0.27, 0.3, 0.6),      # lighter towards the top (three shades on the real tower)
    "eiffel_light": (0.58, 0.47, 0.36, 0.3, 0.6),
    "stone_cream": (0.80, 0.75, 0.64, 0.0, 0.95),    # Paris limestone
    "stone_grey": (0.62, 0.60, 0.56, 0.0, 0.95),
    "stone_dark": (0.40, 0.38, 0.36, 0.0, 0.95),
    "slate_roof": (0.30, 0.33, 0.37, 0.1, 0.7),
    "lead_grey": (0.50, 0.53, 0.55, 0.4, 0.6),
    "gold": (0.82, 0.66, 0.22, 0.6, 0.4),
    "sandstone_pink": (0.78, 0.52, 0.42, 0.0, 0.95),  # the Vosges sandstone of Strasbourg
    "granite_grey": (0.52, 0.52, 0.50, 0.0, 0.95),
    "viaduct_white": (0.88, 0.89, 0.90, 0.1, 0.6),
    "char_black": (0.13, 0.12, 0.11, 0.0, 0.95),      # burnt vaults and beams
    "rust": (0.45, 0.27, 0.17, 0.2, 0.9),
})

# Where each landmark stands: latitude, longitude, heading (see the places section of the docstring).
PLACES = {
    "eiffel": (48.8582606, 2.2944985, 44.2),
    "arc": (48.8737788, 2.2950402, 115.3),
    "nd": (48.8528979, 2.3498345, 296.6, "way/201611261"),
}

PACK_ID = "core.landmarks-france"
PACK = dict(
    name="French landmarks",
    description="Unique landmarks of France at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of France, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

# Extra asset.toml tables per asset id (after [lights]) and the lights themselves.
LIGHTS = {}
EXTRA = {}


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


def attraction(kind, capacity, open_h, close_h, ticket, stay, outdoor, days="daily"):
    lines = ["[attraction]", f'kind = "{kind}"', 'points = "auto"', f"capacity = {capacity}"]
    if open_h is not None:
        lines += [f"open = {open_h}", f"close = {close_h}", f'days = "{days}"']
    if ticket:
        lines.append(f"ticket = {ticket}")
    lines += [f"stay = {stay}", f"outdoor = {'true' if outdoor else 'false'}", ""]
    return "\n".join(lines)


# ---- mirror and recentre, as landmarks_spain.py ----------------------------------

SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes


def prism_between(m, mat, a, b, w0, d0, w1=None, d1=None):
    """A box-section girder from point a to b (any direction in plan), w wide across the plan
    and d deep (vertical) at each end; the end faces are square to the plan, not to the axis."""
    w1 = w0 if w1 is None else w1
    d1 = d0 if d1 is None else d1
    dx, dz = b[0] - a[0], b[2] - a[2]
    ln = math.hypot(dx, dz)
    px, pz = -dz / ln, dx / ln          # across, in plan
    pts = []
    for p, w, d in ((a, w0, d0), (b, w1, d1)):
        for sx_, sy_ in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            pts.append((p[0] + sx_ * w / 2 * px, p[1] + sy_ * d / 2, p[2] + sx_ * w / 2 * pz))
    m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


# =============================================================================
# Eiffel Tower
# =============================================================================

EIFFEL_ID = "eiffel-tower"
EIFFEL_H = 330.0
F1, F2, F3, F4 = 57.63, 115.73, 276.13, 279.11     # the floors' levels (fr.wikipedia)
SIDE1, SIDE2, SIDE3 = 70.69, 40.96, 18.65          # the floors' sides
AREA1, AREA2 = 4200.0, 1650.0                      # the floors' areas: the rest of each square is the open well
BASE_OUT, BASE_IN = 124.90, 74.24                  # across the legs outside, and between them inside
LEG0 = (BASE_OUT - BASE_IN) / 2                    # a leg's footprint: 25.33 m (the masonry bases are 25 m square)
FOOT_LEAN = 54.0                                   # the corner posts lean 54 degrees from the ground (towards the axis)
SHAFT3, SHAFT_TOP = 11.0, 5.0                      # the shaft's side under the third floor and at 300 m: stylised
ARCH_R, ARCH_TOP = 37.0, 39.0                      # the arches: 74 m across, their crown 39 m up
BELT = 7.0                                         # the first floor's belt girders: stylised depth


def _eif_spline():
    """The outer profile: a monotone cubic through the log of the published half-widths, its foot leaning as the
    posts do (54 degrees along the diagonal: d(half-width)/dy = -1 / (tan 54 x sqrt 2) = -0.514)."""
    ys = [0.0, F1, F2, F3, 300.0]
    ls = [math.log(v) for v in (BASE_OUT / 2, SIDE1 / 2, SIDE2 / 2, SHAFT3 / 2, SHAFT_TOP / 2)]
    h = [b - a for a, b in zip(ys, ys[1:])]
    d = [(l1 - l0) / hh for l0, l1, hh in zip(ls, ls[1:], h)]
    m = [-1.0 / (math.tan(math.radians(FOOT_LEAN)) * math.sqrt(2)) / (BASE_OUT / 2)]
    for i in range(1, len(ys) - 1):
        w1, w2 = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
        m.append((w1 + w2) / (w1 / d[i - 1] + w2 / d[i]))
    m.append(d[-1])
    return ys, ls, h, m


EIF_SPLINE = _eif_spline()


def eif_w(y):
    """Half the tower's outer width at height y (see _eif_spline)."""
    ys, ls, h, m = EIF_SPLINE
    y = min(max(y, 0.0), 300.0)
    i = 0
    while i < len(h) - 1 and y > ys[i + 1]:
        i += 1
    s = (y - ys[i]) / h[i]
    h00, h10, h01, h11 = 2 * s ** 3 - 3 * s ** 2 + 1, s ** 3 - 2 * s ** 2 + s, -2 * s ** 3 + 3 * s ** 2, s ** 3 - s ** 2
    return math.exp(h00 * ls[i] + h10 * h[i] * m[i] + h01 * ls[i + 1] + h11 * h[i] * m[i + 1])


# A leg's (and above the second floor a corner column's) side as a share of the half-width: 25.33 / 62.45 at the
# foot (published), then 0.43 at the first floor, 0.47 at the second and 0.45 above (stylised, from photographs).
EIF_SHARE = [(0.0, LEG0 / (BASE_OUT / 2)), (F1, 0.43), (F2, 0.47), (F3, 0.45), (300.0, 0.45)]


def eif_t(y):
    for (y0, r0), (y1, r1) in zip(EIF_SHARE, EIF_SHARE[1:]):
        if y <= y1:
            return eif_w(y) * (r0 + (r1 - r0) * (y - y0) / (y1 - y0))
    return eif_w(y) * EIF_SHARE[-1][1]


def eif_mat(y):
    return "eiffel_dark" if y < 100 else ("eiffel_mid" if y < 200 else "eiffel_light")


def eif_size(y):
    """Members get thinner with height."""
    return max(0.35, 1.0 - y / 330.0)


def eif_levels(y0, y1, k):
    """Panel levels from y0 to y1, each panel about k times the leg's side: the bracing gets finer as the legs narrow."""
    steps = 240
    acc = [0.0]
    for i in range(steps):
        y = y0 + (y1 - y0) * (i + 0.5) / steps
        acc.append(acc[-1] + (y1 - y0) / steps / (k * eif_t(y)))
    n = max(1, round(acc[-1]))
    out, j = [y0], 0
    for q in range(1, n):
        target = acc[-1] * q / n
        while acc[j + 1] < target:
            j += 1
        out.append(round(y0 + (y1 - y0) * (j + (target - acc[j]) / (acc[j + 1] - acc[j])) / steps, 3))
    return out + [y1]


def eif_corner(sx, sz, a, b, y):
    """A post of the leg (or corner column) at the (sx, sz) corner: a and b are 0 at the outer face, 1 at the inner."""
    w, t = eif_w(y), eif_t(y)
    return (sx * (w - a * t), y, sz * (w - b * t))


def eif_column(m, sx, sz, levels, post, brace, crossed=True):
    """One leg or corner column: four posts and a rung at the top of every panel on each face; the two outer faces
    carry a St Andrew's cross per panel (crossed) or a zigzag, the two inner faces a zigzag."""
    for i, (y0, y1) in enumerate(zip(levels, levels[1:])):
        mat, s = eif_mat(y0), eif_size((y0 + y1) / 2)
        for a, b in ((0, 0), (1, 0), (0, 1), (1, 1)):
            m.beam(mat, eif_corner(sx, sz, a, b, y0), eif_corner(sx, sz, a, b, y1), post * s)
        for f, ((a0, b0), (a1, b1)) in enumerate((((0, 0), (1, 0)), ((0, 0), (0, 1)), ((0, 1), (1, 1)), ((1, 0), (1, 1)))):
            p0, p1 = eif_corner(sx, sz, a0, b0, y0), eif_corner(sx, sz, a1, b1, y0)
            q0, q1 = eif_corner(sx, sz, a0, b0, y1), eif_corner(sx, sz, a1, b1, y1)
            if crossed and f < 2:
                m.beam(mat, p0, q1, brace * s)
                m.beam(mat, p1, q0, brace * s)
            elif i % 2:
                m.beam(mat, p0, q1, brace * s)
            else:
                m.beam(mat, p1, q0, brace * s)
            m.beam(mat, q0, q1, brace * s)


def eif_band(m, mat, y0, y1, depth, inset=0.0):
    """A plate band round the four outer faces from y0 to y1, following their lean, depth thick inwards."""
    w0, w1 = eif_w(y0) - inset, eif_w(y1) - inset
    for k in range(4):
        def turn(u, y, z, k=k):
            return [(u, y, z), (z, y, -u), (-u, y, -z), (-z, y, u)][k]
        pts = [turn(-w0, y0, w0), turn(w0, y0, w0), turn(w1, y1, w1), turn(-w1, y1, w1),
               turn(-w0 + depth, y0, w0 - depth), turn(w0 - depth, y0, w0 - depth),
               turn(w1 - depth, y1, w1 - depth), turn(-w1 + depth, y1, w1 - depth)]
        m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def eif_on_faces(m, mat, segs, t):
    """Beams given on the +z face as (u, y, inset-from-face) pairs, repeated on all four faces."""
    for (u0, y0, i0), (u1, y1, i1) in segs:
        a0, a1 = eif_w(y0) - i0, eif_w(y1) - i1
        for k in range(4):
            p = [(u0, y0, a0), (a0, y0, -u0), (-u0, y0, -a0), (-a0, y0, u0)][k]
            q = [(u1, y1, a1), (a1, y1, -u1), (-u1, y1, -a1), (-a1, y1, u1)][k]
            m.beam(mat, p, q, t)


def eif_balustrade(m, mat, half, y, spacing):
    """A railing round a square floor's edge: a top rail and posts."""
    for k in range(4):
        def turn(u, z, k=k):
            return [(u, z), (z, -u), (-u, -z), (-z, u)][k]
        a, b = turn(-half, half), turn(half, half)
        m.beam(mat, (a[0], y + 1.3, a[1]), (b[0], y + 1.3, b[1]), 0.25)
        n = max(2, round(2 * half / spacing))
        for i in range(n):
            u = -half + 2 * half * i / n
            c = turn(u, half)
            m.beam(mat, (c[0], y, c[1]), (c[0], y + 1.3, c[1]), 0.2)


def ring(m, mat, inner, outer, y0, y1):
    """A square ring (inner and outer half-sides) of four boxes."""
    m.box(mat, -outer, outer, y0, y1, -outer, -inner)
    m.box(mat, -outer, outer, y0, y1, inner, outer)
    m.box(mat, -outer, -inner, y0, y1, -inner, inner)
    m.box(mat, inner, outer, y0, y1, -inner, inner)


@landmark(
    EIFFEL_ID, "Eiffel Tower",
    "The wrought-iron lattice tower on the Champ-de-Mars in Paris, Gustave Eiffel's company, 1889: four curved lattice legs on a "
    "125 m square, joined by arches 39 m high and by the first floor's girders, rising into one shaft; three public floors at "
    "57.6, 115.7 and 276.1 m, and a summit at 300 m, 330 m with its antennas. It carries digital television and FM and DAB radio "
    "for the Paris region and is open to visitors. Drawn from its published dimensions; the night lighting is not modelled.",
    "Tour Eiffel",
    dict(latitude=PLACES["eiffel"][0], longitude=PLACES["eiffel"][1], heading_deg=PLACES["eiffel"][2], osm="way/5013364"),
    broadcast=dict(antenna_height_m=325.0, tv_range_km=70.0, tv_channels=6, radio_range_km=70.0, radio_stations=32),
    storeys=3, jobs=300, basement_levels=0, depth_m=10.0)
def eiffel(m):
    w1, w2 = eif_w(F1), eif_w(F2)
    corners = [(sx, sz) for sx in (-1, 1) for sz in (-1, 1)]
    # The masonry bases (25 m square, 4 m high) under each leg: a low plinth and a block under each of its four posts.
    for sx, sz in corners:
        cx, cz = sx * (BASE_OUT / 2 - LEG0 / 2), sz * (BASE_OUT / 2 - LEG0 / 2)
        m.cbox("stone_cream", cx, cz, LEG0, LEG0, 0.0, 0.8)
        for a in (0, 1):
            for b in (0, 1):
                px, pz = sx * (BASE_OUT / 2 - a * (LEG0 - 3.2) - 3.2), sz * (BASE_OUT / 2 - b * (LEG0 - 3.2) - 3.2)
                m.cbox("stone_grey", px, pz, 6.4, 6.4, 0.0, 4.0)
    # The four legs up to the second floor, and above it the shaft's corner columns: lattice columns whose panels
    # shrink with them.
    leg_levels = eif_levels(0.0, F1, 0.6)[:-1] + eif_levels(F1, F2, 0.7)
    shaft_levels = eif_levels(F2, F3, 2.4)
    top_levels = eif_levels(F3, 300.0, 3.0)
    for sx, sz in corners:
        eif_column(m, sx, sz, leg_levels, 2.2, 0.8)
        eif_column(m, sx, sz, shaft_levels, 1.6, 0.6, crossed=False)
        eif_column(m, sx, sz, top_levels, 1.0, 0.45, crossed=False)
    # The shaft's faces between the corner columns: a girder and a great St Andrew's cross every two panels.
    face_levels = shaft_levels[::2] if (len(shaft_levels) - 1) % 2 == 0 else shaft_levels[::2] + [F3]
    segs = []
    for y0, y1 in zip(face_levels, face_levels[1:]):
        u0, u1 = eif_w(y0) - eif_t(y0), eif_w(y1) - eif_t(y1)
        segs += [((-u0, y0, 0.0), (u1, y1, 0.0)), ((u0, y0, 0.0), (-u1, y1, 0.0)), ((-u1, y1, 0.0), (u1, y1, 0.0))]
    for seg in segs:
        eif_on_faces(m, eif_mat(seg[0][1]), [seg], 0.9 * eif_size(seg[0][1]))
    # The great arches under the first floor: an arc 74 m across with its crown 39 m up, on each face, a lattice band
    # (intrados, extrados and struts) with the spandrels braced up to the belt girders.
    n = 12
    a0 = math.radians(14.0)
    intra, extra = [], []
    for k in range(n + 1):
        a = a0 + (math.pi - 2 * a0) * k / n
        intra.append((ARCH_R * math.cos(a), ARCH_TOP - ARCH_R + ARCH_R * math.sin(a)))
        extra.append(((ARCH_R + 3.2) * math.cos(a), ARCH_TOP - ARCH_R + (ARCH_R + 3.2) * math.sin(a)))
    arch = []
    for (p, q), (r, s) in zip(zip(intra, intra[1:]), zip(extra, extra[1:])):
        arch += [((p[0], p[1], 0.6), (q[0], q[1], 0.6)), ((r[0], r[1], 0.6), (s[0], s[1], 0.6)),
                 ((p[0], p[1], 0.6), (s[0], s[1], 0.6))]
    for p, r in zip(intra, extra):
        arch.append(((p[0], p[1], 0.6), (r[0], r[1], 0.6)))
    eif_on_faces(m, "eiffel_dark", arch, 1.1)
    belt0 = F1 - BELT
    span = []
    for k in range(1, n):
        if k % 2:
            continue
        r, s = extra[k], extra[k - 2]
        span.append(((r[0], r[1], 0.6), (r[0], belt0, 0.6)))
        span.append(((r[0], r[1], 0.6), (s[0], belt0, 0.6)))
        span.append(((s[0], s[1], 0.6), (r[0], belt0, 0.6)))
    eif_on_faces(m, "eiffel_dark", span, 0.7)
    # The first floor's belt girders round the four faces: a lattice web between two chords, the plate carrying the
    # names of 72 scientists (a gilded strip), the floor's slab round its open well, a balustrade and glazed pavilions.
    web = []
    for i in range(16):
        u0, u1 = -w1 + 2 * w1 * i / 16, -w1 + 2 * w1 * (i + 1) / 16
        web += [((u0, belt0, 0.3), (u1, F1 - 3.0, 0.3)), ((u1, belt0, 0.3), (u0, F1 - 3.0, 0.3))]
    eif_on_faces(m, "eiffel_dark", web, 0.6)
    eif_band(m, "eiffel_dark", belt0 - 0.6, belt0, 1.2)
    eif_band(m, "eiffel_dark", F1 - 3.0, F1, 0.8)
    eif_band(m, "gold", F1 - 2.2, F1 - 1.4, 0.9, inset=-0.1)
    well1 = math.sqrt(SIDE1 ** 2 - AREA1) / 2
    ring(m, "eiffel_dark", well1, w1 - 0.3, F1 - 1.4, F1 - 0.2)
    eif_balustrade(m, "iron", SIDE1 / 2, F1, 7.0)
    pav = w1 - eif_t(F1) - 1.0
    for k in range(4):
        for (x0, x1, z0, z1) in ((-pav, pav, w1 - 8.5, w1 - 3.0),):
            box = [(x0, x1, z0, z1), (z0, z1, -x1, -x0), (-x1, -x0, -z1, -z0), (-z1, -z0, x0, x1)][k]
            m.box("glass", box[0], box[1], F1 - 0.2, F1 + 3.4, box[2], box[3])
            m.box("eiffel_dark", box[0] - 0.3, box[1] + 0.3, F1 + 3.4, F1 + 3.9, box[2] - 0.3, box[3] + 0.3)
    # The second floor: its belt, the slab round a small well, a balustrade and the glazed kiosks.
    eif_band(m, "eiffel_mid", F2 - 4.0, F2 - 3.4, 1.0)
    eif_band(m, "eiffel_mid", F2 - 1.4, F2, 0.8)
    web = []
    for i in range(10):
        u0, u1 = -w2 + 2 * w2 * i / 10, -w2 + 2 * w2 * (i + 1) / 10
        web += [((u0, F2 - 3.4, 0.3), (u1, F2 - 1.4, 0.3)), ((u1, F2 - 3.4, 0.3), (u0, F2 - 1.4, 0.3))]
    eif_on_faces(m, "eiffel_mid", web, 0.5)
    well2 = math.sqrt(SIDE2 ** 2 - AREA2) / 2
    ring(m, "eiffel_mid", well2, w2 - 0.3, F2 - 1.2, F2)
    eif_balustrade(m, "iron", SIDE2 / 2, F2, 6.8)
    ring(m, "glass", 9.0, 13.5, F2, F2 + 3.4)
    ring(m, "eiffel_mid", 8.7, 13.8, F2 + 3.4, F2 + 3.9)
    # The second floor's upper deck, smaller, over the kiosks.
    ring(m, "eiffel_mid", well2, 13.8, F2 + 6.5, F2 + 7.2)
    eif_balustrade(m, "iron", 13.8, F2 + 7.2, 6.9)
    # The lifts: in each leg a curved track along its middle from the foot to the second floor, with a cabin; in
    # the shaft two straight guides from the second floor to the third, with their cabins. A flight of stairs zigzags
    # up each leg to the first floor (lifts and stairs are hints, not the real layout).
    track = eif_levels(4.0, F2 - 1.5, 1.2)
    for sx, sz in corners:
        def mid(y, off, sx=sx, sz=sz):
            w, t = eif_w(y), eif_t(y)
            c = w - t / 2
            return (sx * c - sx * off, y, sz * c + sz * off)
        for off in (-1.6, 1.6):
            for y0, y1 in zip(track, track[1:]):
                m.beam("steel", mid(y0, off), mid(y1, off), 0.35)
        cy = 34.0
        c = mid(cy, 0.0)
        m.cbox("aluminium", c[0], c[2], 3.6, 3.6, cy, cy + 3.4)
        stairs = [y * 5.5 + 1.0 for y in range(int((F1 - 2.0) / 5.5))]
        for i, (y0, y1) in enumerate(zip(stairs, stairs[1:])):
            def side(y, s, sx=sx, sz=sz):
                w, t = eif_w(y), eif_t(y)
                c = w - 0.72 * t
                return (sx * (c + s * 2.4), y, sz * (c - s * 2.4))
            s = 1 if i % 2 else -1
            m.beam("iron", side(y0, s), side(y1, -s), 0.45)
    for gx in (-1.8, 1.8):
        for gz in (-1.4, 1.4):
            m.beam("steel", (gx, F2, gz), (gx, F3, gz), 0.4)
    for gx, cy in ((-1.8, 190.0), (1.8, 228.0)):
        m.cbox("aluminium", gx, 0.0, 2.8, 2.4, cy, cy + 3.2)
    # The third floor: the slab overhanging the shaft, the glazed room, the upper deck at 279.11 m behind its mesh.
    m.cbox("eiffel_light", 0, 0, SIDE3, SIDE3, F3 - 1.4, F3)
    m.cbox("glass", 0, 0, 14.0, 14.0, F3, F4 - 0.5)
    m.cbox("eiffel_light", 0, 0, SIDE3, SIDE3, F4 - 0.5, F4)
    for y in (F3, F4):
        eif_balustrade(m, "iron", SIDE3 / 2, y, 3.1)
    for k in range(4):
        def turn(u, z, k=k):
            return [(u, z), (z, -u), (-u, -z), (-z, u)][k]
        a, b = turn(-SIDE3 / 2, SIDE3 / 2), turn(SIDE3 / 2, SIDE3 / 2)
        m.beam("iron", (a[0], F4 + 3.0, a[1]), (b[0], F4 + 3.0, b[1]), 0.25)
        for i in range(7):
            c = turn(-SIDE3 / 2 + SIDE3 * i / 6, SIDE3 / 2)
            m.beam("iron", (c[0], F4 + 1.3, c[1]), (c[0], F4 + 3.0, c[1]), 0.18)
    # The campanile: Eiffel's rooms, the lantern of the old lighthouse, the summit platform and the antennas.
    m.cbox("eiffel_light", 0, 0, 7.6, 7.6, F4, F4 + 3.6)
    m.cbox("window", 0, 0, 7.8, 7.8, F4 + 1.2, F4 + 2.6)
    m.cbox("eiffel_light", 0, 0, 2 * eif_w(292.0) + 1.0, 2 * eif_w(292.0) + 1.0, 291.4, 292.0)
    m.frustum("glass", 0, 0, 2.0, 2.0, 292.0, 295.6, seg=8)
    m.frustum("eiffel_light", 0, 0, 2.3, 0.9, 295.6, 297.4, seg=8)
    m.cbox("eiffel_light", 0, 0, 2 * eif_w(300.0) + 1.2, 2 * eif_w(300.0) + 1.2, 299.4, 300.0)
    m.frustum("paint_white", 0, 0, 1.3, 1.1, 300.0, 306.0, seg=8)
    for i, y in enumerate(range(306, 324, 3)):
        m.frustum("red_paint" if i % 2 == 0 else "paint_white", 0, 0, 0.9 - 0.02 * i, 0.88 - 0.02 * (i + 1), y, y + 3.0, seg=8)
    m.frustum("steel", 0, 0, 0.3, 0.12, 324.0, EIFFEL_H, seg=6)
    beacon(EIFFEL_ID, m, 0.0, 322.0, 0.0)


EXTRA[EIFFEL_ID] = attraction("landmark", 20000, 9.5, 23, 37, 120, False)


# =============================================================================
# Arc de Triomphe
# =============================================================================

ARC_ID = "arc-de-triomphe"
ARC_H, ARC_W, ARC_D = 49.54, 44.82, 22.21       # Wikipedia: overall height, width (the long faces) and depth
MAIN_W, MAIN_H = 14.62, 29.19                    # the great arch, through the depth (z)
SIDE_W, SIDE_H = 8.44, 18.68                     # the small arch, through the width (x)
CORNICE_Y = 38.0                                 # the entablature's level: estimated
PLINTH = 1.6


def arch_curve(half_w, spring, top, x):
    """The soffit of a segmental arch at offset x from its axis: straight sides up to the springing, then an ellipse."""
    if abs(x) >= half_w:
        return spring
    return spring + (top - spring) * math.sqrt(1 - (x / half_w) ** 2)


@landmark(
    ARC_ID, "Arc de Triomphe",
    "Napoleon's triumphal arch at the centre of the Place Charles de Gaulle in Paris, begun in 1806 and finished in 1836: 49.5 m "
    "high, 44.8 m wide and 22.2 m deep, a great arch 29.2 m high and four sculptural groups on its piers, with a viewing terrace "
    "on the roof (284 steps). The tomb of the Unknown Soldier lies under it, on the axis from the Louvre to La Defense. Drawn "
    "stylised: the reliefs are blocks, not copies.",
    "Arc de Triomphe de l'Étoile",
    dict(latitude=PLACES["arc"][0], longitude=PLACES["arc"][1], heading_deg=PLACES["arc"][2], osm="way/226413508"),
    storeys=1, jobs=30, basement_levels=0, depth_m=6.0)
def arc(m):
    hw, hd = ARC_W / 2, ARC_D / 2
    mw, sw = MAIN_W / 2, SIDE_W / 2
    # The plinth, then the four corner piers (what is left outside both passages), up to the cornice.
    m.box("stone_grey", -hw - 0.6, hw + 0.6, 0.0, PLINTH, -hd - 0.6, hd + 0.6)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.box("stone_cream", min(sx * mw, sx * hw), max(sx * mw, sx * hw), PLINTH, ARC_H - 0.0, min(sz * sw, sz * hd), max(sz * sw, sz * hd))
    # Over the great arch (along z): strips following the soffit, the whole depth, from the springing to the top.
    n = 14
    for i in range(n):
        x0, x1 = -mw + MAIN_W * i / n, -mw + MAIN_W * (i + 1) / n
        y = arch_curve(mw, 21.9, MAIN_H, (x0 + x1) / 2)
        m.box("stone_cream", x0, x1, y, ARC_H, -hd, hd)
    # Over the small arches (along x), in the two side blocks between the great arch and the end faces.
    n = 8
    for sx in (-1, 1):
        for i in range(n):
            z0, z1 = -sw + SIDE_W * i / n, -sw + SIDE_W * (i + 1) / n
            y = arch_curve(sw, 14.0, SIDE_H, (z0 + z1) / 2)
            m.box("stone_cream", min(sx * mw, sx * hw), max(sx * mw, sx * hw), y, ARC_H, z0, z1)
    # The vault of the crossing, seen from below: the inner walls' shadow band.
    # The entablature: a cornice band projecting under the attic, and the cap.
    m.box("stone_grey", -hw - 0.9, hw + 0.9, CORNICE_Y - 1.0, CORNICE_Y + 0.6, -hd - 0.9, hd + 0.9)
    m.box("stone_grey", -hw - 1.0, hw + 1.0, ARC_H - 1.4, ARC_H, -hd - 1.0, hd + 1.0)
    # Pilaster-like jambs framing the great arch on both long faces, and the arch's impost band.
    for sz in (-1, 1):
        for sx in (-1, 1):
            m.box("stone_grey", sx * mw - 0.5 if sx > 0 else sx * mw - 0.0, sx * mw + 0.5 if sx > 0 else sx * mw + 0.5, 20.8, 22.0, sz * hd - 0.6 if sz < 0 else sz * hd - 0.2, sz * hd + 0.2 if sz > 0 else sz * hd + 0.6)
    # The four sculptural groups, one on each pier of the two long faces, standing out from the wall.
    for sz in (-1, 1):
        for sx in (-1, 1):
            xc = sx * (mw + 8.0)
            zf = sz * (hd + 0.9)
            m.box("stone_dark", xc - 5.0, xc + 5.0, 3.0, 19.5, min(zf, sz * hd), max(zf, sz * hd))
            m.box("stone_grey", xc - 6.0, xc + 6.0, 2.2, 3.0, min(sz * (hd + 1.2), sz * hd), max(sz * (hd + 1.2), sz * hd))
            m.box("stone_grey", xc - 3.8, xc + 3.8, 19.5, 24.0, min(zf, sz * hd), max(zf, sz * hd))
    # The relief panels of the short faces, and the shields round the attic (30 in all).
    for sx in (-1, 1):
        for k in (-1, 1):
            zc = k * 6.0
            m.box("stone_dark", sx * hw if sx > 0 else sx * hw - 0.5, sx * hw + 0.5 if sx > 0 else sx * hw, 6.0, 13.0, zc - 2.5, zc + 2.5)
    shields = [("z", 1, 9), ("z", -1, 9), ("x", 1, 6), ("x", -1, 6)]
    for axis, s, count in shields:
        length = ARC_W if axis == "z" else ARC_D
        for i in range(count):
            u = -length / 2 + length * (i + 0.5) / count
            y0, y1 = CORNICE_Y + 2.2, CORNICE_Y + 5.2
            if axis == "z":
                m.box("gold", u - 0.9, u + 0.9, y0, y1, s * hd if s > 0 else s * hd - 0.4, s * hd + 0.4 if s > 0 else s * hd)
            else:
                m.box("gold", s * hw if s > 0 else s * hw - 0.4, s * hw + 0.4 if s > 0 else s * hw, y0, y1, u - 0.9, u + 0.9)
    # The roof terrace's parapet.
    m.box("stone_grey", -hw - 1.0, hw + 1.0, ARC_H, ARC_H + 1.1, -hd - 1.0, -hd - 0.6)
    m.box("stone_grey", -hw - 1.0, hw + 1.0, ARC_H, ARC_H + 1.1, hd + 0.6, hd + 1.0)
    m.box("stone_grey", -hw - 1.0, -hw - 0.6, ARC_H, ARC_H + 1.1, -hd - 1.0, hd + 1.0)
    m.box("stone_grey", hw + 0.6, hw + 1.0, ARC_H, ARC_H + 1.1, -hd - 1.0, hd + 1.0)


EXTRA[ARC_ID] = attraction("landmark", 4000, 10, 22.5, 16, 45, True)

# =============================================================================
# Notre-Dame de Paris
# =============================================================================

ND_ID = "notre-dame-de-paris"
ND_1864_ID, ND_2019_ID = "notre-dame-de-paris-1864", "notre-dame-de-paris-2019"
ND_L = 128.0            # length (friends of Notre-Dame, Wikipedia)
ND_FRONT = ND_L / 2     # +z: the west front
SPIRE_H = 96.0          # the rebuilt flèche, to the cross: 96 m


@landmark(
    ND_ID, "Notre-Dame de Paris",
    "The Gothic cathedral on the Ile de la Cite in Paris, begun in 1163: 128 m long and 48 m across the transept, a west front "
    "43.5 m wide with two towers of 69 m, a nave 33 m under its vault and 43 m to the ridge, flying buttresses and, since the "
    "reconstruction reopened in December 2024, Viollet-le-Duc's flèche rebuilt, 96 m to its cross. Free to enter. The statues and "
    "the stained glass are not drawn.",
    "Cathédrale Notre-Dame de Paris",
    dict(latitude=PLACES["nd"][0], longitude=PLACES["nd"][1], heading_deg=PLACES["nd"][2], osm=PLACES["nd"][3]),
    storeys=1, jobs=100, basement_levels=0, depth_m=6.0)
def notre_dame(m):
    nd_cathedral(m)


@landmark(
    ND_1864_ID, "Notre-Dame de Paris (1864)",
    "The Gothic cathedral on the Ile de la Cite in Paris as Viollet-le-Duc's restoration left it in 1864, with his lead-covered flèche "
    "of 1859 over the crossing and its copper cock, green with age: 128 m long, two towers of 69 m, flying buttresses, a roof of oak "
    "from the 13th century. It stood so until the fire of April 2019. Free to enter.",
    "Cathédrale Notre-Dame de Paris",
    dict(latitude=PLACES["nd"][0], longitude=PLACES["nd"][1], heading_deg=PLACES["nd"][2], osm=PLACES["nd"][3]),
    storeys=1, jobs=100, basement_levels=0, depth_m=6.0)
def notre_dame_1864(m):
    nd_cathedral(m, cock="copper_green")


@landmark(
    ND_2019_ID, "Notre-Dame de Paris (after the fire)",
    "Notre-Dame as the fire of 15 April 2019 left it: the lead roof and the flèche gone, the vaults black and open over the crossing, "
    "the gables standing alone, melted scaffolding where the flèche stood, timber under the flying buttresses and a crane beside the "
    "choir. The towers and the west front were saved. Closed until it reopened in December 2024.",
    "Cathédrale Notre-Dame de Paris",
    dict(latitude=PLACES["nd"][0], longitude=PLACES["nd"][1], heading_deg=PLACES["nd"][2], osm=PLACES["nd"][3]),
    storeys=1, jobs=150, basement_levels=0, depth_m=6.0)
def notre_dame_2019(m):
    nd_cathedral(m, burnt=True)


def nd_burnt_vessels(m, nave_hw, z_apse, z_nave, tz0, tz1):
    """The high vessels after the fire: open to the sky over the crossing and one bay of the nave, the vaults' backs black
    between the tops of the walls, the four gables on their own."""
    hz0, hz1 = 15.0, 21.0                          # the nave's fallen vault, a bay
    for a, b in ((z_apse, tz0), (tz1, hz0), (hz1, z_nave)):
        m.box("stone_cream", -nave_hw, nave_hw, 0.0, 32.0, a, b)
        n = max(1, round((b - a) / 6.0))
        for k in range(n):                         # a vault's back a bay
            za, zb = a + (b - a) * k / n, a + (b - a) * (k + 1) / n
            m.pyramid_roof("char_black", -nave_hw + 1.0, nave_hw - 1.0, za + 0.15, zb - 0.15, 32.0, 2.0)
    for s in (-1, 1):                              # the walls' tops, bare since the roof is gone; they stand beside the hole too
        x0, x1 = sorted((s * (nave_hw - 1.0), s * nave_hw))
        for a, b in ((z_apse, tz0), (tz1, z_nave)):
            m.box("stone_grey", x0, x1, 32.0, 34.2, a, b)
        m.box("stone_cream", x0, x1, 0.0, 32.0, hz0, hz1)
        # The transept's arms, their gables and what is left of their vaults.
        x0, x1 = sorted((s * nave_hw, s * 24.0))
        m.box("stone_cream", x0, x1, 0.0, 29.0, tz0, tz1)
        for a, b in ((tz0, tz0 + 1.0), (tz1 - 1.0, tz1)):
            m.box("stone_grey", x0, x1, 29.0, 31.0, a, b)
        for k in range(2):
            xa, xb = x0 + (x1 - x0) * k / 2, x0 + (x1 - x0) * (k + 1) / 2
            m.pyramid_roof("char_black", xa + 0.2, xb - 0.2, tz0 + 1.0, tz1 - 1.0, 29.0, 1.8)
        x0, x1 = sorted((s * 22.8, s * 24.2))
        zc = (tz0 + tz1) / 2
        m.solid("stone_cream", [(x, y, z) for x in (x0, x1) for y, z in ((29.0, tz0 - 0.4), (29.0, tz1 + 0.4), (43.0, zc))],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
        m.tube("window", (s * 24.0, 34.5, zc), (s * 24.3, 34.5, zc), 2.4, 2.4, seg=12)
        for dz in (-3.6, 3.6):                     # the gable's props
            m.beam("timber", (s * 17.0, 30.0, zc + dz), (s * 22.9, 37.0, zc + dz * 0.6), 0.6)
    m.box("char_black", -nave_hw, nave_hw, 0.0, 0.6, tz0, tz1)         # the floor under the crossing, and the wreck on it
    m.box("char_black", -nave_hw + 1.0, nave_hw - 1.0, 0.0, 0.6, hz0, hz1)
    for k in range(6):
        a = 2 * math.pi * k / 6 + 0.3
        m.beam("char_black", (5.5 * math.cos(a), 0.8, -3.0 + 4.5 * math.sin(a)), (-3.0 * math.cos(a + 0.8), 4.0 + k % 3, -3.0 - 2.5 * math.sin(a + 0.8)), 0.7)
    # The choir's round end: the wall's top and the half vault.
    m.frustum("stone_cream", 0, z_apse, nave_hw, nave_hw, 0.0, 32.0, seg=12)
    m.frustum("char_black", 0, z_apse, nave_hw - 0.9, 1.0, 32.0, 34.0, seg=12)
    ring = [(nave_hw * math.cos(math.pi * (1 + k / 6)), z_apse + nave_hw * math.sin(math.pi * (1 + k / 6))) for k in range(7)]
    for a, b in zip(ring, ring[1:]):
        prism_between(m, "stone_grey", (a[0] * 0.95, 33.1, z_apse + (a[1] - z_apse) * 0.95), (b[0] * 0.95, 33.1, z_apse + (b[1] - z_apse) * 0.95), 0.9, 2.2)
    # The scaffolding that stood round the flèche, melted together over the crossing.
    legs = [(-10.6, tz0 - 1.8), (0.0, tz0 - 2.4), (10.6, tz0 - 1.8), (11.0, -3.0), (10.6, tz1 + 1.8), (0.0, tz1 + 2.4), (-10.6, tz1 + 1.8), (-11.0, -3.0)]
    tops = [52.0, 47.0, 56.0, 50.0, 53.0, 45.0, 49.0, 55.0]
    foot = [21.0, 32.5, 21.0, 30.0, 21.0, 32.5, 21.0, 30.0]
    n = len(legs)
    for i, (x, z) in enumerate(legs):
        x1, z1 = legs[(i + 1) % n]
        for j in range(3):                         # each corner is a tower of poles
            dx, dz = ((0.0, 0.0), (0.9, 0.0), (0.0, 0.9))[j]
            m.beam("steel", (x + dx, foot[i], z + dz), (x * 0.96 + dx, tops[i] - 2.2 * j, z * 0.96 + dz), 0.22)
        for k, y in enumerate((36.0, 39.5, 43.0, 46.5, 50.0)):
            if y < min(tops[i], tops[(i + 1) % n]):
                m.beam("steel", (x, y, z), (x1, y - 0.8 * (i % 3), z1), 0.24)
                if (i + k) % 2:
                    m.beam("rust", (x, y - 3.5, z), (x1, y, z1), 0.2)
        if i < 4:                                  # the bent tubes across the hole
            xo, zo = legs[i + 4]
            m.beam("rust", (x, 40.0 + i, z), (xo, 37.0 + 1.5 * i, zo), 0.3)
    # The crane of 84 m, beside the choir on the south side.
    cx, cz = 22.4, -17.5
    h = 78.0
    for dx in (-0.9, 0.9):
        for dz in (-0.9, 0.9):
            m.beam("trim_white", (cx + dx, 0.0, cz + dz), (cx + dx, h, cz + dz), 0.28)
    for k in range(19):
        y0, y1 = h * k / 19, h * (k + 1) / 19
        e = 0.9 if k % 2 else -0.9
        for a, b in (((-e, -0.9), (e, -0.9)), ((e, 0.9), (-e, 0.9)), ((-0.9, e), (-0.9, -e)), ((0.9, -e), (0.9, e))):
            m.beam("trim_white", (cx + a[0], y0, cz + a[1]), (cx + b[0], y1, cz + b[1]), 0.18)
    m.cbox("trim_white", cx, cz, 2.2, 2.2, h, h + 2.0)
    m.beam("trim_white", (cx, h + 2.0, cz), (cx, 84.0, cz), 0.8)
    m.beam("trim_white", (cx, h + 1.2, cz + 12.0), (cx, h + 1.2, cz - 38.0), 1.1)
    m.box("concrete", cx - 1.1, cx + 1.1, h - 1.0, h + 1.4, cz + 9.0, cz + 12.2)
    m.beam("iron", (cx, 84.0, cz), (cx, h + 1.6, cz - 26.0), 0.2)
    m.beam("iron", (cx, 84.0, cz), (cx, h + 1.6, cz + 10.0), 0.2)
    m.beam("iron", (cx, h + 1.0, cz - 22.0), (cx, 52.0, cz - 22.0), 0.14)


def nd_cathedral(m, burnt=False, cock="gold"):
    """The cathedral. burnt: as the fire of 2019 left it; cock: what the cock on the flèche is of."""
    z_front = ND_FRONT
    body_hw = 20.3                       # the double aisles on each side of the 13 m nave: 40.6 m across
    # The nave and choir body: the central vessel with its gable roof, and the apse.
    nave_hw = 8.5
    z_apse = -44.0
    tz0, tz1 = -10.0, 4.0
    if burnt:
        nd_burnt_vessels(m, nave_hw, z_apse, z_front - 12.0, tz0, tz1)
    else:
        m.box("stone_cream", -nave_hw, nave_hw, 0.0, 33.0, z_apse, z_front - 12.0)
        m.gable_roof("slate_roof", -nave_hw - 0.4, nave_hw + 0.4, z_apse, z_front - 12.0, 33.0, 10.0, along="z")
        m.frustum("stone_cream", 0, z_apse, nave_hw, nave_hw, 0.0, 33.0, seg=12)
        m.frustum("slate_roof", 0, z_apse, nave_hw + 0.4, 0.0, 33.0, 43.0, seg=12)
        # The transept: 48 m across, 14 m wide, its ridge at the nave's level, and its rose end walls.
        m.box("stone_cream", -24.0, 24.0, 0.0, 30.0, tz0, tz1)
        m.gable_roof("slate_roof", -24.2, 24.2, tz0 - 0.4, tz1 + 0.4, 30.0, 13.0, along="x")
    # The aisles: inner (22 m) and outer (14 m) bands each side, down the nave and round the choir.
    for s in (-1, 1):
        lo, hi = sorted((s * nave_hw, s * 14.4))
        m.box("stone_cream", lo, hi, 0.0, 22.0, z_apse + 6.0, z_front - 12.0)
        a, b = sorted((s * nave_hw, s * (nave_hw + 6.0)))
        m.taper("slate_roof", 6.0, 1.0, 22.0, 31.0, z_apse + 6.0, z_front - 12.0, z_apse + 6.0, z_front - 12.0, cx=s * (nave_hw + 3.0), cx1=s * (nave_hw + 0.5))
        lo, hi = sorted((s * 14.4, s * body_hw))
        m.box("stone_cream", lo, hi, 0.0, 14.0, z_apse + 6.0, z_front - 12.0)
        m.taper("slate_roof", 5.9, 1.2, 14.0, 20.0, z_apse + 6.0, z_front - 12.0, z_apse + 6.0, z_front - 12.0, cx=s * (14.4 + 2.95), cx1=s * (14.4 + 0.6))
    # The ambulatory round the apse, as a half ring of low walls.
    m.frustum("stone_cream", 0, z_apse, body_hw, body_hw, 0.0, 14.0, seg=14)
    m.frustum("slate_roof", 0, z_apse, body_hw + 0.4, 12.0, 14.0, 20.0, seg=14)
    # Flying buttresses: a pier at the outer wall and an arc up to the clerestory, bay after bay.
    bays = [z_front - 16.0 - 7.5 * k for k in range(7)] + [-14.0 - 7.5 * k for k in range(4)]
    for z in bays:
        for s in (-1, 1):
            m.box("stone_grey", s * (body_hw - 0.4) - 0.9, s * (body_hw - 0.4) + 0.9, 0.0, 26.0, z - 0.9, z + 0.9) if s > 0 else \
                m.box("stone_grey", s * (body_hw - 0.4) - 0.9, s * (body_hw - 0.4) + 0.9, 0.0, 26.0, z - 0.9, z + 0.9)
            for k in range(4):
                t0, t1 = k / 4, (k + 1) / 4
                xa = s * (body_hw - 0.4 - (body_hw - 0.4 - nave_hw) * t0)
                xb = s * (body_hw - 0.4 - (body_hw - 0.4 - nave_hw) * t1)
                ya = 26.0 + 5.0 * math.sin(t0 * math.pi * 0.5) - 3.0 * t0 * t0
                yb = 26.0 + 5.0 * math.sin(t1 * math.pi * 0.5) - 3.0 * t1 * t1
                m.beam("stone_grey", (xa, ya, z), (xb, yb, z), 1.2)
                if burnt:                          # the timber centring that kept the arches up
                    m.beam("timber", (xa, ya - 1.3, z), (xb, yb - 1.3, z), 0.9)
                    m.beam("timber", (xa, ya - 1.3, z), (s * 14.6, 23.0, z), 0.5)
            m.box("stone_grey", s * nave_hw - 0.7 if s > 0 else s * nave_hw - 0.7, s * nave_hw + 0.7, 22.0, 36.0, z - 0.9, z + 0.9)
    # The west front: the three portals' block, the gallery of kings, the great gallery, the rose, and the two towers.
    zb = z_front - 12.0
    tw = 13.8
    for s in (-1, 1):
        cx = s * (43.5 / 2 - tw / 2)
        m.box("stone_cream", cx - tw / 2, cx + tw / 2, 0.0, 69.0, zb, z_front)
        m.box("stone_grey", cx - tw / 2 - 0.3, cx + tw / 2 + 0.3, 66.8, 69.0, zb - 0.3, z_front + 0.3)
        # Belfry windows: tall dark slots on the two outer faces of each tower.
        for k in (-1, 1):
            m.box("window", cx + k * 2.6 - 0.9, cx + k * 2.6 + 0.9, 46.0, 62.0, z_front, z_front + 0.15)
            m.box("window", cx + k * 2.6 - 0.9, cx + k * 2.6 + 0.9, 46.0, 62.0, zb - 0.15, zb)
        m.box("window", cx + s * tw / 2, cx + s * tw / 2 + 0.15, 46.0, 62.0, zb + 3.0, zb + 9.0)
        # Buttress piers on the front and the corner turrets.
        m.box("stone_grey", cx + s * tw / 2 - 0.9 if s > 0 else cx + s * tw / 2 - 0.2, cx + s * tw / 2 + 0.2 if s > 0 else cx + s * tw / 2 + 0.9, 0.0, 45.0, z_front, z_front + 1.4)
    mid = 43.5 / 2 - tw
    m.box("stone_cream", -mid, mid, 0.0, 45.0, zb, z_front)
    m.box("stone_grey", -mid - 0.3, mid + 0.3, 28.5, 30.0, zb, z_front + 0.4)       # gallery of kings
    m.box("stone_grey", -mid - 0.3, mid + 0.3, 43.4, 45.0, zb, z_front + 0.4)       # the great gallery
    for k in (-1, 0, 1):                                                              # the three portals
        m.box("door", k * 5.0 - 1.9, k * 5.0 + 1.9, 0.0, 9.5, z_front, z_front + 0.2)
        m.box("stone_grey", k * 5.0 - 2.6, k * 5.0 + 2.6, 9.5, 12.0, z_front, z_front + 0.5)
    m.tube("window", (0.0, 36.3, z_front), (0.0, 36.3, z_front + 0.15), 4.85, 4.85, seg=16)
    for k in (-1, 1):
        m.box("window", k * 5.0 - 1.0, k * 5.0 + 1.0, 30.5, 42.0, z_front, z_front + 0.1)
    if burnt:
        return
    # The flèche: an octagonal spire on the crossing, two swellings with pinnacles, 96 m to the cross.
    zc = (tz0 + tz1) / 2 - 3.0
    m.frustum("slate_roof", 0, zc, 6.0, 6.0, 30.0, 43.0, seg=8)
    stages = [(43.0, 5.6, 4.8), (56.0, 4.6, 3.8), (72.0, 3.6, 2.4), (86.0, 2.0, 0.9)]
    for k, (y, r0, r1) in enumerate(stages):
        y1 = stages[k + 1][0] if k + 1 < len(stages) else 93.0
        m.frustum("lead_grey", 0, zc, r0, r1 if k + 1 < len(stages) else 0.6, y, y1 - 0.0, seg=8)
    for y in (49.0, 66.0):
        for i in range(8):
            a = 2 * math.pi * (i + 0.5) / 8
            r = 5.4 if y < 60 else 3.8
            m.frustum("lead_grey", r * math.cos(a), zc + r * math.sin(a), 0.5, 0.0, y, y + 4.0, seg=4)
    m.frustum(cock, 0, zc, 0.6, 0.0, 93.0, SPIRE_H, seg=4)
    m.beam(cock, (0.0, 93.0, zc), (0.0, 95.0, zc), 0.25)


EXTRA[ND_ID] = attraction("landmark", 40000, 8, 18.5, None, 60, False)
EXTRA[ND_1864_ID] = attraction("landmark", 33000, 8, 18.5, None, 60, False)
EXTRA[ND_2019_ID] = "\n".join(["[attraction]", "none = true", ""])      # closed until December 2024
PACK["stages"] = {ND_ID: {
    "upgrade": 710,                                  # the restoration: about 700 million euros, 2024
    "earlier": [
        {"id": ND_1864_ID, "pieces": [ND_1864_ID], "since": "1864", "price": 850,
         "description": "The cathedral as Viollet-le-Duc's restoration left it, with the flèche that fell in the fire of April 2019."},
        {"id": ND_2019_ID, "pieces": [ND_2019_ID], "since": "2019-04", "loss": True, "rebuild": 850,
         "description": "What the fire of 15 April 2019 left: the towers and the vaults, without the roof and the flèche."},
    ],
}}


# =============================================================================
# Millau Viaduct
# =============================================================================
#
# Drawn in real axes with +Z along the deck from the north abutment to the south one (the road rises that way) and
# +X a right angle clockwise from +Z (west-south-west), then mirrored for the game and recentred, as the Sagrada Familia.

MILLAU_ID = "millau-viaduct"
MIL_N = (44.0910205, 3.0211525)        # the north end of the A75's two carriageways (OSM ways 4296812 and 4296813)
MIL_S = (44.068972, 3.024602)          # their south end
MIL_PER_DEG = math.pi / 180 * 6371000.0


def chord_bearing(a, b):
    dy = (b[0] - a[0]) * MIL_PER_DEG
    dx = (b[1] - a[1]) * MIL_PER_DEG * math.cos(math.radians((a[0] + b[0]) / 2))
    return math.degrees(math.atan2(dx, dy)) % 360.0


MIL_HEADING = round(chord_bearing(MIL_N, MIL_S), 1)
MIL_MID = ((MIL_N[0] + MIL_S[0]) / 2, (MIL_N[1] + MIL_S[1]) / 2)
MIL_L = 2460.0
MIL_R = 20000.0                         # radius of the deck's curve in plan (Wikipedia)
MIL_SPANS = [204.0] + [342.0] * 6 + [204.0]
MIL_PIERS = [94.50, 244.96, 221.05, 144.21, 136.42, 111.94, 77.56]    # P1 to P7: to the road deck (Wikipedia)
DECK_N, GRADE = 591.0, 0.03025          # deck level at the north end above the sea: estimated (see docstring); the gradient is published
DECK_W, DECK_D = 32.05, 4.2
MAST_H = 87.0


def mil_x(z):
    """The deck's centre line east of the chord (real axes: toward +X), a circle of 20 km radius bulging to +X."""
    s = z + MIL_L / 2
    return s * (MIL_L - s) / (2 * MIL_R)


def mil_deck(z):
    """The running surface above the sea at distance z from the middle (rising to the south)."""
    return DECK_N + GRADE * (z + MIL_L / 2)


def mil_pier_z(i):
    return -MIL_L / 2 + sum(MIL_SPANS[:i + 1])


def millau_real(m):
    half = MIL_L / 2
    # The deck: a closed box girder, with its asphalt and the wind screens along both edges, in pieces of about 80 m.
    pieces = 30
    zs = [-half + MIL_L * k / pieces for k in range(pieces + 1)]
    for a, b in zip(zs, zs[1:]):
        pa = (mil_x(a), mil_deck(a) - 0.3, a)
        pb = (mil_x(b), mil_deck(b) - 0.3, b)
        prism_between(m, "viaduct_white", (pa[0], pa[1] - DECK_D / 2 + 0.15, pa[2]), (pb[0], pb[1] - DECK_D / 2 + 0.15, pb[2]), DECK_W - 4.4, DECK_D - 0.3)
        prism_between(m, "asphalt", (pa[0], pa[1] + 0.15, pa[2]), (pb[0], pb[1] + 0.15, pb[2]), 27.6, 0.3)
        # The streamlined sides: fairings 2.2 m wide each side at the level of the deck's edge.
        for s in (-1, 1):
            for w in ((s * 14.9),):
                oa = (pa[0] + w * math.cos(0.0), pa[1] - 0.9, pa[2])
                ob = (pb[0] + w * math.cos(0.0), pb[1] - 0.9, pb[2])
                prism_between(m, "viaduct_white", oa, ob, 2.2, 2.4)
                sa = (pa[0] + s * 15.0, pa[1] + 1.85, pa[2])
                sb = (pb[0] + s * 15.0, pb[1] + 1.85, pb[2])
                prism_between(m, "glass", sa, sb, 0.3, 3.0)
    # The abutments: hollow concrete blocks 13 m wide and 24 m long under the deck's ends.
    for z0, z1, ground in ((-half - 24.0, -half, 579.0), (half, half + 24.0, 661.0)):
        top = mil_deck(z0 if z0 < 0 else z1) - 0.3 - DECK_D + 0.3
        m.box("concrete_light", mil_x(z0) - 6.5, mil_x(z0) + 6.5, ground - 6.0, top, z0, z1)
        m.box("concrete_light", mil_x(z0) - 14.0, mil_x(z0) + 14.0, top - 2.5, top, z0, z1)
    # The piers and the masts.
    for i, hp in enumerate(MIL_PIERS):
        zp = mil_pier_z(i)
        x0 = mil_x(zp)
        deck_top = mil_deck(zp)
        under = deck_top - 0.3 - DECK_D + 0.3          # the girder's underside
        foot = deck_top - hp
        wb = 10.0 + 17.0 * math.sqrt(hp / 244.96)      # across the deck at the foot (27 m for P2, 10 m at the top: Wikipedia)
        db = 8.0 + 7.0 * math.sqrt(hp / 244.96)        # along the deck at the foot: stylised
        split = min(90.0, 0.8 * hp)
        y_split = under - split
        steps = max(4, int(hp / 30))
        # The monolithic part: a stack of tapering blocks.
        for k in range(steps):
            ya = (foot - 12.0) if k == 0 else foot + (y_split - foot) * k / steps
            yb = foot + (y_split - foot) * (k + 1) / steps
            ta, tb = (ya - foot) / max(1.0, under - foot), (yb - foot) / max(1.0, under - foot)
            wa, wb2 = wb + (10.0 - wb) * max(ta, 0.0), wb + (10.0 - wb) * tb
            da, db2 = db + (7.0 - db) * max(ta, 0.0), db + (7.0 - db) * tb
            m.taper("viaduct_white", wa, wb2, ya, yb, zp - da / 2, zp + da / 2, zp - db2 / 2, zp + db2 / 2, cx=x0)
        t_s = (y_split - foot) / max(1.0, under - foot)
        w_s, d_s = wb + (10.0 - wb) * t_s, db + (7.0 - db) * t_s
        w_t, d_t = 10.0, 7.0
        col = d_t * 0.42
        # The twin columns of the upper part, two boxes tapering with height.
        for sgn in (-1, 1):
            for k in range(4):
                u0, u1 = k / 4, (k + 1) / 4
                c0 = zp + sgn * ((d_s - col) / 2 + ((d_t - col) / 2 - (d_s - col) / 2) * u0)
                c1 = zp + sgn * ((d_s - col) / 2 + ((d_t - col) / 2 - (d_s - col) / 2) * u1)
                wa, wb3 = w_s + (w_t - w_s) * u0, w_s + (w_t - w_s) * u1
                m.taper("viaduct_white", wa, wb3, y_split + (under - y_split) * u0, y_split + (under - y_split) * u1,
                        c0 - col / 2, c0 + col / 2, c1 - col / 2, c1 + col / 2, cx=x0)
        # The mast: a steel column tapering from 5 by 3.4 m to 1.6 by 1.6 m, 87 m above the road, and its eleven pairs of stays.
        top_y = deck_top + MAST_H
        m.taper("paint_silver", 5.0, 3.0, deck_top - 0.3, deck_top + 40.0, zp - 1.7, zp + 1.7, zp - 1.2, zp + 1.2, cx=x0)
        m.taper("paint_silver", 3.0, 1.6, deck_top + 40.0, top_y, zp - 1.2, zp + 1.2, zp - 0.8, zp + 0.8, cx=x0)
        for k in range(11):
            ya = deck_top + 36.0 + 4.7 * k
            anchor = 44.0 + 12.5 * k
            for sgn in (-1, 1):
                za = zp + sgn * anchor
                m.beam("steel", (x0, ya, zp + sgn * 0.8), (mil_x(za), mil_deck(za) + 0.5, za), 0.4)
        beacon(MILLAU_ID, m, x0, top_y, zp)


def millau_chain():
    """The deck's centre line in real axes: 13 points about 205 m apart, heights above the sea."""
    n = 12
    pts = []
    for k in range(n + 1):
        z = -MIL_L / 2 + MIL_L * k / n
        pts.append((mil_x(z), mil_deck(z), z))
    return pts


def millau_game(m):
    millau_real(m)
    finish(m, MILLAU_ID)


MIL_LAT, MIL_LON = origin_at(lambda m: (millau_real(m), finish(m, MILLAU_ID)), MILLAU_ID, MIL_MID[0], MIL_MID[1], MIL_HEADING)


@landmark(
    MILLAU_ID, "Millau Viaduct",
    "The cable-stayed motorway viaduct of the A75 over the Tarn valley near Millau (2004, Michel Virlogeux and Norman Foster): "
    "2,460 m long on seven piers up to 245 m high, each carrying an 87 m mast, the road deck 32 m wide with two lanes each way "
    "and rising 3 percent to the south, 270 m above the river at its highest. The tallest bridge in the world, 343 m at the "
    "mast tops. Drawn in one piece with the deck's gentle curve; heights are above the sea.",
    "Viaduc de Millau",
    dict(latitude=MIL_LAT, longitude=MIL_LON, heading_deg=MIL_HEADING, osm="way/4296812"),
    structure=dict(road_speed_kmh=110, datum="sea"),
    storeys=1, jobs=0, basement_levels=0, depth_m=20.0)
def millau(m):
    millau_game(m)


def millau_tables():
    """[clearance] and [deck-road] in the finished model's axes (mirrored, then shifted)."""
    sx, sz = SHIFTS[MILLAU_ID]

    def at(x_real, z):
        return (round(-x_real - sx, 2) + 0.0, round(z - sz, 2) + 0.0)

    solids = []
    for i, hp in enumerate(MIL_PIERS):
        zp = mil_pier_z(i)
        x, z = at(mil_x(zp), zp)
        wb = 10.0 + 17.0 * math.sqrt(hp / 244.96)
        db = 8.0 + 7.0 * math.sqrt(hp / 244.96)
        solids.append((x, z, wb / 2, db / 2, round(mil_deck(zp) - DECK_D, 2)))
    for z0 in (-MIL_L / 2 - 24.0, MIL_L / 2):
        x, z = at(mil_x(z0), z0 + 12.0)
        solids.append((x, z, 14.0, 12.0, round(mil_deck(z0) - DECK_D, 2)))
    line = []
    under = []
    for xr, y, zr in millau_chain():
        x, z = at(xr, zr)
        line.append((x, round(y, 2), z))
        under.append((x, z, round(y - DECK_D, 2)))
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(under)}",
        f"deck_half_width_m = {num(DECK_W / 2)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(DECK_D + MAST_H)}",
        "",
        "[deck-road]",
        'network = "road"',
        'preset = "core.motorway"',
        "lanes = [2, 2]",
        "lane_width_m = 3.5",
        f"line = {rows(line)}",
        "",
    ])


EXTRA[MILLAU_ID] = lambda: millau_tables()


# =============================================================================
# Pont du Gard
# =============================================================================
#
# Drawn in real axes, +Z along the bridge, mirrored and recentred (the lower tier is not symmetric).

GARD_ID = "pont-du-gard"
GARD_H = 48.77
T_LOW, T_MID, T_UP = 21.87, 19.50, 7.40                   # heights of the three tiers (Wikipedia, 48.77 m in all)
TH_LOW, TH_MID, TH_UP = 6.36, 4.56, 3.06                  # their thickness across the bridge
GARD_Z0 = -137.5                                          # the upper tier's 275 m run from -137.5 to +137.5
PIER = 5.0                                                # pier thickness along the bridge (lower and middle tiers): stylised
LOW_SPANS = [14.0, 15.5, 17.3, 24.5, 16.0, 13.05]         # 6 arches: 142.35 m with 7 piers of 5 m: stylised, the largest 24.5 m
MID_SPANS = LOW_SPANS + [(242.55 - 12 * PIER - sum(LOW_SPANS)) / 5] * 5
UP_N, UP_ARCH, UP_PIER = 35, 4.75, 3.0


def arcade(m, mat, z0, spans, pier, th, y0, y1, crown_below, strips=6):
    """A tier: piers of thickness `pier` between the arches `spans` (z0 is the first pier's start), arches
    round-headed with their crown `crown_below` under the tier's top. Returns the z of every pier's middle."""
    z = z0
    centres = []
    for i in range(len(spans) + 1):
        m.box(mat, -th / 2, th / 2, y0, y1, z, z + pier)
        centres.append(z + pier / 2)
        z += pier
        if i == len(spans):
            break
        s = spans[i]
        r = s / 2
        crown = y1 - crown_below
        spring = max(y0, crown - r)
        if spring > y0:
            pass
        for k in range(strips):
            xa, xb = -r + s * k / strips, -r + s * (k + 1) / strips
            xm = (xa + xb) / 2
            top = spring + math.sqrt(max(0.0, r * r - xm * xm)) if crown - r >= y0 else y0 + (crown - y0) * math.sqrt(max(0.0, 1 - (xm / r) ** 2))
            m.box(mat, -th / 2, th / 2, top, y1, z + xa + r, z + xb + r)
        z += s
    return centres


def slope(m, mat, hw, za, ya, zb, yb):
    """A bank: a block hw each side of the axis whose top rises from ya at za to yb at zb."""
    p = [(-hw, -1.0, za), (hw, -1.0, za), (hw, -1.0, zb), (-hw, -1.0, zb), (-hw, ya, za), (hw, ya, za), (hw, yb, zb), (-hw, yb, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def gard_real(m):
    z0 = GARD_Z0
    arcade(m, "stone_cream", z0, LOW_SPANS, PIER, TH_LOW, 0.0, T_LOW, 3.2)
    arcade(m, "stone_cream", z0, MID_SPANS, PIER, TH_MID, T_LOW, T_LOW + T_MID, 2.6)
    pitch = (275.0 - UP_PIER) / UP_N
    spans = [pitch - UP_PIER] * UP_N
    arcade(m, "stone_cream", z0, spans, UP_PIER, TH_UP, T_LOW + T_MID, GARD_H, 2.2, strips=4)
    # The channel's cover and the string courses between the tiers.
    m.box("stone_grey", -TH_UP / 2 - 0.2, TH_UP / 2 + 0.2, GARD_H - 0.9, GARD_H, z0, z0 + 275.0)
    m.box("stone_grey", -TH_MID / 2 - 0.25, TH_MID / 2 + 0.25, T_LOW + T_MID - 0.6, T_LOW + T_MID, z0, z0 + 275.0)
    m.box("stone_grey", -TH_LOW / 2 - 0.25, TH_LOW / 2 + 0.25, T_LOW - 0.6, T_LOW, z0, z0 + 142.35)
    # The banks: rock under the piers at the water's edge, and the rising cliff the middle and upper tiers stand on
    # beyond the lowest tier (the map's own ground is flat there).
    m.box("gravel", -TH_LOW / 2 - 2.0, TH_LOW / 2 + 2.0, -1.0, 0.0, z0 - 3.0, z0 + 142.35 + 3.0)
    slope(m, "gravel", TH_MID / 2 + 14.0, z0 + 142.35, T_LOW - 6.0, z0 + 242.55, T_LOW - 0.1)
    slope(m, "gravel", TH_UP / 2 + 14.0, z0 + 242.55, T_LOW - 0.1, z0 + 275.0, T_LOW + T_MID - 0.1)


def gard_tables():
    sx, sz = SHIFTS[GARD_ID]

    def at(x_real, z):
        return (round(-x_real - sx, 2) + 0.0, round(z - sz, 2) + 0.0)

    solids = []
    z = GARD_Z0
    for i in range(len(LOW_SPANS) + 1):
        x, zz = at(0.0, z + PIER / 2)
        solids.append((x, zz, TH_LOW / 2, PIER / 2, T_LOW))
        z += PIER + (LOW_SPANS[i] if i < len(LOW_SPANS) else 0)
    z = GARD_Z0 + sum(LOW_SPANS) + 7 * PIER
    for i in range(6, 11):
        x, zz = at(0.0, z + PIER / 2)
        solids.append((x, zz, TH_MID / 2, PIER / 2, T_LOW + T_MID))
        z += PIER + MID_SPANS[i]
    x, zz = at(0.0, z + PIER / 2)
    solids.append((x, zz, TH_MID / 2, PIER / 2, T_LOW + T_MID))
    pitch = (275.0 - UP_PIER) / UP_N
    deck = []
    for k in range(0, UP_N + 1, 5):
        x, zz = at(0.0, GARD_Z0 + UP_PIER / 2 + k * pitch)
        deck.append((x, zz, round(T_LOW + T_MID, 2)))
    return "\n".join([
        attraction("landmark", 3000, 9, 19, None, 60, True),
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(TH_UP / 2 + 0.1)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(GARD_H - T_LOW - T_MID)}",
        "",
    ])


GARD_OSM = (43.9472570, 4.5353087)
GARD_HEADING = 131.9
GARD_LAT, GARD_LON = origin_at(lambda m: (gard_real(m), finish(m, GARD_ID)), GARD_ID, GARD_OSM[0], GARD_OSM[1], GARD_HEADING)


@landmark(
    GARD_ID, "Pont du Gard",
    "The Roman aqueduct bridge over the Gardon near Vers-Pont-du-Gard, about the 1st century AD, carrying the aqueduct of Nimes: "
    "three tiers of limestone arches without mortar, 48.77 m high, the lowest 142 m long with 6 arches, the middle 243 m with 11 and "
    "the top 275 m with 35 smaller ones that carry the water channel. The highest ancient aqueduct bridge, a World Heritage Site.",
    "Pont du Gard",
    dict(latitude=GARD_LAT, longitude=GARD_LON, heading_deg=GARD_HEADING, osm="way/143771287"),
    storeys=1, jobs=0, basement_levels=0, depth_m=6.0)
def pont_du_gard(m):
    gard_real(m)
    finish(m, GARD_ID)


EXTRA[GARD_ID] = lambda: gard_tables()


# =============================================================================
# Strasbourg Cathedral
# =============================================================================

STRAS_ID = "strasbourg-cathedral"
STR_H = 142.11                    # the spire (OSM height tag; Wikipedia: 142 m)
STR_OSM = (48.5818478, 7.7509869)
STR_HEADING = 240.4               # the west front, from the long axis of the OSM outline (bearing 60.4 and 240.4)
STR_PLATFORM = 66.0


def strasbourg_real(m):
    stone, roof = "sandstone_pink", "slate_roof"
    zf = 56.0
    # The nave: a central vessel 16 m wide and 32.6 m high under a roof to 41 m, two aisles 10.4 m wide at 20 m.
    nave_z0, nave_z1 = -20.5, zf - 15.0
    m.box(stone, -8.0, 8.0, 0.0, 32.6, nave_z0, nave_z1)
    m.gable_roof(roof, -8.3, 8.3, nave_z0, nave_z1, 32.6, 9.0, along="z")
    for s in (-1, 1):
        lo, hi = sorted((s * 8.0, s * 18.4))
        m.box(stone, lo, hi, 0.0, 20.0, nave_z0, nave_z1)
        m.taper(roof, 10.4, 1.0, 20.0, 30.0, nave_z0, nave_z1, nave_z0, nave_z1, cx=s * 13.2, cx1=s * 8.6)
        # Flying buttresses and the aisles' buttress piers.
        for k in range(7):
            z = nave_z1 - 6.0 - k * 8.4
            m.box("stone_grey", s * 18.4 - 0.7, s * 18.4 + 0.7, 0.0, 24.0, z - 0.8, z + 0.8) if s > 0 else m.box("stone_grey", s * 18.4 - 0.7, s * 18.4 + 0.7, 0.0, 24.0, z - 0.8, z + 0.8)
            m.beam(stone, (s * 18.4, 24.0, z), (s * 8.4, 31.5, z), 1.0)
    # The transept (55 m long, 14 m wide) with its gables, and the crossing's lantern tower, 58 m outside.
    m.box(stone, -27.5, 27.5, 0.0, 26.0, nave_z0 - 14.0, nave_z0)
    m.gable_roof(roof, -27.8, 27.8, nave_z0 - 14.3, nave_z0 + 0.3, 26.0, 9.0, along="x")
    m.cbox(stone, 0, nave_z0 - 7.0, 17.0, 17.0, 26.0, 50.0)
    m.pyramid_roof(roof, -8.9, 8.9, nave_z0 - 15.9, nave_z0 + 1.9, 50.0, 8.0)
    # The choir and its apse (lower, Romanesque).
    m.box(stone, -8.0, 8.0, 0.0, 28.0, -zf + 4.0, nave_z0 - 14.0)
    m.gable_roof(roof, -8.3, 8.3, -zf + 4.0, nave_z0 - 14.0, 28.0, 8.0, along="z")
    m.frustum(stone, 0, -zf + 4.0, 8.0, 8.0, 0.0, 28.0, seg=10)
    m.frustum(roof, 0, -zf + 4.0, 8.3, 0.0, 28.0, 36.0, seg=10)
    for s in (-1, 1):
        lo, hi = sorted((s * 8.0, s * 15.0))
        m.box(stone, lo, hi, 0.0, 16.0, -zf + 6.0, nave_z0 - 14.0)
    # The west front: 51.5 m wide, 15 m deep, to the platform at 66 m; the great rose and the gable over the portals.
    zb = zf - 15.0
    m.box(stone, -25.75, 25.75, 0.0, STR_PLATFORM - 3.0, zb, zf)
    m.box("stone_grey", -26.1, 26.1, STR_PLATFORM - 3.0, STR_PLATFORM, zb - 0.3, zf + 0.3)
    for k, xc in enumerate((-17.0, 0.0, 17.0)):                       # the three portals under their gables
        m.box("door", xc - 2.6, xc + 2.6, 0.0, 9.0, zf, zf + 0.25)
        m.taper("stone_grey", 7.4, 0.6, 9.0, 21.0, zf, zf + 1.2, zf, zf + 0.7, cx=xc)
    m.tube("window", (0.0, 40.0, zf), (0.0, 40.0, zf + 0.2), 7.0, 7.0, seg=16)     # the rose window, 14 m
    for xc in (-17.0, 17.0):
        m.box("window", xc - 1.2, xc + 1.2, 24.0, 52.0, zf, zf + 0.15)
    # Buttress piers climbing the front, between and beside the portals.
    for xc in (-25.7, -8.5, 8.5, 25.7):
        m.box("stone_grey", xc - 0.8, xc + 0.8, 0.0, 60.0, zf, zf + 1.6)
    # The south platform at 66 m: low corner pinnacles only (the tower was never finished).
    xs = -17.0
    for dx in (-7.0, 7.0):
        for dz in (-6.5, 6.5):
            m.frustum("stone_grey", xs + dx, zf - 7.5 + dz, 1.0, 0.0, STR_PLATFORM, STR_PLATFORM + 6.0, seg=4)
    m.box("stone_grey", xs - 8.4, xs + 8.4, STR_PLATFORM, STR_PLATFORM + 1.0, zb, zf)
    # The north tower: a square stage to the platform, then an octagon, the lantern with four stair turrets, and the openwork spire.
    xn, zn = 17.0, zf - 7.5
    m.frustum(stone, xn, zn, 8.8, 7.6, STR_PLATFORM, 92.0, seg=8)
    for a in range(4):
        ang = math.pi / 4 + a * math.pi / 2
        m.frustum("stone_grey", xn + 8.4 * math.cos(ang), zn + 8.4 * math.sin(ang), 1.4, 1.0, STR_PLATFORM, 96.0, seg=6)
        m.frustum("stone_grey", xn + 8.4 * math.cos(ang), zn + 8.4 * math.sin(ang), 1.0, 0.0, 96.0, 106.0, seg=6)
    m.frustum("stone_grey", xn, zn, 8.4, 6.8, 92.0, 94.0, seg=8)
    m.frustum(stone, xn, zn, 6.8, 5.2, 94.0, 106.0, seg=8)
    # The spire: eight ribs with rings between them (the real one is open tracery), then the needle.
    rings = [(106.0, 5.4), (114.0, 4.4), (122.0, 3.2), (130.0, 2.0), (138.0, 0.8)]
    for (ya, ra), (yb, rb) in zip(rings, rings[1:]):
        for i in range(8):
            a0 = 2 * math.pi * i / 8
            m.beam(stone, (xn + ra * math.cos(a0), ya, zn + ra * math.sin(a0)), (xn + rb * math.cos(a0), yb, zn + rb * math.sin(a0)), 0.7)
        for i in range(8):
            a0, a1 = 2 * math.pi * i / 8, 2 * math.pi * (i + 1) / 8
            m.beam(stone, (xn + rb * math.cos(a0), yb, zn + rb * math.sin(a0)), (xn + rb * math.cos(a1), yb, zn + rb * math.sin(a1)), 0.5)
    m.frustum(stone, xn, zn, 0.8, 0.0, 138.0, STR_H, seg=6)
    beacon(STRAS_ID, m, xn, 136.0, zn)


STR_LAT, STR_LON = origin_at(lambda m: (strasbourg_real(m), finish(m, STRAS_ID)), STRAS_ID, STR_OSM[0], STR_OSM[1], STR_HEADING)


@landmark(
    STRAS_ID, "Strasbourg Cathedral",
    "The Gothic cathedral of Our Lady in Strasbourg, built from 1015 to 1439 in pink Vosges sandstone: 112 m long, a nave 32.6 m high, "
    "a west front 51.5 m wide with a rose window 14 m across, a single openwork spire 142 m high on the north tower (the south "
    "tower was never built) and the lantern over the crossing. The tallest building in the world from 1647 to 1874. Free to enter.",
    "Cathédrale Notre-Dame de Strasbourg",
    dict(latitude=STR_LAT, longitude=STR_LON, heading_deg=STR_HEADING, osm="relation/3541088"),
    storeys=1, jobs=60, basement_levels=0, depth_m=6.0)
def strasbourg(m):
    strasbourg_real(m)
    finish(m, STRAS_ID)


EXTRA[STRAS_ID] = attraction("landmark", 20000, 8.5, 17.75, None, 45, False, days="daily")


# =============================================================================
# Phare de Cordouan
# =============================================================================

CORD_ID = "phare-de-cordouan"
CORD_H = 67.5


@landmark(
    CORD_ID, "Cordouan Lighthouse",
    "The lighthouse of Cordouan on its rock in the mouth of the Gironde estuary, begun in 1584 and raised in 1789: 67.5 m high "
    "in a ring of stone walls 41 m across, with the King's apartment and a chapel in its lower stages and a lantern at 60 m. "
    "The oldest lighthouse in France still in use, reached only by boat at low tide.",
    "Phare de Cordouan",
    dict(latitude=45.5863198, longitude=-1.1733254, heading_deg=0.0, osm="way/100219438"),
    storeys=1, jobs=4, basement_levels=0, depth_m=4.0)
def cordouan(m):
    # The enceinte: a ring wall 41 m across with a parapet, round the lighthouse's rock, and the keepers' house.
    for k in range(20):
        a0, a1 = 2 * math.pi * k / 20, 2 * math.pi * (k + 1) / 20
        m.beam("stone_grey", (20.0 * math.cos(a0), 3.2, 20.0 * math.sin(a0)), (20.0 * math.cos(a1), 3.2, 20.0 * math.sin(a1)), 2.6)
        m.beam("stone_grey", (20.2 * math.cos(a0), 0.4, 20.2 * math.sin(a0)), (20.2 * math.cos(a1), 0.4, 20.2 * math.sin(a1)), 0.8)
    m.frustum("stone_grey", 0, 0, 19.0, 19.0, 0.0, 1.2, seg=20)
    m.frustum("granite_grey", 0, 0, 17.5, 17.5, 1.2, 2.0, seg=20)
    # The steps and landing to the doorway on the south side.
    m.box("stone_grey", -3.0, 3.0, 0.0, 3.0, 17.0, 21.5)
    # The tower: four stages. Pilastered lower stage, the chapel stage, the plain 18th-century shaft, the gallery and lantern.
    m.frustum("stone_cream", 0, 0, 8.0, 7.6, 2.0, 27.0, seg=16)
    m.frustum("stone_grey", 0, 0, 8.7, 8.7, 27.0, 28.2, seg=16)
    m.frustum("stone_cream", 0, 0, 6.2, 6.0, 28.2, 41.0, seg=16)
    m.frustum("stone_grey", 0, 0, 6.8, 6.8, 41.0, 42.0, seg=16)
    m.frustum("stone_cream", 0, 0, 4.9, 4.2, 42.0, 57.0, seg=16)
    m.frustum("stone_grey", 0, 0, 6.4, 6.4, 57.0, 58.2, seg=16)
    m.frustum("iron", 0, 0, 6.4, 6.4, 58.2, 59.2, seg=16)
    m.frustum("glass", 0, 0, 2.3, 2.3, 59.2, 63.2, seg=12)
    m.frustum("iron", 0, 0, 2.7, 0.3, 63.2, 66.2, seg=12)
    m.frustum("iron", 0, 0, 0.4, 0.4, 66.2, CORD_H, seg=6)
    LIGHTS.setdefault(CORD_ID, []).append(("warm", 0.0, 61.0, 0.0))


EXTRA[CORD_ID] = attraction("landmark", 150, 9, 17, 39, 120, True)


# =============================================================================
# Grande Arche de la Defense
# =============================================================================

GA_ID = "hollow-cube-arch"      # was grande-arche (generic since #917, see generic_landmarks.py)
GA_W, GA_D = 106.8, 112.1                      # width across the axis, depth along it: the OSM outline (106.9 by 112 m, Merimee)
GA_H = 110.9                                   # to the roof's parapet (Merimee notice; 110 m in most sources)
GA_VOID = 70.0                                 # the opening's width: as wide as the Champs-Elysees (Merimee), which are 70 m
GA_FLOOR, GA_VOID_TOP = 2.4, 92.4              # the opening's floor (the socle) and its top: 90 m high (unverified: one forum)
GA_STOREYS = 36                                # each side wall ("pile") has 36 storeys (Merimee)
GA_OSM = (48.8925645, 2.2358746)               # the middle of the OSM outline's minimum box (way 19441489)
GA_HEADING = 122.1                             # +Z along the arch's axis towards Paris: the outline's sides bear 32.1 and 122.1


def grande_arche(m):
    hw, hd, vw = GA_W / 2, GA_D / 2, GA_VOID / 2
    pitch = (GA_H - 1.4 - 1.5) / GA_STOREYS
    roof = GA_H - 1.4
    # The frame: two side walls of offices and the roof slab over the opening; the socle floor in the opening, with
    # steps down at both ends.
    for sx in (-1, 1):
        lo, hi = sorted((sx * vw, sx * hw))
        m.box("whitewash", lo, hi, 0.0, roof, -hd, hd)
    m.box("whitewash", -vw, vw, GA_VOID_TOP, roof, -hd, hd)
    for k in range(5):
        m.box("paving", -vw, vw, 0.0, GA_FLOOR * (k + 1) / 5, -hd + k * 0.9, hd - k * 0.9)
    # The two outer faces along the axis are glazed: a curtain wall with a white spandrel band at every storey and
    # mullions (their spacing generic).
    for sx in (-1, 1):
        x0, x1 = sorted((sx * hw, sx * (hw + 0.12)))
        m.box("glass", x0, x1, 1.0, roof - 0.6, -hd + 1.6, hd - 1.6)
        for k in range(GA_STOREYS + 1):
            y = 1.5 + k * pitch
            xa, xb = sorted((sx * hw, sx * (hw + 0.3)))
            m.box("trim_white", xa, xb, y - 0.35, y + 0.35, -hd + 1.6, hd - 1.6)
        for i in range(1, 14):
            z = -hd + 1.6 + (GA_D - 3.2) * i / 14
            xa, xb = sorted((sx * hw, sx * (hw + 0.35)))
            m.box("trim_white", xa, xb, 1.0, roof - 0.6, z - 0.25, z + 0.25)
    # The two ends (towards Paris and away from it) and the opening's faces: white, with a ribbon of windows at every
    # storey; a raised border frames each end round its outer edge and round the opening.
    for k in range(GA_STOREYS):
        y0 = 1.5 + k * pitch + 0.9
        y1 = y0 + pitch * 0.4
        for sz in (-1, 1):
            z0, z1 = sorted((sz * hd, sz * (hd + 0.15)))
            for sx in (-1, 1):
                xa, xb = sorted((sx * (vw + 2.4), sx * (hw - 2.4)))
                m.box("glass", xa, xb, y0, y1, z0, z1)
            if y0 > GA_VOID_TOP + 1.0:
                m.box("glass", -vw + 2.4, vw - 2.4, y0, y1, z0, z1)
        if GA_FLOOR + 1.0 < y0 and y1 < GA_VOID_TOP - 1.0:
            for sx in (-1, 1):
                xa, xb = sorted((sx * vw, sx * (vw - 0.15)))
                m.box("glass", xa, xb, y0, y1, -hd + 2.4, hd - 2.4)
    for sz in (-1, 1):
        z0, z1 = sorted((sz * hd, sz * (hd + 0.5)))
        m.box("trim_white", -hw, hw, roof - 1.6, roof, z0, z1)               # the outer edge: top,
        m.box("trim_white", -hw, hw, 0.0, 1.0, z0, z1)                      # foot
        for sx in (-1, 1):
            xa, xb = sorted((sx * hw, sx * (hw - 1.6)))
            m.box("trim_white", xa, xb, 0.0, roof, z0, z1)                  # and sides
            xa, xb = sorted((sx * vw, sx * (vw + 1.6)))
            m.box("trim_white", xa, xb, GA_FLOOR, GA_VOID_TOP, z0, z1)      # the opening's sides
        m.box("trim_white", -vw - 1.6, vw + 1.6, GA_VOID_TOP, GA_VOID_TOP + 1.6, z0, z1)  # and lintel
    # The roof: a parapet round the terrace, a low glazed belvedere in the middle and garden beds (layout generic).
    for sz in (-1, 1):
        z0, z1 = sorted((sz * hd, sz * (hd - 0.5)))
        m.box("trim_white", -hw, hw, roof, GA_H, z0, z1)
    for sx in (-1, 1):
        x0, x1 = sorted((sx * hw, sx * (hw - 0.5)))
        m.box("trim_white", x0, x1, roof, GA_H, -hd, hd)
    m.box("glass", -16.0, 16.0, roof, roof + 1.6, -9.0, 9.0)
    m.box("trim_white", -16.6, 16.6, roof + 1.6, roof + 2.0, -9.6, 9.6)
    for sx in (-1, 1):
        for sz in (-1, 1):
            x0, x1 = sorted((sx * 24.0, sx * 44.0))
            z0, z1 = sorted((sz * 18.0, sz * 44.0))
            m.box("grass", x0, x1, roof, roof + 0.5, z0, z1)
    # The panoramic lifts' steel lattice tower in the opening, from the socle to the roof slab (its place, size and
    # bracing are generic: the sources say only that it crosses the opening and carries four lifts).
    lx, lz = 3.0, 2.2
    levels = [GA_FLOOR + (GA_VOID_TOP - GA_FLOOR) * i / 15 for i in range(16)]
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.beam("steel", (sx * lx, GA_FLOOR, sz * lz), (sx * lx, GA_VOID_TOP, sz * lz), 0.5)
    for y0, y1 in zip(levels, levels[1:]):
        for sx in (-1, 1):
            m.beam("steel", (sx * lx, y0, -lz), (sx * lx, y1, lz), 0.25)
            m.beam("steel", (sx * lx, y0, lz), (sx * lx, y1, -lz), 0.25)
            m.beam("steel", (sx * lx, y1, -lz), (sx * lx, y1, lz), 0.25)
        for sz in (-1, 1):
            m.beam("steel", (-lx, y1, sz * lz), (lx, y1, sz * lz), 0.25)
    for sz, cy in ((1, 30.0), (-1, 58.0)):
        m.cbox("glass", 0.0, sz * (lz + 1.3), 4.0, 2.4, cy, cy + 3.0)


GA_LAT, GA_LON = GA_OSM       # symmetric about its centre: no shift


@landmark(
    GA_ID, "Hollow Cube Arch",
    "A hollow-cube office building: a square frame 112 by 107 m and 111 m high, with two side walls of 36 storeys and a roof "
    "terrace round an opening 70 m wide, and a tower of panoramic lifts. Stylised from overall dimensions only; the canopy in "
    "the opening and the facade pattern are not drawn.",
    None,
    None,   # generic: stands for no real place (it was drawn from the Grande Arche; its place was way/19441489)
    storeys=36, jobs=3000, basement_levels=0, depth_m=10.0)
def grande_arche_asset(m):
    grande_arche(m)


EXTRA[GA_ID] = attraction("landmark", 1000, 10, 19, 15, 60, True)


# =============================================================================
# Mont-Saint-Michel
# =============================================================================
#
# Real axes about the middle of the island's OSM outline (way 211285890): +Z along the heading (176.5 degrees: towards
# the mainland and the causeway), +X a right angle clockwise from it (west-south-west: the church's west front is at +X,
# its altar at -X). Mirrored and recentred like the Sagrada Familia.

MSM_ID = "mont-saint-michel"
MSM_VILLAGE_ID = "mont-saint-michel-village"
MSM_OSM = (48.6359697, -1.5114081)       # the middle of the outline's minimum box (86.5 degrees: 280.8 by 235.3 m)
MSM_HEADING = 176.5
MSM_CENTRE = (16.9, 9.4)                 # the outline's own middle in these axes: the rock's summit stands over it
# The island's outline, 20 points at equal angles about its middle (from the OSM way's convex hull, x and z in metres).
MSM_OUTLINE = [(135.9, 9.4), (125.5, 44.7), (101.1, 70.6), (78.1, 93.6), (47.6, 103.8), (16.9, 111.7), (-18.3, 117.6),
               (-57.6, 111.9), (-101.4, 95.3), (-128.3, 56.6), (-140.3, 9.4), (-140.4, -41.7), (-108.6, -81.8), (-70.8, -111.3),
               (-24.0, -116.5), (16.9, -114.5), (55.6, -109.6), (91.9, -93.8), (132.8, -74.8), (139.5, -30.5)]
MSM_SANDS = 5.0                          # the sands are about 5 m above sea level (Wikipedia, lowest point); heights below are above them
MSM_SUMMIT = 73.0                        # the abbey terrace: about 78 m above sea level less the 5 m (Wikipedia: 80 m / 92 m, sources differ)
MSM_TOP = 151.0                          # the statue's top, 156 m above sea level less 5 m (sources: spire 155 or 156 m)
MSM_LEVELS = [(0.0, 8.0, 0.93), (8.0, 24.0, 0.78), (24.0, 42.0, 0.60), (42.0, 58.0, 0.43), (58.0, MSM_SUMMIT, 0.27)]


def msm_pt(p, s):
    return (MSM_CENTRE[0] + s * (p[0] - MSM_CENTRE[0]), MSM_CENTRE[1] + s * (p[1] - MSM_CENTRE[1]))


def msm_poly(s):
    return [msm_pt(p, s) for p in MSM_OUTLINE]


def msm_poly_prism(m, mat, pts, y0, y1):
    """A convex polygon (x, z corners in order) from y0 to y1."""
    n = len(pts)
    p = [(x, y0, z) for x, z in pts] + [(x, y1, z) for x, z in pts]
    faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    m.solid(mat, p, faces)


def wall_between(m, mat, a, b, t, y0, y1):
    """A wall t thick from plan point a to b (x, z)."""
    prism_between(m, mat, (a[0], y0 + (y1 - y0) / 2, a[1]), (b[0], y0 + (y1 - y0) / 2, b[1]), t, y1 - y0)


def msm_abbey(m):
    # The rock, in five terraces narrowing to the abbey's platform.
    for y0, y1, s in MSM_LEVELS:
        msm_poly_prism(m, "granite_grey", msm_poly(s), y0, y1)
    msm_poly_prism(m, "stone_grey", msm_poly(0.25), MSM_SUMMIT - 0.4, MSM_SUMMIT)
    # La Merveille on the north face: three storeys of Gothic halls, 70 m long, stepping up the cliff to the cloister and refectory.
    xm0, xm1 = -28.0, 38.0
    zn = MSM_CENTRE[1] - 21.0
    for (ya, yb, dz) in ((40.0, 52.0, 14.0), (52.0, 62.0, 11.0), (62.0, MSM_SUMMIT + 7.0, 9.0)):
        m.box("stone_cream", xm0, xm1, ya, yb, zn - dz, zn)
        for j in range(12):
            xj = xm0 + (xm1 - xm0) * (j + 0.5) / 12
            m.box("stone_grey", xj - 0.7, xj + 0.7, ya - 3.0, yb, zn - dz - 1.4, zn - dz)
    m.gable_roof("slate_roof", xm0 - 0.4, xm1 + 0.4, zn - 9.3, zn + 0.3, MSM_SUMMIT + 7.0, 5.0, along="x")
    # The abbey church on the summit, its axis along X: nave at +X (west), transept, and the flamboyant choir at -X.
    y = MSM_SUMMIT
    cz = MSM_CENTRE[1] - 4.0
    cx = MSM_CENTRE[0] - 4.0
    # Terrace in front of the west front.
    m.box("stone_grey", cx + 26.0, cx + 46.0, y - 8.0, y, cz - 11.0, cz + 11.0)
    # Nave: 36 m by 13 m, walls to 16 m, roof ridge at 21 m.
    m.box("stone_cream", cx - 2.0, cx + 34.0, y, y + 16.0, cz - 6.5, cz + 6.5)
    m.gable_roof("slate_roof", cx - 2.0, cx + 34.0, cz - 7.0, cz + 7.0, y + 16.0, 5.5, along="x")
    # Transept 30 m long.
    m.box("stone_cream", cx - 14.0, cx - 2.0, y, y + 17.0, cz - 15.0, cz + 15.0)
    m.gable_roof("slate_roof", cx - 14.0, cx - 2.0, cz - 15.4, cz + 15.4, y + 17.0, 5.0, along="z")
    # Choir 26 m long, taller than the nave (the Gothic choir of 1446 to 1521), with its apse and buttresses.
    m.box("stone_cream", cx - 40.0, cx - 14.0, y, y + 22.0, cz - 6.0, cz + 6.0)
    m.gable_roof("slate_roof", cx - 40.0, cx - 14.0, cz - 6.5, cz + 6.5, y + 22.0, 6.0, along="x")
    m.frustum("stone_cream", cx - 40.0, cz, 6.0, 6.0, y, y + 22.0, seg=8)
    m.frustum("slate_roof", cx - 40.0, cz, 6.5, 0.0, y + 22.0, y + 29.0, seg=8)
    for j in range(5):
        xj = cx - 17.0 - j * 5.6
        for s in (-1, 1):
            m.box("stone_grey", xj - 0.6, xj + 0.6, y, y + 20.0, cz + s * 7.0 - 0.8, cz + s * 7.0 + 0.8)
            m.beam("stone_grey", (xj, y + 20.0, cz + s * 7.0), (xj, y + 24.0, cz + s * 3.0), 0.9)
    # The crossing tower and the spire of 1897, with the gilded archangel.
    tx, tz = cx - 8.0, cz
    m.cbox("stone_cream", tx, tz, 8.0, 8.0, y + 17.0, y + 30.0)
    m.frustum("stone_grey", tx, tz, 5.0, 4.0, y + 30.0, y + 34.0, seg=8)
    rings = [(y + 34.0, 3.8), (y + 46.0, 2.9), (y + 58.0, 2.0), (y + 68.0, 1.1), (y + 74.0, 0.5)]
    for (ya, ra), (yb, rb) in zip(rings, rings[1:]):
        m.frustum("lead_grey", tx, tz, ra, rb, ya, yb, seg=8)
    for ang in range(8):
        a = 2 * math.pi * ang / 8
        m.frustum("stone_grey", tx + 4.4 * math.cos(a), tz + 4.4 * math.sin(a), 0.7, 0.0, y + 30.0, y + 42.0, seg=4)
    m.frustum("gold", tx, tz, 0.5, 0.0, y + 74.0, MSM_TOP - 1.0, seg=4)
    m.beam("gold", (tx - 1.0, MSM_TOP - 1.6, tz), (tx + 1.0, MSM_TOP - 1.6, tz), 0.35)
    m.beam("gold", (tx, MSM_TOP - 1.0, tz), (tx, MSM_TOP, tz), 0.35)


def msm_village(m):
    # The ramparts round the foot: a wall 7 m high and its towers.
    ring = msm_poly(0.985)
    for a, b in zip(ring, ring[1:] + ring[:1]):
        wall_between(m, "stone_cream", a, b, 2.6, 0.0, 7.0)
    for i, p in enumerate(ring):
        if i % 2 == 0:
            m.frustum("stone_cream", p[0], p[1], 4.2, 3.8, 0.0, 11.0, seg=8)
            m.frustum("slate_roof", p[0], p[1], 4.6, 0.0, 11.0, 15.0, seg=8)
    # The gate at the south (+Z), the Porte du Roy: a pair of towers and a block over the entrance.
    gz = msm_poly(0.985)[5][1]
    gx = msm_poly(0.985)[5][0]
    m.box("stone_cream", gx - 7.0, gx + 7.0, 0.0, 13.0, gz - 2.0, gz + 6.0)
    for dx in (-8.0, 8.0):
        m.frustum("stone_cream", gx + dx, gz + 2.0, 3.6, 3.2, 0.0, 14.0, seg=8)
        m.frustum("slate_roof", gx + dx, gz + 2.0, 4.0, 0.0, 14.0, 18.0, seg=8)
    m.box("door", gx - 2.0, gx + 2.0, 0.0, 5.5, gz + 5.9, gz + 6.1)
    # The village: houses on each terrace, slate-roofed, packed along the rim. Deterministic, none on the north cliff (z < -60).
    k = 0
    for (y0, y1, s), (_, _, s_next) in zip(MSM_LEVELS[:-1], MSM_LEVELS[1:]):
        count = 24 if y1 < 30 else 16
        for i in range(count):
            ang = 2 * math.pi * (i + 0.5 * (k % 2)) / count + 0.17 * k
            r = 0.5 * (s + s_next)
            # Where the ray from the middle meets the scaled outline: approximate by the nearest outline point's radius.
            best = min(MSM_OUTLINE, key=lambda p: abs(((math.atan2(p[1] - MSM_CENTRE[1], p[0] - MSM_CENTRE[0]) - ang + math.pi) % (2 * math.pi)) - math.pi))
            px, pz = msm_pt(best, r)
            if pz < MSM_CENTRE[1] - 70.0 * s:
                continue
            w, d, h = 7.0 + (i * 7 + k) % 4, 6.0 + (i * 5 + k) % 3, 5.0 + (i + k) % 3
            m.cbox("stone_cream", px, pz, w, d, y1, y1 + h)
            m.gable_roof("slate_roof", px - w / 2 - 0.3, px + w / 2 + 0.3, pz - d / 2 - 0.3, pz + d / 2 + 0.3, y1 + h, 2.6 + (i % 2), along="x" if (i + k) % 2 else "z")
        k += 1


def msm_place(build, light_id):
    """Where a piece's origin stands, its shift taken as the game's metres, so that the two pieces fit."""
    return game_origin(MSM_OSM, origin_at(build, light_id, MSM_OSM[0], MSM_OSM[1], MSM_HEADING, finish_build=True))


MSM_LAT, MSM_LON = msm_place(msm_abbey, MSM_ID)
MSM_VILLAGE_LAT, MSM_VILLAGE_LON = msm_place(msm_village, MSM_VILLAGE_ID)


@landmark(
    MSM_ID, "Abbey of Mont-Saint-Michel",
    "The Benedictine abbey on the granite rock of Mont-Saint-Michel, about 80 m high, in the bay between Normandy and Brittany: a "
    "Romanesque nave and a Gothic choir under a spire of 1897 and the gilded archangel, 156 m above the sea. The north face carries "
    "La Merveille, three storeys of Gothic halls. The village and its ramparts stand round its foot.",
    "Abbaye du Mont-Saint-Michel",
    dict(latitude=MSM_LAT, longitude=MSM_LON, heading_deg=MSM_HEADING, osm="way/211285890"),
    storeys=1, jobs=80, basement_levels=0, depth_m=6.0)
def mont_saint_michel(m):
    msm_abbey(m)
    finish(m, MSM_ID)


@landmark(
    MSM_VILLAGE_ID, "Village and ramparts of Mont-Saint-Michel",
    "The village on the slopes of Mont-Saint-Michel, its slate-roofed houses terrace over terrace below the abbey, and the ramparts "
    "round the island's foot with their towers and the Porte du Roy, the gate towards the mainland. Open day and night.",
    "Le Mont-Saint-Michel",
    dict(latitude=MSM_VILLAGE_LAT, longitude=MSM_VILLAGE_LON, heading_deg=MSM_HEADING, osm="way/41667871"),
    storeys=3, jobs=170, basement_levels=0, depth_m=6.0)
def mont_saint_michel_village(m):
    msm_village(m)
    finish(m, MSM_VILLAGE_ID)


EXTRA[MSM_ID] = attraction("landmark", 5000, 9.5, 18, 14, 90, True)
EXTRA[MSM_VILLAGE_ID] = attraction("landmark", 7000, None, None, None, 120, True)
PACK["sites"] = {MSM_ID: {
    "name": "Mont-Saint-Michel", "real_name": "Mont-Saint-Michel", "main": MSM_ID,
    "description": "The tidal island in the bay between Normandy and Brittany: the abbey on its rock, and the village and the ramparts round "
                   "its foot. A World Heritage Site with over three million visitors a year.",
    "pieces": [MSM_ID, MSM_VILLAGE_ID],
    "ground": "pad",
}}


# __MORE__


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_france.py")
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
    return text + chr(10) + chr(10).join(lines) + chr(10) + (lambda e: e() if callable(e) else e)(EXTRA.get(a["id"], ""))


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
        text = f.read().replace("europe_city.py", "landmarks_france.py")
    with open(manifest, "w", encoding="utf-8", newline=chr(10)) as f:
        f.write(text)


if __name__ == "__main__":
    main()
