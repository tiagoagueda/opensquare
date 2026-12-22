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
| `Core/Air/AircraftDesign.cs`, `Core/Assets/AircraftSpec.cs` | What the airport needs to know of an aircraft: from its asset's `[vehicle_aircraft]` table, else derived |
| `Core/Air/RunwayPerformance.cs` | Field length corrected for elevation, heat and slope; crosswind usability from the climate's winds; frost days |
| `Core/Air/AirportParts.cs`, `Core/Air/AirportPartCatalog.cs` | The parts, the plan that holds them and its save; prices, build days, upkeep and posts |
| `Core/Air/TaxiNetwork.cs` | The taxiway network: lines split where they cross, fillets, holding positions, routing, rapid exits |
| `Core/Air/AirportLayout.cs`, `AirportLayout.Plan.cs` | Where everything stands: the legacy layout, or one laid out from parts |
| `Core/Air/AirportPresets.cs` | The presets' format, checks and layout, and converting an old airport to parts; the presets themselves are `core.transport/transport/airport-presets.toml` |
| `Core/Air/AirportReview.cs` | The checks, the fire cover and the capacity of an airport of parts |
| `Core/Air/Turnaround.cs` | The turnaround as a task graph (issue #1417) |
| `Core/Air/AirportBook.cs` | The built airports, their save, and the money (`AirportCharges`) |
| `Simulation/Transport/AirportSystem.cs` | Placing, converting, adding and removing parts (`AirportEditor`), upkeep, reporting, the save section |
| `Commands/AirportCommands.cs` | The commands |
| `Presentation/Transport/AirportView.cs` | Drawing, each part at its own construction stage |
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
| `tod50_water_m`, `min_depth_m`, `max_wave_m`, `amphibian` | a seaplane's take-off to 50 ft on water, the depth and the waves it takes, whether it also lands on land (for #1424) | — |

Checks: an ATR 72 comes out 3C, medium wake, fire category 5; an A320 4C,
medium, 6; a 777-300ER 4E, heavy, 9.

### The rules (`aerodrome_rules`)

A ruleset may set any of these in a table `aerodrome_rules` (numbers, or
true/false), and in `aerodrome_rules.regions` give regions, each with its
`countries` (ISO codes) and the fields that differ there; the region holding
the ruleset's or the map's country applies (`AerodromeRules.Set`). A country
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
| `max_gradient_pct`, `max_gradient_small_pct`, `max_grading_m` | 1, 2, 4 | runway gradients (read; the runway survey still uses the old fixed 1 % and 4 m) |
| `taxiway_separation_limit_share` | 0.8 | a taxiway closer to the runway than this share of Table 3-1 is refused; closer than all of it warns |
| `staging_strip_m` | 7 | the strip at a stand's head for the ground vehicles |
| `stand_slope_max_pct`, `stand_slope_min_pct` | 1, 0 | stand slopes (read; not checked yet) |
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
US warns (see the region example below). A craft longer than the pad's D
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
  regions = { us = { countries = { "US" }, heliport = { class1 = 1 } } },  -- the US only warns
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

Build one with the `heli place` console command or `PlaceHeliportCommand`; `heli ports`
lists the heliports and their findings.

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
| Fuel farm | m³ | €2 M + €1 000/m³ | 270 | 8 fuel |
| Hydrant line | — | €500/m | 60 | 2 fuel |
| Bowser bay | refuellers | €0.5 M + €0.5 M each | 30 | 3 a refueller, fuel |
| Hangar | — | €1 500/m² | 300 | 80 operator |
| Windsock | — | €20 000 | 3 | — |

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
to where it was drawn to (`TaxiNetwork.RapidExit`). The flights still use
one taxiway line, the network's way between the holding positions nearest
each end (`AirportLayout.Spine`), so the ground-traffic blocks (`TaxiBlocks`)
work as before; each stand joins it at the point nearest its tail.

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
| `regional` | regional | 1 320–2 700 m (1 800) | C, non-precision | 4 walk-out | 400 | 25 m, 6 | 500 m³, 2 refuellers | |
| `low-cost` | regional | 1 800–3 000 m (2 400) | C, precision, 1 rapid exit | 8 walk-out | 1 000 | 30 m, 7 | 2 000 m³, 4 refuellers | |
| `international` | international | 2 400–4 020 m (3 000) | E, precision, 2 rapid exits | 6 contact, 2 MARS, 4 remote | 1 800 | 44 m, 9 | 8 000 m³, hydrants, 3 refuellers | de-icing pad, hangar |
| `hub-starter` | international | 3 000–4 200 m (3 600) | F, precision, 2 rapid exits | 8 contact, 4 MARS, 8 remote E | 3 000 | 60 m, 10 | 20 000 m³, hydrants, 4 refuellers | de-icing pad, hangar |

"Shown as" is the old type it charges landing fees by and is listed with.
A general-aviation airfield plans for light aircraft (`AircraftClass.Light`,
four seats), which do not fly yet.

**Presets are package data.** They are the `airport-presets` catalogue of
the transport files (docs/MODDING.md "Transport types"); the base game's are
`core.transport/transport/airport-presets.toml`, and a mod adds a preset, or
replaces one by its id, like any transport type. One table per preset, named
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
| `de_icing_pad`, `hangar` | true or false |

A preset is refused, and left out, when a key is not one of these (a part
the format does not know) or it breaks the code's rules
(`AirportPresets.Check`): a runway range out of order or past 6 000 m; a
letter the shortest runway's code number has no Table 3-1 separation for
(letter E on a code 2 runway); stands of a bigger letter than the runway;
MARS stands below letter E; rapid exits off a code 3 or 4 runway; a hydrant
without a fuel farm or the stands it reaches; no stands or more than 200;
a fire category past 10. A `type_id` no airports type has is reported when
the game's types are put together. The price is still the sum of the parts
a preset lays out, worked out where it is placed.

### Checks (`AirportReview.Check`)

Refusals stop a part (or a preset) being built; warnings are shown:

- **Runway**: one only for now; nothing but frangible parts (taxiways, the
  windsock, hydrant lines) on its strip (`AerodromeCode.StripHalfWidth`,
  with 60 m beyond each end) — refused; a part in the runway end safety area
  (twice the runway's width) within `resa_limit_m` refused, within
  `resa_preferred_m` warned; usable less than `usability_preferred_pct` of
  the time in the climate's winds at its code's crosswind limit — warned.
- **Taxiways**: a stretch running with the runway (within 15°) nearer than
  `taxiway_separation_limit_share` of Table 3-1 refused, nearer than all of
  it warned; a building within the taxiway's object clearance refused; a
  rapid exit outside 25°–45° warned.
- **Stands**: two overlapping refused (an old airport's 45 m stands 40 m
  apart stay legal); a stand no taxiway or apron reaches warned.
- **Fire**: no station warned (light aircraft only); the drive (turn-out
  and the network's way at `fire_speed_kmh` to the runway's far end) over
  `fire_preferred_s` warned, over `fire_limit_s` warned and the category
  capped to `fire_late_category` (`AirportReview.Fire`; a converted old
  airport's station keeps the cover it had).
- **Tower**: none warned (an uncontrolled field); too low to see the far
  runway end at 0.8° below the horizontal (the eye 3 m under its top) warned.
- **Height (soft layer)**: a building rising through the transitional surface
  (1 in 7 from the strip's edge) warned. The map's own height limits still
  refuse as before.

The ground checks every airport takes (the map, water, protected land, what
is built there, a road at the terminal's forecourt) come after, as before.

### Capacity (`AirportReview.Capacity`)

The aircraft first: the largest planning class within the runway's and the
largest open stand's letter, whose corrected field length the runway meets
(a payload cut allowed), and whose fire category the fire cover reaches.
Then, as before, the least of three passengers an hour, and `Limit` names it:

- **runway**: 28 movements an hour with a parallel taxiway, 3 more a rapid
  exit (two at most), 2 more for a non-precision and 4 for a precision
  approach; 10 without a parallel taxiway (landings backtrack: `Taxiways`);
  16 at most without a tower (`Tower`) [E, after FAA AC 150/5060-5];
- **stands**: each open stand that takes the aircraft turns it round in its
  own turnaround time (below), 120 / minutes movements an hour each;
- **terminal**: the open terminals' busy-hour passengers.

A year is the busy hours of the airport's size, banded by its passengers a
year (decision AC7): 2 000 under a million, 2 500 under ten, 2 900 under
twenty, 3 300 above. (This page said earlier that every airport has 3 300
busy hours a year; that is a large airport's figure, and old airports still
use it.) An airport no aircraft can use has `Limit` `Aircraft`.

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

### Fuel (issue #1420, version 1)

Fuel is a cost: a fuel farm (storage, m³), hydrant lines and pits, and
bowser bays (refuellers), each its own part. Each landing at an airport of
parts the city runs, with a fuel farm or a bowser bay open, takes on the
fuel for its next sector (`Turnaround.FuelUplift`: the burn over the sector,
half again, and 300 L to taxi): the city buys it at the region's price
(`jet_fuel_cents_per_litre`, or avgas for a piston plane) and sells it for
that plus the into-plane fee — budget lines `airport_fuel` and
`tariff:airport_fuel`. Old airports book no fuel. How the fuel reaches the
farm (pipeline, rail, road or barge) is for version 2 (it needs #1363).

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
| `PlaceAirportPresetCommand(preset, centre, heading, length, side)` | a preset round a runway (its middle, heading from end A to B, length, buildings right +1 or left −1 of the heading) | `transport.facilities` |
| `AddAirportPartCommand(number, part)` | a part on an airport of parts, refused by the checks above or the ground | `transport.facilities` |
| `RemoveAirportPartCommand(number, partId)` | takes a part away (never the only runway) | `transport.remove` |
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
parts"; and the old types' tools and "Close an airport" as before.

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
100 t), and a `floatplane`; every aircraft carries its airport data in a `[vehicle_aircraft]` table (code
letter, main gear span band, tail height, approach speed, wake category, length and width, doors, holds, fuel
per km; helicopters `d_m`, `rd_m` and the performance class; seaplanes `tod50_water_m`, `min_depth_m` and
`amphibian`), with the key names and units in [ASSETS.md](ASSETS.md) "Aircraft data". The apron's vehicles are
`core.vehicles-airport`; navigation aids, the tower tiers, fuel parts, the cargo shed and the piers are in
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
  airports (`Airport.ToSite()`: the terminal, one runway, its length, a day's
  passengers) and passes the ports on from `CitySeaAirSites.Ports`.
- **Height limits (#119)**: each airport's runway is set on the map's
  `HeightLimits` (`SetAirport(number, kind, elevation, ends)`; a code 4
  precision runway as `AerodromeClass.International`, the rest as
  `Regional`) and lifted when it closes.

### Money and construction (issue #570)

- **Construction.** An old airport opens `construction_days` after it is
  ordered (540 by default); an airport of parts when its last part opens
  (each part its own build days). Until then it has no flights, no air
  routes, no staff and no upkeep, though its height limits already apply.
  `AirportBook.Advance(day)` changes `Revision` when an airport or a part
  opens. The scenario editor's airports and parts, and every airport of an
  older save, are open at once.
- **Drawn as a site** (`AirportView`, `Core/Air/AirportWorks.cs`): until it
  opens, a fence 40 m outside the layout; for the first 40 % of the works
  bare earth along the runway with excavators, mixer lorries and cabins;
  then the paved runway, taxiways, aprons and stands, with a mobile crane,
  cabins and materials where each building rises. At an airport of parts
  each part follows its own works (`AirportWorks.StageOf(part, day)`).
- **Costs.** The recurring cost `transport.airports` is each open airport's
  upkeep the city pays plus its staff's wages (`AirportCharges.MonthlyCents`).
- **Income.** Each landing at one of the city's airports
  (`AirTraffic.Landed`, `AirportCharges.Book`) pays the landing fee
  (`landing_fee_cents_per_seat`, 2.50 € a seat) and the passenger charge for
  those leaving on it (`passenger_charge_cents`, 12 € each, at the 80 % load
  factor): `tariff:airport_landing` and `tariff:airport_passengers` (or the
  concession's fee), and the fuel above. A plane's seats are those of the
  planning class nearest its length (`Airports.AircraftOfLength`).

### Saved

`transport.airports` (`AirportSaveSection`, version 3, Order 164): the next
number, then each airport's number, type, runway (middle, heading, length,
width, the heights of both ends), side, price, the tick it was ordered,
(version 2) the day it opens and (version 3) whether it has parts and then
its plan (`AirportPlan.Write`, its own format version 1: the next part id,
the owner, the contract-tower flag, then each part's id, kind, flags,
letter, stand kind, bridges, width, heading, size, value, count, price,
opening day, model and points; a part's id is its own for life and never
reused, and planes keep their stand by it). Version 1 has no opening day: those
airports are open. Versions 1 and 2 have no parts: those airports stay of
the old layout. A save without the section has no airports.

`transport.heliports` (`HeliportSaveSection`, version 1, Order 543; issue #1423): whether
the system ran, then the next number and each heliport's number, preset id, price,
opening day and plan (`AirportPlan.Write`, format 1: the heliport parts are new kinds, by
value, so no format changed). A save without it has none. `transport.helicopters` is
unchanged (version 5): the pads' rules read the pads and the line types, not the lines.

### Not yet

- One runway an airport (parallel and crosswind runways, and the
  capacity of more than one, are #1419).
- The flights keep to one taxiway line (`Spine`); routing each plane over
  the whole network, with its holding positions and rapid exits, is a
  follow-up, as is moving a stand's or taxiway's points once built.
- The ground vehicles are counted, not drawn moving (decision AS6); the
  pools are all "enough" but the refuellers.
- Terminals are one part, not built from station parts (#1416 needs
  #1362); air cargo (#1421) and the fuel's supply to the farm (#1420
  version 2) wait for #1363's loading places.
- The tools do not yet place buildings (tower, fire station, fuel parts,
  hangar) one by one; only the presets lay them out.
- Heliport parts have no models yet (the view draws nothing for them), and the pads
  of heliports from parts have no tool in the HUD (the `heli place` command and
  `PlaceHeliportCommand` build them); pads, stands and chargers cannot be drawn one by one.
- The gradient and stand-slope rules are read but the survey still uses the
  old fixed values.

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

**Saving.** Section `air.flights` (version 3): the clock, the next id, the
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
those ids. A stand still being built is not offered to the flights.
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
