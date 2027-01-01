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
  taken), the sands about 5 m above the sea, the commune 400 ha, 3 million visitors a year (Wikipedia). The rock is the real
  ground: heights each 8 m from the IGN's RGE ALTI model (data.geopf.fr elevation service, Licence Ouverte 2.0, read 25 December
  2026), drawn in to OSM's shore, steep and bare on the west and south, wooded on the north slope. The ramparts, their towers and
  gates (Tour du Nord, Bastion de la Tour Boucle, Tour Demi-Lune, Tour Basse, Tour de la Liberte, Tour de l'Arcade, Tour du Roi, Tour Gabriel,
  the watch turrets, the Porte du Roy), 75 houses and the parish church stand on OSM's footprints (each house as four corners; its
  storeys are estimated). The abbey follows OSM's plan and the heights OSM gives its parts: the nave (ridge 27 m over the church's
  floor), aisles, transept (24 m), choir (38 m) with its apse, chapels and flying buttresses, the crossing tower and the spire of 1897;
  La Merveille's two halves of three storeys with the cloister and the refectory on top, the abbots' lodgings, the Chatelet; the walls'
  feet, windows, buttresses and wall heights are judged by eye. Heading 176.5 degrees (a right
  angle to the island's long axis, bearing 86.5), +Z toward the mainland. Drawn in real axes and mirrored. The ticket (EUR
  14) and the hours (9:30 to 18:00) are from memory; the capacity an estimate. Two pieces (#1682): the abbey on its rock, which
  keeps the id, the ticket and the whole rock, and the village with its ground, its ramparts and the Porte du Roy (OSM way 41667871, the
  gate's building), open day and night and free. The 12,000 visitors a day are shared 5,000 and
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


def attraction(kind, capacity, open_h, close_h, ticket, stay, outdoor, days="daily", points='"auto"'):
    """points: a number for a piece of a site, the main building's the most; the game reckons them otherwise."""
    lines = ["[attraction]", f'kind = "{kind}"', f"points = {points}", f"capacity = {capacity}"]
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
# Drawn from plan points in metres east and north of MSM_OSM, turned into real axes about the middle of the island's OSM
# outline (way 211285890): +Z along the heading (176.5 degrees: towards the mainland and the causeway), +X a right angle
# clockwise from it. Mirrored and recentred like the Sagrada Familia. Heights are metres above the sands, which lie 5 m
# above the sea.

MSM_ID = "mont-saint-michel"
MSM_VILLAGE_ID = "mont-saint-michel-village"
MSM_OSM = (48.6359697, -1.5114081)       # the middle of the outline's minimum box (86.5 degrees: 280.8 by 235.3 m)
MSM_HEADING = 176.5
MSM_SANDS = 5.0                          # the sands are about 5 m above the sea; the terrain below is above the sea
MSM_TOP = 151.0                          # the statue's top, 156 m above the sea less 5 m (sources: 155 to 157 m)
MSM_GRID = (-148.0, -124.0, 8.0)         # the terrain's first east and north, and its step
# The ground in metres above the sea, a row for each 8 m from north to south, west to east (IGN RGE ALTI).
MSM_GROUND = [
    "4 4 4 4 4 4 4 5 5 5 4 4 4 4 4 4 4 4 4 4 4 4 4 4 4 4 4 4 4 3 3 3 3 3 3 3 3 3",
    "4 5 5 5 5 5 5 5 5 5 4 4 4 5 5 5 5 5 5 6 6 6 5 5 6 6 6 5 5 4 4 3 3 3 3 3 3 3",
    "5 5 5 5 5 5 5 5 5 5 5 5 6 6 6 6 9 10 10 11 13 13 12 12 13 14 13 10 9 6 5 4 3 3 3 3 3 3",
    "5 5 5 5 5 5 5 5 5 5 5 6 7 7 7 9 14 14 15 17 19 19 17 17 18 19 17 15 14 8 6 5 4 3 3 3 3 3",
    "5 5 5 5 5 5 5 5 5 6 7 8 14 14 15 16 22 23 26 27 28 28 27 27 27 27 28 30 29 16 10 5 5 4 3 3 3 3",
    "5 5 5 5 5 5 5 5 6 8 13 18 24 26 27 28 29 31 33 35 36 36 35 35 35 37 39 32 33 22 15 6 5 4 4 3 3 3",
    "5 5 5 5 5 5 5 6 7 12 17 23 28 29 31 32 33 35 37 39 39 39 39 40 42 38 37 33 32 26 16 7 5 5 4 3 3 3",
    "5 5 5 5 5 5 5 7 12 18 24 29 34 35 38 40 42 43 45 46 46 45 45 46 43 39 38 33 31 30 27 12 7 5 5 4 3 3",
    "5 5 5 6 6 9 10 11 21 27 32 36 40 42 45 47 49 49 49 50 50 49 49 47 46 39 38 37 32 27 24 19 20 7 7 15 12 3",
    "5 5 5 6 9 14 15 19 28 30 35 38 43 45 48 49 50 50 50 50 50 50 50 48 47 41 39 37 32 27 25 20 18 15 15 18 14 3",
    "5 5 5 13 18 21 25 33 36 38 41 44 48 49 52 56 61 65 65 58 58 58 59 54 51 44 44 37 34 27 25 22 18 14 14 17 6 3",
    "5 5 8 18 22 29 34 45 47 47 49 49 54 57 59 71 79 79 76 69 67 67 68 61 53 47 44 40 38 32 26 23 20 15 14 17 5 3",
    "5 6 9 19 23 31 36 47 48 48 51 54 58 58 59 68 79 79 77 73 71 71 72 63 55 48 45 41 39 34 26 23 20 17 16 18 9 3",
    "5 5 8 18 24 32 38 47 50 54 58 58 59 62 69 74 80 79 76 74 73 71 72 66 61 50 45 41 39 33 27 23 20 19 18 18 9 4",
    "5 6 9 17 24 30 36 45 53 57 59 60 69 76 80 80 80 80 77 74 72 70 67 64 62 52 47 40 37 31 29 23 20 18 18 17 5 5",
    "5 6 10 18 24 31 35 42 49 55 58 62 79 80 80 80 80 80 76 74 71 70 66 64 62 53 47 41 36 31 28 23 20 17 16 16 5 5",
    "5 5 6 12 19 29 32 38 43 47 57 62 80 80 80 80 80 80 75 73 71 70 66 62 60 50 43 38 35 30 28 25 20 16 14 16 6 5",
    "5 5 6 10 15 23 26 32 40 48 58 73 79 80 80 80 80 79 74 72 70 68 61 57 53 47 39 38 34 29 27 25 21 15 13 16 11 5",
    "4 5 6 8 14 21 24 29 39 45 53 67 79 79 79 80 80 78 74 72 68 64 57 54 50 44 39 38 34 28 27 25 20 14 13 16 13 5",
    "4 4 5 8 11 17 19 25 31 38 44 57 63 63 63 58 62 63 65 64 59 56 51 46 42 38 38 34 31 27 25 22 19 12 12 14 8 5",
    "4 4 4 5 7 14 16 20 19 23 33 37 45 48 50 46 47 49 52 54 50 48 44 40 38 38 36 32 29 25 23 15 13 13 15 12 5 4",
    "4 4 4 5 12 15 15 17 18 20 29 31 36 39 40 40 40 41 45 47 44 44 40 39 39 37 35 31 28 23 20 14 12 13 15 11 5 4",
    "4 4 4 4 17 18 15 15 17 19 24 29 30 31 33 33 34 35 37 37 36 36 36 36 36 34 32 27 24 20 17 12 10 13 15 6 5 4",
    "4 4 4 4 4 5 5 14 14 15 21 22 29 29 32 35 36 36 36 36 36 36 33 30 28 26 24 21 19 15 11 9 9 14 14 5 4 3",
    "4 4 4 4 4 4 5 6 12 12 14 18 24 27 28 35 36 36 36 36 34 32 29 26 22 19 18 15 12 9 10 8 10 15 6 5 4 3",
    "4 4 4 4 4 4 4 5 10 11 12 17 22 25 27 33 35 35 35 35 30 30 27 25 20 18 18 14 12 8 9 9 11 14 7 5 4 3",
    "4 4 4 4 4 4 4 4 5 7 9 11 12 19 25 29 34 35 34 31 24 21 18 16 17 16 14 12 11 9 8 12 12 13 7 4 3 3",
    "4 4 4 4 4 4 4 4 4 5 7 7 7 9 14 18 22 25 22 19 12 9 12 12 12 12 10 8 9 12 9 5 6 7 5 4 3 3",
    "4 4 4 4 4 4 4 4 4 4 6 6 6 7 8 13 16 17 16 13 9 8 10 10 10 10 9 10 12 7 5 6 7 6 5 4 4 3",
    "4 4 4 4 4 4 4 4 4 4 4 4 5 5 5 6 7 7 7 7 9 10 11 10 8 15 10 9 8 7 7 6 6 5 5 4 4 3",
    "4 4 4 4 4 4 4 4 4 4 4 4 4 5 5 5 5 6 6 6 6 8 7 7 7 9 9 9 8 7 7 6 6 5 5 4 4 3",
    "4 4 4 4 4 4 4 4 4 4 4 4 4 4 5 5 5 5 6 6 6 6 6 6 6 9 9 9 8 7 7 6 6 5 5 3 4 3",
]
# The heights from south to north, the order the grid is read in.
MSM_HEIGHTS = [[int(v) for v in row.split()] for row in reversed(MSM_GROUND)]
# The shore (OSM way 211285890), metres east and north of MSM_OSM.
MSM_COAST = [
    (-128.8, 59.5), (-135.6, 67.0), (-139.2, 65.1), (-141.1, 61.4), (-130.5, 49.4), (-133.6, 37.6), (-140.3, 32.7), (-138.6, 26.5),
    (-141.3, 23.7), (-138.3, 17.0), (-134.9, 15.6), (-141.2, 11.0), (-139.3, -6.6), (-125.4, -30.9), (-116.4, -37.1), (-123.2, -46.2),
    (-121.9, -54.0), (-119.4, -56.5), (-113.5, -57.8), (-104.3, -52.0), (-104.4, -56.6), (-95.0, -66.7), (-94.7, -74.5), (-85.6, -84.4),
    (-73.5, -92.2), (-74.3, -95.5), (-71.9, -98.6), (-66.9, -97.0), (-51.5, -104.7), (-44.0, -95.9), (-16.9, -106.2), (15.4, -110.6),
    (13.5, -117.2), (44.1, -111.0), (45.9, -114.2), (49.2, -114.9), (52.6, -111.8), (51.8, -107.8), (57.5, -105.8), (63.0, -107.8),
    (65.9, -103.5), (92.2, -92.1), (107.7, -82.8), (113.0, -85.5), (119.4, -82.2), (119.7, -75.0), (115.0, -71.3), (127.5, -47.4),
    (131.3, -25.2), (138.7, -25.3), (141.8, -19.7), (139.9, -13.5), (132.7, -11.7), (132.0, 21.3), (135.2, 23.7), (136.2, 27.2),
    (131.6, 32.9), (129.3, 40.9), (137.0, 48.5), (137.0, 61.4), (123.7, 61.7), (115.3, 54.9), (101.2, 64.0), (103.3, 68.0),
    (103.0, 74.3), (94.6, 82.5), (93.3, 89.7), (88.0, 92.9), (87.8, 100.1), (70.2, 114.1), (56.1, 117.3), (38.3, 115.0),
    (12.9, 115.4), (2.5, 118.1), (-7.0, 112.5), (-25.5, 106.5), (-34.8, 108.7), (-61.0, 106.8), (-76.9, 99.2), (-82.4, 89.6),
    (-86.6, 89.0), (-91.6, 82.3), (-94.9, 68.3), (-119.2, 59.0),
]
# The houses: storeys (estimated) and the four corners of each OSM footprint, metres east and north.
MSM_HOUSES = [
    (4, 23.6, -97.9, 43.4, -101.5, 38.6, -86.5, 20.9, -88.4), (3, 36.0, -74.3, 38.9, -82.4, 58.4, -75.4, 56.1, -68.9),
    (4, 40.8, -87.5, 44.6, -98.8, 62.3, -93.2, 55.9, -82.9), (3, 58.8, -87.0, 62.3, -93.2, 71.9, -90.8, 62.2, -82.3),
    (3, 67.5, -70.9, 82.2, -87.2, 86.9, -80.7, 72.7, -62.7), (2, 92.6, -80.8, 95.8, -87.3, 100.0, -84.7, 94.3, -78.2),
    (3, 99.3, -68.3, 109.2, -73.2, 110.3, -64.7, 102.4, -60.9), (3, 110.3, -34.9, 119.8, -38.8, 122.0, -25.4, 115.0, -23.9),
    (3, 107.1, 20.3, 108.3, 8.3, 129.8, 5.7, 129.7, 21.9), (3, 77.8, 64.3, 83.6, 59.5, 89.6, 63.7, 86.7, 69.8),
    (3, 11.3, -43.0, 15.4, -50.9, 30.5, -42.9, 24.7, -37.5), (2, 77.1, -48.2, 79.8, -51.7, 82.3, -44.9, 78.8, -43.4),
    (3, 82.5, -42.3, 86.2, -44.6, 93.8, -32.9, 89.8, -31.1), (3, 99.5, -4.3, 107.6, -3.4, 105.5, 11.2, 99.9, 8.2),
    (3, 71.7, -29.5, 81.2, -31.1, 83.6, -25.5, 76.3, -21.7), (2, 77.9, -22.1, 83.7, -25.1, 86.1, -19.5, 80.6, -16.7),
    (1, 87.9, -21.5, 93.8, -23.9, 95.1, -20.8, 89.1, -18.9), (3, 65.9, -5.6, 79.6, -3.7, 77.1, 1.2, 68.4, 0.9),
    (2, 68.9, 12.5, 74.1, 12.1, 74.6, 20.6, 69.4, 20.7), (3, 56.1, 29.6, 59.5, 17.9, 65.2, 20.0, 61.9, 31.3),
    (3, 50.3, 49.7, 56.1, 29.6, 62.9, 31.6, 60.0, 41.5), (1, 78.8, -88.7, 80.7, -92.4, 83.7, -91.0, 81.9, -87.4),
    (3, 19.6, -111.7, 36.1, -108.2, 35.9, -105.9, 22.3, -102.2), (3, 86.5, 61.6, 90.5, 54.9, 96.2, 57.7, 92.2, 65.7),
    (3, 58.7, 2.2, 74.9, 4.9, 67.6, 18.9, 61.2, 17.1), (3, 64.4, 80.2, 77.8, 64.3, 85.7, 69.2, 73.4, 85.6),
    (3, 119.3, 30.7, 127.2, 32.1, 125.5, 39.4, 119.7, 38.7), (2, 122.6, 5.7, 125.6, -0.4, 129.9, -0.3, 129.8, 5.7),
    (3, 109.5, 8.3, 110.1, -5.4, 119.9, -5.1, 121.6, 5.8), (3, 95.0, -77.0, 99.3, -82.0, 106.0, -71.7, 99.3, -68.3),
    (2, 89.0, -52.4, 99.2, -59.8, 100.6, -56.2, 89.5, -51.2), (3, 78.2, -63.2, 90.3, -75.6, 94.3, -69.1, 82.5, -58.6),
    (4, 78.7, -73.9, 86.9, -80.7, 90.3, -75.6, 79.0, -64.1), (3, 108.6, -40.8, 124.7, -47.3, 127.5, -33.9, 110.3, -34.9),
    (3, 89.5, -51.2, 100.6, -56.2, 102.7, -49.0, 91.6, -43.6), (2, -50.0, -92.5, -47.0, -94.9, -43.6, -90.9, -46.4, -88.4),
    (3, 58.6, -54.3, 63.4, -59.8, 74.4, -48.5, 69.1, -44.9), (3, 65.2, -38.6, 73.7, -48.2, 79.2, -35.4, 68.2, -30.3),
    (2, 68.1, -21.3, 72.2, -24.4, 76.8, -19.1, 69.4, -16.9), (2, 64.7, -26.8, 67.7, -29.5, 72.2, -24.4, 68.1, -21.3),
    (3, 93.5, -43.8, 103.0, -48.4, 105.2, -42.7, 96.0, -38.6), (3, 90.1, -41.0, 105.4, -42.8, 107.0, -37.1, 95.7, -32.2),
    (3, 95.5, -32.1, 107.0, -37.1, 108.4, -31.9, 97.1, -26.9), (3, 97.1, -26.9, 108.4, -31.9, 109.1, -25.8, 98.8, -21.8),
    (3, 96.5, -21.0, 109.1, -25.8, 109.7, -19.6, 97.0, -17.8), (3, 97.2, -17.8, 109.7, -19.6, 109.0, -13.5, 98.7, -13.4),
    (2, 98.7, -13.4, 109.0, -13.5, 108.4, -8.8, 99.1, -8.6), (2, 99.1, -8.6, 108.4, -8.8, 107.6, -3.4, 99.5, -4.3),
    (2, 81.6, -57.8, 85.8, -61.5, 89.2, -56.7, 86.6, -54.6), (2, 75.5, -60.2, 78.2, -63.2, 82.5, -58.6, 80.1, -56.5),
    (1, 87.2, -55.1, 90.0, -57.2, 91.9, -54.6, 89.0, -52.4), (2, 90.0, -57.2, 97.7, -63.1, 99.2, -59.8, 91.9, -54.6),
    (3, 85.8, -61.5, 94.3, -69.1, 97.7, -63.1, 89.2, -56.7), (2, 120.8, -31.2, 127.8, -34.0, 129.0, -27.0, 122.0, -25.4),
    (1, 85.0, -90.5, 85.9, -92.0, 89.2, -90.3, 88.3, -88.5), (3, 70.6, -83.6, 74.3, -90.6, 82.2, -87.2, 77.8, -80.5),
    (3, 101.9, -60.7, 113.8, -66.4, 117.2, -62.5, 103.7, -56.5), (3, 103.7, -56.5, 117.2, -62.5, 119.4, -58.4, 105.0, -51.5),
    (3, 105.0, -51.5, 119.4, -58.4, 123.5, -49.7, 106.9, -45.9), (2, 106.9, -45.9, 111.9, -48.2, 117.3, -44.3, 108.6, -40.8),
    (3, 106.2, 28.4, 107.1, 20.3, 129.7, 21.9, 127.2, 32.1), (2, 108.5, 46.9, 110.1, 40.3, 113.1, 40.6, 112.1, 47.3),
    (1, 110.1, 40.3, 110.7, 34.7, 113.8, 34.9, 113.1, 40.6), (2, 110.7, 34.7, 111.2, 29.3, 119.3, 30.7, 118.2, 35.4),
    (3, 99.9, 37.2, 102.7, 28.9, 107.8, 30.6, 107.8, 39.8), (3, 96.0, 43.1, 98.5, 36.7, 107.8, 39.8, 105.9, 47.1),
    (3, 93.1, 49.2, 96.0, 43.1, 105.9, 47.1, 103.3, 53.0), (3, 90.5, 54.9, 93.1, 49.2, 105.9, 53.9, 100.3, 59.6),
    (3, 112.6, -21.5, 127.4, -25.3, 129.6, -18.1, 112.8, -15.9), (3, 111.4, -10.8, 111.8, -15.8, 129.6, -18.1, 130.5, -5.6),
    (3, 110.1, -5.4, 111.4, -10.8, 119.9, -11.2, 119.9, -5.1),
    (2, -77.0, -68.8, -72.9, -72.7, -67.0, -67.9, -72.7, -64.6),
]

# The abbey church's axis runs 19.9 degrees north of east; the spire stands over its crossing. La Merveille's north wall
# is turned 10.4 degrees back from it. A frame is its origin (east, north) and the direction of its first axis.
MSM_CHURCH = (-12.43, 4.72, 19.92)
MSM_MERVEILLE = (-8.66, 47.14, 9.52)
MSM_WEST_WOOD = [(-121.1, -17.2), (-118.3, -15.1), (-108.6, -15.5), (-104.1, -12.5), (-101.0, 6.4), (-88.7, 3.5), (-76.2, 4.0),
                 (-67.7, -7.5), (-70.5, -14.2), (-82.3, -24.4), (-85.7, -30.7), (-100.2, -44.0), (-107.6, -39.0), (-121.8, -24.0)]
# Where the village stands: inside its ramparts, below the abbey's walls and gardens.
MSM_VILLAGE_ZONE = [(32, 64), (36, 90), (66, 104), (84, 82), (104, 66), (144, 66), (146, -30), (124, -92), (50, -122), (-12, -120),
                    (-72, -106), (-106, -72), (-112, -50), (-84, -46), (-62, -62), (-36, -56), (-4, -46), (30, -34), (52, -10), (55, 24), (46, 44)]
# The Grande Rue and the ramparts' stairs up to the abbey: the village's paved ground.
MSM_STREET = [(20, -104), (50, -101), (79, -92), (100, -60), (111, -27), (110, -2), (103, 23), (95, 47), (78, 62), (60, 76), (42, 74), (42, 50), (50, 26)]
# The ramparts: plan points and the height of the parapet above the sands. The Tour du Nord, the Bastion de la Tour Boucle,
# the Tour Demi-Lune, the Tour Basse, the Tour de la Liberte, the Tour de l'Arcade and the Tour du Roi stand along them.
MSM_RAMPARTS = [
    [(51.8, -107.8, 12.0), (57.5, -105.8, 11.5), (65.9, -103.5, 11.5), (92.2, -92.1, 11.5), (107.7, -82.8, 12.0), (115.0, -71.3, 12.0),
     (127.5, -47.4, 12.5), (131.3, -25.2, 12.0), (132.7, -11.7, 12.5), (132.0, 21.3, 14.5), (131.6, 32.9, 15.0), (129.3, 40.9, 14.5),
     (115.3, 54.9, 16.0), (101.2, 61.0, 19.0), (84.7, 73.8, 28.0), (75.0, 87.7, 32.0), (65.0, 91.0, 33.0), (51.3, 83.2, 36.0),
     (39.7, 81.7, 38.0), (38.4, 62.4, 44.0), (31.5, 61.8, 46.0)],
    [(45.9, -112.0, 8.5), (13.5, -117.2, 7.0), (15.4, -110.6, 7.0), (-5.1, -108.0, 8.5), (-4.8, -100.0, 13.0)],
    [(1.1, -101.9, 11.0), (15.6, -96.0, 9.0), (19.9, -98.0, 8.0), (16.8, -108.5, 8.0)],
    [(-44.0, -95.9, 8.0), (-51.5, -104.7, 7.0), (-66.9, -97.0, 7.0), (-73.5, -92.2, 7.0), (-85.6, -84.4, 7.0), (-94.7, -74.5, 7.5),
     (-94.2, -66.1, 9.0), (-104.3, -52.0, 14.5)],
    [(-36.8, -57.4, 29.0), (-32.4, -75.8, 28.5), (-36.0, -84.5, 27.0), (-19.2, -87.6, 28.5), (-4.0, -85.4, 31.0), (-2.7, -76.9, 32.0)],
    [(-4.3, -84.4, 30.0), (2.9, -87.5, 24.0), (10.5, -85.3, 21.0), (11.6, -82.0, 22.5), (28.2, -74.7, 24.5)],
    [(39.8, -84.5, 15.0), (55.3, -80.7, 15.0), (64.6, -75.3, 14.5), (60.0, -69.7, 16.0)],
]
# The abbey's own outer wall round its north and west gardens.
MSM_ABBEY_WALL = [(31.5, 61.8, 46.0), (1.9, 63.8, 46.0), (-7.3, 60.3, 46.0), (-43.2, 50.9, 43.5), (-72.6, 36.2, 44.0), (-88.9, 36.1, 43.0),
                  (-95.3, 33.7, 40.0), (-104.2, 20.2, 32.0), (-105.2, 13.3, 31.0), (-101.7, 9.6, 32.5), (-82.1, 7.8, 47.0), (-63.6, 5.2, 57.0)]


def msm_pt(e, n):
    """East and north of MSM_OSM as (x, z) in the real axes."""
    h = math.radians(MSM_HEADING)
    return (e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h))


def msm_in(frame, u, v):
    """A point of a frame, u along its first axis and v to the left of it, as (east, north)."""
    a = math.radians(frame[2])
    return (frame[0] + u * math.cos(a) - v * math.sin(a), frame[1] + u * math.sin(a) + v * math.cos(a))


def msm_rect(frame, u0, u1, v0, v1):
    return [msm_in(frame, u, v) for u, v in ((u0, v0), (u1, v0), (u1, v1), (u0, v1))]


def msm_ground(e, n):
    """The ground at a plan point, metres above the sands."""
    e0, n0, step = MSM_GRID
    x, y = (e - e0) / step, (n - n0) / step
    rows_ = MSM_HEIGHTS
    i, j = max(0, min(len(rows_[0]) - 2, int(x))), max(0, min(len(rows_) - 2, int(y)))
    x, y = max(0.0, min(1.0, x - i)), max(0.0, min(1.0, y - j))
    h = (rows_[j][i] * (1 - x) + rows_[j][i + 1] * x) * (1 - y) + (rows_[j + 1][i] * (1 - x) + rows_[j + 1][i + 1] * x) * y
    return max(0.0, h - MSM_SANDS)


def msm_inside(poly, e, n):
    c = False
    for a, b in zip(poly, poly[1:] + poly[:1]):
        if (a[1] > n) != (b[1] > n) and e < (b[0] - a[0]) * (n - a[1]) / (b[1] - a[1]) + a[0]:
            c = not c
    return c


def msm_nearest(line, e, n):
    """The nearest point of an open line, and its distance."""
    best = None
    for a, b in zip(line, line[1:]):
        dx, dy = b[0] - a[0], b[1] - a[1]
        t = max(0.0, min(1.0, ((e - a[0]) * dx + (n - a[1]) * dy) / (dx * dx + dy * dy)))
        p = (a[0] + t * dx, a[1] + t * dy)
        d = math.hypot(e - p[0], n - p[1])
        if best is None or d < best[1]:
            best = (p, d)
    return best


def msm_prism(m, mat, plan, y0, y1):
    """A convex plan (east, north corners in order) from y0 to y1; y1 may be a height for each corner."""
    n = len(plan)
    tops = y1 if isinstance(y1, (list, tuple)) else [y1] * n
    q = [msm_pt(*p) for p in plan]
    pts = [(x, y0, z) for x, z in q] + [(x, t, z) for (x, z), t in zip(q, tops)]
    m.solid(mat, pts, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def msm_gable(m, mat, plan, y, rise, over=0.2, hip=0.0):
    """A pitched roof over four plan corners, its ridge along the longer way."""
    a, b, c, d = plan
    if math.dist(a, b) + math.dist(c, d) < math.dist(b, c) + math.dist(d, a):
        a, b, c, d = b, c, d, a
    ce, cn = math.fsum(p[0] for p in plan) / 4, math.fsum(p[1] for p in plan) / 4
    q = []
    for p in (a, b, c, d):
        r = math.hypot(p[0] - ce, p[1] - cn)
        q.append((p[0] + over * (p[0] - ce) / r, p[1] + over * (p[1] - cn) / r))
    e0 = ((q[3][0] + q[0][0]) / 2, (q[3][1] + q[0][1]) / 2)
    e1 = ((q[1][0] + q[2][0]) / 2, (q[1][1] + q[2][1]) / 2)
    r0 = (e0[0] + hip * (e1[0] - e0[0]), e0[1] + hip * (e1[1] - e0[1]))
    r1 = (e1[0] + hip * (e0[0] - e1[0]), e1[1] + hip * (e0[1] - e1[1]))
    pts = [(x, y, z) for x, z in (msm_pt(*p) for p in q)] + [(x, y + rise, z) for x, z in (msm_pt(*r0), msm_pt(*r1))]
    m.solid(mat, pts, [(0, 1, 2, 3), (0, 1, 5), (0, 5, 4), (2, 3, 4), (2, 4, 5), (3, 0, 4), (1, 2, 5)])


def msm_round(m, mat, e, n, r0, r1, y0, y1, seg=12):
    x, z = msm_pt(e, n)
    m.frustum(mat, x, z, r0, r1, y0, y1, seg=seg)


def msm_windows(m, mat, a, b, centre, along, width, y0, y1):
    """Flat openings on the wall from plan point a to b, on the side away from centre, at the given shares of its length."""
    ln = math.dist(a, b)
    ux, uy = (b[0] - a[0]) / ln, (b[1] - a[1]) / ln
    ox, oy = -uy, ux
    if (a[0] - centre[0]) * ox + (a[1] - centre[1]) * oy < 0:
        ox, oy = -ox, -oy
    back = msm_pt(*centre)
    for t in along:
        e, n = a[0] + t * (b[0] - a[0]) + 0.08 * ox, a[1] + t * (b[1] - a[1]) + 0.08 * oy
        p, q = msm_pt(e - ux * width / 2, n - uy * width / 2), msm_pt(e + ux * width / 2, n + uy * width / 2)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], (back[0], (y0 + y1) / 2, back[1]))


def msm_wall(m, mat, line, thick, band=0.0, foot=None):
    """A wall along points (east, north, top), its top sloping with them; band: the parapet, standing out on both sides."""
    for (e0, n0, t0), (e1, n1, t1) in zip(line, line[1:]):
        ln = math.hypot(e1 - e0, n1 - n0)
        ox, oy = -(n1 - n0) / ln, (e1 - e0) / ln
        low = 0.0 if foot is None else max(0.0, min(t0, t1) - foot)
        for half, y0, up in ((thick / 2, low, 0.0),) + (((thick / 2 + 0.35, None, 0.9),) if band else ()):
            plan = [(e0 + half * ox, n0 + half * oy), (e1 + half * ox, n1 + half * oy), (e1 - half * ox, n1 - half * oy), (e0 - half * ox, n0 - half * oy)]
            q = [msm_pt(*p) for p in plan]
            tops = (t0, t1, t1, t0)
            pts = [(x, y0 if y0 is not None else t - band, z) for (x, z), t in zip(q, tops)] + [(x, t + up, z) for (x, z), t in zip(q, tops)]
            m.solid(mat, pts, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def msm_terrain(m, colour, zone=None, lift=0.0):
    """The rock as a surface over a grid of points a little off its lines, drawn in to the shore, with a face down to the sands."""
    e0, n0, step = MSM_GRID
    nx, ny = len(MSM_HEIGHTS[0]), len(MSM_HEIGHTS)
    shore = MSM_COAST + MSM_COAST[:1]
    at, inside = {}, set()
    for j in range(ny):
        for i in range(nx):
            e = e0 + step * i + ((i * 7 + j * 5) % 5 - 2) * 0.8
            n = n0 + step * j + ((i * 3 + j * 11) % 5 - 2) * 0.8
            at[(i, j)] = (e, n, msm_ground(e, n))
            if msm_inside(MSM_COAST, e, n):
                inside.add((i, j))
    # A point outside the shore moves on to it and takes the height of the ground just within.
    for j in range(ny):
        for i in range(nx):
            if (i, j) in inside:
                continue
            near = [at[k] for k in ((i + a, j + b) for b in (-1, 0, 1) for a in (-1, 0, 1)) if k in inside]
            if not near:
                continue
            (e, n), _ = msm_nearest(shore, at[(i, j)][0], at[(i, j)][1])
            me, mn = math.fsum(p[0] for p in near) / len(near), math.fsum(p[1] for p in near) / len(near)
            d = max(0.1, math.hypot(me - e, mn - n))
            at[(i, j)] = (e, n, max(0.4, msm_ground(e + 4.0 * (me - e) / d, n + 4.0 * (mn - n) / d)))
    edges = {}
    for j in range(ny - 1):
        for i in range(nx - 1):
            cell = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
            halves = ((0, 1, 2), (0, 2, 3)) if (i + j) % 2 else ((0, 1, 3), (1, 2, 3))
            for half in halves:
                tri = [cell[k] for k in half]
                if not any(k in inside for k in tri):
                    continue
                p = [at[k] for k in tri]
                area = abs((p[1][0] - p[0][0]) * (p[2][1] - p[0][1]) - (p[1][1] - p[0][1]) * (p[2][0] - p[0][0])) / 2
                if area < 0.5:
                    continue
                ce, cn = math.fsum(q[0] for q in p) / 3, math.fsum(q[1] for q in p) / 3
                if zone is not None and not msm_inside(zone, ce, cn):
                    continue
                q = [msm_pt(a, b) for a, b, _ in p]
                pts = [(x, c + lift, z) for (x, z), (_, _, c) in zip(q, p)]
                normal = lowpoly._norm(lowpoly._cross(lowpoly._sub(pts[1], pts[0]), lowpoly._sub(pts[2], pts[0])))
                m.face(colour(ce, cn, abs(normal[1])), pts, (pts[0][0], -1000.0, pts[0][2]))
                for a, b in ((0, 1), (1, 2), (2, 0)):
                    key = (min(tri[a], tri[b]), max(tri[a], tri[b]))
                    edges.setdefault(key, []).append((pts[a], pts[b], msm_pt(ce, cn)))
    for key in sorted(edges):
        if len(edges[key]) == 1:
            a, b, c = edges[key][0]
            if math.hypot(a[0] - b[0], a[2] - b[2]) > 0.05:
                m.face("granite_grey", [(a[0], 0.0, a[2]), (b[0], 0.0, b[2]), b, a], (c[0], 0.0, c[1]))


def msm_tree(m, e, n, k, lift=0.0):
    """A broad tree, its crown down to the ground."""
    x, z = msm_pt(e, n)
    r = 3.0 + (k % 4) * 0.45
    g = msm_ground(e, n) + lift
    m.ellipsoid(("leaf_dark", "leaf_green", "leaf_dark")[k % 3], x, g + r * 0.85, z, r, r * 1.15, r, seg=6, rings=4)


def msm_abbey(m):
    def rock(e, n, up):
        if msm_inside(MSM_VILLAGE_ZONE, e, n):
            return "granite_grey"
        if up < 0.52:                                    # steeper than about 59 degrees: bare rock
            return "granite_grey" if (int(e) + int(n)) % 3 else "stone_dark"
        if n > 48 and msm_ground(e, n) > 4.0 and e > -84:
            return "leaf_dark"                           # the wood of the north slope
        if msm_inside(MSM_WEST_WOOD, e, n) or (n < -40 and up > 0.8) or (n > 18 and e < -40 and up > 0.86):
            return "grass"
        return "stone_grey" if up > 0.97 and msm_ground(e, n) > 60 else "granite_grey"

    msm_terrain(m, rock)
    k = 0
    for i in range(16):
        for j in range(6):
            e, n = -84.0 + 9.0 * i + (j % 2) * 4.5 + (i * 5 + j * 3) % 4 - 1.5, 57.0 + 9.0 * j + (i * 3 + j * 7) % 4 - 1.5
            if msm_inside(MSM_COAST, e, n) and 6.0 < msm_ground(e, n) and not msm_inside(MSM_VILLAGE_ZONE, e, n) \
                    and msm_nearest(MSM_ABBEY_WALL, e, n)[1] > 4.5 and msm_nearest(MSM_RAMPARTS[0], e, n)[1] > 5.0 and n > 40 + 0.35 * max(0, -e - 40):
                msm_tree(m, e, n, k)
                k += 1
    for i in range(6):
        for j in range(7):
            e, n = -118.0 + 9.0 * i + (j % 2) * 4.0, -40.0 + 8.5 * j
            if msm_inside(MSM_WEST_WOOD, e, n) and msm_ground(e, n) > 12.0 and msm_nearest(MSM_ABBEY_WALL, e, n)[1] > 4.5 and (i + 2 * j) % 5:
                msm_tree(m, e, n, k)
                k += 1
    msm_wall(m, "stone_grey", MSM_ABBEY_WALL, 1.8, foot=14.0)
    msm_house(m, [(-95.9, 11.5), (-92.6, 10.6), (-90.3, 15.1), (-93.3, 16.4)], 1, 1)       # a small house in the west garden
    # The chapel of Saint Aubert on its own rock at the north-west foot.
    msm_prism(m, "granite_grey", [(-141.0, 59.0), (-133.0, 51.0), (-119.0, 52.0), (-119.0, 59.0), (-134.5, 66.0)], 0.0, 4.5)
    chapel = [(-138.0, 60.0), (-133.4, 55.4), (-129.6, 59.2), (-134.2, 63.8)]
    msm_prism(m, "stone_grey", chapel, 4.0, 9.0)
    msm_gable(m, "slate_roof", chapel, 9.0, 3.4)
    ch, mv = MSM_CHURCH, MSM_MERVEILLE
    floor = 74.0                                         # the church's floor, about 79 m above the sea

    # ---- the walls and buildings under and round the church
    # The western terrace, with its buttressed walls, and the old inn's ruins on the south-west.
    terrace = [msm_in(ch, u, v) for u, v in ((-29.0, -8.0), (-29.0, 21.0), (-48.0, 18.4), (-57.5, 7.4), (-62.5, -4.5), (-56.0, -9.0))]
    msm_prism(m, "stone_grey", terrace, 48.0, floor + 0.6)
    msm_prism(m, "stone_cream", msm_rect(ch, -57.0, -32.0, -20.5, -8.0), 38.0, 69.0)
    msm_prism(m, "stone_grey", [msm_in(ch, u, v) for u, v in ((-57.0, -15.0), (-35.8, -27.0), (-30.6, -19.4), (-34.0, -14.0), (-57.0, -12.0))], 34.0, 63.0)
    for i in range(6):
        msm_prism(m, "stone_grey", msm_rect(ch, -55.5 + 4.6 * i, -54.0 + 4.6 * i, -29.5 + (0.4 if i > 2 else 2.8 - i), -14.0), 32.0, 61.0 - (i % 2))
    for i in range(4):
        msm_prism(m, "stone_grey", msm_rect(ch, -64.5 + 1.2 * i, -56.0, -7.0 + 5.4 * i, -5.6 + 5.4 * i), 44.0, 71.0)
    msm_prism(m, "stone_grey", msm_rect(ch, -30.0, -5.0, -19.5, -8.0), 46.0, 71.0)
    # The abbots' lodgings: a long tall wall over the south slope, buttresses, steep roofs.
    lodgings = [[(-8.0, -31.5), (3.5, -33.4), (4.5, -25.5), (-6.0, -24.5)], [(3.5, -33.4), (22.0, -34.8), (20.5, -24.5), (4.5, -25.5)],
                [(22.0, -34.8), (37.2, -30.6), (33.4, -20.2), (20.5, -24.5)], [(35.8, -25.8), (51.2, -12.1), (44.0, -9.6), (33.4, -20.2)]]
    for i, part in enumerate(lodgings):
        plan = [msm_in(ch, *p) for p in part]
        top = (72.0, 76.0, 74.0, 73.0)[i]
        msm_prism(m, ("stone_cream", "stone_grey")[i % 2], plan, 28.0, top)
        msm_gable(m, "slate_roof", plan, top, 6.0)
        ce = (math.fsum(p[0] for p in plan) / 4, math.fsum(p[1] for p in plan) / 4)
        a, b = plan[0], plan[1]
        for y in (54.0, 60.5, 67.0):
            msm_windows(m, "window", a, b, ce, (0.17, 0.5, 0.83), 1.2, y, y + 3.0)
        ln = math.dist(a, b)
        ux, uy = (b[0] - a[0]) / ln, (b[1] - a[1]) / ln
        ox, oy = (uy, -ux) if (a[0] - ce[0]) * uy - (a[1] - ce[1]) * ux > 0 else (-uy, ux)
        for t in (0.02, 0.34, 0.66, 0.98):
            c = (a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]))
            msm_prism(m, "stone_grey", [(c[0] + s * ux * 0.7 + d * ox, c[1] + s * uy * 0.7 + d * oy) for s, d in ((-1, -0.5), (1, -0.5), (1, 1.9), (-1, 1.9))], 26.0, top - 5.0)
    # The Tour Perrine, the Belle Chaise and the Chatelet's pair of round towers at the abbey's door.
    perrine = msm_rect(ch, 48.5, 55.0, -20.0, -13.5)
    msm_prism(m, "stone_grey", perrine, 36.0, 82.0)
    msm_gable(m, "slate_roof", perrine, 82.0, 5.5, over=0.4, hip=0.3)
    chaise = [msm_in(ch, u, v) for u, v in ((42.0, -9.5), (56.5, -15.0), (62.0, -4.2), (44.6, 1.9))]
    msm_prism(m, "stone_cream", chaise, 38.0, 77.0)
    msm_gable(m, "slate_roof", chaise, 77.0, 7.5)
    msm_windows(m, "window", chaise[1], chaise[2], msm_in(ch, 50.0, -5.0), (0.25, 0.5, 0.75), 1.3, 68.0, 74.0)
    msm_prism(m, "stone_grey", msm_rect(ch, 56.5, 62.5, -4.0, 6.0), 40.0, 71.0)
    for v in (-1.8, 4.2):
        e, n = msm_in(ch, 62.6, v)
        msm_round(m, "stone_cream", e, n, 2.3, 2.2, 38.0, 73.0, seg=10)
        msm_round(m, "stone_grey", e, n, 2.7, 2.7, 73.0, 75.0, seg=10)
    # The stair to the door (the Grand Degre) between them and the ramparts.
    for i in range(6):
        e, n = 47.0 - 0.5 * i, 56.0 - 5.0 * i
        msm_prism(m, "stone_grey", [(e - 3.5, n - 2.6), (e + 3.0, n - 2.6), (e + 3.0, n + 2.6), (e - 3.5, n + 2.6)], 30.0, 43.0 + 1.5 * i)

    # ---- La Merveille: three storeys of halls on the north cliff, its two halves and their buttresses
    msm_prism(m, "stone_cream", msm_rect(mv, -1.0, 39.0, -13.0, 0.0), 34.0, 88.0)        # almonry, guests' hall, refectory
    msm_gable(m, "slate_roof", msm_rect(mv, -1.0, 39.0, -13.0, 0.0), 88.0, 10.0)
    msm_prism(m, "stone_grey", msm_rect(mv, 2.0, 38.0, -21.5, -13.0), 40.0, 80.0)
    msm_gable(m, "slate_roof", msm_rect(mv, 2.0, 38.0, -21.5, -13.0), 80.0, 5.0)
    msm_prism(m, "stone_cream", msm_rect(mv, -33.6, -1.0, -21.0, 0.5), 34.0, 75.0)       # cellar, knights' hall, cloister
    # The cloister: a garden within four galleries.
    for u0, u1, v0, v1 in ((-33.6, -1.0, -3.0, 0.5), (-33.6, -1.0, -21.0, -17.5), (-33.6, -29.8, -17.5, -3.0), (-4.8, -1.0, -17.5, -3.0)):
        msm_prism(m, "stone_cream", msm_rect(mv, u0, u1, v0, v1), 75.0, 79.0)
        msm_gable(m, "slate_roof", msm_rect(mv, u0, u1, v0, v1), 79.0, 2.2)
    msm_prism(m, "grass", msm_rect(mv, -29.8, -4.8, -17.5, -3.0), 74.9, 75.25)
    mid = msm_in(mv, 19.0, -6.5)
    a, b = msm_in(mv, -1.0, 0.0), msm_in(mv, 39.0, 0.0)
    for y0, y1, w in ((46.0, 51.0, 1.4), (58.0, 66.0, 1.8), (75.0, 85.0, 1.0)):
        msm_windows(m, "window", a, b, mid, [(i + 0.5) / 10 for i in range(10)], w, y0, y1)
    msm_windows(m, "window", a, b, mid, [(i + 0.5) / 10 + s * 0.032 for i in range(10) for s in (-1, 1)], 0.6, 75.0, 85.0)
    a, b = msm_in(mv, -33.6, 0.5), msm_in(mv, -1.0, 0.5)
    for y0, y1, w in ((44.0, 48.0, 1.2), (57.0, 65.0, 2.0)):
        msm_windows(m, "window", a, b, mid, [(i + 0.5) / 7 for i in range(7)], w, y0, y1)
    msm_windows(m, "window", a, b, mid, [(i + 0.5) / 14 for i in range(14)], 1.0, 76.2, 78.2)
    for i in range(11):
        u = -1.0 + 4.0 * i
        msm_prism(m, "stone_grey", msm_rect(mv, u - 0.65, u + 0.65, -0.5, 2.0), 32.0, 84.0)
    for i in range(8):
        u = -33.0 + 4.55 * i if i < 7 else -2.6
        lower = 4.2 if i < 5 else 2.6
        msm_prism(m, "stone_grey", msm_rect(mv, u - 0.9, u + 0.9, 0.0, lower), 32.0, 58.0)
        msm_prism(m, "stone_grey", msm_rect(mv, u - 0.75, u + 0.75, 0.0, 2.2), 58.0, 73.0)
    e, n = msm_in(mv, 39.0, -0.5)
    msm_round(m, "stone_cream", e, n, 1.9, 1.7, 34.0, 92.0, seg=8)                        # the Tour des Corbins
    msm_round(m, "slate_roof", e, n, 2.0, 0.0, 92.0, 98.0, seg=8)
    a, b = msm_in(mv, 39.0, -13.0), msm_in(mv, 39.0, 0.0)
    for y0, y1 in ((58.0, 65.0), (76.0, 86.0)):
        msm_windows(m, "window", a, b, mid, (0.3, 0.6), 1.3, y0, y1)

    # ---- the abbey church
    def church(mat, u0, u1, v0, v1, y0, y1):
        msm_prism(m, mat, msm_rect(ch, u0, u1, v0, v1), y0, y1)

    f = floor
    # The nave of the 11th century, its aisles, and the west front of 1780.
    church("stone_cream", -28.6, 6.0, -5.2, 4.9, f - 12.0, f + 20.5)
    msm_gable(m, "slate_roof", msm_rect(ch, -28.6, -5.0, -5.4, 5.1), f + 20.5, 6.5)
    for s, v0, v1 in ((-1, -10.4, -5.2), (1, 4.9, 9.9)):
        church("stone_cream", -28.6, -6.0, v0, v1, f - 12.0, f + 9.0)
        q = msm_rect(ch, -28.6, -6.0, v0 - (0.3 if s < 0 else 0.0), v1 + (0.3 if s > 0 else 0.0))
        lean = [f + 9.0, f + 9.0, f + 13.5, f + 13.5] if s < 0 else [f + 13.5, f + 13.5, f + 9.0, f + 9.0]
        msm_prism(m, "slate_roof", q, f + 8.8, lean)
        outer = v0 if s < 0 else v1
        wall = v0 + 5.2 if s < 0 else v1 - 5.0
        msm_windows(m, "window", msm_in(ch, -28.6, outer), msm_in(ch, -6.0, outer), msm_in(ch, -17.0, 0.0), (0.15, 0.4, 0.65, 0.9), 1.3, f + 3.5, f + 7.5)
        msm_windows(m, "window", msm_in(ch, -28.6, wall), msm_in(ch, -6.0, wall), msm_in(ch, -17.0, 0.0), (0.15, 0.4, 0.65, 0.9), 1.3, f + 15.0, f + 19.0)
    church("stone_grey", -30.2, -28.4, -10.6, 10.1, f - 6.0, f + 10.0)
    church("stone_grey", -30.2, -28.4, -5.6, 5.3, f + 10.0, f + 20.5)
    msm_gable(m, "stone_grey", msm_rect(ch, -30.2, -28.4, -5.6, 5.3), f + 20.5, 5.5)
    west, inner = (msm_in(ch, -30.2, -10.6), msm_in(ch, -30.2, 10.1)), msm_in(ch, -20.0, 0.0)
    msm_windows(m, "door", *west, inner, (0.5,), 2.6, f + 0.6, f + 6.0)
    msm_windows(m, "door", *west, inner, (0.18, 0.82), 1.8, f + 0.6, f + 4.5)
    msm_windows(m, "window", *west, inner, (0.38, 0.5, 0.62), 1.4, f + 12.0, f + 17.5)
    # The transept.
    church("stone_cream", -6.0, 6.1, -19.6, 19.2, f - 16.0, f + 16.5)
    msm_gable(m, "slate_roof", msm_rect(ch, -6.0, 6.1, -19.6, 19.2), f + 16.5, 8.0)
    for v in (-19.6, 19.2):
        msm_windows(m, "window", msm_in(ch, -6.0, v), msm_in(ch, 6.1, v), msm_in(ch, 0.0, 0.0), (0.28, 0.72), 1.6, f + 5.0, f + 13.0)
        for u in (-5.6, 5.7):
            church("stone_grey", u - 0.8, u + 0.8, v - 0.9, v + 0.9, f - 18.0, f + 15.0)
    # The Gothic choir of 1446 to 1521 over the great crypt: apse, chapels, flying buttresses, a pinnacle on each pier.
    arc_ = [math.radians(t) for t in (-90, -60, -30, 0, 30, 60, 90)]
    apse = [(16.5 + 4.8 * math.cos(t), 4.8 * math.sin(t)) for t in arc_]
    chapels = [(20.0 + 13.0 * math.cos(t), 13.6 * math.sin(t)) for t in arc_]
    msm_prism(m, "stone_cream", [msm_in(ch, *p) for p in [(6.0, -13.6)] + chapels + [(6.0, 13.6)]], 44.0, f + 12.0)
    crypt = [msm_in(ch, 21.0 + 16.0 * math.cos(t), 15.5 * math.sin(t) - 0.5) for t in arc_]
    msm_prism(m, "stone_grey", [msm_in(ch, 6.0, -16.0)] + crypt + [msm_in(ch, 6.0, 15.0)], 40.0, f - 4.0)
    ring_ = [msm_in(ch, 6.0, -4.8)] + [msm_in(ch, *p) for p in apse] + [msm_in(ch, 6.0, 4.8)]
    msm_prism(m, "stone_cream", ring_, f, f + 31.0)
    ridge0, ridge1 = msm_pt(*msm_in(ch, 4.0, 0.0)), msm_pt(*msm_in(ch, 16.5, 0.0))
    eaves = [msm_pt(*msm_in(ch, 4.0, -5.1))] + [msm_pt(*msm_in(ch, 16.5 + 5.1 * math.cos(t), 5.1 * math.sin(t))) for t in arc_] + [msm_pt(*msm_in(ch, 4.0, 5.1))]
    pts = [(x, f + 31.0, z) for x, z in eaves] + [(ridge0[0], f + 38.0, ridge0[1]), (ridge1[0], f + 38.0, ridge1[1])]
    m.solid("slate_roof", pts, [tuple(range(9)), (0, 1, 10), (0, 10, 9), (7, 8, 9), (7, 9, 10), (8, 0, 9)] + [(i, i + 1, 10) for i in range(1, 7)])
    choir = msm_in(ch, 12.0, 0.0)
    for a, b in zip(ring_[1:], ring_[2:-1]):
        msm_windows(m, "window", a, b, choir, (0.5,), 1.3, f + 16.0, f + 29.0)
    for v in (-4.8, 4.8):
        msm_windows(m, "window", msm_in(ch, 6.0, v), msm_in(ch, 16.5, v), choir, (0.3, 0.75), 2.2, f + 16.0, f + 29.0)
    shell = [msm_in(ch, *p) for p in chapels]
    for a, b in zip(shell, shell[1:]):
        msm_windows(m, "window", a, b, choir, (0.27, 0.73), 1.5, f + 2.0, f + 10.0)
    piers = [(9.8, -13.8, 9.8, -4.8), (16.2, -13.8, 16.2, -4.8), (9.8, 13.8, 9.8, 4.8), (16.2, 13.8, 16.2, 4.8)]
    piers += [(20.0 + 13.4 * math.cos(t), 14.0 * math.sin(t), 16.5 + 4.8 * math.cos(t), 4.8 * math.sin(t)) for t in (math.radians(d) for d in (-60, -20, 20, 60))]
    for u, v, u1, v1 in piers:
        ln = math.hypot(u1 - u, v1 - v)
        du, dv = (u1 - u) / ln, (v1 - v) / ln
        plan = [msm_in(ch, u + s * dv * 0.6 + d * du, v - s * du * 0.6 + d * dv) for s, d in ((-1, -0.8), (1, -0.8), (1, 2.6), (-1, 2.6))]
        msm_prism(m, "stone_grey", plan, 44.0, f + 22.0)
        x, z = msm_pt(*msm_in(ch, u + 0.6 * du, v + 0.6 * dv))
        m.frustum("stone_grey", x, z, 0.9, 0.0, f + 21.8, f + 28.0, seg=4)
        p, q = msm_pt(*msm_in(ch, u + 2.2 * du, v + 2.2 * dv)), msm_pt(*msm_in(ch, u1 - 0.2 * du, v1 - 0.2 * dv))
        for y in (15.0, 20.5):
            m.beam("stone_grey", (p[0], f + y, p[1]), (q[0], f + y + 6.0, q[1]), 0.8)
    # The crossing tower and the spire of 1897, with the gilded archangel.
    church("stone_cream", -6.0, 6.0, -6.0, 6.0, f + 14.0, f + 31.0)
    church("stone_grey", -6.4, 6.4, -6.4, 6.4, f + 31.0, f + 32.2)
    church("stone_cream", -5.4, 5.4, -5.4, 5.4, f + 32.2, f + 40.0)
    church("stone_grey", -5.8, 5.8, -5.8, 5.8, f + 40.0, f + 41.0)
    here = msm_in(ch, 0.0, 0.0)
    for r, y0, y1, w, along in ((6.0, 24.5, 29.5, 1.3, (0.2, 0.4, 0.6, 0.8)), (5.4, 33.4, 39.0, 1.5, (0.2, 0.5, 0.8))):
        square = msm_rect(ch, -r, r, -r, r)
        for a, b in zip(square, square[1:] + square[:1]):
            msm_windows(m, "window", a, b, here, along, w, f + y0, f + y1)
    x0, z0 = msm_pt(*here)
    for su in (-1, 1):
        for sv in (-1, 1):
            x, z = msm_pt(*msm_in(ch, su * 5.0, sv * 5.0))
            m.frustum("stone_grey", x, z, 0.9, 0.0, f + 41.0, f + 48.0, seg=4)
    rings = [(f + 41.0, 5.4), (f + 48.0, 2.9), (f + 56.0, 1.9), (f + 65.0, 1.1), (f + 72.0, 0.55)]
    for (ya, ra), (yb, rb) in zip(rings, rings[1:]):
        m.frustum("lead_grey", x0, z0, ra, rb, ya, yb, seg=8)
    for u, v in ((5.0, 0.0), (-5.0, 0.0), (0.0, 5.0), (0.0, -5.0)):
        x, z = msm_pt(*msm_in(ch, u * 0.82, v * 0.82))
        m.frustum("lead_grey", x, z, 1.7, 0.0, f + 41.0, f + 47.0, seg=4)
    m.frustum("gold", x0, z0, 0.75, 0.45, f + 71.8, MSM_TOP - 1.6, seg=6)
    m.ellipsoid("gold", x0, MSM_TOP - 1.3, z0, 0.45, 0.5, 0.45, seg=6, rings=4)
    a, b = msm_pt(*msm_in(ch, 0.0, 1.6)), msm_pt(*msm_in(ch, 0.0, -1.6))
    m.beam("gold", (a[0], MSM_TOP - 0.9, a[1]), (x0, MSM_TOP - 2.8, z0), 0.6)
    m.beam("gold", (b[0], MSM_TOP - 0.9, b[1]), (x0, MSM_TOP - 2.8, z0), 0.6)
    a = msm_pt(*msm_in(ch, 0.0, 0.8))
    m.box("gold", a[0] - 0.12, a[0] + 0.12, MSM_TOP - 2.4, MSM_TOP, a[1] - 0.12, a[1] + 0.12)


MSM_LIFT = 0.35          # the village's own ground over the rock's


def msm_house(m, plan, storeys, k):
    """A house on the slope: walls down into the ground, a steep slate roof, a chimney, windows to its long sides."""
    grounds = [msm_ground(*p) for p in plan]
    low, mean = min(grounds), math.fsum(grounds) / 4
    y = mean + 1.0 + 2.8 * storeys + (k % 3) * 0.45
    a, b, c, d = plan
    if math.dist(a, b) + math.dist(c, d) < math.dist(b, c) + math.dist(d, a):
        a, b, c, d = b, c, d, a
    span = (math.dist(b, c) + math.dist(d, a)) / 2
    wall = ("stone_cream", "stone_grey", "granite_grey", "stone_cream", "stone_grey")[k % 5]
    msm_prism(m, wall, plan, max(0.0, low - 4.0), y)
    # A wide block carries two roofs side by side.
    parts = [(a, b, c, d)]
    if span > 11.0:
        p, q = ((a[0] + d[0]) / 2, (a[1] + d[1]) / 2), ((b[0] + c[0]) / 2, (b[1] + c[1]) / 2)
        parts, span = [(a, b, q, p), (p, q, c, d)], span / 2
    rise = min(6.5, 0.58 * span)
    for part in parts:
        msm_gable(m, "slate_roof", list(part), y, rise, over=0.15)
    ce = (math.fsum(p[0] for p in plan) / 4, math.fsum(p[1] for p in plan) / 4)
    if storeys > 1:
        e, n = (a[0] + parts[0][3][0]) / 2, (a[1] + parts[0][3][1]) / 2
        r = math.hypot(ce[0] - e, ce[1] - n)
        x, z = msm_pt(e + 1.0 * (ce[0] - e) / r, n + 1.0 * (ce[1] - n) / r)
        m.cbox("stone_grey", x, z, 1.1, 1.1, y + rise * 0.3, y + rise + 1.3)
    for p, q in ((a, b), (b, c), (c, d), (d, a)):
        ln = math.dist(p, q)
        count = int(ln / 3.2)
        if count:
            for s in range(storeys):
                sill = y - 2.2 - 2.8 * s
                if sill > max(msm_ground(*p), msm_ground(*q)) + MSM_LIFT + 0.4:
                    msm_windows(m, "window", p, q, ce, [(i + 0.5) / count for i in range(count)], 0.95, sill, sill + 1.4)


def msm_tower(m, e, n, r, top, roof=None):
    """A rampart tower: a round of masonry with its parapet standing out on corbels."""
    msm_round(m, "stone_cream", e, n, r * 1.04, r, 0.0, top - 1.4)
    msm_round(m, "stone_grey", e, n, r, r + 0.5, top - 1.9, top - 1.3)
    msm_round(m, "stone_cream", e, n, r + 0.5, r + 0.5, top - 1.3, top + 0.9)
    if roof:
        msm_round(m, "slate_roof", e, n, r + 0.7, 0.0, top + 0.9, top + 0.9 + roof)
    else:
        msm_round(m, "stone_dark", e, n, r - 0.5, r - 0.5, top + 0.85, top + 0.95)


def msm_village(m):
    def ground(e, n, up):
        if msm_nearest(MSM_STREET, e, n)[1] < 6.5 or (n < -62 and e < 0) or n < -92:
            return "stone_grey"
        return "grass" if up > 0.55 else "granite_grey"

    msm_terrain(m, ground, zone=MSM_VILLAGE_ZONE, lift=MSM_LIFT)
    for line in MSM_RAMPARTS:
        msm_wall(m, "stone_cream", line, 2.4, band=1.0)
    for e, n, r, top, roof in ((71.0, 92.0, 6.1, 34.0, None), (130.6, 27.0, 5.7, 15.0, None), (134.6, -18.6, 6.8, 9.5, None),
                               (113.2, -78.0, 7.2, 13.0, None), (61.4, -104.5, 4.6, 12.5, 6.5), (48.6, -110.6, 4.2, 13.5, None),
                               (-113.6, -49.0, 9.4, 15.0, None), (-70.6, -96.2, 3.2, 8.0, None)):
        msm_tower(m, e, n, r, top, roof)
    msm_round(m, "stone_cream", -113.6, -49.0, 1.5, 1.4, 15.0, 19.0, seg=8)               # the old light on the Tour Gabriel
    msm_round(m, "slate_roof", -113.6, -49.0, 1.8, 0.0, 19.0, 21.5, seg=8)
    for e, n, y in ((39.6, 80.8, 38.0), (-34.6, -83.8, 27.0)):                            # the watch turrets on the wall
        msm_round(m, "stone_cream", e, n, 1.5, 1.5, y - 3.0, y + 2.8, seg=8)
        msm_round(m, "slate_roof", e, n, 1.8, 0.0, y + 2.8, y + 5.6, seg=8)
    boucle = [(115.3, 54.9), (123.7, 61.7), (137.0, 61.4), (137.0, 48.5), (129.3, 40.9)]
    msm_prism(m, "stone_cream", boucle, 0.0, 13.0)
    rim = [(e, n, 13.0) for e, n in boucle]
    msm_wall(m, "stone_cream", rim, 1.0, band=1.0)
    # The gatehouse of the Porte du Roy: the town hall over the arch, and the guards' house of the outer gate.
    gate = [(45.6, -107.9), (53.0, -105.4), (50.3, -97.4), (42.7, -99.4)]
    msm_prism(m, "stone_grey", gate, 0.0, 18.0)
    msm_gable(m, "slate_roof", gate, 18.0, 6.5)
    middle = (47.9, -102.5)
    msm_windows(m, "door", gate[3], gate[0], middle, (0.5,), 3.4, 4.0, 9.5)
    msm_windows(m, "door", gate[1], gate[2], middle, (0.5,), 3.4, 6.0, 10.5)
    for a, b in ((gate[0], gate[1]), (gate[3], gate[0]), (gate[1], gate[2])):
        msm_windows(m, "window", a, b, middle, (0.25, 0.75), 1.0, 13.0, 15.5)
    msm_prism(m, "stone_cream", [(-4.6, -108.4), (0.8, -108.6), (0.6, -101.4), (-4.4, -101.4)], 0.0, 11.0)
    msm_gable(m, "slate_roof", [(-4.6, -108.4), (0.8, -108.6), (0.6, -101.4), (-4.4, -101.4)], 11.0, 4.0)
    for k, h in enumerate(MSM_HOUSES):
        msm_house(m, [(h[1], h[2]), (h[3], h[4]), (h[5], h[6]), (h[7], h[8])], h[0], k)
    # The Fanils: the barracks of 1828 on the south-west quay.
    msm_house(m, [(-93.4, -73.5), (-86.5, -82.5), (-79.5, -76.0), (-87.5, -69.0)], 2, 0)
    msm_house(m, [(-86.5, -82.5), (-68.5, -95.0), (-61.5, -87.0), (-79.5, -76.0)], 2, 3)
    # The parish church of Saint-Pierre: nave, aisle, choir and a tower with a saddle roof.
    base = msm_ground(94.0, 16.0)
    for plan, y, rise in (([(82.2, 14.0), (104.0, 11.5), (105.0, 18.0), (83.2, 21.5)], base + 9.0, 5.5),
                          ([(85.4, 8.4), (98.6, 6.8), (99.4, 12.0), (86.0, 13.6)], base + 6.0, 3.6),
                          ([(84.6, 21.2), (94.6, 19.6), (95.4, 25.0), (85.6, 26.6)], base + 6.0, 3.6)):
        msm_prism(m, "granite_grey", plan, base - 9.0, y)
        msm_gable(m, "slate_roof", plan, y, rise)
        middle = (math.fsum(p[0] for p in plan) / 4, math.fsum(p[1] for p in plan) / 4)
        msm_windows(m, "window", plan[0], plan[1], middle, (0.2, 0.4, 0.6, 0.8), 1.0, y - 4.0, y - 1.2)
    tower = [(87.0, 13.4), (92.0, 12.8), (92.6, 17.8), (87.6, 18.4)]
    msm_prism(m, "granite_grey", tower, base, base + 17.0)
    msm_gable(m, "slate_roof", tower, base + 17.0, 4.0)
    # Trees in the gardens above the houses.
    k = 0
    for e, n in ((55, 62), (62, 56), (70, 50), (74, 42), (68, 34), (74, 27), (60, -30), (54, -20), (57, -8), (62, -14), (48, -44), (38, -52), (30, -58), (20, -62),
                 (8, -58), (-4, -56), (-14, -64), (-22, -72), (2, -70), (14, -72), (40, -66), (50, -60), (34, -92), (8, -90), (-52, -70), (-68, -58), (-78, -56), (-88, -52)):
        if msm_nearest(MSM_STREET, e, n)[1] > 5.0:
            msm_tree(m, e, n, k, lift=MSM_LIFT)
            k += 1


def msm_place(build, light_id):
    """Where a piece's origin stands, its shift taken as the game's metres, so that the two pieces fit."""
    return game_origin(MSM_OSM, origin_at(build, light_id, MSM_OSM[0], MSM_OSM[1], MSM_HEADING, finish_build=True))


MSM_LAT, MSM_LON = msm_place(msm_abbey, MSM_ID)
MSM_VILLAGE_LAT, MSM_VILLAGE_LON = msm_place(msm_village, MSM_VILLAGE_ID)


@landmark(
    MSM_ID, "Abbey of Mont-Saint-Michel",
    "The Benedictine abbey on the granite rock of Mont-Saint-Michel, about 80 m high, bare to the west and wooded to the north, in the bay between Normandy and Brittany: a "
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
    "The village on the slopes of Mont-Saint-Michel, its slate-roofed houses close along the Grande Rue on the south and east sides, and the "
    "ramparts round their foot with their towers and the Porte du Roy, the gate towards the mainland. Open day and night.",
    "Le Mont-Saint-Michel",
    dict(latitude=MSM_VILLAGE_LAT, longitude=MSM_VILLAGE_LON, heading_deg=MSM_HEADING, osm="way/41667871"),
    storeys=3, jobs=170, basement_levels=0, depth_m=6.0)
def mont_saint_michel_village(m):
    msm_village(m)
    finish(m, MSM_VILLAGE_ID)


EXTRA[MSM_ID] = attraction("landmark", 5000, 9.5, 18, 14, 90, True, points=250)
EXTRA[MSM_VILLAGE_ID] = attraction("landmark", 7000, None, None, None, 120, True, points=120)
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
