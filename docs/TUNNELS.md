# Tunnels

Road and rail tunnels under land and water.
Everything is at true scale: a bore is as wide as what runs in it needs, a
portal stands where the road meets the ground. The pure model lives in
`Assets/OpenSquare/Core/Underground` (tested by `TunnelDesignTests`, also
in `dotnet test DotNet/OpenSquare.Pure.sln`); the road tool and the build
use it through `Simulation/Underground/UndergroundTunnels.cs`.

## Building one

Pick the fourth slope mode in the road tool (G, "tunnel where deep"). Where
the road or the rails run deep enough below the surface (or the river or sea
bed) for the top of the box their tunnel would be dug as from the surface to
have 2 m of ground over it, they are in a tunnel; shallower, they run in a
cutting (`UndergroundTunnels.TunnelFrom`, #1096). The box is sized for what
runs inside (see "Bore sizes"), one bore or twin bores, whichever is taller:
a road's clear height, its equipment space and roof (8 m down for an ordinary
road, 8.6 m with tram wires), a railway's overhead line (8.6 m for a double-track main
line under its wire, 6.9 m for a third-rail metro, 11.6 m for a double-track high-speed line,
whose box is tall for the air its trains push). Jet fans, which hang
further in, do not count. Every check of whether a point of a road is in its
tunnel (lane rules, noise, wires, utilities, picking, bulldozing, the network
audit) uses that depth; a tunnel stretch is in its tunnel end to end.

That depth is where a cutting ends. Into a steep hillside there is none: the mouth stands at the hill's foot
("Where a mouth stands" below, #1763).

Each tunnel is a stretch of road of its own: the build puts a node at each
portal (where the road is exactly deep enough, or at the foot of a steep hillside), so the tunnel's segments
carry `RoadTunnel` and the tunnel's limits, and the approaches are ordinary
open roads (elevated where high, in a cutting where low; built as
`ConstantSlopeElevated`). A portal closer than 8 m to a junction or an end
moves to it.

Under water the road dives: where its even grade would run through open
water (neither tunnel-deep under the bed nor bridge-high over the surface),
it drops from its start as gently as there is room for, up to the steepest a
ramp may be ("How steep", below), to tunnel depth under the deepest of the bed, plus
1 m, runs level and climbs back to its end (`TunnelDive`, `TunnelDives`).
The bends are nodes, so each piece keeps an even grade; ramps too short to
reach the level meet in a vee. Only when no dive fits between the road's
ends and the water (the water reaches too close to an end) is the road
refused ("cannot run through water"); then lower its ends (Page Up and Page
Down) or start further back.

- **M** cycles the dig method: the one the ground suggests, cut and cover,
  tunnel boring machine, drill and blast, immersed tube, floating tunnel.
- **Shift+M** cycles the bore layout: as the rules suggest, one bore, twin bores.
  The roads menu's bores row picks it too (#617).
- The hint gives length, ground, method, days, water table, metres under
  water (with the deepest water over it and the least bed left above it),
  bores and their size, the safety works, the speed limit inside and the
  price.
- **Shift+I** hides the water (#1267), so the bed of a river or the sea
  shows, coloured by depth with a line every 5 m, and the hint reads the
  depth under the cursor. With the underground view (U) the tunnel under the
  water shows whole through the bed. A view only: it never changes the city.

## How steep (#1763)

### Limits by type (`TunnelUses`, `TunnelGrades`)

A tunnel and its ramps have two limits: one for any length, and a steeper one for a **short ramp**. A ramp may use the
second as long as the stretch over the first one is no longer than the length below: the whole ramp of a railway, and the
part inside the tunnel of a road, tram track or path, whose class limits it outside. Down and then up again are two ramps.
A gentle ramp is what the player gets who asks for one. Beyond the limits the tool refuses, and says which limit it is.

| Type | Any length | Short ramp | Up to | Gentle | From |
|---|---|---|---|---|---|
| Road | 5 % | 7 % | 300 m * | 3 % | EU Directive 2004/54/EC, Annex I 2.2 (over 5 % not permitted in new tunnels unless no other way is possible, over 3 % needs more safety measures); Norway's N500 (5 %); Los Angeles Complete Streets Design Guide (underpasses 6 %, at most 7 %); the Oslofjord Tunnel has 7 % |
| Motorway | 4 %, its class | none | | 3 % | its class in the ruleset |
| Slip road | 5 %, or its class's if less | 7 % | 300 m * | 3 % | UK DMRB CD 122 (motorway connector roads 6 %, compact ones 8 % to 10 %), held to the road's 7 % |
| Trolleybus street | as its road | | | | no figure of their own found: * |
| Bus road | 5 % | 8 % | 150 m | 3 % | APTA RP-BRT-003-10 (5 %; up to 8 % for 120 to 150 m) |
| Tram track | 8 % * | 10 % | 300 m * | 4 % * | Sheffield climbs 10 %, Stuttgart's U15 8.5 %, Lisbon 13.8 % in the open |
| Light rail | 6 % | 8.5 % | 500 m * | 3 % * | Denver RTD's design criteria (6 % at most); MBTA Green Line incline 6.5 %, DLR at Bank 5.9 %, Stuttgart U15 8.5 % |
| Metro | 4 % | 5.7 % | 500 m * | 2 % * | Hyderabad (4 % at most), Cairo line 4 (4 %), Washington (4 %), Boston and Philadelphia (up to 5 %), Vancouver's Canada Line 5.7 % |
| Metro on tyres | 4 % | 12 % | 500 m * | 2 % * | Lausanne m2 (12 %) |
| Commuter line | 2.5 % | 4 % | 1,000 m * | 1.25 % * | Germany's EBO section 7 (1.25 % main, 4 % secondary lines); Stuttgart's Verbindungsbahn 3.8 %, the Mersey Railway tunnel 3.7 % |
| Main line for freight | 1.25 % | 2.5 % * | 1,000 m * | 0.6 % * | EBO section 7 (1.25 %) |
| High speed | 3.5 % | 4 % | 6,000 m | 1.75 % * | TSI Infrastructure 4.2.3.3 (3.5 %, for at most 6 km); Cologne to Frankfurt 4 % |
| Rack railway | 25 %, Locher 48 % | none | | half * | Jungfrau about 25 %, Pilatus 48 % |
| Maglev | 10 % | none | | half * | Germany's MbBO section 13 (10 %); the Chuo Shinkansen has 4 % |
| Vacuum tube | 6 % * | none | | half * | none is built |
| Path, cycle track | 8 % | 10 % | 30 m * | 5 % | UK DMRB CD 143 (ramps 5 %, 10 % over short distances only), LTN 1/20 (5 %, at most 8 %) |
| Stairs | as steep as steps are (60 %) | | | | CD 143 (33 degrees at most, about 65 %) |

`*` No source confirms it: the game's own default. The older subsea tunnels of Norway are steeper than any road limit
here (Hvaler 10 %, Eiksund 9.6 %); a ruleset may allow it.

- A road, tram, bus road or path is held to its class's limit too. A railway's short ramp is held to twice its line's
  limit (`rail_short_ramp_times`), so that a freight line never gets a metro's ramp. A light railway whose rail or gauge
  climbs more in the open (a central rail) keeps that limit inside. A gauge changer has the main line's limit.
- The slopes outside the tunnel keep the class's or the line's own limit, but a short ramp down to a tunnel may be as
  steep outside as inside. It has to reach the tunnel, in the piece drawn or in what stands at its end, and its length is
  counted with the slope that goes on from its ends, so it does not start again with each piece
  (`TunnelGrades.OnlyShortRampsSteeper`): a railway along the ground is held to its line's limit in tunnel mode too.
- All of it is in the ruleset (`tunnels`, [RULESETS.md](RULESETS.md)). A ruleset that sets a limit for any length and says
  nothing of short ramps has none steeper: its limit holds everywhere, as it did before there were short ramps.
- **What stands stays.** A tunnel steeper than the rules of today keeps its slopes, is never billed for them, and is put
  back as it was by undo or by works on it. City imports lay a map's roads as mapped: their
  tunnels have no limit of their own, and one steeper than its class or line allows is built over that limit, as on the
  ground (`RoadPlan.AsMapped`). Under water they keep the slope for any length where it fits.
- **Track of another kind.** A railway's slope is checked when its line is drawn. Its track in a tunnel does not become
  that of a kind that climbs less (a metro's a freight line's) where the tunnel is too steep for it: that is refused with
  the reason (`RoadNetworkEditor.RetrackRefusal`), for the lane editor, the upgrade and all else that changes a built
  track. Undo puts back what was there.

### The slope of the ramps

The tools row "Ramps" (`road ramps` in the console) sets how steep the ramps are made (`TunnelWish.Ramps`):

| Choice | A ramp gets |
|---|---|
| Automatic | as gentle a slope as the drawn length allows, never gentler than "gentle", and a short steep ramp only when nothing else fits |
| Gentle | the gentle slope |
| Normal | the limit for any length |
| Steep | the short ramp's limit where the ramp stays short enough for it, or else the normal one; not offered for a type without one |

It goes for the dives under streets, railways and water, and for a line drawn from the ground to a depth: with a slope
chosen it goes down at that slope and then runs level. Automatic keeps the even slope as drawn. Planned ramps stay
5 % under each limit (`TunnelGrades.Share`), so that rounding on curves never breaks it, and dives under water 10 % (`TunnelDive.GradeShare`).

### Under a street or railway in one drag

In tunnel mode every road, railway, tram track and path dives under the roads and railways it would meet on the level, and
comes up again (`PathUnderpass`, `RoadNetworkEditor.PlanUnderpass`). Crossings close to each other are passed in one dive.
Two paths meet on the level. When the ramps have no room, the line stays on the level where a crossing is allowed, and the
hint says how many metres they need before the first and after the last crossing; where no level crossing is allowed (a
motorway with a railway, a high-speed line, a metro, a third rail) the refusal says it. Imports, undo and the ramps down
to a landmark's deck are not changed.

**A street on the roof.** Where a road or railway only passes under streets, its tunnel is a box dug from above with
0.6 m of ground over it (`underpass_cover`, the game's own default) in place of 2 m, so its ramps are shorter
(`RoadPlan.StreetRoof`). It is not done under water, deeper than cut and cover goes, for a road tunnel long enough to need
fans under its roof, with two decks, or when another way of digging is chosen. Price, works and the check against what else
lies below are those of any cut-and-cover tunnel at that depth.

## Bore sizes (`TunnelProfiles`)

The structure's figures (segment lining share, least lining and grouted gap
of a round bore, box walls and the twin box's central gallery, the
horseshoe's lining, and how high trolleybus and tram wires hang in a road
tunnel) are package data (issue #79): `core.transport/transport/tunnel-profiles.toml`,
which a mod may override figure by figure (docs/MODDING.md "Transport
types"). The allowances around the traffic are the ruleset's tunnel rules.

A round bore is the smallest circle around the traffic envelope (lanes and
edge strips, clear height and equipment space, jet fans when ventilated),
the walkways (1 m wide, 2.25 m headroom) and the deck, plus a segment lining
of 4 % of the diameter and a grouted gap. Boxes (cut and cover, immersed
tubes) and horseshoes (drill and blast) are the same envelope with walls.
A road's tunnel that keeps the road's sidewalks has them in place of the
walkways, as wide as the road has them (see "Sidewalks in road tunnels").
The envelope of a road is as wide as all the tunnel carries, not its
traffic lanes alone: see "Every strip counts" there.

A railway's bore under an overhead line is as tall as the design that fixes
the line to its roof needs (see "The overhead line"); the sizes below are
with a conductor rail at 25 kV.

| Tunnel | Inside | Real examples |
|---|---|---|
| Road, 1 lane, one way | 8.0 m | |
| Road, 1 lane each way, one bore | 10.8 m | 10-11 m two-lane road TBM tunnels |
| Road, 2+2 lanes | twin bores of 10.8 m, a diameter of soil between (0.5 in hard rock) | |
| Road, 3+3 lanes | twin bores of 13.9 m | 14-15 m three-lane bores |
| Metro, 1 track, third rail | 6.2 m | 5.5-6.3 m |
| Metro, 2 tracks | 9.6 m | 8.5-9.5 m |
| Main line, 2 tracks, overhead | 10.2 m | 9.5-11 m |
| Main line, 4 tracks | twin bores of 10.2 m, two tracks in each | |
| Main line, 2 tracks, overhead, Russian loading gauge | 11.05 m | |
| Main line, 1 track, overhead, North American loading gauge | 8.4 m | |
| Main line, 1 track, overhead, wide for car shuttles | 8.4 m | 7.6 m (Channel Tunnel) |
| High speed (300 km/h), 1 track | 9.4 m (55 m² free) | 8.5-9.5 m |

Rail: the kinematic envelope is the gauge plus 1.7 m wide (3.15 m standard,
3.38 m Iberian), as high as the kind's clearance, or its overhead clearance
less 0.4 m (rigid conductor rail) under wire. On commuter, main, fast and
rack lines it is never less than the line's loading gauge (`loading_gauges`
of the rail rules: Russian 3.75 by 5.3 m, Indian 3.66 m wide, 6.1 m high for
containers stacked in two in North America) and 0.2 m of room
(`loading_gauge_room`, #1763), its height with the pantograph down
(`body_height`, 4.7 m on Iberian lines). Under wires it is also as tall as
the wire over the tallest train needs ("The wire follows the trains").
Fast lines get the free area
the air pushed by trains needs (`rail_free_area`, by design speed). A round
bore grows all round for it; a box or an arch grows taller until it is as
high as wide (`rail_height_to_width`), then wider and taller together. A
railway laid in tunnel mode (any section on the rail network) is sized by
`TunnelProfiles.Rail` from its preset: kind, tracks, electrification and
gauge (the wider one of dual-gauge track, and the taller of the two gauges' trains), with `RailRules` giving spacing,
clearances and design speed. Its bore, dig volume, price and clash
envelopes all come from that profile, and the safety works follow the rail
rules (no jet fans, lay-bys or road speed limit). A gauge changer, which is
not a preset, is sized from its own tracks, wire and gauge. One bore holds
all the tracks as the line has them, and twin bores half each; left to the
game, a line of three or four tracks gets twin bores
(`rail_single_bore_max_tracks`). A vacuum tube's bores leave 0.1 m round the
tube itself. Road and tram-track tunnels keep the road profile.

**Wide bores for car shuttles** (#1763). Shuttles that carry cars and lorries,
and rolling roads, are wider and taller than any loading gauge: 4.1 by 5.6 m
(`wide_shuttle_width`, `wide_shuttle_height`; the Channel Tunnel's bores are
7.6 m). A commuter, main or fast line can be asked for bores that take them
(the lorry in the tunnel's additions, `road fittings shuttles`). Two of them
do not pass at the usual distance between tracks, so the line gets a bore for
each track and one bore is refused. A train too big for a tunnel on its way
still runs: the tunnel's card and the lines panel say how big it is and what
the tunnel takes (`TunnelTrains`).

Twin bores: one per direction for roads with more than one lane each way,
two-way roads longer than `single_bore_two_way_max_length`, or when asked.
Double-track rail gets a bore per track beyond `rail_twin_bore_from` or
when asked. An immersed tube or cut-and-cover box is one box with a cell per
direction and a 1.5 m gallery between.

## Digging (`DigPlanner`)

| Method | Where | Notes |
|---|---|---|
| Cut and cover | dry land, floor no deeper than 25 m | closes the surface while it lasts |
| Tunnel boring machine | needs a diameter of ground above; one machine per bore | under open water, +25 % for face pressure; the shallow approaches are dug as boxes: up to half the length where the whole could be dug from the surface, as long as they must where it could not (a hill too deep at its middle, open water) |
| Drill and blast | rock only, half a diameter above; 25 m of rock under water | the approaches as boxes too |
| Immersed tube | needs open water on the route, 1.5 m of backfill over it on the bed, its floor no more than 30 m under the bed | elements cast in a basin (60 M€, 300 days), sunk into a dredged trench (6 m a day); the land approaches are cut and cover |

The cheapest feasible method is suggested. Where the ground over a tunnel is
thin every method digs a box from the surface, so a route is out of the
ground ("Part of the route is above the ground") only where that box's top
is, not where a round bore's or a horseshoe's crown would be (#1096).

## Construction takes time (`TunnelConstruction`)

The days below are the realistic ones: the game's construction speed
shortens them ([design/LAND.md](design/LAND.md) "Construction speed"), and
the phases keep their shares.

A tunnel is laid at once but built over the days its design gives (the
hint's days): the dig method's days in its ground (`DigRates`, metres a day
by method and dig class, slower below the water table) plus the fit-out, a
quarter of that again and at least 60 days. The works go in three phases:

| Phase | What happens |
|---|---|
| Setting up | the method's set-up days: a boring machine's launch shaft and assembly (120), blasting gear (20), a casting basin for tube elements (300); none for cut and cover |
| Digging | a boring machine bores from the start portal to the other; drill and blast attacks from both portals, a face at each; tube elements are sunk from the start shore; cut and cover digs its trench from the surface |
| Fitting out | lining, deck, lights, fans and the safety systems |

Until the works are done the tunnel carries nothing: its segments keep
their lanes but as roadworks (`LaneType.Construction`), so cars, buses,
trains and walkers route round it and the approaches end at the portals.
A cut and cover tunnel also closes the roads over it while it is dug: any
road within the box, its walls and 3 m of site either side, and at least
3 m above the tunnel's road (`TunnelConstruction.Over`). A tunnel being
built draws no power and pays no upkeep yet; its price is paid when it is
laid.

Each tunnel segment keeps when its works started and how many days they
take (`RoadTunnel.WorksStartMs`, `WorksDays`, saved in `core.tunnels` v4;
older saves' tunnels are open). `TunnelConstructionSystem` checks the
calendar every game second, opens the tunnels whose days are up, rebuilds
the lanes and posts "Tunnel open". `TunnelConstructionSystem.Closed` is the
set of segments a tunnel's works close; the lane network reads it through
`RoadWorksSystem.Closures`, with the works on ordinary roads (#152, see
"Construction and roadworks" in [ROADS.md](ROADS.md)). The scenario editor and
the instant-construction cheat build tunnels open.

The road tool's hint says a tunnel is closed until built (and, for cut and
cover, the roads over it while it is dug); the `tunnel` console command
lists the tunnels under construction with their phase, share done, days to
go and, while digging, how much is dug from which portal and how fast.

## Safety and equipment (`TunnelSafety`)

By the EU road tunnel directive and the rail TSI, adjustable per ruleset
(`tunnels` table, [RULESETS.md](RULESETS.md)):

- Lit inside from 100 m; a bright threshold zone at each road portal.
- Jet fans from 500 m, a pair every 120 m in each bore.
- Ventilation shafts every 3 km beyond 4 km, on land only; a long crossing
  under water gets a service bore alongside instead.
- Emergency exits every 500 m from 500 m: cross-passages between twin bores;
  stairs to the surface from a shallow single bore; an escape gallery from
  a deep one or under water.
- Emergency stations every 150 m; lay-bys every 1 km in two-way bores
  from 1.5 km. A road's hard shoulder ends at the mouths, so a trunk road's
  tunnel has lay-bys too (#1763); one dug before that rule has none.
- Two portals with control buildings.
- Limits: 5 % grade (7 % on a short ramp, see "How steep"), 10 km for two-way traffic in one bore, 25 km overall.
- Speed limit inside: 80 km/h two-way, 100 km/h one-way; the tunnel stretch
  is signed down to it when built, the approaches keep the road's own.
- Traffic inside keeps to its lane and keeps further apart (#227): the
  driving and bus lanes of a tunnelled segment are solid-lined
  (`no_lane_changes`, `Lane.NoLaneChange`, so routes pick their lane before
  the portal), and cars, buses and bikes keep a time gap `headway` times the
  open road's (1.2 by default, `Lane.HeadwayFactor`, on top of the weather's).
  The lane network marks a segment as in a tunnel by its vertical mode
  (`NetworkInput.Segment.Tunnel`, `NetLane.Tunnel`); traffic lanes are
  derived from the roads, so nothing new is saved.

The Portugal ruleset follows Decreto-Lei 75/2006 (the directive in
Portuguese law): jet fans only from 1 km, the directive's threshold for
mechanical ventilation, and fit-out prices about 15 % lower.

Price is digging plus all of the above, paid by the road's owner (the
state for trunk roads and motorways). Each segment of a tunnelled road keeps
its share, by length, of the tunnel's yearly upkeep and electric load
(`RoadTunnel.UpkeepPerYearCents`, `LoadKw`, saved in `core.tunnels` v2);
the approaches pay none. The
upkeep goes into the monthly road upkeep (`RoadUpkeepSystem`, booked to the
road's owner). When a road is split (a junction, toll or crossing on it),
both pieces stay tunnelled and share the upkeep and load by length.

## Dangerous goods, fires and closures (#235)

`Core/Underground/TunnelHazards.cs` holds the pure rules (tested by
`TunnelHazardsTests`); `Simulation/Underground/TunnelOperationsSystem.cs`
runs them. A *tunnel* here is the tunnelled segments joined end to end
(`TunnelOperationsSystem.Tunnels`); its category, closures and fires hold on
all of them. Railway-only tunnels have none of this.

### Dangerous goods

Every road tunnel has a dangerous-goods category, after ADR 1.9.5
(`TunnelAdr`):

| Category | Keeps out |
|---|---|
| A | nothing |
| B | goods that may explode violently (code B: LPG, natural gas in tanks) |
| C | as B, and goods that may explode or release toxic gas (code C: many chemicals) |
| D | as C, and goods that may burn fiercely (code D: petrol, diesel, crude oil in tanks) |
| E | every dangerous good (code E too) |

Left to the rules (`auto`, the default), a tunnel's category follows the
ruleset's `tunnels` table: E under water (an immersed tube), D from 5 km, C
from 1 km, A shorter (`TunnelDangerousGoods.Suggested`). The traffic office
sets it per tunnel (`SetTunnelDangerousGoodsCommand`, `roads.traffic`; the
state's on its roads), on the tunnel's card (#617: click the road over it;
"Rules" or A to E) or from the console with `tunnel adr <letter>`.

A good's load carries its tunnel restriction code (ADR 8.6.4) in the goods
catalogue (`adr = "D"` in `goods.lua`, `GoodDef.Adr`): fuel and crude oil D,
chemicals C, natural gas B. A van or lorry carrying it has the code's vehicle
class bit on top of its own (`VehicleClasses.DangerousB` to `DangerousE`,
`DangerousGoodsClasses`); the lane network closes a tunnel's lanes to the
codes its category keeps out (`NetworkInput.Segment.DangerousGoods`, through
`Lane.ClosedTo`), so their routes go round, as under a lorry ban. Goods handed
on from a rail yard are known only by their cargo: gas counts as B, any
liquid as D (milk too). The class is saved with each vehicle's profile, so a
loaded game routes them the same.

### Fires

Once a calendar day each open road tunnel may catch fire, at most once,
with the chance of the traffic through it: its segments' mean traffic
(`NoiseSession.Average`, the counts the noise maps use) times the speed
limit gives vehicle-kilometres a day of light and heavy vehicles, at 1.5
fires a hundred million vehicle-km for cars and 8 for lorries and buses
(PIARC). A city tunnel of 1 km carrying 40 000 vehicles a day, a tenth of
them heavy, burns about once every three years, mostly a car. Rolls hash the world seed, the day and the tunnel
(`TunnelFires.Roll`), so a replay burns the same.

| Fire | What it does |
|---|---|
| Car | closes the tunnel for 2 hours |
| Lorry | closes it for 8 hours (clearing, cleaning, checks) |
| Major (3 % of lorry fires; 1 % in tunnels of category D or E, which keep fuel out; a tenth more often while a gas main lies under a sidewalk of the tunnel, #1745) | damages 200 m of lining (400 m without jet fans, never more than the tunnel) and closes it for repairs: 30 days plus 0.2 a damaged metre, at 30 000 € a metre, paid at once by the road's owner (`repairs:tunnels` for the city's) |

A fire's closure is kept on the segments (`RoadTunnel.Fire`,
`ClosedUntilMs`) and closes their lanes through `RoadWorksSystem.Closures`;
`TunnelOperationsSystem` reopens the tunnel when its hours are up (checked
every game second) and posts "Tunnel open again". A major fire's repairs are
road works (`RoadWorksKind.TunnelFireRepair`). No fire breaks out in a tunnel
already closed or under works. `tunnel fire [car|lorry|major]` sets one off
(`StartTunnelFireCommand`, the scenario's or the console's, like a flood).

Tunnel fires are accidents of the traffic, like building fires, so they
happen whether or not natural disasters are on and are not in the disaster
registry ([design/DISASTERS.md](design/DISASTERS.md)); nobody is hurt in the
game's fires yet, and the fire brigade does not drive to them.

### Closing for works

Every equipped tunnel (lit, from 100 m) closes once a year
(`maintenance_interval_days`) for cleaning, equipment tests and an
inspection of its lining: a day a kilometre, at least one (the nights of a
real programme put together; `TunnelMaintenance`). A tunnel with two or more
lanes each way, or twin bores, keeps half its lanes open (phased road works,
as one bore at a time); a single bore closes. Each tunnel's first closure is
spread over the first year by its id, so a city's tunnels do not all close
at once; the day is kept on the segments (`RoadTunnel.NextMaintenanceDay`).
The works are road works (`RoadWorksKind.TunnelMaintenance`), closed and
saved like any; their price is in the tunnel's upkeep. The roads department
can also close a tunnel for works at once (`CloseTunnelForWorksCommand`,
`roads.build`; `tunnel close <days> [half]`). The tunnel's card (#617,
`UI/Inspect/RoadInspector.cs`) shows whether it is closed (after a fire, or
for works and the days left) and closes it for 1, 7, 30 or 90 days, or half
its lanes at a time where it can; a refusal is shown on the card.

Saved in `core.tunnels` v5 (category, fire and its end, next maintenance;
then the day last checked and the fires so far). `tunnel` lists each road
tunnel's category, closure and next maintenance, and the fires so far.

## Power

Open roads draw nothing; a tunnel draws all the time: lighting (the bright
threshold zones at the portals, day and night inside), jet fans and shaft
fans at their duty, drainage pumps and the safety systems. Each tunnelled
segment is a consumer of the power network (`TunnelPower`), and a tunnel of
several segments joined end to end (a ramp down, a bend, a level piece, a
ramp up) is fed as one: its own cable runs through it, so a line near one
mouth lights it to the other. It takes a 15 kV line within 300 m of an end
of any of its segments, for its own transformer room; failing that a
low-voltage line there that can carry the whole tunnel, the cable the
tunnel's own street carries included (`UtilitySystem.TunnelFeed`). A line
too small is left alone, so a tunnel never trips its street's cable and the
homes on it. A 15 kV cable laid through the tunnel itself (see "Services: utility
lines through the tunnel") is not the line it takes: that cable is the nearest of
all and may lead nowhere, and where it does come from the network, its
piece outside the mouth is in reach.

The bright zone at a mouth is as long as a driver's stopping distance and
brighter the faster they come, so its power goes with the square of the
road's speed and with the lanes going in (`TunnelRules.ThresholdZoneKwFor`):
`threshold_zone_kw` (120 kW) is a mouth of four lanes at 120 km/h
(`threshold_zone_lanes`, `threshold_zone_speed`), and a slow road keeps at
least a tenth of its speed's share.

| Road | Each mouth |
|------|-----------:|
| two-lane street, 50 km/h | 10 kW |
| four-lane avenue, 50 km/h | 21 kW |
| two-lane road, 80 km/h | 27 kW |
| four-lane motorway, 120 km/h | 120 kW |
| six-lane motorway, 120 km/h | 180 kW |

So a street underpass or a short street tunnel runs on its street's 400 V
cable (200 kW), like a foot tunnel or a short railway tunnel, and a motorway
tunnel needs 15 kV. In a shortage tunnels
are shed after homes, shops and traction, before water works. Without power
a tunnel is dark: its lamps go out, `tunnel` counts it, and its card says so
with what it draws and the line it needs. The road tool's hint says how many
kW a tunnel will draw.

## Services: utility lines through the tunnel

Tunnels carry utility lines in cable troughs under the walkways and pipes in
the invert, as real tunnels under rivers and hills do. Every tunnel drawn
with the road tool can: a road's, a bus road's, a tram's, a metro's, a
railway's of any kind, and a foot or cycle tunnel (#1745). Tunnels of
funiculars and monorails do too, by the same rules
([below](#tunnels-of-other-transport-1679), #1763). A canal's tunnel carries
none.

### Line by line

Each line is chosen on its own (`BoreLines`, `BoreLine`), as the lines under
a road are:

| Line | What it is | Console word | Room it takes | May lie |
|---|---|---|---|---|
| Water main | 150 mm | `water` | 0.4 m of pipes | beside any traffic |
| Sewer | 300 mm | `sewer` | 0.6 m of pipes | beside any traffic |
| Storm drain | 400 mm | `storm` | 0.7 m of pipes | beside any traffic |
| Gas main | 110 mm | `gas` | 0.4 m of pipes | apart from all traffic, or under a road tunnel's sidewalk |
| District heating | flow and return, 200 mm | `heating` | 1.0 m of pipes | beside any traffic |
| Low voltage | 400 V | `lv` | 0.15 m of cables | beside any traffic |
| Medium voltage | 15 kV | `mv` | 0.25 m of cables | beside any traffic |
| High voltage | a 60 kV cable | `hv` | 0.45 m of cables | beside road traffic and people on foot; apart from a railway's track |
| Transmission cable | 220 kV, a link of the national grid | `transmission` | 0.9 m of cables | apart from all traffic, or under a road tunnel's sidewalk |
| Direct-current cable | ±320 kV, both poles in one shield (#1756) | `dc` | 0.5 m of cables | beside trains, one a bore; apart from road traffic and people on foot, or under a road tunnel's sidewalk |
| Second direct-current cable | the same, of a second link | `dc2` | 0.5 m of cables | beside the trains of another bore, or in a service bore; only where the first lies |
| Fibre | a duct | `fibre` | 0.1 m of cables | beside any traffic |
| Telephone | a duct of copper pairs | `telephone` | 0.1 m of cables | beside any traffic |
| Cable television | a duct of coax | `cable-tv` | 0.1 m of cables | beside any traffic |

While drawing in tunnel mode, the roads menu (and the tracks menu, with a
track in hand) has a row with one pictogram for each line: a click switches
it on or off, the tooltip has its name and the price of a kilometre. A line
the road or track in hand has under it anyway is lit too: the tunnel carries
it. A line the player may not lay (its utility locked by the scenario, or a
layer another level owns, such as the national grid's cable outside god
mode) is greyed with the reason and left out of what is built. `road lines`
shows the lines chosen, `road lines water on`, `road lines gas off` and
`road lines none` change them. The tool's hint lists what the tunnel being
drawn will carry.

The five bundles of before are shortcuts for sets of lines
(`TunnelServicePresets`): the first row of the menu and `road services`
still set them, and one is lit when the lines chosen are exactly its own.

| Bundle | Lines |
|---|---|
| road | none besides the road's own |
| own | low voltage and fibre: the tunnel's own supply and control network |
| utilities | medium and low voltage, fibre, a water main |
| energy | a 60 kV cable with 15 kV beside it, fibre, gas main, district heating |
| all | 60 kV and 15 kV, fibre, water, gas, district heating |

The lines chosen are laid beside the road's own: nothing the road has is
taken out, and cables of several voltages lie side by side. They run the
whole road or track drawn in tunnel mode, its open approaches too, so they
reach the networks at its ends; the rules below are the bore's and hold
only where it is in a tunnel.

### Room in the bore

A bore has only so much room (`BoreLines.Room`, all estimates, the ruleset's
`tunnels.lines`):

- **Cables** lie in the troughs under the walkways: 1.4 m of trough in each
  bore (two walkways, 0.7 m of each beside the tunnel's own cables); 0.6 m
  in a foot or cycle tunnel, in ducts under the paving along one wall.
- **Pipes** lie in the invert, under the deck or the track bed: 0.3 of each
  bore's inside width.
- **A space apart from the traffic** has room of its own: a service bore
  (`road form service`) 1.0 m of cables and 1.2 m of pipes, as has a box
  with a service passage between its two cells; the 1.5 m gallery between
  the two cells of a plain box 0.6 m and 0.5 m.
- **The trench under a sidewalk** of a road tunnel dug wider for its road's
  sidewalks ("Sidewalks in road tunnels" below) is a filled trench below
  the level of the traffic: 0.6 of the sidewalk's width under each sidewalk
  (`sidewalk_trench_share`; the rest is the kerb, the drain and the wall's
  footing). Only the lines that must lie apart go there, and each needs one
  trench for itself. A 2 m sidewalk has 1.2 m: room for a gas main or for
  the transmission cable, not for both, so with both one lies under each
  sidewalk; a sidewalk of 2.5 m takes both, and one of 1 m only the gas
  main. What lies there takes none of the bores' room.

Twin bores have twice the room of one. A foot tunnel takes low and medium
voltage and fibre but not a 60 kV cable as well; a single-track metro bore
has no room for every pipe; a two-lane road's bore takes everything that may
lie beside its traffic. The tool says so before the click ("The tunnel has
no room for all these cables. Leave some out, or build twin bores or a
service bore."), and the build command refuses what the tool refuses.

### What may share a bore

- A **gas main** never lies beside traffic, as most tunnel rules have it: a
  leak in a bore with a fire in it has nowhere to go. It needs a service
  bore, a box with a gallery between its two cells, or a road tunnel with
  sidewalks, where it lies in the trench under one (Tiago, 27 Dec 2026).
  Few places accept gas there, and only a distribution main in a filled
  trench, which is what the game's 110 mm main is. So it is dearer there
  and adds a little risk ("Prices" and "Under a sidewalk" below).
- A **transmission cable** (the national grid's 220 kV) lies apart from all
  traffic too, for its heat and for what a fault lets loose: in a service
  bore, or under the sidewalk of a road tunnel, as such cables are laid in
  real road tunnels. A plain box's gallery is too narrow for it. In a save
  from before the direct-current cable it stood in for the Channel
  Tunnel's power link: it stays the alternating-current cable it was.
- A **direct-current cable** (±320 kV, since 2015; issue #1756) may lie
  beside the trains: both poles run in one shield on the bore's wall, and
  steady current disturbs no track. The model is ElecLink, 1,000 MW at
  ±320 kV in the north running tunnel of the Channel Tunnel, in service
  since 2022. A bore takes one link. A second one lies in the other bore,
  or in the service bore, and only once the first is there; the first
  comes out after it. Beside road traffic and people on foot it keeps
  apart, like the 220 kV cable: a service bore, a gallery or the trench
  under a sidewalk. It carries nothing without a converter station of its
  voltage at each end ([NETWORKS.md](design/NETWORKS.md#direct-current-links-issue-1756-28-december-2026)).
  Its works go like any line's: night works where the tunnel has twin bores
  or a service bore. In a company's tunnel the company orders and pays it
  ("Works in a company's tunnel"), and a scenario can have a whole link open
  by itself on a date (`power_links` in [RULESETS.md](RULESETS.md)).
- A **60 kV cable** may lie beside a road's traffic or a foot tunnel's, but
  not beside a railway's, metro's or tram's track, whose signalling and
  rails it disturbs: there it needs the service bore or the gallery.
- Everything else lies beside any traffic.

#### Under a sidewalk

Only a road's or a bus road's tunnel that really has raised sidewalks
inside has the trench: one built "as the road" for a road with sidewalks,
along its whole length. A tunnel without sidewalks, one whose road has
none, a tunnel with two decks, one from an older save (its bore is as it
was dug) and every tram, railway, foot and canal tunnel have none, and
refuse the two lines as before ("A gas main may not lie beside the traffic.
It needs a service bore, a box with a gallery between its two cells, or a
road tunnel with sidewalks."). Where the sidewalks are too narrow or the
trenches full, the tool says "There is not enough room under the sidewalks
for that. The tunnel needs wider sidewalks or a service bore."

Where a line lies is worked out from what the tunnel carries, not kept
(`BoreLines.Places`): each line that must lie apart goes to the service
bore or the gallery while that has room, else under the left sidewalk,
else under the right, the widest first. So a tunnel with a service bore
and sidewalks keeps its gas main in the service bore, at the usual price
and without the added risk.

While a gas main lies under a sidewalk, a lorry's fire in that tunnel
becomes a major one a tenth more often (`sidewalk_gas_risk`,
`BoreLines.MajorFireFactor`, `TunnelFires.Roll`): 3.3 % of lorry fires in
place of 3 %, and 1.1 % in place of 1 % in a tunnel of category D or E.
Nothing else about the tunnel's fires or its dangerous-goods category
changes. The tunnel's card says so on the gas main's tooltip.

The sidewalks of such a tunnel cannot be taken out while a line lies
under them: "A gas main lies under the sidewalks. Take it out of the
tunnel first." (`BoreLines.SidewalksNeeded`, checked by
`TunnelOperationsSystem.PriceSidewalks`, so the card's and the console's
price preview say it and the command refuses).

A ruleset changes each line's rule with `<line>_apart` (0 beside any
traffic, 1 apart from trains, 2 apart from all traffic), and the room with
the keys in [RULESETS.md](RULESETS.md#tunnels). A tunnel that stood before
these rules, or under other rules, keeps what it carries; only what is added
is judged, and what is there counts against the room. The same holds for a
line laid under a road in a tunnel with the utility tool or the lane editor.

A line that lies apart from the traffic keeps its place. Where the lines lie
is worked out from what the tunnel carries, the widest first
(`BoreLines.Places`), so a wide line added later would take the service bore
or the trench of a narrower one, which would then lie beside the traffic.
`BoreLines.RefusalToAdd` refuses the new line when it leaves such a line no
place, with the same words as for no room: the 220 kV cable (0.9 m) is
refused in a railway tunnel whose service bore (1 m for cables) holds the
60 kV cable (0.45 m), and in a road tunnel whose one 1.2 m trench holds the
gas main. So the order the lines are laid in does not matter: the 60 kV
cable after the 220 kV cable is refused too, and so is a new tunnel with
both. Where there is a second place the new line is laid and the other
moves there (a gas main from the left trench to the right). A line that had
no place before, in a tunnel from before the rules, is not judged.

### Prices

A line costs by its length what the same line costs under a road
(`RoadCostRules`, the ruleset's road costs), with the trench factor of the
ground, and its upkeep is the same share a year. The two cables no street
has, 60 kV and the transmission cable, cost what the utility catalogue
prices that cable at (about EUR 900,000 and EUR 3,000,000 a kilometre);
before, a tunnel's 60 kV cable was priced as medium voltage.

A gas main under a sidewalk costs one and a half times that along the
tunnel (`sidewalk_gas_factor`): the trench is filled and has leak
detection. A tunnel built with it pays the half more with its dig
(`UndergroundTunnels.LinesUnderSidewalkExtraCents`, in the tunnel's price);
laid or taken out later, the later prices below are of the dearer main.
The transmission cable costs the same under a sidewalk as in a service bore.

### Changing a tunnel that stands

A tunnel's card has a row of pictograms, one for each line, lit for those
that run through it: that is the list of what it carries. A click on a dark
one lays the line through the whole tunnel, from end to end; a click on a
lit one takes it out. The tooltip has the name and the price, or why it
cannot be: no room, a line that must lie apart, a utility the scenario
locks, a layer another level owns. Laying a line in a tunnel in use costs
half as much again as when it is built with the tunnel (`later_premium`),
taking one out a fifth of the laying price (`removal_share`); the tunnel's
owner pays, the state's own work costs the city nothing and asks
`state.grid`.

Laying a line in a standing tunnel is works that close it (Tiago, 27 Dec
2026), exactly as the works on its sidewalks do: the tooltip gives the
price and the days ("Fibre: lay it through the tunnel for 50,400, 3 days.
It is closed meanwhile."), the whole tunnel is closed for them, half at a
time where two lanes each way, twin bores or a railway's crossovers allow
it (`TunnelOperationsSystem.SetLine`, `CloseForWorks`, `HalfOpen`), its card
shows "Closed for works: 3 days left." and `tunnel` lists it.

- **The days** are by the tunnel's length and the kind of line
  (`BoreLines.ChangeDays`): a cable is pulled through 200 m of tunnel a day
  (`cable_metres_per_day`), a pipe laid through 60 m (`pipe_metres_per_day`),
  one day at least. A 420 m tunnel takes 3 days for fibre and 7 for a water
  main; a 5 km tunnel 25 and 84. All estimates. These are the realistic
  days: they follow the game's construction speed like all building
  (`ConstructionSpeeds.NowDays` in `PriceLine`: a fifth at brisk, a
  fiftieth at fast, a day at least), in the service bore and at night too,
  and the card and the console show the days at that speed. Works under
  way keep their days when the speed is changed. Only where they joined
  works that do follow a change of speed (a rebuilt lane, a hall, a
  crossover: road works of the kind rebuild) do they follow it with those,
  and the time up to which the tunnel is closed all day
  (`RoadWorks.DayUntilMs`) moves with them (`SetConstructionSpeedCommand`).
- **Taking a line out** is works too, a third as long
  (`removal_days_share`), one day at least: 1 day for that fibre, 3 for the
  water main.
- **The line carries nothing until the works end.** It is kept on the
  tunnel's segments as being laid (`RoadTunnel.LinesPending`) and has its
  room in the bore from the start, so no other line takes it. When the tunnel
  opens it joins the road's or track's own lines and so its network at
  both ends (`TunnelOperationsSystem.FinishLines`, checked every game
  second). The card shows it greyed ("being laid, 3 days left") and
  `tunnel lines` lists it under "Being laid" with its days left. It cannot be taken out before then. A line taken
  out stops carrying at once; the tunnel is closed while it is pulled out.
- **Several lines.** A line ordered while works run in the tunnel (other
  lines, maintenance, a renewal) follows them in the same closure: the
  tunnel opens later by the new line's days, counted from the whole days
  still to go. All the lines of one closure join their networks together,
  when it opens. Three lines ordered one after another are so laid one
  after another: fibre, a water main and gas through that 420 m tunnel
  close it for 3 + 7 + 7 = 17 days.
- **In the service bore, the traffic stays** (Tiago, 27 Dec 2026). A line
  that lies in the service bore or in a box's gallery, apart from the
  traffic, is laid from there: the works take their days and close nothing
  (`BoreLines.Works`, `BoreLineWorks.Apart`; where a line lies is
  `BoreLines.Places`). With the game's rules those are the gas main and the
  transmission cable, and a 60 kV cable in a railway's, metro's or tram's
  tunnel; every other line lies beside the traffic even where there is a
  service bore, and so does a line under a sidewalk, whose trench is dug
  from the road. The tooltip says "The works are apart from the traffic:
  the tunnel stays open." The line still carries nothing until its days
  are over, and taking it out stops it at once and takes its days there.
  Works in the service bore neither wait for works that close the tunnel
  nor lengthen them: they have their own time
  (`RoadTunnel.LinesApartDoneMs`). Lines laid there one after another
  follow each other, each adding its days, and all of them join their
  networks when the last is done; a line taken out keeps the service bore
  busy for its days, so one laid after it starts then.
- **Night works where the tunnel has twin bores or a service bore**
  (Tiago, 27 Dec 2026). There a line that lies beside the traffic or under
  a sidewalk is laid in night closures (`BoreLineWorks.Night`,
  `BoreLines.NightWorks`): the tunnel is open by day and closed from 22:00
  to 05:00 (`night_works_from`, `night_works_to`, the usual window of night
  closures of road tunnels), one bore at a time where the half-open rule
  allows it (`HalfOpen`: twin bores of a road, a railway's bores with
  crossovers on each side), so with twin bores one bore stays open at
  night. A single bore with a service bore, and a railway's twin bores
  without crossovers, are closed whole at night. The works take three
  times the days (`night_works_factor`): a few hours' work a night between
  closing the bore and clearing it. So fibre through a 420 m twin-bore
  tunnel takes 7 nights in place of 3 days, and a cable through a 50 km
  twin-bore railway tunnel 750 nights with a bore open every night, in
  place of 250 days closed; the transmission cable through its service
  bore takes 250 days and closes nothing. Taking a line out goes the same
  way. A tunnel with one bore and no service bore stays as built: closed
  for the days by its length (`BoreLineWorks.Closed`). The tooltip says
  which: "These are night works: the tunnel is open by day, and half of it
  stays open at night." or "... open by day and closed at night."; the card
  then shows "Night works, half its lanes closed at night: 7 days left."
  (a railway's: "Night works in the tunnel: 7 days left."), the card under
  the pointer "Night works: half is closed at night", and `tunnel` "Night
  works, 7 days to go.". A ruleset with `night_works_factor = 0`, or with
  the same hour twice, has no night works: every such line closes its
  tunnel for the days.
  - Night works are road works with hours (`RoadWorks.NightFrom`,
    `NightTo`, `Open`; `RoadWorksSystem.Start` with two minutes of the day,
    `TunnelOperationsSystem.CloseForWorks`). `RoadWorksSystem` opens them in
    the morning and closes them at night, every game second by the
    calendar, the same on every machine, and `RoadWorksSystem.Closures`
    leaves a segment out while its night works are outside their hours. No
    such closure existed before: foot tunnels' night closing
    (`PathTunnelHours`) is the player's own opening hours, not works.
  - Where night works meet works that close the tunnel all day
    (maintenance, a renewal, a rebuilt lane, `tunnel close`), it is closed
    all day for as long as those take and at night only after
    (`RoadWorks.DayUntilMs`). A line ordered during such works so follows
    them: all day until they end, then its nights. Lanes rebuilt as tunnel
    works while a line's night works run ("Lanes in a tunnel that stands",
    #1758) close the tunnel all day for their own days only; the nights go
    on after and end that many days later.
  - At the calendar paces whose day lasts a few minutes only (a month or
    a quarter in an hour of play, `StreetClock.IsDecoupled`) the streets
    have no night, and night works close nothing, as foot tunnels stay
    open there; the works still take their days.
  - While any works are under way in a tunnel, night works too, it has no
    maintenance closure, renewal or fire, as before.
- **No works** where works take no time: the scenario editor, the
  instant-construction cheat (the price preview then shows no days), a
  ruleset whose pace is 0. Then the line is
  laid at once and nothing closes, as before. Lines chosen for a tunnel
  that is being drawn are built with it and add no days.
- **Saved** in `core.tunnels` with the tunnel: the lines being laid in v8,
  which of them are in the service bore and when its works end in v10. The
  closure itself is road works (`core.roadworks`, whose v2 keeps the hours
  of night works). A save from before v8
  has no line being laid; one from v8 or v9 keeps its lines waiting for the
  tunnel to open, as they did.

`tunnel lines` lists what the tunnel where the camera looks carries, what
lies under its sidewalks and what is being laid; `tunnel lines fibre` says
what laying or taking out that line would cost, how many days of works it
takes and what they do to the traffic (closed, night works, or nothing); `tunnel lines fibre on` and `tunnel lines gas off` do it
(`SetTunnelLineCommand`). A line that is the state's own work (a transmission
cable where the ruleset gives that layer to the state, asked of the state:
`BoreLines.StatePays`) costs the tunnel's owner nothing: the card and the
console show the price 0 and say "The state pays for it."

The tunnel's card is the only way (#1758). The utility tool, the mains
tool and a street's features page refuse to lay a tunnel line under a road
or track in a tunnel, or to take one out ("In a tunnel, lay lines from the
tunnel's card: the works close it.", `TunnelOperationsSystem.LineToolRefusal`
in `UtilityEditor.CheckRoadModule`). A rebuild of the road (the lane editor,
the road tool's upgrade) leaves the tunnel's lines as they are
(`TunnelOperationsSystem.KeepLines`) and changes the lanes; one that asks
for nothing but other lines is refused with the same words. The scenario
editor lays what the bores have room for, as before. A line of the same
kind in another size is still replaced by a rebuild.

### Drawn in the bore

Inside, the lines are on the walls over head height (2.3 m over the walkway
or the floor): each cable a run on brackets on the wall with the walkway,
each pipe a tube on the other wall, in the colours such lines have (blue
water, yellow gas, red medium voltage, orange fibre ducts, silver heating
pipes in a pair, the grid's three black cables side by side). Lines that lie
apart are drawn in the service bore, the rest in the first bore with
traffic; in a box's gallery they are behind the wall, and under a sidewalk
below its paving, so neither is drawn. A foot tunnel's lines
are under its paving and are not drawn, and a bore too low for a line over
head height leaves it out (`TunnelInsides.Lines`, `TunnelBore.Lines`).

### How they join the networks

The lines are the road's utility modules, so they join the networks at the
road's ends like any other road's, and a tunnel with low or medium voltage
powers itself once its lines reach the grid. Every network flows through
them: power, water, gas, district heating, fibre, telephone and cable TV
each join their own network at the portals, so a gate, plant or exchange
on one side of a hill serves the streets on the other.

Inside the bore a line is *enclosed*: it carries its network end to end but
nothing on the surface can tap it. Homes on a hill over the tunnel take no
service connection, no plant draws power from a cable in the bore, and only
the open approaches of a tunnelled road serve the buildings beside them
(`UtilitySystem`, each 20 m piece of a road's lines is checked against the
ground above it, and marked `Edge.Enclosed`). Utility galleries share the
model: a line routed through a gallery is enclosed except where the gallery
opens to the street.

Sewers and storm drains under a tunnelled road are not yet enclosed: the
drainage network still lets buildings over the bore connect to them.

## Saving and showing

Each tunnelled segment keeps `RoadTunnel` (method and layout), saved in the
`core.tunnels` section; v3 adds `Stretch`, set on segments split from their
approaches (the whole segment is in the tunnel), and v9 how its overhead line
is fixed to the roof (#1757). Older saves keep their
roads as built, one segment from approach to approach, its tunnel part found
from the ground above it. `UndergroundTunnels.IsInTunnel(em, segment)` says
whether a segment's lanes run in a tunnel (a tunnelled segment with its
`RoadTunnel`: the stretch, or in older saves the whole segment); the
presenter draws a stretch's portals at its ends unless another tunnelled
segment goes on from there (`PortalAtEnd`). The underground index holds one envelope per bore,
so the underground view draws twin bores side by side and clash checks see
both. How entrances and insides are drawn is in "How tunnels are drawn" below.
v7 adds `Sidewalks`: whether a road's tunnel has the road's sidewalks, none, or
(older saves) no choice kept (#1744, "Sidewalks in road tunnels").
v8 adds `LinesPending`: the utility lines being laid through a standing
tunnel while it is closed for those works (#1745, "Changing a tunnel that
stands"); none in older saves. v10 adds `LinesPendingApart` and
`LinesApartDoneMs`: which of them are being laid in the service bore, whose
works close nothing, and when those works end.

### Safety works along the tunnel (#226)

`TunnelWorks` (Core) places what `TunnelSafety` counts along each tunnel
run: cross-passages and stair shafts evenly between the portals (never more
than the exit spacing apart), ventilation shafts likewise but moved to the
nearest dry ground when their spot is under open water, lay-bys in pairs,
one each side. Each stretch is equipped on its own, from the road and the
ground (`UndergroundTunnels.Works`), so nothing new is saved.

| Works | Below ground | On the surface |
|---|---|---|
| Ventilation shaft | 8 m shaft from the crown up | fan house 16 x 12 m, 7 m high, louvres and an exhaust stack |
| Stair shaft (single bore) | 6 m shaft beside the bore, 2 m out, with an adit to it | exit house 7 x 7 m with a door |
| Cross-passage (twin bores) | 3 m wide passage from wall to wall; none in a box, whose cells share a wall | - |
| Lay-by | 40 m niche, 3.5 m deep, beside the bore | - |

`TunnelPresenter` draws the shafts, houses and passages; the fan house and
the exit house are models from `core.europe-underground`
(`tunnel-fan-house`: 12 m wide, 16 m long, 7 m to the roof and 13.5 m with
the stack; `tunnel-exit-house`: 7 x 7 m, 3.5 m to the ridge), placed on the
ground over the shaft with a concrete skirt below it, the fan house's long
side along the road and its stack at the +Z end, the exit house's door
towards the road. Boxes of the same sizes stand in while a model loads (or
without the package). The underground
index holds their envelopes (source `55 tunnel works`, owner the segment,
detail `TunnelWorks.Detail` plus the kind), so the underground view shows
and names them and basements, car parks and new tunnels are checked
against them.

### Junctions below ground (#1153)

Where two or more tunnels meet at a node below ground, one chamber encloses
the junction: a cavern mined round it when the tunnels were bored or
blasted (its roof arched, up to 5 m higher in the middle), a widened box when
any of them was dug as cut and cover or an immersed tube (flat roof). Two
tunnels running on within 30 degrees of straight have none.

`TunnelJunctions` (Core, tested by `TunnelJunctionsTests`) sizes it: each
tube reaches out from the node until it clears its neighbours (at right
angles, one neighbour's half-width; the narrower the angle, the further),
plus 1 m, but never past 45 % of its tunnel's length; the chamber is the
smallest rectangle round those tubes, from the lowest floor to the highest
roof. Each tube stops at its reach, inside the chamber, so they no longer
overlap. `UndergroundTunnels.ChamberAt` reads a built node; the chamber's
envelope is in the underground index with the road tunnels (owner the
lowest persistent id of its arms, detail `TunnelJunctions.Detail` plus the
kind), so the x-ray and slice views draw and name it, and clash checks see
it. Nothing is saved: it is derived from the roads.

A road that joins a tunnel below ground pays for the chamber with its own
tunnel: the plan beyond the tubes, mined (blasted in rock, dug in stages at
a bored tunnel's rate in soil) or dug from the surface between walls, with
slabs, for a box; the days of a face as wide as the chamber; and the
tunnel's fit-out (lighting, ventilation, safety) for that much more tunnel.
Joining a junction that has a chamber already, only its growth is paid. The
hint's price includes it.

The junction's plate (asphalt, or ballast where only track meets) is drawn at
the node's depth, not on the ground above it (`UndergroundTunnels.NodeBelowGround`).
`TunnelPresenter` lights the chamber with strips under its roof while a
tunnel meeting there has power.

## Wires and shared tunnels (#34)

A road tunnel for trolleybuses or trams has no masts: the wires hang from
brackets on the roof, lower than in the street (4.7 m for trolleybus wires,
4.5 m for tram contact wire, as in underpasses), with 0.4 m for hangers and
insulators above them; the bore's clear height grows to fit
(`TunnelProfiles.WiredClearance`, read by `UndergroundTunnels.NeedsOf`).
A railway's overhead line is fixed to the bore's roof by one of three
designs, lowered by the rules' `overhead_reduction`: see "The overhead line"
below (#1757). A street's wires in a road tunnel stay as here.

A tunnel stretch can carry a second cell beside its own (`structure add
<preset> right|left`): a railway beside a road, each joining its own network
at its portals. The cell is a tunnel segment of its own, opened when the
tunnel is; it pays three quarters of digging its own bore and none of the
fit-out, upkeep or power, which stay the tunnel's. See "Bridges and tunnels
carrying more than one kind of transport" in [ROADS.md](ROADS.md).

## Underground stations

A station box can be dug round a railway tunnel 9 to 60 m down, with stair
heads to the streets (issue #203): see "Underground stations" in
[TRANSIT.md](TRANSIT.md). Its envelope (kind `Station`) keeps other works
out; the running tunnels it was built round are its own, and so is a
railway tunnel laid later that runs through the box at its rails' level
between the platforms (`UndergroundStations.RunsThrough`, #16: "A metro
underground" in TRANSIT.md). The underground view draws the box open with
its platforms and the trains below ground.

## Forms, floating tunnels and entrances (#1679)

A tunnel has a form (`TunnelForm`, `Core/Underground/TunnelForms.cs`), picked by the game or asked for with `road form`.

| Form | What it is | Where |
| --- | --- | --- |
| Plain | Bores for the road or track alone | Everywhere |
| Service bore | A 4.8 m bore between twin bores, or beside a single one, as in the Channel Tunnel. Cross-passages lead to it and it replaces the escape gallery. In a box it is a 3 m passage between the two cells. | Roads and railways; not afloat; a box needs two cells |
| Shared box | One box with a road and a railway side by side and one wall between, as at Øresund | Made with `structure add` beside a tunnel dug from the surface or sunk; beside a bored one the new line gets a bore of its own |
| Two decks | One bore or box with a carriageway over the other, as the A86 Duplex and the Eurasia Tunnel. 3 m of clear height, vehicles up to 2.8 m, 70 km/h. | Divided roads (four lanes, or a median), bored or as a box |
| Flat arch | One wide arch, its rise 0.45 of half its width, at most 25 m wide | Blasted in rock |

### What each way can have

The road tool's menus show a choice only for a road, path or track that can have it, and grey it with the reason on mouse-over when it
cannot be had with what else is chosen (#1763, `UndergroundTunnels.Offers.cs`: `CanHave`, `FormRefusal`, `FittingRefusal`, `LineRefusal`,
`WaterRefusal`). The reasons are the planner's own. A choice the way in hand cannot have is kept for one that can: a click on another
choice changes that one alone (`TunnelWish.With`).

| Choice | Not shown for | Grey, for example |
| --- | --- | --- |
| Twin bores | Paths, one-way roads, single track | |
| Service bore | Paths | In a box of one cell |
| Two decks | Undivided roads; roads with buses, trams or wires; paths; railways | With twin bores |
| Flat arch | | One bore wider than 25 m, or a method that does not blast |
| Relief ducts | All but fast lines of two tracks or more | In a box, or with one bore |
| Cooling | Roads, paths, vacuum tubes | |
| Wide bores for car shuttles | All but commuter, main and fast lines | Two tracks in one bore, too close for two shuttles to pass |
| Immersed tube, floating tunnel | | No open water within 3 km of the middle of the view |
| A utility line | | No room or no place for it with the lines chosen before it |

A choice stays with the tool. For a road in hand that cannot have it the game's own pick is built (`UndergroundTunnels.Fitting`), so two
decks chosen for an avenue do not refuse the path drawn next, and are there again with the next avenue. Track is drawn with the same rows:
they go with the Rail tab too (`Hud.GoesWithTrack`).

`TunnelMatrixDesignTests` goes through every shipped road, path, tram, busway, railway, maglev and vacuum tube preset, roads with the
street's supplements and a path of the player's own: each has a tunnel by every method on land, each design offered can be dug, each line
offered is carried, each goes straight into a hillside and down a cutting, and each keeps to its slopes. `TunnelMatrixEcsTests` builds them
in a world, which takes a second or so each: of the roads and paths and of each kind of railway one of every shape of tunnel (what runs in
it, tracks, wire, bores, decks, width: `TunnelMatrix.Shapes`) through short hills, and one of every set of slope limits. New presets are in
both by themselves. One thing alone is left out: the glass-topped vacuum
tube (`TunnelMatrix.Excluded`), which is for the open air; the closed tube is laid below.

### Which form the game picks

Left to the game, main, high-speed and maglev lines from 30 km get a service bore when bored or blasted. Everything else gets plain bores. A method that cannot have the form says why, and the game recommends another.

Tunnels saved before forms were kept have plain bores.

### Floating tunnels

`road dig floating`. A tube hanging in open water at least 100 m deep, 25 m under the surface for ships and 5 m clear of the bed. Its ends are bored in the ground or dug from the surface; at most 400 m in one piece may lie between the ground and the open water. Cables hold it in water up to 600 m deep, floats in deeper water; `road mooring` picks. No floating tunnel has ever been built, so all its prices are estimates.

A road drawn across deep water with this method dives to the depth ships need, not under the bed.

### Entrances

Each end gets its own entrance, by the slope of the ground (over the 20 m inwards, or of the face the mouth stands in where that is steeper, so a low cliff counts as one), the ground there, and whether the first 50 m are dug from the surface. `road portals` sets the player's own. An end that goes on into another tunnel has no entrance and costs nothing. Neither has a dead end 2 m or more below the ground (a tunnel drawn with its end down there and not built on yet, `UndergroundTunnels.PortalAtEnd`): the bore ends in a wall there, and no entrance is drawn, kept up or lit. Roads from 80 km/h in tunnels from 1 km get daylight screens.

A vacuum tube gets a sealed collar, and in a steep rock face entered straight the bare face; the player may also give it a sloped
entrance or a box and ramp. Each has the steel ring that seals the tube. It has no hood, screens or arch: no air is pushed out, no
driver looks out, and its collar is its plain wall. The ramp in the street is offered to every street and road, not only to trams
and bus roads; the game picks it by itself only for a tram whose track runs in the street.

### Where a mouth stands

`TunnelMouthPlacing` (Core, Unity-free, #1763) says for each mouth how the line comes to it:

- **Down a cutting**: the mouth is where the whole bore has its cover (`TunnelFrom`). The first metres of a tunnel are dug as a box
  whatever the method, since a machine or a blast needs more ground over it than there is, so this depth is the box's for all methods.
- **Straight into the hillside**: the mouth is at the hill's foot, where the road or rails are 1 m under the ground, and nothing is cut
  before it. From there to where the bore has its cover the tunnel is a box standing out of the slope with earth laid over it
  (`MouthPlace.BuiltOut`): priced as one, and no reason against a boring machine or blasting for the rest.
  A road's grading digs the ground past its ends down towards its own level (at most 20 % up from there); over such a mouth it leaves the
  hillside alone, from 2.5 m behind it (`HillOverMouth`), for the road built with it and for one that comes to it later.

**The game picks** straight where the hillside's face rises at least 1:2 along the line, no more steeply across the line than along
it, and the box would stand out at most 40 m (60 m before a tunnel that is a box all the way). The face is judged from the point with full
cover down to the foot, metre by metre, so a cliff of 12 m with a flat top is as much a cliff as one of 30 m. What the ground is made of
does not matter for this; it decides which entrance is built. Elsewhere there is a cutting. On a slope of 1:1 that saves a level cutting
as long as the mouth would be deep: 8.6 m for a main line, 12.6 m for a high-speed line, 20.4 m for a maglev.

**The player may switch it** at each mouth, from 1:4 and up to twice as steep across the line: the row of pictures over the entrances
in the road tool (`road mouths`), and the pair of buttons over the entrances on the tunnel's card (`tunnel mouth`). An entrance asked for as
a box and ramp or a ramp in the street comes with its cutting unless the player says otherwise. What is asked for holds for the first and the last
mouth of the road drawn; where it comes up between two tunnels, at a level junction for instance, the game picks those mouths. What the ground cannot give is refused with the reason: it is
too flat, the line runs along the hillside, too much would stand out, a junction or another tunnel is nearer than 9 m, or water lies before
it. The numbers are `tunnels.mouths` in the ruleset ([RULESETS.md](RULESETS.md)).

Any line with tunnels can use it: `PlaceAll` takes the route, where it is deep enough for a tunnel, that depth, the method and the
ground, and gives back each tunnel from mouth to mouth.

### Two decks in traffic

Forward traffic runs on the lower deck, backward traffic on the upper one, both on the tunnel's axis. Outside the two carriageways are side by side at one height. The change happens inside the tunnel, at each mouth:

1. The upper carriageway climbs beside the lower one by the deck's rise (about 3.7 m). It never gets steeper than the road's tunnels may be ("How steep"), the tunnel's own slope included: at the slope for any length or, where that takes more room than there is, at that of a short ramp. Nor does it bend tighter than a 1,500 m crest (an estimate): about 180 m.
2. Then both move across onto the axis, over the speed in km/h times the root of a third of the metres moved, the usual length for a lane shift.

A plan is refused when the tunnel is too short or too steep for this at both ends, when the road is not divided, or when it has bus lanes, trams or overhead wires. No road can join a two-deck tunnel between its mouths, and no toll or crossing can be put there. A tunnel already built that no longer has the room has its ramps shortened.

`DeckLayout` (`Core/Underground/TunnelDecks.cs`) holds the lines of both decks. `LaneNetworkBuilder` puts the lanes on them (`NetLane.Path`), once, when the lanes are rebuilt; traffic, picking, arrows and the drawn road read them from there. `LaneNetwork.Decks` has them by segment. A tunnel of several segments, as under a river, is laid out as one.

Lorries and buses do not route through: their lanes are closed to them as by a lorry ban. Vans count as cars and fit. Every heavy vehicle is taken to be over the limit; fire engines and refuse lorries, which drive as cars, go round by the lane's own height limit (`Lane.MaxHeight`). `TunnelDecks.HeightLine` gives the line for a card; the road inspector and `tunnel` in the console show it.

### A tunnel built by the state

A request to the state keeps the whole tunnel wish, the dig method and the bore layout (payload `state.works`, politics save version 18). Older requests leave them to the game, as before.

### Dig prices against real tunnels

Changed: boring in soil from 900 to 600 € a m³ and in soft rock from 800 to 550 €; blasting in soft rock from 450 to 500 €; immersed elements from 900 to 750 € a m³ of their true outside. Cut and cover, boring and blasting in hard rock are unchanged. Tunnels already built keep what they cost.

Millions of euros a kilometre in today's money, against what the game asks for a tunnel of the same length and lanes (`TunnelFormsTests.DiggingCostsAboutWhatRealTunnelsDid`). The sources and the original prices are in the comment of `DigRates`.

| Tunnel | Real | Game |
| --- | --- | --- |
| Westerschelde, 2+2, bored in soil | 172 | 244 |
| Katzenberg, two tracks, bored | 97 | 121 |
| HS2's guide, two tracks, bored in soft ground | 118 | 132 |
| Rennsteig, 2+2, blasted | 49 | 99 |
| Hamburg-Altona, 4+4, cut and cover, with the motorway's widening | 354 | 252 |
| Warnow, 2+2, immersed, 790 m | 527 | 294 |
| Drogden, scaled to 2+2 without its railway, immersed | 185 | 235 |

The game's road bores are larger than most (4.7 m of clear height, fans, a walkway each side), which is most of the difference at Westerschelde and Rennsteig.

Old prices were brought to today by construction costs: about 2.0 times from 1995-99, 1.85 from 2003, 1.65 from 2007, 1.5 from 2012 and 1.4 from 2015. These factors are estimates.

## Sidewalks in road tunnels (#1744)

A road with sidewalks has its tunnel with them or without (`TunnelSidewalks`, `TunnelSidewalkRules` in
`Core/Underground/TunnelSidewalks.cs`). A new tunnel is as its road: the sidewalks go on inside unless the player
switches them off. The choice is for roads, bus roads and tram streets that have a sidewalk and a strip for
vehicles; a foot tunnel is its walkways, and a railway has none.

| | With the road's sidewalks | Without |
| --- | --- | --- |
| Bores | Wider: each sidewalk takes the place of the 1 m walkway of its side, as wide as the road has it, with the strips between it and the lanes. Of twin bores each has the sidewalk of its side (both bores are alike, so the wider one counts). | As for the moving strips and what lies between them, with the 1 m walkways |
| Price | The wider bore is dug at the method's own price, so the tunnel is dearer | As before |
| Upkeep | The bores' upkeep grows by the share their inside is wider than the traffic lanes alone need (`UpkeepExtraCents`) | The same share, for the strips between the lanes |
| Drawn | The bore goes round the sidewalks, which are raised behind their kerbs as on the street; no raised walkway on a side with a sidewalk | The sidewalks end at the mouths, behind the lining |
| People on foot | Walk through on the sidewalks | The tunnel's sidewalks are closed: nobody walks in, and routes on foot go another way. At each mouth the street's two sidewalks are joined by a crossing. |

**Every strip counts** (Tiago, 27 Dec 2026: the bore is priced as it is drawn). The bore is dug, priced and kept
for all the tunnel carries inside, not for its traffic lanes alone (`TunnelStrips` in
`Core/Underground/TunnelStrips.cs`, `UndergroundTunnels.NeedsOf`, `RoadTunnelNeeds.Carried`):

- From the outer edge of its outermost strip for vehicles or bicycles on one side to that on the other: the
  traffic, bus and tram lanes, cycle lanes, a turn lane, and everything between them (a median, parking,
  planting). The 0.5 m edge strips and the walkways come on top, as before.
- With the road's sidewalks: on each side also from the last moving strip out to the far edge of the sidewalk,
  so the sidewalk and what lies between it and the lanes (kerb parking, a row of trees, a buffer).
- Without sidewalks, strips outside the last moving strip (kerb parking, a verge) end at the mouths with the
  sidewalks: they are not in the bore and not paid for.
- Twin bores have a direction each: the strips of that direction, the wider of the two, and a median between the
  directions is the ground between the bores. Where the directions are not side by side (a shared turn lane),
  each bore is taken as half of it all.
- A path's underpass is as wide as its strips for walking and cycling and what lies between them.
- The upkeep grows by the share the inside is wider than the traffic lanes alone would need (`UpkeepExtraCents`
  against `UndergroundTunnels.LanesOnly`), for every such strip and for the sidewalks alike. The share is taken
  bore by bore (`WidthShare`: one bore's inside against one bore's for the lanes alone) and charged for every bore
  the tunnel has. The base upkeep counts each bore already, so a second bore kept as dug where the lanes alone
  would have one (#1758) is paid for once, not once more here.

So the envelope of a local street with kerb parking and sidewalks (2.5 + 2.2 + 3.25 + 3.25 + 2.2 + 2.5 m) is
16.9 m across (6.5 m of lanes, 0.5 m at each edge, 4.7 m on each side) where its lanes and sidewalks alone had
12.5 m; without its sidewalks it is 9.5 m as before, the parking ending at the mouths.

**Tunnels built before this stay as they were dug** (Tiago, 27 Dec 2026: they keep the price they were dug at).
Bores are worked out from the road, not kept, so the tunnels of a city saved before this rule are marked when it
is loaded (`TunnelDugBore.Pinned` on `RoadTunnel.Dug`), and a marked tunnel is measured by the rule of then, kept
by name for this alone (`TunnelStrips.Before`, `PathBefore`): the traffic lanes alone, with its sidewalks' own
width where it has room for them, and a path's strips added up. So its bores, its upkeep, its room below ground
(the clash check), the chamber or cavern where it meets others, its entrances and its room for lines are what they
were, nothing is billed, and works on its sidewalks are priced as they were. It is drawn as it always was, the
bore going round every strip that moves.

- **Which tunnels.** `core.tunnel-bores` is written by every city that has a tunnel. A save with tunnels and
  without that section is from before the rule: every tunnel in it is marked, whatever its sidewalks
  (`Unchosen`, as the road, none), finished or still being built. The mark is saved, so it holds through later
  saves. A tunnel built since is never marked.
- **Once more** (#1763). The first version of the section is from before a railway's bores were sized for its loading
  gauge, all its tracks and the air of fast trains across as well as up, before a road with a hard shoulder had
  lay-bys, before a road for buses alone could be one way, and before two decks climbed by the limits in "How steep".
  Reading one marks **every** tunnel in it, roads and railways alike, by the rules of then
  (`TunnelDugRule.BeforeLoadingGauge`; those of before every strip counted are `BeforeStrips`): they keep the bores,
  ramps, contact wire, equipment, upkeep and room they had. The mark in version 2 says which rules.
- **Its lanes later** ("Lanes in a tunnel that stands" below, `TunnelLaneChanges.ChangePinned`). It holds the
  strips it carries: a change that needs no more than they do by today's rule, nor more than its bores by the
  rule of then, is an ordinary rebuild, and the tunnel stays as dug and marked (narrower lanes, the parking made
  a row of trees). A change that needs more is tunnel works **from the bores as they stand** to the ones today's
  rule gives the new lanes, so the strips nobody paid a bore for are paid for then: a cycle lane added beside
  the parking, or the parking made traffic lanes (no wider across, but four lanes had a wider bore by the rule
  of then too). After such works the mark is gone and it is a tunnel like any other; so it is once its bores
  hold its lanes by today's rule, but where that would give it lay-bys nobody paid for
  (`TunnelLaneChanges.Stays`).

**Where it is chosen.** While drawing in tunnel mode the roads menu has a row with two pictures, shown only when
the road in hand has sidewalks: footprints (as the road) and a ban sign (none). `road tunnel-sidewalks [road|none]`
does the same from the console. The road tool's hint says which the tunnel gets, and its price and upkeep are for
that bore. It travels with the build command in `TunnelWish.NoSidewalks`.

**Two decks** have no room for sidewalks: such a tunnel is built without them, the row is hidden, and they cannot
be added later.

**A built tunnel** shows the same two pictures on its card, the one it has selected, the other with its price and
days on mouse-over (`SetTunnelSidewalksCommand`, `roads.build`; `tunnel sidewalks [road|none]` from the console;
`TunnelOperationsSystem.PriceSidewalks`, `SetSidewalks`). It is paid at once by the road's owner, the tunnel is
closed for the works (half at a time where two lanes each way or twin bores allow it), and the lanes change at once.
The days below are the realistic ones: they follow the game's construction speed like all building
(`ConstructionSpeeds.NowDays` in `PriceSidewalks`), on the card and in the console too, and with the
instant-construction cheat there are none and nothing closes. Works under way keep their days when the speed is
changed.

- Taking the sidewalks out is priced as rebuilding those strips of the road (`RoadCosts.Upgrade`), and takes the
  days of such a rebuild (`RoadWorksRules.RebuildDays`).
- Putting them in costs the same rebuild and the widening of the bores (`WidenCents`, `WidenSetupCents`,
  `WidenDays`): the ground between the narrow and the wide bores at the dig method's own price a cubic metre in the
  ground there, a box's wider slabs, and the method set up again (a boring machine with its shafts, or a blasting
  site), once for the tunnel. The days are the method's set-up and its pace in that ground, a quarter longer when
  half stays open.
- An immersed tube and a floating tunnel cannot be made wider, and a tunnel with two decks has no room. An old
  tunnel that is one piece with its approaches (from a save before #224) is refused: build it again.
- Bores that must grow are checked below ground as bores that grow for wider lanes are (#1758,
  `TunnelOperationsSystem.WideningProblem`, the table under "Lanes in a tunnel that stands"): not into a
  basement, a car park, another tunnel or a station ("Runs into an underground car park."), not where the tunnel
  meets others below ground, shares its box with the line beside it or has a hall for platforms. Utility lines of
  others in the way are moved, at their price, which is in the price shown. A refusal shows no price or days.
- Bores kept as dug that hold the sidewalks already (`RoadTunnel.Dug`: sidewalks taken out of a tunnel built
  with them and then the lanes changed, or bores dug for a wider road) are not widened: putting the sidewalks
  back is the rebuild of the strips alone, in a rebuild's days, with no dig and no set-up. So an immersed tube
  gets its sidewalks back where its bores hold them, and only there.
- Works that widen the bores are road works of the kind a widening for lanes is (`RoadWorksKind.TunnelWidening`):
  the dig method they set up serves lanes widened in the tunnel meanwhile. Taking sidewalks out, or putting them
  into bores that hold them, is `TunnelMaintenance` as before.
- The sidewalks cannot be taken out while a gas main or a transmission cable lies in the trench under them (#1745,
  "Under a sidewalk" above): the price preview says "A gas main lies under the sidewalks. Take it out of the tunnel
  first." and the command refuses. The player takes the line out, then the sidewalks.

**Saved cities.** `RoadTunnel.Sidewalks` is saved in `core.tunnels` v7. A tunnel from an older save has no choice
kept (`Unchosen`): people go on walking through it, its bores are sized, priced and kept as they were dug, and
nothing is billed. It is drawn with its bore round the sidewalks. On its card it shows as having sidewalks; taking
them out is priced as above, and putting them back afterwards widens the bores at the full price. Roundabouts
below ground and lines added to a shared tunnel are `Unchosen` as well.

The same holds for the strips between the lanes and the sidewalks: a tunnel from a save made before every strip
counted, chosen or `Unchosen`, keeps the bore of the rule of then (the lanes alone, and the sidewalks where it
has room for them), with its upkeep and its room below ground, and putting its sidewalks back widens it for the
sidewalks alone, as it did ("Tunnels built before this stay as they were dug" above).

## Lanes in a tunnel that stands (#1758)

The lane editor, the road tool's upgrade and every other change of a built road's cross-section go through
`RoadNetworkEditor.SetCrossSection`, which asks the tunnel first (`TunnelOperationsSystem.PlanLanes`, the rules in
`Core/Underground/TunnelLaneChanges.cs`). Tiago's rules of 27 Dec 2026:

| The new lanes | What it is | Price and works |
| --- | --- | --- |
| Need the bores that are dug | As on any road | The road's rebuild price and its road works |
| Need less (narrower or fewer strips) | As on any road; **the bores stay as dug** | The road's rebuild; nothing is paid back |
| Need more: wider, higher or more bores | **Tunnel works** | The road's rebuild and the works below; the tunnel is closed |
| Need equipment or safety works the rules price higher (another use, more lanes in bores that hold them) | **Tunnel works** | The same, without digging |

What the bores must hold is the whole cross-section the tunnel carries ("Every strip counts" above), with its
sidewalks where the tunnel keeps them. So widening a sidewalk of a tunnel built "as the road" is tunnel works, as
is adding sidewalks to a road that had none; in a tunnel without sidewalks they change nothing of the bore.

**The bores as dug.** Bores are worked out from the road, so a tunnel whose road got narrower keeps the ones it
was dug with in `RoadTunnel.Dug` (`TunnelDugBore`: number of bores, inside and outside sizes, spacing; and the
mark of a tunnel from before every strip counted, whose own need is told by the rule of then). They are
the tunnel's bores for everything: its volumes below ground, its entrances, its upkeep by width, the room for
lines, the cavern of a crossover dug at it (`UndergroundTunnels.BoresAt`), and what is drawn. The spare width is drawn as it is: the lining stands where it was dug, the lanes keep
their places on the road's centre line, and the floor between them and the raised walkway along each wall is
flat. A second bore that its lanes no longer need stays, with the lanes spread over both.
Widening the road again later costs only what goes beyond the dug bores. `Dug` is unset on every other tunnel.

**Tunnel works** are priced for the segment changed (`TunnelLanePlan`):

- the ground between the dug bores and the new ones at the dig method's price in the ground there, and a box's
  wider slabs: the same sum as the widening for sidewalks (`TunnelLaneChanges.WidenCents`,
  `TunnelSidewalkRules.WidenCents`), so nearly a new tunnel for the part added;
- the method set up again (a boring machine with its shafts, a blasting site), once in each whole tunnel: not
  while a widening is already under way in it, so the pieces of a whole street pay it once for each tunnel they
  run through. A widening is known by the works' kind, which it gives to whatever works it joins
  (`RoadWorksRules.Joined`): maintenance or line works under way do not hide it, and works that only fit the
  tunnel out are not taken for one;
- what the rules' equipment and safety works cost more for the tunnel with the new lanes and bores
  (`TunnelSafety.Equip` before and after, at this segment's share of the tunnel's length);
- each entrance the segment has, as wide as the new bores and at the new use's share
  (`TunnelEntranceWorks.PriceCents`), where that is more;
- utility lines of others in the way of the wider bores, moved at their price (`ClashCheck.Resolve`).

Nothing is paid back for less. The days are the method's set-up and pace in that ground, by the segment's length
(`WidenDays`), or a renewal's days where only equipment is fitted (`TunnelRenewal.Days`), the longer of the two,
a quarter longer with half open, and at the game's construction speed like every construction. In the scenario
editor nothing costs and nothing closes.

**What closes: the whole tunnel, for the changed piece's days.** A change is made piece by piece, as the lane
editor works everywhere ("This stretch" or "Whole street", one command a piece), and only the pieces changed are
widened and paid. But a tunnel is one closure: the whole tunnel (a metro's stretch between two stations) is closed
for the works, half at a time where two lanes each way, twin bores or a railway's crossovers allow it
(`CloseForWorks`, `HalfOpen`), as for its sidewalks and its lines. Works already under way in it go on first and
these follow, each piece adding its own days (as lines do, #1745; `RoadWorksSystem.StartAfter`). Night works
under way (a line laid at night) keep their nights: the tunnel is closed all day for the lane works' own days,
after the days of whatever closes it all day already, and at night only for the rest, which ends that many days
later. Sixty nights of line works and a widening of twenty days are twenty days closed and then the sixty
nights, not eighty days closed. The works are road works of their own kind: `RoadWorksKind.TunnelWidening`
("Tunnel being rebuilt for its lanes" on the card by the cursor) where bores are dug wider, and
`RoadWorksKind.TunnelRenewal` ("Tunnel equipment being renewed") where the tunnel is only fitted out for its
new lanes. The road's own rebuild is part of them: no lane is kept open at a price, so the lane editor's choice
between a lane open and the road closed is not offered for them.

**Shown before the rebuild.** The lane editor's price is the whole bill, and under it a note says "Tunnel works:
{price}, {n} days." with "It is closed meanwhile." or "Half of it stays open.", summed over the pieces of the whole
street; narrower lanes get "The tunnel stays as wide as it was dug."; a change that cannot be made shows why and
the rebuild button is off. The road tool's upgrade shows the same bill and days on the card by the cursor, or the
refusal (`RoadBills.TunnelPlan`, `RoadBills.RebuildCents`). The command checks the same sum against the city's
money and pays the works with the rebuild (`SetCrossSectionCommand.TunnelWorksCents`, `TunnelWorksDays`).

A rebuild of several pieces (a whole street in the road tool or the lane editor, the roads of an area) is
priced as its commands will charge it one after another (`RoadBills.TunnelRebuild`, `RoadBills.PieceCents`):
the set-up once in each whole tunnel, by the first piece widened there, and the area tool's check of the
city's money is made on that sum. The days shown are those of the tunnel closed longest: the pieces of one
tunnel follow one another, tunnels apart are worked on together. In the lane editor the traffic management of
keeping a lane open is shown for the pieces that are not tunnel works only (`RoadWorksRules.OpenRoadCents`, by
length), and not at all when every piece is.

**The tunnel's figures follow the lanes** at once, whatever the change (`TunnelOperationsSystem.ApplyLanes`): the
bores (and `Dug`), the price of its equipment, which is what a renewal costs, and of its entrances, by what the
rules give before and after (down as well as up, though only more is charged); its electric load; and the upkeep
of the whole tunnel, worked out again without waiting for the month's end. Its use, sidewalks walked or closed,
room for lines and dangerous-goods category are read from the road and the bores, so they follow by themselves.

**Refused**, with the reason in the lane editor and on the card by the cursor, and for every caller of
`SetCrossSection`:

| Change | Why |
| --- | --- |
| Vehicles in a path's underpass | It lies right under the street, too shallow: build a tunnel for them. With #1759 the lane editor cannot ask for it; the road tool's upgrade of a tunnelled path can. Not a road's tunnel that was made a street for people: see below |
| To or from a vacuum tube | A sealed pipe of its own |
| Any other lanes on two decks | The bore is made for its two carriageways |
| Wider in an immersed tube or a floating tunnel | As for sidewalks |
| Wider where the tunnel meets others below ground (a chamber, a roundabout's ring), in a box shared with the line beside it, or at a hall dug for platforms | Those are built round the bores as they are |
| Wider into a basement, a car park, another tunnel, a station or a landmark's foundations | As for a new tunnel (`UndergroundTunnels.WideningClash`), and the road tool marks where, as it does for a new one ([UNDERGROUND.md](design/UNDERGROUND.md), #2006); what the standing bores touch already does not count |
| Another use the tunnel's entrance is not for (a street ramp for cars, daylight screens for trams) | Give it another entrance first |
| Lanes the rules do not let in the tunnel (two-way traffic in one long bore, too steep for a road) | The rules' own words (`TunnelSafety.Equip`) |
| Sidewalks removed or narrowed over a gas main or a transmission cable in their trench; a line that may not lie beside the new traffic | #1745: take the line out first |
| Tunnel works on a tunnel still being built, or on an old tunnel that is one piece with its approaches | Finish it; build it again |

Every other change of use (road, bus road, tram street; one kind of railway to another) is works where the rules
price it higher, and an ordinary rebuild where they do not. A road's tunnel given to people on foot and bicycles
keeps its bores, and so takes vehicles again: where the bores kept as dug hold the new lanes
(`TunnelLaneChanges.UseProblem` with `Holds`), it is no underpass dug for people, and the change back, or the
undo of the change, is made like any other (nothing is dug; the equipment a road needs more is tunnel works).
An undo that a tunnel does refuse says why (`UndoNetworkEditCommand.Reason`) and leaves that piece as it is; when
it could take back nothing at all it stays the next step to undo (#2006, [UI.md](UI.md), "Undo").

**Saved** in a section of its own, `core.tunnel-bores` v2 (`TunnelBoresSaveSection`), by segment: an entry for
each tunnel that keeps bores as dug, or is marked with the older rules it was dug by (#1744 and #1763, above). Every city
with a tunnel writes the section, with no entries when no tunnel has one; a city without tunnels leaves it out
and saves as before. `core.tunnels` is unchanged.

**Limits.** The equipment is priced as if the whole tunnel had the changed piece's lanes, at that piece's share;
pieces changed one by one add up to the whole. A tunnel's bores, use and half-open rule are told by its first
segment (as everywhere in `TunnelOperationsSystem`), so a tunnel whose pieces differ is judged by that one. With
the instant-construction cheat nothing closes, and each piece pays the set-up (and is shown so). The dug bore is
drawn round the road's centre line, so a road narrowed on one side only has its spare room on both. The pieces of
a whole street are priced on the tunnel as it stands before any of them is changed: where an earlier piece's new
lanes change what the tunnel can keep open, a later piece's days can differ from those shown. Putting a road
back by undo into a tunnel made a street for people fits the tunnel out again without a bill for it, as an undo
bills nothing.

## The overhead line (#1757)

In the open a railway's contact wire hangs from a carrying wire about 1.2 m above it, on masts. That does not fit under
a tunnel's roof, so in a tunnel the line is fixed to the roof by one of three designs (`TunnelOverhead`,
`TunnelOverheadRules`, `TunnelOverheads` in `Core/Underground/TunnelOverhead.cs`). The contact wire runs lower than
outside: the kind's `contact_wire` less the rules' `overhead_reduction` (0.4 m), so 5.1 m above the rails on a main
line.

**The wire follows the trains** (`TunnelOverheads.WireHeight`, `TallestTrain`, `OverheadLine.Tallest`). 5.1 m is too
low where taller trains run, so the wire is never closer to the tallest train the bores are for than the rules'
`body_clearance` at the line's voltage. The tallest train is the tallest body of the gauge's loading gauge
(`RailRules.LoadingGaugeOf`; of dual-gauge track's two the taller) on a line whose trains come from the national network
(suburban, main line, high speed, rack), and the height of car shuttles where the bores are dug for those. It is the
train with its pantograph down (`body_height`, where the loading gauge's `height` counts a raised one). A tram's, a metro's and a guideway's trains
are the line's own, and standard gauge outside a region has no loading gauge: there the wire hangs as before.

| Trains | Tallest | Wire at 25 kV | Wire at 3 kV |
| --- | --- | --- | --- |
| None counted | | 5.1 m | 5.1 m |
| Iberian loading gauge | 4.7 m | 5.1 m | 5.1 m |
| 1520 mm loading gauge | 5.3 m | 5.57 m | 5.55 m |
| Car shuttles | 5.6 m | 5.87 m | 5.85 m |
| Stacked containers (North America) | 6.1 m | 6.37 m | 6.35 m |

The clearance is 0.25 m up to 3 kV and 0.27 m above. Both are what real railways leave: Russia's operating rules
(ПТЭ) let the wire come down to 5.55 m under 3 kV DC inside a structure, over trains of 5.3 m (5.675 m under 25 kV,
5.75 m in the open), and the Channel Tunnel's wire is 5.87 m above the rails, over shuttles of 5.6 m. No figure of
their own was found for 1.5 kV and 15 kV, which have their neighbours'.

**A tunnel keeps its bore.** In a standing tunnel the wire hangs where the tallest train needs it only where the
bore has the room for that under the design fitted (`TunnelOverheads.Hung`, `UndergroundTunnels.WireHeight`): a bore
dug for tunnel catenary and fitted with a conductor rail has. One that has not keeps the wire where it hung, as every
tunnel from an older save does whatever its room (`TunnelDugBore.Pinned`), and the
tunnel's card says "The contact wire hangs at 5.1 m: too low for this line's tallest trains (5.3 m). The tunnel
stays as it was dug." (`TunnelOverheads.WireTooLow`; `tunnel overhead` in the console says the same). What a design
needs and what a bore has are judged by the line as the bore was dug for it (`UndergroundTunnels.DugLine`).

**A new tunnel is dug for it** (#1763). `TunnelProfiles.Rail` sizes the bore for the wire over the line's tallest train
and the room of the design over that: with a conductor rail at 25 kV it is clear to 6.07 m on 1520 mm gauge and to
6.37 m for car shuttles, against 5.6 m on an ordinary main line, and its mouths lie as much deeper. A tunnel that stays
as it was dug before (`TunnelDugBore.Pinned`), or was dug for a line without wires, is judged as a standing one
(`UndergroundTunnels.DugForTallest`).

| Design | What it is | Room above the contact wire | Supports | Trains inside |
| --- | --- | --- | --- | --- |
| Overhead conductor rail | A rigid aluminium bar, 110 mm high, that clamps the contact wire; no carrying wire, no tension | 0.30 m up to 1.5 kV, 0.35 m at 3 kV, 0.42 m at 15 kV, 0.50 m at 25 kV | Every 10 m, every 8 m on lines faster than 160 km/h | 250 km/h at most |
| Tunnel catenary | The open line's wires made low: a carrying wire 0.75 m above the contact wire, on brackets that drop from the roof | 0.75 m and 0.25 / 0.30 / 0.35 / 0.45 m of air above the carrying wire | Every 40 m | No limit |
| Single wire on hangers | One contact wire on short hangers, as trams and trolleybuses have | 0.25 m | Every 12 m | 100 km/h at most |

All of these are the ruleset's `tunnels.overhead` (docs/RULESETS.md). **The clearances are the game's defaults, set to
look and price about right; they are not quoted from a standard.** Real electrical clearances depend on the voltage,
the standard in force and the railway, and a mod can set its own.

**What the game picks** (`TunnelOverheads.Pick`): no wires, nothing; a street's wires (tram street, trolleybus road)
and light rail, the single wire; a railway up to 250 km/h, the conductor rail; a faster railway, tunnel catenary. The
speed is the line's own limit.

**What the player may choose** (`TunnelOverheads.Problem`): a railway may have the conductor rail or tunnel catenary;
the single wire is for light rail and for railways up to 1.5 kV (`wire_max_volts`). A street's wires always hang as
single wires and have no choice. A design the line cannot have is built as the game's pick (`Built`).

**The bore** (`TunnelOverheads.ClearHeight`, `TunnelProfiles.Rail`) is as tall as the design needs over the wire
where it hangs, so over a taller train's wire it is taller by as much, and never lower
than tunnels were dug before the choice (the kind's `overhead_clearance` less `overhead_reduction`). With the default
rules the conductor rail and the single wire fit that bore on every railway the game has, so they dig the same bore at
the same price. Tunnel catenary digs taller: 6.3 m in place of 5.6 m above the rails on a 25 kV main line, 6.1 m at
1.5 kV, and the tunnel costs what that bore costs to dig. Two things soften that on fast lines:

- A high-speed line's bore is sized by the air its trains push, not by its wires. With the default rules its box
  comes out the same with either design, and its round bore is never dug smaller for a taller design (the track only
  sits lower in the circle). The game picks tunnel catenary there, so a high-speed tunnel's bores are the size they
  were.
- A tunnel must also lie a little deeper for a taller bore (`UndergroundTunnels.TunnelFrom`), where the road tool
  works out how deep it starts. The same depth decides where the new line passes under a road it crosses
  (`RoadNetworkEditor.DecideCrossing`, and the piers of a bridge above, `PierBlocks`): shallower than its own bore
  needs it is in an open cutting there, and a cutting does not pass under a street, so the crossing is refused as it
  is for any road drawn through another at the wrong height.

**The speed** (`TunnelOverheads.Slows`, `UndergroundTunnels.WithOverheadLimit`, read by the lane network): a line
faster than its tunnel's design allows runs at the design's limit inside, 250 km/h under a conductor rail and 100 km/h
under a single wire. The limit is on the tunnel's lanes only while the design is fitted; the line's own limit is kept,
and the bore's free area and its entrances' hoods are still sized for the line's own speed. A street's lanes for cars
are not slowed, only its tram lanes: a road with trolleybus wires and no tram track has nothing its wire holds back,
whatever it is signed at, and the tool says nothing of trains there (`OverheadLine.Kmh` is the fastest tram track's
limit, 0 without one).

**Where it is chosen.** While drawing a railway with overhead wires in tunnel mode, the tunnels menu has a row with
a picture for the game's pick and one for each design the line may have (`road tunnel-overhead
[auto|rail|catenary|wire]` from the console). The road tool's hint names the design the tunnel gets; when that holds
the line's trains back it says so in place of the name ("Overhead conductor rail: trains run at most 250 km/h
inside."). The price shown is for that bore. It travels with the build command in `TunnelWish.Overhead`.

**A built tunnel** shows a picture for each design its line may have on its card, the fitted one selected, the others
with their price and days on mouse-over, and a warning line while its design holds the line's trains back
(`SetTunnelOverheadCommand`, `roads.build`; `tunnel overhead [auto|rail|catenary|wire]` from the console;
`TunnelOperationsSystem.PriceOverhead`, `SetOverhead`).

- Fitting another design costs EUR 500 (conductor rail), 400 (tunnel catenary) or 200 (single wire) a metre of track,
  paid at once by the line's owner. These are estimates.
- It takes a day for every 150 m of tunnel at realistic construction speed, one at least, and follows the game's
  construction speed like other works (no days with instant construction). The tunnel is closed for those days, one
  bore at a time where maintenance closes it so (`HalfOpen`: twin bores, a railway's with crossovers to pass the closed
  one). The new design, and its speed limit, apply at once.
- A design that needs a taller bore than was dug is refused: "The bore is too low for that. Build the tunnel again for
  it." A tunnel dug for tunnel catenary can be fitted with a conductor rail and with catenary again later; one dug for
  a conductor rail cannot get catenary.
- Refused as well: while works are under way in the tunnel, and an old tunnel that is one piece with its approaches.
- Lines that join below ground are one tunnel on the card, each with the bore it was dug with, so each segment is
  judged by itself (`TunnelOverheads.Refit`, used for the price, the days and the change alike). A segment whose
  bore is too low for the design, or whose line cannot have it, keeps what it has and is not paid for; the others
  are fitted. A fast line dug for catenary gets its catenary back although a slower branch dug for a conductor rail
  joins it in the tunnel. The reason is given, and nothing is done, only when no segment has or can take the
  design. The card shows the design of the tunnel's first segment with wires.

**Drawn** (`OverheadWirePresenter`, `OverheadWirePresenter.Tunnels.cs`). In a railway's tunnel the wires are fixed to
the roof the bore really has there (`TunnelBoreRegistry`: its own bore, or the chamber or hall it runs through), never
through it; where the roof is lower than the design asks for, everything comes down under it. There are no masts, no
stagger and no pull-off arms inside.

- Conductor rail: a bar over each track with the contact wire under it, on posts with an insulator every 10 m.
- Tunnel catenary: the carrying wire close above the contact wire with droppers between, on a drop post with an
  insulator and a short arm every 40 m.
- Single wire: the contact wire on hangers with an insulator every 12 m; the open line's carrying wire ends at the
  mouth.

Everything under a roof is drawn as closed bodies (`UtilityMeshBuilder.AddBar`, `OverheadSpans.Bar`; posts and clamps
with their undersides): the bar, the wires, the catenary's arm, and a street's wires with their beam and hangers in a
road tunnel. In a tunnel they are looked at from below and from both sides. The open line's span
(`UtilityMeshBuilder.AddSpan`) is two bands, one facing up and one facing the right of the way it runs, which from
below or from the left show nothing: so a conductor rail was a solid body over one track and two thin lines over the
other. Wires in the open are still drawn as spans.

What hangs in the wires where tracks part or cross in a tunnel (a section insulator, a crossing piece, a tram's
frog, a neutral section between two power systems) hangs at the contact wire as it is drawn there
(`TunnelOverheads.HeightOnWire`), not at the open line's height: under a metro's roof that is 3.9 m above the rails,
not 5.5 m.

The supports follow curves and slopes, since each is placed and measured where it stands. The open line's last mast
stands 30 m before each mouth (`transition`), and over that span the wires come down from the open line's height to
the tunnel's; a hood before the mouth counts as tunnel. Trains' pantographs are not drawn following the wire: they
stay at their own height.

**Saved cities.** `RoadTunnel.Overhead` (the design fitted) and `RoadTunnel.OverheadBore` (the one the bores were dug
for) are saved in `core.tunnels` v9. A tunnel from an older save has neither (`Unchosen`): its bores are sized, priced
and kept as they were dug, its trains keep their speed, and nothing is billed. It is drawn with a conductor rail, or
with single wires on light rail. On its card the player can keep that as its design at no cost and without works; from
then on its speed limit applies. A line that got its wires after its tunnel was dug, tracks added to a shared tunnel
and roundabouts below ground are `Unchosen` as well.

## Roundabouts, slip roads and crossovers below ground (#1679)

### Roundabouts

A roundabout can lie in a tunnel, as in the Eysturoy tunnel (Faroe Islands) and at Karmøy (Norway). Its ring is level.

- **On a tunnel or a junction of tunnels**: the roundabout tool finds the tunnel under the point when no road on the ground is there. `BuildRoundaboutCommand.Depth` (metres below the ground) picks the level where several lie over each other.
- **Anew**: a depth where there is no tunnel puts a ring there; tunnels drawn to it later join it.
- **What is dug** (`Core/Underground/RoundaboutCaverns.cs`): a cavern round a pillar of rock where there is rock from its floor to well over its crown; else, dry and shallow enough for cut and cover, a concrete box, round an island of ground or, when that is small, dug out whole with columns.
- **Refused, with the reason**: too soft and deep, too little ground or rock over it, under water without enough rock, something else in its way, or tunnels that would get too steep to reach the level ring. Lines in the way are moved at a price.
- **Price, days, upkeep and power**: one bill for the cavern, shared over the ring's segments by length (`RoadTunnel` with `Part`). Fans come from the length at which the tunnel rules ask for ventilation, an emergency exit (a shaft, or a gallery where it is too deep) from the length at which they ask for exits.
- The ring has a kerb strip instead of a pavement when none of its tunnels has a pavement.
- **The tunnels it cuts** keep their mouths, the works under way on them and their fittings, on the pieces left outside the ring.
- **Undo** within the undo minute, for its builder only. The tunnels it cut are laid as they were, mouths and works too; when works on an entrance
  or fittings of theirs began or ended since, the roundabout is not undone. What was set at the far junctions for those tunnels alone (lane rules, signal stages) is not put back. A ring that took another ring's place is not undone.

### Slip roads

A ramp that leaves or joins a tunnel at less than 30° gets a cavern that widens along it until the tubes part (at most 250 m), not a long rectangle. Its slope limit is that of a road, 5 % and 7 % for a short ramp ("How steep"); the two slip road presets (`core.slip-road`, `core.slip-road-two-lanes`) are slip roads to the rules, with the motorway's look and 60 km/h. It is drawn with the road tool in tunnel mode, to its own entrance or to another tunnel.

### Railway crossovers and branches

- `BuildTunnelCrossoverCommand(point)` lays a scissors crossover in a railway tunnel with two tracks. Twin bores get a cavern between them (a box when they were dug from the surface); two tracks in one bore need none. Both tracks are closed while the switches go in. The line's owner pays.
- `TunnelLine.Of(em, segments)` reads a tunnel's crossovers; `KeepsOneOpen(at, out from, out to)` says between which two one track stays open while the other is closed.
- Turnouts for a branch are the ordinary track junctions; below ground they get the same flared cavern as slip roads.
- Undo as for roundabouts; the tunnel stays cut in two where the crossover was. The works that were laying it stop, unless they have become works on the tunnel's utility lines too (night works, or works a line being laid beside the track waits for, `TunnelOperationsSystem.WorksOnLines`): those are left to run (#1745).

### Ordinary junctions

- Lights, give-way rules, lane connections and stages work as on the ground.
- **Crossings**: none where the tunnels have no pavements. Where they do, no zebra of the game's own at a junction without lights: people cross without one. A crossing the player marks, or one with lights, is painted.
- **Turn pockets** are not added in tunnels: between twin bores the median is rock.
- **Changing lanes** is allowed over the last 300 m (estimate) before a junction of three or more roads, or drivers could not reach the lane of their turn. Everywhere else the tunnel rules' solid line holds.
- **Speed**: at most 60 km/h over the last 150 m (estimates) before lights, a roundabout or a line to give way at. Not for traffic with the right of way, nor where roads fork and join without stopping.
- Signals stand at the road's height in tunnels and on bridges, not on the ground above or below.

### Estimates

The least rock over a cavern for its span, the least pillar and island, the 300 m, 150 m and 60 km/h on the way to a junction, 10 m of plain track beside a crossover, and 14 days of works on its switches.

## Tunnels of other transport (#1679)

A funicular, a monorail and a canal tunnel keep their tunnels on their own entity (`LineTunnels`): pieces of bore with
their entrances, price, equipment and works. They use the same ground, water, dig methods, prices, days, clash checks,
upkeep rules and tunnel view as roads and railways. The approaches are graded as open cuttings down to each entrance; a
road or railway in the way of a cutting, or water, refuses the line. A line does not run while its tunnels are dug.
Equipment is renewed when the rules say so. Electricity is booked with the upkeep. A line laid deep, but nowhere deep
enough for a tunnel, runs in a cutting all along.

### What can be picked (#1763)

`LineTunnelWish` goes with the command that builds the line; everything left alone is picked by the game.

- **Dig method**: cut and cover, boring machine, drill and blast or immersed tube.
- **Bores**: a monorail may have one bore for both beams, a bore for each, or a service bore beside them. A funicular and
  a canal have one bore. All three may have the wide flat arch, which is blasted in rock.
- **Entrance at each end**, by itself: headwall, sloped, cliff face, open box or arch. "First" is the end where drawing starts.
- **Way to each entrance**: down a cutting, straight into the hillside, or as the ground suggests. The rule is that of
  every tunnel (`TunnelMouthPlacing`, "Where a mouth stands"), with the same refusals. A station above ground keeps its place: no
  entrance moves into it. Water before the hillside does not matter to a canal. Where the box stands out of the hillside,
  a road, a building or another line is in its way, as in a cutting.
- **Grade of a monorail's ways down**: the steepest its type climbs, or three quarters, half or a quarter of that. The
  console takes any share from 10 per cent. A funicular's grade follows from its depths. Where the straight way through a
  hill is steeper than the slope picked, the tool says so instead of leading the line over the hill.
- **Walls** along the cuttings instead of slopes. They are priced and kept as a road's walls, and go with the line.
- **Utility lines** (funicular, monorail): the twelve lines of "Services", with the same room, safety rules and prices.

A line may have several tunnels; each is built by the same wish. The tools have a row for each choice while the tunnel
option is lit, and the console takes the words after `with`. What the line cannot have with the rest is grey with the
planner's own reason (`LineTunnelOffers`), as in the road tool: a flat arch with a method that does not blast, a tube
sunk where there is no open water near, and a gas main, a transmission cable or a 60 kV cable in bores without a place
apart from the trains, which a funicular never has. A flat arch picked before the method waits until the method can dig it.

### Changing a finished one (#1763)

A click over the tunnel opens its card (`LineTunnelInspector`): length, method, works, upkeep, age of the equipment, the
entrances and the lines. `linetunnel` does the same in the console.

- `SetLineTunnelEntranceCommand` builds another entrance at the end nearer a point, at the prices and days of every
  tunnel's ("Changing entrances and fittings"). The line runs on.
- `SetLineTunnelMouthCommand` changes how the line comes to that end, at the prices and days of a road's tunnel (`tunnels.mouths`):
  the tunnel is built on to the hill's foot and the earth put back, or its first metres are taken down and a cutting dug.
  The line runs on. It is refused for what a road's is ("What the works touch" there), and where a passing loop or a station
  cavern begins less than 12 m behind the new entrance. Pipes and cables in the way are moved at their price. Walls of a cutting that is filled in go; a new cutting has slopes.
- `SetLineTunnelLineCommand` lays a line through or takes it out, as `SetTunnelLineCommand` does. One bore: the line is
  closed for the works. Twin bores: night works. Service bore, for the lines in it: nothing closes. The closure is of the
  whole funicular or monorail (`LineTunnelClosure`), not of one tunnel, and not half at a time.
- Bores, dig method and depth cannot be changed: take the line up and build it again.

These tunnels have no junctions to join the networks at. Each end of a line joins the nearest main, cable or sewer of its
own kind and voltage or pressure within `tunnels.lines.join_reach` (60 m); with none there it carries nothing. Nothing
over the tunnel taps it. Two tunnels of one line are not joined to each other in the open between them.

A shift in the bore (a passing loop, a station cavern) is priced by its extra cross-section: an estimate.

### Funiculars

- Each station and each bend may lie at a depth, so the line can end inside the hill or go right through it.
- The grade is even between those points; the line must climb all the way, within its type's steepest grade. The depth
  chosen in the menu is kept by each click, so it can change from one point to the next; a bend with the same depth on
  both sides of it does not change the grade.
- Its cuttings are priced by the ground dug, as a monorail's and a canal's are.
- The passing loop may be below ground, in a wider bore. A station 5 m down or more has an entrance building, stairs and a
  lift, priced as two exit shafts. 60 m is the deepest.
- Street funiculars never go into a tunnel: the menu has no such row for them, and the command says why.

### Monorails

- Between two stations the beam goes straight on through a hill, or dives under the lowest ground between them.
- Each stretch between two stations has its own depth, or none: the one lit in the menu when the second station is clicked.
- Both beams share one bore unless twin bores are picked. No piers stand in the tunnel or in its cuttings.
- Stations may lie below ground, one by one ([below](#monorail-stations-below-ground)). No switch, branch or depot can
  leave a beam that runs in the ground, and a line with a tunnel has stations of its own at both ends.
- A line too dear for the city can be asked of the state with its tunnels.

### Canals

- A canal tunnel joins two still waters whose levels differ by 0.3 m at most, for boats up to a waterway class (CEMT I to Va).
- Boats go one way at a time in turns; a tunnel made for two lets them pass. One way at a time, 3 km is the longest.
- It carries no utility lines, by decision (#1763). Its water is level by nature, so it has no gradient to choose.
- Boats sail at 4 km/h inside (an estimate). Boats too wide, deep or tall for the class are routed another way.
- Its water is a level stretch of its own. It takes no part in the water simulation: nothing flows through it, floods do
  not pass, and it feeds no lock.

### Foot and cycle tunnels

Drawn with the road tool's tunnel mode and a footway section. They are always lit, have no car limits, may be 8 % steep, 10 % for 30 m,
and need 0.6 m of ground over them. A path drawn across a street or railway dives under it and comes up again, as roads and railways do ("How steep").
They may be shut at night; the hours follow the calendar only at paces where a day lasts 8 minutes or more.

### Trams and bus roads

Texts, grades and limits follow the use; the length limits of road tunnels and the fans are for roads. Wires hang from the
roof as in road tunnels. `StreetEnds.Of` tells whether an end lies in a street, for the ramp entrance.

A road for buses alone is a preset (#1763): the busway (`core.busway`, one lane each way) and the busway with passing lanes
(`core.busway-passing`, platforms and two lanes each way); see docs/TRANSIT.md. A road without car lanes runs one way when its
buses and trams do (`UndergroundTunnels.IsOneWay`): its tunnel is then one bore with a one-way road's rules.

## Platforms in tunnels (#1679)

### Seen from inside

Where platforms lie below ground, the bores that run through leave their lining out (`TunnelBore.Gaps`) and the station is a room of its own (`TunnelBore.Room`) with walls, floor, ceiling lamps and end walls with openings for the bores. The camera goes from tunnel through station to tunnel.

- `Core/Underground/StationRooms.cs` works out rooms and gaps; `Simulation/Underground/StationHalls.cs` gives it the halls: boxes and caverns of drawn platforms, old station boxes, stops and rescue platforms in tunnels.
- Boxes that overlap at one level (two facing platforms) become one room.
- Drawn platforms and their furniture are drawn as before. Old stations and halls dug at tunnels get plain platforms along the walls.

### Stops in road and tram tunnels

A bus station or tram stop at a road, bus road or tram tunnel already dug (`Core/Underground/TunnelHalls.cs`, `Simulation/Underground/TunnelHallEditor.cs`): a cavern in rock, a concrete box in soil, with a platform for each direction and stairs and lifts to the street.

- **Stop lanes** (buses and trams stop in their lane) or **bays** beside the road (buses only).
- **Refused, with the reason**: no tunnel, two decks, an immersed or floating tube, too short a stretch, a road where stopping is not allowed, bays in a tram tunnel, too little ground over it, soft ground, something in the way, more than 105 m deep, or no room for stairs in the street.
- The tunnel closes for the works, one bore at a time where the other can carry both ways. The city pays. The equipment joins the tunnel's, so upkeep, electricity and renewal follow.
- The stops are ordinary bus stops for lines and passengers. Passengers walk in by the stairs; the time inside counts.
- Taking away the last stop fills the hall in. Nothing is paid back.

### Rescue platforms

For railway tunnels of 20 km and more with a second bore or a service bore: a pair of narrow platforms, as in the Gotthard and Lötschberg base tunnels. Nobody gets on or off there in normal running.

A burning train that reaches a platform, or gets out, does less harm: a smaller chance of major damage, a shorter closure and a faster evacuation, by the share of the tunnel within reach. Old saves have none and change nothing. The line's owner pays.

### Platform screen doors

The leaves of both kinds slide with the doors of the train at their edge, above and below ground and in the inside view (`Core/Assets/ScreenDoorOpening.cs`). Every section beside the train opens; sections are 5 m apart whatever the train's doors. Rules are unchanged: one door layout at a platform, none for buses. They have no effect on ventilation cost or drag: no simple rule with a source was found.

### Monorail stations below ground

Each station can lie below ground, at least as deep as its hall and the ground over it need, at most 60 m. The hall holds both beams and both platforms; stairs and a lift come up in a small building and are priced as two exit shafts. End stations of a suspended monorail stay above ground, as its trains turn on a loop beyond them. Between a station below ground and the next the beam runs straight unless a dive is asked for.

A stop or a pair of rescue platforms can be undone within the undo minute, for its builder only, unless a line calls there by then. Its works stop with it. But where a utility line was ordered through the tunnel in that minute, its works joined the hall's, and they are left to run for all their days (`TunnelOperationsSystem.WorksOnLines`, #1745): taken away, the line would join its network on that piece at once while the rest of the tunnel is still closed for it.

## Over the years (#1679)

The rules are in `Core/Underground/TunnelRunning.cs` and `TunnelMouths.cs`; `TunnelOperationsSystem` runs them.

### Fast trains at an entrance

A main line, high-speed or maglev train slows down to `PressureWave.SafeSpeedKmh` at an entrance whose hood is too short for
the line (`TunnelMouths.SlowTo`; within 5 km/h the line's own speed is kept). It is down to that speed at the front of the hood
and keeps it until its last car is inside. Trains coming out are not held: the wave starts where a train goes in.
Where a tunnel goes on into another there is no entrance.

The entrances are read when the lane network is built (`NetworkInput.Segment.Mouths`, `LaneNetwork.TunnelMouths`) and laid as slow
stretches on the tracks (`Lane.Curves`, `TrafficNetworkAdapter.SlowAtTunnelMouths`), on wrong-line tracks too. `TrafficSim` looks at
them only in a city that has any (`TrafficSim.TunnelMouths.cs`). The timetable learns running times from real runs, so it follows.

A save without `core.tunnel-running` that has tunnels gets one notice, if trains slow down now: how many entrances, the
slowest, what hoods cost, the lines' names. No hood is given.

### Upkeep, renewal, breakdowns

Each month a segment's upkeep is worked out again from its bores, traffic (`NoiseSession.Average`), water, equipment, entrances and
age (`TunnelUpkeep`), and `RoadUpkeepSystem` adds the roads up again. The first check sets the equipment's day; an older save's equipment is
priced once from the rules, and nothing is charged. A tunnel built where nothing is charged (the scenario editor, a city import) knows from the start
what its equipment and entrances are worth.

When the equipment reaches its life (`RenewalYears`) one notice says so for all such tunnels, again every five years. The player plans the
renewal; its owner pays when it starts (put off 30 days when the city cannot). Works are `RoadWorksKind.TunnelRenewal`: 10 days a
kilometre, 7 to 240, a quarter longer one bore at a time. Overdue equipment costs more and fails more often each year (closed for 6 hours).

One bore stays open where a railway has twin bores on one line and `TunnelLine.KeepsOneOpen` finds a crossover on each side within the 2 km
wrong-line running reaches. Tram, light rail, metro and monorail tunnels are closed, maintained and renewed by the stretch between
junctions; the others whole. Railway tunnels from 1 km have a yearly maintenance closure of 0.2 days a kilometre.

### Works in a company's tunnel

A railway tunnel may belong to a transit operator's company (issue #1414, "Private railway companies" in [TRANSIT.md](TRANSIT.md)). There
only the company orders works and only the company pays; the municipality and the state are refused, and told whose the tunnel is ("The
tunnel belongs to {0}."). One rule says so for every command, `TunnelOwner` in `Commands/TunnelOwner.cs`:

| Step | Call |
|---|---|
| Whose it is, before the command applies | `OwnersIn` gives `TunnelOwner.OwnersAt` (`CommandOwners.Infrastructure` for one known piece) |
| Which permission | `TunnelOwner.PermissionAt` or `PermissionOn`: `company.tunnels` in a company's tunnel, else the road's or railway's as before |
| Where it acts, for a placed command | `TunnelOwner.PlacesOn`: nowhere in particular in a company's tunnel, which is the company's under every town |
| Who orders | `TunnelOwner.Of(...).Refusal(Issuer)`, before anything else is checked; the card, the tools and the console ask it too, and offer no button for what they would refuse |
| Who pays | `CannotPay(cents)`, then `Pay(em, cents)`: the company's books (`CompanyMoney.Works`), else the municipality's budget or the state's total; negative for an undo |

It holds for the renewal (planned and cancelled), entrances and hoods, the way to an entrance, ducts and cooling, the overhead line, sidewalks, utility lines, crossovers, rescue
platforms and the undo of the last two, and for a speed restriction on one stretch. The state lays none of its own cables there, and the card and the console do not say it pays
(`TunnelOwner.AsState`). A direct-current cable is the company's to order and pay, whoever the ruleset gives the national grid
(`SetTunnelLineCommand.OwnersOwnLink`); the year and a scenario's locks bind it too. The scenario editor is free and refused nothing. A company's tunnel has no road in it, so closing for works, dangerous goods and night hours have no such case;
rebuilding or pulling it down is refused to everyone (`InfrastructureOwners.ChangeRefusal`).

When works on an entrance make the tunnel longer, the pieces that join it are the company's too; the metres taken down go back to
whoever the rules give the railway. Works that cannot be done after all are paid back to the company's books.

What the tunnel spends by itself is the company's too: a renewal when its works start, put off 30 days while the company cannot
pay; the repairs after a fire, paid whether or not it can (`CompanyMoney.Repairs`). While nobody plays the company, it plans the
renewal itself on the day the equipment reaches its life, since nobody else may.

### Incidents

| Kind | Where | What it does |
|---|---|---|
| Train fire | any railway but a tube | closed for 12 hours and the time to walk out |
| Major fire | the same, 30 % | 500 m of lining, repairs as a road tunnel's; one bore stays open where it can |
| Air leak | vacuum tube | one section between safety valves (5 km) closes: repair 48 h, pumping 6 h a kilometre |
| Equipment failure | any, when overdue | closed for 6 hours |

The game closes whole segments: in a tube, those with their middle between the two valves.

### Power, ducts, cooling

Worked out each day and drawn with the tunnel's own load: the extra drag of trains in tunnels from 2 km (relief ducts, or a second track in
the same bore, leave 30 % of it), a tube's pumps (10 kW a kilometre), cooling plants (60 kW a kilometre). A tunnel with 5000 or more trains
a day through a bore times its kilometres gets hot without cooling: a quarter more upkeep, and equipment that wears faster.

### Changing entrances and fittings

`TunnelOperationsSystem.FindEntrance`, `PriceEntrance` and `ChangeEntrance` build another entrance or a hood on a finished tunnel; `PriceFittings`
and `Fit` add ducts or cooling. Paid at once; trains run on, and it counts when the works end (20 days and one a metre of hood).

`RoadNetworkEditor.PlanMouthChange`, `TunnelOperationsSystem.ChangeApproach` and `SetTunnelMouthCommand` change how the line comes to a built mouth (#1763).
Towards the hillside, the tunnel is built on through the cutting to the hill's foot and the earth is put back over it; the hillside
is taken as the map's own ground, moved by what was moved beside the cutting. That goes for the ground behind the old mouth too, where the
cutting's end had dug it away, so an entrance turned one way and back ends where it began. The other way, its first metres are taken down and a cutting is dug to
where the bore has its cover. The entrance goes along where it can stand there; a box, a ramp or a sloped one becomes a straight wall or
the rock face. Paid at once by the owner: the box (or 0.3 of it to take it down), its equipment, the earth and the entrance, and a quarter
more for working beside the traffic. It takes 60 days and 2 for each metre at realistic construction speed, less at the game's faster ones;
traffic runs on over the old way until then. When the works end it is planned again on the ground as it is: other works in the way put it off a day at a time, and
what cannot be any more is given up with a notice, and the owner gets back what was paid. Refused besides for the ground's reasons: a tunnel from
before stretches were split (#224), one that shares its box with another line or has two decks, platforms or loading places in the way, a road or
track that crosses over the works, and less than 12 m of tunnel left. The road before the mouth must be the same line: the same lanes, on its own slope.
Nor may it be steeper than its tunnel may ("How steep"), over the whole length then in the tunnel: a street's ramp of 9 % stays in the open.
That does not hold with the design rules off. A funicular, monorail or canal has one limit in the open and in tunnels, unless a ruleset gives its tunnels a `max_grade`.

**What the works touch** (`RoadNetworkEditor.CheckMouthGround`, `Core/Underground/MouthEarth.cs`) is one check for roads, tracks, funiculars, monorails and
canals, made when the works are quoted and again when they end. It follows the ground to the full reach of what is put back or dug away,
slopes included, and counts what moves by more than 0.25 m:

- a building of any kind, a cable car's tower, a yard or an airport on that ground refuses the works;
- so does another road, railway, platform or line that the earth would bury or lose its ground to the cutting;
- a tunnel built on is checked against what lies below as a new tunnel is: foundations, stations and other tunnels refuse it, pipes
  and cables are moved at their price, which is in the price shown. They are taken where they will lie under the hillside put back;
- a cutting may not lay bare a tunnel, station or foundation. Pipes and cables under it are laid deeper with the ground, at no price.

**Lines and prices**: the lines a tunnel carries go on through the metres built on, and those the road before the mouth had below its surface, the
state's too, go into the tunnel at the price of laying them there; one the tunnel cannot have refuses the works. When metres are taken
down, the lines stay under the road in the cutting. A cutting gets retaining walls where the road before it has them. What an entrance
cost goes with it when it moves, and never counts for the entrance at the other end.

**Saved** in `core.tunnel-mouths`, only when there is a straight mouth or works on one. Tunnels from older saves keep their mouths where they
were built, in their cuttings, and nothing is billed.

`PriceLine` and `SetLine` lay a utility line through a standing tunnel or take it out (#1745): paid at once, and works of some days that
close the tunnel, or part of it, or run at night, or close nothing where the line lies apart from the traffic. The rules are in
"Changing a tunnel that stands" under "Services" above. Only where works take no time is a line laid at once. Wide bores for car shuttles
("What each way can have") cannot be added later: they are the size the tunnel was dug.

## How tunnels are drawn (#1679)

- **Entrances** (`TunnelEntrances`, `SharedEntrance` in Core; `TunnelEntranceDrawer`): a model for each kind of
  entrance, made from the bores' outlines, so any shape of bore fits. Mouths of one tunnel, or closer than 4 m, share
  one. Built when the camera comes within 5 km, again only when its bores or the ground round it change. Where the
  ground behind a mouth is lower than the bore (the approach's cutting does that), earth is laid over the crown. That earth and the lining behind the mouth climb or fall with the bore (`EntranceOpening.Rise`).
  An open box and a street ramp have walls on both sides for as long as the road lies more than 0.5 m under the ground
  beside it (followed up to 250 m, to the next junction), 1 m over that ground, with earth behind them where the
  cutting's slope was dug away. A mouth straight in a hillside has no wings; its wall goes on to both sides, falling with
  the earth laid over the bores until that meets the ground. While an entrance or hood is being built, scaffolding stands beside the mouth, and a
  new hood's ribs stand over the track.
- **The opening** (`GroundHoles`, `TunnelHoles.hlsl`): within 800 m of the camera the ground is cut in the bore's own
  outline, from the road's surface up (from the bore's floor where that lies well below: a canal's bed, under a hanging train), until the hill covers the crown: colour, shadow and depth passes of
  `Terrain.shader` alike. Only the chunks with a mouth use that variant, at most 16 straight pieces each, the nearest
  mouths first. Reference pictures laid on the ground are cut the same. Further away a mouth is a dark face.
  The ground is drawn in squares, each with a strip hanging 14 m or more below its edges that hides the gaps to a
  coarser neighbour; where a bore whose inside is drawn passes under such an edge, the strip is cut out of it as well
  (`HolePiece.UnderEdges`, from just under the bore's floor up), or it would stand across the bore as a green wall.
  Until the fine squares round a mouth are built, coarser ones stand in, which lie lower beside a cutting and so in the
  bore far past where the ground itself covers it. Where the bore runs on straight the cut goes on for up to 64 m against
  those (`SharedEntrance.Beyond`, `HolePiece.Spare`); these pieces give way when more than 16 are asked for.
- **Inside** (`TunnelInsides`, `TunnelInsideDrawer`, `TunnelInside.shader`): lining, floor, walkways, lamps, a second
  deck, in sections of 120 m, built when first seen. From outside the first 260 m of open bores; with the camera in a
  tunnel 1.3 km along the bores and through their joints.
- **Lamps** (`TunnelInsides.Row`, `LampPlace`; `OsTunnelPools` in `TunnelLight.hlsl`): each lamp is fixed to the
  lining. Over a road, a path or a canal it hangs under the crown; a road's bore 12 m wide or more has two rows, one
  over each side; by a track the lamps are on the right-hand wall, 3.2 m up at most. They are 12 m apart over a road,
  5 m over a path, 20 m by a track. Each one lights what is near it: the lining beside it, the floor and the road
  under it, the roofs of vehicles passing below, so pools of light follow one another along the bore, lighter under a
  lamp and darker between two. 35 % of the lamps' level is there everywhere (light thrown back by the lining); the rest
  falls with the square of the way to the three nearest lamps of each row. Beyond 320 m from the camera the pools are
  evened out. Rooms (stations, junction chambers) and bores with two decks have rows of lamps and an even light. A
  tunnel without power, or of a road whose lamps the player turned off, is dark. The card of a tunnel without
  power says so and what it needs (`HoverCard.FillRoad`; see Power).
- **Darkness** (`TunnelDark.shader`): what stands in a bore (road, vehicles, wires) is drawn in the light of the open
  sky, then multiplied by the light there over the light outside. Daylight falls to 37 % over 18 m from a mouth; a lit
  tunnel keeps a level of its own, day and night. Lamp and headlight glows are drawn after it. It needs the camera's
  depth texture, asked for only while an inside is drawn. Nothing outside a bore is touched.
- **Bores as drawn** (`TunnelLayouts`): vehicles keep to their road's lanes and tracks, which do not spread apart
  before a tunnel with twin bores as real ones do. So the drawn bores stand round the lanes, with a wall between. The
  underground view still shows the works at their true distance. Two decks are drawn as one bore wide enough for both
  carriageways side by side, as they are near the mouths, with the slab across it from where the upper one has climbed
  (`DeckLayout`), and a wall with a parapet beside the climbing road. The roads on both decks are the road presenter's; the camera keeps to the deck it is on.
- **Floating tunnels**: tube, cables or floats are drawn where the tube hangs in open water.
- **Camera** (`TunnelCamera`, `RtsCameraController`): chase and orbit views up to 60 m from their target go into the
  bore with it, come nearer when there is no room, and level out along the bore's own grade (`TunnelCamera.Rise`), over the road or track and never in the bed under it. The free camera goes in through a mouth when it is
  low before it and less than 40 m from what it looks at; it follows the bore, turning with it round a bend when moved by the keys (`TunnelCamera.Turn`), so forward stays along the tunnel, goes down and up with its slope, comes out at either end (looking back through the mouth from over the road until the ordinary view takes over; what it looks at lies on the ground there, so `TunnelCamera.Reach` lets the way back start that low), stays in the tunnel while its own place is in the bore still (`TunnelCamera.Stays`: stopped just outside a mouth, as in a short cutting between two tunnels, it looks out of the mouth however long, where it used to jump onto the hill after four seconds and from there was too high to walk into the next tunnel; with both it and what it looks at outside and the ground in its way it gives up after `GivesUpAfter`, 4 s), and rises
  out of the ground when zoomed out. In a cavern it moves freely, round a ring too, and turns into the arm it is moved
  towards. Let go of a vehicle on a deck, it stays on that deck, down the ramp too. Moving over a mouth from above never drops it in.
  While the camera is inside a bore, the names over the map are hidden (streets, districts, contour heights, the
  connections to the outside): they belong to the surface and would show through the lining.
- **Junction chambers** (`RoadTunnelBores.AddChamber`) are rooms of their own shape, one for all nodes that share one: a
  ring round its pillar or island, or dug out with columns; a cavern that widens slice by slice along a slip road or
  branch; a rectangle for the others, crossovers too. Lamps hang in rows under the roof as high as it is there.
- **Lines** (`LineTunnelBores`): a funicular's walkway is steps where it is steep; a hanging monorail's lies at the
  train's floor; over a canal the camera stays above the water. A foot or cycle tunnel has light tiles, a coloured
  band, a white ceiling, and lamps every 5 m nearly twice as bright as a road tunnel's.

### For any system with a bore: `ITunnelBores`

`Assets/OpenSquare/Core/Underground/TunnelBores.cs` and `TunnelBoreRegistry.cs`, Unity-free. Whoever has tunnels
says what they are; `TunnelPresenter` draws the entrance, the hole in the ground, the inside and its darkness, and lets
the camera in. Nothing else is needed.

```csharp
sealed class FunicularBores : ITunnelBores
{
    public uint BoresVersion => /* changes when the bores do */;
    public void AddBores(List<TunnelBore> into) { /* the same object for a bore that has not changed */ }
}
TunnelBoreRegistry.Register(new FunicularBores());   // once, main thread
```

One `TunnelBore` is one tube between two ends:

| Field | What |
|---|---|
| `Path` | the running surface along that bore's own middle (top of rails, path, water), world metres |
| `Outline` | `BoreOutline.Round`, `.Box`, `.Arched`, or `BoreOutline.Of(TunnelSection)`; heights are above the running surface |
| `Lining`, `Use` | wall thickness; what runs inside |
| `Start`, `End` | `TunnelMouth.Opens(kind, hood)` where it comes out; leave the default where it goes on underground (ends within 5 m of each other are joined by themselves) |
| `Tunnel` | the same number on bores that come out side by side, so they get one entrance; 0 for none |
| `FloorLevel` | the flat floor drawn, against the running surface (a canal: minus its depth) |
| `WalkwayLeft/Right/Width/Height` | raised walkways, stairs or a towpath along the walls |
| `Lit`, `LampSpacing` | whether the lamps burn, metres between them (0: no lamps) |
| `RingLength` | joints of a bored lining; 0 for a smooth wall |
| `Lines` | the utility lines drawn along its walls (`BoreLineSet`, #1745): cables on brackets on the wall with the walkway, pipes on the other |
| `Gaps` | stretches without lining: a station box or chamber drawn by others |
| `DeckUnder`, `DeckTop` | a second deck across the bore: its underside and its surface |
| `DeckFrom`, `DeckTo` | the stretch that deck reaches across, metres along the path; `DeckTo` 0 for all of it |
| `Room` | a chamber other bores run into: a junction, a cavern. Its path is its middle line, its walls are opened where the others' `Gaps` lie in it |
| `Shapes` | a room that is not alike all along: its outline at each point of `Path`; `Outline` then encloses them |
| `Closed`, `OpenLeft` | a room whose path ends where it starts (a ring); one without a wall on its left (dug out to the middle) |
| `Columns`, `ColumnHalf` | columns in a room, on the ground plane |
| `Ramps` | where the upper of two roads climbs beside the lower one: its height along the way, its edge, its side and the wall between |

`TunnelMouth` also takes `Approach` and `ApproachHalf` (the running surface from the mouth outwards, for the walls of an open
box or a street ramp) and `Building`, `BuildingHood` (what is being built there now).

`TunnelBoreRegistry.Through(room)` says which bores run in a room, `Rooms(bore)` and `RoomAt(bore, along)` the other way round.

In a gap there is no lining and no darkness: whoever draws the room there gives both, most simply as a `Room` bore.

Do not change a `TunnelBore` after handing it over: make a new one and change `BoresVersion`.

## Open

- A ramp goes from one even slope to the next without a curve between them (#1763): the limits are for the slopes, not
  for the crest and the sag.
- The ramps of an underpass get retaining walls only when the player asks for walls, as any cutting does.
- A dive passes under what stands on the ground. A road in a tunnel on the way is met as before, by the slope at that point.
- The lane rules and longer gaps go by the segment's vertical mode, which
  since stretches are split (#224) is the tunnel's alone for new roads; a road
  laid in tunnel mode that never goes deep enough still counts.
  `UndergroundTunnels.IsInTunnel` is the exact test.
- Roads from saves before #224 are not split: their limits still cover the
  whole tunnelled segment until rebuilt. Their tunnel part is found from the
  ground, so since #1096 it starts where their section's box has its cover:
  their portals are drawn a little further in than when they were built.
- A dive under water follows the deepest of the bed along the whole level
  part; it does not yet follow the bed's shape, and the crossings decided
  before the dive (a road crossed under the water) see the undived grade.
- Dangerous goods, fires and closures (#235): a tunnel counts as under water
  for its category only when it is an immersed tube; the card does not
  reopen a tunnel before its works end;
  fires hurt nobody and call no fire engines, and are not drawn (no smoke);
  half-open works close half the lanes each way rather than one bore with
  traffic both ways in the other.
- Construction (#225) is not yet drawn: a tunnel being built looks finished
  (portals, lights) apart from its roadworks lanes, and the cut and cover
  trench is not dug out of the ground. Buildings over a cut and cover trench
  stay; the land approaches of an immersed tube do not close the surface.
  Progress is per tunnel by time; split pieces of one tunnel each show the
  whole tunnel's.
- The cell added to a shared tunnel is not checked against what is already
  underground.
- Sidewalks (#1744): the depth a road goes into its tunnel at, junction chambers,
  roundabouts below ground and the bore of a line beside a shared one are sized
  without the sidewalks. Shoulders, which people also walk on, are not part of
  the choice. A parking lane between the lanes and a kept sidewalk is drawn
  inside the bore. The works of a change are road works over the tunnel's days;
  nothing is drawn of the widening. Taking the sidewalks out of a tunnel dug
  with them gives nothing back, and its bores count as narrow from then on.
- Two decks (#1679): the median and the shoulders end at the mouths, and there
  is no road sign for the height limit, only its line on the card.
- A platform hall is kept by its place: a road relaid through one is refused,
  but a junction made later inside a hall is not checked.
- The safety works are placed on built tunnels only: a planned road's
  clash check sees its bores, not yet its shafts. An escape gallery and
  emergency stations are priced but not drawn; a tunnel split into
  stretches at a junction is equipped stretch by stretch.
- Junctions below ground (#1153): the chamber is a level box in the
  underground view, a cavern's arch only in its height; a chamber is priced
  when a road's end joins a tunnel, not when a road is laid through the
  middle of one, and it is not checked for clashes before it is built (the
  tubes are). Construction does not draw it.
- Drawing (#1679): at most 16 openings are cut in the ground per terrain
  chunk; only roads and railways have walls along their approach; screen
  doors open by 5 m section, whatever the train's doors.
