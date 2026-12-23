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
(asphalt and concrete alike, then pavers, setts, calçada, gravel, dirt), so a gravel lane joining an
asphalt road meets an asphalt junction; where only gravel roads meet, it is
gravel. Between asphalt and concrete, the one with the most carriageway
meeting there wins (asphalt on a tie), so a concrete motorway keeps its
concrete where an asphalt slip road joins it; where the plate runs on along an
arm as a strip, the strip is that road's own surface (#1209). An imported
pavement mapped as grass (`sidewalk:surface=grass`) is a grass verge, drawn
green (#1209). Snow whitens a carriageway in its own surface's colour (see
[SKY.md](SKY.md), "Snow on the roads"). The developer switch `-ossurfacedemo`
(with `-osdemo`) lays a street of each surface with its own junction plate,
to look at them in a player build; they have not yet been checked by eye
there (issue #589).

**Presets** (`RoadPresets`) are written for right-hand traffic and mirrored for
left-hand traffic (`CrossSection.Mirrored`, strip order reversed). Built in:
local street (12 m, the original road), local street with parking, one-way
street, collector, avenue, rural road, country lane, motorway, pedestrian
street, narrow street (9 m, setts, 30 km/h), serviced street (local street
with water, sewer, storm drain, low voltage and fibre under it), wide street
(2+2 with parking), tram street (collector with tram tracks and catenary),
avenue with tram (`core.tram-avenue`, 26.6 m: two lanes each way with the
trams' own two tracks down the middle, kerbed off by 0.6 m buffers, under
tram wire; a road like any other, also the Erasmusbrug's deck), trolleybus avenue (bus lanes and overhead wires), trunk road (90 km/h, wide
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
and railway track are not offered). Every change goes through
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
as one command a stretch.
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
police and ambulances. Reserved bays come first along each kerb (at least one
when set; the least needed dropped first on a short kerb), general bays after;
private cars only use general bays. `KerbParkingChoices` is the HUD and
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

Households do not drive in traffic yet: the car trips are the stand-in random
trips (`traffic trips`), a share of them electric, and the fleet is as large
as the most electric cars out at once. When households drive, each one's car
becomes an `EvCar` and the same rules apply. `parking ev` shows the figures.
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
painted or not. Which sign is drawn follows the sign style of the player's units
(`SpeedSignStyles`): in km/h the Vienna Convention's red ring, from 10 to 130 in
steps of 10, and in mph the United States' white rectangle reading SPEED LIMIT,
from 5 to 80 in steps of 5. Entering a lower zone of 20, 30, 40 or 50 km/h from
roads that all have a higher limit is signed with a zone plate ("ZONE 30": the
ring over the word) instead of the ring; the US style has no plates. Models are
in `core.europe-signs`, made by `Tools/assets/europe_signs.py`. A limit with no
whole number in the style's units (45 km/h, or 50 km/h read in mph) has no sign.
A region's pack adds a style with `SpeedSignStyles.Register`: its units, the
model prefix, the limits it has signs for and optionally its zone plates.

Not yet: the signs of other regions' packs (only the two styles above), the end
of a zone sign, traffic calming, and a zone that streets built later inside it
join.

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
water. Where elevated roads meet in the air the junction is drawn as a deck.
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
`RoadCrossSectionInfo.Link` on a segment), not the class and lane count.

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
a viaduct that clears the lower road's `min_clearance` plus the deck, or under
a viaduct that clears its own; otherwise roads at the same height (within
1.5 m for a constant slope) meet at a junction at the existing road's height,
and anything else is refused. On a viaduct only a road carried on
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
The embankment reaches each span's abutment to within 0.25 m: the profile
graded has a point at each end of a span and one just outside it
(`RoadGrading.CurveProfile` with spans, issue #1238), where a point every
4 m alone left up to 4 m of road in the air before the abutment.
A ramp steeper than its class allows is refused, and the road tool says how
long it must be (its rise over the grade limit). Where a bridge ends in the
air, at a junction or a dead end, it stands on a pier rather than an
abutment wall (`RoadMeshBuilder.AddBridges`); the junction is a deck at the
node's height. Slip ramps are ordinary one-way roads joined this way: the
junction's corners are worked out like any other's.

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
   its abutments.
2. **What it passes over** (`BridgeObstacle`): water, from the map, with its
   highest tide where the sea comes in; roads it crosses above (they keep their
   class's `min_clearance`, no pier on them); buildings, public services,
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
3. **Piers.** Zones no pier may stand in (with a 2 m margin) become single
   spans; the free stretches between them get evenly spaced piers, 30 m apart
   low down and up to 70 m apart for tall piers. Spans under 12 m are folded
   into their neighbours.
4. **Type per span** (`BridgeType`), the cheapest that does it: viaduct (beams,
   up to 50 m), girder (haunched box girder, up to 260 m), arch (up to 550 m,
   only where the valley has room for the arch under the deck), cable-stayed
   (up to 1,100 m), suspension (up to 2,000 m). Longer gaps are refused.
5. **Chosen type** (`BridgeStyle`: the B key, the bridge row of the roads
   menu, `road bridge`). Viaduct and girder apply to every span. Arch,
   cable-stayed and suspension make one main span per bridge: an arch springs
   from where the ground lies a sixth of its span under the deck (a tied arch
   over the deck where there is no room under it); cable-stayed and
   suspension take in neighbouring spans up to their preferred main span
   (300 m, 600 m). A type that cannot span the gap is refused, with by how much.
6. **Clearance.** The deck's underside (1.5 m for a viaduct; girders span/40
   at mid-span and span/20 over their piers; 2.5 m cable-stayed; span/120,
   3 to 8 m, suspension) must clear every obstacle; the plan says what it is
   too low over and how much higher the road must be.
7. **Price** per span: deck area times the type's price per square metre
   (EUR 2,500 viaduct, 3,800 girder, 5,500 arch, 7,000 cable-stayed, 9,500
   suspension; longer spans of the last four up to half as much again), plus
   EUR 60 per square metre for each metre of pier height, plus water
   foundations. Free in the scenario editor.

The spans are kept on the segment (`RoadBridgeSpan`, curve parameters, saved
since `core.roads` version 4), so piers stay put: splitting a road maps them
onto both pieces, widening a road prices the extra deck on the same spans,
and a new road may not pass under a bridge where one of its piers stands
(`RoadPlan.Problem.Pier`). Elevated roads saved before version 4 get their
bridges designed afresh when drawn.

Drawn at true scale (`RoadMeshBuilder.AddBridges`): piers (two columns and a
cap beam under decks wider than 18 m), abutments, haunched girders, deck
arches with columns, tied arches with hangers and wind bracing, cable-stayed
pylons with fans of stays on both sides, suspension towers with main cables
sagging a tenth of the span, hangers every 10 m and back stays to anchorages.
The road tool's preview draws the same structures.

Rulesets can change all of it in a `bridges` table (see [RULESETS.md](RULESETS.md)).

### Movable bridges

**Drawn and set** (#564): while a road-built movable span is not shut
(opening, open, closing), its stretch of the road deck is left out of the
road mesh (`RoadMeshBuilder.DeckGaps`), so only the moving leaves, swing span
or lift span drawn by `MovableBridgePresenter` show there. A click on a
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
numbers; B key, `road bridge bascule|swing|lift`):

- **Bascule:** two leaves meeting in the middle, tipping up on counterweights;
  up to 100 m (main span 60 m), EUR 12,000 a square metre.
- **Swing:** the span turns on its pier to lie along the channel; up to 160 m,
  EUR 10,000.
- **Vertical lift:** the span rises level between two towers, 40 m
  (`LiftRise`); up to 170 m, EUR 13,000. Its towers are drawn with the road.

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
nobody is on the span, opens (90 s; a lift 120 s), stays open while the boats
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

**Not yet:** the road's own deck under a raised road-built leaf is still drawn
(the moving slab is drawn over it); the bridge tool's panel shows no opening
rules (the console sets them); retractable, pontoon,
tilting and rolling bridges.

### Building under bridges

One rule (issue #35, `OverheadClearance` in Core/Roads/Bridges, plain .NET)
for anything placed under a bridge or viaduct: it may stand where it fits
below the underside of every deck over it less the clearance its kind needs,
and never on a support. `OverheadStructures` (Simulation/Roads) reads the decks
from the kept spans (`RoadBridgeSpan`), cut into pieces at most 4 m long, each
with its lowest underside (haunched girders deeper over their piers, an arch
under the deck filling the room down to its springings); a pier or abutment
stands where each span starts and where a run of spans ends, as wide as the
deck and 2 m thick, kept 2 m clear (`pier_margin`).

- **Roads and railways** under a bridge are checked where they cross it: they
  pass where the deck clears their class's `min_clearance` and no pier stands
  (`RoadPlan.Problem.Pier`); too close under it, the tool says by how much
  (`RoadPlan.ClearanceShort`).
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
below (their class's clearance over their deck, no pier on them) and over
buildings, services, transport facilities and utility works (their roofs plus
`building_clearance`).

**Landmark bridges** (issue #571) take part when their asset declares
`[clearance]` (docs/ASSETS.md): their towers, piers and anchorages are
supports, and their deck's underside is a deck, so everything above is
checked under them as under a road bridge, and the service tool no longer
refuses the whole footprint. A new elevated road keeps clear of their
solids and over their deck where it passes above it; one whose deck would
run into a tower or pier is refused with "Runs into a landmark's pier or
tower" (`ObstacleKind.Support`), not told to rise, and a tunnel deep under
a pier passes it (issue #1001). Tower Bridge
(core.landmarks-uk) declares its four towers and its deck. The Ponte 25 de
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
imported road through a road bridge's pier, unless it is a motorway or a
trunk road (#1238, below).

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
- **Bascules.** Tower Bridge's road deck runs over its `[movable]` span at
  its level, so the movable-bridge machinery (`MovableBridgeSystem.LanesOn`)
  bars its lanes while the bascules are raised, as for a road's own bascule.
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
  and along its heading. In a city import only the streets OSM joins to the
  bridge there, or that end short of it heading for it, are joined
  (`OsmDeckJoins`, #1205): a road under the deck's end stays on its ground.
  A slip road that leaves or joins the bridge far from the deck's ends is
  joined to the deck's side (#1238, `DeckEnds.FitApproach` with `sideJoins`,
  `OsmDeckJoins.Fit`): where the part of it the deck carries ran onto no deck
  end (none in reach, or one more than 30 m behind what is left of it, which
  it would double back from) and it leaves the deck's line more than 30 m
  from every deck end, it starts or ends on the deck's line there, at the
  deck's height, and the road editor joins it to the deck as it joins a road
  drawn to a deck's middle. Tied to the deck's end 120 m on, a slip road on
  the Vasco da Gama Bridge's north viaduct doubled back and was refused. A
  road that starts or ends on a deck is carried by it as far as it stays on
  it from that end (`DeckCarries`, #1238: within the deck's footprint, no more
  than 2 m under its underside nor over its top): there it passes neither
  over the deck nor under it, so the bridge it is built as asks no clearance
  over the deck's top and stands no pier through it, and the check under
  landmarks does not take it for a road with no room under the deck. This
  holds for a player's road too. Measured against the deck it stood on,
  that slip road was refused as a bridge 17 m too low over a building (the
  deck's top is what stands on it too, and the building clearance comes over
  that). A road that only crosses the footprint, joined to nothing there,
  keeps every rule. A
  deck is one road where OSM has a motorway bridge's two carriageways apart, so
  the turn from one one-way road straight back into another is barred at its
  end. A street on the ground passing under a high deck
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
  over cables, stays or a tied arch, does not fit; tunnels take a second
  cell beside, not a second level. What passes under the new deck keeps its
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
carried. Demolishing the structure leaves the deck standing as a bridge of
its own.

The Roads menu has four "Second deck" tools (issue #569, `PathToolsHud`):
beside on the right, beside on the left, below and above. Click a bridge or
tunnel: the deck takes the road tool's chosen cross-section
(`RoadTool.Section`), the hint says where it goes, how long it is and what
its paving costs (`RoadCosts.Build` over the structure's length; the
structure's share is added when it is built), or why it cannot go there, and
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
nearer in plan); double-deck tunnels; the structure's upkeep is not shared
between its decks (each pays for its own deck area); a roundabout cutting a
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

At a motorway or trunk diverge or merge (#1250, `MotorwayForks`, `LaneNetworkBuilder.MotorwayForks.cs`), the lanes are mapped
one by one too, instead of every lane to every lane. A fork is a node of three one-way motorway or trunk roads (slip roads
included), one in and two out, or two in and one out. The slip road is the one marked as a link, else the one with fewer lanes,
then the lower speed limit, then the sharper angle: the same choice that decides who gives way at a merge. Its side is read from
where the lanes lie a little way out, else the kerb side, so left-hand traffic is the mirror.
- At a diverge, the lanes on the slip road's side go to it and the others run on along the main road, in order. How many go to the
  slip road: the lanes marked for its side in `turn:lanes` where the marks are whole and in order, else as many as the main road
  does not need. Where the main road needs every lane (three lanes on and a lane off), the lane next to the slip road may go
  either way.
- At a merge, the slip road feeds the lanes on its side and the main road the rest; where the main road fills every lane, the
  slip road merges into the lane beside it.
- Within each side, a lane gained is fed from its neighbour and a lane dropped merges into it, on the slip road's side. Bus lanes
  run on into bus lanes.
- Cars change lanes before the fork. Where a lane cannot (a solid line, `change:lanes`, or a tunnel where drivers keep to their
  lane), it keeps a way to the other branch, so no route is lost; those turns may cross, as the lines on the road say.
- Where a branch has no lane for cars (a bus-only slip road), or a vehicle could no longer reach a branch, the junction keeps
  every turn as before.
- Where four or five one-way motorway or trunk roads meet, all but one the same way and as many lanes on that side as on the
  other (#1238, Lille: two, two and one lanes come up side by side into five), each road's lanes run on into the block of lanes
  beside it, in order across the way, one to one.
- Where a two-way motorway or trunk road splits into a one-way road in and a one-way road out (#1238, Strood, onto a
  roundabout), no car turns from the road in round the gore into the road out: it would turn back on itself through the split.
  The network audit's route check holds to the same rule (`OsmRoadGraph`): at a node of just those three ends, the two
  one-way roads pointing back within 75 degrees of the way the two-way road leaves, it finds no route round the gore either
  (#1238, Ashford: the A28's carriageways ending on the two-way bridge road), so it does not ask the lanes for one.

The control stays as it was (#1243). `MotorwayForks.Events` says how a node of four or more such roads would split into forks a
few metres apart (joins first, nearest first; then exits, furthest out first); those nodes keep every turn for now.
The import takes the plainest of them apart itself (#1238, `OsmStreetNetwork.Weaves.cs`): where one slip road joins a one-way
carriageway on the node the next one leaves from, as between the loops of a cloverleaf, the exit is moved 20 m on, so
the two are drawn and driven as two forks.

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

Imported motorways and trunk roads are laid as ribbons (#1250, #1251;
`MotorwayRibbons`, `MotorwayRibbonDrawing`, `RoadMeshBuilder.MotorwayForks.cs`),
so that each one-way piece ends on the same points as the next, however short
the pieces are. Only the drawing moves, by under 1 m mostly and at worst 5.5 m
where six lanes split; the simulation keeps the roads and lanes as built.
Players' roads are never among them.

- **The carriageway** is one smooth line through all its pieces and forks. At
  a fork its edge away from the slip road runs on, although the two pieces are
  of unlike width on one centre line; where the map's line jogs aside over a
  few metres, that is spread out too. Real bends stay (cut by 0.6 m at most or
  so), and a road stays in place where it reaches a junction with a plate.
- **The slip road** follows its own line. It lies against the single
  carriageway's edge at the node and only ever goes outwards from there. Its
  place at the node is measured from the carriageway's first point, on the
  node's line across, so it starts on the edge where the carriageway turns
  away from the node too. What
  would lie over the carriageway is cut away at the carriageway's edge, over
  as many pieces as it takes. Two roads that part at one fork, stay side by
  side and come together again at the next are each the other's slip road at
  one end: each end cuts its slip road as far as half way, and the fork at the
  far end is no fork of the slip road's own (#1238, Palmela: a toll plaza's
  two pairs of lanes, 165 m; taken for one, the carriageway itself and the
  road both run into were cut at the carriageway's own edge line, and 60 m of
  road were not drawn). Its hard shoulder starts as wide as the
  carriageway's, and so does the hard shoulder of the carriageway that goes on, on
  the slip road's side: where the single carriageway has none, both start at none
  and widen to their own (#1238, Chevening: the M25's two lanes, with no hard
  shoulder, where the slip road to the M26 leaves; the square end of each stood
  out beside the carriageway). Until it has parted it is laid in the carriageway's surface, so an
  asphalt slip road changes from concrete on one line across it. One that
  turns off sharply swings out in a curve, with no notch at the node.
- **The paint between them**: a dashed lane line while they run side by side,
  then a paved gore with chevrons until it is 2 m wide. On a viaduct the gore
  has a deck under it.
- **Lanes gained or dropped**: both pieces taper to the strips they share
  (`LaneTaper.Meet`), whatever strips lie beyond the lanes; a strip only one
  of them has runs out to nothing. The line beside the lane that ends goes on
  until the lane is too narrow to use. Where the first piece is too short for
  the taper, it runs on over the next ones. Lanes that open and close again
  within 100 m are not opened, so the road does not swell and pinch back.
  Lanes open on the side the lane network opens them, one at each side where
  a road widens about its middle, so vehicles run straight on over the joint.
- **Bends**: two one-way pieces that meet at a corner (35 to 140 degrees) are
  laid round one curve, up to 45 m along each, with no plate. Two slip-road
  pieces get the curve at any sharper angle too.
- **A ring that turns away from its exit**: a fork whose slip road goes
  straight on (within 35 degrees) while the carriageway turns off by up to 60
  degrees, as a teardrop roundabout's ring where its exit leaves (#1238,
  Strood), is laid as a fork with no plate, the ring's outer edge running on
  from the road in.
- **One-way roads side by side into one**: where four or five one-way
  motorway or trunk roads meet, all but one the same way and together as many
  lanes as that one (#1238, Lille: two, two and one lanes into five), each
  ends on its own block of that road's lanes, in order across the way, with no
  plate; the outermost two end on its edges.
- **One-way roads into a two-way one**: where one or two end at a two-way slip
  road, each is led into the half with its own way over 28 m. Where a map's
  two carriageways end at one node at the end of a landmark's two-way deck
  (a motorway bridge such as the Ponte Vasco da Gama), each runs on to its
  own half of the deck with its lane lines, joined on one straight line
  across, with no plate narrowing onto the deck; the deck is the landmark's
  and stays as its model has it. The import bent the carriageways in to that
  node over their last piece, so they are led back out over that whole piece
  (up to 120 m), not wound in and out over 28 m. That holds where a slip road
  joins or leaves the carriageway at the far end of that piece too (at
  Sacavém, 35 m before the deck): the fork does not shorten the lead-out, so
  the edge makes no V where the deck begins. A carriageway with more
  lanes or fewer than its half ends as wide as it is, in the half's middle.
  A slip road that the import ends at the deck's end beside its carriageway
  (the bridge has it join or leave on the deck, which has no lane for it)
  lies against the carriageway's outer edge and opens out of nothing there.
  So does each of several (#1238, the north viaduct of the Ponte Vasco da
  Gama: on the bridge two slip roads come together in one collector lane,
  which joins the carriageway further on; at the deck's end that is a
  carriageway and two slip roads one way). The one further out, 30 m from
  the deck, is cut at the edge of the other as far as it lies over it, as a
  slip road is at its carriageway's (`MotorwayRibbons.CutBeside`). Before,
  a second slip road left the node as no join at all: a plate with jagged
  edges and no markings. The outer edge is told from where the deck's lanes
  lie, so it holds where traffic keeps left.
  Where a two-way road splits into a one-way road in and one out (#1238,
  Strood: one lane each way into a one-lane road in and a two-lane road out
  onto a roundabout), a road with more lanes than its half keeps the lanes
  next to the other half in line with the half's, and its others open out
  of the outermost of those, so it starts no wider than the half.
  A two-lane road opening into a dual carriageway of two lanes each way
  (#1238, Ashford) runs its extra lane out the same way, at the half's outer
  side, away from the other way.
  Where the bridge the deck stands for has a slip road join or leave on it
  by the deck's end (one far from the deck's ends is joined to the deck's
  side, see "Map imports" under the landmarks' decks),
  the import starts or ends that slip road at the deck's end beside its
  carriageway: it opens out of the carriageway's outer edge there (or runs
  out into it), as the deck has no room for it, so the edge runs straight on
  to the deck's with no notch.
- **Cycle lanes**: a cycle lane beside a motorway or trunk carriageway (not
  between its lanes) is a strip of its edge, as a hard shoulder is, so such a
  road is laid as the others are: a lane that turns into a cycle lane tapers,
  and a one-way road with one runs into its half of a two-way road with no
  plate (#1238, Kent). How the lanes join is the lane network's, unchanged.
- **Knots**: a node of two one-way roads in and two out, the two in within 60
  degrees of each other and the two out too, is where the map has a merge and a
  diverge a few metres apart, which the import makes one node of (#1238,
  Ashford: three loops of the M20's junction 9, 2 to 6 m apart, two trunk
  carriageways or a slip road and a loop in, a loop and the A20, the A28 or a
  link out). It has no plate. Each road in goes on as the road out on its own
  side across the traffic, in line with it: their lanes are matched from the
  side the other two lie on, which neither moves, and lanes only one has run
  out or open at the outer side; the strips beyond the lanes there are as wide
  as the mean of the two. The two pairs lie side by side across one line at the
  node, their surfaces touching there and their lanes as little off the map's
  lines as can be, like two roads that touch at a point and part again: the
  edge and lane lines of each pair run on through the node, none crosses
  another, and nothing of one lies over the other. All four roads are led to
  their places, square to the line, over 40 m (a road turns by up to half the
  angle between its road in and out there, 45 degrees at Ashford). A vehicle
  that goes from a road in to the road out on the other side is painted moving
  over by the pairs' gap after the node, as through a fork. Drawn as a
  plate, and then as one crossroads' surface, such a node stayed a dark
  unmarked plate with overlapping chunks and crossing lines; anything at the
  inner side that widened along a taper (lanes that end there, or a hard
  shoulder from none) came nearer the other pair faster than the two part,
  and lay over it.
- **Crossroads**: junctions with a plate joined by pieces of 20 m or less, or
  of 10 m or less between the two junctions' trimmed ends, all on the ground,
  are one plain surface, with no islands or scraps of road. A two-way road may
  be among a plate's roads (#1238, Ashford: the A28's dual carriageway ends on
  the two-way bridge road at the lights, its two ends 20 m and 9 m from the
  bridge road's node; each node had a plate and the pieces between them stood
  as loose slabs). A carriageway that opens into two just before such a
  junction is no fork there when one of the two is no slip road and runs at most
  30 m into a junction of a two-way road, or of four roads or more: that node
  keeps a plate and is part of the crossroads, and two pieces of 20 m or less
  in line through a node between two of its nodes lie within it too (#1238,
  Ashford: the A28's two lanes open into two and two 21 m before the lights;
  laid as a slip road, one was pushed out and back in over 20 m and its lanes
  came out of the cut as a square block).
  So is a single node of four or more roads where two of them leave
  it within 40 degrees of each other: carriageways that touch at one point and
  part again (#1238, Kent: the M20's slip road and the A20 at Ashford, two
  roads in and two out at the lights), unless it is a knot (below). A plate's fan cut each such pair back
  far and left each road's end as a slab of its own. The two that leave (or come
  in) side by side lie over each other well past the surface, as the map has
  them cross at a point (15 to 32 degrees apart, overlapping 18 to 30 m along at
  Ashford): the one with fewer lanes is cut at the other's edge as far as it
  lies over it, as a slip road is at its carriageway's, and lies on top, so it
  grows out of that edge and their lane lines do not cross. Each of the two
  is followed 80 m for that edge, and neither onto a road they share: where
  they are the two arms of one fork, the single road before the fork is left
  as it is, and the fork's carriageway is the one the other is cut at,
  whatever their lanes, as the fork has cut its slip road at that edge
  already (#1238, Sacavém: a one-lane slip road parts into two roads of two
  lanes that end side by side at one junction 56 m on; both were followed
  back onto the slip road, which was cut at its own edge line, and 24 m of it
  were not drawn, the ground showing). Its outline covers the short pieces within it and is rounded on the
  outside of a bend. It reaches the roads' paved edges, not over a verge or
  footway beside them, and each carriageway that runs straight on through it
  keeps its edge and lane lines across it (dashed between lanes, solid beside
  a bus lane), so a road crossing the carriageways reads as crossing them
  (#1238: at Lumiar a slip road crosses the avenue's near carriageway on the
  level to reach the far one, as OSM has it). A carriageway that turns
  through it, crosses it over several of its nodes, or goes on as a road with
  more lanes or fewer keeps its two edge lines, solid, round one smooth curve
  from its end to the road it goes on on: it follows the one-way road that
  turns least at each node (at most 120 degrees), over the short pieces, to
  a road heading at most 110 degrees off its own, so a U-turn gets none; where
  two come to the same road, only the one that turns less. No such edge is
  drawn across the lines of a carriageway that runs straight on. The surface
  is paved round such a turn along its paved edges instead of out to the
  corners of the short pieces it goes over, so it has no point past the
  turn's outside (it may cut the map's sharp corner, as traffic does). The
  carriageways turning through are drawn most lanes first; the edges of one
  drawn later stop at the edges of one already drawn, so no paint crosses its
  lanes. A carriageway the surface leads nowhere drawn (a U-turn, or a road
  whose way on another carriageway takes) keeps its edge lines straight on
  from its end up to the first such carriageway's edge, and gets none if it
  meets none within 25 m (#1238: at Sacavém a dual carriageway turns a hard
  corner past a small turning loop, all one surface; its lines stopped at the
  surface's edge, the surface stood out in a point, and the loop's edges ran
  across the carriageway).

These nodes have no plate and no junction paint. A node keeps its plate where
another kind of road meets, where four or more roads meet, where the slip
road leaves at over 50 degrees (75 for one of a single lane), or where the road
turns by over 35 with no room for a curve. Where
traffic keeps left, all is the mirror image. While an import is building, the
roads are drawn plainly; they are laid out once when it ends. The network
audit marks the forks `junction-fork-piece` (info).

What goes with the drawn road (`MotorwayRibbonDrawing.Drawn`):

- **Vehicles** are drawn in the middle of the painted lanes (`PaintedLanes`,
  `PaintedTraffic`), within 0.2 m. From a lane that runs out they move over to
  the lane beside it before it is under 2.5 m wide, and a turn that changes
  lanes at a fork takes up to 60 m over it. The simulation knows nothing of
  this. The cameras, the inspector, the sounds, the route lines and the traffic
  flow view ask the same place.
- **Street and tunnel lamps, noise walls, signs, bollards, tunnel portals,
  bridge decks and piers** stand by the drawn road.
- **Not moved**, so off by as much as the road is: the levelled ground under
  the road (the road is draped, so it tips a little where it lies on the bank),
  tunnel tubes and shafts, lane signals, what the mouse picks, the minimap,
  street names and the noise the walls keep out.

An edit lays out again only the roads within 700 m of it along the roads
(`MotorwayRibbonLayout`); the result is the same as laying out all. A slip road
kept clear of the roads beside it counts as joined to them, by the way across
between their ends.

Two pieces of a road in line (within 30 degrees) of different widths, a
lane more or fewer, meet without a step (#1200): the wider is drawn from 8
m back for each metre an edge moves sideways, and the junction's surface,
or the strips carried through, taper from the narrower's edges to its own,
within its own width.

Where an imported motorway or trunk road gains or drops a lane along the
road (#1251, `LaneTaper`, `RoadTaperLayout`), the wider piece itself
narrows instead, over a taper set by the road's design speed: 1 in 40 at
120 km/h, 1 in 30 at 90, 1 in 20 at 60 (never steeper than 1 in 8), so a
3.5 m lane runs out over 140 m on a motorway, and at most 45 % of the
piece. The lane that ends is the one nearest the kerb of its way (the
right where traffic keeps right, the left where it keeps left) unless the
lanes line up better another way; it runs out to nothing, and the other
strips move across to where the next piece has them, so the two meet strip
for strip, with no plate and no step, and the lane lines run on through the
node. The lane line beside the lane that ends stops where the taper starts;
the edge line beyond it runs out across the taper. A lane gained is drawn
the same way, seen from the other end. Players' roads are drawn as before.
The cars merge along this taper; the drawing uses it only where the ribbons
above do not (a node that keeps its plate).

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
| Buildings | Zoned buildings and public service buildings with their centre inside | `DemolishBuildingCommand`, `RemoveServiceBuildingCommand` |
| Props, Trees | Placed assets with their position inside; trees are the placed assets that count as tree cover (`GreenCover.IsTree`) | `RemovePlacedAssetsCommand` |
| Utilities | Overhead power and other overhead lines wholly inside, utility facilities with their point inside, and oil pipeline segments wholly inside (#828) | `RemoveUtilityCommand`, `RemoveOilPipelineCommand` |
| Stops and stations | Transport stops, stations, depots and car parks with their centre inside (the lines that can no longer run go with them) | `RemoveTransportFacilityCommand` |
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

The card by the cursor gives the whole price (`AreaBulldozeBill`): what the
roads give back, what buying back each facility under a project concession costs
(as `RemoveUtilityCommand` does first), the survey fee of each protected
building, and, for woods that need a permit, the replanting fee.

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
is 0.41 ha), shown with the woods that stay, on the card by the cursor and in the
panel before asking; the city pays all of it when the state grants the permit,
whatever share it offered, so the share coin is not shown on this ask. The state refuses woods of more than 500 stands (about
200 ha) in one permit, and never touches protected land's woods. Granted, the state clears the box as itself
(`StateClearWoodlandCommand`, saved in a waiting request as the proposal
payload `state.woodland`: two corners and the turn). Whoever holds the state's
say (`state.oversight`, god mode) clears at once (`ClearWoodlandCommand`).
Cleared woods lose their timber, which is not logged, and grow again from bare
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
where they did, for nothing, unless one of the same kind is there already. The
stops, stations, depots and car parks (kind 14), the walls (15) and the canals
(16) are built again as by hand, where they stood and as they were drawn, for
nothing: undo is free within the minute, like every undo. Taking them down gave
no money back, so building them again for nothing leaves the city's money as it
was before the bulldoze (the commands' `Free` flag; never sent); what hung on them does not come back (a stop's lines, a wall's
gates, a canal's locks and gates). Each of the four is its own undo entry, so
Ctrl+Z goes back through them one at a time, the last first. What else it took
cannot come back: a demolished building's people have gone, and a removed
road or line is paid and refunded as a demolition. After the minute nothing
can be put back. Roads, tracks and street grids built by
hand can be undone for a minute after building them, with their price back (see
[UI.md](UI.md), "Undo"); after that, removing them is a demolition, at its
cost. Roundabouts and the other road tools have no undo.

Not yet: putting back roads, buildings and the rest.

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
where it drives on the left, the footway always outside. Each ring segment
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
sharing a tunnel's upkeep and load by length. `PlanRoundabout` works
this out without changing anything, for the preview; it refuses a ring off
the map or in water, on a bridge or over a tunnel, on tram track, crossing a road that would pass too
close without joining, with two roads joining too close together (less than
4 m of ring between their kerbs), or leaving a stub shorter than 8 m between
the ring and a junction just outside it.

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
  at dead ends (but never at a dead end of a motorway or a trunk road, their
  slip roads and a landmark's motorway deck included: nobody turns round on
  one, and at Sacavem cars turned round where the map's edge cut the Vasco da
  Gama Bridge's deck, #1238; `LaneNetworkBuilder.NoTurningRound`), lane markings honoured, merging left and right turns matched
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
- **Tolls**: a price per vehicle, paid to the municipal budget (`fee:tolls`).
  A barrier stops every vehicle (12 s by default); a gantry charges at full
  speed. Route choice weighs each cent as 3 s.
- **Roundabout**: the page's row under the controls rebuilds the junction as a compact,
  single-lane or two-lane roundabout (`SetJunctionRoundaboutCommand`), through
  the roundabout tool's own `BuildRoundaboutCommand` centred on the junction,
  priced and paid the same. It needs a junction of three or more roads, not
  already on a ring; a size that does not fit (the roundabout tool's checks:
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
  `Through` and `CanFilter`. Not yet: filters drawn in the world (bollards,
  planters and a bus-gate sign at the road end; the starter pack has a bollard
  prop), a filter part-way along a road in one click (for now, make a node
  there first with the junction tool, a crossing or a toll along the road, and
  filter one of its two roads: traffic turns back at it from both sides), filters by time
  of day (school streets), camera-enforced bus gates that fine drivers, and the
  hierarchical route layer, which car routes skip once any turn is closed to
  cars (as with turn bans).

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

Where an imported motorway or trunk road drops a lane (#1251), the turn
from the lane that ends into the lane beside it is marked `NetTurn.LaneEnds`
(and `Turn.LaneEnds` in the traffic network). Routes pay
`Pathfinder.LaneEndPenalty` (6 s) to take it, more than a lane change (2 s),
so they change lanes along the taper before the node; on a piece too short to
change on (under 30 m, where a change costs 10 s) they merge at the node. The
turn stays the way on, so a vehicle that found no gap is never stuck.

`lanes.Segments[s]` and `lanes.Nodes[j]` map back to the road entities. When
the road version changes, match vehicles to their lanes again by `NetLane.Key`.
Movement code owns how vehicles move, queue, yield and follow signals; this
code owns what the lanes, turns and rules are.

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
| Rebuild it (`SetCrossSectionCommand`, upgrade tool U) | `roads.build`; `state.roads` when it is, or becomes, a state road | The new owner |
| Build a roundabout (`BuildRoundaboutCommand`) | `roads.build`; `state.roads` when it takes in, or becomes, a state road | The ring's owner, for the ring alone |
| Remove it (`BulldozeRoadCommand`) | `roads.demolish`; `state.roads` for a state road | Its owner |
| Set a junction or a toll (`SetJunctionCommand`, `SetJunctionArmCommand`, `ResetJunctionCommand`) | `roads.traffic`; `state.roads` when any road at the junction is a state road, or for a toll or crossing along one | Nothing to pay |
| Make a junction a roundabout from the junction page (`SetJunctionRoundaboutCommand`) | `roads.traffic`; `state.roads` when any road at the junction is a state road, or the ring takes in or becomes one | The ring's owner, for the ring alone |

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
  asked the same way from the area bulldoze, above), and settles what it really spent; a work it can no longer
  build there is reported instead.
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

An imported tunnel is sunk a level under the ground at its ends and runs on one
even grade between them. Where the ground between lies a little lower it was
not deep enough for a tunnel, and that part was built as an open cutting with a
portal each side, once in the middle of a roundabout. Its ends are now sunk up to
3 m deeper so that all of it is in the tunnel (`ImportSinks`, #1205); under a deeper dip
it still comes out, unless a street passes over the tunnel there (#1238): under a
street, within its half width and 4 m, the ground's dip is no opening, and the
ends are sunk up to 6 m deeper for it (`ImportSinks.MostDeeperUnderAStreet`). A
tunnel under a square in a hollow came out in a cutting 31 m long under the
square's streets. Where a street on the ground does pass over an open
cutting, a deck carries it from bank to bank at its own height
(`StreetImportCommands.Cuts.cs`), and neither its bed nor its ends' mounds fill
the cutting. Two streets on two levels with too little room between them are
still built, not joined, with an `import-built-over-limit` warning; only where a
real deck stands over lanes is a piece refused for its headroom.

Two streets that cross on different OSM levels (`bridge`, `tunnel`,
`layer`) with no node in common are never joined (#1205, #1206). The road
editor tells a junction from a flyover by the heights, as it must for a
road the player draws. In an import the heights can mislead: the ground
beside a bridge is raised for its approaches, so the road under it may
find the ground a few metres under the deck, and it was then joined to
the bridge, climbing to it. A piece that ended right under a deck, where
its OSM line has a node, was joined to it too, as ends join by their place on the
map alone. Now each piece carries the crossings of its line with streets of
another level (`OsmStreetPiece.Passes`, `OsmStreetNetwork.Passes.cs`),
whichever is built first, and neither its crossings nor its ends are
joined to them (`RoadNetworkEditor.WithPasses`). The crossings are found on
the curves the editor builds, not on OSM's lines: on a long curving piece the
two lie metres apart, and at Ashford with traffic on the left, where the
carriageways are set to the other side of OSM's line, a crossing found on the
line lay too far off the built road to be known there (#1238). A crossing within 8 m
of a node that joins the two streets is that junction, at a bridge's end
for instance, and is left to join. Two streets on the same level that
cross with no node are still told by their heights. Just before a street
on the ground is built, the ground along it is dug where a deck already built
over it leaves too little room, and comes up again at the
grade its class allows (`ImportPasses.Dug`,
`StreetImportCommands.Passes.cs`). Where there is still too little room
the street is adjusted or refused as under any other deck, not joined.
The player's roads keep their rules.

The editor tells the street a piece passes by where it runs and which way:
a built road within 2.5 m of both lines by the crossing that runs more
along the other street than along the piece. Two streets that cross at a
glancing angle run the same way for tens of metres, and so does the
piece's own street past a bend. At Lisbon a tunnel link cut in two at a
20 degree bend, under a link that crosses it at a glancing angle, had its
second piece take the first for the street over it: the two were not
joined, and two nodes stood on one place. The short links of a square
over a tunnel, their junctions merged into one point a few decimetres
from the tunnel's line, took each other for the tunnel 10 m below, and
seven roads met there on three nodes (#1238). So each piece with a
crossing also carries the roads OSM joins it to at its two ends
(`OsmStreetPiece.Joins`, `OsmStreetNetwork.MarkJoins`): every other piece
that ends within 0.5 m of its end, by the way it leaves. A node at that
end with an arm that leaves within 30 degrees of one of them is the
piece's own junction, and is joined
(`ImportPasses.PassedAtNode`, `RoadNetworkEditor.PassesNode`). This holds
for nodes only: a road the piece's end lies on with no node there is
still told by where it runs alone, as OSM joins nothing there. The
audit's `joined-not-in-osm` reads the same rule (`FalseJoins`).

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
3. refused for a real clash (a road already there, the map's edge, and for
   other than motorways and trunk roads a road bridge's pier or water),
   stays refused (a landmark's pier does not
   refuse an imported piece, #1212, above). A node it leaves with two or more car arms,
   all one way and all arriving or all leaving, is reported
   (`import-gap`, at the node).

Railways keep their kinds' limits. The player's road tool never builds
over a limit.

**Motorways and trunk roads stay whole** (#1238, `ImportLimits`). One
refused piece cuts every route along its road, so a motorway or trunk piece
(their slip roads too) is adjusted, then built. First, the heights of each
batch are planned so that less is refused
(`ImportHeightPlan.Clearances.cs`):

- a bridge is raised over the water and the lower bridges under it, and for
  boats where that takes 6 m at most; its approaches follow at their grade;
- a road over water OSM does not tag as a bridge keeps its banks high
  enough for one, and the water is never filled;
- a road under a deck already built goes down until it fits, by 9 m at most.

A bridge of the import also keeps its piers off roads that cross under it
within 8 m of its piece's ends. Those crossings were skipped, as if they
were junctions, and the road under was refused for the first pier in.

What the road editor still refuses is adjusted
(`StreetImportCommands.Limits.cs`):

1. a pier on it is moved along its bridge, or left out where a longer span
   carries the deck (`RoadNetworkEditor.MovePiersFor`);
2. over water, it gets a bridge from bank to bank, and stays on its ground
   on both sides;
3. a bridge too low is raised at the ends no road holds yet.

If that is not enough it is built as mapped
(`RoadNetworkEditor.WithImportThrough`), and the audit warns
(`import-built-over-limit`, with the limit and the numbers). A piece built
straight by straight is built the same way, so no gap is left inside it. A
tunnel over a road tunnel's limits (too steep, too long) is not adjusted,
as its ends are where its roads are. Boats that do not fit under a low
bridge do not pass it, as with any fixed bridge.

Some refusals stay: a deck with less than 3 m over another road's lanes, a
building or a landmark in the way, a span no bridge makes, a road already
there, and the map's edge. An imported crossing may also lack 5 cm of its
clearance, which is rounding. What the player draws keeps every rule.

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
the ground may, at no more than twice its grade (#1207): a cliff is climbed in
a deeper cutting. Before a piece is built the ground along its whole planned
line is graded to it, with cuttings and embankments as the road editor makes
for a player's road, as wide as the road, wherever the line stands more than 25 cm off the ground and no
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

All the motorways and trunk roads of an import are planned together before its
first batch (#1207, `ImportHeightPlan.PlanWhole`), from the map's own ground, and
each piece carries its heights to the batch that builds it
(`OsmStreetPiece.Heights`), so a road built long before its bridge already
climbs to it. Lines that run side by side and touch (a slip road still beside its
carriageway) stand at one height; where only their edges touch, the slip road
keeps to the carriageway and not the other way round. The road that leads up to a
bridge and the road that passes under it are not held to one height where
they run side by side (`ImportHeightPlan.Sides.cs`, #1205): each raised the
other, and whole interchanges stood metres over their ground. A bridge built before its approach has the
ground cut to its end where that lies under the ground.

The cuttings and embankments of one such road leave the beds of the others alone
(`KeptBeds`, only during an import; a player's road is graded as before). On
ground that lies in two beds, the road that leads to a bridge or tunnel has it
within 40 m of the structure, else a carriageway before a slip road, else the road
whose bed the point lies further inside; but where the two stand more than
0.5 m apart in height, the road that leads to a structure leaves the other the
middle half of its bed (`KeptBeds.RankLevels`, #1238), so neither centre line
ends up in the air or under the ground. At different heights a road with heights
of its own (on an embankment or in a cutting at an even grade) also has the
ground from one that follows the ground (`KeptBeds.Strip.FollowsGround`), as that
one is drawn on whatever is graded; and between two of a kind, the point goes to
the nearer centre line, not to the bed it lies further inside. At Campo Grande a
carriageway 3.5 m beside a wider one, 1.8 m lower, was buried by 1.7 m, and a
slip road sinking to a tunnel a metre beside the road it forks from stood 3.4 m
in the air. Ground is never raised above another
road's deck. Before, the last road graded dug away or buried the others' beds,
up to 14.7 m at a bridge's end. A road that rises or sinks at an even grade is
kept stretch by stretch (`RoadNetworkEditor.StripsOf`, #1238): its embankments
and cuttings as beds, its spans as decks, and nothing over its tunnel. Kept as
a deck all along (elevated) or not at all (tunnelled), it stood up to 5.7 m in
the air or 3.4 m under the ground once the roads beside it were graded. A
landmark's deck, a shared structure and any stretch 6 m or more above the
ground stay decks: kept as a bed, a deck held the ground under it at its own
height, and the roads passing under it lacked clearance. The bed planned for
the road being built is that road's own, from kerb to kerb (#1238,
`KeptBeds.NotAlong`): of the batch's planned beds, the stretch within 1 m of
the road's centre line is left out, and what the plan has before and after it
is kept like the next road's in line. Kept beside the road like another
road's, it shared the bed with it wherever the built heights stood more than
0.5 m off the plan's: one side of the centre line was graded and the other
left, and within 40 m of a bridge only the middle half, which showed as
ridges and rows of spikes of grass along plain carriageways (Odivelas,
Almada).

Beside a fork these roads are drawn up to some metres to the side of their own
line (see the ribbons, #1250), past the bed graded for them. So once the import's last road
stands, the ground is graded again where a road on the ground is drawn more than
0.3 m beyond its bed, and over the last 8 m before a bridge or tunnel
(`MotorwayRibbons.DrawnBeds`, `RoadNetworkEditor.GradeDrawnBeds`), level with
the road's own line, and before a bridge at the height of the bridge's end: ground
that stood above it lay over the bridge's first metres, a strip of grass across
all lanes (#1238). So are the stretches of an elevated or tunnelled road on an
embankment or in a cutting whose ground is more than 0.25 m off the road
(`RoadNetworkEditor.AddOpenStretches`), unless it has retaining walls: graded
when the road was built, they could be left in the air or under the ground by
what came after, such as a stretch that was on a span when graded and is not now
(1.6 m in the air at Campo Grande, 2.2 m at Loures where a viaduct comes down to its embankment). Every other road's and railway's bed stays as it is, and the
new slopes end at theirs. Nothing is filled where water stands, nor further under a
bridge than its abutment. Before, a slip road that joined just before a bridge
hung down the abutment, by 8.6 m at Almada.

**Walls between roads at different heights** (`SideWalls`,
`RoadNetworkEditor.BuildSideWalls`, #1205). Two roads side by side with no room
for a 1:1.5 slope between them, such as a slip road going down into a cutting a metre from
its carriageway, meet in a step. Roads are laid on the ground, and the ground has
a grid (2 m beside a road), so where the step ran aslant to it both roads' edges
climbed up and down it: a white sawtooth up to 7.5 m high at Almada. Now, last of all, a
retaining wall is built along the upper road's edge as drawn wherever the step
is 0.75 m or more, going on while it is 0.3 m or more and up to 10 m. Where
there is room for part of a slope, the slope goes up to the wall's foot. The ground is
the lower road's as far as 0.75 m behind the wall, under the upper road, at 0.5 m
detail, so its step is hidden and no ground stands above either road; the upper
road's surface keeps its level out to its edge (`RoadShelf`), and a central reserve
there lies at the wall's foot. Where the two surfaces are drawn over each other, by up to
1.7 m, the wall stands under the upper one. The walls are ordinary
retaining walls kept under the upper road's segment (`WaterWall.RoadId`, see
[MAPS.md](MAPS.md)): saved, split and removed with it, and free. The player's roads
get them only with the walls switch above.

A slip road on the ground that passes under another slip road, and the slip road
that the other goes on as, are moved out from the carriageway beside them before
the network is built (`OsmStreetNetwork.KeepLevelsApart`, #1205), each until its
edge is 0.6 m (a wall's thickness) from the carriageway's or the other slip road's,
by at most 10 m, turning off OSM's line by at most 0.12 m a metre. Where they meet
a carriageway they stay; where two slip roads join they are one surface. At the
Eixo Norte-Sul in Lumiar the lower one was drawn 2.2 m into the carriageway, at a
different height, and slid under its edge in a trench.
A slip road is never moved onto a slip road on the ground that is not moved
itself (one that passes under nothing and goes on from no bridge): it moves
only as far as their edges touch, the move halved until it fits, and not at
all when they overlap already. Left out are slip roads that share a node with
it that no carriageway holds in place: they move with it (#1238). Three roads
run side by side into one node at the Radial de Odivelas, and the middle slip
road, which a viaduct's goes on as, was moved off the carriageway onto the
outer one's line and joined to it 42 m early.

Laying the ribbons can undo that: the carriageway is laid into its next merge
and the slip road into its own, each a metre or two towards the other. So a
one-way slip road on the ground that runs beside a road (within 20 degrees)
it meets nowhere near is moved aside again as it is drawn
(`MotorwayRibbons.KeepClear`, #1238), square to the other road, until 0.5 m
lies between their edges, by at most 4 m and 0.12 m a metre. It stays put at a
fork, a plate or a bend at either end of its run of pieces, near a node it
shares with another slip road, where the two are 4 m or more apart in height,
and where it lies more than 4 m over the other road (a road mapped on top of it
or on another level). It is not moved nearer than 0.5 m to a road on its other
side, such as a ramp or a deck: it moves only as far as the room there lets
it. Slip roads nearest the carriageways go first, and the next
keeps clear of them too.

These stretches are graded many at once (`Terraformer.GradeBeds`, #1238): the
ground is worked out every 2 m and along every kerb first, and only the 2 m
squares more than 2 cm off get their finer samples, those of a square whose
graded ground runs straight between its corners drawn between them; the map is
committed once per batch. One by one, each stretch worked out every sample
within 45 m of it and committed the map for itself; nine samples in ten stayed
as they were. A city import grades them after its last street batch, a few
stretches per command (`GradeDrawnBedsCommand`, sized to a frame's budget as the
street batches are), the stretches worked out once where the import runs and
sent with the stretches beside them, so every machine grades the same ground.
On the Almada, Sacavém and Alverca clips (3 km) the pass takes a tenth of the
time it did; the ground differs from the one-by-one way by more than 20 cm on
under 40 m² of each clip, by at most 1.3 m on the steep side of an abutment.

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

**Lanes on the OSM line** (issue #1252). A road's line in the game is the
middle of its whole width, shoulders and pavements included; OSM's line runs
along the middle of the driving lanes, or where `placement` says
(`left_of:N`, `middle_of:N`, `right_of:N`; `transition` and none mean the
driving lanes' middle). So the importer lays each road that far to the side
of its OSM line: a motorway with a 1 m and a 3 m shoulder 1 m towards its hard
shoulder, mirrored where traffic keeps left (`OsmStreetProfile.PlacementOffset`,
`ImportPlacement`, `OsmStreetNetwork.Placement.cs`). Junctions move with it:
where two roads meet end to end, by the mean of what the two want, each easing
to its own offset over 40 m, so pieces whose placement changes join without a
step; at a motorway's diverge or merge (three one-way roads, one on its own
side), as the single carriageway wants, so it runs on straight and the pair's
outer edges are drawn on its edges (`RoadForks`); elsewhere as the straightest
pair of roads wants, slip roads last. Junctions joined by a road under 27 m
move together, so the road keeps its length. A junction with a railway in it,
and a road's end that nothing else meets (a dead end, or a road cut at the
map's edge), stay where OSM puts them. Roads built by hand are not moved.

**Signals and crossings** come from OSM's nodes (the Overpass query asks
for `highway=traffic_signals|crossing` nodes; `OsmStreetNetwork.ControlOf`):
signals (or a crossing with `crossing=traffic_signals`) and crossings
within 25 m along the street of a junction are that junction's: signals
set its control to `Signal` (`JunctionSettings.Of`, only where it is still
the game's choice), and a crossing makes that arm's crossing `Marked` (a
zebra, `crossing=marked|uncontrolled`, or plain `highway=crossing`) or
`Unmarked`. Further from a junction the street gets a node of its own
there, with its signals, or a crossing over one of its two arms.

**Tolls** (issue #1369) come from OSM's `barrier=toll_booth` and
`highway=toll_gantry` nodes, asked for in a small query of each square of
their own (`Cache/osm/tolls1_*.osm`, so squares cached before keep
serving). On a motorway or trunk road or their slip roads, a booth is a
toll barrier at its node (every vehicle stops and pays) and a gantry an
electronic toll (vehicles pay without stopping). The street always gets a
node of its own there, never the junction near it, as a toll is a point
along one road; a booth on a node OSM already joins roads at is left where
it is, and one a few metres from a junction, merged into it with the close
junctions, goes with it onto every road meeting there; either is set only
when that node joins two roads (`JunctionSettings`
allows a toll nowhere else). Until there is a toll policy each charges the
ruleset's default for its road's class (`toll` and `toll_stop` of the road
classes, [RULESETS.md](RULESETS.md); Portugal's motorways 2 €), and the
player changes any of them with the junction tool. A booth or gantry on
any other road (a car park's booth on a service road) is left out. Nothing
draws them yet (#1370).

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

A two-way motorway or trunk way that only one way can be driven is made
one-way, keeping its lanes (`OsmStreetNetwork.MakeStubsOneWay`): where roads
meet it at an end but none of them brings traffic to its start, or none takes
traffic from its end, the lanes the other way had no way in or no way out
(#1238, Ashford: a two-lane stub of the bridge road between the ends of the
A28's carriageways, where the only road on is the one-way road away; its lane
back had no turn in, and the junction was drawn as plates and loose slabs).
A way that both ways can be driven, or neither, is left as it is.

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
are 0.5 m apart (both measured where they will be laid, by their `placement`, #1238), by at most 10 m, eased in and out along the street (no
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
the far side, which moves only as far as there is room. A motorway or trunk
carriageway is not pushed towards the opposite one either (#1250): pushed off a
slip road that joins beside it, it lay over the other and the two became one
junction. The moves are found
from the lines as OSM drew them and made together, in the order of the
ways, so the result depends only on the data. Where OSM draws two
carriageways closer than their widths allow by more than 10 m (a 4-lane
carriageway 5 m from another), squeezed between two others (four
carriageways side by side, a collector road beside the motorway), or within
3 m of each other, they stay where OSM drew them and still overlap. On the
#1188 test's 78 km of motorways this leaves about a quarter of the overlap
there was when pairs were merged.

**One surface** (#1250, `OsmStreetNetwork.Surfaces.cs`): a stretch of a
one-way motorway or trunk carriageway under 100 m whose `surface` is not that of
the road before and after it, which is the same on both sides, is given theirs.
Bridges and tunnels keep their own.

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

**The central reserve** (#1253, #1206, #1207). Where two one-way motorway or
trunk carriageways of one street (a name in common, or both unnamed) run side
by side, opposite ways, with 0.4 to 15 m between their drawn edges for at least
12 m (slip roads: up to 4 m), the strip between them is drawn: one concrete barrier on paving where it
is up to 4 m wide (a barrier filling the gap where it is under 0.6 m), and
on wider ground a grass verge, graded from one edge's height to the other's
and a little lower in the middle, with a steel rail along each edge. On a
bridge (both carriageways on a structure) it is a paved deck with a slab
under it, and a tunnel is left out. The strip is bounded by the road
surfaces as drawn, 0.1 m inside each edge: from each point of a carriageway a
line is cast square across, and the gap is what lies between the end of the
surface it stands on and the next one (`Core/Roads/DrawnSurfaces.cs`, filled
from `RoadMeshPresenter.TakeDrawn`). So it follows tapers, forks and plates, and
never lies over a lane. The pieces of a carriageway are strung together
through their nodes, so the strip runs on through a plain join, a lane gained
or dropped, and a slip road on the outer side. Where the gap closes, the
carriageways part, or another road lies in the gap at road level (a slip road,
a third carriageway, a crossing), it stops square across. It is made narrow
or wide for at least 40 m at a time, has no loose piece under 40 m where the two
carriageways are over 3 m apart in height all along (a wall stands there), and lies on the ground where that
stands higher than the roads.
Drawing only: it changes no road and no traffic. It takes the one-way
motorway and trunk segments whoever built them, so a player's dual
carriageway made of two one-way roads gets one too; a two-way road with a
median strip of its own is not touched. The pairing and the outline are
`Core/Roads/CentralReserve.cs`; the drawing is
`Presentation/Roads/CentralReservePresenter.cs`. An edit works out again only
the pieces of carriageway within reach of what was drawn anew
(`CentralReserve.Book`), for about 4 ms a frame (12 ms after a map is loaded
or imported), and redraws only the 256 m squares that differ; during a city
import it waits for the last batch. Not yet: carriageways whose edges overlap (under 0.4 m
apart) are drawn as they are; the strip does not cut the ground under it.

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
So each phase keeps at least one lane and one pavement open.

Each segment under works has a `RoadWorks` component (kind, start, days,
phased, the half being worked on), saved in `core.roadworks`.
`RoadWorksSystem` checks the calendar every game second: it moves phased
works on to their second half halfway through and ends works whose days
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
Works already under way carry on to the later end. The scenario editor, the
instant-construction cheat (which also finishes works under way when turned
on) and worlds without a calendar build at once.

## Bridge upkeep

Bridges and viaducts cost upkeep and are inspected and repaired (issue
#153; `Core/Roads/Bridges/BridgeUpkeep.cs`, `Simulation/Roads/BridgeUpkeepSystem.cs`).
Once a calendar day, for every segment carried on bridges (`RoadBridgeSpan`)
once it is open:

- **Upkeep** by deck area and span type, EUR 20 a m² a year for a
  viaduct, 30 girder, 45 arch, 60 cable-stayed, 80 suspension (about
  0.8 % of building it), growing with age to twice that at 50 years. The
  city's bridges are a monthly cost of the roads department, "Bridges and
  viaducts" (`roads.bridges`); the state's are the state's. The road tool's
  upkeep for a new road includes its bridges.
- **Decay**: a bridge reaches the end of its life in 60 years without
  repairs, faster (up to twice) while the roads department has maintenance
  put off, as roads wear.
- **Inspections** every 6 years: phased road works
  (`RoadWorksKind.BridgeInspection`, a day per 5 000 m² of deck) costing
  EUR 3 a m². An inspection that finds the bridge under 60 % condition calls
  for repairs (a notification says so).
- **Structural repairs**: phased road works (`RoadWorksKind.BridgeRepair`)
  of 14 days set-up plus the deck at 60 m² a day (long spans half that),
  costing 12 % of building the deck anew; afterwards the bridge is sound
  again (its age, and so its upkeep, stays). One bridge at a time, one more
  per 20 bridged segments, the most decayed first.
- Inspections and repairs are paid up front on `repairs:bridges`; the city's
  wait while it cannot pay (repairs also while the department has a
  backlog). The `bridges` console command sums it all up. Saved in
  `roads.bridges` (see SAVES.md); bridges in older saves count as new from
  the day they are loaded.

Not yet: a segment split by a new junction starts its bridges' age afresh;
bridges' condition does not limit loads or close them; no inspection or
condition in the road inspector; widened decks are priced but not timed.

## The network audit

A stress test for a big imported city (#1098). `-osnetaudit folder` waits
until the city import is done, pauses the game, and checks every road and
rail node, segment and lane. It writes these to the folder:

- `audit.tsv`: one finding a line, with the columns kind, severity (info,
  warning, error), entity (the road entity's index, -1 for none), x, y, z
  (map metres) and detail.
- `heights.tsv` (#1238): for each segment with a `floating-above-ground`,
  `buried-below-ground` or `heights-off-ground` finding, and every segment
  within 30 m of one, a line: the finding (or `near` and the segment it is
  near), the segment, its vertical mode, class and the heights of its ends,
  then its centre line every 4 m as `x,z,road,ground,owners`, where owners
  are the kept beds (the beds an import's grading leaves alone,
  `RoadNetworkEditor.KeptNear`) whose flat the point lies on, as
  `segment:bed` or `segment:deck` joined by `+`, the furthest inside first,
  or `none`. It shows which road's grading put the ground where it is.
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
- The ends of bridges: ground over the road there, which hides it
  (`deck-under-ground`, a warning, #1238).
- Drawn surfaces (#1238): a motorway or trunk road's surface is cut away
  where another road's lies over it (a slip road at its carriageway's edge).
  A stretch of 4 m or more where the cuts leave less than 2.5 m of its
  lanes' width on any road's surface, its own or another's (less than half
  of it on a road of one lane), is `surface-cut-away`, a warning: the road
  is not drawn there and the ground shows through it, though every route is
  whole. The detail gives how wide and how long
  (`MotorwayRibbons.BareStretches`). A road on the ground is drawn on the
  ground, so no height finding sees this.
- Nodes: arms that do not match the segments, nodes with no segment, many
  arms, arms at a sharp angle (not at a gore, where three one-way roads meet,
  one in and two out or two in and one out: those meet sharply by design,
  #1240), kinks (railways over 6 degrees, roads over
  60), dead ends (at the map's edge; where the OSM pieces the import was
  given end too, which with a class filter (`-osrealmaphighways`) names the
  classes kept, as OSM may go on there as a road of a class left out, #1238;
  the filter keeps a link of a class left out, at most 50 m long, whose two
  ends lie on kept roads, so a road that runs on through one is not cut in
  two: `RealMapHighways.Joins`, #1238, Lesquin;
  where OSM joins two or more pieces and
  the game has one: `dead-end-lost-join`; where the piece that goes on was
  refused by the import, whose `import-refused-*` warning says why:
  `dead-end-refused`, #1211), two road ends that point at each other at most
  40 m apart, traffic of one able to run on into the other
  (`road-cut-in-two`, a warning; where OSM's pieces end there too, a road
  between them of a class the import was told to leave out, as a roundabout
  over a motorway's tunnel, #1238), tolls (a summary line counting OSM's
  toll booths and gantries in the map against the game's toll barriers and
  electronic tolls; `toll-not-imported`, a warning, for each of OSM's on a
  motorway or trunk road with no toll of the game's within 3 m, with why;
  `toll-left-out`, a note, for each on another road, #1369), a junction OSM does not have, where the
  import's streets cross on two levels and the game has a node with arms
  along both (`joined-not-in-osm`, a warning with the OSM way on top; no
  route check sees it, as it joins too much, #1205, #1206), railways of
  gauges that cannot run on, changes of electrification, power or kind, and level crossings a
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
  as mapped over its grade or curve limit, through a landmark's pier
  (#1212, reason `Pier`), or, for a motorway or trunk road, over any limit
  it could not be adjusted to (#1238), is `import-built-over-limit`,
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
  the arm out, following each arm straight on, by lanes and turns a car may
  use: never onto a lane closed to cars, as a bus-only link that leaves
  straight on at a fork (`LaneWalk.NextCarLane`, #1238; the walk ended on
  one, where no car's route can end). Findings: no route
  (`junction-route-none`), a route through the junction twice: it leaves and
  comes back (`junction-route-loops`), and one over 3 times the way along the
  arms (`junction-route-detour`). A walk along an arm that stops short of
  1 km, at a dead end, a loop or too many short lanes, is
  `junction-walk-short` (info, #1240): that route is shorter than it says.
  A motorway's or trunk road's diverge or merge with one slip road is marked
  `junction-fork-piece` (info, #1250): drawn as a fork, with no plate.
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
  edges, no U-turn but at a dead end and not there on a motorway or trunk
  road, no turn restrictions; without the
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
  Every pair is asked of OSM's roads, found or not: a route found where OSM
  has no way ran through a join OSM does not have (a road joined to one it
  crosses on another level), so it is counted apart ("found where OSM has no
  way") and not among the routes OSM joins, nor driven by the drive pass
  (#1238). Before, a false join the import stopped making lowered the routes
  OSM joins.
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
  hours of real time. The real time is asked on every frame, whether ticks ran
  or not (`DrivePace`, #1238): with the simulation stalled on a 78 km map, no
  tick ran, and the limit, asked only after a look at the cars, never ended the
  pass. Every five minutes of real time the player log gets a line with the
  cars done, the ticks run and the game minutes driven, so a stalled pass
  shows there. Whatever is still on the road is then taken off, so the
  pictures show empty roads.
- **`drive.tsv`**, one row a car: the lanes and places, the route (`found` or
  `none`), the outcome, why a car was removed, when it left, the seconds it took,
  the pathfinder's free-flow estimate for its first route, their ratio, the
  route's metres and the longest time it stood still. For a car still on the
  road at the end, stuck or moving, also where it is (`last_x`, `last_y`,
  `last_z`), whether on a `lane` or a `turn`, the lane (a turn's is the lane it
  goes to) and the road segment, numbered as in `audit.tsv`: sort by them to
  find a jam.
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
  open cutting up to each portal. Inside a road or tram tunnel two rows of
  light fixtures hang under the roof, every 12 m, every 6 m and brighter in
  the 30 m at each portal. A railway tunnel has walkway lights low on its
  wall. The fixtures show by day; their glow and pools of light come on with
  the street lights. A road with its lamps turned off has no tunnel lights.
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
  much further apart.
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
  the cell before it, and its sewers showed no fall. Bridges and movers shape their own ground and
  are built on level ground only, as are kinds whose arms reach more than
  400 m (a tunnel or viaduct of track): the log says which. Cell names end
  in `-g<grade>` when the switch is given.
- `-osjunctioncolumns n`: each kind's shapes wrap onto rows of so many
  cells (36 by default). The log says how many cells, how far apart, the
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
in metres (`-` for none).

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
light rail of that gauge on the open line and on depot track. And `shots/NNNN-<kind>-<gaps>[-g<grade>]-<view>.png`, in photo
mode's light at 13:00 with no panels: `top` (170 m above), `low` (120 m
away at 32 degrees, looking into the widest gap), `near` (45 m), for a
buried line or a tunnel `xray` (the underground view), and for each tunnel
arm `mouthN` (60 m away, looking along the arm into its mouth), for each
viaduct arm `endN` (where it goes onto the viaduct), for a bridge `side`
(from down the valley or river, nearly level; its `top` is taken from as
high as the bridge is long). For a crossing, the
centre node should have 4 arms; for an underpass or an overpass only the 2
of the line off the ground; a bridge's nodes are not checked. The log lines begin
`OpenSquare: junction grid:`.

```
OpenSquare.exe -osnewmap 12000,9000,1,llll,land,0,0,0 -osjunctiongrid D:/grid/arms2 ^
  -osjunctionarms 2 -osjunctionstep 5 -osjunctionkinds all -osnetaudit D:/grid/arms2/audit -osnetauditquit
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
(`JunctionGridChecks`, `JunctionGridChecksTests`).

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
  across a roundabout's entries. Set back from the junction's edge, further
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
  the line.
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
(`RoadMeshBuilder.YellowMarkingSubMesh`).

## Not yet

- Road markings: lines against parking, shoulders and bike lanes
  and the lines of a road that bends at a junction are not carried across it; the
  give-way and stop signs are the European models in every region. People waiting
  and walking on crossings are drawn as any pedestrians are (`TrafficPresenter`).
- Roadworks drawn as such: a road being built or rebuilt looks finished
  apart from its lanes, and has no site, barriers or machines yet. The
  utility lines under a road being built work at once, and buildings along
  it are reached as soon as it opens.
- Phased works cost nothing more than closing the road (only time), and
  the player cannot yet choose between phasing and closing it all.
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
  monument or player decoration). An existing ring cannot be changed to another
  design yet.
- On viaducts: ramps leave or join through a junction, not as a lane
  tapering off beside the deck (no auxiliary lanes or gores yet); junctions
  in the air are drawn as a flat deck on the node's pier, without the
  wider cap beam or extra columns a real one has, and their works are not
  timed apart from the roads' bridges.
- Under bridges (#35): landmark bridges (placed assets such as the Ponte 25
  de Abril) do not yet declare their solid parts (towers, piers, anchorages)
  or their deck's underside in asset.toml, so nothing keeps clear of them or
  under them; a new bridge does not yet see a landmark deck below it. A
  utility facility's footprint is checked as an unturned square. Rail-only
  clearances follow the line's road class as roads do.
- Vertical clearance under viaducts over water for shipping.
- The state's budget (issue #325, [POLITICS.md](POLITICS.md)) pays for the
  roads it grants the mayor's requests at the plan's estimate; what the
  state really spends building them, or in god mode, is only totalled
  (`GameSession.StateRoadSpent`), not taken from its budget.

## Traffic light posts (#1132)

At a signalled junction each approach (the lanes that arrive side by side, one way) has one post on the pavement side of its outermost lane, never one per lane. Where the opposing carriageway leaves at least 1.2 m of free ground beside it, a second post stands on the median. An approach of three lanes or more is also hung from a mast arm: a tube from the pavement post across the lanes, with a head and a lit lamp over each lane. The rules are in `SignalPosts.Plan` (Unity-free, tested in `FurnitureSitingTests`); `TrafficPresenter.DrawSignals` only draws them.
