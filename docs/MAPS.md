# Maps

A map is the ground a city is built on. Code: `Core/Terrain` (model, sources,
storage, terraforming), `Presentation/Terrain` (streamed view, map choice).

## Size and shape

Any rectangle up to 200 km a side, of any ratio: a 50 km by 3 km valley is as
valid as a 200 km square. The map is centred on the world origin, X across its
width and Z along its length. Heights sit on a regular grid, 8 m apart by
default (`MapDefinition.CellSize`; see "Grid spacing" below), stored as 16-bit values in 0.1 m steps from
-500 m (so up to about 6,050 m).

## Two layers

| Layer | What it is | Who changes it |
| --- | --- | --- |
| 0 | The original terrain, from real elevation data or a generator | Nobody, once a game starts |
| 1 | The terraforming delta added on top of layer 0 | `Terraformer` only |

The ground anywhere is layer 0 + layer 1. Layer 1 is sparse (only 256x256
tiles someone edited exist), belongs to the save game, and can always be taken
back to zero to restore the original ground. Where something was built finer
than the map's cells, the detail layer adds 4, 2, 1 or 0.5 m on top (see "The
detail layer" below).

Terraforming is free in the scenario editor (`TerraformContext.ScenarioEditor`)
and costs `Terraformer.GameCostPerCubicMetre` (400) per cubic metre moved in a
game, refused when over budget. Each application moves a sample by at most 5 m.

In play, the terraform tool (keys 4 to 8: raise, lower, flatten, smooth,
restore; `[` and `]` for brush size) reshapes the ground through
`TerraformCommand`, ten applications a second while the button is held. Its
panel shows what each step digs and fills, what it costs, what a second of
holding the button costs, what the stroke has come to so far (`GroundStroke`,
issue #1810), and how fine a small brush works. The card by the cursor has the price
without the help key: what a click costs with the relaying in it and what a second of
holding costs, then what the stroke has come to (`GroundStroke.Quote`), or why the ground may not be moved. Before the button goes down,
Flatten is priced for the height under the pointer, where the stroke would start. The brush's radius runs from 16 to 400 m; a command
with a larger brush, a strength over 10 m, a detail spacing other than 0, 2,
4 or 8 half-metres (0, 1, 2 or 4 m) or an operation the game does not name is refused on every machine
(`TerraformCommand.Validate`, issue #1050).

**What stands there** (issue #1808, decided 28 Dec 2026). Every tool that moves
ground asks one check first (`GroundStanding`, filled from the city by
`StandingOnGround.Near`): the brush, the slope tool, walls, levees, quays and
canals; `WhyNotDig` answers point by point, for open pits. It holds for everybody: a game, god mode,
the scenario editor and a new game.

- **The terraform brush works around a building or structure** (`SparedGround`): its plot
  keeps its ground and the rest of the stroke moves. The ground beside a plot may end no
  further above or below the plot's edge than a 1:1.5 embankment reaches from there
  (`SparedGround.Slope`, a road's own), counted from where the brush's samples can first move without
  moving the plot (their diagonal: 1.4 m at 1 m detail, 11 m on 8 m cells). The rule is
  about where the ground ends up and not about one step, so the slope begins further out the more is
  moved, and a brush held down never leaves a sheer edge; ground that is steeper already may only
  come nearer to it. A street along houses stays with them, and so does a road that would become too
  steep only because something beside it stays. Price, volume and what is refused are those of the
  ground that really moves. With nothing left to move the brush is refused, with the reason. It is
  still refused at dams, walls, levees and canals, whose shape is the ground itself, at roads that lead to a bridge,
  tunnel or platform, and where the stroke itself makes a road too steep or takes the cover of what lies below.
- **Under a building or structure** no ground moves, however little, for every other tool (slopes, walls,
  levees, canals, pits): grown and
  service buildings, placed landmarks, plants and solar sites, stations, stops and
  depots, goods yards, airports with their paving, dams, walls, levees and canals,
  and the masts and stations of cable cars, lifts, funiculars and ferries. Trees and props
  that were placed stand wherever the ground is.
- **Below ground** tunnels, stations, cellars, car parks, galleries, foundations and what a
  landmark keeps there hold 2 m of ground over them (`MinCoverM`, the
  least cover of a road tunnel); where less than 1 m lies over them they reach the surface,
  and the ground stays as it is. Filling over a deeper one is allowed. Pipes and
  cables follow the ground.
- **Under a road or track** it may move, with no fixed height, while the road
  stays within the steepest slope of its type (a railway its own), along it and across its
  width; one that is already too steep may be eased. A road that leads to a bridge,
  into a tunnel or past a platform stays, and the ground under a bridge may be
  lowered but not raised into it; so may the ground under the bridge of a canal, funicular or monorail
  (`OtherLines.BridgesNear`). A canal needs the road bridged first. A flood
  wall may cross it, where a gate goes, but not run along it; a levee may cross only where
  the road can go over it within its steepest slope, so seldom a street.
- **Standing walls, levees and canals** keep their ground too. New works may meet one
  with an end, or go over its end (`WorksJoins`, 4 m): there the two share their earth. A
  flood wall moves no ground and may cross any of them, and a quay may stand at a canal.
- **Taking a wall or canal away**, by hand or with the area bulldozer, gives its ground back,
  so it asks the same first: a terrace's wall stays while a house stands on the terrace. The
  bulldozer clears buildings first. Undoing it within the minute asks only about what was built since
  (`StoodBefore`).

Works are judged by the ground they really dig: they are tried on a copy of the ground
first (`TrialGround`), at the detail they are dug in, and what the copy then shows is what is
asked about. A canal given another shape is judged only where its ground changes.

When it is allowed the roads, tracks and poles go along, and the player pays for relaying them
(`GroundRelay`, decided 28 Dec 2026; see below): a road that
follows the ground lies on it as before, one of even grade moves by its ends and the
ground between is graded back to it (all along that road the ground is asked about, and it stays under a
house beside it), and the bed is levelled across. A step of more than
1.5 m uproots the trees of the forest there. Refused works move nothing and cost nothing; the
tool turns to the colour of what cannot be built, rings what is in the way and says why.

**Relaying what goes along** is in the price of the works, shown before with a line that says how much of it is
relaying, and charged once with the earth: the brush, slopes, walls, levees, quays, canals, their reshaping and
locks, and taking walls and canals away.

| What | Price | Source |
|---|---|---|
| A road, street, tram street or path | 30 % of building it (`RoadCosts.Build`, without the pipes and cables in it), a metre | World Bank road works (ROCKS) in Policy Research Working Paper 7408 (2015), [table S.2](https://documents1.worldbank.org/curated/en/124841468185354669/pdf/WPS7408.pdf): reconstruction US$220,287 a km, a new two-lane highway US$750,396 |
| A railway | 43 % of building it, a metre | European Commission, [Assessment of unit costs of rail projects](https://ec.europa.eu/regional_policy/sources/studies/assess_unit_cost_rail_en.pdf) (2018), figure 35: €3.1 million a km to rehabilitate, €7.2 million new |
| A pole or pylon | One span of its line at the line's price: about €1,000 at low voltage, €3,600 at medium, €60,000 at 60 kV, €360,000 at 400 kV | The game's own line prices; compared with the US Department of Energy's [Utility Pole Maintenance and Upgrades](https://www.energy.gov/sites/default/files/2024-11/111524_Utility_Pole_Maintenance_and_Upgrades.pdf) (2024), table 2: $10,800 a distribution pole, $26,000 to $27,000 a transmission structure |

A road or pole moved half a metre or more is relaid entirely, one moved less pays its share (`GroundRelay.FullM`,
about the thickness of a road's own structure, 40 to 65 cm in the German RStO 12, table 6). What counts is how far it
moved in sum **in one piece of work**: a wall is one, and so is a stroke of the brush, from the button going down to its going
up. The tool numbers a player's strokes (`TerraformCommand.Stroke`), so a stroke is the same at any speed of the game and
any frame rate, and in a paused shared game (`RelayStrokes`, `StrokeCount`). Holding the brush pays for each metre once at most, and a
new stroke is new work. After 3,000 steps, five minutes of holding, the next step counts as a new stroke, and so it does
144,000 ticks after the first (the same five minutes at 16x): no number makes relaying free for ever. A step without a number (from a switch or a script) pays for itself. The counts of each player's latest stroke are kept in the world and saved, so every machine charges the same. Roads that
stay (bridges, tunnels, platforms, streets along spared plots) cost nothing, nor do pipes and cables in the ground. The one who moves the ground
pays, whoever owns the road; works of the state cost the city nothing. It is free where moving the ground is: in the
scenario editor and with the free earthworks cheat. Undoing gives it back: a lock taken out again within the minute returns
all that was paid (relaying is never part of the canal's own cost, its upkeep or its repairs), and a wall or canal put back after the area bulldozer returns what relaying cost
when it went (`StoodBefore.PaidCents`). Strokes of the brush, slopes and walls built by hand have no undo.

Two more tools in the terraforming menu (issue #699, no keys):

- **Even slope between two clicks.** Click one end, then the other (the right
  button forgets the first). `TerraformSlopeCommand` grades the straight strip
  between them (`Terraformer.GradeSlope`: `GradeCorridor` along the line cut
  into 32 m pieces) flat across the brush's radius either side, rising or
  falling evenly from the ground's height at one end to the other's, with the
  1:1.5 side slopes of a road bed (reaching at most 45 m past the strip; a
  deeper cut leaves a step there). The hint gives the length, width, both
  heights, the grade in percent, the earth moved and its price. One command,
  all or nothing, priced as other terraforming; at most 2 km long.
- **Level to a typed height.** A box above the toolbar takes the height in the
  player's units (metres or feet, above the sea; the hint reads the ground
  under the pointer). The brush then flattens towards it, as Flatten does.

Not yet: a typed height or grade for the slope's ends, a slope along a curve,
and picking the level from the ground with a click.

The brush works at the resolution its size calls for (issue #130). The tool
asks `map.Detail.SpacingForBrush(radius)`: about eight samples across the
radius (`TerrainDetail.BrushSamplesPerRadius`), so on an 8 m map a brush under
64 m shapes the detail layer (see below) at 4 m, under 32 m at 2 m and under
16 m at 1 m, and a larger one paints layer 1 on the map's cells as before
(0). The answer travels in the brush (`TerraformBrush.DetailSpacing`, in half-metres since issue #1083), so a
replayed command works at the same resolution. A detail brush raises,
lowers, flattens and smooths through `Terraformer.GradeDetail` (layer 1 is
not touched, each sample moves at most 5 m per application, |change| x
spacing² is priced as usual). **Restore** works on both layers whatever the
size: layer 1 back towards zero as ever, and in the same circle the detail
layer's residuals faded towards zero (below 1 cm they are cleared, so empty
tiles are dropped), priced together and refused together. Because a large
brush works on layer 1 and the residuals sit on top of it, a large brush
moves fine detail with the ground without flattening it; only Restore
clears it. The start menu's **Scenario
editor** opens a city in the editor (see "Scenario editor" in
[UI.md](UI.md)); its Export scenario writes the map with layer 1 folded
into layer 0 and the painted layers kept, as an ordinary map folder in a
scenario package (`MapStorage.WriteEdited`; see "Exporting from the
scenario editor" in [RULESETS.md](RULESETS.md)). For developers, the start switch
`-oseditor` turns editor pricing on, and F9 then switches between editor and
game pricing; the key does nothing without the switch, and a city it was used
in keeps a small mark by its score, which still counts, and earns no
achievements (#1809). Until the city budget
exists, nothing is refused for lack of money.

Roads grade the ground under them the same way. Each new segment gets a
height profile that follows the ground smoothed over about 30 m, meets its
junctions at their heights and is never steeper than 10 %. The ground is
levelled a little beyond the kerbs to that profile, with 1:1.5 cuttings and
embankments up to 45 m beyond. It all goes into layer 1 and is priced as
terraforming in the road command's context, so a road over a hill costs real
money in a game and nothing in the scenario editor.

## The detail layer

Layer 1 sits on the map's own grid (4, 8 or 16 m), so a kerb, an embankment
or a building pad drawn into it is blurred over a cell. The **detail layer**
(issue #127, `TerrainDetail`, `TerrainMap.Detail`) splits cells into 4, 2, 1
or 0.5 m only where something is built. Positions and spacings inside it are
counted in **half-metres** (`TerrainDetail.HalvesPerMetre`; `FourMetres` 8,
`TwoMetres` 4, `OneMetre` 2, `HalfMetre` 1), so 0.5 m is a whole number like
the rest:

- **Tiles and blocks** (issue #1084, after how H.265 splits a picture).
  Sparse 64 m tiles (`TerrainDetail.TileSize`), made on demand, numbered
  from the map's minimum corner like everything else. Each tile is a
  quadtree of blocks (`DetailTile.Blocks`, `DetailBlock`): 64 m split into
  32, 16 and 8 m only where finer ground is needed. A block has one spacing
  (4, 2, 1 or 0.5 m, always finer than the map's cells: `Allows(spacing)`; a
  4 m map gets 2, 1 and 0.5 m) and at most 17 samples a side at its own size
  (64 m at 4 m, 32 m at 2 m, 16 m at 1 m, 8 m at 0.5 m), so a kerb at 0.5 m
  costs the 8 m blocks along it, not the whole tile. A block is about 1.2 KB
  whatever its spacing. Tools ask for the coarsest spacing that does
  (`SpacingFor(metres)`, 0.5 m and up; the brush `SpacingForBrush`, 1 m
  and up).
- **Residuals.** A tile holds heights *added* to layers 0 + 1 interpolated
  (`TerrainMap.CoarseHeightAt`), so a new tile (all zeros) is exactly the
  coarse surface and nothing jumps, and the terraform brush working on layer 1
  later still moves the ground under a pad, which keeps its shape. Tiles that
  go back to all zeros are dropped.
- **Refining.** Writing at a finer spacing than a block has splits it down to
  the block size of that spacing and resamples only the block around the
  write (bilinear; the finer grid holds every old sample, so nothing moves);
  its siblings keep their spacing. A sample that a coarser block already
  reads at the value written does not refine anything. When a step is
  committed (`CommitDeltas`), flat blocks fall back to 4 m, four flat
  sibling blocks merge, and flat tiles are dropped.
- **Shared edges.** A sample on a block's edge or corner is written into every
  block that holds it, making or refining them, and a finer block's edge
  samples beside a coarser block are set to what the coarser one reads
  there, so neighbouring blocks always describe the same line along their
  shared edge: the ground has no steps between blocks or tiles, whatever
  their spacings.
- **Planning a write.** `TerrainDetail.Plan(area, spacing, visit, finer)`
  walks an area by 8 m cells, each at the finest of the spacing asked for,
  the block's own and what `finer` asks there, and visits each sample once;
  the writers apply coarse grids first (`CoarseFirst`), so a later finer
  write interpolates from the finished coarse ones.
- **Reading.** `TerrainMap.HeightAt` is layers 0 + 1 plus
  `Detail.ResidualAt` (bilinear in its tile), so vehicles, utilities, the
  underground view, picking and terraforming costs all see the finer ground
  unchanged. `NormalAt` differences over the detail's spacing where there is
  detail. `TerrainMap.Sample` (the pyramid's grid) leaves it out; the
  renderer adds it (see "Drawing it" below).
- **Drawing it** (issue #128). The renderer's chunk quadtree continues below
  level 0 with the detail levels (`TerrainDetailLevels`): level -1 is half
  the map's cells, -2 a quarter, down to 0.5 m (4, 2, 1 and 0.5 m on an 8 m
  map; 8, 4, 2, 1 and 0.5 m on a 16 m one), 64 cells a chunk like the others. A chunk
  at level 0 or below splits by distance as usual (measured from the ground
  under it rather than from sea level, so a hill town gets its detail), but only while
  `Detail.FinestSpacingIn(chunk)` is finer than its own spacing
  (`TerrainDetailLevels.HasFinerDetail`), so the rest of the map never
  leaves its cells. A detail chunk's vertices are layers 0 + 1 bilinear
  (each level-0 sample read once) plus the residuals
  (`TerrainDetailLevels.AddResiduals`, one block lookup per run of vertices
  in it), so it is `HeightAt` exactly. Chunks at every level add the
  residuals at their own vertices too, so a fine chunk and its coarser
  neighbour agree on every shared vertex and the skirts (deepened by the
  chunk's largest residual) hide the T-junctions between, as between the
  pyramid's levels. Water below level 0 reads the nearest level-0 sample.
  A chunk coarser than the detail under it (issue #1202) would draw its
  triangles from bank to bank over a road's cutting and hide the road, or
  all of it while it stands in for a fine chunk not built yet; so each of
  its vertices is lowered to the lowest graded ground within one spacing of
  it, read every quarter spacing where the detail is finer and not flat
  (`TerrainLevelFloor`). Ground with no detail keeps its shape; from afar a
  cutting looks a little wider, and an embankment a little lower.
  A change (`Changed`, raised by `CommitDeltas` for detail as for layer 1)
  throws away only the chunks it overlaps, at every level; they are rebuilt
  within the same per-frame build budget (`m_BuildBudgetMs`, 6 ms), coarse
  ones first, the nearest built ancestor standing in meanwhile. When no
  ancestor is built either, as after a quick zoom out from a close view,
  the chunk's built descendants stand in, so the ground of the old view
  stays drawn instead of leaving a black hole for a few seconds
  (`TerrainStandIns`, tested in `TerrainStandInsTests`). A detail
  chunk costs about what a level-0 chunk does to build and draw.
- **Writing.** Only through `Terraformer`, so it is priced and comes only from
  player actions (but for a new map's shores, below): `Terraformer.GradeDetail(map, area, spacing, shape, context,
  budget, apply)` sets every detail sample of `spacing` (half-metres) in `area` (world
  min.xy, max.xy) to `shape(position, current height)` (return the current
  height to leave a sample alone), at a block's finer spacing where it has
  one, and prices |change| x spacing² per sample like any
  terraforming (each sample moves at most 50 m). Underneath, `TerrainMap.SetDetailHeight(spacing, sx, sz,
  height)` (internal, spacing and indices in half-metres) stores the height as a residual over the coarse ground,
  then `CommitDeltas` merges flat blocks and drops flat tiles, bumps `DeltaRevision` and raises
  `Changed`, as for layer 1. Write layer 1 first when a coarse change goes
  with a fine one.
- **Saving.** `MapStorage.WriteDetail` / `ReadDetail` (`TerrainDetail.Write` /
  `Read`: magic "OSLD", version, then each tile by Z then X with its
  coordinate and its quadtree in pre-order: a 0 byte for a split block, or
  the block's spacing in half-metres and its residuals), at the end of the
  `core.map` save section from its version 2; older saves load with no
  detail (`MapStorage.ClearDetail`). Detail format 1 (one spacing byte in
  metres per tile) still loads, as one 64 m block per tile. The same layer
  always writes the same bytes.

**Road grading and building pads** (issue #129) write both layers in one
priced step: layer 1 gets the coarse outline as before (what the map's cells,
water and drainage read), and the detail layer, at
`Terraformer.GradingDetailSpacing` (2 m; `GradingSpacing(map)` is 0 on a map
whose cells are already that fine, which then grades layer 1 alone), gets the
exact shape. `Terraformer.GradeRoadBed(map, path, onStructure, depth,
halfWidth, …)` (what `RoadGrading` calls) keeps layer 1 flat half a cell past
the kerbs and the detail only half a detail sample past them, so cuttings and
embankments (1:1.5, as before; viaduct pieces only cut) start at the kerb.
The bed stops square at the road's ends (issue #1207, `CorridorShape`):
past an end the ground is only held within 20 % a metre of the end's level
(twice the steepest road on the ground), so the bed of another road leaving
the same node is never touched; the flat half-disc each end used to have
left a round step in the next piece's bed, which showed as a lens of grass
through the asphalt at the joint;
`GradePad` does the same for a plinth and its batters
(`Zoning.SlopedSite.PadHeight`). Each detail target is worked out from the
ground before the step, sample by sample; samples beyond the reach but where
layer 1's change shows through (a cell and a half around a corridor, a cell
around a plot) are pinned to the ground they had, so a neighbouring pad or
road keeps its shape. A corridor walks only the 8 m cells near its
path pieces, so a long diagonal road does not walk its bounding box; where a
block is already finer, its spacing is used. Where the ground beside a kerb
or a plinth stands 25 cm or more above or below it (`Terraformer.EdgeStep`;
a cutting or embankment starting at the kerb, a pad on a slope), a band of
0.5 m blocks follows the edge (issue #1083); level ground keeps its 2 m
blocks, which is most of a city. A 1 km square district with streets every
128 m graded 20 m each side at 2 m, and half of them with 0.5 m kerbs, holds
about 4.3 MB of detail in blocks, where refining whole tiles to their finest
spacing would take 10.5 MB (`TerrainDetailBenchmarks`); a 0.5 m kerb costs
about 150 bytes a metre. The earth moved and
its price come from the detail samples (|change| x spacing²), layer 1 being
only their outline, and `TerraformResult.Cut` / `Fill` split it, the hooks
for pricing cut by geology (#232, #233). Everything is deterministic and
saved with the detail (`core.map` version 2; no format change). 2 m keeps a
fully built 5 by 5 km city at about 26 MB of detail; 1 m would be four times
that. Tests: `RoadGradingTests` (the road bed, determinism, saving),
`BuildingSlopeTests` (the pad).

**Natural shores** (issue #1085, `ShoreDetail`) get finer ground on a new
map, before anything is built: sea coasts, river banks and lake edges, which
the map's cells blur into a slope a cell wide. Along every map cell whose
corners are partly under the map's own water, the pass writes detail at 1 m
on beaches and urban waterfronts and at 2 m on rocky or wooded banks, from
the land cover (`MapStorage.ShoreKindAt`: sand in the geology is a beach;
homes, shops, industry and transport in the land-use plan an urban
waterfront; granite, schist, basalt, limestone, sandstone or chalk a rocky
bank; anything else a wooded or natural one). The waterline stays where the
cells put it (a real map's elevation with OpenStreetMap's coastline and
water as the importer laid them on the cells; an invented map's generator);
the bank around it is shaped to the kind's profile (`ShoreDetail.ProfileFor`):
from the waterline the land rises at its slope until it stands clear of the
water (a beach 1 in 12 to 0.4 m, an urban edge 1 in 1 to 1 m, a rocky bank
1 in 1 to 1 m, a natural one 1 in 2.5 to 0.6 m) and the bed falls likewise
(0.6, 1.5, 1 and 0.6 m deep); ground already higher, or a bed already deeper,
is left alone. It is shaped in full within 6 m of the cell holding the
waterline (`ShoreDetail.StripMetres`) and fades out over 2 m more: the
waterline is somewhere in that cell and the real shore within about a cell
of it, so this takes in the beach face or the bank from the first metre of
water to the top of the slope; wider would add bytes with no data behind
them (the elevation is about 30 m). It is deterministic (the map is worked
in fixed 256 m windows, in order). A real map's builder writes it beside the
map (`RealMapBuilder` calls `MapStorage.WriteShoreDetail`, file
`shore-detail.bin`, `TerrainDetail.Write`'s format), which a new game starts
with; an invented map makes it again when it is made or opened
(`ProceduralHeightSource.NewMap`, `MapStorage.FromDescription`). A save keeps
it with the rest of the detail layer, so loading a save reads the saved
detail as before. Maps built before it have none until they are built again.
The waterline, beaches, flooding and boats' depth read it through `HeightAt`
unchanged. A 6 by 4 km coastal map with 15 km of shore builds it in about
half a second and adds about 1.5 MB to a save, about 100 KB a kilometre of
shore (`TerrainDetailBenchmarks`). Restore on the terraform brush fades it
away like any other detail. Tests: `ShoreDetailTests`.

For what comes next: the terraform brush (#130) picks
`Detail.SpacingForBrush(radius)` and grades through `GradeDetail` below the
map's cells, through layer 1 above (see the terraform tool, above). `TerrainDetail` is plain C# (no Unity
types), tested in .NET (`TerrainDetailTests`); `TerrainTests` covers it
through the map.

## Never all at once

Layer 0 is a pyramid of 256x256 tiles: level L samples every 2^L cells, and the
top level holds the whole map in one tile (a 200 km map has 8 levels).
`TerrainMap` reads tiles from its source on demand and keeps at most 768 in an
LRU cache (about 200 MB).

Every level is a point sample of the same surface, so a coarse vertex has
exactly the height of the fine vertex under it. The renderer
(`TerrainRenderer`) draws a quadtree of 64x64-cell chunks, each from one
pyramid level, splitting chunks that are closer to the camera than 2.2 chunk
widths, and below level 0 only where there is finer detail (see "Drawing
it" above). Skirts hide cracks between levels. A 200 km map seen whole is about 40
chunks; a street-level view a few hundred.

## Sources of layer 0

| Source | Use |
| --- | --- |
| `ProceduralHeightSource` | Invented maps: sea, plains, hills, ridges from a seed. Stores nothing but its settings. |
| `TileFileHeightSource` | Maps written to disk, e.g. imported from real elevation data |
| `FlatHeightSource` | Tests |

## Layouts of invented maps

An invented map can be laid out **side by side** on the New game page
(issue #892, `ProceduralSettings.Layout = Sides` with `North`, `East`,
`South`, `West` and `Middle`; shapes in `Core/Terrain/MapLayouts.cs`, rivers
in `Core/Terrain/InventedRivers.cs`; tested in .NET by `MapLayoutsTests` and
in Unity by `MapLayoutTerrainTests`). The player chooses what each side
becomes; the seed varies the shapes (the bends of the shores, where a river
enters, how it winds) but never the directions. **Any**, the default, is
land and sea wherever the noise puts them, as every map made before layouts.

| A side | What it makes | The water level |
| --- | --- | --- |
| Land | No sea along it | Ponds in the lowland when no side is sea and there is no lake |
| Sea | The sea along that side; with neighbouring sea sides the coast turns the corner. Three sea sides make a peninsula; four make an island, with a headland of the mainland at the middle of the edge the seed picks (north, east, south or west), 200 m across a strait | How far the sea reaches in, up to about half the map |
| River | A river entering or leaving at that side (near its middle, moved along it by the seed) | Its width, 30 to 200 m, and depth, 2 to 5 m |
| Mountains | A range along that side, rising to `MountainHeight` | - |

The **middle** is land, or a lake (a toggle on the page) whose size grows
with the water level. The lake stands **above the sea**: its water is a few
metres up (`MapLayouts.LakeLevel`), the land is raised around it, and it
drains by a river that falls from its level to the lowest side (a sea side,
else land, else a river side, else mountains; the seed picks among equals). Whole-map layouts (coast, island, peninsula, bay,
valley) are gone: the sides make them (a valley is mountains on two opposite
sides; a bay is a coast).

Rivers meet the lake and each other as water would (issue #957). With a
lake, every river side runs **into the lake** and ends at its level, whatever
else there is, and one river leaves the lake for the lowest side (the sea if
there is any); no river runs across the lake. With no lake, a river runs from
its side to the sea (the side across, else the nearest sea side), else, when
there are several river sides, to where they meet, and out by the one whose
edge lies lowest; a river alone on land rises in the hills 60 % of the way in
and leaves by its side. Where two rivers' courses would cross on land, the
smaller (the shorter; never the lake's outlet) **joins the bigger** there as a
tributary, and the bigger carries on to its end, wider below the confluence
(the square root of the rivers it carries, at most twice as wide). Rivers that
run to the same sea side may still overlap out at sea, where both are sea.
Rivers **fall**: their valley is cut into the ground with a floor 1 m above
the sea at the river's end (at the lake's level for a river into the lake,
and at the bigger river's floor for a tributary) and 1.5 m higher for every
km upstream, so no floor rises downstream, through the lake or where rivers
meet. A tributary's water ends at the level of the river it joins; otherwise
the water itself is the real maps' ([Water](#water)):
`WaterFeatures.ComputeLevels` sets the surface (it follows the lowest ground
and never rises downstream), `WaterFeatures.FillTile` carves the bed and
gives the wet samples (`InventedWaterSource`), and the lines are the map's
`WaterLines`, so [River flow](#river-flow) gives them their flow from the
rain. The ponds are at sea level; the lake's outlet is a river of its own, whose floor falls the whole way from the lake's level to 1 m above the sea.

The shape decides where the shore is; the noise only adds plains, hills and
ridges on the land, so land and water are exactly where the sides put them.
Since #958 (`Shape` 3) the land rises to the base elevation over its first
1.5 km from the sea, and a map laid out by side is worn by water as one laid
out by the seed is ("Worn by water" below).
Land rises from 0.4 m at the shore over 150 m, and the sea floor falls from
0.6 m under it (the coast choice below changes this). **Hills** and **Mountains** are the settings' `HillHeight`
and `MountainHeight`.

### The shape of the land (issue #960)

Under the sliders for water, hills and mountains, the New game page offers:

| Choice | What it does | Setting |
| --- | --- | --- |
| Terrain scale | How broad hills and valleys are: 1.5 km for tight, broken hills to 10 km for broad rolling land (6 km before) | `FeatureSize` |
| Base elevation | How high the land stands away from the shore, 0 to 1 500 m: it rises to it over the first 1.5 km inland; a map with no sea is a plateau. The climate follows, as it does any height (colder by 6.5 °C a km). On maps laid out by side too since #960 (`Shape` 3): the land rises from the sea sides, and the geology reckons its uplands from the base ([GEOLOGY.md](GEOLOGY.md)) | `BaseElevation` |
| Coast | **Beach**, low and gentle, as before; **Cliffs**, a rise of 20 to 80 m (the noise picks) between 12 and 40 m from the water over a narrow shore at 1.5 m, the sea deep close in; **Rocky**, a rise of 3 to 10 m over the first 20 m, broken by boulders; **Inlets**, long winding bays cut into the land, deep at sea | `Coast` |
| River width | **With the water** (from the water level, as before), or narrow, medium or wide whatever the water level: 30, 80 or 160 m for a layout's rivers, 8, 15 or 30 m at the source for the rivers where the water drains (they widen downstream) | `Rivers` |
| Woods | **Bare** (no natural land, as every map made before), **Some** (the default) or **Much**: the woods, heath, wetland and rock the map starts with ("Woods, heath and rock on invented maps" below, issue #956) | `Woods` |
| Nature reserves | **None**, **A few** (the default) or **Many**: how much of the natural land is a nature reserve, protected as a real map's ("Nature reserves" below, issue #956) | `Reserves` |
| Landforms | **On** (the default) or **Off**: the shapes of the ground that belong to the map's climate and rock ("Landforms" below, issue #961) | `Landforms` |

On a map laid out by the seed, a coast other than a beach (or a base
elevation) shapes the ground by its distance from the shore, worked out from
how fast the noise changes there, as maps laid out by side do with theirs
(`ProceduralHeightSource.ShapedHeight`, `CoastHeight`); the shore stays where
the noise puts it, but for inlets, which move it inland along their bays. The
choices are remembered with the layout (`UserSettings.LastGround`) and can be
given to `-osnewmap` ([COMMANDS.md](COMMANDS.md)). The preview shows them;
since #960 the small pictures of the sea sides show the coast chosen too
(cliffs and rocky shores as a dark band, inlets cut into the land).

### The code of a map (issue #1822)

The New game page copies a generated map as a short text (`MapCode`,
Unity-free): `width,length,seed`, then the parts of `-osnewmap` through the
climate and the grid, then the generator's `Shape`, and the natural hazards
when they are not the usual ones (issue #1819). Pasted there it sets the
size, seed, ground, climate and grid, and the same text works after
`-osnewmap` (which uses the newest generator when the last part is left out).
A text with a size, climate or generator this game does
not make is refused. A **challenge code** ([design/GOALS.md](design/GOALS.md))
carries the rules too; since #1822 it says whether the map has landforms, and
a code shared before, which did not, means none, as it always has.

### The picture of a new map (issue #1822)

`UI/Menu/MapPreview` draws the generator's ground with no tiles: every pixel
of the relief, and for each four pixels the land cover and reserves by the
same rules as the map's plan (`GeneratedLandUseSource`, whose rock is here
reckoned from the cover's coarse grid, with the map's base elevation and
landforms, so single pixels at the edge of a rock can differ). Rivers come from their lines (`PictureLines`). `MapSurvey` reads
the same ground for the figures under the picture, the note on a poor map and
the dice ([UI.md](UI.md) "Main menu").

### Worn by water: rivers and lakes where the water drains (issues #958, #959)

A map laid out by the seed made from now on (`ProceduralSettings.Shape` 1,
`ProceduralSettings.Fresh`: the New game page, the quick start and
`-osnewmap`) is worn by water before it is played, and gets rivers and lakes
where its water drains (`Core/Terrain/TerrainDrainage.cs`, tested in .NET by
`TerrainDrainageTests`; on real ground by `InventedDrainageTests`). An
`-osnewmap` map holds that water only with landforms on, in a hosted game or
with `-osoutsideroad`; else the beds above the sea are dry (#1643):

1. Once per map, the noise is sampled on a coarse grid, 256 cells across the
   longer side (31 m on an 8 km map, never under 16 m).
2. Sixteen rounds of erosion: the water's way down is found by a priority
   flood from the edges and the sea (so every hollow drains over its rim);
   each land cell is cut towards the next cell down, faster the more ground
   drains through it (stream power, solved from the sea up so it is stable),
   never below that cell, nor more than 40 m or half its height above the
   sea, nor below the sea; water standing in a hollow does not cut; slopes
   steeper than 0.8 slump. In one thread, in a fixed order, ties broken by
   the cell's index: every machine makes the same bytes.
3. The worn ground minus the noise is a smooth correction, added to the noise
   sample by sample as tiles are made, so tiles are still made on demand.
4. **Lakes** fill the hollows that would hold water at least 2.5 m deep over
   at least 0.3 km² (0.05 km² with all the water), at the level where they
   spill. Their water stands wherever the ground near them is below that
   level.
5. **Rivers** run where at least 2.5 km² drains (0.4 km² with all the water:
   more water, more rivers), down the water's way, from where no river runs
   in or from a lake's outlet, to the sea, a lake or the map's edge. Where
   two meet, the one that drains less joins the other at a confluence. A
   river shorter than 8 cells that nothing joins is dropped. Their courses
   are rounded off; their valleys are cut to a floor that follows the worn
   ground and never rises downstream; their water levels come from
   `WaterFeatures.ComputeLevels`, end at the level of the lake or river they
   run into and stand no higher than the lake they leave. They widen
   downstream with the square root of the area drained, up to four times
   their width at the source, a new line each time they are half as wide again.
   Lines narrower than two grid cells are drawn as ribbons, as a real map's
   streams are.
6. **Sediment** (maps made from `Shape` 2 on): in each round, from the
   highest cell down, the water carries what it cut and what came from
   above; where it can carry less (a gentler slope, water standing in a
   hollow) part of the rest settles, at most 0.3 m a round and 6 m in all
   above the noise, and in a hollow at most half the water's depth. What
   reaches the sea or the map's edge is gone: the sea floor is never raised.
   So the plains, the valley floors and the foot of slopes fill a little
   while the slopes are cut. A map of `Shape` 1 keeps its ground.
7. **Shores and flat ground** (maps made from `Shape` 4 on, issue #1822).
   Before, some shores and rivers ran dead straight along the coarse grid,
   for up to some kilometres. Sediment filled a hollow's edge a column of
   cells at a time into a bank a little over the water; now a hollow as deep
   and large as a lake keeps its bed, and only smaller ones silt up. Over flat ground and filled hollows every way down is
   as good as another, and the water took the grid's; now such ground rises
   a little more here and less there, in patches some cells across that
   follow from the seed (`DrainageOptions.Wander`), so rivers wind through
   it. And no valley is cut below the lake its river runs into, itself or by
   the rivers it joins, so no ground beside a lake lies under its water and
   dry. Maps of `Shape` 1 to 3 keep every byte
   (`OlderGeneratorsTests` in .NET holds prints of them).

The road to the outside and the quick start's starter area see the rivers
and lakes as water, so the road bridges them and the starter area stays dry.
It takes about half a second on an 8 km map (measured in .NET; Unity's Mono
may be slower), once, the first time anything asks for the ground: the
preview's worker on the New game page, or the loading of a new game. A frame
of play costs nothing more: the correction is part of each tile as it is made. A map made before keeps `Shape` 0 and its
ground; such a map, or one with the new choices, is `map.json` version 3,
which older games refuse.

**Maps laid out by side (issue #958, `Shape` 3).** A map laid out by side
made from now on is worn the same way, with its sides as the drainage's
edges: the sea sides take the water; a mountain or land side is closed (no
water leaves there), and so is a river side, where instead the river comes
in, a large flow (16 times what makes a river) at the middle of that side
(`ProceduralHeightSource.SideInputs`, `DrainageInputs`). The chosen rivers
then find their own way down the ground to the sea, the lake's outlet or
another open side, and more streams and lakes form, their number following
the water slider as on maps laid out by the seed (with a sea side the slider
also widens the sea, which takes land the streams would run on). Where a
hollow against a river side fills as a lake up to the edge, the river still
rises where it comes in and runs into that lake, however short it is
(`TerrainDrainage.ComesIn`, #958). With no sea, the lake's
outlet side (or, with no lake, the side the layout opens) is the way out;
were every side closed, all are opened again. The layout's own carved river
courses and fixed lake level are kept only for maps of `Shape` 2 and before.
The whole map is `map.json` version 4 (`MapStorage.WornMapVersion`), which a
game from before #958 refuses; tested by `SideDrainageTests` and in .NET by
`TerrainDrainageTests`.

The lakes' water joins the river flow ([River flow](#river-flow)): a river
that runs into a lake carries on down the river that leaves it.

Not yet: rivers coming in from a side at any point but its middle.

### Landforms by climate and rock (issue #961)

An invented map takes the shapes its climate and its rock make in nature, on
any continent: dunes and dry river beds in a desert, U-shaped valleys where
the mountains once stood under ice, hollows and gorges in limestone,
volcanoes where the rock is volcanic, winding rivers and swamps in the wet
tropics. Real maps already have theirs and get none; they share only the
look of the ground (below).

**From data.** Each `landforms/*.toml` of a package is one landform
(`Core/Terrain/Landforms.cs`): the shape it asks for, the climate it forms
in, the rock it forms on, how much of it there is and how big it is. The
game's own are the package `core.landforms`; another package adds its own, or
replaces one by its id. Of two with the same shape that both fit, the higher
`priority` wins.

| Key | What |
| --- | --- |
| `id`, `name` | Lower case letters, digits and `-`; the English name, for the console |
| `form` | `dunes`, `mesas`, `wadis`, `salt-flats`, `glacial`, `karst`, `cones`, `lava-plains`, `meanders`, `swamps`, `weathering`: built in code |
| `annual`, `warmest`, `rain` | [lowest, highest] of the weather station's yearly mean and warmest month's mean (°C) and its yearly rain (mm). Left out: any |
| `units` | The geology units it forms on (`limestone`, `marl-basin`, …). Left out: any |
| `share` | How much of the ground that suits it, 0 to 1 |
| `size`, `height` | Metres (for `meanders`, river widths) |
| `cooling` | For `glacial`: how much colder the ice age was, °C |
| `widen` | For `meanders`: how much wider the rivers are |
| `priority` | A whole number, 0 when left out |

| Shape | Where the game's own files put it | What it does |
| --- | --- | --- |
| Dunes | Under 250 mm of rain, warmest month over 18 °C, on soft rock and level ground | Crests up to 14 m high, some 220 m apart, across the year's prevailing wind, with a long back and a short steep front; dune sand in the geology, sand in the cover |
| Mesas and buttes | Under 400 mm, on sandstone and limestone | Flat tops 90 m over the land, a cliff, and a skirt of scree |
| Dry river beds (wadis) | Under 250 mm | A river that rises on the map is a bed with no water but after a storm ("Dry river beds" under "River flow"). A river that comes in over the map's edge keeps its water all year, as the Nile does |
| Salt flats | Under 300 mm | Hollows with no way out dry to a flat white pan: no lake, salt in the geology and the cover |
| Glacial valleys | Yearly mean under 18 °C, over 300 mm; above the ice line, where the mean of the ice age, 6 °C colder, was under -1 °C (some 1,640 m in Porto's climate, the sea in Lapland's) | Among hills, valley floors cut down and widened to a U, cirques at their heads with small lakes, long lakes behind the sills, and a moraine where each glacier ended. On a mild map only the high mountains; on a cold one most hills. Plains stay plains |
| Karst | Limestone and chalk, over 450 mm | Dolines, hollows whose water goes underground, rivers that sink and rise again further down, and gorges (its rivers cut up to 2.5 times as fast) |
| Volcanoes | Volcanic rock, any climate | Cones up to 520 m with a crater, one in four a wide caldera; a crater holds a lake where rain falls. A volcanic eruption starts from their craters first ([design/DISASTERS.md](design/DISASTERS.md)) |
| Lava plains | Volcanic rock | Low ground levelled by the flows, with small hummocks; bare rock that greens over sooner in the wet |
| Winding rivers | Mean over 21 °C, over 1,200 mm | Rivers 1.6 times as wide, winding over their plains, with cut-off bends (oxbow lakes) beside them |
| Swamps | The same | Wetland on low, flat ground within 600 m of the water |
| Red earth | Mean over 20 °C, over 900 mm, on hard rock | Laterite, deep and poor, over 70 % of it ([GEOLOGY.md](GEOLOGY.md)) |

**How it is made** (`Core/Terrain/LandformField.cs`, tested in .NET by
`LandformsTests`): on the drainage's grid, in four steps.
`Before` raises volcanoes and mesas and levels lava plains on the noise;
the water then wears them. `Reshape`, between the wearing and the drainage,
cuts the glacial valleys and the closed hollows, and the rivers and lakes are
worked out on that ground (`TerrainDrainage`, whose `DrainageShaper` also says
which hollows hold no lake and which lose their water underground). `After`
lays dunes, dolines and flat pans on the worn ground. One thread, a fixed
order, whole-number hashes: every machine makes the same bytes. The middle of
the map, where the town starts, keeps its ground (nothing within the lesser of
600 m and 12 % of the shorter side, all of it from twice that), and no shape
moves a shore.

**Kept with the map.** `map.json` keeps a copy of the landforms the map
was made with and the climate they came from (`"Landforms"`), so a package
changed later never moves the ground of a map made before. Such a map is
version 5, which older games refuse; one with none stays as it was. Since
#1651 the block also says that the dunes, salt pans and fresh lava bear no
trees in the simulation (`"TreelessGround"`,
[design/FORESTRY.md](design/FORESTRY.md)); a map made before keeps its woods
there. Maps made before landforms have the choice off, and `-osnewmap` maps have none unless its
`landforms` part says `on`; its `climate` part picks the climate
([COMMANDS.md](COMMANDS.md)). The console's `landforms` lists them and where
the volcanoes, dry beds and pans lie.

**The look of the ground**, on every map, invented or real
(`Core/Terrain/GroundLook.cs`, tested by `GroundLookTests`;
`Presentation/Terrain/GroundLookPresenter.cs`; Terrain.shader): one texture
over the map, a texel 32 m or a 1,024th of the longer side, filled in the
first seconds, of the bare ground that shows through the grass:

- in **dry land** the rock's own stony ground (red over sandstone, pale over
  limestone, dark over basalt). How bare follows de Martonne's index, the
  yearly rain in mm over the mean temperature plus 10: all bare under 5
  (Riyadh 3), grass from 16 up (Lisbon 28, Warsaw 29), steppe between. River
  silts stay greener;
- **sand** where the geology has dune sand: open in the desert, half grown
  over on a wet coast;
- **salt** on salt flats, **lava** where it is young, **red earth** over
  laterite.

**Ground below sea level** is painted as a sea bed only where water stands over
it (`DryLand`, issue #1820): a polder, the Dead Sea shore and Death Valley have
their grass, bare ground, woods and winter snow. The depth is measured from the
mean sea level, so what the tide lays bare keeps the bed's colour. The bed ends
where the ground comes out of the drawn water (`WaterShoreLevels.OverGround`),
also in the coarse chunks seen from afar. **Low ground** is beach sand only
within some 250 m of the sea (`SeaShore`, `_OsShoreTex`); further inland, on
reclaimed land say, it has its own ground.

**Lasting snow** lies above the height where the year's mean is under
-4 °C, from the map's own climate rather than at a fixed 1,800 m: about
3,000 m in Porto's, 1,000 m in Lapland's, 5,000 m in the tropics'. Winter's
snow comes below it as before ([SKY.md](SKY.md)).

Not yet: landforms on a map laid out by side made before `Shape` 3; dunes
that move; glaciers drawn as ice; caves; shapes painted by hand in the
scenario editor.

### Woods, heath and rock on invented maps (issue #956)

A map made with **Woods** some or much starts with natural land in its
land-use plan (`Core/Terrain/LandCover.cs`, tested in .NET by
`LandCoverTests`; on real ground by `InventedLandCoverTests`):

- **The ground** is sampled once on a coarse grid (256 cells across the
  longer side, at least 16 m; `LandCoverGround`): the height, the slope,
  where water stands (the sea, lakes and rivers) and the distance to it.
- **Each 16 m cell of the plan** gets a cover from that ground, the geology
  ([GEOLOGY.md](GEOLOGY.md)), the soil's natural fertility and the map's
  climate (its station, or its own `climate.json`), broken up by the seed's
  noise so outlines follow the ground and never the grid:
  - **bare rock** on cliffs (steeper than about 1 in 1), where the warmest
    month is under 5 °C, above the tree line on slopes, and on crags of hard
    rock;
  - **wetland** on bog and marsh ground, and on low, flat land beside the
    water (under 4 m above the sea);
  - **heath** above the tree line (a warmest month under 10 °C);
  - **woods** where the rain allows (none under 250 mm a year), more on
    slopes too steep to farm and along valleys, less on the best soil: about
    30 % of the land that suits trees with some, 60 % with much;
  - **heath and scrub** on poor or dry ground (desert scrub where it is
    driest) and on the high moors;
  - **grassland** everywhere else.
- **The plan** gets Natural for woods, heath, wetland and rock; grassland
  and water stay unplanned, so they can be zoned. Forest stands, tree cover,
  wildfire, dam clearing and the ambience sounds then read it as they read a
  real map's. The quick start's starter area is planned over it. Its kinds of
  tree come from the climate, as on real maps ([design/FORESTRY.md](design/FORESTRY.md)).
- **Saved as changes only**: the plan from the seed is worked out again when
  the map opens (`GeneratedLandUseSource`), as the geology is; a map made
  with woods is `map.json` version 3 (4 with reserves). A map exported after terraforming has no
  generator any more, so its plan, reserves and cover are written whole (`MapStorage.WriteEdited`,
  issue #1821). `-osnewmap` maps stay bare unless its
  `woods` part asks.

#### Nature reserves (issue #956)

A map made with **Nature reserves** a few (the default) or many has nature
reserves on its natural land, as real maps have national and natural parks
(`LandCover.ReserveAt`): broad patches of the seed's noise about 2 km
across, the strongest few, or with many a larger share of them; never
within a third of the map's shorter side and 600 m of its
middle, where the town grows. Where natural land lies in one, the plan says
**Protected** and the protected-areas layer **Nature**, both worked out
from the seed when the map opens (`GeneratedLandUseSource.Reserves`) and
saved as changes only. So, as on a real map: no zoning and no service or
utility buildings there (stops and roads may cross), its stands are
reserves forestry never fells ([design/FORESTRY.md](design/FORESTRY.md)),
and the land-use and protected-areas views show it. Maps made before have
no `Reserves` setting and keep none; a map with reserves is `map.json`
version 4. `-osnewmap` maps have none unless its `reserves` part asks
(`none`, `few`, `many`). Tested by `LandCoverTests` in .NET and on real
ground by `InventedLandCoverTests`.

#### Woods drawn (issue #956)

Every map draws its land cover (`Presentation/Terrain/WoodsPresenter.cs`).
Natural land whose cover is grassland is grass with lone trees, not woods
(issue #1824):

- **What grows** comes from data: each `vegetation/*.toml` of a package is
  a biome (`Core/Terrain/Vegetation.cs`, tested by `VegetationTests` in
  .NET), the annual mean temperature and yearly rain it grows in, and the
  models of its conifers, broadleaves, lone trees, shrubs, reeds and rocks.
  The map's climate picks the biome it lies in, or the nearest (ties go to
  the higher `priority`). core.nature (`Tools/assets/nature.py`) ships
  seven: boreal, temperate, Mediterranean, subtropical, tropical, savanna
  and desert, with low-poly wild spruce, Scots pine, juniper, oak, beech and
  birch (each in summer, autumn and winter), holm oak, eucalyptus, laurel,
  a rainforest tree, a wild palm, an acacia, heather and gorse, scrub, a
  desert saltbush, reeds, boulders, slabs and outcrops. A region kit may
  replace a biome by its id (#962). The rules of what covers the land stay
  the same everywhere.
- **Where** (`WoodsLayout`, tested by `WoodsLayoutTests`): each 16 m square
  of woods gets four to six trees, heath three shrubs and now and then a
  lone tree, a marsh three clumps of reeds, bare rock a boulder one time in
  three, open land not yet planned a lone tree one time in seventy; placed
  from the seed, the same every time. Woods follow their stands: a conifer
  or broadleaf stand draws its kind with a few of the other, young stands
  small trees, felled or burnt ones none (scrub regrowing). Only Natural and
  Protected land in the plan is drawn, so zoning or planning the land takes
  its trees away from the view.
- **What hides them**: roads (with 2.5 m either side), building plots,
  service buildings, placed things larger than 25 m², airports
  (`AirportClearing`, #1703) and the loading places, stores, gates and hump
  towers of goods terminals (`FreightQueries.Clear`, #1749) hide the trees
  where they stand (`GroundClearing`); the stands are not felled by it.
- **How far**: one tree in three and every lone tree are drawn out to 2 km
  (1 km at the lowest graphics detail, 2.5 and 3 km at the highest), the
  rest, the shrubs, reeds and rocks to 35 % of that, as still batches in
  blocks of 512 m filled nearest first within 3 ms a frame. Beyond, and
  lightly under them, the ground takes the canopy's colour
  (`Terrain.shader`'s `_OsCoverTex`, a texel every 32 m or more), fading in
  between the two distances. Broadleaf models take their season's look.
- **Real maps**: the import writes a `cover` layer from OSM
  (`LandUseFeatures.ClassifyCover`: forest and wood, heath and scrub,
  wetland, bare rock and scree, sand, grassland); a real map imported before
  has none and draws its Natural and Protected land as woods.
- **Beaches and dunes of real maps** (issue #1628): `natural=sand`,
  `natural=dune` and `natural=beach` are sand in the cover, and Natural in
  the plan. A beach whose `surface` says something else than sand (pebbles,
  shingle, rock) is not, by the one rule the geology uses too
  (`GeologyHints.IsSand`): it is rock in the cover (issue #1652), drawn with a
  boulder here and there. A forest planted on sand (`landuse=forest`) stays woods, also
  when it is an element of its own with the same outline; otherwise the
  smaller area wins where two overlap. Sand
  bears a bush here and there and no stand of trees
  (`LandCover.TreePlan`): no timber, no canopy or green space, nothing to
  clear with a permit, and rain runs off it as off bare ground. The plan
  still keeps it Natural, so it takes homes or shops only once the plan is
  changed, and land near it is worth more, as near other open land. An
  OSM beach draws no tourists by itself: only beach buildings of a package
  do ([ECONOMY.md](ECONOMY.md)).
- **Rock with and without trees** (issue #1652): a beach of pebbles holds no
  stand of trees either. Its cells carry a mark (`LandCover.Treeless`) that
  bare rock and scree do not: those keep thin stands on their poor soil, as
  the rock of invented maps does, so games on maps imported before lose
  none. Bare rock and scree mapped as multipolygon relations are imported
  too; before, they stayed unplanned.
- **Maps imported before #1628 or #1652** keep what they have: trees on their
  beaches and dunes, or on those of pebbles, until they are imported again. The game opens a finished map of
  the same place as it is, so delete its folder first, or give the new one
  another name.

Cost: one grid of 66 000 ground samples the first time the plan is read
(about as much as the drainage), then a few dozen operations a plan cell
as tiles load; nothing a frame.

Not yet: a tint of autumn and winter for broadleaf woods seen from afar
(their models change with the season, the tint does not); region kits' own
biomes (#962). Sand and salt are covers of their own since #961, natural land
in the plan: a bush here and there on sand, nothing on salt, and no stands
of trees on either (#1628, #1651).

The road to the outside finds dry land on every combination of sides (all
512 with or without the lake are tested in .NET, at two map shapes): with no
sea and no lake, the ponds keep a dry way from the middle to the first side
that is not mountains; a river is bridged; the island's headland, on whichever side
the seed puts it, is within a bridge's reach. No combination is refused.

`map.json` keeps the layout with the other settings (`"Layout"`, `"North"`,
`"East"`, `"South"`, `"West"`, `"Middle"`, and since #958 to #960 `"Shape"`,
`"BaseElevation"`, `"Coast"`, `"Rivers"`, as numbers). A map laid out by
side is version 2, so a game from before layouts refuses it rather than
making other ground from it; a map worn by water or with the new choices is
version 3; one of `Shape` 3 or with nature reserves version 4 (#956, #958); one with landforms version 5 (#961); one of `Shape` 4, with landforms or without, version 6 (#1822), which 0.1.0-rc.1 and older games refuse; every other map stays version 1, and a map with
no layout is made as before. These layouts were never released, so a
version 2 map may change shape between builds. The rivers are rebuilt
from the settings, as the ground is (an edited map writes its water with its tiles),
so a game saved before #957 on a map it has not edited gets the new rivers
when it loads, with no version flag.

## The road to the outside

A new game on a generated map (not in the scenario editor, nor on a
scenario's own map or starting city) begins with a **main road** to the
outside world (issue #637, `MapCreation.QueueOutsideRoad`): a rural road,
free and already built, from the dry ground nearest the middle of the map to
the edge, where its end is within the 40 m that make a road end a link to
the outside ([ECONOMY.md](ECONOMY.md)). At its town end stand a 15 kV
**grid connection** (`power.grid_mv`), a **transformer kiosk**
(`power.transformer`) with a 15 kV line from it, and a **bulk water
connection** (`water.bulk_connection`). The kiosk and the water connection
are within 20 m of the road's end junction, so a 400 V cable and a water
main under any road joined there are fed; the player still lays both under
the streets, in an unbroken run back to that junction. (Buildings take only
400 V, which the 15 kV connection never feeds without a transformer.) All
are ordinary commands issued as the rules, so they are saved with the city,
replayed with it and not counted by tutorials. A game hosted
with `-osnewmap` (`-osserver` or `-oshost`), and any `-osnewmap` with `-osoutsideroad`, gets the same
road (issue #1822, `UI/CommandLineCity.cs`); other scripted maps stay bare.

`Core/Setup/OutsideRoadPlan` (tested in .NET) finds the route from the
ground's heights alone, so the same map gets the same road: a cheapest-path
search on a coarse grid (100 m, coarser past 25 km a side) that stays 1.5 m
above the sea and avoids steep ground (on an invented map it takes the ground
15 cm lower than the generator's managed heights, `MapCreation.TileHeightMargin`,
as the drawn tiles come from Burst and can be lower: up to 92 cm has been
measured, #1630; see [TESTING.md](TESTING.md)), straightened where the straight line
stays dry and cut into pieces of at most 250 m. A start is looked for within
a third of the shorter side of the middle. A map where no dry route leads out
from there (an island) gets a road that bridges water: the search is run again
with water allowed at 25 times the price of dry ground, so the road crosses at
the shortest place, and each wet stretch becomes one straight bridge piece
(`OutsideRoadPlan.Bridged`, built as a constant-slope road, on a viaduct
where it runs high) from dry ground to dry ground. Crossings within 40 m of
each other join into one. A crossing longer than 500 m gets no road, and no
ferry is planned. Where the ground at the end is wet, the
connections stand at one of the next few corners; one with no dry spot is
left out.

On the map, a notification at the road's town end leads to it, and while the
city has no building yet, labels name the grid connection, the water
connection and the road ends leaving the map (`UI/Hud/ConnectionLabels.cs`).

**The planned starter area** (the quick start only, issue #636, see
[UI.md](UI.md) "Quick start"): the land-use plan by the road's town end is
set to homes on one side (100 to 300 m along the road, up to 230 m from it),
shops on the other near the end and light industry 420 to 520 m out
(`OutsideRoadPlan.StarterArea`, tested in .NET;
`MapCreation.QueueStarterArea`). Only the plan: no streets or zoning, which
are the player's to lay. A patch keeps to dry ground no steeper than 15 %,
which any building takes (issue #1822): where its usual place is wet or
steep it moves farther along the road, then across it, to the first place
with room for all of it, or the most; only where nothing is that level does it
take ground its own buildings can still stand on, and else it is left out. The changes are
`ChangeLandUsePlanCommand`s issued as the rules, saved in the map's layers,
and a notification leads there; L shows the plan.

Not yet: a ferry link to leave an island whose crossing is too long for a bridge.

## Real places

`MapImporter` cuts a rectangle out of real elevation data and writes it as a
tile map. The first supported data is Copernicus DEM GLO-30: free, worldwide,
about 30 m between samples, one GeoTIFF per 1 x 1 degree, downloadable without
an account from
`https://copernicus-dem-30m.s3.amazonaws.com/Copernicus_DSM_COG_10_N38_00_W010_00_DEM/Copernicus_DSM_COG_10_N38_00_W010_00_DEM.tif`
(change the latitude and longitude in both places; the name gives the tile's
south-west corner). `GeoTiff` reads these files directly (tiled float32,
deflate, floating-point predictor), so no GDAL is needed. Downloaded files are
untrusted: every size and offset in a file is checked against its length and
limits (images up to 2^20 pixels a side, tiles or strips up to 4096 x 4096
samples, at most 128 MB of decoded blocks cached), a broken file throws
`InvalidDataException` and is closed again, a block that will not inflate reads
as no data, and a bad tile closes the tiles opened before it
(`Tests/EditMode/ParserFuzzTests.cs`). A place name from the search becomes a
map folder name through `GridSpacing.SafeFolderName`: no "." or "..", no
Windows device names (CON, NUL, COM1...), no trailing dots, at most 100
characters, and it must stay a direct child of the maps folder.

The map is centred on a latitude and longitude with a local equirectangular
projection: X is metres east, Z metres north. Heights between data samples
come from a Catmull-Rom spline, so 30 m data upsampled to 8 m stays smooth.
The sea is what has no data, and the flat 0 m ground (within 0.3 m of it)
joined to that or to the map's edge: a flood fill on a 32 m grid
(`SeaRule`, issue #528) through near-zero samples only. Ground at or below
0.3 m beside that is the sea and is lowered to 4 m under sea level; land
lower than sea level elsewhere (a polder behind its dyke, the Dead Sea
shore, Death Valley) stays land below sea level, and neither the sea nor
the tide (`TidalMask` starts only from the sea) floods it. Longitudes are
wrapped to [-180, 180) everywhere (`Longitudes`, issue #531), and a map
across the antimeridian finds its tiles on both sides.

25 squares of Armenia, Azerbaijan and Georgia (N38 E045, E046, E048 and E049,
N39 E044 to E049, N40 E043 to E050, N41 E043 to E049; the two buckets'
`tileList.txt`, 28 December 2026) are public only at 90 m, Yerevan, Baku and
Tbilisi among them. Where the 30 m tile does not exist the 90 m one of the same
square (Copernicus GLO-90, 1,200 samples a side) is asked for, and only a
square with neither is open sea (`ElevationTiles`, issue #1820). If the 90 m
server cannot be reached, only a map with one of the 25 squares fails; any other
square without a 30 m tile is taken for the sea, and asked for again next time. The two sizes
measure the same slope differently by some metres, so a 90 m tile is bent to
its finer neighbour over its last four samples and the seam is no step
(`ElevationSeams`). The map's attribution then says that part of its heights are
90 m apart. Every imported map records the Copernicus attribution its licence
requires in `map.json`.

```
Unity.exe -batchmode -quit -projectPath . -executeMethod OpenSquare.Editor.MapImport.ImportBatch ^
  -osimport-dem D:/dem/copernicus -osimport-out D:/maps/lisbon ^
  -osimport-name Lisbon -osimport-centre 38.72,-9.14 -osimport-size 40000,30000
OpenSquare.exe -osmap D:/maps/lisbon
```

Lisbon, 40 by 30 km from two GLO-30 tiles (N38 W010 and N38 W009), imports in
about 25 seconds and takes 19 MB. There is also an editor menu, OpenSquare >
Maps > Import Elevation Data.

### In one step

`RealMapBuilder` makes a map of any place from a centre and a size alone: it
works out which GLO-30 tiles and which OSM water the rectangle needs,
downloads whatever is not cached yet (under the game's data folder,
`Cache/`), and imports. Squares with no tile at 30 or 90 m (open sea) are
skipped; what does not exist is remembered for 30 days, each size on its own; only S3's own answer (its `NoSuchKey` or
`AccessDenied` XML) counts, so a proxy's 403 or 404 fails the build rather
than marking land as sea. Downloads use the system's curl, which ships with Windows 10 and
later, macOS and Linux, because overpass-api.de now accepts only TLS 1.3 and
Unity's own TLS stack stops at 1.2; HttpClient is the fallback (both work
off the main thread; the builder is made on the main thread, which loads
the shipped tide table, issue #529). Cancel stops a download at once
(issue #526). Overpass mirrors are tried in turn when one is busy, and a
busy server is waited for (see "Busy servers" below).

What is cached is checked first (`DownloadChecks`, issue #527): an Overpass
answer must end in `</osm>` with no `runtime error` remark, an elevation
tile must be a TIFF, a cadastre page a GeoJSON feature collection.
Anything else is refused (and tried again on the next mirror), and such
files kept by older builds are deleted and downloaded again.

The map is written to `maps/.building/<name>` and moved into place only
when the terrain, buildings, streets and plots are all there (issue #530);
into an existing folder (a rebuild, or one holding the player's GTFS
feeds) the files are moved one by one with `map.json` last. As `map.json`
means "built" to the menu and `-osrealmap`, a failed or cancelled build
never leaves a half map. A half map made before this fix still opens as it
is: delete its folder to build it again.

```
Unity.exe -batchmode -quit -projectPath . -executeMethod OpenSquare.Editor.MapImport.ImportBatch ^
  -osimport-out D:/maps/lisbon -osimport-name Lisbon -osimport-centre 38.72,-9.14 -osimport-size 40000,30000
OpenSquare.exe -osrealmap 38.72,-9.14,40000,30000,Lisbon
```

`-osrealmaplayers` picks the layers `-osrealmap` downloads and imports
(#1098): `water`, `landuse`, `boundary`, `buildings`, `streets` (with the
railways), `plots`, `geology` and `seafloor` (the real sea floor, #1266),
comma-separated, or `all` or `none`.
Without it every layer comes. The heights always come. A stress test of the
road network needs only water and streets:

```
OpenSquare.exe -osrealmap "38.72,-9.14,78000,78000,Lisboa 78 km" -osrealmaplayers water,streets
```

An unknown layer name stops the player with exit code 2. The layers apply
only when the map is built: a folder already built opens as it is, with a
warning in the log. Delete the folder to build it again.

Land use is downloaded and seeded the same way (`-osimport-landuse` when
importing from local files); the same file gives the geology hints
(wetlands, dunes, quarries, see [GEOLOGY.md](GEOLOGY.md)), painted over a
geological survey's map downloaded into `Cache/geology/` (EGDI 1:1 million
for Europe, LNEG 1:500 000 for Portugal; `includeGeology: false` skips it). Lisbon builds this way in about three minutes on
the first run; its land use alone is a 73 MB download, so very large maps
will need the land-use query split into pieces. The answer is cached as
`Cache/osm/landuse3_*.osm`; since #1628 it has the beaches, sand and dunes
mapped as multipolygon relations too (small: 1.2 MB over 45 by 50 km of
Dubai, 32 kB round the Dune of Pilat), and since #1652 bare rock and scree
(50 by 50 km of the Bernese Alps: 148 relations with 62,000 points, 7 % more
than the 878,000 points of the land use and natural areas already asked for, about 3 MB).
A `landuse_*.osm` or `landuse2_*.osm` from before is not
read again and can be deleted, so the first import of its place afterwards
downloads the land use anew, and with `-osoffline` needs `-osextract`. In game, the new-game
screen's "A real place" tab does the same: point at a place, draw the
rectangle, choose the grid spacing.

### Offline, a fixed extract and road classes

Three more developer switches make a test of the road network repeatable
(#1239), with no request to any server:

- `-osoffline` refuses every download: Overpass, Geofabrik's list of regions
  and files, elevation, geology, plots, and the map picker's tiles and
  place search. Each refusal is one log line naming what was wanted
  (`-osoffline: not downloading <address>`). The import goes on with what is
  in the cache: a street square that is missing is skipped, and a missing
  elevation tile or water layer stops the build with that line. A list of
  regions or an extract already in `Cache/osm-extracts` is used whatever its
  age, and the cuts kept there are never deleted for age.
- `-osextract file.osm.pbf` answers every query from that file, with no
  list of regions and no age check, so two runs a month apart read the same
  data. Its cuts are kept in `Cache/osm-extracts/cuts/`.
- `-osrealmaphighways motorway,trunk` keeps only those `highway` classes and
  their `_link` ways. The street query asks for nothing else, and squares
  cached with every class are filtered again when they are read. A square
  asked for this way is cached under a name of its own, so it never replaces
  a whole one. Railways (with tram ways, switches and stations) are left out
  unless the list names `rail`, as in `motorway,trunk,rail`.

```
OpenSquare.exe -osrealmap "38.72,-9.14,4000,4000,Test" -osrealmaplayers water,streets ^
  -osoffline -osextract D:/osm/portugal.osm.pbf -osrealmaphighways motorway,trunk
```

### Map services

A map of a real place, and the place picker before it, ask public services
for data, only when the player asks for a real place (issue #1010). Every
request carries one User-Agent, `OpenSquare/<build version> (+https://source.tiagoagueda.com/tiagoagueda/opensquare)`
(`BuildInfo.UserAgent`), so an operator sees which build asks and where the
project is; it never names a person.

| Service | Used for | Usage policy | Setting in `settings.json` |
| --- | --- | --- | --- |
| OpenStreetMap tiles, `tile.openstreetmap.org` | the place picker's map; tiles cached for 7 days, attribution shown | [Tile usage policy](https://operations.osmfoundation.org/policies/tiles/) | `TileServer` |
| Nominatim, `nominatim.openstreetmap.org` | place search; Enter or the button only, one search a second, answers cached for the session and on disk for 3 days (`Cache/place-search/`) | [Nominatim usage policy](https://operations.osmfoundation.org/policies/nominatim/) | `SearchServer` |
| Copernicus GLO-30 on AWS, `copernicus-dem-30m.s3.amazonaws.com` | elevation tiles; cached, open sea remembered for 30 days | [Copernicus DEM licence](https://spacedata.copernicus.eu/collections/copernicus-digital-elevation-model) | `ElevationServer` (with `{0}` for the tile) |
| Copernicus GLO-90 on AWS, `copernicus-dem-90m.s3.amazonaws.com` | elevation of the 25 squares with no public 30 m tile, and whether any other square without one is the sea (issue #1820); cached the same way | the same licence | none |
| NOAA NCEI DEM global mosaic, `gis.ngdc.noaa.gov` | sea-floor depths everywhere: ETOPO 2022, NOAA's coastal models where finer; one GeoTIFF of the map's box, cached ("The sea floor" below) | public domain; NOAA asks for credit | `SeaFloorServer` (with `{west}`, `{south}`, `{east}`, `{north}`, optionally `{width}`, `{height}`) |
| EMODnet Bathymetry WCS, `ows.emodnet-bathymetry.eu` | finer sea-floor depths over European seas, only where it covers the map; cached | [CC BY 4.0](https://emodnet.ec.europa.eu/en/bathymetry) | `EuropeanSeaFloorServer` (the same placeholders) |
| Geofabrik, `download.geofabrik.de` | water, land use, boundaries, buildings, streets, rails, transit and plots from OpenStreetMap: one extract per region, downloaded once and cut on this computer ("OpenStreetMap from Geofabrik" below) | [Geofabrik downloads](https://download.geofabrik.de/) (data: ODbL) | `ExtractIndex` |
| Overpass: `overpass-api.de`, `overpass.kumi.systems`, `overpass.private.coffee` | off by default (issue #1099); with `OverpassForRealMaps` on, the same data by query: status read before a batch, one query at a time per server, 1 to 4 random seconds between requests, busy answers waited for ("Busy servers" below), every answer cached | [Overpass commons](https://dev.overpass-api.de/overpass-doc/en/preface/commons.html) | `OverpassServers` (a list), `OverpassForRealMaps` |
| Geological surveys (EGDI, LNEG) and cadastres (IGN, DGT) | geology and plots where they exist ([GEOLOGY.md](GEOLOGY.md), "Plots" below); cached | each source's terms | none yet |

The player can change the tile, search, elevation and Overpass addresses
on the Settings page (General, "Map data servers"); `ExtractIndex`,
`OverpassForRealMaps` and the two sea-floor servers only in `settings.json`
for now. A setting that is not
a web address, or an elevation address without `{0}`, goes back to the
default (`MapServices.Clean…`), so a typing mistake cannot stop map building.
If an operator asks the project to stop, players can point the game
elsewhere at once, and the next release changes the default.

### OpenStreetMap from Geofabrik

The public Overpass servers banned the project's own computer after weeks
of building Lisbon (issue #1099), and players building big maps would meet
the same. So a real map no longer asks Overpass anything. Its OpenStreetMap
data comes from [Geofabrik](https://download.geofabrik.de/)'s extracts
(`GeofabrikSource`):

- **The region.** Geofabrik's list of regions (`index-v1.json`, kept for 30
  days in `Cache/osm-extracts/`) gives each region's outline. For a grid of
  points over the map, the smallest region holding each is chosen, so a map
  in Lisbon takes Portugal's file, and a map across a border takes one file
  from each side, never a whole continent's.
- **The download.** Each region's `.osm.pbf` is downloaded once into
  `Cache/osm-extracts/` and used again for 30 days. The building screen
  shows its progress. An interrupted download carries on where it stopped
  next time, unless Geofabrik's file has changed meanwhile, and the finished
  file is checked against Geofabrik's MD5. Files over 8 GB are refused.
- **The cut.** The game reads the file itself (`OsmPbfReader`: zlib blocks,
  dense nodes, ways, relations; no extra package) and keeps what lies
  within 0.1° of the map: the nodes there, the ways through them (whole),
  the relations using those (rivers and municipalities whole, every stop of
  a route), and the countries, for the boundaries' country code. On a
  430 MB Portugal file a 4 km Lisbon map's cut first took 2.5 minutes on a
  busy machine, then a few seconds for every query.
- **A quick cut** (#1099 follow-up). Geofabrik's files are sorted (nodes,
  then ways, then relations), so the cut goes in passes, each reading only
  its part of the file: the nodes in the box; the ways using them; the
  relations; the member ways the relations need whole; and last only the
  blocks holding the nodes outside the box those ways use. The blocks are
  unpacked and decoded on several threads (all the computer's but one, at
  most eight), and still handed on in the file's order, so the cut is the
  same on any computer. A node, way or relation that is not wanted costs no
  text at all. Tags no part of the game reads are left out of the cut
  (`OsmExtract.Unused`: notes, fix-me's, sources other than
  `source:maxspeed`, check dates, and names in other languages such as
  `name:en`), and the text kept is shared. The same 4 km Lisbon map now
  takes 5 seconds (2.3 million nodes, 393 000 ways and 8 800 relations
  kept; about 210 MB held, 350 MB at the peak) on the same busy machine.
  The memory held grows with the box: a 78 km map holds several times more.
- **The cut is kept.** Each place's cut is kept in
  `Cache/osm-extracts/cuts/` (one file per place, deflated), so building
  the same place again reads the cut instead of the region's file. It is
  cut again when the region's file was downloaded again, when the cut is
  damaged (it ends in an MD5), or when the game keeps a cut in another way
  (`OsmExtract.StoreVersion`). Cuts not used for 30 days are deleted. The
  4 km Lisbon cut takes 21 MB on disk and 1.4 seconds to read back.
- **The same answers.** Each query the game used to send to Overpass is
  answered from the cut, as an Overpass server would (`OsmExtractQuery`),
  into the same files in `Cache/osm/`, so the rest of the import is
  unchanged and squares already downloaded from Overpass are still used.
- **When it fails.** If the list or the file cannot be downloaded, the
  build stops: "Could not download this place's OpenStreetMap data (…).
  Check the internet connection and try again: what was downloaded is
  kept." An older file in the cache serves when a newer one cannot be
  had. A damaged file is deleted and downloaded again next time.

Tests write small `.pbf` files themselves (`OsmPbfFixture`) and run against a
scripted web and a small HTTP server on the test machine: nothing is ever
downloaded.

**Overpass** stays behind a setting (`OverpassForRealMaps` in
`settings.json`, off), for a self-hosted Overpass later (#1158). When it is
on and a server bans the computer, the ban comes back as HTTP 200 with the
reason in the body. The game takes that as a refusal, not as an empty
square: that server is not asked again, nothing is cached, and the build
stops with the server's own words ("OpenStreetMap servers refuse downloads
from this computer: Your queries are permanently banned …").

### The project's own Overpass server (issue #1158)

Small maps can come from an Overpass server the project runs itself, so a
player gets a quick, current area without a regional extract and without
using the public servers' share. It is off until the player's
`settings.json` names one:

| Setting | Meaning | Default |
| --- | --- | --- |
| `OwnOverpassServer` | the server's interpreter address, such as `https://maps.example.org/api/interpreter` | empty: no server address is built into the game |
| `OwnOverpassMaxKm2` | the largest map, in square kilometres, asked of it (1 to 2500) | 100 |

- **Chosen by size** (`MapSourceChoice`). A map no bigger than the limit
  uses the own server; a bigger one uses Geofabrik's extracts as before. With
  no server set, every map uses the extracts.
- **Busy means the extract.** The own server is read through the same polite
  client as any Overpass server ("Busy servers" below). When it is busy
  (HTTP 429 or 504 for longer than the game waits), refuses or cannot be
  reached, the rest of that map's data comes from the extract
  (`FallbackOsmSource`), and the status line says so. A query the server
  answered but could not run goes to the extract alone. The next map tries
  the server again. A cancelled build stops, it does not fall back.
- **Never a public server.** An address on a public Overpass host
  (`overpass-api.de`, `kumi.systems`, `private.coffee` and the like) is
  dropped when the settings are read, so this setting cannot bring back what
  issue #1099 stopped. `OverpassForRealMaps` is the older, separate switch.
- **Terms.** The data is OpenStreetMap's, under the ODbL: the attribution
  "© OpenStreetMap contributors" is shown for it as for the extracts, and the
  server's operator sets its own limits (a rate limit for each client, TLS,
  and the game's `User-Agent` required, which every request carries). The
  game sends the same queries to it as it once sent to the public servers.
- **Setting it up** (the host, its disk and the edge's rules) is the
  maintainer's work, not the game's: see issue #1158, steps 1 and 2.

Tests (`MapSourceChoiceTests`) use scripted fakes: nothing is sent to any
server.

### Busy servers

The public Overpass servers share their time out: overpass-api.de gives
each address a few slots, weighed by the time and memory each query asks
for. A new map sends many queries, so the game notices when it is being
limited and backs off (issue #1082, `OverpassClient`):

- **Status first.** Before a server's first query of a map, the game reads
  its `/api/status` (the address beside `/api/interpreter`). "2 slots
  available now." means go; "Slot available after: …, in 41 seconds." means
  wait 42 s first.
- **Busy is not a failure.** HTTP 429 (too many requests) and 504 (server too
  busy) mean "ask later". That server is not asked again before its
  `Retry-After`, or else the wait its status page gives, or else 15 s,
  doubling with each busy answer; another server is asked meanwhile. A
  server that asks for more than 10 minutes, or is busy four times for one
  query, refuses for now. Other errors (no answer, another HTTP error, a
  broken answer) count as failed attempts, two per server, as before.
- **The wait is shown.** The building screen's status line counts down
  ("OpenStreetMap is busy, trying again in 40 seconds"); Cancel stops the
  wait at once.
- **One at a time.** At most one query runs on a server at once, whichever
  build asks, with 1 to 4 random seconds between requests.
- **Right-sized queries.** Each query asks for the time and memory it needs
  (`OverpassBudget`), not 300 s and 1 GiB: 180 s and 512 MiB for a whole
  map's water or land use, 120 s and 256 MiB for its boundaries and transit
  routes, 90 s and 256 MiB for a square of streets and railways or of
  buildings, 60 s and 128 MiB for a square of plots. A query that runs out of
  time or memory is asked once more with double, up to 600 s and 1 GiB.
- **Fewer queries.** A square's streets and railways come in one query.
- **Stop and resume.** When every server refuses or cannot be reached, the
  build stops: "OpenStreetMap is too busy just now. What was downloaded is
  kept: try again in a few minutes to carry on." Every square already
  downloaded stays in `Cache/osm/`, so the next try asks only for the rest.
  A square that the servers answer but cannot run (a runtime error on every
  server) is still skipped, as before, and the map is built without it.

Tests run the rules against scripted servers and a small HTTP server on the
test machine (`OverpassClientTests`), never against the real ones.

**Hostile answers** (issue #1073). A map server's answer is not trusted:

- A redirect is followed only to an https address and at most three times
  (`curl --proto-redir =https --max-redirs 3`; the HttpClient fallback follows
  them by hand under the same rule), so a server cannot send the game to a
  cleartext, loopback or LAN address.
- Every download has a size limit and is stopped, leaving no file, when it
  passes it: an Overpass answer may be as large as its query's `[maxsize:]`
  (at least 16 MiB, at most 1 GiB), a GeoTIFF tile 256 MiB, a page of
  geology or cadastral GeoJSON 64 MiB (a larger one already in the cache is
  deleted, not read). curl's `--max-filesize` covers an answer that states its
  length; the game also watches the file grow for one that does not.
- A longitude outside -180..180, a latitude outside -90..90 or a number that
  is not finite drops that node from the water file. Water areas that do not
  overlap the map are left out. The water level of an area is sampled by
  counting steps (at most 1000 each way), and a river is given a point every
  12 m only where it runs within 200 m of the map (and at most 2048 pieces
  per segment, 100 000 points per line), so a few bytes of answer cannot ask
  for gigabytes or a loop that never ends.

### Grid spacing

The distance between height samples (`MapDefinition.CellSize`) is chosen
per map. For a real place the choices are 4, 8 (the default) and 16 m
(`GridSpacing`): GLO-30 has a sample about every 30 m, so 16 m still keeps
all of it and 32 m (offered for generated maps) would throw some away, while
4 m adds smoothness rather than real detail. A finer grid gives finer
terraforming, road grading, zoning and shores; each halving means four times
the samples, so four times the disk space (about 1 MB per million samples)
and build time. Runtime memory does not grow with it, as the tile cache has
a fixed size. A map may have at most 640 million samples (a 200 km square
at 8 m), so 4 m is limited to about 100 km a side; when the area is too
large for the chosen spacing the screen says so and builds at the next
coarser one. The screen shows the sample count and size before building.

The spacing is recorded in `map.json` with the rest of the definition, so
saves find their map by its fingerprint as before. Category layers are
multiples of the terrain grid, so they follow it: zoning is one cell, the
land-use plan two, geology eight (4, 8 and 32 m on a 4 m grid). A map built
at another spacing goes to its own folder (`Lisboa 4 m`), so it neither
reuses nor replaces the 8 m map of the same place. From the command line,
`-osimport-cell` sets it for the importer and a sixth field for
`-osrealmap`: `-osrealmap 38.72,-9.14,20000,20000,Lisbon,4`.

A map folder is named after the map, so the name decides which folder a
real place is built in or opened from (#1222). A finished map opens again
only for the same place: the same centre (within one grid cell), width,
length, grid spacing and layers (water, land use and the rest, recorded as
`Layers` in `map.json`; a map built before that is compared on the rest).
A map of another place under the name is neither opened nor replaced. On
the "A real place" tab the name follows the place: the name from the search,
with a number when a map of another place has it ("Lisboa 2"), or the
numbered name whose map is this very place. A name the player types is
kept; when it holds a map of another place, Start is greyed with the reason
beside it and on mouse-over, and a button offers the numbered name.
`MapReuse` (Unity-free, `MapReuseTests`) decides; `MapCreation.CheckRealPlace`
reads the folders.

### Real landmarks

Assets with a real-world `[location]` (the base game's Monsanto and Monte da
Virgem towers, community landmarks) are placed by themselves when a new
game starts on a map made from a real place that holds them, with the same
projection as water and land use. See [ASSETS.md](ASSETS.md), "Landmarks,
real-world location and broadcasting".

### Buildings

A real place comes with its buildings (issue #150). `RealMapBuilder` asks
Overpass for every `building=*` way and multipolygon relation, in squares
of 0.05 degrees (about 5 km) on a fixed grid, each cached on its own
(`Cache/osm/buildings1_*.osm`), so a city is many small queries rather than
one too big for the server, and overlapping maps share them; a square that
cannot be downloaded is skipped (unless every server refuses: then the
build stops, see "Busy servers"). `OsmBuildings` reads them with the same
projection as water and land use and writes those whose middle is on the
map to `buildings.bin` in the map's folder (deflated; the outline, holes
included, is kept for each, and from version 2 whether it is listed
heritage, `heritage=*` or `listed_status=*`, issue #277; version 1 files
read as none listed). From local files:
`-osimport-buildings a.osm,b.osm`; `-osrealmap` and the new-game screen
download them. Polygons under 10 m² are left out, as are roofs, carports,
ruins and buildings under construction.

When a new game on the map imports the existing city (see Importing the
existing city), each one becomes a finished building
(`ImportOsmBuildingsCommand`, after the real landmarks; one standing where a
landmark was placed is left out):

| OSM | Becomes |
| --- | --- |
| Footprint | The polygon itself, courtyards and all (`FootprintOutline`, #263: cleaned, at most 64 points a ring, saved with the building); the building's footprint rectangle is its smallest bounding rectangle. A plain rectangle keeps no outline; an outline that cannot be used (a ring crossing itself) falls back to a rectangle of the polygon's area |
| `building=house/detached/terrace/...`, `apartments`, `residential` | Homes |
| `building=retail/supermarket`, `shop=*`, `amenity=restaurant/cafe/bank/...` | Shops; homes over a shop when the building is also residential |
| `building=commercial/office`, `office=*` | Offices |
| `building=industrial/warehouse/...`, `craft=*` | Industry |
| `building=barn/cowshed/greenhouse/...` | Farming |
| `building=school/church/hospital/...`, civic `amenity=*` | Drawn and kept, no homes, jobs or firm premises yet (services do not come from OSM yet) |
| `building=garage/shed/hut/...` | Drawn and kept, nothing in them |
| `building=yes` with nothing else | From the land-use plan where it stands: residential homes, commercial offices, industry, farmhouses; a house where the plan says nothing |
| `building:use` | Overrides the `building` value |
| `building:levels` | Storeys above ground; else `height` divided into storeys; else typical for the kind (a house 2, apartments 5, a shop 1) |
| `height`, `roof:height` | With levels, the storeys stretch to the height |
| `building:levels:underground` | Basement levels (else one; none for outbuildings) |
| `roof:shape`, `roof:levels` | Flat or pitched roof and its height; untagged, low houses and farm buildings get a pitched roof |
| `start_date` | The year it was built, for its style's era |

Homes and jobs come from the floor area like a generated building's. Each
takes the zone closest to its use and height (the lowest zone of its main
use that allows its height), so firms rent its premises and services treat
it like a zoned building; the zoning layer itself is not painted. Plots are
its footprint (the outline's bounding rectangle), so zoned plots keep off
it; where such plots overlap, demolishing picks the building whose outline
is under the cursor, and so does clicking to inspect; parking is what it is (none
required). Its plot key names the OSM element (`OsmBuildings.TryIdOf`). The
buildings are part of the game from then on and saved with the rest
(`zoning.buildings`); demolishing one frees its land.

Not yet: sites graded to the slope (they sit on the
highest corner like any building, the plinth takes the rest), services
(schools, hospitals) from civic buildings, `building:part` and
`min_level` (overhangs, towers on podiums), and splitting the land-use plan
by each building. A big city has hundreds of thousands of buildings: every
one is an entity, and the first build of the views takes a while.

### Census (starting population)

A real place whose existing city is imported starts with the people living
in its buildings (issue #265): after the buildings, `SettleCensusCommand` settles households drawn from the
place's census in their homes. See [PEOPLE.md](PEOPLE.md#starting-population)
for how. The figures come from, in order:

1. `census.csv` in the map's folder, if there is one: a small table for the
   place, written by hand or fetched once from a statistics office (for
   example Portugal's INE, Censos 2021, or France's INSEE, recensement de la
   population, Licence Ouverte 2.0). Lines are `key,value`, `#` starts a
   comment, numbers use a dot:

   ```
   area, Somewhere
   country, FR
   source, INSEE, recensement 2021
   licence, Licence Ouverte 2.0
   year, 2021
   population, 12000
   households, 5500            # or average_household_size, 2.2
   household_size, 1, 38       # shares of households of 1, 2, 3, 4 and 5+ people
   household_size, 2, 32
   household_size, 3, 14
   household_size, 4, 11
   household_size, 5, 5
   age, 0, 14, 16              # from, to (empty: and over), share of residents
   age, 15, 29, 17
   age, 30, 59, 38
   age, 60, , 29
   occupied_share, 0.82        # dwellings that are someone's usual residence
   ```

   What the table leaves out (sizes, ages, occupancy) comes from the shipped
   country figures when there are some; a table that is still incomplete is
   not used.
2. The shipped figures (`CensusCatalog`): Portugal as a whole and 21 of its
   larger municipalities, matched by the governed municipality's name in
   `territory.json` (accents and case ignored), from INE, Censos 2021,
   rounded (INE's terms allow reuse with attribution). A municipality has its
   own population (and, for Lisboa and Porto, its smaller households); its
   household sizes, ages and occupancy are the country's. Other Portuguese
   places get the country's figures; a map whose territory has no country
   code counts as Portugal when its centre is there. The figures are the
   definitive results, checked against INE's indicators on 28 November 2026
   (issue #588): 0011609 (residents by age, per municipality), 0011529
   (private households by size; Lisboa 2.25 and Porto 2.27 people each),
   0011509 and 0011510 (seasonal and vacant dwellings, so 69.4 % occupied).
   `CensusTests.TheShippedFiguresAreInes` holds them.

Invented maps, and real places outside Portugal without a `census.csv`,
start empty as before.

### Streets

A real place comes with its streets too (issue #149), at lane level:
`RealMapBuilder` asks Overpass for every `highway=*` way a street can be
(paths and cycleways included), in the same 0.05-degree squares, and
merges them, each way once, into `streets.osm` in the map's folder, with
the railways of the same squares (`railway=rail|narrow_gauge|light_rail|subway`;
issue #206). Streets and railways of a square come in one query, cached as
`Cache/osm/streetsrail1_*.osm` (issue #1082); a square cached by an older
build as `streets_*.osm` and `railways_*.osm` is used as it is. A map imported before then has
no railways until it is imported again. When a new game imports the existing
city (below), `CityImport` reads it (`OsmStreetNetwork`,
same projection as water and land use) and builds the streets through the
road editor, as if drawn by hand. How tags become lanes and how bridges,
tunnels and junctions are made is in [ROADS.md](ROADS.md#streets-from-openstreetmap).

### Importing the existing city

The new-game screen's real-place tab has **Import the existing city:
streets, buildings and people** (issue #151; `GameSetup.ImportExistingCity`).
It is **off by default**: a real place brings land and water only (a
roadmap decision; the import is mainly for scenarios and for playing a city
as it stands). The screen remembers the last choice; the other tabs never
import. Developer switch: `-osimportcity` turns it on for any new game on a
real place, from the new-game screen or straight from the command line with
`-osmap` or `-osrealmap` (#1098). A map with no buildings (built with
`-osrealmaplayers water,streets`) imports its streets and railways and says
it has no buildings.

When the game starts, the real landmarks are queued first, then
`UI/CityImport.cs` reads `streets.osm` and `buildings.bin` off the main
thread and feeds the simulation, in order: the streets
(`ImportStreetsCommand`), the buildings (`ImportOsmBuildingsCommand`; one
standing on a landmark is left out), then the census population
(`SettleCensusCommand`, see [PEOPLE.md](PEOPLE.md#starting-population)),
which needs the buildings' homes, and last the real public transport lines
(`ImportTransitLinesCommand`, ten a batch, once the traffic follows the
imported streets, #1272: the GTFS feeds in the map's
`gtfs` folder and the OpenStreetMap routes in `transit.osm`, see
[TRANSIT.md](TRANSIT.md#real-lines-from-gtfs-and-openstreetmap)). Without
the option, none of them runs. A big city is tens of thousands of street pieces and hundreds of
thousands of buildings, so the work goes in batches, one command whenever
the command queue is empty (so at most one per tick): a street batch never
splits a street between two junctions (`OsmStreetNetwork.NextBatch`), a
street batch is sized to take about 80 ms to apply (`ImportBatches`, issue
#1100), and building batches grow by half while frames stay under 40 ms and
halve when one takes over 100 ms. Every street batch but the last says more
follow (`ImportStreetsCommand.MoreToCome`): until the last one, the lane
network, the map's layers (fire risk, heat island, land value, noise,
landslides), the utility solve's road part, the road upkeep and the
presenters that redraw every road wait (`RoadImport.Holding`, a hold in the
world that lapses 900 ticks after the last batch that set it), and the road
editor's spatial index is kept from one batch to the next; all of it is
worked out once at the end. The streets built are the same as one at a time
([PERFORMANCE.md](PERFORMANCE.md#the-city-imports-streets-issue-1100)). A
piece the road editor refuses as a curve is tried again straight along its
OSM line, also when that line is a single segment, whose curve bends to its
neighbours' directions. A panel at the top shows the stage, counts and a weighted
progress bar (`CityImportProgress`: a street piece weighs as 20 buildings);
while the game is paused it waits and says so. At the end a notification
gives what was built and anything missing (a map made before streets or
buildings were downloaded has neither: build the place again).

The landmarks stand before the streets come, so a mapped way a landmark's
deck carries is left out, one running onto a deck is cut where the deck
takes over, and one ending near a deck's end is joined to it (issue #925;
[ROADS.md](ROADS.md#building-on-from-a-decks-end)). While the streets are
built, the bar's tooltip counts those ways, and the closing notification
gives the totals: each way counted once, as the most done to it (left out,
then cut, then joined).

A mapped tunnel is dug where it is mapped, under a landmark or not, so a
landmark in its way is left out (`LeaveOutClashingLandmarksCommand`, issue
#1688), and a message says which and why:

- **Before the first street**, the mapped tunnels that come near a landmark
  that carries a road or a railway are planned by the road editor without being
  built (`ImportStreetsCommand.PlanTunnels`). A landmark with a foundation in
  one goes then, and the streets it carried come in as the map's own bridges.
  A tunnel's mouth at a bridge's foundation passes, as anywhere (#1686).
- **Once the streets are in**, before the buildings, and again after the public
  transport lines, what was really dug is looked at. A landmark without decks
  in its way is taken away. One with decks that only shows up now stays, since
  the imported streets run over it: a message names it, says what is in the
  way and goes to the place.

Each batch is an ordinary command in the command log, so replays apply the
same ones. The autosave waits until the import ends, and a manual save during
it says what is missing; a save made then tells so when it is opened, and
offers to finish the import (below). The lane network
of a whole region, built once at the end, is still one long frame
([PERFORMANCE.md](PERFORMANCE.md#the-city-imports-streets-issue-1100)).

#### Finishing an interrupted import (issue #1089)

Opening a save made during the import, in a real place's city, shows two
pictures at the top of the city beside the warning of what is missing: a play
button, "Finish importing the existing city from where it stopped", and a ban
sign, "Leave the city as it is" (`CityImportOffer`). Finishing runs the
rest as a new game's import does, from the stage the save recorded, and sends
only what the city does not hold (`ImportResume`, tested in .NET):

- **Streets** (saved at stage 1) are all sent again. A street already built
  is refused as "a road already there", and the others are built.
- **Buildings** (stages 1 and 2) are sent again except those whose
  OpenStreetMap element already stands (the plot key names it), so none is
  stood twice.
- **People** (stages 1 to 3) move in only if no household lives in the city:
  settling twice would double the population.
- **Public transport lines** (stages 1 to 4) are opened only if the city has
  none: a real line has no identity of its own in the game to tell it from the
  player's, so a city with some lines open is left as it is, and a stage 4 save
  keeps saying some are missing.

The panel is the same bar as a new game's, and a save made while it runs
records the stage it has reached. The header also keeps which landmarks the
new game had placed (`SaveHeader.ImportLandmarks`, issue #1688; also when the
map's files were still being read) and which looks over them the simulation had
applied (`SaveHeader.ImportLooks`), so finishing does the others, as above: the
one before the first street when it was not (a game saved while paused may have
had it waiting still), and the one after the streets when it was not or more
streets are built. Once the import has looked after its streets, a landmark that
clashes when it is finished stands over something the player dug since: it is
not looked at again, and stays. The exception is a save made with some of the
transit lines open and what they dug not yet looked at: the header says so
(`LandmarkLooks.LinesOpened`) and keeps only the landmarks that clash as the
game is saved, and finishing looks at those. Of an import stopped among its
streets what the player dug cannot be told. A save from before does not know the landmarks, and they are
left alone.

### Plots

A real place comes with its land parcels where they can be had (issue
#261), so zoned buildings grow on real plots. `RealMapBuilder` asks
Overpass for OpenStreetMap's parcels (`place=plot`, `boundary=lot`,
`boundary=cadastral`; sparse in most places) in the 0.05-degree squares
(`Cache/osm/plots1_*.osm`), and where a known cadastre covers the place's
centre (`RealPlots.Cadastres`) its parcels too, as GeoJSON, page by page in
0.01-degree squares, each page cached on its own (`Cache/cadastre/`), so a
second map of the area needs no network:

| Cadastre | Service | Licence (recorded in the map) |
| --- | --- | --- |
| France: plan cadastral informatisé (DGFiP) | IGN API Carto, `apicarto.ign.fr/api/cadastre/parcelle` (`_start`/`_limit` pages of 1000) | Licence Ouverte / Etalab 2.0 |
| Portugal: Carta Cadastral Digital (DGT, SNIC) | DGT's INSPIRE cadastral parcels WFS, `snicws.dgterritorio.gov.pt/geoserver/inspire/ows` (`inspire:cadastralparcel`, GeoJSON in CRS:84, `startIndex`/`count` pages of 1000) | CC BY 4.0, credited as "Carta Cadastral Digital – Sistema Nacional de Informação Cadastral – Direção-Geral do Território" |

The Portuguese endpoint and the attribution were checked against the live
service on 28 November 2026 (issue #588): the licence and the wording above
are those of the layer's own description in the WFS capabilities. It covers
mainland Portugal only (-9.67 to -6.04 E, 36.93 to 42.18 N); a parcel's
reference is its `nationalcadastralreference`. If the service moves or
refuses, the square is skipped with a message and OSM and generated plots
cover the land. Much of urban Portugal is not in the geometric cadastre at all. A
cadastre can also be given as local files, for offline use or one not in the
table (France's Etalab files, `cadastre-<commune>-parcelles.json`, from
cadastre.data.gouv.fr, work as they are):
`-osimport-plots a.osm,b.json -osimport-plots-licence "Plots: ..."`.

`RealPlots` reads both (GeoJSON Polygon and MultiPolygon features, the
largest part of a multipolygon; coordinates that come latitude first are
turned round), with the same projection as buildings, keeps parcels of 20 m²
to 2 ha whose middle is on the map, drops an OSM parcel whose middle lies in a
cadastral one, and writes them to `plots.bin` in the map's folder (deflated:
each parcel's outline and an oriented rectangle of its area, lined up with
its smallest bounding rectangle; the attributions of the sources used).

In game, `PlotService` hands them to `PlotLayout` before it lays generated
plots, in key order (see [design/LAND.md](design/LAND.md), "How it works
now"): a parcel becomes a plot where its middle is zoned for buildings, it
lies in that one zone, a road runs within 12 m of one of its sides (it faces
the nearest), and it overlaps no road or other plot, so a parcel holding an
imported building stays that building's. A parcel narrower than half the
zone's narrowest frontage, wider than three times its widest, or shallower
than half its shallowest is left out; a deeper one keeps its front, the
zone's deepest plot; one reaching over the road gives up to 6 m of its front.
Generated plots fill the rest of the frontage. The plot key names the parcel
(`RealPlots.TryParseKey`). Plots stay derived data (nothing new in saves):
the parcels are part of the map, the same on every machine.

Not yet: plots in their real outline rather than a rectangle (#263),
parcels that touch no street (inner courtyards, rear lots), more cadastres
(Spain's Catastro and the Netherlands' BRK have INSPIRE services like
Portugal's), and a choice on the new-game screen to leave them out.

## Water

Water is part of the original map, beside layer 0: a water surface height for
every sample (NaN where dry), in the same tile pyramid. Water is not tied to
sea level: rivers fall as they flow and reservoirs sit above the valley.
Invented maps get only the sea, wherever layer 0 is below sea level
(`SeaWaterSource`). Imported maps take water from OpenStreetMap
(`WaterFeatures`, read from an Overpass XML file):

| OSM | Becomes |
| --- | --- |
| `waterway=river/canal/stream/ditch/drain` | A line at its real width (`width` tag, else 25 / 8 / 3 / 1.5 / 1.5 m) |
| `natural=water`, `waterway=riverbank`, `landuse=reservoir/basin` (ways and multipolygons) | An area, holes for islands |
| `tunnel=*`, `covered=yes`, fountains, reflecting pools | Ignored |
| `waterway=dam` (lines and areas), `waterway=weir`, `man_made=dyke` | A working dam where it holds back a lake or reservoir (`OsmDams`, issue #400; see "Dams" below) |

Levels come from the elevation: a line's surface follows the lowest ground
near it and never rises in the direction it flows (OSM ways point
downstream); a lake sits at the 20th percentile of the ground inside it, and a pond under 120 m across sits at its lowest rim, so it never stands above the slope below it.
Only places with elevation data count, on the map or on a downloaded tile, so a
lake far larger than the map (Lake Michigan by Chicago) keeps its level; with
no ground inside, the lowest shore on the map is taken, then the lake's `ele`
tag (`StillWaterSurvey`, issue #1820).

**Water below sea level** keeps its own level where the sea does not reach it
(`WaterLevels`, issue #1820): a polder's canals and ponds, the Dead Sea. Only
the sea, land it floods at high water and the mouths of rivers that run into it
are held at sea level or above. Water stored at exactly sea level is the tidal
sea (`MapDefinition.IsTidal`), so inland water within 0.1 m of it is put 0.1 m
under it. A canal that comes from more than 2 m below the sea to ground above it
starts again from that ground: a pump or a lock lifts it there. One that runs on
into the sea does so from any depth, and a river that comes from above the sea
crosses a dip of up to 2 m at sea level.

The
ground is only ever lowered: a U-shaped bed under each line, a bank sloping
up from it, and a bed 2 m under each lake. Lines at least two cells wide are
wet samples in the water raster; narrower ones (most streams) are kept as
vector lines in `water/lines.bin` and drawn as ribbons at their true width,
with the ground dipped under them. A line is cut at the map's edge, so no ribbon runs out into the void, and a ribbon is left out where a road on the ground crosses it: the stream runs in a culvert there. Areas are filled row by row and river
segments binned per tile, so Lisbon's 3,080 lines and 3,675 areas import in
under two minutes.

Ponds (still water no wider than 120 m) keep their outline and level in
`water/ponds.bin` (`WaterPonds`, issue #1117) and are drawn to that outline by
`WaterPondRenderer`, level at the pond's own water level, not as squares of the
8 m grid. The grid still holds the pond's water for boats, building and
floods; `TerrainRenderer` only leaves those samples out of its own water mesh,
and draws them again if a flood stands over the pond. A pond under 16 m2 is
not drawn: it is less than about 4 m across, too small to see from a city
camera. An island in a pond (an inner ring of the OSM multipolygon, kept as a
ring of the pond) is cut out: it is not drawn as water and the grid leaves it
dry. A map imported before this has no `ponds.bin` and keeps
the grid's squares until it is imported again.

The outlines of wider lakes and reservoirs are kept in `water/lakes.bin`, in the
same form (issue #1814), so that sewage on a river's line stands still where the
line crosses a lake; nothing is drawn from them. Only water that OpenStreetMap
tags as a lake, reservoir, basin, pond, lagoon or oxbow counts: `natural=water`
alone is used for rivers too. A map imported before this has no `lakes.bin`, and
rivers there run through their lakes until it is imported again.

Where the grid's water meets dry ground, the dry sample beside it takes a
water level too, so the surface runs a little under the bank instead of
stopping short of it. That level never stands above the sample's own ground
(issue #1210, `WaterShoreLevels`): the sample takes the highest neighbouring
water that is at least 0.1 m under its ground, or else sits 0.1 m under its
ground. Before, it took the highest neighbouring water whatever its ground.
In a chain of ponds stepping down a valley, seen from afar (a coarse chunk's
samples are 64 m or more apart), the sample beside a lower pond took the
upper pond's level, and a flat sheet of water hid the road in the valley
(the A2 at Almada, in the 78 km Lisbon test). In the same way, the sea
beside low land the tide does not reach (behind a dyke or a ridge) is not
lifted over that land at high water.

Roads cannot be built on water until there are bridges.

```
curl --data-urlencode "data=[timeout:180];(way[natural=water](S,W,N,E);relation[natural=water](S,W,N,E);way[waterway~'^(river|riverbank|canal|stream|ditch|drain)$'](S,W,N,E);relation[waterway=riverbank](S,W,N,E);way[landuse~'^(reservoir|basin)$'](S,W,N,E);way[waterway~'^(dam|weir)$'](S,W,N,E);way[man_made=dyke](S,W,N,E););out geom;" https://overpass-api.de/api/interpreter -o water.osm
```

Then add `-osimport-osm water.osm` to the import. OSM data is (c)
OpenStreetMap contributors under ODbL; the import records the attribution.

## Coastlines and tides

OSM coastlines (`natural=coastline`, the high-water line, land on the left of
each way) sharpen the shore: within 40 m of a coastline, the sea side is kept
just under high water and the land side just above it, so the shore lies
where OSM draws it rather than on the elevation data's 30 m steps.

That holds only for the sea. OpenStreetMap draws the Caspian's shore as a
coastline too, 28 m below sea level. A piece of coastline whose sea side the sea
does not reach and lies mostly more than 2 m below it is an inland sea's
(`InlandSea`, issue #1820): it raises no bank, and the flat ground at the level
found beside it, joined to it on a 32 m grid, becomes water at that level.
Nor is a slope that passes 0 m at the map's edge the sea (`SeaRule.Flood`): what
reaches only the edge must hold level water, or the tide would fill the whole
basin from there.

The sea level is not a constant. Each map has a `Tide`: on real maps the five
main harmonic constituents (M2, S2, N2, K1, O1) of the nearest coast within
150 km, from the table shipped in `Resources/Data/tides_eot20.bytes`; on
invented maps, or when a range is given by hand (`-osimport-tide`), a simple
lunar tide with a spring-neap cycle. The tide runs on the calendar clock with
real astronomical arguments, so high water comes at the right hour on the
right date. Lisbon gets a spring range of about 2.7 m from the table.

At import, a flood fill on a 32 m grid finds the low land the sea reaches at
high water (`TidalMask`): marshes open to the sea flood, hollows behind
ridges and dykes stay dry. That land and the sea are stored at mean sea level
in the water layer and drawn at the current tide level; rivers between the sea
and high water rise with the tide near their mouths, water below the sea does not. Land the sea covers at high
water is not buildable. `-ostide 1.5` pins the drawn tide for checks.

The tide table is derived from EOT20 (Hart-Davis et al. 2021, DGFI-TUM,
doi:10.17882/79489, CC BY 4.0) by `Tools/tides/build_tide_table.py`: ocean
points next to land every 0.25 degrees, 31,777 points, 0.6 MB. See
`Assets/ThirdParty/CREDITS.md`.

## The sea floor

Copernicus covers land only: it gives the sea as 0 m, and open-ocean tiles
do not exist. Ground the importer takes for the sea (flat 0 m ground joined
to the open sea or the map's edge, not a polder or an inland hollow, issue
#528) used to be lowered to a flat 4 m deep everywhere. A real map now takes
its sea, estuaries and river mouths from open sea-floor grids (issue #1266):

| Grid | Covers | Cells | Vertical reference | Licence |
| --- | --- | --- | --- | --- |
| NOAA NCEI DEM global mosaic | the whole world: ETOPO 2022 (15 arc-seconds, about 460 m), with NOAA's coastal relief models and CUDEM where they are finer (US coasts, down to a few metres) | 15 arc-seconds and finer | about mean sea level (some coastal models use a high-water datum) | public domain |
| EMODnet Bathymetry DTM | European seas (11 to 90 degrees north, 70.5 west to 43 east) | 1/16 arc-minute, about 115 m | the lowest astronomical tide where the tide is large | CC BY 4.0 |

GEBCO, the other global grid, has no service that cuts out a small box,
which is why the global base is NOAA's. `RealMapBuilder` asks each service
covering the map for one GeoTIFF of its box (NOAA's at about 60 m a pixel,
at most 2048 along a side; EMODnet's at its own cells) and keeps it under
`Cache/seafloor/`, named by the service, the box and the address, so a
rebuild or a test run never downloads it again. A service that says it has
no data for the box (EMODnet's empty subset) is remembered for 30 days.

`SeaFloorModel` merges them (Unity-free, `SeaFloorTests`):

- Land keeps Copernicus. Only ground `IsSea` marks takes the sea floor, so
  a polder or the Dead Sea shore stays land below sea level.
- The finer grid wins where it has data, faded into the global one over its
  last three cells so its edge leaves no step.
- EMODnet's depths, below the lowest tide, are lowered by the map's tide fall
  to stand on mean sea level.
- Near the shore the depth is blended up to just under low water over about
  one cell of the grid used (60 to 400 m), so the coast gets no cliff from a
  grid too coarse to see it; and the floor is never above the low-tide line
  (0.5 m under the lowest tide).
- Big lakes stay as they are: the grids are not used for them.

When no grid can be had (offline, a service down, a file that cannot be
read) the map is still built, with the old flat floor 4 m deep; the log says
so, and so does the map's attribution in `map.json` ("Sea floor: flat, 4 m
deep (no sea-floor data: ...)"). Each grid used is credited in the map's
attribution and in `Assets/ThirdParty/CREDITS.md`. `-osrealmaplayers`
without `seafloor` builds the flat floor and asks no sea-floor service. A
map built before (its recorded layers lack `seafloor`) is not taken for the
same place by a new game from the menu (#1222): the place is built again,
with its sea floor, under a free name.

## Water that changes in play

The water above is the map's own and never changes. Reservoirs, dug basins
and canals, and standing flood water live in a second, play-time layer over
it (`Core/Terrain/PlayWater.cs`, issue #392; the base of the dam series in
[design/DAMS.md](design/DAMS.md)):

- **Bodies, each one flat level.** A body (`WaterBody`) has a kind
  (reservoir, basin, canal, flood), a seed sample on its floor, an extent
  (the samples it may cover), a barrier (samples water cannot pass: a dam's
  wall, a lock gate), a full level and its level now. Change them only
  through `TerrainMap.PlayWater` (`Add`, `Remove`, `SetLevel`, `SetVolume`,
  `SetFullLevel`, `SetBarrier`).
- **Wet area from the ground.** When a body is made, and again when the
  ground under it (layers 0 + 1), its barrier or its full level change, a
  priority flood from its lowest point gives every sample in reach its fill
  level: the lowest surface at which it joins the water (its own ground, or
  the lowest sill between it and the bottom). At any level the wet area is
  exactly the samples whose fill level is below it, so the level can move
  every tick without a new flood. Where two bodies could reach the same
  sample, the lower id has it.
- **Level-to-volume table** (`WaterBody.Table`): area and volume every
  0.25 m from the bottom to the full level, from the same fill levels;
  `LevelAt(volume)` and `VolumeAt(level)` are exact inverses. Water accounts
  (#395) keep a volume and set the level from it.
- **One way to read it.** `TerrainMap.WaterSample`, `WaterSurfaceAt`,
  `WaterDepthAt` and `IsWater` give the effective water: play-time water
  where it is wet (it wins), else the map's (`FixedWaterSample` reads the
  map's alone). Tools, bridges, `SiteRequirement.FreshWater`, intakes,
  sewage in rivers (`WaterPollutionSession` forgets where the water was when
  `TerrainMap.WaterRevision` moves), the ambience and the renderer all go
  through these. Play-time water has no tide.
- **Drawn at its level.** `TerrainMap.WaterChanged` tells the renderer to
  rebuild chunks when a body is made or rebuilt, or its level has moved
  0.25 m since it was last drawn. The water mesh sits at the level; ground a
  body covers when full but not now (`BankSample`) is drawn as bare, silty
  bank (the terrain mesh's second UV channel, `Terrain.shader`).
- **Saved** in `core.play-water` (the bodies only; cells and tables are
  rebuilt on load, see [SAVES.md](SAVES.md)). Deterministic: fixed visiting
  orders, no time or random input.
- Not a fluid simulation: water cut off below a sill as the level falls is
  dry, not a pond of its own, except behind a flood wall or levee (ponds,
  issue #571, below). Extents are limited to 2048 x 2048 samples.

- **Crests** (issue #38, `PlayWater.SetCrests`): flood walls, levees and
  quays put their crest on the samples along their line; a body's priority
  flood takes such a sample's ground as at least the crest, so water
  crosses it only above the crest (and the wall's sample is wet only then).
  Bodies meeting a changed crest are worked out again. Crests are not saved
  here: `utilities.waterworks` (read before this section) puts them back.

Bodies come from dams (#394), dam breaks (#401), open pits (#135), canals
and high waters (#38, below), and rivers over their banks (#344, "River
floods" below). A stream's ribbon (`WaterLineRenderer`) stops where a body
stands more than 25 cm over its own water (`TerrainMap.PlayWaterBodyAt`,
`RiverMap.Drowned`) and carries on past the shore; its meshes are built
again, at most every 3 s, when the play-time water changes (issue #581).
Not yet: derived layers that read the water (heat island,
land value) see a changed level at their next rebuild.

## River flow

Each stretch of river carries its own flow, from the rain over the land that
drains to it (issue #393; `Core/Terrain/RiverFlow.cs`, in play
`Simulation/Utilities/RiverFlowSession.cs`; the plan is in
[design/DAMS.md](design/DAMS.md)).

- **The network, worked out from the map.** The map's river lines
  (`TerrainMap.WaterLines`, pointing downstream) are cut into stretches of at
  most 2 km (`RiverReach`). Each line's last stretch flows into the stretch of
  another line its end lies on (within 60 m or that river's width), unless
  that would loop; a line ending in a lake whose water knows its lakes (an
  invented map's hollows, issue #958) flows into the line that leaves that
  lake; a line ending nowhere else leaves the map or reaches the sea.
- **Catchments from the ground.** On a grid of at most 256 cells a side (at
  least 32 m cells), a priority flood from the map's edges and the sea gives
  every cell a way downhill with no pits (ties by cell index, so the same
  everywhere). Cells a line runs through are river cells (the widest line
  wins a shared cell); every other cell drains to the first river cell on its
  way down. That is each stretch's own land (`CatchmentM2`); adding up
  upstream gives `UpstreamM2`.
- **Rivers from beyond the map.** A line that starts within 100 m (or two
  grid cells) of the edge and that nothing flows into brings a river in, with
  a mean flow from its width, (width / 4.5 m)² m³/s (25 m wide: 31 m³/s),
  times the season beyond the map, from the map's own climate
  (`RiverRegime`, [SKY.md](SKY.md), "The seasons of rivers").
  The map's real mean flow replaces it where the map gives one (below,
  "Real mean flows"); `RiverFlow.SetEdgeMean` sets one by hand.
- **Flow from the weather.** The utility solve adds up the rain and melting
  snow (`WeatherNow`; the stand-in climate without a sky) and the warmth; every
  3 game hours each stretch's land goes through a water account: sealed
  ground (from the heat island layer) sends 90 % straight off, trees (the
  tree cover layer) catch up to 20 %, the rest soaks into a soil store
  (120 mm) that runs off more the wetter it is, loses water to evaporation in
  the warmth and drains above 40 % to groundwater, which seeps back into the
  river over about 45 days and keeps it running in dry spells. Quick runoff
  reaches the river over 2 to 48 hours (longer for larger land). Land cover is
  read again each calendar month.
- **Passed downstream.** Stretches are visited upstream first; each one's
  channel holds its water for its travel time (1 m/s). Flows add up where
  rivers meet. Water intakes on a river (`OutputProfile.RiverFlow`) take what
  they gave (`RiverExchange`); sewage works, storm outfalls and basins put in
  what they let out since the last step. The rain that storm drains and
  combined sewers took off a stretch's land in that time is taken from its
  quick runoff (never below nothing), so it reaches the river once: through
  the outfall, or slowly from a retention basin (#1814). Rain on ground
  without drains, and what the drains could not take, runs off as before.
- **Who reads it.** River producers read the flow of the stretch within
  150 m of their edge (`RiverIntakes`). The water intakes on a stretch may
  together take 30 % of what it carries before they take theirs, and never
  the minimum flow (`RiverRules.MinimumFlowPermille` of its mean); they share
  it by their size, and their cards say so (#1813). So one
  `water.river_works` (200 L/s) needs 0.67 m³/s for its full output, two
  need twice that. Small hydro plants on a stretch share 70 % of its flow over
  the river's real fall there ([design/DAMS.md](design/DAMS.md)).
  River works need fresh water: the sea is refused, and works already
  standing on sea water in an older save stop, with a notice (#1813).
  Waterworks with no river line near (and all of them on maps without
  river lines) keep the stand-in seasonal curve; small hydro plants there give nothing. Sewage spills into a river
  are diluted by its flow (see water pollution in
  [design/NETWORKS.md](design/NETWORKS.md)).
- **Saved** in `utilities.river-flow` (the water account; the network is
  worked out again from the map). Started warm on a new game or an old save:
  soil half full, groundwater and channels at the season's flow.
- **Cost.** The network once per map (one flood over at most 65 536 cells);
  each step is a few dozen operations per stretch.

A click on a river with no tool in hand opens its stretch's card
(issue #581, `UI/Inspect/RiverInspector.cs`): the flow now against its yearly mean
and the lowest of the year (`FlowM3s`, `YearlyMeanM3s`, `LowestM3s`), the
land draining to it, what comes from upstream and its own land, intakes,
links to the dams on it and to the stretch it flows into, and where its mean
comes from. Across a reservoir the stretch carries on: a click on the lake
away from the drowned line opens the stretch its dam holds back, and the card
names the reservoir it runs through (with a link to the dam).

- **The river flow map mode** (`UI/Hud/RiverFlowOverlay.cs`, drawn by
  `RiverFlowView`): every stretch a band over the map as wide as its flow
  now (`RiverMap.HalfWidthM`: 3 m for a brook, about 12 m at 10 m³/s, 30 m
  at 1 000 m³/s, at most 40 m) and coloured by its flow against its yearly
  mean (`RiverMap.Band`: under a quarter red, under half orange, up to twice
  blue, up to four times violet, beyond that purple, in flood; a dry bed
  between its floods has a class of its own, dashed and brown,
  `RiverMap.Dashes`); across a
  reservoir a narrower pale band on the water; each dam a white disc. The
  legend (`MapLegend`) counts the stretches very low and in flood. Built
  again when the flows move on or the water changes, at most once a second.
- **Real mean flows.** A waterway tagged in OpenStreetMap with `discharge`
  (or `flow_rate`; m³/s, or l/s) keeps it (`WaterLine.MeanFlowM3s`, with its
  `name`); the importer writes them to `water/river-means.json` (a point on
  each river, its name and mean; a named river without a mean gets 0, which
  names it only), which a map maker can also fill by hand from gauging
  data. On load (`MapStorage.ReadRiverMeans`, `TerrainMap.RiverMeans`)
  each is matched to the line nearest its point (within 100 m) when the
  network is built (`RiverFlow`'s `knownMeans`, in the file's order, a later
  entry for the same river winning). A river coming in from beyond the map
  then brings that mean instead of the width estimate
  (`RiverMeanSource.MapData`). On a river rising on the map the mean
  calibrates the runoff of the land above its point (`RiverFlow.Calibrate`,
  `RiverReach.RunoffScale`, from 0.05 to 20 times the model's): upstream
  first, each gauge sets the land not already set by one above it so that
  at 200 mm of runoff a year the river carries its mean, less what comes in
  from beyond the map and from gauged land above. At each year's end a
  gauge whose stretch ran unregulated for at least three quarters of it
  moves its land's scale halfway towards what would have given the mean
  (by at most a factor of two), so the river settles on its real mean in
  the map's own weather. The card says which (`RiverFlow.LineSource`).
  Built from the map's files, the same on every
  machine; the water account saved in `utilities.river-flow` keeps the
  inflow and the runoff scales it was saved with.

Not yet: the edge inflow is the gauged mean as such (the map's own land
adds to it below the edge); river lines (`WaterLines`) with their names in
`lines.bin` (names live in `river-means.json`); lakes on a
river holding water back (reservoirs come with #395); the network does not
change when the player reshapes the ground.

### Dry river beds (issue #961)

A river that rises on a map of dry land is a wadi (`WaterLine.WadiKind`): its
valley and bed are cut as a river's, 1.6 m deep at most, with no water. No
groundwater feeds it and nothing comes down it from beyond the map
(`RiverReach.Dry`). Its land has a crust that lets in 1 mm of rain an hour;
half of what falls faster runs off (`RiverFlow.CrustSoaksMmPerHour`,
`CrustRunoff`), so a rare storm fills it. It then floods from its bed up as soon
as 8 mm a day runs off its land (`RiverFloodDesign.BedRunsMmPerDay`), with the
warnings and the damage of a river flood, and is dry ground again days later.
Water works, ships and tutorials do not take it for water; the river panel
says "Dry river bed".

**On real maps** (issue #1819, `Import/SeasonalWater.cs`): where the climate is
dry (`RiverRegime.IsDry`), a river or stream that OpenStreetMap tags
`intermittent=yes` or `seasonal=*` (but `no`) is such a bed, with its name and
width, and a lake or pond with those tags is dry ground: a salt pan (cover
`Salt`) with `salt=yes`, else bare sand. Reservoirs, basins, canals and ditches
keep their water, for people let it in. Where a river's surface and its centre
line are tagged differently the line decides, for it carries the flow.
Elsewhere seasonal rivers and lakes are drawn wet, as they are most of the
year. Maps imported before this keep the water they have.

### River floods

High flow sends a river over its banks (issue #344, `Core/Terrain/RiverFloods.cs`,
in play `Simulation/Utilities/RiverFloodSession.cs`): each time the rivers
move on, every stretch whose flow is over its bankfull flow (its 2-year
flood) floods the plain beside it as `Flood` bodies at stations every
400 m, the river's surface plus a rise that grows with the flow; flood
walls and levees hold it below their crests. Warnings come when a river
nears bankfull and rises, or up to 12 hours before the rain to come sends it
over, and close the flood gates; how loud a flood is told goes by what it
reaches. The water is in the
flood depth raster (#123, [design/LAYERS.md](design/LAYERS.md) "Flood
depth"), which flood damage and traffic read. The whole model, the
warning, the response and the disaster of a flood from upstream are in
[design/DISASTERS.md](design/DISASTERS.md) "River flood (issue #344)".
Droughts read low flow (#351).

## Dams

The player draws a dam's wall across a valley and picks its crest (the dam
tool in the water menu, issue #394). The game works the wall and the
reservoir out from the ground (`Core/Terrain/Dams.cs`, `DamPlanner`): the
wall's samples become the barrier of a `Reservoir` body in the play-time
water, its full level a little below the crest; the reservoir fills from
the river at the wall (`RiverFlow`, above) and the stretch below carries what
the dam lets out. How it works, and what the later dam issues build on, is in
[design/DAMS.md](design/DAMS.md), "Building a dam".

Real maps bring their dams (issue #400, `Core/Terrain/Import/OsmDams.cs`):
the importer reads `waterway=dam`, `waterway=weir` and `man_made=dyke` from
the water's Overpass answer, joins each to the still water within 50 m of
its line (a water tagged as a reservoir first), and keeps the joined ones
in the map folder as `dams.bin` with the water's level as it was carved.
At the first utility solve of a game the game plans each over the map's
ground and adds it finished and working, its reservoir full at the mapped
level. Dams with no water behind them stay as they are, logged. How it
works is in [design/DAMS.md](design/DAMS.md), "Real maps (#400)".

## Walls, quays and canals

Structures the player draws along the ground and the water (issue #38,
first version, 28 November 2026): `Core/Terrain/Waterworks.cs` (pure,
tested in .NET by `WaterworksTests`), in play
`Simulation/Utilities/WaterworksSession.cs` (stepped by the utility solve
after the dams, saved in `utilities.waterworks`), the commands in
`Commands/WaterworksCommands.cs` and the `wall`, `canal` and `highwater`
console commands ([COMMANDS.md](COMMANDS.md)), and click tools in the
"Walls and canals" menu (issue #569, `UI/Hud/PathToolsHud.cs` on `PathTool`):
a flood wall, a levee, a retaining wall, a quay, a navigation canal, a
drainage channel, a mill race and a storm channel (#617); click the line, Enter builds, the length, height and price
show as it is drawn (`WaterworksSession.PlanWall`, `PlanCanal`). The
submenu's "sizes" row sets those the tool in hand reads, within the commands' limits
(`WaterworksDesign`): the height of flood walls and levees over the ground (1
to 10 m; a flood wall stops at 8), a quay's berth depth (3 to 25 m), which
side a retaining wall holds the high ground on, a canal's width (2 to 40 m)
and depth (1 to 8 m) and whether its banks are walled. More tools there act
on what is built, by a click on it: add a 10 m flood gate to a flood wall or
levee, open or close a wall's gates, repair a breach (priced), remove a wall,
levee or quay, fill in a canal. With no tool in hand, a click on a wall,
levee, quay or canal opens its card in the Selected slot (#569,
`UI/Inspect/WaterworksInspector.cs`): its size, the water it holds, a quay's
berth, cost and upkeep, a breach with a priced Repair button, each gate with
Open or Close, all at once, and Add a gate where it was clicked (priced),
and Remove or Fill it in, through the same commands. `NetworkLinesView` draws
flood walls, retaining walls, levees, quays and walled canal banks as modelled pieces (#890,
`Core/Terrain/WallPieces.cs`, the models in `core.europe-utilities`, see
[ASSETS.md](ASSETS.md)): each stretch of the line is cut into the nearest
whole number of pieces of about a metre, each turned along the line and
stretched in height from the ground to the crest at that point (the
simulation's `TopAt`; presentation only draws it). A flood wall is a 0.5 m
concrete face and its coping; a retaining wall is a concrete cantilever, a
masonry gravity wall or steel sheet piles by its type, its face to the low
side, reaching down to its foot or the low side's ground, with a coping and
railing (a capping beam on sheet piles); a levee is a 3 m crest with a gravel
track and two grassed sides, each stretched across as well as in height so
it keeps its slope of 1 in 3 down to the lower ground at its toe; a quay is
a masonry face from the dredged bed to its coping, with a bollard where the
quay has one (every 20 m from its start, as the simulation counts them) and
a fender halfway between. Bends are mitred: each piece is sheared so its
ends lie on the bisectors of the bends either side, with no gap or overlap;
on a stretch whose two bends turn differently, one taper piece in its middle
goes from the one slant to the other. A bend sharper than 150°, or one whose
taper would not fit a short stretch, is hidden instead: the wall stops square
either side and a pier widened to cover the ends stands over the joint (the
wall pier, in dressed stone for gravity walls, quays and canal walls), or on a levee its
crest and side are fanned round the outside of the bend. A run of wall
ends square: flood walls and concrete or masonry retaining walls on piers, a
levee rounded off by a fan of its crest and side; a gate is a pier either
side, a sill across and, when closed, its leaf from the sill to the crest; a
breach is left open, a levee's sides trimmed back from it so the gap is the
breach's width (40 m) at the levee's foot. A walled canal has a masonry wall
each side, its middle 0.3 m beyond the water's edge, from below the bed to
the water and its freeboard (or the bank's ground where higher), stepping at
each lock; its coping has a white lock edge, a ladder down the face every
40 m (none within 5 m of its ends) and a mooring ring every 10 m. The pieces
are laid out again only when the works, the ground or the loaded models
change, kept in instanced batches in 512 m cells; a cell's pieces are drawn
within the wall detail distance of the camera (a graphics setting, 4 km by
default), and beyond it the cell's walls are drawn as the swept meshes,
built once with the pieces, as a cheap far view. While
the models load, or where no pack has them, a wall is swept along its line
as before (`UtilityMeshBuilder.AddExtrusion`). Irrigation canals are still
swept bands of water. Every line is map points;
the ground is changed in layer 1 and the adaptive detail layer (#624), so it
is saved with the map's deltas and detail tiles. `Waterworks.Detail.cs` grades
at 0.5 m within 1 m of a wall face, quay edge or canal bank (issue #1083),
1 m within 4 m, 2 m within 12 m and 4 m farther out. Resolution belongs to a
detail block (64 m down to 8 m, issue #1084), so only the blocks along the
face are fine. Outside the grading corridor the existing surface is
preserved, including previous detail edits. Quay aprons reach the crest and
the water side reaches the dredged bed within one detail sample of the face;
the heightfield's remaining transition is at most that sample, not a whole
map cell. Retaining walls hold their step and levees grade their earth profile.
Concrete flood walls stand on the existing ground rather than filling earth
to their crest. A levee's gate or breach also opens its earth bank, and closing
or repairing it restores the intact bank. Fine canal banks keep the openings
to source water that the coarse plan leaves wet. Roads and building pads continue to use their existing detail
grading (`Terraformer.GradeRoadBed` and pad grading) before adding wall meshes.

New waterworks save their original and graded elevations and the samples
they own (`utilities.waterworks`, format 4). Removing a wall or filling a
canal restores its ground; reprofiling adds to the same restoration history.
Later structures and subsequent player edits keep their elevations, even
when they share a detail tile or coarse sample. Formats 1–3 still load;
without a backup of the original ground, their earthworks remain on removal.
The play-time water samples `TerrainMap.HeightAt`, including detail, so
shorelines and pond calculations use the finer surface at the water grid's
sample positions. The water simulation's grid spacing itself is unchanged.

- **Retaining walls** (`WallKind.Retaining`) hold a step in the ground
  instead of a slope: the high side (left or right of the line) is levelled
  to the wall's top (by default the highest ground behind it), and the low
  side to its foot if one is given, within 16 m of the line, so the whole
  step stands between neighbouring samples. Gravity walls go to 6 m,
  cantilever walls to 10 m, sheet piles to 8 m and never into hard rock;
  the cheapest type that stands that high is chosen unless one is asked
  for. Each goes into the ground by its type and height (gravity 0.3 h +
  0.6 m, cantilever 0.25 h + 1 m, sheet piles h + 1 m).
- **Flood walls and levees** (`FloodWall`, `Levee`) have a crest (the
  console's height is above the highest ground under the line): water
  from a river, the sea, the tide, a storm surge or a dam break does not
  cross them below it (the crests in the play-time water, above). Flood
  walls go to 8 m with a sheet-pile cut-off of 1.5 h (at least 3 m);
  levees are earth banks to 10 m, 3 m wide at the crest with 1:3 sides,
  much cheaper. **Overtopping**: water over the crest crosses and floods the
  land behind (a notice); a levee washes out when overtopped for half an
  hour or by 50 cm, a flood wall when overtopped by a metre for three
  hours. A **breach** (40 m in a levee, 12 m in a wall) lets the water
  through at any level until it is repaired (one and a half times what that
  length cost). **Gates** in a flood wall or levee are open (water passes as
  if there were no wall) or closed (it holds).
- **Quays** (`Quay`) are vertical walls at the water's edge: the game
  finds the water side, dredges it to the berth depth below low water (the
  map's tide below the mean sea level on the open sea, none on rivers and
  lakes) for 24 m out, fills the land side's apron to the crest (by
  default a metre above high water, or the land behind if higher), and
  places a bollard every 20 m. `WaterWall.DepthAt(tide)`,
  `LeastDepthM`, `MaxDraughtM` and `CanMoor(draught, tide)` tell ports,
  ferry piers and marinas (#213) what can lie there, keeping 30 cm under
  the keel; `Waterworks.Quays` lists them.
- **Canals** (`WaterCanal`) are dug along a line at the width and depth
  chosen at each point (1 to 200 m wide, 0.3 to 15 m deep), with earth or
  walled banks, for navigation or as drainage, irrigation, mill race or
  storm channels. One fills from the water at its first point (a river,
  lake or the sea, at that water's level), else it starts half a metre
  below the ground; its level holds along the line in **pounds**, a lock
  (navigable) or weir (the others) taking it up where the ground would put
  it more than 6 m in a cutting, or down where it would stand more than
  2 m above the ground on banks, at most 12 m a step and 150 m apart;
  deeper than 25 m or higher than 10 m is refused. The channel is dug to
  the pound's level less the depth; banks lower than the water plus 50 cm
  are raised (not where they stand in the river it fills from: there they
  are a gate). Each pound is a `Canal` body of play-time water held in by
  its banks and the gates to the next pound.
  **Navigable** canals carry boats of up to the narrowest width less a
  metre each side (and 25 m, the widest lock chamber) and the shallowest
  depth less 30 cm (`MaxBeamM`, `MaxDraughtM`, `Carries`), and say their
  European waterway class (`WaterwayClass`, CEMT I to VIa; 0 for small craft
  only); `Waterworks.NavigableCanals` lists them. Dug, a navigable canal
  joins the boats' water network (#214, `Waterworks.LinkToShipping`): a
  `Canal` lane along its line at its narrowest width and shallowest depth,
  each end joined by fairways to the water within 300 m, under
  `Waterworks.ShippingKey(id)` (saved by `shipping.boats`); removing it
  takes it off. Each navigable lock is a node of its own on that lane
  (`Waterworks.LockKey`), where boats wait their turn (see "Canal locks"
  below).
- **Canal locks** (issue #842): on steep ground the locks come closer. Past
  a 12 m cutting (or a 5 m bank) a lock goes in after a pound as short as
  60 m: a **flight**. Steeper still, nearer than 60 m to the last lock, that
  lock takes another chamber of up to 12 m, sharing its gates: a
  **staircase**, up to 5 chambers (each further chamber 1.8 million). Only
  beyond that is the canal refused: a canal bridge carries it over a valley
  ([ROADS.md](ROADS.md), "Canal bridges"). The canal tool outlines each lock and
  says its lift ("Lifts: 6 m, 3 × 10 m"); built, each lock is drawn with its
  chamber walls, its gates (open towards the side its water stands at, shut
  while it fills or empties) and the lock-keeper's cottage on the upper
  bank, and each weir as a sill and an apron (`CanalLockView`,
  `Waterworks.LockPieces`). A chamber is the canal's width less a metre each
  side (25 m at most) and six times as long (25 to 190 m). A locking takes
  3 minutes for the boats in and out, 4 minutes a chamber for its gates and
  a minute a metre of rise (`CanalLockDesign`); routes count that time. The
  boats queue in the order they come; a locking takes the first and those
  behind it from the same side whose lengths still fit the chamber (8 at
  most), and turns the chamber first, empty, when its water stands on the
  other side (`CanalLockGate`, `CanalLockSession`). Clicked, a lock's card
  shows its lift, its chambers or flight, the boats waiting and in the
  chamber, and its lockings and boats today and yesterday. Flood water a
  metre over its walls, or over them for an hour, drowns its gear; an
  earthquake past 0.15 g may crack it (always past 0.6 g). Out of use, no
  boat passes and routes go round it until it is repaired from its card,
  for 35 % of what it cost (or less, what the city's repair under way still
  costs). A lock is a damageable thing of the shared damage model too
  (`LockDamage`, see "Adding a kind of damageable thing" in
  [design/DISASTERS.md](design/DISASTERS.md)): its own flood and earthquake
  rules hit it there at 500 thousandths (out of use), counted in the flood's
  or the quake's toll and listed with the networks' repairs, which mend it
  by themselves in time for the same 35 %; other disasters' blows (the
  quake's pass over things on a site, landslides, meteors, storms) reach it
  as they reach any facility, and a blow that puts it out of use stops its
  boats. The tolls and repairs panel lists each damaged navigable lock in a
  section of its own ("Canal locks"): the lock (click it for its card), the
  cause and the disaster on mouse-over, and a repair button whose tooltip
  gives the price, as the card's (`RepairsHud.Locks.cs`,
  `RepairCanalLockCommand`).
- **Water for the locks** (`Waterworks.LockWater.cs`): each locking lets a
  chamberful down, the chamber's area times the lock's whole lift (a
  staircase passes the same water from chamber to chamber;
  `Waterworks.LockingWaterM3`). The lockings each lock really makes are
  counted per canal, today and yesterday (`RecordLockings`, `NewLockDay`). A
  navigable canal's demand is the larger of today's and yesterday's lock
  water spread over a day, plus its losses (10 mm a day over its water). Its
  supply is what its river carries above the minimum flow the rules keep in
  it (`SetLockSupply`, `RiverSpareM3s`, from `RiverFlowSession`); a canal
  that started dry gets none, and one with no known source is not limited.
  When the supply falls more than 5 % short of the demand the canal is
  **short of water**: the canal's and the lock's cards say so with the
  shortfall, and a notice says so once, and again only after it has
  recovered. Short of water, lockings slow down: a canal's pounds hold water
  for its lockings (their area times 10 cm, and at least two of its largest
  lockings; full to begin with), each locking draws its chamber from it when
  it starts (two when the chamber must be turned first), and what the source
  gives beyond the losses fills it again. A lock whose next locking finds too
  little waits, its boats keeping their places, until there is enough
  (`FillLockStores`, `DrawLockWater`, `CanalLockGate.WaitingForWater`). The
  lock's card shows about how long, the canal's card how many locks wait,
  and routes count the wait with the locking's time (a day at most), so
  boats may go round a long one. A canal with no known limit (a lake, the
  sea) never waits. Locks take the water in the order of their keys, and the
  store fills in proportion to the time, so the result is the same whatever
  the frame rate.
- **Locks placed by hand** (`Waterworks.HandLocks.cs`): in the "Walls and
  canals" menu, "Canal lock or weir, placed by hand" puts a lock on a
  navigable canal (a weir on any other) at the point clicked, and "Take out
  a lock placed by hand" takes one out again. The lock's lift comes from the
  ground: the middle value of the ground beside the canal, less the bank's
  freeboard, along the stretch after the point, less the pound's level
  (12 m at most); the levels after it move by that lift. It is checked as
  the canal tool checks a planned lock (`PlanHandLock`): on the canal, not
  too near its ends, at least 60 m of water from another lock, the ground
  not level, the gates open and the banks whole; the other locks are worked
  out again and the canal refused where they could not stand. The reason
  shows at the cursor before the click. It costs what a planned lock costs,
  plus the digging or filling of the pounds whose level moves and any growth
  of the other locks (`DigPlan`); placing goes through
  `PlaceCanalLockCommand`, which checks it again and relinks the boats'
  network. Only a lock placed by hand can be taken out, and only where the
  canal stays navigable without it: the levels after it must still stand in
  the ground and keep their depth (`PlanRemoveHandLock`,
  `RemoveCanalLockCommand`); taking it out pays the earthworks only. A lock
  placed by hand can be undone within the minute, with its price paid back
  (`CanalLockUndo`), by its own player only, once: proved from the undo
  proofs, not the tick the undo names (issue #1094). Its card says "Placed by hand". The locks after it are
  renumbered, with their gates, queues and damage
  (`CanalLockSession.Renumber`).
- **High water** (`HighWater`, the `highwater` console command): a storm
  surge raises the sea at a point by some metres on top of the tide (the
  map's tide now, from the calendar), or a river flood raises the river line
  nearest a point at stations every 400 m for 2 km either way, each from the
  river's own surface there; it rises over 30 % of its hours, stands 30 %,
  and goes down over 40 %. Each station is a `Flood` body, so the walls hold
  it and flood damage reads it as it reads a dam break's wave.
- **Costs** (euros a metre of wall `h` high, times the geology under the
  foundation: soil 1, soft rock 1.3, hard rock 1.8, plus digging the
  foundation at the dam's prices; `WaterworksDesign`): gravity 200 h² + 400 h,
  cantilever 90 h² + 600 h, sheet piles 450 a metre driven; flood walls
  700 h + 120 h² and 300 a metre of cut-off; levees 15 a m³ of earth plus 200 a metre for
  the cut-off trench; quays 1 500 a metre of height from bed to crest, 500
  a bollard, the dredging at 10 a m³; canals their digging by the ground's
  dig class, banks' earth at 15 a m³, walled banks 450 a metre of length
  and height each side (earth lining 20 a metre), locks 3 million plus
  300 000 a metre of rise, weirs 100 000 plus 40 000 a metre (euros). Paid
  at once (`construction:waterworks`); upkeep 1 % a year, monthly
  (`Waterworks: upkeep`). Free in the scenario editor.
- **Who owns them:** flood walls and levees whoever the ruleset gives storm
  drainage, quays and canals whoever it gives water sources; the state's
  cost the city nothing and need `state.grid` (god mode); retaining walls
  are the municipality's ground works (`terrain.shape`).

- **Walls along roads and building pads** (issue #571): the road tool's
  "retaining walls instead of slopes" switch (beside the slope pictograms,
  `road walls on`, `RoadShape.Walls`) grades a road's cuttings and
  embankments as a vertical step at the kerb instead of 1:1.5 slopes
  (`Terraformer.GradeRoadBed(..., walls)`, in layer 1 and the detail layer,
  so the step is as sharp as the detail's 0.5 m along the kerb), up to a 10 m step (higher
  keeps its slope); `Waterworks.PlanRoadWalls` puts a retaining wall along
  each side wherever the step is 30 cm or more, of the cheapest type that
  stands it, with its own top and foot at each point (`WaterWall.Tops`,
  `Feet`), priced as any retaining wall and paid with the road's
  structures, drawn and saved with the other walls; the city keeps them.
  Each wall is kept under its road segment (`WaterWall.RoadId`, the
  segment's persistent id; `Waterworks` keeps the segments built with
  walls): a junction splitting the road gives each piece the walls along
  it (`SplitRoadWalls`, the cost shared by length), a road widened later
  (`SetCrossSectionCommand`) gets new walls at its new kerbs and is graded
  with walls again, a road narrowed brings its walls in to its new kerbs
  (issue #592: the strip between the new walls and where the old ones stood
  is filled or cut to the ground the old walls held, priced and paid with the
  rebuild; nothing is paid back for the old walls), and a road removed takes
  its walls with it; bulldozing
  it gives back or charges for them by the road rules' refund
  (`RoadCostRules.DemolitionCents`, each wall by its own cost and age).
  A building pad cut a metre or more into its plot (`SlopedSite.WallsFor`)
  is levelled to the plot's back and side edges instead of battered, and
  its developer builds retaining walls there (`WaterworksSession.PadWalls`,
  `WaterWall.Private`: no upkeep for the city).
- **Ponds behind flood defences** (issue #571, `Core/Terrain/PlayWater.Ponds.cs`):
  a flood that goes down (or is taken away, or is cut off by a gate shut or
  a breach mended) leaves the water it cannot drain from basins against a
  flood wall or levee as a `Pond` body up to the basin's sill, instead of
  letting it vanish. While the flood stands, it gives the pond's samples
  up as its barrier; rising over the sill again, it takes the pond back.
  Rain fills a pond over its basin, 8 mm a day go to the sun and the
  ground, and a powered storm pump (lift station) within 60 m of one takes
  its water in at its inlet and pumps it through the storm drains to an
  outfall, as much as the pump and the drains carry
  (`UtilitySystem.AddPondInflows`, `PlayWater.DrainPond`); pumped dry, the
  pond goes. A pump whose drains reach an outfall into the same
  pond's basin (followed through `DrainageReach`: drains either way, pumps
  only forwards) would pump it round in a circle: it takes nothing from
  the pond, and its card warns "Pumps in a circle" until its drains lead
  to another outfall. Storm drains that end at an outfall in a pond's basin (within
  20 m of the land below its sill, wet or not) let their water into the
  pond instead of a river (`UtilitySystem.FillPondsFromOutfalls`,
  `PlayWater.FillPond`); what the sill cannot hold spills. Flood damage reads ponds as flood water (the flood depth
  raster). Saved with the bodies (`core.play-water` version 2); the
  samples of flood walls and levees (`PlayWater.SetDefences`) come back
  with the crests.
- **Canals along their line** (issue #571): `ReprofileCanalCommand`
  (`Waterworks.PlanReprofile`, the "reshape a canal" tool: the sizes row's
  width and depth at the point clicked; `canal reshape <id> <width> <depth>
  [x z]`) gives a dug canal a new width and depth at each point: its
  levels and locks stay, the channel is dug wider or deeper, and where it
  gets narrower the old channel's edge is filled to the bank; priced for
  the earth and the extra wall of walled banks. A canal filling from a
  river takes water from the stretch at its first point and gives it back
  at its last (`Waterworks.AddRiverExchanges`): a navigable one its locks'
  water (the lockings it really makes; see "Water for the locks") and its losses (10 mm a day
  over its water), a mill race its section at 0.5 m/s, an irrigation canal
  at 0.3 m/s (kept by its fields); drainage and storm channels take nothing
  and are outlets of the storm drains passing within 30 m of them, up to
  their section at 1 m/s (`UtilitySystem.AddCanalOutlets`), carrying that
  water to their last point and into the river there.
- **Canal gates and repairs** (issue #569, `CanalGateCommand`,
  `RepairCanalCommand`): stop gates across a canal where it is clicked (the
  "add a gate" tool or the canal's card; 200 000 plus 25 000 a m² of gate,
  the channel's width by its depth and freeboard; at least 20 m apart). Closed,
  nothing runs along the canal (it takes nothing from its river, lets nothing
  out and drains no storm water), no boat passes (it leaves the boats' network
  until they open) and a flood in the river cannot come in at the mouth of
  their pound. Flood water over a canal's banks (at least its water and 50 cm),
  or over the open mouth it fills from, washes them out as it does a levee
  (earth banks) or a flood wall (walled banks): the pound runs dry and the
  canal is shut until it is repaired, for one and a half times the gap's share
  of what it cost (40 m in earth, 12 m in walls), with a notice ("Canal
  breached"). The canal's card shows its gates with Open or Close, all at
  once, a new pair where it was clicked, and a breach with a priced Repair;
  the gate and repair tools take canals as they take walls.

Canals are drawn at each point's own width (`NetworkLinesView.AddCanal`,
every 10 m between the points of the line): their water at the pound's
level; walled banks as their pieces (above), or while those load as
concrete walls swept from the bed to the bank's top.

Not yet: copings by period or region (with the region packs, #920); rain on the
land around a pond's basin beyond the drains; the irrigation schemes'
canals (#398) dug as canals; floods from the rivers' own flow (`RiverFlow`) and storm surges
from the weather (they come from the console or a scenario); the height
bridges leave over a canal (`MaxAirDraughtM`, issue #35); flood gates
closed by a warning.

## Map layers and the land-use plan

Besides height and water, a map carries category layers: one byte per cell,
in the same tile pyramid, at a cell size that is a power-of-two multiple of
the terrain's (`CategoryLayer`). The original cells come from the map; any
change made in a scenario or a game is kept apart as sparse override tiles
(`MapStorage.WriteLayerChanges`), so it saves on its own and the original can
be restored. Subsurface geology is another such layer (`geology`, 64 m
cells, see [GEOLOGY.md](GEOLOGY.md)).

### Cell sizes and sparse layers

A layer's grid is a `LayerGrid` (`Core/Terrain/Layers/LayerGrid.cs`), shared
by every kind of layer so they agree on cells and tiles: the map, a **cell
factor** and the tile pyramid (256x256 tiles, level L sampling every 2^L
level-0 cells, as for the terrain). The cell factor is a signed power of two
(issue #107): 1, 2, 4... make cells that many times the terrain's (geology 8,
the land-use plan 2, zoning 1 on an 8 m map), and -2, -4, -8... make them
that many times *finer*, down to 1 m (`LayerGrid.MinCellSize`): a 2 m layer
on an 8 m map is -4, and `LayerGrid.FactorFor(terrainCell, metres)` picks it.
-1, 0 and other numbers are refused. Cells, tiles, cell centres and the cell
at a point (`CellsX`, `TilesX`, `CellPosition`, `CellAt`) come from the grid;
`CategoryLayer` passes them through unchanged.

A fine layer has many cells (a 24 km map at 1 m is 24,000 by 16,000), so it
is meant to be **sparse**: held only where it holds something. A layer is
sparse when its source says where it has content (`ISparseCategorySource`:
a `Background` value and, per level, the tiles that may differ from it;
`UniformCategorySource` has none, a map folder's tiles are the files it
has). Then:

- reading a cell outside those tiles and outside the changes gives the
  background without filling a tile (`CategoryLayer.Original`);
- `CategoryLayer.TilesWithContent(level)` lists the tiles that may hold
  anything else: the source's, plus those that read the change tiles (a
  coarse level's cell reads the level-0 cell at its corner, so a change
  reaches one tile per level, and the last tile of a row also reaches the
  extra edge cells); a dense layer lists every tile;
- changes are the same sparse override tiles as for any layer, so a fine
  layer painted in one street costs one 64 KB tile, and the save
  (`MapStorage.WriteLayerChanges` in `core.map`, format unchanged) carries
  only those tiles;
- the map file (`MapStorage.WriteCategoryLayer`, and through it the
  scenario editor's export, `WriteEdited`) writes only the tiles with
  content that are not all background, at every level, and the layer's
  `layer.json` has its signed `CellFactor` and its `Background`. A missing
  tile file reads as that background (0 in maps written before; they read
  as before, and their layers count as sparse with background 0, so
  exporting them writes only the tiles that hold something).

Drawing (the overlay in `TerrainRenderer.BuildOverlay`) picks the layer
level from the layer's own cell size, so a fine layer shows at its level 0
up close and as point samples further away. Layers without a sparse source
(a generated one, such as geology) stay dense: every tile is filled on demand
and written whole, which is fine for coarse layers but not for a fine one over
a whole map. Number layers (issue #108, `NumberLayer`) count their cell
size the same way, as a cell shift (`LayerGrid.CellShift`, log2 of the layer
cell over the terrain's; `LayerGrid.FactorOfShift` converts) with the same
1 m floor, and are likewise held only where they differ from a baseline.

**Number layers** (issue #108) hold a float per cell, blended between cells,
for fields such as noise, pollution, land value and heat
(`NumberLayer`, `TerrainMap.NumberLayers.GetOrCreate`): sparse 64x64 tiles
on the same cells, deterministic accumulate, spread and decay, saved in
`core.number-layers` or rebuilt by their owner, and shown on the terrain
through a colour ramp with a legend (`TerrainRenderer.ShowNumbers`,
`NumberLegend`). The whole API: [design/LAYERS.md](design/LAYERS.md).

The first is the land-use plan (`LandUse`, 16 m cells): unplanned,
residential, commercial, light and heavy industry, agricultural, natural,
protected reserve, park, transport. On real maps it is seeded from
OpenStreetMap land use, natural cover, leisure and protected areas, painting
larger areas first so smaller ones inside win, and protected areas last so
nothing overrides them. Every map has a plan; invented maps start
unplanned.

**Zoning unplanned land** (issue #631): in a **sandbox** game any zone may
be painted on unplanned land (`ZoningMap.UnplannedIsOpen`), so a new
generated or empty map can be zoned at once; the same holds for the gaps a
real place's seeded plan leaves. Land planned for a class keeps that class's
rule, and protected areas still apply. In a **scenario** only planned land
is zoned, so its author's plan decides.

In play, L shows the plan over the terrain with a legend. In the scenario
editor (start menu › Scenario editor) a class picked in the legend can be painted with the
mouse; in a game each stroke is a proposal politics decides as the ruleset
says (`land_use_plan_change`).

## Municipality boundary and territory

The players govern one municipality; the land around it belongs to its
neighbours. Code: `Core/Territory` (`TerritorySet`, `Municipality`,
`AdminBoundaries`; Unity-free, tested in .NET by `TerritorySetTests`),
`Core/Terrain/Layers/TerritoryLayer.cs` and `TerrainMap.Territory` /
`TerrainMap.TerritoryCells`.

- **The territory layer** (`territory`, 16 m cells like the land-use plan
  and districts): 1 is the governed municipality, 2 to 254 a neighbour, 0
  no known municipality (open sea, or past every boundary read). The
  municipalities' names and numbers are `TerrainMap.Territory`.
- **Real places** take OpenStreetMap's administrative boundaries
  (`boundary=administrative` relations). `AdminBoundaries.OverpassQuery`
  asks for the country around the centre (tags only) and every boundary of
  admin_level 7 and 8 touching the map, with geometry; the answer is
  cached in `Cache/osm/boundaries_*.osm` like the water and land use, so a
  second map of the place needs no network. The municipal level is per
  country (`AdminBoundaries.MunicipalityLevel`): 7 for Portugal's
  concelhos (8 there is freguesias), 8 for French communes and the rest of
  Europe, 8 where the country is not in the table. The governed
  municipality is the one around the map's centre (another queried level
  is tried when none of the country's is, then the nearest one); the
  others of that level that reach into the map are its neighbours,
  numbered by OSM relation id. The import writes `layers/territory/` and
  `territory.json` (names, OSM ids, level, country, attribution). A
  failed download does not fail the map: it is then governed everywhere.
  Offline import from a file: `-osimport-boundary file.osm`.
- **Invented maps** get `TerritorySet.Default`: the map less a margin all
  round (15 % of the shorter side, 250 m to 4 km) with its corners cut,
  and four unnamed neighbours (north, east, south, west) sharing the rest.
  It is worked out from the map's size, so `map.json` only says
  `"Territory": "default"`, and a save's description of an invented map
  carries it.
- **Older maps and saves** (no `territory.json`, no `"Territory"`) are
  governed everywhere, so nothing they had becomes refused.
- **Sides of the road and track** (issue #1729): a municipality in
  `territory.json` may say which side its traffic keeps to, as
  `"Sides": "road:left, tram:left"`. The networks are `road`,
  `heavy_rail`, `light_rail`, `tram` and `metro`; the sides are `right`,
  `left` and `reverse` (the other side than the map's); a network left
  out keeps to the map's side. An invented map or one governed everywhere
  gets a `territory.json` only when it has such flags, with
  `"Kind": "default"` or `"whole"` and its areas by number. What a road or
  track is built for is settled when it is built: changing an area's
  flags turns no standing road round. A road drawn over the boundary of
  two areas whose sides differ for it is cut there; stretches between two
  boundaries shorter than 48 m, and ends shorter than 8 m, keep their
  neighbour's side (`Core/Roads/SideRuns.cs`). Flags changed in a game are
  in its save (`core.area-sides`). They are set in the Territory tab or with
  `territory sides`, only in the scenario editor and in god mode. See "Sides
  by place" in [ROADS.md](ROADS.md).
- **Drawing it**: the scenario editor may redraw the boundary
  (`PaintTerritoryCommand`, console `territory paint`); in a game it
  changes only through politics, by annexation or merger
  (`AnnexTerritoryCommand`, `MergeNeighbourCommand`, issue #337; see
  "Annexation and merger" in [POLITICS.md](POLITICS.md)). The changes are
  layer overrides, saved in `core.map` like the land-use plan's.
- **Where it applies**: outside the scenario editor, zoning
  (`PaintZoneCommand`), changes to the land-use plan (`LandUsePlanning`,
  a proposal included) and districts (`DistrictLayer.Paint`, also in the
  editor: districts lie inside the municipality) act only on governed
  cells; the rest of a brush stroke is left alone. Roads, rail, utility
  lines and placed assets may still cross the boundary (the links to the
  neighbours), and buildings follow zoning.
- **Seeing it**: the Municipality overlay (`territory`) tints the governed
  municipality lightly and each neighbour in its own colour; the
  `territory` console command names the governed municipality, its
  neighbours and the one under the camera.
- **Neighbours simulated**: each neighbour is simulated coarsely, as summed
  residents, jobs, unemployment, quality of life and attractiveness, seeded
  from the shipped census figures where its name matches (issue #334; see
  "The neighbouring municipalities" in [PEOPLE.md](PEOPLE.md)); one a
  player or AI mayor comes to govern counts as governed land and is
  simulated in full (issue #305, "Governed neighbours" there).

Not built yet: a brush tool for the boundary in the scenario editor (the
console command stands in), neighbours simulated in full (with buildings
and households),
statistics for the governed municipality alone, boundary changes through
politics, and sub-municipal territories (parishes) for governance.

### City names

The city has a name of its own, apart from the map's (issue #626): the status
bar, the saves and screenshots show it. It is `GameSetup.CityName`, saved in
`core.game`; empty, the city goes by the map's name, as a real place's does and
every save from before.

- **Chosen** on the new-game screen's generated-map tab: a field filled with a
  name made from the seed, a die for another, and the player's own text
  accepted. A real or existing map keeps its own name. A scenario may set it
  (`start.city_name`); one that brings its own map keeps its starting city's
  name, or the map's. The scenario editor's start page edits `start.city_name`; an
  exported starting city also carries the city's name.
- **Renamed** in the game by a click on the name in the status bar
  (`SetCityNameCommand`, `politics.decide`: the head's). A player who governs a
  neighbour renames that neighbour. Names are cleaned as street names are
  (control and direction characters dropped, spaces joined) and cut to 40
  characters.
- **Generated** (`Core/Naming/CityNames.cs`) from the seed, the same on every
  machine, in the style of the ruleset's country (a map's own country first,
  for its neighbours); the neutral style for every other country. A map's
  neighbours with no name of their own (an invented map's) are named the same
  way, none twice and none the city's first name.
- **The parts are data:** every package's `city-names/*.toml` is read; a later
  package's file for a country replaces that country's style (`country = ""`
  is the neutral one). `core.rules` has the neutral parts, `core.rules-portugal`
  and `core.rules-france` theirs.

```toml
country = "PT"
patterns = ["{head} {place}", "{saint} {place}"]
taken = ["Vila Nova de Gaia"]       # real municipalities the patterns could give: never given

[parts]
head = ["Vila Nova", "Aldeia Velha"]
saint = ["São Martinho"]
place = ["do Carvalhal", "da Fonte Fria"]
```

No generated name may be a real municipality's: write parts that do not
combine into one, and list in `taken` any they could (the municipalities the
game ships census figures for are always taken). **An official list makes it
certain.** A style may name text files of its own package with
`official = ["city-names/xx-official.txt"]`: one place name a line, `#` lines
and blank lines skipped. Every name on them is taken, with case, accents,
hyphens and spaces ignored, and the generator draws another name instead. Any
region may ship such a list; the code knows no country. What is guaranteed,
and tested, is that no generated name is in `taken` or on an official list.

Shipped lists (names only; sources and licences are in
`Assets/ThirdParty/CREDITS.md`):

- **Portugal** (`core.rules-portugal/city-names/pt-official.txt`): the
  municipalities and parishes (freguesias) of the CAOP 2025, from the
  Direcao-Geral do Territorio, CC BY 4.0.
- **France** (`core.rules-france/city-names/fr-official.txt`): the communes,
  associated communes and delegated communes of INSEE's Code officiel
  geographique, 2026 edition (1 January 2026), Licence Ouverte 2.0.

To refresh one, fetch the new edition from the source, keep names only and
update the header of the file and the credits.

### Street names

Every street has a name (issue #627; streets themselves are in
[ROADS.md](ROADS.md), "Streets"). An imported street keeps OpenStreetMap's;
any other is generated (`Core/Naming/StreetNameStyles.cs`) from the world
seed and the street's id, with the city name generator, never a name already
in use in the city while the style has others, so every machine gives the
same streets the same names.

- **The style** is the ruleset's country's, else the neutral one, as for city
  names. Each kind of street has its own patterns: `local`, `collector`,
  `arterial` (avenues), `rural`, `motorway`, `trunk`, `footway` (lanes,
  passages) and `square` (the ring round a roundabout); a kind a file leaves
  out takes `local`'s. The kind follows the road's class.
- **The parts are data:** every package's `street-names/*.toml` is read; a
  later package's file for a country replaces that country's style
  (`country = ""` is the neutral one). `core.rules` has the neutral parts, in
  English; `core.rules-portugal` has Portugal's (Rua, Avenida, Travessa,
  Largo, Praça...) and `core.rules-france` France's (Rue, Avenue, Boulevard,
  Allée, Place...). Their people are invented first and last names. Any other
  country takes the neutral style until a package gives it its own.

```toml
country = "PT"
taken = []                          # names never to give

[patterns]
local = ["Rua {person}", "Rua {place}"]
arterial = ["Avenida {person}"]
footway = ["Travessa {person}"]
square = ["Largo {person}", "Praça {person}"]

[parts]
person = ["Dr. António Faria", "Dona Amélia Neves"]
place = ["do Moinho", "da Fonte"]
```

The multiplayer lobby shows no city name: it opens before the game (and so the
city) is chosen. In the game every player's status bar and the snapshot's save
header carry it.

## Protected areas

Heritage, nature and the flood plain as legal boundaries (issue #118). Code:
`Core/Terrain/Layers/ProtectedKinds.cs` (`ProtectedKind`,
`ProtectedAreaRules`; Unity-free, tested in .NET by
`ProtectedAreaRulesTests`), `Core/Terrain/Layers/ProtectedAreas.cs` and
`TerrainMap.ProtectedCells` (Unity tests: `ProtectedAreaLayerTests`).

- **The layer** (`protected`, 16 m cells like the land-use plan, sparse:
  only tiles with a protected cell are kept) holds `ProtectedKind` bits, so
  a place can be several kinds at once: 1 heritage (a listed building,
  monument or historic district), 2 nature (reserve, national or natural
  park), 4 flood plain. 0 is not protected; maps made before it have none.
- **Rules** (`ProtectedAreaRules`; the strictest kind gives the reason):

  | Kind | Zoning | Public service buildings | Utility facilities, car parks, depots | Stops |
  | --- | --- | --- | --- | --- |
  | Nature | refused | refused | refused | allowed |
  | Heritage | refused (no redevelopment) | allowed | refused | allowed |
  | Flood plain | no residential or mixed zones; others allowed | refused | allowed | allowed |

  Zoning is checked everywhere, the scenario editor included
  (`ZoningMap.Allowed`; `ZoningMap.Refusal` and `PaintZoneCommand.Reason`
  say why when nothing was zoned). Placing a building is checked outside
  the scenario editor (`PlaceServiceBuildingCommand`,
  `PlaceUtilityFacilityCommand`, `PlaceTransportFacilityCommand` refuse
  with a translatable `Reason`). Zoned buildings follow zoning; buildings
  already standing stay. Roads, rail and utility lines may cross protected
  land.
- **Real places** take it from the same OpenStreetMap land-use download
  (`LandUseFeatures.LoadProtectedAreas`; the query also asks for `heritage=*`,
  `flood_prone=yes` and `hazard=flood` areas): `boundary=protected_area`
  (`protect_class` 21-29, cultural assets, is heritage; the rest nature),
  `boundary=national_park` and `leisure=nature_reserve` are nature; areas
  tagged `heritage` are heritage; `flood_prone=yes` and `hazard=*flood*`
  are flood plain. Overlapping areas keep every kind. The import writes
  `layers/protected/` only where something is protected. The land-use
  plan's "Protected reserve" class is still seeded from the same protected
  areas.
- **Painting it**: the scenario editor adds or takes off a kind within a
  radius (`PaintProtectedAreaCommand`, console `protected add|remove`);
  protecting zoned land clears the zoning it now refuses. In a game it is
  fixed. The changes are layer overrides, saved in `core.map` with the
  other layer changes, and baked into the map when the editor saves it.
- **Seeing it**: the Protected areas overlay (`protected`) tints nature
  green, heritage ochre and flood plain blue (the strictest kind where
  several overlap); the `protected` console command names the kinds under
  the camera (or at a map point) and what they refuse.

Not built yet: a brush tool and legend for it in the scenario editor (the
console command stands in), flood plains worked out from the terrain and
rivers (return periods), building in a protected area by exception
(politics, permits), and protection of single OSM nodes (only areas are
read). Buildings standing in a heritage area, and single listed buildings
(OSM buildings tagged `heritage=*` or `listed_status=*`; the buildings
file is version 2 for it), are protected heritage: see "Heritage
protection" in [LAND.md](design/LAND.md) (issue #277).

## On disk

A map is a folder: `map.json` (definition and source), plus for tile maps
`layer0/L{level}/{x}_{z}.bin`, each a deflate-compressed tile of 16-bit
heights, and for imported water `water/L{level}/{x}_{z}.bin` (only tiles with
water; raw 0 means dry) and `water/lines.bin`, and `layers/{name}/` with a `layer.json` and deflated byte
tiles per level for each category layer (the land-use plan is
`layers/landuse`; `layer.json` holds the signed cell factor and the
background a missing tile reads as, see "Cell sizes and sparse layers"). A real place also has `buildings.bin`, its OpenStreetMap
buildings (see "Buildings" above), `plots.bin`, its land parcels (see "Plots" above), `shore-detail.bin`, the finer ground along its shores (see "The detail layer" above; only where it has a shore), `dams.bin`, its dams joined to their reservoirs (see "Dams" above), optionally `census.csv` (see "Census"
above), and `territory.json` with its
municipalities (the territory layer is `layers/territory`; see "Municipality
boundary and territory"). `MapStorage.WriteLayer1` / `ReadLayer1` put layer 1 in a save game, and `WriteDetail` / `ReadDetail` the detail layer.

`map.json` also names the place's IANA time zone (`"TimeZone":
"Europe/Lisbon"`) and, for a generated map, the climate type it was made
with (`"Climate": "mediterranean"`; older maps name a weather station,
`"Porto"`); `climate.json` beside it holds the map's monthly
climate normals. Real maps get both when they are built. Both are optional:
older maps without them use the zone and climate of their place. See
[SKY.md](SKY.md#time-and-place). A real map also keeps a hash of what it was built from,
as far as a running game reads it from the folder (`"Data"`,
`Import/BuiltData.cs`): the climate, rivers, water surfaces and coastlines, the
rivers' mean flows, every category layer, the municipalities, the dams and the
plots. The ground itself, the buildings, the streets and the transport routes are
not in it: the first comes from the same elevation files, and the others a
game's host brings in as commands. Outlines count to a decimetre and water levels
not at all, so two machines that build from the same data get the same hash.
OpenStreetMap changes, and so does the game, so the same place built twice need
not be the same map. A player whose copy has another hash cannot join a game on
it and is told why; one's own saved game opens on a map built again, with a line in
the log. Maps built before have no hash and are compared by the rest of `map.json`
alone. Editing `climate.json` by hand does not change the hash: give the whole
folder to those you play with. An invented map with other natural hazards
than the usual names them (`"Hazards": "earthquakes"`, one of
`PlaceHazards.Types`: `usual`, `quiet`, `earthquakes`, `tornadoes`, `surges`);
without it, as in older maps, they are the usual ones. A map with others is
`map.json` version 6, which 0.1.0-rc.1 and older games refuse, and one that
names a kind this game does not have is refused too. A real map's come from
its place ([design/DISASTERS.md](design/DISASTERS.md)).

## Trying it

The sandbox scene opens an invented 24 km by 16 km map. Player command line:

```
OpenSquare.exe -osnewmap 50000,3000,7          # 50 km by 3 km, seed 7
OpenSquare.exe -osnewmap 200000,200000,99      # the largest map
OpenSquare.exe -osmap path/to/map/folder
```

## Known limits

- World positions are floats; at 100 km from the centre that is about 8 mm of
  precision. Fine for now; a floating origin may be needed for very large maps.
- Procedural layer 0 run through Burst and through managed code can differ by
  a few centimetres. Saves of invented maps should bake layer 0 to tiles if
  that ever matters.
