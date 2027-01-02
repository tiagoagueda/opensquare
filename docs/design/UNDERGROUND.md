# Underground and resources design

Detailed design for geology, underground construction and natural
resources, built up from Tiago's answers. Decisions are dated; open points
are marked **Open**.

## Already decided (see roadmap Decisions)

- Subsurface geology (soil, soft rock, bedrock, water table) is set in the
  scenario and map editor, from real data or drawn by hand.
- Underground is as rich as above ground; tunnelling is easier in soft
  ground than in bedrock; resources lie at real depths.

## Geology (built 21 November 2026)

Every map has a geology layer: one unit per 64 m cell out of 15 European
units (alluvium, coastal marsh, dune sand, glacial till, clay vale, chalk,
limestone, sandstone, marl basin, granite, schist, volcanic, coal
measures, peat bog, salt basin), each a sequence of layers of 19 materials
down to bedrock, with a water table and possible deposits. Invented maps
generate it from their seed and terrain; real maps do the same from their
real terrain, corrected by OpenStreetMap wetlands, dunes and quarries,
until a real lithology map is imported; the scenario editor repaints it. The
model, the numbers and how other systems read it are in
[GEOLOGY.md](../GEOLOGY.md).

## Digging (decided 19 November 2026)

- The player chooses the construction method: cut-and-cover (cheap, but
  closes the surface above for the duration), tunnel boring machine
  (expensive to set up, fast in soft ground), drill-and-blast (for rock).
  The game recommends one from the geology along the route.
- **Depth and clashes.** Every underground object has a real 3D position
  and clearance envelope. New works are checked against existing pipes,
  cables, tunnels, stations and foundations: a route that crosses them is
  refused or must go deeper, shallower or around, or relocate what is in
  the way at a cost.

### How it is built (21 November 2026)

- **Code.** `Core/Underground` (plain C#, tested in `DotNet/`):
  `IGroundModel` (how hard the ground is to dig, `DigClass` soil / soft rock /
  hard rock, and the water table's depth) with `GroundModel.Current`, which
  the geology model sets when a map opens (until then a stand-in: soil to
  8 m, soft rock to 25 m, hard rock below, water table at sea level);
  `UndergroundVolume` (a true-scale clearance envelope: a box swept along a
  straight axis); `ClashCheck` (what new works run into, and the shift down,
  the shift up that keeps the cover, or the price of moving utility lines
  that clears it); `DigPlanner` (prices each method along a route and
  recommends the cheapest that can do it); `UndergroundSlice` (view modes and
  depth steps). `Simulation/Underground/UndergroundIndex` gathers every
  envelope from the city: lines under roads (at their module's offset and
  depth, with the clearance of their kind), buried lines, basements with a
  0.5 m raft, underground car parks and road tunnels.
- **Methods.** Cut and cover: cheapest when shallow, no deeper than a 25 m
  floor, closes the surface over its width while it lasts. Tunnel boring
  machine: 12 M€ and 120 days to bring in and set up, then 12 to 15 m a day
  in soil and soft rock (6 in hard rock); needs at least one diameter of
  cover. Drill and blast: rock only, 4 to 5 m a day, half a diameter of
  cover. Below the water table every method costs more and goes slower.
  Prices and speeds are `DigRates`, which a ruleset may replace.
- **Clashes.** Utility lines in the way are moved at a price (1 500 € a
  metre plus 10 m each side); foundations, car parks, stations and other
  tunnels stop the works, and the hint says how much deeper would clear
  them. Lines under the roads a new tunnel joins, and the tunnels it joins,
  do not count.
- **Road tunnels.** A fourth slope mode for roads: constant slope, on a
  viaduct where high and in a tunnel where the road runs at least its clear
  height plus a 1 m roof and 2 m of cover below the ground. The ground over
  the tunnel is left alone; the approaches are cut. The tunnel is priced
  with the method chosen (M in the road tool) or suggested, booked as road
  construction like viaducts. Roads cross over tunnels and tunnels under
  roads without a junction.
- **Tunnels under land and water (21 November 2026).** Bores sized from the
  lanes or tracks inside (one bore or twin bores with cross-passages),
  immersed tubes and boring under rivers and the sea, safety equipment and
  limits by ruleset, portals and lights drawn: see [../TUNNELS.md](../TUNNELS.md).
- **View.** U: see through the ground (everything below ground drawn in
  colour, fainter where something is in front), then cut the ground away to
  a depth (I and K, 0 to 100 m), drawn as the ground moved down, coloured by
  the ground at that depth and blue below the water table, with a 10 m grid.
  Hovering names what is under the cursor, its depths and its ground.
- **Open.** Construction time on site (the closed surface of cut and cover,
  the machine's progress) once roads take time to build; stations, malls,
  metro and utility tunnels as placed works; strata drawn from the geology
  model in the cut.

## Groundwater (decided 19 November 2026)

- Digging below the water table costs more (dewatering, sealing) and risks
  flooding and settlement that can damage buildings above.
- Water sources: rivers, groundwater (wells, from the geology), and the
  ocean through desalination plants.

## Underground space (decided 19 November 2026)

- Every building occupies at least one level below ground by default
  (basement, foundations). Its asset definition can increase this: taller
  buildings and bigger foundations go deeper.
- Stations, underground malls and car parks are placed by the player.

### Underground car parks (21 November 2026)

- The player chooses 1 to 5 basement levels (default 2), 3 m floor to
  floor; the car park goes 3 m a level plus a 1.5 m raft below ground, and
  holds 76 cars a level under a 40 x 50 m paved square.
- Each level below the first costs the ruleset's `deeper_level_premium`
  more a bay (15 % by default): deeper excavation, more shoring, more
  pumping.
- **Ground.** The geology at the site sets the price
  (`Excavation.GroundFactorBp`, see [GEOLOGY.md](../GEOLOGY.md)): 40 % of a
  car park's price is digging and ground support, which scales with the
  soil and rock down to its raft (granite costs about 4.5 times as much to
  dig as clay or sand); below the water table it also needs sealing and
  pumping, worst in sand and gravel. A box in wet sand costs about 30 %
  more, one in granite about 2.4 times. (Until 21 November 2026 a floor
  below mean sea level stood in for the water table at a flat +30 %.)
- It stands on no road, building or utility above it. Below ground it is
  checked against everything else (see "Clash checks for every kind of
  works" below): buried lines through it are diverted at the city's
  expense, added to its price; a tunnel, another car park, a station or a
  basement in the way refuses it.
- Building foundations take part in the clash checks above.

### Clash checks for every kind of works (issue #231, 27 November 2026)

Every underground work is checked against the others before it is built,
not only new road tunnels. `ClashCheck.Action` (in `Core/Underground`)
says what works of one kind do about a volume of another kind in their
way, and `ClashCheck.Judge` applies it (the first thing that cannot be
moved, and the length and price of the lines that can):

| New works | Utility line in the way | Basement | Car park, tunnel, station, anything else |
| --- | --- | --- | --- |
| Buried utility line | crosses it (ignored) | refused | refused |
| Underground car park | moved at a price | refused | refused |
| Building basement (growth) | ignored: the developer diverts it | ignored: plots keep neighbours apart | the building does not grow there |
| Road tunnel | moved at a price | refused (deeper suggested) | refused (deeper suggested) |
| Utility gallery | moved at a price | refused | refused; galleries joined end to end are one run |
| Landmark, building or public service put down by hand (`SitingCheck`) | moved at a price | ignored: kept apart above ground | refused, in god mode, the scenario editor and a new game too |

- **Lines.** `UtilityEditor.CheckLine` (the tool's preview and the build)
  lays the line where its ends will snap and checks it. Overhead lines pass.
- **Car parks.** `TransportEditor.Check` with the levels asked;
  `TransportEditor.CostCents(em, ...)` adds the diversions, which the
  build pays.
- **Basements.** `BuildingPlacement.Place` checks the new building's
  basement and raft (`UndergroundIndex.Foundation`) after its ground level
  is set and before the pad is graded; a clash means nothing grows on that
  plot this time, as on too steep a plot. Imported (OSM) buildings are not
  checked: they are what is there.
- **Placed landmarks and buildings (issue #1684, 25 December 2026).** A
  landmark that lies below ground (catacombs, a crypt, a cave fitted out
  for visitors) and any building put down by hand keep the box under
  their `[underground]` outline, from the ground down to `depth_m`, as a
  basement (`AssetUnderground`, `PlacedUnderground`, source
  `45 placed assets`): the "Basement" column above holds for them, with
  the same room kept clear, so a tunnel, a station box, a gallery, a car
  park or a buried line is refused there and a tunnel is offered a deeper
  route. Under a landmark the refusal says "Runs into what a landmark
  keeps below ground." On a slope the box goes from the highest ground
  under it to the lowest less its depth. What stays out: props (a tree's
  roots stop no tunnel), vehicles, transport buildings (a station
  building stands over its own tracks and its own station below ground),
  and a structure that carries a road or a railway and does not list its
  foundations (a bridge's outline is its whole deck; only its piers reach
  the ground). Two may still pass:
  the scenario editor and god mode (the underground view and the
  `underground` console command show the volume all the same), and a real map's
  import, whose streets and lines are built as mapped under a landmark
  placed before them. Nothing built is taken away by the rule: it is
  asked of new works only, so a mapped metro line under a real landmark
  stays. Placing a landmark over a tunnel is the other direction, below.
- **Public service buildings (issue #1688, 28 December 2026).** A hospital, a
  school, a shelter or any other service building keeps the same box under it
  (`ServiceUnderground`, source `48 public services`), so whatever is dug later
  is refused there as at a grown building's basement: "Runs into the basement
  of a public building: Hospital, Main Street." (the street is the nearest one
  within 40 m of the middle of its front, as placing it looks for one
  (`ServiceUnderground.StreetOf`, #2006), left out when there is none). Nobody passes: not god mode, the
  scenario editor, a new game or a real map's import either. What already runs
  under one in an older city stays, and nothing is billed for it. The list of
  buildings with rooms below ground is made again only when a service building
  or the asset catalog changes, and the index asks for it only with the other
  basements.
- **Placing over what is below ground (issue #1688, 28 December 2026).** The
  same boxes are checked the other way round when a landmark or a building is
  put down by hand, pasted, proposed, built as an upgrade or moved, when a
  public service building is put up (by the player, the state or the mayor's
  office: `PlaceServiceBuildingCommand.Below`), and when a new game places its
  real landmarks (`PlacingUnderground` asks, `SitingCheck` is the rule). A tunnel of any kind (road, railway, path, funicular, monorail,
  canal, at its dug size), a station, a car park, a mall or a gallery that a
  box cuts into refuses it, with no exceptions: in god mode and in the
  scenario editor as well. A refusal costs nothing.
  - *What and where.* The refusal names what is in the way ("A metro tunnel is
    in the way below ground."). A widened stretch of a railway tunnel where a
    burning train stops is called its rescue platforms, not a station. The tool shows it before the click: a red ring
    on the ground over each place where they meet and, in the underground view,
    the pieces in the way in red (`InTheWayMarks`; the ring is seen through a building on it): the props menu's tools, a
    copy or a blueprint held, and the service tool with its rows. A landmark's
    card has an eye button that goes there.
  - *The same marks for a tunnel being drawn (#2006).* Where a tunnel about to be
    dug meets a basement, a landmark or anything else that cannot be moved, the
    tool draws the ring on the tunnel's line there, and the piece in the way in
    red in the underground view: the road tool (roads, railways, metro and tram
    tracks, a roundabout below ground, a wider road in a standing tunnel), and
    the funicular, monorail and canal tunnel tools. `SitingCheck.Along` finds
    them; they come with the plan (`UndergroundTunnels.Result.Blocking`,
    `LineTunnelPlan.Blocking`, `RoundaboutPlan.CavernBlocking`,
    `TunnelLanePlan.Blocking`). The parallel tool does not plan its tunnels
    before the click, so it marks nothing.
  - *Landmarks in several units* are checked as one: a clash of any unit
    refuses the whole. The ground is taken as the landmark will have made it,
    by the tool as by the command.
  - *Pipes and cables* are moved at a car park's price
    (`ClashCheck.RelocatePerMetreCents`). The price is on the cursor's card and
    in the landmark's price before it is built (a refused one's price leaves it
    out), and whoever builds pays it, on `construction:landmarks`, for a public
    service on `construction:services`: the city's share, as of the building.
    Free in the scenario editor and in a new game. Undoing the building gives
    it back (`refund:landmarks`, `refund:services`), and so does undoing a move
    (`UndoMoveAssetCommand`): each machine keeps what
    was paid for which building with the undo's proof (`UndoLedger`). Putting
    back what an area bulldoze took does not charge it again, with the
    player's proof of having taken it; without one it is paid as by hand.
  - *Upgrades* answer only for the rooms the standing landmark does not have:
    what runs through those stays and is not paid for again. A station box or a
    car park is one volume however long, so it stays only over the places of
    the old rooms it ran into (and `SitingCheck.SamePlace`, a metre, round
    them): a new foundation elsewhere on it is refused. A moved building
    is checked anew where it goes, and pays only for lines it did not stand on.
  - *Bridges.* A tunnel whose mouth is at a foundation, or a gallery that ends
    there, passes, as when it is built after the bridge.
  - *New games.* A real landmark that clashes is left out and one message says
    which and why (`LandmarksLeftOut`). With the existing city imported, the
    landmarks stand before the mapped tunnels are dug, so the import looks
    again (`LeaveOutClashingLandmarksCommand`, [MAPS.md](../MAPS.md)): before
    the first street, one that carries a road or a railway goes when a mapped
    tunnel is planned through a foundation of it, and its streets come in as
    the map's own bridges; once the streets and the lines are in, any other
    goes that what was dug cuts into. The plan is made before the approaches
    stand, so one with decks may still show up only then: it stays, and a
    message names it and the place. An interrupted import finished later does
    the looks its save says were not done, at the landmarks the save lists
    (`ImportResume`). A save made with transit lines already open and not yet
    looked at says so, and lists only the landmarks that clash at that moment:
    those are looked at when the import is finished, whatever is dug between.
    Any other that clashes by then although the import had looked after its
    streets stands over what the player dug since, and stays.
  - *Older saves* load as they are: what stands is never asked.
- **Bridges (issue #1686, 26 December 2026).** A bridge keeps the ground
  under its piers, towers, anchorages and abutments clear, and a tunnel may
  pass between two of them or below. New works that run into one are told
  "Runs into the foundations of a bridge." The rest is as for placed
  landmarks: a bridge built with the road and rail tools is not refused over
  a tunnel (a placed one is, #1688), widening one is not either, nothing built
  is taken away, and the scenario editor, god mode and a real map's import may
  pierce it. In water a foundation starts at the bed. The underground view
  and `underground` show them.
  - *Placed bridges* list theirs in the file, one box each
    (`[underground] foundations`, [ASSETS.md](../ASSETS.md)). Those of the
    shipped bridges are the real ones ([the table](BRIDGE-FOUNDATIONS.md)).
  - *Bridges and viaducts built with the road and rail tools* get theirs
    from the spans kept on the segment (`BuiltBridgeFoundations`, source
    `46 bridge foundations`), by the rules below.
  - What ends at a bridge is not refused by the foundation it ends at (on it
    or within 5 m): the portal of a road that joins it there, a street's
    buried line, a gallery. Nor is a railway through a station box
    refused by a pier over the station.
- **Monorails (issue #1716, 26 December 2026).** The same rule for the piers of
  a line built with the monorail tool (`MonorailFoundations`, source
  `47 monorail foundations`): one box under every pier of its own beam, those
  at its stations too, under each leg of a suspended line's portals, and under
  its switches, its turning loops and its depots' access beams. Not under the
  piers of a line whose beam it shares (they are that line's), nor where a
  landmark's deck carries the beam. New works are told "Runs into the
  foundations of a monorail." A station building's other columns and a depot's
  yard have none.
- **A general registry.** `UndergroundIndex` collects from registered
  sources, run in ordinal key order (`10 road modules`, `20 buried lines`,
  `30 car parks`, `40 foundations`, `45 placed assets`, `46 bridge foundations`,
  `47 monorail foundations`, `48 public services`, `50 road tunnels`, ...), each source's
  works in persistent-id order, and every volume names its owner by that
  id (`UndergroundIndex.OwnerId`), never by entity index, so every machine
  and every load lists and judges them the same way (#1077). New kinds of
  works (galleries, malls, service lines) add a source with
  `UndergroundIndex.Register(key, add, kinds)` (in its static constructor
  for built-in ones); a kind added to `UndergroundKind` blocks everything
  by default until `ClashCheck.Action` says otherwise. A check only
  collects the kinds that matter to it (`ClashCheck.Relevant`), so lines and
  basements skip the many road modules.
- **Still to do.** A building whose basement clashes could grow with fewer
  basement levels (and less underground parking) instead of not at all;
  a line could be offered a deeper route under a shallow obstacle; the
  car park tool's hint shows the price without the diversions.

### Foundations of the bridges players build (issue #1686, 26 December 2026)

`BridgeFoundations` (Core, pure) sizes them. W is the width of all decks side
by side on the structure, S the longer of the two spans at the support (the
main span for a tower, an anchorage and a springing), H the deck's height
over the ground, all in metres. Depth is below the ground or the bed, to the
toe of the piles where there are any. The depths of this table are those in
even ground, which is what the game takes where it does not know the geology;
the soil and rock at each support change them (next heading).

| Support | Across the deck | Along it | Depth |
|---|---|---|---|
| Small road pier: road only, dry, W x S up to 360 m², H up to 15 | 0.6 W + 2 | 2 + 0.1 S | 2.5 (a spread footing) |
| Any other pier, a tied arch's too | the larger of 0.6 W + 2 and 1.5 x its length | 2 + 0.1 S | 18 + 0.1 S, from 20 to 45; in water 5 more |
| Pier at each end of a bascule, swing or lift span | W + 4 | 0.15 S, at least 10 | as a pier |
| Pivot pier, under the middle of a swing span | the largest of W, 0.1 S and 6 | the same | as a pier |
| Tower, cable-stayed or suspension | the larger of W + 10 and 1.2 x its length | 10 + 0.03 S | 20 + 0.02 S, from 25 to 60 |
| Suspension anchorage | the larger of W + 10 and 0.8 x its length | 30 + 0.025 S | 15 + 0.02 S, from 20 to 55 |
| Springing of an arch under the deck | W + 4 + 0.05 S | 4 + 0.05 S | 4 + 0.03 S, from 5 to 20; in water 5 more |
| Abutment | W | 0.5 H, at least 3 | 2.5 beside a small road pier, else 0.6 x (18 + 0.1 S, from 20 to 45) |
| Monorail pier, or a leg of a suspended line's portal | 4.5 | 4.5 | 15; in water 20 |

A structure that carries rails, a tram's too, or a second level is never a
small road pier. A run of spans that ends in the air ends on a pier. An
anchorage stands where the cables come down at the end of the bridge, and
runs away from it; where the side span is longer than 0.35 of the main span
they come down at the deck, over open ground, and none is listed. The game
does not draw the pier a swing span turns on yet; its foundation is kept clear
all the same (#1716). Its size is that of the swing bridge of 1894 at
[11th Street, Tacoma](https://tile.loc.gov/storage-services/master/pnp/habshaer/wa/wa0400/wa0454/data/wa0454data.pdf):
W 10.4 and S 76, on a cylinder 10.4 m across.

So a metro 15 to 30 m down passes under an ordinary two-lane road viaduct
in any ground that carries a footing (8 x 5 m, 2.5 m deep), and between the piers of a wide one, of a
railway's or of a tram's (21 m deep, about 25 m free between two), as in real
cities.

#### Depth by the soil and rock (issue #1716, 26 December 2026)

`PileDepths` (Core, pure) reads the ground model's column at the support
(`GeologyModel.ColumnAt`): the same map gives the same depths on every machine.

- **Footing on rock.** Sound rock (it carries 1,000 kPa: sandstone, limestone,
  granite) no more than 5 m down takes any foundation but an anchorage: a
  footing 1 m into it, at least 1 + 0.15 x its length thick and 2.5 m deep.
- **Small road piers** keep their footing on any ground that carries 150 kPa
  (firm clay, sand, gravel, till, rock), dug to it when it is no more than 5 m
  down and nothing weaker lies under it within the footing's length. Elsewhere
  they stand on piles, as deep as any other pier's.
- **Piles** hold by friction. In even ground a metre holds 50 kPa from 3 m
  down, so piles D deep there hold 50 x (D - 3); in real ground they go down
  until the layers they pass hold as much. The first 3 m of soil hold nothing,
  nor in water the 5 m a river may wash away; nor does anything above the
  bottom of peat or fill, which settle and hang on the pile. In sound rock they
  go at least 2 m. 80 m is the deepest.
- An anchorage, held by its weight, goes at least 10 m down in any ground; an
  arch's springing at least as deep as in the table.

| Along a pile | Friction, kPa |
|---|---|
| Fill, topsoil, peat, rock salt | 0 |
| Silt and mud | 25 |
| Clay | 45 |
| Sand | 65 |
| Glacial till | 75 |
| Gravel | 105 |
| Chalk, marl, weathered and other soft rock | 130 |
| Sound rock | 500 |

Soils are by the German tables for bored piles (EA-Pfähle, in the
[German report on piles](https://www.igs.uni-stuttgart.de/institut/publikationen/Publikationen/2016a/334_German-Report-oM.pdf)):
55 to 80 kPa in medium dense sand, 105 to 140 in dense; 30 to 40 in soft clay,
50 to 65 in stiff. The rock figures are estimates. What ground carries under a
footing is as in the
[American bridge rules](https://dot.ca.gov/-/media/dot-media/programs/engineering/documents/caamendments/112026aashto_section-10-a11y.pdf)
(AASHTO table C10.6.2.5.1-1: far more in sound rock than in till or gravel).

A railway pier with 30 m spans, 21 m deep in even ground, by geological unit
with its layers at their usual thickness:

| Ground | Deep | Ground | Deep |
|---|---|---|---|
| Limestone | 2.5 (footing) | River plain | 14 |
| Granite | 4 (footing) | Glacial till | 15 |
| Volcanic | 8 | Dune sand | 18 |
| Chalk | 9 | Salt flat | 20 |
| Marl | 10 | Coastal marsh | 22 |
| Peat bog | 12 (to the firm ground under it) | Clay | 22 |
| | | Laterite | 23 |

Two real cases: the Altwies viaduct below stands on piles 8 m long in marl,
where the rule for even ground says 26 m and this one about 10. SkyTrain's
[Surrey Langley line](https://surreylangleyskytrain.gov.bc.ca/elevated-guideway/)
goes from 10 m to 100 m down, deeper where the ground is softer. The rule can
be short in chalk: the
[Colne Valley viaduct](https://learninglegacy.hs2.org.uk/document/colne-valley-viaduct-foundation-design/)
has piles of 32 to 55 m there.

The depth is worked out again when the ground or its geology changes, and
never saved. A foundation that comes out deeper than before takes nothing away:
a tunnel that is there stays, as always.

#### How good the rules are

In even ground, that is a few metres of soft soil over firm, and dense gravel,
stiff clay or rock at about 20 to 25 m, and against some fifty real bridges, the sizes in plan come out
within about a third. Depths cannot: the same type of bridge stands 8 m deep
on chalk and over 80 m deep in a delta, so the table aims at the middle (mean
miss about 14 m for piers, 13 m for anchorages, 23 m for towers), and the soil
moves it from there. A few of those it was checked against, in even ground:

| Bridge | Real: across x along x deep | Rule |
|---|---|---|
| [FHWA steel girder example](https://www.fhwa.dot.gov/bridge/lrfd/us_dsp.cfm), W 14.3, S 36.6 | cap 7 x 3.7, toe about 11 deep | 11 x 6 x 22 |
| [Dordogne viaduct](https://afgc.asso.fr/app/uploads/2014/06/03-Viaduc-Dordogne.pdf), high-speed rail, S 100 in the river | caps 16 x 11 to 25 x 13; piles 20 to 32, some 47 | 18 x 12 x 33 |
| [Altwies viaduct](https://travaux.public.lu/dam-assets/fr/publications/v/viaduc-altwies/viaduc-altwies.pdf), W 12.8, S 75 | 8 piles 8 m long, into marl | 14 x 10 x 26 |
| [Chaban-Delmas lift bridge](https://www.afgc.asso.fr/app/uploads/2016/10/01-Pont-levant-Jacques-Chaban-Delmas.pdf), W 45, S about 110 | 44 x 18, piles 18 to 20 | 49 x 17 x 34 |
| [Çanakkale](https://www.issmge.org/uploads/publications/1/141/556.pdf), tower, main span 2,023 | 83 x 74, piles 41 to 47 deep | 85 x 71 x 60 |
| [Jiangyin](https://www.frontiersin.org/journals/earth-science/articles/10.3389/feart.2022.1056695/full), anchorage, main span 1,385 | 51 x 69 x 58 | 52 x 65 x 43 |
| [Almonte arch](https://hormigonyacero.com/index.php/ache/article/download/2057/156), W 14, S 384 | about 42 x 18 and 35 x 28 | 37 x 23 x 16 |

The 360 m² of the small road pier, the short arches' depths and the
monorail's are estimates: no published depth of a monorail's piles was found.

### Utility galleries (issue #229, 28 November 2026)

Walk-through tunnels for pipes and cables ("galerias técnicas"), placed on
their own, usually under a street.

- **Types** (`Core/Underground/UtilityGalleries.cs`): compact, 1.8 x 2.1 m
  inside, room 8, €3,500/m; standard, 2.4 x 2.5 m, room 14, takes mains
  over 300 mm, €5,500/m; twin-cell, 4.2 x 2.6 m, room 22, with a ventilated
  cell of its own for gas, €8,500/m. Walls 0.3 m, roof 1 m under the ground,
  dug as cut and cover; the price is per metre in soil, x1.4 in soft rock,
  x2 in hard rock, plus moving the buried lines in its way at their
  diversion price. Upkeep 1.5 % of the building cost a year (lighting,
  ventilation, pumps, inspections), the recurring cost `utilities.galleries`
  (`GalleryUpkeepSystem`). The municipality builds and pays for them
  (`construction:utilities`), whoever runs the networks in them.
- **Where.** Straight runs of at least 10 m, each end snapped to a road
  junction or another gallery's end within 12 m, on the map and off the
  water. A `Gallery` volume in the underground index (source
  `60 utility galleries`), cut in 10 m pieces that follow the ground; it is
  refused by basements, car parks, tunnels, stations, malls and other
  galleries it crosses (galleries joined end to end are one run), and
  everything built later is checked against it (`ClashCheck.Action`: a new
  kind blocks by default; a buried line drawn across a gallery is refused).
- **Lines routed through.** A drawn buried line whose two ends lie within
  3 m of a gallery's axis, between its ends (`UtilityGalleries.Holds`), is
  laid in that gallery (`InGallery` on the line; the first such gallery by
  persistent id) when the gallery takes it and has room: it costs 35 % of a
  trench, has no volume of its own in the index and crosses nothing. Room:
  a cable 1 (60 kV 2), a water main 2 to 4 by size, a pair of district
  heating pipes 3 or 4, a gas main 2 (twin-cell only). Sewers and storm
  drains need their fall and are never laid in one; a line the gallery does
  not take is buried as usual. A full gallery refuses the line ("The utility
  gallery is full."). Lines in a gallery are ordinary lines of their
  network: they carry flow and buildings along the street take service
  connections from them, as from a buried line.
- **Tool, commands and saves.** In the utility tool, the "Utility gallery"
  button of the electricity and water menus (click to click, [ and ] change
  the type; Remove also removes a gallery once no lines run in it).
  `BuildUtilityGalleryCommand`, `RemoveUtilityGalleryCommand` (permissions
  `utilities.build` and `utilities.remove`); the `utilities.galleries` save
  section (galleries and which lines run in them). The underground view
  draws galleries in green.
- **Still to do.** Moving a road's own cable and pipe modules into a gallery
  under it (the modules stay under the pavements beside it; their clash with
  the gallery is priced as a diversion); a line that runs along several
  galleries in one go (draw it gallery by gallery); a model for the gallery
  and its access shafts and ventilation grilles on the surface; its electric
  load (lighting and fans) on the power network; turns and bends (each
  gallery is a straight run).

### Underground malls (issue #230, 28 November 2026)

Placed works with firms inside, a placing tool and their stair pavilions
(issue #572).

- **Types** (`Core/Underground/UndergroundMalls.cs`): an arcade, 24 x 72 m,
  8 shops of 150 m² a level, 1 or 2 levels; a shopping centre, 48 x 96 m,
  16 shops of 220 m² a level, 1 to 3 levels (default 2). 5 m floor to floor,
  the roof 1 m under the paving, a 1 m raft below.
- **Where.** Under a street or square: its footprint stays on the map and
  off the water, and its stairs must reach a street (road network, not
  tram or railway track) within 30 m of its edge. Below ground it is a
  `Station` volume (detail 1, a shopping level) in the underground index
  (source `70 underground malls`): it moves the utility lines in its way at
  their diversion price and is refused by basements, car parks, tunnels,
  galleries and other malls (`ClashCheck.Action`); what is built later is
  checked against it the same way (a building does not grow over it).
- **Price.** €3,000 per m² of gross floor, scaled by the ground from roof to
  raft (`Excavation.GroundFactorBp`), plus the diversions; booked as
  `construction:underground`.
- **Firms.** Every shop unit is premises (`MallUnit`, a site id from the
  buildings' counter) that a commercial firm with no pollution can rent,
  offered by `FirmSites` beside the buildings' premises. Rent is a street
  shop's €12/m² a month times footfall: 80 % for a mall reached from the
  street only, 130 % for one linked to a rail station. A station whose
  building is within 150 m of the mall is linked by a passage (derived, not
  saved); a linked mall also draws firms from further away (it counts as
  three quarters of the distance). Filling a mall in takes its firms'
  premises away, as demolishing a building does.
- **Commands and saves.** `PlaceUndergroundMallCommand`,
  `RemoveUndergroundMallCommand` (permissions `buildings.place` and
  `buildings.demolish`), the `mall` console command, the `underground.malls`
  save section.
- **The tool** (issue #572, `Presentation/Tools/MallTool.cs`, panel
  `UI/Hud/MallHud.cs`, toolbar id `zoning.build.mall`, so `buildings.place`).
  The player picks the type, the levels and how the dig is kept dry below
  the water table. The footprint follows the pointer: its outline and its
  stair pavilions, green where it can go, red where it cannot. The panel
  gives the reason, or the shops, the price and how far the floor goes below
  the table. R (Shift+R back) or Ctrl+wheel turns it by 15°. A click sends
  `PlaceUndergroundMallCommand`.
- **Entrances** (`UndergroundMalls.Entrances`). Glazed stair pavilions, 5 by
  8 m and 3.5 m high, stand at the front middle (the main entrance) and the
  back, just inside the footprint. A shopping centre has two more, one on
  each side. `Presentation/Underground/MallPresenter.cs` draws them, in a
  warning colour while the mall stands flooded.
- **Kept dry** (`GroundMitigation`, the command's `Mitigation`, saved with
  the mall). See "Below the water table" in [GEOLOGY.md](../GEOLOGY.md):
  - *As the ground needs*: pumped open, walled deep in sand.
  - *Pumped open*: the cheapest, but it lowers the table far around.
  - *Diaphragm wall*: +15 %.
  - *Recharge wells*: +8 %; 80 % of the water goes back into the ground.
  - *Tanked basement*: +10 %; watertight, it never seeps or floods.

  The premium is on the mall's price, and only when its raft goes below the
  water table.
- **Flooded** (issue #572). A mall standing flooded is closed until it is
  pumped dry: it lets no units, its tenants pay no rent, and its shops make
  no sales (the economy's flood-repair outage at its worst). Then the city
  pays the clean-up (€60/m²).
- **The station passage** (issue #572,
  `UndergroundMallEditor.AddPassageAccess`). A mall linked to a rail station
  is a way into the station for the journey planner. Each stair pavilion
  becomes one of the station's entrances (`TransitGraph.StopEntrance`). Its
  time is the stairs down and up (2 × 6 m at 3 s a metre) plus the walk from
  the pavilion to the station's footprint at 1.2 m/s
  (`UndergroundMalls.PassageSeconds`). A surface station keeps its own
  place as a way in. A flooded mall's passage is shut. Pedestrian agents do
  not walk it yet: the traffic network has no lanes below ground, so the
  passage counts in route choice and walking times but not as people drawn
  on the map.
- **Still to do.**
  - The station passage walked by pedestrian agents (lanes below ground in
    the traffic network); it already counts in the journey planner.
  - Shoppers' footfall from real trips instead of a flat factor.
  - Metro stations once metro exists.
  - Jobs and utilities of the common parts (power, ventilation, upkeep).
  - A real model for the pavilions instead of boxes.

## Extraction (decided 19 November 2026)

- Quarries and open pits change the terrain through layer 1 as they are
  dug. Deep mines and wells extract from below.
- Each needs an environmental permit through politics and leaves a site to
  restore when it closes.
