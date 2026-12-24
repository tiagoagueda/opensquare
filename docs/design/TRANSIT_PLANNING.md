# Transit planning: design note for #715, #716, #717, #718, #1134, #1144, #1145, #1151

Phase 3 of the medium wave (#1161). Read at main 72eac80d. Nothing here was
built then; a section says so when it has been since. Agreed by the
maintainer on 15 December 2026 (decisions at the end).

Two halves that share little:

- **Line planning** (#715 line wizard, #716 suggested lines, #717 journey
  planner, #718 headway balancing): tools and service rules on top of the
  bus service and the route graph.
- **Guideways** (#1134 tram corridor surface, #1144 bending cable cars and
  funiculars, #1145 monorail switches, #1151 rail gauges): what is built,
  and how it is drawn and priced.

## Where things stand

**Making a line.** The line tool (`Presentation/Transport/TransportTool.cs`,
`Mode.Line`) takes a depot click, then stop clicks on stops that already
exist (`TransportEditor.FindFacility(..., t => t.IsStop)`), then Enter. It
sends `AddBusLineCommand(depot, stops, buses, kind)`
(`Commands/TransportCommands.cs`). The command finds the route between
stops and refuses a stop it cannot reach. Nothing places stops for the
player. A stop is placed on its own, with `PlaceTransportFacilityCommand`,
under `BusStopRules` (stopping allowed, a pavement within reach). While a
line is drawn, the tool already shows catchments: the walk from each stop
over the streets (`StopWalks`), and homes no line reaches yet
(`StopCatchment`). `PlaceHubCommand` is the one command that places several
facilities at once, so a compound command already has a pattern to follow.
Lines cannot be undone. Stops, depots and car parks can (UI.md, "Undo").

**Suggestions.** Nothing proposes lines. The one count of unmet demand is
`TransitStatsBook.Modes.NoTransitJourney`: trips over 800 m with no
transit journey, counted in the trip loop of
`TransitDemandSystem.cs` around line 245. It is a number with no places.
Each `Person` has a home and a workplace (`PeopleComponents.cs`: `JobId`,
`Work`), so where commuters travel can be read from saved state.
`MayorPlanner` ranks unserved demand for service buildings. That is the
same idea, but for buildings, not lines.

**Journey planner.** The engine exists. `RouteSearch` over `RouteNetwork`
(docs/design/ROUTING.md) answers walk, bike, car, transit, park-and-ride
and bike-and-ride trips from door to door. `TransitDemandSystem.ProbeJourney`
(`TransitDemandSystem.Probe.cs`) gives the transit journey between two
points now; only HUD scripts and tests call it. `ModeChoice.Choose` turns
`TripOptions` into the shares for each mode. Those options are built inline
in the trip loop (lines ~180–240): car time from `driving.DriveSeconds`,
cycling from `CycleOverStreets`, taxi, shared bikes, on-demand, park and
ride. No tool shows any of it to the player. `Core/Transit/JourneyPlanner.cs`
is the old straight-line planner, kept for tests.

**Headways.** `BusService` sends a vehicle off a terminus only once the
headway has passed since the last departure from that place
(`line.LastDeparture[run.At]`, around `BusService.cs:2186`). So departures
are never closer than the headway. Nothing holds a vehicle in the middle of
the route, and a late vehicle leaves at once. Once a bus falls behind, the
one behind catches it up and they run as a pair. `LastDeparture` is already
a dictionary keyed by place, and it is saved (`transport.runs`), so
recording more places costs no format change. People movers (monorail,
ferry, cable car, funicular) place their vehicles by the clock, evenly
spaced (`MonorailRun`, `StationBoard`), so they never bunch.

**Tram surface.** A tram strip is `LaneType.LightRail` with a `Surface`.
`LaneStripChoices.Surfaces(LightRail)` offers setts, asphalt, concrete,
grass and ballast. The `Surface` enum already has `Pavers` and `Calcada`;
only the list leaves them out. `CrossSectionEdits.WithTramTracks(on)` always
lays setts, and `RoadSupplement.TramTracks` calls it. The surface is stored
per strip, so a corridor's surface needs no new saved field. Junction plates
follow their roads (#1128, closed): grass tram track meeting grass track is
grass. A road crossing tram track still takes the best-made road surface
over the whole plate. Only trams use `LightRail` strips
(`LaneTypes.cs:195`), so buses never share a tram track.

**Cable cars and funiculars.** `RopewayLayout.Plan` (`Core/Transit/Ropeways.cs`)
turns only at a passenger station, never back on itself. It places towers by
the ground, and `RopewaySupport` has just `Station: bool`.
`AddCableCarLineCommand(type, stations)` takes stations only.
`PlaceFunicularCommand(type, from, to)` takes two points.
`FunicularProfile` is one straight survey every 10 m. The save keeps
`Bottom`, `Top` and the survey figures (`transport.funiculars` v2). The
monorail already bends: `MonorailLayout.Plan` lays arcs of the type's least
radius in `ArcStep` steps, up to `MaxBendTurn` (120°).

**Monorails.** A `MonorailLine` entity owns its own `MonorailBeamPoint`
buffer: stations, piers, curve points. Its trains are placed by the clock
over its cycle (`MonorailRun`, nothing saved). Turning back at each end is
`MonorailType.TurnbackSeconds` alone: nothing is drawn or paid for there.
In the junction grid, `monorail:<type>` cells with three or more arms are
separate lines side by side (`UI/JunctionGrid.cs`, the movers section near
line 776). Rail switches (`RailSwitches`, `SwitchParts`, `TrackSwitches`,
`RailSwitchPresenter`, #1147) are lane-network track only. Monorails never
use them, but their size table and the price "three metres of track per metre
of switch" are a model to copy.

**Gauges.** `RailRules.Default` names metre, cape, standard and iberian,
with one dual pair, iberian+standard. Light rail also gets 900 mm. Gauges
match by equality in five places: `Traction.GaugeFits`,
`TrainRoutes.GaugeFits`, `RailRules.CanRun`, `RailStrip.Carries`, and the
join at `LaneNetworkBuilder.cs:542`, where railway track of one gauge never
runs into another. `FreightTrains.cs:86` and `TransportEditor.MixFits` compare
gauges exactly too. Preset ids carry the gauge name, and an unnamed gauge
falls back to `"<mm>mm"` (`RailRules.GaugeName`). The OSM import already
reads `gauge=*`, including a second gauge, from 600 to 1700 mm
(`Core/Rail/OsmRail.cs`). `RailCrossSection` accepts 600 to 1700 mm, so
every gauge in #1151 already fits. A kind left without `other_gauges` gets
every gauge in the list (`RailRules.GaugesOf`). Preset counts grow with each
gauge added. Gauge changers are generic (`RailSections.GaugeChangerId`, and a
train with a `SecondGaugeMm`). Rulesets exist only for the default, France and
Portugal, and `axle_loads` already keys data by country code. The map's
territory has a country (`MapStorage`, `territory.json`).

## #715 Line wizard

**Built** (wave 13; [TRANSIT.md](../TRANSIT.md), "The line wizard"). Two things
differ from the plan below: the player clicks the depot first, and only a
suggested line starts from the nearest one; and there is no new command, as
`AddBusLineCommand` carries the way back and the new stops itself.

**What the player does.** In the line tool, with a kind chosen, the player
clicks a start and an end anywhere on streets (or track, for rail kinds).
The game draws the route the kind's vehicles would take. It puts a stop disc
at each existing stop within 120 m of the route, and a new stop every
spacing along the gaps between them. A new stop is a hollow disc, an existing
one is solid. The depot is the nearest depot of the kind that reaches the
route. The card by the cursor shows pictures only: the stops (new and reused),
the length, the round in minutes, the vehicles needed, and the price of the
new stops and vehicles. The player then drags a stop along the route, drags
the route through a street (a via point, as the road tool does), clicks a
stop to drop it, or Shift-clicks the route to add one. Enter confirms. The
catchment preview (#724) works as it does now, so the homes left uncovered
show while the player adjusts. The old click-the-stops mode stays for
precise work. A two-picture toggle in the tool's row switches between them,
and the wizard is the default.

**Spacing by kind** comes from `TransitModes` beside the walk reach: bus
and trolleybus 400 m, tram 500 m, light rail 700 m, metro 900 m, commuter
rail 2 km. Rail kinds only reuse stations and never place new ones, because
a station is a building with platforms. Where the track has no station, the
wizard says which stretch needs one.

**Where in the HUD.** The existing line tool and its kind row in the
Transport tab (`TransportHud`). It is not a new tool.

**Underneath.** `Core/Transit/LineWizard.cs` (plain .NET) holds the logic.
`Propose(route polyline, existing stops, spacing, stopAllowed)` returns
places along the route, each one either a reuse of a stop key or a new stop.
`stopAllowed` is a callback onto `BusStopRules`/`TransportEditor.Check`, so
a new stop slides along the route to the nearest place that passes, up to
±80 m, and is dropped if none does. The route for the preview comes from
the traffic `Pathfinder`, with the kind's profile (`BusService.ProfileOf`),
through the via points. It is queried on the main thread between ticks, and
only when the clicks change. Confirming sends one new command,
`AddLineWithStopsCommand` (`Commands/LineWizardCommands.cs`). It carries the
depot, the ordered places (existing stop position, or new stop type and
position) and the kind. In one apply it places the new stops with the same
checks, then makes the line through the same code as `AddBusLineCommand`.
If anything fails, the whole command fails and nothing is left half built.
That matters for multiplayer and for politics, where it is one proposal.
Undo takes the command back as one entry: the line goes, and the stops it
placed go with their price refunded. A stop another line has used since
stays. Nothing new is saved: the line and the stops are saved as they are
today.

**Cost.** One path query and one proposal per change of clicks: well under
a millisecond on a big map. Effort **M**.

## #716 Suggested lines

**Built** (wave 13; [TRANSIT.md](../TRANSIT.md), "Suggested bus lines"), with the
nearest connected depot chosen beforehand and changeable by a click.

**What the player sees.** When the line tool is open and the player has
clicked nothing yet, the three to five best suggestions show on the map as
broad dashed corridors in a neutral colour. Each has a single number badge.
Hovering one shows the riders a day it would carry, the households it would
newly serve, its cost and its fare cover. A click loads it into the wizard,
already proposed, and Enter builds it, so one click shows it and Enter makes
it. A small picture toggle in the tool's row hides them.

**Where in the HUD.** The line tool again, because this is where a line is
made. The lines panel is left alone, which keeps the lanes apart (see
"Proposed lanes").

**Underneath.** `Core/Transit/LineSuggestions.cs` (plain .NET).

1. Read commuters' home and work places (`Person.Work`, homes from the
   household). Bin both ends into 400 m cells.
2. A pair is served when some open line has stops within walking reach of
   both cells. That is the `StopCatchment` reach per line, which counts the
   people movers too. Unserved pairs over 1.5 km are kept, by weight.
3. Grow corridors. Take the heaviest unserved pair, add pairs whose two ends
   lie within 800 m of its line and whose direction is within 30°, and keep
   the corridor. Repeat until five are found or the rest fall below a floor
   (40 commuters, as `MayorPlanner.MinUnserved`).
4. For each corridor: route it with the wizard (#715), estimate riders as
   the covered commuters times the transit share `ModeChoice` gives
   for that walk, wait and ride, and estimate cost with `FleetEstimate`.

This needs no hook in the trip loop and saves nothing. It reads saved
people, lines and stops, so a loaded game suggests the same. It is
presentation work: it changes nothing and sends no command until the player
confirms the wizard. Trips to school and the shops are left out, because
commutes are the regular demand a line is planned for (see the choices).
For every region: corridors come from where people live and work, never from
a template.

**Cost.** On a 200 000-person city, a few tens of milliseconds. Spread it
over frames (a slice of people a frame), run it once when the tool opens and
again at most once a game day. Effort **M**. It depends on #715's `LineWizard`.

## #717 Journey planner

**Built** (wave 13): docs/TRANSIT.md, "Journey planner".

**What the player sees.** A tool with a route picture, in the toolbar's
planning group beside Measure (UI.md, "Pick from the world, and measuring").
Click a start and an end. A card lists one row per mode a resident could
take: walk, bike, shared bike, car, taxi, public transport, park-and-ride.
Each row is a pictogram, a bar for the minutes, and the share of residents
who would choose it (`ModeChoice`). The time and money show on mouse-over.
The public transport row opens into its legs: walk, wait, then each line as
a chip in its colour, with the changes. Hovering a row draws that route on
the map: walks dotted, rides in the line's colour, the drive in grey. Two
toggles above the rows set the traveller: has a car, has a bike. Pictures
only. Nothing is clicked into the city. Clicking a line chip opens that line
in the lines panel.

**Underneath.** The trip loop's option building moves into one method,
`TransitDemandSystem.QuoteTrip(from, to, Traveller)` (new partial
`TransitDemandSystem.Quote.cs`). It returns the `TripOptions`, the transit
`RouteResult` and the `ModeChoiceResult`. The loop calls it, so the planner
and the residents can never disagree. The refactor must not change any draw:
the replay hash test and the existing transit tests guard that. The tool
(`Presentation/Tools/JourneyPlannerTool.cs`, with its card in UI) calls it
between ticks on the main thread, as `ProbeJourney` does, with the system's
own `RouteSearch`. Read-only, so there are no commands and no save. In
multiplayer each machine answers its own player.

**Cost.** One transit search, one drive search and one cycling search per
pair of clicks: a few milliseconds on a big map, once. Effort **M**.

## #718 Headway balancing

**What the player sees.** Buses, trams and trains on a line arrive evenly
instead of in pairs. In the lines panel, the timetable section gets one
toggle with a picture of evenly spaced vehicles. Below the load chart sits a
regularity figure: the spread of actual gaps at the busiest stop yesterday,
green when even and amber when bunched, with its meaning on mouse-over.

**Underneath (simulation).** Holding at timing points. A line's timing
points are its termini, every hub stop, and every third stop of the round
(`TransitLine.TimingPoints`, derived, not saved). Two rules apply when a
vehicle is ready to leave a timing point:

- If less than `HoldShare` (0.8) of the current headway has passed since the
  line's last departure from that place, the vehicle is held until it has.
  The doors stay open and riders still board.
- It is never held longer than half a headway. A line running late does not
  stall.

That is the forward-headway rule real operators use. With the terminus rule
already in place it is enough to stop pairs forming. `LastDeparture` gets
an entry at each timing point, so its save format is unchanged. The line
gets `HeadwayControl` (off / even) on `BusLine`, saved in
`transport.facilities` (version bump; older saves read off). It is set
through `SetBusLineServiceCommand` with a new field. The departure board
(`DepartureBoard`) learns the hold, so its minutes stay true. On a railway
line a train held at a platform holds its block, as in reality. People
movers are unchanged, because they are already even.

**Cost.** One dictionary lookup per call at a timing point. A line flag in
the save. Effort **S–M**, most of it in tests: a two-bus line with one bus
delayed must come back to even within a round.

## #1134 Tram corridor surface

**What the player sees.** When the road in hand has tram tracks, the road
tool's options row shows seven surface pictures: grass, setts, asphalt,
concrete, pavers, calçada and ballast, with names on mouse-over. The same
row is on a built road's card (Lanes page), with "This stretch / Whole
street" (#412) and the rebuild price. Tram tracks added as a supplement take
the chosen picture rather than always setts.

**Underneath.** The corridor is the run of strips from the first
`LightRail` strip to the last, both tracks and every non-vehicle strip
between them (median, planting, buffer). Buffers outside the outer tracks
are not part of it. A new edit, `CrossSectionEdits.WithTramSurface(surface)`,
repaves the run. `WithTramTracks(on, surface = Setts)` takes the surface,
and `RoadSupplements.Apply` passes the tool's choice. `LaneStripChoices`
adds `Pavers` and `Calcada` for `LightRail`. Built roads change through
`SetCrossSectionCommand`, which carries the price and roadworks, so no new
command and no new saved field are needed. At a junction, where a tram track
crosses the plate, a band of the corridor's surface as wide as the track bed
is laid through it, with the rails over it (presentation, in the junction
mesh where #1128 put grass). The rest of the plate keeps the road's surface.
Costs and upkeep come from `SurfaceInfo`, which already prices per m². The
rails' look on each surface must be checked by eye in a player build:
flush in setts, asphalt, concrete, pavers and calçada, on sleepers in
ballast, rail heads showing in grass. Docs: ROADS.md "Cross-sections" and
"Supplements". Trams sharing their track with buses is left out (see
below).

**Cost.** Nothing at run time. One more submesh band per tram junction.
Effort **M** (junction band and the look checks).

## #1144 Cable cars and funiculars that bend

**Cable car.** `RopewaySupport` gets a `Kind`: station, tower, turning
tower, angle station. The player clicks passenger stations, and Shift-clicks
for a bend, as the monorail tool does. The layout decides what each bend is:

- A turn up to the type's `tower_turn_deg` (gondola 6°, tricable 0, so
  none) is a **turning tower** with deflection sheaves. It is drawn with the
  tower model plus a sheave frame, and priced at 1.5 times a tower.
- A larger turn, up to `angle_station_turn_deg` (90° for both), is an
  **angle station without passengers**. It has a bullwheel and a building
  but no platform, costs 60 % of a station, and adds a "through the station"
  time of 25 s (the cabins are carried round on rails). It is not a stop in
  the journey planner.
- A sharper bend is refused at the cursor, with the reason.

The numbers live in the package data (`cable-cars.toml`), beside the other
type figures. `AddCableCarLineCommand` gains an optional `Bends` list. The
save goes to `transport.ropeways` v2 with a kind byte per support, and v1
reads every non-station support as a tower.

**Funicular.** `PlaceFunicularCommand` gains `Via` points. The track is laid
round arcs of the type's `min_radius` (street 25 m, as Lavra; hill 150 m).
The arc code comes out of `MonorailLayout.Plan` into a shared helper
(`Core/Transit/GuidewayArcs.cs`) that both use. `Funiculars.Profile`
surveys along the polyline, so grade and earthworks are judged along the
curve. The passing loop stays at half the length, and it must not fall on
an arc tighter than twice the least radius. If it would, the line is refused
with "move the bend away from the middle". The save goes to
`transport.funiculars` v3 with the point list, and v2 reads as two points.
`FunicularView` and the lines map draw the polyline.

Both tools are in `PathToolsHud` and `RopewayTool`, and both previews show
the reason a bend fails. Docs: TRANSIT.md "Funiculars" and "Cable cars".

**Cost.** Layout runs only while drawing. A few extra points in the save.
Effort **M–L**. A new sheave frame and an angle-station model are needed;
boxes stand in until the models exist.

## #1145 Monorail switches and junctions

**What the player sees.** In the monorail tool, the player starts a new
line on an existing beam, either between stations (a switch) or at a
station (sharing its beams). The tool places a **beam switch** there: a
20–30 m section of beam with its drive, drawn moving when a train is due.
Each end of a straddle line gets a **terminus crossover**, drawn and priced.
A suspended line gets a **turning loop** at each end instead, as at
Wuppertal. The line card lists each switch and its throw time. A switch is
refused on a curve tighter than the type allows, or inside a platform.

**Underneath.** The built beam and the service that runs on it become two
separate things:

- `MonorailBeam` entities hold the points, as `MonorailBeamPoint` does now.
  A `MonorailSwitch` buffer holds the beam, the distance along it, the kind
  (two-way, crossover) and the throw seconds of its type.
- `MonorailLine` becomes a service: its type, colour and trains, plus the
  ordered beam pieces it runs on.

A save from before this loads as one beam and one service per line
(`transport.monorails` v2). Trains stay placed by the clock, per service,
so there is still nothing to save about them. Sharing is a capacity check.
For every switch and shared beam, the services' trains an hour through it
times (throw + clearing) must fit in the hour. Otherwise
`SetMonorailTrainsCommand` and the build are refused with the limit. The
throw time of the crossover is added to the turnback, so turnback becomes
the larger of the old `TurnbackSeconds` and the throw plus 30 s. The switch
price is several times a railway turnout's: by the rail rule of three
metres of beam per metre of switch, times 4, with upkeep at 2 % a year.
`Monorails.GraphLine` is unchanged per service. Shared stations become one
stop key, so changing there is free, as at a hub. Commands:
`AddMonorailLineCommand` gains `FromBeam` and `Along`. Removing a line
leaves beams that other services still use. Docs: TRANSIT.md "Monorails".

**Cost.** Capacity checks only when trains or lines change. The save grows
by a few bytes a switch. Effort **L**. This is the biggest item in the
group.

## #1151 Rail gauges

**Defaults.** `RailRules.Default` names `russian` 1520, `finnish` 1524,
`irish` 1600, `iberian-old` 1672, `indian` 1676, and the narrow gauges
named by their width, `600mm` to `914mm` (as built: the names a gauge
had without a name, so old ids keep them). All of them are for parsing, ids
and the console. A kind's *offered* gauges are no longer "every gauge in the
list". They are its own gauge plus the region's (below), so the preset count
stays where it is.

**Region defaults.** A `rail.regions` table in core.rules, keyed by
country code as `axle_loads` is, gives each kind's gauge and its offered
gauges. For example: RU, UA, BY, KZ, the Baltic states and MN get russian;
FI gets finnish; IE, GB-NIR, BR and parts of AU get irish (plus metre in
BR); IN, PK, BD, LK, AR and CL get indian; JP gets cape for main lines with
standard for high-speed; ES and PT keep iberian. The map's territory
country picks the row when a game starts, the same on every machine. A map
with no country keeps the default.

**Interworking.** One helper, `RailRules.GaugesWork(vehicleMm, trackMm)`,
returns true for equal gauges or a pair in `gauge_families`. The default
families are `{ "1520+1524", "1668+1672" }`. The five equality sites and
`FreightTrains`/`MixFits` call it, and so does the lane-network join, so
1520 track runs into 1524 with no changer. Preset identity (pickers, deck
choices, presets matched by equality) stays exact.

**Dual gauge.** The dual pairs gain 1435+1520, 1000+1600, 1000+1668 and
1067+1435, offered only by the regions that have them. Gauge changers
already work for any pair.

**Unchanged.** Track in saves keeps its millimetres, and existing preset ids
keep their names, so there is no save change. The import already reads
`gauge=*`, and the new names only make its ids readable. RULESETS.md
"Railways" lists the new keys. Rolling stock for the new gauges is the
region packs' work (#920).

**Cost.** None at run time. Effort **M**, mostly tests of matching and of
the preset counts.

## Order and dependencies

1. #715's `LineWizard` comes before #716. #716 calls `LineWizard.Propose`,
   so lane 1 does #715 first and #716 builds on it in the same lane.
2. #717's `QuoteTrip` extraction is a pure refactor. It lands first in
   lane 2 and must keep the replay hash. #718 is independent of it.
3. #1144's shared arc helper (`GuidewayArcs`) comes out of `MonorailLayout`
   before #1145 changes the monorail model. Lane 3 does #1144 first.
4. #1134 and #1151 are independent of each other and of everything else.
5. After all lanes merge, one small follow-up adds the junction-grid cells:
   a `+TramTracks:<surface>` kind (#1134 item 6), cells for funicular bends,
   tower and angle-station bends and monorail switches, and gauge cells.
   The gauge cells need nothing new, because the new presets are kinds by
   id. Lane 3 owns `UI/JunctionGrid.cs` and may add the mover cells itself.
   The tram-surface syntax waits for the follow-up.

## Proposed lanes

| Lane | Model | Issues | Owns |
| --- | --- | --- | --- |
| **1 Draw lines** | Opus | #715, #716 | `Presentation/Transport/TransportTool*.cs`, `UI/Hud/TransportHud.cs`, new `Core/Transit/LineWizard.cs`, `Core/Transit/LineSuggestions.cs`, `Commands/LineWizardCommands.cs`, `TransitModes` spacing; tests `LineWizardTests`, `LineSuggestionsTests` |
| **2 Riders and running** | Opus | #717, #718 | `Simulation/Transport/TransitDemandSystem*.cs` (new `.Quote.cs`), `Simulation/Transport/BusService*.cs`, `Core/Transit/TransitLine.cs`, `DepartureBoard.cs`, `TransitStats.cs`, `UI/Hud/LinesPanel.cs`, new `Presentation/Tools/JourneyPlannerTool.cs` with its card, `UI/Hud/Hud.Tools.cs`, `Hud.Hand.cs`, `Presentation/CityBootstrap.cs` (tool registration), the `SetBusLineServiceCommand` part of `Commands/TransportCommands.cs` |
| **3 Cables and beams** | Opus | #1144, #1145 | `Core/Transit/Monorails.cs`, `Ropeways.cs`, `Funiculars.cs`, new `GuidewayArcs.cs`; `Simulation/Transport/Monorail*.cs`, `Ropeway*.cs`, `Funicular*.cs`; `Commands/MonorailCommands.cs`, `RopewayCommands.cs`, `FunicularCommands.cs`; `Presentation/Transport/MonorailView.cs`, `RopewayView.cs`, `RopewayTool.cs`, `FunicularView.cs`; `UI/Hud/PathToolsHud*.cs`, `LinesPanel.Monorails.cs`, `LinesPanel.Others.cs`; `UI/JunctionGrid.cs`; the package TOMLs for cable cars, funiculars and monorails |
| **4 Track** | Sonnet | #1134, #1151 | `Core/Roads/Lanes/LaneStripChoices.cs`, `CrossSectionEdits.cs`, `RoadSupplements.cs`, `LaneNetworkBuilder.cs` (the gauge join only); `Core/Rail/RailRules.cs`, `RailCrossSection.cs`, `Core/Transit/Traction.cs`, `TrainRoutes.cs`, `FreightTrains.cs`; `Presentation/Tools/RoadTool*.cs` options row; `UI/Hud/LaneEditorHud.cs`; the junction mesh in `Presentation/Roads` (junction band); `core.rules*/rulesets/*.lua` |

Shared only as the rules allow: csproj lines and doc sections. Lanes 1 and 2
add separate sections to TRANSIT.md. Lane 4 adds to ROADS.md and
RULESETS.md, lane 2 to design/ROUTING.md, and lane 3 to TRANSIT.md's
monorail, funicular and cable car sections. `TransportEditor.MixFits` is the
one line lane 4 needs in `Simulation/Transport/TransportEditor.cs`. No other
lane touches that file.

## Choices for the maintainer

1. **Where do suggested lines (#716) get their demand?**
   - *Commuters' home and work pairs no line serves, read from the saved people* (recommended): needs no new save and no hook in the trip loop, but leaves out school and shopping trips.
   - *Every trip that found no transit journey, recorded by the trip loop*: covers all purposes, but needs a day of play after a load and adds a hook to the hot loop.
   - *Homes outside every catchment*: simplest, but with no destinations it cannot propose a route, only an area.
2. **Which depot does the line wizard (#715) use?**
   - *The nearest depot of the kind that reaches the route; with none, the wizard says so and offers the depot tool* (recommended): small, and leaves no surprise buildings.
   - *The wizard also proposes a depot site and builds it with the line*: one step for a beginner, but a depot is big and costly to place without asking.
3. **Headway balancing (#718) for lines that already exist?**
   - *On for new lines; lines in older saves stay off until the player turns it on* (recommended): a loaded city runs as it did.
   - *On for every line, old saves too*: fixes bunching everywhere at once, but older saves change behaviour on load.
   - *Off by default, a choice per line*: the most conservative, and most players will never find it.
4. **How should monorail lines that share beams (#1145) run?**
   - *Trains still placed by the clock per line; shared beams and switches cap trains an hour through them* (recommended): cheap and deterministic, with nothing new to save.
   - *Trains as agents that hold beam sections like railway blocks*: real conflicts and delays, but L+ effort and new saved state.
5. **Monorail depots (#1145 item 4): now or later?**
   - *Later; switches, branches and terminus crossovers now* (recommended): keeps a large item from growing further.
   - *Now, as a place reached by a switch where trains are serviced, required for new lines; old lines get one free*: the full feature, at more cost and with a migration.
6. **Which gauges does each kind offer (#1151)?**
   - *Its own gauge and the region's usual ones, picked by the map's country; the rest through rulesets* (recommended): the picker and preset counts stay as they are.
   - *Every kind offers every gauge*: everything is reachable, but presets multiply about four times and the picker is crowded.
   - *Defaults stay as now; new gauges only through region rule packs*: the smallest change, but a map of Moscow or Delhi is wrong out of the box.

Decided here without asking: the wizard is a mode of the line tool, not a new
tool. Suggestions live in the line tool, not the lines panel. The journey
planner goes in the planning group beside Measure. Interworking uses
explicit gauge families, not a millimetre tolerance. Angle stations without
passengers are not stops. Undoing the wizard takes back the line and its new
stops as one entry. The tram corridor includes the strips between the
tracks, but not the buffers outside them.

## Left out

- **Trams sharing their track with buses** (#1134 item 5, second half).
  Only trams use `LightRail` strips today. A bus-and-tram lane is a new lane
  kind with its own traffic rules. Later, with #702 surfaces.
- **Loading gauge** (body width and height by region, #1151 item 4).
  Clearance checks for structures and platforms are their own work. M15, or
  with #920.
- **Rolling stock for the new gauges.** Region packs, #920.
- **Funicular stops between the stations, and more than two cars.** Real
  but rare, and the cycle model assumes two balanced cars.
- **Timed transfers and holding for connections** (ROUTING.md "Not yet").
  Headway balancing evens a line; holding for another line's late arrival
  needs timetabled waits. Later.
- **Monorail depots, pivots and traversers,** if the maintainer takes choice 5's
  recommendation. M15.
- **Suggestions for rail, metro and people movers.** #716 suggests bus
  lines, as the issue asks. Rail needs track and stations first, so it is a
  different tool.

## Decided (maintainer, 15 December 2026)

These answers settle the choices above; where they differ from a recommendation, they win.

- #716: suggestions from home-work pairs no line serves.
- #715: the player picks the depot; the wizard refuses a depot that isn't connected to and can't reach the line (the maintainer's own answer).
- #718: headway balancing on for new lines; older saves' lines stay off.
- #1145: monorail trains run as agents holding beam sections, like signalled rail (not the recommendation).
- #1145: monorail depots now; new monorail lines need one (not the recommendation).
- #1151: gauges offered = the kind's own + the region's, by the map's country.
