# Public transport and deliveries

How people and goods move by road other than in private cars: bus lines,
stops, timetables, passengers, fares, operators, and vans and lorries loading
at buildings. Buses come first, but the model is written for **every mode**:
trolleybuses, coaches, trams, light rail, metro, trains, ferries and cable cars
reuse the same lines, stops, timetables, vehicles, operators, fares and
passengers. Only the guideway the vehicles run on and a few defaults differ.

Code: `Core/Transit` (plain .NET, tested by `dotnet test DotNet/OpenSquare.Pure.sln`),
`Core/Transport/Deliveries.cs`, `Simulation/Transport/BusService.cs`,
`Simulation/Transport/TransitDemandSystem.cs` and
`Simulation/Traffic/TrafficEconomy.cs` (freight). Console: `bus`, `transit`
(see [COMMANDS.md](COMMANDS.md)). Rules: the `transit` table
(see [RULESETS.md](RULESETS.md)).

## The shared model

| Concept | Type | What it is |
| --- | --- | --- |
| Mode | `TransitMode`, `Guideway` | Bus, trolleybus, coach, tram, light rail, metro, commuter, heavy and high-speed rail, ferry, cable car, funicular, freight, monorail, rack railway, maglev, vacuum tube. Each has a guideway (road, rail, water, cable, beam), a walking reach to its stops (500 m to a bus stop, 900 m to a metro station, 1.2 km to a railway station) and a minimum layover |
| Stop or station | a stop key | Anything vehicles call at: a bus stop pole or shelter today, platforms and piers later. Stops are keyed by their persistent id |
| Line | `TransitLine` | A label, a mode, a shape, stops, a vehicle type, an operator, a depot and a timetable |
| Shape | `LineShape` | `Loop`: round and round, resting at the first stop. `TwoWay`: out through the stops to the far terminus, rest, back through the return stops (the outbound ones reversed unless the line names its own, for the stop across the street), rest. A terminus stop is called at once. The line tool opens a tram line as a loop, and there and back when there is no way round, as where it ends on single track |
| Round | `TransitLine.RoundStops` | Every call a vehicle makes over one round, in order. Riders' legs are places in the round, so a stop served both ways has a queue for each direction |
| Timetable | `Timetable`, `ServicePeriod`, `ServiceDay` | Periods of the day with a headway, for weekdays, Saturdays and Sundays/holidays. The standard urban one: 6 to midnight, every 8 min in the weekday peaks (7-10, 16-20), 12 between, 20 in the evening; 12-20 on Saturdays, 20-30 on Sundays |
| Service plan | `ServicePlan` | The round's running time, the layover at each terminus (at least 3 min for buses, or 12 % of the running time), the cycle (with no layover at the map edge of a line that leaves the map: the rest at the far town is in the time away; the planned stop at a terminus is part of the rest there, whichever is longer, #1707), and the vehicles a headway needs (`ceil(cycle / headway)`); with fewer vehicles the headway stretches to `cycle / vehicles` |
| Vehicle type | `TransitVehicleType` | Seats, capacity, comfort capacity, door channels, boarding and alighting seconds, and costs, all from the vehicle's spec in its asset (see [ASSETS.md](ASSETS.md), "Vehicles"), so modded vehicles work the same |
| Rider | `Rider`, `TransitLeg` | Someone on a public transport trip: legs (line, board at, alight at), waits, fare paid |
| Operator | `TransitOperator` | Municipal company, concession (gross or net cost), or authority |
| Fares | `FareRules` | Flat, distance or free; integrated tickets, monthly passes, concessions by age and study |

## What a depot or stop needs

Each depot, stop and station type lists what must be there before anything
runs (issue #609): `needs` in its transport file, of `line` (a line runs
from it or calls at it), `stops` (two stops, or two stations for a train
depot), `depot` (a depot whose lines can call at the stop or station) and
`power` (a feed from the grid: what it draws now is powered, or, before it
draws anything, a line of 15 kV or below runs within 150 m). The tool's
hint lists them before placing; the selected card of a stop or station
(`TransitStopInspector`) and of a depot (`TransportDepotInspector`) ticks
them, and "Pick tool" on a missing one takes its tool. The words, texts and
tools are `Core/Transport/TransportNeeds.cs`; the list is in
[NEEDS.md](NEEDS.md). The same list seen from a line's side is
`Core/Transit/LineNeeds.cs`: a depot that runs its kind and two stops to call
at, shown by the line tool for the kind chosen. The transport tick checks
that a line's depot and stops are ones its kind can use (`LineNeeds.Problem`:
a tram line from a bus depot, a train line calling at a bus stop, a road line
at a rail station), and a line that fails does not run; the player is told
once. A line from a depot without a yard of its kind, made before depots were
per system, still runs. A combined metro and tram depot is content with two
bus stops for its trams, as well as with two rail stations for its trains. An
LNG jetty missing from a regasification terminal's list is picked in the props
tool (the ports package's tanker jetty). Ferries, monorails, cable cars,
funiculars, street lifts and air services, which their own tools build whole,
list their needs too (piers, stations and a beam, cable or slope, two streets
to join, two pads), as does every kind the line tool makes: the lists are the
`line-needs` catalogue, `core.transport/transport/line-needs.toml`, one table
for each kind, and the tools show them before anything is placed. Not yet:
whether the stops are reachable by track or street is not checked.

## Choosing a line's vehicle

Each line picks one vehicle type from the vehicles of its mode
(`TransitVehicleCatalog.ChoicesFor`). Buses: the 12 m city bus, the 18 m
articulated bus, the electric midibus (`bus.midi`) and minibus
(`bus.mini`, for quiet lines and narrow streets); trolleybuses and the four
trams for their lines. Vehicles of other packages join by their role
(`bus`, `trolleybus`, `coach`, `tram`, `metro`) when the asset catalog
loads (`TransitVehicleCatalog.Refresh`), with the asset id as their id.
A rail vehicle with a `line_kind` (`light_rail`, `metro`, `commuter`,
`intercity`, `high_speed`, `tram`) joins lines of that kind instead
(`TransitVehicleCatalog.ModeOf`), so the rolling stock packs by country
(`core.vehicles-<country>`, [ASSETS.md](ASSETS.md)) offer their commuter,
intercity and high-speed trains. One with `train_cars` joins as a whole
train (`TransitVehicleCatalog.FromTrain`): its end cars and the cars
between (of its `middle_car` model, or of itself) added up for seats,
standing, doors, mass, price and maintenance, its length the cars'
lengths; a middle car is never a type of its own. Its gauge, second gauge
and second energy (a bi-mode train's diesel, a dual-voltage unit's third
rail) go to the route rules (`TrainRoutes`).

What the choice changes, all from the vehicle's asset:

- **Capacity and comfort**: seats and standing room; crowding above the
  comfort load slows boarding.
- **Stops**: door channels (from the doors' width, #1368) and boarding
  seconds set the dwell, so a one-door minibus stands longer per passenger
  than a three-door bus, and the round takes longer.
- **Traffic**: the buses take the vehicle's length in the lane and its
  acceleration (`BusService.ProfileOf`), and are drawn as its model. Buses
  out on the road when the vehicle changes finish their leg as they were.
- **Money**: running cost per km (energy at fleet prices, maintenance) and
  per hour (the driver); the vehicles themselves are bought (see "Fleet"
  below). The estimates spread the price over the vehicle's life as a
  fixed yearly cost with its maintenance and insurance.
- **Range**: a battery bus does its range on a charge; on the road it
  spends it, charges at its depot and at fast chargers at termini, and is
  taken off its line when it runs low (see "Battery buses" below). The
  fleet estimate counts the vehicles a line needs so none runs out in a day.

`FleetEstimate` (Core/Transit/LineEconomics.cs) works out, for a line's
round (`LineGeometry`, from the legs the buses learnt, or from the stops
before any has run) and timetable, what each vehicle would take: the round
with its dwells and rests, vehicles at the busiest headway, vehicles the
range needs (a weekday's kilometres over 85 % of a charge), the fleet with
one spare in ten, comfortable places an hour at peak, a year's running and
fixed costs (the weekdays, Saturdays, and Sundays with public holidays of a
year as the ruleset's holidays make them, 261, 52 and 52 without any but New
Year's Day; `PublicHolidayCalendar.ServiceDaysPerYear`), what
buying the fleet costs, CO₂, and the cost per place-km. The lines panel
shows one card per vehicle; `bus vehicles <line>` lists them.

A line that leaves the map counts its run beyond it in the round
(`OutsideLinks.LegMetres`, as the accounts and the fleet's odometer do, #1650),
so cost, CO₂ and range cover the whole trip, before the line runs too. The rest
at the far town (`LineGeometry.FarRestSeconds`) is not driving, but is part of
the round: the service's own plan and the estimates count it once, in place of
a layover at that end (#1698), and the crew is paid for it. The panel and
`bus vehicles` compare the vehicles on the same round (`BusService.Line.RoundGeometry`),
the termini without a run-round loop included, whether the line's own trains
run round or not (#1707).

A year's cost is what the accounts book for the same timetable (#1698): the
crew's hours are driving, the stops and, on a line that leaves the map, the time
away with its rest at the far town. The layovers at the termini, and a
locomotive running round its train there, are not paid in either. They do
count in the vehicles a line needs, so in the fleet's price and fixed costs.

### How the modes compare (issue #429)

The base game's vehicles (core.europe-vehicles, `TransitVehicleCatalog.BaseTypes`)
are set so the modes compare as the design intends; `TransitModelTests.TheModesCompareAsTheDesignIntends`
checks it from the shipped figures, so later edits keep it.

| Mode | Vehicle | Places | Energy, CO₂ | Maintenance |
|---|---|---|---|---|
| Bus | `bus.city`, 12 m | 90 | diesel, 1 110 g/km | €0.35/km, the lowest |
| High-capacity bus | `bus.articulated`, 18 m | 140 | diesel, 1 270 g/km (a little more than a bus) | €0.45/km, above a bus |
| Trolleybus | `trolleybus.articulated`, 18 m (new lines' default), `trolleybus.standard`, 12 m | 145, 90 | overhead wire and a traction battery, none | €0.40 and €0.30/km for the vehicle, near a diesel bus; with its wires above a high-capacity bus |
| Tram | `tram.lowfloor`, 30 m | 200 | overhead wire, none | €1.20/km, with its track and wires above a trolleybus |
| Metro | `metro.4car`, a 4-car train | 600 | third rail, none | €4.00/km a train, above a tram; medium per place-km, below a tram |
| Coach | `coach.standard`, 13 m, `coach.doubledeck`, 14 m | 53, 80 (seated only) | diesel, 790 and 900 g/km | €0.20 and €0.26/km |

A trolleybus costs a little more than a diesel bus to service, as real ones
do; what makes a trolleybus network dear is its **overhead wires**
(`RoadCostRules.TrolleybusWirePerMetreCents`, €400 a metre a direction, and
3 % of that a year in upkeep, `WiresUpkeepBp`), paid by the road. On a
reference service (both ways, a vehicle every 10 minutes for 18 hours a
day) the wires add about €0.30 a vehicle-km, so a trolleybus with its wires
(€0.60) costs more than a high-capacity bus (€0.45); a tram's embedded track
and wires add about €1.60, which keeps it above the trolleybus and below a
metro train. Trams take tighter curves than rail (25 m for light rail
against 120 m for metro and 190 m for heavy rail, `Core/Rail/RailRules.cs`),
run in traffic only where they share a lane, and every electric mode draws
on the power grid (`Traction`, `TractionPower`). The high-capacity bus of a
BRT line (#421) and the helicopter (#425) follow the same table when they
come; vehicle types as data per transit system (#434, M12) will move these
figures and the checks into content.

## Bus rapid transit (issue #421)

Bus rapid transit is a bus line, not a kind of its own: it is what its
vehicles, stops and roads are, all content, so no new switch (see #434).

- **Vehicles**: the `bus.biarticulated` line type (core.europe-vehicles'
  `biarticulated-bus`: 24 m, five doors, 190 places, a hybrid at 1 600 g CO₂
  a km, more upkeep than an articulated bus) beside the 18 m articulated bus.
- **Stations**: the `bus.brt` stop type (in the buses menu, "Bus rapid
  transit station"; its own model, `bus-brt-station` of core.europe-transit: a
  raised level-boarding platform with a fare line of ticket gates at each
  end and a long canopy, three off-street bays) has
  `level_boarding` and `off_board_fares` (`TransportFacilityType`, any stop
  type may set them). At such a stop people board at every door, a quarter
  quicker for tickets checked at the gates and a fifth quicker on and off
  for the level platform, and the doors open 1.5 s sooner
  (`DwellModel.Seconds` with the stop's `StopBoarding`, carried by
  `StopBerths`). Cost key `brt_station` (€1.5 million).
- **Busways**: the `core.brt-avenue` road preset, a busway down the middle on
  concrete, kerbed off from two traffic lanes each way (bus lanes are
  `LaneType.Bus`: buses cross the general lanes only at junctions).
  Away from the avenues a **busway** is a road of its own (#1763):
  `core.busway`, one 3.5 m concrete lane each way at 70 km/h and no
  pavement, between stops; and `core.busway-passing`, with a platform each
  side and a second lane each way, where buses stop and others pass them.
  Both go through tunnels and over bridges like any road. As in any bus
  lane, taxis and motorcycles may use them where the rules let them.
  Not made: a guided busway (kerbs that steer the bus).

Transit signal priority (#430, `TransitPriority`) serves bi-articulated
buses on the busway like any bus on a bus lane (`LaneKind.Bus`), below
trams. Not yet: median platforms with doors on the left.

## Kinds of line

A line is made as a kind (`Core/Transit/LineKinds.cs`, a `TransitMode`):
bus, trolleybus, coach, tram, light rail, metro, commuter rail, intercity
(`HeavyRail`) or high-speed. The buses menu has a row of them beside the
line tool (a sparkle for automatic, then one pictogram per kind, the train
kinds marked M, C, IC and HS); choosing one opens the line tool for lines of
that kind, and the tool keeps it for the next line. The console takes
`kind <metro|commuter|intercity|high_speed...>` on `bus line`, and
`AddBusLineCommand` its `Kind` (null: automatic).

| Kind | Runs from | Starting timetable (`LineKinds.DefaultTimetable`) |
| --- | --- | --- |
| Bus, trolleybus | Bus depot | The standard urban one (every 8 minutes in the peaks) |
| Coach | Bus depot or coach terminal | Hourly at the same minutes on weekdays 6-22, two-hourly at weekends |
| Tram | Tram depot | The standard urban one |
| Light rail | Light rail depot (or a combined site's light-rail yard) | The standard urban one |
| Metro | Metro depot, surface or underground (or a combined site's metro yard) | Frequent: every 5 minutes in the peaks, 8 between them |
| Commuter rail | Train depot | Suburban: every 15 minutes in the peaks, 30 otherwise |
| Intercity | Train depot | Hourly at the same minutes on weekdays 6-22, two-hourly at weekends |
| High-speed | Train depot | Hourly in the weekday peaks, two-hourly otherwise and at weekends |
| Rack railway (#427) | Train depot | Suburban |
| Maglev (#420) | Maglev depot | As high-speed |
| Vacuum tube (#420) | Vacuum tube depot | As high-speed |

The kind also gives the line its first vehicle (the catalog's first of the
mode on the market that day) and operator (`TransitRules.DefaultOperatorFor`),
and through the vehicle the track its trains may take (`TrainRoutes`: metro
trains keep to metro track, intercity and commuter trains to main lines,
high-speed trains to high-speed and main lines; a train that names its
power systems keeps to wires and third rails of those systems, the system
taken from the track's preset, while track of no known system takes any
electric train: `TrainRoutes.SystemFits`, #932; a rubber-tyred train keeps
to track equipped for it, #1189, see "Rubber-tyred metro"). A chosen kind that cannot
run from the depot, whose trains do not fit a platform, or that cannot reach
every stop is refused with the reason; a metro line also needs the
`transport.metro` feature unlocked. Metro trains run on moving blocks
(#205): they follow one another at braking distance plus a margin instead of
one train per block (docs/design/NETWORKS.md, "Moving block"). Automatic (the default) gives a bus
line from a bus depot and a tram line from a tram depot; a train line tries
commuter rail, then metro, intercity, high-speed, light rail, rack, maglev
and vacuum tube, kept to the kinds its depot's yards take (see "Depots per
system" below), and takes the first whose train fits every platform and
reaches every stop; when none does, the reason given is that of the vehicle
that got furthest along the line (`LineRefusal`), not the first one tried: a
train of another gauge that cannot even leave the depot says nothing of where
the track is cut. Trains with no gauge of their own are tried in every gauge
the kind's track is laid to (#619); a standard-gauge train is also tried on new
bogies in a broad gauge whose loading gauge its body fits (#1151: the Russian
and Indian ones, and the Irish and Iberian, #966), as its id with `@1520`, `@1676`, `@1600` or `@1668`. A surface station is also refused, at the cursor, when a
street crosses its platform on the level: no track lies in a level crossing,
so no train could stand there (`StationRules.StreetCrossesPlatform`; not in the
editor, and not for a street on a bridge or in a tunnel above or below it).

**Loading gauge** (#966, #1151). Track has a loading gauge, the widest and tallest
body a train may have (`rail.loading_gauges`, metres; `RailRules.LoadingGaugeOf`):
Russian 3.75 by 5.3, Indian 3.66 by 4.27, Irish 3.2 by 4.3 and Iberian 3.2 by 5.2
(Spanish and Portuguese bodies are 3.0 to 3.1 m wide), whatever the map, and on
standard gauge by region, where the game's country has one (`core.rules`: Britain
2.9 by 4.7, North America 3.4 by 6.1, Japan 3.4 by 4.5, and 3.0 by 4.9 on cape
gauge). The heights count a raised pantograph where the trains have one, as the models';
`body_height` is the train with its pantograph down where that is less (Iberian 4.7 m,
Japan's cape gauge 4.3 m), and tunnels are dug for it (#1763). A train whose model
is wider or taller than the loading gauge of its own gauge is **refused** on that
track (`TransitVehicleCatalog.LoadingGaugeRefusal`, checked where a line's train
is checked, so a new line passes over it to the next vehicle and the automatic
choice, the vehicle cards, mixed fleets, renewals and the state's lines agree):
the line panel greys its card and the reason is on mouse-over ("Too big for this
track's loading gauge: the body is 3.2 m wide and 4.2 m tall, the track takes
2.9 m by 4.7 m"). Nothing is refused where the rules give the gauge no loading
gauge (a map with no such region), for a body of unknown size, a guided tram, or
a tram on street track. A region that only has a loading gauge (`british`,
`north_american`) keeps the rules' gauges; `japanese` and `taiwan` build their
commuter and main lines in cape gauge (1067 mm) and keep standard gauge for high
speed (#969). The same check is what
allows standard-gauge stock on new bogies in a broad gauge (above); a loading gauge
of standard gauge only limits, it never rebuilds stock to standard gauge.

### Transit systems (issue #434)

Each kind of public transport is a **transit system**, package data rather
than code: `core.transport/transport/systems.toml` (catalogue `systems`,
read by `TransportContent` like the other transport types; the code is
`Core/Transit/TransitSystem.cs` and `TransitSystems.cs`). A system gives:

| Key | What it is |
| --- | --- |
| `name` | A line's name in the line tool ("Metro line") |
| `guideway`, `track_kind` | What it runs on (road, rail, water, cable, beam) and, on rail, the kind of track (`RailKind`: metro, heavy, rack...) |
| `power` | How its vehicles may be powered (for reading; each vehicle says what it uses) |
| `depots`, `default_at`, `yard` | The depots its lines run from, the depots whose lines are of it when none is chosen, and whether a rail depot may have a yard for it (#433) |
| `line_tool`, `automatic_rank`, `aliases` | Whether the line tool offers it, where an automatic line tries it, and the other words the console, scripts and vehicles' `line_kind` take |
| `hud_group`, `hud_subgroup`, `icon`, `line_letter` | How the HUD shows it (#419): `hud_group` is the dock's category (`transport`), `hud_subgroup` its transport tab (`rail`, `metro-and-light-rail`, `trams`, `buses`, `individual`, `air`, `water`, `cable-cars`, `funiculars`); `icon` a HUD glyph, an `IconKind` in lower case with '-' (`train`, `tram`, `coach`, `electric`, `freight`, `transport`; an unknown one draws `transport`), on the line tool's kinds and in the lines panel; `line_letter` the short mark beside it ("M", "IC") |
| `walk_reach_metres`, `min_layover_seconds`, `layover_share_bp`, `timetable` | Walking reach to its stops, layover, and a new line's timetable |
| `stop_spacing_metres` | How far apart the line wizard puts its stops (#715); left out: four fifths of `walk_reach_metres` |
| `priority`, `feature`, `first_year` | Its row in the junction priority table (#430), the scenario feature that locks it, its first year |
| `ruleset_network`, `ruleset_part` | Where the ruleset has its types and prices |
| `moving_block`, `leaves_map`, `bike_rack_spaces` | Moving-block signalling (metros), lines beyond the map, bike-and-ride spaces |
| `vehicle_role`, `line_group` | The role of its vehicles' assets (`bus`, `trolleybus`, `coach`, `tram`, `metro`, `train`, `ship`; left out, `bus`), for the fleet's figures and the vehicle card's kind; the family the city's line statistics count it in (`bus`, `tram`, `metro`, `rail`, `ferry`; left out, none) |
| `role_vehicles`, `traffic_role`, `vehicles_name` | Whether a vehicle of its `vehicle_role` that names no system joins it (bus, trolleybus, coach, tram, metro); how the traffic simulation draws its road and street-track vehicles (`bus`, `trolleybus`, `tram`); what its vehicles are called in a message ("trams", "trains") |
| `street_track`, `two_way`, `coach_stops`, `freight`, `carries_skiers` | Trams on street track (stops beside tram track, a train depot's tram yard, standing still without power); a new line there and back (coaches); calling only at coach terminals, interchanges and station hubs and keeping to main roads (#431); goods, not passengers (#207, not sold in the fleet panel); lines that take skiers up as a lift (rack railways, #426) |
| `depot_refusal`, `yard_refusal` | Why its line cannot run from a depot of another kind, or from a depot without a yard for it |
| `import_station`, `gtfs_route_types`, `osm_routes`, `import_headway_minutes`, `import_speed_ms` | Real lines (see "Real lines" below): the station an imported line gets where it has none, the GTFS route types (`"2"`, `"100-199"`; a number wins over a range, a narrower range over a wider) and OSM routes (`"subway"`, `"train service=high_speed"`; one with a tag wins) that are its lines, and their headway and average speed when the source does not say |
| `outside_by_rail`, `outside_kmh`, `outside_layover_seconds`, `outside_distance_km`, `outside_max_distance_km`, `outside_fare_base_cents`, `outside_fare_cents_per_km`, `outside_peak_permille`, `outside_counter_peak_permille` | A line beyond the map ("Lines beyond the map" below): by rail or road, speed, rest at the far town, a new line's distance and the furthest, the fare, and how full it runs with and against the peak; left out, a coach's |

The code asks the system: `TransitModes` (guideway, walking reach, layover,
ruleset part), `TrainRoutes.KindOf`, `LineKinds` (`All`, the automatic
order, `DefaultFor`, `RunsFrom`, `DefaultTimetable`, `Name`, `TryParse`),
the yards' check, `MovingBlock.Uses`, `OutsideLinks` (every rule beyond the
map), `ParkAndRide.BikeRackSpaces`, the fleet's vehicle figures (`Fleet`),
the city's line statistics (`CityRuleStats.GroupOf`), the vehicle card's
kind (`VehicleFacts.OfTransit`), and the HUD: the line tool's kinds take
their pictogram, mark and scenario feature from it (`TransportHud`,
`TransitSystemIcons`), the lines panel its pictograms. Curve and gradient
limits belong to the kind of track a system names (`track_kind`,
`Core/Rail/RailRules.cs`).

**Vehicles name their system.** A vehicle asset's `[vehicle] system =
"metro"` names its system by id, a package's own too, and wins over
`line_kind` and the role: the vehicle joins the lines of that system
(`TransitVehicleCatalog.ModeOf`). The system must be one the line tool
offers and run on the vehicle's way (a road vehicle on a road system, a
rail one on rail, beam or cable); otherwise the vehicle runs on no line and
the asset checks warn (`vehicle-system`). An id that is not lower case
letters, digits and '_' stops the vehicle loading. `line_kind` stays, for
the base game's train kinds. The
`TransitMode` enum stays as the numbers of the built-in systems, so code
can still name them; a package's new system gets a number from 64 in load
order. `TransitSystems.BuiltIn` repeats the file in code, for a game
without it, and a test keeps the two the same. Adding a system: see
[MODDING.md](MODDING.md), "Transit systems".

No rule picks by the `TransitMode` value any more: the line tool, the
traffic simulation (`BusService`), the editor (`TransportEditor`), the line
import, the ski runs, the fleet panel and the base vehicle table (which
names its systems by id) all read the keys above. What stays in the code is
behaviour that differs by guideway or by the kind of track: the ferry, cable
car, funicular and monorail files build their own lines (each its own
system), the line map draws them by those kinds (`LineMapView`), and
`RailKind` keeps curve and gradient limits. Code that has no vehicle type
to go by falls back on the bus system. The ruleset's `default_operator`
takes a system's id (`metro`) as well as a mode's name. A relation with both
a high-speed tag and a long-distance service imports as intercity now (the
first system whose tag matches).

### Depots per system (issue #433)

Rail, metro, light rail, rack, maglev and vacuum-tube trains differ in
gauge, loading gauge, power and maintenance gear, so they do not share a
depot. A rail depot type names the kinds of line its yards serve (`yards`
in its package file, one yard each, with `yard_bays` the trains each holds;
`Core/Transit/DepotYards.cs`): a line runs from a depot only if it has a
yard of the line's kind (`LineKinds.RunsFrom(mode, type)`; "A metro line
runs from a metro depot."), its trains go in that yard
(`TransportEditor.FreeYardBays`), and the depot is built by its main
system's owner (`TransportRules.OwnerOf(type)`: a metro depot by the
metro's, usually the city; the train depot by the main lines', the state's
in most rulesets). Bays count by length (#1372): a rail depot with a
`bay_length` (the train depot: 200 m) puts a train longer than a bay into
as many bays as it covers (`DepotYards.BaysPerVehicle`), so a 400 m
high-speed set takes two of the six; a new line, or more trains on a line,
that do not fit are refused ("The depot has no room for that many trains.").
Lines made before keep running; a toast tells once after a load of those
whose trains are too long for their depot's bays. Not yet: stabling by
length, workshop roads and depots built from parts (#1376). The ruleset's
depot prices (`transport_facilities` in `default.lua`) and the code
defaults (`TransportRules.Default`) are kept equal by `TransportModelTests`.
The base game's (`core.transport/transport/facilities.toml`):

| Depot | Id | Yards | Trains | Footprint | Power, noise |
| --- | --- | --- | --- | --- | --- |
| Train depot | `rail.depot` | commuter, intercity, high-speed, rack | 6 | 136 x 18 m shed | (the railway's) |
| Car-shuttle depot (#1414) | `rail.shuttle.depot` | intercity (the car shuttles) | 6, of up to 800 m | the train depot's shed | (the railway's) |
| Metro depot, small | `metro.depot.small` | metro | 12 | 260 x 50 m yard | 400 kW, 100 dB(A) |
| Metro depot | `metro.depot` | metro | 24 | 260 x 80 m | 800 kW, 103 dB(A) |
| Metro depot, large | `metro.depot.large` | metro | 48 | 380 x 100 m (3.8 ha) | 1.5 MW, 106 dB(A) |
| Underground metro depot | `metro.depot.underground` | metro | 12 | a box dug round tunnelled track like an underground station (placed with the same tool, priced by the ground, shown in the underground view, saved with the stations' boxes), 240 m stabling roads; at the street its access buildings and ventilation shafts (the stair heads, `metro-depot-access`) | 900 kW, silent at the street |
| Light rail depot | `lightrail.depot` | light rail | 10 | 160 x 45 m | 300 kW, 98 dB(A) |
| Combined metro and light rail depot | `metro.lightrail.depot` | metro (16), light rail (8) | 24 | 260 x 80 m | 800 kW, 103 dB(A) |
| Combined metro and tram depot | `metro.tram.depot` | metro (16), tram (10) | 16 + 10 trams | 260 x 70 m, the tram yard behind a fence on street track | 900 kW, 103 dB(A) |
| Maglev depot | `maglev.depot` | maglev | 6 | 220 x 50 m, guideway beams | 1.2 MW, 92 dB(A) |
| Vacuum tube depot | `tube.depot` | vacuum tube | 12 | 140 x 40 m sealed hall, vacuum pumps | 2.5 MW, 95 dB(A) |

Metro depots cost EUR 40 M and 3 M a train (`metro_depot`); underground,
EUR 150 M fit-out and 3 M a train before the dig; maglev EUR 120 M and 6 M
a train; vacuum tube EUR 200 M and 4 M a pod. Each yard holds only its own
system's trains: a line's vehicles are counted against its yard when it is
made and when its number of vehicles changes (`TransportEditor.FreeYardBays`,
`SetLineBuses`). A combined site's tram yard runs trams on street track from
the depot's gate: a tram line chosen in the line tool, or an automatic line
whose stops are not rail stations, is a tram line there; its wires are fed
from the city's grid as a tram depot's. A depot's own draw (`power_kw`:
workshops, wash, stabling, ventilation) goes on the city's grid at the depot
(`TransportSystem.AddDepotLoads`, through `TractionPower`), and a surface
depot is a source of noise (`noise_db`, a line along the yard:
`DepotYards.NoiseOf`, added by `NoiseSystem`). A depot is on the national
grid only when its system's owner is not the city.

The models are the whole yard (core.europe-transit, Tools/assets/transit_depots.py;
the combined metro and light rail depot, `metro-lightrail-depot`, shows its two
yards side by side behind a fence, the light-rail one under overhead wire):
stabling roads, a maintenance shed, a wash, a test track along the back and
offices by the gate, sized to the type (TransportModelTests). A depot type
without `yards` (a mod's from before) runs every train, as rail depots did.
Old saves keep working: a metro line that already runs from a train depot
keeps running from it (the depot is checked only when a line is made), and
once after the game loads a notice names each such line
(`TransportSystem.NoticeSharedDepots`, `DepotYards.SharesDepot`); new metro
lines need a metro depot. The yard's roads are part of the model. **Running
tracks apart:** outside the depots two systems' tracks never join. The rail
editor refuses a railway whose end, or a junction where it crosses track on
the level, would join track of a kind none of its trains runs on (metro and
commuter or main-line track, light rail and the main line, a maglev and
anything): "Metro track cannot join Commuter rail track: no train runs on
both. Keep the two systems apart, or take one over or under the other."
(`TrainRoutes.TracksJoin`, `RoadNetworkEditor.KeepsApart`,
`RoadPlan.Problem.SystemsApart`); changing a built railway to another kind
that would meet such track at its ends is refused too. Kinds where some
train runs on both join: the main lines and high speed, rack track and the
light-rail and commuter track rack trains also take (the rack entries), and
a ruleset's tram-trains (`light_rail = { also_runs_on = { "commuter" } }`).
An explicit interchange where no train runs through (a link track for
delivering metro trains) is the ruleset's `joins_with` on a kind
(`RailKindRules.JoinsWith`, see RULESETS.md). Junctions built before this
stay as they are, and a real city's import keeps its mapped links (a metro
depot's connection to the main line, a shared station throat) whatever
order the pieces come in (`RoadNetworkEditor.AllowingSystemLinks`,
`ImportStreetsCommand.SystemLinks`, counted in the import's summary). Tram track is street lanes and never joins a railway. **The line
tool** says before the depot is clicked which kinds of line the depot under
the cursor runs (`DepotYards.KindsOf`), and with a kind chosen that it
cannot run, why not, refusing the click, and which depots can
(`DepotYards.DepotsFor`: "Depots for this kind of line: Metro depot, small,
Metro depot..."); once the depot is chosen the hint keeps saying what it runs.


After that the line's kind is its vehicle's mode (`BusLine.Mode`):
choosing a vehicle of another kind in the lines panel changes it, and the
timetable stays as it was. A proposal for a line (politics) keeps the
chosen kind in its saved payload (`transport.line` layout 2: a trailing
byte, 0 for automatic, else the mode + 1; layout 1 payloads, saved before
kinds, load as automatic). The line itself saves nothing new: its vehicle
and its timetable periods were saved already (`transport.facilities`).

Layout 4 (issue #715) is written only for a line of the wizard's, which runs
there and back: after layout 3 come the stops of the way back, the type of the
new stops and where each stands. Other lines are still written as layout 3.

## Fleet: vehicles bought, ageing, breaking down, sold

Every vehicle is a record of its own (`FleetVehicle` in
`Core/Transit/Fleet.cs`, kept by `TransitFleet` on `TransportSystem.Fleet`):
fleet number (never reused), type, owning operator, the day it was bought
and its price, odometer, condition (10 000 new), the line it serves, its
state (in service, spare, in the workshop, idle) and its breakdowns. Each
vehicle has its own type, so a line can run several (see "Mixed fleets"
below, issue #190), and a battery bus's charge is part of its record
(see "Battery buses" below, issue #189).

- **Per operator.** Vehicles belong to the operator that bought them: the
  municipal company's are the city's (it pays for them, their upkeep and
  repairs, and is paid when they are sold); a concessionaire's or an
  authority's are its own and cost the city nothing directly.
- **Lines get vehicles** (`TransitFleet.Reconcile`, on every rebuild of the
  lines and when vehicles break down or come back): each line keeps the
  vehicles it runs plus `ServicePlan.Spares` (one in ten, at least one).
  Its own vehicles first; those of another type or operator, or beyond
  what it needs (newest first), go idle; then idle vehicles of its type
  and operator (lowest fleet number first); then new ones. A new vehicle
  is bought only when the calendar offers its type (`TransitVehicleCatalog.Offered`,
  issue #31: a discontinued vehicle keeps running but cannot be bought
  again) and the city can afford it (`transit:vehicles`). A line that
  cannot get all it wants runs what it has (`bus fleet` lists it as short)
  and tries again each day. Lines in number order, vehicles in fleet-number
  order, so every machine gives out the same vehicles.
- **Ageing.** Each run on the road carries its vehicle's fleet number
  (`BusService.Run.VehicleId`) and credits it the real distance of each
  leg (the bus-km the accounts count, `TimeScale` times the simulated leg),
  the kilometres beyond the map included on the leg that leaves it
  (`OutsideLinks.LegMetres`, #539), so coaches and intercity trains wear,
  break down, drain their batteries and retire by all they run.
  Once a calendar day the fleet steps (`TransitFleet.Step`): every vehicle
  loses condition with age and distance (`VehicleEconomics.WearBp`, three
  times as fast while the transport department pays under 90 % of its
  costs, `TransportSystem.MaintainedBp`).
- **Breakdowns.** A vehicle that ran that day fails with the odds its
  reliability gives for the distance (`VehicleEconomics.FailureChancePpm`:
  mean distance between failures from the model's asset, down to a quarter
  of it when worn out), drawn from the world seed, its fleet number and the
  day. It goes to the workshop for one day plus one for each quarter of
  its condition gone, and the repair costs a sum for its kind, not a share of
  its price (`transit:repairs`; #1374): the asset's `repair_eur`, else a bus,
  trolleybus or coach EUR 1 500, a tram EUR 6 000, a metro, commuter, rack
  or monorail train EUR 8 000, a locomotive-hauled train EUR 10 000, a
  high-speed, maglev or tube train and a ferry EUR 20 000, a wagon EUR 800
  (`FleetEconomics.KindRepairEuros`; a coupled train pays for each unit), and
  0.5 % of the price for a mode with no figure. A train's failure distance
  (`mdbf_km`) is per train, however many cars it has, and stays so. The line's spare takes over at once (the run keeps
  going under the spare's number); when more break than it has spares, the
  line runs fewer vehicles until they come back.
- **Value and selling.** A vehicle is worth its price down its asset's
  depreciation curve, never below its residual value
  (`FleetEconomics.ValueCents`). `bus sell <#>|idle|old` sells vehicles
  (`SellTransitVehiclesCommand`); the city is paid for its own
  (`transit:vehicle_sales`). A line that loses one buys a new one in its
  place, so selling an old bus in service replaces it. `bus buy <type> [n]
  [operator]` (`BuyTransitVehiclesCommand`) stocks up idle vehicles.
- **Upkeep.** The monthly `transit.fleet` line is every city-owned vehicle's
  yearly maintenance (growing with its age by the asset's
  `maintenance_growth_pct_per_year`), insurance, and (#1374) what that same
  growth adds to the per-km maintenance, which the lines' running costs
  charge as new (`FleetEconomics.YearlyFixedCents`: the per-km figure times
  the distance the vehicle has averaged a year, times the growth), over
  twelve; no leasing, since the vehicles are bought. A 10-year-old bus at 4 %
  a year costs 40 % more per km than a new one, as well as 40 % more a year.

The figures come from the type's spec (price, life, yearly maintenance) and,
for ageing (life in km, residual value, maintenance growth, reliability,
wear), from its model's asset when loaded, else typical ones for its kind
(`FleetEconomics.SpecOf`, `VehicleSpec.Defaults`).

Saved with the lines (`transport.facilities` version 7). A game saved
before fleets has its lines' vehicles handed over new, at no cost, when it
loads.

### Replacing worn vehicles (issue #719)

The player may choose, per vehicle type, a model that replaces its **worn**
vehicles: past their service life by age or distance, or in condition
under 40 % (`FleetRenewal.IsWorn`). The model may be the same type (a new
one of it) or another that could share a line with it (`MixFits`: same
kind of vehicle, track, wires and ends). A type without a rule keeps its
worn vehicles. The rules are the fleet's, so one holds on every line of
the municipal company. A concessionaire's player sets rules of the
company's own (issue #1412, `SetFleetRenewalCommand` with an operator,
`CompanyTerms.RenewalsOf`): the same steps, but the company pays for the new
vehicle out of its cash and keeps what the old one fetches. A company
nobody ever set rules for keeps its worn vehicles.

- **When.** With the fleet's daily step (`TransitFleet.Renew`), in
  fleet-number order. One in the workshop or charging waits until it is out.
- **On a line.** The worn vehicle is sold for what it is worth
  (`transit:vehicle_sales`) and the model bought (`transit:vehicles`),
  only while it is on sale and the city can pay its price; otherwise the
  old one runs on and it is tried again the next day. Both are free of
  money in the scenario editor.
- **Another type** moves the line's mix over one vehicle at a time
  (`FleetRenewal.TryMoveOne`): the new model takes one of the old type's
  places, and becomes the line's own type once none of the old is left.
  A line that would then run more than four types, or whose platforms the model does
  not fit, keeps its old vehicle. As with any mixed fleet each type has
  its own spares, so the first move buys one more spare, and the old
  type's last spare goes idle when its last place moves.
- **Idle** worn vehicles of a type with a rule are sold and not replaced:
  no line needs them.

Set in the lines panel's fleet view (under each type the city's company
owns, and each other type with a rule: keep, or the model;
`UI/Hud/LinesPanel.Renewal.cs`) or by `SetFleetRenewalCommand`
(`transport.lines`);
saved in `transport.facilities` version 10.

Not yet: a condition limit the player chooses; replacing a type at once
instead of as it wears; a console command for the rules; rules for other
operators; a notice of what was replaced.

### Mixed fleets (issue #190)

A line may run several vehicle types at once: standard and articulated
buses, old and new trains. Besides its own type (`BusLine.VehicleType`) a
line keeps a mix (`BusLineVehicleMix` buffer): up to three other types and
how many of each; its own type runs the rest of its vehicles
(`FleetMix.Split`, in `Core/Transit/Fleet.cs`; a mix asking for more than
the line runs is cut in order, and the line's own type may then run none).

- **Which types.** Another type must fit the line's own
  (`TransportEditor.MixFits`): the same mode, track gauge, wires and ends
  (gauges compared as the line tool compares a tram with its track, #1344: a
  tram that names none is standard gauge, 1435 and 1445 mm share a line,
  1435 and 1450 mm do not; `Core/Transit/FleetFits.cs`),
  so every vehicle keeps to the line's route and depot; and the platforms
  must be long enough for each. A type joining the mix, or more of one,
  must be on sale today. Changing the line's own type drops the mix's types
  that no longer fit it (or that became its own).
- **Vehicles.** `FleetDemand` carries the mix; `TransitFleet.Reconcile`
  gives each type its count, plus `ServicePlan.Spares` of that type (a
  spare stands in only for its own type), exactly as for a single type.
  Vehicles of a type the line no longer runs go idle.
- **Runs by type.** The vehicles in service are spread evenly through the
  runs (`FleetMix.Interleave`: the i-th of n of a type sits (2i+1)/2n of the
  way, ties to the line's own type), so three standard and two articulated
  buses run S A S A S. Each run knows its vehicle's type
  (`BusService.Run.Type`, from the fleet record; `Line.TypeOf`): its
  capacity at the stops (`Boarding.Serve`), the comfort and crowding
  figures, the running costs per km and hour, and the model, length,
  speed and consist it is drawn and driven with (`Line.ProfileFor`; the
  lanes it may use stay the line's). Mode choice sees the line's crowding
  from the vehicles actually carrying people.
- **Player.** `bus mix <line> <type> <n> [<type> <n>...] | off`
  (`SetBusLineMixCommand`), and in the lines panel the row under the
  vehicle count: each type of the mix with one fewer or one more, and the
  types that could join.
- **Saved** with the line (`transport.facilities` version 8); the runs'
  types follow from the fleet, so the runs' own save is unchanged. Older
  lines run their own type only.

Not yet: a line's timetable or route depending on the type (all its
vehicles keep the line's timetable and lanes), where a vehicle stands in a
stop's bays (#194: still by the line's own length), and the fleet estimate
in the vehicle cards, which still assumes one type.

### Battery buses (issue #189)

A battery bus (a type whose energy is `battery` with a range, such as the
electric midibus and minibus) carries its charge in its fleet record
(`FleetVehicle.ChargeWh`, whole watt-hours; arithmetic in
`Core/Transit/BusBatteries.cs`, the charging taper shared with the electric
cars' `EvBattery`).

- **Battery and consumption.** The usable battery is the type's range times
  its energy a kilometre (`primary_per_km`): the midibus's 250 km at
  0.9 kWh/km is 225 kWh. A new bus comes full.
- **Running.** Each leg's real distance (the same the odometer gets) costs
  its kilometres' energy, by whole watt-hours the odometer passes (many
  short legs cost what one long one does). Cabin heating and air
  conditioning cost more (`BusBatteries.ClimatePermille`, from the weather's
  temperature): 2.5 % more for each degree below 15.5 °C, 2 % for each above
  22 °C, at most double; about 40 % more at freezing.
- **Charging at the depot.** Every bus standing at its depot charges on a
  150 kW plug (`BusBatteries.DepotChargerWatts`): spares, idle buses, buses
  in the workshop or held to charge, and buses in service while their line
  does not run (overnight). DC taper: full power to 80 %, half to 90 %, a
  quarter above. Stepped once a calendar minute (`TransitFleet.StepBatteries`).
- **Opportunity charging.** The *bus terminus with a fast charger*
  (`bus.charger`, the `bus-charger` model: a lay-by shelter with a 450 kW pantograph mast,
  `TransportFacilityType.ChargerKw`; €450 000, `bus_charger` in the
  ruleset's `transport_facilities`) charges a battery bus for the calendar
  time it lays over there when the stop is a terminus of its line
  (`BusService.TakeLayovers`, `TransitFleet.ChargeAt`): six minutes give
  45 kWh, about 50 km.
- **Power.** Depots of lines with battery buses and every fast charger are
  loads on the power network beside the tram and trolleybus feeds
  (`TractionPower`, within 150 m of a power line): a depot draws what its
  buses on the plugs take now, a charger what the buses under it take (a
  standby when none). They charge only while the network feeds them.
- **Running low.** A bus in service below 20 % (`ReservePermille`: enough
  to reach the depot) is taken off its line to charge
  (`FleetVehicleState.Charging`) and the line's spare takes its runs at once,
  as for a breakdown; with no spare left the line runs one fewer until it
  is back. At 80 % (`ReturnPermille`) it goes back to its line as a spare.
  A bus charging when its line closes (or no longer needs it) stays on
  charge and goes idle once charged (#542), so no line takes it with a
  low battery.
  News: "Line N: a bus is charging" (once a day a line). `bus fleet` shows
  each battery's charge.
- **Deterministic and saved.** Vehicles in fleet-number order, integer
  watt-hours, the batteries' clock in the fleet (`TransitFleet.LastChargeMs`).
  Saved in `transport.facilities` version 9 (fleet format 2); older games
  load every battery full.

Not yet: buses running flat out on the road (a low bus is always taken off
at the next minute's step, before it runs dry), chargers at stops other than
termini, depot charger capacity (every bus gets a plug), smart charging at
night tariffs, battery ageing, and the range shown in the lines panel's
vehicle cards from the line's chargers.

Not yet: maintenance capacity of depots (vehicles are repaired wherever
they are, and need no depot within reach), the list of single vehicles in
the lines panel (its fleet view sums them by type; `bus fleet` lists each),
breakdowns out on the road (the vehicle is swapped at the end of its day),
and selling to a buyer's offer.

## Timetables by time of day

A line's timetable is a list of service periods (from, to, headway) for
weekdays, Saturdays and Sundays/holidays, saved with the line
(`BusLinePeriod`, save version 3). On the ruleset's public holidays
([PEOPLE.md](PEOPLE.md), "Public holidays") lines and ferries run the Sunday
timetable. Lines from older saves, or set with
`bus timetable ... every|peak`, keep the peak and off-peak minutes until
given periods. Presets: frequent, urban (the standard), suburban, rural,
and day and night (every 10 minutes from 7 to 20 and every 30 the rest of
the day and night, round the clock, every day; issue #726)
(`Timetable.Preset`; `bus timetable <line> preset daynight`). Edits (`Timetable.SetHeadway`, `Split`,
`MergeWithNext`, `MoveBoundary`, `CopyDay`) keep periods at least 30
minutes long, inside the day and not overlapping; headways step through
the usual clock-face intervals (2, 3, 4, 5, 6, 7½, 8, 10, 12, 15, 20, 30,
40, 60, 90 and 120 minutes, then none).

A line refuses a timetable whose periods end before they start or overlap,
with more than 48 periods a day, headways outside 1 to 240 minutes, or
service past midnight (`TransportEditor.TimetableProblem`, issue #1055),
the same on every machine of a game. Periods stored by an older build that
make no timetable are run as the standard timetable instead.

## The lines panel

`UI/Hud/LinesPanel.cs`, on B or from the buses menu. Pictograms first,
names and explanations in tooltips; it reads the lines and the running
service and acts only through commands:

| Part | Pictograms |
| --- | --- |
| Lines | A chip per line in its colour, with its mode; plus starts the line tool |
| Network diagram (the network button, #675) | Opens the lines as a metro map (see "Network diagram") |
| Line | Number badge; colour (each click the next of the palette); loop or there and back; operator (municipal company, gross or net concession); close |
| Name and colour | The line's name (Rename; empty takes it off), the palette's colours, and any colour typed as #RRGGBB or #RGB (Set colour). Monorails, ferries, cable cars, funiculars and helicopter shuttles have the same row |
| Other lines (issues #613, #828) | Ferry, cable car (and ski lift), funicular and helicopter shuttle lines have a chip each: type, colour, show it on the map, close it, and its figures, refreshed each second (ferry: piers, vessels, how often they sail now, riders, cars and fares; cable car: stations, towers, capacity, riders, fares, whether a ski lift runs; funicular: track, climb, capacity, yesterday's riders, fares and costs; helicopter: the last day's flights, passengers, fares and costs, its totals, and a warning when the town has grown round its pad). A ferry also has the timetable editor (periods 5 minutes or more apart) and "Back to the standard timetable" (`UI/Hud/LinesPanel.Others.cs`) |
| Fleet (the bus button; again for the lines) | The municipal company's vehicles (for a concessionaire's player their company's, with a button per fleet when they run several, issue #1412) by type: owned, in service and idle (spares, workshop, age, condition, past their life and worth in the tooltip); buy one, sell an idle one, sell the oldest (a line that loses one buys a new one), sell all past their service life; what replaces each type's worn vehicles (see "Replacing worn vehicles"); and the other types on sale, to buy ahead, with the builds for the gauges of the lines you have (a 1,450 mm low-floor tram where a line has that track, marked with its gauge, #1344) (`UI/Hud/LinesPanel.Fleet.cs`, `UI/Hud/LinesPanel.Builds.cs`, `Core/Transit/FleetSummary.cs`) |
| Vehicle | A card per vehicle of the line's mode: length, electric, places, fleet needed, yearly cost, CO₂ (tonnes a year), and a battery figure when the range needs more vehicles. The chosen one is lit |
| Buses | Fewer, the number running, more; what the timetable needs at peak (a warning when fewer run); the round in minutes |
| Timetable | Presets; weekday, Saturday and Sunday; the day as 24 hours shaded by frequency; per period: earlier or later, more or less often, split, join; same as weekdays; no service |
| Stops | In order, with the distance to the next: show it, call earlier or later, call next at the bus stop nearest the middle of the screen, stop calling there |
| Yesterday (or today so far) | Riders, load, average wait, left behind, turned away by a full platform (where any were), fares, costs, the share fares cover (amber under 25 %), busiest hour, and the load hour by hour (amber where vehicles ran crowded) |
| Fares (the ticket button; again for the lines) | Single ticket, monthly pass and the price per extra zone, each cheaper or dearer; fare zones: fewer or more rings, narrower or wider, centred where the camera looks, and the stops in each zone; apply, or back to the ruleset's prices. Read-only, with the reason, where another level runs the buses (`UI/Hud/LinesPanel.Fares.cs`) |
| Robotaxi areas (the area button; again for the lines; #592) | Each robotaxi service's service area: the whole municipality, or its area and the rides refused outside it; "Whole municipality" gives a service with an area of its own the whole municipality again (`SetServiceAreaCommand`). The areas are drawn with the robotaxi tools (`UI/Hud/LinesPanel.Robotaxi.cs`) |

Commands: `SetBusLineServiceCommand` (vehicle, shape, operator, colour),
`SetBusLineBusesCommand`, `SetBusLineTimetableCommand`,
`SetBusLineStopsCommand`, `SplitBusLineCommand` (#1816),
`RemoveBusLineCommand`, `SetTransitFaresCommand`,
`SetTransitLineNameCommand` (issue #721; `transport.lines`); for the other
lines `SetFerryTimetableCommand`, `SetFerryColourCommand`,
`SetCableCarColourCommand`, `SetFunicularColourCommand`,
`SetHeliLineColourCommand`, `RemoveFerryLineCommand`,
`RemoveCableCarLineCommand`, `RemoveFunicularCommand`,
`RemoveHeliLineCommand`; for the fleet `BuyTransitVehiclesCommand` and
`SellTransitVehiclesCommand`; for robotaxi areas `SetServiceAreaCommand`. New lines of these kinds are still opened with
their own tools (helicopter shuttles also with `heli line`).

**Importing real lines stays in the console on purpose** (`transit import`,
and the new game's own import of an existing city): it places stops, depots
and lines as the scenario editor does, at no cost and without a vote, so it
is not a button of a game in progress.

## Departure boards (issue #676)

A stop's or station's card lists its next departures, soonest first: up to
eight, at most two from each line each way, with the line in its colour,
"outbound" or "return" on a there-and-back line, and the minutes to go
(movement-clock minutes, as headways and waits are). They are estimates
from where the line's vehicles are (`Core/Transit/DepartureBoard.cs`): each
runs the rest of its leg and the legs after it at the times the line has
learnt, rests the layover at a terminus, and leaves a terminus the headway
after the one before it. At the map edge a vehicle is away for the time
beyond the map, its rest there included, with no layover on top (#1707). A line with
none says why: its way is cut, no more service today, the time service starts
again, or no vehicle on the way.
The card refreshes each second; the board changes nothing in the
simulation.

**Piers, stations and helipads** (issue #829). A click on a ferry pier, a
monorail, cable car or funicular station or a helipad a shuttle line calls at
opens a card (`UI/Inspect/LineStationInspector.cs`) with the lines calling
there in their colours and the next departures, as a stop's card has. These
lines run a fixed cycle on the movement clock, so the board follows from the
clock and the line alone (`Core/Transit/StationBoard.cs`): a ferry's or a
monorail's vessels or trains are spread evenly round the cycle, out through
the piers, a rest at the far end, back; the two funicular cars leave the two
ends together after the dwell; a helicopter shuttle leaves each pad at the
minutes of its timetable (game minutes, from opening to closing). A line
that does not run says why, as on a stop's card. A cable car's cabins run all
the time, so its row says one comes by about every so many minutes, not when.

Not yet: when the next cabin of a cable car comes; the ferry board ignores a
period's longer headway (vessels are spread over the cycle for the busiest
period); a cable car's closing in wind or snow on the card; departures from
the depot before the first vehicle reaches a stop; delays from traffic
ahead; trains' platforms and destinations by name; boards drawn at the
stops in the 3D world.

## Lines on the map

The Transit lines overlay (the overlays button) draws every line, bus,
trolleybus, tram and train, over the city in its colour, along the streets
and track its vehicles take from stop to stop (`BusService.RoutePath`; a leg
that does not route, or a line not running, is drawn straight). Each stop
has a disc and, over it, a pictogram of its line's mode in the line's
colour. Clicking near a line, with no tool in hand, opens it in the lines
panel (`LinePicking`: the nearest line within 12 m, the lower number on a
shared street). Drawing: `Presentation/Transport/LineMapView.cs`;
pictograms, picking and the overlay entry: `UI/Hud/LinesPanel.cs`.

A line's colour (`BusLine.Colour`, 0xRRGGBB) is the one the player chose
in the panel, or 0 for none: then it takes its number's from the palette
(`Core/Transit/LineMap.cs`, `LineColours`), the colours lines always had.
Saved with the line (`transport.facilities` version 4; older saves load
with no colour chosen). Black is kept as #000001, since 0 means none.

**Names** (issue #721). A bus, trolleybus, coach, tram, metro or train
line, and a monorail, ferry, cable car, funicular or helicopter shuttle
(#828), may have a name besides its number. A helicopter shuttle is no
entity, so its name and colour are saved with the helicopter lines
(`transport.helicopters` version 4); a funicular's colour is in
`transport.funiculars` version 2. It is cleaned
like a street name (`StreetNames.Clean`: control and direction characters
dropped, at most 60 characters) and shown as typed (no rich text). It is
written, after the number, under each stop of the lines overlay with every
line calling there (four at most, the rest counted), half way along a named
line on the overlay, on a stop's card (click a stop or station: the lines
calling there in their colours, `UI/Inspect/TransitStopInspector.cs`), on
the line's chip in the panel (tooltip) and on a vehicle's card. It lives on
the line's entity (`Simulation/Transport/TransitLineNames.cs`) and is saved
in `transport.line-names`.

**Other kinds on the map** (issue #829). The overlay also draws monorails
(along the beam, badge "M"), ferries (over the water along the route as
built), cable cars (along the rope, over the towers), funiculars and
helicopter shuttles (straight between the pads), each in its colour with a
square at each station, pier or pad, the pictogram of its kind over it and
its name, as the other lines are. A click near one of them opens it in the
lines panel (`LineMapShapes.Nearest`; the lower kind, then the lower number,
when two are as near). Their shapes come from `Core/Transit/LineMap.cs`
(`LineMapShapes`), the drawing from `Presentation/Transport/LineMapView.cs`.

Not yet: no names or badges on the vehicles'
models or on signs at the stops in the 3D world; what #434 (transit systems
as data) moves is the list of kinds that take a name (`NamedLineKind`).

### Network diagram (issue #675)

The network button in the lines panel (or `transit diagram` in the console)
opens every line running now as a metro map: stations on a grid, lines level,
upright or at 45 degrees, lines that share a stretch side by side in their
colours (`Core/Transit/NetworkDiagram.cs`, laid out off the main thread and
again when the lines, the hubs or the places change). The stops of a hub, and
the two sides of a street, are one station. Buses are shown like the rest;
the pictograms under the title hide and show each kind of line. Street lifts
are left out.

A station's name and its lines show on mouse-over; the tag button writes
every name that finds room (`DiagramLabels`). The wheel zooms, a drag on
the empty part moves the drawing. A click on a station moves the view there,
one on a line opens its card. Drag a station to put it somewhere else: it
stays there for everyone in the game and in the save (`transport.diagram`,
[SAVES.md](SAVES.md)), and the rest is laid out round it. A right click on it
lets it go again, and the reset button lets them all go. The simulation reads
none of this. Panel: `UI/Hud/NetworkDiagramPanel.cs`, `NetworkDiagramView.cs`;
commands: `Commands/DiagramCommands.cs`.

Not yet: saving the diagram as a picture, and showing how full the lines are
on it (the ridership map does, on the city).

## The line wizard (issue #715)

The line tool draws with the wizard: click a depot, where the line starts and
where it ends, and the whole line is proposed. Its way is the one the kind's
vehicles would drive from the first end to the second, and back, which in
one-way streets differ. On each way it calls at the stops that stand near it,
on the side the doors open, and puts a new stop where the gap between two is
too long: the system's `stop_spacing_metres`. Trains call only at stations,
and coaches at terminals and coach stops; the wizard builds none and marks
where one is missing.

On the map the way out is broad and the way back thin; stops that stand are
solid and new ones hollow. Drag a stop to move it, click it to leave it out
(it stays out), Shift-click to add one, and drag the way to take it by another
street. A stop left out on the way out goes on the way back too, unless the
player put the one across the street there. The bracket keys change the vehicles. Another depot clicked runs the
line from there; a depot whose vehicles cannot reach the line, or that is
full, is refused with the reason. Homes within a walk show as with stops
clicked one by one.

The card has a picture and a figure for the stops, the length and minutes of a
round, the vehicles the timetable takes, the price of the new stops and of the
vehicles that are not idle in the fleet, and the riders a weekday whose fares
would pay for it. What each is shows on mouse-over. Enter, or the button,
builds it: one command (`AddBusLineCommand` with its new stops) makes the
stops and the line, or nothing when any of it fails. It is one proposal where
politics decide, and one step for Ctrl+Z ([UI.md](UI.md), "Undo"). It needs
the permission for stops as well as lines when it brings stops.

The other choice beside it draws a line stop by stop, as before; a line asked
of the state is always drawn so. `bus wizard` does the same in the console.

Code: `Core/Transit/LineWizard.cs` (which stops, and the figures; plain .NET),
`Simulation/Transport/TransportEditor.Wizard.cs` and `BusService.Wizard.cs`
(the way, what may stand where, the depot),
`Presentation/Transport/TransportTool.Wizard.cs` (the pointer and the map),
`UI/Hud/LineWizardCard.cs`. Nothing new is saved.

## Suggested bus lines (issue #716)

With the line tool open and no line begun, up to five bus lines are suggested
as broad dashes, each with a number: where many people live and work apart and
no open line takes them. On mouse-over one says the riders a weekday it would
have, the homes that would be newly near a line, the share of its costs the
fares would cover, and its price. A click puts it in the wizard, to change or
to build with Enter. The lightbulb hides them.

- **Who.** Everyone with a job in the city, from home to work. Both ends are
  put in squares of 400 m. Trips under 1.5 km are left out, and so are people
  who work out of town, who leave by coaches and trains, and trips to school
  and the shops.
- **Unserved.** A pair of squares counts when no one open line has a stop
  within a walk of both.
- **Corridors.** The heaviest pair is taken, with those whose ends lie within
  800 m of it and that run within 30 degrees of it, then the next. Under 40
  commuters is no corridor.
- **The line.** The wizard proposes it from the nearest depot that is
  connected and has room; the player can click another. Where no depot can
  run it, there is no suggestion.
- **Riders.** The corridor's commuters within a walk of a stop at both ends,
  by the share who would ride rather than walk, cycle or drive, as in the mode
  choice above, both ways.

The city is read over several frames when the tool opens, and again on another
game day; a line or stop built looks for the corridors again. It changes
nothing in the city and nothing is saved. `bus suggest` lists them in the
console. Code: `Core/Transit/LineSuggestions.cs`,
`Presentation/Transport/TransportTool.Suggestions.cs`.

Not yet: suggestions of other kinds of line than buses, and of stops added to
a line that runs already.

## Catchments while drawing a line (issue #724)

While the line tool has a depot, every stop clicked, and the one under the
cursor, shows how far riders walk to a stop of that kind of line. The walk
is the one the journey planner allows (`TransitModes.WalkReachMetres`, in a
straight line: 500 m to a bus or tram stop, 900 m to a metro station,
1.2 km to a railway station; with the streets' detour, that many seconds on
foot). The kind is the one chosen in the menu, else the depot's usual one.

The walk follows the streets and paths (issue #829). From the street nodes
nearest the stop (within 250 m; a node more than 40 m further than the
nearest is not a start, so a walk does not begin on the far bank of a
river) a shortest-path search runs over the walking graph of the traffic
network, the one the accessibility layers use, and stops when the time is
up. A home is in the catchment when the walk reaches one of its street
nodes (within 100 m of it) with time left to walk straight to the door. So
a house across a river with a far bridge is out, though it is near in a
straight line. The streets walked are drawn under the stops. Where there
is no street near the stop, or near the home, or no network at all, the
straight line stands and the stop shows a ring as before
(`Core/Transit/StopWalks.cs`).

A stop on a deck or in a tunnel (issue #824) is walked from by the walkways at
its own level, not the street under or over it (`StopWalks.From` with the
stop's height; the nodes within 4 m of its height, plus 12 %
of the way), and the route graph links it to the streets the same way, and to
no stop on the ground or on another deck by a straight step.

Homes that no open bus, tram or train line reaches yet, by the same walk,
are dotted, and the hint counts the households within the walk and how
many of them are near no line yet (`StopCatchment`; drawn in
`Presentation/Transport/TransportTool.cs`, dots as the service tool's
reach preview). Each stop's walk is kept for its place and reach, and each
home's street nodes for the home, until the traffic network is built again
(then the walking graph is too); nothing of it is saved.

Not yet: the journey planner and mode choice still measure the walk to a
stop in a straight line; homes already served by monorails, ferries and the
other people movers (they count as not near a line); jobs and visitors; the
same preview when a stop is placed or an open line's stops are edited in
the panel.

## Running a line (buses)

Each bus leaves its depot for the first terminus and serves the round:

1. **At a stop** riders whose leg ends there get off, then those waiting for
   this line in this direction get on, first come first served, up to the
   bus's capacity. The rest stay and wait for the next bus (counted as *left
   behind*).
2. **Dwell** (`DwellModel`, after TCRP Report 165; #1368, #1393): the doors'
   fixed time (opening, closing, kneeling, pulling out) plus the time of the
   busiest door. A door's time is everyone who gets off, then everyone who
   gets on, each at their own seconds, shared by the door's **channels**:
   max(1, floor(clear width ÷ 650 mm)), so a single-leaf door passes one
   person at a time and a double door two (`VehicleSpec.BoardingChannels`;
   `doors` counts doorways a side). Getting off and getting on do not run at
   once: a door of one channel serves them one after the other, a door of
   two or more overlaps a quarter of the shorter stream. The busiest door
   takes a fifth more than an even share on the road, two fifths more on
   rails. Where fares are paid on board (a bus or tram without all-door
   boarding) everyone gets on at the front door, one queue at the driver,
   while the others get off at the rest; with tickets checked off the
   vehicle, or on rails or with four doors or more, every door serves both. Above comfort load boarding takes half as long again.
   **Steps:** each step between the vehicle's floor (`floor_mm`, less its
   kneel) and the platform (180 mm a step, none within 50 mm) adds 0.25 s to
   each person getting on and 0.3 s to each getting off, the same for every
   vehicle (flat until tuned in play, V3). A stop with no platform height of
   its own (every stop today: `StopBoarding.PlatformHeightMm` is null) keeps
   its old answer: a vehicle whose file says `step_free`, and every rail
   vehicle, boards level; others take one step. **Screen doors** add their
   opening and closing time (`psd_dwell` in the platform rules, 6 s) to the
   doors' fixed time. **Timetables** plan each stop for the busiest hour:
   a tenth of the vehicle's comfortable load getting off and on
   (`DwellModel.PlannedSeconds`), and never under the kind's shortest stop
   (bus 8 s, tram 12, metro and light rail 15, commuter 20, main line 30,
   coach, high speed and maglev 60). Dwells are therefore two to three times
   the old figures at busy stops: check headways of busy lines. Not yet:
   fares by medium, luggage and prams, the crowding curve, regional pace and
   wheelchair times at the door (left out of the simplified model); the
   +60 s of assisted boarding (X14) waits for the lines lane to read the
   station's staff state (#1377). At a drawn platform the line passes its
   height and screen-door time in `StopBoarding` (#1392, "Lines at drawn platforms").
3. **At a terminus** a bus rests at least its layover, then leaves only at the
   headway the timetable gives for the current calendar hour. Extra buses
   wait there off-peak; nobody leaves while the line is not running (at
   night on the standard timetable).
4. **Legs** are bus trips in traffic, so buses queue at junctions, use bus
   lanes and take the near-side lane of the next stop (any lane within 30 m:
   a stop beside a two-way street serves both directions). Leg times are
   learnt from the buses and feed the plan and the journey planner.

### Stops and bays

A stop takes as many buses at once as it has **bays** (`StopBerths`,
`BusService.Bays.cs`, #194), from its type's stop bays:

| Stop | Bays | Where the bus stands |
|---|---|---|
| Bus stop (pole), bus stop with a shelter | 1 | at the kerb, in the traffic lane |
| Bus stop with a shelter in a lay-by (`bus.layby`) | 1 | off the carriageway |
| Bus interchange, 3 bays (`bus.interchange`, the `core.europe-transit` model) | 3 | off the carriageway |

- A bus that reaches a stop with every bay taken **waits behind**, doors
  shut, and is let in when a bus leaves: first come first served, then by
  line number and the bus's place in its line, so it replays the same. The
  wait counts in the leg's learnt time, as the dwell does. A bus resting at
  a terminus keeps its bay until it leaves, so a one-bay terminus shared by
  two lines makes the second line's buses queue: give a busy terminus an
  interchange.
- **Kerbside** bays are per side of the street (by the lane the bus stands
  on), so buses the other way have their own. **Off-street** bays (lay-by,
  interchange) are shared by buses from either way; a bus leaving them waits
  `StopBerths.PullOutSeconds` (5 s) for a gap to pull out (re-entry delay,
  TCRP Report 165).
- Lay-bys and interchanges are placed set back a lay-by's width (3.25 m)
  behind the kerb, clear of roads and buildings.
- Buses stand in a row, the first bay at the stop and each further bay a bus
  and 2 m behind; those waiting queue behind the last bay.
- A stop beside tram track (`TransportEditor.BesideTramTrack`, on the street,
  not a lay-by or interchange) is drawn as the `core.europe-transit/tram-stop`
  platform with its shelter, whatever stop type was placed (`TransportView`, #436).
- A vehicle whose line has ended its service for the day (or is suspended) leaves
  its bay once its rest is over, though it stands there until the service starts
  again: the lines that still run use the bay (#1401). It sets off from where it
  stands, without a bay. One that finds no way to its next stop leaves its bay too.
- Only buses and trolleybuses (and coaches) use bays, and trams the berths of a
  drawn stop (#1401); elsewhere trams keep to their
  track and trains to their signal blocks. Stops the game gave no bays for
  (lines built in tests, the coach terminal so far) take any number.
- `bus stats` gives the times buses waited for a bay, the minutes waited,
  and the bus-hours buses stood in the traffic lane (at kerbside bays, or
  queuing). Saved in `transport.runs` (version 2).
- Not yet: traffic does not queue behind a bus standing at a kerbside bay
  (buses at a stop are off the road's trips; the lane stays open), so the
  gain of a lay-by for the cars behind shows only in that statistic. That
  needs a standing obstacle in `TrafficSim`, saved with the traffic. The
  lay-by itself (the paved bay) is not drawn, only the stop set back; buses
  are drawn in the traffic lane. Multimodal hubs (#195) build on the
  interchange.

## Wrecked stops

What a disaster put out of use (`DamageState.Unusable` or worse) among stops,
stations, depots and car parks (#1816, `BusService.Wrecked.cs`,
`TransportSystem.Wrecked.cs`), until its repair is done, not only until the
damage left is small (`DamageRecord.OutOfUse`):

- **A stop or station**: a line whose road or track is whole keeps running and
  passes it by, driving straight to the next stop in use. Those waiting there
  leave (their journeys fail), those aboard for it get off where the vehicle
  leaves from, and the journey planner knows no stop there, so riders take
  others. A terminus is not skipped: the vehicle drives there, nobody gets on
  or off, and it turns round. A leg over passed stops costs its metres and is
  not learnt from.
- **A depot**: no vehicle leaves it; those on the road go on.
- **A car park**: closed, as a flooded one (`ParkingTraffic.RefreshClosures`):
  no car goes in, and those inside stay until it opens.

One notice names the lines, and another says when they are back. What is
shut is not saved: the damage records are (`disasters.damage`), and the lines and
car parks read it from them after a load and at every rebuild. The metres of the
stops a vehicle is passing right now are saved with it (`transport.runs` version 11). Drawn stations
and platforms (#1346), ferries and airports take no damage yet, so they are
never wrecked (#1831).

## A line whose way is cut

A line whose vehicles cannot get from one stop to the next is suspended, and
runs again by itself when the way is open. When its own way goes over a road or
track closed by a disaster's damage (`CutWay`: the shortest way over everything
built uses one; damage elsewhere in the city does not count) the notice says that
it waits for the repair, and where it
can, offers to **split it in two** (#1816; also a button on the line's card,
and `bus split <line>`; `SplitBusLineCommand`):

- `LineSplit.TryPlan` (pure) finds the longest first part from the first stop
  and the longest second part to the last one that each have a depot whose
  vehicles reach every stop and get back: the line's own depot first, then up
  to eleven more of its kind the town may use, in use and with room, nearest
  the line first. Each part has two stops or more; stops between two cuts are
  left out for now. No depot for a part: no split, the line stays suspended.
- Where another of those depots, with room for all its vehicles, reaches every
  stop (only the way to its own depot is cut), nothing is split: the notice and
  the button offer to run the whole line from that depot
  (`LineSplit.WholeFrom`), and it goes back to its own the morning after the way
  is open and there is room.
- A line of fewer than four stops cannot be split, and is told so.
- The first part keeps the number; the second is a new line with the same
  vehicles, operator, timetable, fares, name and colour, and the way out of
  the map if the line had one. Both run there and back. The vehicles are shared
  by the number of stops, at least one each and as many as its depot has room
  for; a concession's contract is shared alike.
- Each morning `TransportEditor.JoinSplitLines` looks whether the whole line's
  way is open again and its depot not wrecked, and makes it one line again, as
  it was, with all the vehicles it had, up to the room in its depot; when the
  player gave a part more or fewer, with those of both. If the player changed
  the stops of a part or closed one meanwhile, the two stay lines of their own.
- Saved in `transport.split-lines`. A state line is the national operator's
  and is not split by the town.

## Where a bus stop may go

A kerb stop (bus, tram, trolleybus and coach stops, `TransportFacilityKind.BusStop`)
may go on a road when two things are true, and only then (issue #824,
`BusStopRules`). Nothing else about the place matters: water below a bridge is
no reason to refuse, however impractical the spot.

1. **Stopping is permitted** on the road. Never where no bus or tram runs (a
   footway, a cycle track, a railway). Else the road preset's own `bus_stops`
   ([MODDING.md](MODDING.md)), else the ruleset's for the road's class
   (`traffic.road_classes`, `bus_stops`, [RULESETS.md](RULESETS.md)); left
   out, everywhere but motorways and their slip roads. The game has no other
   stopping bans yet (the "no stopping" sign is only a model).
2. **Pedestrians can reach it.** The stop's side of the road has a pavement,
   footway or shoulder (never on a motorway), or a separate footway or path
   runs alongside on that side, within 8 m of its edge and 1.5 m of its
   height. An island in a street may be reached from either side. That walkway
   must join walkways that meet the ground on land (within 2 m of it): at
   once for a road on the ground, at a bridge's ends, a tunnel's portals, or
   by a street lift landing at a junction on the way. Tram track on its own
   right of way needs no pavement at ground level (its platform opens onto
   the ground); on a deck it does.

A refusal names the rule failed, or both, at the cursor before the click; the
same checks (`TransportEditor.Check`) refuse commands from scripts, other
players, the console and transit imports. So the Ponte 25 de Abril's upper
deck, a motorway, fails both, from its road preset alone.

**Which road, and how high.** The stop snaps to the road under the cursor by
place and height (`TransportEditor.FindStopRoad`): where roads cross or stack,
the one at the cursor's level. Pointing at a bridge, viaduct or landmark deck
picks the deck under the pointer. A command that gives a height below the
ground (0) means the ground. On a deck or in a tunnel the stop stands at the
road's height; else on the ground. A road that follows the terrain is always
on the ground there, however far its curve runs from it over a hill (#1328); a
tram platform, island or cape leans with the street's slope. Its traffic is drawn on
the ground too (`Lane.OnSurface`, #1329), and a road that joins it in mid-block
meets it on the ground. Buses and trams pull in on the lane at
the stop's level, not on a road below or above it, and riders reach a stop on
a deck or in a tunnel through the walking network at its level, never straight
through the air. A lay-by or interchange needs ground beside the road, so it
is refused on a deck or in a tunnel.

**Older games.** Loading a game saved before this (`transport.facilities`
below version 11) moves each kerb stop left below a deck or above a tunnel to
it when both rules pass there; a notification counts those moved, and those
left where they were, with why. On every load, a stop that stands off the
ground beside a road that follows the terrain goes back onto it (#1328).

A landmark's `[deck-*]` table in its `asset.toml` may set `stopping = true` or
`false` to override the stopping rule of its road preset; the saves keep it
(#868). So a deck whose preset allows stops can forbid them, and one that
forbids them can allow them.

**Walking to a stop or a door on a deck.** People reach a stop on a deck by the
deck's own pavement, which meets the street where the deck meets the ground; the
street under the deck is no way up. A home or door that stands on a deck or in a
tunnel is the same: its door is reached from the walkways at its own level
(`StopWalks.DoorsOf` with the door's height; `ServiceSite.OnDeck`), and only
when none is at its level does the nearest street stand, so the door is never cut
off. The checks in a running game (`Tools/hudrun/checks/bus-stop-rules.hud` and
`bus-stop-service.hud`) ask that a stop on a viaduct is accepted, that the walk
from it comes down to the ground (`expect-deck-walk`), that a bus pulls in at it
and the trip planner gives a ride to it; and that a country lane and a dirt
track, with neither pavement nor shoulder, refuse a stop, saying there is no way
for pedestrians.

Not yet: stopping bans the player sets on a road; a landmark's own stairs or
lifts to a deck as walkways (only walkways and street lifts count); the trip
planner's start and end points, which still join the nearest walkway whatever
its height.

## Trams and trolleybuses

Tram and trolleybus lines are bus lines whose vehicle runs on electricity
from overhead wire: the same rounds, timetables, riders, fares and
operators, run by the same service (`BusService`). The line's vehicle decides
its mode (`bus vehicle <line> <type>`); a line from a tram depot runs trams,
a line from a bus depot buses or trolleybuses.

| Vehicle | Type id | Gauge | Steepest | Wire | Battery |
| --- | --- | --- | --- | --- | --- |
| Low-floor tram | `tram.lowfloor` | 1435 mm | 8 % | needs it | none |
| Heritage tram | `tram.heritage` | 1435 mm | 9 % | needs it | none |
| Hill tram, metre gauge | `tram.hill` | 1000 mm | 13.5 % | needs it | none |
| Heritage streetcar | `tram.streetcar` | 1435 mm | 7 % | needs it | none |
| Trolleybus | `trolleybus.standard` | | 16 % | uses it | 20 km (dual-mode) |

Every number comes from the vehicle's asset (docs/ASSETS.md, "Vehicles"):
`gauge_mm`, `max_gradient_pct`, the `overhead_wire` energy source and, for a
dual-mode trolleybus, the battery's `secondary_range_km`.

**Track and wires.** Road supplements lay them (`road tram on`, `road
trolleybus on`, or the *Street with tram* and *Avenue with trolleybus*
presets). Tram track becomes lanes only trams use (`LaneKind.Tram`, travel
mode `Tram`) that join only other track at junctions, so trams queue,
signal and give way with the rest of the traffic but never leave the rails.
Tram track carries its contact wire; trolleybus wires cover every vehicle
lane of their road (the poles reach across the carriageway).

**The trolleybus wire network.** Wires join up at junctions
(`Core/Transit/TrolleyWires.cs`, drawn by
`Presentation/Roads/OverheadWirePresenter.cs`). Every way from a wired street
into another wired street gets its own pair of wires through the junction:
the same ways trolleybuses route by, since a turn between two wired lanes is
under the wire (no U-turns: a trolleybus turns round a block or on a turning
loop). Where one approach's wires split for several exits a turnout (the
switch that steers the poles) hangs a little into the junction, one fewer
than the ways out; where several meet on one exit a merge; where two pairs
cross, a crossing piece. Where a wired street meets streets without wires,
the wires coming in end at an insulated terminal (a dual-mode trolleybus
lowers its poles there) and the wires going out start with a pole funnel,
the pole switch whose splayed wires guide the poles back up. A junction of
two wired streets just carries the wires across.

**Gauge.** A road's track is standard gauge (1435 mm) unless the road says
otherwise (`road gauge metre` or `road gauge <mm>` before building or
upgrading it; saved with the road). A tram only uses track of its own
gauge, or of its family (#1151: 1520 and 1524 mm, 1668 and 1672 mm, 1432,
1435 and 1445 mm, as the ruleset's `gauge_families` say): the metre-gauge hill
tram cannot run on standard track, nor a standard tram on metre track. Trains
match gauges the same way, and track of one gauge runs on into its family's. A line whose stops have no track of the
right gauge beside them does not run.

**Gauge numbers** (#1307). A gauge is kept in real millimetres everywhere: in
memory, saves, road preset and vehicle files, rules, the console and
multiplayer. Standard gauge is 1435. 0 is the single central guide rail, which
has no gauge (`CentralRail.GaugeMm`). Where none is given (a road with no track,
a file without the key, a railway kind's or a deck's own gauge, a road vehicle)
code has `TrackGauges.Unset`, never 0: ask `TrackGauges.IsSet`, and
`TrackGauges.OrStandard` (or `Traction.TrackGauge`, `RoadSupplements.TramGaugeMm`)
for the track's width. `CrossSection.TrackGaugeMm` gives 1435 for track not yet
given a gauge, and unset for a road with no track. Structs (`NetLane`,
`RoadCrossSectionInfo`, `DeckChoice`) keep it packed, so one that starts as
zeros is unset and not a guide rail. A second gauge (dual-gauge track,
variable-gauge trains) stays 0 for none. Before #1307, 0 was standard gauge and
1 the guide rail: older saves are converted when they load (SAVES.md,
`core.junctions` version 14).

**Slopes.** Each lane knows its steepest slope over 20 m; a tram only uses
track it can climb (or brake down). The hill tram is the one for old-town
streets steeper than 8 %. A line refused for a street too steep is told so
(#1339): the refusal names the slope and what the line's trams climb, and a
vehicle on sale that climbs it (of another track gauge only when none of the
line's own does, and it says which), and the stretch is red on the map for
45 seconds. A running line that a rebuilt street or a changed vehicle type
cuts says the same on its card, which goes to the street and offers a vehicle
that gets through; its stretch stays red while the card or the lines overlay
is open. After loading a city, the lines that cannot climb their way any more
are named in one notice. How it is found: the leg is routed again with slopes
ignored, and what the type does not climb on that way is the reason
(`Core/Transit/SteepStreets.cs`, `Simulation/Transport/SteepWays.cs`,
`BusService.BlockingGrade`). Track that came with a mapped city is always
climbed (#1319).

**Trams and their side.** Trams keep to the tram side of the game's
traffic sides (right by default), or to their street's own where it has one
("Sides by place" in [ROADS.md](ROADS.md), #1729). Where it differs from the
road side, each
track of a street carries the other direction.

**A line through streets of both sides** (#1729). On one map some streets may
keep right and others left. A line that passes from one to the other has
stops on its right and then on its left, so it needs vehicles with doors on both
sides (`VehicleSpec.DoorSides`; most trams have them, a bus only when its
file says `door_sides = "both"`). Others are not offered to it, with the
reason "This line has stops on both sides of the vehicle: it needs doors on
both sides." (`TransportEditor.DoorsRefusal`). A line all in streets of one side
takes any vehicle and draws the version built for that side (`-lh`). A line that runs
already when the driving-side brush turns part of its way keeps running with its
vehicles, and one notice says what they need. Bays off the street
(a lay-by, an interchange) and railway platforms do not count: trains have
doors on both sides.

**Stops of a street that is turned** (#1729; `TransportEditor.StopsOfStreets`,
`StreetStopPlan.Turned`). A stop goes to the other kerb with the traffic it
serves, as every stop in Sweden did in 1967: the same stop, with its name, its
lines, its drawing and the people waiting there, and vehicles still come by
it going the way they did. A tram stop goes with the trams, any other
with the road. A drawn stop with no place in the street as laid out now is a
plain stop again. Bays off the street stay; the lines find anew from which side
they call there (#1321). The stops of a roundabout's ring stay at its outer kerb.

**Trolleybuses off the wire.** A trolleybus keeps to wired lanes. Where its
stop or the way to it has no wire (or the wires are dead), a dual-mode
trolleybus goes on its battery as long as the charge lasts the leg: it
spends a metre of range per metre off the wire and gets back half a metre
per metre under it (in-motion charging); it is full again at the depot. A
leg the battery cannot cover waits and tries again (`bus` counts these).

**Power.** Each tram or trolleybus depot is a traction substation: it feeds
its lines' wires from the medium- or low-voltage network within 150 m of
the depot (`TractionPower`). It draws at least 20 kW, plus each vehicle out
at its wire energy per km times 18 km/h (63 kW a low-floor tram, 32 kW a
trolleybus), and in a shortage it is shed after homes and shops. While a
depot has no power its trams stand where they are and its trolleybuses run
on their batteries. A line whose vehicles stand (trams, and trolleybuses
without a battery) says so on its chip and its card, with the cause
(not connected, too little electricity, tripped) on mouse-over and buttons
to the depot and to the tools for a medium-voltage line or cable. Once it has
stood for three checks (about 15 seconds) one notice names every line found so,
with a way to the power lines; it comes again only after the line has had power
for about five minutes (`Core/Transit/LineFeeds.cs`, #1338). What was told is not saved, so a
loaded city whose lines stand tells it once more.

**Third rail on the grid** (#1373). A metro or train on a third rail loads the
city's grid like a wire: its depot draws its energy per km times 18 km/h for
each vehicle out (`TransitVehicleType.DrawsFromGrid`, `Traction.LineWatts`), so a
line of 4-car metro trains out is about 200 kW more. In a new game a
third-rail line stands without a feed, as a tram does (`Traction.StandsWithoutFeed`);
in a game saved before this (`transport.runs` older than version 7: its metros
had no substation to lose) it keeps running. Either way a depot still not
connected after a few checks gets one warning, "Line N has no power feed", until
a power line reaches it; the marker is saved in `transport.runs` version 7. Railways of the state or region draw on the national grid, as
before, not the city's. Not yet (#1379): the load follows each line's real
average speed instead of 18 km/h; shunters are charged by the hour as well as
the kilometre; hotel load, climate and regeneration.

**Energy per car** (#1373). `primary_per_km` is one car's in every vehicle
file, as its price and maintenance are, and a train adds its cars up
(docs/ASSETS.md, "Vehicles"). The cost a km is maintenance plus energy at the
ruleset's prices (`road_costs.energy`, docs/RULESETS.md), read when it is
shown or charged, so a ruleset's prices reach vehicles made before it.

**Depots.** A tram depot (`tram.depot`, 12 trams, or `tram.depot.small`, 4
trams, with a smaller yard and a lower price a tram, about 1 million, for a first line) must have its gate on a
street with tram track; tram stops are the ordinary bus stops, beside
tram track. Trolleybuses use bus depots and stops. A town starts with a bus
garage (`bus.garage`, 10 buses, about 0.6 million) beside the 40-bus depot
(`bus.depot`): both are in the Buses tab, the garage first, and a line runs from
either. Who builds tram depots is
the ruleset's `rail.tram` network owner; their cost is
`transport_facilities.tram_depot` (docs/RULESETS.md).

**Island stops.** A stop placed over a street's tram track (or within a
platform's width of it) goes on an island in the street instead of the
pavement, facing the track (`TransportEditor.SnapStop`, `TramStops.Island`):
on the median between the two tracks when the street has one at least 2 m
wide (a central platform both directions use), otherwise on a 2.5 m
platform beside the outer track on the side pointed at, between the track
and the traffic lane. A stop is on an island when it stands inside the
street's width; nothing else marks it, so saves are unchanged. Only trams
call there: a new bus line through an island stop is refused (as a new
tram line through a stop away from track is).

**Forms of tram stop (#1262).** On a street with tram track the stop tool
picks the stop's form from where the cursor is across the street, and a
placed stop's form is read back the same way from where it stands
(`TramStops.Layout`, `TransportEditor.StopLayout`): every form's own place
reads back as that form, so nothing more is saved and stops placed before
keep working.

| Cursor | Form | Who calls | Traffic |
|---|---|---|---|
| On the pavement, traffic lanes between it and the track | **Kerbside stop**: the tram stops at its track, people cross the lanes between | trams and buses | the lanes between wait behind the tram while its doors are open |
| On the pavement, nothing that drives between (track on its own right of way, a buffer) | plain stop at the kerb | trams and buses | - |
| Over the traffic lanes beyond an island's width of the track, or anywhere beside the track where an island would leave less than a 2.75 m lane | **Boarding cape**: the pavement raised and brought out to the track, taking the lanes between | trams only | the lanes it takes run over the track past it, and wait behind the tram, or the bus where buses call too (#1611), until it sets off (#1286) |
| Within 2.5 m of the outer track | **Side island**, part of the street's layout: it takes the buffer beside the track, then narrows the next lane (none below 2.75 m), or takes it whole and the lane beyond carries on | trams only | - |
| Between two tracks with nothing that drives between them | **Central platform**: on the median when it is at least 2 m wide; else 3 m wide with the tracks spread 1.5 m round it, taking the buffers and narrowing the lanes beside them (each no narrower than 2.75 m) | trams only | - |

On the tram avenue (`core.tram-avenue`) every form fits: the central
platform spreads the two tracks, taking the 0.6 m buffers and 0.9 m from
the two lanes each side (3.25 m to 2.75 and 2.85 m); a side island takes the
buffer and the inner lane; a cape both lanes. On the street with tram
(`core.tram-street`, one lane each side) there is no room for an island or
a central platform: pointing there makes a cape.

Who calls: a bus line through a cape (*"Only trams call at a boarding cape:
it stands where buses would drive."*), an island or a central platform is
refused; trams call at every form.

Traffic at kerbside stops and capes: while a tram stands at one with its
doors open (from when it pulls in for its dwell; at a cape until it sets off, #1286), each lane that waits is
held in the traffic 2 m behind the tram's tail (`TrafficSim.SetStopHold`,
set every tick by `BusService.Kerbside.cs` from the trams standing; saved
as `traffic.holds` and kept over road edits, so the first step after a load
or a join runs as in the game that kept running, #1289). A held place counts as a stopped vehicle in car
following, as a stop line does: road vehicles on the lane, or coming to it
within two steps, stop short of it and go on when the doors shut. Those
vehicles are left to the managed step (the Burst car table knows nothing of
holds), on every machine alike. Vehicles moved by events, on lanes away
from every player's view, wait too (#1287): on a held lane their free run
ends at the held place, and starts again from there when the lane is let
go, so they lose the same wait as in view; those past the place already run
on.

At a cape buses call at too (#1558) the lanes are held in the same way behind a
bus (#1611), for as long as it stands there; with several vehicles standing one
behind the other, behind the last of them, until it too has gone. The bus is in
the cars' own lane, so when it sets off it goes back into it ahead of those
waiting behind it: it needs no more room than it stands on, and one of them that
has already asked for its turn at the junction asks again from behind it
(`TrafficSim.SetsOffFromCape`). At other stops a bus holds nobody.

A bus or tram that calls at the cape does not wait there while the stop has room
for it behind them: it passes the held place, draws up behind the last one standing and opens its
doors ("One row of berths" below).

Drawn: the kerbside stop as its own model on the pavement (shelter, totem,
a sign for the traffic and the yellow kerb line,
`core.europe-transit/tram-stop-kerbside`); the cape as its raised slab
(`tram-stop-cape`, made 1 m deep and stretched across to the track) with the
kerbside stop's furniture on it; the central platform as
`tram-stop-central`; side islands and stops at the kerb of track on its own
as the tram stop platform (`tram-stop`). A form whose model has not loaded
is drawn as `tram-stop`.

**The street round its stops (#1286).** The street's lanes are built round the
stops standing in it (`Core/Transit/TramStopShape.cs`, worked out from the
street and where the stops stand; nothing is saved):

- *Cape*: before it the car and bus lanes it takes merge onto the tram track
  beside it, and after it they go back to their own places. Bicycles keep to
  their lane, over the cape. No car drives through it.
- *Side island*: the lanes narrow as the table says; where the nearest is
  taken whole, its cars merge onto the next lane going their way.
- *Central platform*: the tracks, and the trams, spread round it and the lanes
  beside them narrow.

The lanes move over tapers as long as the bend needs (40 m radius for cars,
60 m for trams) and are back in place before the junctions and turn pockets,
so turns, lane numbers and saves are those of the street without the stop. On a
street too short for that they move past less of the platform, and not at all
where no room is left (then the cars still go through the cape while no tram
is there). Where two stops would move the same lanes, the one made first does;
two capes alike one after the other make one long one.

*Where the track does not carry cars* there is no cape: grass, ballast, gravel
or earth under the rails, single track used both ways, or trams keeping to the
other side than the traffic. Cars cannot drive on the first, and would meet the
tram head on in the others. The stop tool makes an island there where one fits,
else a kerbside stop, for which nobody leaves the lanes
(`TramStops.CarriesTraffic`); a cape on track repaved with grass becomes one too.

Lanes on one path share the road (`SharedStretch`,
`TrafficSim.SharedStretches.cs`): their vehicles go one behind the other, and
at its start a tram about to arrive goes first, else the nearer, so two streams
zip together. Nobody changes lanes there. Vehicles in shared stretches, and
coming to them, are left to the managed step as held ones are; those moved by
events, out of every view, keep to their own lane's queue and only wait behind
the standing tram or bus. At a cape the lanes are held until it sets off, for at
most two minutes after its doors shut, so one laying over there does not close
the street.

The lanes are built again when such a stop is placed, moved, removed, loaded or
undone (`TransportEditor.StreetStopStamp`), not for stops on the pavement, and
the street is drawn from the same shape (`RoadMeshBuilder.Stops.cs`).

**A stop for each way (#1321).** The player names one stop of a pair. On a bus
or tram line there and back, the vehicles call each way at the stop on their
own side of the street where there are two, and at the one stop where there is
one. Nothing is built by itself.

- *Which stop is across the street* (`Core/Transit/OppositeStops.cs`): one that
  faces back across the same street (or the other roadway of a divided one, up
  to a 15 m strip between), at its level (within 4 m), at most
  `way_back_stop_m` (100 m) further along either way. Stop pairs are staggered
  some 30 m each side of a junction or a crossing; 100 m takes in that and the
  crossing, and stays under half the 250 to 400 m between stops, so it is never
  the next stop's. The nearest wins, and one stop serves as the other side of
  one stop only. A stop the line names itself is nobody's other side: the player
  has said how both sides are served. Trams take one beside tram track, buses
  one they call at (not a tram's island or cape).
- *Which of the two is on the way out* (`Simulation/Transport/CallSides.cs`):
  the one the line's vehicles come to first by the ways they take, whichever of
  them was named.
- *Which side*: a vehicle calls from the lanes or the track beside the platform.
  From across the street only where its stop has no pair on the way that is not
  its own, where no way leads to its side, or where going round to it costs more
  than `own_side_detour_seconds` (120 s). Loops keep to the stop's side by the
  same rule. A central platform has both tracks beside it and serves both ways
  by itself; bays off the street are entered from either way.
- *The ends*: at the far end the vehicle sets down at its stop, goes over to the
  one for the way back (a double-ended tram changes ends where that is the way,
  from any track beside the stop), rests there and takes people on. Where that is
  more than `own_side_detour_seconds`, one stop serves both ways. Lines with
  battery buses keep one stop at each end: their charger stands there.
- When the vehicles cannot run it so, the line runs as before, at the stops
  named, from whichever side they come to.

**A stop keeps to its kind of track (#1345).** Trams call at a street stop on
the tram track it was put beside, not on a railway (or light rail of its own)
that also runs within a stop's reach of it (30 m), even where that is nearer;
only where there is no tram track in reach do they use what is there. Nothing
is saved for it: a street stop for trams always stands beside tram track. A
line of an older game that can only run by calling on the railway there still
does (`BusLineInput.EitherTrack`, set when the lines are built); a new one is
refused. Drawn stations have their platforms' own tracks.

The stops found are worked out whenever the lines are built and are not saved:
a stop built across the street later is used at once, one pulled down is done
without, and a line saved before this picks up its pairs when it loads (the
player built them; two behaviours side by side, by a line's age, would be
harder to read). Vehicles, riders, people waiting and learnt leg times move to
the new places of the round (`CallSides.MapRound`), so nobody is set down.
Passengers see the round as it is run: each stop boards only its way, and
journeys walk between the two stops of a pair as between any two near stops.

*Shown*: with the lines on the map, the other stop of a pair is a smaller ring
with a two-way arrow; the line's panel has the same arrow beside a stop that has
one, which shows it. The inspector of either stop lists the line, its
departures and changes.

*Imported lines*: `TransportEditor.SetLineReturnStops(em, number, points,
radius)` gives a line its own stops for the way back, in calling order from the
far end to the first stop (`BusLineReturnStop`, saved). Call it last: changing
the line's stops (`SetLineStops`) drops them again. While its vehicles cannot
run them the line finds its own.

**Round a platform (#1322).**

- *Length*: a platform in the street (island, cape, central) is as long as the
  longest tram that calls there, of any line and of the types a line mixes, on
  the way out or back, in steps of 5 m (`TramStops.PlatformLength`). Never under
  30 m, the length of the models and of a stop no line has yet, nor over 80 m
  (two 40 m trams coupled), nor longer than its street has room for: 15 m stay
  clear before the junction at either side of it. The last doors of a longer tram
  then stop short of it. Changing a line's trams builds the street and the
  platform again. A cape's slab is drawn at its length; an island and a central
  platform keep their model in the middle of the same raised paving
  (`TransportView.DrawLonger`). A platform leans with the street over its length.
- *Where trams stand*: centred on the stop, as trains on a station, at stops on
  the pavement as well (`BusService.CentreOnPlatforms`).
- *Speed*: the bends off a lane's line and back onto it have the speed of their
  radius (`TramStopShape.Tapers`, put in `Lane.Curves`). Trams go by the rule for
  curves (#1308), some 23 km/h round a full taper; cars and buses by a push of
  2 m/s², some 32 km/h, and never under 15 km/h where a short street leaves a short
  taper. They brake before it and are up to speed again beside the platform
  (`TrafficSim.Tapers.cs`). Bicycles and route choice do not count it.
- *Parking*: no bays along a cape, nor beside its tapers once the traffic is 1 m
  away from its lane; nor where an island or a platform leaves the parking strip
  narrower than 1.8 m (`TramStopShape.NoParking`).
- *Wires*: the contact wires, a trolleybus's too, run over the lanes as they
  bend, with supports where the tracks start to spread and where they are clear
  of the platform, the arms reaching them there. None stands on a platform up to
  40 m long; on a longer one two do, away from the shelter
  (`ContactWireLine.AroundStops`).

**Termini.** Tram track that ends at a junction where the street goes on
without it ends in a turning loop (a U-turn from the arriving track onto
the leaving one, `LaneNetworkBuilder`); at a dead end the tram turns there
as before. Trams are double-ended unless their asset says `cabs = 1`
(docs/ASSETS.md). At a terminus a double-ended tram changes ends at the
crossover and leaves on the other track when only that way goes on, or when
it is quicker by more than the minute the driver takes to change cabs
(`TramStops.ChangesEnds`); otherwise, and always for a single-ended tram,
it drives on round the loop. Elsewhere on the line a tram never reverses.

## Tram figures and the Lisbon corner fixture (#1257)

Plan #1256 brings trams nearer to real networks: tight street corners
(#1258), tram signals (#1259), gauges (#1260), guided trams on a central
rail (#1261), stops (#1262), network forms (#1263) and assets (#1264).
These are the figures and the fixed case that work is measured against.

**The Lisbon corner.** At R. Vítor Cordon and R. dos Duques de Bragança,
900 mm track under 600 V wire runs down a steep street on setts and turns
90° into a narrow one. The curve begins back up the street and sweeps across
the carriageway. `Assets/OpenSquare/Tests/EditMode/Fixtures/lisbon-vitor-cordon.osm`
is OpenStreetMap there (streets and working tram track with a node within
150 m of the corner; (c) OpenStreetMap contributors, ODbL 1.0), cut from the
Geofabrik Portugal extract of 13 Dec 2026 by `Tools/fixtures/osm_corner.py`.
`TramCornerFixtureTests` (Unity-free) and `TramCornerSectionTests` (edit
mode) say what is there and what the city import makes of it today:

- OSM draws the turn as a quarter circle whose tightest stretch is about
  10.5 m: below the 25 m light rail may curve on the open line and the 18 m
  of depot track (`RailRules`), so none that tight
  could be built then. It is now the figure for tram track under 1000 mm (#1276).
- The two tram ways (one a direction) do not keep within 4 m of one street,
  so they are not folded into the streets: they are laid as 900 mm, 600 V
  tram track of their own (#1120, #1327), over the streets, and the streets get no
  tram option.
- The corner is a crossroads. Both tram ways pass through the streets' node,
  so one node joins four street arms and four track arms.
- The import keeps only the ends of each track piece there, so OSM's curve
  is lost: the track reaches the node heading one way and leaves heading
  another, a kink of about 70°, and the turn is left to the junction
  (`LaneNetworkBuilder`, at most `RailBends.TramMaxTurnDegrees`).
- Where a tram way does run along a street it is folded into it. Until #1260
  the street got standard-gauge track whatever the way's gauge; now it takes
  the way's gauge (see "Tram gauges and what they allow" below).

In a game, `-osrealmap 38.70796,-9.14205,800,800,vitor-cordon
-osrealmaplayers streets -osimportcity` imports the place. The junction test
grid's `tramcorners` kinds (ROADS.md, "The junction test grid") build tram
corners of every angle, on tilted ground too, and report each tram turn's
radius (`tram_r`).

**Tightest curves.** A tram's tightest curve depends on the vehicle: its
overhangs and the distance between its bogies (UK and Irish tram guidance
give no figure for that reason). Published figures:

| Vehicle or network | Tightest curve | Source |
|---|---|---|
| Translohr, every length (central guide rail) | 10.5 m | NTL 2013 comparison; Alstom Translohr brochure |
| Zürich network, 1000 mm | 14.5 m | VBZ network access conditions (2024) |
| Bombardier Flexity 2, De Lijn, 1000 mm | 16 m / 18 m | Bombardier data sheet (2014) |
| Siemens Avenio (The Hague); Alstom Citadis X05 | 25 m (Citadis 18 m in depots) | Siemens and Alstom data sheets |
| Stadler Variobahn (Croydon) | 25 m | Stadler spec sheet (TfL FOI) |
| Melbourne new track (Yarra Trams standard) | 25 m | Yarra Trams CE-019-ST-0006 (2023) |
| Lisbon Metro's Linha Violeta light rail (tender) | 50 m; 15 to 25 m by exception | Metropolitano de Lisboa, tender annex X |
| Lisbon's trams (two-axle, articulated) | not published | 900 mm was chosen for tighter curves than standard gauge allowed |

The two-axle Lisbon tram is 8.385 m long and 2.378 m wide on a 1.981 m
wheelbase. On a curve its outer corners swing out about 0.61 m beyond its
side at 12 m radius, 0.50 m at 15 m, 0.39 m at 20 m and 0.31 m at 25 m,
reckoned as a rigid body on a circle (not a published figure).

**Steepest grades.** Calçada de São Francisco, Lisbon (28E): 13.8 %, the
steepest adhesion railway (Guinness World Records). Others: Linz
Pöstlingbergbahn 11.6 %, Sheffield 10 %, Stuttgart's U15 8.5 %, Portland
8.75 %. Île-de-France Mobilités' rule of thumb: up to 6 % is easy, 6 to 8 %
needs care, 8 to 10 % allows no stops or switches, above 10 % is not
acceptable for a new line. Vehicle ratings: Avenio 8 %, Flexity 2 6.2 %,
Translohr 13 %. The game's hill tram climbs 13.5 % and a low-floor tram 8 %.

**Translohr** (#1261): 2.20 m wide; STE3 25 m (Paris T5, Padua), STE4 32 m
(Clermont-Ferrand, Venice-Mestre), STE5 39 m (Medellín), STE6 46 m (Paris
T6). Rubber tyres on the road, and a single central rail 8 cm high set in a
concrete slab, clamped by pairs of steel guide wheels at 45° on every axle,
so the vehicle never leaves it. A double track takes 5.41 m against 6.50 m
for a tram on rails. 750 V DC overhead.

**Tram gauges in use besides 1435 mm** (#1260): 900 mm (Lisbon, Linz);
914 mm (Sóller); 950 mm (Cagliari, Sassari); 1000 mm (Basel, Zürich, Bern,
Geneva, Antwerp, Ghent, Helsinki, Bilbao, Lille and many more); 1009 mm
(Sofia); 1067 mm (Hong Kong, Tallinn, Sapporo, Okayama and other Japanese
cities); 1100 mm (Braunschweig); 1372 mm (Hakodate, Tokyo's Arakawa and
Setagaya lines); 1445 mm (Milan, Turin, Rome); 1450 mm (Dresden); 1458 mm
(Leipzig); 1495 mm (Toronto); 1520/1524 mm (Russia, Ukraine, Belarus, the
Baltic states, Central Asia); 1581 mm (Philadelphia); 1588 mm (Pittsburgh,
New Orleans); 1668 mm (the Cádiz Bay tram-train). Helsinki's trams are
1000 mm (its metro is 1524 mm).

Sources, besides those in the table: Guinness World Records, "Steepest
railway gradient (adhesion)"; Île-de-France Mobilités, "Un tramway peut
ponctuellement franchir des pentes"; Wikipedia, "List of steepest gradients
on adhesion railways" and "List of tram systems by gauge and
electrification" (with the sources they cite); trampicturebook.de, Lisbon
Remodelados.

## Tram gauges and what they allow (#1260)

**Gauges.** Tram (light-rail) track is offered in 900, 950, 1000, 1067, 1435,
1445 (Milan, Turin, Rome), 1450 (Dresden), 1458 (Leipzig), 1495 (Toronto), 1520 and 1524 (Russia, Ukraine,
Belarus, the Baltic states, Central Asia), 1581 (Philadelphia), 1588 (Pittsburgh, New Orleans) and
1668 mm: `RailRules.Default`'s light-rail `OtherGauges`, so the gauge menu of
a street with tram track (`RailPicker.TramGauges`) lists them, narrowest first.
Helsinki's trams are 1000 mm, not 1524. Rulesets
set a kind's gauges with `other_gauges` (RULESETS.md); left out, the default
applies. A `railway=tram` way's `gauge=*` (600 to 1700 mm) is read on import
and laid as track of that gauge (`OsmRail`): an offered gauge as it is, one the
rules do not offer as the offered gauge of its family if it has one (a 1445 mm
metro still as standard gauge), else as it is.
Every gauge has presets, with its name or width in the preset id
(`core.rail.light-rail-double-overhead-750v-dc-1445mm`, `...-russian`).

**Trams that share track** (#1151 applied to trams). A tram runs on track of its
own gauge or of a gauge in its family (`gauge_families`): 1520 and 1524 mm,
and standard gauge with 1432 and 1445 mm. 1581 mm (Philadelphia) and 1588 mm
(Pittsburgh, New Orleans) share the name Pennsylvania trolley gauge, but no
source was found for trams running on both, so since #1276 they are no family.
They, 1495 mm (Toronto), 900 and 1000 mm are their own: a standard-gauge tram does not run
on them.

**Trams built to another gauge** (#1277). 950, 1450 and 1458 mm are gauges of
their own: they are in no family, since no source was found for trams running
through between those networks and others. What runs there is another build of a
tram in the catalogue, as makers build their standard trams to the gauge of the
network that orders them (Bombardier's Flexity Outlook at 1495 mm for Toronto,
Stadler's Tramlink at 1445 mm for Milan). `TramGaugeRules.BuiltTo` gives the
pairs, which are the game's judgement: a tram of standard gauge or its family is
also offered at 1450, 1458, 1495, 1581 and 1588 mm, and a metre-gauge tram at
950 mm, where the rules lay tram track of that gauge. Its id is the tram's with
the gauge (`tram.lowfloor@1450`), it costs the same, and it runs on no track of
the gauge it was first made for. 950 mm is also a railway gauge (Sardinia, the
Circumetnea round Etna): it is named in the rules, so an imported line keeps its
preset on any map, and core.rules offers it to main and commuter lines in Italy.
Until #1277 only trains were built to other gauges: trams on street track now
are too, also at 1520 and 1524 mm (new bogies, #1151).

**Other vehicles for a line on its own gauge** (#1315). The vehicle cards, the
mixed fleet, the renewal rules and `bus vehicles <line>` offer each model as
built to the line's gauge (`TransitVehicleCatalog.ChoicesForLine`): itself where
its gauge works on the line's track, else its build to that gauge
(`tram.heritage@1450`). A tram never built to the gauge is left out, and so are
trains on a tram line and trams on a train line, which were always refused. A
model asked for by its plain id (`SetLineService`, the console) is built to the
line's gauge, or to the first other gauge it can run the line at, as a new
line's vehicles are; an id with a gauge in it is taken as it is.

**Track given another gauge** (#1314). Dragging the same street or track type
over existing track with another gauge chosen rebuilds it, also when only a
railway's second gauge differs. The price is that of track laid anew: a street
pays its tram track in full and its paving opened up (15 % of it, as for
changed lanes), a railway the whole track with its wiring
(`RoadCosts.Upgrade`). It takes roadworks over the width of the tracks. Track of
another gauge is a run of its own, and a lane draft open in the road's card
takes the new gauge instead of putting the old one back.

**Folded streets.** A tram way that runs along a street is folded into it
(`FoldStreetTrams`, `MarkTrams`), and the street's tram track takes the way's
gauge: `OsmStreetProfile.TramGaugeMm`, then `CrossSection.TrackGaugeMm` through
`WithTrackGauge`. Where tram ways of
several gauges run along one street, its gauge is the commonest by length of
tram way, the lower gauge on a tie. A way with no `gauge` tag is standard gauge.

**Streets with tram track of their own** (#1275). A street tagged as having
tram track itself (`railway=tram` or `embedded_rails=tram` on the street's own
way) takes the `gauge` tag on that way, as `OsmRail.TaggedTramGauge` reads it:
the first value where there are two, standard gauge where there is none. Where
a tram way folded into such a street has a `gauge` tag too, the tram way's own
tag wins: it describes the track, the street's way the whole street. A folded
tram way with no `gauge` tag says nothing here, and the street's stands.

**What a gauge allows.** Tram track of a gauge may turn as tight and climb as
steep as its networks do, from the figures below and those in "Tram figures
and the Lisbon corner fixture"
(`TramGaugeRules`, Unity-free; `RailRules.MinCurveRadius`, `ServiceMinRadius` and
`MaxGradeOf` use it for light rail):

| Tram gauge | Tightest curve on the open line | Steepest grade |
|---|---|---|
| 1435 mm (and 1432, 1458, 1668) | the rules' (light rail: 25 m) | the rules' (6 %) |
| 1445 mm | 17 m (Milan's Tramlink) | not found: the rules' |
| 1450 mm | not found: the rules' | 8 % (Dresden's NGT DX DD) |
| 1495 mm | 11 m (Toronto) | 8 % (Toronto) |
| 1520 and 1524 mm | 20 m (Russia's SP 98, cramped conditions) | 9 % (SP 98) |
| 1581 mm | 10.8 m (Philadelphia) | not found: the rules' |
| 1588 mm | 12.2 m (New Orleans, 40 ft) | 10 % (Pittsburgh) |
| 1000 mm up to 1431 mm | 14.5 m (Zürich, 1000 mm) | 10 % (Île-de-France Mobilités' limit for a new line) |
| under 1000 mm (900 Lisbon and Linz, 914 Sóller) | 10.5 m (Lisbon's corner of R. Vítor Cordon, measured on OpenStreetMap) | up to 914 mm: 13.8 % (Lisbon, 28E) |

Where a ruleset sets a tighter curve or a steeper grade than the figure, its
own stays. Gauges of other trams (1009, 1100, 1372 mm and so on) are read from
OSM and laid as they are; they have no figures of their own and take the rules'
or the narrow-gauge row by their width.

**Sources of these figures** (#1276, read 19 Dec 2026):

- **1445 mm:** Stadler, "Tramlink, ATM Milano" data sheet (2025): gauge
  1445 mm, smallest curve 17 m. That is what the vehicle takes, not a limit of
  the network. No steepest grade was found for Milan, Turin or Rome.
- **1450 mm:** Dresdner Verkehrsbetriebe, brochure on the NGT DX DD: steepest
  grade the tram climbs, 80 ‰. No smallest curve was found, and neither
  figure for Leipzig (1458 mm).
- **1495 mm and 1581 mm:** Graebner, Jackson and Lovejoy, "Trackway
  Infrastructure Guidelines for Light Rail Circulator Systems" (2007, on
  nacto.org), smallest track curves of existing networks: Toronto 11 m,
  Philadelphia 10.8 m. Railway Age, "TTC Flexity Order Completed–Finally":
  Toronto's cars are built for grades up to 8 %.
- **1520 and 1524 mm:** Russia's code SP 98.13330.2018, "Tram and trolleybus
  lines" (meganorm.ru): trams are 1524 mm, 1520 mm allowed; curves on the line
  50 m, 20 m in cramped conditions (table 2); grades up to 90 ‰ (5.12), less on
  curves by 500/R ‰ (5.13), which the game does not apply.
- **1588 mm:** New Orleans RTA, "Streetcar Modernization Study, Existing
  Conditions" (2026): smallest curve its three fleets run on, 40 ft (12.2 m).
  Pittsburgh's closed Brown Line through Allentown had the steepest grade of
  its light rail, about 10 % (pittsburghtransit.org; Wikipedia).
- **Under 1000 mm:** no published limit was found for Lisbon, Linz or Sóller.
  The 10.5 m is the tightest stretch of the corner in "Tram figures and the
  Lisbon corner fixture", as OpenStreetMap draws it: a measurement of a map,
  not a survey. It replaces an estimate of 12 m. Sassari's 950 mm line is
  listed with 40 m (Wikipedia), which says nothing of what the gauge allows.

These are the tightest and steepest found on a network or in a vehicle's data,
so a tram with a wider `min_curve_radius_m` does not fit every curve its track
may have.

`TramGaugeRules` (`Assets/OpenSquare/Core/Rail/TramGaugeRules.cs`) is the
lookup other tram code calls: `MinRadius(rules, gaugeMm)`, `MaxGrade(rules,
gaugeMm)`, `IsNarrow(gaugeMm)`, `Interworks(rules, tramMm, trackMm)`,
`Offered(rules)`, `OfferedGauges` and `KnownGauges`.

## Tram corners (#1258)

Trams turn street corners as real track does in narrow streets:

- **The curve by radius.** A tram corner's curve is sized by radius, not by
  the junction's room: as large as the kerb corner inside the turn allows,
  never tighter than the gauge's street track (the rules' tightest
  light-rail curve off the open line, #1260) and never wider than 25 m. The
  arms are cut back to where it begins, so it may sweep across the opposite
  lanes, and cars on those arms stop behind it (ROADS.md, "Junction
  shapes"). The #1257 grid measured 7.6 m on the tram street and 1 to 2.4 m
  on tram track of its own: those corners now get at least the gauge's
  street curve. Trams take a corner at its curve's speed (10 km/h or more).
  A tram corner may cut an arm back by up to 60 % of its length
  (`IntersectionGeometry.MaxTramTrimShare`), more than other junctions' 45 %:
  track at a corner is often a short piece of its way. At the Lisbon corner
  the track into R. dos Duques de Bragança is 15.5 m long; its 12 m curve at
  the corner's 70° needs 8 to 9 m of it, so with 45 % (7 m) the curve came
  out at 10.4 m and was not laid. Where an arm is still too short, the
  curve shrinks to what it has (never below the gauge's street curve) and
  the other arm is cut back only as far as that curve needs, so the turn is
  one arc and not a straight run into a tighter bend.
- **Each tram's tightest curve.** A rail vehicle's `min_curve_radius_m`
  (ASSETS.md). A tram line's vehicles keep off track corners tighter than
  the strictest of them (`AgentProfile.BannedTurns`); where only such a
  corner leads on, the line is suspended and its card says which corner and
  what its trams need. The junction card gives each tram turn's curve, the
  trams that take it and those it is too tight for (names on mouse-over),
  at a plain street corner of two roads too (#1292), from 30° of turn.
- **Swept path.** A tram's outer front corner swings out on a curve and
  its middle swings in (`TramCurves.OuterSwing`, `InnerSwing`: the Lisbon
  two-axle car 0.61 m out at 12 m). The corner's curve keeps 1.6 m from
  the kerb corners inside it; where the track's tightest curve still comes
  nearer, the junction card warns that the body sweeps over the kerb.
  On narrow streets even the tightest curve would cross the pavement's corner
  (18 m of standard gauge at a right angle, 10.5 m of narrow gauge at about 60°
  or less), so there the corner is rounded off (#1325, "The kerb inside a tram
  corner" below).
  `TramSweep` runs a car's body (8.4 m long, 2.65 m wide, its axles 2 m
  apart) along the track through the curve, its ends swinging out before and
  after it (#1291). No car parks where it passes over a parking lane, at a
  corner or in a bend of the street (`Lane.NoParking`): the bays go round
  the stretch (`KerbBays.Plan`), reserved ones first as ever. The junction
  card warns where a building stands in its way (`BuildingFronts.Meets`).
- **Switches, crossings, wyes.** Where a tram lane turns as well as running
  on, it passes a switch on its arm, where the curve begins; tracks
  crossing at a junction cross on the flat; three tram streets meeting are
  joined every way, a wye.
- **The kerb inside a tram corner** (#1325, `TramKerbs`). Where the track's
  curve would come within 1.6 m of the pavement, the kerb is rounded off: an
  arc touching both kerbs, the smallest that keeps the trams clear, and never
  longer than the arms are cut back. Where the kerb runs beside the track it is
  the track's own curve, 16.4 m inside an 18 m one; with a traffic lane
  between (the tram street) it is about 7 m at a right angle. The back of the pavement is rounded about the
  same centre, so the pavement keeps its width. The drawing
  (`RoadMeshBuilder.TramCorners.cs`, `JunctionPlate`) and the junction's
  outline in the lane network (`IntersectionGeometry.TramKerbs.cs`) use the
  same rule. The carriageway only grows, so cars lose no room; where the
  track lies in grass or ballast, the lanes beside it keep their width round
  the bend. A street that bends with its tracks is drawn with its strips on
  arcs, and a bed of setts, grass or ballast follows the rails instead of
  running out to the corner (on a deck, ballast still fills the whole slab).
- **Is 25 m right for standard gauge?** (#1325, read 20 Dec 2026.) As the
  open line's least and as the widest a street corner is made, yes; as the
  least in a street, no, and the game does not use it there: a street corner
  goes down to 18 m (`RailRules`' service figure, `TramCurves.MinRadius`).
  Graebner, Jackson and Lovejoy, "Trackway Infrastructure Guidelines for Light
  Rail Circulator Systems" (2007, on nacto.org), call 25 m an informal
  standard of new lines, and list tighter: Sydney 20 m, Newark 19 m,
  Portland and Tacoma 18 m (what the cars take), Melbourne 16.8 m, Boston and
  San Francisco 12.8 m; Alstom's Citadis takes 18 m. A. Theiler (PROSE),
  "Grundlagen der Spurführung", seminar on tram track under Germany's BOStrab
  (Leipzig, 30 June 2026): curves down to 20 to 30 m are the rule, the extreme
  just under 12 m. So 18 m stays: no figure was changed.
- **Grades** are the rules', by gauge (#1260): 900 mm hill lines climb
  Lisbon's 13.8 %; each vehicle still climbs only its `max_gradient_pct`.

Not yet: transport buildings and utility works are not looked at for the
swept path or as walls for the wires. The power grid counts the charging bays
a kerb really has, without those a tram's swept path closes (#1324,
`KerbBays.CountOf`).

## Tram speed in curves (#1308)

A tram in a street slows for every curve by its radius, the tighter the
slower, in a bend of the street and in a junction turn by one rule
(`TramCurves.CurveSpeed`):

- **The speed** is the one at which a level curve pushes passengers sideways
  at 0.65 m/s² (the light-rail rules' 100 mm of cant deficiency, so a ruleset
  can change it), never under 10 km/h and never over the street's limit:

  | Radius | 12 m | 18 m | 25 m | 50 m | 100 m | 200 m | 295 m and wider |
  |---|---|---|---|---|---|---|---|
  | km/h | 10 | 12 | 15 | 21 | 29 | 41 | 50 |

- **Every gauge the same.** The push is v²/R whatever the gauge; narrow track
  and the central guide rail change how tight a curve may be, not how fast a
  curve of one radius is run. `TramGaugeRules.LevelCurveSpeed` takes the
  gauge, for one that is ever given a figure of its own.
- **The radius** (`TramTrackCurves`) is measured from how far the track turns
  in 6 m, about the bogie spacing of a short tram. A round curve gives its
  own radius; the kink where two pieces of street meet at a few degrees
  counts as the wider curve a tram makes of it.
- **Only the curve is slow.** Each tram lane carries its slow stretches
  (`Lane.Curves`); the lane's own limit stays the street's. A tram brakes
  (1.2 m/s²) so it is down to the speed where the curve starts, keeps to it
  while any of its length is on it, and speeds up once its tail is off
  (`SpeedStretches`, `TrafficSim.TramCurves.cs`). It brakes ahead of a switch
  or a slower street in the same way. A tram moved by events, away from every
  view, takes as long over the lane. Nothing is saved: it is worked out from
  the road.
- **The route counts it** (#1316). The route search adds the seconds each
  curve costs (`SpeedStretches.Seconds`, `Pathfinder.LaneSeconds`; braking
  and the tram's length left out), so of two ways a tram takes the one that is
  quicker with its curves, and the time it is expected to take is right. The
  traffic colours compare a tram with what it could go in the curve
  (`TrafficSim.FreeInCurves`): one at the curve's speed is not slow traffic.

Railways, light rail on its own formation included, keep the railway rule
(canted curves, the whole lane at its tightest curve's speed); where
light-rail track turns a street corner, the corner takes the street rule.

## Single track, gauntlet track and tram-trains (#1263)

Tram networks are not all double track. Three forms the game builds:

- **Single track with passing loops.** A tram strip that runs both ways
  (`light-rail both` in a preset, or "both ways" for a tram track in the
  lane editor) is one track trams run either way: in the lane network one
  lane (`LaneNetworkBuilder.IsTwoWayTrack`), in the traffic a lane each way
  on the same rails, both under the tram wire. The track menu has **Single
  tram track on grass** (`core.tram-single-track`). A passing loop is a short
  stretch of double track between two stretches of single track: at each end
  the single track runs into the loop's track its own way and out of the
  other, so trams going opposite ways pass there. Each end is a switch
  (#1279), drawn with its blades, frog, check rails and point machine where
  its two roads part, both in a curve of 26 m, so the joint is about 16 m long
  on track 3.2 m apart. Trams go through at the curve's speed. A points
  indicator stands before it on the single track and always shows the side
  trams leave by, since those points lie one way only
  (`TrackSwitches.FacingLoopEnds`). A loop built of two single
  tracks side by side works too, one tram on each. Railways have the same
  switches where single track opens into double (#1324), on the line's own
  switch for its speed (`RailSwitches.ForLine`) or the
  largest the pieces have room for; the arms are cut back as far as it needs,
  at most 45 % of each. Street track that branches onto railway track has a
  points indicator as any facing points do (#1324).
- **Gauntlet (interlaced) track.** In a street too narrow for double track,
  both tracks lie in the room of one, their four rails overlapping, with no
  switches at the ends (Lisbon, Budapest and Gothenburg have them). The road
  menu has **Narrow street with gauntlet tram track**
  (`core.tram-gauntlet-street`: a 3.2 m tram strip on setts beside a one-way
  lane, 9.2 m wall to wall). It is single track to the lane network; the
  difference is the four rails drawn (`TramForms.RailOffsets`, the two
  tracks' centre lines 0.3 m apart, a game choice) and that nothing is a
  switch. A preset is a gauntlet when the part of its id after the package's
  dot starts with `tram-gauntlet` (`TramForms.IsGauntlet`), so a package can
  add its own (`mymod.tram-gauntlet-bridge`); the id is saved with every road
  already. The lane editor makes any tram strip that runs both ways a gauntlet
  (#1280, docs/ROADS.md).
- **Tram-trains.** A tram-train runs from the street onto the main line and
  back, as in Karlsruhe, Kassel, Mulhouse and the Cádiz Bay. Its asset says
  `tram_train = true` (docs/ASSETS.md) and lists both power systems
  (`power_systems = ["750V DC", "15kV 16.7Hz AC"]`). Every tram already runs
  on from street track onto light-rail track of its gauge (#1111). Tram track
  now also runs on into commuter and main-line track of its gauge, but only
  where the tram track ends at the railway's node (one arm of the node has
  tram track): a tram line that crosses a railway on the level stays apart
  from it (`TramTrains.TramTrackJoins`). The join is open to trams only, and
  a tram line's lane filter lets only a tram-train onto commuter and
  main-line track, and there only under a wire of a power system it takes
  (`TramTrains.MayRun`; a file that names no system takes any). Never
  high-speed, metro or rack track. This is separate from a ruleset's
  `light_rail = { also_runs_on = { "commuter" } }` above, which lets light-rail
  trains (lines of the light-rail system) onto commuter track.

**One tram at a time.** Trams never pass each other on single or gauntlet
track. The stretches where that holds are found by `TramSingleTrack.Find`
(Unity-free) and, for a lane network, `TramSections.Of`: a section is a run
of two-way tram track joined end to end at nodes where nothing else of the
tram network meets, and it ends where one-way track meets it (a loop, double
track) or where three or more tracks meet. Each section lists its tracks in
order and the nodes at its ends; `SectionOfTrafficLane` finds the section of
a traffic lane (both ways of a single track give the same). The traffic
network carries them by traffic lane (`TrafficNetwork.TramBlocks`, a
`TramBlockMap` the lane network's adapter builds), and tram signals (#1259)
hold trams apart on them: see "Tram signals (#1259)" below. A gauntlet lets
trams going the same way follow each other in (it is short and in sight end
to end); single track lets one tram in at a time.

### Tram-trains and railway blocks (#1278)

On commuter and main-line track a tram-train goes by the railway's signals
like a train, so trains and tram-trains share a line and never meet on it
(`BusService.TramTrains.cs`; the rules of its way are `TramTrainWay`,
Unity-free):

- **Setting off from a stop on the railway** it claims what a train claims:
  every block of its way, and single track up to the next passing place. Its
  claim ends where the way leaves the railway for the street.
- **Coming from the street** it waits at the tram signal before the railway
  until every block up to its stop (or up to the street again) is its own. It
  asks within 120 m of that signal. Where a single-track tram section
  leads to the railway it waits before that section, so a tram coming off the
  railway is not met there with nowhere to pass.
- **Going back to the street** it gives up each block as its tail leaves it,
  the last one once the whole tram is in the street.
- Trains and tram-trains that want the same track go in the order they asked.
  The tram-train also sets and locks its route at railway junctions, the one
  from the street onto the railway included, and closes the level crossings
  of the railway track it runs on. It does not stop at their barriers itself.

- **A stop in single tram track before the railway** (#1310). A tram-train
  stops there only with the railway beyond claimed too, as a train that stops
  in single track is let in. Until then it waits before the single track, so
  the one coming off the railway can pass.

On light-rail track every tram still runs on sight: it takes no railway blocks
there. **Single light-rail track** is a single-track section like any in the
street (#1313), and light-rail trains hold it as trams do, so a tram and a
train never meet on it ("Single-track signals" below). The train also keeps
its railway blocks, and asks for no route past a section it has still to be
let into.

The blocks held and the wait are saved with the line's vehicles, in the same
fields as a train's. In a save from before this, a tram-train found on the
railway takes the track it is on.

### The track under the tail (#1311)

A train longer than the track it stops on, or a tram-train that stops in the
street just past the railway, still stands with its tail on the track behind.
It keeps those blocks while it stands and on its next leg until its tail has
left them (`BusService.Tails.cs`, `Run.Tail`). They are saved with the runs
and kept over a road edit. A train does not wait at a passing place too short
for it: its tail would stand on the single track behind. Where two trains
longer than their loop meet all the same, the one waiting for track that only
a standing train's tail is on goes after five minutes (`TailWaitTicks`), so
neither stands there for good.

Its cars are drawn there too (#1345). A standing train is known by the lane its
front is on, and one just setting off by the route from there on; behind the
start of that the cars stand on the way the train came in by, as last drawn
(`TrainWay`, `TrafficPresenter.TrainWays.cs`), or in a straight line where
nobody saw it come in (after a load, or away from the camera). A train that
starts from a depot or the map's edge is whole from its first moment in the
same way. The underground view and the pointer take the straight line.

A road edit while a vehicle is between stops leaves it its platform (#1309):
where its leg ends is read again from its trip.

## Tram signals (#1259)

Trams have signal heads of their own, in the style of the game's region
(white bars in most of Europe, North America's bars, Japan's yellow arrows,
the four lights as a T from Russia to Central Asia), a stage that runs only
when a tram is detected up the track, signals where tram track leaves the
street, and points indicators before facing points. See design/TRAFFIC.md,
"Tram signals", and the ruleset's `tram_signals` (docs/RULESETS.md).

**Single-track signals** (with #1263). Every single-track or gauntlet
section is a block (`SingleTrackBlocks`), and a signal head stands at each of
its ends beside every tram track into it, in the region's tram signal style
(white bars where trams follow car heads or Japan's arrows). A tram whose
next lane is in a section it is not in asks the block at the junction before
it every tick it waits there, and waits at its stop line until it is let in;
first come, first served across the ends. Its signal shows proceed until it
is on the section's track, then stop again, with the call lamp lit while a
tram waits. The tram leaves the block once its tail is off the section. A
tram that stops at a stop inside a section keeps it while it stands there,
and its next trip from that stop takes the hold over, also when it changes ends
and leaves on the other track, so a tram coming the
other way cannot run in on it (a hold left by a tram that does not set off
again goes after 30 minutes). A tram found on a section it does not hold
(it set off there, the track was rebuilt round it, or a save from before
the blocks) takes a hold too, so every tram on single track holds it. The
blocks are saved (`traffic.tram-blocks`, docs/SAVES.md). Where single track
meets single track at a junction, two trams wanting each other's section
both wait; the traffic takes one off after ten minutes, as any stuck
vehicle, so lay a passing loop between them. Details: design/TRAFFIC.md,
"Tram signals".

## Coaches and the coach terminal

Long-distance coaches (issue #185) are road lines like any other: the same
rounds, stops, timetables, operators, fares and riders, run by `BusService`,
with the coach (`coach.standard`, 53 seats) or the double-deck coach
(`coach.doubledeck`, 80 seats, 14 m, for the busiest routes; #431) as their
vehicle. Coaches are seated only, so 80 is their ceiling, below a
high-capacity bus. What sets them apart is where they start, where they
call and where they go.

**Where coaches call** (#431). Coaches pick up and set down only at coach
stops, not at ordinary bus stops (`CoachLinks.MayCall`): a coach terminal;
a stop with coach bays (a facility type with `coach_stop = true`, the bus
interchange in the base game: an airport's or a station's coach bays are an
interchange placed there); and any bus stop in a hub with a railway station
or a coach terminal (`CoachLinks.HubServesCoaches`, see "Hubs"). Making a
coach line, adding stops to one, or turning a bus line into a coach line
says why when a stop is none of these ("Coaches call only at coach
terminals, bus interchanges and stops in a hub with a railway station.").
The stops a line already had stay (a line imported from real data, or one
from before the rule), and the scenario editor's lines (imported real
lines) may call anywhere. A hub broken up later does not take its stops off
the coach lines that call there.

**Main roads** (#431). Coaches run at their own top speed where the road
allows (100 km/h, not a city bus's 50), and between their stops they keep
to motorways and main roads: their traffic profile counts a second on a
road of each class longer (`CoachLinks.RoadClassFactor`: motorway 1, trunk
1.05, arterial and rural 1.15, collector 1.4, local 1.8;
`AgentProfile.RoadClassCost`, by `Lane.RoadClass`, which the lane network
takes from each road's class). The path finder (`Pathfinder.Find`'s
`classCost`) chooses the route by those weighted seconds but gives the
route's real seconds, so learnt leg times, reroutes round jams and the
timetable stay in real time; weighted searches skip the route hierarchy
(its cell crossings are in plain seconds). A coach takes a local street
only where it saves a good deal of time. Not saved: the profile is set
again from the line's vehicle when a game loads, as the lanes a trolleybus
keeps to are.

**The coach terminal** (`coach.terminal`, `TransportFacilityKind.CoachTerminal`;
the `coach-terminal` model of core.europe-transit: a terminal building
with a glazed waiting hall and three bays under a tall canopy) is both a depot and a stop: it keeps 12 coaches, which lay over in
its coach park between runs, and coaches call at its bays. A line made from
a terminal is a coach line, there and back, with the terminal as its first
stop (added when the player names other stops first). A terminal's lines run
coaches only; a bus depot may still run coaches too. It is the bus
operator's to build (`transit.bus` in the ruleset's networks); its cost is
`transport_facilities.coach_terminal` (by default €1.5 million and €50 000
for each coach it keeps). Buses may call at a terminal as at any stop.

**Lines out of the map.** A coach line may leave the map through an
external connection: a road end at the map edge (the economy's road links,
#210; `TransportEditor.MapEdgeRoadEnds`). The player picks a point, and the
line leaves by the road end nearest it within 150 m (`CoachLinks.Nearest`),
to a town some distance beyond (60 km by default, 5 to 800). The line then
runs there and back whatever shape it had: from the terminal through its
stops to the edge, which is its far terminus, and back through the stops.
At the edge a coach is away: it is out of sight for the trip to the far
town and back at 75 km/h plus a 20-minute rest there (`CoachLinks.OutsideSeconds`;
60 km is 1 h 56 min), then comes in by the same road and waits for its
departure on the timetable. The time away counts in the leg back from the
edge, so the service plan and the fleet the timetable needs include it, and
the kilometres beyond the map are paid as running costs with the leg. Should
the road leaving the map go, the line is suspended ("cannot get from stop n
to the edge of the map") until a road leaves near there again.

**Lines stopped by a power system.** A rail line whose trains are built for
other power systems than a stretch it must cross is suspended, as any cut line
is. Its card shows it as a picture (a warning and a plug); the words, "Its
trains cannot run on 3kV DC", name the system and appear on mouse-over. A
saved game that loads with such lines (an old save from before trains and
track carried power systems) posts one notice, "Lines stopped by their power
system", whose button opens the lines panel on the first of them.

The edge has a stop key of its own per line (`CoachLinks.EdgeKey`, below
every facility key), kept in saves; the journey planner leaves it out, so
nobody in town walks to the map edge to catch a coach, and riders in town
use coach lines between their stops in town only. Day visitors and fans
from outside also come in at the line's stops in town as people of their own
(#212, docs/PEOPLE.md "People from outside").

Saved with the line (`BusLine.OutsideAt`, `BusLine.OutsideKm`;
`transport.facilities` version 6, older lines stay in town). Set it with
`SetBusLineOutsideCommand` (permission `transport.lines`), `bus outside
<line> <x> <z> [km]` / `bus outside <line> off` in the console, or the
globe row under a coach line's stops in the lines panel (leave by the road
nearest the middle of the screen; a nearer or further town; stay in town).

## Lines beyond the map: trains and passengers (issue #211)

Train lines leave the map as coach lines do, by a railway instead of a road.
The shared rules are `Core/Transit/OutsideLinks.cs` (pure, tested in .NET
in `RailLinksTests`); `CoachLinks` keeps the edge key and the snapping both
use.

**Which lines.** Coaches by a road end at the edge, and commuter, intercity
and high-speed trains (`OutsideLinks.CanLeaveMap`, the systems' `leaves_map`;
the figures below are their `outside_` keys, "Transit systems" above) by a
railway end: a node
within 40 m of the map edge that railway track meets
(`TransportEditor.MapEdgeEnds(em, TrackNetwork.Rail)`; OSM railways come in
to the edge with the street import, #206). Road ends for coaches are now
only nodes a road meets, so a coach no longer snaps to a railway. Metro,
light rail, trams and buses stay in town. A line that leaves by a railway
keeps to commuter, intercity or high-speed trains; changing its vehicle to
another of those is fine.

**Running.** The same machinery as coaches: the edge is the far terminus of
a there-and-back round, the train is away for the run to the far town and
back plus a rest, then comes in again and waits for its departure on the
timetable (intercity and high-speed lines start with clock-face timetables,
`LineKinds`), so trains enter and leave the map on their timetable. A train
away beyond the map lets go of the track block at the edge, so the next one
may run in behind it.

| Kind | Speed beyond the map | Rest at the far town | Distance (default, range) |
| --- | --- | --- | --- |
| Coach | 75 km/h | 20 min | 60 km, 5 to 800 |
| Commuter train | 60 km/h | 10 min | 30 km, 5 to 150 |
| Intercity train | 110 km/h | 30 min | 150 km, 5 to 1 500 |
| High-speed train | 220 km/h | 30 min | 300 km, 5 to 1 500 |

**Passengers to and from outside.** Each vehicle of a line that leaves the
map (coaches too) carries passengers of the outside world, as groups of
riders tagged in their trip id (`OutsideLinks.RiderTag`) that need no trip
in town. When it calls at a stop before the edge, that stop's share of the
passengers going beyond the map waits behind everyone already there and
gets on if there is room; at the edge those from the far town get on, a
group for each stop back in town, and get off there. How many: the
vehicle's places times a load by the calendar hour
(`OutsideLinks.LoadPermille`): into town 70 % full in the morning peak
(7-9, commuter trains 85 %), out of town the same in the evening one
(16-19), 40 % in the day, 25 % in the evening, 10 % at night. They board
like everyone else (capacity, dwell, crowding, the line's statistics); those
who do not fit are not carried and do not wait for the next one. Each pays
a ticket by distance (`OutsideLinks.FareCents`: coaches €2 + 6 c/km,
commuter €1.50 + 8 c/km, intercity €3 + 9 c/km, high-speed €5 + 13 c/km),
booked like other fares under the line's operator terms. They come with the
vehicle, so they are on its clock: each pays for as many people as the vehicle
stands for, as its kilometres and hours do (#1782, "Two clocks" below). Totals,
in real people, in `BusStats.OutsideIn`, `OutsideOut`, `OutsideTurnedAway` (`bus stats` in the
console); saved in `transport.runs` version 3, and the groups on board are
saved as riders. All in whole numbers from the vehicle, the hour and the
place in the round, so runs replay the same.

**Capacity for the economy.** A railway leaving the map is also an
external link of the economy (`RailLinkCapacity`, see
[design/TRAFFIC.md](design/TRAFFIC.md), "Railways at the map edge"): its
in-commuter capacity is the seats of the morning trains that leave the map
by it.

Set it as for coaches: `SetBusLineOutsideCommand`, `bus outside <line> <x>
<z> [km]`, or the globe row under the stops of a coach or main-line train
line in the lines panel ("leave the map by the railway nearest the middle of
the screen").

**Later.** In-commuters and visitors from outside as people of their own on
the networks (#212), so the economy's in-commuters by rail are the riders on
the trains; freight trains that run to the economy's summed capacity (they run on
the track since #207, see "Freight trains", but to a fixed headway); outside demand scaled by the size of the city and the far
town.

## Lines through the map (issue #1414)

A railway line may have both its ends beyond the map: its trains come in at
one railway end at the map edge and go out at another, as the high-speed and
the goods trains through the Channel Tunnel do. The rules are
`Core/Transit/ThroughLines.cs` (pure, `ThroughLinesTests`), the running part
`BusService.ThroughLines.cs` (`ThroughLineRunTests`, without Unity too), the
edits `TransportEditor.ThroughLines.cs` (`ThroughLineEditTests`).

**The round.** Near edge, the stations in order, far edge, the stations back.
The far edge is the one every line beyond the map has
(`Line.OutsideIndex`, `CoachLinks.EdgeKey`); the near one is the first place
of the round (`BusLineInput.Near`, `CoachLinks.NearEdgeKey`), only on these
lines. A line may call at stations on the map or at none. No call is an end of the
line, so at a drawn station it has a platform for each way, though it calls only once.

**Running.** The trains need no depot on the map. Half of them start beyond
one end and half beyond the other (`ThroughLines.StartsAt`), and each is
always at one place: on the track, or away beyond an end, where it holds no
track. The time away is that of the table above, at each end for its own
town, and the only rest the trains have. A train comes in on the timetable;
while the track it needs is another's, it waits beyond the edge. A train taken
off the track (gridlock, an edit) comes in again from beyond the map. With a
railway end gone the line is suspended until one is there again.

**Passenger trains** are commuter, intercity and high-speed ones (car shuttles
have their own service, between two terminals). They are bought, kept and paid for
as any line's, by the line's operator, the way beyond both ends included.
Passengers from end to end fill the train between the shares above
(`ThroughLines.Through`); on a line that calls on the map half as many, and
the other places are for people between its stations and either end. Each pays by
the kilometres beyond the ends the trip touches. People in town use such a line between two
of its stations only.

**Goods trains** (`freight`) call nowhere on the map and carry none of the town's
goods; they are drawn full. They belong to a railway beyond the map, whose
money the game does not follow: the town neither buys nor pays for them. It
runs the container train, or a locomotive and wagons chosen when the line is opened
that fit the track at both ends (the rules of a freight yard's train).

**Track access.** In a company's own tunnel the operator of the train pays the
tunnel's owner, as on every line; a goods train's railway does too
([ECONOMY.md](ECONOMY.md)).

**Opening one.** In the line tool, click a railway end at the edge of the map
instead of a depot, then the stations, then the railway end where the
trains leave: that opens the line. The ends are marked while a kind that may run through
is chosen; "Goods trains through the map" is a kind of its own there. `[` and
`]` set the trains (60 at most). In the console: `bus through`. Both send
`AddThroughLineCommand` (permission `transport.lines`), which goes through
politics as any new line does (`transit_line`). On the card the two globe rows
set how far each town is (`SetBusLineOutsideCommand` with `near` for the first
end), and stations may be added and taken off down to none; a goods line's card has its
trains, timetable and ends. To give a goods line another train, open another line:
it takes no second kind of train either (`SetLineMix`). While a line does not run, the
map draws it straight from edge to edge by its stops (`TransportEditor.StraightPath`).

Saved with the line (`BusLine.NearAt`, `BusLine.NearKm`;
`transport.facilities` version 20).

### Two clocks (issue #1782)

Vehicles, planes and ships move on the movement clock, in real seconds; wages,
upkeep and people's trips follow the calendar, which runs 24 times faster at a day
an hour and 720 times at the default month an hour (`TransitSampling.Factor`). Money
comes out right only when both sides are on one clock. One rule does it
(`TransitSampling.Real`, `CarriedVehicles` for places and fares aboard):

- **What moves on the movement clock** stands for that many real ones, so what it
  earns and what it costs are booked that many times: a line's kilometres, hours and
  passengers to and from beyond the map, a plane's landing, a ship's call, a shared
  bike's day.
- **What is already counted on the calendar** pays once: a trip with its weight (a
  car on a shuttle, a shared bike's rider, a car parked), a shipment's tonnes.

Never both for the same thing. `ServiceClocksTests` holds the rules in `Core` to it: a
calendar month earns and costs the same at every pace they are given. That the
systems of `Simulation` give them the game's pace has no test: a landing, a light
aircraft or a ship's call booked without one does not compile, but
`BikeShareFleet.TimeScale` and `AirTraffic.StandsFor` are 1 until their system sets
them each tick. Cargo ships reckon their calls from their own pace
(`SeaFreightFleet.CallsOf`).

## High-speed lines and stations (issue #209)

High-speed lines are a line kind (`TransitMode.HighSpeedRail`, "Kinds of
line" above), run on high-speed and main-line track (`TrainRoutes`), start
with a clock-face timetable and leave the map by a railway to a town 300 km
away by default ("Lines beyond the map" above). What #209 adds is the main
station for long trains and the long trains themselves. The pure rules are
`Core/Transit/RailStations.cs` and `TransitVehicleCatalog.Coupled` (tested
by `HighSpeedRailTests` in .NET).

**Stations by platform length.** A train calls only where the platform is
as long as the whole train (0.5 m over for the buffers;
`RailStations.Fits`, used by the line checks in `TransportEditor`). The
surface stations, shortest first (`RailStations.Surface`):

| Station | Id | Platform | Price (ruleset `transport_facilities`) |
| --- | --- | --- | --- |
| Rail station | `rail.station` | 160 m | €2.5 million, €40 000 a year |
| Main rail station | `rail.station.main` | 240 m | €4.2 million, €65 000 a year |
| High-speed station | `rail.station.highspeed` | 400 m (the European standard for high-speed platforms) | €9.5 million, €140 000 a year |

The main and the high-speed station have buildings of their own
(`rail-station-main`, 38.8 x 21.5 m: a gabled glazed hall between two wings;
`rail-station-highspeed`, 84.4 x 32 m: a glazed vault over the concourse,
stone wings and a clock tower; Tools/assets/transit_stations.py), the
building only: their platforms are drawn from `platform_metres`.

The high-speed station is in the buses menu beside the others (train
pictogram), `bus place hs-station` in the console, or
`PlaceTransportFacilityCommand("rail.station.highspeed", ...)`; it is
placed like any rail station, its building behind its platform along the
railway, and saved like them (the type id in `transport.facilities`; nothing
new in the save format).

**Coupled trainsets.** The busiest high-speed services run two units
coupled as one train. `TransitVehicleType.Units` is how many; `Cars`
counts every car of them all and `EndCars` the end cars of each unit.
`TransitVehicleCatalog.Coupled(unit, n, id, name)` makes such a train from
one unit: seats, standing room, doors, price, maintenance, energy and
emissions times n, the same top speed, acceleration and gauges, and the
hourly crew cost of one train (one driver drives both). The base game has
`highspeed.8car.x2`, "High-speed train, two 8-car units": 400 m, 720
places. It is offered after the single unit, so a new high-speed line still
starts with one unit (200 m, which fits the 240 m main station); choosing
the pair in the lines panel needs every station of the line to be a
high-speed station. The trains are drawn as their units, each with a power
car at either end (`TransitVehicleCatalog.CarsPerUnit`, read by the traffic
presenter from the model and car count, so saved trains need nothing new).

**Imported lines.** A real line imported from GTFS or OpenStreetMap
("Real lines" below) reuses a station near each real stop only if its first
train fits the platform, and places new stations long enough
(`RailStations.ForMode`): the high-speed station for high-speed lines, the
main station for intercity lines (175 m trains), the plain one otherwise.
A stop whose nearest railway track runs in a tunnel (a metro under a
square or roundabout, #996) gets an underground station, with its stair heads
beside the streets, not a surface station on the ground above; where none
fits its trains or its entrances have no room, that stop is left out.

**Tilting trains** (#932). A train whose cars carry `tilt_max_deg` leans
into curves as it runs, each car by the curve under it and its speed,
upright below 50 km/h (docs/ASSETS.md, "Body tilt"). Portugal's tilting
unit (`pt-tilting-emu`) is six cars of four models named by its
`formation`, with a pantograph on each of cars 3 and 4: only the one that
trails is raised, and they swap as the train reverses. It keeps to
Iberian-gauge track wired at 25 kV 50 Hz.

**Coupled units** (#933). Units declare a `coupler` type and `max_units`,
and `Couplers.CanCouple` says which may run together; at each unit's ends
the headlights and tail lights follow the train's direction, and the noses
where two units meet stay dark (`ModelMotion.CarLamps`).

A train line runs its units coupled: the lines panel shows, under the
vehicle cards, how many units each train has (×1, ×2...), with a step fewer
and a step more, for any train whose model has `max_units` above 1 (or a
coupled train in the base table, as the high-speed pair), at most four
(`TransitVehicleCatalog.MaxCoupledUnits`). `TransitVehicleCatalog.WithUnits(type, n)`
makes the train with `Coupled`, its id the unit's with `*` and the count
(`pt-double-deck-emu*2`, before any gauge: `x*2@1668`); `Type` resolves such
an id, so the line saves only its vehicle id as before (nothing new in the
save format). Seats, places, mass, power, price, maintenance and energy grow
with the units; the crew's hourly cost is one train's. The step more is
greyed before the click where the coupled train would not fit a station's
platform, naming the stop and both lengths (`RailStations.FirstTooShort`),
and the line refuses it the same way (`TransportEditor`). The trains are
drawn as their units, each with its own doors, pantographs and tilt.

**Units of different models.** Beside the step more, the panel has a
coupling button for each other model whose coupler matches the last unit's
(its name on mouse-over), which couples a unit of it behind: the double-deck
unit and the articulated unit, both Scharfenberg type 10, run as one train;
a Pendolino coupler takes neither. `TransitVehicleCatalog.Formation(units)`
makes the train, front to back, refused (`MixRefusal`) unless the units are
trains of one mode, gauge and power, every coupler matches the next,
there are no more units than any of their models runs in, and the units
have a power system in common. The train runs only on the power systems
all its units share (`SharedPowerSystems`, #1573): a 25 kV unit coupled
with a 3 kV and 25 kV one keeps to 25 kV lines. With none in common the
coupling button is greyed and says so; a line saved with such a train
before that was checked keeps it, on the front unit's systems. Seats, places,
mass, power, price, maintenance and energy are the units' sums; the top
speed is the slowest unit's; the crew's hourly cost and the name are the
front unit's. Two ids rarely fit a line's save, so a formation's id is `+`
and eight hex digits, a hash of its units' ids; `Type` finds it again by
trying the formations the catalog's units can make (`Core/Transit/CoupledFormations.cs`,
tested by `CoupledUnitsTests` in .NET). Each unit is drawn as its own model,
its end cars at its ends (`AgentProfile.FormationId`). The platform check
and the step fewer work on formations as on units of one model.

**Tilt in mixed trains** (#933). A train leans into curves only where every
one of its units tilts: a tilting unit coupled to one that does not has its
tilt locked out for the whole train, as railways do, whichever unit leads
(`BodyTilt.TrainLeans`, tested by `TrainTiltLockoutTests` in .NET). Each
unit's pantographs are found whichever unit leads, not only the front one's.

**Later.** Coupled versions of the country packs'
high-speed trains with names of their own; a station model as long as
its platform (the building is the ordinary station's, the platform drawn
in 20 m sections); several platforms and through tracks in one station, so
a non-stopping train passes a stopping one; lines passing through the map
(in by one edge, out by another) and through-running between two lines.

## Speed restrictions and line top speeds (issue #1002)

A train runs at the lowest of its own top speed, its line's top speed, the
line speed of the track under it (the railway preset's, or the imported
railway's `maxspeed`) and a restriction signed there. Both are set in steps
of 10 km/h, or of 5 mph where the player's units are imperial
(`Core/Rail/RailSpeedLimits.cs`, tested by `RailSpeedLimitsTests` in .NET),
from one step, and never above what they lower. The commands carry the
speed in the units it was asked in (`Kmh` or `Mph`), so every machine signs
the same step; a line's top speed in mph is kept to the nearest whole km/h.

**Braking ahead.** A train is down to a lower speed where it starts, not
slowing only once there: at any point it runs no faster than the speed from
which its braking (the profile's 0.9 m/s² for trains) brings it down to
each lower speed further along its route, √(v² + 2·b·d), for a restriction,
a switch or slower track alike (`Core/Rail/RailBraking.cs`,
`Simulation/Traffic/TrafficSim.TrainBraking.cs`). It looks along its route
only as far as it would take to stop. A train moved by events, on a lane
not followed tick by tick, runs it at the one speed that keeps the braking
at its end in its running time, so timetables and running times follow
either way (`TrainBrakingRunTests`). A few dozen route steps a train a
tick; nothing for other vehicles.

**Until the last car is clear** (#1002). A train keeps to a lower speed
until its last car has left it, not only until its front has: a
restriction, a switch or slower track that any of its length is still on
holds it down, and it speeds up once its tail is off
(`TrafficSim.FindTrainTail`, the trams' `SpeedStretches` of #1308). A
coupled train is held for its whole length. A train moved by events runs
the lane after it at the one speed that takes as long, its first train
length at the restriction's speed counted in (`TrainBrakingRunTests`).

**On a stretch of track.** The track inspector shows the line speed and
any restriction, with a step slower and a step faster
(`SetTrackRestrictionCommand`, addressed by position; the roads office
decides, the state on its own railways). A restriction signs every track of
that stretch of railway at its own limit (`TrackRestrictions`, the lanes'
own limits of #923, saved with the railway as before), at most 200 km/h; the
stretch's line speed is not changed, so its switches keep the size they were
laid for. Lifting it takes the tracks' limits away.

**Several stretches at once.** The tracks menu's speed restriction brush is
the speed zone brush on railway track: holding the left button signs the
restriction chosen beside it (a step lower, a step higher, or lifting them)
on every stretch of railway the brush takes, each below its own line speed;
the state's railways are left alone, and the stretches it would change are
drawn under the ring (`SetTrackRestrictionCommand` with a radius).

**Signs.** A speed board stands at each end of a restriction: where a
stretch is entered at another speed than the railways it comes from, a
board of its speed beside the track a little in, on the side trains run on,
facing them (`TrackRestrictions.NeedsBoard`, drawn by the junction
furniture). The board is a rail speed board of its own (#1002): a plain white
board with black figures, in km/h or, where the player reads miles, in mph
(`Core/Rail/RailBoardStyles.cs`, tested by `RailBoardStylesTests` in .NET;
the models in `core.europe-signs`, docs/ASSETS.md). A region kit may name
boards of its own (`[rail_boards]`; the United States kit's are the plain
board in mph). A speed with no board of its own, such as a 120 km/h line read
in mph, shows the highest board below it; nothing is drawn below the lowest.

**On a line.** The lines panel shows a train line's top speed beside its
units, a step lower and a step higher (`SetLineTopSpeedCommand`), below
the fastest of its trains; its trains' profiles keep to it, so running
times and the timetable's vehicles follow. Saved with the line
(`transport.facilities` version 16).

**Later.** Warning boards ahead of a restriction; boards of other
national looks (Germany's Lf 7, for one) in region kits.

**Platforms beside the track** (#1121). A surface station's platforms are
laid in 20 m sections along its front, each beside the railway that runs
past it: at the track's height and grade, whatever the ground does, so the
platform is one even slab along its track (`Core/Transport/StationPlatforms.cs`).
A section with no track beside it (the track not built, refused on import,
ending short, or crossing under it) is not laid, nor its canopy; the twin
platform across the line is laid only where no other track stands there.
They are laid again whenever the railways change.

## Platform limits and station part prices (#1346, #1384, #1385)

Drawn platforms (#1346) will be judged by the ruleset's `platforms` table and
priced from `station_part_costs`, `street_stop_costs` and
`signalling_costs`, made regional by `price_factors`; all are described in
[RULESETS.md](RULESETS.md) ("Platforms" and the price sections after it).
The rules are `Core/Transit/PlatformRules.cs`, `Limit.cs`, `PartCosts.cs`
and `PriceFactors.cs`, tested by `PlatformRulesTests` in .NET and
`PlatformRulesetTests` in Unity. A limit has a preferred value, past which
the game warns, and a hard one, past which it refuses (`Limit.Judge`). The
game uses the region of its rail country. The platform model below (#1387,
#1388) judges platforms by them.

## Drawn platforms and stations: the model (#1387, #1388)

A platform is drawn beside one track segment: from one distance to another
along it (metres, as bridge spans are), on one side (+1 right of the
segment's direction, −1 left), with a width, an end width it tapers to over
the last 10 m (a quarter of a short platform), a height in mm (0: its kind's)
and its kind, which is the track's (A6: rail kinds as the rail kind, light
rail, tram track, maglev, vacuum tube). Its edge stands 1.7 m from the
centre of the outermost track on its side (a maglev's at the guideway's own
offset). A monorail station's platforms stand instead beside its stretch of
beam (#1400, see "Stations as platforms" under Monorails), kind monorail,
1.55 m outside each beam. One check judges it, `PlatformPlan.Check` (`Core/Transit/Platforms/`,
Unity-free, tested by `PlatformPlanTests`), or `StationQueries.Check` on a
built segment; the drawing tool's preview, its command, the line tool and
presets all call it, so the preview never promises what the build refuses.
It returns the platform's edge, back and outline and a judgement for each
check, refusing or warning as the ruleset's limits say:

- **Track and span**: there must be track beside it (track in a street takes
  the street stop tool, C5), at least 10 m of platform, on the segment.
- **Switches and junctions** (A7): none on the platform's stretch, and none
  within the length of the line's own switch (or the junction's trim, if
  longer) of either end at a node joining three or more ways.
- **Radius and grade** over the platform's stretch, against the kind's
  limits; a terminus (a dead-end segment end) also warns past the parking
  grade while drawing (the line refuses later).
- **Width** at the track's speed limit (A8): the EU formula for main-line,
  commuter and high-speed platforms (A9: the danger zone at that speed plus
  the clear width), the kind's table elsewhere, and the end width.
- **Clear width beside obstacles** (`PlatformChecks.ClearBeside`): 1.2 m beside
  a large obstacle and 0.8 m beside a small one, measured from the danger
  zone in the EU (2 m and 2 m in the UK).
- **Height**: a legacy platform keeps whatever height it was.
- **An edge that folds** (too tight a curve for the offset) is refused.

An exempt platform (only landmark presets, X1) is judged but its refusals are
waived, except no track, too short and a folding edge.

**Stations** (A2, #1367). Each drawn platform starts as a station of its own;
one drawn within 50 m (`MergeDistance`) of another station's platform joins
it, and a joining part (a footbridge, underpass, foot crossing, concourse,
building, stairs, escalator, lift or ramp) linking platforms of two stations
merges them. The merged station is the one with the lower number and keeps
its name. A station's kinds are any mix of its platforms' kinds (a bus bay, a
tram stop and a metro platform are modules of one hub). A station also keeps
its name, the old facility it stands for (legacy), its accessibility mark, its
staffing state and the fare mode of each line calling (gates or validators,
B4; on board since #1549, which overrides the line's own check there). A
station with no platform left goes, with its parts.

**Parts** are `StationPart`s of an append-only `StationPartKind`: stairs,
escalators, lifts, ramps, footbridges, underpasses, foot crossings,
concourses, buildings, street entrances, canopies, benches, end barriers and
ramps, mini-highs, airlocks, ticket gates and validators, ticket machines,
staff points, control rooms, screen doors, the vacuum plant, a station box, a
cavern, and the pre-modelled unit family (a facade, train shed, clock tower,
concourse hall, canopy or entrance from an asset). Each has a place (position,
yaw, level), a size, the platform it stands on or along and the parts and
platforms it links; its jobs, upkeep and noise come from its kind
(`station_part_costs`).

**Track edits beside a platform** (A8, X2; `Simulation/Stations/PlatformGuard.cs`):

- A split on a platform's stretch or within a switch's length of it is
  refused (a junction drawn across it, a toll or filter put on it), and so is a new
  track end there: the road tool says "This would put a switch or a crossing
  at a platform". A split elsewhere carries the platform, and the parts along
  it, over to the part of the track it stands beside.
- A new cross-section that takes the track away, turns it into another kind
  of track, or raises the speed past what the platform's width allows is
  refused; one that changes only buried lines or modules goes ahead.
- A road or track laid across a platform on the level (a level or grade
  crossing over the platform itself, road or rail) is refused: "This would
  cross a platform on the level". A bridge or tunnel passes when it clears
  the platform's track by 4.5 m (`PlatformGuard.CrossingRefusal`).
- The area bulldozer takes a station's platforms and their track in one go, and
  its undo brings them back whole (#1580; [ROADS.md](ROADS.md), "Clearing an area").
- Bulldozing track beside a platform is refused until the platform is
  removed, and so is every other edit that would take the track away: a
  roundabout laid over it, undoing the build of track a platform was drawn
  beside since, upgrading a structure's deck under a platform, removing or
  moving a structure whose deck a platform was drawn beside (a landmark
  preset's own platforms go with it), and the street import's clean-up of
  stubs, which keeps a stub with a platform. Each says why.
- Track taken by force (a reservoir's water, the ground giving way) takes
  its platforms with it, and a notice, "Platforms lost at …", names their
  stations.
- The track under an exempt platform cannot change at all along its length.
- A line whose top speed would make a platform too narrow is refused
  (`PlatformGuard.SpeedRefusal`, for the lines).

The commands `DrawPlatformCommand`, `ResizePlatformCommand` and
`RemovePlatformCommand` draw, reshape and remove a platform; drawing and
reshaping are priced and undone as the station tool's (below). Saved in
`transport.stations`, `transport.platforms` and `transport.parts`
([SAVES.md](SAVES.md)). Tested by `PlatformPlanTests` (.NET) and
`StationPlatformTests` (Unity).

Not yet: converting old stations,
presets (the rest of #1346's
phase 2); a platform along more than one segment.

**Joins** (#1553). The game joins segments in two places. Undoing a road joins
the older one it split (#1604, `RoadNetworkEditor.JoinAgain`), but never where a
platform, loading place or drawn street stop stands on either piece. Resizing an
island lays the pieces of its earlier move back as one segment
(`IslandBuilds.Restore`). Bulldozing a road does not merge the node it leaves, and
neither the import nor any tool joins two segments already built. The island's join keeps the other drawn platforms,
the parts along them and the drawn street stops on the pieces where they stand
(`TakenTrack`, `StationEditor.CarryOverTo`, `TransportEditor.CarryOverStreetStops`),
their stretch and side seen from the new segment (`PlatformSpans.Onto`), and the
junctions at its two ends keep what the player set there (#1653,
[ROADS.md](ROADS.md#junction-settings)). An
editor that joins segments one day calls the same. Tested by `TrackJoinTests`.

## Station staff (#1377, #1394)

Stations have staff and running costs as ports have (`PortBudget`). Before this
the `jobs` of a station's type were never hired or paid.

**Posts, not jobs.** A part says how many people are on duty at once while
the station is open (`station_part_costs.<part>.posts`: a staff point 1, a
control room 1, a gate 0.1, so one post for a line of ten gates). The
station's jobs are its posts × the hours it is open in a year ÷ the region's
full-time hours (`station_staff.fte_hours`, default 1650, by country in
`station_staff.regions` for the railway's country, #1519, D1), rounded, with
one more job for a manager from four posts (`StationStaffing.Plan`). Cleaning
posts come from the area (one post for 6 000 m² of open platform, 2 000 m² of
hall); riders a day add a counter post per 20 000 and a guard
per 30 000. They are the people getting on and off at the station, averaged
over about a week (`TransitStatsBook.StopRidersPerDay`, #1519), none before the
first whole day. Cleaners and guards are city jobs; `cleaning = "contract"` makes
them upkeep instead (D4): each contract post is paid the labour market's basic
wage for the jobs its hours need (`StationStaffing.CleaningPostCentsPerYear`),
booked with the station's upkeep. Signalling has no jobs (S8).

**Hours** come from the lines calling at the station: from 30 minutes before
the earliest first departure to the latest end of service, for weekdays,
Saturdays and Sundays (`StationStaffing.Opening`, D2). The staff work those
hours (`PublicPost.Hours`), so shifts spread over the day as a service's do.
A station no line calls at has none open and no jobs.

**Wages on top of upkeep** (X11, as ports). The recurring cost
`transport.stations` ("Stations: upkeep, staff and energy") books the drawn
stations' parts' upkeep (no staff share), their energy and the wages of the
staff actually hired (`StationBudget`, worked out by `StationStaffSystem`
about every two seconds and kept in `StationStaffBook`). Energy is the parts'
power × duty × the hours open, plus the area's kWh a year (open 20, enclosed
100, underground 200 × `cooling`) at the ruleset's one electricity price.
The staff's skill mix is 450/400/120/30 (cleaners, security and platform
staff; ticket and customer staff and technicians; supervisors and
controllers; managers). An old station's own upkeep stays in the transport
facilities' cost; the underground station's and the vacuum-tube station's
each fell from €1.2 million to €0.45 million a year when their wages came on
top.

**Old stations hire their flat jobs** (X10): their type's `jobs`, 6 for a
rail, main and high-speed station and 20 for the vacuum tube's, and
`legacy_underground_jobs` (10) for an underground station, which sets none.
They are hired for real and paid until the station is converted to parts.

**Staffed, unstaffed, closed** (`StationStaffState`, saved in the station's
`Staffing` byte, read with `StationStaffBook.StateOf`). A drawn station is
staffed when it has a staff point or a control room and somebody is hired for
it; the gate posts and the rest are hired only then, so a station with gates
and no staff point has none to check them. An old station is staffed while its
flat jobs are filled. A station no line calls at has no state (`None`). The
state decides:

- *assisted step-free* works while the station is staffed, or on a line with a
  guard or conductor where the region lets the train's crew assist
  (`PlatformRules.StepFree.OnboardAssist`, X9): `StationStaffing.AssistAvailable`;
- *an unstaffed underground station is closed* (D3) unless a driverless line
  with remote supervision calls there; surface stations stay open, and so do
  old stations not yet converted to parts, underground or not (they are only
  unstaffed, `StationStaffing.LegacyState`; Tiago, 22 Dec 2026);
- *gates stay open when nobody is there* (D5): `GatesChecked` is false, and
  the fares code adds `EvasionBonusBp` (15 %) to the evasion of those lines;
- *lifts and escalators work whatever the staffing* (D7,
  `StationStaffing.LiftsNeedStaff`).

A drawn station's lines are those whose stops are the station or whose calls
stand at its platforms (`LineCall`), and those given a fare mode there. The
walk reads the state (assisted boarding only while `Staffed`) and the lines do
(a closed station takes nobody on or off, "Lines at drawn platforms").

Tested by `StationStaffingTests` (.NET) and `StationStaffTests` (Unity). Fare
evasion counts `GatesChecked` and `EvasionBonusBp` since #1512 and #1549 ("Fare
checks per line" below). The station's card shows the state, the jobs filled, the
cost a month and the riders a day ("The station's card" below). Not yet:
freight yards' posts (D8, #1363).

### Fare checks per line (#1549, #1512)

Each bus, tram, metro and train line has a **fare check** (`LineFareCheck`,
Core/Transit/FareChecks.cs; on the line's entity as `TransitLineFare`,
Simulation/Transport/LineFares.cs): **gates** (a closed system: ticket gates
at its stations, staffed), **validators at the stop** (an open system:
validators at every stop, riders board at every door, inspections) or **on
board** (no station parts: the vehicles carry the validators), and on board
where riders board: **past the driver** at the front door or at **every
door**. A new line takes its mode's default in the game's region
(`platforms.fares`, [RULESETS.md](RULESETS.md): buses and coaches past the
driver, trams at every door, light rail validators, metro and main lines gates;
continental Europe's railways validators, Japan's trams past the driver, …);
the player changes it in the lines panel (four pictures in the timetable
section, the name, effect and the validators' cost a year on mouse-over;
`SetLineFareCheckCommand`). A vehicle without a driver cannot board past one:
a line checked past the driver whose own vehicle changes to such a one, by the
player or by auto-replace, is checked at every door (`LineFares.FollowVehicle`).
In a mixed fleet (#1577) each vehicle checks its own way
(`FareChecks.ForVehicle`): on a line past the driver, the driverless ones
board at every door with a validator at each, the driven ones keep past the
driver; evasion is the mean over the vehicles, and the lines panel shows how
many check at every door.

At each stop (`FareChecks.At`): a station with ticket gates checks every line
calling there at them, whatever the line's own check (they stand open while
the station is unstaffed, D5: the gates' evasion plus `EvasionBonusBp`); a bus rapid transit stop whose own boarding is off board
counts as gated; a line checking at the stop where a drawn station lacks the
part it needs (`StationPartChecks.JudgeFares`) goes **unchecked** there: the
lines panel's evasion warns and names those stops on mouse-over
(`LineFares.UncheckedStops`), and an old station rebuilt from parts and a
drawn street stop warn on their card too, as a drawn station does (`StationFareCard.Fill`).
Old stations not rebuilt from parts and old street stops have no parts known:
they count as fitted, as before. A station's own fare mode for a line (B4)
wins over the line's.

A **drawn street stop** (#1557) has ticket validators or none
(`StreetStopFlags.Validators`), one a berth at `street_stop_costs.validator`.
The street stop tool's options row chooses (validators where the region's new
bus or tram lines check at the stop, until the player picks), and the stop's
card adds or removes them later, the price on mouse-over
(`SetStreetStopValidatorsCommand`; adding is one undo, removing pays nothing
back). A street stop never has gates: a line checked at gates is checked at
its validators there (`StopFareEquipment.AtStreetStop`). Without them a line
that checks at the stop goes unchecked there and warns. Tested by
`StreetStopPlanTests`, `FareChecksTests` (.NET) and `StreetStopValidatorsTests`
(Unity). `StreetStopValidatorsView` draws the station part's model by each
berth's front.

- **Boarding** (`FareChecks.Boarding`, `StopBoarding.FareCheck`): off board,
  every door at `DwellModel.OffBoardFareFactor` (0.75) of a bus's boarding
  time; on board at every door 0.85 (`OnBoardAllDoorFactor`, a tap at the
  door's validator); past the driver the vehicle's own time, at the front door
  only. Vehicles that board at every door (trains, wide-door vehicles) take
  those shares over their own off-board figure, so a gated metro boards as
  before and a tram validating on board a little slower. The timetable's
  planned stop takes the check too (#1556, `BusService.PlanDwellsByFare`; the
  fleet estimates by `LineGeometry.Fare`): when the check changes, each leg's
  time changes by the difference at once.
- **Evasion** (#1512): the share of riders who do not pay under each check
  (`platforms.fares.evasion_*`: gates 2 %, validators 6 %, past the driver
  3 %, every door 10 %, unchecked 30 %; open gates add 15 %), the mean over a
  line's calls (`BusService.EvasionOf`), taken off every fare the line
  collects (`BusService.ChargeFare`). The lines panel shows it, marked where a
  station lacks the line's part. A station gaining or losing its staff has the
  lines built again (`StationStaffSystem.Refresh`), so evasion follows within
  moments (#1555).
- **Validators on board** cost each vehicle one by the driver or one at each
  door, at the price of a station validator (`station_part_costs.validator`),
  spread over ten years with its upkeep (`FareChecks.ValidatorYearlyCents`):
  for the city's own company's vehicles in service, each by its own type's
  doors (`FareChecks.FleetValidatorYearlyCents`), in the fleet's monthly
  line, and in the lines panel's costs.

A line of a save from before #1549 has no check: it runs as before (no
evasion, no validators, the stop's own boarding) until the player chooses one.
A load reads the checks before the traffic, which builds the running lines, so
they run with them from the first tick.
The stop card shows a picture of each line's check beside its badge
(`StationFareCard`). Tested by `FareChecksTests` (.NET) and
`TransportTests.ALinesFareCheckIsItsModesDefaultAndKeptThroughASave`.

**Monorail, ferry, cable car and funicular lines** (#1554) take the same
three modes (`MoverFareChecks`, `MoverFares`; `SetMoverFareCheckCommand`),
with the same pictures in the lines panel. A new line starts with its region's
default (`platforms.fares`: gates at the stations and piers); a funicular laid
in the street, which has no station, past its crew. "Past the driver" is past
the crew here, so cable cars and driverless monorails cannot take it. Their
stations and piers count as fitted; a monorail station the player put gates or
validators in goes by those (its gates count as checked: monorail stations are
not staffed yet, #1540). Evasion
comes off every rider's fare (not the cars' tickets on a car ferry). Validators
on board are priced as above, each vessel with two, a cabin one, a funicular
car two and a monorail two a car, in the kind's monthly upkeep (a funicular's
in its hourly cost). Their stops keep their type's own time, whatever the
check. Lines of a save from before it have none and run as before. Saved in
`transport.mover-fares`. Tested by `MoverFareChecksTests` (.NET) and
`MoverFaresTests` (Unity).

## The station tool draws platforms (#1389)

There is one station tool (#1362) for every kind of train and tram on track of
its own (metro, main line, commuter, high-speed, maglev, vacuum tube, light
rail and trams) at every level: on the ground, on a viaduct or in a tunnel.
Track inside a road's cross-section takes the street stop tool instead (C5):
pointed at a street, the tool says so. Its tile is in the Rail tab and is shown
in the Metro and light rail and the Trams tabs too; its row of pictures, with
the names on mouse-over, picks drawing, the platform's height (the region's
heights for the kind of track last pointed at, A5; none where the height is the
vehicle's floor, as for a maglev), narrower, wider or the kind's preferred
width again, removing a platform, and station parts (greyed until the parts
step, #1390, fills that mode: `StationTool.Mode.Parts`).

- **Drawing.** A press beside a track picks its segment and the side (the sign
  of (pointer − curve) · `Right(t)`, `PlatformGeometry.SideOf`); a drag along
  it sets the stretch; the release builds it. A platform starts at its kind's
  preferred width at the track's speed (`PlatformDrawing.StartWidth`); Ctrl and
  the wheel, or the row's buttons, change the width of the next ones. One width
  all along; the ends may taper (`EndWidth`).
- **Handles.** A built platform's outer edge is its width handle: drag it to
  widen or narrow the platform. Its ends drag along the track. An old
  station's platforms and landmark platforms are not reshaped.
- **What the preview says (E3).** The preview is the check the command runs
  (`StationQueries.Check`). Each stretch is green, amber where it warns and
  red where it is refused (a tight curve, a grade, a switch, too narrow for
  the speed, a height the region does not build). The card by the cursor gives
  the length and width, the price, the upkeep a year and the reason for the
  stretch under the pointer. Two platforms on one side of a track never overlap.
- **Price.** `StationPricing.PlatformCents` for the platform's length, its
  mean width (the tapered ends taken off) and its height, at its level: in a
  tunnel anywhere along it it pays the station box and systems, on a viaduct
  the widening (`PlatformBuilds.LevelOf`; the box is sized by the kind's
  `box_depth` and `box_extra_width`, #1390, `StationBox`). The
  city pays it; the scenario editor builds for nothing. A bigger platform pays
  the difference over what was paid; a smaller one gives nothing back.
- **What carries it (#1398, A12).** The tool and the draw and resize commands
  work out the platform's offer the same way (`PlatformSites.Offer`, judged
  and priced in Core by `PlatformOffers.For`): beside track on a **viaduct**
  the viaduct's deck is widened under it (`viaduct_widening` per mÂ² of the
  platform; curves are allowed, the platform's own radius limit decides),
  refused on an arch, cable-stayed, suspension or movable bridge (only
  viaducts and girder bridges widen), on a deck shared with another road
  or railway, and where the widened deck would run into another deck carried on
  the structure (#1539, `PlatformOffers.MeetsDeck`; a deck over or under it is
  not in the way, and no deck is added beside a track on the side a platform
  stands); the built platform then stands on a slab as deep as the
  viaduct's deck, and the tool's preview shows that slab (#1538). On **tunnel track** it brings a cut-and-cover box while the
  rails lie no deeper than `platforms.structures.cavern_below` (30 m) below
  the ground anywhere along it, and a **mined cavern** deeper (a
  `StationPartKind.Cavern` part of the same envelope, `cavern` per mÂ³ instead
  of `station_box`, with the station's systems; its roof is an arch under
  the box's roof line, drawn and checked against other works with the same
  curve, `UndergroundVolume.RoofAt` and `CavernShell`, so works may pass over
  its sides where they could not over a box, #1538); either is refused where the
  roof would not have 2 m of ground over it. Beside track in a **cutting**
  (ground 0.5 m or more above the rails at the platform's back) the slope is
  cut back: the ground is lowered to the rails over the platform and 0.5 m
  past its back, with the 1:1.5 slope beyond and never raised (the road
  grading's corridor, cut only), priced per mÂ³ dug (`station_part_costs.cutting`,
  â‚¬400 a mÂ³, the game's earthworks price); refused past
  `platforms.structures.max_cut` (20 m) of ground above the rails. The card
  by the cursor names the offer under the size, its price is in the cost and a
  refusal turns the preview red with its reason. The carrier is kept on the
  platform (`PlatformStructure`, saved in block `platforms.structure`); a
  resize beside a cutting counts the ground it dug before. Platforms drawn
  before, those of old stations not converted and of presets put down before
  #1537 have none and are carried as before (a box on tunnel track, nothing else). A platform on the ground whose back
  stands over an embankment's slope is walled down to the ground all round
  (#1538, `PlatformSweep.AddFooting`; drawn only: the ground is not raised
  and nothing more is paid). Tested by `PlatformOfferTests`,
  `PlatformOfferLooksTests` (.NET) and `PlatformStructureTests` (Unity).
- **Undo.** Each drag is one undo (`UndoKind.Platform`, 8): a drawn platform
  goes with its price back (refused while station parts stand on it or link
  to it); a reshape goes back to the shape before, with what it cost. The
  undo finds the platform by its deck's middle and the calendar millisecond it
  was built or reshaped (`NetworkBuilt` and a `PlatformResize` buffer on the
  platform). A platform drawn or reshaped in a cutting puts the ground back
  too (#1536), so the price refunded is what drawing it again costs: what its
  cutting changed is kept on it, sample by sample (`GroundRecord`,
  `PlatformCuttings`), for as long as the build can be undone, and ground that
  something else has moved or worked finer since stays as it is now. Where
  another platform's cutting has moved the ground since, those 8 m cells stay
  as they are until that one is undone, which then goes back to what this one
  found: two players may undo overlapping cuttings in any order (#1645). A cutting whose undo has run out,
  or whose platform was bulldozed, is there for good, and a later one over it
  goes back to it. Both are
  saved while they can be undone (block `platforms.undo`), so a player who
  joins within the minute undoes the same as the others. Tested by
  `GroundRecordTests` (.NET) and `PlatformCuttingTests` (Unity).
- **Drawn as a solid.** New platforms are drawn as a deck swept along the
  edge at their height, with a light coping strip and sides down below the
  rails (`PlatformSweep`, `PlatformView`), instead of the 20 m model sections,
  which old stations keep. Beside a maglev the deck stands at the cars' floor;
  where it is a metre or more above the ground (beside a viaduct, an elevated
  guideway) concrete columns carry it. Every 20 m of a drawn platform counts as
  a section for the doors and third rail (`TransportView.PlatformMiddles`,
  #1192, #1177).

Tested by `PlatformDrawingTests` (.NET: the side, the stretch, the widths, the
verdict under the pointer, prices by level, resizes, handles, the swept deck)
and `StationToolCommandTests` (Unity: the charge, the editor, overlaps, the
undo of a draw and of a reshape, an old station's platform).

## Island platforms and spreading tracks (#1397, plan I1)

The station tool's island button (`StationTool.Mode.Island`) draws an island
platform between two tracks: a press between them picks the nearer track and
the side the pointer is on, and the next railway or tram track across from that
side's platform edge, within 30 m (`IslandBuilds.FarTrack`); a drag along it
sets the stretch; the release builds it as one `DrawIslandCommand`. Both
tracks must be of the same kind of track (faces of two kinds, A13, wait for
later); a press between the two tracks of a double track laid as one segment
splits it (below).

- **Two faces.** An island is two `Platform`s, one beside each track, each
  half the island wide and facing the other, in one station; each names the
  other (`Platform.Island`, `IslandFaces`). Each face is judged by the same
  checks as any platform (radius, grade, switches, height, end room) but with
  the kind's island widths, the whole island against them (A9: on main
  lines, commuter and high-speed track twice the danger zone and the walkway
  between; `PlatformOptions.Island`, `PlatformPlan.WidthAtSpeed`). The island
  starts at its kind's preferred island width (`IslandPlan.StartWidth`); Ctrl
  and the wheel or the row's buttons change it. Where the tracks are further
  apart than that, the island fills the gap between them.
- **Spreading the tracks (A11).** Where the gap between the two edges is
  narrower than the island, the tracks are moved apart: both by half, else
  the one that can by all of it. Each moved track leaves its line with a
  reverse curve (an S-bend, d·(3u² − 2u³) across, L = √(6 R d) long, R the
  line's tightest curve for its speed, `RailRules.MinCurveRadius`), runs
  along the island and comes back the same way (`TrackSpread`); on curved
  track the curves are lengthened until they are wide enough. The preview
  shows the new line live (marked where it fits, red where it does not) and
  the card adds its price (`StationPricing.SpreadTrackCents`) and the
  earthworks. It is refused, with the reason, when the curves would run past
  a junction or the end of the track, would be too tight, or the new line
  comes too near other track (its track spacing), a road, a platform or a
  building, when the track is on a bridge, a viaduct or in a tunnel there,
  and when a platform stands beside the stretch that would move. The old
  stretch is cut out and the three new pieces laid with the track's own
  cross-section and vertical mode; if a piece cannot be laid the old stretch
  is laid again.
- **A double track as one segment (#1397).** An island between the two
  tracks of one segment (the usual main-line preset,
  `RailPresets.Compose(Heavy, 2, …)`) splits that stretch into two single
  tracks, one per track (`TrackSplit`: the same kind, gauge, power, rack,
  speed and the rest of the cross-section, `TrackSplit.SectionWith`). Both
  leave the double track's centre line with S-bends of the same length, so
  they part and meet again at the same two nodes, where the double track goes
  on as before and its junctions at the ends stay; each runs along the island
  at its own track's offset, moved out by half of what the island needs more,
  else the one that can by all of it (`IslandPlan.CheckSplit`). The island's
  first face is the right-hand track's. The same refusals as a spread apply
  (structures, junctions inside the stretch, a platform on it, room). The
  draw is one undo, as any island; undo leaves the split track as it is. Each
  single track keeps the direction its track had in the double track
  (`TrackSplit.TrackDirections`): one way each as before, so running side and
  signalling stay as they were; a two-way double track's tracks stay two-way.
  Laying the double track again for a resize keeps them too.
- **What the player set on the track stays (#1545, `TakenTrack`).** Track laid
  again for an island, moved, split or put back for a resize, keeps its speed
  restriction, its name, what is stopped at its ends, its conductor rail, and when it
  was built and what was paid for it (for a refund). A split gives each track the noise wall on its
  own side, and the pipes and cables under the double track to the right-hand
  track (`TrackSplit.Half`, `TrackSplit.Twin`). Where stretches of different
  restrictions are laid back as one segment, the lowest holds all along it
  until the track is cut again, when each stretch gets its own back.
- **Resizing (#1397).** In island mode the handles reshape an island, both
  faces together: an end drags the length along the track, the middle the
  width (`ResizeIslandCommand`), with the same live preview and price as
  drawing. The tracks are laid again as they were before the island
  (`IslandBuilds.BaseOf`: the moved pieces back to one line, through plain
  nodes into the rest of the track where no other platform stands, a split
  back to the double track) and moved or split again for the new island; an
  island between tracks as they lie is reshaped in place. It is refused with
  the reason when parts stand on an island whose tracks are laid again, and
  when the new island would not fit; if laying again fails part way, the faces
  are put back on the nearest track (else the island is removed). Shrinking gives nothing back; growing
  pays the larger faces and any new move. A resize is not undone. Side
  platforms keep their own handles outside island mode.
- **Lines.** A line calls at either face; of the two, it picks the one on the
  track its trains keep to there (`CallPlatform.RunningSide`,
  `LineCalls.OnRunningSide`, the kind's running side on that track,
  `SegmentSides`), then
  as before. Its trains stop by the face beside their track.
- **Walking and parts.** The two faces are one floor: a staircase or lift
  reaching one reaches the other (`StationWalks`). A part on an island may
  stand across both faces and keeps the clear width from both edges
  (`PartPlatform.Island`); parts and canopy columns go down the middle unless
  placed elsewhere. A part is checked against those on the other face too
  (#1546, `StationPartChecks.FromOtherFace`), so two never stand on each other.
- **Removing and undo.** Removing either face removes the island (refused
  while lines call at either face). Each drag is one undo as a platform
  (`UndoKind.Platform`): the island goes with its faces' price back and the
  ground their cuttings dug put back (#1609); the tracks stay where they were
  moved, and what moving them cost is not given back.
- **What carries it (#1609).** Each face brings what a side platform does
  there (`PlatformSites.BuildIsland`: a viaduct's deck widened, a box or a
  cavern, a cutting), dug beside the track where it stands once moved. A
  resize digs what is left, and what was dug before counts in its price. The
  near face is dug first and the far one's volume and price are what is left
  then (`Terraformer.MeasureCorridorAfter`), so the slope both would cut is
  counted once (#1709). The card names what carries the faces and their upkeep
  a year, as a side platform's does. An island is refused where a side
  platform is, with the same reason (a cutting too deep, a bridge that does
  not widen or a shared deck, a box too shallow or too deep):
  `PlatformSites.OfferIsland` judges both faces for the preview, the drawing
  and the resize, before anything is moved, dug or paid. An island already
  standing past a limit stays; its resize is judged as a side platform's.
- **Saved** in the platform's block `platforms.island` ([SAVES.md](SAVES.md):
  the other face and whether its track was moved or split, version 2);
  a face whose other face did not load becomes a side platform.

Tested by `IslandPlanTests` (.NET: the reverse curves, their length, radius and
price, both tracks or one moved, the far face, the island widths, refusals,
the line's choice, parts across an island, the split of a double track) and
`IslandCommandTests` (EditMode: built, saved and removed whole, tracks moved,
a double track split, resized shorter in place and longer and wider with its
tracks moved again).

Not yet: faces of two kinds (A13); a resize is not undone.

## Old stations and imported ones as platforms (#1396)

Every pre-modelled rail station (the 160, 240 and 400 m surface stations and
the underground ones) has **legacy platforms**, so lines, stopping and walking
have one code path (A4, E5). `LegacyStations` (`Simulation/Stations`, with the
Unity-free `Core/Transit/Platforms/LegacyPlatforms.cs`) gives each one a
`Station` that stands for its facility and platforms worked out from today's
geometry:

- a **surface** station's are the same 20 m sections the building lays
  (`StationPlatforms`: beside the track that runs past its front, and the twin
  across the line where the same track serves it), joined into one platform for
  each unbroken stretch of one track and side; a section with no track beside
  it breaks the platform in two or is not there;
- an **underground** station's are the box's two sides, as long as the type's
  platform, centred on it, 6 m wide at the box's 1,000 mm; its stair heads
  become `StreetEntranceStairs` parts of the station, below the street, linked
  to its platforms (so walking can use them).

They are marked legacy and exempt and have no cost; lines pass no height for
them, so **an old station keeps today's step-free result** (X18) until the
player converts it. They are not reshaped, and not drawn by `PlatformView`: the
building still draws its own sections. The track under them stays free to
change, as it always was (`PlatformGuard.Guarded` leaves them out: no refusal
to remove, split or rebuild track, no refusal of a faster train; their
sections go when their track does). The game works them out when a game opens,
or when track is laid or a station placed (`LegacyStationSystem`, once for each
road or facility change, for stations that have none); a station already made
is never made again, so lines keep their platforms. Removing the station takes
its platforms, entrances and station with it. They are saved as any platform.

**Import** (E4): a rail stop of an imported line is a station placed beside the
nearest track (underground where it runs in a tunnel), and its platforms are
exempt ones of the line's first train's length (the type's, where that is
shorter), beside the track as the old station lays them. The real outline of
OpenStreetMap's platform (#1320) still only gives the stop its side; drawing the
platform on it is later work.

**Convert to preset** (A4, X3, `LegacyStations.Convert`, `ConvertStationCommand`,
`platform convert`): the pre-modelled building stays until the player converts
it, free. The preset whose `replaces` names the facility's type
(`StationPresets.Convert`, #1381) is fitted to the track, the legacy platforms
go and the preset's platforms and parts stand in their place, their value the
sum of the parts (X3). The facility entity stays, because lines stop at it: the
new station keeps standing for it (`Station.Facility`), the building is no
longer drawn (`TransportView`), staffed or counted (`StationStaffSystem`: the
parts are), an underground station's box and stair heads are dropped, its price
is zeroed, and lines pick their platforms again. A station is *converted* when
it stands for a facility and none of its platforms is legacy. The card action is
offered where `LegacyStations.CanConvert` (a preset rebuilds the type): one
picture button on the old station's stop card, beside its step-free mark, its
name on mouse-over (`StationAccessCard.FillConvert`); a type no preset rebuilds
is refused. `platform list` lists every station with its platforms, the legacy
ones marked.

**Walking at old stations** (#1391, X18): an old station not converted keeps
today's way in, its facility's stair heads (`BusService.StopAccess`), and its
riders board at any of its platforms, so trips there do not move; its
`StreetEntranceStairs` parts are kept for the walk graph after conversion. A
converted station walks through its preset's parts like a drawn one, under its
facility's stop key (`StationWalks.StopKeyOf`), its calls board at their
platforms, and it opens only as a drawn one does (the shipped underground
preset has two stair heads, each linked to both platforms, so two separate ways
out; `StationPresetTests.ConvertedStationsOpen`).

## Lines at drawn platforms (#1392)

A line's call still names a station: a drawn station, or an old station's
facility whose station has platforms (the legacy platforms, A4). Clicking a
drawn platform with the line tool takes its station (#1764): every platform of
the station under the cursor is outlined first, green, or red with the reason
in the hint when no vehicle of the line's kind can call there (too short,
another kind's limits, not open). One look-up gives a stop for a point
(`TransportEditor.FindLineStop`): the nearer of an old stop and a drawn
platform. The line tool, the wizard's ends and added stops, the lines panel's
stop list, lines asked of the state (a drawn station is the state's when its
track is), `bus line` and `bus stops` all use it. For each call the line keeps the platform its trains stand at
(`LineCall`, beside the line's stops and in their order,
`Simulation/Stations/LinePlatforms.cs`; the Unity-free rules are
`Core/Transit/Platforms/LineCalls.cs`):

- **The game picks** (A1) a platform that takes the line's trains: one whose
  track runs the way the trains come through the station first (a train going
  east stands at the eastbound track's platform where there is one), then the
  freest (fewest other lines), then the shortest that fits (longer
  ones stay free for longer trains), then the first drawn. It **keeps** it
  while it still takes the line; one removed, or no longer taking the line
  (longer trains, a new end), is chosen again when the lines are next built,
  and so is one on a track against the line's way once a better one is drawn.
  A line there and back has a platform for each way at every stop but its
  ends.
- **The track's direction never refuses a line** (#1764). The player need not
  know which track runs which way, so a station with a platform beside the
  other track only still serves the line. Trains stand at the platforms' own
  tracks wherever there is a way (round a loop, over a crossover). At a stop
  they cannot reach or leave so, the station's other tracks (the same kind of
  track side by side with the platform's, within `StopReach`) serve too, as at
  an old station: the train comes in on one, level with the platform, changes
  ends and leaves on the other (`BusService.OtherTracks.cs`). Only the stops
  that need it get this, found when the lines are built. A terminal's trains
  keep to its own tracks (#1760). Tested by `OtherTrackServiceTests` (Unity).
- **The player pins** another (`PinLinePlatformCommand`, `bus pin`): kept
  whatever happens to the others, until unpinned; a pin the platform refuses
  is refused with its reason, and so is one on a track against the line's way
  where the station has a platform on the right one.
- **What a platform must take** (`LineCalls.Judge`): trains no longer than
  it (with the 0.5 m allowance for buffers); a line of another kind than the
  platform's track judged by its own kind's limits too (A6: a high-speed line
  at a main-line platform on a tighter curve than high-speed platforms take
  is refused there); where the line ends (its first stop, and the last of a
  line there and back) the platform no steeper than the parking grade of
  either kind (A7: a warning while drawing, a refusal now, as for freight);
  airlocks for a vacuum tube line (A17: an airlock part on or linked to the
  platform); and screen doors laid out for the platform's first line (P2:
  the lowest-numbered line calling there; a line whose cars are another
  length, by more than half a metre, or have another number of doors is
  refused). A landmark's or imported platform (exempt) warns instead.
- **The line tool checks every platform** of every stop when a line is made,
  its stops or vehicle change, a unit is coupled or a mix is set: it says the
  longest train the line can take and which stop's platform sets it, and
  refuses longer trains ("Stop 3: The trains are longer than the platform.").
  The lines panel shows it beside the train's units: a ruler and the length,
  amber when the line's own trains are longer; the stop that sets it on
  mouse-over; the button coupling one more unit is refused before the click
  where that limit is passed. `RailStations.Fits` stays only for stations
  without drawn platforms.
- **A raised top speed** (A8) is refused where a platform the line stands at,
  or another beside that track, would be too narrow for trains passing at
  the new speed (no faster than the track's own limit).
- **Where trains stand**: centred on the platform's middle, on the track
  beside it (its edge's own track), so every door is at the platform
  (`BusService.Platforms.cs`); not on the station's point. Stops without
  drawn platforms (bus and tram stops in the street, old stations not yet
  given platforms) are not touched, so their vehicles stand where they did.
- **Trains at the end of a track** (#1749) set off with their whole length on
  it. A leg starts at the train's front, half its length past the middle of
  the stop; where that leaves its last wagons past the buffer stop, the train
  appears that much further along its way (`BusService.StartAhead.cs`), beyond
  the points if it stands across them, never on them. Its route still begins
  at the stop, so it holds the track, points and level crossings under its
  tail, and it waits until all of them are clear. At the map edge trains do come from beyond the end: nothing changes
  there. Tested by `TrackEndTrainTests`.
- **Boarding**: the platform's height (its own, or its kind's default; an
  old station's platform keeps today's answer, X18) and its screen doors'
  time (`psd_dwell`) go into each stop's `StopBoarding`, for the steps and the
  dwell, and into the timetable's planned stop.
- **A platform lines stop at is not removed** (#1392, Tiago 22 Dec 2026): the
  remove command, the station tool's remove mode (the platform is marked, not
  red, and the card names the lines) and the undo of its drawing refuse it
  while any line's call names it, chosen or pinned, either way ("Lines 3 and
  7 stop here: re-route or pin them elsewhere first.",
  `LinePlatforms.RemovalRefusal`). A platform taken by force (water over its
  track, the ground giving way, `PlatformGuard.NoticeForcedRemoval`) still
  goes, and its lines pick another when they are next built.
- `bus platforms <line>` lists the platform of each call and the longest
  train; `bus pin` pins one ([COMMANDS.md](COMMANDS.md)). Saved with the
  lines (`transport.facilities` version 19, [SAVES.md](SAVES.md)); older
  lines pick theirs when the lines are next built. Tested by
  `LineCallsTests` (.NET) and `LinePlatformTests` (Unity).

**A street line at a drawn station** (#1516): a tram or bus line there and
back that calls at a drawn station too still finds the stops across the
street from its street stops (#1321), and calls at the station both ways, at
the platform of each way (`LineCall.Platform` and `PlatformBack`).

**The station's card** (#1576, #1511). A click on a drawn station's platform or on
any of its parts opens the card a stop has (`TransitStopInspector`, with
`StationCard` for what only a station has); so does a click on an old or converted
station's platforms, whose card is its facility's. Underground platforms and parts
answer a click only while the underground view is on; a monorail's station keeps its
own card (`LineStationInspector`). The card shows, in pictures with the words on
mouse-over: whether it is not open yet and why, its staff (staffed, unstaffed or closed,
the jobs filled) and its cost a month, riders a day and those turned away, the
accessibility mark, the crowding warning, each platform with its length (width,
height and people waiting on mouse-over; amber or red when crowded), its parts
with how many of each, the lines calling, departures and changes. Beside each
line are the station's platforms as numbered buttons, once for each way
(an arrow before each) on a there-and-back line: the lit one is where its trains stand, a click pins the line
to a platform, and a click on the pinned one (a bookmark) lets the game choose
again (`PinLinePlatformCommand`). A platform that does not take the line is greyed
with the reason (`LinePlatforms.PinRefusal`). Tested by `LinePlatformTests` (Unity).

**Riders board at the call's platform** (#1391, #1392): `BusService.BuildGraph`
gives the journey planner each call's platform (`TransitGraph.SetCallPlatform`,
by the platform's place in `StationQueries.PlatformsOf`, `PlatformStop.Index`),
so riders walk to it through the station and board and get off there only.
Assisted boarding holds the trains there (`PlatformStop.AssistSecondsPerBoarding`,
set from the walk graph and the worst of the line's vehicles by
`BusService.SetAssist`, in the planned stop and the dwell), and the access mark
counts the vehicles of every line calling at each platform.

**Open and closed stations** (#1362, #1377): a line calls only at an open
station. The line tool refuses a stop whose drawn station is not open (an
underground platform without a way to the street or a second way out,
`StationPartPlacer.Opening`: "Stop 2: …", `LinePlatforms.NotOpen`); an old
station's legacy platforms are not judged (X18). A station that stops being open
or is closed for want of staff (D3) while lines call there is not taken out of
the lines: the trains still run through on their timetable, but the journey
planner has no stop there (`BusService.ClosedStops`), so nobody boards or gets
off until it opens again. The staff system builds the lines again when a
station's state changes, and every platform or part drawn, moved, linked or
removed does too (`StationEditor`), so walk graphs, marks and opening follow.

**Screen doors** (P2): one door layout (`DoorLayout`, shared with the parts):
each platform's screen doors are laid for its lowest-numbered line
(`LinePlatforms.LayScreenDoors`, onto the parts with
`StationPartPlacer.SetScreenDoorLayout`) whenever the lines are built; a line
whose cars are more than half a metre longer or shorter, have another number of
doors or wider doors than the openings is refused there.

**Walking inside stations and step-free routes (#1391, plan P5).** Each
station has a small walk graph (`Core/Transit/Platforms/StationWalk.cs`, built
from its platforms and parts by `Simulation/Stations/StationWalks.cs`; nothing
saved, it is built again at each transport rebuild):

- **Nodes:** each platform (at its middle), each way in from the street (a
  street entrance, a stair head, an end ramp's foot, a unit entrance, and a
  building, concourse or hall at street level; a preset's station building,
  `unit_facade`, too, #1605, but it opens straight only onto platforms on the
  ground: one in a tunnel or on a viaduct needs its own stairs, escalators or
  lift, `StationPartChecks.OpensOnto`), and the spaces inside
  (footbridges, underpasses, concourses over the tracks).
- **Ways**, timed by kind (`WalkTimes`, constants until tuned in play):
  walking 1.3 m/s on the level; stairs at 0.3 m/s up their rise plus 2.5 m at
  each end; escalators along their length at 0.75 m/s; a lift's 30 s mean wait
  and 10 s of doors plus its ride at 1 m/s; ramps at 1 m/s; a foot crossing's
  walk plus 10 s for its lights. A climb joins the first two things it links;
  linking one only, it leads from there to the street at its own place (a stair
  from a platform up to a road bridge). A space joins what it links on the level;
  a foot crossing joins every pair.
- **Step-free:** lifts (they stay open, D7), level walks, foot crossings and
  ramps no steeper than the access ramp (`ramp.max_grade`, 1:12; an end ramp
  at the 1:8 end grade is not). Stairs and escalators are not.
- **Luggage and prams** (#1520): of the riders who do not need step-free ways,
  a share (`platforms.step_free.luggage_share`, 8 %, the same people every
  time) take every way but climb stairs `luggage_stairs` times as slowly (2)
  and stand on escalators (0.5 m/s): `WalkEdge.LuggageSeconds`, so with a lift
  near they may take that instead.
- **Ticket gates** (#1520): a station with gates that are checked adds
  `platforms.fares.gate_seconds` (4 s) on the way in from the street
  (`StationWalk.GateSeconds`); nothing on the way out, nor while the gates
  stand open. A change between platforms inside the station, or between stops
  of one hub, passes no gate; any other change to the station does.
  `StationWalk.GateSecondsInto` is the one rule, for the routes and for the
  changes on a stop's card (#1613, "Waits and changes on a stop's card").
- A platform no way reaches has no access (A3): nobody boards there. An old
  station's platform that no part reaches is reached at its middle, step-free,
  as today (X18).

**Boarding for step-free riders** (`StepFreeBoarding.At`, A5, X9, X18) at a
drawn platform: *level* when the platform's height (its own, or the kind's
first) is within `step_free.vertical` of the vehicle's step-free floor (its
accessible door group's, less its kneel), on a platform straight or no tighter
than `step_free.level_min_radius` unless the vehicle has a gap filler or a
sliding step; a mini-high part makes the platform level for one door. Kinds
that board by ramp (buses) are level when the vehicle is step-free and the
kerb reaches `ramp_min_kerb`; kinds that board by lift (coaches) are assisted
with a lift, else not step-free; kinds whose height is the vehicle's take its
`step_free`. Otherwise boarding is *assisted* while the station is staffed
(its staffing state is `Staffed`, #1377; not unstaffed or closed) or where the
train's crew help (`step_free.onboard_assist`, true in every region of
core.rules, on a vehicle with crew: a driverless train has nobody to put out the
ramp, `StationStaffing.AssistAvailable`), and *not step-free* without either. An
old platform, and every stop that is not a drawn station (street stops, old
stations, today's underground stations), keeps today's answer: the vehicle's
own `step_free`.

**The journey planner** (`RouteGraphBuilder`) reaches a drawn station through
its entrances (linked to the nearest street corners), never at its middle, and
boards each call at its platform (the lines lane's `LineCall`, given with
`TransitGraph.SetCallPlatform`; a call without one boards at any platform).
Changes between platforms of a station run through its graph; in a hub, a
platform joins the hub's transfer node. A share of travellers,
`step_free.share` (0.05: about 5 % of trips, B2), need step-free access: the
same people every time (a hash of household and person). Their trips
(`RouteQuery.StepFree`) take only step-free ways and level or assisted
boarding; an assisted boarding adds `step_free.assist_seconds` (60 s, X14) to
their wait, and they find no route through stations with steps only, so they
go another way. Each assisted boarding also holds the train: `StopBoarding`'s
`AssistSecondsPerBoarding` (the share × 60 s for each person boarding) adds to
the dwell where boarding at the platform is assisted (the lines lane passes it).

**The accessibility mark** on a station's card (`Station.Access`, saved with
the station; `StationWalks.RefreshMarks` at each rebuild): *step-free* when
every platform has a step-free way from the street and level boarding for the
vehicles calling there, *step-free, assisted* when some board assisted,
*partly step-free* when some platforms do neither, *not step-free* when none
does. A platform no line calls at yet counts its way only. The station's card shows
the mark (`StationAccessCard`). A part standing on
a platform reaches it only when it is a way off it (stairs, escalator, lift,
ramp, a crossing, an end ramp), as the station's routes to the street count it
(`StationPartPlacer.WalksFrom`); anything else reaches a platform by its links. Tested by
`StationWalkTests` (.NET) and `StationWalksTests` (Unity).

Not yet: capacities on stairs, escalators and lifts and crowding in the walk
graph (A14, the stairs' part: platform crowding itself is in "Platform crowding" below).

**Pricing functions (#1395, #1378 on station track).** `Core/Transit/StationPricing.cs`
turns the tables into prices, in cents at the 2024 EU level made regional
by `price_factors` (X7, X8); it makes no entities and draws nothing, so the
tool, the station base and the presets all call it:

- a platform by length, width, height and level (`PlatformCents`): edge and
  deck by the height factors, a viaduct's widening per m² when elevated,
  or the station box per m³ and the station systems per metre when
  underground (`StructureCents`, `StationSystemsCents`; signalling is not in
  the systems, X6); `PartCents` and `PartUpkeepCentsPerYear` price any other
  part by its measure; `SpreadTrackCents` prices track moved apart for an
  island;
- a turnout (`TurnoutCents`): its track hardware at 2.5 times its length of
  track (X5; it was 3 times, with the point machine in it) plus a `point_end`
  with the markups, plus `ohle_over_turnout` on wired track;
  `TurnoutUpkeepCentsPerYear` keeps 3 % of the hardware (S5) and the items'
  own upkeep. The track editor charges this when a drawn railway branches
  off track (`RoadNetworkEditor.TrackRoom.cs`) and adds the upkeep to the
  plan's;
- signalling: `StationPricing.Count` counts main, distant and shunting
  signals, point ends, sections (one per signal and point end) and the one
  interlocking from lanes described as `SignalLane`, with the rules the
  signals are drawn by (`TrackEnds`, `HomeSignals`), so the price and the
  picture agree; `SignallingCents` and `SignallingUpkeepCentsPerYear` price
  the counts, with a relay interlocking option; `TrainProtectionCents`
  (ETCS) and `CbtcCents` price per metre;
- the markups of S6 (`WithMarkups`; inside `SignallingCosts.ItemCents`): 20 %
  design always, 30 % more where the work is on a line with timetabled
  service. The track editor applies the second by itself (#1532,
  `RoadNetworkEditor.TrackInService`) when the track a branch is built on,
  or track joined to it, has a line that calls at a drawn platform there or
  runs over it; beside idle track a branch pays design only. The price in
  the preview has it in. The turnout's point end and overhead line are the
  signalling items the track editor charges, so those are what it raises;
- a station preset never includes the throat (X4): `IsThroatItem` names the
  items a preset must leave to be drawn and paid separately.

`StationPricingTests` tests it in .NET.

## Platform crowding (#1399, A14)

A drawn platform holds only so many people (`Core/Transit/Platforms/PlatformCrowding.cs`,
Unity-free; tested by `PlatformCrowdingTests`). The waiting area is its length times its
mean width less the danger zone at its track's speed (`WaitingArea`); 35 % of the
people waiting stand on the busiest 25 % of it, near the stairs
(`platforms.crowding.busy_share`, `busy_length`), so that stretch sets the space a person has
(`CrowdingRules.BusiestSpace`) and with it the band. Those two figures are a platform's with
one way in. Where its stairs, lifts, ramps, crossings and entrances really are
(`StationWalk.AccessPoints`, `StationWalks.AccessesOf`) sets its own (#1534): a stretch of `busy_length`
lies round each way in, overlaps counted once, and the people drawn to the ways in share
themselves out over all of them (`PlatformCrowding.AtAccesses`). So stairs at both ends
hold more people than two side by side, and with ways in all along the crowd is even:

| m² a person on the busiest stretch | Band | What happens |
| --- | --- | --- |
| 0.93 or more | Comfortable | nothing |
| 0.93 to 0.45 | Slower | each boarding takes `slower_extra_seconds` longer (0.25 s) |
| 0.45 to 0.28 | Crowded | `crowded_extra_seconds` longer (0.5 s), and the warning on the station's card |
| under 0.28 | Full | nobody more goes onto the platform |

`Capacity` is the most people before the platform is full (about 2.5 a m² of waiting area).
`StopQueues.SetPlatform` gives the places of a line's round that call at a platform its area and its
station's concourse area (set by `BusService.SetWaitingRooms` whenever a line is built; not saved:
the queues' contents are saved as before and the capacity is worked out again). Lines calling
at one platform share it. `StopQueues.TryEnqueue` decides where a rider waits: on the platform
while it has room; then in the station's concourse (its concourse parts' area at 0.93 m²
a person; they still board when their train comes); with none, or when that is full too,
they are not queued and go as people turned away by a full platform (`BusService.TurnAway`, #1533): counted
by line, by station and in the day's trips, apart from those who gave up waiting. The dwell of a
stop grows by the band's seconds for each boarding (`StopBoarding.CrowdingSecondsPerBoarding`,
`BusService.BoardingAt`). An old station's legacy platform has no area and no limit, and stops
that are not platforms are not touched: they behave as before. The station's stop card shows
"Crowded platform" or "Platform full" (`StationCrowdingCard`), and the riders turned away today, yesterday's on mouse-over.

Not yet: crowding on the stairs and in the concourse itself (the concourse is a waiting room
with a size, not a walk graph with flows); an island platform's two sides counted apart.

## Street stops drawn along a lane (#1401, #1404, C1–C11)

Bus and tram stops in the street are drawn with the street stop tool (`Presentation/Transport/StreetStopTool.cs`; a tile
in the Buses tab and one in the Trams tab, C5): press on a street and drag along it. The plan is Unity-free
(`Core/Transit/StreetStops/StreetStopPlan.cs`, tested by `StreetStopPlanTests` in .NET):

- **Buses** (C7) stop in the lane under the pointer (the kerb lane when the pointer is on the pavement), only in a lane
  buses drive in, and only the kerb lane on its side (parking, a cycle lane or a buffer may lie between it and the kerb)
  or a lane beside a median they board from (layout Median). A one-way street has a kerb lane on both sides, so its left
  kerb takes a stop too. Every stop, of every layout, keeps `platforms.street_stops.stop_line_distance` (15 m; core.rules' regions
  set 3 to 50 m, #1563; Tiago, 23 Dec 2026, #1403) from the stop line of a junction (three or more streets) at either end of its
  street, beside being kept off the junction itself; a bend or a dead end needs no distance.
- **Trams** take the form under the pointer as the old stop tool did (#1262): at the kerb, a boarding cape, an island
  beside the track or a platform between the tracks (layouts Kerbside, Cape, Island, Median). A street without tram track
  refuses.
- **Berths** (C8): the length divided by the longest vehicle and the gap (`platforms.street_stops.berth_gap`, 3 m); the
  longest vehicle is the longest of the lines calling at an old stop drawn again, else 12 m for a bus and 30 m for a tram.
  A stretch shorter than the vehicle warns (its last doors stay shut). Buses stand front to back from the stop's front
  (the end they run towards, where the pole stands), and further buses queue behind (`StopBays`); trams at a drawn stop
  take its berths too (`StopBerths.ForTrams`), the first with its front at the far end (`BusLineInput.StopFronts`), not
  centred as at an old stop. Where trams and buses share a stop, and at capes, the berths counted so set the price of
  the validators, and the card says "at least" that many at once: the length decides how many stand there ("One row of
  berths" below).
- **Judgements** (E3): the waiting room's width against the kind's side platform (A15: the pavement at the kerb, the
  cape, island or median), a median used from both sides at least `platforms.street_stops.median_min_width` (2.0 m,
  C10), the street's grade against the kind's on-street limit; green, amber with the reason, red refused, with the
  price, the form, the length and the berths on the card by the cursor.
- **Markings** (bus stops): a bar across the lane at each end and a dashed line along its far edge, priced per metre
  (`street_stop_costs` key `markings`) and painted white on the road (#1550, `StreetStopDrawing.Paint`: 1 m dashes and
  gaps, just inside the lane's edge); nothing on a surface paint does not hold on (grass, gravel, ballast).
- **Price** (#1385): the pole or the shelter, the markings, and for a cape, island or median its platform (edge and deck)
  and an island's extra; old stops stay free.

A drawn stop is still a bus stop `TransportFacility` (lines, fleets, the way back and kerbside holds work as before),
with a `StreetStop` component (`Simulation/Transport/TransportEditor.DrawnStops.cs`): the road segment, the stretch along
it, the strip, the side, the way vehicles run, the layout, who calls, the berths, the place across and the waiting
room's width. The stretch follows its road when the road is split (as drawn platforms do), or cut for a roundabout
whose ring does not reach it (#1608); a road removed takes the
drawing away and the stop is an old street stop again where it stood. `DrawStreetStopCommand` builds it, refused where
another drawn stop is in its way, checked as a placed stop for a new one, and undone within the minute
(`UndoKind.StreetStop`; the undo of an old stop drawn again carries where it stood and what it was, so it applies only with
its sender's proof, `UndoLedger`). One an area bulldoze took is put back as it was drawn, its own crossing too (#1552,
`StreetStopDrawings`, tested by `StreetStopRestoreTests`).

**The street changed under a drawn stop** (#1401; `StreetStopPlan.Refit` in `Core/Transit/StreetStops/StreetStopRefit.cs`,
tested by `StreetStopRefitTests` in .NET; `TransportEditor.StopChanges.cs`). When the street's cross-section changes in
place (the lane editor, a street rebuilt as another kind, a landmark's deck, the undo of any of these), the stop keeps its
lane or track, the parking lane it took and its place across, and moves with its kerb, island or median. The lane is found
by its rank among the lanes of its kind (buses drive in it, or tram track) and way, counted from the side the stop boards
on, so a change and its undo come back to the same lane. A change that leaves the stop without its lane, layout, kerb or
the parking lane it took, that makes its waiting room or the footway beside its ramps too narrow, or that puts traffic
between the kerb and the track of a stop built without the tram stop signal, is refused with the reason: remove the stop
first (as drawn platforms refuse theirs, #1388). So is one that brings two stops together that are clear of each other now
(`StreetStopPlan.RefitTogether`, by the rule of "Beside another drawn stop" below): with a kerb stop and a median stop in
two lanes of one way, neither lane can go. Two that met already, in an older save, do not stop a change.

**Who calls**: a tram line cannot call at a stop drawn for buses alone, and an old stop trams call at cannot be drawn again
for buses alone. An old stop bus lines call at can be drawn again for trams alone, with a warning (both at one kerb: #1565).
The lines that call at an old stop are those it is a stop of and those there and back that find it across the street from
one of theirs (`TransportEditor.LinesCallingAt`; a line with its own stops for the way back calls at those only). It asks
the stops and streets, not the running service; the tool keeps the answers while no stop, line or road changes
(`TransportEditor.StopCallers`), a command always asks afresh. Their vehicles also give the berths, the height and the step-free answer.

The tool's preview is judged as the command judges it (`TransportEditor.AskStreetStop`): the plan, and for a new stop the
place too (unlocked, on the map, stopping allowed there, nothing in the way). A click without a drag draws the usual
length round the pointer (12 m for buses, 30 m for trams); where the street's end, a junction's distance or the ramps cut
it at one end, it moves along the street to keep its length if there is room (`StreetStopStretch`). A drag is drawn as it
was dragged.

**Beside another drawn stop** (`Core/Transit/StreetStops/StreetStopOverlap.cs`, tested by `StreetStopOverlapTests` in
.NET): two stops of one street clash when one would stand on the other's platform (the same pavement, or a cape, island
or median of one over the other's) anywhere along its **raised stretch, ramps included**, or when their boardings meet
and their vehicles stand in the same strip (track used both ways may have a stop on each side). The other kerb and the
other half of the street are free. A **median takes a bus stop on each side** (C10): the second is judged as one used
from both, at least `median_min_width` (2.0 m) wide. A tram platform between the tracks serves both already, so nothing
else stands on it or stops on either track there. The two stops of a median are each other's way back though
they stand back to back (#1579, `OppositeStops`): a line there and back lists one, and its buses call at each from the
roadway of its own way (`TransportEditor.MedianWay`), as both are as near.

**Who calls is what was drawn**: a stop drawn for buses on a median is a bus stop also where the median lies beside tram
track and its place alone would read as a tram's island (`TransportEditor.OnBusMedian`): bus lines call there, tram lines
do not, no lane is bent round it and it is not drawn as a tram stop. A drawn cape, island or central platform is as long
as drawn, whatever calls there, for the lanes and the model alike (`TransportEditor.PlatformLength`): raised paving
lengthens the 30 m model, and a shorter platform has it shortened.

**Old street stops** (#1404, C11): a bus stop on the street without a drawing is worked out from where it stands, as
before (#1262, #1322), keeps working and is **not step-free**: a rider who needs step-free access does not board there
(`StreetStopAccess`, `TransitGraph.Stop.Street`, set for every street stop by `TransportEditor.StreetBoardingOf`; lay-bys,
interchanges and busway stations with level boarding are as they were). Drawing over one draws it again: it moves to the
drawn place and keeps its lines, and a pole or a shelter becomes the one picked and paid for (undo puts the old one back).
A drawn stop is not step-free either until the island and kerbside stops (T2 #1402, T3
#1403) give it step-free boarding (`StreetStopFlags.StepFreeBoarding`, then judged by `StepFreeBoarding.At` at its
height: a bus by its ramp, a tram level; kerbside stops and capes, #1403, and island and median stops, #1402, below).
Not yet: reshaping a drawn stop. Buses at tram islands and capes (C2): below, #1558.

**Kerbside stops and capes** (#1403, T3; C1, C9; `Core/Transit/StreetStops/StreetStopKerbside.cs`, tested by
`StreetStopKerbsideTests` in .NET). The street stop tool's options row picks **step-free boarding** (the default) or **a
plain kerb**:

- **Raised boarding**: a kerbside stop's kerb, or a cape's platform, is raised to a height from the region's street
  heights for its kind (`platforms` `bus.heights`, `tram.heights`: the one nearest the floors of the vehicles of the lines
  at an old stop drawn again, else the region's first), with a **ramp beyond each end of the boarding length** (C9), as
  long as `platforms.ramp` makes the rise (1:12 with landings: 2.2 m for a 180 mm bus kerb, 3.6 m for 300 mm). The ramps
  lie inside the street between its junctions (they may lie in the stop-line distance): where there is no room the
  boarding is drawn back. Priced as `boarding_kerb` per metre at the kerb (a cape's platform is its own part) and two
  `ramp`s. The stop is then step-free (`StreetStopFlags.StepFreeBoarding`, `StreetStop.HeightMm`), judged by
  `StepFreeBoarding.At` at that height.
- **Clear footway** (C9): beside a kerbside ramp (`platforms.street_stops.ramp_width`, 1.5 m; core.rules' regions from 0.915 to 2 m, #1563) a footway of
  `clear_footway` (1.5 m) stays clear, so the pavement needs both. Narrower: refused with the reason, or, with a parking
  lane between the kerb and the lane or track, the card offers to **take the parking lane** (the pavement brought out over
  it along the boarding and its ramps, priced as `raised_road` per m²), built on release. No car parks there
  (`LaneNetwork.ParkingTaken`, `StreetStopParking`: the parking lane's kerb stretches closed, charging bays too).
- **The tram stop signal** (C1, T1): a kerbside tram stop with traffic lanes between the kerb and the track gets
  `tram_stop_signal`, which holds those lanes while the tram's doors are open. A drawn kerbside stop holds traffic only
  with it (`TransportEditor.HoldsTraffic`); old kerbside tram stops keep their hold as before, without a price (C11).
- **Raised road** (C1): such a stop is step-free only with the road between the kerb and the track raised to the
  platform along the boarding and its ramps, like a cape (`raised_road` per m²); with a plain kerb it is not step-free.
  A tram stop at the kerb with no lane before the track needs only the raised kerb. Cars and buses slow over the raised
  road, ramps included, to `platforms.street_stops.raised_road_speed` (30 km/h, as over a speed table; #1562), on every
  lane between the kerb and the track (`LaneNetwork.RaisedRoads`, a stretch of `Lane.Curves`); trams and bicycles keep
  their speed.

What was built is a `KerbsideStop` beside the `StreetStop` (the signal, the raised road's width, the ramps' length, the
parking lane taken), saved in the `street-stops.kerbside` block.

**How drawn stops look** (#1561): what was built is drawn with the road, from its record (`StreetStopDrawing`, Unity-free,
tested by `StreetStopDrawingTests` in .NET; laid along the street by `RoadMeshBuilder.StreetStops.cs`, tested by
`StreetStopMeshTests`). At the kerb: the pavement brought out over the parking lane taken; the strip along the kerb, as
wide as the region's ramp (`ramp_width`), raised to the stop's height behind light kerbstones and a tactile strip, with a
ramp down to the pavement beyond each end; the road raised from the kerb to the track in paving with a ramp for the
traffic at each end (what drives over it is drawn on top of it, and who walks over a raised kerb, platform or ramp
stands on it: `RaisedRoads.RiseAt` and `PavingAt`, #1746); and the tram stop signal, a mast on the
pavement before the raised stretch with a head over each held lane, red while the lanes are held and green otherwise.
A cape, island or median with a height of its own is drawn at that height with its ramps, and its model's shelter stands
on it; a cape's ramps end at the pavement, an island's at the road. A new crossing drops its kerbs as every crossing
does. A stop with a plain kerb looks as before.

**Island and median stops** (#1402, T2, C3, C4, C6): a stop in the carriageway (an island beside a tram track, a tram
platform between the tracks, a bus median) gets its way on with it, planned by `IslandAccesses` (Unity-free,
`Core/Transit/StreetStops/IslandAccess.cs`, tested by `IslandAccessTests` in .NET) and shown on the tool's card (the
crossing, and "step-free") with the new crossing drawn across the street in the preview:

- **Ramps** at both ends of the island, beyond the boarding length (as C9 for kerbside stops), each as long as its
  height needs at the ramp rules' steepest grade (`platforms.ramp`: a 300 mm tram island 3.6 m, a
  180 mm bus kerb 2.2 m). The height is worked out as a cape's is (`StreetStopPlan.HeightFor`: the region's nearest to
  the floors of the vehicles of the lines at an old stop drawn again, else its first), one for the island, its ramps
  and what the stop remembers. Where no height of the region suits those vehicles, the card says how they board
  ("Step-free, assisted", or not step-free) instead of "Step-free", at any layout. A stop drawn
  up to a junction is shortened to leave room for its ramps; where they still do not fit it warns and the stop is not
  step-free.
- **The crossing** (C3): the junction at either end of the street gives it when it has signals in force (the player's
  or the game's; a light-controlled crossing counts) and a crossing over this street, within
  `platforms.street_stops.junction_crossing_distance` (30 m) of the foot of the island's ramp. Otherwise the tool adds
  a crossing over the whole street, kerb to kerb, just beyond the ramp at the end the vehicles leave by (people cross
  right after the vehicle goes; the other end where that has no room, never splitting another drawn stop, its
  ramps or a drawn platform, and keeping 8 m from the junctions): the road is split there (`RoadNetworkEditor.NodeAt`, the stop's
  stretch going onto its piece) and the new in-line node gets one crossing, on the island's side (the other side's set
  to none). It is a **signalled crossing** (C4: lights by default) unless the region allows zebras
  (`street_stops.zebras`) or the street is no faster than `zebra_max_speed` (30 km/h), where it is a **plain zebra**
  (the arm's crossing marked). No crossing may go over a motorway or trunk road: an island there is refused, as it is
  where no crossing fits.
- **Its signals** (C3, C6): the node is set to signals, actuated (`SignalMode.Actuated`), with two stages of its own —
  the traffic and the trams both ways, then the people — so the trams' and the cars' heads stand over every strip the
  crossing goes over. People get green as soon as the vehicles' stage gaps out, that is right after the vehicle at the
  stop leaves; the vehicles' green is planned at half what leaves nobody waiting longer than
  `pedestrian_max_wait` (60 s: actuated signals stretch a green to twice its plan, amber and all-red of both stages
  counted), and the people's green is `pedestrian_min_green` (7 s) plus the crossing's length at
  `clearance_walk_speed` (1.2 m/s; the US 1.07, Japan 1.0). The player may change them in the junction panel as at
  any signals.
- **Price** (`street_stop_costs`): two `ramp`s, and for a new crossing the `signalled_crossing` or the `zebra` and a
  `dropped_kerb` on each pavement it lands on; a junction's crossing costs nothing more. Built, the stop has step-free
  boarding (`StreetStopFlags.StepFreeBoarding`) at its height (`StreetStop.HeightMm`) when its ramps fit; a
  crossing that could not be built (the road would not split there) leaves it not step-free and its price unpaid.
- Saved in block `street-stops.island` of the street stop's record (`StreetStopIsland`: the crossing's kind, end, node
  and ramp length); the crossing's signals, crossings and stages are the junction's, saved with the junctions.
  Undoing the drawing gives the new crossing's node back to the game (an in-line node without signals or markings has no
  crossing; the split stays), with what was paid. So does removing the stop, or its road (`ReleaseCrossing`). A road joined
  at the node since makes it a junction, which keeps its settings; another island stop reached by the same crossing takes
  it over, and it goes with the last of them.
- **Losing the crossing** (#1559): an island or median stop is step-free only by its crossing. When the player takes
  it away (the junction panel's crossing on that street, the signals of a junction or of the new crossing, the in-line
  node removed or merged), the stop loses `StreetStopFlags.StepFreeBoarding`, and gets it back when the crossing returns.
  `TransportSystem` checks again whenever the road network or the lane network changes and after a load
  (`TransportEditor.RecheckIslandAccess`, with `IslandCrossings.Holds`, Unity-free, tested in .NET): a junction's crossing
  and a new signalled one need signals in force and a crossing over the street; a zebra needs a marked or unmarked
  crossing (or signals; left to the game, only a junction of three streets or more has one). The stop wanted ramps and
  a crossing at the start (`StreetStopIsland.RampMetres`, `Crossing`), so the save keeps only the flag it had: no format
  change. A junction's crossing must also stay within `junction_crossing_distance` of the island's ramp, as when it was
  drawn (#1570, `IslandCrossings.Near`, half a metre to spare): when the street is split or the junction moved so that it
  is further, the stop is not step-free and its card says the crossing is too far. The stop's card says "Not step-free" with the reason. The island's height stays: it is still raised.
  Not yet: a two-stage crossing on wide roads (pavement to island, island across the track), and the junction's own
  stages tuned when its crossing serves an island.

**Buses at tram islands and capes** (#1558, C2; `Core/Transit/StreetStops/StreetStopBuses.cs`, tested by
`StreetStopBusesTests` in .NET and `BusesAtTramStopsTests` in Unity), as at shared tram and bus stops (Vienna, Zürich,
Lisbon, Melbourne's "super stops"). The street stop tool's Trams tab has two more options: **buses call too, in the
track lane**, or **trams only** (the default). A stop drawn with buses serves both (`StreetStopServes` buses and trams):

- Only an **island** or a **cape**, on track that runs one way; buses come from a lane they drive in that runs the same
  way: at a cape the lane it takes nearest the track, at an island the lane beyond it (a tram avenue's 0.6 m buffer
  beside the track is broken for the stop), with no solid line on its side towards the track. Elsewhere the tool refuses
  with the reason (a kerbside tram stop: buses have their own stop at the kerb; track used both ways; no lane; a solid line).
- **At a cape** the lanes it takes already run over the track beside it (#1286): a bus stops in its own lane there, on
  the track's path. Cars wait behind it there as behind a tram (#1611, *Traffic at kerbside stops and capes*).
- **At an island** the track takes buses along its street (`Lane.TakesBuses`, from `LaneNetwork.BusTracks`, filled by
  `TransportEditor.BusTracksBySegment`): it becomes the neighbour of the lane beyond the island, buses change into it
  before the boarding and out after it (never along the boarding, `TrafficNetwork.ChangeOpenAt`; never by choice, only
  a route calling there), and stop in it (`BusLineInput.TrackStops`, `BusService.TramStops.cs`). Cars never use it;
  a trolleybus keeps off the tram's wire (on its battery there, when it has one).
- **Leaving the track** needs no more room than the front of the bus past the boarding. The tool's new crossing stands
  6.1 m past a step-free boarding (its 3.6 m ramp and 2.5 m) and splits the street there, so neither a 12 m nor an 18 m
  bus gets its tail past the boarding first: 5.9 m and 11.9 m of it are still beside the island at the line, and the bus
  is drawn sliding over the island's end. On the avenue the inner lane runs on the outer one's path until 2 m past the
  boarding, which leaves the last 4.1 m to change in. There, and only for a bus coming off such a track, the change is
  open with its tail beside the shared stretch, once nobody of the other lane is beside it (`TrafficSim.JoinsPast`).
  While the bus stands at the line, those coming up to the stretch wait at its start (`BusComesOff`; not where the street
  runs on for more than the bus's length after the stretch, as it then changes clear of it), a vehicle that has
  asked for its turn but not got it lets it in, and after 3 s the lane need not have room promised for it
  (`PushesOffTrack`; away from the views too), so it never waits for a gap that cannot come.
- **Off past the crossing** (#1567, `StreetStopBuses.Beyond`): where the street's end is that crossing, not a junction,
  a bus with under 30 m of track past the boarding drives on over it in the track lane and changes out on the far side
  as soon as its tail is clear of the crossing, so it is not drawn over the island's end. The track there takes buses only
  to leave it (`Lane.BusesLeaveOnly`: none changes onto it or stops on it). Not where the next junction is under 60 m
  away, a tram stop stands on that piece, the track there runs both ways or a solid line lies beside it: then it comes
  off before the crossing, as above.
- **Too little room**: a junction built on the new crossing cuts the street back over the island's end. With less than
  2 m of track open past the boarding (`StreetStopBuses.LeaveMetres`) buses no longer use the track: they call from the
  lane beside the island until there is room again. A bus standing on the track then sets off from that lane; one moving
  on it is taken off with its riders, as by any road edit that leaves no way on.
- **One row of berths** (#1568, `StopBerths.Shared`): buses stand from the stop's far end, as trams do there, and both
  share the stop's length at an island and at a cape alike, whichever lane they came by. Trams alone at a cape do the same.
  A vehicle stands behind the last one there, as it cannot pass it: it draws up 2 m behind that one's tail (#1611,
  `BusService.Row.cs`), if it fits on what is left of the stop's length. The length decides, not the berths counted for
  the longest vehicle: a stop drawn for one 30 m tram takes two 12 m buses at once, but no bus behind such a tram. Else it
  waits, doors shut. It leaves after those ahead of it, also one still looking for a gap to pull out into (but it waits for none more
  than 2 minutes after that one's doors shut). At a cape a bus with no room for it waits behind the last one's tail with
  the cars, and one with cars waiting ahead of it does not jump over them: it waits its turn, though there is room.
- **Only trams have a tram's priority** (#1568): where trams have right of way at a junction without signals, road users
  do not give way to a bus coming along an island's track as to a tram, and signals detect it as near as any bus.
- **Step-free**: the platform keeps the tram's height (one height for both); a bus boards it by a bus's rules
  (`StreetBoarding.BusesToo`: its ramp onto a kerb at least `ramp_min_kerb` high), a tram by a tram's. Without its
  ramps and crossing (or with a plain kerb at a cape) it is step-free for neither.
- The cursor's card says "Buses call too, in the track lane"; the stop's card says **Buses call too** or **Trams only**.
  Bus lines may call there (`TransportEditor.BusesCallAt`); at a trams-only island or cape they are refused as before.
- Saved as who calls (3: both) in the stop's record; nothing else is saved (the lane buses come from is worked out
  again from the street).

Not yet: buses calling at a central platform between the tracks or at a kerbside tram stop's platform; a combined kerb
(a lower stretch at the bus kerb height); a bus steering clear of the island's end where it comes off before the crossing
(it is drawn sliding over it).

The box is painted on the track lane buses stand in (#1569): a bar across each end and dashes along both sides, broken at
the rails, with BUS between them for the drivers who come up to it. It costs nothing more. None on grass or ballast
track, and no word where a central guide rail runs or the gauge leaves no room.

## Station presets (#1381)

A station preset is a blueprint of format 3 ([MODDING.md](MODDING.md),
"Station presets"): platforms, stations, parts and pre-modelled units, and
any transport facilities, laid out about a middle. The props menu's
blueprints row lists them; one held shows rings along where its platforms
would stand and is put down with a click on a railway (R turns it, M
mirrors it, right-click lets it go).

- **Fitting** (`StationPresets.PoseAt`, `PresetPose`): a preset that fits
  its track snaps to the railway segment within 30 m of the cursor (one
  that rebuilds no old station takes tram track where there is no railway). Its
  platforms run along the track in the direction it is turned, flipped
  when turned more than a quarter from the track; mirrored, they swap
  sides. Each platform takes the segment within 8 m of its middle and its
  span along it (`PresetFit.Span`); a platform with no track there, or
  whose ends leave the segment, refuses the whole preset.
- **Checks and price** (`StationPresets.Plan`): each platform is judged by
  `StationQueries.Check` like a drawn one, at its own width or, left at 0,
  the width the track's speed needs. Only a landmark preset from a package
  is exempt (X1); a player's own file asking for it is not. The price is
  the parts sum (X3): platforms by `StationPricing.PlatformCents` with what
  carries them, offered, priced and refused as the station tool does
  (#1537, `PlatformSites.Offer`: a viaduct's deck widened, a slope cut
  back, a box or, deeper, a mined cavern), the box or cavern and its
  station systems once per track (`PresetPricing.ShareStructures`: the
  longest platform, the platforms' widths summed, the price split over
  them), each part by its kind's measure and a pre-modelled unit
  by its footprint at the building, concourse or canopy rate. Pieces of
  the blueprint that are not station (props, roads, facilities) are priced
  as pasting them is. A preset is refused where a platform stands already.
  While it is held, the card by the cursor shows the price of its stations
  and transport facilities (not of its roads, lines and other buildings)
  and what carries its platforms there, or why it is refused. One that
  brings its own track shows no card. Converting an old station takes its place as it is: no
  carrier refuses it and no slope is cut.
- **Building** (`PlacePresetCommand`): one command puts down the pieces,
  the facilities and then the platforms and parts through `StationEditor`
  (so a platform within 50 m of a station joins it, and joining parts
  merge stations), pays for the lot under transport construction, and is
  undone in one step (`UndoPresetCommand`, undo kind 12) within the usual
  window, refunding what it cost and putting back the ground its platforms'
  cuttings dug (#1536). A preset never has a throat (X4).
- **Whole or not at all** (#1595): a preset that fits onto track is checked
  and priced before any of it is built. One that brings its own track lays
  that first, since its platforms stand beside it; when a platform is then
  refused, or the money does not reach for everything, the track, the
  facilities and the other pieces are taken back, with what they cost and
  the ground they moved (`GroundKept`), and nothing is left to undo. A road
  or track that stood before and was joined or crossed stays split there.
- **Converting an old station** (`StationPresets.Convert`): finds the
  preset that `replaces` the station facility's type, fits it to the
  railway within 60 m of the facility (the building on the same side as
  the old one), and builds it free, its value the parts sum (X3), marking
  its station as standing for the old facility. A preset that does not fit
  leaves everything as it was. The facility itself, and the lines calling
  at it, are the caller's to change.

- **Copying drawn stations** (#1523, `StationCopier`, `StationCopy`): the
  props menu's copy tool takes every drawn station that lies wholly inside
  the rectangle or circle, its platforms and its parts, and holds it as a
  preset that fits onto track: the same card, checks, price and undo. Its
  width, height and parts are kept as drawn; the box, cavern, widened deck
  or cutting is not copied but offered again where it is put down. Parts on
  a platform follow it round a bend; the others keep their place and their
  height above the ground (a way down is not stretched for a deeper track).
  It has no names, so each copy is a new station. No railway or tram track
  comes with it, so no turnout or signal (X4). Left out, with the reason in
  the hint: a station only partly inside, a landmark's own, an old station
  not yet converted, and one with an island platform, a monorail beam or a
  street stop. Saved, it is an ordinary format 3 file.

**The five rebuilt types** (`core.stations`, X1–X4): the ordinary station
(one 160 m platform, the station building as a facade unit, a canopy,
benches, ticket machine and validators), the main station (two 240 m side
platforms, the building, an underpass with stairs and lifts, canopies),
the high-speed station (two 400 m platforms, the building, a concourse
over the tracks with escalators and lifts), the underground station (two
120 m platforms in their box, escalators and lifts to two street
entrances, ticket gates; no building) and the vacuum-tube station (one
60 m platform, the concourse hall as a unit, four airlocks and the vacuum
plant, so it costs about what the old one did). On the surface the tube
station's hall opens straight onto its platform; the same preset on tube
track in a tunnel gets two escalators and a lift from the hall at the
street down to the platform instead (`PresetHallWays`, #1513), priced as
parts, so it opens with its two separate ways out. The ordinary, main and
high-speed stations do the same from their building, in a tunnel and on a
viaduct (#1708). There their crossing moves too: the main station's
underpass and the high-speed one's concourse become a concourse over the
platforms inside the box, or one over the tracks of the viaduct, and each
platform it joins has a lift to it and, in a tunnel, two stairs or
escalators, so every platform is reached step-free and has two ways out.
Refused is only what cannot be built: escalators too long to have one end
at the platform and the other in the building (about 44 m deep or 36 m
high for the ordinary station's 160 m platform, more for the longer ones),
and a tunnel with no room for the concourse over its platforms. On the
ground nothing changes. Platforms
are side platforms (presets with islands, #1397, come later); a preset's
pre-modelled units show once the parts are drawn.

Tested by `StationPresetTests` (.NET: the format, fitting, pricing, copying
and the shipped files), `StationPresetPlacingTests` (Unity: placing, undo,
exemption and converting), `StationPresetWholeTests` (Unity: whole or not at
all, what carries it, and its ways in a tunnel and on a viaduct) and
`StationCopyTests` (Unity: a drawn station copied and put down on another track).

Not yet: the generic presets (G1–G12), real landmark presets, depot
presets, presets that bring their own track, and copying a station with
island platforms.

## Station parts (#1390, #1362)

The station tool's **Parts** mode places the parts of a drawn station: stairs,
escalators, lifts, ramps, footbridges, underpasses, foot crossings,
concourses (also over the tracks), the station building, street entrances
and stairs from the street, canopies, benches, end barriers and end ramps,
mini-high sections, airlocks, half- and full-height screen doors, ticket
gates, validators, ticket machines, staff points, the control room and the
vacuum plant (`StationPartChecks.Placeable`). The HUD row shows them as
pictures, with the name on mouse-over; the card by the cursor gives the
price and upkeep, or why the part cannot go there. Every rule is a check
returning R1 judgements (`Core/Transit/Platforms/StationPartChecks.cs`,
Unity-free), and the preview and the command both ask
`StationPartPlacer.Plan`, so the preview never promises what the build
refuses:

- **On a platform** a part stands in its walkway: stairs and escalators as
  long as their rise needs with 2.5 m free at each end, the rise to the
  footbridge, underpass or hall they link, else to the street (a raised or
  sunk platform) or over the tallest clearance of the track (catenary
  included, B7); against the back unless the player gives the distance from
  the edge.
- **The clear width** beside it to the edge (A10: 1.2 m beside a large
  obstacle and 0.8 m beside a small one, from the danger zone in the EU;
  2 m and 2 m in the UK): a part that leaves less is **refused, not
  widened**. A landmark's platform only warns.
- Parts do not stand on each other (a canopy stands over them; its columns
  are small obstacles on a line 1 m in from the back).
- **A platform's end** takes a ramp only where it is reached at track level
  (on the ground, with a foot crossing or a building or entrance at ground
  level linked to it); elsewhere a barrier closes it.
- **Foot crossings** (B8) have lights and an audible warning; they are
  refused on kinds that forbid them, over third-rail track and above
  160 km/h, and warn at least 20 s, never less than the walk across + 2 s.
  Footbridges, underpasses and crossings join platforms on the ground (two
  ends, at least one a platform); a concourse over the tracks needs two.
- **Airlocks** stand only on vacuum tube platforms, and a tube line calls
  only where there is one (A17, `StationPartPlacer.JudgeLineAt`).
- **Screen doors** take the stricter radius over the whole platform; their
  door layout is set by the first line calling
  (`StationPartPlacer.SetScreenDoorLayout`), and a line whose trains' doors
  do not line up (cars within 0.5 m, as many doors a car, doors no wider
  than the openings, 300 mm wider than the first line's) is refused (P1,
  P2). A line's fares need gates or validators (B4, `JudgeFares`): since
  #1549 a line checking at the stop where they are missing runs unchecked
  there, with a warning ("Fare checks per line").
- **Underground** (P4): a platform drawn on tunnel track brings a
  cut-and-cover box (`StationBoxes`, a `StationBox` part on the platform),
  as long as the platform with 15 m end rooms, as wide as the platform with
  the kind's `box_extra_width`, as deep as its `box_depth` (ruleset keys,
  [RULESETS.md](RULESETS.md)); it is fitted again when the platform is
  reshaped or carried over a track edit, goes with it, is an underground
  volume ("76 drawn station boxes") and is in the platform's price
  (`StationPricing.PlatformCents` with the kind). The player builds the way
  to the street: a station opens (`StationPartPlacer.Opening`, `IsOpen`)
  only when every underground platform has a way to the street and two
  separate ways out (B3: lifts are not escape ways; ways may share a hall).
  A part that is the last way out of a raised or sunk platform cannot be
  removed (B11).

The mode finds what a part links: a way up or down links the nearest
footbridge, underpass, hall or entrance; a hall or entrance the nearest
platform and hall; gates and machines the hall they stand in; a footbridge,
underpass, crossing or concourse over the tracks goes from the first click
to the second. `PlacePartCommand` prices a part with
`StationPricing.PartCents` (by rise, area or length), pays it from the
budget (the scenario editor builds for nothing) and is one undo
(`UndoKind.StationPart`, 9); `RemovePartCommand` removes one (the tool's
remove mode takes the part under the pointer before its platform). A part's
distance from the edge, a crossing's warning, the screen doors' layout and
its build record are saved in the `parts.detail` block of `transport.parts`
([SAVES.md](SAVES.md)).

**Models** (#1390). Each part's model is `core.stations/station-part-`
and its key with dashes (`StationPartCatalog.ModelId`: `station-part-stairs`,
`station-part-street-entrance-stairs`…), made by
`Tools/assets/transit_station_parts.py` ([ASSETS.md](ASSETS.md)) in plain
steel, glass, concrete and paving with pictograms and no lettering, so they
suit any region. A model's origin is the part's floor in the middle of its
footprint, its length along +Z, and on a platform the edge on its +X (an end
ramp's top is its -Z end, put at the platform's end). Furniture and the low
parts (ramps, the crossing, benches, barriers, mini-highs, half-height screen
doors, gates and machines) are props; the rest are transport models, dated.
`StationPartModels` (Unity-free) keeps the size each is built for and fits
it to the placed part (`Pieces`):

- **footprint**: halls, the building and entrances, gates, machines, the
  staff point, control room and vacuum plant, benches, end barriers,
  mini-highs, airlocks and the foot crossing are stretched to the part's
  length and width, their height kept;
- **rise**: stairs (built for 4.8 m), escalators (4.8 m) and ramps (1 m) are
  stretched in height as well, so their slope stays the rules'; one going
  down (to a linked floor below it, or from a raised platform with nothing
  linked, `StationPartModels.Descends`) is turned half round and lowered by
  its rise; an end ramp is stretched down the platform's height and turned
  to run out from the platform's start;
- **shaft**: a lift's shaft reaches its rise and 3 m over the top landing;
- **sections**: footbridges (4 m sections), underpasses (5 m), canopies
  (10 m) and screen doors (5 m, a 2 m opening each) repeat one section along
  the part, each stretched a little so a whole number fit (`SectionCount`).
  A canopy section's column (`station-part-canopy-column`) is a piece of its
  own, 1 m from the platform's back whatever the roof's width; an island
  has two roofs back to back on columns down its middle (#1525);
- **stairs from the street**: the railing and totem at the street, and under
  them flights (`station-part-street-stair-well`) down to the floor the part
  leads to, each at most 6 m deep and turned back under the last (#1525).

On a platform on the track's right (`Platform.Side` +1) a part turns half
round so its edge faces the track. A footbridge and a concourse over the
tracks stand on a steel trestle (`station-part-support`) at each end,
stretched down to the ground, and a deck over 21 m long on more between them,
at most 20 m apart, each moved clear of the tracks and roads under it or left
out where there is no room (#1525, `DeckSupports`); a foot crossing gets its
warning lights and
sounder (`station-part-crossing-light`) at each end, on the right of the
people about to cross and facing them. `StationPartsView` draws them, and a
plain box the part's size while a part's own model is missing or loading.
Tested by `StationPartChecksTests`, `StationPartModelsTests` (.NET: every
placed kind has the model the catalog names, shipped at its size, built for
the rules' stair, escalator, ramp and lift sizes, and the fitting) and
`StationPartTests` (Unity).

Not yet: walking through the parts (the walk graph is
`StationRoutes`), lines calling only at open stations and checking screen
doors, airlocks and fares (the lines lane calls the functions above). Mined
caverns for deep stations came with #1398 (see "What carries it" above).

## Underground stations

An underground station (issue #203; `rail.station.underground`, "Underground
station, 120 m platforms") is a rail station
(`TransportFacilityKind.RailStation`, `TransportFacilityType.BelowGround`)
dug round railway or metro track in a tunnel ([TUNNELS.md](TUNNELS.md)).
Trains call there as at any rail station: lines take it as a stop, its
platforms limit the trains, and malls near it are linked by a passage. The
pure arithmetic is `Core/Underground/UndergroundStations.cs` (tested by
`UndergroundStationTests` in .NET); the simulation is
`Simulation/Underground/UndergroundStationEditor.cs`.

**Placing.** The player points at a railway tunnel; the station snaps to the
nearest tunnelled railway within 40 m (on the ground plane), its middle over
the track, along it, its front towards the cursor's side. The box is cut and
cover:

| Part | Size |
|---|---|
| Under the rails | track bed 1 m, base slab 1.5 m |
| Platform level | 6 m from the rails to its ceiling; a 6 m platform each side of the tracks, 0.5 m from them, 1 m walls |
| Concourse (ticket hall) | 5 m over the platforms, when the rails are at least 14 m down |
| Roof | 1 m slab under at least 2 m of ground |
| Length | the platforms (120 m) and 15 m of stairs, escalators and plant at each end |

So the rails must lie 9 to 60 m below ground (shallower: "too shallow for a
station box"; deeper ones would be mined caverns, not boxes), and the box
may not go under open water. Its width follows the tracks it is built round
(`UndergroundStations.BoxWidth`, from the railway's half width).

**Entrances.** A stair head (the metro-entrance model of
core.europe-transit, 4.17 x 9 m) near each end of the box, 12 m in from it,
beside the box on the cursor's side first, then the other, 3 m out and then
9 m out: the first spot with room (no road, building, utility, car park or
stop on it, on dry land) that is within 25 m of a street. Each faces out
along the track, so people come in from the street end. A station needs at
least one; with none: "Its entrances must reach a street." Its shaft goes
from the street down to the box's roof (at least the stairs' 6 m).

**Below ground.** The box and the stair shafts are `UndergroundKind.Station`
envelopes (index source `75 underground stations`; details 2 and 3), so the
underground view shows them, basements, car parks, malls and new tunnels are
kept out of them, and the utility lines they cut are moved at the station's
expense (`ClashCheck`). The running tunnels of the railway it is built round
are its own and do not block it; any other tunnel, car park, basement, mall
or station in the way does.

**Walking routes.** Passengers walk the streets to a stair head, then down
to the platform: along the box to the nearer end of the platforms and a
quarter of their length on, across to the platform, at 1.3 m/s; the height
from the street to the platform (the rails' depth less the 1 m platform) at
0.3 m/s on stairs and escalators; and 15 s through the gates
(`UndergroundStations.Route`, `InsideSeconds`). The transit graph's stop
keeps its ways in (`TransitGraph.Stop.Entrances`, set by `TransportSystem`
through `BusService.StopAccess` on every rebuild): the journey planner
measures a stop's walking reach from the nearest stair head and adds the
walk down on boarding and up on alighting (and both when changing there);
the door-to-door router links the streets to each stair head with the same
time. A station whose stair heads are far from its middle so serves a wider
catchment, and a deep one costs its riders minutes.

**Price.** The ruleset's fit-out (`transport_facilities.rail_station_underground`;
by default €25 million: platforms, systems, signalling; upkeep €0.45 million
a year, the staff's wages on top: see "Station staff"), plus the box at €600 a m³ scaled by the ground from its roof to its
base (`Excavation.GroundFactorBp`: rock and water dearer), plus €1.5 million
a stair head (stairs, escalators, lift), plus moving the lines in its way.
A shallow two-track station is some €60 million.

**Saved** in `underground.stations` ([SAVES.md](SAVES.md)): the rails' level,
the box's width and each stair head's place and facing, on the station's
transport facility. Everything else (the box's length, levels, envelope and
the walks) is derived again.

### A metro underground (#16)

End to end, a metro below the streets is built from the pieces above:

1. **Track.** Draw metro track (the `metro` rail preset: third rail, 750 V
   DC, standard gauge) with the road tool in tunnel mode (G). Where it runs
   deep enough it is in a tunnel sized as a metro bore
   ([TUNNELS.md](TUNNELS.md), "Bore sizes"), dug over its construction time,
   with its shafts and cross-passages; metro and third-rail track never
   crosses a street on the level (`RailCrossSection.AllowsLevelCrossings`),
   and in a tunnel it passes under the streets instead.
2. **Stations.** Place `rail.station.underground` on the tunnelled track (9
   to 60 m down). Track laid **later through an existing box** is the
   station's own when it runs through it as the box's tracks would: wherever
   it is inside the box on the map it lies within 1 m of the rails' level and
   between the platforms (its own half width inside the room the box was
   built for, give or take 1 m across), so it passes through or ends at the
   platforms (`UndergroundStations.RunsThrough`; the tunnel's clash check,
   `UndergroundTunnels.Assess`, leaves such a box out). Track that would cut
   its walls, roof, floor or platforms, or is wider than the room between
   them, is still refused ("Runs into a station."). So a line can be
   extended from a station at either end, or relaid through it.
3. **Lines.** A line from a train depot whose trains are metro trains
   (`kind metro`, or automatic on metro track; the `transport.metro`
   feature) calls at underground stations like at any rail station: the
   stop is matched to the tunnelled track below it, the 120 m platforms
   take the 72 m metro trains, and riders walk down from the stair heads.
4. **Seeing it.** Trains below ground are drawn at their own depth (the
   traffic presenter keeps a lane's height when it runs more than 3 m under
   the ground, as it does over a viaduct), so they show in the depth slice
   of the underground view (U). The view draws each station box open (no
   roof, walls seen from both sides) with its two platforms inside
   (`UndergroundStations.Platforms`, light stone), the bores pale, and every
   train below ground car by car in cyan, running or standing at a
   platform, in x-ray and in the slice (below the cut).

Nothing new is saved: the tunnels are the road network's
(`core.tunnels`), the stations `underground.stations`, the lines
`transport.lines`; whether a railway runs through a box is worked out again
from them. Moving blocks for metros come with #205.

**Not yet:**
- The box is not drawn at street level (only the stair heads); the
  platforms and trains inside it are drawn in the underground view only,
  as plain shapes (no platform furniture, no train models there).
- The station does not check the track's grade or curve along the
  platforms (only that it lies within 1 m of the rails' level), and one box
  serves the tracks it was built for: a second line beside them (a
  cross-platform interchange) needs a box of its own. The road tool does not
  snap new track to a station's axis; drawing from the track's end node in
  the box keeps it aligned. The underground view names rail tunnels "Road
  tunnel" when hovered.
- Stair heads are kept, not moved, when roads change later; a road drawn
  over one is not refused yet. No lifts or step-free routes are told apart.
- The station hires 10 staff (#1377, "Station staff"); no ticket halls
  shared between lines, no transfers between stations by passage beyond the
  transfer walk.

## Hubs

Issue #195. A multimodal hub is one named place grouping a rail or metro
station, bus interchange bays, tram stops, a coach terminal, a cable car or
funicular station, a taxi rank (#184), a bike share station (#175) and a car
park (park-and-ride). Code: `Core/Transit/TransitHubs.cs` (`TransitHubs`,
`TransitHub`, `HubMember`), `Simulation/Transport/TransitHubSystem.cs`,
`Commands/HubCommands.cs`; tests: `Tests/EditMode/TransitHubTests.cs`.

- **Members** are keyed as public transport knows them, so the stop keys are
  shared across modes: a placed facility by its persistent id (bus stop or
  interchange, tram stop, station, coach terminal, car park), a people
  mover station by its (negative) station key, a taxi rank by its kerb key,
  a bike share station by its id. Each member has a part (bus, tram, rail,
  coach, mover, taxi, bike share, car park) for the hub's card. A member is
  in one hub at most. Depots are never members.
- **Made** by grouping (`GroupHubCommand`: everything within 250 m of a
  point, at most 600 m, that is in no hub yet) or placed as a unit
  (`PlaceHubCommand`: a list of facilities placed and paid for together,
  then grouped with the ranks and docks around them). A hub needs a stop or
  station and something to group with it. `RenameHubCommand`,
  `RemoveHubCommand` (the parts stay, ungrouped) and `SetHubMemberCommand`
  (join a hub, or leave with hub 0) change it. Free: signs and timetables.
- **Changing inside a hub**: `TransitHubs.ApplyTo` marks each stop of the
  public transport graph with its hub (`TransitGraph.Stop.Hub`) before every
  route search. The route graph (docs/design/ROUTING.md) gives each hub stop
  a transfer node that riders getting off there land on; from it they walk
  straight to the hub's other stops (no street detour, at any distance,
  plus the way down to an underground platform) and board with the hub
  change penalty, `RouteCosts.HubTransferPenaltySeconds` (60 s instead of
  300 s: signposted, under one roof, departures shown). Setting off from a
  hub or arriving at one costs nothing extra; a first boarding is never a
  change.
- **Saved** in `transport.hubs` (see docs/SAVES.md). Stops, stations and car
  parks demolished drop out of their hub when the facilities change; a hub
  left without a stop, or alone, goes.

Not yet: a hub panel and a tool for grouping and naming (the commands are
there), a hub building or concourse model and its sign, the old
`JourneyPlanner` (kept for comparisons) knowing hubs, mover stations, taxi
ranks and bike docks dropping out by themselves when removed (they are
dropped only with the hub), and timed transfers (connections held for a
late arrival).

## Demand: where riders come from

Every trip the people model hands out (commutes, school, shopping, leisure
and the trips home) chooses how it is made in `TransitDemandSystem`:

- The **route graph** ([design/ROUTING.md](design/ROUTING.md), issue #181)
  finds the best way by public transport on the lines running now: walk to
  a stop (through the streets, or straight to a stop in reach), wait half
  the headway, ride, change (walking through the streets or up to 250 m
  between stops), ride, walk to the door. It minimises generalised time as
  transport planners do: walking and waiting count double, each change adds
  five minutes. (`JourneyPlanner`, the same with straight-line walks only
  and at most three changes, is kept for tests and tools.)
- **Mode choice** (`ModeChoice`) is a multinomial logit on generalised minutes
  and money at the traveller's value of time: walking the whole way, cycling
  (issue #177: over the streets, `TransitDemandSystem.CycleOverStreets`: a
  `Walk | Bike` route search on the cycling layer, hills slowing the climbs
  and cycle lanes preferred over busy carriageways, see "Cycling for mode
  choice" in [design/ROUTING.md](design/ROUTING.md); no cycling where the
  streets offer no way, as across a motorway; the straight-line estimate
  only without streets), driving (only with a household car; driving time from the road network,
  plus parking time, running costs, and the tolls on the way and the parking
  charge where it parks, issue #176, see "Parking charges and tolls" in
  [design/ROUTING.md](design/ROUTING.md)) and public transport (the journey plus its
  fare for this person: children free, students and over-65s less, commuters
  at the pass price). The draw comes from the trip's own seeded random number,
  so replays choose the same. Country tastes are ruleset biases.
- **Comfort** (issue #178; `TripComfort`, `RouteComfort`) adds generalised
  time, never takes it away. Crowding: each line's rides feel longer by the
  load its vehicles carry now (the mean over vehicles carrying anyone, from
  the saved runs) against the vehicle type's seats, comfort and crush
  capacities: 1 up to 80 % of the seats, 1.1 with every seat taken, 1.4 at
  comfort capacity (half standing, on average over those seated and
  standing), 2 packed (UK WebTAG A5.3 crowding multipliers). The weather
  (`WeatherEffects.WalkWeatherFactor`, issue #339) weighs on the walks to,
  between and from stops and on half of each wait (stops without a
  shelter). Hills: the rise from door to door costs 8 felt seconds a metre
  on foot, 12 on a bike (straight-line cycling only: routed cycling has its
  hills in its times, #177), more in bad weather; going down is free. On the
  route graph the walking edges climb by the ground heights at their ends.
  So people pass a packed bus for a calmer parallel line, and leave a crowded
  line or an uphill walk for another mode. Driving and taxis are neutral;
  changes keep their five-minute penalty. The comfort is computed each tick
  from saved state (riders aboard, weather, terrain): nothing new is saved.
- **Taxis** are a fifth choice when one waits at a rank in reach (see
  "Taxis" below): the wait for it, the ride (the driving time) and the
  meter at the value of time, no parking, and the ruleset's `taxi_bias`.
  Without a taxi the choice draws exactly as before.
- **Shared bikes and e-scooters** are a sixth choice when a station in
  walking reach has one and a station near the door has room (see "Bike and
  scooter sharing" below). Only `own_bike_share` of households (half, in
  Portugal; a fixed draw per household, issue #177) own bikes, and everyone
  aged 8 to 80 in them has one: the others cycle only on a shared one, and
  younger children and the very old do not cycle at all. Without one in reach the choice draws exactly
  as before.
- Trips that go by public transport pay their fare at once. Walking, cycling
  and driving trips go on to traffic (or the stand-in) with their mode set.
  Taxi trips are hailed and reported back when the taxi drops them off.

### Taxis

Taxis (issue #184; `Core/Transit/Taxis.cs`, `Simulation/Transport/TaxiSystem.cs`)
wait at **taxi ranks**: the kerb bays a road reserves for taxis (the "Taxi
rank" kerb supplement, `BayUse.Taxi`; each road's taxi bays are one rank).
The municipality issues **licences** for its population (`transit.taxis` in
the ruleset: Portugal about 1.3 per 1 000 residents, at least two), and that
many taxis (divided by the trip sampling, like the riders) take the ranks,
spread by their bays. No ranks, no taxis.

- **Mode choice** asks the fleet for a quote (`TaxiFleet.Quote`): the nearest
  rank with a waiting taxi not yet promised to a hail, within 4 km, gives the
  wait (a minute to call plus the drive over); the fare is the meter for the
  trip.
- **Dispatch** works like the service vehicles' (`ServiceDispatcher`): each
  hail, first come first served, gets the nearest waiting taxi (straight
  line, ties by id). It drives to the passenger, carries them, is paid the
  meter (flag fall, per km, and per hour of the time slower than about
  15 km/h) and drives back to the nearest rank with a bay free. Each leg is a
  car trip of role `taxi` on the traffic, or an estimate where traffic cannot
  carry it; road edits are followed as for service vehicles.
- A hail no taxi takes within `max_wait_minutes` (15) gives up: the trip is
  reported as not arrived and counted in `ModeSplit.TaxiGaveUp`.
- Taxis are private: the fares go to the drivers (`TaxiStats.FareCents`),
  not the budget. Fewer licences take waiting taxis off at once and busy ones
  after their fare.
- `bus stats` in the console shows the taxi share and the fleet.
- Each rank is drawn with the `core.europe-transit/taxi-rank` shelter and
  sign on the pavement by its first bay, facing the kerb (`TransportView`, #436).

Not yet: taxis cruising for fares or hailed in the street away from a rank,
the taxi-rank prop placed by hand counting as a rank,
taxis on bus lanes (`VehicleMask.Taxi` allows it; the profile has no lane
filter yet), night and luggage surcharges (ride-hailing apps are in "On-demand mobility" below), licence fees
in the budget, and taxis as a leg of a multi-modal journey (#181: the mode
is `TripMode.Taxi`, and `TaxiFleet.Quote` is the hook).

### Bike and scooter sharing

Shared bikes and e-scooters (issue #175; `Core/Transit/BikeShare.cs`,
`Simulation/Transport/BikeShareSystem.cs`) live at **stations**: every placed
`core.europe-transit/bike-share-dock` is one, with ten docks, and the
operator's parking zone for dockless e-scooters around it. The core also
knows dockless bike zones (`BikeShareSite.Dockless`: no dock limit), which
nothing places yet.

- A new station is **stocked** by the operator: `target_fill` of its docks
  with bikes (six of ten) and `scooters_per_station` scooters.
- **Mode choice** asks for a quote (`BikeShareFleet.QuoteBest`): a vehicle at
  the nearest station within `max_walk_m` of the origin, a station within
  reach of the destination with a dock free (any, for a scooter), a ride 1.2
  times the straight line at 16 km/h (bike) or 20 km/h (scooter, at most
  `scooter_max_km`) plus a minute to unlock and dock, the fare (unlock plus
  each started minute), and the better of bike and scooter. It weighs the walk
  double, the ride as cycling (in the weather) and the fare at the value of
  time, with `shared_bias`.
- A trip that chooses one **takes** vehicles for the riders it stands for. Trips
  are the calendar's and bikes ride on the movement clock, so a bike serves
  as many riders as the calendar runs faster (24 at a day an hour, 720 at a month
  an hour; `CarriedVehicles.Places`, those who make up no bike yet counted for
  the next, #1782), each paying a fare. A dock at the far end is kept for each
  bike, and it arrives there when the ride ends, so stations empty and fill with use.
  When fewer vehicles or docks are left than the riders need (those
  before took them), as many ride as they carry, and the
  rest choose again as a trip of their own with the stations as they are
  now (its trip id tagged `TripSampling.SplitBit`, so it counts in the
  statistics by its weight but the household's commute only once); with none left, the whole trip chooses again without a shared one
  (#541). The trip is reported at once with its planned time (walk plus ride), as a
  bike trip; `ModeSplit.SharedBike` counts it.
- Every `rebalance_minutes` the operator's **vans** (one per
  `stations_per_van` stations, `van_capacity` vehicles each) move vehicles
  from the stations furthest over their target to those furthest under.
- **Money**: a `municipal` operator (Lisbon's GIRA) puts the fares under
  transit fares and pays `vehicle_per_day` a vehicle and
  `rebalance_per_vehicle` a move under transit operations; any other operator
  is private and keeps both (`BikeShareStats` still counts them). Both costs are
  in calendar time: €1.50 a vehicle a calendar day, and a vans' round of the movement
  clock for as many of the calendar's (#1782). When the pace changes, and once for a
  save from before #1782, rides under way end and every station goes back to its target
  free, so no vehicle moved at one pace is charged at another's.
- A dock removed hands its bikes to the nearest station with room; rides
  heading to it end at the nearest with room.
- **Routing hook** (issue #181): `BikeShareFleet.TryPickUp` and `TryDropOff`
  give the station a vehicle is taken from near a place and the one it is
  left at near another, for a shared-bike leg in the multi-modal route graph
  (walk, unlock, ride on the bike layer under `BikeRules`, dock, walk).

Not yet: shared riders as traffic agents on the cycle lanes (and drawn), the
dock asset showing its stock, a tool to draw dockless zones, scooter
batteries and charging, the route graph's shared-bike edges (the hook
above), a stats panel (the `bus stats` console line does not show the
shared share yet), and stations full of docks from other packs.

### On-demand mobility: ride-hailing, robotaxis, car sharing (issues #422 to #424)

`Core/Transit/OnDemand.cs`, `Simulation/Transport/OnDemandSystem.cs`. The
services are content, the `mobility` catalogue (core.transport's
`transport/mobility.toml`, `MobilityServiceType`), one table per operator's
offer with its `kind`: `ride-hail` (an app with drivers), `robotaxi` (an
operator's driverless fleet) or `car-share` (cars by the minute, driven by
the member). A type runs from its `available_year` where the rules allow it.

- **Rules and settings**: the ruleset's `transit.on_demand` (see
  [RULESETS.md](RULESETS.md)) under the policies (see
  [POLITICS.md](POLITICS.md) "Policies"): `ride_hailing_cap` (cars per 10 000
  residents, 0 bans, town or district), `ride_hailing_levy` (a levy a trip to
  `fee:on_demand_mobility`), `autonomous_vehicles` (banned, with a safety
  operator, driverless; town or district), `car_share_licence` (a car a year)
  and `car_share_zone` (a district where free-floating shared cars may be
  left). The rules at the trip's start apply (`PolicyEffects.OnDemandAt`).
- **Ride-hailing and robotaxis** are counted, not driven car by car. Each has
  cars on the road: drivers online (out of a pool of `drivers_per10k`
  residents) or the robotaxi fleet (`fleet_per10k`). A quote
  (`OnDemandMobility.QuoteRide`) is a minute to book plus the drive to the
  passenger, half the spacing of the free cars over the area the town covers
  (`residents_per_km2`), and the fare (start, per km, per minute, at least
  the minimum, surged, plus the booking fee and the levy; a robotaxi with a
  safety operator adds the operator's wage). Every calendar hour the surge
  follows how busy the cars were (above 60 % of their time, up to
  `max_surge_bp`) and drivers log on or off by the square root of what the
  hour paid them (after the platform's commission and the car's running
  costs) against `driver_hour_cents`, halfway, within the pool and the cap.
  Each trip drives empty to its passenger and cruises `deadhead_bp` of its
  paid distance between fares (`OnDemandStats.EmptyMetres`); electric fleets
  count the charge they need.
- **Car sharing** moves real cars. A type with a `station_asset` keeps its
  cars in the `station_bays` of every placed station
  (`core.europe-transit/car-share-station`, four bays with chargers, in the
  transport props); without one it is free-floating, `fleet_per10k` cars in
  the districts under `car_share_zone`. A rental takes a car from the nearest
  station with one within `max_walk_metres` and leaves it at a station with a
  bay free near the door (kept for it while it drives), or takes a
  free-floating car when the trip starts and ends in the zone. Members are
  adults. Every day the schemes pay the licence for their cars.
- **Mode choice** (`ModeChoice`): `TripMode.RideHail` weighs the wait, the
  drive and the fare (no parking, `ride_hail_bias`); `TripMode.CarShare` the
  walks (counted double, in the weather), the drive and the fare
  (`car_share_bias`). Both come after the other modes in the draw, so without
  them every draw falls as before. A chosen ride or rental is booked and
  reported at once with its planned time (as a taxi or a car trip); the mode
  split counts them (`ModeSplit.RideHail`, `CarShare`).
- **Car ownership**: households with shared cars in reach of home (a station
  within its walk, or home in a zone) keep one car fewer than they would,
  `car_share_forgo` of them, by a fixed draw from the household
  (`CarShareOwnership`).
- **Self-driving vehicles** (#423): robotaxis above; a road vehicle with
  `crew = 0` (core.europe-vehicles' `autonomous-shuttle`, line type
  `bus.autonomous`) runs a bus line at a remote supervisor's share an hour
  instead of a driver, and is offered only when self-driving vehicles are
  not banned city-wide (`AutonomousPolicy`); private self-driving cars,
  `private_autonomous_*` of the cars from their year, drop their owners and
  park themselves away where driverless running is allowed, cutting the
  parking time mode choice weighs (`TripOptions.CarParkFactor`).
- Saved in `transport.on-demand` ([SAVES.md](SAVES.md)).

- **On the traffic**: every booked ride puts a car on the player's roads
  (`OnDemandTrafficRoads`): empty from a free car's distance away to the
  passenger, then to the destination; every rental from the car to the
  destination. They load the streets as the other cars do and are not
  followed back (the booking already counted the trip).
- **Pick-up zones**: taxi ranks and the forecourts of rail stations,
  coach terminals and airports. A ride starting within 150 m of one has its passenger
  walk there and the car wait off the traffic lane
  (`RideQuote.AtZone`); the others stop at the kerb. `OnDemandStats`
  counts both.
- **Collisions** (#423): each service's cars have
  `crashes_per_million_km` (0.9 driven, 0.3 for robotaxis). The fraction
  is carried from drive to drive, so collisions come at their rate and the
  same on every machine (`OnDemandStats.Accidents`).
- **Safety operators**: while `autonomous_vehicles` requires one, a
  self-driving line vehicle pays a driver's wage an hour
  (`TransitVehicleType.HourCostCents`, used by the line accounts).
- **Charging**: each electric scheme's stations draw
  `OnDemandMobility.ChargeWattsPerCar` (450 W) a bay from the street's low
  voltage (`OnDemandSystem.ChargingLoads`, added by the utility system).
- **Tools**: "Car sharing bays" in the parking menu places the station prop
  (four bays with chargers). The `bus stats` console line shows the
  ride-hailing and shared-car shares beside the taxis, with each service's
  cars, surge, empty km, pick-ups and collisions.

- **Drivers' minimum wage** (#422): the ruleset's `on_demand.min_driver_hour`
  (none by default). The platform tops each online hour up to it, passes
  the cost on in the next hour's fares (`OnDemandService.TopUpCentsPerTrip`),
  and drivers come online as if paid at least that.
- **Free-floating electric cars** charge at the public kerb chargers (the
  roads' `EvCharging` bays): eight cars a charge point at most, a quarter
  of the fleet with none (the operator swaps batteries by van). Their
  energy is in those chargers' average draw.

- **Robotaxi service areas** (#423, `ServiceArea`): besides the districts'
  `autonomous_vehicles` policy, a robotaxi service may be given an area of
  its own, kept as 100 m cells: the player draws it as polygons ("Robotaxi
  service area: draw" in the buses menu, Enter adds the polygon), paints or
  erases it with a brush ("paint", "erase"; a ring round the cursor shows it, `[` and `]` step it from 50 m to 1.5 km), or gives the service the
  whole municipality again ("whole municipality", the default: no area). A
  ride starting or ending outside the area is not offered
  (`OnDemandMobility.InServiceArea`, checked in the quote with both ends of
  the trip); another service may still take it. An area with no cells
  serves nowhere. The tools send `SetServiceAreaCommand` (permission
  `transport.lines`, validated: at most 256 corners, a brush of 25 m to
  2 km) for the robotaxi service chosen in the buses menu's options row (click
  for the next); while one is open the area's edge is drawn on the map. Rides
  refused for an end outside are counted (`OnDemandStats.OutsideArea`), shown
  by the tools, the lines panel's robotaxi view ("The lines panel") and the
  `robotaxi` console command with each service's area and km². Saved with
  the fleets (version 5).

### Fares and fare zones set by the player

The ruleset's `transit.fares` are the starting point. Whoever runs the buses
by the ruleset's `networks.transit.bus` (the municipality by default; refused
where a metropolitan authority, the state or private operators run them) may
set over them, in the lines panel's fares view (the ticket button):

- the single ticket and the monthly pass (`FarePolicy`; €0 to €20 and €0 to
  €300; both 0 make transit free, a price on a free ruleset makes it flat);
  concessions, transfer time and distance fares stay the ruleset's;
- the **park-and-ride ticket** (€0 to €50 in steps of €0.50; 0 sells none;
  see "Park-and-ride ticket" below), on the row with the car park picture;
- **fare zones** (`FareZones`): up to 8 rings round a centre, at least 200 m
  apart, evenly spaced in the panel; a stop is in the ring it stands in, and
  everything beyond the last ring is the outermost zone. Each ticket costs
  `PerZoneCents` (€0 to €10) more for every zone it covers beyond the first,
  from the innermost to the outermost stop it touches (an integrated ticket
  over the whole journey, else each leg its own). The monthly pass covers
  every zone. The zones in force are drawn on the lines overlay as grey
  rings with each zone's number in it (`LineMapView.ZoneLabels`,
  `FareZones.Outline` and `LabelPoints`, #567).

`SetTransitFaresCommand` sets them (permission `transport.lines`). While
politics runs a player's change goes through `PoliticalGate.TransitFares`,
decided as `fees` are (`PlayerRequests.TransitFares`): where the ruleset
wants a vote it becomes a proposal and its approved copy applies once
enacted. The fares in force (`FareState.Effective`) feed mode choice and are
what riders pay, so dearer fares mean fewer riders and more money per rider.
They live on the transport networks singleton (`FareSettings`,
`FareZoneRing`), saved with `transport.facilities` version 5; older saves
load with the ruleset's fares and no zones. `transit` in the console shows
the fares in force.

### Park-and-ride ticket (issue #720)

A **park-and-ride ticket** is one price for leaving the car at a
park-and-ride car park for the day and riding on to the destination and back.
The ruleset's `transit.fares.park_and_ride` (in euros) is the price a new game
starts with; 0, the default, sells none, so games on a ruleset without it play
exactly as before. Whoever sets the fares sets it in the lines panel's fares
view with the other prices (`FarePolicy.ParkAndRideTicketCents`, carried by
`SetTransitFaresCommand` and through politics as any fare change); "back to
the ruleset's prices" brings back the ruleset's ticket. Code:
`Core/Routing/ParkAndRideTicket.cs` (`ParkAndRideTicket`,
`FareRules.ParkAndRideTicketCents`); tests: `Tests/EditMode/ParkAndRideTicketTests.cs`
and `ParkAndRideFaresTests.cs`.

- **Where.** Only at car parks the city runs (`Municipal`) that are
  park-and-ride sites (within 300 m of a stop, see "Park-and-ride and
  bike-and-ride" in docs/design/ROUTING.md). A private car park keeps its own
  price; bike racks are free anyway.
- **Who buys it.** A driver whose best park-and-ride trip leaves the car
  there buys the ticket when it costs less than the car park's fee for the
  stay plus the fare out and the fare back, each at the driver's own
  concession or monthly pass (the way back is taken to cost what the way out
  does). The price is the same for everyone. Otherwise they pay each part on
  its own, as before.
- **Mode choice** sees what the trip out really costs: with the ticket, the
  route without the car park's fee and, as its fare, the ticket less the
  fare back it saves (never below 0). A cheaper ticket draws more drivers to
  park and ride; a ticket nobody would buy changes nothing.
- **Money, booked once**, on the way out: of the price, the car park's own
  fee for the stay (at most the price) is the parking share, paid to the
  budget as parking fees (`fee:parking`) where those go today; the rest is
  fare income of the first line ridden. The ride back is then free.
- **Saved** in `transport.park-and-ride` version 2: whether each car left was
  left with a ticket, and how many trips bought one. Older saves load with no
  tickets. The price the player set is saved with the fares in
  `transport.facilities` version 15; older games, and fare proposals saved
  before it, keep the ruleset's.

### Journey planner (issue #717)

A tool in the planning group of the toolbar: click where a trip starts and
where it ends (a building counts as its middle, any other place as itself).
The card has a row per way of going: on foot, own bike, shared bike, own car,
taxi, public transport, park-and-ride, and bike-and-ride, a ride booked by app
or a shared car when they are to be had. Each is a picture, a bar as long as
the trip takes and the share of residents who would choose it; its name,
minutes and cost show on mouse-over. A way that is not to be had is greyed out
and says why. The likeliest way is drawn on the map, or the one pointed at:
walks dotted, rides in the line's colour, bikes green and drives grey. Public transport
opens into its walks, waits and lines; a line's chip opens the line. Two
buttons say whether the traveller has a car and a bike, kept in the player's
settings. The planner asks again every 5 seconds while the city runs.

The answer is `TransitDemandSystem.QuoteTrip`, the same quote the residents'
own trips are chosen by (docs/design/ROUTING.md, "One quote for residents and
the journey planner"), for an adult on the way from home to work, now: the
headways, traffic, weather and street lamps of this moment. It books nothing,
sends no command and is not saved. `transit journey` in the console prints the
same rows. Tool: `Presentation/Tools/JourneyPlannerTool.cs`; card:
`UI/Hud/JourneyPlannerCard.cs`; rows and legs: `Core/Transit/JourneyRows.cs`,
`JourneyLegs.cs`.

Not yet: a departure time other than now, and other travellers than an adult
going to work (a pupil, a pensioner) on the card, though `Traveller` has them.

### Sampling: why one rider in 24

Vehicles move on the movement clock, at real speeds and real headways. People
plan on the calendar clock, which runs faster: at a day an hour a whole day
of trips reaches the stops in one hour of play. If every trip rode, an hour's
buses would carry a day's passengers. So one public transport trip in
`TransitSampling.Factor` rides as a simulated rider (24 at every pace the game
has, after the people model's own sampling at faster paces); loads, crowding
and waits on each bus are then those of an average real hour. The other trips
are counted at once with the journey the planner found. Statistics multiply
riders back up to real trips by `TransitStatsBook.TripsPerRider`
(`TransitSampling.RealTripsPerRider`: the 24 requests per rider times each
request's weight, so 24, 168 or 720 by pace), riders who gave up included;
the mode split and fares add each request's weight (see
[PEOPLE.md](PEOPLE.md#sampling-and-statistics)). Running costs count each bus-hour on the road as
the calendar hours it stands for. Riders report their real door-to-door time
back to the people model, which feeds commute satisfaction.

Riders who wait longer than `max_wait_minutes` give up (reported as not
arrived); so do riders of a line that is closed or rerouted.

### Waits and changes on a stop's card (issue #722)

Under the next departures, a stop's card has **Waits and changes**: the lines
calling at the stop and, for the lines at stops within the change walk (250 m
in a straight line, as the journey planner has it), the walk there and the wait
for the line once there. A line calling at the stop shows only its wait: half
its headway now, the wait of a rider who turns up at random (the planner's
own figure). A line at another stop shows the walk to its nearest stop (at the
planner's pace and street detour) added to that wait, with the distance
beside it; its tooltip says so. Quickest first, six at most; a line that is
not running now comes last, marked "not running". The arithmetic is in
`Core/Transit/StopTransfers.cs`; the card (`UI/Inspect/TransitStopInspector.cs`)
reads the lines' stops and headways each second it is open, and the
simulation reads nothing of it. Cost: one pass over the lines' stops per
refresh of one open card.

A line at an underground stop (here or near) adds the time up and down the
stairs, escalators and gates (the quickest way in, as the journey planner has
it) to the walk, and the row shows it beside the walk ("min on stairs").
So does a line at a drawn station, by its walk graph, with the seconds at the
ticket gates of the station changed to while they are shut, as the riders'
routes count them (#1613, `StationWalk.GateSecondsInto`): nothing for the gates
of the station left, nor between two stops of the same hub. The time in the
row, the order of the rows and which stop of a line is offered all follow from
it.

Not yet: timed connections.

### When a line pays off (issue #725)

A line's statistics (the lines panel's day block) show a tile beside the cost
recovery: the **riders a day the line needs** for fares to cover that day's
costs, at the day's average fare (the day's riders times costs over fares,
rounded up), in real riders like the riders tile. It turns amber while
the day's riders are fewer and fares do not cover the costs. A day with no
riders or no fares yet is worked out at the price of a single ticket, and the
tile's tooltip says so; with free fares there is no tile, as no number of
riders covers the costs. `LineDayReport.BreakEvenBoardings` does it, and
`LineDayReport.BreakEvenRidersPerWeekday` does the same for a planned fleet
(`FleetEstimate`) from its year's costs.

Each vehicle's card in the lines panel's comparison has the same figure for a
weekday: the riders it needs for fares to cover its year (running and fleet
costs over the days of a year) if each pays the price of a single ticket;
nothing while fares are free. With fares by distance the ticket is the one for
a sixth of the round on the map, a usual ride (`FareRules.TypicalSingle`). It
leaves out discounts, passes, zones and fare evasion.

On a line that leaves the map, riders to and from beyond it count first, as many
as its vehicles carry over the timetable, each at the ticket beyond the map
("Lines beyond the map" above); riders in town pay what is left of the costs
(#1650). They pay with free travel in town too, so there the figure shows only
when they cover the costs alone. The accounts book their fares for as many
people as each vehicle stands for (#1782), so such a line earns what the figure
takes it to at every pace.

All these figures are in real riders at every pace (#1627). Every real trip
pays its fare and the costs are those of the calendar, so costs over a fare
already give real trips. Only counts of simulated riders (`Boardings`) are
multiplied by `TripsPerRider`; `LineDayReport.Riders` is the scaled count to
compare with.

The line wizard's card shows the same figure before the line is built (#715),
at the same ticket.

### Departures from a terminus (#1332)

A vehicle leaves its terminus a headway after the one before it, once its
layover is over. The vehicles standing there leave in the order they came
(`Core/Transit/TerminusQueue.cs`). The headway is the one of the hour it is
now: when the hour changes, those waiting ask again, so a night's or a
Sunday's long headway does not hold them into the morning peak. Headways are
seconds of movement, while the hours pass at the calendar's pace: in a new
game a day is two minutes of movement, so one headway spans several days.

A departure counts, and those who came while it stood get on, only when the
vehicle has really left (#1312). One held at its terminus by a signal asks
again after 5 s, leaves as soon as the track is free, and counts once.

When a rest is over is saved with the runs (`transport.runs` version 6).

### Headway balancing (issue #718)

Vehicles of a bus, trolleybus, tram, light rail, metro, commuter or heavy rail line spread out rather than
bunch: a vehicle that stops at a place with another close ahead of it stands
a little longer, so the gap behind it grows and the gap ahead shrinks, until
the two are alike (`Core/Transit/HeadwayBalancing.cs`,
`Simulation/Transport/BusService.Headway.cs`). Each vehicle is placed by the
seconds along the round its line's legs give; the hold is half the
difference between the gap behind and the gap ahead, never more than 60 s
nor a quarter of the even headway, and nothing under 5 s. At a terminus the hold
comes after the layover, on top of the timetable's headway. On the way to a
terminus nobody is held for a vehicle that stands there until its departure
(#1332). It applies only to
vehicles in service, and not to high-speed, rack, maglev or tube trains,
ferries or freight. The hold is not
counted in the leg times the line learns. It reads only the vehicles' saved
state, so every machine holds the same and no saved format changed. Cost: one
pass over the line's vehicles at each stop call.

**Turning it off** (#718). The line's timetable section has one toggle, a
picture of three of its vehicles evenly spaced: lit while its vehicles are
held to spread out, dark when each runs on its own and may bunch
(`SetLineHeadwayHoldingCommand`, `TransportEditor.SetLineHeadwayHolding`,
`BusLine.HoldingOff`). It is on for new lines and for every line of an older
save, so a loaded city runs as it did; it is offered only for the modes
holding applies to. A line turned off is saved (`transport.facilities`
version 18); `SaveLoadTests.HeadwayHoldingTurnedOffComesBackOff` checks it.
Turning it off does not change the terminus queue (#1332): vehicles still
leave their terminus in the order they came, a headway apart.

### Ridership (issue #674)

The Transit lines key has a **Ridership** row. Picked, each bus,
trolleybus, coach, tram, metro and train line is drawn leg by leg, stop to
stop, as wide as the riders on that leg in a day (real trips, scaled as the
statistics are; by the square root, the busiest leg on the map widest). Its
colour goes from the line's own colour, through amber where vehicles left
above comfort load (half the calls crowded is full amber), to red where
riders were left behind by a full vehicle (one rider in twenty is full red).
The key then shows the two colours and the busiest leg's riders. Resting the
pointer on a leg shows the line, the two stops (their numbers in the line's
stop list), riders a day, the busiest load against the comfortable places,
crowded calls and those left behind. A click opens the line, as before.
Lines sharing a street are drawn side by side, in number order, with or
without the ridership map (`SharedStreets`), where before they lay on top of
each other.

The lines panel's day block ends with the same picture: one bar per leg in
stop order, as high as its riders against the line's busiest leg, amber or
red as on the map, the figures in each bar's tooltip.

The figures are yesterday's. A line whose stops changed since (or a new
line) shows today's so far, and the key, the tooltip and the panel say it is
counting since the change. Ferries, monorails, cable cars, funiculars and
helicopter shuttles keep their own figures and are drawn at one width.

Underneath: `TransitStatsBook.RecordLeg`, called with each stop call by
`BusService` with the stop's place in the round, adds per leg the load
leaving the stop (`LineDayStats.LegRiders`), the calls, the calls above
comfort load, those left behind and the highest load leaving with its
comfort places. A late call (riders boarding at a terminus as the vehicle
leaves) adds its boarders to the leg, not a call, and so in the line's calls
of the hour (`RecordCall`, #1345); it counts as crowded once, whether before
them or by them. The legs are counted over
a key of the round's stops (`LegLayouts`, `BusService.LegLayoutOf`): a line
whose stops change starts its legs again. Nothing in the simulation reads
them. Saved with the day's statistics (format 2; older saves start with no
legs and fill after a day). The arithmetic (`Ridership`, `LegRidership`,
`SharedStreets`) is in `Core/Transit/LineMap.cs`; the drawing in
`Presentation/Transport/LineMapView.cs` is rebuilt when the lens opens or
closes, on a new day, and every 30 seconds while a line is counting today's
figures, and reuses the planned paths. Cost: one array add per stop call;
about 24 bytes per leg in memory and saves.

Not yet: ferries, monorails, cable cars, funiculars and helicopter shuttles
by leg (they wait for #434); where a stop's riders come from.

## Supply and demand statistics

`TransitStatsBook` keeps, per line and calendar hour, for today and yesterday:
departures, boardings, alightings, people left behind, place-km and
passenger-km (their ratio is the load factor; those who board as a vehicle
leaves a terminus count for the leg they ride too, #1707), the highest load
leaving a stop, crowded calls (above comfort load), and waits. Per line it also keeps
bus-km, bus-hours and fares. The day's mode split counts every trip by mode,
trips that found no public transport journey, riders who gave up and, apart from
them, riders turned away by a full platform (#1533). Each stop keeps its riders
(on and off) and those turned away, today and yesterday, and its riders a day.
`bus lines` and `transit` show them.

## Money

Fares are charged as trips choose public transport. By the line's operator:

| Operator | Fares | Running costs | Payments |
| --- | --- | --- | --- |
| Municipal company (default) | to the municipality (`fee:transit_fares`) | paid per bus-km and bus-hour (`transit:operations`); its vehicles bought (`transit:vehicles`), repaired (`transit:repairs`) and kept up monthly (`transit.fleet`) | none |
| Concession, gross cost | to the municipality | the operator's | the municipality pays a price per bus-km (`transit:concessions`) |
| Concession, net cost | the operator keeps them | the operator's | a smaller price per bus-km |
| Authority (region, state) | not the municipality's | not the municipality's | none |

A governance file may make an operator a company with offices of its own
(issue #1410, [GOVERNANCE.md](GOVERNANCE.md#organisations)): its owner key
is `transit_operator:<id>`, and while a player holds its CEO's office its
lines and fleet are theirs to run (the municipal company's fleet renewal
too), not the town's, but for what a concession's contract holds it to
(below). The shipped hierarchies make the municipal company
(its head appointed by the mayor) and the concessionaire companies; fares,
new lines and the choice of operator stay the town's.

Such a company keeps its own books (issue #1411, [ECONOMY.md](ECONOMY.md#company-accounts)):
each leg its vehicles run books crews (per hour) and energy and wear (per
km), a concession's price per km as contract income, and on the main lines
(commuter, intercity, high-speed) the track access charge
(`track_access_per_km`), which every operator pays: the town's own company's
is paid on the town's budget with its other running costs, and the town's
compensation covers it in the company's books; its vehicles bought, sold and repaired, and
each month its fleet's maintenance and insurance, go to its books; the
fares it keeps too (a net-cost contract's). Its riders' waits against the
headway give its punctuality, its riders against the town's its share. A
private company, played or not, buys vehicles only out of its cash ("The
company cannot afford it."), and one insolvent (four months overdrawn, or
past its debt limit) hands its lines and vehicles to the town's own
company and takes no line for three years (issue #1786); after that it asks
10 % more per kilometre for each time it failed. The town's own company's books mirror the town's budget.

**A concession's contract** (issue #1412, `Commands/LineContracts.cs`).
While a player runs a private company, each line it operates under a
concession has a contract: the timetable and the vehicles the line had when
the player first changed them. The company may run it within the operator's
`service_margin` ([RULESETS.md](RULESETS.md); a third by default): each
headway shorter or longer by that share, at the same hours, and up to that
share fewer vehicles (more are its own affair, while its cash and the
depot's bays allow). Anything else is refused with the reason. The contract
is what counts, not the timetable of the day, so small steps never add up
past it. The route (stops, shape, way out of the map), closing the line, the
fares and the choice of operator stay the town's. The type of vehicle is the
company's to choose.

The town changes the contract by changing the line's timetable or vehicles in the
lines panel as usual: while another player runs the company that sends
`SetLineContractCommand`, the line runs it at once and the company is told.
What the town leaves alone keeps the contract's value. Handing the line to
another operator or closing it ends the contract. While nobody plays the
company there is no contract to keep: the town runs the line as before. A
line of the region's, while the region is played, is not held to one either.

Running costs come from the vehicle spec: maintenance and energy per km
(diesel at €1.10 a litre on rails and €1.40 on roads, electricity at €0.14 a kWh,
the ruleset's `road_costs.energy`, #1373), a driver at €28 an
hour with overheads. The municipal company buys its vehicles and pays
their yearly maintenance (growing with age) and €3 000 insurance each (see
"Fleet"). Depots and stops keep their own upkeep (`transport.facilities`).

**Budget cuts cut service** (issue #567). When the transport department can
pay only part of its costs (`MunicipalBudget.ServiceLevelBp`, set by the
monthly budget step under `OverrunRule.CutService`), the lines run that much
of their service: every timetable's headway is stretched in proportion
(`ServiceCuts.Headway`: at 80 % a 10-minute service runs every 12.5 minutes),
never below a quarter of the service (four times the headway), from the
next calendar minute. The vehicles still run their timetables' order; the
journey planner and mode choice see the longer waits, so fewer ride. The
city is told when the cut begins or changes ("Public transport cut back")
and when the full service is back; below 90 % the vehicles are also not
maintained (see "Fleet"). The level told is saved with the runs, so a
loaded game does not tell it again.

## Freight: loading and unloading

Road shipments of the economy become vehicles (`Deliveries`,
`TrafficFreightCarrier`). A shipment a local haulier carries (issue #301,
[ECONOMY.md](ECONOMY.md), "Hauliers") reaches the carrier only once the
haulier's vehicles are at the seller's door, so a busy fleet delays it:

- **Vehicles by weight**: full 25 t articulated lorries while the goods fill
  them, then the smallest that takes the rest: a van (1.4 t), a rigid lorry
  (9 t) or another articulated lorry. Vans drive as cars but are drawn as
  vans (role `van`, `core.europe-vehicles/panel-van`); rigid lorries carrying
  liquids, gases or dangerous goods (a tunnel code, issue #235) are drawn as
  `core.europe-vehicles/tank-lorry` (`TrafficFreightCarrier.InTank`; articulated
  tankers keep the articulated lorries), the
  ordinary lorries while the catalog has none.
- **Couriers' motorcycles** (#935): a shipment of 100 kg or less goes by
  motorcycle for the country's share of them (`traffic.courier_motorcycle_share`,
  else `motorcycle_share`; `Deliveries.ByMotorcycle`, by the load and its two
  ends, so every machine picks alike), whatever the goods. It takes a minute to
  stop, keeps to no delivery window, never boards a car shuttle and stops at the
  door off the lane. A haulier still books one of its vans for the job.
- **Bays** come from what a firm does and its floor area: producers a dock
  per 2 000 m² (at least one), shops a yard per 2 500 m² (smaller shops unload
  at the kerb), offices and services the kerb. Where a road leaves the
  map every vehicle has a dock at once (#2119): they are those of all the firms
  beyond the map, so nobody queues there and the road is what limits the trade.
  Freight yards, ports and airports have their own gates; one whose number is
  not known has 8 docks (`TrafficFreightCarrier.LinkDocks`).
- **Handling time**: a few minutes to pull in and do the paperwork (3 for a
  van, 6 for a rigid lorry, 10 for an articulated one), then the goods at the
  bay's rate: about 100 kg a minute by hand trolley at the kerb, 400 with a
  pallet truck in a yard, 1.5 t with a forklift at a dock; bulk tips, liquids
  pump, cold chain is a fifth slower.
- Vehicles **queue** for a free bay; at the kerb, a vehicle that finds the
  loading zone taken double-parks instead (counted). A vehicle booked a bay
  that then cannot set off (no route for it: a lorry ban, access-only roads,
  a tunnel it may not use) gives the bay back (`BaySchedule.Cancel`, #541),
  so the vehicles after it are not kept waiting for it, and nothing it would
  have waited for a delivery window is counted; it goes by estimate.
- **Loading zones** are the kerb bays reserved for loading (`road bays loading
  <per 100 m>`, or the loading pictogram). A kerbside delivery uses the nearest
  zone within 80 m of the door, as many vehicles at once as the zone has bays,
  shared by every shop around it; when they are all taken, it double-parks.
  With no zone near, it stops at the shop's own frontage (one vehicle at a
  time; the next one double-parks).
- **Kerbside loading blocks a lane** (issue #182). A van or lorry unloading
  at the kerb with no loading bay to use (none near, or all taken: it stops
  at the frontage or double-parks) stands in its traffic lane at the door
  for its whole handling time (`TrafficSim.StandAtEnd`,
  `TrafficAgent.StandingUntil`, `Deliveries.StandsInLane`). It keeps its
  place in the lane's queue, so the traffic behind queues at it, or changes
  lanes round it where the street has another lane the same way (moved
  every tick: MOBIL sees a stopped vehicle ahead); a vehicle standing to
  load is never taken off as stuck, though the traffic held behind it can
  be. Yards, docks and a free loading bay keep it out of the traffic, which
  is what loading bays are for. Loading at the seller's kerb does not stand
  in the lane yet (the vehicle joins the traffic once loaded; sellers are
  mostly producers, with docks). Saved with the traffic (traffic.agents 10).
- **Delivery windows** (issue #182). A district can keep lorries (over
  3.5 t; vans may come at any time) to delivery hours: the district panel's
  clock button, or `SetDistrictDeliveryWindowCommand` (planning districts
  permission), with the ruleset's hours (`traffic.lorry_delivery_window`,
  07:00 to 11:00 when it gives none) or the command's own; past midnight
  when the end comes first (night deliveries). Hours are the calendar's. A
  lorry loading in such a district starts when the window opens; one bound
  for such a district sets off so as to arrive when it opens (by the
  door-to-door estimate), and one that gets there with it shut (slower than
  the estimate) waits off the street and unloads when it opens again. The
  windows are saved with the districts (core.districts 2).
- Goods are delivered when the last vehicle of the shipment is unloaded.

`transit freight` shows the vehicles (couriers' motorcycles since the game was opened: that count is not saved), bays, loading zones used (and deliveries with none near), double-parking and queuing, the vehicles that stood in the lane at the kerb and the lorries that waited for a delivery window.

## Lines the state runs (issue #893)

Where the depot and the track are the state's (`RailRules.Current.OwnerOf`;
the commuter railway in most rulesets), the town cannot run a line of its
own. The line tool lets it ask instead: click the state's depot, then two or
more of the state's stations, and the ask button (`state.ask`, a train) takes
the place of the refusal. The reason a stop cannot be used shows at the
cursor. `[` and `]` change the headway (10, 15, 20, 30, 60 or 120 minutes,
every day 06:00 to 24:00; `StateLinePlan`). Shift with `[` and `]` asks for
trains more often at the weekday rush hours, 07:00 to 09:30 and 16:30 to
19:00 (the game's rush hours, as in `Casualties.OutdoorsShare`): none, or
any offered headway shorter than the rest of the day's. The fleet is sized
for it, and shrinks to what the depot has room for, counting the bays each
train takes (a 400 m set takes two 200 m bays; `StateLinePlan.TrainsThatFit`,
#1426); the line is refused only when not one train fits.

- **The request** is a lobbying request of kind `Line`
  (`AskStateLineCommand`, `Core/Politics/Lobbying.cs`), checked when sent:
  the depot and every station are the state's, within 15 m of a click, at
  most 32 stations, a train type that fits the track (gauge, power,
  platforms; `TransportEditor.StateLineCheck`). Its target names the stops
  and the headways (`StateLinePlan.Target`, `commuter.30p10.<hash>` with
  rush hours), so the same line asked again is the same request. Its title
  says how often the trains run, rush hours too. Its cost is the trains to buy plus a year of running
  (`StateLinePlan.Estimate`, `FleetEstimate`); the national transport
  programme pays it, so the town's share is nothing.
- **The review**: like any request, it waits for the quarterly review and
  the meetings that win the state's stance; refused, the news says so.
- **Granted**, `StateLineCommand` (payload `state.line`, kept in saves while
  waiting) opens the line: the national railway operator
  (`TransitOperator.NationalId`, an `Authority`) runs it, buys its trains
  and keeps its fares; the town's books see nothing of it (see "Money").
- **The state's ledger** (`StateLedger`, in the politics world; politics
  save version 13) books what the national operator spends and earns on
  these lines, by line and calendar month, the latest 36 months: the trains
  it buys (at their price, as the fleet buys them), running them (per km
  and hour as they run, `TransitAccounting.OperatorCost`; their repairs;
  and each month a twelfth of their yearly maintenance and insurance) and
  the fares (`BusService.ChargeFare`). `TransportSystem.StateLedger.cs`
  books them. The state tab of the politics panel shows them under the
  national transport programme: this year's trains, running, fares and
  what they made the state, then each line's this month, as icons and
  figures with the words on mouse-over.
  The line's number is remembered against the request
  (`StateLineRequests`, politics save version 12).
- **The card** (`LinesPanel.StateLine.cs`) shows the state operator, the
  trains, the headway and the rush-hour headway (a briefcase), the stops and the statistics. The town may rename and
  recolour it; stops, timetable, fleet, operator and closing are the
  state's (`TransportEditor.StateLineReason` refuses those commands).
  "Ask the state for a change" opens the line tool on the same line: a
  change of stops, headway or rush-hour headway is a new request, decided at a review like the
  first; granted, it changes the line in place (or replaces it when the
  train kind changes).
- In the editor (and with god mode on) the owner is not checked: the line
  tool makes an ordinary line at once, and the state's lines can be edited.

Script step: `expect-state-line [seconds]` (`docs/UI.md`) waits for a
national line to call at a station; `Tools/hudrun/normal-transport.txt`
ends with one.

## The track menu (issue #612)

The Tracks menu has a button per kind of line (two tracks, wired where the
kind may be), the tram tracks, the rack systems and the gauge changers: the
plain one, which joins any two gauges, and one for each pair of gauges the
rules lay on one track (#1151: Spain's between standard and Iberian gauge,
Poland's between standard and Russian gauge). A changer with a pair takes
track of those two gauges, or of their families, and no other: other track
does not run on into it (`GaugeChangers`, preset id
`core.rail.gauge-changer.<mm>-<mm>`). With
a railway in hand, rows of named buttons change one thing and keep the
rest: tracks (single to quadruple), electrification (none, overhead wire,
third rail), power system, steel or rubber-tyred (third-rail metro only,
#1189, below), a closed or glass-topped tube (the vacuum tube only, #1179,
in "Maglev and vacuum tubes"), and gauge (the dual pairs among them). The
gauges are the kind's own and those of the game's region (#1151: a game in
Russia builds to 1520 mm and offers standard gauge and 1524 mm too; see
RULESETS.md, "Railways"). A row
shows only what the ruleset gives the kind (`RailPicker.With`,
`Core/Rail/RailPresetChoice.cs`: every choice is a built preset), so a
country's ruleset decides the choices; an unwired line has no power row,
and a change of electrification keeps the power system if the new one has
it, else takes the kind's own. A choice the state builds or whose track is
not built yet in the game's year is greyed like the preset buttons. Noise
walls stay on through a change. With tram track in hand, a row sets its
gauge (the light-rail kind's gauges; `WithTrackGauge`). Presets that
packages add have a row of their own, by name
(`UI/Hud/RailPickerOptions.cs`). The `rail` console command changes the
same track in hand.

With a street with tram track in it in hand, the Roads menu has the same
gauge row (`road gauge` in the console).

Not yet: what #434 moves is the menu's list of kinds.

## Rubber-tyred metro (#1189)

Paris metro lines 1, 4, 6, 11 and 14, and the metros of Montreal, Mexico
City, Santiago and Lausanne, run on rubber tyres. Beside each pair of
running rails lies a rolling track (piste) for the tyres, and beyond each
piste a guide bar on insulators that the train's horizontal guide wheels
run against and that carries the current. The steel rails stay: the train's
steel safety wheels take them over the points and if a tyre fails, and
steel-wheeled trains run on such track too.

- **Track.** Third-rail metro presets come in a second version equipped for
  rubber tyres, its id ending `-rubber`
  (`core.rail.metro-double-third-rail-750v-dc-standard-rubber`;
  `RailPresets.OffersRubberTyred`: third-rail metro in a single gauge). The
  Tracks menu's running-gear row (two pictograms, steel and rubber) and the
  `rail` console command (`rubber`, `steel`) switch between them. The flag
  lives on the preset (`RailCrossSection.RubberTyred`), so a segment keeps it
  through its preset id: saves, undo and multiplayer carry it with no new
  field. A package's rail preset sets it with `rubber_tyred = true` (needs
  `electrification = "third-rail"`); the map import lays it where a
  `railway=subway` way has OSM's `rubber_tires=yes`. It has no return rail.
- **Rule.** A train whose asset says `running_gear = "rubber_tyred"`
  (ASSETS.md) runs only on such track; a steel-wheeled train runs on both
  (`TrainRoutes.RunningGearFits`, in `TrainRoutes.CanRun`). Kind, gauge and
  power are checked as before; the guide bars count as the track's third
  rail of its power system. No rubber-tyred train passes a gauge changer.
- **Drawing.** `ThirdRailPresenter` draws, instead of the conductor rail, a
  piste each side of every track (centres 1.98 m apart, 0.38 m wide, top
  level with the rails) and a guide bar on insulators outside each (2.5 m
  apart, 0.25 m above the rails), broken at junctions as a conductor rail
  is (`ThirdRailLayout.PisteOffset`, `GuideBarOffset`).

## Guided trams on a central rail (#1261)

Paris T5 and T6, Clermont-Ferrand, Padua, Venice-Mestre and Medellín run
guided trams of the Translohr type: rubber tyres on the road, steered by a
single rail 8 cm high bonded into a concrete slab between the tyre paths,
which pairs of steel guide wheels at 45° clamp on every axle, so the tram
never leaves it. Built on the rubber-tyred rule of #1189; the figures are
#1257's (above, "Tram figures and the Lisbon corner fixture"). The game has
the Translohr type only: no tram that leaves its rail and runs as a bus
(decided 19 Dec 2026).

- **Track.** Tram track with a central rail has no gauge, so it keeps 0
  (`CentralRail.GaugeMm`; "Gauge numbers" above, #1307) as the
  street's or the tram track's gauge (`CrossSection.TrackGaugeMm`): saves,
  undo, multiplayer, presets and junction stamps carry it as any gauge, and
  it joins only track like it. The tram gauge rows of the Tracks and Roads
  menus end in **Central rail** (named on mouse-over); the console's
  `road gauge central` (or `central-rail`, `guided`, `0`) sets it, a gauge
  number sets rails again.
- **Rule.** A vehicle whose asset says `running_gear = "central_rail"`
  (ASSETS.md) is a guided tram: its gauge is the central rail's, it runs only
  on central-rail tram track, and no tram on steel wheels runs there
  (`Traction.TramTrackFits`, the tram lane filter in `BusService`). Of the
  railways it runs only on light rail with a central guide rail (#1283,
  `TrainRoutes.CanRun`), where no other train runs, and it is never regauged.
  Its wire is the street's, as for any tram.
- **Its limits.** 2.20 m wide; curves down to 10.5 m and grades up to 13 %
  (`CentralRail.TightestCurveMetres`, `SteepestGradePercent`; the vehicles
  carry them as `min_curve_radius_m` and `max_gradient_pct`, so the tram
  checks of #1258 apply them). A double track takes 5.41 m against 6.50 m on
  rails (`DoubleTrackMetres`).
- **Widths** (#1284). Giving a street's or tram track's preset a central rail
  makes each track strip of the usual width 2.705 m wide
  (`CentralRail.LaneMetres`), so two take 5.41 m, and giving it rails again
  makes them as wide as they were (`CrossSectionEdits.WithTrackGauge`). A
  strip the player made another width keeps it.
- **Track of its own** (#1283). Light rail has a central-rail form, one to
  four tracks, with overhead wires or none: the gauge row of the Tracks menu's
  railways ends in **Central rail** for light rail, and the console takes
  `rail light double central`. Its preset ids end in `-central`
  (`RailPresets.CentralRailForm`). Two tracks take 5.41 m, on a concrete slab
  with no sleepers or ballast under the rails. Any other railway kind, a
  third rail and dual gauge refuse it, and a gauge of 0 anywhere else in a
  railway preset is still a mistake (`RailCrossSection.Validate`). A guided
  tram runs from it into a street's central-rail track as a tram on rails
  runs from light rail into a street's rails.
- **Drawing.** One rail on the track's middle line, no sleepers, and a
  concrete tyre path 0.4 m wide each side, 0.85 m out (an estimate from the
  body's width), where the corridor is not asphalt or concrete; on asphalt
  or concrete the tyres run on the roadway, as OSM's `rollway=roadway` says
  (`CentralRail.TyrePathSurface`, `RoadMeshBuilder.AddCentralRail`).
- **Switches.** A switch moves the rail: one flexible blade from the toe,
  as long as it takes the two roads to be 0.3 m apart
  (`CentralRail.BladeLength`: √(2 R × 0.3), 3.9 m on a 25 m tram switch,
  2 to 8 m), lies along the road it is set for; beyond it each road has a
  fixed rail of its own, so the other road's rail starts where the blade
  ends (`CentralRail.FixedRail`). A point machine stands beside the toe. No
  frog and no check rails: nothing crosses (`SwitchParts.CentralRailParts`).
  Until a tram comes a blade lies for the straight road, or at the end of a
  passing loop (#1279) for the tram coming up the single track. Whether real switches are
  flexible single rails or rigid two-rail pieces is not confirmed (photos
  show both); the flexible kind is drawn.
- **The blade follows the route** (#1284). `SwitchBlades.Find` gives every
  blade with the roads it can lie along, `RailSwitchPresenter` draws it where
  it lies and rebuilds its mesh only while one moves, in the traffic's time
  (two seconds, as tram points take). At facing points it lies as the
  traffic's points do (`IBladeSource.PointsAt`); elsewhere, and at a switch
  met from behind, the tram let onto a road or on it sets the blade over
  (`TrafficSim.TrackTurnTaken`), and it stays so after. Display only, so
  nothing is saved. Steel switches are drawn set for the straight road.
- **Import.** A tram way tagged `guide_rail=centre` (as Padua and
  Venice-Mestre are, with `rollway=roadway`; `center`, `central` and
  `rubber_tires=yes` are read too, `CentralRail.IsGuidedWay`) gives the
  street it runs in, or the street it is, central-rail track, and a way laid
  as track of its own (#1120) tram track with a central rail (#1283, #1327). A
  street drawn as two carriageways has it when either is tagged.
- **Lines OSM does not tag** (#1282). Paris T5 and T6, Clermont-Ferrand and
  Medellín carry no such tag (checked on 19 Dec 2026: their ways have
  `railway=tram`, `electrified`, `voltage=750` and surfaces only). The
  ruleset lists them by place and line (`rail.guided_lines`, RULESETS.md;
  `GuidedLines`), and the import gives a tram way the tag when it lies in the
  line's place and its `ref`, a word of its name or its operator is the
  line's. Nothing is asked of the network. A way with a `gauge`, a
  `guide_rail` or a `rubber_tires` tag of its own is never matched, so T1 and
  T8 beside T5 (tagged 1435) keep their rails; a way with none of these tags
  (some yard tracks of T5 and T6) stays on rails too.
- **Vehicles.** `core.vehicles-guided-trams`: the STE3 (25 m), STE4 (32 m),
  STE5 (39 m, #1285) and STE6 (46 m), ASSETS.md.

## Switches, bends and joins (#1147, #1154, #1142)

Where railway track meets at a node, the lane network
(`Core/Roads/Lanes/LaneNetworkBuilder.Track.cs`) lays each way through it:

- **Straight on at line speed.** A train running on through a node keeps its
  line's speed (and its curve's), not the junction's 29 km/h. Each track runs
  on into its own track beyond the node, matched across the line, so a
  four-track line has no crossover at every node; a crossover is only where
  the player connects the tracks (the lane connector) or where the lines
  really part.
- **Switches by size** (`Core/Rail/RailSwitches.cs`). Where a track has two or
  more ways out (a facing switch) or in (a trailing one), each passes a
  switch. A line gets the shortest switch whose diverging road keeps half its
  speed: 1:12 (500 m, 60 km/h) on commuter lines and metros, 1:18.5 (1200 m,
  100 km/h) on main lines, 1:42 (6 km, 160 km/h) on high-speed lines; trams
  R50 (20 km/h). Where the junction has less room, the largest switch whose
  curve fits. The straight road runs at line speed; the diverging road at the
  switch's speed, and no faster than its curve allows with no cant
  (`RailRules.LevelCurveSpeed`). `RailSwitches.Layout` gives where the blades,
  frog and check rails lie along it, for drawing (`SwitchParts`).
- **Bends are eased, not cut** (`Core/Rail/RailBends.cs`,
  `Core/Roads/Lanes/TrackJunctionRoom.cs`). A railway node gives each of its
  curves room: its arms are cut back R tan(θ / 2) for a curve of the line's
  least radius (plus half its width, so the inner track keeps it). A bend
  between two arms is always joined, eased as far as the arms allow
  (at most 45 % of each), and taken at its curve's speed. A branch leaves
  straight from its switch up to 30° (with half a degree of slack, so a
  branch at exactly 30° joins everywhere), and sharper where the junction has
  room for its curve; a sharper branch with no room is left out.
  The track tool refuses a track with no room for its curves before the
  click. The arm a branch leaves alongside does not count
  (`TrackJunctionRoom.IsBesideItsSwitch`): a branch at 9° makes a hairpin of
  171° with it, which no train takes. Where only two tracks meet, a hairpin
  is the only way through, and is refused without its room.
- **Trams** turn street corners, up to 120°, never round a hairpin between
  nearly parallel arms, and never U-turn at a junction: they come round on the
  turning loop where their track ends (#193), or at a dead end. A tram's
  straight run through a junction keeps its line's speed; a tram turning
  keeps the junction's.
- **Wrong-line running** (#1116, `LaneNetworkBuilder.WrongLine.cs`). A lane
  rule that joins two tracks running opposite ways (an imported crossover on
  a double-track line, or one laid with the lane connector) takes a train
  onto the other track against its way, or brings it back. That track may
  then be run both ways (`NetLane.WrongLine`): from the crossover along the
  line through each node where the line simply runs on (two arms, as many
  tracks, the track in the same place), up to 2 km
  (`LaneNetworkBuilder.WrongLineReachMetres`), until the line branches, ends,
  or the track beyond runs the train's way. A train runs it only straight on
  along its own track: the end of the stretch gets no crossover or switch of
  its own. Its traffic gets a lane each way, as a single track's, so its
  block is held by one train whichever way it runs (no moving block there),
  and a train goes onto it only when its way leads there: a platform on that
  track, or to turn back. Not yet: a cost for running against the way where
  both tracks would do, and the signals drawn for it.
- **Changing sides** (#1729, `IntersectionGeometry.ChangeOver.cs`,
  `LaneNetworkBuilder.ChangeOver.cs`). Where double track kept to on one side
  meets double track kept to on the other, a railway's, a light railway's or trams' in a
  street, each track crosses to its place on the other side
  (`NetTurn.ChangesOver`), so the two cross each other at grade. The two pieces are cut back
  for curves as wide as the line's switches (26 m for trams), at most 45 %
  of each; trains take them at the speed of a level curve, slowly where the pieces
  are short. The crossing is one route at a time, as any crossing of tracks: a
  home signal on either side holds a train while another is on it (trams wait
  for each other in the street). Wrong-line running ends there. Single
  track runs straight on. A flyover is the player's to build: single track on
  either side of the change, one over the other.
- Each turn keeps its own speed (`NetTurn.SpeedLimit`), its switch
  (`NetTurn.SwitchSize`, `RailSwitches.Sizes` index + 1) and whether it takes
  the diverging road (`NetTurn.Diverging`).

**Station and yard tracks** (#1116): `RailRules.IsServiceTrack` (OSM
`service=yard|siding|spur|crossover`), `RailRules.ServiceMinRadius` (100 m for
main lines, 60 m metro, 18 m light rail) and `RailRules.TrackSpeed` (OSM
`maxspeed`, else 30 km/h on service track) are there for the import;
`RailBends.AverageRadius` judges a short turnout piece by its mean radius.

The import uses the service-track limits, OSM's `railway=switch` nodes
(a short piece there is a turnout's) and its stations, through which a
running line is slowed to 80 km/h (docs/ROADS.md, "Railways").

**Chosen in the track tool** (#1147). With a railway in hand, X runs
through the switch sizes the line may take, shortest first, and back to the
game's (to suit the line's speed); the tool's line shows the choice. Where
the railway drawn branches off track (it ends where two railway arms
already meet, or part-way along a railway), the choice is set on that
junction once it is built (`RoadTool.Switches.cs`, a `SetJunctionCommand`
after the build), as the junction's page sets it. The build is priced for
the line's own size, as before.

**Switches drawn, priced, chosen and refused** (#1147):

- **Room for the switch.** A branch within a switch's angle cuts its railway
  arms back far enough for the line's switch to curve off at its own radius
  (`IntersectionGeometry.Arm.SwitchRadius`, `TrackJunctionRoom.Raise`; at most
  45 % of each arm), so the toe stands well before the point where the lines
  part and the branch is taken at the switch's speed.
- **Drawn.** `RailSwitchPresenter` draws each switch's blades (toe to heel),
  frog, check rails and point machine along its own length; which turns are
  switches is `TrackSwitches`, where the parts lie `SwitchParts` (Unity-free).
- **Sleepers** (#1176, `Core/Rail/SleeperLayout.cs`). One look on plain
  track, through junctions and switches and under buffer stops: the same
  size, height, material and spacing everywhere. A sleeper is 0.26 m wide and
  as long as the gauge needs (gauge + 1.165 m: 2.6 m on standard gauge,
  about 2.17 m on metre gauge). Along each stretch of track, a segment or a
  track through a junction, they lie evenly about 0.65 m apart, half a step
  in from each end, so the spacing runs on across the node with no jump.
  Through a junction each track is laid once (not once for each way), the
  straight roads first. Where a switch's diverging road runs close beside
  the straight one, the straight road's sleepers become long switch timbers,
  square to it, under both tracks, until the two are a sleeper's length
  apart; then the diverging road has its own. A crossover's diagonal takes
  timbers from whichever track it is nearer. A track crossing another at
  more than 30° stops its sleepers at the other's.
- **Priced.** Track drawn off a line lays a switch per track; each costs three
  metres of the line's track per metre of switch (`RailSwitches.PriceCents`):
  about 200 000 for a commuter line's 1:9, several million for a high-speed
  1:42. The plan shows it in the railway's cost and the build charges it.
- **Refused.** Where not even the shortest switch the line may take fits
  before the next junction (along the new track and the arm it leaves beside),
  the tool refuses, saying the room needed and the room there is
  (`RoadPlan.Problem.SwitchRoom`); where the line's own size does not fit, the
  longest shorter one is laid and priced.
- **Chosen.** The junction's rules page has a row of switch sizes where three
  or more railway arms meet: the game's (to suit the line's speed) or one the
  player picks, kept in the save (`JunctionSettings.SwitchSize`). The lane
  network lays it where its curve fits, else the longest that does.

**Tram and light rail** (#1111): tram track runs on into light-rail track of
its gauge, and trams run along light-rail track (trains still keep off tram
track; other railways never join it). The junction's card lists the tram turns
(#1142): each way from one tram arm into another, by the sides it runs from
and to, and why one is left out (too sharp a turn for a tram, or the tracks
not joined that way).

## Railway signals and track ends

Drawn by `RailSignalPresenter` from the traffic network's railway lanes
(placed again whenever track is built, extended or bulldozed).

- **Home signals** (#1148, `HomeSignals`) stand before every junction, on the
  approach lane 3 m short of its end, where the points begin (the toe; a
  train held at it stops at the end of its lane): where a lane splits at points, or where its route crosses or
  merges with a route from another lane. A lane under 12 m long has none: the
  signal before it covers it. The home signal is green while a train has its
  route from there set and locked, red while every route from there is held
  (another train holds a route that crosses or merges with it, or holds the
  lane it leads into: the overlap past the signal), amber while some are. It
  shows the route set: for a diverging route, a feather of white lamps leaning
  to the side it turns to, one lamp per 20 km/h of the diverging speed (the
  switch's size, #1147; six at most), so a 1:9 switch shows two and a 1:18.5
  shows five. The distant signal's warning is the amber of the main signal
  before it: it shows amber while the home signal ahead is red.
  Flank protection: the points stay locked in the position set until the tail
  of the train that set them has cleared them, so a second train waits at its
  home signal rather than have them thrown under the first. A distant signal
  of its own (`HomeSignals.DistantBack`) belongs a braking distance (at 0.9
  m/s², 100 m to 2 km) before a home signal whose main signal stands nearer
  than that; it shows green or amber, never red. It is drawn on its own post
  (`DistantSignals` finds the place by walking back along the single way into
  the home signal's lane, clear of any main signal's post; it stands as far
  back as the track goes when a junction or an end comes first). None on metro.
- **Main signals** (`core.europe-railways/rail-signal`) stand 6 m into a
  railway lane a railway turn leads into, facing the trains: on a plain run
  once the track since the last signal reaches a block (a junction's exit
  needs none: the home signal before it is the last one, and the count of
  track since the last signal starts again there) (#992, `TrackEnds.BlockLength`: 400 m for light rail, 500 m for
  metro and rack, 1.5 km for commuter lines, 2 km for main lines, 2.5 km for
  high-speed lines; none on metro track, which runs on moving blocks (#205):
  its signals stand only at junctions and depot entrances), however many
  short lanes a run is made of (a landmark
  deck's line has a point every 50 m). A signal is red while a train is
  anywhere up to the next signal, amber while the stretch past that one is
  held, green otherwise. It stands 2.6 m from the track, pulled in where
  another lane (a road, its edge strip, a pavement) runs beside the track,
  to stay 0.55 m short of that lane's centre and at least 1.8 m from the
  track (#992, `TrackEnds.SignalAside`): on a bridge deck with the rail
  between the carriageways, on the wall between them at most. The lane leaving an **open end** has none
  (#417, `TrackEnds.SignalAtEntrance`): nothing comes up to it. A terminus
  platform gets no starting signal either: the view does not know which
  ends are station tracks (decided for #417).
- **Gantries** (`signal-gantry`, #436): where three or more tracks run side by
  side on one road, pairs of tracks going the same way share a gantry over
  them, stretched to their spacing (0.8 to 1.4 times the 4.5 m it is drawn
  for), its lamps over each track; a track left over keeps its post.
- **Buffer stops** (#417, `Core/Rail/TrackEnds.cs`): every track end no
  railway turn joins gets one, one per track however many lanes run on it,
  facing the trains, its buffers `TrackEnds.Clearance` (4 m) short of the
  end, so the whole stop, its frame behind the buffers too, stands on the
  last metres of the track, on the track's own ballast, sleepers and rails:
  the model brings none of its own (#1176). It is drawn for standard gauge
  and stretched across the track to the lane's gauge
  (`TrackEnds.EndPieceAcross`), so its frame, friction shoes and buffers
  stand on the rails of metre, narrow and broad gauge too. Track within 40 m of the map's edge leaves the map and gets none. The
  piece drawn is the kind of railway's (`TrackEnds.EndPieceFor`): the friction
  buffer stop for every kind by default, metro included; a package or ruleset
  may set another, or none, with `TrackEnds.SetEndPiece`. Tram track on the
  street and monorail beams are not railway lanes and get none. #434 will
  move the end piece into the track types' content.
- **Shunting signals** (`shunting-signal`, #436): a dead-end track of 1 km or
  less (a siding) gets a ground signal 6 m before it runs out to the points.
- **Signal boxes** (`signal-box`, #436): one per junction area (railway
  junctions with points, within 600 m of the area's first junction by id,
  `TrackEnds.JunctionAreas`), 9 m beside the track 40, 70 or 110 m before
  that junction's points, its glazed front to the line, on the first side
  and distance where its middle stays 7 m clear of every lane; an area with
  no clear spot has none, and nor does a spot beside track on a structure
  or in a tunnel. Drawn only: its three jobs are not in the
  economy, and buildings are not checked for (only lanes).
- **Side** (#990, `TrackEnds.SignalSide`): a signal post or shunting signal
  stands on the outer border of the trackbed, never between tracks: on the
  running side of the line's kind on that track (the left where its trains keep left)
  when no other track runs beside it there, otherwise on the other side;
  single track and a middle track keep the running side. Road traffic
  lights already stand on the kerb side of the outermost lane.
- **Height** (#986, `TrackEnds.StandHeight`): signals, gantries and
  shunting signals stand on the ground beside the track where the track is
  within 2 m of it (an embankment, a cutting), and at the track's own
  height where it is not: on a bridge's or viaduct's deck, or a tunnel's
  floor.
- **Footbridges** (`footbridge`, #436, `LevelCrossingPresenter`): where a
  footpath (two or more footway arms) crosses a motorway or trunk road at
  a node, a footbridge stands over it along the path. Drawn only: people
  still cross on the level. Across railway track the path is drawn
  crossing on the level instead, as people walk it, between two
  staggered gates on each side (#1141): one or the other, never both.
- **Trains obey them** (#1148, `BusService.Interlocking`, `RouteClaims`). A
  block is one track piece's lane, one per direction, so the opposite track
  of a double track is not held (a single or reversible track is one block
  both ways). A moving train keeps the blocks under its own length until its
  tail has left them, not only its front, so a train facing it at a passing
  loop waits until it is wholly off the single track and through the switch.
  The junction is held as routes, set as the train comes to it:
  a moving train asks for the route through the next junction ahead once it
  is within its braking distance at the line's speed plus one block of it,
  and gives it up as its tail clears. Asks are served nearest first (a train
  too close to stop goes first); a route that crosses or merges with one
  already given is held at danger and its train stops at the end of its lane,
  at the red home signal, until the other has cleared. A train sets off from
  a stop only if the first junction on its way, when within that distance of
  the stop, is clear; farther junctions do not hold it at the stop. Turns that
  part from the same lane do not conflict: the train in front holds the lane.
  The drawn aspect is that state; nothing is saved (everything is worked out
  from the trains' routes each tick, in the same order everywhere, and again
  on the first tick after a load). Not yet: no flank protection beyond
  crossing and merging routes (a switch set to keep a train out).
- Not yet: trains are not given a stop line short of the buffer stop; they
  stop at stations, which never reach the end of the track, and
  `RailFreight` keeps its sidings' last metres free. Depot exits get no
  shunting signal of their own.

## Freight trains

**Cargo flows (issue #723).** `transit flows` in the console lists the heaviest
flows of goods on their way, whatever carries them: tonnes from one 500 m square
of the map to another, by lorry, freight train, ship, plane or pipeline, with
the number of shipments, and the tonnes by carrier first. Goods coming in from
or leaving for beyond the map say so in place of a square. Equal weights are
listed in a fixed order, so every machine shows the same. The arithmetic is
`Core/Transit/CargoFlows.cs` over `EconomyWorld.ShipmentsOnTheWay`; it only
reads. The map mode "Goods on their way" (`cargo-flows`, `CargoLensMap` in
`Core/Economy/EconomyLenses.cs`, drawn by `UI/Hud/EconomyLensOverlay.cs`)
colours the ground within 150 m of where a load starts or ends a trip by the
tonnes touching it; its legend gives the tonnes leaving and arriving where the
camera looks, the tonnes by carrier and the heaviest flow. It is built at most
every five seconds of real time. The legend has a row for each carrier on its
way, in the carrier's colour with its tonnes: click it to hide or show that
carrier; and a row that goes through the goods on their way, one at a time, then
all again. The choice (`CargoFilter`) lasts the session and is never saved.

Goods sold beyond the map are on their way too, until their carrier says they
left it (#1358). `EconomyWorld` keeps them in a list of their own for the map
only: it is not saved, so a loaded game shows an export again from its next
sales.

**Routes of the goods (issue #1358).** While the map mode is up, the goods are
drawn along the ways they take, as bands on the ground
(`Presentation/Traffic/CargoRoutesView.cs`; the arithmetic is
`Core/Transit/CargoRoutes.cs`):

- **One band per road and carrier**, as wide as all the tonnes of that carrier
  on that road, in both directions together (by square root of the heaviest
  band's, 2 to 10 m). Orange lorries, blue freight trains, teal ships, grey
  pipelines. Above 800 m the bands double in width each time the camera's height
  doubles.
- **Lorries** follow their own routes in the traffic, from where they set off to
  where they stop, from the start of their loading until they are there. One being
  unloaded has no band, at a bay or standing in its lane. A lorry to or from a freight
  yard, a port or an airport is a lorry like any other: its road is orange, and
  its load counts in the road's tonnes as well as in the train's, ship's or
  plane's, because each figure is what that carrier has to do.
- **Trains** follow their service's track between the yard and the map edge
  (`BusService.TryFreightWay`), with everything that still goes by that service or
  came by it and is on a lorry from the yard now.
- **Ships** follow the container feeder's way between the map edge and the quay
  (`ShippingSession.CargoLane`), a straight line where the water does not join them.
- **Pipelines**: the shortest way through the network's pipes (`PipelineWays`).
- **Straight lines** are left for the rest (`UI/Hud/FlowLinesOverlay.cs`), at most
  30 of each, the heaviest, between the centres of two 500 m squares: solid with a
  head at the end the goods go to for planes; thin and dashed for goods whose way
  is not known: waiting for a haulier, on a car shuttle or rolling road, or with
  no road, track or pipe that joins the two ends. Goods merely being unloaded
  have none.
- **At the pointer** a label names the carrier and tonnes of the band or line under
  it. Nothing is written on the map otherwise.

The view reads the simulation and changes nothing. A new map's lorries are read
100 a frame, and the mesh is made again, 150 bands a frame, only when a band
appears, goes or changes width by a quarter of a metre, or the roads, the ground
or the camera's height step change. With the map mode off it costs nothing.
Not yet: which way the goods go along a band.

The economy's rail shipments (imports and exports by a railway leaving the
map, #211) go by train on the track (issue #207; `Core/Transit/RailFreight.cs`,
`Simulation/Transport/BusService.Freight.cs`, the carrier's side in
`TrafficFreightCarrier`):

- **Freight services.** Each railway end at the map edge
  (`TransportEditor.MapEdgeEnds`, in id order) gets a freight service when
  freight trains can run from it to a yard in town and back: the freight yard
  (see "Freight yards" below) nearest that railway end, of the first six tried
  (`TransportSystem.AddFreightServices`); with none in reach, the rail station
  nearest the middle of the map of the first six tried stands in as the yard.
  A service is a line of the transit service like any other (line numbers from
  `RailFreight.LineNumberBase` = 2^24, one per railway end), so its trains
  hold blocks, wait at signals and passing places, and close level crossings
  with the passenger trains; it is not the city's fleet, takes no passengers,
  is in no journey plan or accessibility graph, and costs the city nothing
  (the freight operator pays). It depends only on the network and the
  stations, so a loaded game builds the same services.
- **The trains** (`RailFreight.Train`, `freight.container`): by default an
  electric locomotive and 16 container wagons of core.europe-vehicles, 334 m,
  960 t of goods, 100 km/h at most and 0.3 m/s² (slower than the passenger
  trains), a diesel engine for track without wires; main-line and commuter
  track only. A freight yard may send its own train instead (#919, see
  "Freight yards"); a service to a station standing in for a yard runs the
  container train, or, at a station on a vacuum tube, the tube's container
  train (#1228, below).
- **In a vacuum tube** (#1228): a railway end at the map edge in a vacuum
  tube gets its service like any other, worked by the tube's own container
  train (`fu-vacuum-freight-capsule` and its flats, see "Maglev and vacuum
  tubes"), the only freight train that runs there. Its locomotive is
  two-ended (`end_cars = 2` with wagons between, `FreightTrains.TwoEnded`):
  `FreightTrains.Make` puts a capsule at each end of `train_cars` less two
  wagons (8 flats), with both capsules' masses, prices and upkeep, and the
  train reverses at a terminus as a multiple unit does, with no run-round
  (`RunRound.Needs` is false for freight anyway; it is drawn with the back
  capsule turned round, `EndCars` 2). Alone in its tube it keeps its own top
  speed (600 km/h, a heavy train in the tube) instead of the main
  line's 100 km/h for freight. It
  carries containers (its flats' `cargo_kind`), and takes the goods any
  container train takes. Nothing in the tube's rules turns it away from a
  station or yard: the airlocks (`RailStations.CallsAt`) are the passenger
  pods' rule, and freight services never ask it.
  Two trains a service, a train from each end at most every 30 minutes, day
  and night; beyond the map they run 40 km out to a far yard and back at
  70 km/h with half an hour there.
- **Goods** (`RailFreightBook`): an import waits at the railway end for the
  next train in, comes off at the yard and goes on by lorry to the buyer
  (loaded at the yard's docks); an export goes by lorry to the yard and is
  handed in there as each lorry is unloaded, then out on the next train.
- **Trains that stand for several** (issue #1694): where the calendar runs faster
  than the trains, one drawn goods train is as many real ones as would come and go in
  the calendar's time (`BusService.FreightPace`, `Run.RealTrains`; 24, 168 or 720 at
  the three paces). It takes what they all would, each class of goods in as many trains
  as it needs, the class it is drawn for first and then the longest waiting
  (`TerminalVisits.Several.cs`), and the tonnes are worked as fast as the calendar
  runs; the shunting takes as long as one train's. It is drawn as one of them: of the
  class with the most goods, as full as each of those is (`TerminalVisits.DrawnKg`).
  Its card has all the goods and how many trains it is drawn for. How many is set
  when it is loaded empty and is saved with the train, so a change of pace leaves a loaded
  one as it is. Trains of old yards do the same, and one given another locomotive or
  wagon still stands for as many while it has their goods. Ships do not; a rolling road's
  places each take several lorries instead (see "Rolling roads").
- **Lorries that stand for several** (issue #1694): where the calendar runs faster
  than the traffic, a lorry between a yard and a firm is drawn for up to as many
  real ones (`TrafficFreightCarrier.Pace`; 720 at a month an hour) and carries what
  they do (`Deliveries.Split`, `DeliveryLoad.StandsFor`). It is of the kind the
  goods would go by, and stands at a bay as long as they all would one after the
  other in calendar time (`Deliveries.HandlingSeconds` with the pace), so a gate
  handles the same tonnes a calendar day at every pace. The goods one buyer has more of the
  same off one train share its lorries and arrive with them (`TrafficEconomy.Supply.cs`,
  saved in `freight.supply`). Of the lorries straight by road and of those to and from a
  port or an airport some are drawn for the others (docs/ECONOMY.md, "The days on the way").
  Trains load first come first served up to what they carry (960 t for the
  container train, the wagons' payload for a yard's own); what does not fit is split
  and the rest waits for the next train (the shipment arrives in one more
  part). Goods handed in while a train stands at a terminus go with it when
  it leaves.
- **Handling**: 5 minutes to stop, uncouple and do the paperwork, then a
  time for each wagon used, to unload and again to load; the train stands
  that long (at least its layover), in the yard's sidings when they hold
  it, else on the track the passenger trains also need. A wagon's time
  depends on its cargo kind and its payload (#919, the rules'
  `freight_handling`, `RailFreight.SecondsPerWagonOf`): seconds for each
  wagon whatever it carries, plus seconds for each tonne in it, scaled by
  the yard's own rate against the base 30 (both yards work at 30, the real
  rates). A part-filled wagon takes a whole one's time. A yard works
  several wagons at once: it has handling positions for each cargo kind
  (see Freight yards), each working one wagon at a time, and the wagons
  are spread over them (`RailFreight.HandlingSeconds` with the positions,
  `FreightYard.Positions`): 16 container wagons at two reach stackers take
  8 wagons' time. A station standing in for a yard works one at a time.

  The times are real ones. The game does not speed up handling: a ship's
  crane moves (90 s each) and a lorry at a dock take their real time on
  the movement clock, where vehicles also move at real speeds, so a yard's
  wagons do too. The calendar clock runs 24 to 720 times faster than the
  movement clock, by the pace (`BusService.TimeScale`), and counts that
  time only in the accounts. Sources, and what is an estimate:

  | Cargo kind | Worked by | Rate | Source | A wagon | A tonne | A 60 t wagon at the sidings |
  |---|---|---|---|---|---|---|
  | `container` | reach stacker or crane, by the box, two 30 t boxes a wagon | 20 moves an hour | about 100 moves in an 8 h shift for a reach stacker (CleanTechnica, 1 October 2026); 30 to 40 moves an hour with reshuffles at intermodal terminals (Rodrigue, *The Geography of Transport Systems*). 20 between them is an estimate | 0 s | 6 s | 6 min |
  | `bulk` | gravity through a track hopper | 500 t an hour | 5 to 6 cars an hour at a single-hopper aggregate site (Superior Industries, "From Train to Truck"). Unloading by grab: no rate found | 0 s | 7.2 s | 7.2 min |
  | `liquid` | pump; hoses coupled and uncoupled | 78 m³ an hour (66 t of 0.85 t/m³) | rail tank pumps of 14.7 to 78 m³ an hour (a pump maker's catalogue); 18 tank cars take more than 25 hours (GATX TankTrain, *Progressive Railroading*, 19 July 2001). Hoses, 15 min: an estimate | 15 min | 54.3 s | 69 min |
  | `general` | forklift, pallet by pallet | 26 pallets in 30 to 60 min | truck loading guides; a pallet taken as 0.9 t. Doors and dock plate, 5 min: an estimate | 5 min | 115 s | 2 h |
  | `vehicles` | driven on and off, ramps placed, each wheel strapped | about 2 min a car of 1.5 t | Union Pacific describes the work on autoracks but gives no rate: both times are estimates | 15 min | 80 s | (20 t: 42 min) |
  | `timber` (#939) | grapple loader or crane, a grab of logs at a time, between the stanchions | about 2 t a minute | no rail rate found: a forestry crane's cycle takes 23.7 s (Silva Fennica, forwarder studies), longer at a railhead; a grab of 2 t a minute and 10 min a wagon for stanchions and straps are estimates | 10 min | 30 s | 40 min |

  The container train's 16 wagons now take 6 minutes each at the sidings
  (30 s before this, a game speed-up of 12 that nothing else used), two at
  a time: 48 minutes, plus the 5 minutes' shunting.
  Other kinds (chilled, livestock and the rest) go as `general`. The
  container train is worked as containers; a yard's own train by its
  wagons' `cargo_kind` and `cargo_t`. A station standing in for a yard
  works at the base rate.
- **No service** (no rail station, or no main-line track from the railway end
  to one): the shipment arrives after the rail estimate, as before. Goods of a
  service that goes (the railway cut, the station removed, a train fewer) are
  handed on at once, never lost.
- **Saved** in `transport.runs` version 4 (the goods waiting, aboard each
  train, unloaded and on lorries to a yard); the services are rebuilt. From
  version 8 (#1363) each consignment's good and class, and what each train is
  made up of, are saved too: a timber train is still one after a load.

`transit freight` adds the freight trains' line: services, shipments by
train, loadings, tonnes carried and waiting, splits and goods handed on. The
vehicle panel shows a freight train's goods on board. Wagons that model their
load (`load-*` parts, docs/ASSETS.md "Moving parts", #939) are drawn as full
as the goods aboard make them, filled one after another from the wagon behind
the locomotive as it leaves the yard; at a call they are drawn emptied and
filled wagon by wagon over the handling time (`WagonLoads`; the call is kept
by the run, `Run.FreightCall`, and not saved). A wagon whose load changes at a call also opens its doors or
hatches (sliding doors, tank lids, roof hatches) a few seconds before the yard works it and shuts them after
(#944, `WagonLoads.Working`).

**Later**: goods by commodity in the right wagons (tank and
hopper wagons are in the pack); trains run to demand rather than to a fixed
headway; freight trains through the map (in by one edge, out by another);
freight paths given way by passenger trains in timetables.

## Freight yards

Where freight trains load and unload (issue #208; `TransportCatalog`,
`Core/Transit/RailFreight.cs` `FreightYard`, `BusService.Freight.cs`). A
freight yard is a transport facility (`TransportFacilityKind.FreightYard`)
the player places beside the railway, from the transport tools, priced in the
ruleset's `transport_facilities` table and built by whoever builds rail
stations (`rail.commuter` in the ruleset's networks):

Since #1363 the build menu has no tile for either: the freight tools build
both as ready-made terminals, from parts ([UI.md](UI.md), "The freight
tools"). What follows holds for the yards of older cities.

| Type | Model | Sidings | Trains held | Seconds a wagon | Lorry gates | Cost, upkeep a year |
|---|---|---|---|---|---|---|
| `rail.freight.sidings` | `freight-sidings` | 4 × 120 m | 1 | 30 (the real rates) | 4 | €6.5 M, €120 000 |
| `rail.goods.shed` | `goods-shed` | 1 × 60 m | 0 | 30 (the real rates; 90 before #919) | 3 | €2.8 M, €50 000 |

- **Handling positions** (#919; `cranes`, `hoppers`, `pumps`, `forklifts`,
  `ramps` in the yard's data): how many wagons of each cargo kind it works
  at once. None of a kind: that cargo goes one wagon at a time. Timber
  goes to the cranes, which take a log grapple (#939); other cargo kinds go
  to the forklifts, as the rules work them as general goods.

  | Type | Cranes or reach stackers | Track hoppers | Pumps | Forklifts | Ramps |
  |---|---|---|---|---|---|
  | `rail.freight.sidings` | 2 (estimate) | 1 | 3 | 4 (estimate, one a lorry gate) | 1 (estimate) |
  | `rail.goods.shed` | 1 (estimate: a yard crane) | 0 | 0 | 3 (estimate, one a door) | 1 (estimate: an end-loading dock) |

  Sources: a small transload terminal's tank car unloading rack with 3
  spots (SafeRack, El Dorado, Kansas); big racks hold 20 to 24 cars at once
  (RailTEC, University of Illinois). One track hopper, as at the aggregate
  site the bulk rate comes from (Superior Industries). Small intermodal
  terminals are worked by reach stackers (Rodrigue), but no fleet count was
  found, so the cranes, forklifts and ramps are estimates. There are no
  yard upgrades yet; a bigger yard type would get more. The yard's card
  shows a picture for each kind it has, how many on mouse-over
  (`os-yard-crane`, `-hopper`, `-pump`, `-forklift`, `-ramp`).

- **Placing**: its front (the sidings' side) faces railway track, like a
  station's platform side; its back, the lorry gates, must face a road within
  40 m.
- **Which yard**: each railway end's freight service goes to the yard
  nearest that end that its trains can reach and come back from
  (`RailFreight.NearestFirst`: whole metres, then the lower key); several
  services may share one. With no yard in reach, a rail station stands in as
  before (#207), worked at the base rate, the lorries at the rail link's docks.
- **Sidings**: a yard holds as many whole trains as fit in its sidings
  together, the train split over the roads, 10 m of each road lost to the buffer
  stop and the points (`FreightYard.Hold`; a 334 m train in four 120 m roads:
  one). A train that pulls in at its yard and finds room runs into the
  sidings: it lets go of the track it held (`Run.InSiding`), so passenger
  trains pass and call while it is worked and while it waits for its next
  departure; it claims its way back onto the line when it leaves, waiting at
  the signal if a train holds it. A goods shed's siding is too short for the
  train, which stands on the line while it is worked, as at a station.
- **Its train** (#919, `Core/Transit/FreightTrains.cs`): the yard's card
  (`FreightYardInspector`) shows the train it sends out as pictures, names on
  mouse-over: the container train, then each freight locomotive loaded and on
  sale that fits the yard's track, then, once a locomotive is chosen, the
  wagons on its gauge. The yard's track is the main-line or commuter track
  nearest its front within 60 m (`TransportSystem.TrackAt`: its gauge, its
  wire or third rail), else unwired track of the rules' main-line gauge, so an
  electric locomotive is offered only where wires reach the yard. A yard
  whose nearest such track is a vacuum tube (#1228, `YardTrack.Kind`,
  `YardTrack.OwnTrains`) is a tube container yard: it offers only stock built
  for the tube (`FreightTrains.OnTrack`), and ordinary yards never offer it;
  with no train chosen it sends the tube's container train
  (`FreightTrains.DefaultTrain`: the first tube locomotive on sale with its
  own `middle_car` wagons), shown as the first picture instead of the
  container train; it has no gauge or power rows (the tube drives its trains)
  and no timber train (no timber wagon runs in a tube). Mixing tube and
  ordinary stock is refused (`FreightTrains.Refusal`). A click
  sends `SetFreightYardTrainCommand` (the yard's point, the locomotive's and
  the wagons' full asset ids; both empty for the container train), checked
  again when applied (`FreightTrains.Refusal`); the yard keeps it
  (`FreightYardTrain`). The train (`FreightTrains.Make`) is the locomotive and
  its usual number of wagons (`train_cars`, else 16), with their masses,
  prices, upkeep and payload, the lower top speed of the two (100 km/h at
  most), and an id hashed from the two asset ids (`freight:` and 16 hex
  digits), so every machine makes the same one. Its length decides what the
  sidings hold. Stock no longer loaded sends the container train; a train
  that cannot reach the map edge (no wires on the way) leaves the service to
  the next yard, as for any yard out of reach. Its wagons are worked by
  their cargo kind and payload (see Handling above).
- **Which wagons the game takes by itself** (`FreightTrains.ComesBefore`,
  #1365), for a class of goods, a timber train or a rolling road: of those on
  sale that fit the gauge and the goods, the ones made for the map's country
  (their package's `country`, or a country they name) come first, then the
  active regions' own (`ActiveRegions.IsOwn`, as for lorries; not where every
  region is active), then any other package's, then the general ones of
  `core.freight-parts`; by full id among equals. The locomotive is still one of
  the wagon's own package where there is one, else chosen in the same order. A
  train in a save keeps its own stock; the next one made up follows the rule.
- **Its timber train** (#939): a yard sends a timber train instead of the
  player's when timber is the largest share by mass of the goods waiting
  there for the service, ready or not (`FreightTrains.SendsTimber`; a tie, or
  nothing waiting, keeps the player's train, the default). The timber train
  (`FreightTrains.TimberTrain`, made when the services are rebuilt) is the
  stanchion wagon on the yard's gauge (`FreightTrains.WagonFor`) behind the
  player's locomotive when it fits the yard's track, else the first that fits
  from the wagon's own package, else the first that fits in the order above; a yard has none
  when no stanchion wagon or no locomotive runs on its gauge, or when the
  player's wagons are stanchion wagons already. The choice is made each time
  a train is emptied at its yard, before it is loaded (`BusService.ServeFreight`):
  the run takes the timber train as its own type (`Run.Type`, as a mixed
  fleet's run does, with its own length, wagons and payload) or goes back to
  the line's. A timber train loads timber only (`RailFreightBook.Load` with a
  cargo, `FreightTrains.LoadsOnly`), at the yard and at the map edge; the other
  goods keep their places for the yard's own train.
  The train a run has now is saved with it (#1363, docs/SAVES.md), so a loaded
  game goes on with the same; in a save from before that it has the player's
  train until it is next emptied at its yard. The card shows which train is sent: a last row with the
  yard's own train and its timber train, the one sent now lit, why on
  mouse-over.
- **Its track** (#919): above the trains, the card shows the yard's gauge and
  power as pictures: the track nearest the yard (the default, above), then
  each gauge of the rules' main and commuter lines (`FreightTrains.YardGauges`),
  then no wires (diesels only), overhead wires or a third rail. A gauge is a
  drawn piece of track whose rails are as far apart as the gauge, from 600 mm
  to 1676 mm (glyphs `os-gauge-<mm>`, `GlyphNames.Gauge` picks the nearest;
  1600, 1668 and 1676 mm look alike at this size, so they carry their last
  two figures between the rails, #1488);
  the millimetres show only on mouse-over. A click sends
  `SetFreightYardTrackCommand` (the yard's point, and the gauge and power, or
  back to the nearest track); a gauge the rules do not have is refused. The
  yard keeps it (`FreightYardTrack`; `TransportSystem.TrackOf` reads it before
  the nearest track, except at a yard on a vacuum tube, which is always the
  tube's, #1228), and it limits the trains offered. A chosen train whose
  stock is loaded and no longer fits the new gauge or power is cleared, so the
  yard sends the container train (`FreightTrains.StillFits`); one whose stock
  is not loaded, or only off sale, is kept.
- **Lorry gates**: lorries to and from a yard drive to the middle of its back
  edge and are loaded or unloaded there, as many at once as it has gates
  (docks, booked as a site of their own; the rest queue).
- **Saved**: the yards are transport facilities (`transport.facilities`, by
  type id; version 13 adds each yard's own train, #919, older yards send the
  container train; version 14 the gauge and power the player set, older
  yards take the track nearest them); a train in the sidings is a freight train standing at
  its yard that holds no track in `transport.runs` (its held blocks are saved),
  so a loaded game puts it back there; the gates' bookings are saved with the
  freight carrier's bays. No section version changed; older saves have no
  yards and run as before.
- `transit freight` adds how many services run to a freight yard or a
  station, and the trains in sidings now.

**Later**: the trains drawn on an old yard's sidings rather than on the running
line beside them. Sidings of real track, each train on its own, yards for some
cargo only and jobs at them are what a freight terminal of parts has, below.

## Freight terminals of parts

A freight terminal (#1363) is whatever the player draws: tracks, places where
goods change between train and road, stores and a lorry gate
(`Core/Freight`, `Simulation/Freight`, `Commands/Freight*Commands.cs`; the
figures are the ruleset's, see [MODDING.md](MODDING.md)). Nothing marks its
edge: a part joins the terminal within 40 m of it
(`FreightPartChecks.JoinReach`), else it starts one, and a terminal goes with
its last part. A sorting yard is a terminal of track alone ("Single wagons and
sorting yards" below).

- **Tracks** (`LayYardCommand`): several parallel tracks in one drag, main-line
  or commuter, each with a role (`FreightTrackRole`: loading, arrivals,
  departures, sorting and so on). `SetTrackRoleCommand` gives ordinary track a
  role, paid once a track.
- **Loading places** (`DrawLoadingPlaceCommand`, `ResizeLoadingPlaceCommand`):
  a stretch beside a track, or a rectangle on the ground whose front faces a
  road within 40 m. The kind says what it works and how fast. Ordinary track
  beside a new place becomes a loading track.
- **Stores and gates** (`PlaceFreightStorageCommand`,
  `PlaceTerminalPartCommand`): stacks, piles, sheds and car parks by their
  area, silos and tanks by a size of their own, a gate by its lanes.
- **The points to the line** (`SetTerminalConnectionCommand`): a ground frame
  or signals. The first place beside a track brings and pays for one: a ground
  frame for one loading track, signals for more.
- **Edits of the track**: a junction beside a loading place, or a switch too
  near it, is refused, as is removing or rebuilding the track under it
  (`FreightGuard`). Where a track is split, the place is split with it: the
  two halves are together as long, work as many positions and are worth as much
  as the whole. Roads cross a terminal on a bridge or in a tunnel only.

**Each train on a track of its own** (#1760; `Core/Freight/TerminalStands.cs`,
`BusService.Stands.cs`). A track is all the pieces that run on in one line with
nothing joined between them (`TrackOf`), and one train stands on it, however long
it is: a terminal holds as many trains as it has loading tracks that take one.

- **Which track** (`TerminalStands.Work`): the shortest free loading track that
  holds the whole train, those with places for its goods first; a rolling road's
  train needs a ramp. Only a train that fits no single track is divided, over the
  fewest free tracks, the longest first. It stands there in rakes
  (`TrainRakes.Cuts`), is drawn so, and is whole again when it leaves. A track's
  room is its length less the buffer stop's clearance or the ramp, whichever is
  more. A terminal's own train is as long as all its loading tracks with places
  together, up to the region's longest (`FreightTrackRules.TrainLength`): beside
  one another, short tracks are filled by one train, not by one each.
- **While all are taken** a train waits whole on a free arrival, holding or
  departure track, or a loading track without a place (`TerminalStands.Wait`), and
  goes on to a loading track when one is free. An arrival track is waited on only
  where it leads on to a loading track with no turning back, so joined at both ends
  or lying before the points: a dead end beside the loading tracks is no use for it.
  A train never waits on the only way out
  of the others (`BusService.WayOutPast`). With nowhere to wait it stays beyond the
  map, where it holds no track, and never stops on the running line to wait. Trains
  are served in the order they asked, those already at the terminal first.
- **What the player is told** (`WaitBar`, `BusService.WaitBars`). Before the lines
  are made, the way of a train is tried on the terminal's tracks by the same code
  the trains find their tracks with, and each track nobody would wait on is
  marked: it leads on to no loading track, or a train there would block the way
  out. Such a track is no room for a train on the terminal's card and in the
  number of trains it is given (`TerminalStands.Count`). Of arrival and holding
  tracks the player is told so: the card shows the track's sign in amber with the
  reason on mouse-over; with a freight tool in hand the track has an amber edge,
  and the role tool says it while a track is painted or pointed at. New tracks of
  the yard tool are judged once they lie there, for they are joined to the line
  only afterwards.
- **Its track is held** (`BusService.KeepStand`) from when the train sets out for it
  until it has left, by the blocks saved in `transport.runs`. After an edit of the
  tracks each train keeps the track it is on where that still exists, else takes a
  free one, else goes beyond the map with its goods. One on its way to a track that is
  gone ends its trip and lets go of the way it came by, at a ground frame too, so the
  others get out past it (`BusService.Settle`). A train that leaves the map
  claims nothing for its way back until it has a track to come to.
- **A loading place beside a through track** (`FreightQueries.KeepsLineWaiting`):
  where both ends of the track lead on and no other way joins them, the other trains
  wait while one is loaded there. The tool warns while such a place is drawn, beside
  any other warning such as wires over a crane (`LoadingPlacePlan.Warnings`), and the
  terminal's card has an amber mark that says so under the pointer. A train there
  is worked at any hour and leaves as soon as it is worked.
- Parcel trains stop at their platform, and a converted yard whose own tracks no
  train reaches (`LegacyAccess`) works as the old yard did.

**Parcels at a station platform.** A place of the kind `ParcelPlatform` is drawn
along a platform of the player's own (`FreightQueries.CheckPlatform`): at least
20 m of it, on heavy or commuter rail, at ground level. It is as wide as the
platform, 6 m or more for choice and never under 4 m. A platform of an old
station that was not converted is refused; passenger lines that stop there are a
warning. It is always a terminal for parcels alone, which needs a gate or lorry
docks and may have a shed, and joins no terminal for whole goods.

- **It follows its platform** (`FreightQueries.ParcelsOn`). The place keeps its
  two ends as points on the map. After an edit of the track or the platform
  (`FreightEditor.FollowPlatforms`) they are brought onto the platform as it is
  now and kept within its ends. With less than 20 m left the place is closed and
  its card says why; it opens again when there is a platform there once more.
  No other parcel place can be drawn on what is left of it until then.
- **The share** (`ParcelTraffic`, `TerminalRooms.Parcels.cs`). When a firm trades
  over a rail link whose end has an open parcel terminal, the good's share for
  parcels is booked there, up to its room, and the rest goes where it would have
  gone: the share is taken once a trade, however many goes the rest needs. With no terminal for the whole goods
  only the share travels by rail. A full or closed parcel terminal leaves the
  share with the rest, and nothing is split off what uses a firm's own siding.
  Room for less than 100 kg counts as none.
- **The train** (`TerminalServiceKind.Parcels`, a line of its own for each
  terminal) is as long as the longest open stretch and never divided. It stops on
  the platform's own track (`FreightQueries.ParcelStop`), not in sidings, so other
  trains wait for it; it takes 2 minutes and then 26 t an hour at each position,
  and leaves once it is worked (`BusService.LeavesOnceWorked`): its trains wait for
  their turn in the timetable beyond the map, not at the platform.
  Vans and lorries bring and fetch the cages through the gate.
- There are no points to pay for. Belts, lifts and cages stand on the deck.

**Converting an old yard** (`ConvertYardCommand`, `YardConversion`). Both old
yards above can be made into a terminal, free and for good (no undo), in
their place. Their type's `parts` list says what they become: real tracks and
places squeezed into the old ground, which drawn ones would not be allowed, so
they are marked exempt. The yard's card says before what changes, from the same
plan the conversion carries out (`YardConversion.Preview`): the goods the
terminal would not take (gas and live animals at both; bulk and liquids too at the goods shed),
what it holds of each kind, its trains and wagons, its posts and its bill.

- The yard keeps its key (its facility stays, without a building), its lorry
  gate and its chosen train, so goods that wait and lorries on their way are
  not lost, even where more waits than the stores hold. Its trains reach the
  line as before, without track to it (`FreightTerminal.LegacyAccess`).
- It is refused whole, and nothing changes, where its ground slopes too much or
  something else, such as the player's own track, stands on it. A tube container
  yard stays as it is.
- Its tracks and parts cost nothing, so bulldozing its tracks gives nothing
  back. A part keeps to the ordinary rules once it is resized.
- The old yard's building is out of reach from then on: its train, track, removal
  and undo commands do not find it (`YardConversion.FindStanding`); its parts have
  their own.
- Taking away the last part takes the yard. If the yard itself is lost, its old
  parts go with it, and what was drawn there since stays as a terminal.

**Ready-made terminals** (`PlaceTerminalPresetCommand`,
`FreightQueries.CheckPreset`). The same two yards at true size (`preset` in
their type), put down in one go: every part is checked and priced as if drawn,
and one that is refused refuses the whole. Parts of a kind the ruleset does not
enable are left out. Every part that can have a mark has it, that for dangerous goods
too (#1728, `PresetMarks`), and keeps the distances of a marked part drawn by hand
(below), also towards the others: the tool shows the lines round them and the refusal
before the click. With the goods of the base game all parts have the mark. Where a mod
adds packaged dangerous goods, a part that would then stand too near its own neighbours
goes without: the sheds beside their docks and, at the goods shed, the container pad
across the track. Terminals that stand already keep the marks they have. It is a terminal of its own even beside another, and
one undo takes it all back at its full price. The way to the line is not part of
it or of its price: the player joins its tracks and pays for the points
(`SetTerminalConnectionCommand`, or the next place drawn beside a track), and it
stays closed until then.

**A firm's own siding** (`FirmLots`, `FreightQueries.Sidings.cs`,
`FirmSidingWatch`). A loading place beside a track, at least half of which lies on
the lot of one building for firms with goods, is that firm's
(`PlaceFlags.FirmOwned`), and a terminal of its own that no public one joins:

- **Which buildings**: a factory, a mine, a farm, a warehouse or shops: 20 m² of
  such floors at least, and not mostly homes. With a firm in it, that firm must
  make, use or sell some good; the offices of such a firm count too. An empty
  building may have a siding; it is closed until a firm comes. A real place's
  building outside any zone may not, for no firm moves into it. Services and the
  city's own buildings have none.
- **Which places**: any kind beside a track but the trailer transfer and the lorry
  ramp, on a track for loading, a firm's siding (`FreightTrackRole.Siding`) or
  nothing yet, which becomes a loading track. It may stand on the lot, not on the
  building; other lots are in its way as before. A place with less than half on the
  lot is refused as on anybody's land. Reshaped, it keeps half on the lot.
- **What it needs**: no gate and no store. Its first place brings a ground frame,
  in its price. The city pays to build it.
- **Its tracks** are those its places stand beside, and loading tracks and sidings
  joined to them that no public terminal reaches (`YardTracks.TracksOf`). The
  sorting and arrival tracks of a yard are never a firm's to pay for.
- **Whose it is** follows from the building, whose persistent id is all that is
  kept (`FreightTerminal.FirmBuilding`): the firm is whichever is in there now.
  `TerminalModel.FirmSite` is the id of its premises, by which the economy names
  them; it may change while the building stays, as after a disaster's repair.
- **The firm leaves**, or a firm without goods moves in (`TerminalModel.FirmGone`):
  the siding closes, and opens for the next firm with goods in the building.
- **The building goes**: the siding stays, closed, until a building for firms with
  goods stands under at least half of a place again; then the place is that
  building's. A siding under two new buildings is shared out place by place, and a
  place under none stays closed (`FreightEditor.FollowLots`).
- `FreightQueries.Version` rises when one of these changes, and not otherwise: each
  tick looks only at the premises of the buildings with a siding, and at the city's
  other buildings only while a siding has none.
- The player may take it away at any time, as any other place.

**What stands there.** Nothing is built on a part (`FreightZones.BuildingRefusal`),
and a road or track keeps its whole width off one on the level
(`FreightGuard.CrossingRefusal`). A road may end at a gate, but not go out at its
back. Where track with a loading place is cut, the place is cut with it; one with a
single position stays whole on the longer side.

**Dangerous goods** (`HazardZones`, `Segregation`, `FreightZones`,
`FreightQueries.HazardSites`). A tank or gas rack and a tank of oil, chemicals or
gas have dangerous goods; the other kinds that can hold them only with the mark for
it (`PlaceFlags.DangerousGoods`), given as they are drawn. For a terminal that
stands, a switch on its card changes it (`SetDangerousGoodsCommand`, #1695): on, the
mark goes on every loading place and store that can have it, is not too near others
for it and has none yet (`FreightQueries.MarkRefusal`; one after another, places
first, so the first of two that stand close has it); off, it comes off all. The
others stay as they are, and the card says how many and why. It is free, as when
drawn, and one undo takes it all back (`UndoKind.DangerousGoodsMark`); a mark put
back asks what was built near since. Switched off, no goods vanish: none new are
booked there, but what lies there is loaded or fetched as ever, and what is on its
way by train or lorry, or on the rolling road, still comes in and goes on
(`RailFreightBook` goes by the terminal, not by its marks). What a part can hold
decides, not what lies there, so a container pad with the mark has a zone only if
some containerised good of the game is dangerous (none of the base game is), and a
food rack never has one.

- **Around them** 7.6 m are kept clear and 15 m are better (`dangerous_zone`,
  `preferred_dangerous_zone` in `freight_places`), of buildings and of public roads
  and streets. A road on a bridge or in a tunnel passes 4.5 m or more over or under
  the ground there. Tracks need no distance, nor do a terminal's lorry gates, street
  furniture and trees.
- **Both ways.** Drawn near a building or a road, a part is refused under the limit
  and warned about under the better distance, stretch by stretch
  (`FreightSurroundings`). A building, a service, a zone's growth, a station's
  building, an airport's new part, a new road, a wider one, a roundabout or an
  imported street is refused under the limit, and so is a landmark put down or moved
  by hand or proposed at its real place; those a new game places are not asked. The
  ground a landmark levels stays as it is under a terminal's parts.
- **Passenger platforms** (#1728) keep the same distances as buildings, whichever is
  drawn second (`PlatformZone`, `FreightZones.PlatformJudgement`): a drawn platform,
  an island's two faces, a platform reshaped and a ready-made station's are refused
  under the limit and warned about under the better distance, and so is a dangerous
  part drawn near a platform. One on a viaduct or under the ground follows the rule
  of roads: it passes 4.5 m or more over or under the goods' ground. A platform or a
  part reshaped may stay as near as it was. Landmarks' own platforms, those an old
  station is converted to, a monorail's (its station counts as a building) and the
  stops of trams and buses in the street are not asked. An undo that puts a part
  back does not ask about platforms: an older city may have them nearer.
- **From each other** places and stores keep what the segregation table asks for
  their classes, and food keeps away from poison. Only a rack and a tank of the same
  terminal and the same product may touch; two racks, two tanks or another
  terminal's keep the whole distance. A parcel place on a platform keeps it too
  (`FreightQueries.CheckPlatform`).
- **Others' dangerous sites** count for a part being drawn, whoever owns them: the
  tank farms and jetties of ports and the fuel farms and fuel racks of airports. A
  new one of these near a goods terminal is refused too. Among themselves ports and
  airports have only their own rules, and ports also towards buildings and roads.
- **Airport fuel** (#1728). A fuel farm or fuel rack keeps the 7.6 m to the city's
  buildings and public roads as a terminal's tank does, whichever comes second
  (`FreightZones.FuelRefusal`, `FreightQueries.AirportFuel`). An airport's ground
  outside its fence (`AirportTerminals.HasLandsideGround`: car parks, hotels, truck
  docks, lorry yards) and a terminal's parts do not lie over each other either,
  whichever comes second (#1695): a car park of one level and a lorry yard are open
  ground and keep no distance, the others are buildings. Its own airport's
  buildings and apron roads do not count, nor does the station in its terminal. An
  older city may have them nearer: they stay, and an undo, a road put back as it was
  and a city import are not asked about airport fuel at all.
- **What stands is not asked again.** A converted yard's parts are spared among
  themselves and keep what stands beside them, but have a zone towards what comes. A
  house near them is pulled down for a bigger one only if that has room no nearer than
  the old one stood, or outside the limit (`RedevelopmentSystem.Room`, `BuildingRoom`;
  docs/design/LAND.md). A road no wider stays, and
  a part resized is judged only against what it was not too near to already. A
  converted yard's part given the mark is asked like any other. An undo
  asks only for the limit, and only of what is not a converted yard's, whether it
  puts back a part, a road or a building (`FreightZones.PuttingBack`).

`HazardSites` is the one list and is kept until a terminal, a track, a port's or an
airport's part or the ground changes, for every growing building asks it.

**Drawn** (`FreightPlaceView`). The models of `core.freight-parts`, which
`FreightPartModels` lays out in a part's own axes and `FreightPartPoses` puts on the
map: beside a track each piece follows its bends, on the ground stacks and tanks
stand on their own height and buildings level. Each terminal is one `ModelSet`, so
its containers and cars are drawn in instanced batches. What lies there is counted
every two seconds, once for all terminals (`TerminalRooms.Recount`), and shows in 16
steps; only a terminal that looks different is placed again. Trailer beds stand
swung out while a train is in. A tank shows how full it is by a bar up its side. A
small sign with the mark for dangerous goods stands at the back corner of each place
or store that has the mark, and of each rack and tank but those for food
(`FreightPartModels.HasSign`). A gantry has masts behind its rows, a hump a tower
where there is free ground near it (`FreightQueries.TryTower`; no part, nothing
keeps its ground free). Buffer stops are the railway's.

**The ground** (`TerminalGroundView`, #2068). Under each part lies a surface by
what stands on it (`TerminalPaving`): concrete under containers, trailers,
lorries, tanks and buildings, asphalt under cars, gravel under logs and bulk.
`TerminalGround` works out the pieces and `TerminalWays` the lorries' way; both
are plain code in `Core/Freight`, fed by `FreightQueries.PavingOf`. It is a
picture only: no rule, price or save knows of it, lorries are not driven along
the way, and rain runs off it as off grass.

- It is laid by the surface layer's `SurfaceMesher` in the roads' own materials
  ([SURFACES.md](SURFACES.md)), cut to follow the ground. Places on the ground lie
  on it; a place beside a track lies at the track's height, where its machines
  stand, with an edge down to the ground where that is lower. The models are
  lifted by the same 5 cm, and so is a lorry that is loaded beside the road where
  that is on the paving of a gate or dock or before it (`LiftAt`; the only lorries
  of the traffic that leave the road there).
- Nothing is in one plane with anything else: pieces over one another get a level
  each (1.3 cm), and all lie 5 to 15 cm up, under the paving of roads and the
  ballast of tracks at 25 cm. So a rolling road's track and ramp show on top of
  their surface; the ground behind its track is paved too where it is free.
- The gate, and the lorry docks by a road, are paved up to that road.
- The way is 6 m wide and goes from the gate to each loading place and to the
  stores lorries stand on (container stacks, car, trailer and lorry parks); to a
  dock from its back, which may be the shed right behind it. It
  keeps off buildings and their plots, services, placed things, other terminals,
  roads, bridges, water and slopes over 12 %, and goes on from a place or way it
  has reached. It goes round tracks, or straight over the terminal's own where
  that saves more than 60 m a track: square to them, level 2 cm under the top of
  the rails with a ramp on each side, and off switches, buffer stops, humps,
  sorting tracks, live rails and running lines. Of several tracks close together
  it crosses all in one line.
- **Where no clear way exists, none is drawn**: at a place shut in by tracks or
  buildings, without a gate, with no room behind the gate, or in a terminal so
  large (over about 90 hectares with its surroundings) that it would take too long
  to look. The places keep their surfaces.
- It is worked out when a terminal changes, when the ground under it moves, and at
  most every 5 seconds when something else was built in the city, one terminal at a
  time, and only when what stands round the terminal is not as it was. What stands
  there and a copy of the ground (`GroundSnapshot`) are taken on the main thread,
  the copy in steps of 1.5 ms a frame; the pieces, the way and their triangles are
  worked out on a worker (`LatestJob`), and the mesh is made when they are ready.
  The old one stays until then. A result whose terminal changed meanwhile is
  dropped and worked out again, and closing the city ends the work. What stands in
  the city is read once for all terminals of a round (`PavingObstacles`). Water that
  rises or falls in the game is compared every 5 seconds while it does, and only a
  terminal with other places wet is worked out again.
- Each terminal is one mesh, not drawn when it is under 1 % of the screen's height.
  No wild tree is drawn on a way; the wood itself stays. The trees are told once,
  when all terminals are done, and only if a way changed.

**Removing.** Each part goes by hand (`RemoveLoadingPlaceCommand`,
`RemoveFreightStorageCommand`, `RemoveTerminalPartCommand`) or with the area
bulldozer ([ROADS.md](ROADS.md), "Clearing an area"), which can be undone.
Nothing is given back for them.

**Saved**: `transport.freight-terminals` ([SAVES.md](SAVES.md)). Terminals are
numbered from 1 and a number is never used again.

## Ports and piers

Quays, ferry terminals, ro-ro linkspans, marina pontoons and port cranes
(issue #213; the models of `core.europe-ports`) are placed by hand with the
props tool like any asset, and work as facilities: their asset.toml
`[port]` table (see [ASSETS.md](ASSETS.md) "Ports and piers") says what
each is, what it handles, its berths along its front (+Z) edge, the water
they need and how much it handles an hour.

**Placing at the shore, by depth.** A facility goes on the shore: its back
on dry land (dry at high tide), its front to the water. Each berth is
sounded every 5 m along its stretch of the edge, a few metres out
(`berth_offset_m`), at low tide (mean level less the tide's rise; a lake or
reservoir has no tide). Water shallower than `min_depth_m` anywhere along a
berth refuses the placing; otherwise the berth takes ships up to the design
draught, or the water less the keel clearance where that is less (#38's
quays by depth). A crane goes on a quay, facing the same way within 10°,
and adds what it handles (containers, or general cargo and bulk) to that
quay. The tool's hint shows each berth's depth and the deepest ship it
takes, or why not, before the click (`PortSession.Preview`); the command
refuses the same (`PlaceAssetsCommand.Reason`). The depths are sounded
again whenever the ground, the water or the placed assets change, so a
berth that silts up or is dug out changes with it.

**Lines.** Quay sections placed end to end in a straight line, facing the
same way (within 2 m and 2°), make one quay: a long ship lies along several
sections. Every other facility is a line of its own. A line handles what
its facilities and the cranes on them handle, and as much an hour as they
do together (TEU, tonnes, passengers, vehicles; boats are not limited).

| Model | Kind | Handles | Berths | Ships up to | An hour |
| --- | --- | --- | --- | --- | --- |
| `quay-section` | quay | general, bulk, fish | 1 of 50 m (sections join) | 11 m draught, needs 4 m | 100 t (ships' gear) |
| `container-crane` | crane | containers | on a quay | | 35 TEU |
| `harbour-crane` | crane | general, bulk | on a quay | | 250 t |
| `ferry-terminal` | ferry terminal | passengers, cruise | 1, 130 m alongside | 6 m, needs 5 m | 1,200 passengers |
| `ferry-pier` | ferry terminal | passengers | 1, 45 m alongside | 2.5 m, needs 2.5 m | 600 passengers |
| `car-ferry-pier` | linkspan | vehicles | 1, 130 m stern-to | 5.5 m, needs 5 m | 240 vehicles |
| `linkspan` | linkspan | vehicles | 1, 130 m stern-to | 6 m, needs 5 m | 300 vehicles |
| `marina-pontoon` | marina | leisure | 6 of 10 m, stern-to | 2.5 m, needs 1.5 m | |

**In the budget (issue #570).** Every facility costs the city its yearly
upkeep (`[port] upkeep_cents_per_year`; by default about 1 % a year of what
the kind costs to build: a quay section 40 000 €, a ferry terminal
150 000 €, a linkspan 60 000 €, a marina 10 000 €, a crane 80 000 €, a
jetty 200 000 €, a tank farm 150 000 €, `PortSpec.DefaultUpkeepCentsPerYear`).
A facility whose model has `[capacity] jobs` (the ferry terminal's 40, the
car ferry pier's, the cranes') is a public employer on the labour market, its posts
split by `PortBudget.StaffSkillsMilli` with post ids `PortBudget.PostIdBase`
(2^28) plus the placed asset's id. `PortSystem` books the upkeep and the
staff's wages as the recurring cost `transport.ports`, paid from the
transport budget (`PortBudget.MonthlyCents`). Each cargo ship's call
pays harbour dues (`SeaFreightFleet.Called`, `PortBudget.CargoCallDues`:
1 000 € a call and 0.80 € a tonne lifted off or on), the budget line
`tariff:harbour_dues`. The dues for the call are for the real ships the drawn one
stands for (`SeaFreightFleet.CallsOf`, #1782); the tonnes are real
shipments and pay once. Ferry fares already go through the transit fares
(`FerrySystem.ChargeFare`, `fee:transit_fares`, "Ferries" below), and
cruise passengers pay their fee per head (`fee:cruise-passengers`).

**For the ships.** `PortSession.Refresh(em)` (or `PortSession.Current`,
refreshed every tick by `PortSystem` before the economy and the traffic)
gives the `PortFacilities`: `All`, `Lines`, `Handling(cargo)`,
`Nearest`, `NearestBerth`; `FindBerth(cargo, length, draught, beam, now,
near x, z)` finds the fewest free berths in a row deep and long enough
on a line that handles the cargo (alongside berths of one quay join;
stern-to and single berths do not) and where the ship lies; `Book(…, vessel,
now, until)` and `Release(vessel)` hold them; `Take(line, cargo, amount,
now)` handles cargo within the line's hourly capacity. Berth keys are
`facility id << 8 | index`, stable while the facility stands. The ports
report themselves to the sea lanes (#223, `PortSession.Sites`, an
`ISeaAirSites`: one `PortSite` per line, cargo berths on lines that handle
containers, general cargo or bulk, passenger berths on ferry lines; the
airports, #219, plug theirs in at `Sites.Airports`), to the cargo ships
(#216, `TrafficFreightCarrier.CargoPorts`: a cargo berth per 150 m of quay,
the line's container cranes, the shallowest berth, a gate behind the quay),
to the fishing fleets (#218, `FishingSession.Harbours`: the nearest berth
that handles fish) and to the cranes' moving parts (#390,
`CraneParts.Source`: working while a ship is booked at the line or a cargo
ship of #216 is berthed at its port; until any ship has, the cranes keep
their own driver). Bookings and the hour's handling are saved
(`transport.ports`, [SAVES.md](SAVES.md)).

Not yet: ports' jobs and upkeep as facilities of the budget (the models'
`jobs` stand), a cruise terminal for large cruise ships (cruise passengers
are handled at the ferry terminal, ships up to 130 m and 6 m), dredging a
berth deeper as a works, a quay line round a corner, and the linkspan and
terminal pairing into one ferry berth (each is its own line: the ferries
of #215 take both).

Code: `Core/Transport/Ports.cs` (`PortSpec`, `PortSiting`,
`PortFacilities`; tested by `PortFacilitiesTests`),
`Simulation/Transport/PortSession.cs` (`PortSession`, `PortSystem`,
`PortSaveSection`), `Commands/AssetCommands.cs` (refusing a placing),
`Presentation/Tools/PropTool.cs` (the hint),
`Presentation/Assets/PortCraneWork.cs` (the cranes' hook).

## Boats and the water network

Boats sail a water network over the map's water as agents of their own
(issue #214; `Core/Shipping/Waterways.cs`, `Core/Shipping/Boats.cs`, the
game's side in `Simulation/Shipping/ShippingSystem.cs`, drawn by
`Presentation/Transport/BoatView.cs`). Ferries (#215), cargo ships (#216),
cruise ships (#217), fishing boats (#218) and the sea lanes at the map's
edge (#223) put their boats on it.

- **The network** (`WaterwayNetwork`, built once a map is open by
  `WaterwayBuilder` from the map's water depth and water lines; same map,
  same network): a grid over the open water (the sea, estuaries, lakes),
  about 200 points along the longer side, 100 m to 1 km apart; each point
  with at least 1 m of water is a node, joined to its eight neighbours when
  the water half way is deep enough too (the lane keeps the least depth;
  its width is the grid's spacing). The grid's outer ring is the map's edge
  (`WaterwayNode.AtEdge`, `EdgeNodes`), where sea lanes leave the map. Every
  river and canal of the map at least 8 m wide and 1 m deep is a lane along
  its centre line with its own width and depth, at 18 km/h on rivers and
  7 km/h on canals; river ends within 30 m (or their width) of each other
  join, and each end joins the open water within one and a half grid
  spacings when the water between allows. (Rivers meeting other than end to
  end, mid-course, do not join yet.)
- **Bridges** (`WaterwayCrossing`): the decks of road and rail bridges over
  the water, in runs of up to 40 m, each with the headroom from the water to
  its underside, rebuilt whenever the roads change (`ShippingSession.RefreshCrossings`;
  never saved). Their key is the segment's persistent id
  (`ShippingSession.CrossingKey`).
- **Boats** (`BoatType`, `BoatTypes`): length, beam, draught, air draught,
  speed and how quickly they speed up and slow down; the vehicle model they
  are drawn with. The game has a motor launch, a sailing yacht, the ro-pax
  ferry, the container feeder, a river barge, a cruise ship, the fishing
  trawler and a harbour tug, each drawn with the `core.europe-vehicles`
  model of its id (a plain hull only for a type without one); systems and
  mods add theirs (`BoatTypes.Register`).
- **Routes** (`WaterwayNetwork.FindRoute`, A* by time, ties to the lower
  node): only lanes with the boat's draught plus a tenth (at least 0.3 m)
  under its keel, and 1.5 times its beam wide; only under bridges with 1 m
  over its air draught, or that open for it (a movable bridge's gate, #39,
  counted as 5 minutes more). Corners of the open-water grid are straightened
  where the water between allows and no bridge is crossed. A route between
  two places starts and ends at the nearest node the boat floats at.
- **Moving** (`BoatTraffic.Step`, every movement tick, boats in id order):
  each boat speeds up to the lower of its speed and the lane's limit, slows
  to stop at the end, and stops short of a movable bridge it does not fit
  under closed (half its length and 30 m before it), asking the bridge's
  gate every tick until it opens (`IBoatGate.RequestPassage`), then saying
  when its stern is through (`IBoatGate.Passed`). The boats waiting at a
  bridge, the first at its line and those in line behind it, are
  `BoatTraffic.WaitingAt`.
- **Keeping clear of each other** (issue #955; `Core/Shipping/BoatSpacing.cs`,
  `BoatGiveWay.cs`): every boat on the water, whatever system runs it, by
  its own length, beam, speed and how fast it slows. Each boat looks at the
  boats around it every half second (in turns by id, through a grid of
  250 m cells, so a tick looks at about one boat in fifteen) and works out
  how far it may sail and where across its lane it steers; what holds it
  back is `Boat.Hold`.
  - *Keeping apart*: behind a boat going the same way it keeps a gap of
    15 m and a quarter of its length, plus 8 seconds at its speed, less
    what the boat ahead needs to stop, and always slow enough to stop in
    what is left: a barge at 4 m/s keeps about 200 m. Boats that set out
    from one place go one after another, the older first.
  - *Lines*: at a closed movable bridge or a lock, boats wait one behind
    another; those in line ask the bridge or lock too, so a lock takes
    them in their order. A boat bound for where another is moored waits
    off the berth, in line, until it leaves (`BoatHold.Berth`).
  - *Passing*: boats meeting head-on each stand aside to starboard (their
    right), by half the room the two need, more when the other has no
    room, as far as the lane's width allows (`Boat.Lateral`, 1 m/s across).
    A faster boat overtakes a slower one under way on its port side where
    the lane is wide enough for both; otherwise it follows. A boat in a line
    is never overtaken.
  - *One-way lanes*: a stretch too narrow for two of a boat (narrower than
    twice its beam and 15 m) is sailed in turns: a boat waits short of it
    while one comes the other way through it, and of two reaching its ends
    together, the older goes first (`BoatHold.OneWay`). Routes keep each
    piece's width for this (`WaterwayRoute.Widths`).
  - *Crossings*: where courses cross (open water, river mouths, a ferry
    across a shipping lane), the boat with the other on its starboard side
    gives way when within 30 seconds they would come within their half
    lengths: it slows to stop short of the other's course until it has
    passed (`BoatHold.GivingWay`); the other stands on.
  - *Stand-offs*: two boats stopped head-on with no room to pass, or a ring
    of boats each giving way to the next, squeeze past slowly after 3
    minutes, so the water never locks up.
  - The tunables are `BoatTraffic.Spacing.Rules` (`BoatSpacingRules`).
    Deterministic: each look reads only saved state, and every boat's last
    look is saved with it.
  - *Cost*: on the Unity-free benchmark (`BoatSpacingTests`, 2 000 boats
    on 100 routes over 10 km² of sea), keeping clear costs about as much
    again as moving the boats (a few milliseconds a tick on a busy test
    machine), not every pair of boats.
- **For the systems that run boats**: register as an owner
  (`BoatTraffic.SetOwner(name, IBoatOwner)`), spawn with
  `BoatTraffic.Spawn(type, from, to, owner, tag)` (a node or a place; null
  and `LastRefusal` when there is no way for its size, at most 2 000 boats)
  or `SpawnOnRoute`, keep your own state by the boat's `Tag`; on arrival
  your `IBoatOwner.Arrived` sends it on (`SendTo`), moors it (`Dock`) or
  takes it out (`Despawn`); a boat left as it is leaves the game. Systems
  that spawn boats run after `ShippingSystem` in the tick.
- **Fleets as boats** (issue #955, `Simulation/Shipping/FleetBoatsSystem.cs`,
  each tick after the boats moved): the cargo ships (owner `sea-freight`,
  `SeaFreightBoats`, see "Cargo ships") and the ferry lines' vessels (owner
  `ferries`, `FerryBoats`, see "Ferry lines") are boats like the others,
  so they keep clear of the others and give way like any of them; their
  fleets still say when each sails and where to. Each carries its type's
  length, beam, speed and how quickly it slows down.
- **For facilities**: put a berth or pier head on the network with
  `WaterwayNetwork.Attach(place, depth, key, reach)` (a node there joined by
  fairways to the nearest nodes the water reaches), or lanes of your own
  with `AddNode`/`AddLane` under a non-zero key (a dug canal, #38); take
  them away with `RemoveAdded(key)`. Find them again by `FindNode(key)`:
  node ids are not kept across a load. Movable bridges register a gate with
  `BoatTraffic.SetGate(ShippingSession.CrossingKey(segment), gate)`: each
  movable bridge (#39, `MovableBridgeSystem`) registers a `MovableBridgeGate`
  under the key of every segment it carries (a road built with a movable
  span; for Tower Bridge, the roads under its opening), which asks the bridge
  to open with the boat's air draught and lets it shut once the boat has
  passed (see [ROADS.md](ROADS.md), "Movable bridges").
- **Canal locks** (#842): a dug canal's navigable lock is a node of its own
  (`Waterworks.LockKey`) with an `IBoatLock` gate registered under that key
  (`CanalLockGate`, kept by `CanalLockSession`, stepped before the boats).
  Routes count its passage time (`BoatTraffic.LockSeconds`) and go round a
  lock out of use; a boat stops short of it, queues, and goes on once its
  locking is done. A locking takes the boats of one side that fit the
  chamber; see "Canal locks" in [MAPS.md](MAPS.md). Not saved: after a load
  the waiting boats ask again.
- **For views and estimates**: `ShippingSession.RouteBetween(from, to, fit)`
  gives the route a boat of that size takes now, kept until the network or
  the gates change (the cargo ships are drawn along it, see "Cargo ships").
- **Saved** in `shipping.boats` (version 4, see [SAVES.md](SAVES.md)): what
  facilities added to the network, then every boat with its route, and (#955)
  the ferry lines' vessels. The map's own network and the bridges are rebuilt.

**Later**: anchorages off a busy port where boats wait side by side
rather than in line; the tide in the depth (today mean water: a deep ship never
waits for high water); the network
following water the game changes (a reservoir filled behind a new dam,
dredging); rivers joining mid-course; wakes and sounds.

## Drawn freight terminals: trains and services

A terminal the player draws from loading places, or an old yard converted to
one (#1363, `Core/Freight/TerminalModel.cs`), is a yard of the freight network
with these differences. Old yards keep everything above.

- **Its lines** (`FreightServicePlan`, called by
  `TransportSystem.AddFreightServices`): each open terminal has a line of its
  own to the nearest railway end that reaches it, numbered by the terminal's
  own number (`FreightRouting.LineOf`), so drawing or removing one terminal
  shifts no other's. Each railway end's line goes to the nearest old yard or
  open terminal it reaches: the terminal's own when that comes from this end,
  else one more by the end's number. A terminal that still lacks a place, a
  gate, its track to the line or a choice of how its points there are worked
  (`TerminalModel.Missing`) gets none, and no goods are sent to it.
- **Where they stop** (`TerminalModel.StopX`): on the track of its first place
  that trains can reach. A converted yard's stop on the line nearest the old
  yard, as before, until its own tracks reach one.
- **After an edit of the railway** (`FreightTerminalSystem`,
  `TerminalModel.TracksMark`): `FreightQueries.Version` goes up in the same
  tick when a terminal was joined to the line or cut off, or its tracks
  changed; an edit elsewhere leaves it.
- **When its line changes** (`RailFreightBook.SetRoutes`): an old yard made
  into a terminal gets the terminal's line, and its trains run on with their
  goods (`BusService.Renumbered`). When one of two railways no longer goes to
  a terminal, or it runs fewer trains, the goods go by the line it still has;
  those aboard wait again. Lorries on their way follow. Only when a terminal
  has no line left are its goods handed on at once, as when an old yard goes,
  and those on lorries as they arrive.
- **How many trains**: one more than its tracks hold, 2 to 6, leaving every
  hour ÷ trains, 10 minutes at least (`FreightRouting.Trains`). Where several
  railway ends have their line to one terminal, they share its trains, at
  least one each. There is no setting.
- **How long** (`TerminalTrains`): all its loading tracks together, less 10 m
  each, up to the region's train; one train for each class of goods
  (`StockClass`) that has a wagon on its track. The stock on sale is that of
  1 January of the year, so a loaded game sends the same trains; the lines
  are made again when a year begins.
- **What a train carries** (`TerminalVisits`): one class of goods. Emptied,
  at the terminal or at the map edge, it is made up for the class with the
  most kilograms ready there, else the most at the other end, else it stays
  as it is; goods that have waited 24 hours of the trains' clock go first.
  Goods whose wagon or place is gone still travel, in the terminal's usual
  train, and come off by hand. A train the player chose carries what its
  wagons fit, and the terminal takes nothing else.
- **How long it stands** (`TerminalCalls`): 5 minutes of shunting, 10 for each
  cut of the train over its loading tracks, and the tonnes at what the places
  for that class work together, loading and unloading each at their own rate.
  The wagons drawn being worked follow the same times (`FreightWork`).
- **A ground frame** (`GroundFrame`) holds the running line 4 minutes
  (`signalling_costs`, `ground_frame_hold`) for each train in, before it goes
  into the terminal's tracks, and for each train out, once it has claimed its
  way. A signalled terminal holds nothing.
- **Trailers**: a lorry with goods that ride in their trailer stands 10 minutes
  at the gate (`trailer_drop_minutes`), whatever it carries.
- **Food liquids** (milk) need a food-grade wagon, tank rack, and by sea a
  food-grade tank farm and tanker (`TankerTerminals.TankerAt`). None sails in
  the base game, so milk goes by road or rail. By road it is drawn in a
  food-grade tank lorry when one is loaded, else in a plain lorry. Food and
  other goods never use each other's tank wagons, not even for what is left
  over when a wagon or a rack is gone: that goes in containers, as does
  whatever else is left over where only tank trains run.
- **Live animals** (`CargoClass.Livestock`, #1365) go by rail only where the
  terminal has a livestock ramp and a pen with room (`TerminalModel.HasPens`):
  they are no goods for a dock, a container or a trailer. Without either the
  terminal does not take them, the road carries them where a firm can trade by
  it, and the card says which of the two is missing. A ramp loads and unloads
  80 t an hour, a pen holds 375 kg a square metre (1.6 m² a head of 600 kg).
  There is no limit of their own to how long they wait: no store has one, and
  a class that has waited over a day goes first as always
  (`TerminalTrains.OverdueSeconds`). They travel in wagons whose `cargo_kind`
  is `livestock`. By road they go in a livestock lorry of the vehicle's size,
  the region's and the traffic side's (`LorryLoads.LivestockAsset`), one of
  several by shipment, or in a plain lorry while none is loaded; vans stay
  vans. What an older save sent as general goods stays that until it arrives.
- **Liquids and gas by rail** pass a rack of their product: oil and fuel,
  chemicals, food, or gas. A rack position works 78 m³ an hour, a gas rack's
  90, times the product's weight (`StockClasses.KgPerCubicMetre`); a tank
  holds nine tenths of its size. Beyond the map edge a tank train is worked by
  as many positions as the rack has (`TerminalTrains.PositionsBeyond`); every
  other train there one wagon at a time, as at a station. Rack and tank need no flag, for they are
  built for the product.
- **Dangerous goods** in containers, in trailers or loose need the dangerous
  goods flag at the place and at a store of their class
  (`TerminalModel.StoresTake`); where the terminal has no such store at all,
  the place is enough. Chilled goods need the reefer flag at the place. Both
  get only the room of the stores and places with the flags they need, which
  all goods that need them share (`TerminalStock.RoomKg`). Parcels never
  carry dangerous goods.
- **Explosives in a train** (`TrainFormation`, RID 7.5.3): classes 1.1, 1.2,
  1.3, 1.5 and 1.6 keep a wagon of four axles or more, or two shorter ones,
  from flammable and oxidising goods. Harmless goods fill the gap, else the
  wagons go empty; what has no room waits for the next train. This holds for
  every goods train, at both ends and for goods loaded late, an old yard's
  too, by its real wagons. No good of the base game is an explosive. A train
  without any is filled by weight alone, and ships are never formed so.
- **Container berths**: a port that works containers and neither general nor
  bulk goods takes only goods that go in containers (`SeaCargo`).
- **Room** (`TerminalStock`, `TerminalModel.CapKg`): a terminal keeps so many
  kilograms of each class, in its stores and beside its places. Goods lie
  there from the train until their lorry leaves, or from the lorry until
  their train is loaded. It is promised what still fits, and up to one more
  full load on its way, so trains keep coming while the last load is fetched.
  Goods share a stockpile, a stack or a shed, which holds its tonnes once: general and chilled goods in
  one shed leave each other only the room that is over, and a full one takes neither, with both bars
  full on the card (`TerminalStock.Shared.cs`, #1695); a silo or tank holds one good
  until it is empty, and the largest loads have them first. Old yards and
  stations have no limit. When the calendar runs faster than the trains, all
  this room counts once for each calendar day goods are on the way and once more
  (`TerminalStock.SetTurns`, issue #1694). Nothing of this is saved: it is counted
  each time the economy turns, from the trains' goods and the lorries.
- **A full terminal** (`TerminalRooms`): a firm's goods go to its own siding,
  else the nearest gate that takes them and has room; with none at that
  railway end, by the firm's next best link or seller; and when none pays,
  they wait where they are and no money moves. Before anything is bought the
  economy asks for room, and the goods then go to the terminal that gave it
  (`Shipment.Terminal`, `Shipment.Stock`). Room for less than a tonne counts
  as none (`TerminalRooms.LeastRoomKg`).
- **Staff** (`TerminalBudget`, `FreightTerminalStaff`): the posts of its
  places, gate and sorting for the hours it keeps are jobs in the labour
  market, 05:00 to 21:00 Monday to Friday unless set; a hump is worked day and
  night. Short of staff it works slower, a quarter of its speed at least.
- **Outside its hours** trains stand in its tracks and are worked when it
  opens. One on a through track is worked at once, or it would hold the running
  line until morning.
- **Cost**: the upkeep of its places, stores and gate by what they are worth,
  of its hump and bowl brakes, and its staff's wages, in the budget line
  `transport.freight-terminals`. A converted yard no longer pays its flat
  upkeep; what its card said it would pay is summed by the same rules
  (`TerminalLayouts.BuiltUpkeepCents`). The tracks are kept with every other railway. A firm's own siding is
  paid by its firm (below).
- **A firm's own siding** (`TerminalModel.Firm`: the building's persistent
  id; `FirmSite`: the premises there, by which the economy asks for it): once open it has a line of its own with one train an hour, never a
  railway end's, and only the firm in that building may use it.
  - Its goods get on and off the train there, with no lorry at either end
    (`Consignment.AtSiding`), at €2.50 a tonne for handling instead of €5.00
    (`siding_handling`, `HandlingCentsPerTonne`). Goods it does not take, or
    has no room for, go by lorry to a terminal at €5.00. Where the railway end
    has no other terminal they wait for room.
  - The city pays to build it. The firm in the building pays its upkeep and
    its staff's wages, taken as the month closes and shown with its freight
    (`FirmSidingBook`, `FirmSidingCosts`). Its staff are posts in the labour
    market as at any terminal. Whoever is in the building when the month
    closes pays for the whole month.
  - When the firm leaves, the siding closes, its staff are let go and the city
    pays the upkeep until another firm moves in.
  - Goods on their way when it closes or is pulled down go by another terminal
    of the same railway end, with a lorry (`RailDispatch.TryOnward`); with
    none there, an estimate brings them. Goods for a firm that has moved go on
    from the siding by lorry.

### Single wagons and sorting yards

Wagonload freight (#1364): a sorting yard takes trains with wagons for many
places apart and makes up new ones. Goods too few for a train of their own go
from the terminal to the yard on one train and from there to the railway's end
on another, or the other way round. A city without a yard switched on has the
lines, trains and times described above and nothing else (tested).

- **A yard is a terminal without loading places** (`YardTracks.NewYards`,
  `FreightEditor.FollowYards`, `TerminalModel.IsYard`): tracks with roles that
  are joined, over at most 300 m of ordinary track (`YardTracks.LadderReach`,
  the points at a yard's ends, an estimate), with an arrival track and a sorting or
  departure track among them, no loading track or siding, and none that a terminal
  has. They get a terminal as soon as they are joined, whether the yard brush, a role
  or a new piece of track did it. It has a number, a name, hours and points to the
  line like any other, bought on its card. It is found by one of its arrival tracks; when that
  is cut or taken up, by the nearest of its other tracks, and it goes when there
  is none within 100 m. A loading place beside a track of the yard joins it.
- **The switch** (`TerminalModel.Sorts`, `SetWagonSortingCommand`,
  `UndoKind.WagonSorting`): on for a new yard, off for a goods terminal and
  for everything in a save from before. It is never read off the tracks: a goods
  terminal of four tracks or more has arrival and departure tracks for its trains
  to wait on, and sorts nothing. It can be on only where the tracks can sort
  (`CanSort`). A yard switched off has no staff, no noise and no upkeep for its
  hump and brakes; a goods terminal pays for its sorting tracks either way, as before.

- **Wagons are counted, not kept** (`WagonBlocks`): a sender's goods fill
  whole wagons of their class, the last maybe part filled, and no two senders
  share one. A block is the wagons of one class with the same next stop. A
  train takes the goods that have been ready longest first, up to its wagons
  and metres; what does not fit is parted between two wagons and waits. Its
  wagons stand by class.
- **The yard's queue** (`SortingQueue`): one wagon after another at the yard's
  rate (`FreightTrackRules.WagonsSorted`, less when it is short of staff but
  never below a quarter, as at any terminal), by the trains' clock. Two flat
  tracks sort 100 wagons a day, so 30 wagons take 7.2 hours. Every minute it is
  looked whether the rate has changed (staff, the calendar's pace); then what is
  left to sort is timed again (`SortingQueue.Retime`), so people hired the next
  morning shorten the queue of a new yard.
- **The lines** (`WagonloadPlan`): a yard switched on has a line to every
  railway end it reaches, of the nearest six, with two to six trains by what
  it holds. A terminal keeps one direct train; its others run to the nearest
  yard its trains reach, one at least. A firm's siding sends its one train
  there under the same line number. Parcels, rolling roads, old yards,
  stations that stand in and terminals whose train the player chose keep
  their lines. So does a siding on several short tracks: its direct train
  stands divided over all of them (#1760), a trip only on the longest, and where
  that is too short for a wagon of a class its places work it would lose those
  goods. A terminal no railway end reaches has only trips, and as few of them as
  leave each long enough for all it works. Without a yard switched on the lines
  are those of `FreightServicePlan`, and nothing more is looked for.
- **Direct or by the yard** (`WagonloadChoice`): goods go direct when half a
  train of their class waits (`wagonload_direct_share`; half of every real train
  the drawn one stands for, #1694), when one order alone fills half of one real
  train (`WholeOrder`: an order is of so many calendar days and does not grow with
  the pace; all its lorry loads count as one, those on the road too), or when the
  yard is full or more than a day behind (`sorting_wait_hours`). Explosives (all
  of class 1) never go by a yard. Where the line to the yard is the only one, as
  at a siding, everything else waits for the yard. A siding with a place for
  dangerous goods keeps its direct train while the game has explosives, and so
  does a terminal whose train the player chose (`SortingWork.StaysDirect`).
- **One entry all the way** (`RailFreight.Sorting.cs`): goods in the freight
  book say the terminal, the railway's end and the train they take next
  (`Consignment.TerminalKey`, `EndKey`). Off the first train they are sorted,
  then wait for the second. A cut of wagons for one place that fills half a
  train is not sorted: it goes on behind the next locomotive as it came, so a
  power station whose siding has only trains to the yard does not wait for the
  single wagons. Where the drawn train stands for several real ones (#1694) the
  cut must fill half of each of them, so the same traffic is sorted alike at
  every pace of the calendar; one order that fills half of a single real train is
  a cut of its own. Goods booked by a yard keep to the railway end they
  were booked for, on their lorry too, though a direct line goes to another. When a yard goes or is switched off, its goods take the direct
  train or are handed in again; none are lost. Delivery times count both trains
  and the sorting (`DeliveryTimes.ByYardSeconds`).
- **From siding to siding** (`RailFreight.Between.cs`, `TerminalRooms.Between.cs`):
  a firm in town that sells to another goes by rail when both have a siding of
  their own that handles the good, the trains of both go to the same yard, there
  is room at all three, and it costs less than lorries: the handling at a siding
  once and the rail rate by way of the yard. No lorry drives. The goods are one
  entry, as an import of the buyer's whose other end is the seller's siding
  (`Consignment.Between`, no rail link). A siding or a yard that goes sends them
  by another yard both reach, else by road from the seller. Two sidings whose
  trains go to different yards trade by road, and so do all without a yard.
- **On the goods lens** goods that change trains are on both trains' tracks from
  the start to the end of their way (`RailFreightBook.AddGoing`).
- **The trains** (`WagonloadTrains`, `WagonloadVisits`): one locomotive and the
  wagons that wait. Those between a terminal and a yard are diesel; a yard's own
  use the power its track has, or diesel where the wires do not reach. They are
  as long as the tracks at both ends allow (`TerminalStands.MetresFor`). Where
  the track is too short for the locomotive and one wagon of a class, the trips
  are not offered for it (`WagonloadTrains.TooLong`), and a good is booked by them
  only as a class that fits. A terminal with nothing but trips then takes none of it
  by rail and its card says so. What still waits for such a train goes all the
  same, a wagon at a time on a train too long for the track. At a
  yard they stand on the arrival and departure tracks and change wagons in the
  time of a shunt; at the terminal their goods are worked as any train's. The
  terminal has a track for each of its trains, so one at the yard never waits for
  a track there while the others wait for the yard's. How many real trains one
  stands for (#1694) is settled afresh at every call where it is empty, so at
  every yard; the goods at a yard are tonnes, not shares of a train. Nothing that
  needs a distance from other goods in the train is ever sorted. Vacuum tubes have no sorting yards.
- **Seen** (`SortingYardView`, `YardWagons`): the wagons that wait stand on the
  sorting tracks, those for one place together, a track to each while there are
  enough, and each as full as its goods make it. On a yard without sorting
  tracks (it sorts on its departure tracks) none are shown, and none on a track
  while a train runs over it. Where the calendar runs faster than the trains
  (#1694) one wagon stands for as many as a train does.
- **Mixed trains** (`FreightTrains.MakeMixed`, `WagonGroups`): a train may
  have wagons of several classes, each class's together. It is as long, heavy
  and roomy as its wagons, runs at the slowest one's speed, and each car is
  drawn as its own wagon, as full as the goods of its class aboard make it.
  At a call the classes are worked one after another, the last one unloaded
  first and the first one loaded first, each its own way. The wagons are saved
  with the train (`transport.runs` version 9), and beside them how many real
  trains it stands for (`Run.RealTrains`, #1694).

## Cargo ships

The economy's sea shipments (imports and exports by a port's sea lane, #223)
go by container ship, in the same shipment model as the freight trains
(issue #216; `Core/Transit/SeaFreight.cs`, the carrier's side in
`TrafficFreightCarrier`, "cargo ships"):

- **Sea services.** Each sea link that carries freight (a port with cargo
  berths whose sea reaches the map edge, see [ECONOMY.md](ECONOMY.md), "Sea
  lanes and air routes") gets a sea service to the nearest cargo port deep
  enough for the ship (`SeaFreight.Services`: whole metres, then the lower
  key; line numbers from `SeaFreight.LineNumberBase` = 2^25, one per sea
  link). A port is a `CargoPort`: its quay, its lorry gate, its cargo berths,
  the cranes at each and their seconds a container, and the depth alongside.
  Until the ports say more of themselves (#213, `TrafficFreightCarrier.CargoPorts`),
  each sea link stands for its port (`CargoPort.FromLinks`: at the link, its
  berths from the link's freight a day, 2 cranes a berth, 40 moves an hour,
  6 lorry gates, depth not surveyed and so taken as deep enough). A service
  runs 2 ships a berth, 8 at most.
- **The ship**: the container feeder of core.europe-vehicles, 140 m, 12 000 t
  of goods in 1 000 containers of 12 t, 26 km/h (14 knots) at sea; it draws
  8.5 m and wants 1 m under its keel, so a port shallower than 9.5 m
  alongside cannot take it (`CargoPort.Takes`; the shipping lanes check the
  same draught and the bridges' clearance on the way, #214).
- **The round** (`SeaFreightFleet`, event by event in tick order, then line,
  then ship): beyond the map out 300 km to the far port, 12 hours there and
  back (35 hours); in at the sea link, where it takes the imports waiting
  there (loaded at the far port); the voyage in the map, from where the
  port's sea lane leaves the map to the quay (`RoadExternalConnections.SeaLinks`,
  1.3 times the straight line; 5 km when nothing says, `TrafficFreightCarrier.SeaMetres`
  for the shipping lanes' own lengths); then the port. New services start
  their ships spread over the round, so they come in one after another.
- **At faster paces** (issue #1694; `SeaFreightFleet.Pace`, the calendar days
  in an hour of play: 7, 30 or 90) the time beyond the map and alongside goes
  by the calendar: it is divided by the pace. The voyage in the map is sailed
  as it is seen, so it takes more calendar days; they come off the time beyond
  the map, down to 35 hours of the calendar. So a round takes as many calendar
  days as at a day an hour (`SeaFreight.RoundSecondsAt`). The ships of a service
  come in at even times, whatever held one up: a ship back from the far port
  takes the next time no other has. Where the voyage in the map is too long for
  such a round, a ship carries as many shiploads as are due, rounded up
  (`SeaFreight.ShiploadsAt`), and its call pays for as many real calls as the
  round is longer, to the nearest (`SeaFreight.CallsAt`), so a calendar month
  pays the same dues at every pace. The voyage is reckoned at service speed
  (26 km/h) until a ship's boat has sailed it, then at the speed limits on its
  way where they make it longer, as on rivers and canals
  (`SeaService.SailedSeconds`). When the pace changes the ships beyond the map
  spread again, and what is left of a ship's time alongside changes with it;
  back at a day an hour they keep their order and, by the calendar, the time
  between them, or all a little less of it where the last would be away for
  longer than a ship ever is. Goods just lifted off keep the time they had.
- **Port handling**: a ship finding every berth taken waits at anchor
  (first come first served; the time is counted). As a boat (#955) it learns
  this 2 km before the quay (`SeaFreightBoats.DecideMetres`): with a berth
  free it holds it and sails on to it (`ShipPhase.Approach`; its berth is
  one of the port's, side by side), coming alongside when it gets there;
  without, it stops at its place at anchor on its way in (the first 400 m short of the quay,
  each next 200 m further out), and when a berth frees it weighs anchor and
  sails to it. Alongside it takes 30
  minutes to moor, unloads the goods for the port (they come off when the
  cranes have lifted the last of them), loads the exports waiting and ready,
  and 30 minutes to leave: the cranes' time is the containers moved over the
  cranes at the berth at the port's seconds a move (`SeaFreight.BerthSeconds`;
  a full ship off and on with 2 cranes, about 26 hours). Exports handed in
  while it was worked go with it, as far as it has room. Lorries to and from
  the port load and unload at its gate, as many at once as it has gates.
- **Goods** (the same `RailFreightBook` as the freight trains, one for the
  ships): an import waits at the sea link for the next ship in, comes off at
  the port and goes on by lorry to the buyer; an export goes by lorry to the
  port's gate, waits there for the next ship and leaves the map when the ship
  passes the sea link on its way out. Ships load first come first served up
  to 12 000 t; the rest of a load is split and waits for the next. Goods of
  a service that goes (the port removed, its sea lane closed) are handed on
  at once, never lost.
- **No service** (no port deep enough, no sea link with freight): the
  shipment arrives after the sea estimate, as before.
- **Saved** in `freight.sea` (version 4, after `transport.runs`): the
  services, each ship's phase and when it began and ends, its boat and its
  berth or place at anchor (#955), the totals, the goods (waiting, aboard, unloaded, on lorries to a port), the pace its times are at and the seconds its boats need in the map. A save without it
  starts the ships from the next sea shipment.

`transit freight` adds the cargo ships' line: services, ships at sea,
alongside and at anchor, shipments by sea, port calls and tonnes lifted off
and on, tonnes waiting, waits at anchor.

**Alongside** (issue #2127, `Core/Shipping/BerthCourse.cs`): a ship lies
parallel to the quay on its water side, its hull 1.5 m off the front edge,
the middle of it at its berth (`ShipPlace`; the port's berths share the
quay's length evenly). Its course as a boat still ends at the middle of the
quay, so its times, goods and dues are what they were; over the last lengths
of it the ship is drawn on another way instead: it turns on the water until
it is parallel to the quay and goes sideways to its place, as with tugs, and
the same backwards when it leaves. The way is the first of these whose hull
touches neither the quay, another berth's place nor land: a curve; a straight
way on which tugs turn it; out of a basin too narrow to turn in, stern first
until there is room. Where none is clear it takes the one that is most so.
At a quay shorter than the ship it lies up to 12 m further out where its ends
would touch the shore. Nothing of this is saved: it follows from the course,
the quay and the water, so the ships of an older save lie right at once. A
port with no quay placed (at a sea link) has no such place. Cruise ships and
tankers go the same way to theirs (`ShipCourses` in the views).

**The ships are boats** (issue #955, `Core/Transit/SeaFreightBoats.cs`):
each ship in the map is a container feeder of `BoatTraffic` (owner
`sea-freight`, tagged with its line and number), so it stops for movable
bridges, keeps clear of the other boats and gives way like them. It comes in
under way from where its sea lane leaves the map (`TrafficFreightCarrier.SeaExit`;
the map edge nearest the port when nothing says), and goes out there; the
voyage lasts as long as the boat takes, not the fleet's estimate (on clear
water about the same: the feeder sails at its own speed and slows to come
alongside). Away beyond the map, alongside and at anchor the times are the
fleet's own, as before. A ship whose boat cannot sail (no way across the
water for it, 2 000 boats already) keeps the fleet's own clock for that
phase and is drawn on its route as before (`CargoShipView`, as far through
the voyage as `CargoShip.Progress` says); the others are drawn with the
boats. A game saved before ships were boats puts each on the water where
its phase has it: on its way in or out as far as its voyage has gone, at
anchor, or alongside. The voyage's length the fleet estimates inside the map
is the feeder's route (`ShippingSession.CargoLaneMetres`, through
`TrafficFreightCarrier.SeaMetres`), or 1.3 times the straight line when
there is none.

**Later**: ports placed with their own berths, cranes and depth (#213, through
`CargoPorts`); bulk carriers and tankers for bulk and liquid cargo (today
every sea shipment goes in containers); port dues and a port handling charge
in the economy's freight price; tides (a deep ship waiting for high water).

## Rack railways (issue #427)

Trains that climb with a cogwheel on a toothed rack between the rails, for
mountain lines and steep town lines. Rack track is a kind of railway of its
own (`RailKind.Rack`, ruleset key `rack`): metre gauge (standard offered),
one or two tracks, unelectrified or under 1.5 kV DC or 15 kV wire (no third
rail beside the rack), up to 25 % (Abt, Strub and Riggenbach; a ruleset's
`max_grade` takes it to Locher's 48 %), 30 km/h, 60 m curves, EUR 5 000 a
metre of track. Lines are mixed: rack trains (`TransitMode.RackRailway`,
kind of line `rack`) also run on light-rail and commuter track of their
gauge and power (`RailKindRules.AlsoRunsOn`), so the player lays rack only
on the steep stretches and the places where rack and adhesion track meet
are the rack entries; no other train climbs the rack. The vehicle is the
Swiss pack's two-car metre-gauge rack railcar (`ch-rack-railcar`, 40 km/h,
25 %), which runs from the train depot and calls at rail stations. Laid
with the track tool (the cog in the rail presets).

**Rack systems** (`RailRules.RackSystems`, ruleset `rail.rack_systems`; each
its own rack preset, its key the last part of the id, `RailCrossSection.RackSystem`):

| System | Key | Steepest | Speed on the rack | Price |
| --- | --- | --- | --- | --- |
| Abt (two offset bars; Brünig, Brienz Rothorn) | `abt` | 25 % | 30 km/h | rack track's |
| Strub (one flat-bottom bar; Jungfraubahn) | `strub` | 25 % | 30 km/h | 5 % less |
| Riggenbach (a ladder; Vitznau-Rigi) | `riggenbach` | 25 % | 20 km/h | 10 % more |
| Locher (horizontal cogs either side; Pilatus) | `locher` | 48 % | 12 km/h | 80 % more |

The rack system sets how steep the track may be laid (`RailRules.MaxGradeOf`)
and the line speed on it, so trains slow on the rack sections and run at
the adhesion track's speed between them. **Mountain lines draw tourists:**
a rack railway's line climbing 50 m or more is an attraction at its top
station (`AttractionSource.MountainRailway`, `SkiRuns.MountainLine`: 20
points and one more for every 5 m it climbs, up to 300; a EUR 25 excursion
ticket to `attractions:tickets`; three hours).

**Pushed trains.** A rack line can run a rack locomotive and its coaches
instead of railcars: the Swiss pack's `ch-rack-loco` (a diesel rack-only
locomotive, 15 km/h, 25 %) pushing two `ch-rack-coach` (48 seats each), as
on the Brienz Rothorn and Austria's Schafberg and Schneeberg. A
`rack_only` locomotive has no adhesion drive, so its train keeps to rack
track the whole way (`TrainRoutes.CanRun`); a railcar still runs on
adhesion track between rack sections. A locomotive that `pushes_uphill`
stays at the downhill end of its train, never coupled above its coaches:
on the climb it pushes from behind, coming down it leads, and on the level
(a station) it keeps the end it had (`RackTrains.LocoAtFront`, drawn so by
`TrafficPresenter.DrawConsist`). On the rack a pushed train runs at the
rack's speed (the lane's limit: Abt 30 km/h, Locher 12) or its
locomotive's own top speed, whichever is lower. A pushing locomotive is
already at the downhill end, so it never runs round (see "Running round"
below). The Austrian pack (`core.vehicles-austria`) has a pushing
locomotive with its coaches, as on the Schafberg and Schneeberg, and a
diesel rack railcar. Not yet: a steam locomotive's tilted boiler and water
stops.

**Running round (#427, #592).** Every passenger train hauled by a
locomotive (`end_cars = 1`), on any kind of railway, runs round its coaches
at each terminus of a two-way line: the locomotive uncouples, crosses to the
track beside the platform, runs back past the coaches and couples up at the
other end, so it leads the way back. That adds four minutes to the train's
rest there (`RunRound.Seconds`). Multiple units and trainsets have a cab at
each end, and a push-pull train (`push_pull = true` on its locomotive, as
the American commuter train and the Swiss double-deck intercity have) a
driving trailer at the far end: they just reverse. Pushing rack
locomotives and freight trains do not run round either, nor trains on a
loop line or at the map edge (the town beyond has its own loop).
A terminus needs a **run-round track**: some track the platform stands
beside that is no single-track section, so a loop or a second station
track. Where there is only a dead end of single track, a shunting engine
draws the coaches off instead and the train waits eight minutes
(`RunRound.NoLoopSeconds`); the line's panel warns "No run-round loop at
stop 1", its tooltip saying what to build. The run-round time counts in the
trains a headway needs (`ServicePlan.RunRoundSeconds`, and the lines
panel's estimate per vehicle). While it stands, the train is drawn with its
coaches at the platform and the locomotive on its way round beside them
(`TrafficPresenter.DrawRunningRound`); nothing about it is saved, it is
found again whenever the lines are built.


## Maglev and vacuum tubes (issue #420)

Future rail, sitting in the track menu after high speed:

| Kind | Rules (`RailRules.Default`) | Vehicles |
| --- | --- | --- |
| Maglev guideway (`RailKind.Maglev`, `maglev`) | 500 km/h; banked guideway (cant 250 + 200 mm on the nominal 1 435 mm): 6.6 km curves at full speed, 350 m at the least; 10 %; one or two guideways; EUR 15 000 a metre; the state's | China's airport maglev (`cn-maglev`, 5 cars, 430 km/h, from 2004), Japan's superconducting maglev (`jp-maglev`, 16 cars, 505 km/h, from 2034) |
| Vacuum tube (`RailKind.VacuumTube`, `vacuum_tube`) | 1000 km/h, curves of 21 km at full speed (1.5 km at the least), 6 %, twin tubes, EUR 35 000 a metre; the state's | In `core.vehicles-future`, from 2045: the vacuum-tube pod (`fu-vacuum-tube-pod`, 20 m, 24 seats), the four-car vacuum-tube train (`fu-vacuum-train-end` at each end of two `fu-vacuum-train-car`, 92 m, 192 seats), both 1000 km/h, and the container train (#1228, 600 km/h: a `fu-vacuum-freight-capsule` power capsule at each end of eight `fu-vacuum-flat-wagon` flats, 137 m, a 40 ft container a flat, 212 t; freight only, see "Freight trains") |

Both share nothing with other trains: no train of another kind runs on them
and theirs run nowhere else (`TrainRoutes.KindRunsOn`). Freight stock built
for a vacuum tube (`line_kind = "vacuum_tube"`, #1228) is of the tube's kind
(`TrainRoutes.KindOf(TransitVehicleType)`, `TrainRoutes.FreightKind`), so the
container train runs in the tube and nowhere else, and ordinary freight
trains never in a tube; no other kind has freight of its own
(`TrainRoutes.OwnFreightTrack`), so the maglev and rack rules are unchanged. The guideway drives
the trains (`RailKindRules.PoweredGuideway`), so it comes unelectrified and
no wire or third rail is checked (`TrainRoutes.CanRun`); neither crosses a
road on the level (`RailKindRules.LevelCrossings`, also false for metro and
high speed, as before). Lines (`TransitMode.Maglev`, `TransitMode.VacuumTube`,
kinds `maglev` and `vacuum_tube`) run from their own depots (`maglev.depot`,
`tube.depot`) on the high-speed timetable, call at rail stations, and are
priced and timetabled like other trains. They appear by date: a line needs a
vehicle the calendar offers, so vacuum tubes come only in games from 2045
(or in the editor and sandbox, which ignore dates), Japan's maglev from
2034.

**Drawn** by the kind's look (`RailKindRules.Look`, `TrackLook`;
`RoadMeshBuilder.Guideways.cs`): a vacuum tube as a round tube
(#1179), instead of rails on sleepers. A maglev's guideway
(#1178, `MaglevGuideway`, `RoadMeshBuilder.Maglev.cs`) is a concrete beam
for each track with a T-shaped top 2.8 m wide that the vehicle wraps round,
the long-stator packs under the top's edges and the guidance rails on them;
it banks into curves as much as a train at the kind's design speed needs,
up to 12°. On the ground it stands on the formation. Elevated (the
"elevated where high" slope, which the track menu picks with ends 10 m up
when a maglev preset is chosen) it has no deck: a slim box beam 1.8 m deep
on single piers, never more than 31 m apart, half a span in from each
end, with a joint over each; a double line's beams share one pier with a
crosshead under both. Where the beam comes within 1 m of the ground there
is no pier, and where maglev beams meet in the air no deck either. The
running surface is at the same height on the ground and in the air, so the
trains sit on it as before. On a river bridge the bridge carries the beams.
A switch is one steel beam that bends (`MaglevGuideway.BeamsThrough`), not
two beams lying over each other: of the roads that leave or meet at the
same end only the straight one is drawn, as the switch's darker steel beam
in its rest position, on drives about every 15 m (low steel housings beside
it on the ground, steel heads on their own columns in the air); a crossover
is a switch beam on each track. A dead end is closed by a concrete end
block on the last 3 m of each beam, standing 0.9 m over the running
surface, and gets no buffer stop (`TrackEnds.EndPieceFor`; a package can
still set one).

**Trough guideway** (#1178, `MaglevGuideway.TroughOutline`,
`RoadMeshBuilder.AddMaglevTrough`): maglev track also comes laid as a
U-shaped trough, after Japan's superconducting maglev (Yamanashi, the Chūō
Shinkansen): a channel 4.2 m across whose walls rise 1.1 m over its floor,
the levitation, guidance and propulsion coils as dark panels on their inner
faces. Its floor is at the beam's running surface, so piers, decks and
trains stand as they do for the beam; in the air it is a U-shaped box beam
on the same piers, with wider crossheads. The track menu's guideway row
(beam or trough) picks it; its presets are the maglev ones with `-trough`
on the end, and a package's rail preset can say `trough = true`. Each
maglev names its guideway in its file (`running_gear = "trough"` for one
that floats in a trough; the default wraps round a T-beam): the Japanese
maglev runs only in a trough, the Chinese one and the others only on a
T-beam (`TrainRoutes.CanRun`), as with rubber-tyred metros. **Far off**
(#1178) each maglev beam or trough is drawn as one plain box swept in 12 m
steps, without stators, rails, coils, joints or drives: the road meshes'
chunks that hold maglev track get a second, coarse mesh and a LOD group
that swaps it in below 12 % of the screen's height (`RoadMeshPiece.LodRuns`,
`RoadMeshPresenter`). **Platforms** (#1178) beside maglev track stand at
the cars' floor, 1.7 m over the track's line (`MaglevGuideway.CarFloorHeight`,
the height the generated maglev cars are built to), clear of the beam's
train or the trough's walls (`MaglevGuideway.PlatformEdgeOffset`), on
columns where they stand a metre or more over the ground. Not yet: levels
of detail for other track and roads; platforms the player draws (#1346).
**The glass-topped tube (#1179).** Every vacuum-tube preset has a twin
whose tube's upper half is glass, its id ending `-glazed`
(`core.rail.vacuum-tube-double-none-standard-glazed`, named "Vacuum tube,
glass-topped"; `RailPresets.OffersGlazed`: a kind drawn as a tube). It
costs half as much again a metre to build and to keep
(`RailKindRules.GlazedPremiumBp`, 5 000 basis points; the ruleset's
`glazed_premium`). The Tracks menu's tube row (two pictograms, a closed
tube and an eye) and the `rail` console command (`glazed`, `closed`) switch
between them. The flag lives on the preset (`RailCrossSection.Glazed`), so
a segment keeps it through its preset id: saves, undo and multiplayer
carry it with no new field, and older saves load with closed tubes. A
package's rail preset sets it with `glazed = true` (vacuum tube only).
**Pods seen (#1179).** The pods are seen running through a glass-topped
tube and docked at a station; in a closed tube they are not drawn, though
they run all the same. Glass is for the open air: the track tool refuses a
glass-topped tube in a tunnel, bored or dug, and where the slope mode would
take it under the ground (`TubeView.GlazedUnderground`), and rebuilding a
tunnelled tube as glass-topped is refused the same way; underground the
line is a closed tube. Each lane is marked when the lanes are built
(`TubeView.HidesPods`, `Lane.InTube`, `Lane.ClosedTube`), so the drawing
reads one flag a vehicle a frame; the stock is modelled standing on the
tube's floor at the running level, so it rides in the tube as drawn. A pod standing at a station is always drawn; one
waiting short of it in a closed tube is not.
**Station airlocks (#1179).** Where the tube meets a vacuum tube station,
an airlock stands just beyond each end of the platform: a chamber wider
than the tube, round the tube the platform serves and round its twin across
the line, with a door at each end (`TubeView.AirlockCentres`,
`TransportView.Airlocks.cs`, drawn instanced with the platforms). Between
them the pod docks: a train stands centred on its station, so a pod
lies wholly beside the 60 m platform (`TubeView.Docked`). There, between the
airlocks, the tube is drawn with its upper half glass even on a closed line,
so the docked pod is seen (`TubeView.DockOnCurve`, `RoadMeshBuilder.TubeDocks`;
`RoadMeshPresenter.TubeDocks.cs` finds each station's stretch on the segments
beside its platform, again when the stations or the railways change). **Airlocks:** a
vacuum tube's pods dock only at stations with airlocks
(`RailKindRules.Airlocks`, the station's `airlocks`; `RailStations.CallsAt`):
the vacuum tube station (`tube.station`, 60 m platform, four airlocks,
EUR 60 M, `tube-station` model); a tube line through any other station is
refused, naming it. **Power:** the guideway's linear motors draw from the
city's grid at the line's depot whoever owns the line
(`Traction.GuidewayWatts`: energy a km at 60 % of the train's top speed, so
a Transrapid-style train some 8 MW), shed in a shortage like other traction.
**Eras.** Track has its own years (`RailKindRules.AvailableYear`,
`RackSystemRules.AvailableYear`, ruleset `available_from`;
`RailRules.AvailableYear` and `InEra` for a preset): rack track from 1871
(Riggenbach; Abt from 1885, Locher 1889, Strub 1898), maglev from 2004,
vacuum tubes from 2045. The track menu greys a preset before its year
("Not built anywhere yet in this year"; the scenario editor offers all);
the road editor itself does not refuse one laid by the console or a
script. The vehicles' dates gate the lines as before.

**The vacuum tube's look (#1179).** Each track is a round steel tube
(`TubeProfile`, `RoadMeshBuilder.Tubes.cs`): 4.4 m across (`Radius` 2.2 m),
2.05 m clear inside (`InnerRadius`, what vehicles are checked against: a
container on a flat wagon fits), its centre 1.9 m over the running level
where the vehicles stand (`CentreHeight`), the twin tubes the rules' track
spacing apart (`Spacing`, 6 m, leaving 1.6 m between them). Smooth, 16
sides; a ring stiffener about every 6 m, a seam along the top, and an
expansion joint, a wider collar, about every 300 m. The glass tube
(`RailCrossSection.Glazed`) is glass over its upper half, with the
stiffeners carried over it as frames, so the pods are seen running on its
floor; an ordinary tube hides them. A dead end is closed by a domed cap,
not a buffer stop (`TrackEnds.EndPieceFor` gives none for a tube). Where
one tube branches into two, a widened tube holds both from the switch's
toe until the tubes part, its length set by the switch's curve
(`TubeSwitch`, drawn by `RailSwitchPresenter`; about 300 m on a 10 km
curve). The road meshes have no levels of detail, so the tube has one, kept
cheap: its rings share their vertices and stand only at the stiffeners,
about 16 vertices a metre of twin tube.

**Pylons and parts along the tube** (#1179). The track tool starts a
vacuum tube elevated, 7 m above the ground (`TubeLineParts.ToolElevation`;
the slope mode becomes "Constant slope, elevated where high" unless it
already elevates or tunnels), so the line is a viaduct: roads pass under it
(the 4.5 m clearance plus the 1.5 m deck fit under 7 m) and the ground
beneath stays free. The player can still lower it to the ground or into a
tunnel with [ and ]; taking up other track gives back the height and mode
from before. The tube has no deck and no track bed: on a viaduct twin tubes
rest in saddles on shared pylons (a cross-head on one column, or a portal
under a pair wider than 14 m), standing where the bridge designer leaves
room for piers, about every 25 to 30 m, each reaching its own ground, so on
tilted ground they grow and shrink while the tube keeps its grade. A span
of another type (a girder over a wide road, an arch, cables) keeps its own
structure with a slab under the tubes. Near the ground the tubes lie on a
low concrete plinth; in a round bored tunnel the lining's ring stands out of
the portal round each bore. Along the line, a vacuum pump station (a small
house beside the line, joined to the tube by a pipe) about every 4 km and
an emergency exit (an airlock door with a stair down from the pylons, or a
ladder down from the plinth) about every km, never within 40 m of a
junction or station. Nothing is placed by the player: the parts are in the
price a metre. Where they go is `TubeLineParts` (Unity-free, tested in
`TubeLinePartsTests`); `RoadMeshBuilder.TubeSupports.cs` draws them in the
segment's mesh, batched with the road chunks as piers are.


## Funiculars

Two cars on one cable over a pulley at the top: as one goes up the other
comes down, each balancing the other, so the haulage only lifts the
difference in load. They stand at the stations together, set off together
and meet half way, at the passing loop. Lisbon's ascensores (Glória, Bica,
Lavra: 190 to 270 m of street track at 11 to 23 %) are the model.
Code: `Core/Transit/Funiculars.cs` (the arithmetic, tested by
`FunicularTests`), `Simulation/Transport/FunicularLines.cs` (placing,
running), `FunicularSaveSection.cs`, `Commands/FunicularCommands.cs`,
`Presentation/Transport/FunicularView.cs` (the cars and stations as the
type's models, `car_asset` and `station_asset` (each type its own station,
centred on its car's berth), tilted to the track; boxes
for the track and while a model loads), console
`funicular` (see [COMMANDS.md](COMMANDS.md)). Mode `TransitMode.Funicular`.

**Building one** (issue #611). In the public transport menu, with the cable
cars, one tool per funicular type, named as the type is (#610)
(click one station, then the other; the lower becomes the bottom station).
The preview says the track's length, climb and average gradient, the riders
an hour it can carry and its price, or why it cannot go there
(`FunicularLines.Check`); the second station's click sends `PlaceFunicularCommand`.

**Bends** (issue #1144). Shift-click between the stations for a bend, as
many as sixteen: hill lines bend round the slope, street lines follow their
street (Lavra turns, Bica follows its street's slight bend). The track runs
straight between the points and round each bend on an arc of the type's
least radius (`min_radius_m`: 30 m for the street type, 120 m for the hill
type), with a straight berth a car long at each station
(`FunicularTrack.Plan`). A bend may turn the track 90° at most. The ground
is surveyed along the curved track, so its grade, dips and earthworks are
checked where the track really runs, and water, buildings and other
funiculars along every piece of it. The cars still meet half way along the
track, so the passing loop stays at the middle of the length. Refused, with
the reason by the cursor, when a bend is too tight for the points' spacing
("move the points further apart") or turns back on itself. The track's
points in plan are kept as built (`FunicularTrackPoint`); a straight line
keeps none.
"Take up a funicular" takes up the one whose track passes within 20 m of the
click (`RemoveFunicularCommand`). The tools are `PathTool` specs in
`UI/Hud/PathToolsHud.cs`.

| Type | Id | Track | Cars | Speed | Average gradient | Length |
| --- | --- | --- | --- | --- | --- | --- |
| Street funicular (ascensor) | `funicular.street` | in the street, following the ground; 900 mm | 2 x 42 places, 90 s at the stations | 3 m/s | 6 to 25 % | 60 to 600 m |
| Hill funicular | `funicular.hill` | own formation, one steady grade between the stations; 1000 mm | 2 x 120 places, 60 s | 6 m/s | 8 to 60 % | 100 to 2 500 m |

**Building.** A line runs straight across the map from one point to
another; the lower end becomes the bottom station. The ground is surveyed
every 10 m. A street line must climb all the way (no dips) and no stretch
may be steeper than its type takes; an own-formation line runs on one
grade, at most 20 m above or below the ground (embankments, short viaducts,
cuttings), and the further it is from the ground the dearer its track
(15 % more a metre per metre of average height). Gentler than the type's
least gradient, a tram would do and it is refused. The track may not cross
water, buildings (3 m either side) or another funicular, and protected land
refuses its stations as it does other transport buildings. It costs its
track by the metre, two stations and two cars (`PlaceFunicularCommand`,
permission `transport.facilities`; `RemoveFunicularCommand`,
`transport.remove`).

**Running.** Where the cars are follows from the movement clock and the
tick the line opened: both stand for the dwell, then the cable runs (speeding
up, at speed, slowing down) and they swap ends. A Glória-sized line sets off
about every 3 minutes and carries about 1 600 riders an hour, both ways
together.

**Riders and money.** A funicular is a people mover (`IPeopleMover`, see
"Cable cars"): `FunicularSystem` puts its two stations and the line between
them in the journey planner's network (line id
`PeopleMovers.LineId(Funicular, number)`, negative station keys), a trip each
way, a car leaving each end every dwell and trip (about every 3 minutes on a
Glória-sized line) from 07:00 to 23:00 and none at night. Trips choose it as
a leg like any other line, alone or with changes to buses, trams and trains;
such a journey reports back at once with its planned time. Each journey that
rides it counts its riders on the line; the fare of a journey whose first
ride is on it goes to the municipality (`fee:transit_fares`). Each service
hour costs a crew member in each car (EUR 28 an hour), the haulage's
electricity (3 or 6 kWh per km the cable moves, at EUR 0.15) and the hour's
share of the yearly upkeep (2 % of the price), to `transit:operations`.
`funicular` lists today's riders and yesterday's riders, fares and costs.
Each funicular keeps its number (from 1) while it stands, saved, so the
planner's network is the same after a load.

**Not yet.** Riders are not limited by the cars' places (as with cable cars:
the planned time stands). No
modelled track (boxes along the line), no curved lines, no intermediate stops, no ruleset numbers (the
types and prices are package data, not the ruleset's) and no network owner (the municipality
builds and runs them). GTFS `route_type` 7 and OSM `route=funicular` are not
imported.

## Street lifts

Public lifts that link a lower street to an upper one, free to ride, as
Lisbon's Elevador de Santa Justa takes people from the Baixa (Rua do Ouro)
up its iron tower and over a walkway to the Largo do Carmo (issue #198).
A lift is part of the **walking network**, not a transit line: nobody
plans a journey "by lift"; people on foot take it when it is the quicker
way. Code: `Core/Transit/StreetLifts.cs` (types, timing, price, placement,
which corner each end joins; tested by `StreetLiftTests`),
`Core/Roads/Lanes/StreetLiftLinks.cs` (the walkway; `StreetLiftLinkTests`,
Unity only), `Simulation/Transport/StreetLiftEditor.cs` (placing, upkeep),
`StreetLiftSaveSection.cs`, `Commands/StreetLiftCommands.cs`,
`Presentation/Transport/StreetLiftView.cs` (the tower's and the cabins'
models, `asset_id` and `cabin_asset`; the footbridge drawn as long as the
lift needs; boxes while a model loads), console
`lift` (see [COMMANDS.md](COMMANDS.md)).

| Type | Id | Cabins | Speed | Doors and boarding | Climb | Footbridge |
| --- | --- | --- | --- | --- | --- | --- |
| Street lift tower | `lift.tower` | 2 x 24, counterbalanced | 1.0 m/s | 25 s | 4 to 50 m | up to 40 m |
| Panoramic street lift | `lift.panoramic` | 1 x 16 | 1.6 m/s | 15 s | 4 to 35 m | up to 20 m |

**Building.** A lift goes between two points; heights come from the
terrain and the lower one becomes the foot of the shaft, the upper one
where the footbridge from the top of the tower lands. The climb must be at
least 4 m (less is a flight of stairs) and no more than the type's, the
footbridge no longer than the type's, neither end in the water or off the
map, and no other lift's foot within 10 m. Each end needs a street corner
(a junction with a sidewalk) within 60 m on the map and within 5 m of its
own height, the foot's corner another than the top's: a tower standing in
the lower street finds that street, not the one overhead. It costs a base
(machinery, cabins, landings) plus a price per metre of climb and per metre
of bridge: a Santa Justa (45 m up, 25 m of walkway) costs about EUR 3.4
million (`PlaceStreetLiftCommand`, permission `transport.facilities`;
`RemoveStreetLiftCommand`, `transport.remove`; paid as
`construction:transport`). Attendants, power, inspections and maintenance
cost 6 % (the tower) or 5 % (panoramic) of the price a year, the monthly
recurring line `transport.lifts`.

**Timing.** A run is the climb at the cabin's speed plus 3 s to speed up
and slow down; a cabin's round is two runs and two stands at the landings.
With two cabins one leaves each landing every half round, so the average
wait is a quarter of the round. The crossing is the wait, the stand, the
run and the footbridge at 1.3 m/s: about 2 minutes for a Santa Justa
against nearly 4 minutes up the stairs. Capacity each way is cabins x
places per round (about 1 180 people an hour for the Santa Justa).

**Walking through it.** When traffic builds its lanes from the roads it
adds each lift, after every road lane and turn (so their numbers do not
change), as one walkway from the foot's corner to the top's: to the foot,
up the shaft, over the bridge, to the corner. Its pace is slowed so that
walking it takes the crossing plus the walks to and from the corners
(`StreetLifts.PathSpeed`; `TrafficNetworkBuilder.SetWalkSpeedLimit`), and
sidewalk corners join it to every sidewalk at both corners. So the
pedestrians' routes, the people walking in traffic and the walking and
public transport accessibility layers all use it where it saves time, both
ways. Nothing starts or ends a trip on it (`LaneLocator` leaves it out). Its
lane is keyed by the lift's persistent id (`StreetLiftLinks.KeyOf`), so
saved pedestrians on it are put back on it; traffic rebuilds its network
when a lift is built or removed. `StreetLiftEditor.Version` is one counter
for the whole process (loading a game touches it too), so it only tells
traffic to look: a world rebuilds its network only when its own lifts
differ from those the network was built with (`StreetLifts.SameSpans`), and
a game loaded beside a running one (tests, previews) leaves that one's
traffic alone, so it replays the same. Saved in
`transport.lifts` (see [SAVES.md](SAVES.md)).

**Drawing.** The towers (`core.europe-transit/street-lift-tower`,
`street-lift-panoramic`) are modelled for one climb, the type's
`model_rise` (30 m and 20 m), as the game never scales a model: the view
stands the tower with its upper landing at the upper street, so a shorter
climb sinks its foot into the ground and a taller one gets iron legs drawn
under it. The cabins (`street-lift-cabin`) ride the open shafts; the
footbridge past the model's stub is drawn with a deck, parapets and posts.

**Click tools** (issue #569): one per street lift type, named as the type is
(#610), with the public transport tools (`UI/Hud/PathToolsHud.cs`
on `PathTool`): click the lower street, then the upper; the rise, the
footbridge and the price show before the second click (`StreetLiftEditor.Check`,
`CostCents`), and it builds with `PlaceStreetLiftCommand`. "Take down a
street lift" removes the one clicked (`RemoveStreetLiftCommand`).

**Not yet.** No queue at the door
(the cabins' capacity does not limit the walkers; the crossing is the
average), no fares, no hours (it runs day and night), no ruleset numbers
(types and prices are package data, `core.transport`), no import of OpenStreetMap's public
lifts (`highway=elevator`), and the walking estimate of a trip's mode
(straight-line distance) does not know the lift saves the climb.

## Cable cars

Aerial cable car lines (issue #196): detachable gondolas whose cabins
leave the stations every few seconds, unclip from the haul rope to creep
through each station with their doors open, and clip on again; out on one
rope, back on the other, round and round while the line is open (07:00 to
23:00). Urban gondolas (La Paz, Medellín, Koblenz, London, Lisbon's Parque
das Nações) are the model. Code: `Core/Transit/Ropeways.cs` (types, the
tower layout, the cabins' motion and the line in the journey planner;
tested by `RopewayTests`), `Simulation/Transport/RopewayEditor.cs`
(checks, building, removing), `RopewaySystem.cs` (in service),
`RopewaySaveSection.cs`, `Commands/RopewayCommands.cs`,
`Presentation/Transport/RopewayTool.cs` and `RopewayView.cs`, the toolbar
buttons in the public transport menu (`UI/Hud/RopewayHud.cs`) and console
`cablecar`. Mode `TransitMode.CableCar`, guideway `Guideway.Cable`;
scenarios lock it with the feature `transport.cable_car`.

| Type | Id | Cabins | Speed | Capacity | Longest span | Towers | Price |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Gondola lift | `cable.gondola` | 10 places, every 12 s, 50 s through a station | 6 m/s | 3 000 an hour each way | 600 m | 20 m (up to 60 m) | EUR 9 000 a metre, 350 000 a tower, 4 M a station |
| Tricable gondola | `cable.tricable` | 30 places, every 30 s, 60 s through a station | 7.5 m/s | 3 600 an hour each way | 2 500 m | 40 m (up to 120 m) | EUR 20 000 a metre, 2.5 M a tower, 8 M a station |

**Building.** Click the stations in order (two to eight, at least 150 m
apart; six, 300 m apart for the tricable; no hairpins back at a station) and press
Enter. The line runs straight from station to station and through the
bends between them; the towers go where
the ground needs them (`RopewayLayout.Plan`): the rope runs straight from
support to support, sagging 3 % (4 %) of the span in the middle, and must
keep 8 m (10 m) over the ground or water, less on the 120 m approach to a
station, where it comes down to the platform 6 m (8 m) above the floor.
From each support the next tower goes as far on as the rope may span, as
short as it can be there; only where no tower of ordinary height (the usual
plus 15 m) will do is a taller one looked for. No span may be steeper than
1 in 1. Where no tower can carry the rope (a cliff) the line is refused, as
it is where a station would stand on a road, building, utility, another
cable car station, water or protected land, or a tower on a road, building
or water. The preview shows the towers and ropes as they would be, with the
length, towers, end-to-end time and price. The line is kept as built: later
terraforming does not move its towers.

**Bends** (issue #1144). Ctrl-click for a bend between stations. What
stands there follows from how far the line turns (`RopewayLayout.Plan`):

- up to `max_tower_turn_degrees` (4° for the gondola, 3° for the
  chairlifts, none for the tricable, whose cabins run on fixed track ropes,
  and the drag lift and magic carpet), a **tower with deflection sheaves**,
  as tall as the rope needs to reach it, drawn with the beam of wheels
  across the turn;
- further, up to `max_angle_station_turn_degrees` (90° for the gondola and
  detachable chairlift, 60° for the tricable, 45° for the fixed-grip
  chairlift, none for the drag lift and magic carpet), an **angle station
  without passengers**: the rope runs round a bullwheel and the cabins are
  carried round on rails, doors shut, in half the time through a station
  (`angle_station_seconds`). It stands on a station's footprint, checked as
  one, but has no platform and is not a stop; it costs three quarters of a
  station to build (`angle_station_cents`) and half one's upkeep
  (`angle_station_upkeep_year_cents`), and the journey planner adds its time
  to its section.
- Sharper, or on a type with none, the line is refused with the reason.

A bend stands at least half a station's length and a step from the next
station or bend. The preview marks a turning tower with a ring and an angle
station with its building.

**Riders.** Each line is a two-way line of the journey planner
(`RopewayRun.GraphLine`): its stations are stops (people walk up to 800 m to
them, and change to buses, trams and trains within 250 m), each section
takes its length at line speed plus the time through the next station, and
the wait is half the cabin interval while it is open (closed at night).
Mode choice weighs it like any other public transport journey. Cabins come
so often that riders are not simulated cabin by cabin: a journey that uses a
cable car reports back at once with its planned time. Riders are counted on
every cable car they ride, by calendar month (`cablecar` lists them).

**People movers.** Cable cars, funiculars, street lifts and monorails run on their own
guideway, so the bus service does not drive them. A system that runs any of
them implements `IPeopleMover` (`Core/Transit/PeopleMovers.cs`): its lines and
stations as a `TransitGraph` (line ids `PeopleMovers.LineId`, stop keys
`PeopleMovers.StationKey`, negative so never a bus stop's), whether it runs a
line, and the fares and riders it is given. `TransitDemandSystem` finds every
such system in the world, merges their graphs with the buses' (rebuilt only
when one changes) and plans journeys on the whole network.

**Money.** The city pays the price when it builds the line
(`construction:transport`) and the upkeep every month (budget line "Cable
cars": EUR 250 (500) a metre and EUR 400 000 (600 000) a station a year:
staff, power, the yearly rope inspection). The fare of a journey whose first
ride is a cable car is the city's (`fee:transit_fares`).

**Drawn.** `RopewayView` draws the stations, towers and cabins with the
models the type names (`station_asset`, `tower_asset`, `cabin_asset`;
core.europe-transit's `gondola-station`, `ropeway-station` (the
tricable's), `ropeway-tower`, `tricable-tower`, `gondola-cabin` and
`tricable-cabin`); the ropes are thin bands. The models are built for their
type's figures: a station stands with its rope (`station_rope_height` above
its floor) at the line's, a terminus facing the line, on a plinth where the
ground is lower; a tower with its rope (`tower_height` above its foot) at
the line's, its mast carried on down to a footing as a box (a lower tower
stands into the ground). The cabins are drawn instanced from the model's
own meshes, their `line_livery` material in the line's colour
(`LiveryModels`). Boxes stand in while a model loads. No crowding (capacity is
never the limit), no operators or concessions (the
municipality runs them), no politics vote for a new line, station staff are
not jobs in the employment model, no curved lines or angle stations without
passengers, and the ruleset's `transit.cable` part does not set the types
and prices yet (they are package data, `core.transport/transport/cable-cars.toml`). The accessibility overlay (#117)
does not count cable cars yet. GTFS `route_type` 6 and OSM
`aerialway=gondola` are not imported.

## Ski lifts and runs (issue #426)

Chairlifts, drag lifts and magic carpets for ski resorts and mountain
towns, built with the cable car tools (the public transport menu: "Ski
lift: ...", or `cablecar chairlift|chairlift.detachable|tbar|carpet <x1>
<z1> <x2> <z2>`), from the valley station to the top. They are cable car
types (`RopewayType`) with a `kind` (`RopewayKind`: gondola, chairlift,
drag lift, magic carpet) and package data like the gondolas
(`core.transport/transport/cable-cars.toml`):

| Type | Id | Chairs | Speed | Capacity | Spans | Runs |
| --- | --- | --- | --- | --- | --- | --- |
| Fixed-grip chairlift | `ski.chairlift` | 4 seats, open, every 8 s | 2.3 m/s | 1 800 an hour | 250 m, towers 10 m (up to 25) | 08:30-16:30; stops in gusts over 18 m/s; runs in summer for hikers and bikers |
| Detachable chairlift | `ski.chairlift.detachable` | 6 seats with bubbles, every 8 s | 5 m/s | 2 700 an hour | 350 m | as above, holds at 20 m/s |
| T-bar drag lift | `ski.tbar` | 2 skiers a bar, every 8 s | 3 m/s | 900 an hour | 120 m, 70 % at most | 09:00-16:30 with 25 mm of snow water lying; holds at 22 m/s |
| Magic carpet | `ski.carpet` | a belt on the snow, a skier a piece, every 3 s | 0.8 m/s | 1 200 an hour | rollers every 20 m or so, 25 % at most, 200 m long at most | 09:00-16:30 with 20 mm of snow |

**Running.** `RopewayOperation.StatusOf` decides each minute from the
saved weather (`WeatherNow`): closed outside its hours, stopped for the
wind above `wind_hold_ms`, and a lift that carries skiers on the snow
(`snow_water_mm`, without `summer_service`) shut while too little snow
lies (`WeatherState.SnowWater`). The gondolas have no wind hold, so they
run as before. Chairlifts are lines of the journey planner like a gondola;
drag lifts and carpets (`travellers = false`) are not: skiers ride them,
not commuters. The models are core.europe-transit's `chairlift-chair`,
`chairlift-chair-bubble`, `tbar-hanger`, `ski-lift-tower`,
`chairlift-station` and `tbar-station`, and the carpet's `carpet-station`
(one end, 3 x 2.5 m, the belt 0.4 m up), `carpet-support` and `carpet-rider`
(a belt length with a skier on it) (Tools/assets/transit_ski.py); a stopped
lift's chairs stand still.

**Runs.** `Core/Transit/SkiRuns.cs` grades a run by its steepest stretch,
by the European colours (green to 12 %, blue to 25 %, red to 40 %, black
steeper, nothing over 100 %), and says whether it can open (30 mm of snow
water lying, or snowmaking at -2 °C or colder). `cablecar` lists each ski
lift with the grade of the run down beside it (the ground surveyed along
its line) and whether it runs now.

**Runs on the map** (`Simulation/Transport/SkiRunEditor.cs`, `SkiRuns.Lay`,
saved in `transport.skiruns`; `AddSkiRunCommand`, `RemoveSkiRunCommand`,
permissions `transport.facilities` and `transport.remove`; the tool and its
drawing `Presentation/Transport/SkiRunTool.cs`; buttons "Ski run", "Ski run
with snowmaking" and "Remove a ski run" in the public transport menu;
console `cablecar run|run-snow <x z>...`, `cablecar remove-run <n>`). Click
from the top down to the foot, up to 16 points, Enter lays it: 100 m to 6 km
long, dropping at least 20 m, never climbing more than 5 % on the way, no
steeper than 100 %; graded by its steepest stretch and drawn as a 30 m
ribbon in its colour. EUR 150 a metre (clearing and grooming), EUR 8 a
metre a year (budget line "Ski runs").

**Snowmaking.** A run with snowmaking has snow guns along it (EUR 1 200 a
metre, EUR 40 a metre a year) and a pump house at its foot (EUR 2 M, the
`snowmaking-station` model). Its guns make snow while it is -2 °C or colder
and less than 60 mm of snow water lies (`SkiRuns.MakingSnow`), drawing
0.8 MW a km from the city's grid at the pump house; ski lifts with a
snowmaking run near a station (400 m) run without natural snow while it is
no warmer than 5 °C (`RopewayOperation.StatusOf`, `snowmaking`).

**The resort as an attraction** (#308, #309). Each ski lift is a tourist
attraction on days it runs (`AttractionSource.SkiLift`, `SkiRuns.Attraction`):
10 points and one for every 100 places an hour it lifts, and 10 more for
each run that starts or ends within 400 m of one of its stations (and one
for every 200 m of it), up to 400; its lift pass (`lift_pass_cents`:
EUR 45 for the fixed-grip chairlift, 55 for the detachable one, 30 for the
T-bar, 10 for the carpet) is the ticket, to `attractions:tickets`; it is
open its hours, five hours a visit, outdoors. Without snow a chairlift with
summer service draws hikers and bikers (half the points, half the ticket);
a drag lift or carpet draws nobody. More attractions bring more hotel
guests (`AttractionSpec.DrawPermille`), so snowy weeks fill the town.
**Riders.** Tourists' visits to a ski lift's resort count as riders on the
lift (`SkiRunEditor.CountLiftRiders`, once a day when the day's tourism is
first counted): eight rides a skier, two (up and down) a summer visitor
(`SkiRuns.LiftRides`), so `cablecar` shows skiers in a lift's riders. Ski
lifts close on days of storms. Ski gondolas are the urban gondola.

**Wind holds** for every cable car: `wind_hold_ms` per type (the gondola
20 m/s, the tricable 25 m/s, the chairlifts 18 and 20, the T-bar 22). Above
it, from the saved weather's gusts, the line stops (`RopewayOperation.StatusOf`:
no cabins leave, the journey planner has no service, the cabins stand still)
and the city is told once when it stops and once when it runs again
(`RopewaySystem.NoticeWindHolds`, `RopewayOperation.WindHoldChange`); the
same weather gives the same holds on every machine.


## Flights (issue #220)

Planes as agents, landing, taxiing, turning round and taking off on their
flight paths: see "Flights" in [AVIATION.md](AVIATION.md).

## Tankers and their terminals (issue #428)

Liquid and gas cargo have their own port cargo kinds now: `liquid` (crude
oil, oil products, chemicals) and `gas` (LNG, LPG), in tonnes; a vehicle's
`cargo_kind` of `liquid` or `gas` lands as them, not as bulk
(`PortSpec.FromVehicleCargo`). Two port kinds handle them
(`Core/Transport/Ports.cs`, core.europe-ports):

- `jetty` (`tanker-jetty`): a tanker berth in deep water at the head of a
  trestle with loading arms, 12 m of water at least, up to 16 m draught,
  2 000 t an hour, 200 m kept clear (`exclusion_m`).
- `tank-farm` (`tank-farm`): storage tanks wholly on dry land, no berth; it
  adds its `storage_tonnes` (120 000) to the nearest jetty within 2 km
  handling what it holds (`PortSiting.JettyFor`, `PortLine.Tanks`).
  `PortSiting.InExclusionZone` lists the homes inside a facility's safety distance.

The ships are content, the `tankers` catalogue (core.transport's
`transport/tankers.toml`, `TankerType`): crude (Aframax), product, chemical,
LNG and LPG carriers and the river tank barge, with their tonnes, draught,
length, pump rate and the spills and fires per million calls; models
`oil-tanker`, `lng-carrier` and `river-tank-barge` in core.europe-vehicles.
`TankerTerminals` says which is the largest class a jetty's water and berth
take, how long a call lies there (mooring and pumping at the slower of the
ship and the arms), the calls a year's trade needs and the berth occupancy,
and the spills (tonnes a year into the water, for `SurfaceWaterPollution`)
and fires (the disaster hook) to expect, each call drawn from its key so a
replay spills the same.

- **The trade** (`TankerTrade`, `Simulation/Transport/TankerSession.cs`): a
  sea shipment of a liquid or gas good goes by tanker to the jetty
  handling it (the lowest line id that takes a class), not by container
  ship: it arrives after the voyage from the far port and its share of the
  pumping. Shipments fill tankers; each full shipload is a port call, and
  each call may spill or burn by its key. Jetties count as cargo berths of
  the sea lanes. Saved in `transport.tankers`.
- **The land leg**: the firm's end goes by tank lorry on the traffic, to or
  from the jetty's gate (its tank farm when it has one), through the
  freight dispatch as any road shipment; the tank farm holds the cargo
  between the ship and the lorries.
- **Pipelines to the tank farm**: when an oil pipeline (the `pipeline`
  tool and its networks, "Oil pipelines" in [ECONOMY.md](ECONOMY.md))
  has an end or joint within 250 m of the jetty's gate and another within
  250 m of the firm (a refinery, a chemical plant, a fuel depot), and the
  good is one that network's product carries (`crude` for crude oil,
  `products` for fuel), the land leg goes through it at pipeline speed
  instead of by tank lorry (`TankFarmPipelines.PipedKg`, in
  `TrafficEconomy.Dispatch`). The network's daily capacity is its
  narrowest kind of pipe (8 000 t a day for crude 300 mm, 40 000 t for
  600 mm, 5 000 t for products 250 mm), shared with the trade inside the
  city, its outside links and the oil-fired power plants. A shipment the
  pipe has room for only in part is **split**: the day's room by pipe, the
  rest by tank lorry, and the shipment is delivered when both parts are in
  (one more part in the freight dispatch's count, saved with it); room
  under a tonne is not worth a part. The day's use is saved with the
  pipelines (`economy.pipelines`); the land legs that went by pipe and
  their kilograms are counted in `transport.tankers`. Gases have no oil
  pipeline (natural gas is the utilities' grid), so LPG keeps the lorries
  and LNG goes to the grid through a regasification terminal (below).
- **Oil-fired power plants** (`power.oil`, 40 MW, fuel oil at 38 %): fed
  through an oil products pipeline from a tank farm when a network reaches
  the plant and the gate of a jetty that takes a tanker of liquids, and
  its pipes carry the plant's full day's burn (some 220 t,
  `TankFarmPipelines.PlantNetwork`); else its fuel comes by road tanker.
  Piped fuel oil is cheaper (4.0 against 4.6 cents a kWh), in the merit
  order and on its bill (`FacilityRun.FuelPiped`), and what the plant
  burns at each utility solve is booked on the pipeline's day
  (`UtilitySystem.KeepTankerFuel`). The road tankers are a price, not
  lorries on the roads. Gas-fired plants burn gas from the gas network,
  which an LNG terminal can feed.
- **LNG regasification** (`gas.regasification`, 300 MW, `Regasification`,
  drawn as the ports pack's tank farm): a gas producer on the 20 bar
  pipeline that gives gas only while a jetty within 2 km handles gas and
  takes an LNG carrier (`TankerTerminals.LngJettyNear`). It comes after
  the city gate in the gas network's merit order, so it makes up what the
  gate and the wells cannot give, or supplies a town with no gate. What it
  sends out at each solve came in by tanker: it is booked on the trade at
  that jetty (13 500 kWh a tonne), filling LNG carriers whose calls may
  burn like any other, and the city pays for the LNG at the bulk gas price
  and 0.8 cents a kWh more.
- **Tankers drawn at sea** (`TankerShipView`): the trade keeps its last
  64 port calls (jetty, class, when; `TankerTrade.Calls`, saved). Each
  call's ship is drawn with its class's model coming in straight off the
  jetty's front over its last 6 km, turning on the water to lie alongside at
  the head of the trestle while it pumps, its hull 1.5 m off it (see
  "Alongside" under "Cargo ships"), and going out again
  (`TankerTrade.ShipAt`). The calls
  come from the shiploads the trade books, not from the sea lanes'
  services, so tankers do not use the container feeder's routes or
  anchorage.
- **Fires**: a call that burns sets alight the building nearest the jetty
  within 400 m through the fire service (`TankerHazardSystem`), so engines
  are sent and the damage done as for any fire.
- **Safety distance**: developers build no homes or shops on plots inside
  a jetty's or tank farm's `exclusion_m` (`TankerSession.DevelopmentPermille`,
  in the zoning's growth).
- **Buildings already standing inside one** when a jetty or tank farm is
  placed: the placement is **allowed**, as for every other hazard in the
  game (an airport's noise, industry's air, a waste facility's smell
  never refuse a placement; they fall on the homes already there). The
  placing tool's hint says how many buildings with homes or shops would
  stand inside (`TankerSession.SensitiveInside`). Then, while the
  terminal stands (`TankerSafety`, `Core/Transport/Tankers.cs`):
  households living inside lose 15 points of quality of life (feeling
  unsafe, as with loud traffic: `TankerSession.QualityPenaltyAt`, in
  `HouseholdMonthSystem`); plots inside are worth 65 % of what they would
  be (`LandValuePermilleAt`, in `LandValueSession.PlotPermille`), below
  what developers redevelop on; and buildings with homes or shops inside
  wear 6 thousandths a month faster and are never renovated or brought
  back (`BuildingAgeing.SafetyZoneDecay`, `AgeingCase.InSafetyZone`), so a
  new one is derelict in some 6 years and abandoned in some 8 (its
  households evicted with notice, its shops gone, as for any abandoned
  building). Removing the terminal ends all three. Industry and offices
  inside are left alone, but the land under them loses value too.
- **Spills** go into the water: `TankerSpills`, added to the water
  pollution's sources at the utility system's next step, a tonne of oil
  counting as 100 000 m³ of raw sewage.

Not yet: grouping under Water → Cargo (#419, M12). Smaller gaps: tankers
follow a straight line off the jetty rather than the water network's
routes, ships of one jetty may overlap when their calls do, river tank
barges are not booked (sea-going classes only), and an oil-fired plant's
road-tanker fuel is a price rather than lorries in the traffic.

## Passenger helicopters (issue #425)

**Drawn** (`HeliShuttleView`, `Core/Transit/HeliFlights.cs`): every flight of
a line's timetable in the air now, each way, along its route between its
pads (straight, or round the dense town; see "Flight corridors" below): climbing to 300 m over the first fifth of the flight, level, and
down onto the other pad over the last, nosed down a little in cruise, rotors
turning. The model is the type's `vehicle_asset`; charter lines have no
timetable and are not drawn.

- **Sightseeing**: `air.helicopter-tours` in core.transport's `air-tours.toml`
  (`AirTourKind.Helicopter`): a helipad with a small terminal, five
  passengers on a 20-minute round over the town every 40 minutes by day, an
  attraction like the balloons (the "Sightseeing helicopter pad" tool, or
  `airtour helicopter <x> <z>`). It flies the airship's round, faster and lower.
- **Shuttles**: the `helicopters` catalogue (`transport/helicopters.toml`,
  `HelicopterServiceType`): the helicopter shuttle (six seats, hourly) and the
  electric air taxi (`evtol-air-taxi`, from 2026). `HeliShuttles` works out a
  day of a shuttle between two pads: who flies (the time saved over driving
  at €200 an hour against the fare, on a share of the town's trips and of the
  airport's passengers), the seats, fares, flight-hour costs and the noise
  movements. Nothing flies off the map: shuttles to the airport feed its
  flights (the external air link).
- **Rooftop helipads**: any building asset may declare a `[helipad]`
  ([ASSETS.md](ASSETS.md) "Helipads"); `HelipadSpec.Obstructions` checks its
  approach and departure surface against the buildings around.

- **Shuttle lines** (`HeliShuttleSystem`, `HeliLineSet`): the pads are every
  placed asset with a passenger `[helipad]` (core.europe-airports'
  `heliport`, placed from the props menu, or a tower's roof) and every
  airport (pad id below 0). `heli pads` lists them, `heli line <from> <to>
  [<type>]` opens a line (`AddHeliLineCommand`, permission
  `transport.lines`), `heli remove <n>` closes one, and `heli` lists the
  lines and their last day. Each calendar day a line flies its type's
  timetable (`HeliShuttles.Day`, the drive between the pads from the
  traffic); the municipality takes the fares (`fee:helicopter_fares`) and
  pays the flight hours and lease (`transport:helicopters`). A line whose
  pad went stays but does not fly. Saved in `transport.helicopters`.

- **Pad rules** (#1423, [AVIATION.md](AVIATION.md) "Heliports and vertiports"): a line
  is refused where a pad's rules say so: a craft longer than the pad (`diameter_m` of
  the type against the pad's D, 13 m for the old pads), a craft that cannot fly
  performance class 1 (`class1 = false`) at a rooftop or congested pad where the
  region's rule refuses it (a line that was there before the town grew round its
  pad flies on, with a warning, #1728), and a pad's busy hour past 12 movements (6 warns). A type
  that gives no `diameter_m` fits any pad; the old pads and the base game's types
  are unchanged. Heliports and vertiports can also be built from parts.

- **The map tool**: "Helicopter shuttle / charter / electric air taxi
  between two pads" in the buses menu (`PathToolsHud`): click the pad it
  leaves from, then the one it flies to; the preview says the distance,
  flights and fare, or why not.
- **Charters**: `heli.charter` (`charter = true`) flies only what is
  booked, a craftload at a time, up to its timetable's flights.
- **Noise**: each flying line's take-offs and landings are a source at
  both its pads in the noise layer (`HeliShuttles.PadNoise`: the craft's
  sound power for a minute a movement, as the day's mean).
- **Height limits** (#119): every placed passenger helipad sets an obstacle
  surface in the map's height limits (`AerodromeClass.Heliport`: nothing
  above the pad, then one in eight along its heading and back for 1 km,
  widening 15 % a side; round it an inner horizontal surface 45 m over the
  pad out to 300 m and a conical one rising 5 % for 55 m beyond, #573), so
  buildings and structures are refused there as under an airport cone.

- **Flight corridors over dense areas** (`Core/Transit/HeliCorridors.cs`):
  the town as helicopters see it (`HeliAirspace`, built afresh by
  `HeliShuttleSystem.BuildAirspace` from the saved state) is 200 m cells,
  dense built-up where the buildings' floor area is at least
  `dense_floor_area_ratio` of the ground, with corridors over the water
  (rivers, estuaries, the sea) and the main roads (arterials, trunk roads,
  motorways). A line may not cross dense cells below `min_clearance_m` over
  their tallest building (1 000 ft, SERA.5005), so at its 300 m cruise it
  goes round them: straight where it can, else the shortest way over the
  cells that are not dense or are a corridor (an A* with the corners cut),
  within `max_detour` of the straight line; the cells next to each pad are
  free (the approach surface). Where no corridor does, the ruleset's
  `no_corridor` says: `refuse` (the default since issue #1418, decision AX4:
  the line does not open, or stops flying when
  the town grows over its way) or `fly_high` (straight over at the tallest
  dense building plus the clearance, the extra climb and descent at
  `climb_rate` added to every flight's minutes, so its flight hours cost
  more and fewer people take it). The route is planned when the line opens
  (`AddHeliLineCommand`) and again each day it flies, is what the fare and
  the flight are by (`HeliShuttles.Day`), is drawn (`HeliShuttleView`
  follows it, higher when flown high) and saved with the line (version 2).
- **Keeping clear of the planes** (issue #955): an airport's approach and
  climb paths (`AirspaceBook.MarkPlanePaths`, docs/AVIATION.md "Between
  airports") mark the cells they pass within 500 m of with their height
  there. A line keeps out of cells where a plane path is within 300 m of its
  cruise, like the dense town; where no way round is short enough it flies
  straight at the lowest cruise 300 m over every plane path it crosses
  (never refused for this). The pads' own cells are free, as for the town.
- **Noise under the way**: besides the pads, every leg of a line's route is
  a line source at its cruise height (`HeliCorridors.PathNoise`: the
  craft's sound power left on each metre as it passes, a day's flights as
  the mean).
- **The line tool's preview**: the way it would fly is drawn on the map
  (`PathToolSpec.Overlay`), and the quote says whether it goes round by a
  corridor or over at a height, or why it is refused, by the pads' own rules
  too (`HeliLineSet.Refusal`, which the command asks as well).

- **Corridors the player draws**: "Helicopter flight corridor" in the buses
  menu (click the line, Enter draws it; `AddHeliCorridorCommand`, permission
  `transport.lines`, 2 to 64 points, at least 200 m) and "Remove a helicopter
  flight corridor" (`RemoveHeliCorridorCommand`). `HeliCorridorSet`, kept
  with the lines and saved with them (version 3), marks their cells as
  corridor in the airspace like a river; lines are planned along them from
  their next day. `heli corridors` lists them; the line and corridor tools
  draw them. A corridor is shown as "Flight corridor 3, running north-south"
  (the way it runs, worked out from its ends) or, once the player names it
  (`RenameHeliCorridorCommand`, cleaned like a street's name; the buses
  menu's "Name a helicopter flight corridor" tool opens a name dialog on a
  click, `HeliCorridorRenameDialog`), "Flight corridor 3: Harbour run" (issue #592). Names are
  saved with the lines (version 5; older saves have none).

Not yet: the noise of flying high weighed lower than
at 300 m beyond the height of its line source.

## Balloons and airships

Pleasure flights for tourists (issue #222): a hot-air balloon field whose
balloons go up at dawn and before dusk and drift wherever the wind takes
them, and an airship's mooring mast and hangar whose airship flies a
sightseeing round from the mast and back (the Zeppelin NT's flights from
Friedrichshafen are the model). Code: `Core/Transit/AirTours.cs` (the types,
the weather that grounds them, who flies each round, the schedule and where
a craft is during its flight; tested by `AirTourTests`),
`Simulation/Transport/AirTourEditor.cs` (checks, building, removing, the
sites as attractions), `AirTourSystem.cs` (the flights), `AirTourComponents.cs`,
`AirTourSaveSection.cs`, `Commands/AirTourCommands.cs`,
`Presentation/Transport/AirTourTool.cs` and `AirTourView.cs`, the toolbar
buttons in the public transport menu (`UI/Hud/AirTourHud.cs`) and console
`airtour`. Scenarios lock it with the feature `transport.air_tours`.

| Type | Id | Craft | Rounds | Flight | Grounded above | Ticket | Price | Upkeep a year |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Hot-air balloon field | `air.balloon-field` | 3 balloons, 4 passengers and a pilot each (the `core.europe-vehicles/hot-air-balloon` model) | 07:00, 18:00 | 60 min at about 450 m | 4.5 m/s wind or 7 m/s gusts at 10 m; any rain; under 5 km visibility; thunder | EUR 180 | EUR 600 000 (80 × 120 m) | EUR 250 000 |
| Airship mast and hangar | `air.airship-mast` | 1 airship, 12 passengers and 2 crew, 19 m/s through the air | 10:00 to 17:30, every 90 min | 45 min at about 300 m | 10 m/s wind or 14 m/s gusts; over 0.5 mm/h of rain; under 5 km; thunder | EUR 350 | EUR 25 M (120 × 200 m) | EUR 3 M |

**Building.** Pick the tool, move the footprint (R turns it by 15°, Shift+R the other way)
and click. It is refused on a road, building, utility, another launch site,
water or protected land, before the year its kind first flew for tourists
(1960 for balloons, 1997 for the airship), and when the city cannot afford
it. The city pays the price (`construction:transport`) and the upkeep every
month (budget line "Balloon and airship flights": pilots, fuel or helium,
insurance and the chase crews).

**Passengers.** A launch site is an attraction (`AttractionSource.AirTour`,
key `Attraction.AirTourKey`, open air, 45 or 90 points, as many visitors a
day as its flights take), so it brings hotel guests to town and the
tourism plan sends tourists to it like to any sight (docs/ECONOMY.md,
"Tourists and attractions"). The tourists who chose it wait for the day's
rounds: each round takes its share of those still waiting (rounded up; the
day's last round all of them), and residents besides, one a day for every
10 000 (15 000) people in town, spread over the rounds (`AirTourSlot.Plan`).
At each launch time the hour's weather decides (`AirTourWeather.Verdict`:
thunder, rain, visibility, mean wind, gusts, in that order). A round that
flies takes as many as the seats allow, with as few craft as they fit in;
the tickets come in on the budget then (`attractions:tickets`), not when the
visit was planned. A grounded round sends its share home, as do full
flights; both are counted as turned away. `airtour` lists each site's last
round, the craft in the air, the next launch time and its flights,
passengers, grounded rounds, turned away and tickets this month (and
passengers last month).

**Flights.** A flight lasts its minutes of the calendar, so it lands on
time at any pace; the craft moves at its true speed on the movement clock,
like every vehicle (`AirTourPath`), so at a day an hour a balloon covers
about a twenty-fourth of its real hour's drift. A balloon drifts downwind
at the wind at its cruising height (the hour's 10 m wind by the log law over
open country), fixed at take-off; a field's balloons take off side by side
across the wind, 25 m apart, and each flies a little higher and drifts a
little differently, turning slowly. Height climbs over the first 15 % of the
flight and comes down over the last 20 %, to the ground where it lands. The
airship sets off into the wind on a circuit of 1.5 km radius at its
airspeed and heads back to its mast for the last fifth of the flight; it
rides at the mast when it is not flying. Each craft in the air is saved
with its take-off on both clocks and its wind; where it is follows from them.

**Planes' paths** (issue #955). Before a round goes up, each craft's whole
flight is worked out from the wind it takes off in (`AirTourAirspace`);
where it would pass within 500 m of an airport's approach or climb
(docs/AVIATION.md "Between airports") with less than 300 m between them at
any point, on the way up or down too, it is given another cruising height:
the one nearest its own, from 150 m up to twice its own, that is clear
(saved with the craft). When none is, the round waits on the ground ("waiting:
an airport's flight path", `FlightVerdict.Airspace`): its passengers are
turned away and it counts as grounded. Sightseeing helicopters do the same.

The view (`AirTourView`) draws a site's craft, mast and hangar with the
package models its type names (`vehicle_asset`, `mast_asset`,
`hangar_asset` in `air-tours.toml`: `core.europe-vehicles/airship`,
`core.europe-airports/airship-mast` and `airship-hangar`), boxes and
spheres until they load. A balloon field's crew hut and windsock are
`office_asset` (`core.europe-airports/balloon-crew-hut`) and
`windsock_asset` (`core.europe-airports/windsock`), and a helicopter pad's
whole site, 40 x 50 m with its H pad, terminal and windsock, is `pad_asset`
(`core.europe-airports/heliport`) (#890); a type that leaves a key out, a
mod's for one, keeps the boxes. The hangar stands at the far end of the site, its
door towards the field; the mast stands 20 m out from the door, and the
moored airship lies nose in its cup, the envelope away from the hangar.

**Not yet.** The field itself is a plain generated shape; no chase vehicles
on the roads to bring the balloons back, no landing-site choice (a balloon
may come down on a roof or in a lake), no sunrise-following launch times
(fixed times every day), no noise or air pollution from the burners, the
site's staff are not jobs in the employment model, no operators or
concessions, the ruleset does not set the types and prices yet (they are
package data, `core.transport/transport/air-tours.toml`), and a balloon
takes its ground height from its field all the way (hills under its drift
are not looked at).

## Monorails

Trains on a beam held up on piers above the streets (issue #199): two
beams side by side, one each way; the trains run out along one, stopping
at every station, cross to the other at the far end (over a crossover, or
round a loop on a suspended line) and come back. Two
kinds: straddle-beam lines, whose cars sit astride the beam (the ALWEG
type: Tokyo Haneda, Chongqing, Las Vegas), and suspended ones, whose cars
hang under it (Wuppertal's Schwebebahn, Chiba, Dortmund's H-Bahn). Code:
`Core/Transit/Monorails.cs` (types, the beam's layout, the trains' motion,
the line in the journey planner and the costs; tested in .NET by
`MonorailTests`), `Core/Transit/MonorailJunctions.cs` (switches,
crossovers, loops and branches, #1145; `MonorailJunctionTests`),
`Simulation/Transport/MonorailEditor.cs` (checks,
building, trains, removing), `MonorailSystem.cs` (in service),
`MonorailComponents.cs`, `MonorailSaveSection.cs`,
`Commands/MonorailCommands.cs`, `Presentation/Transport/MonorailView.cs`
(the models, below) and console `monorail` (see
[COMMANDS.md](COMMANDS.md)). Mode `TransitMode.Monorail`, guideway
`Guideway.Beam`, people mover kind `PeopleMoverKind.Monorail`; scenarios
lock it with the feature `transport.monorail`.

| Type | Id | Trains | Speed | Beam | Curves, grade | Stations | Price |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Straddle-beam monorail | `monorail.straddle` | 4 cars, 380 places, driverless; 30 s at a station, 2 min to turn back; every 5 min (down to 2) from 06:00 to midnight | 22 m/s (80 km/h), 1 m/s² | 10 m up, piers at most 30 m apart and 30 m tall | 100 m radius, 6 % | 70 x 18 m, at least 400 m apart, up to 16 | EUR 45 000 a metre, 300 000 a pier and 10 000 a metre of its height, 25 M a station, 12 M a train |
| Suspended monorail | `monorail.suspended` | 2 cars, 180 places, a driver; 25 s, 2.5 min; every 4 min (down to 90 s) from 05:30 to 23:30 | 16.7 m/s (60 km/h), 1 m/s² | 12 m up, piers (portals) at most 33 m apart and 35 m tall | 90 m radius, 4 % | 40 x 14 m, at least 300 m apart, up to 20 | EUR 38 000 a metre, 400 000 a pier and 12 000 a metre, 15 M a station, 9 M a train |

**Building.** The player gives the points in order: stations, and bends
the beam curves round (the first and last points are stations). The beam
runs straight between the points and round each bend on an arc of the
type's least radius; a bend may turn at most 120 degrees and its curve must
fit its legs (with half a platform's length straight beside a station),
and a station where the beam turns stands on its own arc over its length,
as tight as the monorail platforms' radius allows (#1400, A16: the old
15 degrees went; below). Stations are at least the type's spacing apart along the beam and at
most 6 km (`MonorailLayout.Plan`). A pier stands at every station and
evenly between them, no further apart than a beam may span; a tunnel may
pass between two but not through a pier's foundation (#1716,
[design/UNDERGROUND.md](design/UNDERGROUND.md)). Each pier is
tall enough for the beam to keep its height over the highest ground (or
water) of the half spans either side; then, raising only, no span may be
steeper than the type's grade, and wherever the straight beam between two
piers would come lower over the ground than its height both piers go up.
A pier taller than the type allows (a gorge, a steep valley) refuses the
line, naming the section. The beam may run over roads and its piers stand
in them (as in a median), but not over or on buildings (1.5 m clear beside
the beams), across or beside another monorail, with a station in water or
on protected land, or off the map (`MonorailEditor.Check`). It costs the
beam by the metre, each pier and its height, the stations, the crossovers or
loops at its ends and any switches (below) and the trains
(`AddMonorailLineCommand`, permission `transport.facilities`;
`RemoveMonorailLineCommand`, `transport.remove`; paid as
`construction:transport`, reported as a transport and transit project). The
line is kept as built: later terraforming does not move its piers.

**Stations as platforms** (#1400, plan I4; `Core/Transit/Platforms/MonorailPlatforms.cs`,
`Simulation/Stations/MonorailStations.cs`; `MonorailPlatformTests`,
`MonorailStationsTests`). A monorail station is a station of the platform
model ("Drawn platforms and stations: the model" above): a `Station` with a platform beside each
beam, of the monorail kind, standing beside the station's stretch of beam
(`MonorailStationBeam`: from half the station's length before its point to
half after, along the middle line between the beams; where the beam turns
there, the arc tangent to the beam at both ends). The platforms' edge is
1.55 m outside each beam's centre (straddle cars about 3 m wide), and they
are as wide as the station's footprint leaves (5.2 m on a straddle line,
2.95 m on a suspended one). The line is laid out to the monorail kind's
`platforms` rules: the turn at a station is judged as that arc's radius,
(L / 2) / tan(θ / 2), against the kind's limit (300 m refuses, below 400 m
warns: the tool builds the line and says so; A16, in place of the old
15 degrees, which allowed about 266 m), and the beam is no steeper along a
station than the kind's platform grade (1 %), the piers there raised as
needed. A line's calls are a `LineCall` buffer on the line, as a train
line's (#1392): each station, the platform beside the beam its trains take
going out (to the right of the line's way) and the one coming back; a
branch calls at its host's station there. A platform a monorail calls at
cannot be removed ("Monorail 3 stops here: take the line down first."), and
the platforms a station was built with keep their shape (its model draws
them); the station tool finds the stretch of beam, draws further platforms
beside it under the monorail rules where there is room (drawn by the
platform view), and the parts tool puts stairs, lifts and the rest on its
platforms, which the walk graph and the accessibility mark then read. The
stations, their platforms and parts go with their line. An old save's lines
get theirs when the game opens it, as legacy, exempt platforms
(`MonorailStations.AdoptAll`, as #1396 for old rail stations), so lines
built under the 15 degrees keep running as they were. Saved in
`transport.monorails` v5 (the stretches and each line's calls).

Not yet (#1400): the journey planner still reaches a monorail stop at the
station's point, not through its walk graph's entrances; monorail stations
are not staffed by `StationStaffSystem` (their upkeep stays the type's
`station_upkeep_cents`); a station tool cannot add a station to a built
line (stations come with the line from the monorail tool); island
platforms between the beams need the islands work and a wider beam gauge.

**Switches and branches** (issue #1145). A straddle beam switches by
sliding or flexing a whole section of beam sideways; a suspended line
switches inside its hanging rail. Both are slow and dear: a switch is
EUR 3 M (1.5 M) built and 60 000 (40 000) a year to keep, 25 m (15 m) long,
20 s (12 s) to throw and taken at 7 m/s (5.5 m/s) (`switch_cents`,
`switch_upkeep_year_cents`, `switch_length_m`, `switch_throw_seconds`,
`switch_speed_ms`).

- *Ends.* Every straddle line has a crossover (two switches) just past each
  end station's platforms, toward the line; the turn back is the type's
  turn-back time, then the crossover thrown and taken slowly
  (`MonorailJunctions.TerminusSeconds`). A suspended line instead runs
  round a loop of `loop_radius_m` (15 m) beyond each end station, as the
  Wuppertal line does, paid as that much beam on one side, and slowly. The
  crossovers are thrown for each train coming in and back for the one going
  out, so trains run no closer than twice the time a train takes a switch,
  nor than the signalling allows (`MonorailJunctions.MinHeadwaySeconds`).
- *Branches.* A new line whose first (or last) point is within 12 m of
  another line of the same type starts on it (`MonorailEditor.FindJoin`,
  `MonorailJunctions.Join`). On one of its stations, the new line shares the
  platforms, and its switches (one on each beam) stand past the platform and
  a switch's length beyond it, on the side it heads to; past the other
  line's end station it simply carries on with no switch (not on a
  suspended line, whose loop is there). On the beam, the switches stand
  where it was clicked and the new line shares the beam back to the station
  behind, where its trains start and turn back (over that line's crossover
  when it is that line's end, else over one of its own). Its own beam leaves
  at the other's height and curves off on the type's least radius
  (`MonorailJunctions.Departure`); the shared stretch is neither built nor
  paid for again, nor checked against the other line. A switch is refused
  where the beam curves, within a switch and a half of a platform's end (room
  for its crossover), within a switch's length of another, past the end of
  the beam, or where the ground ahead rises too steeply for the new beam to
  leave at the other's height; each says why at the cursor. Lines that share
  beams share their junctions: together they put at most one train through
  each minimum headway (30 an hour on a straddle line), so a branch is
  refused when there is no room left for one train round its cycle, and
  each line's trains are kept within what the others leave
  (`MonorailJunctions.MaxTrains`). A shared station is one stop for the
  journey planner: changing there is a walk along the platform. A line
  another starts on cannot be taken down until that one is
  (`RemoveMonorailLineCommand.Reason`; the take-down tool and the lines
  panel say so before the click). A branch's trains slow through its
  switch onto the branch, on the way out and on the way back: down from
  their top speed to the switch's and up again, and the whole train
  through the switch at the switch's speed (about 18 s each time on a
  straddle line, `MonorailJunctions.BranchSlowSeconds`), added to the
  branch's cycle (`MonorailLayout.CycleSeconds`). The other line's trains
  run straight on and do not slow.
- *Three-way switches.* A new line started within a switch's length of a
  branch's switch, heading the same way along the beam and leaving to the
  other side, leaves at that same switch, which then swings three ways
  (`MonorailJunctions.JoinAt`, `MonorailSwitchKind.ThreeWay`,
  `MonorailSwitchAt`); it pays for its own tongues on each beam, as a
  branch does. To the same side, or heading the other way, it is still too
  close; a three-way switch takes no fourth way ("This switch already has
  a branch to each side.").
- *Lines joining at both ends.* A new line whose first point is on one
  line and whose last is on another (or the same one) links them
  (`MonorailEditor.JoinAtEnd`, `MonorailLayout.Plan` with two joins): each
  end is as a branch's start, its own beam leaving and joining the other
  beams at their height on the type's least radius, and sharing their beams
  to the stations behind the switches, where its trains turn back (over
  those lines' crossovers when they are their termini, else over its own).
  It pays for its own beam and both junctions, its trains slow through
  both switches, and it shares both lines' junctions, so each must have
  room for its trains. Neither line can be taken down while it runs on
  them. The tool says "Joins monorails 1 and 2: ...". Saved in
  `transport.monorails` v3 (`MonorailLine.EndHost`, `EndShared`, `EndJoin`).
- *Shown.* The view draws a branch's moving beam sections with their drives
  and a pier, a crossover's section from one beam to the other, and a loop
  round on portals; the click tool marks every built switch, crossover and
  loop on the map and prices a branch ("Branches from monorail 2: …"); the
  lines panel counts a line's switches and loops and names the lines it
  shares beams with.

**Depots** (issue #1145, `Core/Transit/MonorailDepots.cs`,
`MonorailDepotEditor`). Real monorails keep and service their trains in a
depot reached through a switch: an access beam ramps down from the line to
a yard on the ground (Tokyo Monorail's at Shōwajima, Chongqing's, Las
Vegas's maintenance facility, Wuppertal's at Vohwinkel). The "Monorail
depot" tool (and `monorail depot <x> <z> <yard x> <yard z>`): click the
line's beam where the switch goes, then where the yard goes. The switch is
checked as a branch's (straight beam, clear of platforms and other
switches; at an end station the beam may instead carry straight on past the
platforms, a straddle line's only); the access beam bends off on the type's
least radius, level, then ramps down at its steepest grade (6 %, 4 %
suspended: about 150 m from a beam 10 m up, `MonorailDepots.RampMetres`) to
the yard, which must lie past the ramp's foot on ground within 2.5 m of
level, on the map, out of the water and protected land, and clear of
buildings, roads, other monorails and other depots (the ramp may cross
roads in the air, not land on one). A straddle line's yard (`depot_form =
"traverser"`) has a traverser, a table carrying a train-long section of
beam sideways across a pit to each stabling beam; a suspended line's
(`"fan"`) a fan of switches in the hanging rail, as at Vohwinkel. Each
type sets the yard's bays (8 or 10 trains), its price (EUR 18 or 12
million) and upkeep (EUR 500 000 or 400 000 a year) and the stabling
beams' height (`depot_*` in `monorails.toml`); the switch, the access beam
and its piers are paid as on a line. **Required:** a line runs only the
trains its depots have room for, the depots on its beams or on the beams
of the lines it shares them with, the lines taking their bays in order of
number (`MonorailDepots.InService`); a line with no room runs no trains and
carries nobody. A line from a save made before depots (`MonorailLine.NoDepot`)
keeps running all its trains with none. A line cannot be taken down while a
depot leaves its beams; "Take down a monorail" takes down a depot clicked
on its yard or ramp. Drawn: the switch, the access beam on its piers, the
yard's slab, stabling beams under an open shed with a back wall, and the
traverser's pit and table or the fan; while a line is closed its trains
stand on the depots' stabling beams. The lines panel shows a line's depot
bays, or how many trains wait for room, or "No depot" for an old line; the
click tools mark depots' switches and access beams. Saved in
`transport.monorails` v4 (`MonorailDepot`, `MonorailDepotPoint`).

**Trains.** A new line gets enough trains for one every 5 (4) minutes or
better; `SetMonorailTrainsCommand` (permission `transport.lines`) sets how
many it runs, from one to a train every 2 minutes (90 s) round its cycle,
buying the new ones (nothing comes back for trains taken off). The cycle is
every section both ways (speeding up, at speed, slowing down), a dwell at
each station on the way, the turn back at both ends and, on a branch, the
time lost through its switch; the trains are
spaced evenly round it, so the headway is the cycle over the trains, and
where each is follows from the movement clock alone (`MonorailRun`, nothing
to save). Overnight they wait where they stopped.

**Riders.** Each line is a two-way line of the journey planner
(`Monorails.GraphLine`): its stations are stops (people walk up to 900 m to
them, as to a metro), each section takes its trip plus the dwell at the
next station, and the wait is half the headway while it is open (none at
night). `MonorailSystem` is a people mover (`IPeopleMover`, see "Cable
cars"), so trips choose it like any other line, alone or with changes to
buses, trams, trains and cable cars; a journey that uses it reports back at
once with its planned time. Riders are counted on every monorail they ride,
by calendar month; the fare of a journey whose first ride is a monorail is
the city's (`fee:transit_fares`).

**Money.** Each service hour costs the trains' electricity (8 or 5 kWh a
train-kilometre at EUR 0.15), their maintenance (#1374:
`train_maintenance_cents_per_km`, EUR 4.80 a train-kilometre for the four-car
straddle train and 2.40 for the two-car suspended one) and, on a suspended
line, a driver per train (EUR 28 an hour), to `transit:operations`; each train
also costs `train_maintenance_year_cents` a year (EUR 160 000 and 80 000), in the
monthly "Monorails" line with the beam and stations; the beam and stations cost a
yearly EUR 500 (450) a metre and EUR 800 000 (600 000) a station, the
monthly recurring line "Monorails" (`transport.monorails`). `monorail`
lists riders, fares and running costs this month.

**Drawn.** `MonorailView` draws the beams as bands and the trains,
stations and piers with the models the type names (`car_asset`,
`station_asset`, `pier_asset`; core.europe-transit's
`monorail-train-straddle`, `monorail-train-suspended`, `monorail-station`,
`monorail-station-suspended`, `monorail-pier` and
`monorail-pier-suspended`): `cars_per_train` car models one after another,
each on the running surface at its middle, drawn instanced with their
`line_livery` material in the line's colour; the station with its
platforms (7.5 m above its origin) at the cars' floor, 0.75 m over a
straddle beam or 4.5 m under a suspended rail; a pier with the running
surface `beam_height_m` above its foot at the line's (a straddle column
under the beams, a suspended portal over them). Columns, legs, lifts and
the foot of the stairs are carried on down to the ground as boxes. Boxes
stand in while a model loads.

**Click tools** (issue #569): one per monorail type, named as the type is
(#610), with the public transport tools (`PathToolsHud`, `PathTool`):
click the stations in order, Shift-click for a bend, Enter builds; the beam,
stations, trains and price show as the cursor moves (`MonorailEditor.Check`),
and it builds with `AddMonorailLineCommand`. "Take down a monorail" removes
the line clicked. The lines panel lists each monorail as a chip in its
colour ("M1", `UI/Hud/LinesPanel.Monorails.cs`); picked, it shows its
stations, beam, trains, headway and capacity, riders, fares and running
costs, with the colour swatch (`SetMonorailColourCommand`), one train fewer
or more (`SetMonorailTrainsCommand`) and taking it down.

**Not yet.** No crowding
(the trains' places do not limit the riders), curves do not slow the trains,
trains do not run in and out of the depots each morning and evening (they
appear on the line and in the depot), depots have no workers or power of
their own and do not limit repairs, a depot's pivot switch is not offered
(traverser or fan only), no
operators or
concessions, no ruleset part of its own (types and prices are package data,
`core.transport/transport/monorails.toml`;
`TransitModes.RulesetPart` names light rail's), station staff are not jobs
in the employment model, and GTFS `route_type` 12 and OSM
`railway=monorail` are not imported.

## Ferry lines

Ferry lines between piers on the water's edge (issue #215) carry foot
passengers and, on car ferries, cars. Lisbon's Tagus crossings (Transtejo
and Soflusa catamarans, the car ferries to Seixal and Trafaria), the Sado
ferry at Setúbal, Hamburg's HADAG and the Helsingør sound ferries are the
model. Code: `Core/Transit/Ferries.cs` (types, the way over the water, the
line in the transit model and the journey planner, fleet and costs, car
crossings and the vessels' places; tested by `FerryTests`),
`Simulation/Transport/FerryEditor.cs` (checks, opening, closing,
timetables), `FerrySystem.cs` (in service), `FerryComponents.cs`,
`FerrySaveSection.cs`, `Commands/FerryCommands.cs`,
`Presentation/Transport/FerryTool.cs` and `FerryView.cs`, the toolbar
buttons in the public transport menu (`UI/Hud/FerryHud.cs`) and console
`ferry`. Mode `TransitMode.Ferry`, guideway `Guideway.Water`, people mover
kind `PeopleMoverKind.Ferry`; scenarios lock it with the feature
`transport.ferry`; the achievements' `ferry_lines` counts them.

| Type | Id | Carries | Speed | Draught, air draught | At each pier | Price |
| --- | --- | --- | --- | --- | --- | --- |
| Passenger ferry, catamaran | `ferry.passenger` | 450 people (400 seated) | 12 m/s (23 knots) | 1.8 m, 9 m | 90 s coming alongside and away, 3 min berthed | EUR 3 M a pier; EUR 8 M a vessel, paid over its life |
| Car ferry, ro-pax | `ferry.ropax` | 800 people, 120 cars | 9 m/s (17.5 knots) | 4.5 m, 24 m | 3 min, 10 min berthed; cars check in 10 min before | EUR 15 M a pier (linkspan, marshalling lanes); EUR 60 M a vessel |

**Opening a line.** Click the piers in order (two to six, at least 200 m
apart, at most 25 km between two) and press Enter. A pier stands at the
water's edge: dry land and water deep enough for the ferry (its draught
and 0.5 m under the keel) both within 80 m of where it is clicked; one out
in the water, inland, or by water too shallow is refused, as is one on a
building or protected land. The way from pier to pier (`FerryRoute.Plan`)
is the shortest over water deep enough: an A* search with eight
neighbours (never cutting a corner of land) on a 20 m grid round the two
piers (coarser for long crossings, kept under 400 000 cells), widened
twice (three times the margin each time) before it gives up, then pulled
straight wherever the water lets it. The bridge decks over the water are
the shipping lanes' crossings (#214, `WaterwayNetwork.Crossings`, as
`FerryBridge`s with the headroom under each, the most a movable bridge's
gate opens to): one lower than the ferry's air draught and a metre closes
the cells under it and any straight stretch across it, so the way goes
round its end or not at all. A pier clicked within 150 m of a usable berth
of a port (#213, `PortFacilities.NearestBerth`) that handles what the
ferry carries (a ferry terminal's passengers for a catamaran, a linkspan's
vehicles for a car ferry) and is deep enough for it stands at that berth:
it costs nothing more (the terminal was built with the props tool) and
skips the pier's own checks. The preview shows the way, the time end to
end, the vessels the standard timetable needs and the price. The line is
kept as built, each pier with the berth it stands at.

**Timetables and fleet.** A line has a timetable of the transit model
(`Timetable`, saved as a bus line's periods): passenger ferries start at
every 15 minutes in the weekday peaks (7-10, 17-20) and 30 otherwise from 6
to midnight, every 30 minutes on Saturdays and hourly on Sundays from 7;
car ferries every 30 minutes in the peaks and hourly otherwise, 6 to 23.
`SetFerryTimetableCommand` (console `ferry every <number> <peak> <other>`)
changes it. The round is planned as any line's (`ServicePlan`, mode
`Ferry`: at least ten minutes' rest at each end), and the line runs as
many vessels as its busiest headway needs (`FerryService.Vessels`).

**Passengers.** Each line is a two-way line of the journey planner
(`FerryService.GraphLine`), merged with the buses', trams', trains' and the
other people movers' (`IPeopleMover`): its piers are stops (people walk up
to 800 m to them and change within 250 m), each crossing takes its length
at cruise speed, the manoeuvres and the berth at the next pier, and the
wait is half the timetable's headway now (no ferries at night). Mode
choice weighs it like any public transport journey, and the fare is the
transit fare (`FareRules`, flat, by distance or by zone, passes and
concessions alike). Until boats are agents (#214), riders are not carried
vessel by vessel: a journey that uses a ferry reports back at once with
its planned time.

**Cars.** A car ferry offers every pier-to-pier crossing of its line
(`FerryService.CarCrossings`): check in, half the headway, the crossing.
For each car trip `TransitDemandSystem` asks `FerrySystem.QuoteCar` for the
best way by car with a crossing (the drive to a pier on the way and on
from the other, by traffic's road times, the fare at the value of time,
`FerryService.BestCarTrip`); it is the trip's car time and charge when
there is no way by road, or when it beats the road
(`FerryService.BeatsRoad`). A car ferry's decks fill: at most twice its
cars times the departures an hour, both ways, booked hour by hour on the
line (saved), and at a pier standing at a port's linkspan the linkspan's
vehicles an hour (`PortFacilities.Handled`, `Take`: the cars rolled on and
off count in the port's hour). A car trip that takes the ferry is not
driven through traffic yet: it reports back with its planned time.

**Money.** The city pays for the piers when it opens the line
(`construction:transport`) and the running costs every month (budget line
"Ferries", `FerryService.YearCents`): each vessel's fixed costs a year
(EUR 520 000 for a catamaran, 3.5 M for a ro-pax: its price over its life,
surveys, insurance), the piers' upkeep (EUR 150 000, 600 000), and each
round of the timetable, its kilometres (EUR 12, 135 a km: `fuel_cents_per_km`
EUR 6 and 120 for the fuel, `cost_per_km_cents` EUR 6 and 15 for maintenance, as
the asset's `maintenance_eur_per_km`, #1374) and crew hours (EUR 160, 1 400 an hour; the
crossings and the berths, not the rests at the ends, as for buses, trams and
trains: #1698, #1707). Passengers' fares
(of journeys whose first ride is a ferry) and car fares (EUR 10 a car,
driver included) are the city's (`fee:transit_fares`). `ferry` lists the
lines: piers, length, vessels, the headway now, riders, cars and fares this
month and last.

**Vessels as boats** (issue #955, `Core/Transit/FerryBoats.cs`). Each
vessel is a boat of `BoatTraffic` (owner `ferries`, of the boat type
`ferry:<type id>`: the ferry's model, size and cruise speed, gathering way
so that speeding up and slowing down take its manoeuvre time, as the
timetable counts it). It sails the line's own way, pier to pier, out then
back, so it keeps clear of the other boats and gives way like them. The
vessels are spread evenly round the round as before: a vessel leaves a
pier at its time in the timetable, or, when it came in late, once its
berth time is over, so it runs late until a rest at the end of the line
takes the delay up. Lateness shows in the lines panel ("Running 4 min
late", from a minute) and `FerryBoats.LateSeconds`; passengers still plan
with the timetable's headway. A line not running keeps its vessels at the
piers they reach. New lines, and games saved before ferries were boats,
put their vessels where the clock has them. A vessel without a boat (2 000
boats already) is drawn on the clock (`FerryService.VesselAt`, the
catamaran with `core.europe-vehicles/passenger-catamaran`, the car ferry
with the ro-pax); a boat moors at its pier's point, not yet at the berthing
face the clock's vessels use.

**Not yet.** The way is the line's own fine grid, not the network's lanes,
and a ferry does not book the port's berths. A line's own piers are drawn as models of
`core.europe-ports`, `ferry-pier` for a passenger line and
`car-ferry-pier` (a linkspan up to the ro-pax's car deck, marshalling
lanes, a ticket booth and a shelter) for a car ferry, facing the way out
with their landing or apron at the water's edge (found along that way from
where the pier stands; boxes while the model loads); a pier at a port's
berth is that port's terminal or linkspan. Berthed, a vessel lies at its
pier's berthing face (the model's front, as the view draws it, passed to
`FerryService.VesselAt` as `faces`; the pier's point without them): a
catamaran alongside, half its beam (the type's `beam_metres`) and the
fenders' 0.5 m out (`BerthGapMetres`), a car ferry stern-to, its stern
door on the linkspan and its bow out (`FerryService.BerthPose`). It
leaves and comes alongside over half its manoeuvre time at each end of a
crossing, easing between the way over the water and the berth, place and
heading (the shorter turn), so it never jumps;
foot passengers are not counted in a ferry terminal's hour, and a berth
booked by another ship does not keep a ferry out. No crowding aboard for passengers (the car decks fill), no
operators or concessions (the municipality runs them, whatever the
ruleset's `default_operator` for `ferry`), no weather closing the
crossing, pier staff are not jobs in the employment model, and real
ferry lines from GTFS (`route_type` 4) and OSM (`route=ferry`) are
recognised but left out of the import (`RealLines.Supported`), not opened
as ferry lines.

## Rolling roads

A rolling road (#1363) is a freight train that carries whole lorries with their
drivers out of the map and in. It is road traffic on rails, not rail goods: it
uses the code of the car shuttles (next section) and never enters the freight
book. Code: `Core/Freight/RollingRoads.cs` (figures, the lorry's choice),
`RollingRoadLines.cs` (line, train, headway, ramp, lorry park), and the
`*.RollingRoad.cs` parts of `TransportSystem`, `BusService` and
`CarShuttleSystem`. Tests: `RollingRoadTests`, `RollingRoadLinesTests`,
`RollingRoadTrafficTests`.

- **The terminal** is a freight terminal with a lorry ramp
  (`LoadingPlaceKind.RollingRoadRamp`) and a gate; dock doors do not let lorries
  in. The ramp is 30 m at the dead end of a straight loading track, and the tool
  puts it there wherever on the track the pointer is. It is refused at firms'
  sidings, and no track can be built on from the end it stands at. Its own track
  must reach the line (`TerminalModel.RampConnected`); the goods places may be on
  another, which opens or stays closed by itself. A lorry
  waiting area (`FreightStorageKind.LorryPark`) adds a bay for
  each 125 m2. The terminal may work goods too.
- **Figures** (`RollingRoads.Figures`): a check-in booth a gate lane, 200 m of
  queueing lane and 20 m more a bay, a loading lane a ramp. The train is a
  locomotive and as many rolling-road wagons as the tracks with a ramp hold
  together, 500 m at most, one lorry a wagon.
- **Its line** (`TerminalServiceKind.RollingRoad`) runs beside the terminal's
  goods trains to the nearest railway end that its train reaches from the ramp,
  under a number of its own. Goods lines do not change for it, but a terminal
  with both shares its trains between them. The rolling road's trains share
  an hour, but leave no more often than they come back from beyond the map
  (`RollingRoadLines.HeadwaySeconds`).
- **At the terminal** a train stands 45 minutes, or as long as its lorries take
  to drive off and on when that is longer, 10 minutes more for each cut, and
  longer when the terminal is short of staff. Outside its hours nobody
  sets out for it and nobody boards; the lorries queueing wait (a night is under
  a minute of their clock, and trains are an hour apart), and a train that comes
  in is unloaded.
- **Who rides**: rigid and articulated lorries (`RollingRoadLines.MayRide`) with
  a load to or from beyond the map by road, both ways. Vans and motorcycles
  drive, and so does the lorry between a port and a firm. Dangerous goods, in
  tank lorries or not, ride where a ramp and a lorry park both have the
  dangerous goods flag (`TerminalModel.RollingRoadTakesDangerous`); without a
  lorry park they drive, and class 1 always does. On the roads to and from the
  terminal such a lorry keeps out of the tunnels its load may not use.
- **The choice** (`RollingRoads.Best`) comes before the car shuttles': time at
  the value of time, kilometres and the fare by train, against time and
  kilometres by road, beyond the map too. The ride is the way to the map edge
  and half of the train's trip beyond it, both ways
  (`RollingRoadLines.RideSeconds`). A refused quote (full lanes, closed,
  no train) means the lorry drives.
- **The journey** is a car shuttle's (`CarShuttleJourneys.StartRollingRoad`): out,
  the lorry drives to the gate and its load is delivered beyond the map; in, it is
  booked there and drives from the gate to the firm. Each load counts once in its
  shipment. When the line goes, lorries on it are left behind and their loads
  still delivered.
- **Lorries that share a place** (issue #1694). Where the calendar runs faster than
  the trains, one drawn train comes for the many real ones of those days, so one place
  on it takes as many real lorries as there are days in an hour of play
  (`TrafficFreightCarrier.RoadPace`: 7, 30 or 90; at a day an hour each has its own, as
  ever). A lorry looks for one booked before it with the same good from the same sender to
  the same receiver, of the same kind (`CarShuttleJourneys.PlaceToShare`), still driving to
  the terminal or queueing there, and asks for a place of its own only when there is none
  (`CarShuttles.QuoteWith`). Full lanes do not stop it, and only the lorries ahead of
  that place are ahead of it; one whose drive to the terminal is longer than the wait for the
  train does not join. It still weighs the train against the road as one real lorry. Places,
  booths and lanes count drawn lorries. Each real lorry's load stays apart
  (`ShuttleJourney.Loads`) and is delivered once, at its own turn: the lorries of a place
  are loaded and unloaded one after another at the firm's bays, side by side where it
  has several, and beyond the map all at once, as straight by road
  (`CarShuttleJourneys.HandledAfter`). So the first does not wait for the last.
- **On the streets** the drawn lorry stands for those it has when it sets off: one
  on its way to the terminal, all of them on the way from it. Those that join one
  that has set off are added to the lorries not drawn (`RoadSampling`), which the next one
  drawn stands for.
- **On the cards** the terminal's queue and trains count drawn lorries; the real ones and
  the tonnes in all of them are on mouse-over where there are more
  (`RollingRoadFacts.DrawnFor`, `CarShuttleJourneys.Real`). A lorry's own card and the placards
  for dangerous goods have the load of the one drawn (`ShuttleJourney.OwnKg`).
- **Days on the way**: the quote's time and the bays' is what the buyer orders ahead
  for ([ECONOMY.md](ECONOMY.md), "The days on the way").
- **Left behind**, a lorry's loads are delivered at once at a day an hour. At a faster
  pace they take as long as the whole way would by road, since there may be up to 90 lorries of them.
- **Money**: the railway keeps the fare. It only weighs in the choice
  (`rolling_road.fare`, #1581), so no line and no budget gets it. The city pays the
  ramp's, the waiting area's and the gate's upkeep and staff.
- **Visitors' cars** never use it: `BeyondGates` and `TakeBeyond` pass over
  trains without places for cars.
- **Drawn**: each wagon with the lorry on it, and lorries on the waiting area's
  bays as the queue fills it. The ramp lies on the last 30 m of its track, in
  line with it, and the train stands with its last wagon at the ramp's foot
  (#1695); there is no buffer stop. A train comes in locomotive first. Once it
  stands, its locomotive has run round and is at the end away from the ramp
  (`BusService.TurnedAtRamp`, #2069), so the lorries drive straight onto the
  wagons and the train leaves forwards. The strip beside the track is the
  lorries' way to it; lorries are not drawn driving over it.
- **Saves**: in the car shuttles' section and the trains' own.

## Car shuttles

Car shuttles (issue #1197) carry road vehicles on trains between two
road-rail terminals: they queue at one end, drive onto a train, ride and
drive off at the other. The Channel Tunnel's shuttles are the model; the
Alpine car trains, the Sylt shuttle and the old motorail trains work the
same way. Code: `Core/Transit/CarShuttles.cs` (the carriers, terminals,
queues, loading and unloading, quotes and the save; tested by
`CarShuttleTests`), `Simulation/Transport/CarShuttleSystem.cs`,
`CarShuttleSaveSection.cs`, `TransitDemandSystem.Shuttles.cs`,
`CarShuttleJourneys.cs`, `BusService.Shuttles.cs`,
`UI/Inspect/ShuttleTerminalCard.cs`, console `shuttle`.

**The line.** Any two-way rail line whose trains have vehicle carriers is a
car shuttle: wagons whose asset lists `carries_vehicles`
([ASSETS.md](ASSETS.md)), such as `core.vehicles-channel-tunnel`'s. Its first
and far stops are its terminals; stops between are passed with the vehicles
aboard. The train decides what it carries: the passenger shuttle takes cars
and coaches (132 places: a car, a coach and a car on each of its 12
single-deck carriers, eight cars on each of its 12 double-deck ones; a
coach's place takes a car when no coach needs it, a coach never goes on a
double deck), a lorry shuttle one lorry a carrier (28 to 32), so cars and
lorries travel on separate shuttles. A mixed fleet's train carries what its
own wagons do.

**The terminal.** Each end has a check-in (6 booths, 30 seconds a vehicle)
and queueing lanes (2.5 km of lane: a car takes 7 m, a coach 16 m, a lorry
20 m). Vehicles go through check-in in the order they were booked, then wait
in the lanes. While one of the line's trains stands at the platform (not
short of it, not waiting for a bay), the vehicles aboard bound for this end
drive off first, two at a time every 5 seconds, from the front carrier back;
then the vehicles through check-in drive on, two at a time every 8 seconds,
first come first served, each onto the front-most carrier with a place for
it. One that finds no place (a third coach for two coach places) waits for
the next train, and the vehicles behind it still board. The train leaves at
its timetable's time with whoever is aboard. Its carriers' `load-*` parts
show the vehicles really on each carrier.

**Demand.** For each car trip, `TransitDemandSystem` asks the shuttles for
the best way by car with one (`CarShuttles.BestTrip`): the drive to a
terminal on the way (straight lines at most twice the trip and 3 km more),
check-in, the trains that the vehicles already queued fill (each the
headway), half a headway, the run (the line's leg times), half a train
driving off ahead, and the drive on, with the fare at the value of time. It
is the trip's car time and charge when it beats the road (or there is no
road) and beats the car ferry the trip could take. A full queue, a line not
running or a train that does not take cars gives no quote, with its reason.
A trip that takes the shuttle drives to the terminal and is booked there,
and every car it stands for (the sampled trip's weight) pays the fare (EUR 30
a car, 150 a coach, 120 a lorry, people included) to the line
(`BusService.ChargeFare`, the line's operator's terms). Since #1197's
terminals its trip reports back when it arrives (below), not at once.

Lorries share places as on a rolling road where the calendar is fast
(issue #1694, "Rolling roads" above): the same sender and the same receiver.
Each real lorry pays its fare. Cars and coaches do not share.

**A place stands for many vehicles (#1581).** Trains run on the movement
clock and the calendar runs faster, so each train stands for many real ones:
24 at a day an hour, 168 at a week, 720 at a month, 2 160 at a quarter
(`BusService.TimeScale`), and its costs are booked that many times. A place
aboard stands for as many vehicles (`Core/Transit/CarriedVehicles.cs`):

- Cars and lorries come from trips and shipments, which are counted on the
  calendar. Each pays one fare, and one in 24 (168, 720, 2 160) takes a place
  (`CarriedVehicles.Places`; those that do not make up a place yet are kept
  for each end and kind of vehicle). The others drive to the terminal and on
  like it, and in between take the time quoted there: the check-in, the
  queue, the run and driving off (`ShuttleJourney.Count` 0).
- A coach of a line runs on the movement clock itself, so each takes a place
  and pays as many fares as it stands for (`CarriedVehicles.FareCents`).

So a train's fares and its costs stand for the same number of trains at every
pace. The queues, the loads aboard and the totals driven on and off count
places. Trips to and from beyond the map (`TakeBeyond`) still take a place
for every car and pay one fare each.

**Saves and multiplayer.** The queues, the vehicles on each train's carriers,
those that do not make up a place yet, the totals and the lines' fares are saved (`transport.car_shuttles`, [SAVES.md](SAVES.md));
everything follows the lines, the clock and the trips in a fixed order, so
every machine of a multiplayer game does the same. A line no longer running
shuttle trains (removed, given other trains) is closed after 30 seconds and
its vehicles left behind (counted). Undoing the line's removal opens a new
shuttle with empty queues.

**Terminals (#1197).** Vehicles board only at a car-shuttle terminal: the
facility `rail.shuttle.terminal` (Rail, "Car shuttles" in the HUD; model
`core.europe-railways/shuttle-terminal`, from 1930), a rail station with
an 800 m platform whose `shuttle_booths`, `shuttle_lane_metres` and
`shuttle_loading_lanes` (6, 2 500 m, 2) set its check-in, its queueing
lanes and how many vehicles drive on or off at once
(`TransportFacilityType.IsShuttleTerminal`; a type that sets some of them
but not all, or is not a rail station, is refused with its reason). Its
road gate, on the side away from the railway, must face a road. Both ends
of a line must be terminals: a shuttle train between a terminal and an
ordinary station runs empty, and vehicles waiting at an end rebuilt as an
ordinary station are left behind. Terminals are not ordinary stations for
the people on foot (`RailStations.Surface` leaves them out). Clicking
anywhere on a terminal opens its card (`ShuttleTerminalCard`): pictures of
the cars, coaches and lorries queueing, the booths and lanes, and each
train standing or under way with how full it is and which way it goes,
the numbers on mouse-over.

**Driven through traffic (#1197).** Every vehicle that takes a shuttle
drives there and on: a journey (`CarShuttleJourneys`, one ticket each) is
a traffic agent from where it starts to the terminal's road gate, is
booked there with its ticket (check-in, lanes), rides, and when the last
of its vehicles drives off at the other end (`ShuttleRelease`) drives on
from that terminal's gate to where it was going. The ticket follows the
vehicles onto their carrier (`ShuttleRun.Tickets`), so a booking is
released only when its own vehicles are off. A car trip then reports back
with the whole time it took (the people model's car time and charge), not
the quote. Vehicles left behind (a train taken off, the line closed, an
end no longer a terminal) end their journey there: the trip reports as
failed; a lorry's load is still delivered then (it goes the long way, as
an estimate would).

**Lorries and coaches (#1197).** A freight shipment's road load
(`TrafficFreightCarrier`) takes a lorry shuttle when its quote, the fare at
the value of time, beats the road; vans never do. It drives to the
terminal as a lorry, rides, and is unloaded where it was going after the
drive on; the shipment counts it delivered then. A coach line whose way
crosses a shuttle (its stops on either side of a line that takes coaches)
drives its coaches on: the coach leaves its stop for the terminal's gate,
waits there until it is through check-in and carried, and goes on from the
far terminal to its next stop (`BusService.Shuttles.cs`). The coach line's
routing counts the crossing as a leg (`BusService.CoachBridge`). The coach
pays the coach fare to the shuttle's line.

**Beyond the map edge (#1197).** A shuttle line whose far end is beyond the
map (a line out of the map, `OutsideIndex`) needs a terminal only on the
map; the far one is the rules'. While a train is away beyond, what it
carried there has left the map and what waited there comes in on it
(`CarShuttles.CarryBeyond`). Its terminal's road gate is a road gateway for
the outside world: visitors from beyond whose car trip starts or ends at it
come and go by the shuttle
(`OutsideVisitorSystem`, `CarShuttleSystem.TakeBeyond`). Trips across the
map do not take such a line.

**Boarding closes (#1197).** At a terminus the train leaves at its
timetable's time; boarding closes `boarding_closes_seconds` (120) before,
and vehicles through check-in after that wait for the next train.

**Fares (#1414).** Each shuttle line may have its own: a car, a coach and a
lorry, on ordinary days and in the peak season (`Core/Transit/ShuttleFares.cs`).
Its operator sets them with `SetShuttleFaresCommand` (`transport.lines`; a
company someone plays for its own lines, the town otherwise, nobody for a
line the state runs): on the terminal's card, a price with cheaper and dearer
for each kind of vehicle the trains take, the sun marking the peak season, or
console `shuttle fare`. They need no vote. A line without its own charges the
ruleset's, the same all year. A day is in the peak season when leisure travel
there is at least 1.2 times an average day's (`TourismSeason.LeisurePermille`:
the climate, the hemisphere, the school holidays and the festivals), which in
temperate places is usually the summer and Easter school holidays and the
new year. A quote
counts the day's fare at the value of time, so a dearer shuttle loses trips
to the road and the ferry; its times do not depend on the fare. Fares stay
with the line when another operator takes it over; a line closed, or opened
again by undo, starts with the ruleset's.

**Through traffic (#1414).** Besides the people and goods of the map, a
crossing may have traffic from beyond the map to beyond it, as the Channel
has. The ruleset's `crossing` table inside `car_shuttles`
([RULESETS.md](RULESETS.md)) says how many cars, coaches and lorries a year
want to cross, both ways together; without it (every shipped ruleset) there is
none. Code: `Core/Transit/CrossingDemand.cs` (`CrossingDemandTests`),
`CarShuttleSystem.Crossings.cs`.

- **When** (`CrossingSeason`): half go each way. Cars and coaches follow
  leisure travel (the climate, the school holidays, the festivals), Fridays
  to Sundays and the day; lorries the working week and nearly all night, with
  fewer in the summer holiday month and at Christmas. A year's hours add up to
  the ruleset's figure.
- **The choice** (`CrossingDemand.Shares`): by shuttle, by ferry or not at all.
  Each weighs one over the fourth power of its cost, the fare and the time at
  what an hour is worth to that kind of vehicle: at the same cost they share
  evenly, and a way a fifth dearer draws half as many. The shuttle's time is
  the quote's (check-in, the queue, half a headway, the run), plus the wait
  behind the vehicles still driving to the terminal that its trains will not
  have taken by then. So a dear shuttle, or one with too few trains in the
  peak, loses them to the ferry, and a shorter queue wins them back.
- **The ferry** is a fare and a time in the ruleset, dearer in the peak season,
  not ships, and never full. Ferry lines the player opens do not take this
  traffic. Staying at home weighs like a crossing at twice the ferry's cost
  (`stay_home`).
- **On the map**: each place on a train is one vehicle in traffic, standing for
  as many as the train does (#1581). It comes in by the road out of the map
  nearest the terminal (nearer to it than to the other one), drives to the
  terminal, checks in, crosses and drives on to the other side's edge
  (`ShuttleRider.Crossing`). Without such a road it is first and last seen at the
  terminal. At the check-in every vehicle it stands for pays the fare of the day;
  one that finds the lanes full is turned away and takes the ferry.
- **Which lines**: those between two terminals (or one and beyond the map)
  whose ends lie within 5 km of the first such line's. A map has one crossing;
  a passenger and a lorry shuttle side by side both serve it, each vehicle
  taking the cheapest line that carries its kind.

The terminal's card shows a bar for each kind of vehicle, how much of what
crossed this month went by shuttle, with the numbers on mouse-over; console
`shuttle` lists them. Saved in `transport.crossings`, with the record below. A scenario
can stop the ferry for a strike or a storm on dates it names
(`ferry_stoppages`, [RULESETS.md](RULESETS.md) "A scenario's own rules, towns and
events"; `CrossingDemand.FerryStopped`, saved with the crossing).

**The record (#1414).** The shuttles keep a year's figures, month by month
(`Core/Transit/ShuttleRecords.cs`, `ShuttleRecordsTests`,
`CarShuttleSystem.Records.cs`), all of the map's shuttles together:

- **Vehicles**: every real car, coach and lorry that took a shuttle, the
  through traffic's when it checks in.
- **Trains on time**: a train is due out of its terminal a headway after the
  one before it, the longer of the headway then and now, and is on time up to
  three minutes after. One that leaves headways late counts the trains missing
  in between as due and not on time. Hours without service, a line that cannot
  run and the first train after either do not count.
- **The wait** from the check-in to driving on, on average.
- **The through traffic** by shuttle, by ferry and turned away.

They are on the terminal's card and in console `shuttle`, in the statistics
that rulesets and scenarios read (`shuttle_cars` and the others in
[RULESETS.md](RULESETS.md)), and in the advice to the company that runs a
shuttle: late trains, long queues, traffic lost to the ferry, and a busier
month coming ([ADVISORS.md](ADVISORS.md)). Cars to and from
beyond the map (`TakeBeyond`) count one for each car of the trip, as they pay.

**Private railway companies (#1414).** An operator of kind `commercial`
([RULESETS.md](RULESETS.md)) is a company on its own account: it runs
main-line trains because they pay, not under a contract. It keeps the fares
and pays crews, energy, track access and its fleet out of its own books
([ECONOMY.md](ECONOMY.md#company-accounts)); the town neither pays nor
earns. No town contracted its lines, so their stops, shape and closing are
its own, unlike a concession's, and while someone plays it the town cannot
hand them to another operator. It can be given a line only where an
organisation of the governance file owns the operator, and only a commuter,
intercity or high-speed line. No shipped ruleset has one; a scenario or a mod
adds it.

It may also own car-shuttle terminals and main-line railway tunnels
(`Simulation/Transport/InfrastructureOwners.cs`): an `InfrastructureOwner`
on the facility, or on each segment of the tunnel, holds the operator's id
(as `BusLine.Operator` does; without it, the thing is whoever's the rules
say). `SetInfrastructureOwnerCommand` hands one over or back, a tunnel whole:
the town decides for a terminal (`transport.facilities`), the state for a
tunnel of its railways (`state.rail`). On the thing's card, a button for each
company; console `shuttle own`. From then on its upkeep is the company's, a
twelfth of the year's each month, and no longer the town's. While someone
plays the company nobody takes it back, the company included, and the town
does not pull the terminal down. A company's tunnel is not rebuilt or pulled
down by anyone until it is handed back. When the company goes insolvent both
go back to whoever the rules say, with its lines to the town's company.
Another kind of terminal is allowed in `InfrastructureOwners.CanBeOwned`.
Works in its tunnel are ordered by its own offices with `company.tunnels`
and paid out of its books; the town and the state are refused ("Works in a
company's tunnel" in [TUNNELS.md](TUNNELS.md)).
A company's trains pay no track access in its own tunnel. Other operators'
trains pay it there as on any main line, and the tunnel's company gets it
([ECONOMY.md](ECONOMY.md#company-accounts)).

**Ruleset (#1197).** The `[car_shuttles]` table of a ruleset
([RULESETS.md](RULESETS.md)) sets `check_in_seconds`, `drive_on_seconds`,
`drive_off_seconds`, `boarding_closes_seconds` and the fares `car_fare`,
`coach_fare`, `lorry_fare` (euros a vehicle). The terminal's booths, lanes and loading
lanes are its facility type's.

**Not yet.** A train's dwell does not wait for its loading (it leaves on
time, boarding closing before); the terminal's ramps and lanes are drawn
on its model but the vehicles queueing are not shown in them (the card
counts them); vehicles from beyond the map are not drawn on the train.

## Real lines from GTFS and OpenStreetMap

On a map of a real place the city's real lines and stops can be opened
(issue #186): from GTFS feeds the player adds to the map's `gtfs` folder
(any `*.zip`, read in name order), and from the OpenStreetMap route
relations that `RealMapBuilder` downloads with the streets (one Overpass
query for the map's rectangle: the `type=route` relations of bus,
trolleybus, coach, tram, light rail, subway, train and ferry, their
`route_master`s, their member nodes and, since #1320, the platforms drawn as lines and areas; cached in `Cache/osm/transit2_*.osm`
and stored as `transit.osm` in the map's folder). A line in both keeps the
feed's (same mode and number); the rest come from OSM.

Reading is pure (`Core/Transit/GtfsFeed.cs`, `OsmTransitRoutes.cs`,
`RealLines.cs`, tested in .NET with small fixtures, no network):

- **GTFS.** `stops`, `routes`, `trips`, `stop_times` and `shapes` (CSV with
  quoted fields; the files may sit in a folder inside the zip). A route
  becomes one line: the stops of its most common trip in its busier
  direction (`direction_id`); a loop when that trip ends where it began;
  trains call at a `parent_station` once whatever the platform. Its number
  is `route_short_name` (else the long name), its colour `route_color`,
  its mode from `route_type`, basic or extended (`RealLines.ModeOfGtfs`,
  the systems' `gtfs_route_types`: 0 tram, 1 metro, 2 commuter rail, 3
  bus, 11 trolleybus, 101 high-speed, 102-105 intercity, 2xx coach, 4xx
  metro or light rail...). Headways come
  from the route's busiest `service_id`: departures in its direction from
  7:00 to 9:00 give the peak, from 10:00 to 16:00 the off-peak (1 to 240
  minutes). The shape's length is kept (`PathMetres`).
- **OpenStreetMap.** Each route relation of a known `route` (the systems'
  `osm_routes`, with `service` and `highspeed` telling trains apart) gives a line: the member
  nodes with a stop role in order, else its platforms (the middle of one drawn as a line or an area), else (old-style
  routes) member nodes tagged as stops; `ref`, `name`, `colour` and
  `interval` from the route or its master; a loop when it is a
  `roundtrip` or ends where it began. OSM draws one relation per
  direction: the one with the most stops is kept.

`RealLines.Plan` fits the lines to the map: stops projected as the
streets are, each line keeping its longest run of stops on the map; each
stop snapped to the nearest road (tram stops to tram track, stations to
railway track) or left out when there is none within 60 m (150 m for
track); stops of one line closer than 40 m are one; stops of different
lines within 30 m (stations 250 m) are one, except that a bus line never
takes a tram's stop (#1271, below); lines of modes with no depot
(ferries, cable cars), lines with fewer than two stops left and repeats
are left out. Each starts with the vehicles its peak headway needs (the
mode's usual headway when unknown) over the round at the mode's average
speed, at most 20.

`ImportTransitLinesCommand` then places them as the scenario editor does
(no cost, no vote): a stop reuses the stop or station already there, else a
bus stop (tram stop) or rail station is placed beside the road or track; the
line runs from the nearest depot of its kind with room that reaches it, else from a new
one placed near its first or last stop (#1272, below); it opens as its own kind
(`AddLine`'s `kind`, else whatever its depot runs), then takes its shape,
colour and headways. A new game that imports the existing city runs it last,
ten lines a batch (see [MAPS.md](MAPS.md)); `transit import` in the console
runs it on any real-place map and posts what it did. Nothing new is saved:
the stops, depots and lines are ordinary ones.

**Bus stops on streets with tram track (#1271).** A tram's stop is snapped
beside its track, where the stop tool may make it an island, a cape or a
central platform, at which buses do not call: importing central Lisbon
refused 13 Carris bus lines for that. So a bus's stop on a street with tram
track is snapped to the pavement on the side the real stop is (straight out
from the street's centre line to 1 m beyond its kerb), never shares a
tram's own stop in planning, and when the nearest stop already placed is
one buses do not call at, the nearest they do (else a new one on the
pavement) is used. A stop the source gives to both a bus line and a tram
line (the same stop id: an OSM node with `bus=yes` and `tram=yes` in both
routes, a GTFS `stop_id` on both) is snapped as the bus's, to the pavement:
a kerbside stop where both call (`RealLines.Plan`, tested in
`RealLinesTests`).

**The side a stop is on (#1288).** An OSM `stop_position` is a point of the
street's centre line and has no side. `RealStopSides.Side` takes it from the
route's nearest platform member (within 40 m; one drawn as a line or an area counts where it is nearest the stop, #1320),
else from the stop itself when it is over 1 m off the centre line, else from the
way the line runs past it (`TravelAt`: between the stops before and after) and
its road's traffic side: the right-hand kerb in right-hand traffic, the left-hand
one in left-hand traffic. On a one-way street the street's own way counts, not the
line's. A tram's stop on the centre line goes to the pavement too, unless its
tracks have a platform's width between them.

**Lines that could not run (#1272).** In the 800 m round Rua Vítor Cordon, Lisbon,
three tram lines and five bus lines were refused. What holds now, on any map:

- A real stop is placed whether or not the map draws a pavement to it (a bus
  station's service road, a country road): rule 2 of the stop rules is waived for
  the import, never the ban on stopping.
- A depot must reach the line. Depots are tried the nearest with room first; one
  on track that does not join the line's is passed over (`RealLineFit.DepotOrder`),
  and a new one is tried every 16 m along the streets or track nearest the line's
  ends, both sides, then in the catalogue's smaller sizes.
- A line something cuts (the map's edge, a street not joined) runs on its longest
  part (`RealLineFit.Open`), and the log says which stops.
- The lines wait until the traffic follows the imported streets: the first ten
  were opened before, unchecked, and could be lines no vehicle could run.
- A tram corner is measured as the track is laid there (`TramCurves.LaidRadius`,
  the widest arc the mapped streets leave room for), not by the tight curve a
  short piece of street is drawn with: 10 m trams were banned from corners they
  turn every day.
- Track that came with a city import is climbed whatever its slope
  (`Traction.ClimbsTrack`): trams do run there, and surface heights are coarse.
  Only that track (#1319): each strip knows whether the import laid it
  (`LaneSpec.Mapped`, saved by core.roads since version 11), and track the player
  adds to an imported street, or copies from one, keeps the limit like any other.
  In older saves all track of imported streets counts as imported.
- A street shorter than its two junctions keeps its lanes joined, and one whose
  tram way cuts the corner at its end keeps its track.

**Lines on track of their own, and lines left out (#1327).** Paris T5 and T6 were
left out without a word: their track is off the street, was laid as a light railway,
and a tram stop stands only beside tram track. Tram ways off the street are now
tram track (ROADS.md, "Tram tracks"), so such lines, guided or not, open as those in streets do. Also:

- A tram's stop goes to the nearest tram track within 60 m, also where a street without
  any runs nearer to it.
- A stop belongs to the road or track it was put beside, also where another road, drawn over the track's edge, has its
  middle nearer to the stop (Paris T6). An imported tram's stop is put beside tram track even there.
- Trams may run against a one-way street, as 15E and 25E do at Praça do Comércio, Lisbon. The street then gets a track
  against the traffic, with or without one along with it, as the one-way tram ways along it say.
- A map may call a line a tram and its track light rail, or the other way round. Such a line
  opens as whichever of the two has track at more of its stops (`RealLines.FitMode`).
- Every line with two stops or more on the map that does not open is named with its
  reason in the notice (the city import's and `transit import`'s, at most twelve names a reason), in the log and in the
  network audit's summary: no tram track, railway or street near its stops, a kind of line the game does not run, or
  what the line tool says. Lines really outside the map are not named, nor repeats of one.

**Stops no line uses (#1318).** When its lines are in, an import takes away the stops and stations it placed that no
line calls at: a refused line's, and those outside the part a shortened line runs. Stops that were there before stay.

**Tram track that leaves the map (#1323).** A real line's two tracks are often two one-way tracks, and where the map
cuts them nothing could come back: such a line was shortened. Where a one-way tram track leads out within 40 m of the
map's edge and another of the same gauge leads in within 60 m of it, the two are joined by a turning loop beyond the
edge (`TramEdgeLinks`, the lane `Lane.EdgeLoop`), as if the line had its loop out there. It is there for imported track
and a player's alike, only in the traffic: nothing is built, drawn or paid for, and no stop or depot is found on it. Double track
and tracks joined on the map have a way back of their own; trams on single track worked both ways change ends at a
stop. A line with no room for a depot near its first or last stop now gets one beside any other of its stops. Not yet:
a depot beyond the map, for a line with no room for one anywhere.

**A real line's own stops each way (#1321).** OpenStreetMap has a route relation for each direction. The second one of a
line is no longer dropped as a repeat: where it starts nearer the first's end than its start, and the other way round, its
stops are the line's way back (`RealLine.Back`). They are snapped and placed like the others, but neither way takes a stop that is
nearer one of the other way's, so two stops facing each other 12 m apart stay two; a platform between the
tracks serves both. The line is given them last (`TransportEditor.SetLineReturnStops`); a shortened line gets those beside the part
that runs. Where a source gives one direction (GTFS, for now), or the stops cannot be placed, the line finds the stops across the
street as a player's does.

A tram does not yet call at a station on light-rail (railway) track: a tram line partly on such track
runs over it and calls only at its stops beside tram track.

**Not yet.** A line keeps the game's number, not its real `ref` (lines have
no label of their own yet); a GTFS line's way back is the stops found across the
street, not the feed's own; GTFS calendars are not read
(the busiest service stands for a weekday), nor frequencies.txt, nor
weekend timetables; one representative pattern per route (branches and
short workings are dropped); stops keep no names; GTFS shapes and OSM ways
are not used to route the line, which takes the game's shortest path
between stops; ferries and cable cars are left out.

## Next

- Transit systems as data (#434, M12): the services of #421 to #425 and #428
  already are content (mobility, tankers and helicopters catalogues, stop and
  vehicle fields, policies), but mode choice still has one `TripMode` and one
  `TripOptions` block per on-demand kind, and `ModeSplit` one counter each;
  #434 should move those to a table of modes read from the catalogue, along
  with the `TransitMode` switches.
- Trolleybus wires: choosing which turns at a junction are wired (today
  every way between wired streets is), the time a trolleybus stands to put
  its poles up at a pole funnel, and masts or span wires holding the
  junction wires. Island stops and turning loops drawn as such (the
  platform, and the loop's track round the block, are not modelled yet:
  the stop stands on the road and the loop turns inside the junction);
  the player choosing a terminus layout, and crossovers only where track
  has been laid for them.
- Car trips through traffic instead of the stand-in. (Vehicles on their
  rounds, riders aboard and people waiting are saved: `transport.runs`.)
- Kerbside loading at the seller's end standing in the lane too; vehicles
  squeezing past a standing van by the oncoming lane on a street of one lane
  each way (today they wait, or change lanes where there is another the same
  way); a lorry that misses its delivery window going round the block or
  parking up nearby as a vehicle (today it waits off the network);
  delivery windows by zone kind or by street, and for vans.
- Coaches (#185): riders to and from the far town as people of their own
  (#212; today summed groups, "Lines beyond the map"), a coach line leaving by one edge and coming in
  by another or calling at towns on the way, and a terminal model of its
  own with a coach park, waiting hall and staff (today the bus
  interchange's canopy stands in, with no jobs).
- Rail, metro and ferries: the same lines, rounds, timetables, operators and
  riders, on their own guideways; stations with platforms as stop keys.
  Ferry lines (#215, "Ferry lines") run as people movers until boats are
  agents (#214) and piers are the ports' facilities (#213).
