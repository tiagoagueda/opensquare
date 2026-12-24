# Building tools: design note (medium wave, phase 3, #1161)

Group BUILD: #688 copy, paste and blueprints, #696 lines that follow roads,
#697 connect to the nearest network, #698 forest painting, #701 free paths
and plazas, #739 fill an area with mains, #740 service buildings that grow,
#1137 spline networks, #1138 dirt, gravel and setts for paths and cycle
strips. Read at main 72eac80d.

## Where things stand

**Roads and every network on the road graph.** Roads, railways, tram and
metro track, cycle tracks and footpaths are all `RoadSegment`s
(`Core/Roads/RoadComponents.cs`): one `Bezier3` between two `RoadNode`s,
with a `CrossSection` (`Core/Roads/Lanes/CrossSection.cs`). The road tool
(`Presentation/Tools/RoadTool.cs`) has `StraightRoad` and `CurvedRoad` (one
bend point) and sends one `BuildRoadCommand` per piece. It keeps drawing
from the last end (`ChainDirection`), but nothing keeps the next piece's
tangent or curvature. `RoadNetworkEditor.BuildRoad` splits a curve where
it crosses other roads. Streets (#627) already group segments:
`StreetNetwork` (`Core/Roads/Streets.cs`) and the `RoadStreet` component.
Nothing groups the pieces of one drawn line, and no clothoid or spline
code exists. `CinematicPath` has the only Catmull-Rom.

**Multi-piece paths and offsets.** The parallel tool (docs/PARALLEL.md)
already has most of what #696 needs. `BuildParallelCommand` takes a guide
of up to 256 `PlanarCubic` pieces and lays strands at exact offsets
(`ParallelOffset`, 2 cm). Utility strands become straight spans that cut a
bend by at most 25 cm. `AlongExisting` lays a template beside existing
roads. Its templates are JSON files in `<persistent data>/ParallelTemplates`
(`ParallelTemplateFiles`), which is a model for blueprint files.

**Utility lines.** `BuildUtilityLineCommand` lays one straight line between
two points. `UtilityTool` (`Presentation/Utilities/UtilityTool.cs`) has
`Line` (point to point, chained), `RoadModule` (dragging lays a cable or
main under every road passed, through `LayRoadUtilityCommand` and
`UtilityEditor.SetRoadModule`), `Facility`, `Remove`, `Gallery` and
`SolarSite`. Buildings connect on their own to what runs along their street
within 80 m (NETWORKS.md, "Automatic service connections").
`UnconnectedBuildings.cs` finds buildings that were never connected, and
there is a "Never connected" map mode. `NeedsChecklist.cs` (#609) lists what
a type needs and picks a tool. There is no one-click connection and no
area fill. `AreaSelection` (rectangles up to 1 km, turnable) and
`ZoneSelection` (block fill) exist for bulldozing and zoning.

**Props and trees.** `PropTool` has `Single`, `Line`, `Remove` and `Move`;
there is no brush. Every tree is a `PlacedAsset` (id, asset key, position,
yaw), saved in `assets.placed` v2, about 20 bytes each before deflate. It
is placed by `PlaceAssetsCommand`, up to 2000 copies. `PropSiting` (#841)
already refuses carriageways, junctions, buildings and facilities. A tree
is recognised by `GreenCover.IsTree`. `PlacedAssetPresenter` rebuilds its
whole instance list whenever `PlacedAssets.Version` changes. It also queues
every prop through `AssetModels.Draw` every frame, with no chunking. The
lamps moved to `ChunkedInstances` (#1124); props did not. Forestry stands
(docs/design/FORESTRY.md) are 64 m cells taken from the land-use plan. They
are not drawn and know nothing of placed trees.

**Paths and surfaces.** The presets `core.footpath` (2.4 m, gravel
sidewalks, class `footway`) and `core.shared-path` exist.
`LaneStripChoices.Surfaces` offers pavers, calçada, concrete, asphalt, setts
and gravel for `Sidewalk`, and only asphalt, concrete and pavers for
`Biking`. `Surface.Dirt` exists and is drawn (`DirtSubMesh`), but only on
low strips. `RoadMeshBuilder.AddSegmentStrips` draws every raised strip
(`Sidewalk`, `Planting`, `Median`, `Buffer`) as `PavementSubMesh`, so a
gravel footpath is drawn as grey pavement today. `TrafficNetworkAdapter`
applies one `SurfaceInfo.SpeedFactor` to every lane, so a bike on dirt is
slowed as a car is (0.45). Nothing models wheelchairs or prams on paths.
On `FollowTerrain` a road is never refused for its grade
(`RoadNetworkEditor`, line 780), so a footpath already climbs any slope.
There are no stairs and no plazas. The only plaza is the service
`parks.plaza`, a fixed 40 x 30 m asset.

**Services.** A `ServiceBuilding` has a type, an asset, a position, staffing
and load. Its capacity is always its type's: `t.Capacity` is read directly
in `ServiceCoverage`, `PostalSystem`, `Deathcare`, `HigherEducation`,
`Justice` and `WasteFacilities`. There is nothing for upgrading or
extending a building. SERVICES.md lists "an upgrade or relocate action"
under "Not yet".

**Undo.** `BuildUndo` keeps up to 32 builds. The parallel tool,
terraforming and lane changes are not undoable. Kinds are registered in
`UndoKinds.cs`.

## Per issue

### #1137 Spline networks (L)

**The player** picks a spline tile in the Roads tray, or the tray of any
network on the road graph: rail, tram, metro, cycle track, footpath. Each
click adds a point. Enter or a double click finishes, and Esc drops the
last point. The preview shows the whole line, tinted by grade. Each piece
carries its radius and price on mouse-over, and the total is on the card by
the cursor. Holding the button and dragging draws freehand: points are
sampled every 15 m and fitted. This also gives #701 its "drawn freely"
paths. A built spline shows its points as handles when its road card is
open. Drag a point or a handle, click on the line to add a point, or right
click a point to remove it.

**HUD.** This is a third drawing tile beside straight and curved, in the
same tab as each network's presets. Pressing `2` again while drawing
curved roads switches to spline, so no new key is needed. Editing lives on
the existing road card (`RoadInspector`), as a "Shape" row.

**Underneath.**
- `Core/Roads/Splines` is Unity-free and tested in .NET. It fits a
  curvature-continuous cubic spline through the points (chord-length
  parameters, solved with a tridiagonal system, O(n)) and cuts it into one
  `Bezier3` per span.
- Where the class's rules call for it (see choice 2), clothoid transitions
  are fitted as short cubic pieces between straights and arcs.
- Each span is checked against `RoadCurves` at the class's design speed.
- `BuildSplineCommand(points, section, vertical, shape)` plans every span
  first and then builds them all, or none, through the existing
  `BuildRoad` path. It splits at crossings as today.
- Every segment built gets `RoadSplineMember { uint Spline; ushort Span }`.
  A new save section `roads.splines` keeps each spline's id, points,
  handle overrides, vertical mode and preset. Splitting, joining and
  bulldozing a member keep the section clean, as `StreetNames.Clean` does.
- `ReshapeSplineCommand(splineId, points[])` follows choice 1. Splines,
  street names (#627) and upgrades act on all the members.
- Wires, lamps and kerbs (#1135, #1130, #1127) already follow each
  segment's `Bezier3`. Curvature continuity at the points removes the kinks
  without touching the presenters.
- Utility lines get the spline mode as well, sampled into spans with the
  parallel tool's 25 cm rule. They are not editable afterwards in v1.
- Console: `road spline <x,z> <x,z> ...` and `road reshape <id> ...`. Add
  rows to COMMANDS.md and a ROADS.md section.

**Costs.** A spline has at most 64 points and 20 km, the parallel tool's
bound. Moving one point changes the fit everywhere, though the change dies
off fast (about a quarter per point). The preview therefore replans only
the spans that moved more than 5 cm, and only once the cursor rests.
Simulation cost is that of the same pieces drawn by hand. The save grows by
about 16 bytes per point plus 6 per member. Effort L.

### #701 Free paths, stairs and plazas (L)

**Free paths** are the spline mode on footpath and shared-path presets,
freehand included (above).

**Stairs.** A new preset, `core.steps` (2.4 m, setts), has a cross-section
flag `Steps`. `RoadEngineering` lets a stepped footway climb up to 60 % on
a constant slope; other footways keep the class limit. The mesh draws
treads and risers about every 17 cm of rise along the strip. Bikes are
banned on stairs, and the routing graph walks them at 0.5 m/s of climb.
Stairs are in the Roads tray with the footpaths, and the spline mode draws
them. Think of Lisbon's escadinhas, Valparaíso's cerros, Hong Kong's
ladder streets and the stepped lanes of Rio's hillsides.

**Built (#701, #702).** Stairs, freehand paths and plazas are in the game:
[ROADS.md](../ROADS.md), "Stairs" and "Free paths", and
[SURFACES.md](../SURFACES.md). Freehand paths have a tool of their own, not
the spline mode's (#1137); stairs are climbed at 0.3 m/s, as inside the
stations, not 0.5, and their flag is read from the preset, so the road's save
is unchanged; plazas are kinds of the surface layer, saved in
`surfaces.layer`, not entities in `roads.plazas`.

**Plazas.** A plaza tool draws a polygon corner by corner, as the solar
site is drawn, with up to 64 corners and 4 ha. It has a surface choice
from the walking strip's surfaces. It is stored as a `Plaza` entity
(polygon, surface, persistent id) in a new section, `roads.plazas`, and
placed through `BuildPlazaCommand` and `RemovePlazaCommand`. It is drawn
as a flat paved mesh (ear-clipped, Unity-free), graded to the ground like
a site. Routing (`RouteGraphBuilder`) adds walking links between every road
node on or inside its rim, at straight-line distance, so paths and streets
meeting a plaza connect across it. What it gives the city follows choice 6.
The tool sits in the Landscape category, next to the parks, as a tile with
the plaza picture.

**Costs.** A plaza with N rim nodes adds N² walking links, so cap it at 12
rim nodes. Stairs only add a preset and a flag. The cross-section save
gains one byte, which means a version bump of the segment section. Effort:
stairs M, plazas L.

### #1138 Dirt, gravel and setts for paths and cycle strips (S to M)

- **Walking strips** gain `Dirt` and **cycle strips** gain `Gravel`,
  `Dirt` and `Setts` (`LaneStripChoices.Surfaces`). Setts are for old
  towns such as Bruges, gravel for rural routes and rail trails from the
  Netherlands to Australia, and dirt for village paths in the Andes or the
  Sahel.
- **The real work is the look.** Raised strips draw their own surface
  (gravel, dirt, setts, calçada) at pavement height instead of always
  pavement grey. Footway presets get no kerb when every strip is a walking
  or cycle strip.
- **Junctions** take the walking surface by the rule #1128 added.
- **Map colour and lane editor pictograms** follow `SurfaceInfo`.
- **Rules.**
  - A new `SurfaceInfo.BikeSpeedFactor`: asphalt 1, pavers 0.95, setts
    0.8, gravel 0.75, dirt 0.65. It is used for `Biking` lanes in
    `TrafficNetworkAdapter`.
  - Upkeep and price are already per surface.
  - Wheelchairs, prams and mud are left out (see the end).
- **Presets.** "Trail" (`core.trail`, a 1.5 m dirt footpath) and "Gravel
  cycle route" (`core.gravel-cycle-route`, 3 m).
- **Console.** `road surface sidewalk dirt` and `road surface biking
  gravel`. Tests in `LaneStripChoicesTests`.
- **Effort.** S for the rules, M with the mesh.

### #696 Overhead and free-standing lines that follow roads (S to M)

**The player** draws a line as today. When the first click lands on a
road's verge, or within 6 m of its edge, the line follows that road on the
side the cursor is on. It stays with the road through junctions while the
cursor stays along it, and leaves it where the cursor leaves. A switch on
the options card, "Follow roads" (on by default), turns this off. The same
works in Brazil, the United States or Japan, where wooden poles line every
road.

**Underneath.** No new command. The tool builds a one-strand parallel
template on the fly (`StrandKind.Utility`, the line type) and sends
`BuildParallelCommand` with `AlongExisting`, the guide being the chain of
segments passed. The offset is the road's half-width minus 0.6 m where its
outer strip is a pavement, which puts the poles at the back of the
footway, and half-width plus 1.5 m otherwise. A buried line drawn freely
goes 1 m beyond the road's edge. The parallel tool's snapping and its rule
that a strand is all or nothing apply. Undo: the parallel command has none
today, and v1 leaves that as it is. Effort S to M.

**Built** (#696, wave 13): as above, with the verge path worked out in the tool
(`RoadChain`, `RoadVerge`) and sent as the guide of a strand at offset 0, so
that the line can also leave the road where the drag does. Undo takes the
whole line back, as it does a line drawn from point to point (#902). See
[PARALLEL.md](../PARALLEL.md), "Following a road".

**#704 Placement along curves** (wave 13): rows of props along a curve or a
road's kerb (ASSETS.md), and rows of service buildings by Shift-drag
([SERVICES.md](SERVICES.md)), on the same `RoadChain` and `AlongPath`.

### #697 Connect to the nearest network (M)

**The player** clicks "Connect" beside a missing network:
- on a never-connected building's card, or on the "Never connected" map
  mode's marker. There is one button per missing layer: power, water,
  sewer, and gas or fibre where the city has them;
- on a demand block;
- on a facility's needs checklist row that names a line (a wind turbine's
  array cable).

The price shows on mouse-over before the click.

**Underneath.** `ConnectToNetworkCommand(point, layer)` decides everything
when it applies:
- It finds the nearest segment, along the road graph from the building's
  front segment, whose cross-section carries that layer's distribution
  module, or that a drawn line of the layer runs within 80 m of. This is a
  Dijkstra bounded to 3 km, with ties broken by persistent id
  (`RoadNetworkEditor.OrderKey`).
- It lays the module along every segment of that path through the same
  per-segment code as #739.
- With no road path, it draws one straight line of the layer's default
  type to the nearest compatible point: an overhead low-voltage line for
  power, a buried main for water. A facility's needs always take this
  straight line, of the type its needs name.
- Undo goes through `NetworkEditUndo`, as "lines under a road" do.
- Cost: one bounded graph search per click.

Effort M.

### #739 Fill an area with mains (S to M)

**The player** takes a new "Fill an area" tile in the Utilities tray. It
uses the zoning shapes **rectangle** and **block fill**. Tiles toggle which
layers to lay: low-voltage cable, water main, sewer, storm drain, gas,
fibre. The streets that would change are outlined, the total is on the
card, and nothing is built until the click.

**Underneath.** `LayAreaUtilitiesCommand(selection, kinds[], ratings[])`
picks the segments at apply time, as `ZoneAreaCommand` does: roads with a
carriageway whose middle is inside, never track or footways, in
persistent-id order. It calls `UtilityEditor.SetRoadModule` for each.
Layers the ruleset gives the state are skipped, with the reason. A shared
`UtilityEditor.LayModules(segments, ...)` serves #697 too. Sewers keep
their fall rules as the road module does. One command changes many
cross-sections, so the lane network and the utility solve rebuild once.
The command is capped at `AreaSelection.MaxItems` (500) segments. Undo goes
through `NetworkEditUndo`. Effort S to M.

### #740 Service buildings that grow (M)

**The player** sees an "Extend" row on a service building's card, with the
type's extensions as pictures. The price, capacity and staff added are on
mouse-over. Clicking one takes the service tool in extension mode: the
ghost snaps to the building's sides and turns with it. Real towns do this
everywhere: portable classrooms at Australian and US schools, a new ward
block at a district hospital in India, a second wing on a Portuguese
centro de saúde.

**Underneath.**
- The service type gets an optional `extensions` list in its Lua, each
  entry with `id`, `asset`, `capacity`, `staff`, `upkeep`, `build_cost`
  and `max`.
- The building gets an `Extensions` buffer of extension id, local offset
  and yaw.
- `ExtendServiceBuildingCommand(buildingId, extensionId, offset, yaw)`
  needs `services.build`, is checked as placement is, and pays.
  `RemoveServiceExtensionCommand` takes one off.
- Capacity, staff and upkeep become `type + sum of extensions`, through one
  `ServiceBuildings.CapacityOf`. The six `t.Capacity` sites move to it, so
  `ServicePoint` gains a `Capacity`.
- Households keep the same building id, so pupils stay put.
- `ServiceBuildingSaveSection` bumps its version; an older save reads with
  no extensions.
- The first types to get extensions are the primary and secondary school,
  the clinic, the hospital and the fire station. Their annex models come
  from the asset generators, as the other service models do.

Costs are O(1) per building. Effort M, assets included.

### #688 Copy, paste and blueprints (L)

**Built (wave 12, #688).** The copy tool of the props menu is the selection:
a click takes what is in reach, a drag a rectangle (R turns it). Save,
share as text, paste from text and delete are buttons of the props menu's
blueprint row, and the blueprints are tiles in its tray, not a new tab
under More. M mirrors (KeyIds.PropMirror, as #706 had it), not X. Paste is
`PasteBlueprintCommand` with typed arrays of the ordinary commands, not a
`List<ISimCommand>`, so only those kinds can travel in it; one undo
(`UndoKind.Blueprint`). Not yet: red marks on the ghost, snapping ends to
roads, Ctrl+C and Ctrl+V, zoning and grown buildings (an M15 issue).

**The player** takes "Select area" in a new Blueprints tab under More. A
rectangle drag (turnable, as the area bulldoze) lights up what it takes.
The card offers copy (Ctrl+C), save as a blueprint, and bulldoze, which
hands over to the existing area bulldoze.

Ctrl+V or a blueprint tile picks up a ghost of the whole selection. R
turns it, X mirrors it, and its ends snap to roads. Items that would be
refused show red with the reason on mouse-over, and the total is on the
card. A click pastes.

Saved blueprints are tiles with a picture rendered from above when saved.
They go into the player's **My content** package (`blueprints/*.json`,
listed in `manifest.toml`), so they are shared by git like saved roads.
Packages can ship them, and they sit in the same tab with the custom mark.

**What a blueprint holds**:
- road-graph pieces whose curves lie wholly inside, with their full
  cross-section (`RoadPresetFile.Write` strings), vertical mode and shape;
- utility lines and facilities;
- service buildings by type and asset;
- props and trees.

Positions are kept relative to the selection's centre, and the file holds
at most 2000 items. Zoning, growable buildings, landmarks (`Unique`
assets) and transit lines are left out (see the end). Files from others
are read with the codec's limits and shown as text others wrote (UI.md).

**Paste** follows choice 3. The recommended form is one
`PasteBlueprintCommand` carrying the ordinary commands, turned and
mirrored, in a `List<ISimCommand>`, which the codec already sends.
- It applies them in order in one tick.
- Its `Validate` runs each inner command's `Validate`, and its
  `PermissionsIn` yields every inner command's permission.
- Refused items are skipped and listed.
- A mirrored cross-section uses `CrossSection.Mirrored` only when the
  traffic side requires it.
- One composite undo entry undoes the applied items in reverse.

**Costs.** Capture reads at most 2000 entities once. A paste costs what
the same builds by hand cost. Blueprint files are a few hundred kilobytes
at most. Effort L.

### #698 Forest painting (M)

**The player** chooses Brush in the prop tool's trees. `[` and `]` set the
radius (10 to 200 m). A stepper sets the density (50 to 800 trees a
hectare). The species mix is made by clicking several tree tiles in the
tray, each then carrying a small share marker. The mix is drawn from every
loaded tree package, so a US kit's trees or a future eucalyptus or teak
package mix in the same way. A right drag thins the area down to the
density, and with density 0 it clears it.

**Underneath.**
- `PaintTreesCommand(centre, radius, density, assetKeys[], weights[],
  seed, thin)`. Points come from a Unity-free jittered grid with a minimum
  trunk spacing (`TreeBrush`), seeded by the command's seed, so every
  machine and the preview place the same trees.
- Trees already in the circle count towards the density.
- `PropSiting` and water are skipped.
- Yaw is random, and size varies ±15 % through a scale byte added to
  `PlacedAsset`. That bumps `assets.placed` to v3.
- One dab is at most 2000 trees, and the tool sends a dab every half
  radius of movement.
- Undo is the props kind, already there.

**Costs.** This is the real work. `PlacedAssetPresenter` must move static
props into `ChunkedInstances` and rebuild only the chunks a version
touched. Otherwise a 30 000-tree wood costs a full rebuild per dab and
30 000 queued draws a frame. Save: 30 000 trees take about 650 KB before
deflate. Whether painted trees feed forestry follows choice 4. Effort M
with the chunking.

## Order and dependencies

- **Shared foundations.**
  - #697 and #739 share `UtilityEditor.LayModules`: #739 first.
  - #696 rests on the existing `BuildParallelCommand`.
  - #701's free paths rest on #1137.
  - #688's paste and #1137's spline both need a composite undo entry.
- **Within lanes.**
  - SPLINE: the fitting maths and tests, then the build command and save,
    then the tool, then reshaping, then freehand.
  - PATHS: #1138 (small, and it fixes the raised-strip look the paths
    need), then stairs, then plazas.
  - UTIL: #739, #697, #696, #740.
  - PLACE: prop chunking, then the brush, then blueprints.
- **Across lanes.**
  - Stairs and the new presets are presets, so SPLINE draws them with no
    code shared.
  - Blueprints copy splines as plain segments in v1. Copying spline
    membership comes after both lanes merge.
- **Two files.** `UndoKinds.cs` gets one registration line from SPLINE.
  Treat it like a csproj line: whichever lane merges second adds it. The
  translation template is regenerated once, at the merge.

## Proposed lanes

| Lane | Model | Issues | Owns |
|---|---|---|---|
| SPLINE | Opus | #1137, #701 (free-drawn paths) | `Presentation/Tools/RoadTool.cs`, new `RoadTool.Spline.cs`, `UI/Hud/Hud.Tools.cs`, `UI/Inspect/RoadInspector.cs`, new `Core/Roads/Splines/`, new `Commands/SplineCommands.cs`, new `Commands/UndoSpline.cs`, new `Simulation/Roads/RoadNetworkEditor.Splines.cs` and `SplineSaveSection.cs`, new `UI/Console/SplineConsole.cs`, `SplineTests` |
| PATHS | Opus | #701 (stairs, plazas), #1138 | `Core/Roads/Lanes/LaneStripChoices.cs`, `LaneTypes.cs`, `CrossSection.cs`, `TrafficNetworkAdapter.cs`, `Core/Roads/RoadEngineering.cs`, `RoadPresetFile.cs`, `Simulation/Roads/RoadNetworkEditor.cs` (the grade line only), `Presentation/Roads/RoadMeshBuilder*.cs`, `core.roads/roads/presets.toml`, `Core/Routing/RouteGraphBuilder.cs`, new `Core/Roads/Plazas/`, new plaza command, system, save, view, tool and `PlazaHud.cs` |
| UTIL | Sonnet | #696, #697, #739, #740 | `Presentation/Utilities/UtilityTool*.cs`, `Simulation/Utilities/UtilityEditor.cs`, `Commands/UtilityCommands.cs`, new `Commands/UtilityAreaCommands.cs`, `Commands/NetworkEditUndo.cs`, `UI/Hud/UtilityHud.cs`, `UI/Inspect/BuildingInspector.cs`, `NeedsChecklist.cs`, `ServiceBuildingInspector.cs`; `Simulation/Services/ServiceBuildings.cs`, the six `Core/Services` capacity sites, `Commands/ServiceCommands.cs`, `Presentation/Tools/ServiceTool.cs`, `ServicePlacement.cs`, `Presentation/Assets/ServiceBuildingPresenter.cs`, `UI/Hud/ServicesHud.cs`, `core.europe-services/services/*.lua`, its asset generator |
| PLACE | Opus | #688, #698 | `Presentation/Tools/PropTool.cs`, new `Commands/TreeBrushCommands.cs`, `Simulation/Assets/PlacedAssets.cs`, `Presentation/Assets/PlacedAssetPresenter.cs`, `UI/Hud/PropsHud.cs`, new `Core/Blueprints/`, new `Commands/BlueprintCommands.cs`, new `Presentation/Tools/BlueprintTool.cs`, new `UI/Hud/BlueprintHud.cs`, `Commands/BuildUndo.cs`, `UndoKinds.cs` (bar SPLINE's line), `Core/Keys/KeyIds.cs`, `PlayerContent` and the package reader's `blueprints` list |

Only PLACE adds key ids (Ctrl+C, Ctrl+V and the brush). The other lanes
use the options card and existing keys.

## Choices for the maintainer

1. **Editing a built spline (#1137).**
   - **(a) Reshape in place (recommended).** Segments move with the new
     shape. Roads meeting it keep their junctions, and their ends follow.
     Anything newly in the way refuses the edit; nothing is demolished.
     Trade-off: safe and keeps names, plots and modules, but some edits
     are refused.
   - **(b) Bulldoze and rebuild, charging the difference.** Trade-off:
     always possible, but buildings, junction settings and street names on
     it can be lost.
   - **(c) No editing in v1.** Trade-off: half the effort, but the issue's
     main promise waits.
2. **Transition curves (#1137).**
   - **(a) Clothoids on rural roads, trunk roads, motorways and all track;
     curvature-continuous splines elsewhere (recommended).** Trade-off:
     realistic where it matters, but more geometry.
   - **(b) Curvature-continuous splines only, clothoids later.** Trade-off:
     simpler, but rail and fast roads lack true transitions.
3. **How a paste is applied (#688).**
   - **(a) One command; refused items are skipped and listed; one undo
     (recommended).** Trade-off: a paste may land partly, but it is never
     blocked by one bad item.
   - **(b) All or nothing.** Trade-off: predictable, but large blueprints
     often fail whole.
   - **(c) The ordinary commands, one by one.** Trade-off: least code, but
     no single undo and they can interleave with a peer's commands.
4. **Do painted woods feed forestry (#698)?**
   - **(a) No: painted trees are props, and forestry stays on the plan's
     woods (recommended).** Trade-off: simple and keeps the stands model,
     but painted woods are scenery only.
   - **(b) Painting also gives the land to nature, as stands, and felling
     removes and replants the painted trees.** Trade-off: one forest you
     see and harvest, but it ties props to stands (M to L more).
5. **How a service building grows (#740).**
   - **(a) Extension wings placed against it, up to a few per type
     (recommended).** Trade-off: visible and flexible, but each type needs
     annex models.
   - **(b) Levels: the building swaps to a bigger model in place.**
     Trade-off: tidy, but it needs larger assets per type and free ground
     around.
   - **(c) Capacity steps with no new model.** Trade-off: cheapest, but
     nothing changes on screen.
6. **What a drawn plaza does (#701).**
   - **(a) Paved public space: walkers cross it, plus a small leisure
     effect by area, as a park (recommended).** Trade-off: it matters to
     the city, but routing and services each gain a hook.
   - **(b) Surface only (decoration).** Trade-off: S effort, but people
     walk round it.
   - **(c) Walkers cross it with no leisure effect.** Trade-off: the
     middle way.

**Decided without asking:**
- #696 is built on the parallel command.
- #697 falls back to a straight line where no road leads.
- #739 uses the rectangle and block-fill shapes.
- #1138's per-mode bike factor and the raised strips drawn in their
  surface.
- Blueprints live in My content.
- The brush's seed is in the command.

## Left out

- **OpenStreetMap ways imported as splines** (#1137's import item, #1098).
  Move to M15, after splines exist. The import lane owns
  `OsmStreetNetwork*` and must not share files with SPLINE now. A cheap
  later step is to tag each way's segments as one spline.
- **Editing utility-line splines, and canals as splines.** Canals are
  waterworks with their own command. Later.
- **Zoning, growable buildings, landmarks and transit lines in
  blueprints.** Zoning cells sit on the map grid and do not turn freely;
  the others belong to their own owners. M15.
- **Wheelchair and pram accessibility on dirt, gravel and stairs, and mud
  after rain** (#1138). The game has no mobility model on paths. This
  belongs with an accessibility issue, M15.
- **Painted trees that age and grow**, and seasonal looks for them. Props
  do not age (FORESTRY.md "Not yet").
- **Undo for the parallel command and #696.** The parallel tool has none
  today; add it with the composite undo once PLACE lands.
- **Decorations on plazas** (M15; painted decals came with #702). So are
  escalators and lifts for stairs.

## Decided (maintainer, 15 December 2026)

These answers settle the choices above; where they differ from a recommendation, they win.

- #1137: a built spline is reshaped in place; refused if something is in the way.
- #1137: clothoids on fast roads and all track.
- #688: a paste is one command; refused items are skipped and shown; one undo.
- #698: painted woods are also harvestable forest (not the recommendation).
- #740: service buildings grow by extension wings.
- #701: a plaza is walkable and adds a little leisure.
