# Aviation

Airports, and what flies from them. This page starts with the airports
themselves (issue #219), the base that flights and planes (#220), heliports
(#221), balloons and airships (#222), air routes (#223) and the height-limit
cones (#119) build on.

## Airports (issues #219, #1415)

An airport is built from **parts** (issue #1415): a runway, taxiways,
aprons, stands, a terminal, a tower, a fire station, a de-icing pad, the
fuel parts and the rest, each placed, priced, built and kept up on its own.
A ready-made airport (a **preset**) is only a set of such parts laid out
for the player, who may then change them. Airports built before parts keep
their old fixed layout (**legacy**, below) until the player converts them.

Code, all plain C# tested in .NET (`AirportTests`, `AirportPartsTests`):

| File | What |
| --- | --- |
| `Core/Air/AerodromeCode.cs` | The ICAO Annex 14 code scale: letters A–F by span (FAA ADG I–VI accepted), numbers 1–4 by field length, runway and taxiway widths, separations (Table 3-1), holding positions (Table 3-2), stand sizes and clearances, the fire category (Table 9-1) |
| `Core/Air/AerodromeRules.cs` | The `aerodrome_rules` table of the ruleset, with regional overrides |
| `Core/Air/NoiseRules.cs`, `AirportNoise.cs`, `AirportNoiseZoning.cs`, `AirportCurfew.cs` | The noise sub-table, the Lden/DNL contours, zoning and insulation, the curfew and its gate (#1422) |
| `Core/Air/AirportMovements.cs` | The daily traffic profile, the movement log by hour and type, and the contours' sources made of them (#1436) |
| `Core/Air/ApproachPaths.cs`, `AirTraffic.Diversions.cs` | The approach paths by category, and where a diverted plane goes (#1449) |
| `Core/Air/AircraftDesign.cs`, `Core/Assets/AircraftSpec.cs` | What the airport needs to know of an aircraft: from its asset's `[vehicle_aircraft]` table, else derived |
| `Core/Air/RunwayPerformance.cs` | Field length corrected for elevation, heat and slope; crosswind usability from the climate's winds; frost days |
| `Core/Air/AirportParts.cs`, `Core/Air/AirportPartCatalog.cs` | The parts, the plan that holds them and its save; prices, build days, upkeep and posts |
| `Core/Air/TaxiNetwork.cs` | The taxiway network: lines split where they cross, fillets, holding positions, routing, rapid exits |
| `Core/Air/AirportLayout.cs`, `AirportLayout.Plan.cs` | Where everything stands: the legacy layout, or one laid out from parts |
| `Core/Air/TaxiwayPaving.cs`, `AirportCarPark.cs` | How the taxiways' pavement and the car parks are drawn, worked out without Unity (#1703) |
| `Core/Air/AirportClearing.cs` | The ground of an airport no wild tree is drawn on (#1703) |
| `Core/Air/AirportPresets.cs` | The presets' format, checks and layout, and converting an old airport to parts; the presets themselves are `core.transport/transport/airport-presets.toml` |
| `Core/Air/AirportReview.cs` | The checks, the fire cover and the capacity of an airport of parts |
| `Core/Air/Turnaround.cs` | The turnaround as a task graph (issue #1417) |
| `Core/Air/AirportHandling.cs`, `AirportPlan.Handling.cs`, `AerodromeRules.Handling.cs` | Ground handling (#1417 follow-up): apron roads and vehicle yards worked out (`GroundService`), handlers, the money and the checks |
| `Core/Air/GroundVehicles.cs`, `GroundMovements.cs` | The ground vehicles' kinds, prices and fleets, and where each is during a turn |
| `Core/Air/GroundTraffic.cs`, `GroundTraffic.Roads.cs`, `GroundTraffic.Plan.cs` | Their drives on the apron roads: queues, giving way, no deadlock (#1455) |
| `Core/Air/AirportBook.cs` | The built airports, their save, and the money (`AirportCharges`) |
| `Simulation/Transport/AirportSystem.cs` | Placing, converting, adding and removing parts (`AirportEditor`), upkeep, reporting, the save section |
| `Commands/AirportCommands.cs` | The commands |
| `Presentation/Transport/AirportView.cs`, `AirportView.Paving.cs`, `AirportView.CarParks.cs` | Drawing, each part at its own construction stage; the taxiways' mesh; the car parks and the cars in them |
| `Presentation/Transport/GroundVehicleView.cs` | Drawing the ground vehicles round the parked planes and in their yards, in their handlers' colours |
| `UI/Inspect/AirportYardInspector.cs` | A vehicle yard's card: its handler, licences and colours (#1456) |
| `UI/Hud/PathToolsHud.Airports.cs` | The airport tools; console `airport` (see [COMMANDS.md](COMMANDS.md)) |

The models are core.europe-airports (`Tools/assets/europe_airports.py`);
the airliners core.europe-vehicles. A part whose model is not in the
loaded content yet (an apron tile, a holding position, a de-icing pad, a
bowser bay, a fuel farm, a hydrant pit: issue #1425 adds them) is drawn as
a plain block of its size. The same pack has the airship mooring mast and
hangar of the pleasure-flight sites (see [TRANSIT.md](TRANSIT.md)
"Balloons and airships").

### The code scale

Everything is sized by the **code letter** of the widest aircraft a part
takes (span under 15, 24, 36, 52, 65 and 80 m: A to F; `AerodromeCode.LetterOfSpan`)
and the runway's **code number** (field length under 800, 1 200 and
1 800 m: 1 to 3, else 4). For example a letter C taxiway is 15 m wide,
25 m with its shoulders, and its centre line must be 158 m from a code 4
instrument runway's (93 m from a visual one); a C stand is the span plus
4.5 m wide (40.5 m) and 50 m deep, plus the 7 m staging strip at its head
(`staging_strip_m`). Annex 14's preferred values warn and its limits refuse
(decision AC3).

### Aircraft data (the `[vehicle_aircraft]` table)

An air vehicle asset gives what the airport checks need in a
`[vehicle_aircraft]` table (`AircraftSpec`; the key names and units are also
in [ASSETS.md](ASSETS.md) "Aircraft data"). The wingspan is the model's
`width_m`. Each key left out is derived from the model's size, seats and
cargo (`AircraftDesign.Derive`, all [E]):

| Key | What | Derived default |
| --- | --- | --- |
| `code_letter` | `A` to `F` (or `I` to `VI`, `ADG-III`) | from the span |
| `omgws_m`, `omgws_band` | outer main gear wheel span, m, and its band 1–4 | the letter's typical (3, 4.6, 8, 10.5, 12.9, 14.3) |
| `tail_height_m` | m | 0.3 × length |
| `approach_speed_kt` | approach speed, knots | the vehicle's |
| `wake_category` | `L`, `M`, `H`, `J` | from the letter |
| `length_m` | m | the model's depth |
| `fuselage_width_m` | m (the fire category) | 1 m + 7.5 % of the length, 1.2 to 7.2 |
| `boarding_doors` | doors a stand serves (not `[vehicle] doors`) | 1 up to 100 seats, 2 up to 250, else 4 |
| `holds` | cargo holds | 1 up to 100 seats, 2 up to 250, else 3 |
| `fuel_l_per_km` | burn, litres a km (equal to `[vehicle_energy] primary_per_km`) | 0.024 a seat + 0.6 (a freighter 0.09 a tonne + 1) |
| `refuel_l_per_min` | the fastest it takes fuel (the airports' own key; the base assets leave it out) | 1 250 up to C, 2 500 D, 4 000 E, 5 000 F |
| `field_length_m` | take-off field length at sea level, ISA, full (the same) | the nearest planning class's take-off run |
| `freighter` | true for a freighter (the same) | no seats and some cargo |
| `d_m`, `rd_m`, `ucw_m`, `perf_class_capable`, `perf_class`, `rtod_m` | a helicopter's D-value, rotor diameter, undercarriage width, whether it can fly performance class 1, its class, rejected take-off distance (for #1423) | — |
| `tod50_water_m`, `min_depth_m`, `max_wave_m`, `max_current_kt`, `amphibian` | a seaplane's take-off to 50 ft on water, the depth, the waves and the current it takes, whether it also lands on land (for #1424) | — |

Checks: an ATR 72 comes out 3C, medium wake, fire category 5; an A320 4C,
medium, 6; a 777-300ER 4E, heavy, 9.

### The rules (`aerodrome_rules`)

A ruleset may set any of these in a table `aerodrome_rules` (numbers, or
true/false), and in `aerodrome_rules.regions` give regions, each with its
`countries` (ISO codes) and the fields that differ there; the region holding
the ruleset's country applies, or the map's when the ruleset has none
(`AerodromeRules.CountryInForce`: the game's `RailCountry`). A country
in two regions, an unknown name or a value out of range is refused when the
ruleset loads. The defaults are ICAO's, with EASA's visual code 3 values.

| Key | Default | What |
| --- | --- | --- |
| `resa_preferred_m`, `resa_limit_m` | 240, 90 | runway end safety area beyond the strip's end: warn under, refuse under |
| `elevation_pct_per_300m`, `temperature_pct_per_c`, `slope_pct_per_pct` | 7, 1, 10 | field length corrections: per 300 m of elevation, per °C of the reference temperature over ISA, per % of slope |
| `payload_cut_share` | 0.8 | a runway this share of the corrected length takes the aircraft with a cut payload; shorter, not at all |
| `crosswind_long_kt`, `crosswind_mid_kt`, `crosswind_short_kt` | 20, 13, 10 | crosswind limits for field lengths of 1 500 m and up, 1 200 m and up, shorter |
| `usability_preferred_pct` | 95 | the share of the time a runway should be usable in the local winds |
| `visual_strip_code3_m`, `visual_code3_taxiway_extra_m` | 75, 20 | a visual code 3 runway's strip half width, and what EASA adds to its taxiway separation |
| `max_gradient_pct`, `max_gradient_small_pct` | 1, 2 | a runway's climb end to end, code 3 and 4, and code 1 and 2 (Annex 14 §3.1.13): warn over |
| `gradient_limit_pct`, `gradient_limit_small_pct` | 1.5, 3 | the same, refuse over [E: Annex 14 gives no harder value] |
| `end_gradient_pct`, `end_gradient_limit_pct` | 0.8, 1.25 | a code 4 runway's end quarters (Annex 14 §3.1.14): warn, refuse over; a runway has one even grade, so they hold for all of it |
| `max_grading_m` | 4 | how far the ground may stand off the runway's straight grade: refuse over |
| `taxiway_gradient_pct`, `taxiway_gradient_small_pct` | 1.5, 3 | a taxiway's climb, letters C to F, and A and B (Annex 14 §3.9.8): warn over |
| `taxiway_gradient_limit_pct`, `taxiway_gradient_limit_small_pct` | 3, 4.5 | the same, refuse over [E] |
| `taxiway_separation_limit_share` | 0.8 | a taxiway closer to the runway than this share of Table 3-1 is refused; closer than all of it warns |
| `staging_strip_m` | 7 | the strip at a stand's head for the ground vehicles |
| `stand_slope_max_pct`, `stand_slope_min_pct` | 1, 0 | a stand's slope (Annex 14 §3.13.6): refuse over, warn under |
| `fire_preferred_s`, `fire_limit_s` | 120, 180 | the fire service's drive to the runway: warn over, and over the limit the category it may claim drops |
| `fire_late_category` | 5 | the category a fire station claims past the limit |
| `fire_to_midpoint` | false | time the drive to the runway's middle (the FAA's) instead of its far end (ICAO's) |
| `fire_turn_out_s`, `fire_speed_kmh` | 30, 80 | the crew's turn-out and the tenders' speed |
| `deicing_delay_min` | 12 | minutes a departure is held on a frost day without a de-icing pad |
| `fuel_with_passengers` | true | whether planes may be fuelled with passengers on board (a region may turn it off) |
| `jet_fuel_cents_per_litre`, `avgas_cents_per_litre` | 70, 250 | the regional fuel prices |
| `into_plane_fee_cents_per_litre` | 3 | the into-plane fee the fuel supplier adds |
| `sector_short_km`, `sector_medium_km`, `sector_long_km` | 450, 1 500, 7 000 | a flight's sector for its fuel: up to 100 seats, larger single-aisles, code D and up |
| `busy_hours_small`, `busy_hours_medium`, `busy_hours_large`, `busy_hours_hub` | 2 000, 2 500, 2 900, 3 300 | busy hours a year, under 1, 10 and 20 million passengers a year, and above |
| `concession_fee_bp` | 2 500 | what a concessionaire pays the city, basis points of the charges |
| `upkeep_building_bp`, `upkeep_mechanical_bp` | 250, 500 | yearly upkeep, basis points of a part's price |

**The shipped regions** (issue #1445). `default.lua` has all three; the rulesets
of one country (Portugal, France, North America) carry theirs. Any other
country, Canada among them, keeps ICAO's defaults. [E] marks an estimate.

| Region | Values that differ or are stated | Source |
| --- | --- | --- |
| `eu` (EU, EEA, Switzerland) | RESA 240 and 90 m; visual code 3 strip 75 m and taxiways 20 m farther | EASA CS-ADR-DSN Issue 7: C.215, B.160(c), Table D-1 |
| | fuelling with passengers allowed; at least 2 handlers above 2 million passengers | AMC1 CAT.OP.MPA.195; Directive 96/67/EC |
| | heliport class 1 refuses; control zone 9.3 km (5 NM) | Air Ops CAT.POL.H; the EU's ATM/ANS rules |
| `uk` (GB) | as `eu`, but no least number of handlers | UK Reg (EU) 139/2014 and 965/2012, taken over from the EU; that each number is unchanged, and CAP 168's own values, were not checked [E] |
| `us` (US) | RESA 245 m preferred (1 000 ft past the end, less the strip) | AC 150/5300-13B Tables G-9 to G-12 |
| | crosswind 16 kt on long runways | Table G-9, C/D-III (group VI: 20 kt) |
| | taxiways refused under 0.7 of ICAO's separation | 400 ft for groups III to V; the share [E] |
| | stands fall at least 0.5 % | 5.9.1 |
| | runways climb at most 1.5 % on code 3, 0.8 % preferred and 1.25 % at most on code 4; small taxiways 2 % preferred | 3.16.1, 4.14.1 |
| | fire service within 180 s of the farthest runway's middle | 14 CFR 139.319(h) |
| | fuel farm 30.5 m (100 ft) from the public | a state's fuel-storage rule |
| | heliport class 1 warns | no performance classes in US rules |
| | control zone 7.8 km, to 762 m | Class D, FAA JO 7400.2 chapter 17: about 4.2 NM, 2 500 ft |
| | noise in DNL, homes refused from 65 dB with no warning (`noise.regions.us`) | 14 CFR 150, Appendix A |
| | waterlanes at least 61 m wide (`seaplane.regions.us`) | AC 150/5395-1B, 200 ft |

Parallel runways keep ICAO's spacing everywhere (decision AC11).

Ground handling's keys (#1417 follow-up) are in a sub-table,
`aerodrome_rules.handling` (and a region's `handling`):

| Key | Default | What |
| --- | --- | --- |
| `road_required` | true | a stand that needs an apron road does not open without one (false: it only warns) |
| `road_letter` | C | the smallest code letter of a stand that needs an apron road |
| `road_reach_m`, `yard_reach_m` | 30, 40 | how near a stand's head or tail, and a yard's gate, an apron road must pass |
| `road_speed_kmh`, `stand_speed_kmh` | 25, 10 | the ground vehicles' speed on the apron roads and near a stand |
| `yard_stands` | 10 | the stands a vehicle yard serves when its part does not say |
| `vehicles_per_charger` | 2.5 | electric vehicles one charging bay keeps going |
| `diesel_cents_per_litre`, `km_per_vehicle_year` | 150, 6 000 | the fleet's fuel price and how far a vehicle drives a year |
| `fleet_upkeep_bp` | 800 | a fleet's yearly upkeep, basis points of its price |
| `fee_cents_per_seat`, `wide_body_factor` | 550, 1.5 | the handling fee a turn, a seat, and for code D and up |
| `licence_fee_bp` | 1 000 | what a licensed handler pays the operator, basis points of its fees |
| `min_handlers`, `min_handlers_passengers` | 0, 2 000 000 | warn below this many handlers above this many passengers a year (the default ruleset's `eu` region: 2, after the EU's ground-handling directive, for the EU and EEA) |

Air traffic control has its own sub-table, `aerodrome_rules.atc` (and
`regions.<name>.atc`), in "Air traffic control" below.

Air cargo's sub-table, `aerodrome_rules.cargo` (and `regions.<name>.cargo`), is in
"Air cargo" below.

The fuel rules are a sub-table, `aerodrome_rules = { fuel = { days_preferred = 7 } }`
(and a `fuel` table inside a region), see "Fuel" below.

### Heliports and vertiports (issue #1423)

The heliports of #221/#425 (the `heliport` prop, a building's `[helipad]`) stay as
they are. Beside them a heliport or vertiport can be **built from parts**, with no
runway: `HeliportBook` (`HeliShuttleSystem.Heliports`) holds them, each a `Heliport`
(number, preset, price, `AirportPlan`), and an airport's plan may hold pads too. Their
pads join the shuttle lines' (`HeliShuttleSystem.Pads`: ids from `HeliportBook.PadId`,
an airport plan's from `HeliShuttleSystem.AirportPlanPadIdBase`).

**Parts** (`AirportPartKind`, numbered from 200):

| Kind | Holds |
| --- | --- |
| `HeliPad` | a point; `SizeX` the design helicopter's length D (0: an old pad, `heliport.default_d_m`, 13 m: AH1); `SizeZ` its height above the ground; `Value` flags (`HeliportDesign.Flags`: vertiport, lift core, stair core, the host facility); `Count` the player's cap on movements an hour (0: none) |
| `HeliApproach` | an approach and take-off path: `Value` the pad's part id, `HeadingDeg` the heading helicopters come in on |
| `HeliStand` | a 1.2 D stand: `Value` the pad it serves (0: any) |
| `HeliFireCover` | the fire cover: `Value` its category H0 to H3 |
| `HeliCharger` | a vertiport charger: `Value` kW, `Count` the stand it serves (0: any within 15 m) |

**Sizes** (`HeliportDesign.Size`, from D): the take-off area (FATO) 1.5 D, the
touchdown area (TLOF) 0.83 D, the safety area round the FATO a quarter D and 3 m at
least. A 13 m helicopter: FATO 19.5 m, TLOF 10.8 m, a 26 m site. A stand is 1.2 D.

**Approach paths** (`HeliportReview.Check`): a pad needs at least two (none: refused;
fewer than `min_paths` or the widest pair under `path_separation_deg`, 135°: warned).
The surface along each path rises 12.5 % (1:8, `slope_pct`) from the safety area's edge
and widens 15 % a side, 1 km long; anything above the pad's own level on the take-off
and safety areas, or piercing a surface, refuses. A **vertiport** also keeps its
reference volume clear: 30.5 m tall, 3 D wide and 4 D long (EASA PTS-VPT-DSN D.485).

**Class 1** (decision AH2): at an **elevated or congested** pad (`HeliPad.HeightM > 0`; a
dense cell of the town, which `AddHeliLineCommand` reads from the helicopters' airspace),
a craft that cannot fly performance class 1 (`HelicopterServiceType.Class1`, a twin or
a multi-motor electric craft; `class1 = true` in `helicopters.toml`) is refused
(`heliport.class1 = 2`), only warned (1) or not asked (0). The EU and the UK refuse; the
US warns (see the region example below). This is asked of a new line; one that is there flies
on when the town grows round its pad ("Congested pads" below, #1728). A craft longer than the pad's D
(`HelicopterServiceType.DiameterM`) is refused.

**Movements** (AH3): a shuttle line is a take-off and a landing a headway at each end
(`HeliportDesign.LineMovementsPerHour`); a pad's busy hour is the sum of its lines.
More than 6 an hour warns, more than 12 refuses (`movements_preferred`,
`movements_limit`), lowered by the region's `movement_cap` and the player's own cap on
the pad (`AirportPart.Count`). `HeliLineSet.Add` takes the types of the other lines
(`typeOf`) to count them and refuses the line that would pass the limit.

**Fire cover** (AH4): the category H0 to H3 a pad needs follows its helicopter's
fuselage (D × `fuselage_share` 0.8: under 8, 12, 16 m begin H1, H2, H3; Annex 14 table
6-1). An elevated pad without a `HeliFireCover` of that category is refused
(`fire_elevated`); a pad on the ground only warns (`fire_ground`). An elevated pad on a
building also needs a lift or a stair core (`elevated_core`).

**Hub faces** (the seam for #1367): a pad's host (`HeliHost`: station, car park,
building, terminal) and its core are in its flags; `HeliportDesign.HubFace(pad)` gives
the pad as a `HeliHubFace` (the host, the height, lift, stair) for a hub to adopt as
one face of its building. Today no station or car park is built from parts, so the
presets stand a roof pad on a host that is only named: the building must be placed
there by the player.

**Rules** (`aerodrome_rules.heliport`, and the same names in a `regions` entry, read
as `heliport.<name>`: see `HeliportRules.Keys`):

| Key | Default | What |
| --- | --- | --- |
| `default_d_m` | 13 | D of a pad that gives none (the old pads) |
| `fato_factor`, `fato_min_m` | 1.5, 0 | the take-off area (the FAA's transport pads 1.66 D and 30.5 m) |
| `tlof_factor` | 0.83 | the touchdown area |
| `safety_factor`, `safety_min_m` | 0.25, 3 | the safety area |
| `min_paths`, `path_separation_deg` | 2, 135 | approach paths |
| `slope_pct`, `divergence_pct`, `surface_length_m` | 12.5, 15, 1 000 | the approach surface |
| `class1` | 2 | the class 1 rule: 0 off, 1 warns, 2 refuses |
| `movements_preferred`, `movements_limit`, `movement_cap` | 6, 12, 0 | busy-hour movements a pad; the cap is the region's (0: none) |
| `fire_elevated`, `fire_ground`, `elevated_core` | 2, 1, 2 | levels as `class1` |
| `fuselage_share`, `fire_h1_m`, `fire_h2_m`, `fire_h3_m` | 0.8, 8, 12, 16 | the fire category |
| `vertical_box_m`, `vertical_box_width_d`, `vertical_box_length_d` | 30.5, 3, 4 | a vertiport's reference volume |
| `stand_factor` | 1.2 | a stand's size in D |

```lua
aerodrome_rules = {
  heliport = { class1 = 2, movement_cap = 0 },        -- the EASA default
  regions = { us = { countries = { "US" }, heliport = { class1 = 1 } } },  -- the US only warns (as the shipped rulesets have it)
}
```

**Presets** (AP1, kind `heliport` in `airport-presets.toml`; the keys are `pad_d_m`,
`pads`, `paths`, `pad_height_m`, `host`, `lift`, `stair`, `vertiport`, `heli_stands`,
`charger_kw`, `fire_cover`; `HeliportPresets.Build` lays them out and
`AirportPresets.Heliports` lists them; `AirportPresets.All` is the airports only):

| Id | What |
| --- | --- |
| `heliport-ground` | one pad (D 13) on the ground, 2 paths, 2 stands, fire cover |
| `heliport-roof` | one pad 40 m up on a building, lift and stair, fire cover |
| `heliport-twin` | two pads (D 16), 3 paths each, 4 stands, fire cover |
| `vertiport` | one pad (D 12), vertical box, 3 stands with 350 kW chargers |
| `vertiport-roof` | a vertiport 18 m up on a car park, lift and stair, 2 stands with chargers |

Build one with its tile in the HUD, the `heli place` console command or
`PlaceHeliportCommand`; `heli ports` lists the heliports and their findings.

**Tools** (issue #1444, `PathToolsHud.Heliports.cs`; the helicopters' tab of the dock): a
tile for each preset, one each for a single pad, approach path, stand, charger and fire
cover, and two that remove a part or a whole heliport. A preset or a pad takes a second
click for the heading its first path is flown in on. Options: the design length (10, 12,
13, 16, 20 m), the number of paths, helicopter or vertiport pad, the charger's power
(150, 350, 600 kW) and the pad's own cap on movements an hour. While placing, the outline
of the areas and paths is drawn, and the hint gives the price with the first warnings, or
why it cannot be built.

- A part joins the airport with parts it is drawn on, or else the heliport nearest within
  120 m (`HeliportParts.JoinM`); a pad with none near begins a heliport of its own; the other
  parts need one (`AddHeliportPartCommand`, `RemoveHeliportPartCommand`).
- A pad clicked on a building stands on its roof, 1 m above it, with its lift, its stair
  and the foam its fire category asks for. A roof preset takes the building's own height
  when it is put on one; with no roof under it, it stands on its own columns at the preset's
  height, and the ground must be free as for a ground pad.
- `HeliportParts.Refusal` refuses only what the part added makes worse: a finding that was
  there before does not stop another part. On top of the review it refuses fire cover or a
  charger on a pad's safety area, and stands that overlap one another or hold a charger or
  fire cover. The ground is checked too: water, a road or a building in the way, protected
  land, another heliport, an airport or a seaplane base's shore (`HeliportEditor.GroundRefusal`).
  An airport and its parts keep off heliports and those shores in turn, and off the airport's
  own pads and helicopter stands (`HeliportParts.OverRefusal`). A heliport has at most
  400 parts, and a part that names a pad or stand must name one of its own
  (`HeliportParts.JoinRefusal`). The deck of a roof pad reaches 40 m for its stands and chargers
  (`HeliportParts.DeckReachM`), and not into a taller building. The city must afford the part with all that comes with it, and
  the parts open after their build days at the game's construction speed.
- Removing the last pad removes the heliport. Nothing is paid back.

**View** (`HeliportView`; the layout is `HeliportPieces`, Unity-free): the pads, stands,
chargers, fire cover, decks, columns and lift shafts are models of `core.europe-airports`
(`heli-pad`, `vertipad`, `heli-stand`, `heli-charger`, `heli-fire-station`,
`heli-fire-post`, `heli-deck`, `heli-column`, `heli-core`), sized to the pad's design
helicopter. A pad on a slope is levelled on a deck.

**Congested pads** are looked at once a day (`HeliShuttleSystem`,
`HeliportBook.RefreshCongested`) and again when a line is opened: a pad the town has grown
round becomes congested, and one it left stops being so. Where class 1 is refused, no new
line whose helicopters cannot fly it may use the pad, but a line that is there flies on (#1728).
The player is told once, the day the pad becomes congested (`HeliLineSet.Outgrown`), and the
line's figures, the pad's card and `heli` say so as long as it lasts (`HeliLineSet.OutgrownWarning`).
A line that an older save has stopped for this flies again from the next day, without a notice.
A rooftop outside such an area warns of nothing (`HeliportReview.Outgrown`), and `heli pads`
marks the congested ones.

### Parts

`AirportPart` (`AirportPartKind`, saved by value): its id (from 1 in its
plan, never reused), points (a runway's two ends, a taxiway's or hydrant
line's centre line, an apron's outline, a building's or stand's middle), letter,
heading (a stand's nose, a building's front), size, value, count, flags,
price and opening day.

| Kind | Value / count | Price [E] | Build days [E] | Posts [E] |
| --- | --- | --- | --- | --- |
| Runway | — | €150/m² paved + €2 M | 300 + 5 a 100 m | 10 operator |
| Taxiway (flag: rapid exit) | — | €150/m² paved | 90 + 2 a 100 m | — |
| Apron | — | €200/m² | 90 + 1 a 1 000 m² | — |
| Stand: contact, MARS, walk-out, remote (flag: hydrant) | bridges | €0.3 M + €1.6 M a bridge; a hydrant pit €1 M (€2.5 M under an open stand) | 45 + 30 a bridge | 20 handler |
| Terminal | busy-hour passengers | €3 500/m², or two floors at €5 500/m² over 800 an hour | 240 + 1 a 50 m², at most 900 | a quarter of its passengers operator, a fifth shops |
| Tower | height, m | €8 M to 30 m, €25 M to 50 m, €60 M | 360 | 6 or 16 ATC |
| Fire station | category / tenders | €5 M + €1.2 M a tender | 240 | 12 a tender, operator |
| De-icing pad | (letter) | €200/m² + €2 M | 120 | 10 handler |
| Fuel farm (flag: bund) | storage m³; tanks (count, 0: a tank of 3 000 m³, at least three) | €2 M + €1 000/m³ (the bund is in it) | 270 | 8 fuel |
| Hydrant line | — | €500/m | 60 | 2 fuel |
| Fuel pipeline | flow, m³ an hour (0: the rules') | €1 300/m (€1.3 M a km) | 60 + 1 a 100 m | 1 fuel |
| Fuel rack | road tankers (value), racks (count) | €0.3 M a rack + €0.225 M a tanker | 60 | 2 a rack and a driver a tanker, fuel |
| Bowser bay | refuellers | €0.5 M + €0.5 M each | 30 | 3 a refueller, fuel |
| Hangar | — | €1 500/m² | 300 | 80 operator |
| Windsock | 1: lit, on a mast | €20 000, lit €40 000 | 3 | — |
| Apron service road (#1417) | count: lanes (1 or 2) | €120/m² | 30 + 1 a 100 m | — |
| Vehicle yard (#1417) | value: stands served (0: the rules' 10) / count: charging bays | €1.5 M + €200/m² + €40 000 a bay | 120 | 4 + 1 for two stands, its handler's |


The control and navigation parts (issue #1418) are in "Air traffic control"
below.

The terminal's own parts (processor hall, processors, piers, satellites,
connectors, gates, kerb, car parks, rail hub, support buildings) are listed
under "Terminals" below. An airport built before them keeps its single
Terminal part, which still counts as before.

The cargo parts (sheds, rooms, truck docks, freighter stands, issue #1421) are listed
under "Air cargo" below.

Each part opens its build days (at the game's construction speed) after it
is ordered; until then it is drawn as a site and does nothing. A stand
still being built keeps its number, so the planes keep theirs, and takes no
plane. An airport placed as a preset opens when the last of its parts does.

### The taxiway network

`TaxiNetwork` joins the runway's centre line and the open taxiways' centre
lines into a graph: split where they cross, an end within 8 m of a line
joined to it, a fillet at every turn over 10° (on the letter's turn radius),
a holding position where a taxiway crosses the runway-holding distance
(Table 3-2; a bay within 300 m of a runway end). `Route` is the shortest way
(the runway only when allowed, at five times its length); `DriveLength` the
fire service's drive over all of it. A rapid exit leaves the runway at 30°
on the code's turn-off radius (550 m, 275 m for code 1–2) and runs straight
to where it was drawn to (`TaxiNetwork.RapidExit`). The planes taxi over the
whole network (next section).

**Drawn as one pavement** (`TaxiwayPaving`, #1703). The taxiways of an
airport, an old one's too, are one mesh in the taxiway model's materials,
not models laid over each other. Its edge lines and lights are the outline
of all the taxiways together, so they stop where another taxiway or the
runway begins; the shoulders lie only where no asphalt does. Every turn up
to 155° that has room for a curve of 8 m or more gets one, paved on its
inside, and one yellow line along it; the straight line runs through once
where there is a way straight on, and stops at the curve where there is
none. A turn onto a runway stub too short for the curve gets none, nor do two
exits that cross on the runway. A
taxiway still being built leaves no opening in the others' edges.

### Taxi routes (issues #1427 and #1446)

At an airport of parts `TaxiRouter` (`Airfield.Router`, made once from the
network) gives each plane its way between its stand and the runway. An old
airport of the fixed layout has no network: its planes keep to its one
taxiway line and holding bay, as before.

**Out.** Every plane for a runway end lines up from the same place, the
taxiway that meets the runway within 130 m of that end; it waits with its
nose at the holding position. With no taxiway there it taxies back along
the runway, which counts five times its length. **In.** A landed plane
takes the exit that gets it to its stand soonest, the time on the runway
counted twice, among those it can slow down for: a turn of 45° or less in
its direction is a rapid exit, taken at 93 km/h (65 km/h at code 1–2, less
on a short one), the others at taxiing speed. With none ahead it turns
round and taxies back. Of two taxiways side by side, departures prefer the
one nearer the runway and landed planes the one nearer the stands.
Crossing another runway counts as 400 m more.

**Blocks.** `TaxiBlocks` (`TaxiBlocks.Network.cs`) cuts every taxiway into
lengths of at most 100 m. A plane claims its whole way over them at once,
as at an old airport, but departures for one runway end may follow each
other over the same blocks, each a place (the longest plane and 20 m)
behind the one ahead. They wait in line on the last stretch of their ways,
which the router makes 400 m long where the taxiways allow it: at most five
are under way at once, one at the holding position and up to four behind
it, clear of the landed planes' ways. Landed planes on the same way in
follow each other too, a block apart. A plane about to land must have its
exit free, or it goes around; and it gets one only if every plane waiting
at an exit can still reach its stand afterwards, so none waits on another
for good. Of the planes that want the same block the one that has waited
longest goes first, landed ones with 10 minutes' start. While a landed
plane is held up at a runway's exit, no other starts its approach to that
runway: it waits in the stack. Nor does one start that would touch down
before the landing ahead has left the runway by its exit (10 s to spare).
A departure stays at its stand while a plane is about to land whose exit it
would still be standing in the way of. Where the exit is also the
departures' way onto the runway (an airport with one link) the two take
turns: planes that have left their stands go first, and landings wait for a
departure that has been ready for 10 minutes. The ways and blocks of an
airport are kept when another airport is edited.

**Runways crossed** are blocks of their own (`RunwayCrossing`), not part
of the way claimed at the stand. The plane stops short with its nose at
the holding position, crosses when no plane is on that runway, lining up
or about to land, and gives it back once its tail is clear. Two runways
too close together to wait between are crossed as one. Nothing of this is
saved: it is worked out again each step from the plane's place and speed.

### Presets

`AirportPresets` lays out each preset by the code tables: the runway; a
parallel taxiway at the Table 3-1 separation (rounded up to 5 m) with a
link at each end and its rapid exits; the stands in a row beyond the
taxiway's object clearance, contact and MARS stands in the middle, the
others either side; the apron under them; the terminal behind; the tower and
the fire station at the apron's ends; the fuel parts, de-icing pad and hangar
beyond; a windsock by end A. The price is the sum of its parts'.

| Id | Shown as | Runway (default) | Letter, approach | Stands | Terminal pax/h | Tower, fire | Fuel | Other |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `ga-airfield` | regional | 600–1 200 m (900) | B, visual | 6 walk-out B | 60 | —, category 2 | 1 refueller | hangar |
| `regional` | regional | 1 320–2 700 m (1 800) | C, non-precision | 4 walk-out | 400 | 25 m, 6 | 500 m³, 2 tankers, 2 refuellers | |
| `low-cost` | regional | 1 800–3 000 m (2 400) | C, precision, 1 rapid exit | 8 walk-out | 1 000 | 30 m, 7 | 2 000 m³, 6 tankers, 4 refuellers | |
| `international` | international | 2 400–4 020 m (3 000) | E, precision, 2 rapid exits | 6 contact, 2 MARS, 4 remote | 1 800 | 44 m, 9 | 8 000 m³, pipeline, 4 tankers, hydrants, 3 refuellers | de-icing pad, hangar |
| `hub-starter` | international | 3 000–4 200 m (3 600) | F, precision, 2 rapid exits | 8 contact, 4 MARS, 8 remote E | 3 000 | 60 m, 10 | 20 000 m³, pipeline, 8 tankers, hydrants, 4 refuellers | de-icing pad, hangar |
| `pier-airport` | international | 2 700–4 200 m (3 300) | E, precision, 2 rapid exits | 2 piers: 16 contact, 4 MARS; 4 remote | 3 500 | 60 m, 9 | 16 000 m³, pipeline, 6 tankers, hydrants, 3 refuellers | rail hub, de-icing pad, hangar |
| `satellite-hub` | international | 3 000–4 200 m (3 600) | F, precision, 2 rapid exits | 2 satellites: 20 contact, 8 MARS; 4 remote E | 4 500 | 80 m, 10 | 30 000 m³, pipeline, 8 tankers, hydrants, 4 refuellers | underground people mover, rail hub, de-icing pad, hangar |

"Shown as" is the old type it charges landing fees by and is listed with.

**Piers and satellites** (issue #1450, `AirportPresets.Concourses.cs`) take the
contact and MARS stands, shared out evenly along their sides, the MARS stands
first. Piers reach from the hall towards the runway, a taxiway down each side
from the parallel one, two piers sharing the one between them; remote stands
stand either side of them. Satellites are rows parallel to the runway between it
and the hall, a taxiway behind each joined to the parallel one at both ends,
remote stands before the hall; a connector in a tunnel, a people mover or a
walkway, runs from the hall to the nearest and on to the next. Every distance is
the code tables' for the widest stand, the first building stands back under the
transitional surface, each stand's lounge is at its head, and the apron roads
follow the heads: one round each satellite with its own yards, one along the
hall's face and up each side of every pier with the yards beyond the hall's ends.

A general-aviation airfield plans for light aircraft (`AircraftClass.Light`,
four seats); they fly there ("Light aircraft" below).

**Presets are package data.** They are the `airport-presets` catalogue of
the transport files (docs/MODDING.md "Transport types"); the base game's are
`core.transport/transport/airport-presets.toml`, and a mod adds a preset, or
replaces one by its id, like any transport type. Its tile in the dock is its
own layout seen from above (`AirportPresetPicture`, #1703), unless the package
ships `pictures/tool/transport.airport.preset.<id>.png`; heliports
(`transport.heli.port.<id>`) and seaplane bases (`transport.sea.preset.<id>`)
have theirs the same way. One table per preset, named
by its id; the keys are `AirportPreset`'s fields in snake_case:

| Key | What it is |
| --- | --- |
| `name` | English, translated when shown (needed) |
| `kind` | `airport` (the default); `heliport` (heliports and vertiports, #1423: see "Heliports and vertiports"); `seaplane-base` (#1424) will share the format and is refused until it is built |
| `type_id` | the `airports` type it is shown and charged as (needed for an airport) |
| `min_runway_m`, `max_runway_m`, `default_runway_m` | the runway's range, metres (needed for an airport) |
| `letter`, `approach` | the runway's and main taxiways' code letter `a` to `f` (needed for an airport), and `visual`, `non-precision` or `precision` at both ends |
| `rapid_exits` | 0, 1 or 2 |
| `contact_stands`, `mars_stands`, `walk_out_stands`, `remote_stands` | how many of each |
| `contact_letter`, `remote_letter` | the contact and walk-out stands' letter, and the remote stands' (default `c`; MARS stands are code E) |
| `terminal_passengers_per_hour`, `tower_m`, `fire_category` | 0 or left out: none |
| `fuel_farm_m3`, `hydrant`, `refuellers` | the fuel farm's storage, a hydrant line to the contact and MARS stands, refuellers at a bowser bay |
| `fuel_tankers`, `fuel_pipeline` | road tankers bringing fuel to the farm (a rack for every four), and a pipeline of 2 km to the supplier |
| `de_icing_pad`, `hangar` | true or false |
| `navaids` | the approach kit (issue #1418): `none` (the default), `rnav`, `cat1`, `cat2`, `cat3` ("Air traffic control" below); `rnav` needs an instrument runway, `cat1` and up a precision one |
| `radar`, `afis` | a surveillance radar and ADS-B/MLAT; an AFIS unit where there is no tower (true or false) |
| `international`, `rail_hub` | true or false: the hall takes international flights (passport control), and a rail hub is laid out under it (#1416) |
| `car_park_spaces` | the car park's spaces; 0 or left out: sized for the busy hour |
| `piers`, `satellites`, `people_mover` | how many piers (at most 8) or satellites (at most 6) the contact and MARS stands are at, not both (#1450); true: people movers to the satellites, else walkways |

A preset is refused, and left out, when a key is not one of these (a part
the format does not know) or it breaks the code's rules
(`AirportPresets.Check`): a runway range out of order or past 6 000 m; a
letter the shortest runway's code number has no Table 3-1 separation for
(letter E on a code 2 runway); stands of a bigger letter than the runway;
MARS stands below letter E; rapid exits off a code 3 or 4 runway; a hydrant
without a fuel farm or the stands it reaches; no stands or more than 200;
piers and satellites at once, a side of one without a stand, walk-out stands
beside piers, or more of them than fit along the shortest runway;
a fire category past 10. A `type_id` no airports type has is reported when
the game's types are put together. The price is still the sum of the parts
a preset lays out, worked out where it is placed.

### Checks (`AirportReview.Check`)

Before the airport is laid out with a new part, its shape is looked at
(`AirportPartLimits.ShapeRefusal`, #1458): an apron whose outline crosses or
touches itself, a part off the map or one far larger than any airport's is
refused. A command from another player is held to what its part's kind can
be as well (`AirportPartLimits.Problem`): a terminal has 4 m² of floor for
each busy-hour passenger, a vehicle yard 120 m² for each stand, a fuel farm
the ground of its tanks (at most 100), and nobody sends the flag that only a
converted old airport's stands have.

Refusals stop a part (or a preset) being built; warnings are shown:

- **Runway** (each of them, in its own frame): nothing but frangible parts
  (taxiways, the windsock, hydrant lines, other runways) on its strip (`AerodromeCode.StripHalfWidth`,
  with 60 m beyond each end) — refused; a part in the runway end safety area
  (twice the runway's width) within `resa_limit_m` refused, within
  `resa_preferred_m` warned; the runways together usable less than
  `usability_preferred_pct` of the time in the climate's winds, each at its
  code's crosswind limit — warned (Annex 14's 95 % is for the system).
- **Runways together** (issue #1419, "Several runways" below): parallels
  nearer than the visual spacing refused; a landing runway beside a take-off
  runway too close for segregated use warned; no runway taking arrivals, or
  none taking departures, warned.
- **Taxiways**: a stretch running with any runway (within 15°) nearer than
  `taxiway_separation_limit_share` of Table 3-1 refused, nearer than all of
  it warned; a building within the taxiway's object clearance refused; a
  rapid exit outside 25°–45° of the runway nearest its start warned.
- **Stands**: two overlapping refused (an old airport's 45 m stands 40 m
  apart stay legal); a stand no taxiway or apron reaches warned.
- **Fire**: no station warned (light aircraft only); the drive (turn-out
  and the network's way at `fire_speed_kmh` to the farthest open runway's far end) over
  `fire_preferred_s` warned, over `fire_limit_s` warned and the category
  capped to `fire_late_category` (`AirportReview.Fire`; a converted old
  airport's station keeps the cover it had).
- **Tower and navigation aids** (issue #1418, `AtcSiting.Check`; "Air
  traffic control" below): never refused, only warned; the tower's view is
  checked to the far end of every runway.
- **Cargo** (issue #1421, `AirportCargo.Check`): in "Air cargo" below.
- **Height (soft layer)**: a building rising through the transitional surface
  (1 in 7 from each runway's strip edge) warned. The map's own height limits still
  refuse as before.

The ground checks every airport takes (the map, water, protected land, what
is built there, a road at the terminal's forecourt) come after, as before.

### Gradients (issue #1429)

`Core/Air/AirportGradients.cs` checks each part against the ground it lies on,
with the keys above: over the preferred value warns, over the limit refuses
(decision AC3).

- **Runway**: its climb from end to end, by code number, and the ground's
  distance from that straight grade (`max_grading_m`). It is built on the grade.
- **Taxiway**: the steepest 60 m piece [E] of its centre line, by code letter.
- **Stand**: the slope of the plane that fits the ground under it best.

- **Cargo buildings, truck docks and lorry yards** (#1421): the slope of the
  plane that fits the ground under them best, at most 3 % for a building and
  5 % for docks and yards, and no more than 1.5 m off that plane anywhere [G].
  Levelling lays them on their plane.

Aprons are not checked beyond their stands: Annex 14 gives a value for stands
only. A part is checked when it is placed (a preset: all its parts);
`airport check` in the console lists an airport's gradient findings. Old
fixed-layout airports get the runway's check.

**Levelling the ground.** Where the gradients refuse a part or a preset, the
tools can level the ground first (an option of
the submenu, on at the start; `level` after `airport preset` and
`airport addrunway` in the console; the
commands' `Level` field). `AirportGrading` gives each part a bed within the
preferred gradients: a runway's graded strip, a taxiway's and stand's width,
and one common plane under a preset. Beside a bed the ground is cut or filled
at 1 : 1.5, up to 45 m away, so at most 30 m deep; deeper is refused.
The ground under the airport's own runways, taxiways, stands, buildings and
heliport parts is never touched for a part added beside them; a taxiway meets them at their
height, and one that cannot within its limit is refused.
`TerrainGrading` works the cubic metres and the price with the terraforming
tool's rates (`Terraformer.Price`), shown before the click as part of the
cost and paid with the airport. Where nothing is too steep nothing is
levelled. Removing the airport leaves the ground as it is.

### Capacity (`AirportReview.Capacity`)

The aircraft first: the largest planning class within the runway's and the
largest open stand's letter, whose corrected field length the runway meets
(a payload cut allowed), and whose fire category the fire cover reaches.
Then, as before, the least of three passengers an hour, and `Limit` names it:

- **runway**: 28 movements an hour with a parallel taxiway, 3 more a rapid
  exit (two at most), 2 more for a non-precision and 4 for a precision
  approach (the category its kit flies, not only the one declared); 10
  without a parallel taxiway (landings backtrack: `Taxiways`); with
  several runways each has its own figure (a runway other than the first
  has a parallel taxiway when taxiways run beside it along 60 % of it; a
  rapid exit counts for the runway nearest it) and they add up by how they
  work together ("Several runways" below); then the control's tier caps the
  whole: 10 with a windsock only and 15 with an AFIS unit, and a tower short
  of staff lower (`Tower`; "Air traffic control" below) [E, after FAA AC 150/5060-5];
- **stands**: each open stand that takes the aircraft turns it round in its
  own turnaround time (below), 120 / minutes movements an hour each (freighter
  stands are left out, here and for the largest aircraft);
- **terminal**: the open terminals' busy-hour passengers: an old Terminal
  part's figure, plus the capacity chain of a terminal of parts (below,
  "Terminals"), whose slowest link it is.

A year is the busy hours of the airport's size, banded by its passengers a
year (decision AC7): 2 000 under a million, 2 500 under ten, 2 900 under
twenty, 3 300 above. (This page said earlier that every airport has 3 300
busy hours a year; that is a large airport's figure, and old airports still
use it.) An airport no aircraft can use has `Limit` `Aircraft`.

### Several runways (issue #1419)

An airport of parts may have more than one runway part. The first one in
the plan is the airport's runway (`Airport.Runway`): the frame the parts are
laid out in, the one the old fixed airports have, and it cannot be taken away
while others remain. The others are drawn with the runway tool (two ends; the
submenu sets the code letter and the use) or `airport addrunway`; each keeps
its own surveyed end heights (`AirportPart.SetRunwayHeights`) and its **use**
(`AirportPart.Use`, `RunwayUse`): mixed (the default; every runway of an
older save), arrivals or departures (`SetRunwayUseCommand`, `airport
runway <id> …`). The plan's format does not change: the use is the part's
`Value` and the heights its `SizeX`/`SizeZ`, marked by flag 128.

`AirportLayout.Runways` (`LaidRunway`) has every runway, the first first,
and `AirportLayout.RunwayEnds` (`RunwayEnd`) each runway's two ends: the
threshold, the heading, the designator and the approach. `RunwayEnd` is the
one place a runway end's data lives; what air traffic control (#1418) adds
per end belongs there. **Designators** are the heading in tens of degrees,
and two or three parallels of one number get L, C and R from left to right
as the landing planes see them (`RunwayLayout.Designators`); four or more
keep the bare number. They are painted on the runway (`RunwayMarks`,
`AirportView`; issue #1447): 15 m high, 66 m in from each threshold, once
the section is paved. The airport's card lists its runways and pairs, the
airspace overlay draws a line between each pair in its class's colour, and
the runway tool names the class with each standing runway while drawing.

**How two runways work together** (`RunwayLayout.Pair`, `RunwayLink`;
decision AC11, ICAO Annex 14 §3.1.10 and Doc 9643 everywhere):

| Link | When | Flights | Adds (of its own) |
|---|---|---|---|
| Independent | parallels ≥ 1 035 m apart; not parallel and never within 1 035 m | apart | 90 % |
| Segregated | parallels, one for arrivals and one for departures, ≥ 760 m (staggered: 30 m less a 150 m the arrival threshold stands nearer the arriving planes, never under 300 m; 30 m more a 150 m the other way) | apart | 60 % |
| Dependent | parallels 915 m to 1 035 m | arrivals across them 40 s apart | 50 % |
| Departures | parallels 760 m to 915 m | arrivals as on one runway | 40 % |
| Close | parallels from the visual spacing to 760 m | arrivals and departures as on one runway; a take-off waits for a landing | 10 % |
| TooClose | parallels under the visual spacing (210 m code 3–4, 150 m code 2, 120 m code 1) | refused; flown as one runway | 0 |
| Crossing | the centre lines meet | a plane on one keeps the other; arrivals across them 60 s apart; departures as on one runway | 30 % |
| Converging | not parallel, within 1 035 m | arrivals across them 40 s apart | 40 % |

Parallel is within 10°. The movements: the runway with the highest own
figure counts whole, each other adds its own times its gain with the runway
it works with worst among those already counted, the mean of the two ways
the runways are used (`RunwayLayout.Movements`). Every figure is a rule:
`aerodrome_rules.runways` (`RunwayRules`), a sub-table read as
`runways.<field>` and set per region like the others:
`independent_approaches_m` 1035, `dependent_approaches_m` 915,
`independent_departures_m` 760, `segregated_min_m` 300, `stagger_step_m`
150, `stagger_change_m` 30, `visual_code34_m` 210, `visual_code2_m` 150,
`visual_code1_m` 120, `parallel_within_deg` 10, `gain_independent_pct` 90,
`gain_segregated_pct` 60, `gain_dependent_pct` 50, `gain_departures_pct` 40,
`gain_close_pct` 10, `gain_crossing_pct` 30, `gain_converging_pct` 40,
`dependent_arrival_gap_s` 40, `crossing_arrival_gap_s` 60, `recat` true.

**Wake** (`WakeSeparation`). A plane's RECAT-EU group comes from its ICAO
wake category and span (A super; B heavy of 60 m or more, C other heavy;
D medium of 32 m or more, E other medium; F light). The flights space a
landing behind the last on its runway by the wake distance at its approach
speed, and a take-off behind the last by the wake time, never less than the
runway's own 120 s and 60 s. The take-off gap also holds across two runways
whose departures meet (`WakeSeparation.DeparturesMeet`, issue #1446):
parallels under 760 m apart, runways that cross, and runways whose
take-offs cross ahead, up to 2.5 km beyond their ends; a plane does not
line up while another lines up on such a runway. `recat = false` uses ICAO Doc 4444's four
categories instead. The capacity keeps the FAA figures above (they already
assume a mix of aircraft); the wake acts in the flights.

**Flights.** Every open runway is flown (`Airport.ToAirfield`: each runway
with its part id as `Runway.Id`, its use, its own taxi line, and what it
takes, `Airfield.AdmitsOn`). An arrival goes to the runway that takes
arrivals with the earliest slot (then the longest); a plane leaving its
stand to the departure runway it may use with the fewest planes on their
way to it. A new runway is used the way the longest is, and idle parallels
turn with it, so parallels are never used head on. The holding stacks are
the airport's, one a route, laid out on its longest runway; a plane picks
its runway when it leaves the stack. The airspace book has the paths of
every runway. A runway taken away moves its planes to the longest.

### Turnaround (issue #1417, version 1)

`Turnaround.Work` works out a turn as a task graph, from on-block to
off-block, the critical path deciding: deplane (passengers at 20 a minute a
door, 25 for twin-aisles; at a contact stand through its bridges, else up to
two doors and stairs or a bus), clean, cater (after deplaning), unload and
load the holds (1.5 minutes a container a loader at each hold), fuel, board
(once cleaned and catered; 12 a minute a door, 15 for twin-aisles), close.
Fuel runs alongside the passengers where `fuel_with_passengers` allows it,
else after deplaning, and boarding waits for it. The fuel comes from a
hydrant (about 4 000 L a minute, at a stand with a hydrant pit when a fuel
farm and a hydrant line are open), a refueller from a bowser bay (2 500 L a
minute, 40 m³ a trip), or a tanker from outside (1 000 L a minute, and a wait).
On frost days without a de-icing pad a departure waits `deicing_delay_min`
(averaged over the year's frost days).

The ground vehicles (tugs, baggage trains, loaders, catering lorries, buses,
stairs, dispensers, cleaning) are only counted (decision AS6): a task whose
vehicles are all busy with the airport's other turns waits for one, never
fails. Version 1 gives an airport enough of each but its refuellers. Checks:
an ATR 72 turns in 20–30 minutes, an A320 at a bridge in about 40, a
twin-aisle in 60–75. The flights use it: `Airfield.TurnaroundSeconds` (by
stand and the planes turning round there) at an airport of parts, which also
turns away the types it cannot take (`Airfield.Admits`) and those whose
crosswind limit today's wind exceeds (`Airfield.CrosswindLimitKt`).

A **freighter's** turn (issue #1421, `Airfield.FreighterTurnSeconds`) follows
the goods it brought and takes (`Turnaround.FreightWork`): full both ways it is
`cargo.freighter_turn_min_narrow` or `_wide` (75 or 150 minutes), with less its
share of that, but never under its fuelling, and never faster than the airport's
cargo buildings pass the tonnes over their front, which the freighters at their
stands share. Before the first cargo shed or freighter stand has opened it is
the turn it always was.

### Ground handling (issue #1417 follow-up)

An apron service road (`AirportPartKind.ServiceRoad`, the road kind
`core.apron-service-road`: two 3.5 m concrete lanes at 25 km/h, or one) is
drawn as a line; it is the ground vehicles' own, not the city's (no public
traffic). A stand of code C and up (`handling.road_letter`) whose head or
tail no apron road passes within `road_reach_m` does not open (decision
AG3): it is drawn shut and takes no planes, and the check says so. An apron
road across a stand's aircraft is refused.

A vehicle yard (`AirportPartKind.GseYard`, decision AG4; about 60 × 40 m
for ten stands, deeper or shallower in proportion) keeps the vehicles of the
stands it serves ("road serves N": its value, else `yard_stands`). The ground
service (`GroundService`) gives each stand the nearest yard by road with room
left, in a fixed order. A yard's fleet is the standard one for its stands
(`GroundVehicles.Fleet`: a tug at each nose-in stand, two baggage trains,
container loaders at code C and up, a belt loader, catering lorries, buses at
remote stands and at the contact stands that board by bus (no gate lounge within reach, #1416's `AirportTerminals.BoardsAs`: its bus gates), stairs where there are no bridges or they reach no gate, dispensers at hydrant
stands, cleaning, an ambulift now and then, a follow-me, and de-icers with a
de-icing pad) times its fleet share (`YardSetting.FleetPct`); its electric
share (`ElectricPct`) is electric, and the electric vehicles beyond its
charging bays × `vehicles_per_charger` stand idle. These are the
turnaround's pools (`Turnaround.Setting.Pools`), now limited: a stand's turns
share them with the other turns of its yard's stands, so a small fleet or a
stand without a yard waits longer. A stand below code C needs no yard and has
enough.

Handlers (decision AC7): the airport company (id 0, always there) handles by
default; the operator licenses others (`AddAirportHandlerCommand`: a licensed
handler or a self-handling airline) and gives them yards
(`SetAirportYardCommand`). Each handler has a colour, and its vehicles are in
it (#1432): the models' `handler_livery` slot is drawn in it
(`AirportHandling.LiveryOf`; a handler without a colour has the airport
company's, apron yellow unless the player sets another). A turn's fee (`fee_cents_per_seat`,
`wide_body_factor` for code D and up; a freighter's is
`cargo.freighter_handling_eur_t` for each tonne it can carry) goes to its stand's handler: the
airport company's is the operator's (the city's, `tariff:airport_handling`,
or the concessionaire's, who pays the city its `concession_fee_bp`), a
licensed handler pays the operator `licence_fee_bp` of it
(`tariff:airport_handling_licence`). The airport company's fleets are
leased: the city pays their price over 12 years, `fleet_upkeep_bp` of it and
their diesel or electricity over `km_per_vehicle_year`; a licensed handler
pays its own, and its yard's posts and its stands' handler posts are not the
city's. Above `min_handlers_passengers` passengers a year, fewer handlers
with a yard than `min_handlers` warns.

The ground vehicles are drawn (decision AG1, `GroundMovements`) from the
45 models of core.vehicles-airport, the electric ones with `-e`: agents
(tugs, baggage tractors with their carts or dollies, loaders, catering,
stairs, buses, dispensers, the ambulift, de-icers, the follow-me) drive
from their yard's gate over the apron roads at `road_speed_kmh`, the last
stretch at `stand_speed_kmh`, to their place round the plane for their task
and back; drawn-only ones (cleaning van, lavatory and water trucks, the
power unit) stand there for it. Chocks and cones lie at the nose the whole
turn and a turboprop has its tail stand while its hold is worked
(core.europe-airports' `gse-chocks-cones`, `gse-tail-stand`). The vehicles
not out on a turn stand in rows in their yard. Nothing of it is saved.
Everything is measured from the stand's stop point, where the nose stops
(the plane's model has its origin in its middle, half its length behind);
a vehicle's model has its origin in its middle and its front at +Z, so one
that works at a door stands half its length off the fuselage's side, its
working end to it: the front of stairs, loaders and catering trucks, the rear
of the service trucks and of the tug with a tow bar. The parked rows are
placed again only when a plane comes or goes or an airport changes, and a
plane's vehicles are drawn within 3 km of the camera (#1457).

**Traffic on the apron roads** (#1455, `GroundTraffic`). The roads are cut
into blocks of 24 m or more, a tractor with four dollies and a gap: one for
each direction on a road of two lanes and before a stand's head on one of a
single lane, whose staging strip has room to pull over; one for both
elsewhere and in a sharp bend, one where roads meet, one at each stand and at each yard's gate. A vehicle's
whole drive is planned when its turn begins: for each block the time it is in
it, waiting at the end of the one before (in the queue, at the junction, for
the other to come through) or in its yard until the next is free. A
planned drive never changes and ends off the road, so a later one always finds
a way after it and nothing can lock. A vehicle leaves earlier when the way is
busy and comes late when that is not enough. It keeps to the side the country
drives on (1.85 m off the middle) where two pass, and a little before and
after; two of the widest (loaders, towbarless tugs) do not pass each other. This is for the eye only: the
turnaround's minutes do not wait for a jam, and nothing of it is saved.

**The pushback** (#1455). A nose-in stand's plane waits for its tug however
its passengers board (`Turnaround.Setting.NoseIn`; a contact stand that
boards by bus too). The tug stays with the plane until it leaves, pushes it back at the nose
wheel along the plane's own pushback path (`GroundMovements.PushTug`), lets go
where the plane starts to taxi, and drives home across the empty stand. Walk-out and remote stands
have no tug.

Older plans (before format 3) and converted old airports keep version 1's counted
vehicles (`AirportGround.Counted`: no roads needed, enough of everything)
until a yard is placed; the presets lay a one-lane road along the stands'
heads, under the bridges and short of the hall, with yards beyond the
terminal's ends.

The tools: "Airport: draw an apron road" and "Airport: place a vehicle
yard" (its middle, then the way its gate faces), the submenu setting a new
yard's electric share and the roads' lanes; console `airport handling`,
`handler` and `yard` (see [COMMANDS.md](COMMANDS.md)). A click on a yard with
nothing in hand opens its card (#1456, `AirportYardInspector`): the airport's
handlers as pictures over their colours, the yard's lit, names and fees on
mouse-over; a click gives another the yard. Two tiles license a handler or an
airline that handles itself (eight handlers at most, each new one in a colour nobody has),
and a row of colours paints the lit handler's vehicles, with a tile that
withdraws its licence.

### Fuel (issue #1420)

**Version 1** — fuel is a cost: a fuel farm (storage, m³), hydrant lines and
pits, and bowser bays (refuellers), each its own part. Each landing at an
airport of parts the city runs, with a fuel farm or a bowser bay open, takes on
the fuel for its next sector (`Turnaround.FuelUplift`: the burn over the
sector, half again, and 300 L to taxi): the city buys it at the region's price
(`jet_fuel_cents_per_litre`, or avgas for a piston plane) and sells it for that
plus the into-plane fee — budget lines `airport_fuel` and `tariff:airport_fuel`.
Old airports book no fuel.

**Stock and cover** (`Core/Air/AirportFuel.cs`, state in `AirportPlan.Fuel`).
A farm holds its storage in tanks (its `count`, else a tank of 3 000 m³ and at
least three); all but one tank is usable, the one held back settles fresh fuel
[P IATA]. A new farm starts 60 % full. Each landing draws its uplift from the
stock; the day's demand joins an average (a seventh of each new day). **Days of
cover** are the stock over that average (`airport fuel` on the console shows
it). A farm sized for 3 days is preferred; below 2 the check warns; a region may
ask for 7 to 12 (`fuel.days_preferred`, `fuel.days_warn`).

**The panel** (issue #1441, `AirportFuelPanel`, `AirportInspector`): the
airport's card shows the stock as a row of filled tanks, the cover as a row
of days (coloured by `fuel.days_warn` and `fuel.days_preferred`), and the
day's demand beside what the pipeline and the road bring. The figures are
on mouse-over.

**Supply** — each day the supply that is up fills the tanks, no further than
they hold:

- a **pipeline** (a part drawn from the farm out to the supplier, €1.3 M a km):
  250 m³ an hour by default (Athens 200 to 300 [P]), continuous;
- **road tankers**: a **rack** part at the farm's edge; per day the fewer of
  what its racks unload (20 each) and what its tankers carry (4 trips of
  36 m³ each);
- a pipeline or rack that does not come within 80 m of a farm brings nothing
  and warns; a farm with neither warns "it will run dry".
- **rail** (issue #1421, `Core/Air/AirportFuelRail.cs`): every tank rack for
  oil of a working freight terminal (#1363; not a firm's own siding) within `cargo.rail_fuel_rack_m`
  (500 m) of a farm, its positions at 78 m³ an hour over the terminal's
  opening hours; or, with no rack near, a siding laid to the farm (a track that
  enters its ground or ends within 80 m of it, `FuelMap.IsSiding`; a line that
  only passes brings nothing) and joined to a line that leaves the map: one
  position's worth over the airside's 16 hours. A day's trains of a rack go to one airport or
  another, not to both. The litres that came by rail are not kept in the save.
  The fuel comes after the pipeline's and before the road tankers'; no strike
  or break stops it.
- Barge supply (decision AF4) waits for its berths. The seam is
  `AirportFuel.ReceiptLitresPerDay(plan, FuelReceiptMode, day)`: give it its
  case there; `Step` adds it.

**Where a pipeline's fuel comes from** (issue #1442, `Core/Air/AirportFuelSources.cs`).
The far end of a pipeline (the one not at a farm) joins, within 250 m, whichever
gives most:

- the city's **oil products pipelines** (issue #255), when a refinery, a depot
  or the map's edge is on the same network: no more than the network has room
  for that day, shared with the city's trade, and than its refineries make;
- a **refinery** at work (a firm that makes a good carried by products
  pipelines): no more than its workers make a day, shared by the airports;
- a **depot**: a tank farm or jetty that takes tankers of liquids;
- the **map's edge**, within 40 m: its whole flow, from the supplier outside.

A pipeline that reaches none of them, or joins a network nothing feeds, brings
nothing, and the checks and the tool say so. A ruleset can assume a distant
supplier that gives such a pipeline a share of its flow, and tops a weaker
source up to it (`fuel.assumed_supplier_pct`, 0 by default). The fuel is not bought from the refinery in the economy. The links are
worked out again each day and when something changes, not saved.

**Road tankers** (issue #1442, `Core/Air/AirportFuelTankers.cs`). Each day a rack
sends for whole loads, as many as the tanks have room for beside what is on the
way and with what the planes will use, beyond the pipelines' share, while the
tankers drive; one that finds the tanks full waits at the rack. The tankers drive on the city's roads as traffic (tank lorries with
dangerous goods, so they keep out of tunnels closed to those) from the nearest
refinery or depot, or from where the nearest road comes into the map; they unload
at the rack (45 calendar minutes a load, at least ten seconds of play) and drive
back empty. The fuel is in the tanks only then, so a jam delays it. The calendar
runs much faster than traffic, so one drive may bring several loads. Without a
road within 500 m of both ends, with no traffic, or when a road edit takes a
tanker off, it arrives by an estimate: fuel never vanishes.

**Disruptions** (issue #1440, `Core/Air/AirportFuelSupply.cs`). By the region's
rules a tanker drivers' strike stops the road tankers of every airport (once in
ten years, 2 to 7 days), and an airport's pipeline breaks (once in twenty years,
3 to 10 days). Each day's draw depends only on the world's seed, the day and the
airport, so it is the same on every machine and after a load. Tankers already on
the road still arrive. `airport fuel disrupt pipeline|road <days>` on the console
or a scenario sets one off (`DisruptAirportFuelCommand`, with the god-mode
disasters cheat in a game); 0 days ends it. A pipeline brings a day's fuel as the
day begins, so one broken by hand misses that many days from the next.

**Notices** on the timeline, source `airport_fuel` (a plugin hears them as the
`notification` event): a strike or a break and its days, the supply back, and
the stock going low (below `fuel.days_warn`), below the airlines' own-fuel limit,
and empty. Each level is told once, until the cover is back half way between
the warning and the preferred days.

**Running out** — below 1 day of cover (`fuel.days_own_fuel`) the airlines
bring their own fuel: nothing is drawn and the city sells none. With the tanks
empty the long-haul flights are cancelled (`AirportFuel.Admits`, through the
airfield's `Admits`: those types no longer arrive); after 3 days empty
(`fuel.dry_days_medium`) the medium-haul too. Turboprops and light aircraft can
still fly round trip.

**Siting** (checks of `AirportReview.Check`): a farm needs its **bund**
(110 % of its largest tank, `fuel.bund_share`; a flag on the farm, refused
without it; an older save's farms count as bunded); at least 3 tanks
(`fuel.min_tanks`, warns); outside the runway strip and the end safety area
(refused, as for any building); not through the transitional surface (refused);
and `fuel.public_distance_m` (100 m; the US asks 30.5 m) from the terminal
(warns). `AirportFuelSurroundings.Check` looks at the map round the farm (issue
#1442): homes, and public places (shops, service buildings, stations), within
`fuel.public_distance_m`, and surface roads and railways within
`fuel.road_distance_m`. Both only warn; the limit is the 7.6 m (`dangerous_zone` in `freight_places`) that
dangerous goods keep everywhere (#1728, docs/TRANSIT.md "Dangerous goods"): a new fuel farm or rack is refused
nearer to a building or a public road than that, and so is a building or a road nearer to it, but not the
airport's own buildings, its apron roads and the station in its terminal. What stands is not asked again. The
check of the surroundings warns, naming the nearest of each: in the tool before the
farm is built and in `airport check`.

**The farm drawn** — the farm's model (three tanks, pump house and tanker
gantry) stands unstretched at the back of its site; each tank beyond three is a
`fuel-tank` model (in its own bund) in rows of three in front of it, and the
site grows 30 m for each row.

| `aerodrome_rules.fuel` key | Default | What |
| --- | --- | --- |
| `days_preferred`, `days_warn`, `days_own_fuel` | 3, 2, 1 | days of cover: preferred, warn below, airlines bring their own below |
| `min_tanks`, `bund_share`, `tank_m3` | 3, 1.10, 3 000 | tanks a farm needs, the bund's share of the largest tank, a tank's storage when the part gives no count |
| `public_distance_m` | 100 | the farm's distance from the terminal, homes and public places |
| `road_distance_m` | 30 | the farm's distance from public roads and railways |
| `assumed_supplier_pct` | 0 | share of its flow a pipeline gets when it reaches no source (0: none, 100: all) |
| `rack_unload_min` | 45 | calendar minutes to unload a load at the rack |
| `strikes_per_year`, `strike_days_min`, `strike_days_max` | 0.1, 2, 7 | tanker drivers' strikes and their days (0 a year: none) |
| `pipeline_breaks_per_year`, `pipeline_break_days_min`, `pipeline_break_days_max` | 0.05, 3, 10 | breaks of an airport's pipeline and their days |
| `initial_fill_pct` | 60 | what a new farm holds |
| `pipeline_m3_per_hour`, `join_m` | 250, 80 | a pipeline's flow; how near it must come to a farm |
| `tanker_m3`, `tanker_trips_per_day`, `rack_unloads_per_day` | 36, 4, 20 | road tanker supply |
| `dry_days_medium` | 3 | days empty before medium-haul flights are cancelled |

Not yet: sustainable fuel blending (decision AF3).

### Ownership and staff

An airport of parts is run by the city or by a concessionaire
(`AirportPlan.Ownership`, `SetAirportOwnershipCommand`). The city runs it: it
keeps the landing fees and passenger charges, pays the upkeep of every open
part, and the operator's, handler's and fuel supplier's staff. A
concession: the operator keeps the charges and pays the upkeep and its
staff; the city receives `concession_fee_bp` of the charges
(`tariff:airport_concession`). The tower's staff are the state air
navigation service's in either case (a contract tower the city pays is a
hook for #1418, `AirportPlan.ContractTower`, off); the shops' are never the
city's. Posts the city pays have the id `AirportCharges.PostIdBase` (2^27)
plus the airport's number; the others that plus 2^26.

### Placing and changing

| Command | What | Permission |
| --- | --- | --- |
| `PlaceAirportPresetCommand(preset, centre, heading, length, side, level)` | a preset round a runway (its middle, heading from end A to B, length, buildings right +1 or left −1 of the heading), the ground levelled first where asked and needed | `transport.facilities` |
| `AddAirportPartCommand(number, part, level)` | a part on an airport of parts, refused by the checks above or the ground, which is levelled first where asked and needed | `transport.facilities` |
| `RemoveAirportPartCommand(number, partId)` | takes a part away (never the only runway); a cargo building's rooms, racks and truck docks go with it | `transport.remove` |
| `SetAirportCargoRoomCommand(number, shedId, kind, m2)` | how many m² of a room a cargo shed is to have | `transport.facilities` |
| `SetAirportCargoCommand(number, shedId, grade)` | how a cargo shed is worked, its high-bay stores with it | `transport.facilities` |
| `ConvertAirportCommand(number)` | an old airport to parts, free and at once | `transport.facilities` |
| `SetAirportOwnershipCommand(number, ownership)` | the city or a concession | `transport.facilities` |
| `PlaceAirportCommand(type, centre, heading, length, side)`, `RemoveAirportCommand(point)` | an old fixed-layout airport, and closing any airport | `transport.facilities`, `transport.remove` |

The tools (with the public transport tools, `PathToolsHud`): each preset
(click the runway's two ends; the runway, stands and price show before the
second click; the buildings go on the side the submenu's row says); "draw a
taxiway" (click along its centre line from the runway or another taxiway,
Enter finishes); "draw an apron" (its corners, Enter closes it); "place a
stand" (its middle, then the way the nose points; the submenu's rows set
its kind and code letter, which taxiways drawn take too); "convert to
parts"; and the old types' tools and "Close an airport" as before. The
submenu shows only the rows the tool in hand reads (issue #1719,
`WorksOptions`).

**The buildings** (issue #1428, `AirportPlacing`; the tools in
`PathToolsHud.AirportBuildings`) each have a tile with their model's
picture in the dock's "airport-buildings" section, the name and price on
mouse-over: control tower, fire station, de-icing pad, fuel farm, fuel
lorry bay, hangar and windsock, beside the terminal's parts. The footprint
snaps to a grid of 6 m bays in the runway's frame (decision AC15): a
building near a terminal or runway faces it, a second click turns it in
steps of 15°. A hangar is dragged to its size (three clicks, 5 bays at
least each way); the others take the size of their grade, from the
submenu's rows or `[` and `]`: the tower's height (27, 45, 60 or 90 m), the
station's category (3, 5, 7, 9 or 10), the farm's tanks (3, 6, 9, 15 or
30), the bay's lorries (2, 4, 6 or 10), the windsock's lamps.

**While placing**, the card by the cursor has the price, what the command
would refuse, and what `AirportReview.Check` would newly warn of with the
part built (`AirportPlacing.Check`: the findings after less those before,
five at most, the rest counted). A tower, AFIS unit, remote tower, ILS, VOR
or radar is also surveyed against the city's buildings and wind turbines.

**Navigation aids** (issue #1448, `AtcPlacing`; the tools in
`PathToolsHud.AirportNavaids`) are in the "navigation-aids" section: ILS,
approach lights, PAPI, RVR, an RNAV procedure, GBAS, VOR, radar,
multilateration, surface radar, weather station, AFIS unit and remote
tower. One for a runway end goes to the end nearest the click; the others
stand where clicked, up to 30 km from the airport. The zones each keeps
clear are drawn on the ground from the first hover. A second one of the
same at one end is refused by the tool (RVR sensors add up, to three), and one the end's declared approach would not
use is warned of. "Draw a restricted area" takes the middle and the edge;
the submenu sets its kind and its ceiling.

### Old airports (legacy)

The two old types, kept for saves and as what presets are shown as:

| Id | Terminal | Stands | Runway (default) | Taxiway from runway | Strip half width | Runway movements/h | Terminal pax/h | Cost |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `airport.regional` | `terminal-small` | 4, walk-out, 45 m apart | 1 320 to 2 700 m (1 800) | 149 m | 75 m (code 3, non-precision) | 20 | 400 | €42 M + €5 500/m of runway |
| `airport.international` | `terminal-large` | 6 with jet bridges 40 m apart + 4 remote | 2 100 to 4 020 m (3 000) | 199 m | 140 m (code 4, precision approach) | 36 | 1 800 | €260 M + €7 500/m |

The planning classes (core.transport's `aircraft.toml`):

| Class | Model | Seats | Take-off run (sea level) | Turnaround |
| --- | --- | --- | --- | --- |
| `Turboprop` | `regional-turboprop` | 70 | 1 300 m | 30 min |
| `NarrowBody` | `narrow-body-airliner` | 180 | 2 100 m | 45 min |

Models and data for what is to come (#1425): `core.europe-vehicles` also has a code E
`wide-body-airliner` (350 seats, 64.8 m span, 18.5 m tail) and `air-freighter` (the same airframe, about
100 t), a `narrow-body-freighter` (the narrow-body's airframe, 22 t, #1421), a `floatplane` and a `flying-boat`; every aircraft carries its airport data in a `[vehicle_aircraft]` table (code
letter, main gear span band, tail height, approach speed, wake category, length and width, doors, holds, fuel
per km; helicopters `d_m`, `rd_m` and the performance class; seaplanes `tod50_water_m`, `min_depth_m` and
`amphibian`), with the key names and units in [ASSETS.md](ASSETS.md) "Aircraft data". The apron's vehicles are
`core.vehicles-airport`; navigation aids, the tower tiers, fuel parts, the cargo sheds and the piers are in
`core.europe-airports` ([ASSETS.md](ASSETS.md) "The base game's airport vehicles").


An old airport's layout (`AirportLayout(type, runway, side)`) is worked out
from its type, so none of it is saved: in its frame ("along" from the
runway's middle towards end B, "across" towards the terminal) the runway
pieces; the parallel taxiway at the type's separation with a link at each
end; the stands in a row beyond it, 45 by 50 m, nose towards the terminal;
the terminal behind them; jet bridges at the large terminal's contact
stands; the tower and fire station at the apron's ends; the hangar; a
windsock. Its capacity is the type's (`Airports.Capacity`: runway movements,
stands × 120 / turnaround minutes, the terminal's busy hour, 12 busy hours a
day and 3 300 a year), its staff the type's `jobs`, its upkeep
`upkeep_bp_per_year` of its price.

**Converting** (`AirportPresets.FromLegacy`, decision AC14) gives the same
runway, taxiways, stands in the same order and places (flagged as the old
45 by 50 m size, so the rows 40 m apart stay legal), terminal and buildings,
already open, free; and a bowser bay of two refuellers for the fuelling the
old airport did without one. The planes stay at their stands. From then on
it is an airport of parts.

### Placing an old airport

`PlaceAirportCommand` is refused outside the map, on water or protected
land; where the ground along the runway climbs more than 1 % end to end or
stands more than 4 m off the straight grade (it is graded when built);
over roads, railways, buildings' plots, utilities, transport facilities or
another airport's ground; without a road within 80 m of the terminal's
forecourt; when the city cannot afford it. A preset takes the same checks,
within its own runway range.

### What an airport takes

The ground an airport really uses is `Airport.Taken` (`Core/Air/TakenGround.cs`,
issue #1703): each runway with its strip, the taxiways and apron roads at their
paved width, the aprons, the stands, and every building with its footprint,
landside ones, car parks, truck docks and lorry yards included. An old airport
takes what the parts it would become take. What lies under the ground (rail
hubs, walkway tunnels, fuel pipes), what planes may roll over (windsocks,
landing aids, lights) and the kerb take none. The rest inside the outline
(`AirportLayout.Area`) is empty. A city road may cross that, and the aprons,
stands, apron roads, lorry yards, de-icing pads and car parks of one level;
only the runways with their strips, the taxiways and the buildings stop it
(`TakenGround.StopsRoads`, issue #1728; docs/ROADS.md, "Airports").

Nothing new grows on zoned land inside an airport's grounds, from the day it
is ordered (issue #1728): the outline, and the footprints of what stands
outside it (car parks, hotels, truck docks, radars), `Airport.GroundsMeet`. A
plot partly inside counts. An old airport has its grounds too; heliports and
seaplane bases standing alone have none. What stands there stays, and may be
redeveloped as elsewhere. The land may still be zoned: the zoning tool
outlines such free plots in red, and the card by the cursor says "Nothing new
is built inside an airport's grounds." A dam's new village is refused with
the same words where any of its land would lie there.

A new airport needs its whole outline free. One that stands is asked only
about what is added (`AirportEditor.CheckSite` with the airport itself): the
new part's own ground must be free of water, protected land, surface roads,
buildings, parts of goods terminals and the like, and a new terminal, kerb or truck dock needs its road.
What stands already is not asked again: the outline grows with every part,
over the road at the airport's own forecourt too, and a road taken up for a
while stops no other works.

### For the other air systems

- **Where they are**: `AirportSystem.Of(world).Book` (`AirportBook`): the
  airports in number order (`Airport`: `Number`, `Type`, `Runway`, `Side`,
  `Plan` (null for an old one: `IsLegacy`), `Layout` (the open parts),
  `WholeLayout` (all of them), `Capacity`); `Revision` changes on every
  change, a part opening included; `FindAt(x, z)`; `Touch(airport)` after
  changing a plan.
- **Flights (#220)**: `AirportBook` is an `IAirfieldSource`;
  `Airport.ToAirfield()` gives the runway end A to end B, the stands (nose
  at the stop bar; at an airport of parts each with the widest span it
  takes), the taxiway line and `MovementsPerHour` from the capacity, and at
  an airport of parts `Admits`, `TurnaroundSeconds` and `CrosswindLimitKt`.
  Airfield ids are the airports' numbers, never reused.
- **Air routes (#223)**: `AirportSystem` sets the traffic's
  `ExternalConnections.Sites` to a `CitySeaAirSites`, which reports the
  airports (`Airport.ToSite()`: the terminal, its open runways and the longest's length, a day's
  passengers) and passes the ports on from `CitySeaAirSites.Ports`.
- **Height limits (#119)**: each airport's runway is set on the map's
  `HeightLimits` (`SetAirport(number, kind, elevation, ends)`; a code 4
  precision runway as `AerodromeClass.International`, the rest as
  `Regional`) and lifted when it closes. An airport is never held against its
  own (issue #1703): a new part is judged by the limits of the other airports,
  the heliports and the protected views, and the airport's own surfaces only
  warn ("Checks" above). `HeightLimitSet.LimitAt`, `SourceAt` and `LowestOver`
  take the airport to leave out.

### Money and construction (issue #570)

- **Construction.** An old airport opens `construction_days` after it is
  ordered (540 by default); an airport of parts when its last part opens
  (each part its own build days). Until then it has no flights, no air
  routes, no staff and no upkeep, though its height limits already apply.
  `AirportBook.Advance(day)` changes `Revision` when an airport or a part
  opens. The scenario editor's airports and parts, and every airport of an
  older save, are open at once. With the instant-construction cheat so is
  everything built (airports, their parts, cargo rooms and truck docks
  included, heliports and seaplane bases), and what was under way when it is
  turned on (`ConstructionSpeeds.OpensDay` is the one place that works out an
  opening day, `OpenAll` of each book finishes the works).
- **Opening ceremony** (issue #1703): a big airport, heliport or seaplane base
  has it when it opens, not when it is ordered (`ChronicleSystem.AirportOpen`,
  docs/UI.md); one taken down before that has none.
- **Drawn as a site** (`AirportView`, `Core/Air/AirportWorks.cs`): until it
  opens, a fence 40 m outside the layout; for the first 40 % of the works
  bare earth along the runway with excavators, mixer lorries and cabins;
  then the paved runway, taxiways, aprons and stands, with a mobile crane,
  cabins and materials where each building rises. At an airport of parts
  each part follows its own works (`AirportWorks.StageOf(part, day)`).
- **No wild trees on it** (`AirportClearing`, #1703): from the day it is
  ordered, no tree, bush or rock is drawn on the runways with their strips,
  the taxiways as wide as their letter's object clearance, the aprons,
  stands, roads, yards, buildings and car parks, nor where the works stand.
  They are hidden, not felled, as under roads (see [MAPS.md](MAPS.md)), and
  are back when the part is removed or its order undone.
- **Costs.** The recurring cost `transport.airports` is each open airport's
  upkeep the city pays plus its staff's wages (`AirportCharges.MonthlyCents`).
- **Income.** Each landing at one of the city's airports
  (`AirTraffic.Landed`, `AirportCharges.Book`) pays the landing fee
  (`landing_fee_cents_per_seat`, 2.50 € a seat) and the passenger charge for
  those leaving on it (`passenger_charge_cents`, 8 € each at a regional airport
  and 18 € at an international one, at the 80 % load
  factor), for the real flights the drawn plane stands for ("What an airport
  earns" below): `tariff:airport_landing` and `tariff:airport_passengers` (or the
  concession's fee), and the fuel above. A plane's seats are those of the
  planning class nearest its length (`Airports.AircraftOfLength`). A freighter
  has none: it pays `cargo.freighter_landing_eur_t` for each tonne it can
  carry, and no passenger charge (issue #1421). The goods themselves pay
  `tariff:airport_cargo` ("Air cargo" below).

### What an airport earns (issue #1782)

**The flights a landing is booked for** (`AirportCharges.RealFlightsMilli`).
Planes fly on the movement clock, while wages and upkeep are a calendar month's, so
a drawn plane stands for as many flights as the calendar runs faster
(`FlightCargo.StandsFor`: 24 at a day an hour, 720 at a month an hour). Everything a
landing pays or costs goes by it: landing, passengers, shops, car parks, air
navigation, handling, fuel and a concession's fee. Before that a month an hour
brought a thirtieth of the income of a day an hour, with the same costs.

- **Passenger planes**: what is drawn is a busy day, 16 busy hours (5 840 a
  year). A year has fewer (3 300 at an old airport, 2 000 to 3 300 by size at one of
  parts), so a landing counts for that part, and a year's charges are for the
  passengers a year on the airport's card.
- **Night waves**: every night, so all the flights the plane stands for.
- **Freighters on freighter stands** come only for goods that are there, which are
  the calendar's already: as many flights as the larger of what it brings and what
  waits fills, at most those it stands for.
- **Light aircraft**: the same as airliners, without the busy day.
- **Fuel**: the money is for all the flights, but the stock gives one drawn plane's
  litres. At a month an hour a plane stands for weeks of flights, more than a small
  farm holds, so the tanks and their deliveries still follow the planes seen.

**The figures** (28 December 2026: an airport should earn a realistic amount). With
the income on the right clock the charges, staff and upkeep were set against
Europe's airports:

| For each passenger, arriving or leaving | Europe | Here, full |
| --- | --- | --- |
| Income | €23: aviation €14, the rest €9 (2023) | international €21, regional €14 |
| Kept before depreciation and interest | €9.50 (Aena, 2024) | €6 to €10 |
| Net profit | €4.50 (2025) | not counted: the city pays for the building at once |

- The charge for a passenger leaving was €12 everywhere. It is €18 at an
  international airport and €8 at a regional one, which has fewer to share its costs
  and in Europe often loses money. For each passenger both ways that is €9 and €4, with a
  landing fee of 2.50 / 0.8 / 2 = €1.56 beside it.
- **An airport of parts** also sells handling, shops and parking. The `international`
  preset, 3.2 million passengers: €69 M in, €13 M of staff (706 at about €18 500 a year)
  and €25 M of upkeep, so €32 M a year for a price of €683 M: some 22 years to earn it
  back. The `regional` one, a million passengers: €14 M in, €4 M and €4 M, so €6 M for
  €106 M: 18 years.
- **An old airport** earns its charges only. International, 3 000 m: 6.5 landings an hour
  of 125 seats on average (the two airliners as often as each other) × 3 300 hours, 4.3
  million passengers, €45 M; its staff went from 2 400 to 1 400, €26 M, and upkeep is €7 M:
  about €12 M left, €2.90 a passenger. Regional, 1 800 m: 1.5 million passengers, €8 M, against €6 M of staff
  and upkeep: €1.40 a passenger.
- These are full airports. The planes come whatever the town's size, as before.

Sources: ACI EUROPE, "Decoupling Financial Viability from Volume Growth" (synopsis;
[revenue a passenger, 2023](https://aci-europe.org/downloads/resources/ACI%20EUROPE%20SYNOPSIS%20Decoupling%20Financial%20Viability%20from%20Volume%20Growth.pdf));
ACI EUROPE, [net profit a passenger, 2025](https://www.aci-europe.org/media-room/605-europe-s-airports-grapple-with-new-reality-the-old-growth-driven-model-is-no-longer-reliable.html);
Aena, [2024 results](https://www.aena.es/en/press/annual-results-2024--aena-obtains-a-record-net-profit-of-1934-million-in-2024.html)
(€3 510 M before interest, tax and depreciation over 369.5 million passengers, a large and profitable operator's). Most European
airports of under a million passengers lose money
([ACI EUROPE](https://aci-europe.org/press-release/46-media-room-test.html)).

### Air traffic control (issue #1418)

What controls an airport of parts' traffic, the navigation aids its runway
ends fly by, the weather they need, and what the city round it does to them
(`AtcStatus`, `AtcSiting`, `AtcAirspace`; the rules in `AtcRules`). An old
airport (legacy) is left as it was: no minima, the old 120 s between
arrivals. A converted one gets the kit it flew by (a CAT I ILS at end A
for a precision type, an RNAV procedure for the others, a radar or ADS-B,
lit windsocks), free.

**Tiers** (decision AC8). The highest open part decides:

| Tier | Part | Rate an hour | Instrument | Night |
| --- | --- | --- | --- | --- |
| Windsock | windsock only | 10 | no | no |
| AFIS | AFIS unit (`afis-hut`) | 15 | yes (`afis_instrument`) | with a lit windsock (`afis_night`) |
| Tower | control tower | the runway's | yes | with a lit windsock |
| Remote tower | remote tower mast (`remote-tower-mast`) | the runway's | yes | with a lit windsock |

A tower short of staff lowers the rate linearly to the AFIS rate (an AFIS
unit's to the windsock's): the share of a contract tower's posts filled
(the city's post at the airport, shared with its other staff); the state's
service staffs its own in full. Night is the sun 6° under the horizon.

**Parts.** Numbered 120 to 132 in `AirportPartKind`. A part that serves a
runway end keeps the runway part's id in `Count` (0: the first runway) and
the flag 128 for end B (`AtcParts.EndB`); the default points
(`AtcParts.DefaultPoints`) are where the kit puts it.

| Kind | Value | Where | Price [E] | Build days [E] | Posts [E] |
| --- | --- | --- | --- | --- | --- |
| AFIS unit | eye height (8) | by the apron | €1 M | 120 | 5 ATC |
| Remote tower mast | eye height (22) | anywhere it sees the runway | €6.75 M | 180 | 6 ATC |
| ILS | — | localiser 300 m beyond the far end, glide path 300 m in and 150 m aside | €4 M | 180 | 1 ATC |
| GBAS station | — | anywhere (serves every end) | €5 M | 120 | 1 ATC |
| RNAV procedure | — | none (a design, not a building) | €0.3 M | 90 | — |
| Approach lights | 1 simple (420 m), 2 CAT I (900 m), 3 CAT II/III | out from the threshold | €1 / 3 / 6 M | 90 | — |
| PAPI | — | 300 m in, on the pilot's left | €0.2 M | 30 | — |
| Weather station | — | by the runway | €0.5 M | 30 | — |
| RVR sensors | 1 to 3 | 300 m in, 120 m aside | €0.3 M each | 30 | — |
| Surveillance radar (flag 1: wind-turbine mitigation bought) | — | off the airport | €12 M (+ €4 M) | 300 | 2 ATC |
| ADS-B/MLAT | — | by the runway | €3 M | 120 | 1 ATC |
| Ground radar | — | by the tower | €4 M | 150 | 1 ATC |
| VOR | — | off the airport | €2 M | 150 | 1 ATC |

The models are `core.europe-airports`' (`ils-localiser`, `ils-glide-path`,
`approach-lights`, `papi`, `met-station`, `rvr-sensor`,
`surveillance-radar`, `adsb-mlat-mast`, `ground-radar`, `vor-beacon`,
`afis-hut`, `remote-tower-mast`, `windsock-mast` for a lit windsock and
`gbas-station` for the GBAS). Radars, VORs, GBAS stations and RNAV
procedures stand outside the airport's area; approach lights widen it.

**Approach category per runway end** (decisions AC10, AX2). The runway
declares each end's approach (visual, non-precision, precision); the
obstacle surfaces follow the declared kind at once, and the end flies it
once its kit is open:

| Category | Needs | Minima: decision height, visibility (RVR) |
| --- | --- | --- |
| Visual | — | 450 m ceiling, 5 000 m |
| Non-precision | declared, an AFIS unit or tower, a weather station, and an RNAV procedure for the end, a VOR, a GBAS station or an ILS | 120 m, 1 500 m (1 000 m with approach lights) |
| CAT I | declared precision, a weather station, an ILS at the end or a GBAS station | 60 m, 550 m (800 m with simple lights, 1 000 m without) |
| CAT II | CAT I with CAT II lights, two RVR sensors and a tower or remote tower | 30 m, 300 m |
| CAT III | CAT II with an ILS (not GBAS), three RVR sensors and a ground radar | 15 m, 175 m |

`AtcStatus.Of(plan, day, survey)` gives each end its category, minima and
take-off visibility (400 m; 125 m with low-visibility kit: CAT II lights and
two RVR sensors under a tower; 5 000 m without instrument service), and
what it lacks (`Missing`, shown by the checks): a table of `RunwayEndAtc`
rows keyed by (`PartId`, `End`), as the layout's runway ends are (#1419),
worked out and never saved; the runway's approach flags stay where they
were.

**Weather minima** (decision AX1). The map's weather (`WeatherReport`) gives
the visibility and a ceiling (`AtcWeather.From`: in fog its top, a tenth of
the visibility, at least 15 m; with more than half the sky clouded,
125 m for each degree between the air and its dew point; else none).
Below an end's landing minima the arrivals hold in their stacks and divert
after `divert_after_min` ("Diversions" under Flights; the flights ask
`AirTraffic.RunwayGate`, an `AtcGate`, beside
the curfew's `AirTraffic.Gate`); below its take-off minima departures wait at their stands; at
night where the airport does not work at night no arrivals come and none
leave. A visual end needs PAPI to land at night.

**Paths by category** (issue #1449, `ApproachPaths`). A runway end's
category also says how its approach is flown: a visual end by a circuit, a
non-precision one (VOR, RNAV) by a satellite procedure with a longer final,
CAT I to III down the instrument landing system as before ("Approaches by
category" under Flights).

**Arrival gaps** (`AtcStatus.GapS`): 150 s procedural, 90 s with a radar or
ADS-B/MLAT, 75 s with both (5, 3 and 2.5 NM at about 140 kt); 20 % more in
cloud or poor visibility; at least 150 s on an ILS below CAT I visibility
(its critical areas kept clear; GBAS has none); 30 s more under 400 m
without a ground radar. A radar the wind turbines clutter counts as none.

**Siting** (decisions AC9, AX5, AX8, AC5). `AtcSiting.Check` warns, and
never refuses: no tower; a tower (or remote mast, or AFIS unit) too low to
look down 0.8° onto the far runway end; a night tier without a lit
windsock; each end's missing kit; a localiser off the centre line or not
beyond the far end; a glide path outside 225–380 m in and 120–210 m aside;
the airport's own buildings in a localiser's critical area or in a VOR's
(3 km, 1°) or radar's (15 km, 0.25°) protected zone.

`AtcSiting.Survey` looks at the city round it, each game day and when the
airports change (`AirportSystem`): a building between the tower's eye and a
stand hides it, and its turns take `hidden_stand_delay_min` longer
(follow-me); a building hiding a runway end warns; a building rising
through the soft approach layer (1.6 % from 60 m before the threshold, 10 km
out, 300 m wide spreading 15 % each way) raises that end's decision height
by its excess and `obstacle_margin_m`, never above the visual minima; the
airport's own buildings through the transitional surface raise both ends;
the city's buildings in a localiser's area or a VOR's or radar's zone warn;
wind turbines within `radar_turbine_m` of a radar clutter it until its
mitigation is bought (`MitigateAirportRadarCommand`, `atc mitigate`).

**Payment** (decision AC6). The state's air navigation service runs the
tower and charges the city-run operator `ansp_fee_cents_per_landing` a
landing (`airport_atc` on the budget; none at a windsock field, none for a
concession, whose operator pays it); or the city runs a contract tower
(`SetAirportContractTowerCommand`, `atc contract on`) and pays the tower's
posts instead.

**Rules** (`aerodrome_rules.atc`, and `regions.<name>.atc`):

| Key | Default | What |
| --- | --- | --- |
| `windsock_movements`, `afis_movements` | 10, 15 | movements an hour at most with a windsock only and with an AFIS unit |
| `afis_instrument`, `afis_night` | true, true | whether an AFIS field takes instrument approaches and flies at night |
| `tower_view_deg` | 0.8 | the tower's least look-down onto the far runway end |
| `glide_path_in_min_m`, `glide_path_in_max_m`, `glide_path_side_min_m`, `glide_path_side_max_m` | 225, 380, 120, 210 | the glide path's place |
| `localiser_critical_half_m`, `localiser_critical_length_m` | 60, 300 | the localiser's critical area |
| `vor_protect_m`, `vor_protect_deg`, `radar_protect_m`, `radar_protect_deg` | 3 000, 1, 15 000, 0.25 | the protected zones |
| `radar_turbine_m`, `radar_mitigation_cents` | 30 000, 400 000 000 | wind turbines that clutter a radar, and the mitigation's price |
| `hidden_stand_delay_min` | 6 | the longer turn at a stand the tower cannot see |
| `visual_ceiling_m`, `visual_visibility_m` | 450, 5 000 | visual minima |
| `non_precision_dh_m`, `non_precision_visibility_m`, `non_precision_lit_visibility_m` | 120, 1 500, 1 000 | non-precision minima |
| `cat1_dh_m`, `cat1_rvr_m`, `cat1_simple_lights_rvr_m`, `cat1_no_lights_rvr_m` | 60, 550, 800, 1 000 | CAT I minima |
| `cat2_dh_m`, `cat2_rvr_m`, `cat3_dh_m`, `cat3_rvr_m` | 30, 300, 15, 175 | CAT II and III minima |
| `take_off_rvr_m`, `take_off_lvp_rvr_m` | 400, 125 | take-off visibility, without and with low-visibility kit |
| `divert_after_min` | 30 | minutes in a stack below the minima before a plane diverts |
| `obstacle_margin_m` | 15 | added to a building's excess over the soft layer |
| `procedural_gap_s`, `surveillance_gap_s`, `close_gap_s` | 150, 90, 75 | arrival gaps |
| `adsb_separation` | true | whether ADS-B/MLAT alone gives surveillance separation |
| `instrument_gap_share`, `low_visibility_ils_gap_s` | 0.2, 150 | more in cloud; the ILS's gap below CAT I |
| `ground_radar_visibility_m`, `no_ground_radar_fog_gap_s` | 400, 30 | more in fog without a ground radar |
| `control_zone_m`, `control_zone_top_m`, `terminal_area_half_m`, `terminal_area_top_m` | 9 300, 750, 3 000, 3 000 | the overlay's shapes |
| `airports_close_m`, `finals_cross_below_m` | 10 000, 300 | the airspace checks |
| `ansp_fee_cents_per_landing` | 12 000 | the state service's fee a landing |

The kits (`AtcParts.AddKit`, the presets' `navaids` and `atc kit`): every
level a weather station and PAPI at both ends; `rnav` RNAV procedures at
both ends and simple lights at end A; `cat1` an ILS and CAT I lights at end
A and RNAV at end B; `cat2` ILSs, CAT II lights and two RVR sensors at both
ends; `cat3` three RVR sensors and a ground radar too; `radar` a
surveillance radar and ADS-B/MLAT. The presets: `regional` rnav,
`low-cost` cat1 and radar, `international` cat2 and radar, `hub-starter`
cat3 and radar.

### Airspace (issue #1418)

The overlay (`AtcAirspace.Overlay`, decision AX3): each airport's control
zone (a circle of `control_zone_m` round its first runway, with a 15 km by
4 km stub along each final of every runway, to `control_zone_top_m`), the terminal area (a
ribbon `terminal_area_half_m` either side of each approach and climb path of
the airspace book), and the restricted areas. The "airspace" view draws
them on the ground (`AirspaceOverlay`, `AirspaceView`; issue #1447) with the
runways' pairs; the name and the heights are on mouse-over
(`AirspaceLines.At`).

**Restricted areas** are drawn by the player or a scenario
(`AddRestrictedAreaCommand`, `airspace add`): prohibited, restricted or
danger, a circle 100 m to 50 km in radius with a floor and a ceiling, a
name, numbered from 1 and never reused, 64 at most. Helicopter lines go
round prohibited and restricted areas, never over them (refused where no
way round is short enough); an airport whose extended centre line runs
through one below its ceiling is warned; danger areas only show.

**Airports close together** (`AtcAirspace.Check`): another airport within
`airports_close_m` warns (their zones overlap); a new airport whose final
approach crosses another's where both are under `finals_cross_below_m` is
refused.

**Helicopters and air taxis keep to corridors** (decision AX4): the
helicopter rules' `no_corridor` is now `refuse` by default, so a line where
no corridor (water, main roads, the corridors drawn) goes round the dense
town does not open; a ruleset may set `fly_high` again.

### Terminals (issue #1416)

A terminal is built from parts like the airside (`AirportTerminals`,
`Core/Air/AirportTerminals.cs`): no new save fields, only part kinds 40 to
59 in the plan's own format (2 since the fuel state, #1420; the terminals add
nothing to it). The concept (linear, pier, satellite, open apron)
is not chosen: it follows from what is drawn.

| Kind | Drawn as | Value / count, flags | Price [E] | Build days [E] | Posts [E] |
| --- | --- | --- | --- | --- | --- |
| Processor hall | footprint: front edge and depth, snapped to 18 m bays, 36 m deep (decision AC15) | levels 1–3; flag: international (decision AT2) | €3 500/m² of floor, €5 500 on more levels | 240 + 1 a 50 m², at most 900 | 1 a 400 m² (at least 10), operator |
| Check-in desk, bag drop | by picture, a click in the hall (decision AT1) | count | €150 000, €250 000 each | 30 | 3, 1 handler |
| Security lane | by picture | count | €1.5 M | 60 | 8 operator |
| Passport desk | by picture | count | €200 000 | 30 | 4 border |
| Reclaim belt | by picture | count; letter D and up: wide-body belt | €2.5 M, wide €4 M | 90 | 2 handler |
| Shops and food | by picture, 100 m² a click | m² | €1 500/m² | 60 | 1 a 25 m², shops |
| Pier | centre line from the hall; #1425's pier models (wide from letter D) | letter, width | €5 000/m² | 300 + 1 a 20 m | 4 operator |
| Satellite | footprint, like a hall | levels | as a hall | as a hall | as a hall |
| Connector | centre line between buildings | flags: people mover, tunnel | €10 000/m; people mover €80 000/m | 180; people mover 540 | people mover 10 operator |
| Gate lounge | place and facing, on a building's or pier's face | letter (its floor: B 90 m² … F 500 m²) | its floor at €5 500 + €300 000 | 120 | 4 handler |
| Bus gate | place and facing | — | €1.5 M | 60 | 4 handler |
| Kerb | line along the landside face | — | €4 000/m | 90 | — |
| Car park | footprint | spaces; levels (above 1: multi-storey) | €3 800 a space, €18 500 multi-storey | 60, 300 | 2 + 1 a 500 spaces, operator |
| Rail hub | footprint under the hall | — | €15 000/m² | 720 | — |
| Catering, maintenance base, hotel, utilities, general aviation | footprint (decision AT6) | hotel: rooms | €3 000/m², €1 500/m², €150 000 a room, €20 M, €3 000/m² | 300, 300, 540, 360, 240 | tenants (a 40 m², a 50 m², a two rooms, —, 15); utilities 12 operator |

Processors (check-in to shops) are parts of their own, inside the building
whose footprint holds them (`AirportTerminals.BuildingOf`); more desks are
a new part built in its own time, fewer come off the newest
(`SetAirportProcessorsCommand`). Check-in, bag drops and reclaim belong in a hall,
security, passport and shops in a hall or satellite. Tenants and border
officers are never the city's staff (decision AC4).

**The capacity chain** (`AirportTerminals.Chain`, both ways, passengers an
hour; `TerminalChain`): check-in (desks and bag drops) and security twice
their departing rates; passport desks their rate when a hall is
international, else unlimited; gates twice what their lounges (each at most
its lounge's passengers at 1.2 m² each) and bus gates board an hour, only
those a walk reaches; reclaim twice the flights the belts unload; landside
the kerb (1 000 / 120 passengers a metre) and car parks (0.4 an hour a
space) over the share that comes by road. The slowest link is the
bottleneck (`Bottleneck`, `BottleneckPartId`), and each link has a band
against what the runway and stands bring (`Band`, after IATA's ADRM: over
1.5 over-design, 1 to 1.5 optimum, 0.8 to 1 sub-optimum, under it
under-provided). Parts still being built do not count.

**Gates and walks.** A contact or MARS stand boards through the nearest
open gate lounge within the bridges' reach (45 m) of its head; with none, at
an airport with a hall, it boards by bus (`BoardsAs`), which the turnaround
times. The walk to each gate (`Walks`) goes from the hall's middle through
the buildings, piers and connectors joined to it (an end within 15 m):
rectilinear in a building, along and across a pier; a people mover's ride
counts nothing. A farthest walk over 300 m warns; over 600 m without a
people mover it warns that one is needed.

**Landside** (decision AT4). The kerb, car parks, hotel and rail hub stand
outside the airport's fence: they are not in its area, may not stand on
surface roads, buildings or utilities, and the kerb needs a road beside it.
The share of passengers by rail, metro and bus follows from what is built:
a railway station in the hall or its rail hub takes 40 %, an underground
one (metro) 25 %, bus or coach stops within 150 m of the hall or kerb 8 %,
together at most 70 % (`TransitShare`, `Airport.Access`, refreshed by the
simulation, not saved). Tracks may run in tunnels under the airport, and a
station in the hall or rail hub is the terminal's own, not in its way.

**Car parks as drawn** (`AirportCarPark`, #1703). A car park with no model
of its own is laid out in the footprint and levels it was drawn with: bays
of 2.5 by 5 m either side of 6 m aisles; one level is asphalt with lamps,
more are open decks on columns with parapets, ramps and stair towers. The
cars in it follow its use: the spaces the passengers want on a full day
(`AirportTerminals.SpacesWanted`) over those there are, times the share of
stands with a plane, in tenths. At most about 800 cars a car park are
drawn, up to 1 500 m away; they are only a picture, not traffic.

**Money.** Each departing passenger (seats at the load factor) brings the
shops' takings, `aerodrome_rules.terminals.retail_cents_per_pax` (€6) at
full provision (1 000 m² a million passengers a year) and less below it
(`tariff:airport_retail`, decision AT3); and the parking fees of those who
come by road and park, for their days, as far as the spaces go
(`tariff:airport_parking`). A concession keeps both and pays its fee on
them with the charges. Every terminal part draws from the grid (decision
AT6), one load an airport at its main building on a line of medium voltage
or below within 400 m (`AirportTerminals.GridLoads`).

**Checks.** Refused: a processor outside a building (check-in, bag drops
and reclaim outside a hall); processors over the building's floor × 0.6; a
pier or walkway (not a tunnel) within a taxiway's object clearance. Warned: no check-in, no
security, no reclaim, no gates; international flights without passport
desks; no kerb or station; a contact stand without a gate in reach; remote
stands without a bus gate; wide-body flights without a wide belt; a gate
joined to nothing; the walks above.

**Presets.** A preset's hall is sized for its busy hour
(`AirportTerminals.Size`): its processors at the rules' rates, one level and
one bay deep up to 800 an hour, two above; a lounge at each contact and MARS
stand's head, a lounge for each walk-out stand, a bus gate for every two
remote; the kerb behind it, a car park beside it, a rail hub where the preset
asks (`rail_hub`).

**The rules** (`aerodrome_rules.terminals`, a sub-table; regions set the
same fields in a `terminals` table of their own):

| Key | Default | What |
| --- | --- | --- |
| `check_in_pax_h`, `bag_drop_pax_h`, `security_pax_h`, `passport_pax_h` | 40, 75, 180, 75 | passengers an hour a desk, bag drop, lane or passport desk handles |
| `reclaim_min`, `reclaim_narrow_max_pax` | 25, 200 | minutes a belt takes for a flight, and the largest flight a narrow belt takes |
| `gate_cycle_min`, `bus_gate_cycle_min` | 45, 30 | minutes a lounge, or a bus gate, takes to board a load |
| `walk_preferred_m`, `walk_limit_m` | 300, 600 | the walks that warn, and that need a people mover |
| `bridge_reach_m` | 45 | from a contact stand's head to its lounge |
| `usable_floor_share` | 0.6 | the floor processors may take |
| `retail_cents_per_pax`, `retail_m2_per_million` | 600, 1 000 | shops' takings a departing passenger, and the floor that is full provision |
| `kerb_m_per_thousand`, `car_park_pax_h_per_space` | 120, 0.4 | landside capacity |
| `park_share_pct`, `park_stay_days`, `parking_cents_per_day` | 25, 2.5, 1 500 | who parks, for how long, at what fee |
| `rail_share_pct`, `metro_share_pct`, `bus_share_pct`, `transit_share_max_pct` | 40, 25, 8, 70 | the mode share of what serves the terminal |
| `hotel_guest_permille` | 20 | of a thousand passengers who land, how many stay at the airport's hotels |

**Seams.** The hall is a footprint with counted processors and the gates
are boarding places as parts, the shape station parts (#1362) and modular
hubs (#1367) are planned in: when they exist, a hall can become a station
building whose processors are its modules without changing the chain. Air
cargo's loading places are its own parts' ("Air cargo" below).

**Inside the terminal** (#1450). Processors are counts (AT1), so where each
stands is worked out (`TerminalInterior`), not placed: in rows from the
landside face in the order passengers meet them (check-in and bag drops,
security, passport desks, shops) on the top level, then the one below, the
reclaim belts on the ground from the airside face, an aisle of 6 m through
the middle of every row. Each takes the floor its count takes; if the rows
do not fit, all are drawn smaller together. The inside view (`TerminalView`)
draws the halls, satellites, piers and connectors as open floors with low
walls and plain blocks in place of their models, up to the floor chosen in
the airport submenu or with `airport inside`; it is on by itself while the
processors tool is in hand. The view of the whole city is unchanged.

**Passengers on foot** (#1451). While a plane is at its stand, one in six of
its passengers, at most 30 each way, is drawn walking
(`TerminalWalkers`): out from the gate past the reclaim belts to the
kerb, a car park, the rail hub or the hotel in its deplaning time, and in from there
through check-in, security and passport control to the gate, aboard in its
boarding time. They take the way the walk is measured on
(`AirportTerminals.Paths`), ride the people movers out of sight (the cars of
those above the ground run to and fro in the inside view), and at a walk-out
stand cross the apron. Those indoors are drawn in the inside view only. Their
places follow from the minute of the turn: nothing is simulated or
saved, a flight's walks are worked out once, for planes within 1 200 m of the
camera, and at most 600 people are drawn. They are looks only; the capacity is the
chain's. A passenger who could not reach the gate in time from the kerb after
the plane has parked is not drawn.

**Hotel guests** (#1451, AT6). A few of the passengers who land
(`hotel_guest_permille`) stay one to three nights at the hotels on the
airport's land, as many as 85 % of the rooms take, and spend their days in
town as the city's hotel guests do (`AirportHotels`, `Tourism.PlanDays`):
sights, meals, shops and events, counted among the tourists. They come and leave by
plane. The parties are drawn again from the seed and the day, so nothing is
saved. They pay the city's tourist tax as the guests of its other hotels do
(#1728, [ECONOMY.md](ECONOMY.md) "Hotels and tourism"): each night they sleep there,
a room a party at the world price of a night, which a city hotel opens with; these
hotels are no firms with a price of their own. What the rooms earn is the hotel's.

**Staff by employer** (#1452). `airport staff` and a row of the submenu, there
with any airport tool in hand as the inside view's is, show the posts of the airport in view by employer, with an icon and
a name for each (`AirportEmployers`), the firms on airport land and the border and customs
officers among them.

**Not yet.** An airport with the old single terminal part has no walkers and
no inside; no passengers are drawn on the buses to remote stands.

### Air cargo (issue #1421)

A cargo area is built from its own parts (`AirportCargo`, in Core/Air). A
**cargo building** (a shed, a sort hub, a mail centre) stands with its front on
an apron and its back to the city's roads. **Truck docks** stand against that
back and a **lorry yard** near them; both are landside, outside the fence, and
the ground under them is checked as a car park's. The **rooms** for special
cargo are floor inside a shed, one point and their m², as a terminal's
processors are. A **high-bay store** is a footprint inside a shed. A
**freighter stand** is a contact or remote stand with the flag `Freighter`, for
cargo planes only.

| Kind (value) | Value / count | Price | Build days | Posts [G], all the cargo firms' |
| --- | --- | --- | --- | --- |
| Cargo shed (160) | grade: 0 manual, 1 standard, 2 automated | €1 500, 1 500 or 3 200 a m² | 180 + 1 a 100 m², at most 600 | 7, 10 or 9 a 1 000 m² |
| Cold room (161), dangerous goods room (162), animal centre (163) | count: m² | €2 500, 2 500, 2 000 a m² | 60 | 3 |
| Vault (164) | count: m² | €4 000 a m² | 90 | 6 |
| Bonded zone (165) | count: m² | €500 a m² | 14 | 3 |
| Sort hub (166) | size, 0 to 2 | €3 000 a m² | 365 | 200, 600 or 1 500, only while an express firm is there |
| Mail centre (167) | — | €2 500 a m² | 180 | 20 |
| Truck docks (168) | count: doors (0: 8) | €25 000 a door | 30 | 1 a door |
| Lorry yard (169) | count: bays (0: 10) | €150 a m² | 45 | 2 |
| High-bay store (170) | its shed's grade | 30 % of its shed's price a m² | 120 | — |
| Freighter stand (a stand's flag, 8) | no bridges | €1.5 M, and €1 M with a hydrant pit | 45 | 20 handler |

Buildings come in bays of 18 by 18 m, at least 36 m deep (`AirportTerminals.Snap`);
a shed is 90 by 36 m unless drawn otherwise, a sort hub 126 by 72, 216 by 108
or 342 by 180 m. A dock door takes 3.75 m of wall and 4 m before it. A lorry
bay with its lanes takes 100 m².

The models: a shed's follows its grade (`cargo-shed-manual`, `cargo-shed`,
`cargo-shed-automated`), the others are `core.freight-parts`' `air-...`; each
is stretched from exactly its own size to the drawn part, a long shed in lengths
of about 90 m. A room's model is its tool's picture, for the room is inside; the
lorry yard is a paved slab. The stands' loaders and dollies are
`core.vehicles-airport`'s. Glyphs: `AirCargoGlyphs`.

**The checks** (`AirportCargo.Check`). Refused: a building off its bays, or over
a stand or another building; a room outside a shed, or more rooms and racks
than its floor; a high-bay store through a wall, over another or of another
grade; truck docks away from a building's back. Warned, so that the parts may
come in any order: no apron at the front or no truck docks (it will not open);
fewer docks than one for 140 m² of floor, or than the wall has room for; no
lorry yard, or fewer than one bay a dock (1.2 are advised); a contact freighter
stand more than 60 m from a cargo building; a sort hub or mail centre at an
airport that never had a cargo shed; and at a sort hub without an express firm,
no freighter stand or no control for the night.

A dangerous goods room is a room, not a hazard site (`HazardZones`): its goods
are packed, a day's worth, and leave by plane. Of an airport only its fuel farms
and racks are sites. A cargo building placed near a goods terminal's tanks or
racks keeps their distance as every airport building does; a lorry yard, like a car
park of one level (#1695), is open ground, which only may not lie over a terminal's
part, nor the part over it or inside the airport's fence.

**Capacity** (`AirportCargo.CapacityOf`), kilograms a calendar day both ways:
the least of four, and `Limit` names it.

- **Floor**: m² by the grade's rate; a high-bay store's m² at its own rate; a
  mail centre at the standard rate; a sort hub by its parcels an hour, its
  hours of sorting and a parcel's weight.
- **Truck docks**: 1 400 t a year each at a standard shed or a mail centre, in
  proportion to the rate at another grade, 5 000 at a sort hub.
- **Airside face**: a container an hour for each 5 m of front on an open apron.
- **Lift** (`AirportCargo.LiftOf`): the holds of the passenger movements the
  airport's parts allow, and the turns of its open freighter stands, no more
  than the runways have room for beside the passenger flights (or alone, at an
  airport without any) in the airside's 16 hours. It is an
  estimate, not a count of the planes flown.

A building counts from the day it, a dock against it and an apron before it are
all open. A room handles its own m² at its shed's rate and takes them from the
general floor; a bonded zone does not, since it holds general cargo. Without its
room a treatment is not taken at all: perishables and medicines need the cold
room, live animals the animal centre, valuables the vault, dangerous goods
their own room. Express goes to the sort hub and mail to the mail centre, and
both to the general floor where there is none or it is full. Outsize goods need
a freighter.

**From then on.** Two marks are set once and stay (`AirportCargo.Step`, saved):

- when a cargo shed first works, the sheds decide what the airport trades. Until
  then it trades by its runways as every airport did; with its last shed removed
  it carries nothing;
- when a freighter stand is first open, freighters use freighter stands only.
  Until then they may use passenger stands. Passenger planes never use a
  freighter stand, and it counts neither for the airport's passengers nor for
  its largest aircraft.

Until either is set the airport flies as it always did: freighters of code D and
larger come among its planes, smaller ones do not (`Airfield.NarrowFreighters`).

**Freighters fly** (`AirTraffic.Freight.cs`). Each stand tells the flights whom
it is for (`Stand.Use`, from `AirportCargo.StandTakes`): any plane, until the
first freighter stand has opened; from then on passengers or freighters. A
freighter must fit a freighter stand, and the runway, the fire cover and the
fuel ask of it what they ask of every plane. One already on its way lands even if
its last stand has shut or grown too small. Freighters are looked for as often
as their stands turn round (`Airfield.FreighterMovementsPerHour`), fewer in the
quiet hours; each comes with the chance that one flight's load waits, so none
comes for nothing, and where too little waits the next look is sooner. An airport with freighter stands only flies those alone. Their draws
are their own: the passenger planes of an airport without freighter stands come
as they did.

**The goods aboard.** Every plane with a hold is offered to the air trade
(`AirFreight.Current`) when it is drawn, when it has reached its stand (what it
brought comes off, what waits goes on) and when it leaves the map. A drawn plane
carries the goods of the flights it stands for (`AirTraffic.StandsFor`: 24, 168
or 720 at a day, a week or a month an hour), because the planes keep the movement
clock and the economy the calendar. So at a fast pace planes come many calendar
days apart: the sheds store, and goods wait, for as long as that takes
([ECONOMY.md](ECONOMY.md) "Air cargo"), and the panel's day is a day's part of
what they brought. The noise contours count the freighters by the share of their
lift that flew, as it was when the movement logs were last handed on
(`AirfieldState.FreightFlown`, saved); goods that left by road are not in it. After a diversion the goods come off where it landed; a plane that is
gone with its airport gives them back.

**The express firm** (decision AK2, `AirportIntegrator`) moves into a sort hub
that has its docks and apron once a freighter stand is open and the airport may
work at night: a tower and a lit windsock (`AtcStatus.Night`), and no curfew on a
night wave in any hour from 23:00 to 04:00. It brings its own staff and pays
rent. When one of the three is gone it flies no wave, and after
`integrator_leave_days` days it leaves; the hub then stands empty until another
comes. What it misses (`AirportIntegrator.MissingFor`) is named at the hub in the
panel and by `airport cargo`. Its **night wave** (`Airfield.NightWavePerHour`, `MovementClass.NightWave`)
is as many freighters as carry `movements_share_night` of what the hubs sort in a
day, at most one for each freighter stand. They come whatever waits: most of
their parcels only change planes here.

**Placing it** (`AirportCargoPlacing`; the tools in `PathToolsHud.AirportCargo`,
the dock's "air-cargo" section). A shed is drawn by the two ends of its front
and its depth, in whole bays along the airport's grid, and moves one step of
the grid when that puts more of its front on the apron; the submenu, or `[` and
`]`, sets its grade. A sort hub and a mail centre are placed with a click and
turned with a second one. A click behind a cargo building puts docks against its
back at the free place nearest the click: 2 to 40 doors, or as many as the floor
still wants. A yard turns with the docks near it. A high-bay store fills a
shed's bays from one click to the other. Rooms go in with a click in the shed,
100, 500 or 2 000 m² at a time, or come off it. Any cargo part can be taken away
(nothing is paid back), and a building takes its rooms, racks and docks along.
Each can be undone within the minute with its price given back
(`AirportCargoUndo`), unless something was put in or at it since; ground levelled
for it stays level.

On the map (`AirportEditor.CheckCargo`) docks and yards may not be in water,
off the map, in a protected area, over another facility or airport, or on an
apron, taxiway, apron road or runway strip of their own airport, nor may those be
laid over them; another airport may not be either. Docks need a road within 80 m of their doors, a yard one within
40 m of its edge [G]. A road taken up later closes nothing. An
airport's own ground is a rectangle in its runway's frame round all its other
parts, so a shed belongs at its edge, with the docks outside.

Another grade holds at once, for the difference in price when it is dearer and
nothing back when it is cheaper; what is open stays open.

**Its panel** is in the airport's card (`AirportInspector.Cargo`, worked out by
`AirportCargoPanel`), also opened by a click on its docks or yard: a bar each for
floor, docks, front and flights, the one that holds the rest back marked; a
day's use, with what of it went by road, and a warning from 90 % and another from
100 %; what waits; each kind of goods lit, or dim with the room it needs (or that
is there and does not work yet), or for outsize and dangerous goods with the
freighter stand they need; whether goods may go over the border; each building with what it lacks,
its rooms and its three grades to click. Before the first shed has opened it
shows no limits, use or kinds of goods, for none decides anything yet. The card by the cursor, the panel
(on mouse-over) and `airport cargo` say what the first shed and the first
freighter stand change for good, before they are ordered.

**The bonded zone matters most.** While `needs_bonded` holds, an airport whose
shed opens without one trades only inside the country: `domestic_share` of each
trade flies, and the rest goes another way (#1693). The tool, `airport check`, the
panel and `airport cargo` say that nothing goes over the border.

**The rules** are the sub-table `aerodrome_rules.cargo` (and a region's
`cargo`). Its defaults are in `AirCargoRules` and, the same, in the default ruleset. Values
from the research unless marked [E] an estimate or [G] the game's own.

| Key | Default | What |
| --- | --- | --- |
| `shed_manual_t_m2_year`, `shed_standard_t_m2_year`, `shed_automated_t_m2_year`, `high_bay_t_m2_year` | 5, 10, 17, 20 | tonnes a year a m² handles |
| `t_per_truck_dock_year`, `t_per_hub_dock_year` | 1 400, 5 000 [G] | tonnes a year a truck dock handles |
| `m2_per_truck_dock`, `lorry_bays_per_dock`, `lorry_bays_per_dock_min` | 140, 1.2, 1 | advice: docks for the floor, bays for the docks, and the number under which it warns |
| `use_warn`, `use_full` | 0.9, 1 | shares of the capacity from which cargo is busy, and full |
| `uld_per_hour_per_5m`, `uld_t`, `airside_hours` | 1 [E], 2.5 [G], 16 [G] | containers over the front, the tonnes in one, the hours a day |
| `freighter_turn_min_narrow`, `freighter_turn_min_wide` | 75, 150 | a freighter's minutes on its stand, to letter C and from D |
| `freighter_t_narrow`, `freighter_t_wide` | 22, 100 [E] | a freighter's tonnes where its type does not say |
| `belly_t_narrow`, `belly_t_wide` | 2.5, 20 | tonnes in a passenger plane's hold besides the bags |
| `stand_to_shed_max_m` | 60 | a contact freighter stand's head to a cargo building |
| `sort_hub_parcels_hour_small`, `_medium`, `_large` | 20 000, 60 000, 150 000 | parcels an hour a sort hub sorts |
| `sort_hours_day`, `kg_per_parcel` | 5 [G], 4 | hours of sorting a day; a parcel |
| `movements_share_night`, `integrator_leave_days` | 0.5, 90 [G] | an express firm's share of movements at night; the days it stays without what it needs |
| `needs_bonded` | true | goods over a border need a bonded zone |
| `domestic_share` | 0.25 [G] | the share of the air trade beyond the neighbouring regions that stays inside the country; it needs no bonded zone |
| `rail_fuel_rack_m` | 500 [G] | a tank rack for trains to the fuel farm it fills |
| `shed_manual_eur_m2`, `shed_standard_eur_m2`, `shed_automated_eur_m2`, `high_bay_premium_pct` | 1 500, 1 500, 3 200, 30 [G] | prices |
| `cold_room_eur_m2`, `dangerous_room_eur_m2`, `animal_centre_eur_m2`, `vault_eur_m2`, `bonded_zone_eur_m2` | 2 500, 2 500, 2 000, 4 000, 500 [G] | prices |
| `sort_hub_eur_m2`, `mail_centre_eur_m2`, `lorry_yard_eur_m2`, `truck_dock_eur`, `freighter_stand_eur` | 3 000, 2 500, 150, 25 000, 1 500 000 [G] | prices |
| `rent_eur_m2_year`, `fee_eur_t` | 60, 25 [G] | what the airport earns: rent a m² of cargo building, its share of the handling a tonne |
| `freighter_landing_eur_t`, `freighter_handling_eur_t` | 25, 20 [G] | a freighter's landing and handling, a tonne of what it can carry |
| `jobs_manual_per_1000_m2`, `jobs_standard_per_1000_m2`, `jobs_automated_per_1000_m2`, `jobs_room`, `jobs_vault`, `jobs_mail_centre`, `jobs_truck_dock`, `jobs_lorry_yard`, `jobs_sort_hub_small`, `_medium`, `_large` | 7, 10, 9, 3, 6, 20, 1, 2, 200, 600, 1 500 [G] | posts |
| `days_shed`, `days_shed_per_100_m2`, `days_shed_max`, `days_high_bay`, `days_room`, `days_vault`, `days_bonded_zone`, `days_sort_hub`, `days_mail_centre`, `days_truck_docks`, `days_lorry_yard` | 180, 1, 600, 120, 60, 90, 14, 365, 180, 30, 45 [G] | build days |

**Seams.** `AirFreight.Current` (`IAirFreight`) is what the flights ask for
goods and hand them back to: what waits (`Waiting`), what goes aboard
(`Board`), what comes off (`Unload`), what has left the map (`Depart`).
Without a trade it is empty and planes fly without cargo. Goods are counted in
whole kilograms by `AirTreatment`, whose order is the goods' `air` shares'. An
airport tells the external connections of its sheds through
`AirportSite.HasCargoShed`, `CargoKgPerDay` and `CargoPosition`; its loading
places come from `AirportCargo.LoadingPlaces`, in the freight terminals' terms
(#1363); its panel reads `AirportCargo.StatusOf`.

**The trade** (`AirFreightBook`, set by the traffic as the city runs) is in
[ECONOMY.md](ECONOMY.md), "Air cargo": which goods fly, what each room takes, the
lorries to the truck docks and what happens to goods whose plane, room or airport
goes. A day in `UseOf` counts what went through the sheds, since that is what fills
them: the little that left by road after 3 days without a plane is in it, and by
itself in `ByRoadKg`; `FlownKgPerDay` is without it. The airport earns `AirCargoCharges`:
rent, and handling on what flew (#1728), `tariff:airport_cargo`, or the concession's fee on them.

### Noise, curfews and zoning (issue #1422)

The airports' noise is a map of contours, not the road-style layer's 500 m. `Core/Air/AirportNoise.cs`
works the layer `airport-noise` (dB, 50 m cells) from each airport's traffic: each runway's take-offs and
landings by aircraft type and hour of the day ("Movements" below) and the way the runway is used. Along each way of the runway it cuts four tracks into pieces
of 100 m near the runway end and up to 8 % of the distance farther off: the take-off run, a straight
climb out to 20 km at the climb gradient (8 %) up to the route height, a straight final approach from
15 km down the 3° slope, and the landing run. Each piece is a line of sound at its height, with the
energy of the movements it carries over the speed there (take-offs at the type's sound power, landings
8 dB less); a cell hears it over the angle it spans at its slant distance, less 0.002 dB a metre of air.
The route a plane flies after the climb-out is not drawn: the contour runs straight out along the
runway, as noise maps' contours do. A piece too faint to matter is left out of a cell by a loose reach
bound, so the cost is the cells near the tracks.

**Lden or DNL.** Each hour's movements weigh by their time of day: Lden counts the evening (19:00 to
23:00) 5 dB and the night (23:00 to 07:00) 10 dB over the day; DNL (the US, 14 CFR 150) counts 22:00 to
07:00 10 dB and has no evening. The layer holds the metric the ruleset says (`metric_dnl`, true in the
shipped rulesets' US region, issue #1445; any other country is Lden). The contours drawn are 55, 60, 65 and 70 dB
(`AirportNoise.ContourLevels`). `TrafficNoise.LevelAt` adds the airports' level to the streets' as
energies, so quality of life, land value and politics read it with no change; the flight paths no longer
feed the 500 m layer (helicopter shuttles still do).

**Rebuilding.** `AirportNoiseSession.BuildContours` runs when the noise layers are built (`NoiseSystem`),
but works the contours only when the airports, the planes on offer, a policy, the rules, the climate or the
movement logs changed, or the layer is empty, not with every road edit.

**Movements (issue #1436, `Core/Air/AirportMovements.cs`).** Each take-off and landing is logged by runway,
hour of the calendar's day and aircraft type (`MovementLog`), with the seconds each hour was watched: the
calendar runs faster than the planes, so an hour's rate is its movements over the time watched. Every six
hours of the movement clock (`AirTraffic.LogPeriodS`) the log is folded into the one the contours read, what
was there before counting half, and the contours are built again. Until enough is logged they lean on an
estimate, which counts as 900 s of watching in each hour (a full log outweighs it two to one): the busy hour's
movements (`Airfield.MovementsPerHour`) over the daily profile, every type the airport takes as often as
another, spread over the runways meant for them. The hours a curfew bans are silent and a cap or a quota holds
at once, whatever was logged before it.

**The day (`DailyTraffic`).** An airport's traffic follows the hours: a peak in the morning, a lower one in the
early evening, a quiet night (from 8 % of the busy hour at 2 to 100 % at 7 and 8 o'clock; estimate [E]). The
shares sum to 16 busy hours, what `FlightPlans.FlyingHoursPerDay` has always divided a day by. The flights
follow it: an arrival due comes with the hour's share as its chance (`AirTraffic.ArrivalShare`), less what the
curfew's quota and the cap leave of it. `daily_profile_bp` turns it down (0: the same traffic every hour).

**Runway ends.** The share of the movements from each end follows the climate's wind over the year
(`RunwayPerformance.FromAShare`, the wind rose of the crosswind survey): the flights turn a runway round when
the wind from behind passes 2.5 m/s and leave it as it is otherwise, so each end's share is its share of those
turns. Parallel runways are used the same way.

**Zoning (AX6).** `AirportNoiseZoning.Verdict`: new homes are refused from `zone_refuse_db` (65 dB) and
warned from `zone_warn_db` (55 dB; 0 for none: the US refuses and does not warn). `ZoningSystems.Place`
refuses only homes where the raw contour reaches the refusal level: a zone with housing grows as
`ZoneRules.WithoutHousing` (its other uses, shops, offices, industry, as usual), and a zone of homes alone
grows nothing; what stands stays. The verdict's
message is `AirportNoiseZoning.Message`. While a zone with homes is painted (`ZoningTool.AirportNoise.cs`, issue #1435)
the rings are drawn, and the card by the cursor shows the warning or the refusal for the place under it; so it does
for a plot a building is started on. The zone is painted all the same.

**The rings (issue #1435).** The map mode "Aircraft noise" (`UI/Hud/AirportNoiseOverlay.cs`) draws the contours as
lines on the ground, one colour a level, over any tint another map mode gives it; the legend names each ring, what
zoning does from it and the metric. `Core/Air/AirportNoiseRings.cs` cuts the lines out of the layer's cells (marching
squares); a refusal or warning level that is not among the contours gets a ring of its own.

**Insulation (AX6).** The city policy `airport_insulation` (10 to 100 %, 50 by default) pays to
insulate that share of the homes inside the refusal level. The cost is `insulation_cents_per_home`
(€15 000 [E]) a home spread over `insulation_years` (10), a monthly recurring cost
`transport.airports.insulation` (`AirportNoiseZoning.MonthlyCents`; the homes are counted once a day,
`AirportNoiseSession.CountHomes`). The effect is stateless, so it is saved with the policy and nothing
else: inside the refusal level the loss over 50 dB (`TrafficNoise.QuietDb`) shrinks by the share times
`insulation_relief_bp` (half), `AirportNoise.Relieved`, which is what `LevelAt` reads. A programme that
is repealed stops costing and stops helping at once.

**Curfews (AX7).** Three city policies, all city-wide, decided as policies are (`PolicyEffects.AirportCurfewOf`):

| Id | Value | What |
| --- | --- | --- |
| `airport_curfew` | 1 night ban, 2 night ban with a shoulder quota, 3 long night ban | the hours are the rules' `ban_from_h`/`ban_to_h` (23 to 06, Sydney's), `shoulder_ban_from_h`/`_to_h` (23 to 05) with `shoulder_hours` (1) either side kept to `shoulder_share_bp` (half) of the usual movements (Frankfurt's), `long_ban_from_h`/`_to_h` (22 to 07) |
| `airport_movement_cap` | 10 to 200 movements an hour (80) | no more than this many take-offs and landings an hour (Sydney's 80) |
| `airport_insulation` | 10 to 100 % (50) | the programme above |

Their effects on the land are the contours': the curfew takes the movements out of the weighted hours,
so a night ban of 23:00 to 06:00 takes about 5 dB off an airport that flies round the clock, and homes
under the climb-out gain land value (`TrafficNoise.LandValuePermille`). The residents feel it too
(noise up, jobs and the commute down). **The flights keep to it**: `AirTraffic.Gate`
(`IMovementGate`, held by `AirportNoiseSession.Gate`) closes an airport like a volcanic ash closing
does while its hour is banned or the hour's allowance (the usual movements times the quota's share,
at most the cap, never under one movement) is used up: no new arrivals, departures held, planes on the approach still land.
The gate counts the movements of the calendar's hour; the counts are saved with the flights, so a game
loaded or joined part way through an hour goes on with that hour's count. The usual movements are the hour's by the
daily profile. The calendar's hour is only a few minutes of flying, so on its own the count would let more
through than the quota: the arrivals are thinned to it as well (`AirportNoiseSession.ArrivalShare`).

**Integrators' night waves (#1421).** The gate is asked with the flight's class
(`IMovementGate.Closed(airfield, MovementClass)`) and answers by `AirportCurfew.Allows`: a curfew stops
the wave unless the ruleset sets `night_waves_exempt` (an airport built for them). An exempt wave flies in
the banned hours and past the quota, but not past the cap, and its movements count in the hour for all.
The contours hear it: its movements are logged apart (`RunwayState.WaveLogged`), and until enough is
logged they are estimated from `Airfield.NightWavePerHour` in the wave's hours. The freighters by day are
heard by the share of their capacity that carried goods on the last whole day.

**Rules.** The sub-table `aerodrome_rules.noise` (read by `NoiseRules`, with its own `regions`; the
region of the country applies, `AerodromeRules.NoiseNow`):

| Key | Default | What |
| --- | --- | --- |
| `metric_dnl` | false (true in the US) | DNL instead of Lden |
| `evening_penalty_db`, `night_penalty_db` | 5 (0 in the US), 10 | what an evening and a night movement count for |
| `day_from_h`, `evening_from_h`, `night_from_h` | 7, 19, 23 (US: 7, 22, 22) | the hours the periods start |
| `map_from_db`, `map_to_db`, `map_step_db` | 55, 70, 5 | the contours |
| `zone_refuse_db`, `zone_warn_db` | 65, 55 (US warn: 0) | zoning |
| `insulation_cents_per_home`, `insulation_years`, `insulation_relief_bp` | 1 500 000, 10, 5 000 | the programme |
| `ban_from_h`, `ban_to_h` | 23, 6 | curfew 1 |
| `shoulder_ban_from_h`, `shoulder_ban_to_h`, `shoulder_hours`, `shoulder_share_bp` | 23, 5, 1, 5 000 | curfew 2 |
| `long_ban_from_h`, `long_ban_to_h` | 22, 7 | curfew 3 |
| `cap_min_per_hour`, `cap_max_per_hour`, `cap_default_per_hour` | 10, 200, 0 | the cap's bounds, and the cap that holds until the city sets its own (0: none; no built-in region sets one) |
| `daily_profile_bp` | 10 000 | how much of the daily traffic profile the flights and the contours follow (0: the same traffic every hour) |
| `night_waves_exempt` | false | integrators' night waves pass a curfew |

The numbers marked [E] in the research (the €15 000 a home, the half of a busy hour as the shoulder
quota) are estimates.

### Saved

`transport.airports` (`AirportSaveSection`, version 3, Order 164): the next
number, then each airport's number, type, runway (middle, heading, length,
width, the heights of both ends), side, price, the tick it was ordered,
(version 2) the day it opens and (version 3) whether it has parts and then
its plan (`AirportPlan.Write`, its own format version 4: the next part id,
the owner, the contract-tower flag, then each part's id, kind, flags,
letter, stand kind, bridges, width, heading, size, value, count, price,
opening day, model and points, and (version 2, issue #1420) the fuel state:
stock, demand, days empty, supply down until, litres delivered; then (version 3, #1417) the
ground mode, the next handler id, each handler's id, kind, name and colour,
and each vehicle yard's part id, handler, electric share and fleet share; then (version 4, #1421) the
cargo's two marks ("From then on" in "Air cargo") and its express firm: number, day it moved in, first day without
what it needs; a part's id is its own for life and never
reused, and planes keep their stand by it. A plan before version 3 has counted vehicles and only the airport company, one before version 4 no cargo). Version 1 has no opening day: those
airports are open. Versions 1 and 2 have no parts: those airports stay of
the old layout. A save without the section has no airports.

`freight.air` (`AirFreightSaveSection`, version 1, Order 534; issue #1421): the air
cargo waiting, aboard planes and on lorries, and what each airport's sheds did and
sent by road ([SAVES.md](SAVES.md)).

`transport.airport-fuel` (`AirportFuelSaveSection`, version 1, Order 587; issues #1440
and #1442): whether the system ran and its tankers drove on the traffic, then the
low-stock level told of each airport, the notices not posted yet, and each road
tanker's trip (airport, rack, litres, loads, phase, traffic agent, tick, ends). The
days a supply is down are in the airport's fuel state. A save without it has no
tankers out.

`air.restricted` (`RestrictedAreaSaveSection`, version 1, Order 165; issue
#1418): the next number, then each restricted area's number, kind, middle,
radius, floor, ceiling and name. A save without it has none. The
survey, the staffing and the control's own gate are not saved: they are worked out again
from the saved city. The diversions are saved with the flights (`air.flights`).

`transport.heliports` (`HeliportSaveSection`, version 2, Order 543; issues #1423, #1444): whether
the system ran, then the next number and each heliport's number, preset id, price,
opening day and plan (`AirportPlan.Write`, in the airports' format: the heliport parts are new kinds, by
value, so they changed none), then (version 2) the day the pads were last looked at and the
congested ones' ids; after a version 1 save they are looked at on the first day. A save without
the section has none. `transport.helicopters` is
unchanged (version 5): the pads' rules read the pads and the line types, not the lines.

### Not yet

- A stand's or a taxiway's points cannot be moved once built.
- A departure's runway and entry are chosen before it pushes back; it does
  not take off from part way along the runway, and none overtakes another
  in the line.
- The ground vehicles drive and queue for the view only: a jam on the apron
  roads does not make a turn longer. A vehicle due before it could drive to a
  plane that has just come is first seen on its way. The third tier ("later",
  decision AG1) has no kinds or models yet: three placeholders in
  `GroundVehicles.All`.
- Handlers do not yet bid for a licence.
- Terminals are built from their own airport parts (#1416, "Terminals"),
  shaped for station parts to adopt once #1362 builds them; the fuel's
  barge supply (#1420) waits for #1363's berths.
- Air cargo (#1421): a freighter stand stays empty while no freighter on offer
  fits its letter. Truck docks deep inside an airport's rectangle have no road
  near: put sheds at its edge. A shed's rooms have no drawing of their own.
- The de-icing pad and the RNAV procedure have no model, so their tiles show a
  pictogram.
- A standing runway end's declared approach cannot be changed; the runway
  tool sets it as the runway is drawn (#1448).
- The heliport tools have no undo, as the airports' have none but for cargo parts; the ground of a heliport from
  parts is not kept free of later roads and buildings; and one that stands alone pays no upkeep.

### Seaplane bases (issue #1424)

A seaplane base is its own thing, not an airport: `SeaplaneBook`
(`Core/Air/SeaplaneBase.cs`, `SeaplaneSystem.Of(world).Book`), each
`SeaplaneBase` with a number, a name, a night flag, a design aircraft and a
plan of parts (`AirportPlan`, so parts keep the airports' format; the plan's
version stays 1). Its water parts are `AirportPartKind` 100 to 105, kept
apart from the other lanes' kinds; it also takes the terminal, hangar and
windsock kinds.

| Kind | Geometry | Price [E] | Build days |
| --- | --- | --- | --- |
| Waterlane (100) | two points (its ends); width (0: 75 m) | €400/m (buoys, markers, survey) | 20 + 1 a 100 m |
| Taxi channel (101) | polyline; width (0: 45 m) | €120/m | 10 |
| Turning basin (102) | one point; diameter in `Value` | €60 000 | 15 |
| Floating berth (103) | one point, nose heading; widest span in `Value` (m) | €9 000 a metre of dock (0.7 span + 6 m) | 20 |
| Ramp (104) | shore end, toe; width | €350 000 | 60 |
| Fuel dock (105) | one point; places in `Count` | €1.2 M + €0.3 M a place | 120 |

Upkeep is 3 % of the price a year (5 % for the fuel dock), paid daily while
the base is open.

**Checks (`SeaplaneReview.Check`, decision AW1: depth only in version 1).**
A preferred value warns, a limit refuses; the rules are
`aerodrome_rules.seaplane`:

| Key | Default | What |
| --- | --- | --- |
| `width_preferred_m`, `width_limit_m` | 75, 60 | waterlane width (ICAO APAC 60 m; the FAA's 200 ft is 61: a region sets it) |
| `length_factor_preferred`, `length_factor_limit` | 1.3, 1.0 | waterlane length over the design aircraft's take-off distance to 50 ft over water (`tod50_water_m`) |
| `depth_preferred_m`, `depth_limit_m` | 1.8, 1.2 | the least depth over the lane's whole width, from the map's sea floor (#1266); an aircraft's own `min_depth_m` raises the limit |
| `taxi_channel_preferred_m`, `taxi_channel_limit_m` | 45, 38 | taxi channel width |
| `turning_basin_limit_m`, `turning_basin_width_factor` | 60, 2 | basin diameter: at least 60 m, twice the lane's width preferred |
| `shipping_buffer_m` | 150 | a waterlane nearer than this to a drawn ship channel warns; crossing one is refused (AW3) |
| `berth_reach_m` | 150 | a berth, ramp or dock farther than this from every channel, basin and lane warns it is cut off |
| `night_ops` | false | whether new bases fly at night |
| `day_open_minute`, `day_close_minute` | 420, 1140 | the day-only hours |

The table has its own `regions` (countries and the fields that differ).
**The waterlane length rule** is the research's table C2 (1.3 times
preferred, 1.0 the limit); the 1.15 of its B2 is not used. Ship channels are
the water network's canals and fairways (refused) and natural rivers boats
use (a warning only: `ShipChannel.WarnOnly`).

**Water level, waves and currents (issue #1439; `SeaplaneWater`).** The depth is
checked at low water: the lowest tide of the map on tidal water, or a lake
`lake_fall_m` lower. There is no sea state in the game, so both are worked out:
the waves from the wind, the open water upwind of the longest lane (its fetch,
to `open_fetch_m` off the map) and its depth (the shallow-water SMB formula);
the current from the river's flow through its bed, or from how fast the tide
rises or falls. Building checks the year (the climate's mean wave and windiest
month, the yearly river flow, the spring tide); each hour of the day is then
checked as it comes, with the tide, the weather and the visibility the base's
control tier flies in, and the hours a base is shut are cut from its lines'
day (`SeaplaneLine.OpenShare` and why, `SeaplaneShut`). An aircraft's own
`max_wave_m`, `max_current_kt` and `min_depth_m` come before the rules':

| Key | Default | What |
| --- | --- | --- |
| `current_preferred_kt`, `current_limit_kt` | 3, 6 | a current over the first warns, over the second refuses |
| `wave_limit_m` | 0.6 | the waves that stop a seaplane whose asset names none |
| `tide_current_share` | 0.3 | how much of the tide's fall runs past the base as current |
| `open_fetch_m` | 20 000 | the open water assumed beyond the map's edge |
| `lake_fall_m` | 0.3 | how far a lake or river falls in a dry season |
| `tidal_ops` | false | true: a base too shallow at low tide only warns, and shuts for those hours |

**Who may fly a base** (`SeaplaneReview.Refusal`): a water aircraft (from its
asset's `[vehicle_aircraft]`: `tod50_water_m`, `min_depth_m`, `amphibian`;
the `floatplane`, and the 30-seat amphibian `flying-boat` of 28.6 m span, 815 m run and
1.8 m of water); an open waterlane at least `length_factor_limit` times its
take-off run, wide and deep enough; an open berth that takes its span, or, for
an amphibian, an open ramp.

**Presets** are `kind = "seaplane-base"` entries of the `airport-presets`
catalogue (`airport-presets.toml`): `city-dock`, `lake-base`,
`harbour-flight-centre`, `lagoon-hub`. The lane's range is `min_runway_m`,
`max_runway_m` and `default_runway_m`; the water keys are `design_aircraft`,
`lane_width_m`, `lanes`, `lane_spacing_m`, `berths`, `berth_span_m`, `ramp`,
`fuel_dock_places`, `turning_basins`, `windsock`, `night_ops` (plus
`terminal_passengers_per_hour` and `hangar`). `SeaplanePresets.Build` lays
them out in the waterlane's frame: lanes on the water side, a taxi channel
along the first lane's 30 m strip, a basin at each end, berths in rows
nose to the water 15 m apart wingtip to wingtip, fuel dock and ramp at the
row's ends, then the terminal, hangar and windsock.
`AirportPresets.All` lists the airports only; `AirportPresets.OfKind` the rest.

**Lines (AW2)** work like helicopter lines: `SeaplaneLineSet`
(`Core/Transit/SeaplaneLines.cs`) between two bases, on a `seaplane-services`
type (`seaplane-services.toml`: `sea.shuttle`, `sea.charter`, `sea.flying-boat`), flown every
calendar day with `HeliShuttles.Day`'s economics; the water decides which
types may fly a line, and a water-taxi leg at each end (the taxi to the
lane's far end at 20 km/h) lengthens a flight. Flights run by day only (the
rules' day hours) unless both bases have `NightOps`. Fares and costs go to
the budget as `fee:seaplane_fares` and `transport:seaplanes`; upkeep
`transport:seaplane_bases`. Console: `sea` (see [COMMANDS.md](COMMANDS.md)).

**Tools (issue #1437; `PathToolsHud.Seaplanes.cs`).** Transport, Air, Seaplanes:
a ready-made base by its waterlane's two ends, each water part by hand, a
windsock, AFIS unit or small tower, a line between two bases, and picking a
part, a base or its night flag. A part joins the base within 600 m
(`SeaplaneParts.BaseFor`); a waterlane near none begins a new base. A base works
once a waterlane and a berth or ramp are open. `SeaplaneView` draws the buoys,
docks and ramps on the water at the tide's level, and the craft at their berths
and in the air. The lines panel lists the lines and the bases; a base's chip, or
a click on it, opens its card (`SeaplaneBaseInspector`). Undo takes back a base,
a part and a line (undo kinds 80 to 82); a ready-made base with parts drawn at
it since is refused until those are undone. A base's buildings on the shore are refused on protected land,
a road, a building or a utility, as an airport's are, and a part on top of another.

**Beside the airports (issue #1438; `SeaplaneAirspace`).** A base with a berth, dock
or building inside an airport's boundary takes that airport's passengers, as a
helicopter pad there does. Its lines' movements are sources of the airports' noise
contours. Its windsock, AFIS unit or tower gives its control tier, with that
tier's cap on movements and weather; its longest lane is a site of the airspace
checks (against the runways refused where an airport's would be, between two
bases only a warning), and its lines fly round prohibited and restricted areas.

**Saved** in its own section `transport.seaplanes` (version 2, Order 570; version 1 still loads):
the book (next number; each base's number, name, preset, design aircraft,
night flag, passengers flag, plan; from version 2 what was built last and where, for undo) and the lines
(their own format 2: the airport passengers and the hours the water shut).

Not yet: an amphibian landing on an airport's runway, the craft's taxi and run on
the water as drawn (it lifts off from the lane's middle), flying boats of code E.

## Light aircraft (issue #1430)

Small aeroplanes fly from an airport's **light stands**: those of up to 24 m
span (code A and B) that no airliner on offer can use, at an airport with a
mixed-use runway long enough. The `ga-airfield` preset's six stands are such
stands, so it has traffic though no airliner can land there; a stand too small
for airliners at a large airport has them too. The base game's types are
`light-aircraft` (a high-wing four-seat tourer) and `light-trainer` (a low-wing
two-seater). Any vehicle with mode `air`, role `aircraft`, a top speed under
300 km/h and a `[vehicle_aircraft]` table that gives a code letter A or B and a
`field_length_m` is one, so a mod adds a type with an asset. Helicopters,
balloons and floatplanes give no field length.

**What they do.** Of the light stands `light.based_pct` have an aircraft based
there. After its time on the ground each flies a **training flight** of
`light.landings_per_training` left-hand circuits, each a touch-and-go but the
last, or a **private flight** off the map's edge and back. The other stands
take **visitors**, which land, park and leave for good. The circuit runs
1 500 m beside the runway at `light.circuit_height_m`, with a 1 200 m final at
4 degrees; those coming in join its downwind leg from outside, at the circuit's
height before they come to where airliners fly their own visual downwind.

**Rules of the air.** They take off by day, from `light.from_hour` to
`light.to_hour`, in weather to fly by sight and a crosswind they can take, and
not while the airport is shut or closed by a curfew or the movement cap (their
own movements do not count towards that cap); those in the air come down, a
training flight at its next landing, and one at the holding point goes back to its
stand after five minutes (after half an hour at a runway that is never free). Of
those ready to go the one that has waited longest leaves first. Airliners
come first: a light aircraft does not line up, and goes around, when an airliner
is on the runway, 90 s from landing, or took off or landed less than 120 s ago,
and an airliner never lines up or lands on one. It turns in from the downwind
leg only when no airliner lands before it or within 90 s after it, so none comes
up behind it on the final approach; until then it flies left-hand rounds there.
After five go-arounds and rounds in a row it flies away. One light aircraft at a
time moves on the taxiways, and it waits up to three minutes for airliners
there; it takes no part in the taxiway blocks. It crosses a runway on its way
(`LightPlans.Crossings`) only when nobody is on that runway or about to land on
it, waiting short of it until then, and the airliners keep off the runway until
it is across. An airliner taxies across a runway only when no light aircraft is
on it or less than 25 s from landing (`IRunwayOccupancy.MayCross`); one further
out goes around for it. They keep behind one another in the circuit and use the
runway the way the airliners do: it is turned round only when none of them uses
it (`IRunwayOccupancy.InUse`), and while the wind wants it turned
(`AirTraffic.TurnWanted`) no flight starts and those in the circuit stop at
their next landing.

**Money and fuel.** Each landing pays `light.landing_fee_cents` and each
touch-and-go `light.touch_fee_cents`, on the landing-fee line (a concession
pays the city its share), for the real landings a drawn one stands for (#1782);
no passenger charge and no air navigation fee. When
one parks it takes on what it burnt: avgas, bought at `avgas_cents_per_litre`
and sold with the into-plane fee, at an airport of the city's with a refueller
bay or a fuel farm. Avgas does not come out of the farm's jet fuel.

**Noise.** The contours ("Noise, curfews and zoning") hear them: the circuits,
the touch-and-goes and the flights out and in, at full power in the climb, 5 dB
less in level flight and 8 dB less going down, with the movements an hour the
airfield's light stands are expected to fly (`LightTraffic.ExpectedPerHour`),
each runway used either way by the wind's share for that runway.

The ruleset's `aerodrome_rules.light` sub-table, which a region may change:

| Field | Default | What it is |
| --- | --- | --- |
| `based_pct` | 80 | light stands with an aircraft based there, percent (at least one) |
| `training_pct` | 45 | flights of the based aircraft that are training, percent |
| `landings_per_training` | 5 | landings of a training flight |
| `max_in_circuit` | 4 | light aircraft in the circuit or joining it |
| `movements_per_hour` | 40 | most take-offs and landings of light aircraft an hour |
| `ground_min`, `trip_min`, `visitor_min` | 40, 30, 40 | minutes on the ground, away on a private flight and between visitors (0: none); each half to one and a half times |
| `circuit_height_m` | 305 | the circuit above the airfield |
| `from_hour`, `to_hour` | 8, 20 | the hours they take off in, never in the dark |
| `min_visibility_m`, `min_ceiling_m` | 5 000, 450 | the weather they take off in |
| `landing_fee_cents`, `touch_fee_cents` | 1 500, 500 | what a landing and a touch-and-go pay |

Saved: the save section `air.light-aircraft` (order 589, version 2) keeps each
aircraft with its type, stand, runway, phase and place on its path, and each
airfield's next visitor and flight; since version 2 also the seconds to its
touchdown and the runways it is taxiing across, which the airliners ask for
first after a load (a version 1 save has them from its first step). A save
without the section opens with none and the
airfields fill as new ones do. Console: `light-aircraft`. Code:
`Core/Air/LightTraffic.cs` (who flies, the rules of the air, saving),
`LightAircraft.cs` (the types and the paths), `LightCharges.cs`,
`AirportNoise.Light.cs`, `AerodromeRules.Light.cs`,
`Simulation/Transport/LightAircraftSystem.cs`,
`Presentation/Transport/LightAircraftView.cs`; tests: `LightTrafficTests`.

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
`Core/Air/ApproachPaths.cs` and `AirTraffic.Diversions.cs` (approaches by
category and diversions, issue #1449, tested by `FlightDiversionTests`),
`Core/Air/AirportMovements.cs` (the day's profile and the movement log,
issue #1436, tested by `AirportMovementsTests`),
`Core/Air/AirTraffic.Freight.cs` (freighters and the goods aboard, issue
#1421, tested by `FreighterFlightsTests`),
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
| Diverting | from where it left its stack, 5 km on at its height, then climbing at 8 % to over the stacks' top level: to the other airport's stack, or 15 km out along its air route and gone | climb speed |

The approach in the table is the instrument one ("Approaches by category" below), and
the ways on the ground are an old airport's. At an airport of parts the ways in and out
are the network's ("Taxi routes" above): the plane leaves the runway at its
exit's speed, and the line for the runway is on the taxiway itself.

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
140 % of the gap, by chance, and fewer in the day's quieter hours, issue #1436), each to a free stand that takes a plane that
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
stacks of one airport (all its runways, issue #1419), the lowest waiting plane that came first leaves
first. With its stack full, a new arrival comes a minute later instead.
Waiting planes keep their stand, and they are drawn where they fly, so the
camera sees them when it looks out past the edge.

**Approaches by category** (issue #1449). All start at the stack's fix at
the route's height and end at the aiming point on the 3° slope, so stacks,
spacing and go-arounds are the same for each (`ApproachProcedure`):

| Procedure | For | Path |
| --- | --- | --- |
| Instrument | CAT I to III; old airports and airfields that say nothing | the table's: a final of 6 km |
| Rnav | non-precision (VOR, RNAV) | by an initial fix 3 km beside the approach onto a final of 9 km |
| Visual | visual ends | a downwind leg 2.5 km beside the runway, at most 450 m above it (higher on a map too small to be down by then), a base leg and a final of 3 km; straight in when it comes from behind the runway's end |

A plane is given its procedure with its runway and keeps it, also when the
airport's kit changes while it is on its way. The airspace book plans the
paths as they are flown.

**Diversions** (issues #1418 and #1449). A plane held `divert_after_min` in
its stack with every runway it may use below the landing minima diverts: to
the other airport of the map whose stack is nearest, if that one is open,
takes the plane, has a runway above its minima, a free stand (kept for it
from then on) and room in the stack. It joins that stack on top and lands in
its turn. With no such airport it flies off the map. A plane diverts once:
if the second airport closes in too, it leaves the map. `Diversions` counts
them all, `DivertedAway` those that left; both are saved.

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
  (from its fix, 6 km out on an instrument approach) and a climb's first 300 m are never moved, no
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
builds (one runway, no air routes) has 8 paths; six airports with two
runways and eight air routes each (384 paths, about 19 000 crossings) take
about a quarter of a second to build, once (a second before #1529: a level is
now tried against what the earlier ones left each crossing and point, not
worked out again from all of them), and a step with 90 planes and their slots
about 0.3 ms (`AirspaceTests.SeveralAirportsCostLittleToBuildAndToFly`).
`AirspaceBuildTests` builds the book the plain way too and asks for the same
to the last bit.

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

**Noise.** Every take-off and landing is heard (issue #110, "Traffic noise" in
[design/LAYERS.md](design/LAYERS.md)) as the airports' Lden contours (issue #1422, "Noise, curfews and
zoning" above), worked from the airports' movements by hour of the day. Each runway still keeps, for
each way it is used, the sound energy a second of its take-offs and of its landings (an exponential mean
over an hour of the movement clock) and `AirTraffic.NoiseLines` still gives noise lines along a typical
airliner's paths, but the noise layers no longer take them: their reach is 500 m. The contours do not
follow the flown routes after the climb-out.

**Saving.** Section `air.flights` (version 6): the clock, the next id, the
seed, take-offs and landings so far; each airport's runways (direction,
last take-off and arrival, the noise and what was last heard); every plane;
then the go-arounds so far and each plane's stack level and height and
where it went around (version 2, issue #955; a version 1 save loads with
none). Since version 3 (issue #1415) a plane's stand is the stand's id, not
its place in the airport's list: a stand of parts is known by its part id
for life, never reused, so taking a stand away moves no other plane; an
old airport's stand is its place plus one, which is also the id its stand
part gets when the airport is converted (the stands become its first
parts), so its planes stay put. A version 1 or 2 save's places are read as
those ids. A stand still being built is not offered to the flights. Since version 4 (issue #1419) each runway's state also keeps its runway's id (its part id) and the types of its last take-off and arrival (for the wake gap), appended; a version 3 save's runways take their places' ids. Since version 5 (issues #1449 and #1436) it also keeps the diversions so far, how each plane flies its approach, whether it has diverted and, on its way, from where, and each runway's movement logs, appended; an older save's planes fly the instrument approach, and its logs start empty. Since version 6 (issue #1421) it also keeps each airport's next freighter and night wave, the share of its freighters that flew with goods, the waves' logs and each plane's class and goods; an older save's planes are scheduled flights with nothing aboard.
A save without it opens with no planes. Deterministic: airports by id,
planes by id, chance from a hash of the world seed, the airport and a
counter.

**Several runways** (issue #1419): every runway is flown, with wake gaps and
the spacing across parallel and crossing runways; see "Several runways" under
Airports.

**Not yet.** The
holding stacks of two airports on the same bearing are not kept apart;
the holding bay is one line, so no departure overtakes another in it; the
approach does not avoid terrain; paths of two airports that run side by
side without crossing are not kept apart, and the levels are worked out
for a typical airliner (a slower climb is a little lower); emergency
helicopters (police, air ambulance) do not ask the airspace; air routes are bearings, not the
neighbours' airports (#223); the passengers who walk to and from the planes are
only seen: the airport's capacity (#219) carries the economy; no air pollution
from the engines; the airliners' contours follow the runway's axis, not the
routes flown (the light aircraft's follow their circuit).
