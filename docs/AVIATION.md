# Aviation

Airports, and what flies from them. This page starts with the airports
themselves (issue #219), the base that flights and planes (#220), heliports
(#221), balloons and airships (#222), air routes (#223) and the height-limit
cones (#119) build on.

## Airports (issue #219)

An airport is one runway of the length and heading the player chooses, with
everything else laid out on one side of it. Code: `Core/Air/Airports.cs`
(types, airliners, capacity, cost), `Core/Air/AirportRunway.cs` (the runway's
geometry), `Core/Air/AirportLayout.cs` (where everything stands),
`Core/Air/AirportBook.cs` (the built airports and their save), all plain C#
tested in .NET by `AirportTests`; `Simulation/Transport/AirportSystem.cs`
(placing, removing, upkeep, reporting, the save section),
`Commands/AirportCommands.cs`, `Presentation/Transport/AirportView.cs`, console
`airport` (see [COMMANDS.md](COMMANDS.md)). The models are core.europe-airports
(`Tools/assets/europe_airports.py`); the airliners core.europe-vehicles.
The same pack has the airship mooring mast and hangar of the pleasure-flight
sites (see [TRANSIT.md](TRANSIT.md) "Balloons and airships").

### Types

| Id | Terminal | Stands | Runway (default) | Taxiway from runway | Strip half width | Runway movements/h | Terminal pax/h | Cost |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `airport.regional` | `terminal-small` | 4, walk-out, 45 m apart | 1 320 to 2 700 m (1 800) | 149 m | 75 m (code 3, non-precision) | 20 | 400 | €42 M + €5 500/m of runway |
| `airport.international` | `terminal-large` | 6 with jet bridges 40 m apart + 4 remote | 2 100 to 4 020 m (3 000) | 199 m | 140 m (code 4, precision approach) | 36 | 1 800 | €260 M + €7 500/m |

Runways come in whole 60 m pieces (`Airports.ClampRunway`), 45 m wide. The
international airport also has a hangar. Upkeep is 2.5 % of the price a year,
on the budget as the recurring cost `transport.airports` (the transport
department). Jobs are listed on the type (260 and 2 400) but not yet given to
the economy.

### The airliners

| Class | Model | Seats | Take-off run (sea level) | Turnaround |
| --- | --- | --- | --- | --- |
| `Turboprop` | `regional-turboprop` | 70 | 1 300 m | 30 min |
| `NarrowBody` | `narrow-body-airliner` | 180 | 2 100 m | 45 min |

Models and data for what is to come (#1425): `core.europe-vehicles` also has a code E
`wide-body-airliner` (350 seats, 64.8 m span, 18.5 m tail) and `air-freighter` (the same airframe, about
100 t), and a `floatplane`; every aircraft carries its airport data in a `[vehicle_aircraft]` table (code
letter, main gear span band, tail height, approach speed, wake category, length and width, doors, holds, fuel
per km; helicopters `d_m`, `rd_m` and the performance class; seaplanes `tod50_water_m`, `min_depth_m` and
`amphibian`), with the key names and units in [ASSETS.md](ASSETS.md) "Aircraft data". The apron's vehicles are
`core.vehicles-airport`; navigation aids, the tower tiers, fuel parts, the cargo shed and the piers are in
`core.europe-airports` ([ASSETS.md](ASSETS.md) "The base game's airport vehicles").

A take-off needs 7 % more runway per 300 m of elevation
(`Airports.RequiredRunM`). The largest airliner whose run fits (and the type
is built for) decides an airport's flights (`Airports.LargestAircraft`): a
regional airport with 1 800 m takes turboprops, from 2 100 m narrow-bodies too.

### Capacity

`Airports.Capacity(type, runway, elevation)`: each part gives passengers an
hour, and the least of the three is the airport's (`AirportCapacity.Limit`
says which):

- the runway: its movements an hour times a flight's passengers (the largest
  airliner's seats, 80 % full);
- the stands: each turnaround is an arrival and a departure, so
  stands × 120 / turnaround minutes movements an hour, times the same;
- the terminal: its busy-hour passengers.

A day is 12 busy hours, a year 3 300 (the planners' peak-hour factor for
airports of one to ten million passengers). A default regional airport:
400 an hour (terminal), about 1.3 million a year; an international one at
3 000 m: 1 800 an hour (terminal), about 5.9 million a year, 13 movements an
hour.

### Placing

`PlaceAirportCommand(type, centre, heading, length, side)` (permission
`transport.facilities`; `RemoveAirportCommand(point)`, `transport.remove`):
the runway's middle, its heading (degrees clockwise from north, from end A
to end B), its length, and the side of the runway the terminal stands on
(+1 right of the heading, -1 left). Refused:

- outside the map, on water or protected land anywhere on its ground;
- where the ground along the runway climbs more than 1 % end to end or
  stands more than 4 m off the straight grade between its ends (it is graded
  when built; level it with the terrain tools first);
- over roads or railways, buildings' plots, utility facilities, transport
  facilities or another airport's ground;
- without a road within 80 m of the terminal's forecourt (the side away from
  the runway);
- when the city cannot afford it.

### Layout

`AirportLayout` works everything out from the type, the runway and the side,
so none of it is saved. In its frame ("along" from the runway's middle towards
end B, "across" from the centre line towards the terminal): the runway
pieces with a threshold at each end (its bar facing out); the parallel
taxiway at the type's separation; a link taxiway at each end (`LinkAlongA`,
`LinkAlongB`); the stands in a row just beyond the taxiway, nose in towards
the terminal (`Stands`: middle, stop bar, where they join the taxiway,
contact or remote); the terminal behind them, its airside to the runway
(`Terminal`, `Forecourt`); jet bridges at the contact stands of the large
terminal; the control tower and the fire station at the ends of the apron; the
hangar beyond the tower; a windsock across from end A's touchdown zone.
`Area` is the ground it takes (the runway strip either side, 60 m clear
beyond each end, out to the terminal's forecourt). `TaxiRoute(stand, end)` is
the way from a stand out to the parallel taxiway, along it and across the
link onto the runway's centre line at an end.

### For the other air systems

- **Where they are**: `AirportSystem.Of(world).Book` (`AirportBook`): the
  airports in number order (`Airport`: `Number`, `Type`, `Runway`, `Side`,
  `Layout`, `Capacity`); `Revision` changes on every change; `FindAt(x, z)`.
- **Flights (#220)**: `AirportBook` is an `IAirfieldSource`;
  `Airport.ToAirfield()` gives the runway end A to end B, the stands (nose
  at the stop bar, towards the terminal), the parallel taxiway between the
  link taxiways and `MovementsPerHour` from the capacity. Airfield ids are the
  airports' numbers, never reused.
- **Air routes (#223)**: `AirportSystem` sets the traffic's
  `ExternalConnections.Sites` to a `CitySeaAirSites`, which reports the
  airports (`Airport.ToSite()`: the terminal, one runway, its length, a day's
  passengers) and passes the ports on from `CitySeaAirSites.Ports` (any
  `ISeaAirSites` set there before is kept as the ports).
- **Height limits (#119)**: each airport's runway is set on the map's
  `HeightLimits` (`SetAirport(number, kind, elevation, ends)`; regional
  airports as `AerodromeClass.Regional`, international ones as
  `International`) and lifted when it closes.

### Money, staff and construction (issue #570)

- **Construction.** An airport opens `construction_days` after it is
  ordered (540 by default; `Airport.OpensDay`, a calendar day number). Until
  then it has no flights, no air routes, no staff and no upkeep, though its
  height limits already apply. `AirportBook.Advance(day)` (the airport and
  flight systems call it each tick) changes `Revision` when one opens. The
  scenario editor's airports, and every airport of an older save, are open
  at once.
- **Drawn as a site** (`AirportView`, `Core/Air/AirportWorks.cs`): until it
  opens, a fence 40 m outside the layout, square to the runway; for the
  first 40 % of the works a strip of bare earth along the runway with
  excavators, mixer lorries and site cabins; then the paved runway,
  taxiways and stands, with a mobile crane, cabins and materials where each
  building rises (core.europe-construction's kit). It follows the opening
  day and the calendar; nothing is saved.
- **Staff.** An open airport's `jobs` are posts on the labour market, split
  by `Airports.StaffSkillsMilli` (30 % basic, 45 % skilled, 20 %
  professional, 5 % expert), at its terminal, with post ids
  `AirportCharges.PostIdBase` (2^27) plus its number. The services system
  hands them to the economy with the service buildings' posts
  (`ServiceMonthSystem.PostStaff`).
- **Costs.** The recurring cost `transport.airports` is each open airport's
  upkeep (`upkeep_bp_per_year` of its price) plus its staff's wages
  (`AirportCharges.MonthlyCents`), paid from the transport budget.
- **Income.** Each landing at one of the city's airports
  (`AirTraffic.Landed`, `AirportCharges.Book`) pays the landing fee
  (`landing_fee_cents_per_seat`, 2.50 € a seat) and the passenger charge for
  those leaving on it after its turnaround (`passenger_charge_cents`,
  12 € each, at the 80 % load factor): the budget lines
  `tariff:airport_landing` and `tariff:airport_passengers`. A plane's seats
  are those of the airliner nearest its length (`Airports.AircraftOfLength`).

### Saved

`transport.airports` (`AirportSaveSection`, version 2, Order 164): the next
number, then each airport's number, type, runway (middle, heading, length,
width, the heights of both ends), side, price, the tick it was ordered and
(version 2) the day it opens (`AirportBook.Write`). Version 1 has no opening
day: those airports are open. A save without it has no airports.

### Not yet

Click tools (issue #569): "Regional airport" and "International airport"
with the public transport tools (`PathToolsHud`, `PathTool`): click the
runway's two ends, which give its length and heading; the runway, stands and
price show before the second click (`AirportEditor.Check`), the terminal goes
on the side the submenu's row says (right by default, left when lit) and it
builds with `PlaceAirportCommand`, as the console does; "Close an airport"
closes the one clicked (`RemoveAirportCommand`);
an airport under construction is drawn finished (the view has no building
site yet); the ground is not levelled under the runway
(it must already be nearly flat, and the pieces are drawn on the straight
grade); roads and buildings placed later are not kept off the airport's
ground; one runway each (no crosswind or parallel runways); no state or
concession ownership (the municipality builds and pays).

## Flights (issue #220)

Planes fly in from the map's edge, land, taxi to a stand, turn round, push
back, taxi out, wait their turn, take off and climb out to an air route,
one agent each, at their true speed on the movement clock. Code:
`Core/Air/FlightPaths.cs` (the path and the flying agent),
`Core/Air/AirTraffic.cs` (runways, stands and airports as the flights see
them, plane types, the geometry of every leg in `FlightPlans`, and the
traffic itself in `AirTraffic`; all plain C#, tested by `FlightsTests`),
`Core/Air/Holding.cs` and `GoAround.cs` (holding stacks and go-arounds,
issue #955, tested by `ArrivalHoldingTests`),
`Simulation/Transport/AirTrafficSystem.cs` (`AirTrafficSession` and the
system that flies them every tick), `AirTrafficSaveSection.cs`,
`Presentation/Transport/AircraftView.cs` (the models, nose up as they
rotate and climb, banked in turns) and console `flights` (see
[COMMANDS.md](COMMANDS.md)).

**Airports.** The flights read their airports through `IAirfieldSource`:
by default the city's airports (`AirportSystem`'s `AirportBook`, #219, each
`Airport.ToAirfield()`: its runway, its stands at the stop bars with the
nose towards the terminal, the parallel taxiway and the movements an hour
its capacity allows); `AirTrafficSession.Source` replaces them (a mod, a
test). An `Airfield` has an id that must stay the same across saves, one or
more `Runway`s (two ends, the elevation, the width), `Stand`s (where the
nose stops, its heading, optionally the widest wingspan it takes; a plane
parks with its middle half its length behind), an optional taxiway line,
the bearings of its air routes (#223; none: straight out along the runway),
its movements an hour (0: what the economy's `AirLinkCapacity` gives its
runways in a day, over 16 flying hours) and the planes it takes (empty: any
whose runs fit). The city's airports take the airliners their type and
runway are built for (`Airports.LargestAircraft` and the smaller ones), so
a regional airport under 2 100 m sees only turboprops.

**Planes.** Every vehicle asset with mode `air`, role `aircraft` and a top
speed of at least 300 km/h, offered on the day (`AircraftType.FromCatalog`):
the narrow-body airliner and the regional turboprop of
`core.europe-vehicles`; the helicopter and the balloon are not planes. From
the asset: wingspan (its width), length, top speed, take-off acceleration,
braking, noise and turnaround (`loading_min`, 30 minutes if not given).
Speeds follow from the top speed: lift-off at a third of it (40 to 85 m/s;
an airliner's 145 knots), the approach at 95 % of that, the climb at 62 %,
at most 250 knots. A plane only uses a runway long enough for its take-off
run (lift-off speed² / 2 acceleration, after 60 m of lining up) and its
landing (300 m to the aiming point, then braking to taxiing speed), with
100 m to spare: about 1.6 km for the airliner, under 1 km for the
turboprop.

**A visit**, phase by phase (`FlightPhase`), each leg a `FlightPath` built
from the airport, runway, direction, stand, air route and type, so only the
phase, the place and speed on it and the time left parked are saved:

| Phase | Path | Speed |
| --- | --- | --- |
| Stack | waits in a racetrack beyond the map's edge on its air route (below) | climb speed |
| Approach | from the holding fix on the air route, 2.7 km beyond the map's edge, at most 1 500 m above the runway, descending at 5 % (swinging out 3 km to the side when the route comes from ahead or abeam) to the final approach fix 6 km out, then straight down the 3° glide slope to the aiming point 300 m in | climb speed slowing to the approach speed |
| Landing | the landing run, braking to taxiing speed | braking |
| TaxiIn | off the runway to the apron's side (waiting there, clear of the runway, until the way to its stand is free), along the taxiway, lined up with the stand 40 m out | 10 m/s |
| AtStand | parked for the turnaround | |
| Pushback | tail first off the stand, the tail swung away from the way it will taxi, once its way to the holding point is free | 1.5 m/s |
| TaxiOut | along the taxiway, into the holding bay at its far end and along it, waiting in line, to the holding point 60 m beside the runway's end | 10 m/s |
| Holding | waits until the runway is clear (no plane on it, turning off it or crossing it), 60 s after the last take-off, and no arrival is within 75 s of touching down | |
| LineUp | onto the runway and lined up on the centre line | 5 m/s |
| TakeOffRoll | the take-off run to lift-off | the type's acceleration |
| Climb | straight ahead 2.5 km at 8 %, then a turn (through a point 3 km to the side when the route lies behind) onto the air route, up to 1 500 m, gone 1.5 km beyond the map's edge | climb speed |
| GoAround | from where it went around, straight ahead over the runway and 2.5 km beyond at 8 %, then a turn back out along its air route to its stack, joined at 1 500 m | climb speed |

**On the ground** (issue #955, `Core/Air/TaxiBlocks.cs`, tested by
`TaxiBlocksTests`), planes keep clear of each other as trains do, by
blocks: the taxiway in lengths of about 100 m, each stand's lead-in, and
for each runway the runway itself, its exit, its holding point and the
places of its holding bay. A plane claims every block it passes within
half its size and 20 m, and moves only on blocks it holds; it lets each go
once its tail is clear. It claims its whole way at once, from where it
waits to the next place it can wait: from its stand, the pushback, the
taxiway and the last place of the holding bay; from the runway exit, the
way to its stand. So a plane waits to push back while another taxies
behind its stand or while the bay is full, and two planes facing each
other on the taxiway never meet: the second waits at its stand, or at the
runway exit clear of the runway, until the first has passed. A plane
waiting never holds a taxiway block, so the planes holding them are all
moving and none waits on another for good. Landed planes waiting at the
exit go first; planes ready to push back go in turn by number.

**The holding bay.** Behind each runway's holding point, beside the
runway and parallel to it, departures wait in a line: up to four places,
each as long as the longest plane the airport takes on that runway and
20 m. Planes turn into the bay at its far end, past where they let go of
the taxiway, and move up a place as the one ahead comes free, so they
line up first come, first served. There are as many places as fit short
of the nearest runway exit and a plane's reach clear of the taxiway, the
stands and the other runways; an airport with no room has no bay, and
one departure at a time taxis to its holding point. Planes in the bay
hold only their places, never the taxiway, the runway or its exit, so a
departure held there (for the runway, or for a slot in another
airport's airspace) never stops an arrival turning off or taxiing in. A
taxi
route across a runway claims it too, and crosses only when no plane is on
it and no arrival is within 75 s of touching down. A departure lines up
only when the runway is clear of planes turning off or crossing it. The
runway as shared ground (`AirTraffic.RunwayBlockOf`, a `RunwayBlock`) says
whether it is clear and when it will be (`IsFree`, `FreeAt`: when the
planes lining up, rolling, landing, turning off or crossing it are off it;
never, while a landed plane waits on it for a taken exit). Nothing of this
is saved: who holds what is worked out again each step from the planes'
phase and place.

Turns in the air are rounded at 1.2 km radius, on the ground at 30 m
(`FlightPath.Rounded`). The runway takes one plane at a time (lining up,
rolling or landing); arrivals are sequenced to touch down at least 120 s
apart (each is let onto its approach only when its time to touchdown,
`AirTraffic.ApproachSeconds`, keeps that gap after the one before, so
longer and shorter routes do not bunch at the runway). Each
airport's arrivals come half its movements an hour apart on average (60 to
140 % of the gap, by chance), each to a free stand that takes a plane that
uses the runway (the longest one), the plane picked among those by chance;
with every stand taken it looks again a minute later. A new airport starts
with planes on every other stand, part way through their turnaround. A
runway is used into the wind: when it is idle (no plane on its way to it,
on it or climbing away) and the hour's mean wind blows more than 2.5 m/s
from behind, it is turned round. Departures leave by, and arrivals come in
from, one of the airport's air routes, by chance.

**Holding stacks** (issue #955). When an arrival's touchdown would come
less than 120 s after the one before, or planes already wait, it does not
fly straight in: it waits in a holding stack off the map's edge along the
air route it comes in by. The stack's fix is 1.2 km (a turn's radius)
beyond where the route crosses the edge, 1.5 km out; the racetrack starts
there heading in, turns right, flies 3 km out, turns right and flies 3 km
back to the fix, all beyond the edge. Its levels are 300 m apart from the
route's 1 500 m above the runway upwards; a stack holds at most six. The
lowest plane leaves first, when it passes the fix and its touchdown keeps
the 120 s; the planes above then step down a level at 8 m/s. Across the
stacks of one runway, the lowest waiting plane that came first leaves
first. With its stack full, a new arrival comes a minute later instead.
Waiting planes keep their stand, and they are drawn where they fly, so the
camera sees them when it looks out past the edge.

**Go-arounds** (issue #955). From 20 s before touchdown, a landing plane
checks that the runway will be clear by then: no plane still on its landing
run (and 15 s to turn off), lining up or rolling for take-off, and nothing
else keeping it: the ground's runway block (planes crossing it, or a landed
plane waiting for its exit) and `AirTraffic.RunwayOccupancy`, an
`IRunwayOccupancy`, for anything more. If not, it goes around: it climbs away
on the missed-approach path and joins its stack on top (even a full one),
then waits its turn like any arrival. `AirTraffic.GoArounds` counts them.

**Between airports** (issue #955, `Core/Air/AirspaceBook.cs` and
`AirTraffic.Airspace.cs`, tested by `AirspaceTests`). The airspace book
keeps every airport's protected paths: for the runway its planes use, each
way and each air route, the approach and the climb a typical airliner
flies. Where two airports' paths cross on the ground they are kept apart:

- **By height first.** At the crossing the paths must be 300 m (1 000 ft)
  apart. If they are not, one of them gets a height level for 1 km either
  side of the crossing, joined to its path at 8 %: a climb is held under
  the other path, else an approach is kept over it, else an approach is
  brought down under it, else a climb is kept over it. The final approach
  (from the fix 6 km out) and a climb's first 300 m are never moved, no
  level is lower than 300 m above the runway or higher than 600 m above the
  air route, and a level must not undo a crossing already kept apart.
- **Else by time.** Each plane books a slot of 25 s either side of its time
  at each such crossing ahead of it: on the approach, lining up, rolling
  or climbing (worked out from where it is, every step). A departure waits
  at the holding point, and an arrival in its holding stack off the
  map's edge (it leaves the stack only when its crossings are free, then
  flies the levelled approach), until no plane of another airport holds a
  slot that overlaps its own. An airport's own
  planes are spaced by its runway, not by the slots.

The book is built again only when an airport's runway or air routes change
(or the map's edge); the levels and slots follow from the airports and the
planes, so nothing more is saved. Airports by id, paths by key, crossings
in key order: every machine gets the same. Cost: an airport the city
builds (one runway, no air routes) has 8 paths; six airports with eight
air routes each (192 paths, about 4 600 crossings) take about half a second
to build, once, and a step with 75 planes and their slots about 0.4 ms
(`AirspaceTests.SeveralAirportsCostLittleToBuildAndToFly`).

**Balloons, airships and helicopters** keep clear of the same paths
(docs/TRANSIT.md, "Balloons and airships" and "Passenger helicopters"): a
craft whose way passes within 500 m of a path flies at least 300 m above or
below it, or waits.

**Shut airports.** `AirTraffic.Shut` (an airport id to whether it is shut
now; not saved, worked out from saved state) closes an airport: no new
arrivals, parked planes stay at their stands, planes at the holding point
wait; planes already on the approach or in a stack still land. Volcanic ash shuts the
airports it reaches (issue #354, "Volcanic eruption" in
[design/DISASTERS.md](design/DISASTERS.md)).

**The agent.** `FlyingAgent` (a distance along the current path and a
speed) is shared with what else flies: each step it speeds up towards a
cruising speed and slows in time to reach the end of its path at the speed
asked for. Helicopters and balloons (#221, #222) can use it with their own
`FlightPath`s.

**Noise.** Every take-off and landing is heard on the noise layer (issue
\#110, "Traffic noise" in [design/LAYERS.md](design/LAYERS.md)): each runway
keeps, for each way it is used, the sound energy a second of its
take-offs and of its landings (the type's sound power, its `noise_db` at
7.5 m plus 25.5 dB, landings 8 dB quieter), an exponential mean over an
hour of the movement clock. When the noise layers are rebuilt
(`NoiseSystem`, every 6 calendar hours) that becomes what is heard
(`AirTraffic.FoldNoise`): noise lines along a typical airliner's take-off
run and climb and along the final approach and landing run, up to 600 m
above the runway, in 100 m pieces, each with the energy over the speed
there, less 10 log10(1 + height / 50 m) for its height. So homes under the
flight paths lose quality of life and land value like those by a busy road.

**Saving.** Section `air.flights` (version 2): the clock, the next id, the
seed, take-offs and landings so far; each airport's runways (direction,
last take-off and arrival, the noise and what was last heard); every plane;
then the go-arounds so far and each plane's stack level and height and
where it went around (version 2, issue #955; a version 1 save loads with
none).
A save without it opens with no planes. Deterministic: airports by id,
planes by id, chance from a hash of the world seed, the airport and a
counter.

**Not yet.** One runway per airport is flown (the longest; the others are
kept for later); no wake turbulence categories or crossing runways; the
holding stacks of two airports on the same bearing are not kept apart;
the holding bay is one line, so no departure overtakes another in it; the
approach does not avoid terrain; paths of two airports that run side by
side without crossing are not kept apart, and the levels are worked out
for a typical airliner (a slower climb is a little lower); emergency
helicopters (police, air ambulance) do not ask the airspace; air routes are bearings, not the
neighbours' airports (#223); no night curfew and no passengers boarding
(the airport's capacity, #219, carries the economy); no air pollution from
the engines; the noise uses a typical airliner's path for every type and
the road noise's 500 m reach.
