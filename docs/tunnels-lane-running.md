# Tunnels over the years (#1679, lane "running")

To be folded into TUNNELS.md, COMMANDS.md, RULESETS.md, SAVES.md and GOVERNANCE.md. Rules in
`Core/Underground/TunnelRunning.cs` and `TunnelMouths.cs`; run by `TunnelOperationsSystem` and
`TunnelOperationsSystem.Running.cs`.

## Fast trains at an entrance

A main line, high-speed or maglev train slows down to `PressureWave.SafeSpeedKmh` at an entrance whose hood is too short for
the line (`TunnelMouths.SlowTo`; within 5 km/h the line's own speed is kept). It is down to that speed at the front of the hood
and keeps it until its last car is inside. Trains coming out are not held: the wave starts where a train goes in.
Where a tunnel goes on into another there is no entrance.

The entrances are read when the lane network is built (`NetworkInput.Segment.Mouths`, `LaneNetwork.TunnelMouths`) and laid as slow
stretches on the tracks (`Lane.Curves`, `TrafficNetworkAdapter.SlowAtTunnelMouths`), on wrong-line tracks too. `TrafficSim` looks at
them only in a city that has any (`TrafficSim.TunnelMouths.cs`). The timetable learns running times from real runs, so it follows.

A save without `core.tunnel-running` that has tunnels gets one notice, if trains slow down now: how many entrances, the
slowest, what hoods cost, the lines' names. No hood is given.

## Upkeep, renewal, breakdowns

Each month a segment's upkeep is worked out again from its bores, traffic (`NoiseSession.Average`), water, equipment, entrances and
age (`TunnelUpkeep`), and `RoadUpkeepSystem` adds the roads up again. The first check sets the equipment's day; an older save's equipment is
priced once from the rules, and nothing is charged.

When the equipment reaches its life (`RenewalYears`) one notice says so for all such tunnels, again every five years. The player plans the
renewal; its owner pays when it starts (put off 30 days when the city cannot). Works are `RoadWorksKind.TunnelRenewal`: 10 days a
kilometre, 7 to 240, a quarter longer one bore at a time. Overdue equipment costs more and fails more often each year (closed for 6 hours).

One bore stays open where a railway has twin bores on one line and `TunnelLine.KeepsOneOpen` finds a crossover on each side within the 2 km
wrong-line running reaches. Tram, light rail, metro and monorail tunnels are closed, maintained and renewed by the stretch between
junctions; the others whole. Railway tunnels from 1 km have a yearly maintenance closure of 0.2 days a kilometre.

## Incidents

| Kind | Where | What it does |
|---|---|---|
| Train fire | any railway but a tube | closed for 12 hours and the time to walk out |
| Major fire | the same, 30 % | 500 m of lining, repairs as a road tunnel's; one bore stays open where it can |
| Air leak | vacuum tube | one section between safety valves (5 km) closes: repair 48 h, pumping 6 h a kilometre |
| Equipment failure | any, when overdue | closed for 6 hours |

The game closes whole segments: in a tube, those with their middle between the two valves.

## Power, ducts, cooling

Worked out each day and drawn with the tunnel's own load: the extra drag of trains in tunnels from 2 km (relief ducts, or a second track in
the same bore, leave 30 % of it), a tube's pumps (10 kW a kilometre), cooling plants (60 kW a kilometre). A tunnel with 5000 or more trains
a day through a bore times its kilometres gets hot without cooling: a quarter more upkeep, and equipment that wears faster.

## New entrances and fittings

`TunnelOperationsSystem.FindEntrance`, `PriceEntrance` and `ChangeEntrance` build another entrance or a hood on a finished tunnel; `PriceFittings`
and `Fit` add ducts or cooling. Paid at once; trains run on, and it counts when the works end (20 days and one a metre of hood).

## New console commands and commands

| Console | Command |
|---|---|
| `tunnel fire train\|leak\|breakdown` | `StartTunnelFireCommand` (now any tunnel) |
| `tunnel renew [now\|<days>\|cancel]` | `PlanTunnelRenewalCommand` (`roads.build`); without a word, age, price and days |
| `tunnel hoods` | read only: every entrance trains slow down at, and its hood's price |
| `tunnel entrance [headwall\|sloped\|cliff\|box\|screens\|hood\|ramp\|arch [metres]]` | `SetTunnelEntranceCommand` (`roads.build`) |
| `tunnel fit <ducts\|cooling>` | `FitTunnelCommand` (`roads.build`) |

No new `-os` switches.

## New ruleset keys

`tunnels.running`, a table; every key may be left out: `train_fires` (a hundred million train-km), `train_major_share`, `train_fire_hours`,
`train_fire_damage` (m), `rail_maintenance_from` (m), `rail_maintenance_days_per_km`, `breakdowns_per_year` (for each year overdue), `breakdown_hours`,
`renewal_days_per_km`, `renewal_days_least`, `renewal_days_most`, `tube_leaks` (a year in 100 km), `tube_valve_spacing` (m), `tube_repair_hours`,
`tube_pump_hours_per_km`, `tube_repair_cost` (euros), `tube_pump_kw_per_km`, `hot_train_km`, `cooling_kw_per_km`, `drag_from` (m),
`entrance_alter_share`, `entrance_days`, `hood_days_per_metre`. All are estimates; train fires are set after the Channel Tunnel's four.

## Save

`core.tunnel-running`, version 1, Order 590 (`TunnelRunningSaveSection`): by segment the extra power, whether it is hot, and works under way on
its entrances and fittings; then whether an older save's entrances are still to be looked at. `core.tunnels` is as it was; its count of
fires has three more kinds.
