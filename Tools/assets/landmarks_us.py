#!/usr/bin/env python3
"""Generates the base game's landmarks of the United States.

    python3 Tools/assets/landmarks_us.py [--list]

core.landmarks-us: unique landmarks that stand for real structures in the United States, each placeable once per map
([landmark] unique) and carrying its real-world position ([location]), so a map made from that place puts it where it
stands. See docs/ASSETS.md, "Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the
backlog (entries 113 to 115, 119, 120, 124, 125, 332 and 333). One pack for the country, one generator, built as
landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below, never
traced from drawings or photographs.

Figures and where they come from: Wikidata (read through the query service on 8 December 2026) and OpenStreetMap (the
objects named below, read with the OpenStreetMap API on 8 December 2026); entries 115, 119, 124 and 125 were read on
23 December 2026. Nothing here is from memory. A figure marked "estimated" is in no source; structural detail (how many
struts, hangers, bents, terraces) is stylised.

- Golden Gate Bridge, San Francisco (1937; Wikidata Q44440): 8 981 ft (2 737 m) long, a main span of 1 280 m, towers
  746 ft (227.4 m) high, 90 ft (27.4 m) wide. OSM: the outline of the suspension bridge (way 370672707 in relation
  21407754, 1 960 m by 28.8 m, its long axis on 354.72 degrees) and the ways on the bridge, from the Presidio to Marin:
  the US 101 motorway, three lanes each way (ways 537838948 and 595194543 and their continuations, lanes=3, 45 mph) from
  end to end; the East Sidewalk (highway=cycleway, foot and bicycle designated: a shared path) and the West Sidewalk
  (highway=cycleway, bicycle designated, foot=no: cycles only), each from end to end, 12 m either side of the axis. The
  road's level above the sea from the ele tags of 23 nodes on the carriageways (62.7 m at the south end of the Fort Point
  arch, 81.3 m at mid-span, 69.8 m 860 m north of it). The towers from their OSM parts (man_made=tower, bridge:support=pier):
  the legs 27.4 m apart centre to centre, stepping in at 21, 74, 123, 162 and 195 m to 225 m (their footprints are
  the parts' outlines), portal struts at 26, 52, 121, 161, 193 and 223 m, standing on bases 42 by 20 m and 13 m high;
  the south tower 643.4 m south of the outline's middle and the north tower 639.6 m north of it (a main span of 1 283 m,
  against Wikidata's 1 280). The mid-channel fog signals (seamark nodes 2113145744 and the sirens 10028077650 to 652)
  are 5 m south of the middle, the middle of the two towers. The pylons S1 and S2 at the ends of the Fort Point arch
  (way 1560010166, 115 m between them), N1 and N2 at the north anchorage (way 1560010149, 980 to 1 090 m north of the
  middle) and the south anchorage (way 1560010167) are OSM bridge:support ways. The model is the bridge itself, from
  pylon S2 to the north end of the north anchorage (2 191 m, where OSM's ways are cut), along the middle of the two
  carriageways, and south of pylon S2, beyond the end of its deck, the south anchorage (to 1 204.5 m south of the
  middle): two blocks 150 ft (45.7 m) long and 60 ft (18.3 m) wide, one for each cable, at its rear, and the housing over
  the cables, which reach the blocks falling at 16 degrees 31 minutes (the Chief Engineer's final report of 1937). Estimated:
  its tops (48 m the housing, 44 m the blocks). Its approaches are not built: the viaduct from the Presidio over the south
  anchorage (curving, 199 m) and the one curving west to Vista Point (290 m) will be built in the game by snapping
  ordinary viaducts to the deck's ends (#925). The East Sidewalk is a path deck core.shared-path (OSM: foot and
  bicycle designated), the West Sidewalk core.cycle-track (bicycle designated, foot=no). Estimated: the road's level
  beyond the ele nodes (a 2.9 per cent fall south of the arch and 2.2 per cent north of the last node, the grades
  between the nodes there), the stiffening
  truss's depth (7.6 m), the cables' sag (to 2.5 m over the road at mid-span) and the side spans' (12 m), the
  pylons' height (14 m over the road), the roadway's width (19.2 m) and the sidewalks' (0.2 m over it), the arch's
  springing (20 m above the sea). Heights from Wikidata (the towers' 227.4 m; OSM tags none), lengths from OSM.
  Colour: the relation's colour tag, #f04a00 (paint_orange). Drawn in real-world axes and mirrored for the game.
- Brooklyn Bridge, New York (1883; Wikidata Q125006): 5 989 ft (1 825 m) long with its approaches, a main span of 486.3 m,
  towers 84 m, 25.9 m wide. OSM: the outline of the suspension bridge (way 375157262, 1 053 m by 28.5 m, its long axis
  on 136.33 degrees, height=41), the two towers (ways 317352708 and 1255363983, bridge:support=pylon, 16.7 by
  42.8 m, height 82.9 m: Wikidata's 84 m is taken), 244.2 m and 242.1 m either side of the outline's middle, and the
  masonry under the ends (ways 888759002, 93 m long, height 15, and 1255363984, 64 m long, height 12). Each anchorage is
  the 40.2 m of it next to the river: a masonry block on a timber grillage of 119.5 by 132 ft (Northeastern University's
  seismic foundation investigation; the block 119 by 129 ft at its base and 104 by 117 ft on top, Roebling), and OSM's
  outlines widen at 37 and 36 m from the face, its rear corners. Behind it stands the approach's masonry, 30.4 m wide,
  cut off slanting in Brooklyn where the Brooklyn-Queens Expressway passes under the deck (ways 1255695324 and 1256342939)
  and in Manhattan before a ramp and Pearl Street; no street passes through either (read 26 December 2026). On the bridge, from
  end to end of the outline: the Brooklyn-bound roadway, three lanes (way 46177152, trunk, 30 mph), the Manhattan-bound
  roadway, two lanes (way 432550255), the two-way Brooklyn Bridge Bicycle Path on the Manhattan-bound side (way 931223087,
  highway=cycleway, foot=no) and the Brooklyn Bridge Promenade (ways 439842769, 375157261 and 439842790, footway,
  bicycle=no) on the axis, layer 4 over the roadways' 3, splitting round each tower. The model runs from the Brooklyn
  anchorage's outer end to the Manhattan one's (1 210.5 m), the line between them along the outline's axis. The road's
  level: 41 m at mid-span (the outline's height tag, read as the deck's height over the river) falling in a parabola to
  the anchorages' heights, 15 m and 12 m, at their outer ends (OSM, read as the road's level on them). Estimated: the
  promenade's height over the roads (5.5 m), the trusses' depth (5 m; four drawn), the four cables' places and sag (to
  6 m over the road at mid-span), the stays (eight a side on the outer cables), the towers' arches (roadway openings
  10 m wide, 36 m high) and the roadways' width. The approaches beyond the anchorages are not built: on the Brooklyn
  side the roadways split into ramps (to the Brooklyn-Queens Expressway and Cadman Plaza) 110 m from the anchorage and
  in Manhattan into the ramps to the FDR Drive and Park Row, so their lanes change along them; they will be built in
  the game by snapping ordinary viaducts to the deck's ends (#925). Disagreement: the towers' height, Wikidata 84 m,
  OSM 82.9 m (Wikidata's taken).
- Statue of Liberty, New York (1886; Wikidata Q9202): a statue 46 m high on a pedestal of 47 m (Wikidata), 93 m in all.
  OSM: way 32965412, the eleven-pointed star of Fort Wood the pedestal stands in (96 by 94 m), height 10, fee=no; the
  statue's direction from the viewpoint node 13306217080 at the middle of the fort (direction=150), the heading.
  Estimated: the pedestal's plan (a square 28 m at its foot, 20 m at its top) and its steps, and the statue's shape (a
  stylised robed figure with the torch raised in the right hand and the tablet in the left, a crown of seven rays),
  the floodlights, and the attraction's capacity (4 000 a day) and stay (2 hours); the owner is "state" (OSM operator,
  the National Park Service).
  The fort is not symmetric: drawn in real-world axes and mirrored for the game.
- Aloha Tower, Honolulu (1926; Wikidata Q448450): 56 m high (Wikidata, and OSM's height tag: they agree). OSM: way
  61956192 (man_made=lighthouse, historic=lighthouse, amenity=clock, tourism=attraction), a square 12.8 by 12.1 m with
  its sides on 63.44 and 153.44 degrees; the heading is the face nearest north (333.44, an interpretation: the tower is
  the same on its four faces). Estimated: the stages' heights (the shaft to 38 m, the clock stage to 44 m, the balcony
  and the glazed top stage to 48 m, the hipped roof to 53 m and the mast to 56 m), the clocks' size, the window bays,
  the colours, the attraction's hours, capacity and stay (entry taken as free; no fee or hours are tagged) and its
  owner (private). It no longer shows a light (no seamark tags): no beacon is drawn.
- 'Iolani Palace, Honolulu (1879; Wikidata Q423525): 23 m high (OSM's height tag; Wikidata gives no height, so OSM's
  is kept), three storeys (building:levels). OSM: way 67136074, 42.6 by 32.4 m with its long sides on 139.16 degrees,
  its corners stepped and a shallow projection in the middle of the south-west and north-east faces; tourism=museum,
  opening_hours Tu-Sa 09:00-16:00, fee=yes. The heading is the south-west face (229.16), one of the two with a
  projection (an interpretation; the plan is the same turned half round). Estimated: the eaves (17 m), the towers'
  side (8 m) and their places (one at each corner and one on each projecting face), the verandas, the roofs, the
  colours, the ticket (25), the capacity, the stay and the owner (private). The name keeps its ʻokina, the usual
  English form. Drawn in real-world axes and mirrored for the game.
- Hell Gate Bridge, New York (1916; Wikidata Q1035131): an arch of 310 m, 93 m high (Wikidata). OSM: the outline (way
  394608567, 357.2 m long on 134.7 degrees, start_date 1917), the two towers it ends in (ways 1016643613 and
  1016643614, 41.6 by 27.9 m and 44.3 by 27.1 m, their inner faces 302 m apart) and the tracks across it: the
  Northeast Corridor's two (ways 5700380 and 127843274: gauge 1435, electrified=contact_line, 12 500 V 60 Hz, 60 mph)
  and CSX's Fremont Industrial Track beside them (way 340283559: gauge 1435, electrified=no, 10 mph). The main model is
  the arch and its towers, from one tower's outer face to the other's; the viaducts either side are pieces of their own. From
  the engineering press: the trusses 60 ft apart, the floor 93 ft wide and a rise of 1 in 4.5 (Structure Magazine,
  structuremag.org, "Gustav Lindenthal's New York City Hell Gate Bridge"), 135 ft of clearance (Wikipedia), towers of
  76 m (Structurae; Amtrak's history says 220 ft, 67 m). OSM's tracks lie 2.3 m to one side of the outline's middle:
  the trusses are drawn about the tracks' middle, so the three run between them. Estimated: the rails' level (44.5 m),
  the trusses' depth (12 m at the crown, 42 m at the towers), the towers' openings and mouldings, the colour
  (falu_red), the overhead line's portals. Disagreements: the span, OSM 302 m between the towers' faces, Wikidata 310
  m (OSM's taken); the year, OSM 1917, Wikidata 1916.
  Its approaches (read 25 December 2026), five pieces to where the tracks reach an embankment in Queens and, in the Bronx,
  where OSM's viaduct ends (4.9 km with the arch; the whole work is 17,000 ft, Wikipedia): the lines are OSM's tracks (ways
  340283552, 5703514 and 127843299 in Queens; 5703125, 1025016754 to 1025016759, 5671149 and 127843340 the other way) and its
  outline (way 1256780010). From Wikipedia and the Structure Magazine: the Wards Island viaduct of thirty girder spans of 86 to
  93 ft on arched concrete piers up to 120 ft high; the Little Hell Gate Bridge, 1,154 ft in four inverted bowstring spans,
  its trusses 52 ft apart and 50 ft deep, on pairs of round columns 25 ft thick; the Randalls Island viaduct of 24 spans of 80
  to 87 ft; the Bronx Kill Bridge, two spans in 350 ft. Structurae: its trusses are subdivided Warrens, its end blocks of stone with
  round-arched openings (drawn as recesses). Estimated: the rails' levels away from the arch (an even grade), the ground
  (10 m elevation data), the piers' exact places (kept clear of OSM's streets, three spans of 45 to 57 m over the Grand Central
  Parkway and wide crossings), the girders' depth (2.4 m), the freight track's place across the floor. The skew of the Little
  Hell Gate's piers is left out. The first trains ran in March 1917. The fourth track, gone since, is not drawn.
- Chrysler Building, New York (1930; Wikidata Q11274): 318.9 m to the spire's tip (Wikidata, which also gives 282 m,
  the roof). OSM: the outline (way 42500770, 63.1 by 63.8 m, building:use=office) and its building parts, whose
  outlines and heights give the setbacks: 15 m in front and behind, 50, 70, 80 and 90 m on each side (ways 260904071,
  260904073, 260904113, 260904068, 260904109, 260904114, 260904074, 196647423, 260904070 and 260904069), the tower's
  corners to 185 m (ways 260904108 to 260904112), the tower to 199 m (way 196647416), the winged caps at 90 m (ways
  260904075 to 260904079), the eagles at 199 m (ways 260904091, 260914102 to 260914106, 260914108 and 260914109), and
  the crown's ten pairs of arches, 5.5 to 20.8 m wide, their tops at 227 to 272 m (from way 260904105, the lowest, to
  way 260904081) round a point to 282 m (way 260904072). The front is Lexington Avenue's (the outline's side on 299
  degrees). Estimated: the arches' springings, the number of triangular windows, the storeys' height (3.6 m), the
  window bays, the entrance, the jobs, and the attraction's capacity and stay (the lobby; no fee or hours are tagged).
  The eagles and the caps are simple figures. Disagreement: none in the height (OSM's parts stop at the 282 m of the
  roof, without the spire).
- Washington Monument, Washington (1884; Wikidata Q178114): 169.046 m high (Wikidata). OSM: way 766761337
  (man_made=obelisk, height 169.294, roof:height 16.76, 17.0 by 17.1 m, marble and granite), the glazed entrance
  pavilion on its east side (way 897141356, 9.2 by 10.7 m) and the flagpoles in a ring of 36.6 m round it (nodes
  6505011742 to 6505011769 and their neighbours; fifty are drawn, evenly spaced). The heading is the entrance's (90
  degrees). Estimated: the shaft's width at its top (10.5 m), the level where the stone changes shade (46 m), the
  paving, the pavilion's height (5 m), the flags' size, the windows and red lights in the point, the capacity and the
  stay. Entry is taken as free: OSM's charge is 1 dollar, only for tickets booked online or by telephone. Owner
  "state" (OSM operator, the National Park Service). Disagreement: the height, OSM 169.294 m, Wikidata 169.046 m
  (Wikidata's taken).
- United States Capitol, Washington (begun 1793; Wikidata Q54109): 88 m high (Wikidata). OSM: the outline (way
  66418809, 229.1 by 107.8 m, height 87.6, opening_hours Mo-Sa 08:30-16:30, tourism=attraction) and its parts: the
  middle block (way 657315658, 21.2 m), the Senate and House wings (ways 311181727 and 311181726, 24.2 m with a hipped
  roof of 3 m), the rotunda's foot (way 507459324, to 27 m), the dome's drums, shell and lantern (ways 507459322,
  507459321, 507842343, 507459320, 507459319, 507459318, 507459316 and 507459315: radii 18.9, 16.4, 14.7, 13.4, 5.3,
  3.7, 3.1 and 3.7 m, tops at 39.3, 49.4, 51.8, 67.3, 67.3, 70.2, 74.8 and 76.2 m), the statue of Freedom (way
  507832690), the two old saucer domes (ways 507459311 and 507459313), the pediment (way 507459309), the three stairs
  of the East Front (ways 1301380219 to 1301380221) and the terrace (way 904789847, 1 m). The heading is the East
  Front's (90 degrees). Estimated: the main floor's level (7 m), the storeys, the window bays, the number of columns,
  the porticoes' depth, the saucer domes' lanterns, the lamps, the jobs, the capacity and the stay; no sculpture is
  copied: Freedom is a plain figure and the pediments are empty. Disagreements: the height, OSM 87.6 m, Wikidata 88 m
  (Wikidata's taken); the plan, OSM 229.1 by 107.8 m, Wikidata 500 by 400 m, which cannot be the building (OSM's
  taken). The plan is not symmetric: drawn in real-world axes and mirrored for the game.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Mesh  # noqa: E402
from landmark_kit import GAME_PER_DEGREE, Kit, coord, lerp_table, move, rows  # noqa: E402
from track_sleepers import sleepers, sleepers_z  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml

PACK_ID = "core.landmarks-us"
PACK = dict(
    name="Landmarks of the United States",
    description="Unique landmarks of the United States at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of the United States, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
    sites={},
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R


def landmark(id, name, description, real_name, location, broadcast=None, structure=None, storeys=1, jobs=0,
             basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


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


def cuts_between(t0, t1, step, extra=()):
    """Chainages from t0 to t1 about step apart, with the extra ones inside."""
    n = max(1, int(round((t1 - t0) / step)))
    inner = sorted({round(t0 + (t1 - t0) * k / n, 3) for k in range(1, n)} | {round(t, 3) for t in extra if t0 + 1.5 < t < t1 - 1.5})
    out = [t0]
    for t in inner:
        if t - out[-1] > 1.5:
            out.append(t)
    if t1 - out[-1] <= 1.5:
        out.pop()
    return out + [t1]


# ---- bridges in pieces --------------------------------------------------------------------------------------------
# As in landmarks_north_europe.py: a bridge's alignment is a polyline of latitude and longitude points with a chainage
# s in metres along it. A piece is the stretch [s0, s1]: its [location] is the middle of the chord between the stretch's
# ends (moved by the recentring shift), its heading the chord's bearing, +Z running along the chord in the order of
# the chainage. Where the line bends inside the piece the model is drawn straight along its centre line and sheared
# sideways, x -> x + f(z), f being the line's lateral distance from the chord, its decks and lights with it; drawn in
# real-world axes and mirrored for the game by finish().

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


def register_piece(pid, name, description, real_name, osm, align, s0, s1, build_real, tables, structure, jobs=0):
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
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=jobs,
        visitors=0, basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False,
        build=full, real_name=real_name, location=dict(latitude=lat, longitude=lon, heading_deg=round(heading, 2), osm=osm),
        broadcast=None, structure=structure))


def bridge_tables(at, solids, deck, half_width, depth, decks, extra=""):
    """[clearance] and the decks of a piece. solids: (x, z, half_x, half_z, top) in real axes before the bend; deck:
    (z, underside); decks: [(name, header lines, [(x, y, z) ...])] in real axes."""
    out = ["[clearance]"]
    sol = []
    for x, z, hx, hz, top in solids:
        gx, gz = at(x, z)
        sol.append((round(gx, 2) + 0.0, round(gz, 2) + 0.0, hx, hz, round(top, 2)))
    out.append(f"solids = {rows(sol)}")
    dk = []
    for z, y in deck:
        gx, gz = at(0.0, z)
        dk.append((round(gx, 2) + 0.0, round(gz, 2) + 0.0, round(y, 2)))
    out.append(f"deck = {rows(dk)}")
    out += [f"deck_half_width_m = {num(half_width)}", "deck_x = 0.0", f"deck_depth_m = {num(depth)}", ""]
    for dname, header, pts in decks:
        out.append(f"[deck-{dname}]")
        out += header
        line = []
        for x, y, z in pts:
            gx, gz = at(x, z)
            line.append((round(gx, 2) + 0.0, round(y, 2), round(gz, 2) + 0.0))
        out.append("line = " + rows(line))
        out.append("")
    return "\n".join(out) + extra


def trusses(m, mat, x, ta, tb, tm, road, depth, panels, t_chord=1.0):
    """One side's Warren truss over the span ta..tb: top and bottom chords, diagonals and the end posts. Chainage t at
    model z = t - tm; the road's level road(t); the chords run depth below it."""
    top = lambda t: road(t) - 0.6
    bot = lambda t: road(t) - depth
    step = (tb - ta) / panels
    for j in range(panels):
        t0, t1 = ta + j * step, ta + (j + 1) * step
        tc = (t0 + t1) / 2
        m.beam(mat, (x, top(t0), t0 - tm), (x, top(t1), t1 - tm), t_chord)
        m.beam(mat, (x, bot(t0), t0 - tm), (x, bot(t1), t1 - tm), t_chord)
        m.beam(mat, (x, bot(t0), t0 - tm), (x, top(tc), tc - tm), 0.6)
        m.beam(mat, (x, top(tc), tc - tm), (x, bot(t1), t1 - tm), 0.6)
    for t in (ta, tb):
        m.beam(mat, (x, bot(t), t - tm), (x, top(t), t - tm), 0.7)


def section(m, mat, x, z, w, d, y0, y1):
    """A box centred on (x, z), w across and d along."""
    m.box(mat, x - w / 2, x + w / 2, y0, y1, z - d / 2, z + d / 2)


# =============================================================================
# Golden Gate Bridge, San Francisco (1937)
# =============================================================================

# The middle of the two carriageways (OSM ways 537838948 and 595194543 and their continuations), from the Presidio
# (the south end of the bridge ways) to Vista Point; points 13 to 18 are on the straight: the south end of the Fort
# Point arch, pylon S1, the two tower lines, the north end of the suspended spans and of the north anchorage.
GG_PTS = [(37.8081361, -122.4765637), (37.8082631, -122.4766803), (37.8083906, -122.476789), (37.8085186, -122.4768915),
          (37.8086472, -122.4769861), (37.8087766, -122.4770692), (37.8089067, -122.4771418), (37.8090375, -122.4772062),
          (37.809169, -122.4772612), (37.8093012, -122.4773061), (37.8094341, -122.4773412), (37.8095676, -122.477368),
          (37.8097017, -122.4773869), (37.8098988, -122.4774087), (37.8110003, -122.4775373), (37.813993, -122.4778878),
          (37.8254554, -122.4792304), (37.8285519, -122.4795947), (37.8295154, -122.4797079), (37.8298056, -122.479741),
          (37.8300743, -122.4797715), (37.830343, -122.4798026), (37.830522, -122.4798249), (37.8306562, -122.479843),
          (37.83079, -122.479866), (37.8309232, -122.4798966), (37.8310559, -122.4799348), (37.8311879, -122.4799821),
          (37.8313194, -122.4800361), (37.8314504, -122.480098), (37.8315806, -122.4801698), (37.8317101, -122.4802526),
          (37.8318388, -122.4803448), (37.8319669, -122.4804456), (37.8320941, -122.4805586)]
GG_LINE = Alignment(GG_PTS)
GG_I_ARCH, GG_I_ANCHOR = 13, 18                 # the points at s = -1103.0 and s = 1087.6 (OSM way ends)
GG_T_ARCH = GG_LINE.cum[GG_I_ARCH]
GG_T_ANCHOR = GG_LINE.cum[GG_I_ANCHOR]
GG_END = GG_LINE.length


def gg_t(s):
    """Chainage of a point s metres along the outline's axis from its middle (the straight part only)."""
    return GG_T_ARCH + (s + 1103.0)


# The road's level above the sea: OSM ele nodes on the two carriageways (s from the outline's middle, metres).
GG_ELE = [(-1103.4, 62.7), (-1061.8, 63.9), (-899.6, 68.6), (-850.4, 69.9), (-738.7, 72.6), (-689.6, 73.7), (-537.6, 76.4),
          (-448.2, 77.9), (-376.7, 78.9), (-287.3, 79.9), (-215.8, 80.6), (-126.5, 81.1), (-54.9, 81.3), (34.4, 81.3),
          (106.0, 81.3), (195.3, 80.8), (266.9, 80.3), (356.2, 79.3), (427.7, 78.4), (517.1, 76.9), (588.6, 75.6),
          (698.4, 73.4), (840.5, 70.3), (859.3, 69.8)]
GG_GRADE_S, GG_GRADE_N = 0.029, 0.022          # estimated beyond the nodes: the grades between the last nodes
GG_ROAD = ([(0.0, GG_ELE[0][1] - GG_GRADE_S * gg_t(GG_ELE[0][0]))] + [(gg_t(s), e) for s, e in GG_ELE]
           + [(GG_END, GG_ELE[-1][1] - GG_GRADE_N * (GG_END - gg_t(GG_ELE[-1][0])))])

GG_TOWERS = (gg_t(-643.4), gg_t(639.6))       # OSM tower parts
GG_S2, GG_S1 = gg_t(-1099.4), gg_t(-984.5)    # the Fort Point arch's pylons (OSM)
GG_N1, GG_N2 = gg_t(984.1), gg_t(1085.0)      # the north anchorage's pylons (OSM)
GG_ANCHOR_N = (gg_t(980.0), gg_t(1089.5))     # the north anchorage block (OSM way 1560010149)
GG_ANCHOR_S = (gg_t(-1204.5), gg_t(-1103.2))  # the south anchorage (OSM way 1560010167)
GG_BLOCK_LENGTH, GG_BLOCK_HALF = 45.7, 9.15   # its two blocks, 150 by 60 ft (the Chief Engineer's report)
GG_HOUSING_TOP, GG_BLOCK_TOP = 48.0, 44.0     # estimate
GG_CABLE_FALL = math.tan(math.radians(16 + 31 / 60))     # the cables' slope into the south anchorage (the same report)
GG_TOP = 227.4                                # 746 ft (Wikidata)
GG_LEG_X = 13.7                               # the legs' and cables' planes (OSM parts)
GG_HALF = 13.72                               # 90 ft wide (Wikidata)
GG_ROADWAY = 9.6                              # half the roadway (estimate)
GG_PATH_X = 12.0                              # the two sidewalks' centre lines (OSM)
GG_TRUSS = 7.6                                # the stiffening truss's depth (estimate)
GG_SADDLE = 224.0
GG_SIDE_SAG = 12.0                            # estimate
GG_PYLON_RISE = 14.0                          # pylons' tops over the road (estimate)
# The legs, bottom to top: (top of the step, width across, length along) from the OSM parts; the last step to 225 m.
GG_LEG = [(21.0, 9.6, 15.7), (74.0, 7.5, 13.8), (123.0, 7.5, 11.8), (162.0, 7.5, 9.8), (195.0, 5.4, 9.8), (225.0, 3.2, 7.5)]
GG_STRUTS = (26.0, 52.0, 121.0, 161.0, 193.0, 223.0)


def gg_road(t):
    return lerp_table(GG_ROAD, t)


def gg_cable(t):
    """The main cables' height: a parabola over the main span, a sagging line over each side span to the pylon's top,
    then down to where they enter the anchorage."""
    p0, p1 = GG_TOWERS
    if p0 <= t <= p1:
        mid = (p0 + p1) / 2
        low = gg_road(mid) + 2.5
        u = (t - mid) / ((p1 - p0) / 2)
        return low + (GG_SADDLE - low) * u * u
    if GG_S1 <= t < p0 or p1 < t <= GG_N1:
        end = GG_S1 if t < p0 else GG_N1
        tower = p0 if t < p0 else p1
        u = (tower - t) / (tower - end)
        top = gg_road(end) + GG_PYLON_RISE
        return GG_SADDLE + (top - GG_SADDLE) * u - 4 * GG_SIDE_SAG * u * (1 - u)
    if t < GG_S1:
        enter, y = GG_T_ARCH - 2.0, gg_road(GG_T_ARCH) - 4.0
        u = (GG_S1 - t) / (GG_S1 - enter)
        return gg_road(GG_S1) + GG_PYLON_RISE + (y - gg_road(GG_S1) - GG_PYLON_RISE) * u
    enter, y = gg_t(1035.0), gg_road(gg_t(1035.0)) - 4.0
    u = (t - GG_N1) / (enter - GG_N1)
    return gg_road(GG_N1) + GG_PYLON_RISE + (y - gg_road(GG_N1) - GG_PYLON_RISE) * u


def gg_deck(m, ta, tb, tm, girder, step=24.0, extra=()):
    """The roadway, the raised sidewalks and the railings from ta to tb; girder: depth of a plain girder under it
    (0 where the stiffening trusses carry it)."""
    ts = cuts_between(ta, tb, step, extra)
    for a, b in zip(ts, ts[1:]):
        ya, yb = gg_road(a), gg_road(b)
        za, zb = a - tm, b - tm
        deckbox(m, "asphalt", -GG_ROADWAY, GG_ROADWAY, za, ya - 0.5, ya, zb, yb - 0.5, yb)
        deckbox(m, "concrete_light", -0.3, 0.3, za, ya, ya + 0.8, zb, yb, yb + 0.8)      # the movable median barrier
        for s in (-1, 1):
            x0, x1 = sorted((s * GG_ROADWAY, s * (GG_HALF - 0.3)))
            deckbox(m, "concrete_light", x0, x1, za, ya - 0.5, ya + 0.2, zb, yb - 0.5, yb + 0.2)
            x0, x1 = sorted((s * (GG_HALF - 0.3), s * GG_HALF))
            deckbox(m, "paint_orange", x0, x1, za, ya + 0.2, ya + 1.3, zb, yb + 0.2, yb + 1.3)
        if girder:
            deckbox(m, "paint_orange", -GG_ROADWAY + 1.0, GG_ROADWAY - 1.0, za, ya - girder, ya - 0.5, zb, yb - girder, yb - 0.5)


def gg_lamps(m, pid, ta, tb, tm):
    """Lamps every 50 m along each edge, staggered."""
    for s in (-1, 1):
        t = ta + (12.5 if s < 0 else 37.5)
        while t < tb - 2.0:
            if min(abs(t - p) for p in GG_TOWERS) > 12.0:
                y = gg_road(t)
                x = s * (GG_HALF - 0.6)
                m.box("paint_orange", x - 0.12, x + 0.12, y, y + 8.0, t - tm - 0.12, t - tm + 0.12)
                xh = x - s * 1.2
                m.box("light_warm", xh - 0.35, xh + 0.35, y + 7.8, y + 8.2, t - tm - 0.25, t - tm + 0.25)
                lamp_light(pid, xh, y + 7.7, t - tm)
            t += 50.0


def gg_pylon(m, t, tm):
    """A concrete pylon each side at the end of a span, rising over the road, with a lintel across."""
    z, y = t - tm, gg_road(t)
    for s in (-1, 1):
        section(m, "concrete_light", s * 15.5, z, 4.6, 10.0, 0.0, y + GG_PYLON_RISE)
        section(m, "concrete", s * 15.5, z, 5.2, 10.6, y + GG_PYLON_RISE - 1.5, y + GG_PYLON_RISE)
    m.box("concrete_light", -15.5, 15.5, y - 6.0, y - 1.0, z - 4.0, z + 4.0)


def gg_main(m):
    pid = GG_ID
    t0, t1 = GG_T_ARCH, GG_T_ANCHOR
    tm = (t0 + t1) / 2
    keys = list(GG_TOWERS) + [GG_S1, GG_S2, GG_N1, GG_N2, GG_ANCHOR_N[0]]
    # The deck: the trusses carry it over the suspended spans, a plate girder over the arch and the anchorage.
    gg_deck(m, t0, GG_S1, tm, 3.0, extra=keys)
    gg_deck(m, GG_S1, GG_N1, tm, 0.0, extra=keys)
    gg_deck(m, GG_N1, t1, tm, 3.0, extra=keys)
    for s in (-1, 1):
        trusses(m, "paint_orange", s * (GG_HALF - 0.5), GG_S1, GG_TOWERS[0], tm, gg_road, GG_TRUSS, 23)
        trusses(m, "paint_orange", s * (GG_HALF - 0.5), GG_TOWERS[0], GG_TOWERS[1], tm, gg_road, GG_TRUSS, 84)
        trusses(m, "paint_orange", s * (GG_HALF - 0.5), GG_TOWERS[1], GG_N1, tm, gg_road, GG_TRUSS, 23)
    # Floor beams under the trusses every 30 m.
    t = GG_S1 + 15.0
    while t < GG_N1:
        y = gg_road(t) - GG_TRUSS
        m.box("paint_orange", -GG_HALF + 0.5, GG_HALF - 0.5, y, y + 0.8, t - tm - 0.4, t - tm + 0.4)
        t += 30.0
    # The towers: bases in the water, the legs stepping in, the portal struts, saddles and beacons.
    for tp in GG_TOWERS:
        z = tp - tm
        m.box("concrete", -21.0, 21.0, -10.0, 13.0, z - 10.0, z + 10.0)
        for s in (-1, 1):
            y0 = 13.0
            for y1, w, d in GG_LEG:
                section(m, "paint_orange", s * GG_LEG_X, z, w, d, y0, y1)
                y0 = y1
            section(m, "paint_orange", s * GG_LEG_X, z, 3.6, 8.0, 225.0, GG_TOP - 1.0)          # the saddle housing
            beacon(pid, m, s * GG_LEG_X, GG_TOP - 1.0, z)
        for y in GG_STRUTS:
            inner = GG_LEG_X - 2.6
            m.box("paint_orange", -inner, inner, y - 5.0, y, z - 1.9, z + 1.9)
    # The main cables over the saddles and the pylons to the anchorages; hangers every 15 m.
    ts = sorted(set([t0 + 2.0, GG_S1] + [GG_TOWERS[0] - (GG_TOWERS[0] - GG_S1) * k / 8 for k in range(1, 8)]
                    + list(GG_TOWERS) + [GG_TOWERS[0] + (GG_TOWERS[1] - GG_TOWERS[0]) * k / 40 for k in range(1, 40)]
                    + [GG_TOWERS[1] + (GG_N1 - GG_TOWERS[1]) * k / 8 for k in range(1, 8)] + [GG_N1, gg_t(1035.0)]))
    for s in (-1, 1):
        for a, b in zip(ts, ts[1:]):
            m.tube("paint_orange", (s * GG_LEG_X, gg_cable(a), a - tm), (s * GG_LEG_X, gg_cable(b), b - tm), 0.46, 0.46, seg=6)
        t = GG_S1 + 15.0
        while t < GG_N1 - 8.0:
            if min(abs(t - p) for p in GG_TOWERS) > 9.0:
                m.beam("paint_orange", (s * GG_LEG_X, gg_cable(t), t - tm), (s * GG_LEG_X, gg_road(t) + 1.3, t - tm), 0.12)
            t += 15.2
    # The Fort Point arch between pylons S2 and S1: two ribs under the deck and the posts to it.
    for tp in (GG_S2, GG_S1, GG_N1, GG_N2):
        gg_pylon(m, tp, tm)
    spring, n = 20.0, 12
    for s in (-1, 1):
        x = s * 8.0
        prev = None
        for k in range(n + 1):
            t = GG_S2 + (GG_S1 - GG_S2) * k / n
            u = 2 * k / n - 1
            y = spring + (gg_road(t) - 3.5 - spring) * (1 - u * u)
            if prev:
                m.beam("paint_orange", prev, (x, y, t - tm), 1.6)
                if 0 < k < n:
                    m.beam("paint_orange", (x, y, t - tm), (x, gg_road(t) - 3.0, t - tm), 0.6)
            prev = (x, y, t - tm)
    # The south anchorage, beyond the deck's end: a block for each cable at the rear, and the housing the cables enter.
    b0, b1 = GG_ANCHOR_S[0] - tm, GG_ANCHOR_S[0] + GG_BLOCK_LENGTH - tm
    front = GG_S2 - 4.6 - tm
    m.box("concrete_light", -15.0, 15.0, 0.0, GG_HOUSING_TOP, b1, front)
    m.box("concrete_light", -(GG_LEG_X - GG_BLOCK_HALF), GG_LEG_X - GG_BLOCK_HALF, 0.0, GG_BLOCK_TOP - 2.0, b0 + 1.0, b1)
    start, y = t0 + 2.0 - tm, gg_cable(t0 + 2.0)
    for s in (-1, 1):
        m.box("concrete", s * GG_LEG_X - GG_BLOCK_HALF, s * GG_LEG_X + GG_BLOCK_HALF, 0.0, GG_BLOCK_TOP, b0, b1)
        m.tube("paint_orange", (s * GG_LEG_X, y - GG_CABLE_FALL * (start - b1), b1), (s * GG_LEG_X, y, start), 0.46, 0.46, seg=6)
    # The north anchorage: a concrete block under the deck, the cables entering its face.
    a0, a1 = GG_ANCHOR_N
    deckbox(m, "concrete", -24.0, 24.0, gg_t(1020.0) - tm, 0.0, gg_road(gg_t(1020.0)) - 3.2, a1 - tm, 0.0, gg_road(a1) - 3.2)
    deckbox(m, "concrete_light", -18.0, 18.0, a0 + 4.0 - tm, 0.0, gg_road(a0) - 3.2, gg_t(1020.0) - tm, 0.0, gg_road(gg_t(1020.0)) - 3.2)
    for s in (-1, 1):
        section(m, "concrete", s * GG_LEG_X, gg_t(1036.0) - tm, 6.0, 4.0, gg_road(gg_t(1036.0)) - 9.0, gg_road(gg_t(1036.0)) - 1.0)
    gg_lamps(m, pid, t0, t1, tm)


def gg_tables(t0, t1, at, solids, depth_of, step, depth):
    tm = (t0 + t1) / 2
    ts = cuts_between(t0, t1, step, list(GG_TOWERS) + [GG_S1, GG_S2, GG_N1])
    deck = [(t - tm, gg_road(t) - depth_of(t)) for t in ts]
    line = cuts_between(t0, t1, step)
    road = ("road", ['network = "road"', 'preset = "core.motorway"', "lanes = [3, 3]"],
            [(0.0, gg_road(t), t - tm) for t in line])
    east = ("path-east", ['network = "path"', 'preset = "core.shared-path"'],
            [(GG_PATH_X, gg_road(t) + 0.2, t - tm) for t in line])
    west = ("path-west", ['network = "path"', 'preset = "core.cycle-track"'],
            [(-GG_PATH_X, gg_road(t) + 0.2, t - tm) for t in line])
    return bridge_tables(at, [(x, z - tm, hx, hz, top) for x, z, hx, hz, top in solids], deck, GG_HALF,
                         depth, [road, east, west])


def gg_main_tables(at):
    solids = []
    for tp in GG_TOWERS:
        for s in (-1, 1):
            solids.append((s * GG_LEG_X, tp, 4.8, 7.9, GG_TOP))
    for tp in (GG_S1, GG_S2, GG_N1, GG_N2):
        for s in (-1, 1):
            solids.append((s * 15.5, tp, 2.3, 5.0, gg_road(tp) + GG_PYLON_RISE))
    a0, a1 = GG_ANCHOR_N
    solids.append((0.0, (gg_t(1020.0) + a1) / 2, 24.0, (a1 - gg_t(1020.0)) / 2, gg_road(a1) - 3.2))
    # The south anchorage's blocks; not its housing, for the approach's supports stand on that.
    for s in (-1, 1):
        solids.append((s * GG_LEG_X, GG_ANCHOR_S[0] + GG_BLOCK_LENGTH / 2, GG_BLOCK_HALF, GG_BLOCK_LENGTH / 2, GG_BLOCK_TOP))

    def depth(t):
        return GG_TRUSS if GG_S1 <= t <= GG_N1 else 3.0
    return gg_tables(GG_T_ARCH, GG_T_ANCHOR, at, solids, depth, 60.0, GG_TRUSS + 1.0)


GG_ID = "golden-gate-bridge"
GG_COMMON = ("US 101 crosses it as a motorway, three lanes each way, with a shared walking and cycling path on its east side "
             "and a cycle path on its west side.")


def gg_register():
    structure = dict(road_speed_kmh=72, datum="sea")
    register_piece(
        GG_ID, "Golden Gate Bridge",
        "San Francisco's suspension bridge across the Golden Gate, opened in 1937: a main span of 1 280 m between two "
        "towers 227 m high, painted orange, the deck about 81 m above the strait at mid-span, hung from two "
        "main cables over side spans to the anchorages; at its south end an arch carries it over Fort Point. "
        + GG_COMMON,
        "Golden Gate Bridge", "relation/21407754", GG_LINE, GG_T_ARCH, GG_T_ANCHOR, gg_main, gg_main_tables, structure, jobs=40)


gg_register()


# =============================================================================
# Brooklyn Bridge, New York (1883)
# =============================================================================

BB_ID = "brooklyn-bridge"
# The outline's axis (OSM way 375157262, 136.33 / 316.33 degrees) from the Brooklyn anchorage's outer end, 619.7 m from
# the outline's middle, to the Manhattan one's, 590.8 m from it.
BB_LINE = Alignment([(40.7016605, -73.9912806), (40.7095349, -74.0011966)])
BB_MID = 619.7                                   # chainage of the outline's middle
BB_END = BB_LINE.length
BB_TOWERS = (BB_MID - 244.2, BB_MID + 242.1)     # OSM ways 317352708 and 1255363983
BB_ANCHOR_LENGTH = 40.2                          # 132 ft along the bridge (the grillage)
BB_ANCHOR_B = (BB_MID - 526.6 - BB_ANCHOR_LENGTH, BB_MID - 526.6)      # the river end of OSM way 888759002
BB_ANCHOR_M = (BB_MID + 526.5, BB_MID + 526.5 + BB_ANCHOR_LENGTH)      # the river end of OSM way 1255363984
BB_MASONRY_HALF = 15.2                           # half the approaches' masonry (OSM's outlines)
BB_GIRDER = 1.6                                  # the girders over the gaps behind the masonry (estimate)
BB_TOP = 84.0                                    # Wikidata (OSM 82.9)
BB_HALF = 12.95                                  # 25.9 m wide (Wikidata)
BB_ROAD_MID = 41.0                               # the outline's height tag
BB_ROAD_ENDS = (15.0, 12.0)                      # the anchorages' height tags
BB_PROMENADE = 5.5                               # the promenade over the roads (estimate)
BB_TRUSS = 5.0                                   # estimate
BB_SADDLE = 80.0                                 # estimate
BB_CABLES = (12.4, 2.9)                          # the four cables' planes, either side (estimate)
BB_BROOKLYN_X, BB_MANHATTAN_X = 7.5, 9.55         # the middle of each roadway's free width
BB_BIKE_X = 4.6                                  # the bicycle path's centre line (OSM)
BB_PATH_X = 4.1                                  # the promenade's branches round the towers (OSM)


def bb_road(t):
    s = t - BB_MID
    end, e = (BB_MID, BB_ROAD_ENDS[0]) if s < 0 else (BB_END - BB_MID, BB_ROAD_ENDS[1])
    return BB_ROAD_MID - (BB_ROAD_MID - e) * (s / end) ** 2


def bb_masonry_end(x, brooklyn):
    """Where the masonry behind an anchorage ends, on the line x: slanting along the expressway and the ramp (OSM's outlines)."""
    return max(15.45 - 1.0165 * x, 0.0) if brooklyn else min(1205.95 - 0.399 * x, BB_END)


def bb_masonry_boxes():
    """The masonry behind the anchorages as boxes that stay inside its slanting ends: (x0, x1, t0, t1)."""
    out = []
    for x0, x1 in ((-BB_MASONRY_HALF, -5.0), (-5.0, 5.0), (5.0, BB_MASONRY_HALF)):
        out.append((x0, x1, bb_masonry_end(x0, True), BB_ANCHOR_B[0]))
    for x0, x1 in ((-BB_MASONRY_HALF, 0.0), (0.0, BB_MASONRY_HALF)):
        out.append((x0, x1, BB_ANCHOR_M[1], bb_masonry_end(x1, False)))
    return out


def bb_cable(t):
    p0, p1 = BB_TOWERS
    if p0 <= t <= p1:
        mid = (p0 + p1) / 2
        low = bb_road(mid) + 6.0
        u = (t - mid) / ((p1 - p0) / 2)
        return low + (BB_SADDLE - low) * u * u
    if t < p0:
        end, enter = BB_ANCHOR_B[1] - 40.0, p0
    else:
        end, enter = BB_ANCHOR_M[0] + 30.0, p1
    u = (t - enter) / (end - enter)
    low = bb_road(end) - 1.0
    return BB_SADDLE + (low - BB_SADDLE) * u - 4 * 6.0 * u * (1 - u)


def bb_promenade_x(t):
    """The promenade's line: on the axis, but round the east of each tower's middle pier (OSM)."""
    d = min(abs(t - p) for p in BB_TOWERS)
    if d >= 30.0:
        return 0.0
    if d <= 12.0:
        return BB_PATH_X
    return BB_PATH_X * (30.0 - d) / 18.0


def bb_model(m):
    pid = BB_ID
    t0, t1 = 0.0, BB_END
    tm = (t0 + t1) / 2
    keys = list(BB_TOWERS) + [BB_ANCHOR_B[1], BB_ANCHOR_M[0]]
    ts = cuts_between(t0, t1, 20.0, keys + [p + d for p in BB_TOWERS for d in (-12.0, 12.0, -30.0, 30.0)])
    for a, b in zip(ts, ts[1:]):
        ya, yb = bb_road(a), bb_road(b)
        za, zb = a - tm, b - tm
        for s in (-1, 1):
            x0, x1 = sorted((s * 2.4, s * (BB_HALF - 0.4)))
            deckbox(m, "asphalt", x0, x1, za, ya - 0.5, ya, zb, yb - 0.5, yb)
            x0, x1 = sorted((s * (BB_HALF - 0.4), s * BB_HALF))
            deckbox(m, "paint_grey", x0, x1, za, ya, ya + 1.2, zb, yb, yb + 1.2)
        deckbox(m, "concrete_light", -0.25, 0.25, za, ya, ya + 0.9, zb, yb, yb + 0.9)
        # the bicycle path on the inner lane of the Manhattan-bound roadway: a green surface and its barrier
        deckbox(m, "green_paint", BB_BIKE_X - 1.5, BB_BIKE_X + 1.5, za, ya, ya + 0.03, zb, yb, yb + 0.03)
        deckbox(m, "concrete_light", BB_BIKE_X + 1.6, BB_BIKE_X + 2.0, za, ya, ya + 0.9, zb, yb, yb + 0.9)
        # the raised promenade: timber planks on a steel frame over the axis, with its railings
        xa, xb = bb_promenade_x(a), bb_promenade_x(b)
        pa, pb = ya + BB_PROMENADE, yb + BB_PROMENADE
        p = [(xa - 2.4, pa - 0.3, za), (xa + 2.4, pa - 0.3, za), (xb + 2.4, pb - 0.3, zb), (xb - 2.4, pb - 0.3, zb),
             (xa - 2.4, pa, za), (xa + 2.4, pa, za), (xb + 2.4, pb, zb), (xb - 2.4, pb, zb)]
        m.solid("timber", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        for s in (-1, 1):
            q = [(xa + s * 2.4 - 0.08, pa, za), (xa + s * 2.4 + 0.08, pa, za), (xb + s * 2.4 + 0.08, pb, zb), (xb + s * 2.4 - 0.08, pb, zb),
                 (xa + s * 2.4 - 0.08, pa + 1.2, za), (xa + s * 2.4 + 0.08, pa + 1.2, za), (xb + s * 2.4 + 0.08, pb + 1.2, zb), (xb + s * 2.4 - 0.08, pb + 1.2, zb)]
            m.solid("iron", q, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # the promenade's frame: posts down to the roadway level every 20 m
    for t in ts[1:-1:2]:
        x, y = bb_promenade_x(t), bb_road(t)
        if min(abs(t - p) for p in BB_TOWERS) > 10.0:
            for s in (-1, 1):
                m.box("iron", x + s * 2.2 - 0.15, x + s * 2.2 + 0.15, y, y + BB_PROMENADE - 0.3, t - tm - 0.15, t - tm + 0.15)
    # Four stiffening trusses between the anchorages.
    for x in (-(BB_HALF - 0.2), -2.4, 2.4, BB_HALF - 0.2):
        for a, b, n in ((BB_ANCHOR_B[1], BB_TOWERS[0], 18), (BB_TOWERS[0], BB_TOWERS[1], 32), (BB_TOWERS[1], BB_ANCHOR_M[0], 18)):
            trusses(m, "paint_grey", x, a, b, tm, bb_road, BB_TRUSS, n, t_chord=0.7)
    # The stone towers: three piers with two pointed arches over the roadways, solid above, a cornice.
    for tp in BB_TOWERS:
        z, y = tp - tm, bb_road(tp)
        hz = 8.35
        m.box("render_cream", -21.4, 21.4, -8.0, y - 0.6, z - hz - 1.0, z + hz + 1.0)
        for x0, x1 in ((-21.4, -13.0), (-3.0, 3.0), (13.0, 21.4)):
            m.box("render_cream", x0, x1, y - 0.6, y + 30.0, z - hz, z + hz)
        for s in (-1, 1):
            a0, a1 = sorted((s * 3.0, s * 13.0))
            cx = (a0 + a1) / 2
            m.solid("render_cream", [(a0, y + 30.0, z - hz), (a1, y + 30.0, z - hz), (a1, y + 30.0, z + hz), (a0, y + 30.0, z + hz),
                                     (a0, y + 36.0, z - hz), (cx, y + 36.0, z - hz), (cx, y + 36.0, z + hz), (a0, y + 36.0, z + hz)],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
            m.solid("render_cream", [(cx, y + 36.0, z - hz), (a1, y + 30.0, z - hz), (a1, y + 30.0, z + hz), (cx, y + 36.0, z + hz),
                                     (cx, y + 36.0, z - hz), (a1, y + 36.0, z - hz), (a1, y + 36.0, z + hz), (cx, y + 36.0, z + hz)],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        m.box("render_cream", -21.4, 21.4, y + 36.0, BB_TOP - 3.0, z - hz, z + hz)
        m.box("concrete_light", -22.2, 22.2, BB_TOP - 3.0, BB_TOP - 1.0, z - hz - 0.8, z + hz + 0.8)
        m.box("render_cream", -21.4, 21.4, BB_TOP - 1.0, BB_TOP, z - hz, z + hz)
        for s in (-1, 1):                                          # the blind arches on the faces above the openings
            for face in (-1, 1):
                zf = z + face * (hz + 0.05)
                m.box("concrete_dark", s * 8.0 - 2.4, s * 8.0 + 2.4, y + 38.0, BB_TOP - 5.0, min(zf, zf + face * 0.2), max(zf, zf + face * 0.2))
        for s in (-1, 1):
            beacon(pid, m, s * 20.4, BB_TOP - 1.0, z)
    # Behind them the approaches' masonry to its slanting ends, and girders over the rest of the way.
    for brooklyn, inner in ((True, BB_ANCHOR_B[0]), (False, BB_ANCHOR_M[1])):
        for mat, half, y0, y1 in (("render_cream", BB_MASONRY_HALF, None, 1.0), ("concrete_light", BB_MASONRY_HALF + 0.4, 2.0, 0.6)):
            plan = [(-half, inner), (half, inner), (half, bb_masonry_end(half, brooklyn)), (-half, bb_masonry_end(-half, brooklyn))]
            low = [(x, 0.0 if y0 is None else bb_road(t) - y0, t - tm) for x, t in plan]
            m.solid(mat, low + [(x, bb_road(t) - y1, t - tm) for x, t in plan],
                    [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        a, b = (0.0, bb_masonry_end(-BB_MASONRY_HALF, True)) if brooklyn else (bb_masonry_end(BB_MASONRY_HALF, False), BB_END)
        deckbox(m, "paint_grey", -11.0, 11.0, a - tm, bb_road(a) - BB_GIRDER, bb_road(a) - 0.5, b - tm, bb_road(b) - BB_GIRDER, bb_road(b) - 0.5)
    # The anchorages: stone blocks at the ends of the side spans, the road on top.
    for a0, a1 in (BB_ANCHOR_B, BB_ANCHOR_M):
        deckbox(m, "render_cream", -17.2, 17.2, a0 - tm, 0.0, bb_road(a0) - 1.0, a1 - tm, 0.0, bb_road(a1) - 1.0)
        deckbox(m, "concrete_light", -17.8, 17.8, a0 - tm, bb_road(a0) - 2.0, bb_road(a0) - 0.6, a1 - tm, bb_road(a1) - 2.0, bb_road(a1) - 0.6)
    # The four main cables and the suspenders every 15 m.
    cts = sorted(set([BB_ANCHOR_B[1] - 40.0] + [BB_TOWERS[0] - (BB_TOWERS[0] - BB_ANCHOR_B[1] + 40.0) * k / 10 for k in range(1, 10)]
                     + list(BB_TOWERS) + [BB_TOWERS[0] + (BB_TOWERS[1] - BB_TOWERS[0]) * k / 24 for k in range(1, 24)]
                     + [BB_TOWERS[1] + (BB_ANCHOR_M[0] + 30.0 - BB_TOWERS[1]) * k / 10 for k in range(1, 10)] + [BB_ANCHOR_M[0] + 30.0]))
    for x in BB_CABLES:
        for s in (-1, 1):
            for a, b in zip(cts, cts[1:]):
                m.tube("steel", (s * x, bb_cable(a), a - tm), (s * x, bb_cable(b), b - tm), 0.3, 0.3, seg=6)
            t = BB_ANCHOR_B[1] + 15.0
            while t < BB_ANCHOR_M[0] - 10.0:
                if min(abs(t - p) for p in BB_TOWERS) > 10.0:
                    y = bb_road(t) + (BB_PROMENADE + 1.2 if x < 5 else 1.2)
                    if bb_cable(t) > y + 0.5:
                        m.beam("steel", (s * x, bb_cable(t), t - tm), (s * x, y, t - tm), 0.08)
                t += 15.0
    # The diagonal stays from the towers' tops to the deck, eight each way on the outer cables.
    for tp in BB_TOWERS:
        for s in (-1, 1):
            for d in (-1, 1):
                for k in range(8):
                    ta = tp + d * (20.0 + k * 18.0)
                    m.beam("steel", (s * BB_CABLES[0], BB_TOP - 6.0, tp - tm), (s * BB_CABLES[0], bb_road(ta) + 1.2, ta - tm), 0.1)
    # Lamps along the promenade every 40 m.
    t = BB_ANCHOR_B[1] + 20.0
    while t < BB_ANCHOR_M[0]:
        if min(abs(t - p) for p in BB_TOWERS) > 15.0:
            y = bb_road(t) + BB_PROMENADE
            x = bb_promenade_x(t) + 2.2
            m.box("iron", x - 0.1, x + 0.1, y, y + 4.0, t - tm - 0.1, t - tm + 0.1)
            m.box("light_warm", x - 0.3, x + 0.3, y + 4.0, y + 4.5, t - tm - 0.3, t - tm + 0.3)
            lamp_light(pid, x, y + 4.2, t - tm)
        t += 40.0


def bb_tables(at):
    tm = BB_END / 2
    solids = []
    for tp in BB_TOWERS:
        solids.append((0.0, tp - tm, 21.4, 8.35, BB_TOP))
    for a0, a1 in (BB_ANCHOR_B, BB_ANCHOR_M):
        solids.append((0.0, (a0 + a1) / 2 - tm, 17.2, (a1 - a0) / 2, max(bb_road(a0), bb_road(a1)) - 0.6))
    for x0, x1, a0, a1 in bb_masonry_boxes():
        solids.append(((x0 + x1) / 2, (a0 + a1) / 2 - tm, (x1 - x0) / 2, (a1 - a0) / 2, max(bb_road(a0), bb_road(a1)) - 0.6))
    ts = cuts_between(0.0, BB_END, 40.0, list(BB_TOWERS) + [BB_ANCHOR_B[1], BB_ANCHOR_M[0]])
    deck = [(t - tm, bb_road(t) - BB_TRUSS) for t in ts]
    line = cuts_between(0.0, BB_END, 40.0, [BB_MID])
    # One deck a roadway, each one way: one deck in the middle would drive its third lane down the gap under the promenade
    # (#1601). +x is the right of a line towards Manhattan. Brooklyn-bound: x -12.55 to -2.4, its line towards Brooklyn;
    # Manhattan-bound: two narrower lanes clear of the cycle path's barrier, x 6.6 to 12.55.
    road = ("road", ['network = "road"', 'preset = "core.trunk-road"', "lanes = [3, 0]", "lane_width_m = 3.0"],
            [(-BB_BROOKLYN_X, bb_road(t), t - tm) for t in reversed(line)])
    back = ("road-manhattan", ['network = "road"', 'preset = "core.trunk-road"', "lanes = [2, 0]", "lane_width_m = 2.9"],
            [(BB_MANHATTAN_X, bb_road(t), t - tm) for t in line])
    bike = ("cycle", ['network = "path"', 'preset = "core.cycle-track"'],
            [(BB_BIKE_X, bb_road(t), t - tm) for t in line])
    pline = cuts_between(0.0, BB_END, 40.0, [p + d for p in BB_TOWERS for d in (-30.0, -12.0, 12.0, 30.0)])
    prom = ("path-promenade", ['network = "path"', 'preset = "core.footpath"'],
            [(bb_promenade_x(t), bb_road(t) + BB_PROMENADE, t - tm) for t in pline])
    return bridge_tables(at, solids, deck, BB_HALF, BB_TRUSS + 1.0, [road, bike, prom, back])


register_piece(
    BB_ID, "Brooklyn Bridge",
    "New York's suspension bridge over the East River from Brooklyn to Manhattan, opened in 1883: a main span of 486.3 m "
    "between two towers 84 m high, each pierced by two pointed arches, four main cables and a web of diagonal "
    "stays, between its anchorages. Its roadways carry three lanes towards Brooklyn and two towards "
    "Manhattan, with a two-way cycle path beside them; the timber promenade for people on foot runs above, on the axis.",
    "Brooklyn Bridge", "way/375157262", BB_LINE, 0.0, BB_END, bb_model, bb_tables,
    dict(road_speed_kmh=48, datum="sea"), jobs=20)


# =============================================================================
# Statue of Liberty, New York (1886)
# =============================================================================

LIB_ID = "statue-of-liberty"
LIB_LAT, LIB_LON, LIB_HEADING = 40.6892419, -74.0445373, 150.0
# Fort Wood's outline (OSM way 32965412): east and north metres from the middle of its bounds.
LIB_FORT = [(-39.35, -2.27), (-48.03, 11.52), (-33.53, 19.92), (-35.44, 30.83), (-35.72, 32.66), (-35.88, 33.63), (-35.96, 34.23),
            (-24.57, 31.8), (-22.01, 33.61), (-19.77, 35.12), (-17.92, 46.66), (-17.02, 46.06), (-4.91, 39.14), (9.24, 48.06),
            (11.67, 43.96), (15.81, 37.39), (17.81, 34.2), (31.49, 36.51), (28.87, 21.02), (44.82, 18.37), (37.37, 4.78),
            (48.36, -11.6), (35.2, -16.76), (34.01, -17.18), (33.41, -17.4), (32.97, -19.53), (28.37, -42.88), (2.58, -37.17),
            (-9.46, -48.59), (-20.01, -32.39), (-35.11, -34.2), (-31.48, -18.88), (-47.64, -14.97)]
LIB_FORT_H = 10.0          # OSM height
LIB_PEDESTAL = 47.0        # Wikidata
LIB_STATUE = 46.0          # Wikidata
LIB_TOP = LIB_PEDESTAL + LIB_STATUE


def lib_model_xz(e, n):
    """East and north metres to the model's real axes: +Z the statue's facing (150 degrees), +X to its right."""
    h = math.radians(LIB_HEADING)
    return e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h)


def liberty_real(m):
    # Fort Wood: the star-shaped stone walls (OSM building:material), drawn as wedges from the middle to each edge of the outline.
    pts = [lib_model_xz(e, n) for e, n in LIB_FORT]
    cx = sum(p[0] for p in pts) / len(pts)
    cz = sum(p[1] for p in pts) / len(pts)
    for a, b in zip(pts, pts[1:] + pts[:1]):
        m.solid("render_grey", [(cx, 0.0, cz), (a[0], 0.0, a[1]), (b[0], 0.0, b[1]),
                                (cx, LIB_FORT_H, cz), (a[0], LIB_FORT_H, a[1]), (b[0], LIB_FORT_H, b[1])],
                [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # The pedestal, from the fort's top to 47 m: a plinth, the shaft tapering, the cornice and the parapet.
    m.box("render_grey", -16.0, 16.0, LIB_FORT_H, LIB_FORT_H + 3.0, -16.0, 16.0)
    m.taper("render_cream", 28.0, 22.0, LIB_FORT_H + 3.0, 36.0, -14.0, 14.0, -11.0, 11.0)
    m.box("render_cream", -12.0, 12.0, 36.0, 39.0, -12.0, 12.0)
    for s in (-1, 1):                                       # the loggias on each face
        for k in (-1, 0, 1):
            m.box("concrete_dark", k * 4.0 - 1.2, k * 4.0 + 1.2, 30.0, 34.5, s * 11.2 - 0.3, s * 11.2 + 0.3)
            m.box("concrete_dark", s * 11.2 - 0.3, s * 11.2 + 0.3, 30.0, 34.5, k * 4.0 - 1.2, k * 4.0 + 1.2)
    m.box("render_cream", -10.5, 10.5, 39.0, LIB_PEDESTAL - 1.0, -10.5, 10.5)
    m.box("concrete_light", -11.0, 11.0, LIB_PEDESTAL - 1.0, LIB_PEDESTAL, -11.0, 11.0)
    # The statue, 46 m from its feet to the torch's flame: robe, body, head and crown, the raised right arm with the
    # torch, the tablet in the left arm. Copper gone green.
    y0 = LIB_PEDESTAL
    m.frustum("copper_green", 0.0, 0.0, 6.2, 4.6, y0, y0 + 2.0, seg=10, rz0=5.4, rz1=4.4)
    m.frustum("copper_green", 0.0, 0.0, 4.6, 3.6, y0 + 2.0, y0 + 20.0, seg=10, rz0=4.4, rz1=3.2)
    m.frustum("copper_green", 0.0, 0.0, 3.6, 3.9, y0 + 20.0, y0 + 26.0, seg=10, rz0=3.2, rz1=3.0)
    m.frustum("copper_green", 0.0, 0.0, 3.9, 1.2, y0 + 26.0, y0 + 28.0, seg=10, rz0=3.0, rz1=1.2)
    m.frustum("copper_green", 0.0, 0.2, 1.1, 1.1, y0 + 28.0, y0 + 29.5, seg=8)
    m.ellipsoid("copper_green", 0.0, y0 + 31.2, 0.3, 1.9, 2.4, 2.1, seg=10, rings=6)
    m.frustum("copper_green", 0.0, 0.3, 2.0, 2.1, y0 + 32.4, y0 + 33.2, seg=10)
    for k in range(7):                                      # the crown's seven rays, fanned to the front
        a = math.radians(-90.0 + k * 30.0)
        m.tube("copper_green", (math.sin(a) * 1.9, y0 + 33.0, 0.3 + math.cos(a) * 1.9),
               (math.sin(a) * 5.2, y0 + 34.6, 0.3 + math.cos(a) * 5.2), 0.3, 0.05, seg=4)
    shoulder = (3.4, y0 + 25.5, 0.0)
    hand = (4.4, LIB_TOP - 7.0, -0.6)
    m.tube("copper_green", shoulder, hand, 1.2, 0.9, seg=8)
    m.frustum("copper_green", hand[0], hand[2], 0.8, 1.6, hand[1], hand[1] + 2.4, seg=8)
    m.frustum("yellow_paint", hand[0], hand[2], 1.7, 1.7, hand[1] + 2.4, hand[1] + 3.2, seg=10)       # the torch's gallery
    m.frustum("light_warm", hand[0], hand[2], 1.2, 0.0, hand[1] + 3.2, LIB_TOP, seg=8)               # the gilded flame
    lamp_light(LIB_ID, hand[0], LIB_TOP - 2.0, hand[2])
    m.tube("copper_green", (-3.4, y0 + 25.5, 0.0), (-3.6, y0 + 18.0, 1.6), 1.1, 0.9, seg=8)        # the left arm
    m.beam("copper_green", (-3.9, y0 + 15.0, 1.9), (-3.9, y0 + 22.5, 2.4), 1.4)                   # the tablet
    m.solid("copper_green", [(-4.6, y0 + 15.0, 1.4), (-3.2, y0 + 15.0, 1.4), (-3.2, y0 + 15.0, 4.4), (-4.6, y0 + 15.0, 4.4),
                             (-4.6, y0 + 22.5, 1.4), (-3.2, y0 + 22.5, 1.4), (-3.2, y0 + 22.5, 4.4), (-4.6, y0 + 22.5, 4.4)],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    # Floodlights at the corners of the pedestal's plinth.
    for sx in (-1, 1):
        for sz in (-1, 1):
            lamp_light(LIB_ID, sx * 15.0, LIB_FORT_H + 3.5, sz * 15.0)


def liberty_build(m):
    liberty_real(m)
    finish(m, LIB_ID)


LIB_LAT2, LIB_LON2 = origin_at(liberty_build, LIB_ID, LIB_LAT, LIB_LON, LIB_HEADING)


@landmark(
    LIB_ID, "Statue of Liberty",
    "Liberty Enlightening the World, the copper statue by Frederic Auguste Bartholdi on Liberty Island in New York Harbor, "
    "dedicated in 1886: a robed woman 46 m high holding up a torch, with a tablet in her left arm, on a pedestal of 47 m "
    "that stands in the star-shaped stone walls of Fort Wood. Open to visitors, free of charge.",
    "Statue of Liberty",
    dict(latitude=LIB_LAT2, longitude=LIB_LON2, heading_deg=LIB_HEADING, osm="way/32965412"),
    storeys=3, jobs=60, basement_levels=0, depth_m=6.0)
def statue_of_liberty(m):
    liberty_build(m)


EXTRA[LIB_ID] = "\n".join([
    # fee=no on the OSM object: no ticket for the statue (the ferry to the island is the visitors' own). The capacity
    # and the stay are estimates; no hours are given.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 4000",
    "stay = 120",
    "outdoor = true",
    'owner = "state"',
    "",
])


# =============================================================================
# Outlines (as in landmarks_north_europe.py)
# =============================================================================

def triangulate(pts):
    """Ear clipping of a simple polygon (x, z points): triples of indices, counter-clockwise."""
    n = len(pts)
    order = list(range(n))
    if sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) < 0:
        order.reverse()

    def cross(a, b, c):
        return (pts[b][0] - pts[a][0]) * (pts[c][1] - pts[a][1]) - (pts[b][1] - pts[a][1]) * (pts[c][0] - pts[a][0])

    tris = []
    while len(order) > 3:
        for k in range(len(order)):
            a, b, c = order[k - 1], order[k], order[(k + 1) % len(order)]
            if cross(a, b, c) <= 1e-9:
                continue
            if any(i not in (a, b, c) and cross(a, b, i) >= 0 and cross(b, c, i) >= 0 and cross(c, a, i) >= 0 for i in order):
                continue
            tris.append((a, b, c))
            order.pop(k)
            break
        else:
            break
    if len(order) == 3:
        tris.append(tuple(order))
    return tris


def outline_prism(m, mat, pts, y0, y1, roof=None):
    """Any simple polygon (x, z points, an OSM outline) from y0 to y1: its walls and a flat top (the roof material, else mat)."""
    n = len(pts)
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
    sign = 1.0 if area > 0 else -1.0
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        length = math.hypot(dx, dz)
        if length < 1e-6:
            continue
        centre = ((p[0] + q[0]) / 2 + sign * -dz / length, (y0 + y1) / 2, (p[1] + q[1]) / 2 + sign * dx / length)
        m.face(mat, [(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], centre)
    for a, b, c in triangulate(pts):
        cx = (pts[a][0] + pts[b][0] + pts[c][0]) / 3
        cz = (pts[a][1] + pts[b][1] + pts[c][1]) / 3
        m.face(roof or mat, [(pts[k][0], y1, pts[k][1]) for k in (a, b, c)], (cx, y1 - 1.0, cz))


def en_xz(pts, heading):
    """East and north metres to the model's real axes: +Z the heading, +X a right angle clockwise from it."""
    h = math.radians(heading)
    return [(round(e * math.cos(h) - n * math.sin(h), 3), round(e * math.sin(h) + n * math.cos(h), 3)) for e, n in pts]


def hip_roof(m, mat, x0, x1, z0, z1, y0, y1):
    """A pyramid over the box x0..x1, z0..z1 from y0 to its apex at y1."""
    m.solid(mat, [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1), ((x0 + x1) / 2, y1, (z0 + z1) / 2)],
            [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])


# =============================================================================
# Aloha Tower, Honolulu (1926)
# =============================================================================

ALOHA_ID = "aloha-tower"
ALOHA_LAT, ALOHA_LON = 21.3070596, -157.8660115     # the middle of the outline (OSM way 61956192)
ALOHA_HEADING = 333.44                               # the face nearest north (the outline's sides on 63.44 degrees)
ALOHA_H = 56.0                                       # Wikidata and OSM
# The outline (OSM way 61956192), east and north metres from its middle: 12.8 by 12.1 m.
ALOHA_PLAN = [(3.04, 8.26), (-8.42, 2.54), (-3.04, -8.25), (8.42, -2.52)]
ALOHA_HX, ALOHA_HZ = 6.4, 6.05                       # half the outline across (63.44 degrees) and along
ALOHA_SHAFT = 38.0                                   # estimated, as are the stages above
ALOHA_CLOCK = 44.0
ALOHA_ROOF = 48.0
ALOHA_APEX = 53.0


def aloha_real(m):
    plan = en_xz(ALOHA_PLAN, ALOHA_HEADING)
    hx, hz = ALOHA_HX, ALOHA_HZ
    outline_prism(m, "render_cream", plan, 0.0, ALOHA_SHAFT)
    m.box("concrete_light", -hx - 0.3, hx + 0.3, 0.0, 1.2, -hz - 0.3, hz + 0.3)               # the plinth
    for face in (-1, 1):                                                                       # the window bays
        for k in (-1, 1):
            m.box("glass", k * 2.2 - 0.7, k * 2.2 + 0.7, 4.0, ALOHA_SHAFT - 3.0, face * hz - 0.05, face * hz + 0.05)
            m.box("glass", face * hx - 0.05, face * hx + 0.05, 4.0, ALOHA_SHAFT - 3.0, k * 2.2 - 0.7, k * 2.2 + 0.7)
        m.box("door", -1.2, 1.2, 0.0, 3.2, face * hz - 0.06, face * hz + 0.06)
    # The clock stage: a clock on each of the four faces.
    m.box("concrete_light", -hx - 0.6, hx + 0.6, ALOHA_SHAFT, ALOHA_SHAFT + 0.8, -hz - 0.6, hz + 0.6)
    m.box("render_cream", -hx + 0.4, hx - 0.4, ALOHA_SHAFT + 0.8, ALOHA_CLOCK, -hz + 0.4, hz - 0.4)
    yc = (ALOHA_SHAFT + 0.8 + ALOHA_CLOCK) / 2
    for face in (-1, 1):
        m.box("paint_white", -1.9, 1.9, yc - 1.9, yc + 1.9, face * (hz - 0.4) - 0.1, face * (hz - 0.4) + 0.1)
        m.box("paint_black", -0.1, 0.1, yc, yc + 1.5, face * (hz - 0.2) - 0.05, face * (hz - 0.2) + 0.05)
        m.box("paint_white", face * (hx - 0.4) - 0.1, face * (hx - 0.4) + 0.1, yc - 1.9, yc + 1.9, -1.9, 1.9)
        m.box("paint_black", face * (hx - 0.2) - 0.05, face * (hx - 0.2) + 0.05, yc, yc + 1.5, -0.1, 0.1)
    # The balcony round the top stage, the stage and its hipped roof, the mast.
    m.box("concrete_light", -hx - 0.8, hx + 0.8, ALOHA_CLOCK, ALOHA_CLOCK + 0.5, -hz - 0.8, hz + 0.8)
    m.box("glass", -hx + 1.2, hx - 1.2, ALOHA_CLOCK + 0.5, ALOHA_ROOF, -hz + 1.2, hz - 1.2)
    hip_roof(m, "copper_green", -hx + 0.2, hx - 0.2, -hz + 0.2, hz - 0.2, ALOHA_ROOF, ALOHA_APEX)
    m.frustum("steel", 0.0, 0.0, 0.25, 0.08, ALOHA_APEX - 0.5, ALOHA_H, seg=6)
    for sx in (-1, 1):
        for sz in (-1, 1):
            lamp_light(ALOHA_ID, sx * (hx + 3.0), 1.0, sz * (hz + 3.0))


def aloha_build(m):
    aloha_real(m)
    finish(m, ALOHA_ID)


ALOHA_LAT2, ALOHA_LON2 = origin_at(aloha_build, ALOHA_ID, ALOHA_LAT, ALOHA_LON, ALOHA_HEADING)


@landmark(
    ALOHA_ID, "Aloha Tower",
    "The observation tower on Honolulu Harbor, opened in 1926 and once its lighthouse: a square tower 56 m "
    "high to the top of its mast, with a clock on each face under the balcony round its top. Open to visitors.",
    "Aloha Tower",
    dict(latitude=ALOHA_LAT2, longitude=ALOHA_LON2, heading_deg=ALOHA_HEADING, osm="way/61956192"),
    storeys=10, jobs=10, basement_levels=0, depth_m=3.0)
def aloha_tower(m):
    aloha_build(m)


EXTRA[ALOHA_ID] = "\n".join([
    # tourism=attraction on the OSM object, no fee or hours tagged: the hours, the capacity and the stay are estimates,
    # entry is taken as free.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 400",
    "open = 9",
    "close = 17",
    'days = "daily"',
    "stay = 30",
    "outdoor = false",
    'owner = "private"',
    "",
])


# =============================================================================
# 'Iolani Palace, Honolulu (1879)
# =============================================================================

IOLANI_ID = "iolani-palace"
IOLANI_LAT, IOLANI_LON = 21.3068155, -157.8587646   # the middle of the outline (OSM way 67136074)
IOLANI_HEADING = 229.16                              # the south-west face, one of the two with a central projection
IOLANI_H = 23.0                                      # OSM (Wikidata gives none)
# The outline (OSM way 67136074), east and north metres from its middle: 42.6 by 32.4 m, its long sides on 139.16 degrees.
IOLANI_PLAN = [(-2.54, 25.96), (-25.54, 6.08), (-14.75, -6.39), (-15.38, -6.94), (-9.27, -14.01), (-8.56, -13.39),
               (2.40, -26.08), (25.34, -6.26), (14.52, 6.26), (15.35, 6.97), (9.26, 14.02), (8.42, 13.29)]
IOLANI_EAVES = 17.0                                  # estimated: three storeys (OSM building:levels) under the cornice
IOLANI_TOWER = 8.0                                   # the towers' side (estimate)


def iolani_real(m):
    plan = en_xz(IOLANI_PLAN, IOLANI_HEADING)
    hx = max(abs(x) for x, _ in plan)
    hz = max(abs(z) for _, z in plan)
    outline_prism(m, "render_ochre", plan, 0.0, IOLANI_EAVES - 1.2)
    outline_prism(m, "concrete_light", plan, IOLANI_EAVES - 1.2, IOLANI_EAVES)               # the cornice
    m.box("slate", -hx + 6.0, hx - 6.0, IOLANI_EAVES, IOLANI_EAVES + 1.5, -hz + 6.0, hz - 6.0)  # the low roof
    # Verandas in two storeys round the body: dark bands of openings between the columns.
    for y0 in (1.0, 7.0, 12.5):
        for face in (-1, 1):
            m.box("concrete_dark", -hx + 9.0, hx - 9.0, y0, y0 + 3.4, face * hz - 0.06, face * hz + 0.06)
            m.box("concrete_dark", face * hx - 0.06, face * hx + 0.06, y0, y0 + 3.4, -hz + 9.0, hz - 9.0)
    # The four corner towers and the two in the middle of the front and back faces, to 23 m, with their roofs.
    t = IOLANI_TOWER / 2
    towers = [(sx * (hx - t), sz * (hz - t)) for sx in (-1, 1) for sz in (-1, 1)] + [(0.0, hz - t), (0.0, -hz + t)]
    for cx, cz in towers:
        top = IOLANI_H - 3.0 if cz * cx else IOLANI_H - 2.5
        m.box("render_ochre", cx - t, cx + t, IOLANI_EAVES, top, cz - t, cz + t)
        m.box("concrete_light", cx - t - 0.3, cx + t + 0.3, top - 0.6, top, cz - t - 0.3, cz + t + 0.3)
        hip_roof(m, "slate", cx - t, cx + t, cz - t, cz + t, top, IOLANI_H if not cz * cx else IOLANI_H - 0.5)
        for face in (-1, 1):
            m.box("glass", cx - 1.2, cx + 1.2, IOLANI_EAVES + 1.0, top - 1.6, cz + face * t - 0.05, cz + face * t + 0.05)
    m.box("door", -1.8, 1.8, 0.0, 4.0, hz - 0.08, hz + 0.02)
    for x in (-6.0, 6.0):
        lamp_light(IOLANI_ID, x, 3.5, hz + 4.0)
        lamp_light(IOLANI_ID, x, 3.5, -hz - 4.0)


def iolani_build(m):
    iolani_real(m)
    finish(m, IOLANI_ID)


IOLANI_LAT2, IOLANI_LON2 = origin_at(iolani_build, IOLANI_ID, IOLANI_LAT, IOLANI_LON, IOLANI_HEADING)


@landmark(
    IOLANI_ID, "ʻIolani Palace",
    "The former royal residence and capitol of Hawaii in Honolulu, completed in 1879: a building of three storeys with verandas round "
    "it, a tower at each corner and one in the middle of the front and of the back, 23 m high. Now a museum, open "
    "Tuesday to Saturday.",
    "ʻIolani Palace",
    dict(latitude=IOLANI_LAT2, longitude=IOLANI_LON2, heading_deg=IOLANI_HEADING, osm="way/67136074"),
    storeys=3, jobs=40, basement_levels=1, depth_m=4.0)
def iolani_palace(m):
    iolani_build(m)


EXTRA[IOLANI_ID] = "\n".join([
    # OSM: tourism=museum, opening_hours Tu-Sa 09:00-16:00, fee=yes. The ticket's amount, the capacity and the stay
    # are estimates.
    "[attraction]",
    'kind = "museum"',
    'points = "auto"',
    "capacity = 600",
    "open = 9",
    "close = 16",
    'days = "tue-sat"',
    "ticket = 25",
    "stay = 90",
    "outdoor = false",
    'owner = "private"',
    "",
])


# =============================================================================
# Hell Gate Bridge, New York (1916)
# =============================================================================

HG_ID = "hell-gate-bridge"
HG_AT = (40.7825, -73.9219444)                   # Wikidata's point, the origin of the figures below
HG_HEADING = 134.7                               # the tracks, from the Bronx side to Queens (OSM)
HG_AXIS_X = 1.9                                  # the trusses' axis, right of that point: the three tracks fit between them
HG_Z0, HG_Z1 = -185.8, 171.4                     # the outline's ends along the heading (OSM way 394608567)
HG_HALF_LEN = (HG_Z1 - HG_Z0) / 2
HG_CROWN = 93.0                                  # Wikidata: the arch's top over the water
HG_TOWER_TOP = 76.0                              # Structurae
HG_FACE = 151.0                                  # half the way between the towers' faces (OSM ways 1016643613 and 1016643614)
HG_TOWER_HX = 21.8                               # half a tower across (OSM)
HG_CLEAR = 41.1                                  # 135 ft over the water (Wikipedia)
HG_RAIL = 44.5                                   # the top of the rails (estimate: the floor's depth over the clearance)
HG_TRUSS_X = 9.14                                # trusses 60 ft apart (Structure Magazine)
HG_HALF = 14.17                                  # the floor 93 ft wide (Structure Magazine)
HG_FREIGHT_X = -2.9                              # the Fremont Industrial Track (OSM way 340283559)
HG_MAIN_X = 4.75                                 # the middle of the Northeast Corridor's two tracks (OSM ways 5700380 and 127843274)
HG_TRACKS = (HG_FREIGHT_X, HG_MAIN_X - 2.0, HG_MAIN_X + 2.0)
HG_PANELS = 22


def hg_at(z):
    h = math.radians(HG_HEADING)
    return move(HG_AT[0], HG_AT[1], z * math.sin(h) + HG_AXIS_X * math.cos(h), z * math.cos(h) - HG_AXIS_X * math.sin(h))


def hg_bottom(z):
    """The arch's lower chord: a parabola, its rise 1 in 4.5 of the span (Structure Magazine)."""
    u = z / HG_FACE
    return 79.8 - 66.2 * u * u


def hg_top(z):
    """The upper chord: 12 m over the lower one at the crown, turning up again towards the towers (depths estimated)."""
    u = z / HG_FACE
    return HG_CROWN - 0.9 - 66.2 * u * u + 30.0 * u ** 4


def arch_head(m, mat, x0, x1, ys, rise, ytop, z0, z1, n=8):
    """The masonry over an arched opening x0..x1 springing at ys, up to ytop."""
    xm, half = (x0 + x1) / 2, (x1 - x0) / 2
    pts = []
    for k in range(n + 1):
        a = math.pi * (1 - k / n)
        pts.append((xm + half * math.cos(a), ys + rise * math.sin(a)))
    for (xa, ya), (xb, yb) in zip(pts, pts[1:]):
        p = [(xa, ya, z0), (xb, yb, z0), (xb, yb, z1), (xa, ya, z1), (xa, ytop, z0), (xb, ytop, z0), (xb, ytop, z1), (xa, ytop, z1)]
        m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def hg_tower(m, s):
    """A granite-faced tower: a block up to the floor, two piers either side of the tracks and an arch over them."""
    zf, zb = s * HG_FACE, s * HG_HALF_LEN
    def part(mat, x0, x1, y0, y1, front, back):
        za, zz = sorted((zf + s * front, zb - s * back))
        m.box(mat, x0, x1, y0, y1, za, zz)
    hx = HG_TOWER_HX
    part("concrete", -hx, hx, -5.0, 6.0, 0.0, 0.0)
    part("concrete_light", -hx + 0.6, hx - 0.6, 6.0, HG_CLEAR + 0.4, 0.6, 0.6)
    part("concrete", -hx + 0.1, hx - 0.1, HG_CLEAR - 1.6, HG_CLEAR + 1.0, 0.1, 0.1)
    for c in (-13.0, 0.0, 13.0):                       # the blind bays on the block's outer face
        zo = zb - s * 0.6
        m.box("concrete", c - 3.2, c + 3.2, 10.0, 36.0, min(zo, zo + s * 0.25), max(zo, zo + s * 0.25))
    za, zz = sorted((zf + s * 1.6, zb - s * 1.6))
    for t in (-1, 1):
        x0, x1 = sorted((t * 11.4, t * (hx - 1.0)))
        part("concrete_light", x0, x1, HG_CLEAR + 1.0, 60.0, 1.6, 1.6)
        # long blind arches on the piers' outer sides and on the block's
        xo = t * (hx - 1.0)
        for c in (-6.0, 0.0, 6.0):
            zc = (za + zz) / 2 + c
            m.box("concrete", min(xo, xo + t * 0.25), max(xo, xo + t * 0.25), 46.0, 58.0, zc - 1.5, zc + 1.5)
        xo = t * (hx - 0.6)
        for c in (-7.5, 0.0, 7.5):
            zc = (za + zz) / 2 + c
            m.box("concrete", min(xo, xo + t * 0.25), max(xo, xo + t * 0.25), 10.0, 36.0, zc - 2.2, zc + 2.2)
        # corner buttresses standing proud of the piers
        for e in (za - 0.6, zz - 2.4):
            x0, x1 = sorted((t * (hx - 4.0), t * (hx - 0.4)))
            m.box("concrete_light", x0, x1, HG_CLEAR + 1.0, 68.0, e, e + 3.0)
    arch_head(m, "concrete_light", -11.4, 11.4, 55.0, 8.0, 68.0, za, zz)
    for t in (-1, 1):
        x0, x1 = sorted((t * 11.4, t * (hx - 1.0)))
        m.box("concrete_light", x0, x1, 60.0, 68.0, za, zz)
    part("concrete", -hx + 0.2, hx - 0.2, 68.0, 69.6, 0.6, 0.6)
    part("concrete_light", -hx + 1.6, hx - 1.6, 69.6, 74.4, 2.4, 2.4)
    part("concrete", -hx + 1.0, hx - 1.0, 74.4, HG_TOWER_TOP, 1.8, 1.8)


def hg_model(m):
    L, y = HG_HALF_LEN, HG_RAIL
    mat = "falu_red"
    for s in (-1, 1):
        hg_tower(m, s)
    # The floor: a plate between the towers' outer ends, the walkways beside it, floor beams at the panel points.
    m.box("concrete_dark", -HG_TRUSS_X - 0.4, HG_TRUSS_X + 0.4, y - 1.6, y - 0.5, -L, L)
    m.box("gravel", -8.5, 8.6, y - 0.5, y - 0.2, -L, L)
    for s in (-1, 1):
        x0, x1 = sorted((s * (HG_TRUSS_X + 0.4), s * HG_HALF))
        m.box("concrete", x0, x1, y - 0.9, y - 0.4, -HG_FACE, HG_FACE)
        x0, x1 = sorted((s * (HG_HALF - 0.3), s * HG_HALF))
        m.box(mat, x0, x1, y - 2.2, y - 0.4, -HG_FACE, HG_FACE)
        for h in (0.2, 0.75):
            m.box(mat, s * (HG_HALF - 0.1) - 0.06, s * (HG_HALF - 0.1) + 0.06, y + h - 0.06, y + h + 0.06, -HG_FACE, HG_FACE)
    zs = [-HG_FACE + 2 * HG_FACE * k / HG_PANELS for k in range(HG_PANELS + 1)]
    for z in zs:
        m.box(mat, -HG_HALF + 0.1, HG_HALF - 0.1, HG_CLEAR, y - 1.6, z - 0.5, z + 0.5)
        for s in (-1, 1):
            m.box(mat, s * (HG_HALF - 0.1) - 0.08, s * (HG_HALF - 0.1) + 0.08, y - 0.4, y + 0.8, z - 0.08, z + 0.08)
    for x in (-6.0, 0.0, 6.0):
        m.box(mat, x - 0.25, x + 0.25, y - 2.8, y - 1.6, -HG_FACE, HG_FACE)
    # The two arch trusses: chords, posts and diagonals leaning to the crown, the hangers and the columns to the floor.
    for s in (-1, 1):
        x = s * HG_TRUSS_X
        for a, b in zip(zs, zs[1:]):
            m.beam(mat, (x, hg_bottom(a), a), (x, hg_bottom(b), b), 2.2)
            m.beam(mat, (x, hg_top(a), a), (x, hg_top(b), b), 1.8)
            if (a + b) / 2 < 0:
                m.beam(mat, (x, hg_top(a), a), (x, hg_bottom(b), b), 1.0)
            else:
                m.beam(mat, (x, hg_bottom(a), a), (x, hg_top(b), b), 1.0)
        for z in zs:
            m.beam(mat, (x, hg_bottom(z), z), (x, hg_top(z), z), 1.0)
            if hg_bottom(z) - 1.0 > y:
                m.beam(mat, (x, y - 1.0, z), (x, hg_bottom(z), z), 0.6)
            elif hg_bottom(z) + 1.0 < HG_CLEAR and hg_top(z) < HG_CLEAR + 0.5:
                m.beam(mat, (x, hg_top(z), z), (x, HG_CLEAR + 0.5, z), 1.0)
    # The bracing between the trusses, over the trains' clearance.
    X = HG_TRUSS_X
    for f, low in ((hg_top, y + 9.0), (hg_bottom, y + 9.0)):
        for a, b in zip(zs, zs[1:]):
            if f(a) > low and f(b) > low:
                m.beam(mat, (-X, f(a), a), (X, f(b), b), 0.5)
                m.beam(mat, (X, f(a), a), (-X, f(b), b), 0.5)
        for z in zs:
            if f(z) > low:
                m.beam(mat, (-X, f(z), z), (X, f(z), z), 0.8)
    # Below the floor the lower chords are braced too, down to the springings.
    for a, b in zip(zs, zs[1:]):
        if max(hg_bottom(a), hg_bottom(b)) < HG_CLEAR - 1.0:
            m.beam(mat, (-X, hg_bottom(a), a), (X, hg_bottom(b), b), 0.6)
            m.beam(mat, (X, hg_bottom(a), a), (-X, hg_bottom(b), b), 0.6)
    # The three tracks: rails and sleepers on the ballast.
    for x in HG_TRACKS:
        for r in (-0.7525, 0.7525):
            m.box("steel", x + r - 0.04, x + r + 0.04, y - 0.18, y, -L, L)
        sleepers_z(m, x, y - 0.17, -L, L)
    # The overhead line of the two electrified tracks: portals from side to side, and the contact wires.
    for k in range(9):
        z = -L + 14.0 + (2 * L - 28.0) * k / 8
        for s in (-1, 1):
            m.box("steel", s * 8.8 - 0.15, s * 8.8 + 0.15, y - 0.5, y + 7.8, z - 0.15, z + 0.15)
        m.box("steel", -8.95, 8.95, y + 7.4, y + 7.8, z - 0.15, z + 0.15)
        for x in HG_TRACKS[1:]:
            m.box("insulator", x - 0.08, x + 0.08, y + 6.6, y + 7.4, z - 0.08, z + 0.08)
    for x in HG_TRACKS[1:]:
        m.box("iron", x - 0.03, x + 0.03, y + 5.6, y + 5.66, -L, L)
        m.box("iron", x - 0.03, x + 0.03, y + 6.6, y + 6.66, -L, L)
    for s in (-1, 1):
        beacon(HG_ID, m, s * HG_TRUSS_X, HG_CROWN - 1.0, 0.0)


def hg_tables(at):
    L = HG_HALF_LEN
    solids = [(0.0, s * (HG_FACE + L) / 2, HG_TOWER_HX, (L - HG_FACE) / 2, HG_TOWER_TOP) for s in (-1, 1)]
    deck = [(-HG_FACE + 2 * HG_FACE * k / HG_PANELS, 0.0) for k in range(HG_PANELS + 1)]
    deck = [(z, min(HG_CLEAR, hg_bottom(z) - 1.1)) for z, _ in deck]
    heavy = ['network = "rail"', 'rail = "heavy"']
    main = ("rail-corridor", heavy + ["tracks = 2", 'electrification = "overhead"', 'power = "12.5kV 60Hz"', "gauge_mm = 1435"],
            [(HG_MAIN_X, HG_RAIL, z) for z in (-L, 0.0, L)])
    freight = ("rail-freight", heavy + ["tracks = 1", 'electrification = "none"', "gauge_mm = 1435", "speed_kmh = 16"],
               [(HG_FREIGHT_X, HG_RAIL, z) for z in (-L, 0.0, L)])
    return bridge_tables(at, solids, deck, HG_HALF, 52.0, [main, freight])


HG_LINE = Alignment([hg_at(HG_Z0), hg_at(HG_Z1)])
register_piece(
    HG_ID, "Hell Gate Bridge",
    "New York's steel arch railway bridge over the Hell Gate, from Wards Island to Queens, opened in 1916: a deep red "
    "trussed arch of 310 m, its top 93 m above the water, between two stone towers, the floor hung from it 41 m up. The "
    "Northeast Corridor crosses it on two electrified tracks, with a freight track beside them.",
    "Hell Gate Bridge", "way/394608567", HG_LINE, 0.0, HG_LINE.length, hg_model, hg_tables,
    dict(rail_speed_kmh=97, datum="sea"), jobs=10)


# ---- the viaducts either side ---------------------------------------------------------------------------------------
# Curved, so each is swept along a line: drawn straight, one stretch between two nodes at a time, and each stretch laid
# on the line's chord there. Everything is told by the station t: metres from the arch bridge's end, negative towards the
# Bronx, positive into Queens; x is to the right of one who goes to Queens, as in the bridge's own model.
# The lines are the tracks' (OSM), in metres right of HG_AT and along HG_HEADING, from the bridge's ends outwards.

HV_WEST = [(-1.1, -185.8), (-1.3, -199.5), (-1.4, -222.5), (-5.0, -277.7), (-14.5, -333.6), (-28.2, -383.4), (-48.2, -436.5), (-71.3, -488.8),
           (-98.0, -531.0), (-127.7, -566.5), (-163.0, -605.2), (-213.1, -648.8), (-257.3, -679.9), (-303.7, -706.2), (-361.0, -729.8),
           (-418.1, -747.1), (-507.2, -764.2), (-671.9, -789.7), (-850.1, -820.4), (-985.8, -843.5), (-1044.3, -852.4), (-1103.4, -859.3),
           (-1163.0, -864.3), (-1224.9, -867.4), (-1280.7, -868.4), (-1338.3, -867.1), (-1424.5, -862.7), (-1584.9, -852.2),
           (-1870.2, -834.8), (-1932.6, -832.2), (-1971.7, -834.5), (-2215.3, -865.3), (-2312.9, -877.7), (-2408.8, -890.6)]
HV_NEC = [(-1700.0, -851.0), (-1825.0, -842.9), (-1870.7, -840.6), (-1908.1, -843.0), (-1992.2, -853.5), (-2118.0, -870.3), (-2235.8, -884.8),
          (-2343.9, -899.0), (-2405.6, -906.8)]     # the middle of the corridor's two tracks, where they leave the freight track's side
HV_QUEENS = [(-1.0, 171.4), (-0.9, 200.3), (-2.6, 746.8), (-1.9, 774.3), (1.2, 866.1), (16.9, 1021.6), (33.7, 1126.0), (56.9, 1238.1),
             (79.7, 1327.7), (116.2, 1449.3), (146.6, 1533.3), (209.7, 1699.2), (303.0, 1955.6)]
HV_FREIGHT_X, HV_MAIN_X = -2.3, 4.1              # the tracks beside the structure's middle (OSM: the outline, way 1256780010)
HV_HALF = 9.7                                    # the floor's half width (the outline: 18 to 20 m)
HV_BLEND = 120.0                                 # from the bridge's axis to the viaduct's
HV_LEVELS = [(-2763.3, 14.8), (-2215.0, 20.5), (-1866.0, 25.0), (-1759.0, 26.3), (-1160.0, 33.6), (-808.0, 37.3), (0.0, 44.5),
             (1010.0, 37.0), (1830.0, 31.0)]     # the rails (estimate: an even grade over the known piers and streets)
HV_GROUND = [(-2763.0, 6.0), (-2100.0, 6.0), (-1951.0, 4.0), (-1898.0, 0.0), (-1845.0, 4.0), (-1500.0, 6.0), (-1100.0, 6.0), (-850.0, 4.0),
             (-800.0, 9.0), (-400.0, 8.0), (0.0, 6.0), (30.0, 12.0), (750.0, 14.0), (950.0, 21.0), (1650.0, 20.0), (1830.0, 23.0)]
HV_LITTLE = (-1194.0, -842.0)                    # the bridge over the Little Hell Gate: four spans of 88 m
HV_KILL = (-1951.0, -1845.0)                     # the bridge over the Bronx Kill: two spans of 53 m
HV_FORK = -2266.0                                # where the two viaducts in the Bronx begin
HV_GIRDER = 4.0                                  # from the rails to the plate girders' underside


class HvLine:
    """A line through points, smoothed over 25 m either way, by the distance s along them; way: -1 if s runs to the Bronx."""

    def __init__(self, pts, way):
        self.pts, self.way, self.cum = pts, way, [0.0]
        for a, b in zip(pts, pts[1:]):
            self.cum.append(self.cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))

    def raw(self, s):
        k = 0
        while k < len(self.pts) - 2 and s > self.cum[k + 1]:
            k += 1
        a, b, f = self.pts[k], self.pts[k + 1], (s - self.cum[k]) / (self.cum[k + 1] - self.cum[k])
        return a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f

    def at(self, s):
        ps = [self.raw(s + 5.0 * k) for k in range(-5, 6)]
        return math.fsum(p[0] for p in ps) / 11, math.fsum(p[1] for p in ps) / 11

    def beside(self, s, off):
        (xa, za), (xb, zb) = self.at(s - 2.0), self.at(s + 2.0)
        d = math.hypot(xb - xa, zb - za) * self.way
        x, z = self.at(s)
        return x + off * (zb - za) / d, z - off * (xb - xa) / d


def hv_ease(u):
    u = min(max(u, 0.0), 1.0)
    return u * u * (3 - 2 * u)


def hv_path(line, off, start, run):
    """The structure's middle as a function of the distance from its start: from the point `start` in the direction `run`
    (both in the frame of HG_AT) to `off` right of the line, eased over HV_BLEND."""
    def f(s):
        x, z = line.beside(s, off)
        w = hv_ease(s / HV_BLEND)
        jx, jz = start[0] + run[0] * s, start[1] + run[1] * s
        return jx + (x - jx) * w, jz + (z - jz) * w
    return f


def hv_node(path, way, s, t, kind, first=None):
    """A node: its place on the globe, the bearing the structure has there, and what stands under it."""
    if first is not None and s == 0.0:
        lat, lon, brg = first
    else:
        x, z = path(s)
        (xa, za), (xb, zb) = path(max(s - 3.0, 0.0)), path(s + 3.0)
        brg = HG_HEADING + math.degrees(math.atan2((xb - xa) * way, (zb - za) * way))
        h = math.radians(HG_HEADING)
        lat, lon = move(HG_AT[0], HG_AT[1], z * math.sin(h) + x * math.cos(h), z * math.cos(h) - x * math.sin(h))
    return dict(lat=lat, lon=lon, brg=brg, t=t, kind=kind, y=lerp_table(HV_LEVELS, t), left=-HV_HALF, right=HV_HALF,
                freight=HV_FREIGHT_X, main=HV_MAIN_X)


def hv_game_point(node, x):
    """The place on the game's map x metres right of a node."""
    b = math.radians(node["brg"])
    return (node["lat"] - x * math.sin(b) / GAME_PER_DEGREE,
            node["lon"] + x * math.cos(b) / (GAME_PER_DEGREE * math.cos(math.radians(node["lat"]))))


def hv_bridge_end(way):
    """The end of the arch bridge's floor on the game's map, to start a viaduct from."""
    loc = next(a for a in PACK["assets"] if a["id"] == HG_ID)["location"]
    sx, sz = SHIFTS[HG_ID]
    h, right, ahead = math.radians(loc["heading_deg"]), sx, way * HG_HALF_LEN - sz
    return (loc["latitude"] + (ahead * math.cos(h) - right * math.sin(h)) / GAME_PER_DEGREE,
            loc["longitude"] + (ahead * math.sin(h) + right * math.cos(h)) / (GAME_PER_DEGREE * math.cos(math.radians(loc["latitude"]))),
            loc["heading_deg"])


class Swept:
    """A model drawn in stretches along nodes, in the axes of its own chord and the game's metres."""

    def __init__(self, nodes, heading, mid, lat):
        self.m, self.nodes = Mesh(), nodes
        h, k = math.radians(heading), GAME_PER_DEGREE * math.cos(math.radians(lat))
        self.p, self.n = [], []
        for q in nodes:
            e, n = (q["lon"] - mid[1]) * k, (q["lat"] - mid[0]) * GAME_PER_DEGREE
            self.p.append((e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h)))
            a = math.radians(q["brg"] - heading)
            self.n.append((math.cos(a), -math.sin(a)))            # to the right of the structure there

    def _lay(self, tmp, place):
        for mat, (pos, nor, idx) in tmp.parts.items():
            P, N, I = self.m.parts.setdefault(mat, ([], [], []))
            base = len(P)
            for (x, y, z), (a, b, c) in zip(pos, nor):
                (px, pz), (nx, nz) = place(x, z)
                P.append((round(px, 4) + 0.0, y, round(pz, 4) + 0.0))
                N.append((round(a * nx - c * nz, 6) + 0.0, b, round(a * nz + c * nx, 6) + 0.0))
            I.extend(base + i for i in idx)

    def stretch(self, i, draw):
        """draw(mesh, a, b, length): from node i (z = 0) to the next (z = length)."""
        a, b = self.nodes[i], self.nodes[i + 1]
        length = b["t"] - a["t"]
        (ax, az), (bx, bz), (na, ma), (nb, mb) = self.p[i], self.p[i + 1], self.n[i], self.n[i + 1]
        tmp = Mesh()
        draw(tmp, a, b, length)

        def place(x, z):
            u = z / length
            n, k = na + (nb - na) * u, ma + (mb - ma) * u
            return (ax + (bx - ax) * u + x * n, az + (bz - az) * u + x * k), (n, k)
        self._lay(tmp, place)

    def stand(self, i, draw):
        """draw(mesh, node): something that stands at node i, z along the structure."""
        (px, pz), (n, k) = self.p[i], self.n[i]
        tmp = Mesh()
        draw(tmp, self.nodes[i])
        self._lay(tmp, lambda x, z: ((px + x * n - z * k, pz + x * k + z * n), (n, k)))

    def point(self, x, t):
        ts = [q["t"] for q in self.nodes]
        i = 0
        while i < len(ts) - 2 and t > ts[i + 1]:
            i += 1
        u = (t - ts[i]) / (ts[i + 1] - ts[i])
        f = lambda a, b: a + (b - a) * u
        return (f(self.p[i][0], self.p[i + 1][0]) + x * f(self.n[i][0], self.n[i + 1][0]),
                f(self.p[i][1], self.p[i + 1][1]) + x * f(self.n[i][1], self.n[i + 1][1]))


def hv_register(pid, name, description, osm, nodes, draw, tables, structure):
    """A piece of the viaducts between the first and the last of its nodes (t rising, towards Queens)."""
    a, b = nodes[0], nodes[-1]
    mid = ((a["lat"] + b["lat"]) / 2, (a["lon"] + b["lon"]) / 2)
    heading = round(bearing((a["lat"], a["lon"]), (b["lat"], b["lon"])), 2)
    h = math.radians(heading)

    def make(m, lat):
        s = Swept(nodes, heading, mid, lat)
        draw(s)
        m.parts.update(s.m.parts)
        finish(m, pid)
        return s

    lat = mid[0]
    for _ in range(2):                                   # the game measures by the latitude of the model's own place
        s = make(Mesh(), lat)
        sx, sz = SHIFTS[pid]
        k = GAME_PER_DEGREE * math.cos(math.radians(lat))
        lat, lon = mid[0] + (sz * math.cos(h) + sx * math.sin(h)) / GAME_PER_DEGREE, mid[1] + (sz * math.sin(h) - sx * math.cos(h)) / k

    def at(x, t):
        px, pz = s.point(x, t)
        return -px - sx + 0.0, pz - sz

    EXTRA[pid] = tables(at, nodes)
    final = lat
    PACK["assets"].append(dict(
        id=pid, name=name, description=description, type="landmark", zones=[], storeys=1, households=0, jobs=0,
        visitors=0, basement_levels=0, depth_m=10.0, footing=None, icon="landmark", centred=False, recentre=False,
        build=lambda m: make(m, final) and None, real_name="Hell Gate Bridge",
        location=dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm), broadcast=None, structure=structure))


def hv_slab(m, mat, a, b, length, xa, xb, y0, y1):
    """A box along a stretch: from xa[0] to xa[1] at its start and xb at its end, y0 to y1 above the rails."""
    ya, yb = a["y"], b["y"]
    p = [(xa[0], ya + y0, 0.0), (xa[1], ya + y0, 0.0), (xb[1], yb + y0, length), (xb[0], yb + y0, length),
         (xa[0], ya + y1, 0.0), (xa[1], ya + y1, 0.0), (xb[1], yb + y1, length), (xb[0], yb + y1, length)]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def hv_tracks(q):
    out = [] if q["freight"] is None else [q["freight"]]
    return out if q["main"] is None else out + [q["main"] - 2.0, q["main"] + 2.0]


def hv_floor(m, a, b, length):
    """The ballasted floor with its parapets, railings, tracks and contact wires."""
    red = "falu_red"
    span = lambda da, db: ((a["left"] + da, a["right"] - db), (b["left"] + da, b["right"] - db))
    hv_slab(m, "concrete_dark", a, b, length, *span(0.3, 0.3), -1.6, -0.5)
    hv_slab(m, "gravel", a, b, length, *span(1.3, 1.3), -0.5, -0.2)
    for side, s in (("left", 1), ("right", -1)):
        strip = lambda d0, d1: (tuple(sorted((a[side] + s * d0, a[side] + s * d1))), tuple(sorted((b[side] + s * d0, b[side] + s * d1))))
        hv_slab(m, "concrete", a, b, length, *strip(0.0, 0.4), -1.75, 0.0)
        for h in (0.55, 1.05):
            hv_slab(m, red, a, b, length, *strip(0.14, 0.24), h - 0.05, h + 0.05)
        n = max(1, int(round(length / 9.0)))
        for k in range(n):
            u = (k + 0.5) / n
            x, y = a[side] + (b[side] - a[side]) * u + s * 0.19, a["y"] + (b["y"] - a["y"]) * u
            m.box(red, x - 0.06, x + 0.06, y, y + 1.1, u * length - 0.06, u * length + 0.06)
    for ta, tb in zip(hv_tracks(a), hv_tracks(b)):
        for r in (-0.7525, 0.7525):
            hv_slab(m, "steel", a, b, length, (ta + r - 0.04, ta + r + 0.04), (tb + r - 0.04, tb + r + 0.04), -0.18, 0.0)
        at = lambda s, x: (ta + (tb - ta) * s / length + x, a["y"] + (b["y"] - a["y"]) * s / length - 0.17, s)
        sleepers(m, at, 0.0, length, 1.6)
    if a["main"] is not None:
        for d in (-2.0, 2.0):
            for h in (5.6, 6.6):
                hv_slab(m, "iron", a, b, length, (a["main"] + d - 0.03, a["main"] + d + 0.03), (b["main"] + d - 0.03, b["main"] + d + 0.03), h, h + 0.06)


def hv_girders(m, a, b, length):
    """The plate girders under the floor, tied by a cross frame at each end of the stretch."""
    wide = a["right"] - a["left"] > 14.0
    for u in (0.0, 1.0, 1 / 3, 2 / 3) if wide else (0.0, 1.0):
        xa, xb = (q["left"] + 1.7 + u * (q["right"] - q["left"] - 3.4) for q in (a, b))
        inner = 0.0 < u < 1.0                             # the inner ones without their flanges
        hv_slab(m, "falu_red", a, b, length, (xa - 0.18, xa + 0.18), (xb - 0.18, xb + 0.18), -HV_GIRDER + (0.0 if inner else 0.15), -1.6)
        if inner:
            continue
        hv_slab(m, "falu_red", a, b, length, (xa - 0.45, xa + 0.45), (xb - 0.45, xb + 0.45), -HV_GIRDER, -HV_GIRDER + 0.15)
    for z in (length * 0.25, length * 0.75):
        y = a["y"] + (b["y"] - a["y"]) * z / length
        x0, x1 = (a[q] + (b[q] - a[q]) * z / length + d for q, d in (("left", 1.7), ("right", -1.7)))
        m.box("falu_red", x0, x1, y - 3.2, y - 1.9, z - 0.15, z + 0.15)


def hv_pier(m, q):
    """A concrete pier of the viaduct: two tapering legs joined by a round arch, under a cap."""
    c, w = (q["left"] + q["right"]) / 2, (q["right"] - q["left"]) / 2 - 0.9
    top, ground = q["y"] - HV_GIRDER, lerp_table(HV_GROUND, q["t"])
    high = top - ground
    m.box("concrete_light", c - w, c + w, top - 1.4, top, -1.6, 1.6)
    leg = 0.25 * (2 * w)
    if high < 7.0:
        m.taper("concrete", 2 * w - 0.6, 2 * w - 1.0, ground - 8.0, top - 1.4, -1.5, 1.5, -1.2, 1.2, cx=c)
        return
    spread, base = min(high, 30.0) * 0.03, 1.2 + min(high, 30.0) * 0.03
    open_half = w - 0.3 - leg
    for s in (-1, 1):
        m.taper("concrete", leg + 1.2 * spread, leg, ground - 8.0, top - 1.4, -base, base, -1.2, 1.2,
                cx=c + s * (w - 0.3 - leg / 2 + 0.6 * spread), cx1=c + s * (w - 0.3 - leg / 2))
        m.cbox("concrete_light", c + s * (w - 0.3 - leg / 2 + 0.6 * spread), 0.0, leg + 1.2 * spread + 1.0, 2 * base + 1.0, ground - 8.0, ground + 0.8)
    rise = min(open_half, high - 5.0)
    arch_head(m, "concrete", c - open_half - 0.05, c + open_half + 0.05, top - 1.4 - rise - 0.8, rise, top - 1.4, -1.1, 1.1)


def hv_stone_end(m, q, wide, deep, low, up, arched):
    """A stone block at the end of a bridge's spans, with a tower on each side of the tracks: 19 m apart inside."""
    y, ground = q["y"], lerp_table(HV_GROUND, q["t"])
    m.box("concrete_light", -wide, wide, ground - 8.0, y - low, -deep, deep)
    m.box("concrete", -wide - 0.4, wide + 0.4, ground - 8.0, ground + 1.5, -deep - 0.4, deep + 0.4)
    for s in (-1, 1):
        x0, x1 = sorted((s * (HV_HALF + 1.15), s * wide))
        m.box("concrete_light", x0, x1, y - low, y + up, -deep, deep)
        m.box("concrete", x0 - 0.35, x1 + 0.35, y + up, y + up + 0.8, -deep - 0.35, deep + 0.35)
        m.pyramid_roof("concrete_light", x0 - 0.1, x1 + 0.1, -deep - 0.1, deep + 0.1, y + up + 0.8, 1.2)
        x = s * wide
        if arched:                                       # the round-arched recess of the tower's outer side
            half, y0, ys = deep * 0.45, y - low - 6.0, y + up - 4.5
            ring = [(-half, y0), (half, y0)] + [(half * math.cos(math.pi * k / 8), ys + half * math.sin(math.pi * k / 8)) for k in range(9)]
            m.face("concrete_dark", [(x + s * 0.06, b, a) for a, b in ring], (0.0, (y0 + ys) / 2, 0.0))


def hv_column_pier(m, q):
    """A pier of the Little Hell Gate Bridge: two round columns under the trusses, joined at the top."""
    top, ground = q["y"] - 5.2, lerp_table(HV_GROUND, q["t"])
    for s in (-1, 1):
        m.frustum("concrete", s * 7.9, 0.0, 4.0, 3.6, ground - 8.0, top - 1.5, seg=14)
        m.frustum("concrete_light", s * 7.9, 0.0, 4.2, 4.2, top - 1.5, top, seg=14)
        m.frustum("concrete_light", s * 7.9, 0.0, 4.7, 4.7, ground - 8.0, ground + 1.0, seg=14)
    m.box("concrete", -7.9, 7.9, top - 5.0, top - 0.2, -1.4, 1.4)


def hv_bow(t):
    """How far below the rails the lower chord of the Little Hell Gate's inverted bowstrings hangs."""
    u = (t - HV_LITTLE[0]) / ((HV_LITTLE[1] - HV_LITTLE[0]) / 4) % 1.0
    return 4.6 + 12.4 * (1 - (2 * u - 1) ** 2)


def hv_little(m, a, b, length):
    """Two panels of the Little Hell Gate Bridge: the inverted bowstring trusses under the floor."""
    red, n = "falu_red", 2
    y = lambda z: a["y"] + (b["y"] - a["y"]) * z / length
    # A pier's two sides meet in one point of the lower chord; the depth there is the chord's end, 4.6 m.
    low = [(length * k / n, y(length * k / n) - hv_bow(round(a["t"] + length * k / n, 4))) for k in range(n + 1)]
    middle = (HV_LITTLE[1] - HV_LITTLE[0]) / 4
    for (z0, y0), (z1, y1) in zip(low, low[1:]):
        falls = ((a["t"] + (z0 + z1) / 2 - HV_LITTLE[0]) / middle) % 1.0 < 0.5
        for s in (-1, 1):
            x = s * 7.9
            m.beam(red, (x, y(z0) - 2.2, z0), (x, y(z1) - 2.2, z1), 1.1)
            m.beam(red, (x, y0, z0), (x, y1, z1), 1.1)
            m.beam(red, (x, y0, z0), (x, y(z0) - 2.2, z0), 0.7)
            if falls:
                m.beam(red, (x, y(z0) - 2.2, z0), (x, y1, z1), 0.55)
            else:
                m.beam(red, (x, y0, z0), (x, y(z1) - 2.2, z1), 0.55)
        m.beam(red, (-7.9, y0, z0), (7.9, y1, z1), 0.4)
        m.beam(red, (7.9, y0, z0), (-7.9, y1, z1), 0.4)
        m.beam(red, (-7.9, y0, z0), (7.9, y0, z0), 0.55)
        m.box(red, -9.2, 9.2, y(z0) - 3.0, y(z0) - 1.6, max(z0 - 0.3, 0.0), z0 + 0.3)
        if y(z0) - y0 > 9.0:
            m.beam(red, (-7.9, y0, z0), (7.9, y(z0) - 3.0, z0), 0.4)
            m.beam(red, (7.9, y0, z0), (-7.9, y(z0) - 3.0, z0), 0.4)


def hv_kill(m, a, b, length):
    """A span of the Bronx Kill Bridge: two through trusses, Warren with sub-posts, braced over the trains."""
    red, n, X, up = "falu_red", 6, HV_HALF + 0.6, 8.9
    y = lambda z: a["y"] + (b["y"] - a["y"]) * z / length
    z0, z1 = 1.0, length - 1.0
    zs = [z0 + (z1 - z0) * k / n for k in range(n + 1)]
    for s in (-1, 1):
        x = s * X
        m.beam(red, (x, y(z0) - 1.9, z0), (x, y(z1) - 1.9, z1), 1.0)
        m.beam(red, (x, y(zs[1]) + up, zs[1]), (x, y(zs[-2]) + up, zs[-2]), 1.0)
        for k in range(n):
            p, q = zs[k], zs[k + 1]
            (h0, h1) = (-1.9, up) if k % 2 == 0 else (up, -1.9)
            m.beam(red, (x, y(p) + h0, p), (x, y(q) + h1, q), 0.8)
        for k in range(1, n):
            m.beam(red, (x, y(zs[k]) - 1.9, zs[k]), (x, y(zs[k]) + up, zs[k]), 0.5)
    for k in range(1, n):
        m.beam(red, (-X, y(zs[k]) + up, zs[k]), (X, y(zs[k]) + up, zs[k]), 0.6)
    for p, q in zip(zs[1:], zs[2:-1]):
        m.beam(red, (-X, y(p) + up, p), (X, y(q) + up, q), 0.35)
        m.beam(red, (X, y(p) + up, p), (-X, y(q) + up, q), 0.35)
    for z in zs:
        m.box(red, -X, X, y(z) - 2.8, y(z) - 1.6, z - 0.35, z + 0.35)


def hv_kill_pier(m, q):
    top = q["y"] - 2.8
    m.box("concrete", -11.6, 11.6, -9.0, top - 1.2, -1.9, 1.9)
    m.box("concrete_light", -12.0, 12.0, top - 1.2, top, -2.3, 2.3)


def hv_portal(m, q):
    """A frame over the tracks, carrying the contact wires of the electrified two."""
    y, x0, x1 = q["y"], q["left"] + 0.9, q["right"] - 0.9
    if q["freight"] is None:
        x0, x1 = q["main"] - 4.6, q["main"] + 4.6
    for x in (x0, x1):
        m.box("steel", x - 0.15, x + 0.15, y - 0.5, y + 7.8, -0.15, 0.15)
    m.box("steel", x0 - 0.15, x1 + 0.15, y + 7.4, y + 7.8, -0.15, 0.15)
    for d in (-2.0, 2.0):
        m.box("insulator", q["main"] + d - 0.08, q["main"] + d + 0.08, y + 6.6, y + 7.4, -0.08, 0.08)


def hv_abutment(m, q, way):
    """The end of the viaduct against its embankment. way: 1 if the embankment lies beyond it towards Queens."""
    y, x0, x1, ground = q["y"], q["left"], q["right"], lerp_table(HV_GROUND, q["t"])
    ends = lambda a, b: sorted((-way * a, -way * b))
    m.box("concrete", x0, x1, ground - 8.0, y - HV_GIRDER, *ends(0.0, 3.0))
    m.box("concrete", x0 + 0.3, x1 - 0.3, y - HV_GIRDER, y - 1.6, *ends(0.0, 0.7))
    for x in (x0 - 0.5, x1):
        m.box("concrete_light", x, x + 0.5, ground - 8.0, y + 0.3, *ends(0.0, 4.0))


def hv_draw(s):
    """The whole of a piece from its nodes. The pier at a piece's end stands in the piece nearer the arch bridge."""
    for i, (a, b) in enumerate(zip(s.nodes, s.nodes[1:])):
        s.stretch(i, hv_floor)
        t = (a["t"] + b["t"]) / 2
        s.stretch(i, hv_little if HV_LITTLE[0] < t < HV_LITTLE[1] else hv_kill if HV_KILL[0] < t < HV_KILL[1] else hv_girders)
    count = 0
    for i, q in enumerate(s.nodes):
        kind = q["kind"]
        if kind in ("pier", "end", "little", "kill", "bridge", "stone-little", "stone-kill"):
            count += 1
        if kind == "pier":
            s.stand(i, hv_pier)
        elif kind == "little":
            s.stand(i, hv_column_pier)
        elif kind == "kill":
            s.stand(i, hv_kill_pier)
        elif kind == "stone-little":
            s.stand(i, lambda m, q: hv_stone_end(m, q, 14.0, 3.6, 5.2, 7.0, False))
            way = 1.0 if q["t"] == HV_LITTLE[1] else -1.0        # the girders' end of the block is a step higher
            s.stand(i, lambda m, q: m.box("concrete_light", -9.0, 9.0, q["y"] - 5.2, q["y"] - HV_GIRDER, *sorted((way * 0.3, way * 3.0))))
        elif kind == "stone-kill":
            s.stand(i, lambda m, q: hv_stone_end(m, q, 15.0, 4.4, 4.0, 10.0, True))
            way = 1.0 if q["t"] == HV_KILL[0] else -1.0          # and here the trusses' end
            s.stand(i, lambda m, q: m.box("concrete_light", -11.0, 11.0, q["y"] - 4.0, q["y"] - 2.8, *sorted((way * 0.3, way * 3.8))))
        elif kind == "abutment":
            s.stand(i, lambda m, q: hv_abutment(m, q, 1 if q["t"] > 0 else -1))
        elif kind == "bridge":                                   # a corbel on the arch bridge's tower
            way = 1.0 if i == 0 else -1.0
            s.stand(i, lambda m, q: m.box("concrete_light", -9.0, 9.0, q["y"] - HV_GIRDER - 2.6, q["y"] - HV_GIRDER, *sorted((-way * 0.65, way * 1.7))))
        if q["main"] is not None and kind == "pier" and count % 2 == 0:
            s.stand(i, hv_portal)


def hv_tables(at, nodes):
    solids, deck = [], []
    for q in nodes:
        t, y, c, w = q["t"], q["y"], (q["left"] + q["right"]) / 2, (q["right"] - q["left"]) / 2
        if q["kind"] == "pier":
            solids += [(c + s * (w - 3.2), t, 2.8, 2.8, y - HV_GIRDER) for s in (-1, 1)]
        elif q["kind"] == "little":
            solids += [(s * 7.9, t, 4.2, 4.2, y - 5.2) for s in (-1, 1)]
        elif q["kind"] == "kill":
            solids += [(x, t, 4.0, 2.4, y - 2.8) for x in (-8.0, 0.0, 8.0)]
        elif q["kind"].startswith("stone"):
            solids += [(s * 12.5, t, 2.6, 4.4, y + 8.0) for s in (-1, 1)] + [(x, t, 3.8, 4.0, y - 4.0) for x in (-6.4, 0.0, 6.4)]
        elif q["kind"] == "abutment":
            k = -2.0 if t > 0 else 2.0
            solids += [(c + s * w * 0.62, t + k, w * 0.4, 2.0, y - HV_GIRDER) for s in (-1, 1)] + [(c, t + k, w * 0.4, 2.0, y - HV_GIRDER)]
        little = HV_LITTLE[0] <= t <= HV_LITTLE[1]
        deck.append((t, y - (hv_bow(t) + 0.6 if little else HV_GIRDER)))
    heavy = ['network = "rail"', 'rail = "heavy"']
    decks = []
    if nodes[0]["main"] is not None:
        decks.append(("rail-corridor", heavy + ["tracks = 2", 'electrification = "overhead"', 'power = "12.5kV 60Hz"', "gauge_mm = 1435"],
                      [(q["main"], q["y"], q["t"]) for q in nodes]))
    if nodes[0]["freight"] is not None:
        decks.append(("rail-freight", heavy + ["tracks = 1", 'electrification = "none"', "gauge_mm = 1435", "speed_kmh = 16"],
                      [(q["freight"], q["y"], q["t"]) for q in nodes]))
    half = max(max(-q["left"], q["right"]) for q in nodes)
    depth = 26.0 if any(q["kind"] == "little" for q in nodes) else 14.0
    return bridge_tables(at, solids, deck, round(half, 2), depth, decks)


def hv_even(a, b, n):
    return [a + (b - a) * k / n for k in range(1, n + 1)]


# The piers' places, metres from the arch bridge: spans of 26 to 30 m as the real ones (80 to 93 ft), clear of the streets
# and roads underneath (OSM).
HV_WARDS = hv_even(0.0, 356.0, 13) + hv_even(356.0, 592.0, 8) + [622.0] + hv_even(622.0, 842.0, 8)
HV_RANDALLS = hv_even(1194.0, 1845.0, 24)
HV_BRONX = hv_even(1951.0, 2235.0, 10) + [2266.0]
HV_BRONX_OWN = [26.0, 52.0, 78.0, 107.0, 136.0, 162.0, 191.0, 220.0, 246.0, 273.0, 300.0, 326.0, 353.0, 380.0, 406.0, 435.0, 464.0, 497.0]
HV_QUEENS_PIERS = (hv_even(0.0, 155.0, 6) + [181.0] + hv_even(181.0, 286.0, 4) + [312.0] + hv_even(312.0, 402.0, 3) + [428.0, 454.5, 481.0, 507.0,
                   534.0, 561.0, 587.0, 613.5, 640.0, 666.0, 693.0, 720.0, 746.0, 773.0, 800.0, 826.0, 853.0, 880.0, 906.0, 935.0, 964.0, 993.0,
                   1028.0] + hv_even(1028.0, 1127.0, 4) + [1153.0, 1175.5, 1198.0, 1247.0, 1273.0, 1299.0, 1325.0, 1356.0, 1387.0, 1413.0, 1444.0,
                   1475.0, 1501.0, 1533.5, 1566.0, 1595.0, 1625.0, 1656.0, 1682.0, 1698.0, 1727.0, 1784.0, 1829.0])


def hv_stations(places, start, kind="pier", halves=True):
    """(distance, kind) of the piers and, where the line curves, of the middles of the spans between them."""
    out, last = [], start
    for s in places:
        if halves:
            out.append(((last + s) / 2, "bend"))
        out.append((s, kind))
        last = s
    return out


def hv_west_nodes():
    first = hv_bridge_end(-1)
    path = hv_path(HvLine(HV_WEST, -1), -HV_FREIGHT_X, (HG_AXIS_X, HG_Z0), (0.0, -1.0))
    st = [(0.0, "bridge")] + hv_stations(HV_WARDS[:-1], 0.0) + [((HV_WARDS[-2] + 842.0) / 2, "bend"), (842.0, "stone-little")]
    for k in range(1, 21):                                          # the four spans, two panels of the trusses to a stretch
        s = 842.0 + 352.0 * k / 20
        st.append((s, "stone-little" if k == 20 else "little" if k % 5 == 0 else "panel"))
    st += hv_stations(HV_RANDALLS[:-1], 1194.0, halves=False) + [(1845.0, "stone-kill"), (1898.0, "kill"), (1951.0, "stone-kill")]
    st += hv_stations(HV_BRONX, 1951.0)
    out = [hv_node(path, -1, s, -s + 0.0, kind, first) for s, kind in st]
    for q in out:
        d = lerp_table([(HV_FORK, 4.4), (HV_FORK + 15.5, 2.5), (HV_FORK + 31.0, 0.9), (HV_FORK + 60.0, 0.0)], q["t"])
        q["main"], q["right"] = HV_MAIN_X + d, HV_HALF + d            # the corridor leaves the freight track's side
    a = out[0]                                                        # and at the arch bridge the tracks lie as on it
    for q in out:
        w = hv_ease(-q["t"] / HV_BLEND)
        q["freight"] = HG_FREIGHT_X + (HV_FREIGHT_X - HG_FREIGHT_X) * w
        q["main"] += (HG_MAIN_X - HV_MAIN_X) * (1 - w)
    assert a["freight"] == HG_FREIGHT_X
    return path, out[::-1]


def hv_queens_nodes():
    path = hv_path(HvLine(HV_QUEENS, 1), -HV_FREIGHT_X, (HG_AXIS_X, HG_Z1), (0.0, 1.0))
    st = [(0.0, "bridge")] + hv_stations(HV_QUEENS_PIERS[:-1], 0.0, halves=False) + [(HV_QUEENS_PIERS[-1], "abutment")]
    out = [hv_node(path, 1, s, s, kind, hv_bridge_end(1)) for s, kind in st]
    for q in out:
        w = hv_ease(q["t"] / HV_BLEND)
        q["freight"] = HG_FREIGHT_X + (HV_FREIGHT_X - HG_FREIGHT_X) * w
        q["main"] = HG_MAIN_X + (HV_MAIN_X - HG_MAIN_X) * w
    return out


def hv_own_nodes(fork, frame, line, off, track, left, right, key):
    """One of the two viaducts in the Bronx, from the fork's node on: `track` is its track's place across the fork's floor,
    `off` its structure's middle right of its line."""
    x, z, brg = frame
    b = math.radians(brg - HG_HEADING)
    n = (math.cos(b), -math.sin(b))                                   # right of the fork, in the frame of HG_AT
    middle = track + off
    start = (x + middle * n[0], z + middle * n[1])
    # The distance along the line of its point abreast of the start.
    s0 = min((k * 0.5 for k in range(int(line.cum[-1] * 2) - 1)), key=lambda s: math.hypot(line.beside(s, off)[0] - start[0], line.beside(s, off)[1] - start[1]))
    own = lambda s: line.beside(s0 + s, off)
    run = (-math.sin(b), -math.cos(b))
    end = line.cum[-1] - s0

    def path(s):
        px, pz = own(s)
        w = hv_ease(s / 60.0)
        jx, jz = start[0] + run[0] * s, start[1] + run[1] * s
        return jx + (px - jx) * w, jz + (pz - jz) * w

    lat, lon = hv_game_point(fork, middle)
    st = [(0.0, "fork")] + hv_stations(HV_BRONX_OWN[:3], 0.0) + hv_stations(HV_BRONX_OWN[3:-1], HV_BRONX_OWN[2], halves=False)
    st.append((min(HV_BRONX_OWN[-1], round(end, 1)), "abutment"))
    out = [hv_node(path, -1, s, HV_FORK - s, kind, (lat, lon, brg)) for s, kind in st]
    for q in out:
        q["left"], q["right"], q["freight"], q["main"] = left, right, None, None
        q[key] = -off
    return out[::-1]


def hv_register_all():
    path, west = hv_west_nodes()
    t = lambda a, b: [q for q in west if a <= q["t"] <= b]
    rail = dict(rail_speed_kmh=97, datum="sea")
    tail = " The Northeast Corridor's two electrified tracks and the freight track carry on along it from the arch."
    hv_register(
        "hell-gate-bridge-queens", "Hell Gate Bridge, Queens viaduct",
        "The long viaduct that brings the railway down from the Hell Gate Bridge across Astoria, built with it: 1.8 km of red plate "
        "girders on tall arched piers of concrete, over some twenty streets, the elevated subway and the Grand Central Parkway, to the "
        "embankment beyond." + tail,
        "way/340283552", hv_queens_nodes(), hv_draw, hv_tables, rail)
    wards = t(HV_LITTLE[0], 0.0)
    hv_register(
        "hell-gate-bridge-wards-island", "Hell Gate Bridge, Wards Island viaduct",
        "The approach to the Hell Gate Bridge across Wards Island, built with it: thirty spans of red plate girders in a wide curve on "
        "arched concrete piers up to 36 m high, and the bridge over the Little Hell Gate, since filled in: four spans whose trusses hang "
        "under the floor like bows, on pairs of round piers between stone towers." + tail,
        "way/1256780010", wards, hv_draw, hv_tables, rail)
    rand = t(HV_FORK, HV_LITTLE[0])
    hv_register(
        "hell-gate-bridge-randalls-island", "Hell Gate Bridge, Randalls Island viaduct",
        "The approach to the Hell Gate Bridge across Randalls Island, built with it: red plate girders on arched concrete piers, and the bridge "
        "over the Bronx Kill, two spans of through trusses between blocks of stone. On the Bronx shore the viaduct forks in two." + tail,
        "way/1256780010", rand[:-1] + [dict(rand[-1], kind="end")], hv_draw, hv_tables, rail)
    fork = west[0]
    frame = path(-HV_FORK) + (fork["brg"],)
    hv_register(
        "hell-gate-bridge-bronx", "Hell Gate Bridge, Bronx viaduct",
        "The end of the Hell Gate Bridge's approaches in the Bronx: a viaduct of red plate girders over the streets of Port Morris, with the two "
        "electrified tracks of the Northeast Corridor.",
        "way/1025016756", hv_own_nodes(fork, frame, HvLine(HV_NEC, -1), 0.0, fork["main"], -5.6, 5.6, "main"), hv_draw, hv_tables, rail)
    hv_register(
        "hell-gate-bridge-bronx-freight", "Hell Gate Bridge, Bronx freight viaduct",
        "The end of the Hell Gate Bridge's approaches in the Bronx: the viaduct of red plate girders that takes the freight track down over the "
        "streets of Port Morris, beside that of the Northeast Corridor. Built for two tracks, it has one left.",
        "way/5703125", hv_own_nodes(fork, frame, HvLine(HV_WEST, -1), -1.8, fork["freight"], -5.6, 5.2, "freight"), hv_draw, hv_tables,
        dict(rail_speed_kmh=16, datum="sea"))


hv_register_all()
PACK["sites"][HG_ID] = {
    "name": "Hell Gate Bridge", "real_name": "Hell Gate Bridge", "main": HG_ID,
    "description": "New York's railway crossing of the Hell Gate as one landmark, 4.9 km long: the steel arch over the strait and the viaducts of its "
                   "approaches, from Astoria in Queens across Wards and Randalls Islands to the Bronx.",
    "pieces": ["hell-gate-bridge-queens", HG_ID, "hell-gate-bridge-wards-island", "hell-gate-bridge-randalls-island", "hell-gate-bridge-bronx",
               "hell-gate-bridge-bronx-freight"], "ground": None}


# =============================================================================
# Facades along an outline
# =============================================================================

def edges_of(pts):
    """Each edge of a simple polygon: its start, its direction, its outward side and its length."""
    n = len(pts)
    area = math.fsum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
    sign = 1.0 if area > 0 else -1.0
    out = []
    for i in range(n):
        p, q = pts[i], pts[(i + 1) % n]
        dx, dz = q[0] - p[0], q[1] - p[1]
        length = math.hypot(dx, dz)
        if length > 0.05:
            out.append((p, (dx / length, dz / length), (sign * dz / length, -sign * dx / length), length))
    return out


def pane(m, mat, edge, a0, a1, y0, y1, proud=0.08):
    """A flat panel (a window, a band) on a wall: a0..a1 along the edge, proud of it."""
    p, d, o, _ = edge
    pts = [(p[0] + d[0] * a + o[0] * proud, y, p[1] + d[1] * a + o[1] * proud) for a, y in ((a0, y0), (a1, y0), (a1, y1), (a0, y1))]
    m.face(mat, pts, (pts[0][0] - o[0], (y0 + y1) / 2, pts[0][2] - o[1]))


def block_on(m, mat, edge, a0, a1, y0, y1, proud, back=0.1):
    """A box standing against a wall: a0..a1 along the edge, proud of it."""
    p, d, o, _ = edge
    c = [(a0, -back), (a1, -back), (a1, proud), (a0, proud)]
    q = [(p[0] + d[0] * a + o[0] * b, p[1] + d[1] * a + o[1] * b) for a, b in c]
    m.solid(mat, [(x, y0, z) for x, z in q] + [(x, y1, z) for x, z in q],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def bays(length, spacing, margin):
    """The middles of the bays along a wall."""
    n = int((length - 2 * margin) / spacing + 0.5)
    return [length / 2 + (k - (n - 1) / 2) * spacing for k in range(n)]


# =============================================================================
# Chrysler Building, New York (1930)
# =============================================================================

CHR_ID = "chrysler-building"
CHR_AT = (40.75163, -73.97537)                   # the origin of the outlines below, inside the building
CHR_HEADING = 299.0                              # the front on Lexington Avenue (the OSM outline's side)
CHR_H = 318.9                                    # Wikidata, the spire's tip
CHR_ROOF = 282.0                                 # the top of the crown's last part (OSM)
CHR_C = (-1.15, -4.25)                           # the tower's axis (OSM way 260904072)
# The setbacks, from the OSM building parts: (foot, top, outline), metres in the heading's axes.
CHR_STAGES = [
    (0.0, 15.0, [(-14.7, 9.9), (10.8, 9.9), (10.8, 27.8), (-14.7, 27.8)]),
    (0.0, 15.0, [(-14.7, -18.6), (10.8, -18.6), (10.8, -33.2), (-3.5, -29.1), (-14.7, -26.8)]),
    (0.0, 50.0, [(-14.7, 27.8), (-14.7, -26.8), (-24.3, -25.4), (-33.6, -24.0), (-33.3, 27.8)]),
    (0.0, 50.0, [(10.8, 27.8), (29.4, 27.9), (29.4, -36.0), (20.6, -35.9), (10.8, -33.2)]),
    (50.0, 70.0, [(-14.7, 22.1), (-27.2, 21.9), (-27.4, -25.0), (-24.3, -25.4), (-14.7, -26.8)]),
    (50.0, 70.0, [(10.8, 22.1), (23.7, 22.2), (23.3, -30.0), (10.8, -30.1)]),
    (70.0, 80.0, [(-14.7, 19.2), (-24.7, 19.2), (-24.3, -25.4), (-14.7, -26.8)]),
    (70.0, 80.0, [(10.8, 19.3), (20.9, 19.3), (20.9, -27.4), (10.8, -27.4)]),
    (80.0, 90.0, [(-14.7, 9.9), (-21.6, 9.9), (-21.6, -18.6), (-14.7, -18.6)]),
    (80.0, 90.0, [(10.8, 9.9), (17.9, 9.9), (17.9, -18.6), (10.8, -18.6)]),
]
CHR_X0, CHR_X1, CHR_Z0, CHR_Z1 = -18.9, 16.1, -18.6, 9.9      # the tower to 185 m (OSM)
CHR_SHOULDER, CHR_EAGLES = 185.0, 199.0          # the corners' tops, and the ledge with the eagles (OSM)
# The tower between them, its corners cut back (OSM way 196647416).
CHR_NOTCHED = [(8.5, 9.9), (8.5, 8.5), (11.2, 5.4), (16.1, 5.4), (16.1, -13.7), (11.3, -13.8), (8.4, -17.1), (8.4, -18.6),
               (-11.1, -18.6), (-11.1, -17.2), (-13.5, -13.8), (-18.9, -13.8), (-18.9, 5.2), (-13.9, 5.2), (-10.7, 8.2), (-10.7, 9.9)]
# The crown's arches on each face, from the OSM parts: (width, depth, top, springing); the springings are estimates.
CHR_ARCHES = [(13.5, 28.6, 227.0, 216.0), (14.6, 26.4, 228.0, 216.5), (15.8, 24.2, 229.0, 217.0), (20.8, 22.3, 235.0, 221.0),
              (19.1, 20.5, 242.0, 228.0), (16.2, 17.4, 249.0, 236.0), (12.9, 13.9, 256.0, 244.0), (9.3, 9.9, 262.0, 252.0),
              (7.6, 8.2, 267.0, 258.0), (5.5, 5.9, 272.0, 264.0)]
CHR_EAGLE_AT = [(-20.3, 6.2), (-20.0, -15.3), (-12.2, -20.0), (-12.0, 11.1), (9.6, -19.8), (9.6, 11.3), (17.2, 6.9), (17.5, -14.7)]
CHR_CAP_AT = [(-21.6, -18.6), (-21.6, 9.9), (17.9, -18.6), (17.9, 9.9)]
CHR_FLOOR = 3.6                                  # a storey (estimate: 77 storeys)


def chr_arch(w, top, spring, a):
    """The point of an arch at the angle a from its right springing: across, height."""
    return w / 2 * math.cos(a), spring + (top - spring) * math.sin(a)


def chr_inside(x, y, w, top, spring):
    """The across position x at the height y, kept a little inside the arch's edge."""
    u = max(0.0, (y - spring) / (top - spring))
    edge = w / 2 * math.sqrt(max(0.0, 1 - u * u)) - 0.3
    return max(-edge, min(edge, x))


def chr_vault(m, w, d, top, spring, axis, n=14):
    """A vault through the crown along one axis, its arched ends d apart."""
    prof = [(w / 2, CHR_EAGLES)] + [chr_arch(w, top, spring, math.pi * k / n) for k in range(n + 1)] + [(-w / 2, CHR_EAGLES)]
    k = len(prof)
    pts = []
    for e in (-1, 1):
        for a, y in prof:
            pts.append((CHR_C[0] + a, y, CHR_C[1] + e * d / 2) if axis == "z" else (CHR_C[0] + e * d / 2, y, CHR_C[1] + a))
    m.solid("aluminium", pts, [tuple(range(k)), tuple(range(k, 2 * k))] + [(i, (i + 1) % k, k + (i + 1) % k, k + i) for i in range(k)])


def chr_on_face(axis, e, d, a, y):
    """A point on an arched face: a across, y up, on the face e of the axis, just proud of it."""
    s = e * (d / 2 + 0.09)
    return (CHR_C[0] + a, y, CHR_C[1] + s) if axis == "z" else (CHR_C[0] + s, y, CHR_C[1] + a)


def chr_crown(m):
    for w, d, top, spring in CHR_ARCHES:
        chr_vault(m, w, d, top, spring, "z")
        chr_vault(m, w, d, top, spring, "x")
    centre = (CHR_C[0], 235.0, CHR_C[1])
    for axis in ("z", "x"):
        for e in (-1, 1):
            # The triangular windows, set as rays in each arch over the one before it.
            for (w0, _, t0, s0), (w1, d1, t1, s1), n in zip(CHR_ARCHES[2:], CHR_ARCHES[3:], (9, 9, 7, 7, 5, 5, 3)):
                for k in range(n):
                    a = math.radians(14.0 + 152.0 * k / (n - 1))
                    ax, ay = chr_arch(w0, t0, s0, a)
                    bx, by = chr_arch(w1, t1, s1, a)
                    dx, dy = bx - ax, by - ay
                    size = math.hypot(dx, dy)
                    if size < 1.2:
                        continue
                    px, py = -dy / size, dx / size
                    half = min(1.15, 0.32 * size, 1.9 * w1 / n / 2)
                    f0, f1 = 0.14, 0.84
                    tri = [(ax + dx * f0 + px * half, ay + dy * f0 + py * half), (ax + dx * f0 - px * half, ay + dy * f0 - py * half),
                           (ax + dx * f1, ay + dy * f1)]
                    tri = [(chr_inside(x, y, w1, t1, s1), y) for x, y in tri]
                    m.face("window", [chr_on_face(axis, e, d1, x, y) for x, y in tri], centre)
            # The tall windows in the lowest arch, over the shaft's strips.
            w, d, top, spring = CHR_ARCHES[0]
            for k in range(-2, 3):
                x = k * 2.35
                y1 = spring + (top - spring) * math.sqrt(max(0.0, 1 - (2 * (abs(x) + 0.7) / w) ** 2)) - 1.0
                m.face("window", [chr_on_face(axis, e, d, a, y) for a, y in ((x - 0.7, 201.5), (x + 0.7, 201.5), (x + 0.7, y1), (x - 0.7, y1))], centre)
            for y in (212.0, 238.0, 258.0):
                p = chr_on_face(axis, e, 30.0 if y < 220 else 24.0 if y < 250 else 14.0, 0.0, y)
                lamp_light(CHR_ID, p[0], y, p[2])


def chr_bird(m, x, z, y, reach, r):
    """A steel eagle's head on a corner, looking out along the diagonal."""
    dx, dz = x - CHR_C[0], z - CHR_C[1]
    dx, dz = math.copysign(math.sqrt(0.5), dx), math.copysign(math.sqrt(0.5), dz)
    neck = (x - dx * 1.6, y - 0.4, z - dz * 1.6)
    head = (x + dx * reach * 0.45, y + 0.5, z + dz * reach * 0.45)
    m.tube("aluminium", neck, head, r * 1.25, r, seg=6)
    m.tube("aluminium", head, (head[0] + dx * reach * 0.5, y + 0.1, head[2] + dz * reach * 0.5), r * 0.9, 0.12, seg=6)
    for s in (-1, 1):
        m.beam("aluminium", (neck[0] + s * dz * 0.4, y - 0.2, neck[2] - s * dx * 0.4), (neck[0] + s * dz * 1.7 - dx * 0.8, y + 0.4, neck[2] - s * dx * 1.7 - dz * 0.8), 0.5)


def chrysler_real(m):
    # The setbacks of white brick, a grey band at each top, windows storey by storey.
    for y0, y1, pts in CHR_STAGES:
        low = y0 == 0.0
        if low:
            outline_prism(m, "concrete_dark", pts, 0.0, 5.0)
        outline_prism(m, "whitewash", pts, 5.0 if low else y0, y1, roof="concrete")
        n = int((y1 - y0 - (6.0 if low else 1.0)) / CHR_FLOOR)
        base = y1 - 1.4 - n * CHR_FLOOR
        for edge in edges_of(pts):
            length = edge[3]
            pane(m, "concrete", edge, 0.0, length, y1 - 1.1, y1 - 0.2)
            if length < 4.0:
                continue
            cs = bays(length, 2.9, 0.6)
            for c in cs:
                for k in range(n):
                    pane(m, "window", edge, c - 0.8, c + 0.8, base + k * CHR_FLOOR + 0.9, base + k * CHR_FLOOR + 2.9)
                if low:
                    pane(m, "glass", edge, c - 1.1, c + 1.1, 0.6, 4.2)
    # The tower: strips of windows up the middle of each face, banded corners.
    outline_prism(m, "whitewash", [(CHR_X0, CHR_Z0), (CHR_X1, CHR_Z0), (CHR_X1, CHR_Z1), (CHR_X0, CHR_Z1)], 14.0, CHR_SHOULDER, roof="aluminium")
    outline_prism(m, "whitewash", CHR_NOTCHED, CHR_SHOULDER, CHR_EAGLES, roof="aluminium")
    rect = edges_of([(CHR_X0, CHR_Z0), (CHR_X1, CHR_Z0), (CHR_X1, CHR_Z1), (CHR_X0, CHR_Z1)])
    for edge in rect:
        p, d, o, length = edge
        cut = 7.9 if length > 30.0 else 4.8
        mid = [length / 2 + k * 2.35 for k in range(-3 if length > 30.0 else -2, 4 if length > 30.0 else 3)]
        y0 = 16.5 if length > 30.0 else 91.0
        for c in mid:
            pane(m, "window", edge, c - 0.7, c + 0.7, y0, CHR_EAGLES - 2.5)
        m0, m1 = mid[0] - 0.7, mid[-1] + 0.7
        for k in range(int((CHR_EAGLES - 4.0 - y0) / (2 * CHR_FLOOR))):          # spandrels across the strips
            y = y0 + 3.0 + k * 2 * CHR_FLOOR
            pane(m, "render_grey", edge, m0, m1, y, y + 0.9, 0.14)
        for a0, a1 in ((0.9, cut - 0.5), (length - cut + 0.5, length - 0.9)):
            for k in range(int((CHR_SHOULDER - 2.0 - 91.0) / CHR_FLOOR)):
                y = 91.5 + k * CHR_FLOOR
                pane(m, "window", edge, a0, a1, y + 0.8, y + 2.5)
            pane(m, "aluminium", edge, 0.0, length, CHR_SHOULDER - 1.0, CHR_SHOULDER, 0.12)
    for edge in edges_of(CHR_NOTCHED):
        pane(m, "aluminium", edge, 0.0, edge[3], CHR_EAGLES - 1.0, CHR_EAGLES, 0.14)
    # The eagles at the foot of the crown and the winged radiator caps over the 31st floor.
    for x, z in CHR_EAGLE_AT:
        chr_bird(m, x, z, CHR_EAGLES, 2.6, 0.75)
    for x, z in CHR_CAP_AT:
        chr_bird(m, x, z, 90.6, 3.4, 1.0)
    chr_crown(m)
    # The spire through the crown's top.
    m.frustum("aluminium", CHR_C[0], CHR_C[1], 2.5, 1.5, 266.0, CHR_ROOF, seg=8)
    m.frustum("aluminium", CHR_C[0], CHR_C[1], 1.5, 0.12, CHR_ROOF, CHR_H, seg=8)
    # The entrance on Lexington Avenue: a tall splayed portal in black granite, and its canopy of light.
    x = -1.95
    z = 27.8
    m.solid("paint_black", [(x - 5.0, 0.0, z - 0.3), (x + 5.0, 0.0, z - 0.3), (x + 5.0, 0.0, z + 0.35), (x - 5.0, 0.0, z + 0.35),
                            (x - 3.4, 13.0, z - 0.3), (x + 3.4, 13.0, z - 0.3), (x + 3.4, 13.0, z + 0.35), (x - 3.4, 13.0, z + 0.35)],
            [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.box("glass", x - 3.0, x + 3.0, 0.2, 10.8, z + 0.3, z + 0.45)
    for k in range(5):
        m.box("aluminium", x - 3.0, x + 3.0, 2.8 + k * 2.0, 2.95 + k * 2.0, z + 0.4, z + 0.55)
    for s in (-1, 1):
        lamp_light(CHR_ID, x + s * 4.0, 5.0, z + 2.0)


def chrysler_build(m):
    chrysler_real(m)
    finish(m, CHR_ID)


CHR_LAT2, CHR_LON2 = origin_at(chrysler_build, CHR_ID, CHR_AT[0], CHR_AT[1], CHR_HEADING)


@landmark(
    CHR_ID, "Chrysler Building",
    "The Art Deco skyscraper on Lexington Avenue in Manhattan by William Van Alen, completed in 1930 and for a few months the "
    "world's tallest building: a tower of white brick rising from its setbacks, steel eagles at its corners, a crown of "
    "stainless steel arches with triangular windows like a sunburst, and a spire to 318.9 m.",
    "Chrysler Building",
    dict(latitude=CHR_LAT2, longitude=CHR_LON2, heading_deg=CHR_HEADING, osm="way/42500770"),
    storeys=77, jobs=6000, basement_levels=2, depth_m=12.0)
def chrysler_building(m):
    chrysler_build(m)


EXTRA[CHR_ID] = "\n".join([
    # An office building (OSM building:use=office): its lobby is what visitors see. No fee or hours are tagged; the
    # capacity and the stay are estimates.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 1000",
    "stay = 20",
    "outdoor = false",
    'owner = "private"',
    "",
])


# =============================================================================
# Washington Monument, Washington (1884)
# =============================================================================

WM_ID = "washington-monument"
WM_LAT, WM_LON = 38.889475, -77.0352421          # the middle of the obelisk's base (OSM way 766761337)
WM_HEADING = 90.0                                # the entrance, on the east side (OSM way 897141356)
WM_H = 169.046                                   # Wikidata (OSM 169.294)
WM_POINT = 16.76                                 # the pyramid at the top (OSM roof:height)
WM_HALF, WM_HALF_TOP = 8.5, 5.25                 # half the base (OSM, 17.0 m) and half the shaft's top (estimate)
WM_CHANGE = 46.0                                 # where the marble's shade changes (estimate)
WM_FLAGS, WM_FLAG_R = 50, 36.6                   # the flagpoles round it (OSM nodes)


def monument_real(m):
    shaft = WM_H - WM_POINT
    half = lambda y: WM_HALF + (WM_HALF_TOP - WM_HALF) * y / shaft
    m.frustum("paving", 0.0, 0.0, 40.5, 40.5, 0.0, 0.15, seg=48)
    m.frustum("concrete_light", 0.0, 0.0, 33.0, 33.0, 0.15, 0.2, seg=48)
    m.frustum("paving", 0.0, 0.0, 30.5, 30.5, 0.2, 0.25, seg=48)
    m.taper("concrete_light", 2 * half(0.0), 2 * half(WM_CHANGE), 0.0, WM_CHANGE, -half(0.0), half(0.0), -half(WM_CHANGE), half(WM_CHANGE))
    h0, h1 = half(WM_CHANGE), half(shaft)
    m.taper("whitewash", 2 * h0, 2 * h1, WM_CHANGE, shaft, -h0, h0, -h1, h1)
    # The pyramid on top: two observation windows and two red lights on each face, the aluminium tip.
    tip = 0.35
    f = lambda y: h1 * (WM_H - y) / WM_POINT
    m.taper("whitewash", 2 * h1, 2 * tip, shaft, WM_H - tip * WM_POINT / h1, -h1, h1, -tip, tip)
    m.pyramid_roof("aluminium", -tip, tip, -tip, tip, WM_H - tip * WM_POINT / h1, tip * WM_POINT / h1)
    y0, y1 = shaft + 1.6, shaft + 2.7
    for face in range(4):
        def on(a, y, out):
            r = f(y) + out
            return ((a, y, r), (r, y, -a), (-a, y, -r), (-r, y, a))[face]
        for s in (-1, 1):
            c = s * 1.5
            m.face("window", [on(c - 0.5, y0, 0.05), on(c + 0.5, y0, 0.05), on(c + 0.5, y1, 0.05), on(c - 0.5, y1, 0.05)], (0.0, y0, 0.0))
            x, y, z = on(s * 1.5, y1 + 1.2, 0.05)
            m.cbox("beacon_red", x, z, 0.4, 0.4, y - 0.2, y + 0.2)
            beacon(WM_ID, m, x, y - 0.5, z, box=False)
    # The glazed entrance pavilion on the east side.
    m.box("concrete_light", -4.6, 4.6, 0.2, 0.6, 7.9, 19.1)
    m.box("glass", -4.4, 4.4, 0.6, 4.5, 7.9, 18.9)
    m.box("aluminium", -4.7, 4.7, 4.5, 5.0, 7.9, 19.2)
    for k in range(4):
        z = 10.2 + k * 2.9
        for s in (-1, 1):
            m.box("aluminium", s * 4.45 - 0.06, s * 4.45 + 0.06, 0.6, 4.5, z - 0.06, z + 0.06)
    m.box("door", -1.3, 1.3, 0.6, 3.2, 18.85, 18.98)
    # The ring of fifty flags.
    for k in range(WM_FLAGS):
        a = 2 * math.pi * (k + 0.5) / WM_FLAGS
        x, z = WM_FLAG_R * math.sin(a), WM_FLAG_R * math.cos(a)
        m.frustum("aluminium", x, z, 0.09, 0.05, 0.15, 8.0, seg=5)
        m.box("red_paint", x + 0.1, x + 2.4, 6.4, 7.8, z - 0.03, z + 0.03)
        for y in (6.6, 7.0):
            m.box("trim_white", x + 0.1, x + 2.42, y, y + 0.2, z - 0.05, z + 0.05)
        m.box("paint_navy", x + 0.1, x + 1.1, 7.1, 7.82, z - 0.06, z + 0.06)
    for sx in (-1, 1):
        for sz in (-1, 1):
            lamp_light(WM_ID, sx * 26.0, 1.0, sz * 26.0)


def monument_build(m):
    monument_real(m)
    finish(m, WM_ID)


WM_LAT2, WM_LON2 = origin_at(monument_build, WM_ID, WM_LAT, WM_LON, WM_HEADING)


@landmark(
    WM_ID, "Washington Monument",
    "The marble obelisk on the National Mall in Washington to the first president, begun in 1848 and finished in 1884: 169 m "
    "high, its stone changing shade where the work stopped for years, with windows at the foot of its point and fifty flags "
    "in a ring round it. A lift takes visitors up; entry is by timed tickets, free on the day.",
    "Washington Monument",
    dict(latitude=WM_LAT2, longitude=WM_LON2, heading_deg=WM_HEADING, osm="way/766761337"),
    storeys=1, jobs=30, basement_levels=1, depth_m=11.0)
def washington_monument(m):
    monument_build(m)


EXTRA[WM_ID] = "\n".join([
    # OSM: a timed ticket, 1 dollar only when booked online or by telephone, so entry is taken as free; no hours are
    # tagged. The capacity and the stay are estimates.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 1500",
    "stay = 60",
    "outdoor = false",
    'owner = "state"',
    "",
])


# =============================================================================
# United States Capitol, Washington (begun 1793)
# =============================================================================

CAP_ID = "united-states-capitol"
CAP_AT = (38.8898, -77.00907)                    # the origin of the outlines below, under the dome
CAP_HEADING = 90.0                               # the East Front, with the three great stairs
CAP_H = 88.0                                     # Wikidata (OSM 87.6 m), the top of the statue
CAP_WALL = 21.2                                  # the walls of the middle block and of the wings (OSM)
CAP_FLOOR = 7.0                                  # the main floor over the ground floor (estimate; OSM's stairs 8 m)
CAP_C = (-0.5, -0.2)                             # the dome's axis (OSM)
# The middle block (OSM way 657315658), its east side kept back behind the portico's columns, and the two wings (ways
# 311181727, the Senate, and 311181726, the House) likewise.
CAP_MIDDLE = [(65.9, -7.6), (66.1, 23.4), (52.2, 23.5), (52.2, 29.5), (24.5, 29.6), (-26.5, 29.6), (-26.5, 30.2), (-53.5, 30.4),
              (-54.6, 23.5), (-68.8, 23.5), (-68.9, -7.3), (-54.3, -7.4), (-54.4, -17.9), (-27.7, -18.0), (-27.8, -40.0),
              (-17.5, -40.1), (-17.5, -43.5), (15.4, -43.6), (15.4, -39.7), (25.5, -39.8), (25.6, -17.8), (52.2, -17.9), (52.3, -7.6)]
CAP_SENATE = [(-68.9, -7.3), (-68.7, 36.0), (-112.6, 36.0), (-112.7, 20.1), (-115.8, 20.1), (-115.9, -18.3), (-112.5, -18.3),
              (-112.6, -36.1), (-106.8, -36.2), (-106.8, -39.3), (-73.5, -39.5), (-73.5, -36.0), (-69.1, -36.1)]
CAP_HOUSE = [(66.1, 36.0), (65.8, -36.1), (71.7, -36.1), (71.6, -39.1), (104.6, -39.3), (104.7, -36.0), (109.9, -36.1),
             (110.0, -17.7), (113.0, -17.7), (113.2, 18.9), (109.4, 18.9), (109.5, 36.0)]
# The terrace round it (OSM way 904789847, height 1).
CAP_TERRACE = [(-132.4, 34.3), (-131.1, -44.1), (-134.3, -44.2), (-134.4, -58.2), (-120.5, -58.5), (-120.5, -54.9), (-60.9, -54.8),
               (-61.0, -70.3), (-37.1, -69.9), (-37.1, -67.3), (-20.2, -67.4), (-20.2, -73.1), (17.2, -73.3), (17.1, -67.6),
               (34.1, -67.8), (34.2, -70.1), (57.9, -70.3), (57.9, -55.0), (117.1, -55.2), (117.1, -58.5), (130.9, -58.6),
               (131.1, -44.5), (127.9, -44.4), (128.1, 34.1)]
CAP_TERRACE_H = 1.0
# The rotunda's square foot, its corners cut (OSM way 507459324).
CAP_FOOT = [(10.4, 21.0), (-13.2, 21.0), (-13.2, 17.9), (-19.0, 12.3), (-22.0, 12.3), (-22.1, -12.1), (-19.0, -12.1), (-13.4, -17.9),
            (-13.4, -20.8), (11.0, -20.9), (11.0, -18.7), (17.7, -12.3), (19.7, -12.3), (19.8, 12.1), (17.1, 12.2), (10.4, 18.7)]


def column(m, x, z, r, y0, y1, seg=8):
    """A column with its base and capital."""
    m.box("trim_white", x - r * 1.35, x + r * 1.35, y0, y0 + 0.4, z - r * 1.35, z + r * 1.35)
    m.frustum("trim_white", x, z, r, r * 0.86, y0 + 0.4, y1 - 0.8, seg=seg)
    m.box("trim_white", x - r * 1.4, x + r * 1.4, y1 - 0.8, y1, z - r * 1.4, z + r * 1.4)


def cap_walls(m, pts):
    """Marble walls on an outline: the ground floor, two rows of windows between pilasters, the entablature and a balustrade."""
    outline_prism(m, "whitewash", pts, 0.0, CAP_WALL - 1.2, roof="concrete_light")
    for edge in edges_of(pts):
        length = edge[3]
        block_on(m, "trim_white", edge, -0.3, length + 0.3, CAP_FLOOR - 0.6, CAP_FLOOR, 0.35)
        block_on(m, "trim_white", edge, -0.6, length + 0.6, CAP_WALL - 2.6, CAP_WALL - 1.2, 0.7)
        block_on(m, "trim_white", edge, 0.0, length, CAP_WALL - 1.2, CAP_WALL, 0.0, 0.5)
        if length < 5.0:
            continue
        cs = bays(length, 4.3, 0.7)
        for c in cs:
            pane(m, "window", edge, c - 0.7, c + 0.7, 2.4, 4.9)
            pane(m, "window", edge, c - 0.75, c + 0.75, 8.4, 12.2)
            pane(m, "window", edge, c - 0.7, c + 0.7, 14.2, 16.4)
        for c in [cs[0] - 2.15] + [c + 2.15 for c in cs]:
            block_on(m, "trim_white", edge, c - 0.45, c + 0.45, CAP_FLOOR, CAP_WALL - 2.6, 0.4)


def cap_portico(m, x0, x1, zw, z, cols, pediment, second=False):
    """An open portico before the wall zw: its floor, the columns at z, the entablature and, when asked for, a pediment."""
    m.box("whitewash", x0, x1, 0.0, CAP_FLOOR, zw - 0.5, z)
    m.box("trim_white", x0 - 0.3, x1 + 0.3, CAP_FLOOR - 0.6, CAP_FLOOR, zw - 0.5, z + 0.3)
    n = max(1, int(round((x1 - x0) / 4.3)))
    for k in range(n):
        c = x0 + (k + 0.5) * (x1 - x0) / n
        m.box("window", c - 0.8, c + 0.8, 1.4, 4.9, z - 0.05, z + 0.07)
    y1 = CAP_WALL - 2.6
    for k in range(cols):
        x = x0 + 1.1 + (x1 - x0 - 2.2) * k / (cols - 1)
        column(m, x, z - 1.1, 0.75, CAP_FLOOR, y1)
        if second:
            column(m, x, zw + 1.6, 0.75, CAP_FLOOR, y1, seg=6)
    m.box("trim_white", x0, x1, y1, CAP_WALL, zw - 0.5, z)
    m.box("trim_white", x0 - 0.5, x1 + 0.5, CAP_WALL - 1.5, CAP_WALL - 1.0, zw - 0.5, z + 0.5)
    if pediment:
        xm = (x0 + x1) / 2
        p = [(x0 - 0.5, CAP_WALL, zw - 9.0), (x1 + 0.5, CAP_WALL, zw - 9.0), (x1 + 0.5, CAP_WALL, z + 0.5), (x0 - 0.5, CAP_WALL, z + 0.5),
             (xm, CAP_WALL + 3.8, zw - 9.0), (xm, CAP_WALL + 3.8, z + 0.5)]
        m.solid("trim_white", p, [(0, 1, 2, 3), (0, 1, 4), (2, 3, 5), (0, 3, 5, 4), (1, 2, 5, 4)])
        q = [(x0 + 2.4, CAP_WALL + 0.45), (x1 - 2.4, CAP_WALL + 0.45), (xm, CAP_WALL + 3.0)]
        m.face("render_grey", [(x, y, z + 0.56) for x, y in q], (xm, CAP_WALL, z - 5.0))


def cap_stairs(m, x0, x1, z0, z1, h, cheek, n=16):
    """A flight from the height h at z0 down to the ground at z1, between two cheek walls."""
    for k in range(n):
        m.box("concrete_light", x0, x1, 0.0, h * (n - k) / n - h / n * 0.02, z0 + (z1 - z0) * k / n, z0 + (z1 - z0) * (k + 1) / n)
    zm = z0 + (z1 - z0) * 0.55
    for s, x in ((-1, x0), (1, x1)):
        a0, a1 = sorted((x, x + s * cheek))
        m.box("whitewash", a0, a1, 0.0, h, z0 - 0.1, zm)
        m.box("trim_white", a0 - 0.2, a1 + 0.2, h, h + 0.5, z0 - 0.1, zm + 0.2)
        m.box("whitewash", a0, a1, 0.0, h * 0.42, zm, z1)
        m.box("trim_white", a0 - 0.2, a1 + 0.2, h * 0.42, h * 0.42 + 0.4, zm, z1 + 0.2)
        xm = (a0 + a1) / 2
        m.frustum("iron", xm, z1 - 1.0, 0.16, 0.1, h * 0.42 + 0.4, h * 0.42 + 3.4, seg=6)
        m.ellipsoid("light_warm", xm, h * 0.42 + 3.8, z1 - 1.0, 0.5, 0.5, 0.5, seg=6, rings=4)
        lamp_light(CAP_ID, xm, h * 0.42 + 3.8, z1 - 1.0)


def cap_dome(m):
    cx, cz = CAP_C
    ring = lambda r0, r1, y0, y1, mat="whitewash", seg=36: m.frustum(mat, cx, cz, r0, r1, y0, y1, seg=seg)
    outline_prism(m, "whitewash", CAP_FOOT, CAP_WALL - 1.2, 26.4, roof="concrete_light")
    outline_prism(m, "trim_white", CAP_FOOT, 26.4, 27.0, roof="concrete_light")
    # The colonnade: 36 columns round the drum, on a skirt, carrying a cornice and a balustrade (OSM radius 18.9, 27 to 39.3 m).
    ring(18.9, 18.4, 27.0, 29.6)
    ring(18.7, 18.7, 29.6, 30.2, "trim_white")
    ring(15.0, 15.0, 30.2, 37.6)
    for k in range(36):
        a = 2 * math.pi * k / 36
        s, c = math.sin(a), math.cos(a)
        x, z = cx + 17.4 * s, cz + 17.4 * c
        m.frustum("trim_white", x, z, 0.6, 0.5, 30.2, 37.6, seg=6)
        b = 2 * math.pi * (k + 0.5) / 36
        s, c = math.sin(b), math.cos(b)
        for r, y0, y1, w in ((15.0, 31.4, 36.0, 0.75), (15.2, 41.6, 46.4, 0.7)):
            r = r * math.cos(math.pi / 36) + 0.08
            m.face("window", [(cx + r * s + t * c, y, cz + r * c - t * s) for t, y in ((-w, y0), (w, y0), (w, y1), (-w, y1))], (cx, y0, cz))
    ring(18.3, 18.6, 37.6, 39.3, "trim_white")
    ring(18.2, 18.2, 39.3, 40.3, "trim_white")
    # The upper drum with its tall windows between pilasters, and the attic (OSM: to 49.4 and 51.8 m).
    ring(15.2, 15.2, 40.3, 48.2)
    for k in range(36):
        a = 2 * math.pi * k / 36
        x, z = cx + 15.35 * math.sin(a), cz + 15.35 * math.cos(a)
        m.frustum("trim_white", x, z, 0.42, 0.42, 40.3, 48.2, seg=4)
    ring(16.0, 16.35, 48.2, 49.4, "trim_white")
    ring(14.7, 14.5, 49.4, 51.8)
    # The dome's shell, from a radius of 13.4 m at 51.8 m to the lantern's balcony at 65.3 m, with its ribs.
    prof = [(13.6, 51.8), (13.4, 54.2), (12.7, 56.8), (11.5, 59.3), (9.9, 61.6), (7.8, 63.7), (5.2, 65.4)]
    for (r0, y0), (r1, y1) in zip(prof, prof[1:]):
        ring(r0, r1, y0, y1)
    for k in range(18):
        a = 2 * math.pi * k / 18
        s, c = math.sin(a), math.cos(a)
        for (r0, y0), (r1, y1) in zip(prof, prof[1:]):
            m.beam("trim_white", (cx + r0 * s, y0, cz + r0 * c), (cx + r1 * s, y1, cz + r1 * c), 0.45)
    ring(5.35, 5.35, 65.3, 66.0, "trim_white", 24)
    ring(5.3, 5.3, 66.0, 67.3, "whitewash", 24)
    # The lantern: a round temple of twelve columns, its cap, and Freedom in bronze on top.
    ring(3.7, 3.5, 67.3, 70.2, "whitewash", 16)
    ring(1.9, 1.9, 70.2, 74.8, "window", 12)
    for k in range(12):
        a = 2 * math.pi * k / 12
        m.frustum("trim_white", cx + 2.8 * math.sin(a), cz + 2.8 * math.cos(a), 0.27, 0.24, 70.2, 74.8, seg=6)
    ring(3.5, 3.7, 74.8, 76.2, "trim_white", 16)
    ring(2.6, 1.5, 76.2, 78.6, "whitewash", 16)
    ring(1.5, 1.1, 78.6, 82.0, "slate", 12)
    ring(0.95, 0.6, 82.0, 85.4, "slate", 8)
    ring(0.6, 0.85, 85.4, 86.5, "slate", 8)
    ring(0.35, 0.4, 86.5, 87.3, "slate", 6)
    ring(0.5, 0.1, 87.3, CAP_H, "slate", 6)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        lamp_light(CAP_ID, cx + 20.5 * math.sin(a), 28.0, cz + 20.5 * math.cos(a))


def capitol_real(m):
    outline_prism(m, "whitewash", CAP_TERRACE, 0.0, CAP_TERRACE_H, roof="paving")
    # a low balustrade along the terrace's north, west and south sides
    for edge in edges_of(CAP_TERRACE):
        if edge[2][1] < 0.9:
            block_on(m, "trim_white", edge, 0.0, edge[3], CAP_TERRACE_H, CAP_TERRACE_H + 1.1, 0.0, 0.5)
    for pts in (CAP_MIDDLE, CAP_SENATE, CAP_HOUSE):
        cap_walls(m, pts)
    # The low hipped roofs of the wings and the two old saucer domes with their lanterns (OSM).
    for x0, x1 in ((-109.0, -73.0), (70.0, 106.0)):
        m.mansard("zinc", x0, x1, -32.5, 32.0, CAP_WALL - 1.2, 4.2, 13.0)
        m.box("zinc", (x0 + x1) / 2 - 4.0, (x0 + x1) / 2 + 4.0, CAP_WALL + 2.9, CAP_WALL + 3.6, -14.0, 14.0)
    for x, z in ((-39.9, 0.3), (37.6, -1.0)):
        m.frustum("whitewash", x, z, 11.3, 11.3, CAP_WALL - 1.2, 22.4, seg=24)
        m.frustum("zinc", x, z, 11.0, 7.6, 22.4, 24.2, seg=24)
        m.frustum("zinc", x, z, 7.6, 3.0, 24.2, 25.2, seg=24)
        m.frustum("trim_white", x, z, 2.7, 2.5, 25.0, 26.4, seg=12)
        m.frustum("zinc", x, z, 2.7, 0.0, 26.4, 27.6, seg=12)
    # The East Front: the long portico of the middle with its pediment, and a portico with a pediment on each wing.
    cap_portico(m, -26.5, 24.5, 29.6, 33.7, 12, False)
    cap_portico(m, -13.1, 10.6, 32.8, 36.9, 6, True)
    for a0, a1, b0, b1 in ((-111.8, -69.3, -102.4, -78.9), (66.4, 109.5, 75.7, 98.7)):
        cap_portico(m, a0, a1, 36.0, 40.6, 11, False)
        cap_portico(m, b0, b1, 39.8, 43.9, 6, True)
    # The stairs (OSM ways 1301380219, 1301380221 and 1301380220).
    cap_stairs(m, -11.0, 8.4, 36.9, 52.1, CAP_FLOOR, 2.2)
    cap_stairs(m, -100.6, -80.7, 43.9, 64.1, CAP_FLOOR, 2.4)
    cap_stairs(m, 77.5, 96.7, 43.9, 64.1, CAP_FLOOR, 2.4)
    # Doors behind the columns.
    for x, z in ((-1.25, 29.7), (-90.6, 36.1), (87.2, 36.1)):
        m.box("door", x - 1.5, x + 1.5, CAP_FLOOR, CAP_FLOOR + 5.0, z - 0.1, z + 0.12)
    cap_dome(m)


def capitol_build(m):
    capitol_real(m)
    finish(m, CAP_ID)


CAP_LAT2, CAP_LON2 = origin_at(capitol_build, CAP_ID, CAP_AT[0], CAP_AT[1], CAP_HEADING)


@landmark(
    CAP_ID, "United States Capitol",
    "The seat of the United States Congress on Capitol Hill in Washington, begun in 1793: a white marble building 229 m long, "
    "the Senate in its north wing and the House of Representatives in its south wing, porticoes and broad stairs on its East "
    "Front, and over the rotunda the great dome with the statue of Freedom, 88 m high. Open to visitors Monday to Saturday.",
    "United States Capitol",
    dict(latitude=CAP_LAT2, longitude=CAP_LON2, heading_deg=CAP_HEADING, osm="way/66418809"),
    storeys=3, jobs=3000, basement_levels=2, depth_m=12.0)
def united_states_capitol(m):
    capitol_build(m)


EXTRA[CAP_ID] = "\n".join([
    # OSM: tourism=attraction, opening_hours Mo-Sa 08:30-16:30, no fee tagged: entry is taken as free. The capacity and
    # the stay are estimates.
    "[attraction]",
    'kind = "landmark"',
    'points = "auto"',
    "capacity = 6000",
    "open = 8.5",
    "close = 16.5",
    'days = "mon-sat"',
    "stay = 90",
    "outdoor = false",
    'owner = "state"',
    "",
])


# =============================================================================
# Writing  (WRITING MARKER: new sections go above this block)
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/landmarks_us.py")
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
        text = f.read().replace("europe_city.py", "landmarks_us.py")
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
