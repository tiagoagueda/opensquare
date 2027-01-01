# Roads and lanes

How roads are built, what a road's cross-section is, and the lane network
that traffic and pathfinding read. The design is in
[design/NETWORKS.md](design/NETWORKS.md); this file says how the code does it.

The lane, turn and junction-geometry model is ported from
[A/B Street](https://github.com/a-b-street/abstreet) and
[osm2streets](https://github.com/a-b-street/osm2streets) (Apache-2.0, see
`Assets/ThirdParty/ABStreet/NOTICE.txt`). Each ported file says what it came
from and what changed.

## Layers

```
Road graph (ECS)      RoadNode, RoadSegment, NodeSegment          Core/Roads, Simulation/Roads/RoadNetworkEditor
  + cross-section     RoadCrossSectionInfo, SegmentLane,          Core/Roads/SegmentCrossSection.cs
                      SegmentUndergroundModule (utilities read it)
  + junction shape    JunctionOutline, segment trims              Core/Roads/Lanes/IntersectionGeometry.cs
        |
        |  rebuilt whenever RoadNetwork.Version changes (LaneNetworkSystem, start of the tick)
        v
Lane network          LaneNetwork: lanes, turns, conflicts,       Core/Roads/Lanes/LaneNetwork*.cs
                      movements, junction control, signal stages
        |
        v
Traffic, pathfinding  read only; never change roads or lanes
```

The lane network is plain C#: `LaneNetworkBuilder.Build(NetworkInput)` takes
lists of segments and nodes, so it is built and tested without ECS. The ECS
side only reads the road entities into a `NetworkInput`
(`LaneNetworkSystem.ReadInput`).

## Cross-sections

A road is a list of strips from its left edge to its right edge, looking from
the segment's Start to its End, as in osm2streets: `LaneSpec` (type, direction,
width in metres, surface, turn markings). The centre line is the middle of the
total width. Utility lines (`UndergroundModule`, owned by the utilities code)
sit on the same axis, positive to the right, with a depth.

| Lane type | For |
| --- | --- |
| Driving | General traffic: cars, vans, lorries, buses, bikes |
| Parking | Kerbside parking |
| Sidewalk | People walking, both ways |
| Shoulder | Paved edge; walkable |
| Biking | Cycle lane |
| Bus | Buses and taxis |
| SharedLeftTurn | Middle turning lane |
| Construction | Closed for works |
| Buffer, Median, Planting | Kerbs, raised medians, tree verges |
| LightRail | Tram track in the road |

Surfaces: asphalt, concrete, setts, calçada, gravel, dirt, pavers, grass, ballast.
`SurfaceInfo.Of` gives speed factor, dry and wet grip, noise, wear, build and
upkeep cost per square metre.

Carriageways, shoulders and other low strips are drawn in their surface's
colour: asphalt dark grey, concrete a pale cool grey, lighter
than the warm pavement grey behind the kerbs, setts a warm grey-brown laid as
stones (#592: rows of setts about 27 by
20 cm across the road in a running bond, each a little lighter or darker, with
darker joints; `SettsPattern`, a tile laid along each road), block pavers a
warmer grey laid as 20 by 10 cm blocks in a running bond with thin joints,
calçada pale limestone cubes about 5 cm across, each a little out of line,
with a wave of dark basalt cubes through them (#1134; `PavingPatterns`, tiles
made in code like the setts'), gravel and dirt in
their tones, grass and ballast as before (`RoadMeshBuilder.SurfaceSubMesh`, one
submesh and material each).
Raised strips behind kerbs (sidewalks, verges, medians) stay pavement grey,
except a walking strip of gravel or dirt, which shows its own surface so a
footpath reads as a trail (#1138; `RoadMeshBuilder.StripSubMesh`), and a
strip between two tram tracks, which lies low as part of the track's bed, in
the corridor's surface. A pavement can be pavers, calçada, concrete, asphalt,
setts, gravel or dirt; a cycle lane asphalt, concrete, pavers, setts, gravel or
dirt (#1138). Gravel and dirt slow cycling as they slow driving
(`SurfaceInfo.SpeedFactor`: 0.60 and 0.45 of the limit) and cost less to lay. A

**Trails, gravel routes and mud (#1138).** Two presets take the new surfaces:
the *Trail* (`core.trail`, a 2.4 m dirt footpath, 5 km/h) and the *Gravel cycle
route* (`core.gravel-route`, a two-way gravel cycle track, 3 m, 25 km/h). Dirt
and gravel lanes turn to mud in the rain (`RoadMud`, `Core/Sky/RoadMud.cs`,
pure, tested in plain .NET): the weather's ground wetness above 0.2 makes mud,
at its worst from 0.8, none while the air is below freezing. In full mud cars,
buses, cycles and people on foot keep half their speed on dirt, and gravel
takes a quarter of that loss; trams and trains are not slowed. Nothing is
stored: the level comes from the saved weather each tick
(`TrafficNetwork.SetMudLevel`, `MudSpeedOf`, folded into `SnowSpeedOf`), so
nothing is added to the save and every machine agrees. People on foot are also
a little slower on dry dirt (0.8) and gravel (0.9), and a walking strip of dirt
or gravel is not step-free for wheelchairs and prams (`RoadMud.StepFree`): the
lane editor's mouse-over on those surfaces for a pavement or cycle lane says
so, and says it turns to mud (`LaneStripChoices.SurfaceHint`). No simulated
person uses a wheelchair or pram yet, so step-free is a rule and a hint for
now. Mud is drawn too: `RoadMeshPresenter.TintMud` darkens the dirt and gravel materials with the mud level (dirt to 0.6 of its colour in full mud, gravel to 0.9), so every dirt or gravel carriageway, path and junction plate goes dark and wet together, and dries with the ground; snow lies on the dry colours.


junction's plate takes the best-made surface of the roads meeting there
(asphalt, then concrete, pavers, setts, calçada, gravel, dirt), so a gravel lane joining an
asphalt road meets an asphalt junction; where only gravel roads meet, it is
gravel. Snow whitens a carriageway in its own surface's colour (see
[SKY.md](SKY.md), "Snow on the roads"). The developer switch `-ossurfacedemo`
(with `-osdemo`) lays a street of each surface with its own junction plate,
to look at them in a player build; they have not yet been checked by eye
there (issue #589).

**Stairs (#701).** The *Stairs* preset (`core.steps`, 2.4 m of setts, footway)
is a path laid as steps (`CrossSection.Steps`, the preset key `steps`; not
saved with the road, read from its preset). It may climb 60 % where a footpath
keeps to its class's limit (`StairRules.MaxGrade`), and is drawn as level
treads and 17 cm risers from the ground (or the deck's) heights, with walls at
the sides (`RoadMeshBuilder.Stairs.cs`). People gain 0.3 m of height a second,
as on the stairs inside stations, so a flight 20 m high takes about 67 s
(`NetLane.StairPace`, from the road's own saved curve, so every machine agrees);
only walking lanes exist, so nothing else takes them. Given a lane for vehicles
it is an ordinary street again (`CrossSection.IsStairs`). Not yet: handrails,
OpenStreetMap's `highway=steps` imported as stairs, a price of their own beyond
the paving's.

**Free paths (#701).** The *Path drawn freehand* tool (Landscape, "Plazas, paths
and paint", and beside the streets) draws a footpath, trail, cycle
route, shared path or stairs with the pointer held down. The stroke is evened
out and turned into smooth pieces of 16 to 60 m that share their direction at
each join (`FreePaths`, plain .NET); a release builds them all with one
`BuildFreePathCommand`, each priced and joined to the streets it meets like a
road drawn by hand, and one undo takes them back. A stroke is at most 1 km.
Where the stroke crosses water, or a railway, motorway or other road it cannot meet
on the level, the path goes over it on a bridge (#1765, `FreePathOver`,
`RoadNetworkEditor.PlanFreePath`): it leaves the ground as late as a path on a
bridge may climb (`path_max_grade`; steps as steep as steps go), crosses on one
level piece with the clearance of any bridge, and comes down as soon; crossings
too close to come down between are passed over together. Between banks higher
than that it crosses from rim to rim instead of going down through them. With a
design that opens for ships it stays low over their channel, with the headroom of
a closed bridge. A motorway or expressway it
could meet on the level is passed over too where there is room. The menu's first
button takes it over every road and railway it crosses; footpaths it still meets. A ramp's
bank stops at the bridge's abutment (`RoadShape.BridgeAtStart`, `RoadGrading.StopAtBridges`), so
none of it runs out over what is crossed. The
bridge rows are those of the roads. Refused, with the metres missing, where there is no room for a
ramp.

**A bridge in place of a level crossing (#1765).** The card of a junction where one path
crosses a road, tram track or railway on the level offers a bridge instead
(`CrossingBridgeRow`, `BuildCrossingBridgeCommand`,
`RoadNetworkEditor.PlanCrossingBridge`): with ramps, for cycles too; with
stairs, not for a cycle path; or with stairs and a street lift at each end, the
cheapest type of that year that reaches ([TRANSIT.md](TRANSIT.md), "Street lifts"). Pictures only,
the design, spans, length and price on mouse-over, or why not; the bridge's
design is picked under them. The path itself is raised, up to 200 m to
each side of the crossing as its grade asks, over a second crossing within 40 m
too; the old path between is taken away for nothing, what it crossed is one road
or track again, and people and cycles go over the bridge. Refused where a ramp has no
room before the next junction, or the path turns more than 60 degrees at
the crossing. The pipes and cables under the stretch that goes are laid along the ramps or
stairs and the bridge (`CarryLines`, `BoreLines.Carrying`), and are in the price; as on any bridge no
building beside it is supplied from them. Refused where the bridge cannot carry one,
where one belongs to the state (as the bulldozer refuses it), or where one joins a line under
what the path crosses, which it would be cut from. Stairs stand between retaining walls, not on a
bank, which would bury the foot of the lift beside them. The price shown is the paving, the bridge, walls,
lifts and earthworks; as for any road the earthworks are charged with the city's other
ones (`construction:ground`), a moment after the rest. There is no undo; the bridge and the lifts are removed like any others.

**Presets** (`RoadPresets`) are written for right-hand traffic and mirrored for
left-hand traffic (`CrossSection.Mirrored`, strip order reversed); which side
that is may differ from place to place ("Sides by place" below). Built in:
local street (12 m, the original road), local street with parking, one-way
street, collector, avenue, rural road, country lane, motorway, pedestrian
street, narrow street (9 m, setts, 30 km/h), serviced street (local street
with water, sewer, storm drain, low voltage and fibre under it), wide street
(2+2 with parking), tram street (collector with tram tracks and catenary),
avenue with tram (`core.tram-avenue`, 26.6 m: two lanes each way with the
trams' own two tracks down the middle, kerbed off by 0.6 m buffers, under
tram wire; a road like any other, also the Erasmusbrug's deck), trolleybus avenue (bus lanes and overhead wires), avenue with
a median busway (`core.brt-avenue`), busway (`core.busway`, 8 m: a road for buses alone, one concrete lane each way at 70 km/h),
busway with passing lanes (`core.busway-passing`, 22 m, 50 km/h: a platform each side and two lanes each way, so that buses pass
those standing at a stop; #1763), trunk road (90 km/h, wide
shoulders), expressway (dual, 100 km/h), gravel road, unpaved track,
cycle track (3 m, two ways), footpath (2.4 m, gravel) and shared path
(`core.shared-path`, 5 m, paved: a 2 m walk beside a two-way cycle lane, for
people walking and cycling; also the Alamillo's spine walk).
They are data in the package `core.roads` (`roads/presets.toml`), loaded with
every package's presets when a game starts (`RoadPresetLoader`); the same
presets stay built in (`RoadPresets.BuiltIn`) for tests and an empty content
folder. Mods add or replace presets the same way: the format is in
[MODDING.md](MODDING.md), "Road and rail presets". To lay several roads,
tracks, lines and rows of trees side by side along one path, see the parallel
tool in [PARALLEL.md](PARALLEL.md).

Road classes, from smallest: footway, local, collector, arterial, rural,
trunk, motorway. A ruleset road class names one with `game_class` (`trunk` for
national roads). In normal play the state builds trunk roads and motorways;
the municipality builds the rest (ownership is not enforced yet).

**Composing** (`CrossSectionEdits`): every edit returns a new cross-section.
Whole-road edits: `WithSidewalks`, `WithParking`, `WithBikeLanes`,
`WithMedian`, `Narrow`, `SetSurface(type, surface)`, `WithSpeedLimit`,
`WithModule(kind, on, rating)`. Single-lane edits, as A/B Street's lane
editor: `AddLane`, `RemoveLane`, `SetLaneType` (the new kind's usual width,
a surface that suits it, a direction only when it runs one way),
`SetDirection`, `SetWidth`, `SetSurface(index, surface)`, `SetTurns`,
`ToggleTurn`, `InsertLane(index, type)` (usual width, running with the
traffic beside it), `MoveLane(index, by)` and `Tidy()` (takes down wires with
nothing under them, pulls utility lines back inside a narrowed road). Also `WithBusLanes(side, on)`
(converts the kerbmost general lane when there are two or more that way,
else adds one), `WithSidewalkWidth(m)`, `WithTramTracks(on, surface)` (track in
the middle, in setts unless another surface is given, catenary added),
`WithTramSurface(surface)` and `WithOverhead(wires, on)`.

**The tram corridor's surface** (#1134). A street's tram corridor is the run
of strips from its first tram track to its last: both tracks and any median,
planting or buffer between them (`CrossSectionEdits.TramCorridor`). Buffers
outside the outer tracks are not part of it, and where traffic lanes run
between two tracks each track is its own. One choice paves it all:
grass, setts, asphalt, concrete, block pavers, calçada or ballast
(`LaneStripChoices.TramSurfaces`, `WithTramSurface`). It is offered:

- in the Roads menu, a row of seven pictures shown when the road in hand has
  tram tracks (names on mouse-over), beside the tram gauge;
- in the lane editor, above the strips, for new roads and on a built road's
  **Lanes** page, where **This stretch** or **Whole street** and the rebuild
  price apply as for any change (`SetCrossSectionCommand`);
- for one track at a time, a tram strip's own surface row offers the same
  seven;
- on the console, `road tram grass` (or another surface).

Tram tracks added as a supplement are laid in the surface last chosen in the
Roads menu (setts until one is). The rails lie flush in setts, asphalt,
concrete, pavers and calçada, show their heads 5 cm above grass, and stand on
sleepers in ballast (`RoadMeshBuilder.RailBedOf`). The price and upkeep follow
the surface per square metre (`SurfaceInfo`, as for every strip): grass is the
cheapest to lay, setts the dearest. Where a tram turn crosses a junction whose
plate is of another surface, a band of the corridor's surface as wide as the
track's bed runs under its rails (`RoadMeshBuilder.AddTramBand`); where roads
cross the tracks, grass and ballast stop at the junction and the road's
surface carries on, so cars can cross. Only trams use tram track: buses
sharing it on a hard surface is not modelled yet. Nothing new is saved: the
surface is each strip's own.

**Lane editor** (issue #159, `UI/Hud/LaneEditorHud.cs`): the lane
pictogram in the roads menu's street row opens a frame in the Selected slot
with the chosen road (`RoadTool.Section`) as a lane strip, every strip left to right looking the
way the road is drawn, as wide as it is, with its pictogram, direction arrow
and width. Click a strip to retype it, turn it round, narrow or widen it
(0.25 m steps, from the type's minimum to three times its usual width), repave
it, mark its turns, lay two-way tram track as a gauntlet (#1280), move it, add a strip like it beside it or remove it. What
is offered for each type is `LaneStripChoices` (Core, plain .NET; roadworks
and railway track are not offered). On a separate path (a cross-section of
class `Footway`: a cycle track, footpath, shared path, trail, pedestrian
street or stairs) only strips for walking and cycling, trees and buffers are
offered (#1759, `LaneStripChoices.PaletteFor`, `PathRefusal`), and a rebuild
that would give a path a strip for vehicles, parking, turning, a median or a
shoulder is refused for every caller ("A path is for walking and cycling. To
make it a street, upgrade it with the road tool."); what a path has already
(a tram track through a pedestrian street) it keeps, no more of it. The road
tool's upgrade over a path makes it a street: it sends the street's whole
cross-section, class included, so the price, upkeep, speed and priority are
the street's. In a tunnel that stands, lanes that need wider bores are tunnel
works, shown under the price (#1758, docs/TUNNELS.md "Lanes in a tunnel that
stands"). Every change goes through
`CrossSectionEdits`, is tidied, and is taken only when the road stays valid.
Like the rest of the roads menu it edits the road the tool builds: new roads
get it, and the upgrade tool (U) rebuilds a built road with it through
`SetCrossSectionCommand`, so the permission (`roads.build`, the state's office
for state roads), the price of what grows and phased roadworks apply as for
any rebuild. The frame's pick button, or Ctrl+click with the upgrade tool,
takes a built road's lanes to start from (`RoadTool.PickingLanes`,
`RoadTool.LanesPicked`); another button goes back to the preset. With the
upgrade tool, dragging rebuilds each road the cursor passes over once (a
stretch), and Shift+click rebuilds every stretch of the street built like
the one clicked (#412).

A built road's lanes are changed in place on its card's **Lanes** page
(issues #483, #733; the card's Edit opens it): the same editor on a draft of
the road's own lanes (`LaneDraft`, Core). Nothing changes on the map until
the rebuild button, which carries the price (`RoadCosts.Upgrade`, what the
owner pays; widening grades the ground beside it at a price of its own) and
sends `SetCrossSectionCommand` at the road's middle, with its permission,
refusals and phased roadworks. Another button goes back to the road as
built, one takes the draft to the upgrade tool for other roads. Rebuilt by
anyone, the road's draft follows it unless the player has changed it. Where
the street has more stretches built like this one, **This stretch** and
**Whole street** choose what the rebuild takes (#412,
`RoadTool.StreetPieces`): the whole street is priced for its length and sent
as one work (`RebuildStreetCommand`, a `SetCrossSectionCommand` for each
stretch), so the wood all of it fells counts together for the state's permit
(#1823, [design/FORESTRY.md](design/FORESTRY.md) "Building in the woods").
Railways and tram tracks keep the upgrade tool. For later
tools: `LaneEditorHud.RegisterSection` adds a block under the selected
strip's rows (it gets the road, the selected strip and an `Edit` that
applies a change the same way), and `LaneStrip.Build` draws any road's lanes
(a junction's arms, for the lane connector and turn bans).

**Supplements** (`RoadSupplements`) are the named extras the HUD and console
toggle on any road: under the road water main (150 mm), gas main (110 mm),
fibre, low voltage (400 V), medium voltage (15 kV), sewer (300 mm), storm drain
(400 mm) and district heating (200 mm), at their own depth and offset; on it
kerb parking, cycle lanes, bus lanes, wide (4.5 m) or narrow (1.5 m)
pavements, trees, tram tracks and trolleybus wires. `RoadSupplements.Apply`,
`Toggle`, `Has`, `Of(section)`; tram tracks take the corridor's surface
(`Apply(section, TramTracks, on, surface)`, #1134).

**Kerbside parking** (`CrossSection.Kerb`, `KerbParking` in Core/Transport)
applies to every parking strip of a road, unless each kerb has its own (#585,
below): bays parallel (2.2 m strip, 5.5 m
per car), angled at 45° (4.8 m strip, 3.5 m per car) or perpendicular (5 m
strip, 2.5 m per car), and bays reserved per 100 m of kerb for disabled
drivers (longer or wider bays), charging, loading (10 m parallel), taxis,
police, ambulances and motorcycles (#935, a metre of kerb each). Reserved bays come first along each kerb (at least one
when set; the least needed dropped first on a short kerb), general bays after;
private cars only use general bays, motorcycles also their own. `KerbParkingChoices` is the HUD and
console's API.

Each kerb can have its own layout (#585): in the lane editor, select a
parking strip and the row under it lays out, reserves and equips that kerb
only (its strips deepen or narrow to fit, the other kerb's stay); one button
gives the other kerb the same again. The roads menu's parking buttons set
both kerbs. The model keeps the right kerb's layout in `CrossSection.Kerb`
and, when they differ, the left kerb's in `LeftKerb` with `KerbPerSide`
(left and right of the middle, looking the way the road is drawn);
`KerbOf(strip)` gives a strip's, which is what its parking lane, its bays,
its chargers and its price follow. Mirrored or reversed, the two kerbs swap.

**A road saved to My content** (#585, M13; `RoadPresetExport`,
`PlayerContent`): the lane editor's save button puts the road, new or
built, into the player's own package, *My content* (`player.<your-name>.my-content` in
the content folder), a git repository where each road saved is a commit
([MODDING.md](MODDING.md), "Your own content"). The road joins the Roads
menu at once, among the presets with the custom mark, and is copied as a
preset file too. Its id is `player.` and the road's name; a name the
package has already gets a number ("Avenue 2"), and the same road saved
again is not added twice. The road keeps the strips, turn markings, both kerbs, class, speed, tram
gauge and wires; the lines under it become the supplements that lay them,
and walls on both edges the `noise-walls` supplement. Lane-change bans, a
wall on one edge only and lamps turned off are left out: the format has no
key for them. Cars parked at the kerb and in surface car parks are drawn
as the catalog's car models (the traffic's, `TrafficPresenter.ModelsFor`),
one picked for each bay of each place so it keeps its look; a box stands in
while none is loaded (`TransportView`).

**Chargers** at charging bays (`ChargerKind`, `Chargers`): AC 7.4 kW (stays
up to 12 h), AC 22 kW (4 h; cars draw 11 kW), DC 50 kW (1 h) and DC 150 kW
(30 min), giving about 40, 60, 280 and 670 km of range an hour at 0.18 kWh/km.
Each road's chargers are one power consumer on the road's own low-voltage
cable (DC 150 kW needs medium voltage), drawing their average load, shed first;
without the cable they have no power (`UtilityStatus.Chargers`,
`ChargerPower`). While cars are simulated, the load is what the plugged-in
cars draw now (`ChargingGrid`, refreshed at every solve); otherwise each
charger's average over a day.

### Electric cars

Electric cars (`EvFleet`, `EvCar`, `EvBattery` in Core/Transport) keep their
battery from one trip to the next, in whole watt-hours so every machine gets
the same result. A car is drawn from the vehicle packs' battery cars (usable
capacity and Wh/km from `primary_per_km` and `primary_range_km`; the base
estate is 75.6 kWh at 180 Wh/km, 420 km). The share of private cars that are
electric, and of those with a wallbox at home or a charger at work, come from
the ruleset (`ev_share`, `home_charger_share`, `work_charger_share`).

- **Driving** drains the battery by the route's length (`ParkingTraffic`).
  Before a trip the driver checks the charge left after it (the crow-fly
  distance times 1.3): under 50 % they plug in at a free, powered kerb charger
  within 400 m of where they go instead of an ordinary bay; under 20 % they
  walk up to 1 km from one. When nothing is free they park as usual and the
  miss is counted (`EvStats.NoFreeCharger`, unmet demand).
- **Too far for the battery**: the car stops at a charger on the way (within
  reach of where it is, the one that adds least to the trip, DC preferred),
  charges and carries on. With no charger in reach it drives anyway and runs
  flat where the battery ends; a recovery truck takes it away after 90 minutes
  and it comes back with 30 %.
- **Dwell by charger**: a car at its destination stays for the errand, a stop
  on the way until 80 % on DC or 90 % on AC (plus 5 minutes), never longer
  than the bay allows (12 h, 4 h, 1 h, 30 min). AC charges at the car's draw
  (7.4 or 11 kW) to full; DC at 50 or 120 kW to 80 %, half that to 90 %, a
  quarter above.
- **Home and work**: a car with a wallbox charges at 7.4 kW to 90 % for the
  time it stood idle (at least 30 minutes); one with a charger at work charges
  the same way during stays of 3 hours or more. In a city with no kerb chargers
  at all, cars without a wallbox charge outside it after 8 hours idle.
- **Fees and load**: kerb charging is paid per kWh (`charging_fee_per_kwh` on
  AC, `fast_charging_fee_per_kwh` on DC) into `fee:charging`, not per hour.
  While plugged in a car adds its draw to its parking lane's load
  (`ChargingGrid`), which the next power solve puts on the road's cable. A
  charger that loses power gives nothing to the cars plugged in.

Only the stand-in random trips of the console (`traffic trips`) use the chargers
so far, a share of them electric, and the fleet is as large as the most electric
cars out at once. Households drive their own cars, but those have no battery of
their own to follow: a household only knows how many of its cars are electric
(`Household.ElectricCars`, for its bills and its choice of travel), they park in
general bays only (`ParkingPlace.Takes`), and they never take a charging bay. So no
energy is sold to residents at a kerb charger and `fee:charging` is owed nothing
(checked for #1785). For that, each electric car has to become an `EvCar`. `parking ev` shows the figures.
Electric cars are drawn as battery-car models. The fleet, every battery's
charge and the cars on charge are saved with the traffic (`traffic.agents`).

**Third rail** (`OverheadWires.ThirdRail`, #1150): `ThirdRailPresenter` draws a
conductor rail beside one running rail of each track on insulators every 3 m,
its top 76 mm above the running rails (top contact), with a cover board over
its outer side on small brackets. It lies on the side away from the next
track; a single or middle track takes the right of the way the line runs east
(then north), so a line does not swap sides at every node. It stops 12 m short
of every junction node, on each side, where a switch's blades and frog would
foul the shoe (more for a long switch: 45 % of its length each side, at least 6 m),
and its end there is bent down 75 mm over 1.8 m, a ramp that lifts the shoe on
and off. A jumper cable lies on the ballast from each ramped end to the node, so
the current passes the switch beneath the track. Both halves of a gap together
stay under 30 m, the shoe spread of the shortest train (`ThirdRailLayout`); the
track tool warns when a junction on third-rail track would leave a longer gap
(a long high-speed switch). Open third-rail track is fenced each side, just
inside the section's edge, short of junction nodes; none in a tunnel or on a
viaduct, whose walls and parapets do that. Level crossings are refused on
third-rail track. A footpath may cross it on the level only where the
region's rules allow it (`foot_crossings` in the kind's `rail` table, off by
default, as on Britain's third-rail lines; never on metro or other kinds with
no level crossings); there the conductor rail stops 1.5 m short of the path
on each side, ramped, with a jumper beneath it. A **fourth rail**, the return rail of four-rail systems such
as the London Underground's, lies on insulators midway between the running
rails of each track, its top 38 mm above theirs, with no cover board; it is
gapped and ramped at junctions as the conductor rail is. It is a choice on the
track (`CrossSection.ReturnRail`, `RailCrossSection.ReturnRail`), off by
default: a ruleset turns it on for a kind's third-rail presets (`return_rail`
in the kind's `rail` table, docs/RULESETS.md), and the lane editor has a switch
for it on third-rail track.

**Which side the conductor rail lies** (#1177): outer, away from the next track, unless a ruleset says
otherwise for a kind (`third_rail_side` in its `rail` table: `outer`, `inner`, `left`, `right`
or `away-from-platform`, docs/RULESETS.md). The inner side needs room for both rails and their
clearances (`ThirdRailLayout.InnerFits`); on tracks too close together it is drawn outer.

**The conductor rail per stretch** (#1177): the player chooses its side and the shoes' contact for
each stretch of third-rail track, in the Tracks menu's rail picker (two rows of pictograms beside
the electrification and power system, shown while third-rail track is in hand) for track about to
be laid, and in the lane editor for track already built, which takes the change in place like any
other change of cross-section. The choice is kept on the cross-section
(`CrossSection.ThirdRailSideChoice`, `ThirdRailContactChoice`, through `ThirdRailChoices`) as 0 for
the kind's rules, else the choice, and saved by core.junctions (version 15); an older save, and
every stretch nobody chose for, follows its kind's rules (`third_rail_side`, `third_rail_contact`),
outer and top by default. The inner side is refused, greyed with the reason on mouse-over, where
the tracks are too close for it with the chosen contact. Left and right are of the way the track
was drawn, and swap when a stretch is turned round. **Away from the platform** moves the rail, along
each platform beside its track and 10 m past its ends (`ThirdRailLayout.AwayFromPlatforms`, from the
platform sections stations lay), to the side opposite the platform, through a ramped gap of about
5 m at each change; elsewhere it lies outer, and where platforms flank a track on both sides it
stays where it was. Where a line runs straight on from one stretch into another whose rail lies on
another side or has another contact, the rail stops in the same short ramped gap at the joint
(`ThirdRailChoices.ChangesAt`); at a switch it changes sides through the junction's own gap.
**Contact** sets the rail's clearance (`ThirdRailLayout.RailOffset`) and its cover
(`ThirdRailLayout.CoverFor`): top contact a board held over the rail on brackets, reaching past
its outer side; side contact a board lying on the rail's top, the shoe pressing on its track
side; bottom contact the rail hung higher (0.2 m over the running rails) under a hood over its
top and down its outer side, on brackets from that side. The fence and the rule against level
crossings are the same for every side and contact.
The junction test grid shows each side and contact (`thirdrail@<kind>`, see "The junction test
grid"); on 21 December 2026 the double-track 750 V metro, 2 arms every 30° and 3 arms every 60°:
outer lies outside both tracks, inner between them, left and right on the same side of each track
(between the tracks on one, outside on the other), and inner with side contact is refused on that
kind's track spacing and lies outer, as the picker refuses it. Only the straight and 150° cells
are built: the sharper bends have no room on 120 m arms (`TrackBend`).

**Overhead wires** (`CrossSection.Overhead`, flags): trolleybus wires over
driving or bus lanes, tram catenary over tram track. They are saved with the
road and survive mirroring and reversing. Trams and trolleybuses do not run yet.
`OverheadWirePresenter` draws them: a pair of masts on the pavements about
every 30 m with a span wire across at 7 m (the `core.europe-catenary` span pole, or plain boxes without the pack; a street with one trolleybus wire pair only, one way, hangs it from bracket poles at that kerb instead, #436), a tram contact wire over each
tram track at 6 m, zigzagging 0.2 m either side of the track's centre from
mast to mast so it wears the pantograph's carbon strip evenly (drawn two and a
half times as wide, with a short registration arm at each support, so the
zigzag can be seen; it alternates at every support of a whole line, across
joints, bends and tension lengths, #1143), and twin trolleybus wires 0.6 m apart over the kerbside
lane each way at 5.8 m. The wires sag between masts (`OverheadSpans`, the
same rule as power lines), and where the street rises under a span so the
wire would come nearer than 5.5 m to the carriageway, another mast pair goes
up where it comes closest. The masts are spaced along the whole line, not
segment by segment (#837): where two segments of a street or railway with the
same wires simply meet, the wires run straight on across the joint, with no
mast pair of its own there; a junction, an end, or a change of wires (tracks,
electrification, the street's lanes) ends the line with masts of its own.
Where a line bends through a junction its wires follow the track's or lane's
turn, not the straight line between the arms (#1135), and on any curve
pull-offs go in wherever a straight wire would stray more than 0.5 m from
the track or lane below it (0.7 m on a railway: the pantograph's sweep;
`ContactWireLine`); in a junction they hang from a pole on the outside of
the bend, beyond the carriageway. Through a junction of tram or railway
track a wire hangs over every way the track goes, as the lanes turn
(#1136, #1149): the main line's wire runs on over the switches and the
branch's starts over them, each pulled off from poles at the junction's
corners, with a frog where two wires part or meet, a crossing piece where
two cross and a neutral section where the power system changes. A railway
line that runs into a junction anchors its wires (tension masts) a span
back from it, not over the switches. Trolleybus pairs through a junction
hang from the corner poles the same way.
A railway's masts stand about 55 m apart (#989), as on real lines, so its
contact wire zigzags 0.3 m either side at that pace, not a street's; where
a line's curves would carry the wire more than 0.4 m off the track between
two masts, the whole line's masts come nearer, in 5 m steps down to 30 m.
At a railway switch the branch's wire is crossed or tangential by the speed
the branch is taken at (#1149): up to 80 km/h it starts on the far side of
the main wire and crosses it as the tracks part, clamped there; faster, it
starts beside the main wire on the branch's side, 0.3 m above it, and never
crosses it. The branch's wire has a section insulator where its track lies
2 m from the main one (a neutral section instead where the power changes).
At a level crossing the railway's masts stand 1 m clear of the road and its
pavements, the wires spanning the crossing; no pole goes up there for a
pull-off (#1141). Wires hang only over track that is drawn: a piece its
junctions trim away (two junctions close together at a narrow angle) gets
none, and the line ends at a tension mast where its track ends (#1119).
Power lines follow the same rule with their own
clearance by voltage (5.5 m low, 6 m medium, 7 m from 60 kV) and sag
(slacker at low voltage), poles added where a span would cross a rise too
low; the placement preview shows the poles and sag the line will have.
**Noise walls** (`CrossSection.NoiseWalls`: left, right or both edges;
`NoiseWallHeight`, 1 to 8 m, 3 m by default): absorbent panels on posts just
outside the outermost strip, so the road keeps its width; the **Noise walls**
supplement (both edges) or `road walls on`. They survive mirroring and
reversing (left and right swap), are saved with the road (`core.junctions`
version 4), and screen the traffic noise behind them (see "Noise walls and
the ground" in [design/LAYERS.md](design/LAYERS.md)).
**Commands**: `BuildRoadCommand(curve, section)` builds with a cross-section
(null for the default preset); `SetCrossSectionCommand(point, section)` changes
the road nearest a point in place. A wider road grades more ground through
layer 1, at terraforming prices. Splits copy the cross-section, utility lines
included, to both pieces; bulldozing removes them with the segment.

## Starter streets

The plain town streets (local street, local street with parking, one-way
street, narrow street) come with a **water main** (150 mm) and a **400 V
cable** under them when picked in the roads menu (issue #638), so the first
block works without laying networks street by street. The tool starts that
way too. It is data: a preset's `starter` key (`core.roads`, [MODDING.md](MODDING.md)),
so a region with other habits ships its presets with another list or none.

- **The presets themselves stay bare** (`RoadPresets.Get`): saved roads,
  imported OpenStreetMap streets, the console's and tests' roads and other
  tools that name a preset (parallel strands, plugins) gain nothing. Only
  `RoadPresets.WithStarterLines`, which the road tool calls
  (`RoadTool.WithStarterLines`), adds the lines.
- **Bare streets:** the plug switch in the underground row takes them off the
  chosen road and keeps them off the streets picked later (this machine's
  setting, `BareStreets`). Each line's own toggle beside it still works.
- **Left out** when a scenario still locks that utility, and when the ruleset
  gives its distribution layer to another level of government (issue #818:
  the city could not remove a road with such a line under it). The tool
  decides when the preset is picked; pick it again after an unlock.
- **Cost:** the lines are priced and kept like any supplement
  (`BuildRoadCommand`; about €600 a metre more at the default prices), and
  the preview shows it. The upgrade tool (U) rebuilds a road with the whole
  chosen cross-section, so with a starter street chosen it lays them too.

Neither water nor low voltage depends on the year (only telecom does).
Not yet: a lock lifted while the road tool is open changes the chosen road
only when it is picked again.

## Roads near capacity

While the road tool is open, in any of its modes, roads close to capacity at
their busiest hour are marked, orange near it and red over it, and pointing at
one suggests what to upgrade it to (issue #729; how it is judged:
[design/TRAFFIC.md](design/TRAFFIC.md), "Roads near capacity"). A road's card
shows its traffic hour by hour and its rush hours (issue #731, same file,
"Traffic by hour of the day").

## Where a road's traffic comes from and goes (issue #666)

A road's card and a junction's card have a trace row: the eye button
traces it. While it is on, every 2 seconds the vehicles on the road (a
junction's approaches and turns) are added to the trace, each once, and the
map shows:

- the way ahead of them, lane by lane, as wide as the trips that go on there;
- the way behind them, where it is known, in a second colour; a vehicle
  routed again on its way has a dashed straight line from where its trip
  started to where its known way begins;
- discs where the trips start (full) and end (a white middle), one colour
  per kind of place (homes, workplaces, schools, shops, leisure, firms and
  yards, the map edge, elsewhere), as large as their trips, summed in
  squares of 100 m;
- at a junction, its turns, as wide as the vehicles that took them.

The card counts the trips by kind in pictures (work, school, shopping,
leisure, freight, buses, trams and trains, services and taxis, through
traffic), a bar each as long as its share, the figures on mouse-over; the
coloured dots name the kinds of place on mouse-over. A way home counts
under where it comes from. The trace gathers while the card stays open on
the road, so a minute of watching gives a fair sample; closing the card, or
the eye button again, clears it. Counts use the trips each vehicle stands
for, as the statistics do, and the card says when only a sample is driven
(fast paces). A trace keeps at most 2 000 vehicles.

It is presentation only: no command, nothing saved, and in a shared game
each player traces on their own screen. The counting is
`Core/Traffic/RouteTrace.cs` (pure, tested in `RouteTraceTests`), the
drawing `Presentation/Traffic/RouteTraceView.cs`; a household trip's ends
and purpose come from `HouseholdTraffic.TryTrip`, a delivery's from
`TrafficFreightCarrier.TryOnBoard`, and a line's vehicle shows its way only.
Cost: a look reads the traced lanes' queues (a few dozen vehicles, rarely
300) and walks the routes of those not yet counted; it is redrawn once per
look; off, it costs nothing.

Not yet: the map does not dim around the trace; traffic summed beyond the
municipality (`OutsideFlows`) has no vehicles and is not shown; no console
command; pedestrians are not traced.

## Speed zones

The speed zone tool (roads menu, the gauge; issue #734) paints a speed
limit over an area: hold the left button, and every street the round brush
takes is signed at the limit (`SetSpeedZoneCommand`, `roads.traffic`). The
brush takes a street whose middle is inside the ring, or the one under the
pointer (`SpeedZones.Covers`); the whole stretch between its junctions
changes. The limit starts at 30 km/h (20 mph with imperial units) and steps
like the road panel's (`RoadSpeedSteps`); **back to usual** paints each
street back to its preset's limit under the ruleset. `[` and `]` size the
brush (16 to 500 m). The streets it would change are drawn under the ring.

It changes the municipality's streets only: the state's roads, motorways,
footways, tracks and a landmark's own deck keep their limits (god mode
signs a state road with the upgrade tool). It is free, with no roadworks:
only the signed limit changes (`RoadNetworkEditor.SetSpeedLimits`), which
is saved with the road as before. A `speed_limit` policy
([POLITICS.md](POLITICS.md)) still lowers what traffic keeps to where it
holds. A road later built from a preset takes the preset's limit.

**Signs** are placed on their own, from the roads as they are
(`JunctionFurniturePresenter`): at a junction, a road whose limit none of
the other roads there has is signed for the traffic turning into it
(`SpeedZones.NeedsSign`), so a zone is signed where it is entered and left
and not at the junctions inside it. This holds for every limit change,
painted or not. Which sign is drawn is the region kit's in force (`SpeedSignStyles.InForce`, #962;
MODDING.md, "Sign conventions"): British signs are the ring in mph, and a real map without a kit has the
ring in km/h. On an invented map without a kit the player's units choose: in km/h the
Vienna Convention's red ring, from 10 to 130 in steps of 10, and in mph the United
States' white rectangle reading SPEED LIMIT, from 5 to 80 in steps of 5. Entering a lower zone of 20, 30, 40 or 50 km/h from
roads that all have a higher limit is signed with a zone plate ("ZONE 30": the
ring over the word) instead of the ring; the US style has no plates. Models are
in `core.europe-signs`, made by `Tools/assets/europe_signs.py`. A limit with no
whole number in the style's units (45 km/h, or 50 km/h read in mph) has no sign.
So a street of 50 km/h on an American map has none, whatever units the player reads.
A package adds signs as data: a `[signs]` table in a region kit, or a `signs/*.toml`
that several kits share.

Not yet: the end of a zone sign, traffic calming, and a zone that streets built later inside it
join.

## Sides by place

A map has a side of the road for each kind of network (roads, heavy rail,
light rail, trams, metro), chosen when the game is set up
(`GameSetup.TrafficSides`). Since issue #1729 that is the map's **default**,
and places on it may keep to another, as at a border between two countries:

- **An administrative area** (a municipality of the map's territory;
  [MAPS.md](MAPS.md)) can ask for sides of its own, per kind of network:
  the default, right, left, or the reverse of the default
  (`Municipality.Sides`, `DrivingSides`). What is built in the area is laid
  out for them, by its players too (`TerritoryLayer.SidesAt`).
- **A stretch** of road or track has its own sides (`SegmentSides`), fixed
  when it is built. A stretch without any has the map's, so a map with no
  such area and no painted road works exactly as one always has.

**What stands stays.** Changing an area's sides, or annexing land from an
area with others, turns no road that stands: only what is built from then
on. The brush below turns those.

**Across a boundary.** A road or track drawn from one area into another
whose side differs for its kind of network is cut at the boundary, so there
is a node for the traffic to change over at; a one-way road too, for its
kerbs, signs and lamps change sides. Footpaths are not cut. A stretch between
two boundaries shorter than 48 m, and an end shorter than
`RoadSpec.MinSegmentLength`, keep their neighbour's side (`SideRuns`), so a
road along a boundary does not change at each of its steps.

**Where two sides meet**, traffic changes over at the node:

- on a **road**, a junction with traffic lights by itself: the two ways
  cross each other in turns, each with its lanes side by side in their
  order, on curves of 40 m radius that the two ends of the road are cut back
  for ("Junction shapes" says how far). A junction of three or more roads of
  different sides gets lights by itself too. A control the player chooses
  there wins. One-way roads and footpaths just go on, and a roundabout keeps
  its own rule whatever side its roads keep to;
- on **double track** (railway or tram), each track crosses to the other side
  at grade, on curves as wide as the line's switches (26 m for trams), and a
  train waits for the other way's. Single track needs nothing.

A change without waiting, one way over the other on a flyover, is built by
hand from one-way roads or single tracks.

**The brush** (roads menu, the two crossing arrows; `DrivingSideTool`) is
only in the scenario editor and in a game with god mode
(`Cheats.GodModeGovernment`), and leaves the menu in any other game. Hold
the left button, and every road and track the round brush takes keeps to
the side chosen: left, right, the default of the place, or its reverse. It
takes what the speed zone brush would (`SpeedZones.Covers`:
whole stretches between nodes), and `[` and `]` size it the same way (16 to
500 m). On a street it sets the road and the trams in it together, on a
railway that railway's kind. The default is the side a road built there now
would get, its area's or else the map's (`RoadNetworkEditor.SidesAsked`, at
the stretch's middle). "Reverse" is the other one, worked out as it is
painted: the stretch keeps the outcome. Footpaths have
no side, and the deck of a landmark keeps the one it was built for. A dab
can be undone for a minute like a build (`UndoDrivingSidesCommand`).

While the brush is open, arrows lie on the roads and tracks in view, each in
the half its traffic keeps to: a pair on a two-way road, one on a one-way
road. Those off the map's default are in another colour as well. They grow
with the height they are seen from, one pair to a patch of ground
(`DrivingSideArrows`), so a whole city shows no more of them than a street.

**An area's sides** are in the Places manager's Territory tab, under each
municipality: a button for each kind of network with the picture of its
choice; a click goes to the next. There too only in the scenario editor and
in god mode.

Both go through commands that check this themselves
(`PaintDrivingSideCommand`, `SetAreaSidesCommand`), so neither the console
(`drivingside`, `territory sides`), a replay nor another player gets round
it.

## Heights and slopes

Every road keeps a vertical mode (`RoadSegment.Vertical`, saved since
`core.roads` version 3), picked in the road tool with the three pictograms in
the roads menu on the toolbar (its third row) or the G key, or with `road slope`:

| Mode | Profile | Ground |
| --- | --- | --- |
| Follow the terrain (default) | Smoothed ground, never steeper than the class's grade limit, bent onto the junction heights (`RoadGrading.Profile`) | Graded to the profile through layer 1 |
| Constant slope, adapt the terrain | One even grade from junction to junction (`RoadGrading.ConstantProfile`) | Cut and filled to it through layer 1, 1:1.5 side slopes |
| Constant slope, elevated where high | The same even grade | Where the road is 6 m or more above the ground (`RoadEngineering.ViaductFrom`) it is on a viaduct and the ground under it is only cut, never filled; lower down it is graded as above |

A grade is the rise over the distance on the map, not along the slope (#1293,
`GradeRun.Limit`): tram track over ground that falls at just its 12 % is laid
at 12 % and accepted, with 0.05 % of slack for rounded heights; 12.5 % is not.

**Long roads over hills are built in pieces** (#1345). A segment's centre line
is one cubic, with room for a hill and a dip at most, so on a long road over
more of them it ran metres over or under the road, and with it all that goes by
it: overhead wires and their poles, the slope a tram must climb, the height a
bridge over the road clears. A new road or track that
follows the terrain is therefore cut, once it is graded and paid for, wherever
that is needed to keep its line within 2 m of the ground
(`CrestSplits.Pieces`, `RoadNetworkEditor.CutAtCrests`): into as few pieces as
do, none shorter than 60 m or steeper than the ground (nor, on track, than its
own limit), meeting at one slope. On ground too steep for that it comes as
near as it can (4 m, 8 m), if that is nearer than one curve. The ground, the price and the undo are the
whole road's. A joint is that of a road drawn in two clicks: no lights, signs or
crossing. Left whole: roads with retaining walls, a street grid's streets (their
crossings cut them), the pieces of blueprints and presets, imported roads, and
roads in older saves.

All earthworks are priced like terraforming (free in the scenario editor).
"Through layer 1" also means through the detail layer at 2 m (issue #129,
`Terraformer.GradeRoadBed`): layer 1 holds the coarse outline, the detail the
cuttings and embankments starting at the kerb, at 0.5 m along a kerb that
stands 25 cm or more off the ground beside it (issue #1083); see "The detail layer" in
[MAPS.md](MAPS.md).
Bridges are paid as `construction:roads` (see "Bridges" below). Elevated
roads may cross water; other roads may not.

**Retaining walls instead of slopes** (issue #571): the brick-wall switch
beside the slope pictograms (or `road walls on`) builds new roads with their
cuttings and embankments held by retaining walls at the kerb, so the road
takes only its own width: the ground is graded flat to the kerb and left as
it is beyond (a step up to 10 m; a higher one keeps its slope), and a wall
goes along each side where the step is 30 cm or more, priced by its height
and the ground under it (`Waterworks.PlanRoadWalls`) and paid with the
road's structures; they are the city's to keep (waterworks upkeep). Not on
the parts on structures or in tunnels. See "Walls, quays and canals" in
[MAPS.md](MAPS.md). A walled road keeps its walls: split by a junction,
each piece takes the walls along it; widened, it gets new walls at its new
kerbs; removed or bulldozed, its walls come down with it, refunded or
charged by the same rules as the road.

**Road ends in the air.** With a constant slope, a new road end that does not
join an existing road stands `RoadTool.Elevation` metres above the ground
([ and ] in the road tool, Shift for 5 m; the height row of the
roads menu; `road height`), 0 to 120 m. Elevated roads are drawn in pieces
from node to node, so this is how a bridge starts high over flat ground or
water. The start of a road being drawn keeps the height set when it was
clicked (#1748): changing the height after the first click moves only the
end, so click, raise, click gives a ramp up, and in tunnel mode click, lower,
click gives a ramp down into a tunnel with its way in. The tool's hint then
says both heights. A piece drawn on from the last one starts at that one's
end. Where elevated roads meet in the air the junction is drawn as a deck.
A junction where every road is on the ground lies on the ground, even where
its node's height is off it now (another road's grading moved the ground,
#1205); it used to stand in the air as a grey slab with walls round it.

**Limits** come from the ruleset's road classes (see
[RULESETS.md](RULESETS.md)): a class with `game_class = "local"` (or
`arterial`, `rural`, `motorway`...) gives roads of that kind their `max_grade`
and `min_clearance`; collectors and footways not named take the local
street's. Without a ruleset the limits are 10 % and 4.5 m. A constant slope
steeper than its limit is refused; following the terrain caps the profile at
it instead.

**Slip roads** (issue #1244): an imported OSM `*_link` way (`motorway_link`,
`trunk_link`, `primary_link`...) takes its road's kind but stays a slip road
(`CrossSection.Link`, saved with the road). It climbs to its class's `link_max_grade`,
is designed for `link_design_speed` (curves, advised speeds; 60 km/h by default) and its
surface lies one rank below its class (`RoadSurfaceOrder`), so below its carriageway where
the two overlap at a gore. Code that must tell a link asks `CrossSection.Link` (or
`RoadCrossSectionInfo.Link` on a segment), not the class and lane count. The road menu has two of its own
(#1763): `core.slip-road` and `core.slip-road-two-lanes`; a preset file marks one with `link = true`.

**Curves** (`RoadCurves`): each class has a design speed and a least curve
radius (`min_curve_radius`, or R = V² / (127 (e + f)) without one: about 55 m
at 40 km/h, 130 m at 60, 700 m at 120). A road signed slower than its class's
design speed is held to its own limit's radius. Rural roads, trunk roads and
motorways (classes not `urban`) may not curve tighter: the road tool refuses
with the radius drawn and the least allowed. Urban streets may, so street
corners stay possible: the tool shows the advised speed, and cars and buses
keep to it on that segment (`NetLane.CurveSpeed`, never under 15 km/h).
Junction turns and roundabout rings are never refused; traffic keeps to the
advised speed on a ring as on any tight curve.

**Speed limits.** A road preset signed at its kind's usual limit takes its
ruleset class's `speed_limit` (`RoadSpeedRules`). The speed row of the roads
menu lowers or raises the chosen road's limit by 10 km/h (10 to 130) or 5 mph
(5 to 80), per the units setting (`RoadSpeedSteps`); it shows the limit, the
class default (click it to go back to it) and, read-only, the lower limit
lorries and buses keep to on that kind of road (`heavy_speed_limit`), or "–".
Like `road speed <km/h>` it changes the chosen cross-section: new roads are
built with it, and the upgrade tool (U) signs a built road at it through
`SetCrossSectionCommand` (the whole chosen cross-section, so pick the road's
own preset first). Changing a state road's limit needs the state's office.

**Each lane's limit and users** (issues #923, #926). A speed limit belongs to
a lane: each lane vehicles move on can be signed at its own limit (a slow lane
on a climb, a bus lane at 30, trams faster than the cars beside them, a
different limit each way), and each lane that carries road users can be signed
for some of them only: cars and vans, motorcycles, lorries, buses and coaches,
taxis, bicycles (motorcycles only, buses only, no lorries). A lane with none
of its own keeps its kind's: the road's limit, or the class's
`bus_lane_speed_limit` or `tram_speed_limit` for bus lanes and tram track
([RULESETS.md](RULESETS.md); held to the road's limit when the road is signed
lower than its class), and every user its kind carries. Users stay within the
kind: a bus lane never takes cars.

- **The lane editor**, with a lane selected: lower or raise its own limit, go
  back to the road's, or give every lane that way the same limit; and a toggle
  for each user its kind carries (the last one cannot be turned off). They are
  signs: they cost nothing and take no roadworks, and the upgrade tool and the
  Rebuild button carry them with the rest of the road.
- **The speed row** signs the whole road. Its limit is a ceiling: lanes signed
  lower keep their own, the others keep to the new limit. Speed zones, the
  `speed_limit` policy and tunnel limits lower lanes the same way.
- **Traffic and routing** read each lane's limit and users (`NetLane.SpeedLimit`,
  `NetLane.Allowed`, then `Lane.SpeedLimit`, `Lane.HeavySpeedLimit` and
  `Lane.ClosedTo`): a car that changes lanes drives at its new lane's limit,
  and routes, turns and lane changes never lead a vehicle onto a lane it may not
  use. Lorries and buses keep to the class's `heavy_speed_limit` under a lane's
  own limit too. Motorcycles drive as cars (their class `Motorcycle`, see
  docs/design/TRAFFIC.md, "Motorcycles"): in the lane network they count as
  cars, and the traffic closes a lane for motorcycles only to cars
  (`TrafficNetworkAdapter.OwnClosedTo`), a lane for cars only to motorcycles.
  A bus lane may be signed for motorcycles too (#935, `LaneRules.CanSign`): it
  stays closed to cars and opens to them alone (`Lane.OpenTo`), as every bus
  lane with no users of its own does where the country opens them
  (`traffic.motorcycles_in_bus_lanes`). In OpenStreetMap data only
  `motorcycle:lanes` opens one.
  A road with no lane rules builds the very same lane network as before.
- **Signs**: where the region's convention signs lanes (`SpeedSignStyle.LaneSigns`:
  the Vienna style, not the US one), each lane traffic enters a road by that is
  signed otherwise than its road gets its own limit sign, at the kerb, one behind
  the other from the kerb lane out (`SpeedZones.LaneSigns`).
- **Presets** give a lane `speed=<km/h>` and `users=<user>+<user>`
  ([MODDING.md](MODDING.md)); a landmark deck takes them from its preset and
  keeps them over the deck's own limit.
- **Saves** keep both per lane (`core.roads` version 9, [SAVES.md](SAVES.md)), and
  commands send them with the cross-section. A lane is known by its road segment
  and its strip index in the cross-section (`NetLane.Segment`, `NetLane.Index`,
  `NetLane.Key` while the lane network runs).

**Crossings.** Where a new road crosses an existing one, it passes over it on
a bridge that clears what the lower one needs, or under a bridge, however low,
that clears its own. What a road or railway needs above it is one figure
everywhere (#1765, `SectionClearance`): a railway its kind's, with its overhead
line's room where it has one; a street its class's `min_clearance`, or its
trolleybus or tram wires' where that is more; a path for walking and cycling
`path_clearance`, 2.7 m. It is held from the real underside of the deck, girder or
arch over the whole width of what passes below, slanted crossings included
(`KeptBridges.LowestUnderside`, `OverheadClearance.DepthUnder`): a girder
is deeper by its piers, and an arch comes down to its springings. So a footbridge
with a thin deck passes lower than a viaduct 1.5 m deep; one too low for its deck is told by how much. Otherwise roads at the same height (within
1.5 m for a constant slope) meet at a junction at the existing road's height,
and anything else is refused. On a viaduct (6 m up or more) only a road carried on
structures too (elevated where high) joins it, level with it there: a
junction in the air (#164).

**Junctions and ramps on viaducts** (issue #164, `ViaductRamps` in
Core/Roads/Bridges). A road may end on a viaduct, or cross one at its
height while elevated itself; the viaduct is split there and keeps its spans
on both pieces. A road with an end on a road 6 m or more above the ground
(`BridgeRules.ViaductFrom`) is a ramp: whatever slope mode it was drawn
with, it is built as "constant slope, elevated where high", its free end on
the ground, so it comes down at an even grade on structures and then on an
embankment, never as earth piled under the deck (the road tool says so).
A ramp steeper than its class allows is refused, and the road tool says how
long it must be (its rise over the grade limit). Where a bridge ends in the
air, at a junction or a dead end, it stands on a pier rather than an
abutment wall (`RoadMeshBuilder.AddBridges`); the junction is a deck at the
node's height. Slip ramps are ordinary one-way roads joined this way: the
junction's corners are worked out like any other's. No junction is made in
the middle of an arch, a stayed or suspension span or a span that opens, which
hang or turn as one piece (`RoadNetworkEditor.BridgeSplitRefusal`, #1765):
join such a bridge at a support or on its approach.

**Which level an end joins** (#1765, `RoadLevels`, `RoadNetworkEditor.LevelsAt`).
Where roads lie over each other, an end takes the one at the height the tool
is set to over the ground, else a road that ends there, else one less than
6 m up or down, else none: a street drawn under a viaduct joins the street there, and a
viaduct raised over a street starts above it. **N** steps through the levels;
rings in the air show them, the wide one where the end goes, and the hint says
which it is. The choice goes with the road (`RoadShape.StartLevel`,
`EndLevel`): that end joins only what lies within 2 m of it. Imports,
scripts and roads asked of the state carry none and join the nearest in plan.

`RoadNetworkEditor.Plan` works all this out without changing anything: the
profile with its viaduct parts, the grade against the limit, the earthworks
and viaduct estimate, the crossings and why a road would be refused. The road
tool draws the plan (viaducts and piers in violet, refused roads in red) and
shows its grade and price; `BuildRoad` refuses any road whose plan is not
valid, so the preview and the build always agree.

Why a road or track is refused is worded in one place (#1181,
`Core/Roads/BuildProblemText`, Unity-free; `RoadPlanText` reads a plan into
it): the road tool's hint, a refused `BuildRoadCommand`'s `Reason` (so a
peer's build, a script, an undo or the timeline) and a parallel strand's
reason give the same sentence, with the way's own word: road, street, path,
railway, tram track or metro, from its cross-section. Track says "track"
where a road says "road", and no reason shows an internal name.

## Bridges

Elevated roads are carried on bridges designed from the road's profile by
`BridgeDesigner` (Core/Roads/Bridges, plain .NET, tested without Unity):

1. **Where.** A stretch is on structures where the road is 6 m or more above
   the ground (`BridgeRules.ViaductFrom`), over water, or over something it
   passes over; each bridge runs one profile step further at both ends, onto
   its abutments. Once built, "is this point on a bridge" is asked of the kept spans
   (`KeptBridges.OnStructure`, #1765), so on a bridge lower than 6 m too the
   lamps, wires, furniture and vehicles stand on the deck, a station is priced as raised,
   and a path may pass below; a road that high with no spans (a landmark's deck, an old save) counts as well.
2. **What it passes over** (`BridgeObstacle`): water, from the map, with its
   highest tide where the sea comes in; roads and railways it crosses above (they keep
   the height they need, "Crossings" above, no pier on them); buildings, public services,
   car parks, depots, stations and utility works under the deck (their roof
   plus 2.5 m, `building_clearance`, no pier on them). Where a road that
   tunnels is deep enough to be in its tunnel, what stands on the ground over
   it (a building, a landmark's pier) is not in its way and puts no bridge
   there (issue #1001); in a cutting it still is. Water is classed by the width crossed
   (`BridgeRules.Navigation`): under 25 m no boats, spanned without a pier in it
   and 1 m of freeboard; 25 m and wider keeps a **navigation channel** free of
   piers over its deepest part with headroom above the water: 5 m (canals,
   small rivers), 9.1 m from 80 m (barges), 25 m from 300 m (coasters), 45 m
   from 1 km (ships). Piers may stand in water outside the channel, each with
   a foundation in the bed (EUR 900,000).
   **One crossing** (#1765, `WaterCrossing`): the class and the channel are the
   whole river's for every piece of a bridge over it, with the pieces already built past
   a joint of two arms and, from an end in the air, the water straight ahead (up
   to 3 km). A joint in the channel is refused. Where a new piece makes the crossing so wide that
   the bridges it goes on from are too low, or have a pier in the channel, the road tool says so
   (`RoadPlan.RiverRaised`); what stands is neither changed nor billed.
   **Crest** (`BridgeCrest`, `RoadShape.Crest`): where the straight line between a
   drawn road's, railway's or path's ends is too low over a channel, a building or a line under
   its bridge, or meets a road or railway it may neither join on the level nor pass at
   that height, the road tool lets it climb over everything in its way and come down again in one
   stroke. It leaves the straight line where its steepest grade must begin and comes back to
   it as soon; its bends are nodes of their own on supports outside the channel and off the
   roads below. Roads on its level are still joined there, and one well above it is
   not climbed over. It climbs over a ships' channel to a fixed bridge where there is
   room for that; one that opens is the game's pick only where there is none. With no room to climb the refusal says by how much it is too low. The
   grade changes at a bend with no vertical curve. Not in tunnel mode, which dives instead.
   **How steep** (`TunnelWish.Ramps`, the row "Bridge ramps", `road ramps` in the console; one choice
   with a tunnel's ramps): automatic climbs over things as steeply as allowed and keeps a line from the
   ground to a height at the even slope it is drawn with. Gentle climbs no steeper than the gentle
   slope of what runs there (TUNNELS.md), and a refusal then says that steeper ramps would climb higher. With gentle
   or normal, a line from the ground to a height climbs at that slope and then runs level
   (`PlanRise`, `TunnelGrades.RiseBend`). A short steeper ramp is for tunnels only, so steep is as normal here.
3. **Piers.** Zones no pier may stand in (with a 2 m margin) become single
   spans; the free stretches between them get evenly spaced piers, 30 m apart
   low down and up to 70 m apart for tall piers. Spans under 12 m are folded
   into their neighbours. A road, railway or path below is followed along its
   whole way under the deck, so one that runs along or slants under it counts as well as
   one that crosses.
   **Along a street** (#1765, `PierRoom`, `PierGaps`): where the stretch no
   pier may stand in is longer than a plain span, each pier in it looks for room between the
   carriageways and tracks: a column in a median or verge under the middle half
   of the deck; else a portal, a beam across the street on two legs outside
   the kerbs, up to `portal_clear` (29 m) between them and only where the deck is no
   more than `portal_height` (15 m) up, its beam deeper the further they stand apart (`portal_beam`) and
   counted in the clear height of what passes under it, then and later; else the span grows; else the bridge is refused, saying so
   (`BridgeIssueKind.NoRoomForPiers`). Those piers are kept
   (`RoadBridgePier`, saved in `roads.bridge-supports`), so what is drawn,
   the foundations and what may stand below all read the same ones.
   **Ends.** The support at each end of a piece is checked against what it
   stands on (a building, a road below: `EndOnObstacle`), priced and seen by
   roads passing below; two pieces that meet share one, drawn, counted and
   paid once (`BridgeSupports.OwnsEnd`). The bank runs up to the back of each abutment
   (`RoadGrading.BankToAbutments`), and so do the retaining walls beside it, also after the road is
   narrowed. A joint made in the middle of a built span stands on a support of its own, which the
   new road pays for. Under the deck the ground is cut clear of each span's own depth
   (`RoadGrading.StructureDepths`); an arch springs from it, so there only its crown's.
4. **Design per span** (`BridgeChoice.Best`): of the drawn designs that fit,
   the cheapest by the price of the span; see "The game's own pick" below.
   Longer gaps than any spans (2,000 m) are refused.
5. **Chosen type** (`BridgeStyle`: Shift+B, the bridge rows of the roads and
   tracks menus, `road bridge`). Viaduct and girder apply to every span. Arch,
   cable-stayed and suspension make one main span per bridge: an arch springs
   from where the ground lies a sixth of its span under the deck (a tied arch
   over the deck where there is no room under it); cable-stayed and
   suspension take in neighbouring spans up to their preferred main span
   (300 m, 600 m). A type that cannot span the gap is refused, with by how much;
   so is a design that may not carry this road or track (a span that opens carries roads
   and ballasted track, never a maglev or a vacuum tube), that nobody builds
   yet, or that must be straight where the road bends.
6. **Clearance.** The deck's underside (1.5 m for a viaduct; girders span/40
   at mid-span and span/20 over their piers; 2.5 m cable-stayed; span/120,
   3 to 8 m, suspension) must clear every obstacle; the plan says what it is
   too low over and how much higher the road must be.
7. **Price** per span: deck area times the type's price per square metre
   (EUR 2,500 viaduct, 3,800 girder, 5,500 arch, 7,000 cable-stayed, 9,500
   suspension; longer spans of the last four up to half as much again; the
   other designs at a multiple of the viaduct's), 1.23 times that for a railway
   and 1.57 times for a path (`BridgeRules.LoadFactor`), plus EUR 60 per square
   metre for each metre of pier height, a metre of a tall pier costing up to
   1.49 times one of a low pier (`PierCost`), plus water foundations. Free in
   the scenario editor.

**Designs** (#1765). A `BridgeType` is a structural family: clearance,
foundations, upkeep and shared decks go by it, and no rule goes by its number
(`BridgeTypeKinds.Demand` says which of two is the bigger work). Within one,
a `BridgeForm` is the design (0: the family's first, which every bridge from
before is), and a `BridgeFormSpec` is its record in `BridgeRules.Forms`: how it
fills a crossing (`BridgeFill`: every span, one main span, several with side
spans, the span over the channel), its longest and usual span, depth and
haunch, rise, sag or tower height as a share of the span, pier form and
materials, price, set-up days, upkeep, first year, what it may carry
(`BridgeLoads`), whether it must be straight, and whether the game picks it by
itself. A swing, bascule or lift span carries neither a maglev nor a vacuum
tube. An arch may be bound to stand under the deck or over it
(`BridgeArchPlace`); some designs have a greatest width, or a greatest length
from end to end. The table is `BridgeFormTable.cs`, and where each figure is
from is in [RULESETS.md](RULESETS.md).

**The game's own pick** (`BridgePicks.cs`, #1765). A design fits a span that is
no longer than it spans, for what the road carries (`BridgeTraffic.Of`), in that
year (the editor has none), at that width and length from end to end, straight
where it must be, and, for an arch under the deck, with room for it there. Of
those that fit the game takes

1. one whose deck clears what is under it before one that would not: where the
   headroom is short, a shallower one or a truss the road runs through;
2. then one that goes first (`BridgePick.First`): a concrete slab up to 12.2 m
   for streets and paths, and a stone arch up to 1900;
3. then the cheapest, the first in the table where two cost the same.

`BridgePick` narrows it further than what the player may choose: the years in
which a design was usual, the spans it is meant for, the traffic it is taken
for (timber only for people on foot and cycles). Rare designs are never picked,
as the game cannot tell the reason they are built for: covered bridges, panel
bridges, trestles, brick arches, stress ribbons, floating bridges, half-through
arches (their banks must take the thrust), self-anchored bridges (built where the banks
cannot hold the cables), several pylons, two decks, green and
canal bridges. A free stretch between banks and gaps is one design from end to
end. A **span that opens** (swing, bascule, lift) is picked only where the one thing
wrong with the cheapest bridge is that ships do not fit under it, and only for
roads that are drawn, not for imported ones (`BridgeWish.MayOpen`), nor for
high-speed trains or a maglev. While a road is drawn, the mouse-over of the menu's
own-pick button names the design of its longest span and why it was picked
(`BridgeWhy`): the cheapest, the only one that fits, the usual one in these
years, enough room under it, or opening for ships.

**A new bridge design** is one entry in `BridgeForm` (append only, it is
saved), its record in `BridgeFormSpec.Defaults`, its name in
`BuildProblemText.BridgeFormName`, its glyph (`os-bridge-` and its key with
dashes, in `Tools/assets/glyph_shapes.py`), and a case with its drawing
function in `RoadMeshBuilder.BridgeTrusses.cs` (beams, frames, trusses,
trestles), `.BridgeArches.cs` (arches, canal troughs) or `.BridgeCables.cs`
(cables, ribbons, pontoons, spans that open). Its `Drawn` is set last: until
then it looks as its family's first design does, `road bridge` can lay it for a
look, and neither the menu nor the game's own pick offers it. Then the menu,
the console, the rulesets and the saves have it, and so does the pick when it is
in `BridgeFormSpec.PickOf`; one that is not comes only when the player asks.

**Trusses** (`RoadMeshBuilder.AddTrussSide`) are chords, posts and diagonals
between two rows of joints: as Warren, Pratt, or Petit with its bays cut in
half; a double deck's sides are the same. A **through truss** has one each side
of the deck, a tenth of the span and at least 7.6 m high over the road, with
sloping end posts, a curved upper chord over 51 m and cut bays over 67 m, floor
beams from side to side, and struts, crosses and portals overhead, 5.7 m and
more over the road. A **pony truss** is low and open above, its upper chords
held by braces outside. A **glulam truss** is a through truss of few, heavy
timbers under a curved chord. A **panel bridge** has walls of 3.05 m panels, side
by side and in storeys by the span (`BridgePanels`), on cross beams with braces
outside. A **covered bridge** has timber trusses behind boards, open under the
eaves, and a roof 2.4 m high. A **double-deck truss** has its trusses at the
deck's edges and a floor at both levels: a second deck added below
(`StructureLevel.Below`) lies on the lower one, no wider than the upper road,
and is refused where the spans are too shallow for it
(`SharedStructures.LowerRoad`); at its ends two posts and a beam leave room for
the lower road to go on. Where a bridge goes straight on from there, its first
pier (up to 60 m on) must leave that way free too, or the second deck is refused
with the reason: a portal pier leaves 0.7 of the deck's half width on each side
of the middle. A **cantilever truss** is built with the side
spans that hold it, of the same design; it is tallest over the two piers between them
and as low as an ordinary truss in the middle (`BridgeRules.TrussTop`, which
height limits ask too). A **deck truss** has two under the road, three under a
wide one, a tenth of the span deep, braced against each other. Bays are as long
as makes the diagonals lean 55 degrees. Far off, only chords and diagonals are
drawn.

Trolleybus, tram and railway wires inside trusses joined overhead hang from
their struts, at the joints, and lower where a strut is low; no mast stands
between the trusses, nor in the end posts where a line ends there (`BridgeWires`,
`OverheadWirePresenter.Trusses.cs`). Under any other bridge's second deck they
hang from the deck above, at most 25 m apart, with no masts either.

**Slabs, girders and trestles** (`RoadMeshBuilder.BridgeBeams.cs`) are one
cross-section swept along the road (`AddSweep`), as deep at each point as the
span is checked: a **concrete slab** as wide as the road; a **rigid frame**,
thicker towards legs as wide as the deck, which it is one with; **integral
beams**, I-shaped and cast into a wall at both ends of each span; **plate
girders** about 3.5 m apart with stiffeners and cross frames; the two girders
of a **half-through girder** beside a railway, with a floor of cross beams;
**box girders**, one box for each 16 m of deck, cast in one, or in pieces with
their joints seen from near by (segmental, and the haunched cantilevered box);
**timber beams** close together with boards along the edges and a timber
railing. A **timber trestle** is the same on short spans and timber bents. A
**green bridge** is a path in the middle of a planted slab at least 20 m wide,
with a screen along each edge. Its whole deck counts, not its path's width, in
its price and upkeep, its piers and foundations and what must keep clear of it
(`BridgeWish.DeckHalf`, `KeptBridges.DeckHalf`); no second deck joins it at the side. A
**steel trestle** has a short span over each tower between two long ones
(`BridgeFormSpec.TowerSpan`, laid by `BridgeDesigner`), its towers braced along
the road too (`BridgeRules.IsTowerSpan`): nothing new may pass under a tower. The piers' heads
are as wide as what they carry (`BridgePiers.Seat`): narrower under a box, wider
under trusses and girders beside the deck.
**Arches** (`RoadMeshBuilder.BridgeArches.cs`) follow one line, `BridgeArchShape`:
the drawing, what may pass under them, the height limit and the foundations
all ask it. A family's first arch is a parabola without thickness there, as it
always was; the others count their ribs too (`rib_ratio`).
- A **stone or brick arch** is a vault as wide as the road, a piece of a circle,
  or half an ellipse where it rises more than half its width, with its ring of
  voussoirs or bricks, solid walls over it and a parapet in the same masonry
  instead of a railing. A row of them stands on piers of its own masonry, which
  widen towards the ground, with an impost where the arches spring and
  cutwaters in water; the pier form a player chose does not apply.
- **Deck arches** of concrete, steel or glued timber have two ribs, more under
  wide decks, from springings on the ground or the valley's side, with columns
  up to the deck and struts between them. Steel ribs over spans of 305 m and
  more are trusses, a quarter deeper.
- A **half-through arch** springs 0.4 of its rise under the road (`below_share`),
  or from the ground where that is nearer, and passes the deck at its edges. The
  part under the road counts in `OverheadClearance.DepthUnder`, and
  `ArchFitsUnder` refuses one that would come down on what it crosses.
- **Tied** and **network arches** stand over the deck with a tie at each edge,
  the one with upright hangers, the other with hangers that cross.
- **Canal bridges** are troughs: the water is level with the path the bridge is
  given, in its own submesh (`WaterSubMesh`), with a towpath and a railing each
  side, on girders and cross beams. They are no road's: the road tools do not
  offer them (`BridgeFormSpec.Offered`); see "Canal bridges" below.

**Cables** (`RoadMeshBuilder.BridgeCables.cs`). Which end of a span stands on a
tower, how high, and what the span beside it hangs from is `BridgeTowers`, for
the drawing, the foundations and the height limits alike. Stays are held on
brackets beyond the deck's edge, so 6 m over the road stays free. An
**extradosed** bridge has short stout towers, flat stays and a deck deeper over
its piers. **One pylon** stands at the end of the main span with more bridge
behind it (`BridgeSpan.Above`: the far end), its stays back to that part, or to
blocks in the ground. **Several pylons** share the main spans between them, and
a side span up to 0.6 of a main one hangs from the pylon beside it (`Above`
again). A **self-anchored** suspension bridge holds its cables in blocks at the
ends of its own deck, and needs no anchorages. A **suspension footbridge** has
slender posts, thin cables and hangers, and an open deck.

A **stress ribbon** is a band of concrete that hangs between its abutments: the
segment's curve stays the line between them, and the deck, its edges, the
preview, its lamps and the lanes on it hang below by the sag (`HungDeck`, `HungBy`: a
fiftieth of the span at the middle), which the height limits under it count.

A **floating bridge** lies on pontoons where two spans meet (`BridgePontoon`):
hulls across the road, on anchor lines, with columns up to the deck. Where the
water is shallower at the lowest tide than a pontoon's draught and a metre it
stands on piers. On the sea the hulls, their lines and the posts on them go up
and down with the tide (`TideClock.RiseNow`); the deck stays at the road's
height, and its columns reach down to the hull at every tide. A
pontoon costs no foundation and counts as no pier in the water. Its size is
worked out from the deck it carries, not from a source.

**The menu** (`Hud.Bridges.cs`, #1765) is the same for roads and tracks, shown
while drawing with a slope that elevates: a row of families (`BridgeGroup`:
beams, trusses, arches, cable-stayed, suspension, spans that open), then the designs of
the one in hand where it has several, then the piers' forms (not for a maglev
or a tube, which have their own), then the height of new ends. Pictures only:
the name, the longest span and the price of a kilometre of deck at the
section's width are on mouse-over. A design that may not carry the road or track in hand,
is not built yet, or cannot span the longest gap of what is being drawn
(`BridgeDesign.LongestGap`) is greyed and says why, in the words the build
command refuses with (`BridgeChoice.Refusal`); a family is greyed when all of
its designs are. The gap is measured with the 2 m margin of an ordinary pier: how thick a
design's own piers are is only known once its spans are laid, so one whose
longest span is a few metres over the gap may be offered and then refused, with
the metres it is short of. Funiculars, monorails and freehand paths have the same rows
(`PathToolsHud.Bridges.cs`): their bridges come from the same designer, designs, clearances and
prices (`LineBridgePlanner`; [TRANSIT.md](TRANSIT.md), "Funiculars" and "Monorails"). A
maglev's or a tube's bridge is laid with the track tool: every design that may carry it is
drawn under its guideway, and none that opens is offered.

The spans are kept on the segment (`RoadBridgeSpan`, curve parameters, saved
since `core.roads` version 4, their designs and pier forms since version 12), so piers stay put: splitting a road maps them
onto both pieces, widening a road prices the extra deck on the same spans, at
their design's price for what the road then carries (refused where it is wider
than a design takes, or puts on it what that may not carry, where the wider or
heavier-railed section would no longer clear what is below, or where the road
under a bridge would reach a pier or need more height than it has:
`RoadNetworkEditor.BridgeSectionRefusal`, #1765, for a landmark's deck too;
what was already short stays allowed),
and a new road may not pass under a bridge where one of its piers stands
(`RoadPlan.Problem.Pier`); a road tunnel deep enough may, below the piers'
foundations or between them ([design/UNDERGROUND.md](design/UNDERGROUND.md)). Elevated roads saved before version 4 get their
bridges designed afresh when drawn, from the families' first designs only
(`BridgeWish.AsBefore`), so they look as they did.

Drawn at true scale (`RoadMeshBuilder.AddBridges`): every deck as deep as it is
priced and checked, with piers up to it and a bearing block where a deep deck
meets a shallow one; a viaduct's deck as a slab on beams about 2.6 m apart
(one slab on spans under 18 m; one block far off); abutments; haunched girders; deck arches with two ribs, three or four
under wide decks, on piers of their own from the ground to where the ribs
spring; tied arches with their ties, hangers and wind bracing over the
traffic; cable-stayed pylons with fans of stays on both sides; suspension
towers with main cables sagging a tenth of the span, hangers every 10 m (on
side spans too, where they are longer than a quarter of the main span) and
anchorages at the ends of the bridge as large as their foundations. Two spans
that meet at a tower share it. A main span with no side span has its cables
held in blocks in the ground behind the tower. Ribs, legs and cables are
sized by the span and the deck's width (#1765). The road tool's preview draws
the same structures.

**Materials, edges and piers** (#1765, `RoadMeshBuilder.BridgeParts.cs`). Each
part is drawn in the material its design names (`BridgeMaterial`: concrete,
painted steel, weathering steel, stone, brick or timber, the last three with
tiles laid upright, `BridgePatterns`), cables in their own. Along a deck's
edges stands what the strip next to them needs (`BridgeEdges`): a railing by a
pavement or a cycle lane, a parapet by a carriageway, an upstand with a rail
by a track, nothing on a maglev or a tube; past verges and buffers to the next
strip. It is left out between the junction's trims and the node, across an open
span (the leaf carries its own), where a noise wall stands and on the side of
a second deck. A pier has one of nine forms (`BridgePierForm`, `BridgePiers`):
a wall, two columns with a cap beam, one column with a hammerhead, a V, a Y, a
portal over what passes below, a tall tapered pier, a braced steel tower or a
timber bent. The span keeps the form of the pier where it starts; 0 takes the
design's own, or a wall, or two columns under decks wider than 18 m. One
function per form gives its pieces, and from them how it is drawn, where its
feet stand (`BridgePiers.Feet`) and its foundation (`BridgePiers.Foundation`).
`BridgePiers.Between` says which pier stands where two spans meet, so drawing,
clearances (`BridgeSupports`: a box for each foot, one for a braced tower, the
heads, arms and beams as decks of their own) and foundations never differ, and
a design keeps its piers as much further from a road below as their feet reach
out. A portal placed for a street keeps the depth of deck its beam has room for
(`PlacedPier.DeckRoom`): a design deeper than that over it is too low.

A second deck beside a bridge stands on piers of the bridge's own form. Where the
bridge has a placed pier for a street below, that pier's beam goes on under the
second deck, which has no pier there (`BridgeSupports.HostPier`, `CarriedBeams`).

A maglev on planned spans is its deep beams on their own crosshead piers
where viaduct spans meet; a girder, an arch or cables carry its beams on a
slab (`AddMaglevBridges`), as they do a vacuum tube's (`AddTubeBridges`).

Rulesets can change all of it in a `bridges` table (see [RULESETS.md](RULESETS.md)).

### Canal bridges

A canal crosses a valley, a road or a river in a trough on a bridge (#1765,
`Core/Shipping/CanalBridges.cs`, `Simulation/Shipping/CanalBridgeLines.cs`):
the "Canal bridge" tool of the "Walls and canals" menu, or `canalbridge`. Two
clicks in still water at one height, 30 cm apart at most and not tidal, on both
sides; the bridge runs straight and level between them, at most 150 m of open
cutting from the water to its first span at each end.

- **For whom.** Like a canal tunnel it is made for a class of boats
  (`TunnelLineProfiles.CanalBoats`), one way at a time or wide enough for two
  to pass, with or without towpaths; the width and depth of its water are the
  canal tunnel's for that class. A long one-way bridge is refused as a long
  one-way tunnel is.
- **How deep.** At most 0.52 of a trough's depth is water (Magdeburg: 4.25 m of
  8.15), so a design is never shallower than its boats need, whatever its span
  (`CanalBridges.Rules`: a copy of the bridge rules for each class). It is on
  spans wherever the ground lies lower than the canal's bed.
- **Planned** by `BridgeDesigner` over the same obstacles as a road's bridge,
  in the design chosen (concrete or steel) or the cheaper one that can cross.
  Refused with a reason: too low over a road, a railway, water with its
  shipping, a building or a line; a design nobody builds yet; a gap too long.
- **In each other's way.** To roads, railways, monorails, funiculars and cable
  cars it is one more line (`OtherLineKind.CanalBridge`,
  `OtherLines.CanalBridges.cs`), its boats' height over the water counted; a
  new canal bridge is held against all of them, against height limits, and its
  foundations and cuttings against tunnels, stations, basements and other
  foundations (`UndergroundIndex`). New buildings keep clear of its trough and
  piers (`OverheadStructures`), new works below ground of its foundations.
- **Boats.** Its water is a lane of its own on the boats' network
  (`CanalBridges.Link`), slow as in a tunnel, under the open sky. What crosses
  the river below is not over it (`WaterwayNetwork.SameWater`): a bridge that
  opens under the trough opens only for the boats below. Its trough is one more
  bridge to the boats underneath.
- **Price** as any bridge's by its design, with the digging of its cuttings and
  a stop gate at each end at a canal's own price for one; its **building time**
  is a bridge's (`RoadWorksRules.StructureDays`) and follows a change of the
  construction speed and the instant-construction cheat, its **upkeep** its
  design's by area and age, on the budget line "Canal bridges".
- **Undone or taken down.** Undo takes it back within the minute with all that
  was paid (`CanalBridgeUndo`, `RemoveCanalBridgeCommand.ForUndo`). The "Take
  down a canal bridge" tool and `canalbridge remove` follow the rule for a
  road's bridge (`CanalBridgeLines.RemovalCents`): within the days of refund it
  goes at once and its price comes back; later it is drained and taken down by
  works of days, priced by its deck. What was dug on its approaches stays.
- **Drawn** (`CanalBridgeView`) by the road bridges' own functions, its trough
  sized for its boats; its piers and spans rise as the works go on, its water
  comes in when they end, and a span lies in the valley when it is destroyed.
- **Stop gates** at its two ends keep the canal's water when the trough has
  none. The card (or `canalbridge drain`) shuts them and drains it, and opens
  them again; no boat crosses meanwhile.
- **Damage** (`CanalBridgeDamage`): an earthquake, a landslide and a tsunami
  treat it as a road's bridge. Too damaged to use, the trough runs dry and the
  boats go another way until the city's repairs are done; the canal keeps its
  water. A tornado leaves it alone: there is no figure for one.

A canal on the ground is still refused where its bank would stand more than
10 m high, and says that a canal bridge is the way over.

In a blueprint a canal's part on a bridge is a `stretches` entry of the kind
`aqueduct` ([design/BLUEPRINTS.md](design/BLUEPRINTS.md)); `CanalStretch` reads
and writes it. Blueprints do not place canals yet (#1591).

### Utility lines on bridges

A bridge carries the same twelve lines as a tunnel (#1765, `BridgeLines`,
`BridgeOperations.Lines.cs`): water, sewer, storm drain, 400 V, 15 kV, 60 kV,
the grid's 220 kV cable, gas, district heating, fibre, telephone and cable
television, over a road, railway, tram track, busway, maglev or path. They
are the tunnels' lines ([TUNNELS.md](TUNNELS.md), "Services"): the same
modules of the cross-section, prices, days, widths and sizes (`BoreLines`), so
they join their networks at the bridge's ends and are saved with the road.
What a bridge has of its own:

| Line | Not over | Because |
| --- | --- | --- |
| Gas main | a design with a closed box or fill under its deck (`BridgeFormSpec.Space`: box girders, cable-stayed and suspension decks, pontoons, canal troughs, stone and brick arches, green bridges), or a maglev's | leaking gas would stay in it |
| Transmission cable | a bridge under 100 m long whose spans are all under 40 m | it is laid only over large bridges |
| Any | a vacuum tube's bridge | it stands on pylons and has no deck |
| Any | a deck narrower than the lines side by side (`BoreLineRules.Width`) | there is no room |

A bridge is judged from abutment to abutment, over the junctions on it; one
drawn on from a standing bridge is as long as both for the transmission cable.
`BridgeLines.Problem` is asked by the road tool, the build command, the card,
the console and a replacement alike, so what is offered is what is accepted.

**Where they hang** (`BridgeLineLayout`, `RoadMeshBuilder.AddBridgeLines`):
under the slab, between and beside the beams, under the wings of a box, outside a
deck truss, on brackets at the feet of a maglev's beams, and, where nothing else
stands there, beside the deck's edge. Never lower than the deck's underside the span is checked
with, so the clear height below stays. A line that finds no place there still carries, and is
not drawn. Each in its colour, seen near only.

**A span that opens** has none. The lines go down the piers on both sides of
it and lie under the channel, as cables at real movable bridges mostly do, so
they keep carrying while it is open. The way down is drawn; the price is the
same, for lack of a source for the crossing's own.

**A new bridge**: while drawing in the air, the roads and tracks menus have a
row with one pictogram for each line (`Hud.BridgeLines.cs`), the same choice as in tunnel mode; name and price
of a kilometre on mouse-over. What the design in hand can never carry is
greyed with the reason; what hangs on the bridge drawn, its length and its
room, the hint says before the click. A road's own lines count too.

**A standing bridge**: its card has the same pictograms, lit for those that run
over it, for the deck of the road or track clicked on (a second deck has lines
of its own). A click lays a line over the whole deck or takes it out
(`SetBridgeLineCommand`; the console's `bridges lines`), price and days on
mouse-over. That is works with one lane or track closed
(`RoadWorksKind.BridgeLines`, `RoadWorksRules.OneClosedLane`): the outermost
on the right for the first half of the days, on the left for the second; a deck with one lane closes. Lines
ordered one after another follow in the same closure. A line carries nothing
until the works end (`BridgeCell.LinesPending`, `FinishLines`), and one taken
out stops at once. Not during other works, and not while the bridge is being built or
taken down. The utility tools and a rebuild of the road leave a bridge's lines
as they are and point to the card. As with a tunnel's lines there is no undo of
the works; taking the line out again is works too.

**Carrying.** Nothing flows over a bridge that is down, being built,
replaced or taken down (`BridgeOperations.LinesCut`); a closure to traffic, or
an open span, stops nothing. No building taps the lines on a span, and no house
drains into them; the deck's own rain still runs into a storm drain it carries.
On the bridges of a save from before this the buildings beside them keep their
taps (`BridgeCell.Tapped`), until another bridge is built in their place.

**Changes.** A piece split off or joined keeps its lines, also those being
laid. Widening keeps them. A design that may not carry them is refused as a
replacement, with the reason, until the line is taken out; a narrower
road, if they no longer fit. Bridges that stand, and old saves, keep what
they carry, unbilled and not judged: only what is added is.

### Movable bridges

**Drawn and set** (#564): while a road-built movable span is not shut
(opening, open, closing), its stretch of the road deck is left out of the
road mesh (`RoadMeshBuilder.DeckGaps`), rails, sleepers and stairs with it, and
overhead wires with their masts, conductor rails and noise walls are cut there
(`MovableOpenings.Covers`). The roads' presenter builds the leaves, the swing
span or the lift span from the road's own cross-section, with its lines, rails
and pavements and the girders under it (`RoadMeshBuilder.AddMovableLeaf`), and
`MovableBridgePresenter` moves them (#1765). A click on a
movable bridge opens its panel (`MovableBridgeInspector`): where it is in its
cycle, its openings and the traffic stopped, and its opening rules: on a
boat's request or only at its timetable, whether a waiting train and an
emergency vehicle hold an opening back, and for how long at most (1, 2, 5 or
10 minutes; 5 by default). Each change sends `SetMovableBridgeRulesCommand`;
bans and timetables stay with the console. "Open now" (#617) sends
`OpenMovableBridgeCommand`: one opening, once the span is clear and the rules
allow; while it is asked for, the card says so.

Bridges that open for boats (#39), as along the Chicago River. Three more
types the bridge tool builds (`BridgeStyle` and `BridgeType` `Bascule`,
`Swing`, `VerticalLift`, after the fixed ones so older saves keep their
numbers; Shift+B, `road bridge bascule|swing|lift`):

- **Bascule:** two leaves meeting in the middle, tipping up on counterweights;
  up to 100 m (main span 60 m), EUR 12,000 a square metre. Height limits and
  roads over it count an open leaf, half the span high.
- **Swing:** the span turns on the round pier under its middle (its foundation
  is kept clear of tunnels, #1716) to lie along the channel; up to 160 m,
  EUR 10,000.
- **Vertical lift:** the span rises level between two towers, 40 m
  (`LiftRise`); up to 170 m, EUR 13,000. Its towers are drawn with the road.

Eight more designs (#1765) open in ways of their own. `MovableMotion` (plain
.NET) cuts their deck into pieces and says where each is when the span is so far
open; `RoadMeshBuilder.BridgeMovables.cs` draws what stands and what moves, and
`MovableBridgePresenter` places the pieces:

- **Single leaf:** tips up 80 degrees at one bank, its counterweight in a
  chamber under the fixed deck behind it.
- **Rolling leaf:** rolls back on rounded heels along tracks, its counterweight
  over the road, at least 5.7 m up at any moment.
- **Double swing:** two trussed arms turn on a round pier each.
- **Sliding (`retractable`):** the two halves drop and slide back under their
  own fixed ends.
- **Folding:** three panels fold up like an N on cables from two masts.
- **Curling:** eight panels close to a ring; its triangular railings do it.
- **Tilting:** an arch and a bowed deck turn 40 degrees together about the line
  between their ends. Its road must bow, with its middle wholly beside that
  line (`NotBent` else), and it opens only as high as the bow lifts it
  (`MovableMotion.Gain`), which must be enough for the channel's class.
- **Floating draw span:** the fixed ends lift, and the two floating halves of
  the middle slide back under them. On the sea it goes from the road's height to
  the water's as it opens, and back as it shuts; its hulls always lie on the water.

All stay over their own span, but for a rolling leaf and the corners of turning
arms. A leaf's chamber, the pivots of a double swing bridge and the ends that a
sliding deck goes under take a part of the channel's width. Each has its own
time to open and to shut (`move_seconds`).

Each movable span also costs its machinery (EUR 4 million,
`MovableMachineryCost`) and more upkeep (EUR 100 to 120 a square metre a
year). The designer (`BridgeDesigner.OpenForBoats`) lowers the navigation
channel's headroom to the **closed clearance**, 4 m over still water
(`MovableClosedClearance`), since taller boats ask it to open; the span over
the widest channel is the movable one (without a channel, the longest), and
the rest are the cheapest fixed spans. A channel too wide for the type is
refused (`StyleCannotSpan`). Open, a bascule or a swing leaves the sky clear;
a lift, its rise (`BridgeRules.OpenClearance`). OpenStreetMap's
`bridge=movable` with `bridge:movable=bascule|swing|lift` builds the street
as one (`OsmStreetTags.MovableOf`); movable bridges of other kinds are taken
as bascules.

**Openings** (`Core/Roads/Bridges/MovableBridges.cs`, plain .NET, tested
without Unity). `MovableBridgeSystem` finds the movable spans on the map
(roads built with them, and placed structure assets with a `[movable]` table
such as Tower Bridge; see [ASSETS.md](ASSETS.md)) and runs each once a
simulated second: shut, it carries traffic and boats that fit under it pass;
when a boat that does not fit asks (or the console opens it), it lowers its
barriers and flashes its lights (60 s, Tower Bridge 120 s), waits until
nobody is on the span, opens (90 s; a lift 120 s; other designs their own time), stays open while the boats
pass, and shuts. Road and rail traffic and people on foot wait at the
barriers: the lanes on the movable span are barred (`TrafficSim.SetLaneBarred`,
the same `WaitReason.Barrier` as at level crossings), and those already on
it drive off. Each bridge counts its openings, the time the road was shut,
the boats through and the time they waited, and the traffic held
(vehicle-seconds and the longest queue at its barriers).

**Opening rules** (`OpeningRules`, per bridge, the traffic office's
`roads.traffic`: `SetMovableBridgeRulesCommand`, `OpenMovableBridgeCommand`,
the `movable` console command): on request or only at the times of a
timetable (each opening may start up to 15 minutes after its time); bans in
which no opening starts (`rushhour`: 7:30 to 9:30 and 16:30 to 18:30); at
least 5 minutes shut between openings so the queues clear; at most 15
minutes open (boats still waiting wait for the next); a train or an
emergency vehicle waiting at the barriers or on the span, or due there
within 45 s along its route at the limits of its way (#564,
`TrafficSim.DueAt`), holds an opening back, up to 5 minutes.

**The boats' hook** (#214): `MovableBridgeSession.OnPath(x0, z0, x1, z1)`
gives the movable bridges a straight stretch of a boat's course passes under,
nearest first; `MovableBridgeSession.RequestPassage(bridge, boat, airDraft)`
answers `Clear` (go), `Wait` (keep clear; it opens when its rules allow, ask
again while waiting) or `TooTall` (it never fits, or there is no such bridge);
`BoatPassed(bridge, boat)` once through, so it may shut. A request not renewed
for ten minutes lapses.

Drawn (`MovableBridgePresenter`): the barriers at both ends with their red
lights (the post and arm of `core.europe-railways/level-crossing`, as at
level crossings, the arm stretched to half the deck), and on a road the moving span itself (leaves tipping up from their
hinges, a swing span turning, a lift span rising). Saved by
`roads.movable-bridges` (version 1, see [SAVES.md](SAVES.md)).

**Not yet:** the bridge tool's panel shows no opening
rules (the console sets them).

### Building under bridges

One rule (issue #35, `OverheadClearance` in Core/Roads/Bridges, plain .NET)
for anything placed under a bridge or viaduct: it may stand where it fits
below the underside of every deck over it less the clearance its kind needs,
and never on a support. `OverheadStructures` (Simulation/Roads) reads the decks
from the kept spans (`RoadBridgeSpan`), cut into pieces at most 4 m long, each
with its lowest underside (haunched girders deeper over their piers, an arch
under the deck filling the room down to its springings); a pier or abutment
stands where each span starts and where a run of spans ends, as wide as the
deck and 2 m thick, kept 2 m clear (`pier_margin`). A thicker pier (the shaft
at the end of a long arch, the pier beside a long truss or a span that opens)
moves the spans until it stands clear of what is below too (#1765).

- **Roads and railways** under a bridge are checked where they cross it: they
  pass where the deck clears the height they need ("Crossings" above) and no pier stands
  (`RoadPlan.Problem.Pier`); too close under it, the tool says by how much
  (`RoadPlan.ClearanceShort`). One that runs along under a bridge is checked
  over its whole way, its sides as well as its middle (`CheckUnderBridges`, #1765).
  So is one that crosses at a slant, and the round pier a swing span turns on and the head of
  a column that stands beside a street are in the way as any pier is.
- **Transport facilities** (car parks, depots, stations, lay-bys),
  **public services** and **utility works** are no longer refused merely
  because a road runs overhead in plan: only road on the ground or on an
  embankment runs through them (`TransportEditor.OverlapsRoad(..., underDecks: true)`),
  and under a deck they must fit with `building_clearance` (2.5 m) over their
  roof: "Too tall to fit under the bridge: 1.5 m short of clearance", or "A
  bridge pier stands here". Their height is the model's, or by kind where it
  has none (`TransportEditor.StandingHeight`, `UtilityEditor.StandingHeight`).
- **Placed assets** (props, trees, buildings placed by hand) are left out
  where they do not fit, with the reason on the command; real landmarks
  (unique assets) stand where they stand in reality.
- **Zoned buildings** grow only as tall as fits: under a deck the zone's
  height limit drops to the room left (`ZoneRules.WithMaxHeight`), nothing
  grows with less than 3 m (`BuildingPlacement.MinHeadroom`) or on a pier, and
  the building as shaped is checked again on its graded ground.

Over what is there: a new bridge keeps its clearance over roads and viaducts
below (the height they need over their deck, no pier on them) and over
buildings, services, transport facilities and utility works (their roofs plus
`building_clearance`).

**Monorails, funiculars and cable cars** (#1765, `OtherLines`) and roads keep
clear of each other both ways. A new road passes under a monorail's beam (or
its hanging cars) with the height it needs, or over its trains; its bridge
clears them with `building_clearance` to spare and puts no pier in the
line. A new monorail or funicular is held to the roads, bridges and piers there in
the same way. A funicular and a road may still cross on the level, within
1.5 m, as in a street, and a monorail's piers may stand in a street. A cable car minds
roads and bridges raised off the ground; over the ground its type's own
clearance holds, and near its stations its cabins come down over the street
as before. A monorail's stations and depot yards and a cable car's stations and towers
(`OtherLines.SolidsNear`) stand in the way as buildings do: a road passes under a
raised station with the height it needs, or over it on a bridge, and a depot's beam is
held to the roads as its line's is. Boats pass under a monorail's beam, a funicular's
track and a cable car's cabins over water where they fit, as under a bridge (`OtherLines.AddBeams`).

**Landmark bridges** (issue #571) take part when their asset declares
`[clearance]` (docs/ASSETS.md): their towers, piers and anchorages are
supports, and their deck's underside is a deck, so everything above is
checked under them as under a road bridge, and the service tool no longer
refuses the whole footprint. A new elevated road keeps clear of their
solids and over their deck where it passes above it; one whose deck would
run into a tower or pier is refused with "Runs into a landmark's pier or
tower" (`ObstacleKind.Support`), not told to rise, and a tunnel deep under
a pier passes it (issue #1001). Tower Bridge
(core.landmarks-uk) declares its two river piers, its four towers and its deck. The Ponte 25 de
Abril (core.landmarks-portugal, from Tools/assets/landmarks_portugal.py)
declares its two main towers (190.47 m above the sea, 1,012.88 m apart on
their caissons), the cable bents, Pilar 6, Pilar 7 with its lift, both
anchorages, and the truss's underside from Pilar 7 to the Almada anchorage
(70 m above the water at mid-span, about 60 m at its ends); its north
viaduct declares each pier and the abutment, and its deck's underside along
its curve (a `deck` of `[x, z, underside]` points, issue #591). A new road
under a landmark is checked against its solids and its deck's underside
(`CheckUnderLandmarks`: "A bridge pier stands here", or short of its
class's clearance), curving decks included; a road within 2 m under a
solid's top is on it (the road off the Ponte's Almada anchorage). The
viaduct's declared underside stops 30 m short of where its road lands, so a
road built on from that end at the deck's level is not taken for one
passing under it.

**A city import's road through a landmark's pier** (#1212,
`RoadNetworkEditor.ImportLandmarks.cs`). A long landmark's piers are often
placed by estimate: the Águas Livres Aqueduct's 36 are spaced evenly along
its OSM outline. Where OSM maps a road or track under it, the road really
passes between the real piers, so the import builds it as mapped: a
landmark's tower or pier neither refuses the piece nor asks its bridge to
clear the pier's top (its own piers still keep off the landmark's). The
audit warns (`import-built-over-limit`, `Pier`, "through a landmark's pier
or tower, as mapped"), as the model may show the road through a pier
there; the landmark's pier positions are the thing to correct. The
player's road through a landmark's pier is still refused, and so is an
imported road through a road bridge's pier.

### Airports

A surface road or track is refused where it would run over an airport's
runways with their strips, its taxiways or its buildings (issues #1703 and
#1728; `TakenGround.StopsRoads`, docs/AVIATION.md, "What an airport takes").
Truck docks, vehicle depots, fuel tanks and car parks of more than one level
count as buildings. Aprons, plane stands, apron roads, lorry yards, de-icing
pads and car parks of one level may be crossed, and so may the empty ground
inside the airport's outline. Planes and ground vehicles do not give way to
city traffic there yet, nor it to them. The other way round nothing changes:
an airport or a new part of one is refused on a road that stands. The tool
says "An airport's runway, taxiway or building is in
the way." before the click and the command checks it again
(`RoadNetworkEditor.Airports.cs`). So are a roundabout (its island counts) and
a road made wider, and a goods yard's tracks. A tunnel passes under all of it. A bridge is judged by the
height limits, and is designed round the airport's buildings: the deck over
their roofs, no pier on them. A city import builds its roads as mapped, and
what stands already is never asked again.

A public road, a wider one or a roundabout also keeps 7.6 m from an airport's fuel
farms and tanker racks, as from a goods terminal's tanks (#1728; docs/TRANSIT.md,
"Dangerous goods"); on a bridge or in a tunnel it may pass over or under them.

### Landmark structures carry their own networks

A landmark bridge or viaduct placed as an asset carries what it carries in
reality by itself (issue #591): its `[deck-*]` tables (docs/ASSETS.md) put
its roads, railways and paths into the network when it is placed
(`PlaceAssetsCommand`, `RoadNetworkEditor.BuildLandmarkDecks`), each at its
own level. A deck is ordinary road or railway segments, through a node at
each point of its line, elevated and not graded, marked `LandmarkDeck`
(the placed asset's id; saved in `roads.landmark-decks`): lanes, traffic,
trains, pedestrians and utility lines use it as any road's, and the game
draws nothing of it (no surface, junctions between its own pieces, lamps or
masts: the landmark's model is the bridge).

- **Limits.** A road deck takes `[structure] road_speed_kmh` as its limit,
  a railway `rail_speed_kmh` (a deck may set its own `speed_kmh`), and
  drivers keep to `road_advisory_speed_kmh` as on a tight curve (the lanes'
  `CurveSpeed`): the Ponte's motorway is 70 km/h with 40 advised, its
  railway 60 km/h.
- **Ends.** Each end that joins (`join`) takes the nearest node of its own
  network within the snap radius (8 m) across and 2 m up or down, or splits
  a road or railway of its network passing there at that level; a road on
  the ground under the end does not join it, and a railway never joins the
  road above it. Two assets placed end to end make one road and one railway
  (the Ponte and its north viaduct at Pilar 7). An end left free is a node
  in the air the road and rail tools snap to (below, "Building on from a
  deck's end").
- **Utilities.** A deck's `utilities` are lines along it as under a road
  (`UndergroundModule`s of its cross-section), joining the utility networks
  at its nodes like any road's, so a road with the same lines built up to
  its end connects them across the river. A deck with `network = "utility"`
  is a pipe or cable bridge of its own: its one line (the catalogue's buried
  line for its kind and rating) through joints at its points, each joining
  end taking a point of its network and voltage within the utility snap
  radius (12 m); marked `LandmarkUtilityRun`, removed with the asset, and the
  utility tool's removal leaves it.
- **Monorails** (#592). A deck with `network = "monorail"` carries a
  monorail's beams: it has only its `line` (no preset, speed or utilities)
  and feeds no network of its own, since each monorail is a line the player
  draws (`MonorailEditor`). A monorail drawn along it (within 4 m of its
  line) runs at the deck's height there, its layout standing its piers on
  the deck, and is drawn with no piers or beams of the game's own on it,
  the landmark's model carrying them (`MonorailDecks`, read from the placed
  landmarks, so saves need nothing more). Where the deck is higher than the
  beam would be, the line climbs to it within the monorail's steepest
  gradient, or is refused with that reason.
- **Trams and trolleybuses.** A road deck's preset may be tram track of its
  own (`core.tram-track`, the tram network) or a road with trolleybus wires
  or tram track in it (`core.trolleybus-avenue`, `core.tram-street`,
  `core.tram-avenue`).
- **Ends at the ground.** An end that joins and lies under the map's terrain
  is cut back to where its curve comes out of it (`StructureDeck.TrimToGround`),
  so it ends at the ground for a cutting or tunnel built on (the Ponte
  viaduct's railway, under the road, would otherwise end 9 m inside the
  hillside; the bridge's railway, which runs into the Pragal tunnel, ends at
  the cliff's face).
- **Choices and upgrades** (#823). Where a deck offers them (docs/ASSETS.md,
  "Choices the player makes"), the props tool's deck rows pick its road
  preset, or its railway's tracks, gauge (dual gauge included),
  electrification and power system, before it is placed
  (`PlaceAssetsCommand.Decks`); the asset's card changes them later
  (`UpgradeAssetDeckCommand`, roads.build, or the state's permission for the
  state's road or railway). The new cross-section is put on the deck's own
  segments in place (`RoadNetworkEditor.SetLandmarkDeckSection`), so it stays
  joined as it was, under roadworks; it is refused when a train on it or a
  line routed over it (`RoadNetworkEditor.LinesOverLandmarkDeck`, by
  `BusService.WayOf`) could not run on the new track, when the track joined
  at an end shares no gauge with it, or when that track is powered otherwise
  (supply or voltage) and a vehicle in use neither takes both systems nor
  carries its own power across the joint (`DeckChoices.LineRefusal`,
  `DeckChoices.JoinRefusal`; voltages by `TrainRoutes.SystemFits`, the
  same rule a line's lane filter uses, railway lanes carrying their power
  system as `Lane.Power`). A railway preset id the choices make (dual gauge
  under a long power system) that would pass the 61 bytes a segment keeps of
  it is cut and ends in "~" and a hash of the whole (`RailPresets.Fit`), so
  every id fits a segment and a save; shorter ids are as they were. The choices are the placed asset's (`PlacedDeckChoice`), so a
  moved asset rebuilds its decks as chosen. Deck ends for tools that join
  them: `StructureDeck.EndsOf` (position, height, outward heading, network).
- **Not by the bulldozer.** The road tool's bulldozer leaves a deck: "Part of
  (the landmark): remove the landmark to remove its road" (`BulldozeRoadCommand.RefusedLandmark`),
  as the tool's hint over the deck and by the pointer when it is clicked.
- **Snapping.** A road drawn to a deck's middle node (only the deck's own
  pieces meet there) or onto a deck joins it only at its level, within 2 m
  (`FindJoinableNode`, `FindJoinableSegment`, the road tool's preview alike):
  a street under the viaduct keeps its own end. A deck's free ends are
  joined at any height, as any road's.
- **Bascules.** Tower Bridge's road deck and the Erasmusbrug's run over the
  landmark's `[movable]` span at its level, so the movable-bridge machinery
  (`MovableBridgeSystem.LanesOn`) bars the lanes while the bascules are raised,
  as for a road's own bascule.
- **Price and upkeep.** A deck costs nothing on top of the landmark (it is
  the landmark's), but it is road like any other for upkeep: its length and
  cross-section are in the roads' yearly upkeep (`RoadUpkeepSystem`, by
  owner: the Ponte's motorway and railway are the state's).
- **Moved with the asset.** `MovePlacedAssetCommand` (an id, a position and a
  heading; `props.place`) moves a placed asset; its decks are removed and put
  in again where it now stands, joined to what is there. In the game: the
  props menu's move tool (docs/ASSETS.md, "In the game"). An approach built
  on from a deck's end keeps its joint when the deck's end lands within 8 m
  across and 2 m up or down of it (moved a few metres, turned a degree, or
  turned round in place so its other end takes it); moved further, the
  joint is cut: the approach stays an ordinary road ending in the air where
  it was, and the moved deck's end is free (#925).
- **Removed with the asset.** Removing the placed asset (the bulldozer's
  asset removal, `PlacedAssets.RemoveNear`, `RemoveAll`) removes its decks as
  a demolished road: their segments and the nodes left with nothing; roads
  built up to their ends stay. A deck split by a junction stays the asset's.
- **Every machine alike.** Decks are built inside the placing command, nodes
  and segments take persistent ids in order, and ties between ends to join
  go to the oldest node.

#### Building on from a deck's end

A landmark models only its own span; its approaches (Brooklyn's ramps,
Chenab's approach viaduct, Nanjing's road viaducts, Sydney Harbour Bridge's
northern approach, Padma's link roads) are built in the game with the
ordinary road, rail and path tools, snapped to the deck's ends (issue #925,
`RoadTool.DeckEnds.cs`, `RoadNetworkEditor.DeckEnds.cs`, `DeckEnds` in
Core/Assets):

- **Markers.** While a road, track or path is being drawn, each free deck
  end (nothing built on from it yet) shows a ring at the deck's height, with
  a stroke the way the deck runs out of it; the one under the cursor is
  larger. A joined end is a junction, snapped to as any.
- **Snapping.** The cursor snaps to a free deck end within 16 m across the ground
  (`DeckEnds.SnapRadius`), or within 28 pixels of it on the screen, since a
  deck end high in the air lies on the screen far from the ground under it.
  The point taken is the end itself, at its height. After the first click
  only the ends of the network in hand snap (a road to a road deck, a path
  to a path deck, a track to a railway).
- **The deck's cross-section.** A road started at a deck end takes the
  deck's cross-section when the one in hand is not it
  (`RoadNetworkEditor.DeckApproachSection`, `SameApproach`): the deck's
  preset as the rules give it now, with the deck's driving lanes, or the
  railway's kind, tracks, gauge, electrification and power; not the
  structure's speed limit or the lines along the deck. The roads menu may
  change it before the second click.
- **Height and heading.** It starts as a viaduct (a tunnel from a deck end
  under the ground) at the deck's height, the far end at the height the
  tool sets (`[` and `]`), and leaves the end along the deck's heading: a
  straight road from or to a deck end is bent to carry the deck straight
  on (`DeckEnds.Handles`), as Alt measures from it.
- **Ending at a deck end.** A road, track or path drawn from the ground to
  a deck end in the air is a ramp, whatever slope mode it is drawn in: it
  climbs at one even grade, on the ground or an embankment where low and on
  a viaduct as it nears the deck, and reaches the end at the deck's height
  and heading. Drawn to a deck end under the ground, it goes down the same
  way and is in a tunnel where deep (`DeckEnds.MustTunnel`). The preview
  shows it as planned, viaduct or tunnel, and the price is the ramp's. A
  rise too steep for the road's class or the railway's kind in the space
  given is refused at the cursor before the click, with the length it needs.
- **Stacked decks.** Where decks stand one over another (the Ponte's
  motorway over its railway, their ends at one point across the ground), a
  road's end right at a deck end joins the deck at that end's own height
  (`RoadNetworkEditor.DeckEndAt`), so a road never takes the railway's end.
- **An ordinary network.** What is built is an ordinary road or railway, the
  player's, priced and upkept as any; only the deck is the landmark's.
- **Map imports.** A real map's streets and railways are joined the same way
  (`ImportStreetsCommand`, `StreetImportCommands.DeckEnds.cs`): the
  landmarks are placed before the city is imported, so a mapped way a deck
  carries (along its line, within its half width and 6 m, at its level) is
  left out, the part of a way running onto a deck is cut off where the deck
  takes over, and a way ending within 30 m of a deck end of its network is
  joined to it, at the deck's height (a viaduct up to a deck in the air)
  and along its heading. A street on the ground passing under a high deck
  is not touched. The import's progress bar and its closing notification
  count the ways it left out, cut at a deck and joined to a deck's end,
  each way once (`DeckImportTally`).

Not yet: the Third Tagus Crossing
(three sections on one point and heading, road on top and four tracks
inside, in the private package) is not in this repository.

### Bridges and tunnels carrying more than one kind of transport

A bridge or tunnel stretch can carry a second deck (issue #34): a railway
beside a road on one wider deck, a barrier between (a second cell of the
tunnel underground), or a second level under or over the structure's own,
like the railway slung under the road of Lisbon's 25 de Abril bridge. The
console's `structure add <preset> right|left|below|above` adds one to the
structure where the camera looks (`AddStructureDeckCommand`,
`RoadNetworkEditor.AddToStructure`); `structure` lists what it carries.

- **Each deck joins its own network.** The new deck is a segment of its own
  (a railway preset makes a railway, a road preset a road) with new nodes
  at its ends: lay its approaches with the road tool, so road lanes meet
  roads and tracks meet railways. Its `SharedStructure` names the segment
  whose structure carries it (saved in `roads.shared-structures`).
- **Where it runs.** Beside: the length of the bridge (spans end to end,
  the one holding the longest span) or of the tunnel stretch, its centre
  line half of each deck and a 1 m barrier off the structure's
  (`SharedStructures.SideOffset`). Under: the deck's running surface lies the
  lower deck's clearance plus the deck depth below the bridge's (7.5 m for a
  main line under wire), and only where it stays at least `viaduct_from`
  over the ground or water (`LowerDeckReach`); its ends hang in the air for
  ramps to reach (#164). Over: the upper deck's surface stands the lower
  traffic's clearance plus the deck depth above.
- **Strictest rules.** The structure must suit both decks: the steeper
  grade and tighter curve allowed are those of the stricter traffic (a
  road-and-rail bridge keeps to the railway's grade and least radius,
  `SharedStructures.CheckLine`). A deck under an arch under the deck, or
  over cables, stays or a tied arch, does not fit; nor does one beside a
  bridge whose arches, trusses or girders stand at the deck's edge
  (`BridgeFormSpec.HoldsEdge`, #1765), over trusses or girders beside the deck,
  under a deck truss or a trestle, or one beside that makes a bridge wider than
  its design takes (`SharedStructures.CanCarry`, by the design, #1765). A
  double-deck truss takes its second way inside, on its bottom chords, where its
  trusses are deep enough, and none over it. Tunnels take a second cell beside,
  not a second level. What passes under the new deck keeps its
  clearance (roads, roofs, boats), checked as for any bridge.
- **Price.** Beside: the deck at the span's price per square metre (its
  width and the barrier), plus half the price of taller piers (they are
  widened, not built again). A second level: its deck at the span's price
  times 1.25 (the bracing between decks), no piers. A tunnel cell: three
  quarters of digging its own bore; the fit-out and safety works, upkeep and
  power stay the tunnel's. The deck's own paving or track is paid as any
  road's; bridges take their construction days (#152) like a new bridge.
- **Drawn.** Beside: piers widened under the new deck and a barrier wall
  with a fence between the decks; the structure's towers, cables and arches
  are drawn once, with it. Two levels: a Warren truss each side from one
  deck to the other; the structure's piers carry both.
- **Wires.** Trolleybus and tram wires on a bridge hang from masts on its
  parapets (railway masts too, however near the track); in a tunnel there
  are no masts: the wires hang lower (4.7 m for trolleybuses, 4.5 m for
  trams, railway catenary 0.4 m lower) from brackets fixed to the roof, and
  the bore is sized with room for them (`TunnelProfiles.WiredClearance`).

Splitting the structure's segment (a junction on it) hands the decks it
carries to the piece nearest them; a carried deck split in two stays
carried. The structure cannot be demolished while it carries another deck
(#1765): that deck goes first. Adding a deck is works on the structure: the new
deck is closed until it is built, and the bridge under it half closed.

The Roads menu has four "Second deck" tools (issue #569, `PathToolsHud`):
beside on the right, beside on the left, below and above. Click a bridge or
tunnel: the deck takes the road tool's chosen cross-section
(`RoadTool.Section`), the hint says where it goes, how long it is and what
it costs with its share of the structure and the days it takes, or why it cannot go there, and
the click sends `AddStructureDeckCommand` as the console's `structure add`
does. Before the click the road tool's preview draws the deck at its own
heights, along the line the command would build (`RoadNetworkEditor.PlanDeck`,
the same checks as `AddToStructure` without building, planned again only
when the structure, the section or the network changes; `RoadTool.ShowDeck`):
in the structure colour when it can go there, red with the reason in the hint
when not. Not yet: a single cross-section holding road lanes and tracks (each deck is
its own segment); the barrier is drawn, not a lane strip; carried decks are
not drawn in the road tool's preview, and a lower deck under the same plan
line is hard to pick with the mouse (bulldozing or upgrading takes the
nearer in plan); double-deck tunnels; a roundabout cutting a
structure does not hand its decks on.

## Junction shapes

`IntersectionGeometry.Compute` follows osm2streets: each road is a centre line
with a left and a right edge; where the left edge of one road meets the right
edge of the next one counter-clockwise, both are trimmed back to that point
(plus a 0.5 m margin). Junctions of three or more roads keep a box at least as
deep as each road's half-width; no road loses more than 45 % of its length.
The outline joins the trimmed ends and the kerb corners, counter-clockwise.
The road editor stores the trims on `RoadSegment` and the outline in the node's
`JunctionOutline` buffer.

**Tram corners (#1258).** Each arm with tram track (tram track in a street,
or light-rail track meeting streets) carries its gauge's tightest street
curve and where its tracks lie across it (`IntersectionGeometry.WithTram`).
For each two such arms a tram turns between (10° to 120°; 30° or more at a
two-road bend), the inner track's curve is made as large as the kerb
corners inside the turn allow (the carriageway's edges, not the pavements' far
edges), keeping 1.6 m from them
(`TramCurves.CornerRadius`), never below the track's tightest street curve
(the rules' light-rail curve off the open line, by gauge: #1260) and never
above 25 m; both arms are cut back to where that curve begins
(`IntersectionGeometry.Trams.cs`). So the curve may cross the opposite
lanes, the junction box grows round it, and the cars' stop lines on those
arms stand back behind it. Light-rail track that meets streets no longer
takes the railway room of 25 m there, and the lane network joins its
corners as trams', down to that gauge's street curve. Where that curve still
comes within 1.6 m of a pavement's corner, the kerb and the pavement there are
rounded off (#1325, TRANSIT.md, "The kerb inside a tram corner"). A tram takes a corner
at its curve's speed laid level (at least 10 km/h), not the junction's; a
bend of the street is run by the same rule (#1308, TRANSIT.md, "Tram speed in
curves").

A tram corner may cut an arm back by up to 60 %. A street shorter than 150 m
keeps room for the junction at its other end (#1290,
`IntersectionGeometry.FarRoom`): where a tram corner turns into it there too,
each end keeps to 45 %; otherwise the two cuts together take at most 95 %. So
they never meet, whichever end is worked out first, and an edit at one end
shapes the other again. A fork (below) is drawn no nearer the node than the
trams' curves start on its arms (`IntersectionGeometry.TramTrims`).

Where only two segments meet, one road or track runs on (#837): there is no
margin, so a bend is cut back only as far as its inner kerbs cross and a curve
running through its node not at all; the outline and the drawn plate reach out
to where the outer kerbs (pavement, ballast shoulders) meet, so the outside of
the bend has no notch. Rails, a maglev's beam or a vacuum tube run on across
the plate (on a viaduct at the deck's height), dashed lane lines fit a whole
number of dashes to each segment so they run on with an even gap, a viaduct's
piers stand half a span in from each segment's end, noise walls are joined
across the bend, and overhead wires run straight on with their masts spaced
along the whole line. Trims saved before this keep their margin; the joint
still draws whole, since the plate fills whatever the segments leave.

A piece that bends tighter than it is wide (#1202: merged motorways 30 m
wide on radii of 9 to 12 m) is drawn with each edge on the inside of the
bend stopping at the bend's centre, so the inside closes up into a fan
instead of folding back over the road (`RoadStripShape.InnerLimits`). A
piece whose two junctions' trims meet or pass each other is not drawn: the
junctions cover it (`RoadStripShape.Drawn`).

A bend of one road is drawn with no plate at all (#1130): its strips run
on through the node, each mitred where its two edges meet
(`StripJoints`, `RoadMeshBuilder.Joints.cs`), so a divided road keeps its
median, kerbs, pavements and cycle lanes, and the lane lines between lanes
going the same way run on dashed. This needs the two roads' strips to line
up one to one, kind for kind: where a median or a lane changes width it
tapers across the node; where they do not line up (a lane more or fewer),
or the bend turns more than about 105 degrees, the node keeps its plate.
Where only the low strips differ (a lane more or fewer, a wider shoulder:
two pieces of an imported road, #1103), the raised strips still line up:
each run of lanes between them is carried as one strip, in the surface of
its widest lane, so the median and pavements taper through the node; only
where the medians or pavements themselves differ does the node keep its
plate.

A level crossing is drawn the same way (#1141): the road's whole
cross-section runs over the track, pavements, median and cycle lanes
included. Over the track itself the raised strips come down to the
carriageway's level, in concrete, with a kerb where they drop; the
track's panels and rails lie flush in them, and the ballast lies under
the rest of the node. Barriers stand one per carriageway, over the lanes
coming up to the track only, so a divided road has one each side of its
median and a two-way street a half barrier on each side of the track
(`CrossingBarriers`). A footpath crosses a railway between two staggered
gates on each side. A road crossing tram track of its own has a signal
and a warning sign on each approach.

Two roads leaving a node at a sharp angle are drawn as a fork (#1125,
`RoadForks`, `RoadForkLayout`): side by side until they part, with a gore
between them. They fork where their inner edges would cross further out
than 20 m, or 2.5 times their two half-widths, and never further than a
junction can trim them (45 % of the shorter road): two local streets fork
below about 23 degrees, two avenues below about 31, two footpaths below
about 9. Near the node each road is drawn pushed sideways, away from the
other, its inner edge on the line halving the angle; the push eases out
where the road has parted from the other, and over the last quarter of a
segment too short for that, so its far end stays put. The node's plate
meets the pair as one wide arm. The gore opens from the mouth: painted
with chevrons while it is under 2 m wide, a kerbed island beyond, or
pavement throughout where both roads have a raised strip on that side.
Where only the two roads meet (a hairpin), a turning apron joins their
ends. Only the drawing changes: the trims kept on the segments, the lanes
and the network audit's `acute-arms` finding are those of the junction as
built.

Where only two roads meet (a plain joint, a change in the number of lanes), the car and bus lanes run on in order across the
joint (#1251, `LaneNetworkBuilder.RoadLanes.cs`): the nth lane from one side into the nth lane out, so no two lanes of one
approach cross. Where the road gains a lane, the extra lane is fed from its neighbour, and where it loses one, that lane
merges into its neighbour: on the kerb side (the right where traffic keeps right, the left where it keeps left) unless the lane
edges say otherwise. Bus lanes run on into bus lanes, or into the nearest car lane. Cars change lanes along the road, not at the
joint, wherever the road allows it. Tracks and a junction with three or more roads are laid as before.

Where a road carrying cars or buses both ways meets one whose traffic keeps to the other side (#1729, `SideChanges`), each way
crosses to the other half of the road, all its lanes side by side in their order. The two ends are cut back until that S has a
40 m radius (`IntersectionGeometry.RaiseForSideChange`): about 29 m between them on a two-lane street and 41 m where the lanes
step 7 m sideways, half off each road, never more than 40 m off one, and more off the other where one is short. The two ways
cross, so the junction gets traffic lights by itself, actuated where only the two roads meet; so does a junction of three or
more roads of different sides. A control the player sets there wins, a level crossing keeps its own, and a roundabout's nodes
keep the rule of the ring. A one-way road, a footpath and a cycle track have no side to change and just go on.

A junction's surface stops at its kerbs (#1126, #1127, #1131;
`JunctionCorners`, `RoadMeshBuilder.Corners.cs`). Between two arms at a
sharp angle the kerbs run on until they meet, at a nose, and the space
between the roads beyond it is a gore of pavement (bare ground where the
roads have none), so a sharp bend is a hairpin, not a long arrowhead of
asphalt. The inner pavements of a bend of two unlike roads meet at that
nose too, with no grass between them. Round the outside of a gap wider
than half a turn, the kerb and the pavement run on behind the node: to the
corner where their lines meet, up to three quarters of a turn, and round
the node on an arc beyond that, at the pavement's own width. Where three or
more roads meet, a gap narrower than 60 degrees gets a nose; wider ones keep
a straight kerb across, for room to turn.

A junction's surface stays on its roads (#1200; `JunctionPlate`). It
reaches no further from the node than a fork would let a junction reach (20
m, or 2.5 times the widest road's width). Where a road is cut
back further than that (on a viaduct, where roads do not fork; two unlike
pieces of a road meeting almost in line), the rest of it, to where its own
mesh starts, is a strip of its carriageway along its own curve, so a ramp
curving away is followed, not cut across. Each road's edge is square to its
own line where the surface stops, as its mesh is. Where two roads still
overlap where they are cut back, no kerb or pavement runs between them, and
each is surfaced only up to a line in the middle of their overlap, so the
ground they share is laid once. Nearly straight on (within 30 degrees), the
kerb between two roads follows both edges back to where they meet by the
node, so the outer edge runs on without a notch.

A carriageway splitting (#1200; a motorway's diverge or merge): where
exactly three one-way roads meet, two at a sharp angle and the third within
30 degrees of straight on from them, the pair is not pushed side by side
as a fork is, which made them wider than the road they leave. Each is
pushed out only as far as puts the pair's outer edges on the third's
(not at all on a viaduct or in a tunnel), so the three read as one
carriageway splitting. Both are drawn from where they have parted, each
end square and clear of the other; up to there the junction's surface
covers them once, and a painted gore opens from that point until it is
2 m wide.

Two pieces of a road in line (within 30 degrees) of different widths, a
lane more or fewer, meet without a step (#1200): the wider is drawn from 8
m back for each metre an edge moves sideways, and the junction's surface,
or the strips carried through, taper from the narrower's edges to its own,
within its own width.

No piece of road is laid over another at one height (#1203). A junction's
surface is laid once: its strips stop at a line in the middle of any
neighbour less than a right angle away they still overlap (a ramp curving
off the road it leaves), and a kerb run back to the node is kept only where
the fan to it does not fold over itself. Where two roads' own meshes still
overlap, because a short piece cannot be cut back past 45 % of its length,
each road is raised by its rank (`RoadSurfaceOrder`): streets not at all,
collectors 1.1 cm, avenues and rural roads 2.2 cm, trunk roads and
motorways 3.3 cm, one step more for three driving lanes or more and two for
five, so the main road lies on top, each step higher than markings stand
above the asphalt, so the lower road's lane lines do not show through. A
junction lies at the rank of its highest road, over the ends of lesser
ones; level with the track where track crosses, so the rails run on.

A junction is surfaced as its roads are (#1128): where only paths with no
carriageway meet (pedestrian streets, footpaths) it is paved like them, at
the pavement's height; where only tram track on grass meets, it is grass,
with the edging carried round its outside, and a bend of it carries its
grass and edging through like a road's. A road crossing tram track of its
own lights its signals' two red lamps, flashing in turn, while a tram is
within 45 m of the crossing (#1141, `CrossingBarriers.TramNear`). Tram tracks
in a street cross its junctions in their corridor's surface (#1134, above).

## Street grid

The roads menu's **Street grid** (issue #686; `RoadTool.Grid.cs`) draws a
rectangle of streets with three clicks: a corner, a point along the first side,
and any point on the other side's reach. The corner and the first side snap to
roads, so a grid can start on the road it adjoins, at any angle. It takes whole
square blocks, the nearest number to what was drawn, from 1 to 32 a side
(`Core/Roads/StreetGrid`, tested in .NET).

- **Block size:** 40, 60, 80, 100, 120, 150, 200 or 300 m, from the menu or
  <kbd>[</kbd> and <kbd>]</kbd>. That is the block's length along the first
  side. Its depth across is a second size of the same list, from the menu or
  with <kbd>Shift</kbd> and the same keys (#828): the blocks are oblong when the
  two differ, square when they are equal (`StreetGrid.BlockDepth`; the command
  carries it too).
- **Roads:** the road chosen in the roads menu, with its supplements. To give
  the four streets round the grid another road, choose it, press "Keep the road
  chosen now for the streets round the grid", then choose the road inside.
- **Preview:** before the last click every street is planned as the road tool
  plans one; those that cannot be built are red, and the hint gives the blocks,
  size, price and upkeep. The price adds each street's own plan, so it is an
  estimate where earthworks of crossing streets overlap.
- **Building:** one `BuildRoadGridCommand`, which builds each street as a
  `BuildRoadCommand` does: priced, paid, with the same construction time, and
  following the ground. The whole grid is refused when the city cannot pay for
  its whole bill, each street's road with its earthworks, bridges, tunnels and
  walls (each street's plan, `RoadPlan.TotalCost`; issue #886), before anything
  is graded. A street that cannot be built is left out and the reason says how
  many. State roads need the state's office (`state.roads`); without it a grid
  with the state's roads in it is asked of the state, as a state road drawn is
  (`LobbyForStreetGridCommand`, issue #828: the click leaves the grid to be
  asked for, with the share the city offers, and once granted the state builds
  it all and pays for it, `StateStreetGridCommand`). Ctrl+Z undoes a grid,
  all of it, for a minute after building it (see [UI.md](UI.md), "Undo");
  later, "Clear an area" removes it.

The console and the developer switches use the command's short constructor, a
free square test grid of the default road, which is never sent to other
players.

Not yet: streets on a constant slope or on structures, curved grids, one-way
streets alternating in direction, and planning the grid as a whole (each
street is planned alone).

## Clearing an area

**Clear an area** in the roads menu (issue #689; `AreaBulldozeTool`,
`Commands/AreaBulldoze`) removes what a rectangle holds. Drag it, up to 1000 m
a side. It lies along the map's axes until turned: the rotate key turns it
15 degrees about where the drag began (Shift the other way), before or after
the drag, and the box is then a turned rectangle (`AreaSelection`). Its panel
chooses what to take and counts each kind; what will go is lit. The card by the
cursor says how many things go and what the roads among them give back or cost,
as bulldozing each by hand would (the rest is priced as each goes). Nothing goes
until **Remove** or <kbd>Enter</kbd>; <kbd>Esc</kbd> or a right click drops the
rectangle, then the tool.

| Filter | What it takes | Command |
| --- | --- | --- |
| Roads | Roads and tracks on the ground or on structures, wholly inside | `BulldozeRoadCommand` |
| Roads (drawn platforms) | Drawn platforms with their whole deck inside, an island both faces (#1580), each station's in one go with the track beside them that is wholly inside; those underground go with the Underground filter. They have no filter of their own | `ClearPlatformsCommand` |
| Buildings | Zoned buildings and public service buildings with their centre inside | `DemolishBuildingCommand`, `RemoveServiceBuildingCommand` |
| Props, Trees | Placed assets with their position inside; trees are the placed assets that count as tree cover (`GreenCover.IsTree`) | `RemovePlacedAssetsCommand` |
| Utilities | Overhead power and other overhead lines wholly inside, utility facilities with their point inside, and oil pipeline segments wholly inside (#828) | `RemoveUtilityCommand`, `RemoveOilPipelineCommand` |
| Stops and stations | Transport stops, stations, depots and car parks with their centre inside (the lines that can no longer run go with them); the loading places, stores and lorry gates of freight terminals with their middle inside (#1363; their tracks are under Roads) | `RemoveTransportFacilityCommand`, `RemoveLoadingPlaceCommand`, `RemoveFreightStorageCommand`, `RemoveTerminalPartCommand` |
| Walls and canals | Retaining, flood and quay walls, levees and canals, wholly inside; a wall built with a road or a building's pad goes with that (#828) | `RemoveWallCommand`, `RemoveCanalCommand` |
| Natural woodland | The woods that grow on natural land (the forest stands, 64 m each), with their centre inside: one item for the rectangle, lit stand by stand. Only with a state permit, below; woods on protected land are never taken (M13 wave 2) | `ClearWoodlandCommand` |
| Underground (off at first) | Road and rail tunnels, buried utility lines, utility galleries and underground malls, wholly inside | `BulldozeRoadCommand`, `RemoveUtilityCommand`, `RemoveUtilityGalleryCommand`, `RemoveUndergroundMallCommand` |

Each thing goes by its ordinary command, so refunds, demolition costs, the vote
on a protected building and the player's offices are as when it is removed by
hand. Things none of the player's offices may remove are counted and left out;
a territorial office's limits are checked as each command applies, and a
refusal shows at the pointer ([UI.md](UI.md), "Refusals at the pointer"). One
confirmation removes at most 500 things (`AreaSelection.MaxItems`); drag again
for the rest. Where one thing lies exactly on another (a tunnel under a road
along the same line, a tree and a prop at one point), only the one a command
can name goes, and the panel counts the other.

**Drawn platforms** (#1580, `AreaBulldozePlatforms`). A platform lines stop at
stays, as when it is removed by hand, and so does a landmark's and one the
rectangle cuts; the track beside a platform that stays stays too, and the panel
counts them. Where the platform goes and its track is not wholly inside, or is
not the player's to take, only the platform goes. The parts on a platform go with
it, and its station when it has none left. Platforms give nothing back; their
track is refunded as any. Monorail stations' platforms and those of old stations
go with their station (Stops and stations).

The card by the cursor gives the whole price (`AreaBulldozeBill`): what the
roads give back, what buying back each facility under a project concession costs
(as `RemoveUtilityCommand` does first), what the owners of private buildings in
use are paid ([design/LAND.md](design/LAND.md), "Demolition"), the survey fee of
each protected building, and, for woods that need a permit, the replanting fee.

Overhead lines, utility facilities and oil pipelines are on by default (the
Utilities filter; #828). A line or facility the state owns is counted and left
out, as for the underground ones.

**Natural woodland and the state's permit** (M13 wave 2, decision 7). The
municipality has no permit to clear the woods that grow on the land. Without
one, the woods inside the box are left out and the reason is shown by the
cursor and in the panel ("a stand of natural woodland stays: clearing it needs
a state permit"), and the button by the hint, "Ask the state to build this",
asks the state for the permit as for a state road (`LobbyForWoodlandCommand`,
`WoodlandPermit`). The permit costs the city a **replanting fee** for each
hectare cleared (the ruleset's `road_costs.woodland.replanting_per_ha`; a stand
is 0.41 ha, less what is already built over or felled), shown with the woods that stay, on the card by the cursor and in the
panel before asking; the city pays all of it when the state grants the permit,
whatever share it offered, so the share coin is not shown on this ask. The state refuses woods of more than 500 stands (about
200 ha) in one permit, and never touches protected land's woods. Granted, the state clears the box as itself
(`StateClearWoodlandCommand`, saved in a waiting request as the proposal
payload `state.woodland`: two corners and the turn). Whoever holds the state's
say (`state.oversight`, god mode) clears at once (`ClearWoodlandCommand`).
Cleared woods are felled and the city, which paid the fee, sells the timber (issue #1823; the state's own
clearing without a fee brings the city nothing), and they grow again from bare
ground as a felled stand does (`WoodlandClearing`); there is no undo for them. While
they regrow, households near them lose a little quality of life (up to the ruleset's
`road_costs.woodland.wellbeing` points, 4 by default, which is two points of
satisfaction; the bare stands within 250 m count, nearer and barer more), fading to
nothing as the canopy closes (`ForestStands.RegrowingNear`,
`ForestrySession.QualityPenaltyAt`, read with the other quality penalties in the
monthly household step). Whoever holds the state's say clears without the fee, but the
neighbours mind it all the same.

**Undo.** What an area bulldoze takes can be put back with Ctrl+Z for a
minute (`AreaClearUndo`): the props and trees (undo kind 13; #828) stand again
where they did, for nothing, unless one of the same kind is there already (a
building whose basements a tunnel now crosses is refused, #1688). The
stops, stations, depots and car parks (kind 14), the walls (15) and the canals
(16) are built again as by hand, where they stood and as they were drawn, for
nothing: undo is free within the minute, like every undo. Taking them down gave
no money back, so building them again for nothing leaves the city's money as it
was before the bulldoze (the commands' `Free` flag; never sent); what hung on them does not come back (a stop's lines, a wall's
gates, a canal's locks and gates). A street stop drawn along its street comes
back as drawn (#1552), with its stretch, layout, berths, boarding, price and own
crossing: every machine keeps the drawing with the undo's proof as the stop goes
(`StreetStopDrawings`, `UndoLedger`). Where its street has changed or another stop
was drawn there since, it is an ordinary stop. Drawn platforms (kind 52, #1580,
`RestorePlatformsCommand`), each station's as one entry, come back whole with the
track that went with them: the track laid again as it was
(`RoadNetworkEditor.LayAgain`), the station, its platforms, its parts and their
links (`ClearedPlatforms`); what the track gave back is paid again, and it is
refused where something was built in the track's way since (a road, a track, or a
part of a goods terminal, as the guard of any new track has it, #1646; what stood
beside the track before the clearing does not count, `FreightStood`), or where
track that stayed beside a cleared platform has been cut or removed. The parts of freight terminals (kind 36,
`RestoreAreaFreightCommand`, #1363) go back as they stood, in the same terminal
with its number, name, hours and train; not a loading place whose track was taken
too, nor one where something else stands now. Each kind is its own
undo entry, so
Ctrl+Z goes back through them one at a time, the last first. What else it took
cannot come back: a demolished building's people have gone, and a removed
road or line is paid and refunded as a demolition. After the minute nothing
can be put back. Roads, tracks and street grids built by
hand can be undone for a minute after building them, with their price back (see
[UI.md](UI.md), "Undo"); after that, removing them is a demolition, at its
cost. Roundabouts and the other road tools have no undo.

Not yet: putting back other roads and tracks, buildings and the rest.

## Replacing in an area

**Replace in an area** in the roads menu (issue #692; `AreaReplaceTool`,
`UI/Hud/AreaReplaceHud.cs`) swaps one thing for another over a rectangle,
dragged and turned as for clearing. The panel shows a picture for each thing the
rectangle holds with how many of it there are, and under them a picture for
each thing the one picked may become; the names are on mouse-over. What would
change lights up, the card by the cursor counts and prices it, and the button
or Enter confirms. One go replaces at most 500 things.

| What | A row is | It may become |
| --- | --- | --- |
| Roads and tracks | One preset, wholly inside. Roads whose strips were changed by hand are a row of their own | Another preset of the same network: a road for a road, tram track for tram track, a railway for one of its kind. A road changed by hand may go back to its preset |
| Trees | One species of placed tree | Another tree |
| Props | One model of placed prop | Another prop |
| Natural woodland | Broadleaf or conifer stands, their centre inside | The other kind |

The choices are the road, track and prop menus' own, greyed there and here for
the same reasons (the date, an achievement, the state's office). A railway may
also become the formation the track tool holds, picked there by its rows of
tracks, power and gauge. Roundabout rings, gauge changers, landmarks' decks,
landmarks, ports, and props with a shop, a helipad or an opening span of their
own are left alone.

**Roads** are rebuilt as by the upgrade tool (`ReplaceRoadsCommand`, a
`SetCrossSectionCommand` each: price, earthworks, roadworks and rules). The
city pays for all of them or, when it cannot, for none; the wood they fell
counts together for the state's permit (#1823). What is the place's
rather than the type's stays (`AreaReplace.Keeping`): the lines under the road,
lamps turned off, noise walls, trolleybus wires where buses still run, a slip
road's mark, tram track's gauge, and the way a one-way street runs. A road the
player's offices may not change, or may not make what is picked (the state's
roads and motorways), is counted and left out. The command names the roads by
points, so every machine changes the very roads that were lit.

**Trees and props** are free, as placing them by hand
(`ReplacePlacedAssetsCommand`). Each keeps its place, heading and size; where
the new one may not stand, the old one stays and the reason shows at the
pointer.

**Natural woodland** needs the permit that clearing it needs, above, at the same
replanting fee a hectare and with the same limits
(`LobbyForWoodlandSwapCommand`; the state then does it,
`StateSwapWoodlandCommand`, saved in a waiting request as the payload
`state.woodland-swap`). Whoever holds `state.oversight` swaps at once, without
the fee (`SwapWoodlandCommand`). The wood stays a wood (`WoodlandSwap`): each
stand keeps its age and how fully it is stocked and leaves no bare ground, so
the neighbours do not mind. Woods on protected land stay as they are.

**Undo** (Ctrl+Z, for a minute) takes a whole go back at once: the roads to what
they were, with what the paving cost (not the earthworks), as for the other
changes of cross-section; the trees and props to their old asset, and woods
swapped at once to their old kind (`AreaReplaceUndo`, undo kind 25). Woods the
state swapped on request are the state's doing and have no undo.

The rules are in `Core/Roads/AreaReplace.cs`, what the rectangle holds in
`AreaReplaceFinder`; tests `AreaReplaceTests` and `AreaReplaceCommandTests`. The
console's `replace` lists and replaces the same way.

Not yet: replacing buildings, utility lines or stops, and asking the state to
rebuild its own roads over an area.

## Roundabouts

A roundabout is a ring of one-way road segments round a central island, with
a node wherever a road joins it, as OpenStreetMap and osm2streets model them
(`junction=roundabout` ways). The ring's segments carry a cross-section whose
preset id starts with `core.roundabout-` (`RoundaboutDesign.IsRing`); that is
all the lane builder needs, so saves need nothing new.

Sizes (`RoundaboutDesign.Spec`, after UK DMRB CD 116 and Portuguese practice;
inscribed circle diameter is kerb to kerb across the ring):

| Size | Across | Ring | Apron (setts) | Footway | Ring speed |
| --- | --- | --- | --- | --- | --- |
| Compact | 26 m | 1 lane, 5.5 m | 1.5 m | 2.5 m | 30 km/h |
| Single-lane | 36 m | 1 lane, 6 m | 2 m | 2.5 m | 30 km/h |
| Two-lane | 50 m | 2 lanes, 4.5 m | 1 m | 2.5 m | 40 km/h |
| Turbo | 46 m | 2 lanes, 5 m, 0.3 m divider | 1 m | 2.5 m | 35 km/h |
| Signalised | 60 m | 2 lanes, 4.5 m | 1 m | 2.5 m | 40 km/h |

The design is part of the ring's preset id (`core.roundabout-two-lane`,
`-turbo`, `-signalised`; `RoundaboutDesign.TryDesignOf`), so saves need
nothing new for these either.

- **Spiral markings** (two-lane and signalised rings,
  `RingLaneDiscipline.Spiral`): where a road leaves the ring, the outer ring
  lane must leave with it, and the inner lane keeps its place or spirals out
  into the outer lane beyond; elsewhere each lane keeps its place. The inner
  lane leaves too only by a two-lane exit's inner lane. An entry's near-side lane joins the outer ring lane and
  its other lane the inner one (A/B Street's lane matching). Drawn as the
  lane line sweeping out to the outer kerb on each ring segment that ends
  where a road joins.
- **Turbo** (CROW's basic turbo, `RingLaneDiscipline.Turbo`): the lanes are
  kept apart by a low kerbed divider (a 0.3 m buffer strip), so drivers pick
  their lane before entering; the same turn rules as the spiral.
- **Signalised**: every ring node where a road enters gets traffic lights
  instead of give way, with stages built as at any signalled junction (the
  entry and the ring before it take turns); the junction page's signal
  settings apply to each node.

Each ring segment also draws its wedge of the central island: grass a little
above the footway, behind a kerb, from the circle's centre to the inner edge
of the apron, so the island closes into a disc.

Traffic goes round anticlockwise where it drives on the right and clockwise
where it drives on the left (by the area the ring's centre lies in, #1729), the footway always outside. A standing ring whose
side is changed is turned round where it is (`RoadNetworkEditor.TurnRingsRound`): its roads and kerbs stay, its lanes run the
other way. Each ring segment
spans at most a quarter turn (a cubic Bezier is then a circle to 0.03 %), so
bend nodes are added between roads that join far apart.

`RoadNetworkEditor.BuildRoundabout(point, size)` (the roundabout tool, O, and
`BuildRoundaboutCommand`): the centre snaps to a junction within 12 m (which
the roundabout replaces), or to the nearest point of a road within 8 m (which
it splits), or stays on open ground (roads drawn to the ring later join it at
a new node like any road). Every road that reaches the ring's centre line is
cut there and joins the ring at a node; road inside the ring goes. The ring
takes the class of the biggest road that joins it (never a motorway) and
carries their utility lines round under the footway, and their trolleybus
wires over it. Cut pieces keep their bridges and tunnels,
sharing a tunnel's upkeep and load by length, and the drawn street stops whose
whole stretch lies clear of the ring (#1608); one the ring reaches is an old
street stop from then on. `PlanRoundabout` works
this out without changing anything, for the preview; it refuses a ring off
the map or in water, on a bridge or over a tunnel, on tram track, crossing a road that would pass too
close without joining, with two roads joining too close together (less than
4 m of ring between their kerbs), or leaving a stub shorter than 8 m between
the ring and a junction just outside it.

**Redesigning a roundabout** (issue #737, `RoadNetworkEditor.Redesign.cs`,
`RingGeometry`): the same call at a point within a ring the game built (its
island included) takes that ring away and builds the design asked for round
the same centre, so the roundabout tool, the junction page's row on a ring's
node, `road roundabout <size> here` and a request to the state all do it. The
centre is that of the circle the ring's segments lie on; a ring whose nodes
have been moved off a circle by more than 0.75 m is refused, as is the design
it already has (unless a piece of the ring is missing: it is then built whole again). Its roads are cut back to a bigger ring. To a smaller one they
are carried on along their own curve; one that would pass the new ring by, or
meet it at too steep a slant, is drawn anew over its length, keeping its shape and
moved over towards its end. The design is refused where that road is on a bridge, in a
tunnel or a landmark's, or would come to lie in water, over another road or more than
12 m from where it ran (`RingGeometry.MaxStray`). The new stretches are graded,
and are in the earthworks. The new ring keeps the old one's street name, utility
lines, trolleybus wires and state ownership; the roads keep their names, age,
lane controls and the filters at their far ends. The owner pays the new ring
less what taking the old one down gives back (a demolition's price,
`RoadCostRules.DemolitionCents`). One-way rings of an imported city are plain
road and are not recognised.

What the player set at the old ring's junctions
([Junction settings](#junction-settings)) goes to the new ring where the same road
joins it (#1653, `CarryRingSettings`). The road keeps its lanes; the new ring's
roads into and out of the junction stand for the old ones, their lanes counted
from the outer kerb. What does not fit is dropped, and a notice at the roundabout
says so (`RoundaboutPlan.SettingsDropped`): settings where no road joins (a bend of
the ring) or whose road does not reach the new one, rules for a lane the new ring
has not, and lane connections and turn bans the lane connector would refuse there
(`LaneNetworkBuilder.FittingLaneRules`). There is no undo, as for the first ring.

## The lane network

`LaneNetwork` is flat arrays of plain structs, so it copies straight into
NativeArrays or blobs for jobs.

- **Lanes** (`NetLane`): one per strip, its curve in travel direction between
  the junction trims, length, width, speed limit, surface, who may use it
  (`VehicleMask`), the junction it leaves and the one it reaches, and the turns
  leaving it (`TurnsFrom`). Sidewalks run Start to End and are walked both ways.
  `Key` survives rebuilding while the segment and the lane index stay.
- **Turns** (`NetTurn`): from the end of one lane to the start of another
  through a junction: straight, left, right, U-turn, crosswalk, sidewalk
  corner. Vehicle turns follow A/B Street: every compatible pair, U-turns only
  at dead ends, lane markings honoured, merging left and right turns matched
  lane to lane in order, and the filtering undone if it would strand a lane.
  Turn curves are A/B Street's: a quadratic through the point where the lane
  lines meet, or a cubic when that point is outside the junction. Pedestrian
  turns (A/B Street's walking turns) join neighbouring sidewalks round the
  corner and cross each road; bends between two roads get no crossing.
- **Conflicts**: two turns conflict when their paths cross or they merge into
  the same lane (not when they start from the same lane); sidewalk corners
  never conflict. `ConflictsOf(turn)`.
- **Movements** (`NetMovement`): turns grouped by the road they come from and
  the road they go to (or one crossing), with a conflict bit mask per junction.
- **Control** (`NetJunction.Control`, `NetArm.Rule`): none for bends and dead
  ends; roundabout on a ring node (the ring is major, the road joining it
  yields); no signals at a fork or join of one-way motorway or trunk roads
  (three arms, one in and two out or two in and one out, #1243): a fork flows
  freely, and at a join the road with fewer lanes (then the lower speed limit,
  then the sharper angle) gives way; signals where three or more arms are arterials or motorways; priority
  for the bigger road where smaller ones join it (minor roads yield, or stop
  when the major road is 70 km/h or faster); uncontrolled between equals,
  where the ruleset's rule applies (priority to the right in Portugal).
- **Signal stages** (`SignalStage`): A/B Street's greedy assignment, then
  every stage is filled with whatever else fits. Every movement gets green in
  some stage and protected movements never conflict. Green 25 s (longer when a
  crossing needs time to walk across at 1.2 m/s), amber 3 s, all-red 2 s, in
  integer milliseconds of movement time; `StageAt(junction, ms)` gives the
  current stage. Each junction has an offset so they do not switch together.

### Single and gauntlet tram track (#1263)

A tram strip may run both ways (`LaneDirection.Both`, `LaneType.MayRunBothWays`),
as a railway track may: single tram track. It is one `NetLane` that comes
into and leaves a node by either end (`LaneNetworkBuilder.IsTwoWayTrack`), and
two traffic lanes, one each way, keyed apart by `TrafficNetworkAdapter.ReverseKeyBit`,
both with the tram wire. `TrafficNetworkAdapter.Result.RoadLane` now has an
entry for both of them (before #1263 the second way of a two-way railway track
had none, so the entries after it were one out). Where it meets double track
each way runs into the track of its own way. A tram has nothing to choose
there, but its wheels pass a switch, so both turns carry one (#1279,
`LaneNetworkBuilder.MarkLoopEnds`; `TrackSwitch.Loop`), and the two roads are
cut back for a curve of 26 m (`IntersectionGeometry.RaiseForTramLoops`, about
8 m each; before, the track jumped sideways at the node). `NetLane.Gauntlet` marks such a strip in a road
built from a gauntlet preset (`TramForms.IsGauntlet`, the preset id), drawn with
four interlaced rails (`RoadMeshBuilder`, `TramForms.RailOffsets`). The
presets are `core.tram-single-track` (track menu) and `core.tram-gauntlet-street`
(road menu); docs/TRANSIT.md, "Single track, gauntlet track and tram-trains",
has the rest.

**In the lane editor (#1280).** A tram strip that runs both ways has a switch
beside its directions, a picture of four interlaced rails: lit, the strip is
gauntlet track, and the strip's own cell shows the picture instead of the two-way
arrow. It can be plain single track again, in a road of the gauntlet preset too
(`CrossSectionEdits.SetGauntlet`). A strip says so itself (`LaneSpec.TramForm`,
`TramStripForm`) only when it differs from its road's preset, so roads already
built are as they were; `CrossSection.TramForm` gives how a strip is laid. Turned
one way or made another kind of strip, it is no gauntlet. `core.roads` version 10
saves it, and a road file says `light-rail both 3.2 setts gauntlet`
([MODDING.md](MODDING.md)).

### Turn pockets

**Drawn** (#563, `RoadMeshBuilder.Pockets.cs`): where the lane network built a
pocket (`NetLane.Pocket`), the road mesh cuts it into the median: the strip is
at carriageway level beside the lane it widens out of over the pocket's
length, a widening wedge of it over the taper, with a kerb along the cut and
a dashed line between the pocket and its lane. A shared turning lane is
already at road level and is left as it is. A segment is drawn again when
the lanes give it other pockets (a new road at the junction).

Before a junction a road widens into a turn pocket for the turn across the
oncoming traffic (left where traffic keeps right, right where it keeps left),
where the cross-section has room for it: the innermost driving lane has a
median or a shared turning lane beside it at least a driving lane wide
(2.75 m: the avenue's median and the collector's turning lane, not the 2 m
medians of the trolleybus avenue or the expressway). There is a pocket only
where the junction has three roads or more, a road with driving lanes out to
turn into on that side and another to carry on along, the lane's markings
allow the turn, and the road is not a motorway (`LaneNetworkBuilder.Pockets.cs`).

- **Geometry**: 15 m of taper, then 30 m at full width (`PocketTaperMetres`,
  `PocketStorageMetres`), beside the parent lane over the median, ending at
  the junction. A median serves both ends of its road, so each pocket takes at
  most half the lane, minus a metre; under 20 m in all there is none.
- **Lane** (`NetLane.Pocket`): a driving lane of its segment, listed after the
  cross-section's own lanes (inside `SegmentLaneStart[s] .. [s + 1]`), with
  `Index` the strip it takes the room from, `PocketParent` the lane it widens
  out of, `PocketTaper`, no `FromJunction`, and a key of its own
  (`LaneNetworkBuilder.PocketKey`). `Curve` is its full-width stretch.
- **Turns**: the pocket takes the turns across the traffic, and the driving
  lanes of its road going the same way lose them (bus lanes keep theirs). A
  pocket with nothing to turn into after all keeps every turn, and a lane
  keeps its turns if it would have none left.

The road is not drawn any wider yet: the pocket lies over the median as drawn.

### Junction settings

The player can change what the game chose, per junction (`JunctionSettings`,
`RoadJunctionSettings` on the node) and per road meeting it (`ArmSettings`,
`JunctionArmSetting` buffer). Both are saved (`core.junctions`) and read by
`LaneNetworkBuilder` through `NetworkInput.Node.Junction`; the default changes
nothing. The player sets them on the junction's card, on its Rules page
(issue #483, `UI/Hud/JunctionHud.cs`): the junction tool (J) opens the card on
the junction it picks, on that page, and so does the card's Edit. A point the
tool picks along a road opens the road's card on a "Toll or crossing" page.

Splitting a road keeps these settings (#1626). When a new road joins or
crosses it, or a roundabout cuts it, the junctions at its two far ends keep
what was set there for it: right of way, crossing, turn on red and stop line,
lane connections and turn bans, and the player's signal stages. They name the
road by its entity, so `JunctionEditor.CarryOverSplit` hands them to the piece
that still meets each junction (`JunctionCarryOver`, Core); the pieces keep the
road's direction and lane order, so lane rules keep their lanes. A road with
both ends at one junction becomes two roads there: a lane connection goes to the
piece its lane is on, and what is set for the whole road to both. The new
junction starts with the game's choices. Undoing the new road takes it away and
leaves the old one split, settings and all. A settings buffer is read only at
the two end nodes, so big imports are not slowed. Lost still: settings of a
junction the roundabout replaces. A ring that is redesigned hands on those at its
own junctions ([Roundabouts](#roundabouts), #1653).

Track taken up and laid again when a platform island is resized keeps them at
its two ends (#1653, `RelaidJunctions`, from `IslandBuilds`). The settings go to
the new track where it meets the same junction and leaves it the same way. It may
run the other way round than the piece it replaces, or have other lanes, so lane
rules follow the lane (`JunctionCarryOver.LanesOnto`); one whose lane is gone is
dropped, as is what was set for two tracks that became one there. When the new
track cannot be laid, the old pieces are new roads too and get theirs back, the
junctions between them included. Once the resize succeeds, what was set at the
junctions between the pieces, where the tracks part for the island, goes with them.

- **Control**: no control (give way to the right, or the ruleset's rule),
  priority road, all-way stop, traffic lights, toll barrier, toll gantry
  (`NetJunction.PlayerControl` marks a player's choice). Lights also work
  between two roads, as a signalled crossing; tolls need exactly two.
- **Priority road**: the major pair defaults to the biggest roads (or the
  straightest pair); each road can be set to major, give way or stop.
- **Signals**: green time per stage (5 to 120 s) and cycle offset, for green
  waves.
- **Crossings** per road: automatic, zebra (drivers give way, on a priority
  road too), unmarked (no priority: people wait for a gap) or none. A zebra on a straight road makes a node there.
- **Tolls**: a price per vehicle, paid to the road's owner (issue #1788): the
  municipal budget (`fee:tolls`) where every road at the toll is the city's;
  on the state's roads the state keeps it.
  A barrier stops every vehicle (12 s by default); a gantry charges at full
  speed. Route choice weighs each cent as 3 s.
- **Roundabout**: the page's row under the controls rebuilds the junction as a compact,
  single-lane or two-lane roundabout (`SetJunctionRoundaboutCommand`), through
  the roundabout tool's own `BuildRoundaboutCommand` centred on the junction,
  priced and paid the same. It needs a junction of three or more roads; on
  a ring's node the design it has is lit, and another rebuilds it (#737). A size that does not fit (the roundabout tool's checks:
  water, a bridge or tunnel, a road or junction too close, roads joining too
  close together, tram track) is greyed with the reason underneath, and the
  command refuses it with the same reason. Built, the ring replaces the
  junction and the card closes. There is no undo, as for the other choices.
- **Ready designs** (issue #727, `JunctionPresets`, Core): large tiles at
  the top of the junction's page, each placed in one click, the one in force
  lit, what it does for the traffic as its tooltip. Traffic lights (actuated,
  a zebra crossing on every road, the game's stages and timings), a priority
  junction (the game picks the main road from the roads' classes, give-way
  signs on the others, a zebra on every road) and a mini roundabout (the
  compact ring above, greyed with the reason when it does not fit). Each
  needs three or more roads; a turn-on-red sign and the transit priority are
  kept. Beside them, the mean wait at the junction since the roads last
  changed (`JunctionDelays`), and after a design or a reset the wait before
  it, so the player sees what it did (this session only, not saved).
- **What the traffic suggests** (issue #728, `JunctionAdvice`, Core;
  `JunctionAdvisor`, Commands): a row with a lightbulb on the junction's card and
  on its Rules page shows the change that would shorten the waits most, the mean
  wait now, the one estimated after it, and a tick that does it; what it is,
  for which road and its price on mouse-over. On the Rules page the button of
  the change is outlined too. Nothing is suggested on a ring, at a toll, a
  motorway or a level crossing, with fewer than three roads, or where one road
  only splits; an hourglass shows until 50 vehicles have been through since the
  roads last changed, a tick when nothing would help much.
  - *Read*: each road's vehicles in its busiest 300 s of movement (or the
    kept hours there are, `WaitHistory`), shared out by the turns taken since the roads
    last changed (`TurnCounts`, not saved); the lanes, signs and signal timings
    from the lane network. Flows are per hour of movement, not of the calendar.
  - *Changes*: another pair of roads as the main road (up to two lanes in each);
    actuated lights; adaptive timing for fixed-time lights; the inner lane of a
    road painted for the turn across the oncoming traffic; a road of one lane in rebuilt with a
    turning lane down its middle, which becomes a pocket
    (`TurningLaneEdits`); a roundabout, the smallest that does it and fits.
    Crossings and stages the player set are left as they are.
  - *Estimate*: gap acceptance with the critical gaps of the Highway Capacity
    Manual for signs, its headways for a stop on every road, Webster's cycle and delay
    with opposite roads going together for lights, HCM 2010's entry capacity
    for a ring; the wait shown is the measured one scaled by the ratio of the
    two estimates. A change is suggested when it saves 3 s a vehicle and 15 %;
    works count as 0.5 s (paint), 2 s (turning lane) or 3 s (roundabout, or taking lights away) worse
    than they are. People crossing, trams and queues from the next junction are
    not in it: it is an estimate, and the wait measured after the change is the answer.

- **Lane connector** (issue #160, `UI/Hud/LaneConnectorHud.cs`): the
  junction card's Lanes page (#483). Each road's
  lanes coming in are a lane strip (`LaneStrip.Build`), looking towards the
  junction as a driver arriving sees them; pick one and each road's lanes going
  out (looking away) are lit where they are joined to it and outlined where they
  could be; click one to join or part them. The junction's connections are drawn
  over it while the page is on screen, the picked lane's in yellow. What the player sets overrides the
  game's connections lane by lane; the rest stay as the turn markings and the
  merging filters made them (`LaneNetworkBuilder.MakeVehicleTurns`).

  The rules are kept per node, in order, as `JunctionLaneRule` (a road entity and
  the lane's index in its cross-section at each end, either one "any"; join or
  part; the vehicles it is for, none for all), saved by `core.junctions`
  (version 6) and read into `JunctionInput.LaneRules` (`LaneRule`, by segment
  index). `LaneConnections.Apply` (Core, plain .NET) applies them to the
  junction's possible connections (`LaneLink`: every turn the lanes allow, the
  game's marked): every join first, then every part, so a ban wins. Parting for
  some vehicles only takes them off the connection. A turn pocket is named by the
  index of the strip it takes its room from. The store is shared with turn bans
  (issue #161): a rule with "any" lane is a movement rule, and the lane
  connector's reset (`ResetLaneConnectionsCommand`) leaves those; the junction
  panel's reset drops them all.

  Checks (`LaneConnectionProblem`, worst last): a lane that is not there, lanes
  that cannot be joined (kinds that do not meet, a U-turn away from a dead end,
  a railway turn sharper than a switch, a banned turn), two lanes from one road
  running into one lane, or crossing on their way to one road (only where the
  player added a connection: the game's own straight-on merges stand), and a
  lane left with no way on or in. `SetLaneConnectionCommand` refuses a change
  from a merge on, with the reason; the builder ignores a junction's rules that
  strand a lane (a road rebuilt since) and keeps the game's, setting
  `NetJunction.LaneProblem` (`PlayerLanes` says the rules are in use). The
  command tries the change on the junction alone (`LaneNetworkBuilder.JunctionOnly`:
  the node, its roads and their far ends, whose turns at the node are the same),
  and stores only what differs from the game. Rules whose road is gone are
  ignored, and those on lanes no longer there are dropped at the next change.
  Not yet: clicking lanes in the world (the panel's strips do it), and keeping
  rules on the right lanes when a road is rebuilt with lanes added or moved
  (they follow the lane index).

- **Turn bans** (issue #161, `Core/Roads/Lanes/TurnBans.cs`): a movement, from
  one road to another (the same road for a U-turn, where the junction has one:
  dead ends and tram loops), banned for every vehicle or for some ("no left
  turn for lorries", buses exempt). On the junction page, below the roads (at
  junctions of three roads or more), each road coming in has a row: its arrow,
  then a button per way on pointing the way it leaves. Clicking one goes round:
  banned for every vehicle, for lorries only, for every vehicle but buses,
  allowed again; a ban set another way (a policy, a command) is lifted by the
  next click. A refused ban says why under the rows.

  A ban is a movement rule in the lane connector's store: a `Disconnect` rule
  with any lane at both ends (`TurnBans.Ban`), for the vehicles it names, none
  for all. Saved with the rest (`core.junctions` version 6: no format change).
  A ban for every vehicle takes the movement away before the lane markings are
  read (`LaneNetworkBuilder.RemoveBannedMovements`): a lane marked only for
  banned movements (a left-turn lane under "no left turn") counts as unmarked,
  so it gets the junction's other ways on instead of none; a lane whose every
  turn is banned keeps them (old saves, rebuilt roads). A ban for some vehicles
  takes them off the movement's connections (`LaneConnections.Apply`), and the
  traffic network closes those turns to them (`Turn.ClosedTo`, classes car,
  lorry, bus, bike: `TrafficNetworkAdapter.ClassesOf`; taxis route as cars).
  The pathfinder skips a turn closed to the searching vehicle's class
  (`Pathfinder.Find(..., vehicle)`, `AgentProfile.ClassFor`: a lorry drives as
  a car and is told apart by length). A ban for every vehicle wins over the
  lane connector's joins, which then cannot be made ("a banned turn").
  `LaneNetworkBuilder.SetTurnBan` refuses a ban on a movement the junction does
  not have, or one leaving a lane with no way on (`LaneStranded`) or a road
  reached from nowhere (`LaneUnreached`): a ban closes a movement, not a road
  (make the road one-way for that). Lifting a ban is never refused.

  For other code (policies such as heavy-traffic bans, M7): in the simulation,
  `LaneConnectionEditor.SetTurnBan(em, node, fromRoad, toRoad, vehicles, banned,
  out problem)` (checked as above; bumps the road version, so lanes, traffic
  and routes rebuild) and `LaneConnectionEditor.TurnMovements(em, node)` (every
  movement and whom it is banned for); in plain .NET, `TurnBans.WithBan`,
  `BannedFor`, `Movements` and `Check` on a rule list. A policy that bans many
  junctions should set them in one tick, since each change rebuilds the lane
  network. Not yet: bans by time of day (the lane network is built once per
  road version; a timed ban would close turns in the traffic network by the
  clock instead), signs drawn at banned movements, and the hierarchical route
  layer for a class some turn is closed to (those trips keep the plain search).

- **Modal filters** (issue #168, `Core/Roads/Lanes/ModalFilters.cs`; drawn
  by `JunctionFurniturePresenter`, #564: a row of `core.europe-starter` bollards
  1.6 m apart across the carriageway 2 m back from the junction, 1.1 m apart
  under the road-closed sign for a closure, and for a bus gate the
  `core.europe-signs/bus-gate` sign at both kerbs with the carriageway open): bollards,
  bus gates and closures where a road meets a junction, which stop through
  traffic for some modes and let others by, as in a low-traffic neighbourhood.
  On the junction page each road's row ends with a filter button; clicking it
  goes round: bollards (people and bicycles pass; cars, taxis, lorries and buses
  do not), a bus gate (buses pass too), closed to every vehicle (planters, a
  pocket square: only people pass), no filter. A filter set another way (a
  policy's own set of vehicles, `ModalFilterKind.Custom`) is taken away by the
  next click. A refused filter says why under the roads.

  A filter is kept on the road segment, per end (`RoadModalFilter`: the
  `VehicleMask` stopped at its start node and at its end node), and saved in
  its own section (`core.modal-filters`). The lane network builder reads it as
  `NetworkInput.Segment.FilterAtStart`/`FilterAtEnd` and applies it last, after
  the lane markings and the player's lane rules
  (`LaneNetworkBuilder.ApplyFilters`, `LaneNetworkBuilder.Filters.cs`): every
  turn into or out of the filtered road at that junction loses the vehicles the
  filter stops (`ModalFilters.Through`), and is taken away when it carries no
  vehicle at all. A lane coming in on any road there that has lost its every
  way on for some of them gets a U-turn back onto its own road for those
  vehicles only (to the nearest lane the other way), as at a dead end: drivers
  turn round at the filter, so homes and shops on the filtered road are still
  reached, from its other end. The traffic network closes the turns to the
  classes stopped (`Turn.ClosedTo`), and the
  pathfinder routes round. People always pass (walking turns are not touched);
  trams and trains are never stopped; taxis drive as cars, so a filter that
  stops cars stops them too (`ModalFilters.Normalize`). Emergency vehicles
  drive as cars and are stopped too: removable bollards for them are not
  modelled yet.

  A filter needs a road with traffic both ways (`ModalFilters.CanFilter`), so
  the vehicles turned back are not caught between the filter and the road's
  far end: `SetModalFilterCommand` refuses one on a one-way road (taking a
  filter away is never refused). Splitting a filtered road keeps each end's
  filter at its end; the new node between the pieces has none. A road later
  rebuilt as one-way keeps its filter (vehicles then cannot turn back: take it
  away). The junction page's reset keeps filters: they are the road's.

  For other code (a low-traffic neighbourhood policy, M7): in the simulation,
  `ModalFilterEditor.Set(em, node, road, stopped, out problem)` (bumps the road
  version, so lanes, traffic and routes rebuild; set many in one tick),
  `ModalFilterEditor.Get`/`KindAt` and `All(em)` (every filter: road, node,
  vehicles); in plain .NET, `ModalFilters.Stops(kind)`, `KindOf`, `Normalize`,
  `Through` and `CanFilter`. Not yet: a filter part-way along a road in one click (for now, make a node
  there first with the junction tool, a crossing or a toll along the road, and
  filter one of its two roads: traffic turns back at it from both sides), filters by time
  of day (school streets), camera-enforced bus gates that fine drivers, and the
  hierarchical route layer, which car routes skip once any turn is closed to
  cars (as with turn bans).

### Low-traffic neighbourhoods (#735)

The roads menu's neighbourhood tool (the tree picture) keeps through traffic
out of an area. Click round it and close it on the first corner; Esc or a right
click takes the last corner back. While you draw, the streets it takes light up
with the filters it would put up, and the hint says how many ways through stop
and how much further residents drive (`LowTrafficEffect`). Two pictures choose
bollards, with bus gates only on streets a bus line drives, or bus gates on all.

- **Which streets.** The municipality's local streets with their middle in the
  area. Collectors, main roads and state roads stay as they are. A street can be
  in one neighbourhood only.
- **Where the filters go.** As the district policy puts them (`LowTrafficPlan`,
  [POLITICS.md](POLITICS.md) "Policies"): each street is still reached by car from
  one side and none leads through. Filters already standing count, so no street
  is shut in between two. One-way streets take no filter; the hint counts those
  that still lead through.
- **A traffic order.** `PlaceLowTrafficSchemeCommand` is the traffic office's
  (`roads.traffic`) and in force at once, like a single filter; the policy for a
  whole district goes through the council.
- **The map mode** (Low-traffic neighbourhoods, with the transport lenses) draws them and
  lists each with the traffic on its streets before and now, in vehicles an hour.
  The button beside it (`RemoveLowTrafficSchemeCommand`) takes away the filters it
  put up; filters changed since stay.
- Saved in `traffic.low-traffic-schemes` ([SAVES.md](SAVES.md)).

Not yet: changing a neighbourhood's area once made (remove it and draw it
again), filters by time of day.

### Lorry routes (#736)

The roads menu's lorry brush (the truck picture) paints what lorries may do:
a lorry route, no through lorries, no lorries, or no order. `[` and `]` size the
brush, and the roads it would change light up under it
(`SetLorryRoutesCommand`, the traffic office's; free). The junction panel's
lorry button goes round the same orders for one road.

- **With no route** in the city, lorries go anywhere they are not banned.
- **Once there is one**, the municipality's other local streets and collectors
  become "no through lorries": lorries still deliver there, but do not cut
  through. Arterials and the state's roads stay open. A road's own order wins
  over this rule (`LorryBans.UnderRoutes`), and so does a district's ban.
- **The lorry map mode** colours the routes, the access-only streets and the
  closed roads, with their lengths. Clicking a row takes up the brush with it.
- **Signs** stand where a road's order starts: the route sign, no through
  lorries, no lorries (`JunctionFurniturePresenter`, `LorryBans.NeedsSign`),
  behind the speed sign and mirrored on roads where traffic keeps left.

How the lanes and routes read the orders is in
[design/TRAFFIC.md](design/TRAFFIC.md), "Lorry bans".

Commands: `SetJunctionCommand(point, settings, alongRoad)`,
`SetJunctionArmCommand(point, towards, arm)`, `ResetJunctionCommand(point)`,
`SetJunctionRoundaboutCommand(point, size)`,
`SetLaneConnectionCommand(point, fromTowards, fromLane, toTowards, toLane, connected)`
`ResetLaneConnectionsCommand(point)`,
`SetTurnBanCommand(point, fromTowards, toTowards, vehicles, banned)` and
`SetModalFilterCommand(point, towards, stopped or kind)` (permission as for the junction:
`roads.traffic`, the state's office where a state road meets it).

Traffic side matters in two places only: presets are mirrored, and which turn
is the easy, near-side one follows from the geometry. Lanes are matched by
their position across the road, never by "left" or "right" words, so the same
code serves both sides.

### Reversible lanes and roads taken in turns

Issue #926. Two ways to share road space between the two directions:

- **A reversible lane** runs one way for part of the day and the other way
  for another part. Only a lane for general traffic can be reversible. The
  player sets its hours each way, such as against its drawn way 06:00–10:00
  and its drawn way 15:00–19:00; the two may not overlap. Outside both it is
  closed (red crosses at both ends). Left unset, it runs its drawn way the
  rest of the day. When the hours change, the lane closes to both directions, waits until it
  is empty (and at least 15 seconds), then opens the other way. Routes and
  traffic follow the way it runs now: the lane network is rebuilt with the
  lane turned round, and no one changes into a closed lane. Each road's
  reversible lanes show their way with either **lane signals** on gantries
  (green arrow, red cross, amber while it clears) or a **moveable barrier**,
  a line of low blocks between the two directions that moves across when a
  lane changes way.
- **A road taken in turns** is one lane both ways, like a narrow bridge.
  Signals at both ends let one direction through, then, after an all-red
  time long enough for the last vehicle to cross, the other. A green waits
  until the other direction has cleared the road. Joined pieces with no
  side roads count as one road. The player sets each way's green, 10 seconds
  to 4 minutes (40 seconds until set); the first piece of the road says
  which. Route planning adds the average wait at the signals to entering the
  road each way (red² ÷ (2 × cycle) seconds, so the way with the shorter
  green waits longer).

**Setting them.** When building, the **lane editor** has them beside the
selected lane: a toggle making it reversible, its hours each way, barrier or
signals, and a toggle making the road taken in turns with its green each
way. Every road the road tool then builds gets them (they stay for the next
road, and a change to the strips clears them). On a built road's card, the
**Lane directions** page has a button to make the road taken in turns, a
clock button for each general lane making it reversible (06:00–10:00 the
other way to start with), a button to choose barrier or signals, and one to
take them all off. Under them are the hours and greens. Each control shows
the day as a bar, the drawn way in one colour and the other way in
another, with each way's start and end stepped by 15 minutes, and each
green stepped by 5 seconds. The scope row applies them to one piece, the
run, or a dragged stretch. `SetLaneControlCommand(point, kind, strip, gear,
from, to, also, drawnFrom, drawnTo, greenForward, greenBackward, directions)`
sends them (permission `roads.traffic`). With `directions`, a road only
counts where it runs along that way; one drawn the opposite way has its
lane and greens mirrored, and one across it is left alone. The time is the
city's clock of the day; the schedule is the same every day.

**Landmark decks** declare them on a road deck:

```toml
reversible = ["forward 1 06:00-10:00", "backward 1 15:00-19:00"]
reversible_by = "barrier"   # or "signals" (the default)
alternating = true          # one lane taken in turns
```

Lanes are named by the way they are drawn along the deck's line and their
place counted from the middle of the road (1 is the lane next to the other
direction), so the same deck works whichever side traffic drives on. The
Auckland Harbour Bridge's middle carriageway has a moveable barrier; the
Victoria Falls Bridge is taken in turns.

**From OpenStreetMap:** `oneway=alternating` gives a road taken in turns;
`oneway=reversible` or `reversible=yes` makes every lane reversible, running
backward in the hours `oneway:conditional` gives (`-1 @ (12:00-20:00)`, or
the rest of the day after `yes @ (...)`). With no hours tagged,
drawn-forward lanes run backward 12:00–20:00 and drawn-backward lanes run
forward 06:00–12:00. Tagged or not, the player can change them after; `lanes:both_ways=1` without a left turn in
`turn:lanes:both_ways` makes the middle lane reversible rather than a
shared turning lane. Its hours come from `lanes:backward:conditional`, or
the rest of the day after `lanes:forward:conditional`, or else (a default)
backward from noon to midnight.

Code: `Core/Roads/Lanes/LaneControl.cs` (the rules), `LaneControlTags.cs`
(declarations and tags), `Simulation/Roads/LaneControlEditor.cs`,
`LaneControlSystem.cs` (runs them each tick, after the lane network and
before traffic), `LaneControlSaveSection.cs`. A road with no controls builds
exactly as before.

Not yet: a lane both reversible and on a movable bridge span may be closed
by either; a vehicle heading for a place on a reversible lane itself may be
sent to the other side when the lane turns round; routes ignore the short
time a lane is closed while it clears; schedules do not vary by weekday;
the upgrade tool does not carry the lane editor's controls to a built road
(its card sets them); a lane has one stretch of hours each way a day; deck
keys give only the hours against the drawn way.

## For traffic code

Read the singleton, never cache it across ticks:

```csharp
LaneNetworkSingleton lanes = LaneNetworkSystem.Get(entityManager);
LaneNetwork network = lanes.Network;              // replaced, never changed, after each road edit
int lane = network.NearestLane(p, VehicleMask.Car, out float t);
foreach (int turn in network.TurnsFrom(lane)) { /* network.Turns[turn].To ... */ }
```

Traffic moves on its own `TrafficNetwork` (Core/Traffic).
`TrafficNetworkAdapter.Build(network, priorityRule, pedestriansFirst)` turns
the lane network into one: one intersection per junction, one lane per strip
something travels along (medians, verges, shared turn lanes and tram track are
left out), the same turns and conflicts, stop signs on yielding approaches,
the roundabout entries as give-way lanes, and the signal stages converted to
ticks. `Result.TrafficLane` and
`Result.RoadLane` map lanes between the two, and each traffic lane's `RoadId`
is the road lane's `Key`.

A turn pocket is a traffic lane of its own (`Lane.PocketOf` names the lane it
widens out of) from the junction before, as its parent lane: its path follows
the parent, drifts across over the taper and runs along the pocket. No turn
leads into it (#563): the traffic network makes it its parent's lane-change
neighbour on the side it widens to (`TrafficNetworkBuilder.LinkPockets`), and
vehicles whose turn leaves from it change across from the start of its taper
on (`Lane.PocketChangeFrom`, `TrafficNetwork.ChangeOpenAt`), as routes plan
it (a lane change, as between any two lanes). Nobody changes into a pocket by
choice, only when the route needs it; a vehicle queued short of the taper
waits there without giving up. Trips never start or end on a pocket
(`LaneLocator` leaves them out).

`lanes.Segments[s]` and `lanes.Nodes[j]` map back to the road entities. When
the road version changes, match vehicles to their lanes again by `NetLane.Key`.
Movement code owns how vehicles move, queue, yield and follow signals; this
code owns what the lanes, turns and rules are.

**How high traffic is drawn** (#1746). A road's mesh lies above the road's
line: the carriageway and every other low strip (cycle tracks, parking,
shoulders) 0.25 m over it, pavements, verges, medians and buffers a kerb of
0.15 m higher, at 0.40 m. The line is the ground under a road that lies on
it, and the road's own height on a deck or in a tunnel. The heights are one
rule, `RoadSurfaceLevels` (Core/Roads, Unity-free, tested by
`RoadSurfaceLevelsTests` in .NET): the road mesh lays its strips by it
(`RoadMeshBuilder.AsphaltY`, `PavementY`, `IsRaisedStrip`), and each traffic
lane carries the level of the strip it runs on (`Lane.SurfaceOverLine`, set
by `TrafficNetworkAdapter`). The traffic presenter draws everything that
moves on a lane at that level over the ground or the lane's own height
(`TrafficPresenter.OnLane`), so wheels stand on the asphalt and feet on the
pavement, on streets, decks and in tunnels alike. Through a turn the level
goes from the first lane's to the second's (`TrafficNetwork.SurfaceOverLine`):
a corner between two pavements is walked at the pavement's height, and on a
crossing people keep the pavement as far as the kerb, come down the dropped
kerb's 0.7 m ramp, cross on the carriageway and go up the other ramp
(`RoadSurfaceLevels.OnCrossing`, with the same kerb and ramp the mesh draws).
Trams and trains alone are drawn at the line whatever lane they are on
(`RoadSurfaceLevels.RunsAtTheLine`), because their wires, platforms and
conductor rails are all measured from the track's line; a bus on a street's
tram track stands on its paving like the cars beside it. Two kinds of lane
have level 0 for everyone: a landmark's deck, whose line is the model's own
running surface (`NetworkInput.Segment.ModelDeck`), and walkways that are no
road's (a plaza's, a lift's), drawn on the ground. Parked cars and
motorcycles, the inspector and the cameras that follow a vehicle or a person
use the same place.

## Costs and ownership

Every road has an owner, from the ruleset's road classes (`owner` of the
class that names the `game_class`): by default trunk roads, expressways and
motorways are the state's and every other road the municipality's. In god
mode the state can sell a whole class (or kind of railway) to the
municipality, a region or a company, or buy one back (issue #330, "National
assets" in [POLITICS.md](POLITICS.md)); from then on the new owner builds,
changes and pays for it.

| What | Who may | Paid by |
| --- | --- | --- |
| Build a road (`BuildRoadCommand`) | `roads.build`; a state road needs `state.roads` | Its owner |
| Rebuild it (`SetCrossSectionCommand`, `RebuildStreetCommand`, upgrade tool U) | `roads.build`; `state.roads` when it is, or becomes, a state road | The new owner |
| Build a roundabout (`BuildRoundaboutCommand`) | `roads.build`; `state.roads` when it takes in, or becomes, a state road | The ring's owner, for the ring alone; redesigning one (#737), less what the old ring gives back |
| Remove it (`BulldozeRoadCommand`) | `roads.demolish`; `state.roads` for a state road | Its owner |
| Set a junction or a toll (`SetJunctionCommand`, `SetJunctionArmCommand`, `ResetJunctionCommand`) | `roads.traffic`; `state.roads` when any road at the junction is a state road, or for a toll or crossing along one | Nothing to pay |
| Make a junction a roundabout from the junction page (`SetJunctionRoundaboutCommand`) | `roads.traffic`; `state.roads` when any road at the junction is a state road, or the ring takes in or becomes one | The ring's owner, for the ring alone; redesigning one (#737), less what the old ring gives back |

In normal play only the central government holds `state.roads`, so the
mayor cannot build, change or remove trunk roads and motorways (their
pictograms are greyed, "the state's"), nor set the control, priority,
signals, crossings or tolls where one meets a junction (the junction page
greys them); with the god-mode cheat the player
holds the state's office too and may. The checks run on every command
through the governance permissions (docs/GOVERNANCE.md).

Prices (`Core/Roads/RoadCostRules.cs`, `RoadCosts.cs`), all from the
ruleset's `road_costs` table (docs/RULESETS.md), in euros:

- **Paving**: every strip's area times the road structure under it (per
  class for strips that carry vehicles: €60/m² local to €110/m² motorway;
  €25/m² under pavements, verges and medians) plus its surface (asphalt €45,
  concrete €70, setts €120, calçada €90, gravel €12, earth €4, pavers €60).
- **Street trees**: planted strips at €150/m² (a tree every 10 m).
- **Pipes and cables** per metre: water main €450, gas €250, fibre €80,
  low voltage €150, medium voltage €300, sewer €900, storm drain €800,
  district heating €1 800.
- **Tram track** €1 500 per metre of track, **wires** €600 per metre of tram
  track and €400 per metre and direction of trolleybus wires.
- **Charge points** at the kerb: €3 000 (AC 7.4 kW), €6 000 (AC 22 kW),
  €35 000 (DC 50 kW), €90 000 (DC 150 kW).
- **Noise walls** (issue #111): €350 per square metre of wall face (a 3 m
  wall on both sides is €2 100 a metre of road), 1 % of that a year to keep.

A 12 m local street comes to about €1 100 a metre, €3 400 with water,
sewer, storm drain, low voltage and fibre; a motorway about €3 900 a metre
before earthworks and viaducts, which are priced as before (terraforming,
`RoadEngineering.ViaductCost`) and paid by the same owner.

- **Building** is refused when the city cannot afford the whole bill: the
  road with its earthworks, bridges, tunnels and walls (`RoadPlan.TotalCost`),
  checked before anything is graded or paid. The same holds for a street grid,
  a roundabout (its ring with the ring's earthworks,
  `RoadNetworkEditor.EstimateRoundaboutEarthworks`), a rebuild (what grows
  with the new earthworks, `RoadNetworkEditor.PlanCrossSection`) and parallel
  roads and lines (issue #886). The road tool shows the full price and the
  yearly upkeep while drawing. The sums are worked out in one place,
  `RoadBills` (`RoadCents`, `GridCents`, `RoundaboutCents`, `RebuildCents`), and
  the commands check the balance against exactly what the card shows.
- **Asking the state** (issue #829, from #608): what the municipality may not
  build itself is asked of the state from the tool instead, with the share of
  the cost the city offers, as a state road drawn is: a roundabout that takes
  in or becomes a state road, or would take a line of the state's
  (`LobbyForRoundaboutCommand`), a state road rebuilt, or a town's road whose
  buried lines of the state's the rebuild would change (`LobbyForRebuildCommand`),
  a street grid with the state's roads in it (above), and a cable or main of
  a layer the ruleset gives the state laid under a road (the utility tool's
  road-module mode, `LobbyForRoadLineCommand`). Once granted, the state builds
  it and pays for it (`StatePays`; the `State*` commands, saved as proposal
  payloads `state.streetgrid`, `state.roundabout`, `state.rebuild` and
  `state.roadline`; a permit to clear natural woodland, `state.woodland`, is
  asked the same way from the area bulldoze, above, and one to swap its trees,
  `state.woodland-swap`, from "Replacing in an area", and one to fell more than a
  hectare of wood for the city's own works, `state.felling`,
  [design/FORESTRY.md](design/FORESTRY.md) "Building in the woods"), and settles what it really spent; a work it can no longer
  build there is reported instead.
- **Felling the wood** a road, track, roundabout or wider road takes is part of
  its price, by the hectare as with the area bulldoze (issue #1823); above
  1 ha in one work the city needs the state's permit first.
- **Rebuilding** pays only for what grows (extra paving, added pipes, track,
  wires, chargers), plus 15 % of the new paving when the lanes change;
  nothing is paid back for what goes.
- **Upkeep**: surfaces' yearly upkeep per m² times the class's wear (local
  1.0, motorway 2.0), and 1 % a year of pipes and cables, 3 % of track and
  wires, 4 % of trees, 8 % of chargers. `RoadUpkeepSystem` re-prices the
  network when it changes and books the city's share monthly as
  `upkeep:roads`.
- **Demolition**: within a day of building, what was paid for the road
  comes back (a mistake undone); afterwards removing a road costs 5 % of its
  price. Segments remember when they were built (`RoadBuilt`, saved in
  core.roads version 5) and, from version 7 (issue #543), what their owner
  paid and over how many metres (`RoadBuilt.PaidCents`, `PaidMetres`; a
  split piece gets its share by length): drawn roads, parallel strands,
  rebuilt cross-sections and roundabout rings note it, so a road built free
  (the scenario editor, the console's test grid) gives nothing back. Roads
  from older saves count as old; one saved dated but before version 7 is
  refunded at its price, as then. The console's free demo town
  (`utility demo`) builds only in the scenario editor or with the
  unlimited-money cheat.
- Money: the city's roads go to `construction:roads` and `refund:roads` on
  the municipal budget, earthworks to `construction:ground`. The state's
  budget is not modelled: what it spends is totalled in
  `GameSession.StateRoadSpent`.

### Wear and repairs

Roads wear out (`Core/Roads/RoadWear.cs`, stepped hourly by
`Simulation/Roads/RoadWearSystem.cs`). Each segment keeps a wear from 0
(new) to 1 (worn out); its condition is 1 minus that.

- **Age**: every road wears out in 40 years with no traffic at all.
- **Traffic**: once an hour the road vehicles on each segment are counted,
  light (cars, vans, bikes) and heavy (lorries and buses,
  `AgentProfile.IsHeavy`), and turned into vehicles an hour (at 10 m/s, at
  most 2 000 a lane). Each puts standard axles on the road, a car 0.0004, a
  lorry or bus 1.2 (the fourth-power law), against what a lane of its class
  is built to carry over its life: a local street 300 000, a collector or
  rural road 1 million, an arterial 5 million, a trunk road 15 million, a
  motorway 40 million. The surface's `WearRate` scales it (setts and gravel
  wear faster). A busy arterial comes up for repair in about ten years.
- **Maintenance put off**: while the roads department has a backlog
  (budget shares, `DeferMaintenance`), roads wear faster, up to twice as fast
  with a month's upkeep or more behind.
- **Speed**: below 60 % condition road users slow down (potholes, ruts), up to
  30 % slower on a road worn out: the loss is put on each lane
  (`TrafficNetwork.SetWearLoss`), cars and buses all of it, bikes half as
  much again, people on foot and trams none.
- **Repairs**: once a day the roads department starts resurfacing the worst
  roads under 45 % condition, two at once plus one per 200 segments. Each is
  phased road works (`RoadWorksKind.Repair`, see "Construction and roadworks"): half the road
  closed at a time, for `RoadWorksRules.RebuildDays` of its carriageway's
  width; when the works end the road is new. Resurfacing costs the new surface
  per m² of carriageway (driving, bus, turning, parking and cycle lanes) plus
  8 a m² of milling, paid up front on `repairs:roads`. The city's roads wait
  while it cannot pay or the department has a backlog; the state's are
  repaired at the state's expense. Roads under any works do not wear.
- **Ground settlement** (#572): each hour a road reads the worst settlement
  class of the groundwater works' cells under it (`RoadWearSystem.SettlementClassUnder`).
  When the ground sinks a class further under it while it lies there, its
  surface breaks to at least that class's wear (`RoadWear.SettlementWear`:
  slight 0.45, cracked paving, 2.5 % slower; moderate 0.6, broken kerbs and a
  stepped surface, 10 % slower and due for resurfacing; severe 0.85, a sunken
  road, 22.5 % slower), once per class (`RoadWearCell.SettledClass`). The
  slowdown reaches the lanes as wear does, and resurfacing lifts it: the new
  surface is laid over the ground as it lies and breaks again only if it
  sinks further. Ground that had stopped sinking breaks nothing new (a road
  built over it).
- The `roadwear` console command shows how worn the roads are, how many slow
  their traffic and the repairs under way or waiting for money. Saved in
  `roads.wear` (see SAVES.md).

Not yet: frost heave and winter potholes, wear on junctions, a road's
condition in its inspector and as a map overlay, the player choosing which
roads to repair, and patching (cheap, short repairs) before resurfacing.
- The scenario editor builds and removes for free.
- `road cost [metres]` in the console prices the chosen road item by item.

## Streets from OpenStreetMap

A map of a real place keeps its streets in `streets.osm` (see
[MAPS.md](MAPS.md#streets)); a new game that imports the existing city
builds them with `ImportStreetsCommand` (Commands/StreetImportCommands.cs).
The work is split in three, the first two free of Unity and tested in plain
.NET (`OsmStreetsTests`):

**Tags to lanes** (`OsmStreetTags`, after osm2streets' `lane_specs_ltr`).
Each way gives a profile, every strip left to right looking along the way,
laid out for the game's traffic side (forward lanes on the right, or on the
left in left-hand traffic; `:left`/`:right` tags are sides of the drawn way):

| OSM | Becomes |
| --- | --- |
| `highway` | The class: motorway, trunk, primary/secondary (arterial), tertiary (collector), residential/unclassified/service/living_street/busway (local), track (rural), pedestrian (footway). `*_link` take their road's class. Footways, paths, cycleways and bridleways only with `OsmStreetOptions.Paths`; parking aisles and driveways only with `Driveways`; steps never |
| `oneway`, `junction=roundabout` | One-way (motorways and roundabouts are, unless `oneway=no`); `-1` runs against the way |
| `lanes`, `lanes:forward/backward`, `lanes:both_ways` | Lanes each way (odd totals give forward the extra one); both_ways is a shared turn lane in the middle. Untagged: one each way (two on a two-way motorway, two one-way on motorways and trunk roads); one lane both ways is two narrow lanes |
| `turn:lanes`, `:forward`, `:backward` | Turn markings per lane, in the drivers' order (so the backward list is reversed); ignored when the count does not match |
| `busway`, `busway:left/right/both`, `bus:lanes`, `psv:lanes` | Bus lanes: the kerb lane on that side becomes one when there are others that way, else one is added; `opposite_lane` runs against a one-way street; `designated` lanes in `bus:lanes` |
| `cycleway`, `cycleway:left/right/both` (+ `:oneway`, `:width`, `:surface`) | A bike lane beside the traffic, or a track behind parking and a kerb; `opposite_*` against a one-way street |
| `parking:left/right/both` (+ `:orientation`), `parking:lane:*` | A parking strip, 2.2 m parallel, 4.5 m diagonal, 5 m perpendicular |
| `sidewalk`, `sidewalk:left/right/both` (+ `:width`, `:surface`) | Sidewalks, outermost; `separate` keeps one, as the footway drawn beside the street is not imported. Untagged: both sides, except on motorways, trunk and rural roads, links, service roads, tracks and busways |
| `shoulder` (+ `:width`) | Shoulders; motorways and trunk roads get them untagged (a hard shoulder on the kerb side) |
| `width` | The carriageway: the motor lanes share what the fixed strips leave, never under a lane's least width |
| `maxspeed` (numbers, mph, `PT:urban`-style zones, `zone30`, `walk`, `none`), `maxspeed:type`, `source:maxspeed` | The speed limit (capped at 130 km/h); untagged, by kind (120 motorway, 90 trunk, 50 in town, 20 living streets and service roads, 30 tracks) |
| `maxspeed:lanes` (+ `:forward`, `:backward`), `maxspeed:forward`, `maxspeed:backward` | Each lane's own limit (#923), in the drivers' order; with no `maxspeed`, the street is signed at the higher way's limit and the other way's lanes at theirs |
| `motor_vehicle`, `motorcar`, `hgv`, `psv`, `motorcycle`, `bus`, `taxi`, `bicycle` (+ `:lanes`, `:forward`, `:backward`) | Who may use each lane (#926): `no` keeps them off (`hgv=no`: no lorries), a narrower key overrides a broader one (`motor_vehicle=no` with `motorcycle=designated`: a motorcycle road); a lane `designated` for motorcycles, buses or taxis in a `:lanes` list is theirs alone; `access=no` lets on only those named |
| `surface` | The paving of every carriageway strip (`sett` setts, `paving_stones` pavers, `gravel`/`compacted` gravel, `dirt`/`ground` earth...) |
| `bridge`, `tunnel` (not `building_passage`), `layer` | The street's level |

Every imported street gets the cross-section id `osm.street`; streets
with the same lanes share one (`OsmStreetSections`).

**Ways to pieces** (`OsmStreetNetwork`). Ways are split where they share a
node (OSM's junctions), clipped a metre inside the map (a cut is a dead
end), and junctions closer than 9 m (the editor's least segment is 8 m)
merged into one, as osm2streets collapses short roads; a
loop is split half way round. A merged junction stands at the middle of
the junctions on its most important way (a railway or motorway, then
trunk, arterial and down), so a track or main road through it stays
straight and the lesser streets bend to meet it (#1115). Two streets
between the same two junctions, one of them shorter than 18 m (a service
loop beside a street, a road beside a railway between two level
crossings), join those junctions into one rather than leave two arms
lying over each other. Lines are simplified (Douglas–Peucker, 1 m),
kept at least 9 m between points, and fitted with as few cubic curves as
stay within 1 m of the OSM line and turn no more than 45 degrees in all
along the curve; each keeps the line's direction at its ends, so streets run on
smoothly. The junctions' shapes come from the cross-sections that meet, as
for any road (see Junction shapes).

A bridge that crosses another street without meeting it is **lifted**: its
ends and points stand one level (the most clearance any road needs, the
deck and half a metre, about 6.5 m by default) above the ground for each
level it needs: one above the highest street it crosses, not its OSM
`layer` (an order, not a height: a viaduct of layer 4 over streets on the
ground is one level up). The streets leading to it climb to it, unless one
is too short to (under 120 m a level) and the bridge has more room before
what it crosses: then the bridge lands there, on the ground, and that
stretch of it is its own ramp up (`OsmStreetNetwork.Landings`). A landing
leaves no piece shorter than 9 m: a crossing that near the far end is
passed by the ramp itself, as one piece (#1248; a 1 m piece was refused as
too short and its join lost). The ramp tops out short of what it crosses,
1 m clear of its edge (`OsmStreetNetwork.LandingClearance`), not on its
line: there the ramp's top lay on the street below, and the road editor
joined the two where that street had a point under it (#1211, #1215: a
slip road joined to the 2a Circular at Lumiar, 73 routes of the wave 2
run lost). A street on the ground between two lifted
ends, too short to come down to the ground and climb back (under 120 m a
level), stays up at the lower end's level (`OsmStreetNetwork.KeptUp`,
#1248): a link between two flyovers, whose first and last pieces were
refused as too steep. Not a railway, an OSM bridge or tunnel, or a street a
lifted one passes over. No piece of a road is shorter than 9 m either: an
OSM point a metre or two from the end of a ramp's line is taken into the
piece before it. A tunnel under a street
is sunk deep enough to be in a tunnel any road may cross. Lifted and sunk
streets are built first, so streets crossing them later pass under or over;
then the other bridges and tunnels (one even grade between their ends,
which the editor carries on viaducts or digs where it runs high or deep);
then everything else, main roads first.

Built first, a bridge's piers once stood wherever its spans fell, as it
knew only what was already built: a street coming later under it could
meet a pier and was refused (a Pier refusal; 118 in the 78 km Lisbon test,
#1188). Each piece of a bridge or lifted street now carries the streets of
a lower OSM level that cross under it later (#1246,
`OsmStreetNetwork.Under.cs`, `OsmStreetPiece.Under`), whichever batch they
come in, and its bridge keeps its piers off them as off a street already
built there. They ask nothing of the deck's height, which the import has
planned. The order stays: built the other way round, a street on the
ground would fix the height of the junction it shares with the bridge's
approach, and the bridge would come down to it.

**Building** (`ImportStreetsCommand`). Each piece goes through
`RoadNetworkEditor.BuildRoad` in the scenario-editor context (the city is
already there: nothing is paid), with ends joining existing nodes only
within 0.5 m (OSM's shared nodes land exactly on each other; streets drawn
side by side, such as dual carriageways, stay apart). A curve the editor
refuses is tried as straight pieces along the OSM line, unless what it
was refused for does not depend on the line's shape (too steep, its
cross-section, two rail systems kept apart, a road already there: #1100).
A tunnel the editor will not take is laid on the ground, unless it was
lifted over or sunk under streets of another level, which would then
cross it with no junction (#1107): that piece is refused instead. A
bridge is never laid on the ground, where it would grade away the valley
under it or run through what it spans (#1104, #1110): it is tried once
more straight between its ends as a structure, then refused with the
editor's reason. A street refused over water (an untagged bridge or
culvert) becomes a viaduct.

A link too steep to come down from a road in the air to the ground in its
length (a slip road off a viaduct's end, #1112) is laid with its free end
off the ground instead: as high as its grade needs from the end it joins,
on a short structure (or in a cutting, climbing out of one), and the
street beyond comes down from there. Only when the other end joins
nothing yet, and only up to one level (the clearance under a deck, the
deck and a margin) above or below the ground; a join higher than that is
re-planned (below). A street on the ground that ends at a lifted or sunk street is built
from that end back (#1211, `OsmStreetNetwork.BuildOrder`), so the piece
beside the structure finds its other end still free. Built from the near
end, its other end already stood on the ground, both ends were fixed, and
the piece was refused: in the 78 km Lisbon test (#1188), 76 of the 257
pieces on the ground refused as too steep.

**No one-sided gore** (#1245, `StreetImportCommands.Gore.cs`). The first
piece built on a street fixes the heights at its joined ends, so a later
piece may find its ends at heights it cannot join within its grade.
Refused, it left a gore (a diverge or a merge) with arms on one side only,
and cars stopped there. A road piece still refused for an engineering
reason (too steep, a curve too tight) after the fallbacks above:

1. with one end joined and the other free, is tried once more with the
   free end re-planned from the joined end: as near its planned height
   (the ground, or its bridge's or tunnel's even grade) as its grade
   reaches, on a structure or in a cutting as far as that needs;
2. still refused, or with both ends joined, is built as mapped over its
   limit (`RoadNetworkEditor.WithImportOverLimit`), and the audit warns
   (`import-built-over-limit`, with the grade or radius and the limit).
   A curve that folds on itself is still refused;
3. refused for a real clash (a road bridge's pier, water, a road already
   there, the map's edge), stays refused (a landmark's pier does not
   refuse an imported piece, #1212, above). A node it leaves with two or more car arms,
   all one way and all arriving or all leaving, is reported
   (`import-gap`, at the node).

Railways keep their kinds' limits. The player's road tool never builds
over a limit.

**Crossings with no node and no level** (#1107,
`OsmStreetNetwork.Crossings.cs`). Two ways that cross with no OSM node in
common pass over or under each other, but some carry no `layer`,
`bridge` or `tunnel` to say which. Two ordinary streets, or a street and
a railway, the road editor joins where they cross, as the road tool does.
A motorway or its ramp and anything, a motorway or expressway (a divided
trunk road) and a railway or tram street, or a high-speed, metro or
third-rail line and a road (but not a footpath across third rail where
the region allows foot crossings), may not meet on the level: the lesser of the
two (the railway or the motorway is kept; between equals, a road dips
under a railway) dips under the other. Its stretch around the crossing,
up to 120 m each way or to its junction, is split off and sunk one level:
down on one even grade to the crossing and up again beyond it, its ends
on the ground. Crossings closer together than 240 m share one underpass.
A crossing within 9 m of the lesser way's junction is left as it is, and
counted (`CrossingsLeft`).

Where two streets meet end to end and nothing else meets them (OSM splits a
motorway where its lanes change, a bridge starts or a way ends), both ends
are laid in the mean of their two directions, so the road runs on without a
kink (#1208, `OsmStreetNetwork.SmoothJoins`); a railway, or a turn of more
than 45 degrees, keeps its corner.

Curves are held to the import's own limits (#1123, `ImportCurves`), not the
road tool's. A street's radius is read over 40 m of road (the circle
through each mapped point and the road 20 m either side), so a kink between
two close OSM points reads as the curve the street makes. A ramp
(`motorway_link`, `trunk_link`) keeps to the least radius of its own speed,
not the main road's. A motorway, trunk or rural piece tighter than its limit
allows is signed at the fastest 5 km/h its curve allows; only a curve no
car could drive (under 15 km/h) or one that folds on itself is refused.
Radii are measured from each curve's start, so a road 30 km from the map's
centre reads the same as one near it. The command counts pieces built and refused. It needs the central
government's permission (it builds state roads); a new game that imports
the existing city queues it from the rules, in batches that never split a
street (`UI/CityImport.cs`, [MAPS.md](MAPS.md#importing-the-existing-city)). The roads are ordinary roads from then on, saved as any.

**Railways** (issue #206; `OsmStreetNetwork.Rail.cs`). The same file holds
the place's railways (`railway=rail|narrow_gauge|light_rail|subway`;
trams on a street stay street track, trams on their own track are laid as light rail; yards and crossovers are laid too, #1116), read into the
same network as the streets, so a railway bridge over a street is lifted
like a street's, a street on a bridge over a railway climbs over it, and a
street and a railway that share an OSM node meet at a level crossing. Each
way's profile carries its formation from `OsmRail.Section` (kind, tracks,
gauge, electrification and power, `maxspeed`), and `OsmStreetSections`
turns it into the railway's cross-section (`RailSections.FromRail`, the
preset's id, laid out for the running side of its kind). OSM draws each
track as its own way, so before the ways are split, ways of the same line
(same kind, gauge, power and level) lying side by side, within 1.6 track
spacings and running the same way, are folded into the longest: when it in
turn lies beside them for most of its length they are its other tracks (up
to four in all, its line moved to their middle); otherwise the shorter way
is a passing loop or siding beside it and is left out. Nodes that other
ways use on a folded way are moved onto the line, so branches and level
crossings stay joined. Railways are built with the motorways, before the
streets that cross them.

A station, yard or siding track (`service=siding|spur`, and tram
yards) runs at its own speed (`RailRules.TrackSpeed`: the
`maxspeed` OSM gives it, else 30 km/h); any track signed `maxspeed`, or
only `maxspeed:forward` and `:backward` (the faster), runs at that. The
import holds a track to the least radius its speed needs, R = 11.8 V² /
(cant + cant deficiency), never below its kind's service radius (90 m for
main-line rail) and never above the open line's least radius, which the
track tool keeps to (#1116, `ImportCurves.RailLeastRadius`,
`RoadNetworkEditor.WithImportRailCurve`). A short piece at a switch (no
longer than 40 m, ending where three or more tracks meet or at OSM's
`railway=switch`) is a turnout's: it is judged by its mean radius, its
length over the turn between its ends, not by the kink its few OSM
points make (`OsmStreetPiece.Turnout`, `ImportCurves.MeanRadius`).
A switch is also where a line's number of tracks changes (two tracks
running on as one) and at every crossover (`FindSwitches`). The railway
download asks for OSM's switch nodes (`railway=switch`, of any
`railway:switch` kind) and its stations and halts (`railway=station|halt`)
with the ways (`RailStatements`, `NoteRailNode`); files cached before
have none. Where a switch node says which side its diverging road leaves to
(`railway:turnout_side`, looking from the blade tips), the other branch is
the straight road: OSM often draws it with a kink of a few degrees, so the
import lays the toe and that branch on one line at the node (halfway
between the two), and a train going straight through keeps the line's
speed (#1147, `OsmStreetNetwork.Turnouts.cs`, `ImportTurnouts`). Only a
plain switch (three ways at the node, both branches within 60 degrees of
straight on, the straight one within 12) is laid so; a curved switch keeps
its curve.

**Running lines through stations** (#1116). OSM gives a line one speed
along its length, so a main line's 160 km/h ran through every station and
its station curves were judged against it. Where a station or halt the
line's trains stop at (a metro station for metro lines, a light-rail or
tram one for light rail, any other for main lines) lies within 120 m of a
running line that OSM signs no `maxspeed` for, the line is cut 250 m either
side of it and that stretch laid at 80 km/h, or its own speed if lower
(`OsmStreetNetwork.SlowThroughStations`, `StationKmh`).

**Yards and crossovers** (#1116). A main-line yard's tracks
(`service=yard`) are laid as any: folded side by side into formations of
up to four tracks, at service speed. Running lines are folded first, so a
siding or yard track beside a main line becomes one of the main line's
tracks, never the main line one of the yard's (#1105). A crossover
(`service=crossover`) whose ends are both on one folded formation would lie
along it, so it is laid inside it: the formation gets a node at the
crossover's middle (`OsmStreetControl.Crossover`), with the crossover's
shape: which way a train through it steps (left or right of its travel)
and whether it lies on the line's middle or off it to one side
(`ImportCrossovers.Describe`; the side is told against the line's normal
that heads towards +x, none for a line within 3° of north and south).
Once the batch stands, each track a train can arrive on is joined to the
track beside it on that side, one diagonal and not both (`ImportCrossovers.Rules`,
`RoadNetworkEditor.LayImportedCrossovers`). The lane network lays it as an
S from one track to the other through two switches, a facing one where it
leaves the first track and a trailing one where it joins the second, each
drawn, sized and taken at its diverging speed as any switch; the junction
is cut back for it, √(6 × spacing × switch radius) along the line, half
each side (`RailSwitches.CrossoverLength`, `RoadNetworkEditor.CrossoverRoomAt`),
so a commuter line's 1:12 between tracks 4.5 m apart takes about 116 m.
Where the two tracks run opposite ways (an ordinary double-track line), the
crossover is laid the same way, and a train through it runs on along the
other track against its way: signalled wrong-line running (decided 15 Dec
2026). Where its switches face the trains, it takes them off their own
track onto the other; where they trail, it brings back a train that ran the
other track against its way (one that reversed at a platform beyond it).
`ImportCrossovers.Rules` finds the diagonal among every way a train could
take through the node (`ImportTrackLinks`), and never lays one a train would
run against the way on both tracks. A crossover between two lines that were not
folded together stays a short piece of track between them.

Not yet: a line whose tracks part and rejoin is
laid with one track count all along; passing loops beside a line;
stations and platforms (`railway=station`, `public_transport=platform`);
signals.

**Heights of imported railways and bridges** (issues #1101, #1104, #1105,
#1113; `ImportHeightPlan`, `ImportHeights.cs`). A real map's ground is a
surface model: it rises and falls a few metres over buildings, trees and
the bridges themselves, and a railway climbs about 1 m in 100, so a piece
with its ends set on that ground could not join them. Each batch of the
import plans its railways and bridges as a whole before it builds them. A
railway on the ground gets one smooth line: the closest, in the worst
place, to the ground under it (the median of the ground within 16 m of
each point, leaving out what stands more than 3 m over the lowest line
its grade allows, such as a deck over it), never steeper than 85 % of its
grade limit. The ground at its pieces' ends is set to that line (a pad
of 8 by 6 m, at most 8 m up or down) so the road editor finds it there. A
bridge or a street lifted over others is no longer set a fixed height
over the ground at each end: it clears what it crosses on one even grade
between its ends (a railway by one level, a street by the levels of its
`layer`), a railway that must climb to it does so on its approaches at
its own grade, and a join in mid-viaduct stands on the line between
where the viaduct lands, not over the valley under it. Nodes already
built keep their height. Not yet: a railway mapped steeper than its kind
may climb is cut into the hill rather than refused with its reason.

Ordinary streets on the ground follow it, and a city's steep streets are real,
so they are not planned within a grade: only the roofs go (#1319,
`ImportStreetGround`). The ground is read every 4 m along each street and 120 m
on past the ends of its piece (`OsmStreetPiece.Before`, `After`, so it does not
matter which batch the next piece comes in). A hump is a rise and fall at most
110 m long and at least 1 m high whose two sides are both 12 percentage points
steeper than the street before it and after it (the middle slope over 40 m).
Under it the street runs on as it does on either side, whichever is lower, and
never under the straight line between its feet: a steep street, a hilltop, a
valley and a step keep their heights. A junction takes the height the streets
running on through it have there, and a street that ends at it comes down to it;
a junction with a bridge, a tunnel, a railway or a trunk road, a node already
built, and a junction whose lowering would leave a short street beside it steeper
than it was keep theirs. The ground is graded to the street's width before
anything else is planned. Over the Copernicus heights of the middle of Lisbon
(3 km square, 3252 pieces) that takes a hump out of one piece in ten. Streets
with tram track steeper than 30 % over 12 m go from 18 to 11, and none becomes
steeper; what is left is mostly a house on one side only of a slope, which is
not told from a hill, so imported tram track stays free of the tram grade limit
([TRANSIT.md](TRANSIT.md)).

Motorways and trunk roads on the ground, and their slip roads, are planned
the same way (#1254), so a row of trees or a roof no longer lifts the end of
a piece and leaves the next one too steep. Their ground is read every 8 m
along each connected stretch, leaving out what lies within 15 m of a
bridge, a lifted street or a tunnel (the deck the surface model shows is not
the ground beside it). At each point the height a fifth of the ground
within 30 m each way is under is taken, then anything narrower than about 120 m that stands above the ground
on both sides of it (a block of buildings, a tree line) is taken away; a
slope of any grade is kept as it is. The road keeps to that ground no
steeper than 85 % of its grade limit (a slip road its own), cutting through
what is left of a bump, but never more than 3 m under its ground: where the
real ground is steeper than its grade it follows the ground, which a road on
the ground may. Before a piece is built the ground along its whole planned
line is graded to it, with cuttings and embankments as the road editor makes
for a player's road (12 m wide; the road editor then grades the rest of the
road's width), wherever the line stands more than 25 cm off the ground and no
more than 20 m: the road, which follows the ground, keeps to the plan between
its ends as well as at them, and its approach to a bridge climbs on an
embankment at its grade instead of jumping up at the bridge's end. Its ends'
ground is set to it too (a pad 8 by 12 m); where a bridge, a lifted street or
a tunnel goes on from the end, the pad stops at the end, so it raises no
ground under the deck. At a dead end (the map's edge, a bridge's end) the
ground is read on one side only, so the trend of the last 120 m before it is
carried on past it, and the end stands as the rest of the road does rather
than a few metres into a slope. A bridge ends where the road's ground is, not
on the deck the surface model shows; a bridge or lifted street that crosses
one of these roads is raised until it clears it by a level.

Each lane takes its own width from `width:lanes` (and `:forward`,
`:backward`, in the drivers' order, kept to its type's least and 5 m; it
wins over `width=*`), and a two-way street's `divider` puts a median
between its directions: 0.8 m of concrete for a barrier, 1.2 m for a kerb,
2 m of grass for grass; painted lines leave none (issue #566).

`change:lanes` (and `:forward`, `:backward`, in the drivers' order; a plain
`change`, `change:forward` or `change:backward` for every lane that way)
bans lane changes per lane: `not_left` (or `only_right`) no change to the
drivers' left, `not_right` (or `only_left`) none to their right, `no`
neither (`LaneChangeBan`, on each `LaneSpec` and saved with the road,
`core.roads` version 8). OSM puts the tag on a way, and the importer's
pieces never run across two ways, so the rule starts and ends where the
road's own segments do. The traffic network keeps it per lane
(`Lane.ChangeBan`): `MayChange` refuses a change out of a lane to a banned
side, while the lane beside it may still change into it unless it is banned
too, as with a solid line beside a broken one; a turn pocket the game adds
is still entered from the lane it widens out of. Mirroring a road for the
other traffic side swaps the sides, as it does its turn markings.

`placement` (`left_of:N`, `middle_of:N`, `right_of:N`) moves the street's
line from the OSM line to the street's middle, its two ends left at their
junctions (`OsmStreetProfile.PlacementOffset`, `OsmStreetNetwork.Offset`).

**Signals and crossings** come from OSM's nodes (the Overpass query asks
for `highway=traffic_signals|crossing` nodes; `OsmStreetNetwork.ControlOf`):
signals (or a crossing with `crossing=traffic_signals`) and crossings
within 25 m along the street of a junction are that junction's: signals
set its control to `Signal` (`JunctionSettings.Of`, only where it is still
the game's choice), and a crossing makes that arm's crossing `Marked` (a
zebra, `crossing=marked|uncontrolled`, or plain `highway=crossing`) or
`Unmarked`. Further from a junction the street gets a node of its own
there, with its signals, or a crossing over one of its two arms.

**Tram tracks** in the street: a street tagged `railway=tram` or
`embedded_rails=tram`, or one a `railway=tram` way runs along (most of the
street's nodes within 4 m of it), is built with the street's tram option
(`CrossSection.WithTramTracks`). A tram way that runs along no street (a reserved track, a depot's yard or siding) is laid as tram track of its own (#1120), since #1327 as the tram track presets lay it rather than as a light railway
(`OsmStreetSections.MakeTramTrack`): tram stops stand beside it, guided trams run on it, and where its track meets a street
there are tram signals, not a railway's barriers, lights and crossing slabs (as stood in the middle of Melbourne's tram
junctions). Two tracks side by side are one double line; one track runs the way OSM gives it (`oneway`, else
`railway:preferred_direction`), or both ways. It lies in the way's `surface` (grass, ballast, concrete, asphalt, setts),
else a guided line in concrete, a line faster than 50 km/h on ballast and the rest on grass. It is built as mapped over its
grade and curve limits as streets are, its heights planned within its trams' grade. Ways tagged `railway=light_rail` stay
railways, with stations and level crossings: light rail trains call there, and trams and tram-trains run on onto them.

**Dual carriageways** (`OsmStreetNetwork.MergeDualCarriageways`): two
one-way ways of the same class, level and name, running opposite ways at
most 30 m apart over 80 % of each one's nodes, become one two-way street
along their middle line: the lower way id is kept, the other's lanes are
turned round onto its side, and a median takes the room between them (at
least 0.8 m, grass from 2 m); each lane keeps its turn markings and
lane-change bans. Each carriageway loses its pavement on the median's side
(#1108, #1115): a one-way street is given pavements on both sides, and the
merged street had two pavements along its median and stood about 4 m wider
than the same avenue where it is a single two-way way. A street that met the dropped carriageway meets the
merged street at the same place along it (`JoinOnMerged`): a street that
crosses both carriageways joins at its junction on the kept one (it does not
run along the median between them); otherwise the kept way's node there is
taken (within 2 m, or 9 m of a junction or an end, which the junction merge
would join anyway), or the street's own node is moved onto the merged line
and becomes a junction of it, so a side street never slides to a junction
further along. A street or railway crossing both carriageways keeps its
line: the merged street's junction with it stands half way between its two
crossings. Where two pairs OSM splits at different places each move the
other's end onto their own, the moves are followed through, so the merged
streets meet rather than swap ends and lie over each other (#1115). A pair
is not merged when another street runs along between them for most of its
length (a two-way link down the middle), nor when a railway crosses one
carriageway at a level crossing but not the other: merged, it would lie on
the street, or the level crossing would be pulled off the track. Pairs are
taken by way id, on a 200 m grid of the ways' boxes, and ties go to the
lower node id, so the result depends only on the data.

Motorways and trunk roads (`highway=motorway`, `trunk` and their `_link`
slip roads) are never merged (#1213): they stay two one-way carriageways, as
OSM draws them, and are kept clear of each other (**Streets side by side**,
below). Merged, each pair ended in a fork where the two-way piece met the
carriageways beyond, with lanes that came in and had no turn out, and
surfaces lying over each other (#1201). The rule is by road class
(`OsmStreetNetwork.KeptAsCarriageways`); town dual carriageways (primary
and below) still merge.

Where OSM splits the two carriageways at different places, so that neither
lies beside the other for 80 % of its nodes, each is first cut at the ends
of its longest stretch within 30 m of the other (a part beyond shorter than
9 m stays on), and the stretches are merged as a pair; the parts beyond run
on from the merged street's ends as a fork (#1115). A short carriageway left
between two merged stretches, both its ends moved onto one junction of the
merged street, is dropped: the merged street runs there already.

A slip road (`*_link`) that met a carriageway at a junction the merge moved
onto the middle line follows it (#1108, `OsmStreetNetwork.Junctions.cs`):
its points within ten times the move (18 to 60 m) move across with it,
less the further along they are, so it slides in at a shallow angle instead
of swinging round in a 9 m curve over its last metres. A move along the road
is not followed. Other streets keep their line.

**Streets side by side** (#1115, `OsmStreetNetwork.Apart.cs`): OSM draws
each street's middle line, and a service road 3 m from an avenue, a footpath
beside a railway or two local streets touching for 300 m are built with
their lanes and pavements around those lines, surface over surface. Where a
street runs along a more important one (or a railway, or, between equals,
a wider one, then a lower way id) within 20° and closer than their two
half-widths and 0.5 m, its points move square to the other until the edges
are 0.5 m apart, by at most 10 m, eased in and out along the street (no
more than 1 m aside per 4 m along), with points added every 10 m along a
long straight stretch. A motorway moves only off another motorway's
carriageway beside it (#1201: the narrower, or the higher way id). Off the
ground, only motorway and trunk carriageways are kept apart, and only from
those on the same level and the same kind of structure (twin viaducts, two
tunnel bores). Never moved: slip roads, railways, other streets
off the ground, points the two share and those within twice that gap of one
(a fork, which the road meshes draw as one), points within 3 m of the other
(one street drawn twice: merged as twins), level crossings, a point pushed
opposite ways from both sides, and a point that would move onto a railway on
the far side, which moves only as far as there is room. The moves are found
from the lines as OSM drew them and made together, in the order of the
ways, so the result depends only on the data. Where OSM draws two
carriageways closer than their widths allow by more than 10 m (a 4-lane
carriageway 5 m from another), squeezed between two others (four
carriageways side by side, a collector road beside the motorway), or within
3 m of each other, they stay where OSM drew them and still overlap. On the
#1188 test's 78 km of motorways this leaves about a quarter of the overlap
there was when pairs were merged.

**Streets over each other** (#1114, #1115; `OsmStreetNetwork.Overlaps.cs`):
two streets between the same two junctions whose lines stay within 3 m of
each other are one street. Two one-way streets running opposite ways become
one two-way street with both their lanes, with no footway or parking left
between them; otherwise the one with traffic both ways is kept, then the one
with more lanes, then the more important class, then the lower way id. A
junction (a way's end, or a node ways share) within 2.5 m of a street that
passes it with no shared node, on the same level and neither a bridge, a
tunnel, a railway nor a path, is put on that street, so the two meet there
instead of leaving the next junction as two arms over each other.

The two one-way streets are paired by the way their traffic runs, not by how they are drawn (#1248): a `oneway=-1` way
runs against its nodes, so beside a `oneway=yes` way drawn the same way it is the other carriageway, reversed and paired, not
dropped. Two one-way streets running the same way are still one.

**Pieces the import skips** (#1248; `RoadNetworkEditor.cs`, `StreetImportCommands.cs`): a piece between two joined
nodes whose middle lies within 6 m of a segment already between them is skipped as a duplicate, but a one-way piece is
a duplicate only of a segment running the same way (a two-way piece over any road, as before): the other carriageway of
a motorway, or a link beside it, is built. A crossing is tied into a node within 16 m of it (a junction made earlier on
the same road, or an end of the crossed road) only when the node stands within 1.5 m of the height the crossed road has
there, or is closer than the shortest segment (8 m); a flyover near a gore is not tied into it. A piece built straight by
straight with some straights refused counts as refused, not built (`PartialBuilds`): the straights built stay, and the
audit's `import-refused-<reason>` warning for the piece says "built in part", how many straights and how many metres
were refused, and why.

Streets and caches downloaded before this keep no signal or crossing nodes
and no tram ways: delete `Cache/osm/streets_*.osm` to fetch them again.

**Street names** (issue #566): each segment may have a name (`RoadName`,
`Simulation/Roads/StreetNameSaveSection.cs`, saved by `core.street-names`).
The import gives every segment of a street its OSM `name` (a merged dual
carriageway the kept way's); both pieces of a split keep it, and so do a
road's pieces outside a new roundabout. `StreetNames.Clean` keeps a name
to 60 characters and 120 bytes of UTF-8, with no control or direction
characters.

**Streets** (issue #627): a street is a run of segments one after the
other with one id and one name (`RoadStreet` on each segment; the name in
each segment's `RoadName`). `StreetNetwork` (`Core/Roads/Streets.cs`,
Unity-free, `StreetsTests`) decides which segment continues which at a
node: the arm that runs on straightest, when each is the other's
straightest, of the same road class, bending at most 45 degrees, and of the
same name when both have one (imported data). Where only two segments meet
(a bend, a road drawn on from an end) one goes on into the other whatever
the angle and class. A roundabout's ring is never the street of the roads
that meet it. A fork's other branch and a road meeting another at a T are
streets of their own.

- **New segments** get their street at the start of the next tick, after
  the commands (`StreetSystem`, `StreetEditor.Assign`): one that continues a
  street (drawn on from its end, or straight on across a junction) joins it
  and takes its name, unless the street already goes on through that node;
  any other starts a new street that runs on through the new segments that
  continue it. Segments with a name of their own (an import's) also take in
  the touching segments of their name. A split's pieces and a road's pieces
  outside a new roundabout stay on its street. Railways and tram track of
  their own are no street.
- **Every street has a name**: an import's, or one generated from the world
  seed and the street's id in the style of the ruleset's country for its kind
  of street (see "Street names" in [MAPS.md](MAPS.md)), never one already in
  use while the style has others.
- **Renaming** acts on the street: a click on a road with no tool in hand
  opens the road card (`RoadInspector`): the street's name, the road's class
  and speed, the street's length and the road's own, and a field to rename
  it, which sends `RenameStreetCommand` with the street's id (validated; the
  `roads.build` permission, the state's on a state road; an empty name is
  refused). At each end of the road the card has a button to split the
  street there, where it goes on past that end (`SplitStreetCommand`: the
  road and the street beyond it on that side become a new street with a new
  name), and one to join each other street that meets it there
  (`JoinStreetsCommand`: that street takes this one's id and name). Both need
  `roads.build`.
- **On the map** each street's name is written along it at close zoom (see
  "Street names on the map" in [UI.md](UI.md)), and buildings have
  addresses: the street their front faces and a house number counted along
  it (`StreetNetwork.HouseNumber`: a pair of numbers every 20 m from the
  street's start, odd on the left going along it, even on the right).

Not yet (issue #627): demolishing the middle of a street leaves its two
halves one street (rename renames both; split one off by hand); names
follow a road's tangent where they stand rather than bending letter by
letter along a curve.

**Building a large city** goes through a spatial index of the road nodes
and segments (`RoadNetworkEditor.WithSpatialIndex`, a `RoadSpatialGrid`),
so each piece looks only at the roads near it; what is built is exactly
what the plain scan builds (ties to the lower persistent id in both). The
bridge, roundabout and tunnel searches use it too: a tunnelled road is
checked against the volumes below ground near it only (the road modules,
tunnels and tunnel works of the roads near it; `UndergroundIndex.CollectNear`).
See docs/PERFORMANCE.md for the numbers.

Not yet (issue #566): a `change:lanes` rule that changes part way along a
way (OSM splits the way there, so this only matters if a mapper did not);
lane-change bans shown in the road panel and drawn as solid lines (they act
on traffic only); the rail systems search of the editor still scans every
road, and the tunnel volumes are still all collected (only those near the
road are then checked). The bridge obstacle and roundabout searches are
indexed (#592).

## Construction and roadworks

Roads take time to build (issue #152). A road is laid at once and paid
for when it is laid, but in a running game it stays a construction site,
closed to traffic, until its works are done. The days come from
`RoadWorksRules.BuildDays` (`Core/Roads/RoadWorksRules.cs`), in this order:

| Part | Days |
|---|---|
| Site set-up, by kind | footway 1, local 4, collector and rural 6, arterial 10, trunk 14, motorway 21 |
| Earthworks | cut and fill at 2000 m³ a day; the cut slower by how hard the ground is to dig (`RoadGrading.CuttingDigCostBp`: rock up to several times ordinary ground) |
| Paving | the length off viaduct times the cross-section's width, at 400 m² a day (sub-base, surface, kerbs, drains) |
| Bridges | see below; a viaduct known only by its length (not designed as a bridge): 30 days of set-up, then 2 m a day |

At least 2 days. So 300 m of local street takes about 13 days, a kilometre
of motorway on the flat about three months. All the segments of one road
share its works and open together; a tunnel's stretch keeps its own
(see [TUNNELS.md](TUNNELS.md)). The road tool's hint says how many days.

Bridges and viaducts (#153) go by what the designer made of them
(`BridgeQuantities`, `RoadWorksRules.StructureDays`): the site is set up
for the most demanding span type (viaduct 30 days, girder 45, arch 60,
cable-stayed 90, suspension 120); the substructure takes 6 days per
abutment (two per bridge), 5 per pier for its piling and footing, its
height at 2 m a day, and 25 more for each pier standing in water (a
cofferdam and a foundation in the bed); the deck goes at 60 m² a day on
viaduct spans and 25 m² on long spans, plus the longest long span built
out from its supports at 3 m a day. The deck follows the piers along the
bridge, so half the shorter of the two overlaps the longer. A 200 m
viaduct 12 m wide on 10 m piers takes about four months; a river crossing
with piers in the water and a cable-stayed main span a year or more.

Works on a built road close it too. Rebuilding a road to another
cross-section (the `road` command, the roads menu) takes
`RoadWorksRules.RebuildDays`: half the set-up, then the width of the
strips that change (all of it when their number changes) at the paving
rate. Speed limits, turn markings and the lines under the road take no
works. Rebuilds are **phased**: half the cross-section at a time, a
quarter longer than closing it all. `RoadWorksRules.ClosedStrips` decides
the halves: a direction with two or more running lanes keeps half of them
open in each phase; everything else (a single lane each way, pavements,
parking, cycle lanes) is done by halves of the road, the left half first.
So each phase keeps at least one lane and one pavement open. Where the
halves would close every lane at once (all of them on one side, beside
parking or tracks) the lanes are taken by halves of themselves, and a road's
only lane stays open (#730). A road of one lane each way keeps one direction;
the other goes round.

**A lane open or the road closed** (#730). The player chooses for each
rebuild, with two pictures: a row under the upgrade tool, and the same pair in
the lane editor, where the tooltips give the days and the price.

- *Keep a lane open* (the default): phased, a quarter longer, and a tenth of
  the rebuild's price more for traffic management
  (`RoadWorksRules.TrafficManagementPercent`, `RoadBills.TrafficManagementCents`).
- *Close the road* (`SetCrossSectionCommand.CloseRoad`): sooner, without the
  charge, and all traffic goes round.

The charge is on the price shown and in what the city must afford, and is not
part of the road's worth, so taking a new rebuild back does not return it.
Works that take no time (the scenario editor, the instant-construction cheat),
rework no strip or are on railway track pay none. Repairs and inspections are
phased as before.

**What is seen** (#730). `RoadWorksPresenter` draws the works from the same
`ClosedStrips`: cones along the edge of the closed lanes, 9 m apart (18 m from
80 km/h), drawn in across them over a taper of a quarter of the width in
metres times the speed in km/h; barrier boards behind it; barriers round a
closed pavement; the road works sign for drivers coming in, and no entry at
the end of a direction that is closed. A closed road has boards from kerb to
kerb and a closed sign at both ends. The closed strips lie dug up to their
gravel bed: during a rebuild and repairs, and for the first half of a new
road's construction, whose surface is then laid. When the works go over to the
other half, all of it does. `RoadWorksLayout` (Core, tested without the game)
says what stands where, and mirrors the signs on a road where traffic keeps left.
Nothing is drawn in tunnels or on railway track.

Each segment under works has a `RoadWorks` component (kind, start, days,
phased, the half being worked on, and for night works their hours), saved
in `core.roadworks`.
`RoadWorksSystem` checks the calendar every game second: it moves phased
works on to their second half halfway through, opens night works in the
morning and closes them at night, and ends works whose days
are up, rebuilding the lanes and posting "Road open" or "Roadworks
finished". A segment split by a new junction or cut by a roundabout keeps
its works on both pieces. `RoadWorksSystem.Closures` is the one set of
closures the lane network reads (`LaneNetworkSystem.ReadInput`): every
segment under works (all of it, or the strips of the phase) and every
tunnel being dug, with the roads over a cut and cover trench. Closed
strips keep their place and lane keys but become roadworks
(`LaneType.Construction`), which nobody uses, so traffic detours.

Other works close lanes the same way: start them with
`RoadWorksSystem.Start(em, segment, kind, days, phased, context)` (repairs
of worn roads use `RoadWorksKind.Repair`, see "Wear and repairs"; tunnels'
maintenance closures and repairs after a major fire use `TunnelMaintenance`
and `TunnelFireRepair`, see "Dangerous goods, fires and closures" in
[TUNNELS.md](TUNNELS.md); roads a disaster damaged use `DamageRepair`, whole
segments closed while out of use and half at a time while only damaged, see
"Damage, rebuilding and recovery funds" in [design/DISASTERS.md](design/DISASTERS.md))
and commit the network.
Night works (#1745) are started with two more arguments, the minutes of the
day they close the segment from and to (`Start(..., nightFrom, nightTo)`,
over midnight when the second is earlier): the segment is closed in those
hours only and open the rest of the day (`RoadWorks.Open`, which
`Closures` leaves out). Only the works on a tunnel's utility lines use
them so far ("Changing a tunnel that stands" in [TUNNELS.md](TUNNELS.md)).
Where they meet works that close the segment all day it is closed all day
for as long as those take and at night only after
(`RoadWorks.DayUntilMs`). At the calendar paces whose day lasts a few
minutes only they close nothing. `RoadWorksRules.NightWorksOpen` is the
rule, tested without the game.
Works that must follow the works under way, not run beside them (a
tunnel's lanes widened while other works close it, #1758), are started with
`RoadWorksSystem.StartAfter(em, segments, kind, days, phased, context)`: the
segments open that many days later than they would have. Over night works
they close the segments all day for their own days only, after the days of
whatever closes them all day already (`RoadWorksRules.AllDayDaysLeft`,
`Start(..., allDayDays)`), and the nights go on after, ending that much
later. Works that join others keep the kind of the first, except that a
tunnel's widening gives its kind to them (`RoadWorksRules.Joined`): while
it runs, the dig method stands in the tunnel.
Works already under way carry on to the later end. The scenario editor, the
instant-construction cheat (which also finishes works under way when turned
on) and worlds without a calendar build at once.

## Bridge upkeep

Bridges and viaducts cost upkeep, wear, and are inspected, repaired, renewed
and limited (issues #153 and #1765; `Core/Roads/Bridges/BridgeUpkeep.cs`,
`BridgeLife.cs` and `BridgeHazards.cs`, `Simulation/Roads/BridgeOperations*.cs`,
`BridgeUpkeepSystem.cs`). Every figure is the ruleset's, with its source, in
[RULESETS.md](RULESETS.md), "Bridges: upkeep, parts and works".

**One bridge as a whole** (`BridgeOperations.Bridge`). The bridged segments
(`RoadBridgeSpan`) that run into each other end to end, and the second decks
they carry, are one bridge: one condition, one set of works, one card. Where
only two decks meet at a junction they are one bridge whatever the bend; where
more do, those that run straight on (within 45 degrees) are, and a slip road
is a bridge of its own (`BridgeStretches`). The state is kept by segment, so a
bridge split by a junction keeps its age, and two pieces joined again keep the
worse of theirs.

Once a calendar day, for every bridge that is open:

- **Upkeep** by deck area and span type, EUR 20 a m² a year for a
  viaduct, 30 girder, 45 arch, 60 cable-stayed, 80 suspension, or its design's
  own where it has one (`BridgeRules.UpkeepCentsOf`), growing with
  the age of its deck to twice that at 50 years. A second deck pays a plain
  deck's rate: the structure is kept with the deck it was built for (one of an
  older save pays its own spans' rates until works are ordered on it). The
  city's bridges are a monthly cost of the roads department, "Bridges and
  viaducts" (`roads.bridges`); the state's are the state's. The road tool's
  upkeep for a new road includes its bridges.
- **Decay**: a bridge reaches the end of its life in 60 years without
  repairs, or in its design's own life (`BridgeRules.LifeYearsOf`, the shortest of
  its spans'), faster (up to twice) while the roads department has maintenance
  put off, and twice as fast under a worn deck or worn joints.
- **Inspections** as often as the map's country asks (1 to 6 years), every
  year once the bridge is in serious condition: phased road works costing
  EUR 3 a m². One that finds the bridge under 60 % condition calls for repairs.
- **Structural repairs**: phased road works of 14 days set-up plus the deck at
  60 m² a day (long spans half that), costing 12 % of building that design's deck anew;
  afterwards the bridge is sound again (its age stays). One bridge at a time,
  one more per 20 bridges, the most decayed first.
- **Parts** that wear out by themselves: the deck with its bearings (40
  years), the joints (20) and a movable span's machinery (25). A notice says
  when they are due. The player renews them on the card; the state renews its own.
- Works are paid up front on `repairs:bridges`; the city's wait while it cannot
  pay (repairs also while the department has a backlog).

**Condition has effects.** On the scale bridges are rated on, 9 as new to 0
failed: at 3 no lorries and at most 60 km/h, at 2 only half of the lanes too,
at 1 or less closed, until it is repaired or replaced
(`BridgeUpkeep.LimitAt`). Lorries are kept off through the lorry bans, the
lanes through the road works' closures; while a line is laid in one lane of a bridge
that may use only half of them, the half with that lane is the closed one. The player can put a stricter limit on
any bridge, never a laxer one. Trains take the speed limit; buses still cross.

**The card** (`RoadInspector.Bridges.cs`). A click on a deck, not only on the
ground under it, opens the road's card with the bridge's part: design, piers, length,
main span, height, clearance, condition, age, inspections, repairs waiting,
parts, upkeep and limits. The card by the pointer has its condition in one
line, and *Bridges* in the City group lists the city's from the worst.
Everything is ordered there, price and days on mouse-over, through
`OrderBridgeWorksCommand` (the `bridges` console command does the same):

- how works close it: all of it, half at a time (a quarter longer, with traffic
  management to pay) or at night only (the tunnels' night hours and factor);
- inspect now, repair now, renew a part now or on the day it is due. What is
  planned for later is one plan: its price and days are those of every part in
  it, done the way last asked for, and it is started, timed and paid so (all of
  the bridge closed where the way asked for is not possible any more);
- close it for works of the player's own, and open it again;
- another design in its place, picked from the rows of the bridge menu (family, design,
  piers): a new bridge on the same line at full price, the old one taken down first,
  closed for the days of both. One that may not carry this road, or cannot span
  what lies below, is greyed and says why;
- pipes and cables under its deck, laid or taken out with one lane closed ("Utility lines on bridges");
- guards against ships at the piers in water, drawn as four stone-filled cells
  round each (`BridgeGuards`). Piers built since the others were guarded have
  none, and until they do ships may bring the bridge down.

What costs money is paid when it is ordered and begins the next day
(`BridgeOperations.StartWaiting`). Until then the card shows it with a button
that cancels it, and all that was paid comes back; so it does when the bridge
changed meanwhile and the works cannot begin. Where they have become cheaper by
then, the difference comes back. A renewal planned for later is
cancelled in its part's row, and is paid only when it starts. Works under way
are not undone.

A click finds the junctions, road ends, stops and stations on a deck as it finds
the deck (`RoadInspector.PickSurface`), not what lies under them.

Inspections and repairs the department starts keep their time; what the player
orders follows the game's construction speed. When that is changed, what is left
of a widening, a replacement, a demolition or works on lines takes the new time
(`RoadWorksRules.Builds`).

**Made wider.** A wider road on a bridge is works on the structure: its extra
deck costs 1.45 times the same deck on a new bridge and takes as long as
building that much bridge, half of it open where the rebuild keeps a lane open.
Refused, with the reason, for a movable span, a bridge rated under 5, one
whose design may not carry the new traffic or width, or one whose second deck
would lose its room. A deck made narrower stays as wide as it
was built, so widening it again up to that pays no new deck. The deck is priced
for the traffic the wider road carries. The lane editor
shows the bridge's price and days within its own. Undoing a widening, or a second
deck, ends its works and leaves those that were under way beside it
(`RoadWorks.Before`), and the deck it built is forgotten (`BridgeCell.Unwiden`).

**Taken down.** A bridge older than the day it can be handed back for is
taken down as works: closed, priced by its deck and dearer over water, and gone
when they end. The bulldozers say how many days beside the cursor. It takes no new
lanes meanwhile. A bridge that carries a second deck stays until that deck is
gone. An undo gives back all that was paid: road, structure and walls, for
bridges and tunnels alike.

**What happens to bridges.**

- **Wind**: at 21 m/s of mean wind over the deck no lorries, at 25 closed,
  looked at each hour at the deck's own height.
- **Floods** dig at piers in the river (HEC-18). The hole is on the card and
  calls for an inspection; a bridge rated 3 or less may come down, by how rare
  the flood is. Repairs fill the hole. None is dug under a pontoon.
- **Ships**: a bridge over water that ships of 1 000 t or more, or cruise
  ships, pass under may be struck, once in a thousand years. Guards end that.
- **Tsunamis** wash a deck away only when the water reaches its girders;
  landslides and lava are judged at the supports, not under the middle of a span.
- **Movable machinery** sticks at some of its openings, more as it ages; the
  bridge is shut for the hours it takes to mend.
- Damage closes and rebuilds a bridge by the days of its own structure and adds
  to its decay ([design/DISASTERS.md](design/DISASTERS.md)).

**Drawn as it is** (`BridgeStages`): over a new bridge's works its piers rise in
the first half and its spans are laid from both ends in the second; a bridge a
disaster destroyed has its longest span lying under it until its rebuilding is
half done. No slab, beam or tube hangs where a span is not there.

Saved in `roads.bridges` (see SAVES.md). Bridges of older saves stay as they
are built, with parts as old as themselves; elevated roads of saves from
before spans were kept are designed once and keep those spans. They cost no
upkeep and do not age. The other bridges of a save from before #1765 are
inspected every 6 years and get no limit for their condition, as before. Both
last until the player orders an inspection, repair, renewal or replacement on
the bridge; then the country's rules hold (`BridgeCell.AsBefore`). The card
says so.

Not yet: paint, stay cables, hangers and suspender ropes have no life or price
of their own, and fire and ice do nothing to a bridge: no open source gives
figures. A movable bridge is drawn whole while it is built or down.
Utility lines on bridges have no price of their own.

## The network audit

A stress test for a big imported city (#1098). `-osnetaudit folder` waits
until the city import is done, pauses the game, and checks every road and
rail node, segment and lane. It writes three things to the folder:

- `audit.tsv`: one finding a line, with the columns kind, severity (info,
  warning, error), entity (the road entity's index, -1 for none), x, y, z
  (map metres) and detail.
- `summary.txt`: the map, time and memory, the frame time of the paused
  map before the audit starts and each presenter's share of it (#1124),
  how long each phase took, the findings by kind and severity, the network by kind and its length in km by
  road class and railway kind, the lane graph, and what the import built and
  refused.
- `shots/`: pictures of the worst places, `NNN-<kind>-<x>_<z>.png`, then 16
  overview pictures on a 4 by 4 grid, `overview-NN.png`. Findings are grouped
  in 150 m squares, ranked by their weight (info 1, warning 4, error 16). The
  camera stands 250 m away, in photo mode's light at 13:00, with no panels.
  `summary.txt` says what each picture shows.

The other switches: `-osnetauditshots n` (60 by default, 0 for none),
`-osnetauditwait minutes` (how long to wait for the import, two days by
default; then it audits what stands) and `-osnetauditquit` (quit when done,
exit code 0, or 1 if the audit failed). The log follows it in lines that
begin `OpenSquare: audit:`, with the import's stage and memory every minute,
and then the audit's own: its phase, how far it is, frames and milliseconds
a frame, its share of the frame and the memory in use.
The work is spread over frames, so the window stays alive.

```
OpenSquare.exe -osrealmap "38.72,-9.14,78000,78000,Lisboa 78 km" -osrealmaplayers water,streets ^
  -osimportcity -osnetaudit D:/audit/lisboa -osnetauditquit
```

What it checks:

- Segments: geometry that is not a number, a missing or looping end node,
  zero or very short length, a stored length that is out of date, an end
  off its node, a curve that folds back on itself, no lanes. Curves tighter
  than `RoadCurves` or the railway rules allow (a road's radius is read as the
  city import reads it, over 40 m of road, and a slip road, by OSM's
  `_link` tag, is held to its own speed: `ImportCurves`, #1240), grades over the limit (rail
  by its kind; a road steeper only because the ground is is info), roads
  above or below the ground off any structure (only roads that can stand on
  structures: a road on the ground is drawn on it, so where its curve's
  heights are off the ground now, that is info, `heights-off-ground`, #1205),
  roads in water, viaducts
  with no spans, tunnels with no record, decks whose host is gone, works.
  A railway curve is too tight (`rail-curve-too-tight`, a warning) under
  the least radius track may have at its speed (its kind's, or the
  service radius on slow station and yard track, as the import holds it);
  under what its line speed needs, trains only slow for it
  (`rail-curve-slows`, info) (#1116).
- Nodes: arms that do not match the segments, nodes with no segment, many
  arms, arms at a sharp angle (not at a gore, where three one-way roads meet,
  one in and two out or two in and one out: those meet sharply by design,
  #1240), kinks (railways over 6 degrees, roads over
  60), dead ends (at the map's edge; where OSM joins two or more pieces and
  the game has one: `dead-end-lost-join`; where the piece that goes on was
  refused by the import, whose `import-refused-*` warning says why:
  `dead-end-refused`, #1211), railways of gauges that cannot
  run on, changes of electrification, power or kind, and level crossings a
  railway's kind forbids.
- Pairs: two segments between the same nodes, and two centre lines that
  cross with no node: on the level (an error; a footpath, a warning) or too
  close in height to pass.
- Lanes (`LaneNetworkSingleton`): segments with no lanes in the network,
  traffic lanes no turn leaves or enters at a junction of two or more arms
  (`lane-no-exit`, `lane-no-entry`, errors; where the junction lies within 50 m of
  the map's edge, the road goes on beyond the map: `lane-cut-map-edge`, info;
  where no other arm has a lane to turn to or come from, as with two one-way
  pieces meeting head on or a road cut where it changes class:
  `lane-one-way-clash`, info, and the junction's own findings say so, #1214),
  and islands: for cars, trams and trains, every lane outside the largest
  strongly connected part, with its shape (source, sink, through or
  isolated). For cars they are one line of `summary.txt` (how many, their
  shapes, how many lie by a dead end, the biggest), not a finding each
  (#1240): thousands are normal on one-way roads cut by the map's edge, and
  only the largest part's share means much. A two-way railway track counts once for each way. Trains change
  ends on any track, so each way of a railway segment reaches the other
  (`TrackReversals`, #1111): without that, every one-way piece of a working
  double-track line counted as an island. Track islands, for trains and
  trams, are warnings.
- The import: each street or railway the import could not build, with the
  road editor's reason (`RoadNetworkEditor.LastRefusal`), as
  `import-refused-<reason>`. A piece whose plan was valid but which built
  nothing (#1114) is `duplicate` (every part of it on a road already built
  between the same junctions) or `tooshort` (both ends on one junction),
  never `none` (`RoadNetworkEditor.WhyNothingBuilt`). A road piece built
  as mapped over its grade or curve limit, or through a landmark's pier
  (#1212, reason `Pier`), is `import-built-over-limit`,
  and a node a refused piece left with car arms on one side only is
  `import-gap` (#1245). Where a piece is
  refused inside its street, the street's other pieces left ending there in
  the open are dropped back to the first junction when no longer than 40 m
  (#1112, `StreetImportCommands.Stubs.cs`). Each real transport line that
  cannot run writes its reason to the log.
- Street furniture: a road whose lamp poles would stand in a traffic,
  cycle, bus or parking lane (`furniture-in-lane`, an error), by the rule in
  "Street lamps and signals".

The checks are plain C# in `Core/Roads/Audit` and are tested without Unity
(`NetworkAuditTests`); `UI/NetworkAudit*.cs` reads the world and moves the
camera. Dead ends and kinks are many in any real city: sort by severity.

### The junction pass

`-osnetauditjunctions [n]`, with `-osnetaudit`, goes on after the audit to
every junction, one by one (#1188): a node where three or more roads that
carry cars meet (a motorway's merges and diverges are three-arm nodes), or two
where the road's class or its number of car lanes changes. `n` takes at most
so many, spread over the map; all when not given.

- **Turn coverage.** For each arm cars come in by, the arms they may leave by.
  Findings: an arm cars come in by and no turn leaves
  (`junction-in-no-way-out`), an arm cars may leave by that no other arm turns
  into (`junction-out-unreached`), a one-way junction whose arms all lead in
  or all lead out (`junction-all-in`, `junction-all-out`), an arm whose only
  way on is a U-turn (`junction-uturn-only`), and two lanes of one approach
  whose turns cross (`junction-turns-cross`; turns from different arms cross
  where the junction controls them, and that is not a finding). Turns cross
  only when their lanes swap sides, lane i left of lane j where they start
  but right of it where they end (#1216): a split of 3 lanes into 2 + 2 keeps
  its order though the curves may touch.
- **Routes through it.** For each way through (16 at most, U-turns last), the
  traffic's own pathfinder (`Pathfinder`, free-flowing traffic) is asked for a
  car's route from about 1 km up the arm in (or its far end) to about 1 km down
  the arm out, following each arm straight on. Findings: no route
  (`junction-route-none`), a route through the junction twice: it leaves and
  comes back (`junction-route-loops`), and one over 3 times the way along the
  arms (`junction-route-detour`). A walk along an arm that stops short of
  1 km, at a dead end, a loop or too many short lanes, is
  `junction-walk-short` (info, #1240): that route is shorter than it says.
- **Plain joins.** Nodes of two car arms of one class and the same lanes are
  not routed or pictured, but their turn coverage is checked as above, with
  "plain join" in the finding (#1240).
- **Exits and entries.** Then routes between every pair of up to 200 of the
  motorway's exits and entries (`-osnetauditjunctionsample n`, 0 for none):
  where a motorway or trunk road's slip road meets another road, or the map's
  edge, in the OSM the import read. Findings: no route where OSM's own roads,
  by their one-way rules, join the two (`junction-sample-no-route`), and a
  route over 3 times the straight line between two at least 500 m apart
  (`junction-sample-detour`). The pairs are taken in an order spread over all
  the points, and stop after an hour; the summary says how many were tried.
  With no city import in the game there is no sample.
  For each pair, a breadth-first search over the traffic lanes from every lane
  leaving the exit (car turns, and the lane changes the pathfinder allows). If
  it reaches a lane arriving at the entry, the pathfinder is asked for that
  route; when it finds none, the pathfinder is at fault, and it is asked again
  without its hierarchy. If the search reaches none, the network is at fault:
  OSM's way between the two is walked piece by piece (`OsmRoadGraph`: by
  edges, no U-turn but at a dead end, no turn restrictions; without the
  pieces the import refused where it can) to the first piece the reached
  lanes no longer follow. The cause there is one of `refused-piece`,
  `lost-join`, `one-sided-gore`, `skipped-duplicate`, `partial-build`,
  `missing-turn`, `missing-lane-change` or `unknown` (`RouteBreaks`), and
  the finding is placed there, not at the route's start (#1240). A piece the
  import built nothing of (refused whole, not as a duplicate) is never passed:
  the way is cut there at the latest, and it is `refused-piece` (or
  `one-sided-gore`), whatever lanes of other roads lie on its points (#1248:
  a 14 m piece refused at a gore, its points on the gore's other arms, was
  counted as a `lost-join`).
  `breaks.tsv` has one line a place and cause, most routes cut first: rank,
  x, z, cause, routes cut, the game's node, the segments before and after,
  OSM's ways before and after, `osm_qa` (for the OSM QA tool's word on the
  place, #1241; `-` until it is joined in) and detail. `segments.tsv` has the
  routes found along each segment and the routes cut on it, with its class
  and whether it is mainline or link (by OSM's `_link` tag). `summary.txt`
  gives the breakdown: found, pathfinder at fault, network at fault by cause,
  refused (OSM joins the two only through refused pieces), and OSM data.
- **Pictures.** `junctions/NNNN-<x>_<z>-top.png`, straight down, framed to
  the junction's outline and turns and 60 m round them, and `-low.png`, 30
  degrees up, from out along its busiest arm, in photo mode's light at 13:00
  with no panels. 1280 by 720 unless `-osnetauditjunctionsize WxH` says
  otherwise (`0` for none).

It writes `junctions.tsv`, one junction a line: index (as in the pictures'
names), node entity, x, y, z, arms, each arm's preset, class, car lanes in
and out and whether it is one-way, the structure (ground, bridge or tunnel,
joined by `+` where the arms differ), the turn coverage (`0>1,2 1>-`: arm 0
leads to arms 1 and 2, arm 1 nowhere), the routes (tried, found, none,
detours, loops) and its findings' kinds, split by `;`. The findings also go
into `audit.tsv`, and `summary.txt` has a junction section with the counts
by kind. The pass runs only with the switch; on the 78 km Lisbon import
(about 1,300 junctions) expect some minutes for the checks and routes, up
to an hour for the exits, and about 45 minutes and 3 GB for the pictures.

```
OpenSquare.exe -osrealmap "38.72,-9.14,78000,78000,Lisboa 78 km" -osrealmaplayers water,streets ^
  -osimportcity -osnetaudit D:/audit/lisboa -osnetauditjunctions -osnetauditquit
```

The checks are `JunctionCoverage`, `LaneWalk`, `JunctionRoutes`,
`OsmRoadGraph` and `RouteBreaks` in `Core/Roads/Audit`, tested without Unity
(`JunctionAuditTests`, `RouteBreaksTests`); `UI/NetworkAudit.Junctions.cs` and
`NetworkAudit.Routes.cs` read the lanes, build the traffic's network from them
and move the camera.

### The drive pass

`-osnetauditdrive N`, with `-osnetaudit`, goes on after the route passes and
drives the network (#1240): the pathfinder finding a route says nothing about
cars managing it.

- **The cars.** N trips on the running traffic, each from just inside the start
  of one lane to just inside the end of another. The pairs are drawn from the
  exit-to-entry routes the route pass sampled and found OSM joins, so the cars
  measure the network, not random lanes (with no route pass, random pairs of
  motorway and trunk lanes). The pairs and the departures (spread over the first
  five game minutes) are drawn from the world seed, so the same game gives the
  same cars. A pair the game cannot route is a row of its own, a finding about
  the network, with the rank in `breaks.tsv` of the break where it is cut. The
  summary gives arrivals out of all cars and out of cars with a route.
- **The run.** The game runs at its fastest speed for `-osnetauditdrivetime`
  minutes of game time (30 by default), or until every car is done, or for two
  hours of real time. Whatever is still on the road is then taken off, so the
  pictures show empty roads.
- **`drive.tsv`**, one row a car: the lanes and places, the route (`found` or
  `none`), the outcome, why a car was removed, when it left, the seconds it took,
  the pathfinder's free-flow estimate for its first route, their ratio, the
  route's metres and the longest time it stood still.
- **Outcomes.** `arrived`; `stuck`, still on the road at the end and not moving
  for 120 game seconds or more (a car that stood still that long and moved on
  again is not stuck, but its `still_s` shows it); `removed`, taken off by the
  traffic, with the reason from the traffic's own counters (`traffic stats`):
  `traffic-stuck-removal` (ten minutes without moving), `gridlock-removal`,
  `road-edit-removal`, `flood-removal`, or `unknown`; `moving`; `not-left`;
  `no-route`. When counters of two kinds rise in one look, the counts are right
  but which car got which reason is a guess.
- **`summary.txt`** gets arrivals (a percent of the cars asked), stuck, removed
  by reason, and the median and 95th percentile of the delay ratio over the
  cars that arrived.

## Street lamps and signals

Where street furniture stands (#1132, #1152). The rule is plain C# in
`Core/Roads/FurnitureSiting.cs`, tested without Unity
(`FurnitureSitingTests`, and `FurniturePresetTests` over every preset, right-
and left-hand).

- **Lamps** stand on the road's own cross-section, never in a lane: on the
  outermost walking strip, verge or shoulder beyond the traffic strips, half a
  metre in from its outer edge. Where no strip at least 0.8 m wide is left,
  just outside the outermost traffic strip. A road up to 3.5 m wide (a path)
  has one row, on the side with the walk; a wider road has lamps alternating
  from side to side. On a viaduct they stand on the deck.
- **Tunnels.** No lamp stands over a road in a tunnel, but they stay in the
  open cutting up to each portal. A tunnel is lit by the lamps of its bores,
  fixed to their lining (TUNNELS.md, "How a tunnel is drawn"). A road with
  its lamps turned off has a dark tunnel.
- **Signals.** One post for each approach to a signalled junction: the lanes
  that arrive side by side, running the same way (`SignalApproaches`), not one
  per lane. It stands on the kerb side of the outermost lane, parked cars
  included. Not yet: a second post on the median.
- **Signs at junctions** (turning on red, speed limits, modal filters) are not
  drawn where the road is in a tunnel, and stand on a viaduct's deck.

## Automatic street lamps

Every road has a lamp setting (#1146): **Lit** (lamps the whole way),
**Dark** (none) or **Auto** (a lamp marked "A"). Auto lights a road where it
passes built or zoned land, within 60 m of a junction (three roads or more
meeting, so an interchange's slip roads too) and on a tunnelled piece; across
open country it stays dark, and at night only the cars' lamps show on it.

- **New roads** take their kind's default: Auto for motorways, trunk roads and
  expressways, rural roads, country lanes, gravel roads and tracks; Lit for
  streets, avenues and paths. A ruleset may say otherwise per kind, and how
  far from a junction the lamps reach ([RULESETS.md](RULESETS.md)). The road
  tool's lamp row shows the setting beside the preset before you draw; pick
  another to build with it.
- **Built roads.** The lamp button on a piece's card (Features page) steps
  through Auto, Lit and Dark, on the piece, its run or a dragged stretch as the
  scope row says; it costs nothing and is undone like any edit of a piece.
- **The town grows.** As houses go up or land is zoned beside an Auto road, its
  lamps come on there, with nothing to do. Farmland, woodland and reserves do
  not count as town, nor do a farm's barns.
- **No flicker.** Lit stretches shorter than 40 m inside a road go dark, and dark
  gaps shorter than 60 m between lamps are lit.
- **Older cities** load with every road as it was: lit, or dark where the
  player turned the lamps off. The sparkles in the road tool's lamp row give
  every road its kind's lamps now (Auto between towns), in one click.
- **What it changes.** The dark stretches count as dark at night, for crime
  and for walking, and an Auto road pays for the power and upkeep of the lamps
  it has, not of a whole row.
- **Import.** A street from OpenStreetMap takes its `lit` tag: `yes`, `24/7`,
  `sunset-sunrise` and opening hours are Lit, `no` and `disused` Dark,
  `automatic` and `limited` Auto; a way with no `lit` tag gets its kind's
  default.

Underneath: `LampCoverage` (`Core/Roads/LampCoverage.cs`, plain C#, tested
without Unity in `LampCoverageTests`) turns a road, its two ends and the built
and zoned 32 m cells around it into lit stretches. `StreetLighting`
(`Simulation/Roads`) works them out for every Auto road when the roads, the
buildings, the zoning or the rules change, never every tick, and both the
simulation (`StreetLightMap`) and the lamps drawn (`StreetLampPresenter`) read
them, so the picture and the dark at night agree. The junction test grid's
`cells.tsv` gives each cell's metres of road and of lit road (`road_m`,
`lit_m`), so a run shows open-country cells dark and junction cells lit.

## The junction test grid

A test of every junction shape, one kind at a time (#1122), and of the
other networks alone and under a road (#1129). `-osjunctiongrid folder`,
with `-osnewmap` for a flat map, waits for the map and builds one junction
in each 300 m cell: n arms of 120 m meeting at one node, at every distinct
shape whose gaps are steps of so many degrees (a shape turned or mirrored
counts once). Every other arm is drawn towards the node, so the arms of a
one-way street lead in and out. The commands go in as the rules' own, so a
state road is not refused for want of permission.

- `-osjunctionarms n`: 2 to 8, default 2. `-osjunctionstep degrees`: must
  divide 360, default 5. Four arms or more need 15 or more for now (2 arms
  at 5 degrees are 36 shapes, 3 arms 432).
- `-osjunctionkinds`: kinds split by `;`. A road or rail preset id (the
  `core.` prefix may be left out); `line:<type>` for a utility line type on
  its own; `<road>+<Supplement>` for a road carrying a supplement (a water
  main, tram tracks, trolleybus wires); `<road>+TramTracks:<Surface>` for
  its tram corridor in `Grass`, `Setts`, `Asphalt`, `Concrete`, `Pavers`,
  `Calcada` or `Ballast` (tracks are laid where it has none, #1134).
  Shorthands: `all` (the built-in
  roads, the default), `rail` (every rail preset), `lines` (every utility
  line type), `gauges` (#1151: the metro and the main line in every gauge and
  dual-gauge pair of every region, and each gauge changer between two gauges, so
  a junction in a new gauge and a dual-gauge junction are looked at),
  `supplements@<road>` (every supplement on that road) and
  `tramsurfaces@<road>` (its tram corridor in each of the seven surfaces).
- `<kind>+thirdrail:<side>[:<contact>]` (#1177): a third-rail kind with
  its conductor rail as the track picker would lay it, on `outer`,
  `inner`, `left`, `right` or `away-from-platform` (outer here, for the
  grid has no platforms), with `top`, `side` or `bottom` contact (the
  kind's own when left out). A side the tracks are too close for is
  logged and the kind's rule followed. `thirdrail@<kind>` stands for the
  kind on each of the four sides with each contact, twelve kinds.
- `<kind>+gauge:<mm>` (#1257): the kind's tram track laid to that gauge,
  500 to 2000 mm (`core.tram-street+gauge:900`, Lisbon's), or 0 for a central
  guide rail (#1307). `tramcorners`
  stands for every kind with tram track: the tram street (also at 900 mm),
  the tram avenue, tram track on grass and on ballast, and a local street
  with tram tracks in setts. With 2 arms and a small step it gives tram
  corners of every angle; with `-osjunctiontilt` on steep ground too
  (TRANSIT.md, "Tram figures and the Lisbon corner fixture").
- `switch:<main>[,<branch>][#<size>]`: a railway switch (#1147). The main
  line runs straight through the centre as one piece, and the branch (the
  main line's kind when not given) leaves it from the centre at every angle
  from the step to 30 degrees, the most a switch allows, so it splits the
  main line there as a player's would. `#<size>` sets the junction's switch
  as its page does (`1:9` … `1:65`; `auto`, the game's for the line's
  speed, when not given; `all` gives a row for every railway size). The
  lines reach far enough for the switch's length. A quadruple-track line
  (`switch:rail.high-speed-quad-…`) shows the switches on four tracks, and
  one with a double-track branch (`switch:rail.high-speed-quad-…,rail.heavy-double-…`)
  six tracks beyond the switch.
- `tunnel:<kind>`: the arms come down in the tunnel slope mode from the
  ground at their ends to a node a few metres deeper than the kind's tunnel
  starts, so each arm has a tunnel mouth; with 3 arms or more the junction
  is underground. The arms are as long as 80 % of the kind's grade limit
  needs (5 % for roads, the rail rules for track), and the cells stand that
  much further apart. `tunnels` stands for a tunnel of every built-in road
  and path and of each kind of railway (#1763).
- `ridge:<kind>` (#1763): a hill raised across the cell, and the road,
  path or railway level through it from end to end in one piece, in the
  tunnel slope mode with both ends on the ground, as the road tool draws
  it. The first entrance (towards -x) goes straight into the hillside and
  the second is reached by a cutting; `/straight`, `/cutting` or `/auto`
  after the kind asks for both alike (`auto`: what the ground suggests).
  The hill's faces are twice as steep as the least slope the game goes
  straight into (`straight_from` of the ruleset's `tunnels.mouths`, so one
  in one), steeper for a bore so deep that the box before it would come
  near `built_out`; its top is 30 m over the least depth the kind's bore
  needs, too deep to be dug from the surface, and more over a wide road. A ridge cell is one straight
  shape whatever the arms and the step. Its line has 60 m in the open at
  each end; the cells stand as far apart along x as the longest needs (a
  monorail, about 530 m) and, from row to row, 300 m, or up to about
  365 m for the widest roads.
- `ridge:monorail:<type>`: a line between two stations that goes straight
  on through the hill at its beam's height, so its entrances are up on the
  faces. `ridge:funicular:<type>`: the ground climbs at 20 % with the line
  under the hill, from a station at the foot to one on a terrace beyond the
  top, so the lower entrance is at the foot and the upper one comes out
  over the terrace; a street funicular follows its street and is refused.
  `ridge:canal:<class>` (1 to 5, the waterway classes): a canal dug up to
  8 m from the hill on each side and, once both are full, the tunnel
  between them, one way and without a towpath. `ridges` stands for one of
  each: every kind `tunnels` has, the monorails, the funiculars that may
  have a tunnel and the canals.
- `viaduct:<kind>`: the same upwards, in the elevated slope mode: the arms
  climb to a node 12 m above the centre and go onto a viaduct where they are
  6 m up; with 3 arms or more, a junction in the air. The arms are as long
  as 80 % of the grade limit needs (the ruleset's grade for the road's class,
  the rail rules for track).
- `<a>*<b>`: a crossing. Two straight lines through the centre, the second
  at every angle from the step to 90 degrees; each line on the ground is
  one piece end to end, so the second splits the first, as when a player
  draws it. A road and a railway make a level crossing, a footpath and a
  railway a path crossing between gates, and lines that may not cross on the level (high
  speed, metro, third rail; a footpath across third rail where the region
  allows foot crossings is built) are refused, and so is a motorway or an
  expressway (a trunk road with a median) on a railway or tram track: those
  pass over or under, always. With `tunnel:` on one side, that
  side is built first under the centre and the other passes over it: an
  underpass (`avenue*tunnel:footpath`, `local-street*tunnel:rail…`). With
  `viaduct:` on one side, that side is built last, over the other: an
  overpass (`avenue*viaduct:motorway`).
- `<kind>@<gap>[/<bridge>]`: a bridge. The gap is dug through the centre,
  at every angle to the line from the step to 90 degrees, before the line
  is built across it along x. `river:W` is a drainage canal W m wide
  (5 to 200) and 4 m deep, which fills to just under its banks; the line
  climbs on ramps (80 % of its grade limit) to 8 m above each bank and
  spans the water between, as a player draws it. `valley:W:D` is a valley
  W m wide at the top (20 to 800) and D m deep (2 to 120), dug with flatten
  brushes 5 m a pass, with a floor about half as wide; `valley:W:D:R` has a
  river R m wide along its floor. The line across a valley is one piece at
  the ground's height in the elevated mode, standing on structures where
  the ground falls away. `/<bridge>` asks for the span's type: `auto` (the
  default: the cheapest that does each span), `viaduct`, `girder`, `arch`,
  `cable`, `suspension`, `bascule`, `swing` or `lift`. The cells stand as
  far apart as the widest gap at the smallest angle needs.
- `monorail:<type>` and `cablecar:<type>` (#1129): lines that are not
  network track, laid with their own commands, 400 m arms. The first two
  arms are one line from the first arm's end through the centre to the
  second's: a monorail rounds a bend there (`monorail:<type>@station`: a
  station instead, which may turn only 15°), a cable car turns at a
  station (at most 90°; `cablecar:<type>@bend`: at a bend, #1144, on a
  tower with deflection sheaves where the turn is within the type's tower
  limit, a few degrees, so with a step of 1 or 2, else at an angle station
  without passengers, or refused past the type's limit). Each further arm is another line from the centre,
  as branches from one station; a monorail's share the centre station's
  platforms, with switches past it (#1145). `monorail:<type>@branch`: the
  first line runs straight through the centre, and each further arm
  branches off its beam there at a switch, at the arm's angle (a branch
  turning more than 120°, or too near another switch, is refused with the
  reason; two arms leaving the same way to opposite sides share one
  three-way switch). Every monorail line has a crossover (a turning loop, suspended)
  at each end. `monorail:<type>@depot` (#1145): the first line runs
  straight through the centre, and each further arm is a depot whose switch
  is at the centre and whose yard lies at the arm's end, 400 m out (a depot
  turning back along the line, or whose ramp has no room, is refused with
  the reason).
- `funicular:<type>`: a ridge raised along x to the cell's grade (shapes
  from the step to 60 %, one a cell), a funicular up the west side to a
  top station on the crest and a second from there down the east side.
  `funicular:<type>@bend` (#1144): a ramp raised at 20 % along x to the
  centre and on at the cell's turn (shapes from the step to 90°), and one
  funicular from its foot up round a bend at the centre to its top; the
  sharper turns are refused where the type's least radius does not fit
  the 100 m legs.
- `oil:<type>` (#1129): oil pipelines as the arms, one straight segment
  from the centre out to each arm's end (every other one drawn towards the
  centre), joining at the centre as a player's do (ends within 25 m join).
  The type is `oil.crude_300`, `oil.crude_600` or `oil.products_250`, the
  `oil.` optional; `oil` alone is every type. Pipelines stand on saddles
  above the ground, so they get no `xray`; at small angles the arms' far
  ends lie within 25 m of each other and join there, so a cell is refused.
- `-osjunctiontilt <grades>` (#1129): grades in percent split by commas
  (0 to 30, e.g. `0,3,6,9,12,15`; level ground when not given). Every kind's
  shapes are repeated for each grade, a block of rows a grade, on ground
  tilted as a plane falling towards +x (the arm at 0° runs downhill, the arm
  at 90° across the slope) through the centre's height: flatten brushes
  bring the ground at the two ends along x to the plane, then an even slope
  (`TerraformSlopeCommand`) is graded between them as wide as the arms
  reach, before anything is built. Cells stand far enough apart for its
  cuttings and embankments, and further along x for the round caps the
  slope keeps past each end (the terraformer grades by the distance to the
  line between the ends, so the flat strip runs on as wide again at each
  end's height): closer, a cell's uphill cap raised the downhill arms of
  the cell before it, and its sewers showed no fall. Bridges, ridges and movers shape their own ground and
  are built on level ground only, as are kinds whose arms reach more than
  400 m (a tunnel or viaduct of track): the log says which. Cell names end
  in `-g<grade>` when the switch is given.
- `-osjunctioncolumns n`: each kind's shapes wrap onto rows of so many
  cells (36 by default). Asked for more columns than any kind has shapes,
  kinds share rows (#1763). The log says how many cells, how far apart, the
  grid's columns and rows, and how big a map they need; if they do not fit
  the map, it stops there.
- `-osjunctionshots 0` takes no pictures; `-osjunctionquit` quits when done.
  With `-osnetaudit`, the network audit waits for the grid and runs after
  it.

It writes `cells.tsv`, one cell a line: cell, row, column, kind, arms,
gaps, `grade` (percent), x, z, the ground's range of height in the cell,
whether it was built, the segments made, the arms at the centre node (road
nodes, utility points and oil pipeline ends), the nodes near it, how many
lane ends at the centre have no turn out of them (`unjoined`: built but not
joined, counted and logged as a failure like a refused arm), `parts`,
`fall`, `network`, why any arm was refused, `road_m`, `lit_m`, and for
trams (#1257) `tram_turns`, how many tram turns through the centre node
turn by 10° or more, and `tram_r`, the least radius of those turns' curves
in metres (`-` for none). For ridge and tunnel cells (#1763) the last three
columns are read back from what was built: `tunnel`, its design (how it is
dug, its form and layout, how many bores, their width and height inside and
their shape), `tunnel_m`, its length, and `entrances`, for each one
`straight` or `cutting` and the entrance built there.

The network check (#1129), for utility lines, oil pipelines and road
supplements that are utility lines (water, gas, sewer, storm drain,
district heating, low and medium voltage, fibre, telephone, cable TV):

- `parts`: how many network parts the cell's built arms make, joined as the
  utility system's graph builders join them (`UtilitySystem.Builder` and
  `DrainBuilder`): line ends at the same point, or at the same road junction
  at the same voltage (power) or pressure tier (gas); for oil, the
  pipelines' own networks (segments sharing ends). For a supplement, each
  road at the centre junction carrying it (a power line of its voltage
  class) joins the junction's node, and a road there without it counts as
  a part of its own: the main stops at the junction. 1 is joined; `-` for
  a kind with no network. More than 1 is logged as `unjoined: <cell>:
  <why>` (the first hundred) and counted as a failure.
- `fall`, for sewers and storm drains (drawn or under the road): `ok` when
  water put in at every arm's end and at the node reaches an outfall by the
  drainage solver's own rules (`DrainageSolver`: least fall for the pipe's
  size, at most 3 m deeper than usual along a chain); every arm end lower
  than the node is taken as an outfall, or the lowest end when none is. `no`
  is a failure, logged and counted; `-` for other kinds.
- `network`: why the arms are not one part (an arm whose end is at a point
  of its own so far from the node, its rating; a road arm that carries no
  supplement through the junction) or do not fall (an arm's end that backs
  up or has no way down, and how far above or below the node it lies).

After the list, a `rail:` line for each railway kind and switch kind at
each grade: the least angle between two arms of a cell built whole (no arm
refused, no lane end unjoined), the greatest angle of a cell with an arm
refused or unjoined, and the rules' least curve radius for the line's speed
(`RailRules.MinCurveRadius`): where the turnouts and curves stop being
refused. And a `tram:` line for each kind with tram track at each grade
(#1257): its gauge, how many cells turn a tram at the centre, the tightest
such turn, and how many are tighter than the least radius the rules allow
light rail of that gauge on the open line and on depot track. A `ridge:` line for each ridge cell (#1763) says what was
built or why it was refused, as a warning where an entrance is not as it
was asked for, and a `ridges:` line counts them. And `shots/NNNN-<kind>-<gaps>[-g<grade>]-<view>.png`, in photo
mode's light at 13:00 with no panels: `top` (170 m above), `low` (120 m
away at 32 degrees, looking into the widest gap), `near` (45 m), for a
buried line or a tunnel `xray` (the underground view), and for each tunnel
arm `mouthN` (60 m away, looking along the arm into its mouth), for each
tunnel that was built also `mouthN-eye` (from the eyes of one standing 35 m
before that entrance) and `inside` (out of the first entrance, from inside
the bore), for each
viaduct arm `endN` (where it goes onto the viaduct), for a bridge `side`
(from down the valley or river, nearly level; its `top` is taken from as
high as the bridge is long). For a crossing, the
centre node should have 4 arms; for an underpass or an overpass only the 2
of the line off the ground; a bridge's and a ridge's nodes are not checked. No wild trees stand
round tunnel and ridge cells: that land is planned as transport land, on
which none are drawn (a bare map has a lone tree now and then on land that
is not planned). The log lines begin `OpenSquare: junction grid:`.

```
OpenSquare.exe -osnewmap 12000,9000,1,llll,land,0,0,0 -osjunctiongrid D:/grid/arms2 ^
  -osjunctionarms 2 -osjunctionstep 5 -osjunctionkinds all -osnetaudit D:/grid/arms2/audit -osnetauditquit
```

Every type of tunnel (#1763), down from open ground and through a hill; the
first needs about 29 by 16 km and the second about 6 by 2 km:

```
-osnewmap 32768,32768,7,llll,land,0,0,0 -osjunctiongrid D:/grid/tunnels -osjunctionkinds tunnels -osjunctionstep 180 -osjunctioncolumns 10 -osjunctionquit
-osnewmap 8192,4096,7,llll,land,0,0,0 -osjunctiongrid D:/grid/ridges -osjunctionkinds ridges -osjunctionstep 180 -osjunctioncolumns 10 -osjunctionquit
```

The other networks (#1129), each on a flat map with `-osjunctionquit`:

```
-osjunctiongrid D:/grid/lines -osjunctionkinds lines -osjunctionarms 2 -osjunctionstep 5
-osjunctiongrid D:/grid/oil -osjunctionkinds oil -osjunctionarms 2 -osjunctionstep 5
-osjunctiongrid D:/grid/rail -osjunctionkinds rail -osjunctionarms 3 -osjunctionstep 5
-osjunctiongrid D:/grid/supp -osjunctionkinds "supplements@local-street;supplements@avenue;supplements@rural-road" -osjunctionarms 3 -osjunctionstep 5
-osjunctiongrid D:/grid/tilt -osjunctionkinds "line:sewage.pipe_300;local-street+Sewer;local-street+StormDrain;rail" -osjunctiontilt 0,3,6,9,12,15 -osjunctionarms 3 -osjunctionstep 15
```

`JunctionGrid.Shapes` is tested without Unity (`JunctionGridTests`); the
network parts, the fall, the grades and the least angles too
(`JunctionGridChecks`, `JunctionGridChecksTests`), and the ridges against
the rule for tunnel entrances itself (`RidgeShape`, `JunctionGridRidgesTests`).

## Road markings

Paint follows the region's style (`RoadMarkingStyle`, `Core/Roads/Markings`; a
region's pack adds one with `RoadMarkingStyles.Register`, the style's id being
its speed sign style's, "vienna" or "us"). The rules are Unity-free
(`RoadLineRules`, `JunctionMarkingRules`); `RoadMeshBuilder.Markings.cs` lays
them on the road.

- **Between lanes going opposite ways:** a continuous line. Two lanes each way:
  a double solid line. Two lanes in all: dashes on a slow road, a solid line on
  a fast one (from the style's `FastFrom`) and on a motorway, and none on a
  local street narrower than the style's `CentreLineFromWidth`. The colour is
  the style's centre colour (white; yellow in the United States).
- **The player's centre line** (#1139): the lane editor has a row of
  pictures for a road whose two directions meet (none for a one-way road, or
  one with a median or turn lane between them): as the rules give it, broken,
  continuous, double continuous, overtaking one way only (a broken stroke on
  that traffic's side beside a continuous one), or none. It is in the region's
  centre colour and dashes, and is kept per stretch (`CrossSection.CentreLine`,
  saved with the road's settings); on a built road's Lanes page it rebuilds
  this stretch or the whole street, as the page's choice says. Lines carried
  across a junction still follow the rules.
- **Between lanes going the same way:** dashes, longer on fast roads; solid
  where a lane change is banned (`change:lanes`).
- **Shared turn lane:** on each side, a solid line next to the road lane and a
  dashed one on the turn lane's own side.
- **Edge lines:** inside the traffic lane where it meets a shoulder, a parking
  strip, a buffer or a bike lane (each as the style says), and along the outer
  lanes of a road with no kerb (rural, trunk, motorway). None against a kerb.
- **No paint** on gravel, earth, grass or ballast.
- **At a junction:** a stop line across each approach lane at signals, all-way
  stops and the stop approaches of a priority junction; a give-way line (dashed,
  or sharks' teeth where the style has them) across each yielding approach, and
  across a roundabout's entries (not on a short link between two of them, see
  "Where vehicles wait"). Set back from the junction's edge, further
  where a crossing lies there: always behind the crossing's paint, with half a
  metre clear (`CrossingPaint.LineBack`, #1175). A road coming up to a level crossing (railway or
  tram track of its own) has a stop line 3.2 m back, behind the barrier or the
  tram signal, where the style's `LevelCrossingStopLine` says (#1141). An arrow on each lane marked with turns
  (`NetLane.Turns`), 10 m back, on lanes of 14 m or more.
- **Across a junction:** where two roads meet as one straight road and nothing stops either (a plain joint of two roads, or the two main roads of a priority junction), the centre and lane lines run on over the junction's surface (`JunctionThroughLines`), a line only where both roads have it in the same place and kind. The edge line of a road with no kerb runs on too, broken across the mouth of a side road (none in the United States' style: the style's `MouthEdge`). Lines against parking, shoulders and bike lanes stop at the junction. Not at signals, all-way stops and roundabouts, which have their own paint.
- **Signs:** a give-way or stop sign stands beside each approach the rules tell to give way or stop (`PrioritySignPresenter`, models of `core.europe-signs`), on the side the traffic keeps to, 3 m back from the junction.
- **Crossings:** each marked crossing (`TurnType.Crosswalk`) is painted on a
  straight line from kerb to kerb, square to the road it goes over, as far out
  as the further of its two pavement ends (`CrossingPaint`, #1175): zebra bars
  of equal width and equal gaps, parallel to the road, centred between the
  kerbs. People walking keep the crossing's own gently bowed path; only the
  paint is straight. An unmarked one has no paint, or two dashed lines where
  the style says. A kerb ramp drops the pavement to the road at each end of
  the line, and people on the crossing are drawn down and up it
  (`RoadSurfaceLevels.OnCrossing`, see "For traffic code").
- **Where there are none** (#1199, `CrossingRules`): no zebra and no stop or
  give-way bar across a motorway or a trunk road, links included (by road class, in
  every region), and none at a node where two pieces of one road meet in line
  (two arms, same class and same lanes, within 20 degrees of straight on). Where a
  local street meets a trunk road, the crossing goes over the street's arm only.
  A crossing the player marked, or one at signals, stays at an in-line node, and
  so does the stop bar at signals; nothing brings one back across a motorway or
  trunk road. The lane network drops those crossings (`LaneNetworkBuilder`, so walkers do not
  use them either) and flags the node (`NetJunction.InLine`) for the paint.

White paint is the road material's marking submesh; yellow is submesh 10
(`RoadMeshBuilder.YellowMarkingSubMesh`); coloured lanes are submeshes 14 to 16.

### Changing and adding markings (#1406)

The rules paint every road; the player changes a line where it is set, and
paints the rest by hand. The tools are in Roads, "Road markings". The first one
is a picker: a click on a line opens the road's Lanes page at that lane, one on
a stop line, an arrow or a crossing opens the junction's card.

- **The region decides, not the units.** The style is the one of the map's
  region kit (`RoadMarkingStyles.Active`): the unit setting changes the numbers
  shown, never the paint.
- **Edge lines** (`CrossSection.EdgeLine`): as the rules say, continuous,
  broken or none, in the lane editor under the centre line.
- **Lane lines:** with a lane selected, a row for the line on each side of it:
  broken, continuous, or continuous on one side only. It is the lane change ban
  of `change:lanes`, so traffic keeps to it.
- **Stop lines** lie up to 8 m further back, in half metres, on the junction's
  card (`ArmSettings.StopBack`), and vehicles wait there ("Where vehicles wait"
  below).
- **Lane arrows** show the turns a lane really has: after a turn ban, a filter or
  hatching the arrow drops the closed ones (`LaneArrows`).
- **Coloured lanes:** bus, tram and cycle lanes have the region's colour, with
  its word or a bicycle. The colour tool changes one stretch, or leaves it bare;
  on any other lane it opens the lane editor.
- **Parking bays** are lined as their layout says (parallel, angled, square to
  the kerb), and reserved bays carry their picture or word (`BayLines`). The
  parking tools beside the markings choose both.
- **Words and pictures** (`RoadLettering`, `RoadSymbols`) only show. The words
  offered are the region's; another is typed: A to Z, digits and `- / ! + .`.
- **Hatched islands** keep vehicles off. On a road one lies beside the lanes and
  is refused over them; over a junction the turns that cross it are closed
  (`LaneNetworkBuilder.Hatching.cs`), except where a lane would have no way on.
- **Box junctions:** where the way out of a junction is full, a road vehicle
  drives in and stands there, in the way of whoever crosses. With a box painted
  over the junction it waits before it. Vehicles always wait before
  roundabouts, tolls and tracks. The box is painted with the tool or on the
  junction's card.
- **Stretches kept clear** (3 to 60 m of a lane): nobody comes to a stand on one,
  and the lane holds that much less traffic. One that reaches the stop line is
  kept clear too: the first vehicle waits before it until it may go.

Painted things are items of the surface layer ([SURFACES.md](SURFACES.md)), so
they are undone, saved and moved with their road as plazas are. Edge lines and
stop lines are saved in `core.road-paint` ([SAVES.md](SAVES.md)). A change that
is only paint draws the road again and leaves its lanes and traffic as they are
(`RoadNetwork.PaintVersion`).

### Where vehicles wait (#1625)

Every road vehicle (cars, lorries, buses, coaches, motorcycles, and bicycles in
their own lane, which has a line too) waits for a junction with its front at the
near edge of the line painted across its lane. `ApproachLines` says where that
is, for the paint and for the traffic: the network adapter puts it on the lane
as `Lane.StopBack`, and `TrafficSim.StopLines.cs` answers every question about
where a vehicle waits. Where nothing is painted (motorways, gravel, the main
road, a lane too short for its line) it waits at the lane's end. Trams and
trains keep their own places.

- **A short lane:** a vehicle longer than the lane has before its line goes on
  past the line until its tail is off the junction behind.
- **A full lane** holds what stands before its line, not before its end. Where
  that costs its last place, the next vehicle waits before the junction behind: it
  would stand there with its tail in it. Queues still stand in junctions as
  before (#1406) once a lane would be full without the line too.
- **A short link between two roundabouts** (three arms or more at each end)
  has no line, neither paint nor stopping place, when a lane has no room for two
  cars (13 m) before the line: with the usual crossing, lanes of up to about
  16.8 m. Its front car waits at the lane's end, on the crossing if there is
  one. With the line, small roundabouts close together lock each other sooner. All
  lanes of that road go without, and a line the player moved back stays. A link
  between a roundabout and a signal or another junction keeps its lines.
- **A stretch kept clear up to the line:** the vehicle stops, asks for its turn
  and serves its stop sign before the stretch, then crosses stretch and line at
  once. One vehicle at a time crosses, so a long stretch there lets fewer
  through at each green. A stretch with less than the vehicle's length before
  it in its lane, or before the place where it can change into its turn's lane,
  does not hold it.
- **At signals** nobody sets off from before such a stretch who would come to the
  line only after amber: it waits for the next green. In the first half of a
  green it goes whatever the way, and after three cycles at any time. A green
  with detectors stays on for one on its way over, up to its longest time.
- **The vehicle behind** one that drives on over the line brakes for the line
  itself when it must wait there, so a line far back needs no emergency stop.
- **A bus still to change onto a tram track** goes past the line where the track
  lets it on only beyond that (the track's last metres).
- **A vehicle that has its turn** lets nobody in from the lane beside, on any lane,
  with a line or without (motorways, uncontrolled junctions): nobody may join
  ahead of it, so it would stand there holding the junction. Those that must
  change lanes join behind it; the vehicles after it still slow for them.
- **A roundabout's entry** leaves room for one car on the ring: from behind a line
  vehicles come on more slowly, and a small ring would fill and lock. A short link
  between two roundabouts does so too, though it has no line.
- **Older saves:** a vehicle already past the line stays where it is, and goes on
  when it may.

Queues in junctions are `TrafficSim.Boxes.cs`. A block whose four junctions lock
is found as a ring of full lanes is, through the vehicles standing in the
junctions, and broken the same way.

## Not yet

- Painted by hand (#1406): only Latin capitals and digits; the lines between
  parking bays run on where a tram's sweep takes the kerb; away from the
  players' views only the first vehicle waits before a stretch kept clear; the
  queue behind it may stand on one further back.
- Road markings: lines against parking, shoulders and bike lanes
  and the lines of a road that bends at a junction are not carried across it; the
  give-way and stop signs are the European models in every region. People waiting
  and walking on crossings are drawn as any pedestrians are (`TrafficPresenter`).
- Machines, crews and spoil heaps at road works, and temporary signals that let
  both directions take turns through one lane (#730): one direction stays open and
  the other goes round. A bridge deck's rebuild from the deck designer is always
  phased, with no traffic management charge. The utility lines under a road being built work at once, and buildings along
  it are reached as soon as it opens.
- A roundabout's ring, the console's test grid and streets imported from
  OpenStreetMap are built at once; so are junctions made where a new road
  crosses an old one (the old road stays open).
- The lane editor has no per-direction speed limits, and nothing for the
  utility lines under the road beyond the supplements. The price of a
  rebuild in place leaves out the grading of a wider road until it is made.
- Trams and trolleybuses running on their tracks and wires.
- Turn pockets: arrows on the pocket, pockets on roads with no median or
  turning lane (the kerb moving out), near-side turn lanes and lengths set
  per junction (vehicles change into the pocket over its taper since #563).
  The taper is drawn in 3 m steps, the slices of the road mesh.
- Tunnels. Roundabouts: a turbo's lanes are drawn as concentric circles
  with a straight divider (a real turbo's lanes spiral, with lane arrows and
  raised entry splitters); a spiral line is drawn wherever a road joins at a
  ring segment's end, even a one-way road that only enters; lights on the
  ring itself are not drawn; and the island is plain grass (no planting,
  monument or player decoration). A redesigned ring (#737) loses
  the settings made at the old one's nodes, and a ring imported from
  OpenStreetMap cannot be redesigned.
- On viaducts: ramps leave or join through a junction, not as a lane
  tapering off beside the deck (no auxiliary lanes or gores yet); junctions
  in the air are drawn as a flat deck on the node's pier, without the
  wider cap beam or extra columns a real one has, and their works are not
  timed apart from the roads' bridges.
- Under bridges (#35): landmark bridges (placed assets such as the Ponte 25
  de Abril) do not yet declare their solid parts (towers, piers, anchorages)
  or their deck's underside in asset.toml, so nothing keeps clear of them or
  under them. A
  utility facility's footprint is checked as an unturned square. Rail-only
  clearances follow the line's road class as roads do.
- Vertical clearance under viaducts over water for shipping.
- The state's budget (issue #325, [POLITICS.md](POLITICS.md)) pays for the
  roads it grants the mayor's requests at the plan's estimate; what the
  state really spends building them, or in god mode, is only totalled
  (`GameSession.StateRoadSpent`), not taken from its budget.

## Traffic light posts (#1132)

At a signalled junction each approach (the lanes that arrive side by side, one way) has one post on the pavement side of its outermost lane, never one per lane. Where the opposing carriageway leaves at least 1.2 m of free ground beside it, a second post stands on the median. An approach of three lanes or more is also hung from a mast arm: a tube from the pavement post across the lanes, with a head and a lit lamp over each lane. The rules are in `SignalPosts.Plan` (Unity-free, tested in `FurnitureSitingTests`); `TrafficPresenter.DrawSignals` only draws them.
