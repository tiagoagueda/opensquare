#!/usr/bin/env python3
"""Generates the base game's landmarks of Brazil.

    python3 Tools/assets/landmarks_br.py [--list]

core.landmarks-br: unique landmarks that stand for real structures in Brazil, each placeable once per map ([landmark] unique)
and carrying its real-world position ([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md,
"Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the list (entries 133, 134, 135, 140 and 141). Built as
landmarks_north_europe.py is (its helpers are copied here, not imported, so the two packs stay independent); the models are
original and stylised, true to the scale of the figures below, never traced from drawings or photographs.

Sources: OpenStreetMap (the OSM API, read on 8 December 2026; the stadium and the theatre on 23 December) for the geometry (every position, heading, outline and length) and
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
  chainage 191 and 416 m of the last stretch). The road's level is that of the longitudinal section in Informes de la Construcción
  304 (1978), whose stations are carried to this line by the piers it numbers: 24.80 m from the elevado da Av. Rio de Janeiro to
  Km 10+019.20 (chainage 5 011), 2.5 per cent up towards 75.82 m at Km 12+060 (the middle of the main span), 2.5 per cent down to
  24.80 m at Km 14+100.80 (chainage 9 082, on the island of Mocanguê), 24.80 m to Km 14+931 over the Niterói channel (chainage 628
  of the last stretch) and 1.5 per cent down from there, so 13.1 m where the model ends on the island of Caju; vertical curves of
  350 m, and of 700 m over the steel spans. The road is so at 71.4 m at its highest (Wikidata gives 72 m, engenharia360.com 70 m).
  At the Rio end the section has the road come down west of the level elevado, about 125 m from the model's end, towards the
  ramps, at some 2.2 per cent: 22 m at the end, where it meets the elevated ramps of the Caju interchange (OSM ways 428599646 and
  337180062, bridge=yes, layer 2). The steel girder is 12.92 m deep over the two middle piers and 7.42 m at mid-span (the
  article's cross section), and as deep as the concrete one at its ends (the section): 64 m to its underside at mid-span and 60 m
  in the middle of the side spans. Estimated: the deck's width (26 m: the two carriageways 12.6 m apart; the article has 25.90 m),
  the lane width (3 m), the level at the Rio end (scaled from the section) and its curve (100 m), the concrete girders' depth (5
  m; 2.2 m on the shore at Rio). The piers over the water are pairs of hollow rectangular shafts (engenharia360.com and
  photographs on Wikimedia Commons, among them "Construção da Ponte Rio-Niterói.tif" and "Ponte Rio-Niterói 01.jpg"), one under
  each box girder and as wide, 6.86 m, on one block. Their length along the road grows downwards: from 3.2 m to 6.9 m on the steel
  spans' piers (scaled from the article's drawing, heads at 56.44 m, block of 28.7 by 17.9 m with its top at 2.5 m), and by 2 cm a
  metre on each face on the others, scaled from "Ponte Rio-Niterói, RJ 2024 23.jpg", where the spans are 80 m; their blocks (25 by
  10.7 m) are scaled from the photographs too. The piers on land are taken as the same pairs, their blocks in the ground. The
  piers' places (read 26 December 2026): OSM maps each pier in the bay (ways with bridge:support, 1364417206 to 1364420460): every
  80 m from chainage 1 865 m (the drawings' P39), then 90 and 115 m to the first steel pier, 111 and 91 m after the last one and
  every 80 m again, and every 80 m over the Niterói channel. The drawings (Informes de la Construcción 304, 1978) agree: 80 m, and
  61.70 m from P38 to the end of the "elevado da Av. Rio de Janeiro", the viaduct on the shore at Rio, whose simply supported
  spans are 32 m (engenharia360.com; its joints show every 32 m on aerial pictures, from chainage 308 to 1 718 m). OSM has the
  port's avenue (way 879992084) under the middle of that viaduct, so its supports are drawn as two columns under one crosshead;
  their sizes and the piers on land that OSM does not map are estimated. Built in ten pieces joined end to end along the middle
  line, as the Oresund Bridge is in landmarks_north_europe.py (see "Bridges in pieces" there): the main piece is the three steel
  spans. Unlike there, the sections stand square to the line, so the pieces meet without a gap in the curves.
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
- Estádio do Maracanã, Rio de Janeiro (Wikidata Q155174, opened 1950, no height; OSM relation 4587734, capacity 78 838). OSM: the
  bowl (relation 5588917) is an ellipse 319.2 by 284 m, its long axis on a bearing of 30.9 degrees, with a pitch of 104.9 by 68 m
  (way 1361281074); its four stands (relations 5597035 to 5597038, height 32 m) end at an inner edge of 158.6 by 115 m. The front
  is the west side (heading 300.9), that of the west stand and of Access A (relation 5588896), across the pitch: which side is the
  front is an estimate. The 32 m are taken as the roof's top. The roof of 2013 is kept a plain ring: about 298 by 260 m outside
  (Detail magazine; schlaich bergermann partner give 295 by 258 m), a pleated white membrane on one compression ring and inner
  tension rings, as its engineers publish it. Estimated or stylised: the rim's height (24.5 m), the ring's opening (165 by 124 m), its
  levels, the 60 ribs and bays, the two rings of seats and their mosaic of colours, the gates. Not built: the ramps (OSM's Rampa
  A to F) and the bridges to the stations. Symmetric but for the seats' colours; drawn in real axes and mirrored like the rest.
  Two stages (read 25 December 2026). The first, maracana-stadium-1950: finished on 16 June 1950 (Structurae; Wikipedia: the first
  match that day), two rings of bare concrete stands, the upper one over the lower, and a flat concrete roof cantilevered nearly 30 m
  over the upper ring only (Detail magazine; Structurae); its capacity was put at 155 000 to over 200 000 (Wikipedia; the lowest
  taken). Today's: the stands inside were pulled down for one bowl under the membrane (Wikipedia, Designing Buildings), used from a
  test on 27 April 2013 (Rio Times), opened with Brazil against England on 2 June 2013 (Around the Rings; Wikipedia has 30 May),
  for 1.14 thousand million reais (stadiumdb.com). The outer ring of ribs and galleries was kept. The seats put in and the terraces
  closed between 2000 and 2007 are left out: nothing changed in its shape. Estimated in the first stage: the rakes and the levels of
  the two rings, the roof's levels (28 m at the rim, 30 m at its edge), the pitch (110 by 75 m) and the moat round it, the lamps.
- Teatro Amazonas, Manaus (Wikidata Q1434444, 1896, no height; OSM way 794449274, no height either). The OSM outline is 30.3 m wide
  and 62 m long on an axis bearing 93 degrees, with a porch 17.6 m wide that reaches 6.9 m further east, towards the Largo de São
  Sebastião: the front, so the heading is 93. OSM: fee=yes, open Tuesday to Saturday 09:00-17:00, Sunday and Monday 09:00-14:00.
  Estimated: every height (the terrace 3.6 m, the cornice 17.6 m, the dome's top 36 m; none is published that we found), the dome's
  place on the axis and its size (19 m across). Stylised: the bays, the columns, the pattern of the dome's glazed tiles, the steps.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from landmark_kit import GAME_SCALE, Kit, coord, game_origin, graded, lerp_table, rows, stretch  # noqa: E402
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
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def landmark(id, name, description, real_name, location, structure=None, storeys=1, jobs=0, basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=None, structure=structure))
        return fn
    return wrap


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


def attraction(capacity, open_h, close_h, ticket, stay, outdoor, kind="landmark"):
    """The [attraction] table; hours or a ticket of None are left out (not known)."""
    hours = [] if open_h is None else [f"open = {open_h}", f"close = {close_h}", 'days = "daily"']
    return "\n".join([
        "[attraction]",
        f'kind = "{kind}"',
        'points = "auto"',
        f"capacity = {capacity}",
    ] + hours + ([] if ticket is None else [f"ticket = {ticket}"]) + [
        f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}",
        "",
    ])


# ---- places on the globe ------------------------------------------------------------------------------------------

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

def deckbox(m, mat, x0, x1, za, ya0, ya1, zb, yb0, yb1):
    """A box between two cross sections: at za from ya0 to ya1, at zb from yb0 to yb1 (a girder on a grade)."""
    p = [(x0, ya0, za), (x1, ya0, za), (x1, yb0, zb), (x0, yb0, zb),
         (x0, ya1, za), (x1, ya1, za), (x1, yb1, zb), (x0, yb1, zb)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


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
        mid = ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2)
        heading = round(bearing(p0, p1), 2)      # as the asset keeps it: the line's offsets are from the axis it stands on
        h = math.radians(heading)
        fw, rt = (math.sin(h), math.cos(h)), (math.cos(h), -math.sin(h))
        length = 2 * distance(mid, p1)
        pts = [p0] + [p for p, c in zip(self.pts, self.cum) if s0 < c < s1] + [p1]
        table = []
        for p in pts:
            e, n = offset(mid, p)
            table.append((e * fw[0] + n * fw[1], e * rt[0] + n * rt[1]))
        return mid, heading, length, table


    def turn(self, s, heading, reach=40.0):
        """How far the line at s, taken over this reach to both sides, bears to the right of a heading, in radians."""
        d = bearing(self.at(s - reach), self.at(s + reach)) - heading
        return math.radians((d + 180.0) % 360.0 - 180.0)


def bend(m, f, light_id, turn=None):
    """Shears a model sideways: x -> x + f(z), its lights with it. With turn(z), its cross sections also stand square to the line."""
    for pos, _, _ in m.parts.values():
        if turn is None:
            pos[:] = [(round(x + f(z), 4), y, z) for x, y, z in pos]
        else:
            pos[:] = [(round(x * math.cos(turn(z)) + f(z), 4), y, round(z - x * math.sin(turn(z)), 4)) for x, y, z in pos]
    pts = LIGHTS.get(light_id, [])
    pts[:] = [(k, round(x + f(z), 2) + 0.0, y, z) for k, x, y, z in pts]


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure, square=False):
    """One piece of a bridge: drawn about the chord's middle by build_real(m), bent, mirrored and recentred. square: its cross
    sections stand square to the line, not to the chord, so that two pieces that meet in a curve share the section between them."""
    mid, heading, length, table = align.frame(s0, s1)
    turn = None
    if square:
        turn = lambda z: align.turn((s0 + s1) / 2 + z, heading)
        h, reach = math.radians(heading), 20.0          # the line goes on past the ends, under the far half of the last piers
        for s in (s0 - reach, s1 + reach):
            if 0.0 <= s <= align.length:
                e, n = offset(mid, align.at(s))
                table.append((e * math.sin(h) + n * math.cos(h), e * math.cos(h) - n * math.sin(h)))
        table.sort()
    # drawn as long as the line is, from s0 to s1, and stood between the two ends of its chord: on a bend the chord is shorter
    chord = length / (s1 - s0)
    f = lambda z: lerp_table(table, z * chord) * GAME_SCALE

    def full(m):
        build_real(m)
        bend(m, f, pid, turn)
        stretch(m, LIGHTS.get(pid, []), chord * GAME_SCALE)
        finish(m, pid)

    lat, lon = game_origin(mid, origin_at(full, pid, mid[0], mid[1], heading))
    sx, sz = SHIFTS[pid]

    def at(x, z):
        if turn is not None:
            a = turn(z)
            return (-(x * math.cos(a) + f(z)) - sx + 0.0, (z - x * math.sin(a)) * chord * GAME_SCALE - sz)
        return (-(x + f(z)) - sx + 0.0, z * chord * GAME_SCALE - sz)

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
RN_STEEL_DEPTH = (7.424, 12.924)                # the steel girder at mid-span and over the two middle piers
RN_CONCRETE_DEPTH = 5.0                         # estimate; the steel girder's ends are as deep
RN_BOXES = (3.17, 10.03)                        # the two box girders, off the middle: 6.86 m wide each
RN_SHORE_DEPTH = 2.2                            # estimate: the beams of the 32 m spans on the shore at Rio
RN_HALF = 13.0                                  # estimate: the carriageways 12.6 m apart
# The road's level where its grades meet, and the lengths of the vertical curves there (see the docstring).
RN_ROAD_A = [(0.0, 22.05, 0.0), (125.0, 24.8, 100.0), (5011.0, 24.8, 350.0), (7048.0, 75.82, 700.0), (9082.1, 24.8, 350.0), (9500.0, 24.8, 0.0)]
RN_ROAD_B = [(0.0, 24.8, 0.0), (627.7, 24.8, 350.0), (RN_LINE_B.length, 13.12, 0.0)]
RN_SHAFT_TOP = 3.2                              # a pier's shafts along the road at their heads (the main piers' drawing, scaled)
RN_BATTER = (0.02, 0.0343)                      # how much each face leans out per metre down: the 80 m spans' piers, the steel spans'
RN_BEARING = (0.3, 1.26)                        # from the shafts' heads to the girder: the 80 m spans' (estimate), the steel spans'
RN_BLOCK = ((25.0, 10.7), (28.7, 17.9))         # the blocks the pairs stand on, across and along
RN_BLOCK_TOP = 2.5                              # above the sea
RN_COLUMN_X, RN_COLUMN = 7.5, 1.0               # estimate: the shore's columns, off the middle and half their side
RN_SHORE_END = 1718.0                           # where the viaduct on the shore at Rio meets the first span of the bridge over the bay


def rn_row(t0, t1, n):
    """n equal spans from t0 to t1: the piers' chainages."""
    return [t0 + (t1 - t0) * k / n for k in range(n + 1)]


# The piers' chainages (see the docstring): the shore's every 32 m, P38, the bay's from P39 to P97, P98 and the first steel pier.
RN_SHORE = [0.0] + rn_row(20.4, RN_SHORE_END, 53)
RN_WEST = RN_SHORE + [1785.2] + rn_row(1865.1, 6491.4, 58) + [6581.1, RN_STEEL[0]]
RN_EAST = [RN_STEEL[3], 7508.9] + rn_row(7600.4, 8957.5, 17) + [9037.3, RN_LINE_A.length]
RN_CHANNEL = [0.0, 23.2, 103.0] + rn_row(182.8, 1219.9, 13) + [1299.7, 1379.5, RN_LINE_B.length]
RN_WEST_CUTS = (0, 50, 58, 63, 69, 93, len(RN_WEST) - 1)   # the Rio approach's pieces, by pier: short ones in the curve (at most 12.5 degrees of bend)
RN_B_CUT = 14                                   # the channel stretch in two pieces, at this pier


def rn_steel_depth(t):
    """The steel girder's depth: growing evenly from its ends to the two middle piers, curved between them (the section)."""
    mid, half = (RN_STEEL[1] + RN_STEEL[2]) / 2, (RN_STEEL[2] - RN_STEEL[1]) / 2
    d, (low, high) = abs(t - mid), RN_STEEL_DEPTH
    if d <= half:
        return low + (high - low) * (d / half) ** 3
    return high + (RN_CONCRETE_DEPTH - high) * (d - half) / (RN_STEEL[3] - RN_STEEL[2])


def rn_stations(ta, tb, steel):
    """A span's stations: its piers, and about every 20 m and the middle in a steel one, whose road and girder curve."""
    n = 2 * int(round((tb - ta) / 40.0)) if steel else 1
    return [ta + (tb - ta) * k / n for k in range(n + 1)]


def rn_girder(m, road, ta, tb, tm, da, db, mat):
    """A stretch of deck: the road slab with its cantilevers, the boxes under it (da and db deep), the parapets and the median barrier."""
    za, zb = ta - tm, tb - tm
    ya, yb = road(ta), road(tb)
    deckbox(m, "asphalt", -RN_HALF, RN_HALF, za, ya - 0.6, ya, zb, yb - 0.6, yb)
    webs = [(x - 0.8, x + 0.8) for x in (-9.0, -3.0, 3.0, 9.0)] if da == RN_SHORE_DEPTH else [(-RN_BOXES[1], -RN_BOXES[0]), RN_BOXES]
    for x0, x1 in webs:
        deckbox(m, mat, x0, x1, za, ya - da, ya - 0.6, zb, yb - db, yb - 0.6)
    deckbox(m, "concrete_light", -0.3, 0.3, za, ya, ya + 0.9, zb, yb, yb + 0.9)
    for s in (-1, 1):
        x0, x1 = sorted((s * (RN_HALF - 0.35), s * RN_HALF))
        deckbox(m, "concrete_light", x0, x1, za, ya, ya + 1.0, zb, yb, yb + 1.0)


def rn_pier_at(line_road, t):
    """A pier of the bridge over the bay: whether it is one of the steel spans' four, the girder's underside and its shafts' heads."""
    big = line_road is rn_road_a and any(abs(t - p) < 1.0 for p in RN_STEEL)
    under = line_road(t) - (rn_steel_depth(t) if big else RN_CONCRETE_DEPTH)
    return big, under, under - RN_BEARING[big]


def rn_shaft_half(big, head, y):
    """Half a shaft's length along the road at the level y: it grows evenly downwards."""
    return RN_SHAFT_TOP / 2 + RN_BATTER[big] * (head - y)


def rn_on_land(line_road, t):
    """Whether this pier stands on land, its block in the ground: P38 at Rio and those on the islands of Mocanguê and Caju."""
    return t < 1800.0 or t > 9000.0 if line_road is rn_road_a else t < 150.0 or t > 1310.0


def rn_pier(m, line_road, t, tm):
    """Two hollow shafts, each as wide as the box girder it carries and longer at its foot, on one block at the water."""
    z = t - tm
    big, under, head = rn_pier_at(line_road, t)
    foot, (x0, x1) = rn_shaft_half(big, head, -6.0), RN_BOXES
    for s in (-1, 1):
        cx, w = s * (x0 + x1) / 2, x1 - x0
        m.taper("concrete", w, w, -6.0, head, z - foot, z + foot, z - RN_SHAFT_TOP / 2, z + RN_SHAFT_TOP / 2, cx)
        for x in (cx - w / 2 + 1.1, cx + w / 2 - 1.1):
            m.box("concrete_dark", x - 0.8, x + 0.8, head, under, z - 0.8, z + 0.8)      # the bearings
    if not rn_on_land(line_road, t):
        across, along = RN_BLOCK[big]
        m.box("concrete_dark", -across / 2, across / 2, -6.0, RN_BLOCK_TOP, z - along / 2, z + along / 2)


def rn_shore_support(m, road, t, tm):
    """A support of the viaduct on the shore: two columns under one crosshead, the port's avenue between them."""
    z = t - tm
    y1 = road(t) - RN_SHORE_DEPTH
    for x in (-RN_COLUMN_X, RN_COLUMN_X):
        m.box("concrete", x - RN_COLUMN, x + RN_COLUMN, -6.0, y1 - 1.5, z - RN_COLUMN, z + RN_COLUMN)
    m.box("concrete_dark", -10.5, 10.5, y1 - 1.5, y1, z - RN_COLUMN - 0.2, z + RN_COLUMN + 0.2)


def rn_lamp(m, pid, road, t, tm):
    z = t - tm
    y = road(t) + 0.9
    m.box("steel", -0.12, 0.12, y, y + 11.0, z - 0.12, z + 0.12)
    m.box("light_warm", -1.6, 1.6, y + 11.0, y + 11.4, z - 0.3, z + 0.3)
    lamp_light(pid, 0.0, y + 11.2, z)


def rn_on_shore(line_road, t):
    """Whether this support is one of the viaduct on the shore at Rio."""
    return line_road is rn_road_a and t < RN_SHORE_END + 1.0


def rn_build(pid, line_road, t0, t1, piers, lit):
    def build(m):
        tm = (t0 + t1) / 2
        for ta, tb in zip(piers, piers[1:]):
            steel = ta >= RN_STEEL[0] - 1.0 and tb <= RN_STEEL[3] + 1.0 and line_road is rn_road_a
            depth = rn_steel_depth if steel else lambda t, on=rn_on_shore(line_road, tb): RN_SHORE_DEPTH if on else RN_CONCRETE_DEPTH
            ts = rn_stations(ta, tb, steel)
            for t, u in zip(ts, ts[1:]):
                rn_girder(m, line_road, t, u, tm, depth(t), depth(u), "paint_grey" if steel else "concrete")
        for t in piers:
            if rn_on_shore(line_road, t):
                rn_shore_support(m, line_road, t, tm)
                continue
            rn_pier(m, line_road, t, tm)
        if lit:
            for k, (ta, tb) in enumerate(zip(piers, piers[1:])):
                if k % 2 == 0 or not rn_on_shore(line_road, tb):      # on the shore's short spans every other one
                    rn_lamp(m, pid, line_road, (ta + tb) / 2, tm)
    return build


def rn_road_a(t):
    return graded(RN_ROAD_A, t)


def rn_road_b(t):
    return graded(RN_ROAD_B, t)


def rn_tables(line_road, t0, t1, piers, at):
    tm = (t0 + t1) / 2
    solids, deck = [], []
    for t in piers:
        if rn_on_shore(line_road, t):
            depth = RN_SHORE_DEPTH if t < RN_SHORE_END - 1.0 else RN_CONCRETE_DEPTH      # the last one holds the bay's girder too
            for x in (-RN_COLUMN_X, RN_COLUMN_X):
                solids.append((x, t - tm, RN_COLUMN, RN_COLUMN, line_road(t) - RN_SHORE_DEPTH - 1.5))
            deck.append((t - tm, line_road(t) - depth))
            continue
        big, under, head = rn_pier_at(line_road, t)
        for s in (-1, 1):
            solids.append((s * (RN_BOXES[0] + RN_BOXES[1]) / 2, t - tm, (RN_BOXES[1] - RN_BOXES[0]) / 2,
                           rn_shaft_half(big, head, 0.0 if rn_on_land(line_road, t) else RN_BLOCK_TOP), head))
        deck.append((t - tm, under))
    ts, steel = list(piers), line_road is rn_road_a and t0 == RN_STEEL[0]
    if steel:
        ts = [t0] + [t for a, b in zip(piers, piers[1:]) for t in rn_stations(a, b, True)[1:]]
        deck = [(t - tm, line_road(t) - rn_steel_depth(t)) for t in ts]
    decks = [("road", ['network = "road"', 'preset = "core.trunk-road"', "lanes = [4, 4]", "lane_width_m = 3.0", "speed_kmh = 80"],
              [(0.0, line_road(t), t - tm) for t in ts])]
    return bridge_tables(at, solids, deck, RN_HALF, (RN_STEEL_DEPTH[1] if steel else RN_CONCRETE_DEPTH) + 1.5, decks)


def rn_register():
    west, east, chan, cuts = RN_WEST, RN_EAST, RN_CHANNEL, RN_WEST_CUTS
    pieces = []
    for k in range(len(cuts) - 1):
        ps = west[cuts[k]:cuts[k + 1] + 1]
        osm = "way/1064954353" if k == 0 else "way/5082900"
        pieces.append((f"{RN_ID}-rio-{k + 1}", f"Rio-Niterói Bridge, Rio approach {k + 1}", RN_LINE_A, rn_road_a, ps, osm, True,
                       f"a concrete viaduct of {ps[-1] - ps[0]:.0f} m " + (
                           "along the port on the shore, on pairs of columns 32 m apart" if k == 0
                           else "from the shore, on pairs of columns 32 m apart, out over the bay, on piers 80 m apart" if k == 1
                           else "on piers 80 m apart")))
    pieces.append((RN_ID, "Rio-Niterói Bridge, navigation spans", RN_LINE_A, rn_road_a, list(RN_STEEL), "way/37312440", True,
                   "the three steel spans over the shipping channel, 200, 300 and 200 m, the road 71 m above the sea at its highest "
                   "and 63 m of clearance under the main span"))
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
            dict(road_speed_kmh=80, datum="sea"), square=True)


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


# ---- walls and openings --------------------------------------------------------------------------------------------

def plate(m, mat, side, at, pts, proud=0.12, back=0.02):
    """A convex outline of (u, y) points standing on a wall that faces `side` ('+z', '-z', '+x' or '-x') in the plane `at`;
    u runs along x on the z walls and along z on the x walls."""
    s = 1.0 if side[0] == "+" else -1.0
    a, b = at - s * back, at + s * proud
    if side[1] == "z":
        p = [(u, y, a) for u, y in pts] + [(u, y, b) for u, y in pts]
    else:
        p = [(a, y, u) for u, y in pts] + [(b, y, u) for u, y in pts]
    n = len(pts)
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def slab(m, mat, side, at, u0, u1, y0, y1, proud=0.12):
    """A rectangle on a wall (see plate)."""
    plate(m, mat, side, at, [(u0, y0), (u1, y0), (u1, y1), (u0, y1)], proud)


def arch(c, w, y0, y1, pointed=False, n=6):
    """The outline of an arched opening w wide about c, its sill at y0 and its crown at y1: a round or a pointed head."""
    if pointed:
        ys = y1 - w * math.sqrt(3) / 2
        right = [(c - w / 2 + w * math.cos(math.pi / 3 * k / 3), ys + w * math.sin(math.pi / 3 * k / 3)) for k in range(4)]
        head = right + [(2 * c - x, y) for x, y in reversed(right[:-1])]
    else:
        ys = y1 - w / 2
        head = [(c + w / 2 * math.cos(math.pi * k / n), ys + w / 2 * math.sin(math.pi * k / n)) for k in range(n + 1)]
    return [(c - w / 2, y0), (c + w / 2, y0)] + head


def opening(m, side, at, c, w, y0, y1, pointed=False, mat="window", trim=None, edge=0.35):
    """An arched window or door, on a wider surround of `trim`."""
    if trim:
        plate(m, trim, side, at, arch(c, w + 2 * edge, y0 - 0.02, y1 + edge, pointed), 0.12)
    plate(m, mat, side, at, arch(c, w, y0, y1, pointed), 0.2 if trim else 0.12)


def middles(u0, u1, n):
    """The middles of n equal bays between u0 and u1."""
    return [u0 + (u1 - u0) * (k + 0.5) / n for k in range(n)]


def square_spire(m, mat, x, z, half0, half1, y0, y1):
    """A pyramid or a tapering square stage with its sides on the axes."""
    m.frustum(mat, x, z, half0 * math.sqrt(2), half1 * math.sqrt(2), y0, y1, seg=4)


# =============================================================================
# Estádio do Maracanã, Rio de Janeiro (1950; the roof of 2013 a plain ring), and as it opened in 1950
# =============================================================================

MAR_ID = "maracana-stadium"
MAR_1950 = "maracana-stadium-1950"
MAR_LAT, MAR_LON, MAR_HEADING = -22.9121558, -43.2301777, 300.9    # the bowl's middle (OSM); the front, the west side, across the pitch
MAR_RIM = (159.6, 142.0)                       # half the bowl's OSM outline, along the pitch (x) and across it (z)
MAR_INNER = (79.3, 57.5)                       # half the stands' inner edge (OSM)
MAR_TOP = 32.0                                 # OSM: the stands' height, taken as the roof's top
MAR_PITCH = (105.0, 68.0)                      # OSM: 104.9 by 68.0 m
MAR_PITCH_1950 = (110.0, 75.0)                 # estimate
MAR_BAYS = 60                                  # stylised
MAR_RIM_Y = 24.5                               # estimate: the concrete rim
MAR_ROOF_1950 = (-0.004, 0.385)                # the concrete roof's edges: nearly 30 m beyond its supports (Detail, Structurae)
MAR_TOP_1950 = 30.0                            # estimate
MAR_ROOF_OUT, MAR_ROOF_MID, MAR_ROOF_IN = 0.135, 0.55, 0.96     # the ring roof's edges, from the rim (0) to the inner edge (1)


def mar_pt(k, s, y):
    """A point of the bowl at bay k (0 to MAR_BAYS, from the right side), s from the rim (0) to the stands' inner edge (1)."""
    a = 2 * math.pi * k / MAR_BAYS
    rx = MAR_RIM[0] + (MAR_INNER[0] - MAR_RIM[0]) * s
    rz = MAR_RIM[1] + (MAR_INNER[1] - MAR_RIM[1]) * s
    return (rx * math.cos(a), y, rz * math.sin(a))


def mar_strip(m, mat, k0, k1, s0, y0, s1, y1, out, up, dy=(0.0, 0.0, 0.0, 0.0)):
    """The skin of one bay between the ellipses (s0, y0) and (s1, y1), in two triangles facing `out` (outwards) and `up`.
    dy lifts its four corners: (s0, k0), (s0, k1), (s1, k0), (s1, k1)."""
    a, b = mar_pt(k0, s0, y0 + dy[0]), mar_pt(k1, s0, y0 + dy[1])
    c, d = mar_pt(k0, s1, y1 + dy[2]), mar_pt(k1, s1, y1 + dy[3])
    ang = 2 * math.pi * (k0 + k1) / 2 / MAR_BAYS
    way = (out * math.cos(ang) * 50.0, up * 50.0, out * math.sin(ang) * 50.0)
    for tri in ((a, b, d), (a, d, c)):
        mid = tuple(math.fsum(p[i] for p in tri) / 3 for i in range(3))
        m.face(mat, tri, (mid[0] - way[0], mid[1] - way[1], mid[2] - way[2]))


def mar_rib(m, mat, k, pts, half):
    """An upright rib at k: a convex outline of (s, y) points, 2 * half thick along the bowl."""
    a = 2 * math.pi * k / MAR_BAYS
    tx, tz = -math.sin(a) * half, math.cos(a) * half
    p = [mar_pt(k, s, y) for s, y in pts]
    p = [(x - tx, y, z - tz) for x, y, z in p] + [(x + tx, y, z + tz) for x, y, z in p]
    n = len(pts)
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)])


def mar_pitch(m, first=False):
    if first:                                                              # a dark moat round a wider field
        m.frustum("concrete_dark", 0.0, 0.0, MAR_INNER[0] + 1.0, MAR_INNER[0] + 1.0, -0.6, 0.05, seg=60, rz0=MAR_INNER[1] + 1.0, rz1=MAR_INNER[1] + 1.0)
        m.frustum("grass", 0.0, 0.0, MAR_INNER[0] - 2.4, MAR_INNER[0] - 2.4, 0.0, 0.12, seg=60, rz0=MAR_INNER[1] - 2.4, rz1=MAR_INNER[1] - 2.4)
    else:
        m.frustum("concrete", 0.0, 0.0, MAR_INNER[0] + 1.0, MAR_INNER[0] + 1.0, -0.6, 0.05, seg=60, rz0=MAR_INNER[1] + 1.0, rz1=MAR_INNER[1] + 1.0)
        m.cbox("grass", 0.0, 0.0, 114.0, 76.0, 0.05, 0.12)
    lx, lz = (v / 2 for v in (MAR_PITCH_1950 if first else MAR_PITCH))
    for k in range(14):                                                    # the mown stripes
        if k % 2:
            m.box("leaf_light", -lx + 2 * lx * k / 14, -lx + 2 * lx * (k + 1) / 14, 0.12, 0.16, -lz, lz)
    t, y0, y1 = 0.15, 0.12, 0.2
    for s in (-1, 1):
        m.box("paint_white", -lx, lx, y0, y1, s * lz - t, s * lz + t)
        m.box("paint_white", s * lx - t, s * lx + t, y0, y1 + 0.01, -lz, lz)
        for depth, half in ((16.5, 20.15), (5.5, 9.15)):                   # the penalty and the goal areas
            m.box("paint_white", s * (lx - depth) - t, s * (lx - depth) + t, y0, y1 + 0.01, -half, half)
            for zz in (-half, half):
                x0, x1 = sorted((s * lx, s * (lx - depth)))
                m.box("paint_white", x0, x1, y0, y1, zz - t, zz + t)
        for zz in (-3.66, 3.66):                                           # the goals
            m.cbox("paint_white", s * lx, zz, 0.3, 0.3, y1, 2.6)
        m.box("paint_white", s * lx - 0.15, s * lx + 0.15, 2.44, 2.74, -3.66, 3.66)
    m.box("paint_white", -t, t, y0, y1, -lz, lz)
    ring = [(9.15 * math.cos(math.pi * k / 12), 9.15 * math.sin(math.pi * k / 12)) for k in range(25)]
    for (xa, za), (xb, zb) in zip(ring, ring[1:]):
        m.beam("paint_white", (xa, 0.11, za), (xb, 0.11, zb), 0.22)


def mar_stands_1950(m, k, k1):
    """One bay of the first stadium inside its rim: the low ring of stands, the high one that hangs over it, and the flat
    concrete roof on its cantilevered beams over the high one."""
    for (s0, y0, s1, y1), count in (((1.0, 1.2, 0.60, 6.6), 5), ((0.64, 10.6, 0.015, MAR_RIM_Y - 1.2), 9)):
        for r in range(count):
            fa, fb = r / count, (r + 1) / count
            for h in range(2):
                mat = "concrete_light" if r % 2 else "concrete"
                if k % 5 == 0 and h == 0:
                    mat = "concrete_dark"                                  # the stairs
                mar_strip(m, mat, k + h / 2, k + (h + 1) / 2, s0 + (s1 - s0) * fa, y0 + (y1 - y0) * fa,
                          s0 + (s1 - s0) * fb, y0 + (y1 - y0) * fb, -0.4, 1)
    mar_strip(m, "concrete_light", k, k1, 1.0, 0.0, 1.0, 1.2, -1, 0)
    mar_strip(m, "concrete_dark", k, k1, 0.60, 6.6, 0.60, 9.6, -1, 0)      # the shade under the high ring
    mar_strip(m, "concrete", k, k1, 0.64, 9.6, 0.52, 9.6, 0, -1)
    mar_strip(m, "concrete_light", k, k1, 0.64, 9.6, 0.64, 11.4, -1, 0)    # its parapet
    mar_strip(m, "concrete_light", k, k1, 0.64, 11.4, 0.62, 11.4, 0, 1)
    mar_strip(m, "concrete_light", k, k1, 0.62, 11.4, 0.62, 10.8, 1, 0)
    # the roof: a post on the rim, the beam it holds, thin at its tip, and the slab over the beams
    out, tip = MAR_ROOF_1950
    mar_rib(m, "concrete", k, [(0.02, MAR_RIM_Y - 1.0), (0.05, MAR_RIM_Y - 1.0), (0.05, 27.0), (0.02, 27.0)], 0.45)
    mar_rib(m, "concrete_light", k, [(out, 27.1), (0.03, 25.6), (0.06, 25.6), (tip, 29.2), (tip, 29.6), (out, 27.5)], 0.4)
    mar_strip(m, "concrete_light", k, k1, out, 28.0, tip, MAR_TOP_1950, 0, 1)
    mar_strip(m, "concrete", k, k1, out, 27.5, tip, MAR_TOP_1950 - 0.45, 0, -1)
    mar_strip(m, "concrete_light", k, k1, out, 27.0, out, 28.0, 1, 0)
    mar_strip(m, "concrete_light", k, k1, out, 27.0, out + 0.006, 27.0, 0, -1)
    mar_strip(m, "concrete_light", k, k1, out + 0.006, 27.0, out + 0.006, 27.6, -1, 0)
    mar_strip(m, "concrete_light", k, k1, tip, MAR_TOP_1950 - 0.45, tip, MAR_TOP_1950, -1, 0)
    # the seams of the slab, over the beams
    mar_rib(m, "concrete", k, [(out + 0.004, 27.9), (tip - 0.004, MAR_TOP_1950 - 0.1), (tip - 0.004, MAR_TOP_1950 + 0.12), (out + 0.004, 28.12)], 0.22)
    if k % 4 == 2:
        x, y, z = mar_pt(k, tip - 0.02, MAR_TOP_1950 - 1.6)
        m.cbox("light_warm", x, z, 1.6, 1.6, y - 0.3, y + 0.5)
        lamp_light(MAR_1950, x, y, z)


def maracana_real(m, first=False):
    """x along the pitch (its right towards bearing 30.9), z across it to the west side. first: as it opened in 1950, with two
    rings of stands and the concrete roof."""
    mar_pitch(m, first)
    seats = ("sign_yellow", "blue_paint", "sign_white", "blue_paint", "sign_yellow", "sign_white", "blue_paint")
    rows_ = 7
    for k in range(MAR_BAYS):
        k1 = k + 1
        # the outside: a wall of dark galleries behind the ribs, two floors' edges, the rim over them
        mar_strip(m, "concrete_dark", k, k1, 0.105, -0.6, 0.105, 17.0, 1, 0)
        for y in (5.6, 11.4):
            mar_strip(m, "concrete_light", k, k1, 0.07, y, 0.07, y + 1.3, 1, 0)
            mar_strip(m, "concrete_light", k, k1, 0.07, y + 1.3, 0.105, y + 1.3, 0, 1)
            mar_strip(m, "concrete", k, k1, 0.07, y, 0.105, y, 0, -1)
        mar_strip(m, "concrete", k, k1, 0.105, 17.0, 0.0, 19.0, 0, -1)
        mar_strip(m, "concrete_light", k, k1, 0.0, 19.0, 0.0, MAR_RIM_Y, 1, 0)
        mar_strip(m, "concrete_light", k, k1, 0.0, MAR_RIM_Y, 0.015, MAR_RIM_Y, 0, 1)
        mar_strip(m, "concrete", k, k1, 0.015, MAR_RIM_Y, 0.015, MAR_RIM_Y - 1.2, -1, 0)
        # the stands: a lower and an upper ring of seats, a walk and a wall between them
        for (s0, y0, s1, y1), shift in () if first else (((1.0, 1.7, 0.56, 11.6), 0), ((0.53, 14.2, 0.015, MAR_RIM_Y - 1.2), 3)):
            for r in range(rows_):
                fa, fb = r / rows_, (r + 1) / rows_
                for h in range(2):                                         # half a bay at a time, a mosaic of colours
                    mat = seats[((2 * k + h) * 3 + r * 2 + shift) % 7]
                    if (shift and r >= rows_ - 2) or (k % 5 == 0 and h == 0 and r % 3 == 1):
                        mat = "concrete"                                   # the rim's walk outside the roof, and the stairs
                    mar_strip(m, mat, k + h / 2, k + (h + 1) / 2, s0 + (s1 - s0) * fa, y0 + (y1 - y0) * fa,
                              s0 + (s1 - s0) * fb, y0 + (y1 - y0) * fb, -0.4, 1)
        if first:
            mar_stands_1950(m, k, k1)
        else:
            mar_strip(m, "concrete_light", k, k1, 1.0, 0.0, 1.0, 1.7, -1, 0)
            mar_strip(m, "concrete_light", k, k1, 0.56, 11.6, 0.53, 11.6, 0, 1)
            mar_strip(m, "concrete_dark", k, k1, 0.53, 11.6, 0.53, 14.2, -1, 0)
        # the ribs: a column that spreads into an arm out to the rim
        mar_rib(m, "concrete_light", k, [(0.055, -0.6), (0.105, -0.6), (0.105, 13.0), (0.055, 13.0)], 0.6)
        mar_rib(m, "concrete_light", k, [(0.055, 13.0), (0.105, 13.0), (0.105, 17.4), (0.004, 19.3), (0.004, 17.9)], 0.6)
        if first:
            continue
        # the roof's compression ring on its posts
        mar_rib(m, "paint_white", k, [(0.15, 20.4), (0.12, 20.4), (0.12, 26.4), (0.15, 26.4)], 0.35)
    # The ring roof: a pleated white membrane from the compression ring up to its crown and down to the tension ring.
    out_y, mid_y, in_y, pleat = 27.2, MAR_TOP - 0.7, 29.6, 0.7
    half = 0 if first else 2 * MAR_BAYS
    for j in range(half):
        k, k1 = j / 2, (j + 1) / 2
        a, b = (pleat, 0.0) if j % 2 == 0 else (0.0, pleat)
        for s0, y0, s1, y1, d0, d1 in ((MAR_ROOF_OUT, out_y, MAR_ROOF_MID, mid_y, 0.0, 1.0), (MAR_ROOF_MID, mid_y, MAR_ROOF_IN, in_y, 1.0, 0.5)):
            dy = (a * d0, b * d0, a * d1, b * d1)
            mar_strip(m, "paint_white", k, k1, s0, y0, s1, y1, 0, 1, dy)
            mar_strip(m, "concrete_light", k, k1, s0, y0 - 0.15, s1, y1 - 0.15, 0, -1, dy)
    for k in range(0 if first else MAR_BAYS):
        for s, y, t in ((MAR_ROOF_OUT, out_y - 0.4, 1.3), (MAR_ROOF_IN, in_y - 0.1, 1.0), (MAR_ROOF_MID, 26.4, 0.6)):
            m.beam("paint_silver" if s != MAR_ROOF_OUT else "paint_white", mar_pt(k, s, y), mar_pt(k + 1, s, y), t)
        m.beam("steel", mar_pt(k, MAR_ROOF_OUT, out_y - 0.6), mar_pt(k, MAR_ROOF_MID, 26.4), 0.25)      # the lower cables
        m.beam("steel", mar_pt(k, MAR_ROOF_MID, 26.4), mar_pt(k, MAR_ROOF_IN, in_y - 0.3), 0.25)
        m.beam("steel", mar_pt(k, MAR_ROOF_MID, 26.4), mar_pt(k, MAR_ROOF_MID, mid_y), 0.4)            # the flying struts
        if k % 4 == 2:                                                      # floodlights on the inner ring
            x, y, z = mar_pt(k, MAR_ROOF_IN, in_y - 1.2)
            m.cbox("light_warm", x, z, 2.4, 2.4, y - 0.4, y + 0.6)
            lamp_light(MAR_ID, x, y, z)
    # The gates to the four stands, on the axes, with the main one on the west side (the front).
    for sx, sz, w in ((0, 1, 26.0), (0, -1, 26.0), (1, 0, 20.0), (-1, 0, 20.0)):
        r = (MAR_RIM[1] if sz else MAR_RIM[0]) - 4.0
        side = ("+" if sx + sz > 0 else "-") + ("z" if sz else "x")
        a0, a1 = sorted(((sx + sz) * (r - 7.0), (sx + sz) * r))
        if sz:
            m.box("concrete_light", -w / 2, w / 2, -0.6, 8.6, a0, a1)
        else:
            m.box("concrete_light", a0, a1, -0.6, 8.6, -w / 2, w / 2)
        for c in middles(-w / 2 + 1.0, w / 2 - 1.0, 5):
            slab(m, "window", side, (sx + sz) * r, c - 1.5, c + 1.5, 0.0, 5.0)
        slab(m, "blue_paint", side, (sx + sz) * r, -w / 2 + 1.0, w / 2 - 1.0, 5.8, 7.8)


def maracana_build(m):
    maracana_real(m)
    finish(m, MAR_ID)


MAR_LAT2, MAR_LON2 = origin_at(maracana_build, MAR_ID, MAR_LAT, MAR_LON, MAR_HEADING)


@landmark(
    MAR_ID, "Maracanã Stadium",
    "Rio de Janeiro's great football stadium, opened in 1950 for that year's World Cup, whose deciding match it held, and again "
    "the scene of the final in 2014 and of the ceremonies of the 2016 Olympic Games: an oval concrete bowl 319 by 284 m on a "
    "ring of ribs, 78 838 seats in blue, yellow and white, and since 2013 a light white ring roof over all of them, open above "
    "the pitch.",
    "Maracana Stadium",
    dict(latitude=MAR_LAT2, longitude=MAR_LON2, heading_deg=MAR_HEADING, osm="relation/4587734"),
    storeys=5, jobs=300, basement_levels=0, depth_m=6.0)
def maracana(m):
    maracana_build(m)


EXTRA[MAR_ID] = attraction(78838, None, None, None, 150, True, kind="venue")    # OSM's capacity; the stay is an estimate


def maracana_1950_build(m):
    maracana_real(m, first=True)
    finish(m, MAR_1950)


MAR_LAT3, MAR_LON3 = origin_at(maracana_1950_build, MAR_1950, MAR_LAT, MAR_LON, MAR_HEADING)


@landmark(
    MAR_1950, "Maracanã Stadium (1950)",
    "Rio de Janeiro's great football stadium as it opened in June 1950 for that year's World Cup: an oval concrete bowl 319 by 284 m "
    "on a ring of ribs, two rings of bare concrete stands, the high one hanging over the low one, and a flat concrete roof that "
    "reaches out nearly 30 m over the high ring alone.",
    "Maracana Stadium (1950)",
    dict(latitude=MAR_LAT3, longitude=MAR_LON3, heading_deg=MAR_HEADING, osm="relation/4587734"),
    storeys=5, jobs=300, basement_levels=0, depth_m=6.0)
def maracana_1950(m):
    maracana_1950_build(m)


EXTRA[MAR_1950] = attraction(155000, None, None, None, 150, True, kind="venue")    # the lowest of the figures given (Wikipedia)
PACK["stages"] = {MAR_ID: {
    "upgrade": 360,                            # 1.14 thousand million reais, 2013 (stadiumdb.com)
    "earlier": [{"id": MAR_1950, "pieces": [MAR_1950], "since": "1950-06", "price": 330}]}}      # estimate


# =============================================================================
# Teatro Amazonas, Manaus (1896)
# =============================================================================

TA_ID = "teatro-amazonas"
TA_LAT, TA_LON, TA_HEADING = -3.1302724, -60.0233331, 93.0     # a point on the axis of the OSM outline; the front to the Largo de São Sebastião
TA_HALF, TA_BACK, TA_FRONT, TA_PORCH = 15.3, -42.4, 19.6, 26.5  # the OSM outline: half the width, the back, the front, the porch
TA_PORCH_HALF = 8.8                                            # OSM
TA_BASE, TA_FLOOR2, TA_CORNICE = 3.6, 10.6, 17.6               # estimates
TA_DOME_Z, TA_DOME_R, TA_TOP = -7.0, 9.6, 36.0                 # estimates
TA_TILES = ("green_paint", "sign_yellow", "blue_paint", "sign_green")


def ta_dome(m):
    """The tiled dome: 32 gores between yellow ribs, green with a diamond of blue in each of the eight panels, on a low drum."""
    z, r = TA_DOME_Z, TA_DOME_R
    m.cbox("render_pink", 0.0, z, 2 * r + 2.0, 2 * r + 2.0, TA_CORNICE, 20.6)
    m.cbox("trim_white", 0.0, z, 2 * r + 2.8, 2 * r + 2.8, 20.6, 21.2)
    m.frustum("render_pink", 0.0, z, r + 0.2, r + 0.2, 21.2, 23.6, seg=32)
    for k in range(16):
        a = 2 * math.pi * k / 16
        x0, z0 = (r + 0.2) * math.cos(a), z + (r + 0.2) * math.sin(a)
        m.beam("trim_white", (x0, 21.2, z0), (x0, 23.6, z0), 0.6)
    m.frustum("trim_white", 0.0, z, r + 0.7, r + 0.7, 23.6, 24.2, seg=32)
    seg, rings, y0, rise = 32, 8, 24.2, 8.6

    def at(i, j):
        phi = math.pi / 2 * j / rings
        # a dome a little pointed at its top, ending under the lantern
        rr = 1.3 + (r - 1.3) * math.cos(phi) ** 0.85 if j < rings else 1.3
        a = 2 * math.pi * i / seg
        return (rr * math.cos(a), y0 + rise * math.sin(phi), z + rr * math.sin(a))

    for i in range(seg):
        for j in range(rings):
            p = i % 4
            if p == 0:
                mat = "sign_yellow"
            elif j == 0:
                mat = "awning_red" if p == 2 else "blue_paint"
            elif (p == 2 and 2 <= j <= 5) or (p in (1, 3) and j in (3, 4)):
                mat = "blue_paint" if (p, j) not in ((2, 3), (2, 4)) else "sign_yellow"
            else:
                mat = "sign_green" if (i // 4 + j) % 2 else "green_paint"
            pts = [at(i, j), at(i + 1, j), at(i + 1, j + 1), at(i, j + 1)]
            m.face(mat, pts, (0.0, y0 - 2.0, z))
    y = y0 + rise
    m.frustum("trim_white", 0.0, z, 1.7, 1.7, y - 0.2, y + 0.2, seg=8)
    m.frustum("window", 0.0, z, 1.0, 1.0, y + 0.2, y + 1.5, seg=8)
    m.frustum("sign_yellow", 0.0, z, 1.5, 0.15, y + 1.5, y + 2.4, seg=8)
    m.cbox("steel", 0.0, z, 0.16, 0.16, y + 2.4, TA_TOP)


def ta_real(m):
    w = TA_HALF
    # The terrace the theatre stands on (the ground floor's rusticated walls), with its balustrade.
    m.box("concrete_light", -w, w, -1.0, TA_BASE, TA_BACK, TA_FRONT)
    m.box("trim_white", -w - 0.2, w + 0.2, TA_BASE - 0.4, TA_BASE, TA_BACK - 0.2, TA_FRONT + 0.2)
    # The body, set back behind the side galleries.
    b, zb, zf = w - 3.4, TA_BACK + 0.6, TA_FRONT - 0.8
    m.box("render_pink", -b, b, TA_BASE, TA_CORNICE, zb, zf)
    zs = middles(TA_BACK + 1.4, TA_FRONT - 1.4, 13)
    pitch = zs[1] - zs[0]
    for s in (-1, 1):
        side = "+x" if s > 0 else "-x"
        for zc in zs:                                                      # the doors of both floors
            opening(m, side, s * b, zc, 1.7, TA_BASE, TA_BASE + 4.8, mat="door", trim="trim_white", edge=0.3)
            opening(m, side, s * b, zc, 1.6, TA_FLOOR2 + 0.8, TA_FLOOR2 + 4.9, trim="trim_white", edge=0.3)
        for k in range(14):                                                # the gallery's columns
            zc = zs[0] - pitch / 2 + pitch * k
            m.frustum("trim_white", s * (w - 0.6), zc, 0.36, 0.3, TA_BASE + 0.5, TA_FLOOR2 - 1.0, seg=8)
            m.cbox("trim_white", s * (w - 0.6), zc, 0.9, 0.9, TA_BASE, TA_BASE + 0.5)
            m.cbox("trim_white", s * (w - 0.6), zc, 0.9, 0.9, TA_FLOOR2 - 1.0, TA_FLOOR2 - 0.6)
        x0, x1 = sorted((s * (b - 0.05), s * w))
        m.box("render_pink", x0, x1, TA_FLOOR2 - 0.6, TA_FLOOR2 + 0.2, TA_BACK + 0.6, TA_FRONT - 0.8)   # the gallery's terrace roof
        x0, x1 = sorted((s * (w - 0.35), s * (w + 0.1)))
        m.box("trim_white", x0, x1, TA_FLOOR2 + 0.2, TA_FLOOR2 + 1.2, TA_BACK + 0.6, TA_FRONT - 0.8)
    m.box("trim_white", -b - 0.6, b + 0.6, TA_CORNICE - 0.7, TA_CORNICE, zb - 0.4, zf + 0.4)
    for s in (-1, 1):
        x0, x1 = sorted((s * (b - 0.2), s * (b + 0.2)))
        m.box("trim_white", x0, x1, TA_CORNICE, TA_CORNICE + 1.0, zb, zf)
    # The front: two floors of round arches between columns, wider than the body, and the curved gable in the middle.
    f = TA_FRONT
    m.box("render_pink", -w + 0.6, w - 0.6, TA_BASE, TA_CORNICE - 0.7, f - 5.0, f - 0.4)
    m.box("trim_white", -w + 0.1, w - 0.1, TA_CORNICE - 0.7, TA_CORNICE, f - 5.5, f + 0.1)
    m.box("trim_white", -w + 0.4, w - 0.4, TA_FLOOR2 - 0.4, TA_FLOOR2 + 0.2, f - 5.0, f)
    m.box("trim_white", -w + 0.6, w - 0.6, TA_CORNICE, TA_CORNICE + 1.0, f - 0.8, f - 0.4)
    for s in (-1, 1):
        for c in (s * 11.8,):
            opening(m, "+z", f - 0.4, c, 2.2, TA_BASE, TA_BASE + 5.2, mat="door", trim="trim_white")
            opening(m, "+z", f - 0.4, c, 2.2, TA_FLOOR2 + 1.0, TA_FLOOR2 + 5.4, trim="trim_white")
        for c in (s * 9.4, s * 14.1):
            for y0, y1 in ((TA_BASE, TA_FLOOR2 - 0.4), (TA_FLOOR2 + 0.2, TA_CORNICE - 0.7)):
                m.box("trim_white", c - 0.35, c + 0.35, y0, y1, f - 0.6, f)
    # The porch: three arches below, a columned loggia above, its pediment.
    h, p = TA_PORCH_HALF, TA_PORCH
    m.box("concrete_light", -h, h, -1.0, TA_BASE, f, p)
    m.box("render_pink", -h, h, TA_BASE, TA_FLOOR2 - 0.4, f - 0.5, p - 0.4)
    m.box("trim_white", -h - 0.2, h + 0.2, TA_FLOOR2 - 0.4, TA_FLOOR2 + 0.2, f - 0.5, p)
    for c in (-5.6, 0.0, 5.6):
        opening(m, "+z", p - 0.4, c, 3.2, TA_BASE, TA_BASE + 5.4, mat="door", trim="trim_white")
        opening(m, "+z", f - 0.4, c, 3.0, TA_FLOOR2 + 0.2, TA_FLOOR2 + 5.4, trim="trim_white")
    for s in (-1, 1):
        opening(m, "+x" if s > 0 else "-x", s * h, (f + p) / 2, 2.8, TA_BASE, TA_BASE + 5.2, mat="door", trim="trim_white")
    for c in (-8.2, -3.4, -2.2, 2.2, 3.4, 8.2):
        m.frustum("trim_white", c, p - 0.9, 0.42, 0.36, TA_FLOOR2 + 0.2, TA_CORNICE - 0.7, seg=8)
        m.box("trim_white", c - 0.35, c + 0.35, TA_BASE, TA_FLOOR2 - 0.4, p - 0.5, p - 0.1)
    for c in middles(-h, h, 3):
        m.box("trim_white", c - 2.0, c + 2.0, TA_FLOOR2 + 0.2, TA_FLOOR2 + 1.2, p - 0.7, p - 0.5)
    m.box("render_pink", -h, h, TA_CORNICE - 0.7, TA_CORNICE + 0.1, f - 0.6, p - 0.3)
    m.box("trim_white", -h - 0.3, h + 0.3, TA_CORNICE + 0.1, TA_CORNICE + 0.6, f - 1.0, p)
    top = [(-h, TA_CORNICE + 0.6), (h, TA_CORNICE + 0.6), (h, TA_CORNICE + 1.6), (6.0, TA_CORNICE + 2.6), (3.4, TA_CORNICE + 4.4),
           (0.0, TA_CORNICE + 5.2), (-3.4, TA_CORNICE + 4.4), (-6.0, TA_CORNICE + 2.6), (-h, TA_CORNICE + 1.6)]
    plate(m, "trim_white", "+z", p - 1.6, top, 1.2)
    plate(m, "render_pink", "+z", p - 0.4, [(x * 0.86, TA_CORNICE + 0.9 + (y - TA_CORNICE - 0.6) * 0.8) for x, y in top], 0.1)
    m.ellipsoid("trim_white", 0.0, TA_CORNICE + 2.7, p - 0.3, 1.1, 1.4, 0.25, seg=10, rings=6)
    # The steps up to the porch, and one flight at each side of the terrace's front.
    for k in range(6):
        y = TA_BASE * (6 - k) / 6
        m.box("paving", -h + 0.6, h - 0.6, -1.0, y - 0.01, p + 0.45 * k - 0.05, p + 0.45 * (k + 1))
        for s in (-1, 1):
            x0, x1 = sorted((s * (h + 0.8), s * (w - 0.8)))
            m.box("paving", x0, x1, -1.0, y - 0.01, f + 0.45 * k - 0.05, f + 0.45 * (k + 1))
    # The roofs: terracotta over the foyer and the stage house behind the dome.
    m.gable_roof("terracotta", -b + 0.2, b - 0.2, TA_DOME_Z + TA_DOME_R + 1.0, zf - 0.2, TA_CORNICE, 2.8, along="z", hip=3.0)
    zs1 = TA_DOME_Z - TA_DOME_R - 1.0
    m.box("render_pink", -b + 1.0, b - 1.0, TA_CORNICE, 21.4, zb + 1.0, zs1)
    m.box("trim_white", -b + 0.7, b - 0.7, 21.4, 21.9, zb + 0.7, zs1)
    m.gable_roof("terracotta", -b + 0.8, b - 0.8, zb + 0.8, zs1, 21.9, 3.6, along="z", hip=4.0)
    for s in (-1, 1):
        for zc in middles(zb + 1.0, zs1, 5):
            slab(m, "window", "+x" if s > 0 else "-x", s * (b - 1.0), zc - 0.7, zc + 0.7, 18.4, 20.4)
    # The back wall.
    for c in middles(-b, b, 5):
        opening(m, "-z", zb, c, 1.7, TA_BASE, TA_BASE + 4.8, mat="door", trim="trim_white", edge=0.3)
        opening(m, "-z", zb, c, 1.6, TA_FLOOR2 + 0.8, TA_FLOOR2 + 4.9, trim="trim_white", edge=0.3)
    ta_dome(m)


def ta_build(m):
    ta_real(m)
    finish(m, TA_ID)


TA_LAT2, TA_LON2 = origin_at(ta_build, TA_ID, TA_LAT, TA_LON, TA_HEADING)


@landmark(
    TA_ID, "Amazon Theatre",
    "The opera house of Manaus, in the middle of the Amazon rainforest, opened in 1896 with the wealth of the rubber boom: pink "
    "walls and white columns on a high terrace, and a dome of glazed tiles in the green, yellow and blue of Brazil's flag, "
    "brought from Alsace with much else of the building. It looks east over the Largo de São Sebastião.",
    "Amazon Theatre",
    dict(latitude=TA_LAT2, longitude=TA_LON2, heading_deg=TA_HEADING, osm="way/794449274"),
    storeys=3, jobs=80, basement_levels=0, depth_m=4.0)
def teatro_amazonas(m):
    ta_build(m)


# OSM: Tuesday to Saturday 09:00-17:00, Sunday and Monday 09:00-14:00 (the longer days taken); fee=yes with no price. Capacity and
# stay are estimates.
EXTRA[TA_ID] = attraction(700, 9, 17, None, 60, False)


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
