# Writing rulesets and scenarios

A guide for script authors. Rulesets are the country and local rules of a
game: elections, what needs a vote, taxes, debt, the land-use plan, who
runs each service and network, and the road code. Scenarios add a starting
point, features that unlock as the game goes on, and objectives. Both are
Lua files inside a package (see [MODDING.md](MODDING.md) for packages and
the Lua sandbox).

The game ships these packages you can read as examples:

| Package | What it holds |
| --- | --- |
| `core.rules` | `core.rules/default`: the municipality runs every service and sets every tax |
| `core.rules-portugal` | `core.rules-portugal/portugal`: Portuguese local government, with the laws named; building times (RJUE), setbacks (RGEU), road, bridge and tunnel prices and the tunnel safety rules of Decreto-Lei 75/2006 |
| `core.rules-france` | `core.rules-france/france`: French communes (elections with the majority bonus, votes, taxes, debt, PLU zones, costs, road code, owners, hierarchy) and their fiscal profile |
| `core.rules-north-america` | `core.rules-north-america/north-america`: the United States and Canada (#965): Euclidean zones from single-family homes to towers, a highway commercial strip, the north-east corridor's 60 Hz wires and dollars |
| `core.scenarios` | `core.scenarios/river-town`: a village that unlocks services as it grows |

All of them live in `Assets/StreamingAssets/Packages/`.

## Units

Scripts use the units people use; the game turns every number into fixed
point (cents, basis points, centimetres) once, when the file loads or a
hook returns, rounding half to even.

| Kind | In scripts | Example |
| --- | --- | --- |
| Rates and shares | fractions | `0.0045` is 0.45 % |
| Money | euros (the game's base money, whatever a ruleset shows: [Currency](#currency)) | `149639.37` |
| Lengths and heights | metres | `max_height_m = 25` |
| Speeds | km/h, whole numbers | `speed_limit = 50` |
| Grades | fractions | `max_grade = 0.08` is 8 % |
| Blood alcohol | grams per litre | `0.5` |
| Words | snake_case strings | `"dhondt"`, `"fewer_votes"`, `"state"` |

## A ruleset

A package lists its rulesets in `manifest.toml`:

```toml
rulesets = ["rulesets/portugal.lua"]
```

Each file returns one table. Only `id` is required; everything else has a
default. A ruleset's full id is `<package id>/<id>`.

```lua
return {
  id = "portugal",
  name = "Portugal",
  country = "PT",                  -- ISO code, or leave out for a generic ruleset; invented maps build in its regional style (design/LAND.md) and places are named in it (MAPS.md "City names")
  region = "europe",               -- optional (#962): the world region, or a list of them, whose buildings and vehicles an invented map uses; left out, the regions of `country`, else every region. A real map's place always decides
  currency = { ... },              -- how money is shown ("Currency" below)
  description = "...",
  governance = "portugal",         -- the government hierarchy (GOVERNANCE.md); default core.rules/generic
  elections = { ... },
  approvals = { ... },
  taxes = { ... },
  tax_due = function(tax_id, base, rate, details) ... end,
  debt = { revenue_multiple = 1.5, years = 3 },
  land_use_classes = { ... },
  services = { ... },
  networks = { ... },
  traffic = { ... },
  school_calendar = { ... },
  disasters = { ... },
  on_new_day = function(date) end,
  on_new_month = function(date) end,
  on_new_year = function(date) end,
}
```

A scenario imposes its ruleset; otherwise the player picks one on the
new-game screen; otherwise `core.rules/default` applies.

### Currency

```lua
currency = { code = "EUR", symbol = "€", format = "{amount} {symbol}", price_scale = 1 },
```

How the game shows money while the ruleset is in force (`Core/Setup/Currency.cs`,
`DisplayUnits.Money`). **Display only:** every amount in the simulation, the
saves, the content files (rulesets, services, utilities, scenarios), the
scripts' API and the console's arguments stays in the base money, the euro the
game's prices are in.

| Key | Meaning |
| --- | --- |
| `symbol` | Required: 1 to 8 characters (`"€"`, `"$"`, `"kr"`) |
| `code` | Optional: the ISO 4217 code |
| `format` | Optional, at most 32 characters with one `{amount}` and the `{symbol}`: `"{symbol}{amount}"` (the default) or `"{amount} {symbol}"`. Its spaces do not break; a negative amount's sign goes before both |
| `price_scale` | Optional, default 1, above 0 and at most 1 000 000 (to 4 decimals): how many units of this currency are shown for one of the base money, as 160 for a yen ruleset. Prices keep their real-world proportions; only the numbers shown change |

The thousands and decimal separators are the player's language's. Portugal and
France show euros, the North American ruleset US dollars; the default ruleset declares no currency. A game whose
ruleset declares none shows its region kit's `[currency]` ([MODDING.md](MODDING.md), "Region kits and names
per culture"), and bare numbers when the kit has none either (#1629). Policies' charges ("€/h" in their definition) show in the currency
too. Not scaled: the scenario editor's money fields, the console's arguments,
and amounts written into content texts (an achievement's "25 million euros").

### Elections

```lua
elections = {
  term_years = 4,
  cycle_year = 2025,                                    -- a year with an election; leave out to hold the first one term after the game starts
  window = { from = { month = 9, day = 22 }, to = { month = 10, day = 14 } },
  weekday = "sunday",                                   -- first such day in the window; leave out for the window's first day
  max_consecutive_terms = 3,                            -- 0 or left out: no limit
  mayor_from = "camara",                                -- the body whose winning list gives the mayor
  bodies = {
    { id = "camara", name = "Câmara Municipal", method = "dhondt", tie_break = "fewer_votes",
      threshold = 0,                                    -- share of votes a list needs to win seats
      majority_bonus = 0,                               -- share of seats the first list takes outright (France: 0.5)
      seats = function(electors, municipality) return electors > 50000 and 9 or 7 end },
    { id = "assembleia", name = "Assembleia Municipal", seats_from = "camara", seats_multiple = 3 },
  },
}
```

- `method`: `dhondt` (default), `sainte_lague`, `modified_sainte_lague`,
  `hare_largest_remainder`.
- `tie_break`, when two lists are level for the last seat: `fewer_votes`
  (Portuguese law, the default), `more_votes`, `lot`. Draws use the game's
  seeded random stream, so every machine gets the same result.
- `majority_bonus`: a prime majoritaire. The list with the most votes first
  takes this share of the seats (rounded up when there are more than four
  seats, down when fewer, as French law does), then every list, the winner
  included, shares the rest by `method` and `threshold`. Lists level in
  first place are settled by a seeded draw. France uses `0.5` with a
  `threshold` of `0.05` (Code électoral, L262); 0 or left out: no bonus.
- `seats` is a number, a list of brackets
  (`{ { up_to_electors = 10000, seats = 5 }, { seats = 7 } }`, the last
  with no limit), a function of the number of electors and the
  municipality's name, or `seats_from` another body times `seats_multiple`.
- A ruleset with no `elections` table may give just
  `election_term_years = 4`: one assembly of 21 seats by D'Hondt.

### Regional elections

The region's head (the office `RegionGovernment.HeadOf` finds in the
hierarchy: the generic `regional_president`, Portugal's
`presidente_ccdr`, France's `president_region`) is elected by the voters of
every town of the game when `elections` has a `region` table (issue #1409):

```lua
elections = {
  -- ...the towns' own elections, as above...
  region = { term_years = 6, cycle_year = 2028, month = 3, day = 15, counted_by = "residents" },
}
```

- `term_years` (1 to 20, default 5); `cycle_year`: a year with a regional
  election (leave out to hold the first one term after the game starts);
  `month` (default 3) and `day` (1 to 28, default 1) of the election.
- `counted_by`: `"residents"` (default: each town weighs by its people) or
  `"towns"` (one voice a town, as a college of the towns' officials).
- What decides it is the region's standing in each town: [GOVERNANCE.md](GOVERNANCE.md#one-region-over-the-towns).
  Without the table there are no regional elections and a seat above the
  town lasts the game. The generic rules hold them every five years by
  residents, Portugal every four years by towns, France with the
  régionales (every six years from 2028).

### What needs a vote

`approvals` maps a kind of decision to who must approve it. A decision can
have tiers by cost: the first tier whose `up_to` (euros) covers the cost
applies; the last tier has no `up_to`. A loan is judged with what the city
borrowed over the last twelve months, and an extension or a redrawn site with
the whole of what it is part of, so neither is cut into slices (#1786).

```lua
approvals = {
  budget = { by = "assembleia" },
  works  = { { up_to = 149639.37, by = "mayor" }, { by = "camara" } },
  land_use_plan_change = { by = "assembleia", consultation_days = 30, region_opinion = true, state_opinion = true },
  contested_project = { by = "assembleia", majority = "absolute", referendum_allowed = true },
  merger = { by = "state" },
}
```

- `by`: `"mayor"`, `"referendum"`, `"state"` (the player can only ask),
  `"region"` (the regional president decides, or the game for the region
  while nobody holds the office; issue #1408), or the id of an elected body.
- `majority`: `simple` (default), `absolute` (more than half of all seats),
  `two_thirds`.
- `consultation_days`: public consultation before the decision.
- `state_opinion`: a national body must give its opinion first.
- `region_opinion`: the region must give its opinion first, before the
  state's when both are asked (its president's, or the game's at the
  deadline; issue #1408, GOVERNANCE.md "Above the town").
- `referendum_allowed`: the player may call a local referendum instead.

The kinds of decision the game asks about are `budget`, `tax_rate`,
`fees`, `loan`, `land_use_plan_change`, `expropriation`,
`contested_project`, `works`, `service_level`, `transit_line`,
`sell_land`, `concession`, `annexation`, `merger`,
`heritage_demolition`, `policy` (putting a policy in force or repealing it, docs/POLITICS.md "Policies"; parking charges are decided as `fees` and property tax by district as `tax_rate`), `bankruptcy` (declaring the insolvent municipality
bankrupt, issue #306: left out, the mayor's body votes on a motion from
outside the mayor's side, and the mayor's own needs nothing more),
`environmental_permit` (opening a quarry, clay pit, mine, oil and gas field
or geothermal wells, issue #136, see [GEOLOGY.md](GEOLOGY.md#environmental-permits);
always contested), `agreement` (an agreement with a neighbouring
municipality or the region, issue #336, tiered by what it is worth over its
term; see "Agreements with the neighbours and the region" in
[POLITICS.md](POLITICS.md)), and
`office_appointment` and `office_dismissal`
for offices of the hierarchy marked `appointment_vote` or
`dismissal_vote` (see [GOVERNANCE.md](GOVERNANCE.md)). A kind the ruleset leaves out is the mayor's alone.
Mods may add new kinds.

#### Contested projects

`contested_projects` lists what needs the consent of those affected
(issue #315). Building one of them puts a `contested_project` decision to
the approvers above (public consultation, a vote or a local referendum,
then perhaps a court challenge, see [POLITICS.md](POLITICS.md)); nothing is
built or paid until it is enacted, and then it is built from the player's
command as it was asked. The scenario editor, the state's own work and god
mode skip it.

```lua
contested_projects = {
  "service:garbage.landfill",    -- a public service type (services/*.lua)
  "utility:power.coal",          -- a utility facility type (UtilityCatalog)
  "utility:power.gas_*",         -- a trailing * matches every name it starts
}
```

Names are `service:<service type id>` (a public service building) or
`utility:<facility type id>` (a plant, works or other utility facility);
mods may add families of their own through `ContestedProjects` in C#.
Left out, the game's list applies: the landfill, coal, nuclear and
waste-to-energy power stations and large sewage works. `{}` makes nothing
contested. Dams decide it themselves (a large dam, or one drowning homes
or much farmland, see [design/DAMS.md](design/DAMS.md)), and quarries and
mines need an `environmental_permit` instead.

#### State transfers and the national government

`government_sets_transfers = true` (issue #1794) lets the national
government's economic line move the state's yearly transfers
(the economy's fiscal profile) by up to 9 % either way: a government of the left pays
more, one of the right less. It is one government for the player's town,
its neighbours and the region, and a new one's figure counts from its first
budget year, the January after it takes office. Left out, or `false`, the
transfers are the plain formula, as where a law fixes them (Portugal's and
France's rules). The default rules have it on.

#### Referendum turnout

`referendum_min_turnout = 0.5` (issue #1796) makes a local referendum's yes
count only when at least that share of the electors voted (0 to 1). Left out,
there is no minimum, and more yes than no is enough. No shipped ruleset
sets it.

#### Proposals that were turned down

`proposals` says how long a proposal waits before the same one may be put
forward again by the same side (issue #1789): after an elected body, the
mayor, the state or the region turned it down or a court annulled it, and
after a local referendum said no. See "A proposal that was turned down" in
[POLITICS.md](POLITICS.md).

```lua
proposals = {
  retry_months = 6,              -- 0 to 60 (default 6; 0: at once)
  referendum_retry_months = 12,  -- 0 to 60 (default 12)
}
```

#### Public works

The `works` tiers apply to what the municipality builds and pays for
(issue #323): a public service building (`PlaceServiceBuildingCommand`) or
a utility facility (`PlaceUtilityFacilityCommand`), by what the city pays
for it (its share of a shared service; nothing for a concession's or the
state's work). Within the mayor's own tier it is built at once and leaves no
proposal behind; above it the player's command becomes a `works` proposal
and is built, and paid, from its approved copy once enacted. A contested
project goes through `contested_project` instead, never both. The scenario
editor and god mode skip it. Roads, transit and the other networks are not
put to a vote yet (a drawn road's cost is only known once it is built).

### Taxes

```lua
taxes = {
  { id = "imi_urban", name = "IMI, urban property", base = "assessed_value",
    default_rate = 0.003, min_rate = 0.003, max_rate = 0.0045 },
  { id = "iva", name = "IVA", base = "sale_price", period = "transaction",
    set_by = "state", default_rate = 0.23, municipal_share = 0 },
}
```

- `set_by`: `municipality` (the default: the player sets the rate inside
  `min_rate` and `max_rate`) or `state` (`default_rate`, which the mayor
  cannot change; only god mode's state does, with `state.taxes`, inside
  `min_rate` and `max_rate`, by default 0 and 1; issue #329).
- `municipal_share`: the share of the revenue that reaches the municipal
  budget (1 for local taxes, 0 for state taxes unless given).
- `base`: what the rate applies to, for the economy: `assessed_value`,
  `taxable_income`, `taxable_profit`, `sale_price`,
  `income_tax_collected`, `room_price` (the tourist tax on hotel rooms,
  paid by the guests each night), ... A `sale_price` tax whose id has
  `transfer` or `mutation` in it, or Portugal's `imt`, is the property
  transfer tax: the buyer of a home pays it on the price (issue #275), and
  the hook's `details` say `use = "own_home"` and `own_home = true` for a
  home bought to live in, and `use = "home"` for one bought to let.
- `rented_home_payer`: who bears an `assessed_value` tax on a rented home
  (issue #1781): `owner` (the default, from the building owner's account),
  `shared` (half the owner, half the household living in it) or `resident`
  (all of it from the household, as France's TEOM). A household that owns
  its home always pays its tax, and an empty home's owner too. An error on
  a tax with another base.
- `period`: `year` (default), `month` or `transaction`. A description of the
  real tax only: nothing reads it yet (issue #1796), and the base decides
  when a tax is collected.

Without a hook, the tax owed is `base * rate`. A `tax_due` hook can add
brackets, allowances and deductions. It gets the tax id, the base in
euros, the rate as a fraction and a `details` table of what the game knows
about the case (for example `use = "own_home"`, `dependents = 2`,
`own_home = true`), and returns euros:

```lua
tax_due = function(tax_id, base, rate, details)
  if tax_id == "imi_urban" and details.own_home and (details.dependents or 0) > 0 then
    return base * rate - 70
  end
  return base * rate
end,
```

Negative results count as 0.

For the property tax on a home the hook gets the whole year's assessed
value, `use = "own_home"` or `"home"` (let or empty), `own_home` and
`dependents` (children, and students up to 25, without a wage; 0 for a
home that is not its owner's), so an allowance a year is written once; the
game charges a twelfth of the result each month.

### Debt

`debt = { revenue_multiple = 1.5, years = 3 }`: total debt may reach 1.5
times the average yearly revenue of the last three years. Leave it out
for no legal limit. A country with no ceiling but a prudential rule can
translate it: France watches debt against 12 years of gross savings, which
`core.rules-france` writes as `revenue_multiple = 1.8`.

Fees, transfers from higher government, grants, bank terms, the minimum
wage and starting money are not in the ruleset: a package lists them as a
fiscal profile for the ruleset (`fiscal = ["economy/fiscal.lua"]` in its
manifest; format in `core.economy/economy/fiscal.lua`, a French example in
`core.rules-france/economy/fiscal.lua`).

### Land-use plan zones

```lua
land_use_classes = {
  { id = "habitacional", name = "Espaço habitacional", group = "residential",
    max_height_m = 16, max_floor_area_ratio = 1.6, max_pollution_class = 0,
    other_use_share = 0.2, front_setback_m = 3, parking_per_100m2 = 1 },
}
```

Groups: `residential`, `commercial`, `industrial`, `mixed`,
`agricultural`, `natural`, `protected`. Zones are not exclusive:
`other_use_share` is the floor area that may go to other uses (shops under
flats). `max_pollution_class` runs from 0 (none) to 3 (heavy industry).

That short form is enough; zoning and the building generator also read a
full form (any key may be left out, and wins over the short one):

```lua
{ id = "residential_low", name = "Houses", group = "residential",
  icon = "house", colour = "#9be07a",                  -- toolbar pictogram (glyph name), map colour
  plan = { "residential" },                            -- land-use plan classes it may be painted on
  max_height_m = 10, max_floor_area_ratio = 0.6,
  max_site_coverage = 0.4,                             -- share of the plot the building covers
  setbacks_m = { front = 5, side = 3, rear = 6 },
  plot_m = { min_frontage = 12, max_frontage = 20, min_depth = 25, max_depth = 40 },
  main_use = "housing",
  uses = { housing = { min = 0.85, max = 1 }, shops = 0.15, offices = 0.1 },  -- a number is a maximum
  parking = { per_home = 1.5, per_100m2_shops = 2, per_100m2_offices = 1.5 } },
```

Plan classes: `residential`, `commercial`, `industrial_light`,
`industrial_heavy`, `agricultural`, `natural`, `protected`, `park`,
`transport`; without `plan` a zone sits on its group's classes. Uses:
`housing`, `shops`, `offices`, `industry`, `farming`; the minimums must fit
in 100 % and the maximums must reach it. Parking keys: `per_home`,
`per_100m2_housing`, `per_100m2_shops`, `per_100m2_offices`,
`per_100m2_industry`. How long building takes is ruleset-wide:
`construction = { base_days = 120, days_per_basement_level = 25,
days_per_floor = 30, days_per_100m2 = 1 }`. Demolition has its own rates in
the same table: `demolition_base_days = 7, demolition_days_per_floor = 4,
demolition_days_per_basement_level = 6, demolition_days_per_100m2 = 0.3`
(a house two to three weeks, a six-storey block about two months, a tower
half a year). Building permits (issue #323) come before the works:

```lua
building_permits = {
  days = { { up_to_m2 = 300, days = 120 }, { up_to_m2 = 2200, days = 150 }, { days = 200 } },  -- or days = 60 for all
  fee_per_m2 = 8, min_fee = 150,                                  -- euros, per m² of floor, basements included
},
```

A private building site waits the permit's days for its gross floor area
(the first band whose `up_to_m2` it does not pass; the last band has none)
before work starts, and the application pays the municipality the fee
(budget line `fee:building_permits`, current revenue). Without the table
there is no permit step and no fee, and `base_days` should include the
licensing. See
[design/LAND.md](design/LAND.md) for how the game uses them.

The default ruleset's high-rise zones (#962) come last in its list, so old
saves keep their zone numbers:

| Zone | Group | Height | Floor area ratio | Coverage | Plot (m) | Uses |
|---|---|---|---|---|---|---|
| `residential_tower` (Residential towers) | residential | 200 m | 10 | 0.5 | 40–80 × 40–80 | housing 70–100 %, shops 30 %, offices 20 % |
| `business_district` (Business district) | commercial | 350 m | 15 | 0.7 | 40–90 × 40–90 | offices first; shops up to 100 %, housing 50 % |

A tower grows only where a model's height and floor area fit the zone, so the
other zones' caps (60 m for high-density housing, 25 m for commercial) stay. A tower names the existing
zone groups in its `zones`: `residential` for towers of homes (residential towers), `commercial` for office and
mixed towers (the business district; `mixed` as well only if it should also grow in mixed zones).
The zone itself is the ruleset's, and an asset never names it.

#### The North American ruleset

`core.rules-north-america/north-america` (issue #965) is the rules of the
United States and Canada. The US kit and the Canada kit both name it (see
"Region kits" in [MODDING.md](MODDING.md)). Its zones follow Euclidean
zoning, after the Standard State Zoning Enabling Act (1926) and Euclid v.
Ambler (1926): each zone allows one use, with few others mixed in.

| Zone | Group | Height | Floor area ratio | Front setback | Notes |
| --- | --- | --- | --- | --- | --- |
| `na_single_family` | residential | 11 m | 0.5 | 6 m | detached houses on wide lots, two parking places a home |
| `na_townhouse` | residential | 16 m | 1.4 | 3 m | row houses, no side gaps |
| `na_garden_apartments` | residential | 15 m | 1.0 | 6 m | low blocks set in lawns and car parks |
| `na_apartments` | residential | 45 m | 3.5 | 3 m | mid-rise flats |
| `residential_tower` | residential | 200 m | 12 | 3 m | residential towers, 0.4 parking places a flat |
| `na_main_street` | mixed | 25 m | 3.0 | 0 m | shops below flats on the street line |
| `na_highway_commercial` | commercial | 15 m | 0.5 | 12 m | the strip: shops behind a car park, four places per 100 m² |
| `na_general_commercial` | commercial | 30 m | 2.0 | 3 m | shops and offices |
| `business_district` | commercial | 350 m | 15 | 0 m | downtown office towers, 0.2 parking places per 100 m² of offices |
| `na_light_industry` | industrial | 20 m | 1.0 | 10 m | pollution class 1 |
| `na_heavy_industry` | industrial | 50 m | 0.8 | 15 m | pollution class 3 |

Agricultural, natural and protected land are the default ruleset's. The
tower zones keep the ids `residential_tower` and `business_district`, so
the high-rise buildings of a region pack grow in them.

Commuter, main and high-speed lines are standard gauge and may be wired at
25 kV 60 Hz, 12.5 kV 60 Hz or 12 kV 25 Hz, as on the north-east corridor.
Their wires hang from the `us-bridge` masts (`catenary = "us-bridge"`, see
"Railways"). Money shows as US dollars (`price_scale = 1.1`); the Canada
kit shows Canadian dollars instead. Everything else (elections, taxes,
debt, services, the road code) is the default ruleset's, copied in. A
ruleset that leaves a table out does not inherit it from the default. The
ruleset names no governance, so the game's generic one applies.

Its `country` is `"US"`. A Canadian map gets the same rules through the
Canada kit's `ruleset` key.

### Services and networks

```lua
services = {
  health = "state",
  police = { owner = "state", municipal_option = true },   -- the town may add its own
  ["education.primary"] = { owner = "shared", municipal_cost_share = 0.4 },
},
networks = {
  power = { transmission = "state", high = "state", medium = "state", low = "municipality" },
  rail = { heavy = "state", metro = "state", tram = "municipality" },
},
```

Owners: `municipality`, `intermunicipal` (an association of municipalities
or a metropolitan authority), `state`, `shared`, `private`. The player
builds a service when the owner is the municipality, shared or
intermunicipal, or when `municipal_option` is true, and every state or
private service in god mode (permission `state.services`; the others need
`services.build` and `services.level`; a public service category takes
the owner of the entry with its id, see "Services by who runs them" in
[GOVERNANCE.md](GOVERNANCE.md)). Services and network
parts the ruleset leaves out are the municipality's. The service ids the
game uses: `police`, `fire`, `health` (clinics), `hospitals` (hospitals and their ambulances), `education.primary`,
`education.secondary`, `education.higher` (in Lua, a key with a dot is written `["education.primary"]`), `garbage`, `parks`,
`deathcare`, `civil_protection`, `social_housing`, `post`, `courts`,
`prisons` (`social_housing`'s owner and `municipal_cost_share` decide whether the player takes buildings into social housing and the city's share of its costs; see "Social housing" in [PEOPLE.md](PEOPLE.md)). Network parts: `power` (`generation`, `transmission`, `high`,
`medium`, `low`), `gas` (`transmission`: city gate stations and high-pressure pipelines,
`distribution`: mains in the streets), `telecom` (`backbone`: fibre and telephone exchanges and cable television headends, which the municipality requests and, where the backbone is `"state"` or `"private"`, the state places itself in god mode under `state.telecom`, issue #1413, `access`: fibre,
telephone and cable television cables, `radio`: television transmitters and mobile masts, which the player asks for wherever its owner is), `heating` (`production`: district heating plants, which the municipality may build whoever
owns the rest, `distribution`: its pipes), `water` (`sources`, `bulk`, `distribution`), `sewage` (`treatment`:
works and interceptors, `collection`: street sewers and lift stations, `storm`: storm drains,
outfalls and retention basins), `waste`, `rail` (`heavy`, `commuter`, `high_speed`, `metro`, `light_rail`, `tram`),
`transit` (`authority`, `integrated_fares`, `bus`: the buses, their depots and
stops), `parking` (`off_street`: public car parks; `street`: kerbside
parking). The player builds car parks when `parking.off_street` is the
municipality's, bus depots and stops when `transit.bus` is, and tram depots
when `rail.tram` is.

#### Rivers below dams

```lua
rivers = {
  minimum_flow = 0.1,        -- share of the river's mean flow a dam must let through (never more than comes in)
  minimum_flow_fine = 0.05,  -- euros for each cubic metre the river below went without, charged monthly
},
```

The minimum (ecological) flow below dams (issue #395, see "The reservoir
as a water account" in [design/DAMS.md](design/DAMS.md)). Fines fall on the
municipality's dams, not those the state keeps. Both keys are optional; the
values above are the game's defaults.

#### Regional utility networks

```lua
regional_networks = {
  cost_share = 0.25,  -- the municipality's share of the upkeep and running of regional bodies' lines and works
},
```

Where the `networks` table gives a layer to an `intermunicipal` body, its
lines and works cost the municipality this share of their upkeep, staff,
energy and fuel (issue #578, `UtilityRules.RegionalCostShareBp`,
`UtilityCosts.Month`). Left out: 0, the regional body recovering its costs
through what it sells (bulk water is bought by the unit at the connection).

#### Utility concessions

```lua
concessions = {
  term_years = 25,         -- how long a contract runs
  rent = 0.05,             -- share of what the concessionaire bills its customers, paid to the city each month
  service_target = 0.95,   -- least share of its connected customers it must keep served
  penalty = 0.10,          -- a month below the target: this share of that month's billing
  compensation = 0.10,     -- taking the layer back early: this share of a month's billing for each month left
  default_months = 6,      -- months in a row below the target that put it in default (0: never)
  renew = true,            -- the mayor may renew it for another term at the end (never when in default); unrenewed, it lapses and the layer returns to the city
  project_term_years = 15, -- a project concession: the concessionaire builds one facility and is paid back over this term (bidders offer shorter and longer terms around it)
  project_margin = 0.40,   -- what a project costs the city over its term on top of the building price (financing, upkeep, staff, margin); each bid's varies around it
},
```

The terms of a contract handing a municipal utility layer to a
concessionaire (`utility operator <layer> concession`, issue #243), or one
facility of it as a project (M13 decision 6). A
contract keeps the terms it was signed under for its whole term. All keys
are optional; the values above are the game's defaults. Who must agree is
the approval of the kind `concession` ("Local government" above): it is
asked for handing over a whole network, for a facility a concessionaire
builds (tiered by all its fees together), for buying either back early
(tiered by the price, also when a conceded facility is removed) and for
renewing a contract; letting one lapse needs no approval. God mode and the
scenario editor ask nobody (issue #1792). See "Concession
contracts" in [design/NETWORKS.md](design/NETWORKS.md).

### Car parks, depots and stops

```lua
transport_facilities = {
  surface_parking = { cost_per_space = 2500, upkeep_per_space = 100 },
  parking_garage = { cost_per_space = 20000, upkeep_per_space = 400 },
  underground_parking = { cost_per_space = 30000, deeper_level_premium = 0.15, upkeep_per_space = 600 },
  bus_depot = { cost_per_bay = 200000, upkeep_per_bay = 6000 },
  tram_depot = { cost_per_bay = 1500000, upkeep_per_bay = 25000 },
  bus_garage = { cost_per_bay = 100000, upkeep_per_bay = 4000 },          -- ten bays (#884)
  tram_depot_small = { cost_per_bay = 400000, upkeep_per_bay = 12000 },  -- four trams
  bus_stop = { cost = 2000, upkeep = 150 },
  bus_shelter = { cost = 12000, upkeep = 600 },
  parking_fee_per_hour = 1.00,          -- municipal car parks
  street_parking_fee_per_hour = 0,      -- the kerbs
  charging_fee_per_kwh = 0.35,          -- municipal kerb chargers, AC (7.4 and 22 kW)
  fast_charging_fee_per_kwh = 0.55,     -- DC (50 and 150 kW)
  ev_share = 0.10,                      -- private cars that are electric
  home_charger_share = 0.60,            -- electric cars with a wallbox at home
  work_charger_share = 0.25,            -- ... and a charger at work
},
```

Building costs are in euros (`cost_per_space` for each bay on a level,
`cost_per_bay` for each bus or tram a depot holds, `cost` for the whole thing);
`upkeep*` are euros a year, paid monthly. An underground car park pays
`cost_per_space` for every bay of every level, each level below the first
`deeper_level_premium` dearer than the one above (0.15: the second level costs
115 %, the third 130 %). Every entry and key is optional: what is left out
keeps the game's defaults, which are the ones above. A resident's car parked in a
municipal car park, or on a kerb where `street_parking_fee_per_hour` is set,
pays into the municipal budget (`fee:parking`) once, as it parks: the charge for the
hours its driver plans to stay (8.5 for work, 7 for school, 1 for shopping, 2 for
leisure, a quarter for an escort), for every trip it stands for, the same at every
pace of the calendar (#1785). A car kept at home in a municipal car park pays 12
hours once a calendar day; on a kerb it pays its district's permit, if there is one,
and nothing otherwise. A car park of another owner keeps its charge,
a building's own bays are free, and who parks and rides pays that instead.
An electric car that charges at a kerb charger pays for the energy it took, not the
time, at `charging_fee_per_kwh` on AC or `fast_charging_fee_per_kwh` on DC, into
`fee:charging`; residents' own electric cars do not use kerb chargers yet
(docs/ROADS.md, "Electric cars"). `ev_share` is the share of private cars that are electric;
`home_charger_share` and `work_charger_share` say how many of them charge at
home or at work, so need the kerb chargers less (docs/ROADS.md, "Electric cars").

### Roads: costs and owners

Who owns each kind of road comes from the `owner` of the road classes in
`traffic.road_classes` (the first class naming a `game_class` wins; kinds no
class names keep the default: `trunk` and `motorway` the state's, the rest
the municipality's). Only the owner builds, rebuilds and removes them, and
pays: the player is the municipality, and the state only in god mode.

What roads cost is the `road_costs` table, in euros (see docs/ROADS.md for
what each price covers):

```lua
road_costs = {
  -- Per road class (local, collector, arterial, rural, footway, trunk, motorway):
  -- structure under strips that carry vehicles per m², and wear on surface upkeep.
  classes = {
    { class = "local", structure = 60, wear = 1.0 },
    { class = "motorway", structure = 110, wear = 2.0 },
  },
  footway_structure = 25,              -- under pavements, verges, medians, per m²
  surfaces = { asphalt = { cost = 45, upkeep = 1.2 }, setts = { cost = 120, upkeep = 1.0 } },   -- per m², upkeep a year
  planting = 150,                      -- street trees, per m² of planted strip
  noise_walls = 350,                   -- noise walls, per m² of wall face
  lines = { water = 450, gas = 250, fibre = 80, telephone = 60, cable_tv = 60, low_voltage = 150, medium_voltage = 300, sewer = 900, storm = 800, heating = 1800 },   -- per metre
  tram_track = 1500, tram_wire = 600,  -- per metre of track
  trolleybus_wire = 400,               -- per metre and direction
  chargers = { ac7 = 3000, ac22 = 6000, dc50 = 35000, dc150 = 90000 },   -- per charge point
  upkeep = { trees = 0.04, utilities = 0.01, track = 0.03, wires = 0.03, chargers = 0.08, noise_walls = 0.01 },   -- of the price, a year
  bulk_supply = { electricity = 0.10, water = 0.60, gas = 0.04 },   -- bought through outside connections: a kWh, a m³, a kWh
  tariffs = { electricity = 0.20, electricity_standing = 6.0, water = 1.50, sewage = 1.20, gas = 0.08, heating = 0.10 },   -- what customers pay: a kWh, a month per connection, a m³, a m³ of water, a kWh, a kWh
  energy = { electricity = 0.14, rail_diesel = 1.10, road_diesel = 1.40 },   -- what operators pay (#1373): traction electricity a kWh, diesel a litre on rails and on roads
  demolition = { refund_days = 1, refund = 1.0, later_refund = 0, cost = 0.05 },
  rework = 0.15,                       -- rebuilding with new lanes re-lays this share of the paving
  woodland = { replanting_per_ha = 3000, wellbeing = 4 },   -- the state's permit to clear natural woodland: the fee a hectare, and the most quality-of-life points lost nearby
},
```

Every entry is optional and defaults to the values above (surfaces not
listed: concrete 70/0.8, calçada 90/2.5, gravel 12/1.5, dirt 4/1.0, pavers
60/1.0, grass 8/0.6; classes: collector 70/1.2, arterial 80/1.4, rural
50/1.0, footway 25/0.5, trunk 85/1.6). Within `refund_days` of building a road
gives back `refund` of its price when removed; later it gives back
`later_refund` and removal costs `cost`. `woodland` is what clearing natural
woodland costs: `replanting_per_ha` euros for each hectare (the city pays it
when the state grants the permit) and, while the cleared woods regrow, up to
`wellbeing` points of quality of life lost by households living near them
(0: none). `energy` (#1373) is what operators pay for the energy their
vehicles, stations and depots use: one traction electricity price a kWh for
batteries, overhead wires and third rails (vehicles, funiculars and
monorails alike; the utility trade's `bulk_supply` and `tariffs` stay their
own, what a city pays to import power and what customers pay for it) and
diesel a litre, cheaper on rails (excise-exempt) than on roads. Defaults:
€0.14 a kWh (Germany's railways paid 12.8 cents in 2024, the European
average above 14: Bundesnetzagentur, CER), €1.10 and €1.40 a litre; other
regions write their own. `tariffs` are the utility bills
households and firms pay each month for what they used (see ECONOMY.md,
"Utility bills"); the city is paid for the networks it runs itself or
through an intermunicipal company. Portugal: the regulated low-voltage
tariff with 10 euros a month of contracted power, typical municipal water
and sanitation tariffs, the regulated gas tariff.

### Public transport

```lua
transit = {
  fares = {
    kind = "flat",              -- flat, distance or free
    single = 1.80,              -- a single ticket (the base of a distance fare)
    per_km = 0,                 -- distance fares: per kilometre ridden
    max_single = 0,             -- cap on a single (0: none)
    integrated = true,          -- one ticket covers changes within transfer_minutes
    transfer_minutes = 60,
    monthly_pass = 40.00,       -- 0: no pass
    child_max_age = 12, senior_min_age = 65,
    child_discount = 1.0, student_discount = 0.25, senior_discount = 0.5,
    park_and_ride = 0,          -- a park-and-ride ticket: parking and the rides there and back (0: none); a new game's price, set later in the fares panel (TRANSIT.md)
  },
  mode_choice = {
    value_of_time = 10.00,      -- euros an hour
    car_cost_per_km = 0.12,
    car_park_minutes = 5,
    walk_bias = 0, bike_bias = -15, car_bias = 0, transit_bias = -5,   -- minutes
    taxi_bias = -5, shared_bias = -10,   -- minutes
    ride_hail_bias = -4, car_share_bias = -8,   -- minutes (issues #422 to #424)
    own_bike_share = 0.5,       -- share of households with bicycles (everyone aged 8 to 80 in them has one)
  },
  taxis = {
    licences_per_1000 = 1.3,    -- residents
    min_licences = 2, max_licences = 0,   -- 0: no cap
    flag_fall = 3.25, per_km = 0.50, per_hour = 15.00,   -- euros
    max_wait_minutes = 15, max_pickup_km = 4,
  },
  car_shuttles = {              -- issue #1197: trains that carry road vehicles; each terminal's booths and lanes are its building's
    check_in_seconds = 30,      -- a vehicle at a booth
    drive_on_seconds = 8, drive_off_seconds = 5,   -- a lane's vehicle a move
    boarding_closes_seconds = 120,   -- before the train leaves its terminus
    car_fare = 30, coach_fare = 150, lorry_fare = 120,   -- euros a vehicle, people included
  },
  bike_share = {
    operator = "municipal",     -- or "concession" / "authority": private, the city neither earns nor pays
    bike_unlock = 0, bike_per_minute = 0.10,          -- euros
    scooter_unlock = 0.50, scooter_per_minute = 0.15,
    scooter_max_km = 5, max_walk_m = 400,
    target_fill = 0.6, scooters_per_station = 4,
    rebalance_minutes = 60, van_capacity = 20, stations_per_van = 10,
    rebalance_per_vehicle = 1.50, vehicle_per_day = 1.50,
  },
  on_demand = {                 -- issues #422 to #424; the policies of the same names change them in play
    autonomous = "safety_operator",   -- "banned", "safety_operator" or "driverless": self-driving vehicles
    ride_hail_cap_per_1000 = -0.1,    -- ride-hailing cars per 1 000 residents; negative: no cap, 0: banned
    levy = 0,                   -- euros a ride-hailing or robotaxi trip, to the municipality
    car_share_licence = 200,    -- euros a shared car a year, to the municipality
    residents_per_km2 = 4000,   -- the area the cars serve, for waits and walks
    safety_operator_per_hour = 20.00,
    car_share_forgo = 0.2,      -- households near shared cars that keep one car fewer
    private_autonomous_from = 2035, private_autonomous_per_year = 0.03, private_autonomous_max = 0.6,
    autonomous_park_factor = 0.3,     -- parking time left with a self-driving car
    min_driver_hour = 0,        -- euros a ride-hailing driver earns at least an online hour; 0: no rule
  },
  helicopters = {               -- issue #425: flight paths over the dense town
    dense_floor_area_ratio = 1.0,     -- a 200 m cell is dense built-up from this floor area to ground
    min_clearance_m = 300,      -- least height over the tallest building of a dense area
    no_corridor = "refuse",     -- or "fly_high": where no corridor (water, main roads) goes round it (refuse by default, #1418)
    max_detour = 1.6,           -- longest a corridor's way may be, against the straight line
    climb_rate = 5,             -- m/s, for the longer climb of flying high
  },
  operators = {
    municipal = { name = "Municipal transport company", kind = "municipal" },
    concession = { name = "Concessionaire", kind = "concession", contract = "gross_cost", price_per_km = 3.20,
      service_margin = 0.3334 },  -- #1412: how far from the town's contract its own company may run a line
  },
  default_operator = { bus = "municipal" },
  max_wait_minutes = 30,
  way_back_stop_m = 100,        -- #1321: how far along the street the stop on the other side may be to serve a line's way back; 0: none is looked for
  own_side_detour_seconds = 120, -- #1321: what a bus or tram may lose going round to the side its stop is on
  track_access_per_km = 3.00,   -- #1411: what every operator's company pays per train-km on the main lines
},
```

Fares are the same for every mode; a commuter pays a 44th of the monthly
pass a trip when that is cheaper than singles. Discounts are fractions off
the price (1.0 is free). `mode_choice` sets how people choose between walking,
cycling, driving and public transport: the biases are minutes a person would
travel longer to use the mode (a cycling country might set `bike_bias = 5`).
Operators are `municipal` (the municipality keeps the fares and pays every
cost), `concession` (a private company paid `price_per_km` a bus-km: on a
`gross_cost` contract the municipality keeps the fares, on `net_cost` the
operator does) or `authority` (a regional or state operator: the municipality
neither pays nor earns). `default_operator` names the operator new lines of a
mode get (`bus`, `trolleybus`, `coach`, `tram`, `light_rail`, `metro`,
`commuter_rail`, `heavy_rail`, `high_speed_rail`, `ferry`, `cable_car`).
`service_margin` (issue #1412) is how far a concession's company, while a
player runs it, may move a line from the town's contract: the share each
headway may be shorter or longer, and the share of the vehicles it may take
off (0 to 1; 0 holds it to the contract; 0.3334, a third, by default).
`track_access_per_km` is what a company (an organisation of the governance
file) pays the railway's infrastructure manager for each train-km its
commuter, intercity and high-speed trains run; it is booked in the company's
own accounts, and for the town's own company it is also paid on the town's
budget with the lines' running costs (`transit:operations`). Without
governance organisations nobody pays it ([ECONOMY.md](ECONOMY.md#company-accounts)).
People give up waiting after `max_wait_minutes`. `taxis` sets the taxi
licences the municipality issues for its population and the meter (flag
fall, per km, per hour of slow or standing time); people wait for one at most
its own `max_wait_minutes`, and a taxi comes from at most `max_pickup_km`
away (see "Taxis" in [TRANSIT.md](TRANSIT.md)). `bike_share` sets who runs
the shared bikes and e-scooters, their fares (unlock plus each started
minute), how the stations are stocked and how often vans rebalance them; and
`mode_choice.own_bike_share` how many households own bikes (everyone aged 8 to 80 in them has one, issue #177; see
"Bike and scooter sharing" in [TRANSIT.md](TRANSIT.md)). `on_demand` sets
the defaults for ride-hailing, robotaxis, car sharing and self-driving cars
before any policy (see "On-demand mobility" in [TRANSIT.md](TRANSIT.md));
the services themselves are content (core.transport's `mobility.toml`).
`car_shuttles` sets the car shuttles' check-in, how fast vehicles drive on
and off, when boarding closes and the fares (issue #1197; see "Car shuttles"
in [TRANSIT.md](TRANSIT.md)).
`helicopters` sets where passenger helicopter lines may fly over the town:
what is dense built-up, the height over it, and whether a line with no
corridor round it is refused or flies higher at a cost (see "Passenger
helicopters" in [TRANSIT.md](TRANSIT.md)). Every entry is optional; what
is left out keeps the defaults above. See [TRANSIT.md](TRANSIT.md).

### Telecommunications

The `telecom` table says when each telecommunications technology comes
into service and, with `<key>_until`, when it is switched off, as calendar
years. Lines, exchanges and masts can be built only while their technology
is in service, and what buildings get follows the game date (see
docs/design/NETWORKS.md). A technology left out keeps the game's European
default; an unknown key is an error.

```lua
telecom = {
  telephone = 1882, dial_up = 1995, adsl = 2001, adsl2 = 2005, vdsl = 2008, fibre = 2009, iptv = 2008,
  analog_tv = 1957, analog_tv_until = 2012, dvb_t = 2009,
  gsm = 1992, umts = 2004, lte = 2012, nr = 2021,
  umts_until = 2024,      -- switch 3G off (default 2025); 0 keeps it on
}
```

Defaults: `telephone` 1880, `dial_up` 1991, `adsl` 1999, `adsl2` 2004,
`vdsl` 2008, `fibre` 2007, `analog_tv` 1936 until 2012, `dvb_t` 2009,
`iptv` 2006, `gsm` 1991 until 2030, `umts` 2001 until 2025, `lte` 2009, `nr` 2019, `cable_tv`
1980, `docsis` 1998, `satellite_tv` 1989, `satellite_broadband` 2011 and
`leo_broadband` 2021.

### A private telecom operator

The `telecom_operator` table (issue #1412) says what a private telecom
operator's customers are used to paying and what serving them costs, a
month, in whole money units (see "A private telecom operator" in
[design/NETWORKS.md](design/NETWORKS.md)). It changes nothing unless the
governance file has a company that owns `telecom_operator:<id>`
([GOVERNANCE.md](GOVERNANCE.md#organisations)) and that company has built
something. Every key is optional; an unknown key is an error.

```lua
telecom_operator = {
  fibre_price = 30,            -- customary price of a fibre line; what the operator charges until it sets its own
  mobile_price = 12,           -- and of one mobile phone
  max_price = 3,               -- the most it may charge, times the customary price (at least 1)
  fibre_take_up = 0.6,         -- share of the premises its cables light that subscribe at the customary price
  mobile_take_up = 0.9,        -- share of the phones its masts serve best that do
  price_sensitivity = 0.8,     -- share of those subscribers lost at twice the customary price
  phones_per_home = 2,         -- once everyone carries a mobile phone
  mobile_speed = 0.1,          -- share of the year's expected home speed that satisfies a phone
  slow_take_up = 0.4,          -- share of the mobile take-up kept where a cell gives no speed
  backbone_per_line = 4,       -- what the backbone's owner charges for each fibre line
  backbone_per_mobile = 1,     -- and for each phone
  staff_per_subscriber = 3,    -- shops, customer service and billing
}
```

The values shown are the defaults, and the generic ruleset's. They are
round figures for a town of today, not any country's statistics.

### Rooftop solar

The `rooftop_solar` table (issue #36) says from which year households put
panels on their roofs, and the state's subsidy for medium- and low-income
households: a share of the install cost, optionally only between two years
(inclusive). The city's own subsidy is a policy the player sets in the game
(see "Rooftop solar for households" in docs/design/NETWORKS.md). Every key
is optional; an unknown key is an error.

```lua
rooftop_solar = {
  from = 2000,                 -- first year (default 2000)
  state_subsidy = 0.5,         -- the state pays half the cost (default 0: none)
  state_subsidy_from = 2020,   -- from this year (default 0: always)
  state_subsidy_until = 2023,  -- until this year (default 0: no end)
}
```

The Portuguese ruleset gives Programa de Apoio a Edifícios Mais Sustentáveis
(2020 to 2023) as half the cost.

### Railways

```lua
rail = {
  gauges = { metre = 1000, cape = 1067, standard = 1435, russian = 1520, iberian = 1668, ["600mm"] = 600, ["762mm"] = 762 },   -- every gauge by name (mm), for ids and the console
  offered_gauges = { "600mm", "762mm", "metre", "cape", "standard", "iberian" },   -- what kinds with no other_gauges are offered; left out, every one in gauges
  dual_gauge = { "iberian+standard" },             -- gauges that can share a track (a third rail)
  gauge_families = { "russian+finnish", "standard+1432+1445" },   -- gauges whose trains run on each other's track (#1151)
  loading_gauges = { russian = { width = 3.75, height = 5.3 } },  -- metres: the widest and tallest body on a family's lines
                                 -- body_height: the tallest train with its pantograph down, where height counts a raised one (#1763)
  regions = {                    -- where railways are built to another gauge (#1151)
    indian = {
      countries = { "IN", "AR" },                  -- ISO 3166 codes, each in one region only
      heavy = "indian", commuter = "indian",       -- each kind named is built to this gauge there
      offered = { "standard" },                    -- ... and also offered in these, besides the gauge it had
      dual_gauge = { "indian+standard" },          -- pairs offered there besides dual_gauge's
    },
  },
  dual_gauge_premium = 1.5,      -- dual-gauge track costs 150 % more to build and keep
  dual_gauge_max_speed = 160,    -- km/h
  third_rail_max_speed = 160,    -- km/h; kinds faster than this get no third-rail presets
  narrow_gauge_max_speed = 100,  -- km/h, track narrower than standard gauge
  narrow_gauge_min_radius = 60,  -- metres: narrow gauge may curve tighter than the kind's min_radius
  heavy = {
    gauge = "iberian",           -- a gauge name or millimetres: the kind's own gauge
    other_gauges = { "standard", "metre" },   -- other gauges offered; left out, the default (every one in gauges, and for light_rail the tram gauges: 900, 950, 1000, 1067, 1445, 1450, 1458, 1495, 1520, 1524, 1581, 1588 and 1668 mm, #1260, #1276, #1277)
    overhead = { "25kV 50Hz", "3kV DC" },   -- systems offered as presets, the kind's own first
    third_rail = { "750V DC" },
    design_speed = 160,          -- km/h
    track_spacing = 4.0, cess = 1.75, mast_width = 0.6, interspace = 1.5,   -- metres
    max_grade = 0.0125, min_radius = 190,
    max_cant = 160, max_cant_deficiency = 130,   -- mm: R = 11.8 V^2 / (cant + deficiency)
    clearance = 4.8, overhead_clearance = 6.0, contact_wire = 5.5,   -- metres above the rails
    cost_per_track_metre = 3000, overhead_per_track_metre = 700, third_rail_per_track_metre = 500,
    upkeep_per_track_km = 35000, electrified_upkeep_premium = 0.2,
  },
}
```

Kinds: `light_rail`, `metro`, `commuter`, `heavy`, `high_speed`, `rack`,
`maglev` and `vacuum_tube` (trams are road lanes; rack railways #427,
maglev and vacuum tubes #420). What a kind is can be retuned too:

```lua
  maglev = {
    electrification = { "none" },   -- the electrifications its presets come in (left out: all three)
    powered_guideway = true,        -- the guideway drives the trains: no wire or third rail is checked
    level_crossings = false,        -- never across a road on the level (metro, high_speed, maglev, vacuum_tube)
    max_tracks = 2,                 -- presets of 1 to this many tracks
  },
  rack = { also_runs_on = { "light_rail", "commuter" } },   -- rack trains on adhesion track too
  light_rail = { also_runs_on = { "commuter" } },           -- tram-trains (Karlsruhe): their track joins the main line too
  metro = { joins_with = { "commuter" } },                   -- a link track the rail editor allows though no train runs on both (#433)
  -- metro = { return_rail = true },                         -- its third-rail track has a fourth rail, the return rail, between the running rails (London; #1150)
  -- metro = { third_rail_side = "inner" },                  -- its conductor rail lies between the two tracks: outer (default), inner, left, right or away-from-platform (#1177)
  -- metro = { third_rail_contact = "bottom" },              -- how its trains' shoes touch the conductor rail: top (default), side or bottom (#1177); the player can change both per stretch
  -- commuter = { catenary = "us-bridge" },                  -- the family of its catenary masts: auto (default, by the power system), ac-50hz, ac-16hz7, dc-3kv, dc-1500v or us-bridge (#967)
  -- commuter = { foot_crossings = true },                   -- footpaths may cross its third-rail track on the level, the rail gapped (Britain; #1150)
  vacuum_tube = { airlocks = true, available_from = 2045 },  -- calls only at stations with airlocks; offered from 2045
  -- vacuum_tube = { glazed_premium = 0.5 },                 -- the glass-topped tube costs this share more to build and keep (#1179)
  -- vacuum_tube = { track_spacing = 6.0 },                  -- between the twin tubes' centres: 4.4 m tubes, 1.6 m clear between them (#1179)
  -- Rack systems (#427), one rack preset each: retune or add (speed km/h, cost_premium a share of the track's price).
  rack_systems = { locher = { max_grade = 0.48, speed = 12, cost_premium = 0.8 }, abt = { max_grade = 0.25 } },
  -- Heaviest axle rolling stock may carry, tonnes, by the place its package is made for (#919).
  axle_loads = {
    default = 25,                                                       -- anywhere no region names
    north_america = { tonnes = 32.5, countries = { "US", "CA", "MX" } }, -- heavy haul, 286 000 lb cars
    europe = { tonnes = 25, countries = { "PT", "ES", "FR" } },         -- line class E (core.rules lists them all)
    australia = { tonnes = 30, countries = { "AU" } },                  -- a new region needs both
  },
  -- How freight yards work each cargo kind (#919): seconds a wagon, and seconds a tonne in it, at the base rate.
  freight_handling = {
    bulk = { per_tonne_s = 4 },                  -- retune one key; the others keep core.rules' values
    livestock = { wagon_s = 120, per_tonne_s = 2 }, -- a kind with none of its own goes as general; a new one needs both
  },
```

`max_grade` goes up to 0.5 and `design_speed` to 1200 km/h. The game makes
a railway preset for every kind, 1 to 4 tracks (up to its `max_tracks`),
no electrification, each `overhead` system and each `third_rail` system,
and each gauge (the kind's own first, the other `gauges`, then each
`dual_gauge` pair): see [design/NETWORKS.md](design/NETWORKS.md). Power
systems are written as voltage and frequency (`"25kV 50Hz"`, `"15kV
16.7Hz"`) or DC (`"3kV DC"`, `"1.5kV DC"`, `"750V DC"`). Every key is
optional; left out, the game's European defaults apply (standard gauge
everywhere; see `RailRules.Default`). Owners come from `networks.rail`.
`gauges` names every gauge a preset id, the console or `other_gauges` may
use (core.rules names metre, cape, standard, russian 1520, finnish 1524,
irish 1600, iberian 1668, iberian-old 1672, indian 1676, and the narrow
gauges by their width: `600mm`, `610mm`, `750mm`, `760mm`, `762mm`, `891mm`,
`914mm`, `950mm`). Only `offered_gauges` and a kind's `other_gauges` become presets in
the track menu; a line the map import finds in another named gauge is still
built to it. Trains run on track of their gauge or of its family in
`gauge_families` (core.rules: 1520 and 1524 mm, 1668 and 1672 mm, 1432, 1435
and 1445 mm, 760 and 762 mm); 1676 mm is its own. `offered_gauges` in core.rules
includes 600 and 762 mm (#966), with a loading gauge each, so the narrow-gauge
stock has commuter and main-line track to run on. Light rail is
offered the tram gauges by default (#1260, TRANSIT.md "Tram gauges and what they allow"):
tram track of a gauge with figures of its own (narrow gauge, and 1445 to 1588 mm) may curve tighter and climb steeper than
the kind's `min_radius` and `max_grade`, by gauge. `regions`: a game takes the region of its
ruleset's `country`, else of its map's country, when it starts, and keeps it
in its save (a save from before has none). There each kind the region names
is built to its gauge, still offered in the gauge it had and in the region's
`offered`. core.rules has regions for the 1520 mm countries, Poland,
Finland, Ireland, Brazil, Australia, the 1676 mm countries, Spain and Italy
(950 mm offered beside standard gauge, #1277). A
train of standard gauge is also offered in the gauge of a family with a
`loading_gauges` entry its body fits (new bogies, as for Russian and Indian
lines, on Irish lines, whose loading gauge core.rules sets from an
estimate, and on Iberian lines, #966); narrow-gauge trains stay on their own gauge.
A `loading_gauges` key `"standard@british"` is the gauge's loading gauge in one
region only (a region's key from `regions`; a region may name no gauges, as
core.rules' `british` and `north_american`; its `japanese` and `taiwan` build
commuter and main lines in cape gauge, #969); a bare key is for every
region and the region's own entry wins. A train whose model is wider or taller
than the loading gauge of its track's gauge is refused on it, with the reason
(TRANSIT.md, "Loading gauge"); track with no loading gauge takes any body.
Its `body_height`, at most its `height` and the same when left out, is the
tallest train with its pantograph down: tunnels are dug and their wires hung
for that (#1763). core.rules sets 4.7 m on Iberian lines and 4.3 m on Japan's
cape gauge. The gauge changers the
track menu offers follow the `dual_gauge` pairs in force (see TRANSIT.md).
`axle_loads` sets the heaviest axle the asset checks allow a rail vehicle:
the region whose key or country list matches the `country` of the vehicle's
package manifest (an ISO 3166 code such as `"US"`, or a region key such as
`"north_america"`), else `default`. A region left out keeps the game's
figure (North America 32.5 t, Europe 25 t, default 25 t).
`guided_lines` lists real guided tram lines (one central guide rail) whose
track OpenStreetMap does not tag as such, for the city import (#1282): by a
key, the place (`lat`, `lon` in degrees, `radius` in km, 10 when left out) and
what its tram ways are known by there: `lines` (a `ref`, or a word of the
name), `names` (words of the name) and `operators` (who run no other tram
there). core.rules lists `paris_t5`, `paris_t6`, `clermont_ferrand_a` and
`medellin_ayacucho`. A mod adds a line with a key of its own, retunes one by
its key, or takes it out with `enabled = false`; a line left out stays:

```lua
rail = { guided_lines = { my_line = { lat = 45.4, lon = 11.88, radius = 6, lines = { "SIR1" } } } }
```

`freight_handling` sets how long a freight yard takes to load or unload a
wagon, by its cargo kind (`cargo_kind`): `wagon_s` seconds whatever it
carries, plus `per_tonne_s` seconds a tonne in it, at a yard worked at the
base rate (a slower yard scales both). They are real times, used as they
are on the movement clock. core.rules sets container, bulk, liquid, general,
vehicles and timber (#939) from published rates or estimates, with the
sources in its comments (see docs/TRANSIT.md, Handling); other kinds go as
general.
Running sides come from the game's setup (`traffic.sides` is where the
new-game screen starts); an area or a stretch of track may have others
("Sides by place" in [ROADS.md](ROADS.md), #1729).

### Platforms

(#1346, #1384, #1386.) The `platforms` table holds the limits that drawn
platforms and stops are judged by: curves, grades, widths, heights, step-free
boarding, foot crossings, ramps, stairs and crowding. Each limit has a
preferred value and a hard one: past the preferred value the game warns,
past the hard one it refuses (`Core/Transit/Limit.cs`). The code holds every
default (`PlatformRules.Default()` in `Core/Transit/PlatformRules.cs`), and
core.rules writes all of them out, so a field a ruleset leaves out keeps the
game's value. Unknown keys, unknown kinds and values out of range are
refused when the ruleset loads. Lengths are metres, grades fractions (0.002
is 2 per mille), heights and cants millimetres, speeds km/h, times seconds.

```lua
platforms = {
  danger_zone = 0.6,            -- metres from the edge where no one waits; or { [km/h] = metres, ... } by passing speed
  danger_zone_mixed = 0.6,      -- the same on lines with freight
  walkway = 1.6,                -- the EU formula: platform width = danger zone + walkway (two danger zones on an island)
  end_walkway = 0.9,            -- the narrowed end of a platform: danger zone + this
  merge_distance = 50,          -- a platform drawn this close to another joins its station
  heavy = { preferred_min_radius = 500, min_radius = 160, max_grade = 0.04, ... },   -- one table per kind
  step_free = { vertical = 50, horizontal = 75, ... },
  foot_crossing = { max_speed = 160, ... },
  ramp = { max_grade = 1 / 12, ... },
  stairs = { step_rise = 0.15, ... },
  crowding = { comfortable = 0.93, ... },
  street_stops = { berth_gap = 3, ... },
  fares = { bus = "on_board_front", metro = "gates", evasion_gates = 0.02, ... },
  regions = { eu = { countries = { "IT", ... }, danger_zone = { [120] = 0.6, [160] = 1.1 } }, spain = { countries = { "ES" }, inherits = "eu", ... } },
}
```

The kinds are `bus`, `articulated_bus`, `coach`, `brt`, `tram`,
`guided_tram`, `light_rail`, `metro`, `commuter`, `heavy`, `high_speed`,
`narrow_gauge`, `rack`, `funicular`, `monorail`, `maglev` and
`vacuum_tube`. Each takes the fields below. The `monorail` kind's radius and
grade also lay out new monorail lines (#1400): a station may turn only as far
as its length allows at `min_radius` (warned below `preferred_min_radius`),
and the beam is held to `max_grade` along a station.

| Field | What it sets |
|---|---|
| `straight` | `no`, `preferred` (any curve warns) or `required` (any curve is refused) |
| `preferred_min_radius`, `min_radius` | the tightest curve a platform may follow, warned and refused (0: unchecked) |
| `short_car_length`, `short_car_min_radius` | trains whose cars are all shorter than this may use the second radius (Japan's 300 m under 18 m cars) |
| `follow_line_radius`, `follow_line_grade` | the platform takes the line's curve or grade, whatever it is (funiculars, rack lines) |
| `follow_street` | a stop in a street may take the street's grade |
| `preferred_max_grade`, `max_grade` | the steepest grade along a platform |
| `parking_max_grade` | the steepest grade where a line ends, lies over or couples: a warning while drawing, a refusal for a line ending there (A7) |
| `max_cant` | the most cant (superelevation) at a platform, mm (0: unchecked) |
| `min_width_side`, `preferred_width_side`, `min_width_island`, `preferred_width_island` | widths of side and island platforms |
| `end_width_side`, `end_width_island` | the narrowest a platform may be at its ends |
| `eu_formula` | widths come from the danger zone at the line's speed plus `walkway` (heavy, commuter and high-speed lines), never less than the minimum above |
| `clear_large`, `clear_small` | the clear width beside a large obstacle (a stair, a lift, a building) and a small one (a column, a bench) |
| `clear_from_danger_zone` | those widths are measured from the danger zone's edge, not the platform's |
| `psd_radius`, `psd_clear_width` | with platform screen doors: the tightest curve and the clear width behind the doors (estimates, P1) |
| `psd_dwell` | seconds screen doors add to a stop's dwell (#1393; default 6) |
| `heights` | the platform heights allowed, mm, the first the default; or `"vehicle"`: as the vehicles' floors |
| `legacy_heights` | old heights still allowed where platforms are kept, not built new |
| `boarding` | `level`, `ramp` (the vehicle's ramp from a kerb) or `lift` |
| `ramp_min_kerb` | the lowest kerb a ramp boards from, mm |
| `foot_crossings` | people may cross this kind's tracks on the level |
| `box_depth`, `box_extra_width` | the cut-and-cover box a platform drawn on tunnel track brings (#1390): its height from the base slab under the rails to the roof's top, and what it adds across beside the platform's width (the track, the gap, the walls), m; it runs 15 m past each platform end, and is priced per m³ (`station_part_costs.station_box`) with the station's systems per metre. Kinds that set none take 12 m and 7 m; core.rules sets metro 12 / 6, commuter and main line 14 / 7.5, high speed 15 / 8, trams and light rail 11 / 6, maglev and vacuum tube 14 / 8; Portugal's metro 14 m (a concourse over the platforms), France's 10 m (estimates) |

The other sections:

| Section | Fields |
|---|---|
| `step_free` | `vertical`, `horizontal` (mm: the step and gap that still count as level boarding), `legacy_extra` (mm more at old platforms, the US's 38 mm), `level_min_radius` (no level boarding on a tighter curve), `onboard_assist` (the train's crew put out a ramp where the station has no staff, X9; true in every region of core.rules), `assist_seconds` (a dwell's extra time for each assisted boarding, X14), `share` (the share of travellers who need step-free access and take only step-free routes, B2, #1391; 0.05), `luggage_share` (the share of the others with luggage or a pram, #1520; 0.08) and `luggage_stairs` (how many times as long they take on stairs, 1 to 10; 2; they stand on escalators). Both estimates |
| `foot_crossing` | `max_speed` (no crossings on the level above this), `warning_min`, `preferred_warning`, `warning_min_gates` (seconds of warning before a train, with gates the last), `walk_speed`, `walk_speed_step_free` (m/s across the tracks), `margin` (seconds added to the walk) |
| `ramp` | `preferred_max_grade`, `max_grade`, `end_max_grade` (the ramp at a platform's end), `landing_every`, `landing_length` |
| `stairs` | `step_rise`, `step_going`, `steps_per_flight`, `landing_length`, `end_clear` (clear space at each end), `deck_depth` (a footbridge's deck), `underpass_headroom`, `underpass_slab`, `escalator_fixed`, `escalator_per_rise` (an escalator's length: fixed + per metre of rise) |
| `crowding` | `comfortable`, `slow`, `full` (m² a waiting person: the bands where boarding slows and stops), `busy_share`, `busy_length` (a share of the people wait on a share of the platform), `slower_extra_seconds`, `crowded_extra_seconds` (a boarding's extra time in each band) |
| `structures` | what carries a drawn platform (#1398, A12): `cavern_below` (m of ground over the rails past which a platform on tunnel track gets a mined cavern, priced by `station_part_costs.cavern`, instead of a cut-and-cover box; 30), `max_cut` (the most ground above the rails a platform in a cutting may cut back, m; deeper is refused; 20). Estimates |
| `street_stops` | `junction_crossing_distance` (#1402, C3: a signalled junction this many metres from an island stop's end gives it its crossing; 30), `pedestrian_max_wait` (the longest people wait for green at an island's new signalled crossing, s; 60), `clearance_walk_speed` (m/s its people's green is cleared at; 1.2, the US 1.07, Japan 1.0), `pedestrian_min_green` (#1402: people's shortest green there before the clearance, s; 7), `zebras` (the region allows a plain zebra to an island, C4), `zebra_max_speed` (a zebra on streets no faster, km/h; 30), `clear_footway` (metres left clear beside a kerbside ramp), `median_min_width`, `berth_gap` (metres between two vehicles at one stop), `stop_line_distance` (metres a drawn stop keeps from a junction's stop line, 15; #1403), `ramp_width` (a kerbside ramp's width beside the clear footway, 1.5 m; #1403), `raised_road_speed` (km/h of cars and buses over the road raised to a kerbside tram stop's platform; 30, an estimate; #1562); core.rules' regions set their own `stop_line_distance` and `ramp_width`, see the table below (#1563) |
| `fares` | where a new line's fares are checked (#1549; the player changes it per line): a word for each of `bus`, `trolleybus`, `coach`, `tram`, `light_rail`, `metro`, `commuter`, `main_line`, `high_speed`, `rack`, `maglev`, `vacuum_tube`, `monorail`, `ferry`, `cable_car` and `funicular` (#1554: a funicular laid in the street is checked past its crew where this says gates): `gates` (ticket gates at the stations), `validators` (validators at the stops), `on_board_front` (on board, past the driver) or `on_board_all` (on board, a validator at every door); and the share of riders who do not pay under each, 0 to 1 (#1512): `evasion_gates`, `evasion_validators`, `evasion_on_board_front`, `evasion_on_board_all`, `evasion_unchecked` (a line checking at a station without the part it needs); and `gate_seconds` (seconds each rider takes at shut ticket gates on the way in, #1520; 4). Gates left open at an unstaffed station add 15 % (D5). core.rules: buses and coaches past the driver, trams at every door, light rail and rack lines validators, the rest gates (0.02, 0.06, 0.03, 0.10, 0.30); its `eu` region checks commuter, main-line and high-speed trains at validators, Spain's, Portugal's and France's commuter trains gates, the Netherlands' trains gates, Germany's and Austria's metros validators (Vienna's buses every door), Switzerland every bus and rail line at validators, the UK's trains gates and trams validators, Japan's trams past the driver, the US's and Canada's commuter and main-line trains validators. Estimates. On-board validators are priced as `station_part_costs.validator` |

`regions` change any of these for some countries: each region names its
`countries` (ISO codes) and may `inherits` another region, whose values it
takes first. A country is in one region at most, a region may not inherit
itself, and a region sets only what differs. The game uses the region of its
rail country (`GameSetup.RailCountry`: the ruleset's own country, else the
map's), as `rail` does. core.rules has an `eu` region (TSI INF and TSI PRM:
the danger zone by speed, clear widths from it, 300 m on main lines) with a
region of its own for each EU country with its own heights, and regions for
the UK, Japan, China, India, Korea, Taiwan, the CIS, the US, Canada,
Australia and Latin America, with their sources in its comments. The
Portuguese and French rulesets carry the EU values and their own heights.

**A street stop's distance from the stop line, and its ramp's width, by region**
(#1563; `street_stops.stop_line_distance` and `ramp_width`). Researched on
23 December 2026. A cell marked "est." has no source of its own: it takes the
game's general value.

| Region | Stop line, m | Ramp, m | Source |
|---|---|---|---|
| general, `eu`, `switzerland`, `taiwan`, `cis` and the EU countries not below | 15 (est.) | 1.5 (est.) | the ramp: Italy's DM 236/1989 has 1.50 m for two people to pass (0.90 m for one) |
| `germany` | 15 (est.) | 1.2 | DIN 18040, as the DGUV gives it: at least 120 cm usable |
| `spain` | 15 (est.) | 1.8 | Orden TMA/851/2021, as the Basque government's sheet U11 gives it |
| `portugal` | 15 (est.) | 1.2 | Decreto-Lei 163/2006, ramps; read in summaries, not in the decree |
| `france` | 15 (est.) | 1.4 | arrêté of 15 January 2007: the clear path's width; no width for ramps found |
| `uk` | 20 | 2.0 | TfL, Accessible Bus Stop Design Guidance (2017): national guidance asks for 20 m clear before traffic signals (40 m keeps their detectors free); Inclusive Mobility (2021), as Wakefield's design code gives it |
| `japan` | 5 | 1.5 (est.) | the transport ministry's bus stop safety review lists stops whose bus stands within 5 m of a junction or crossing. Police forces ask for more where there is room (Shimane, 1961: 30 m) |
| `china` | 30 (est.) | 1.5 (est.) | DB11/T 715-2010 (Beijing), 8.1.3, prefers stops 50 m or more from a junction; 30 m so that stops fit on shorter blocks |
| `india` | 15 (est.) | 1.2 | Harmonised Guidelines (2021). IRC:80-1981's 60 m and 300 m are for roads outside towns |
| `korea` | 15 (est.) | 1.2 | enforcement rules of the accessibility act, annex 1 |
| `us` | 3 | 0.915 | NACTO, Transit Street Design Guide: 10 ft clear of the crosswalk at a stop in the lane; ADA Standards 405.5: 36 in |
| `canada` | 3 (est., the US's) | 1.5 | CAN-ASC-2.3, kerb ramps |
| `australia` | 20 | 1.2 | Queensland, Public Transport Infrastructure Manual (2020), table 5.3: 20 m at signals, 10 m elsewhere; standard drawings of Noosa and Tasmania: 1,200 mm clear; an estimate for the other states |
| `latin_america` | 5 | 1.2 | São Paulo, CET Manual de Sinalização Urbana vol. 10: the clear end of a stop may shrink to 5 m at a stop line with a crossing; ABNT NBR 9050: 1.20 m at least, 1.50 m recommended; estimates outside Brazil |

### Price factors

(#1385, X7, X8.) Prices of station parts, street stops and signalling are
euros at the 2024 Western European level (`PriceFactors.PriceYear`). A
region multiplies them by two factors: `civil` for civil works and
`equipment` for bought equipment (lifts, escalators, gates, screen doors).
Each part says what share of its price is equipment. Signalling follows the
civil factor, vehicle maintenance the mean of both.

```lua
price_factors = {
  civil = 1.0, equipment = 1.0,
  regions = {
    uk = { countries = { "GB" }, civil = 1.35, equipment = 1.1 },
    canada = { countries = { "CA" }, inherits = "us" },     -- a region may inherit, and leave a factor out
  },
}
```

A region takes `countries`, `inherits`, `civil` and `equipment`; a factor
it leaves out comes from its parent, else from the table. core.rules sets
the UK, the US, Japan, China, India, Latin America, Australia and Portugal.

### Station part costs

(#1385.) `station_part_costs` prices each part a station is drawn from.
Every part takes the same fields, all optional (a part left out, or a field,
keeps the game's price):

| Field | What it sets |
|---|---|
| `cost` | euros for the part |
| `per_m`, `per_m2`, `per_m_rise`, `per_m3` | euros a metre of length, a square metre, a metre of rise, a cubic metre dug |
| `equipment` | the share of the price that is equipment (0 to 1), priced by the equipment factor |
| `upkeep` | a year's upkeep as a share of the price |
| `upkeep_year` | euros a year of upkeep besides |
| `posts` | staff posts it needs |
| `noise` | its sound power while working, dB(A); `duty` the share of the time it works (the noise heard is averaged over it) |
| `power_kw` | the power it draws while working |
| `length`, `width` | metres it takes on the platform |
| `obstacle` | `none`, `small` or `large`: the clear width it needs beside it (see `clear_small`, `clear_large`) |

The parts are `platform`, `end_ramp`, `end_barrier`, `mini_high`, `canopy`,
`bench`, `footbridge`, `underpass`, `stairs`, `escalator`, `lift`, `ramp`,
`foot_crossing`, `concourse`, `concourse_over_tracks`, `building`,
`street_entrance_stairs`, `street_entrance`, `ticket_gate`, `validator`,
`ticket_machine`, `staff_point`, `control_room`, `screen_doors_half`,
`screen_doors_full`, `airlock`, `vacuum_plant`, `station_box`, `cavern`,
`station_systems`, `viaduct_widening` and `cutting` (#1398: per m³ of ground a
platform in a cutting cuts from the slope, €400, the game's earthworks price).
Besides the parts, the table takes
`height_factors` (`{ [mm] = factor }`: a platform's edge and deck price by
its height, interpolated between the heights named) and
`spread_track_relay` (track moved apart for an island, at this share of the
kind's track and wire price a metre). Station systems carry no
signalling (X6): that is in `signalling_costs`.

### Street stop costs

(#1385.) `street_stop_costs` prices the parts of bus and tram stops in the
street, with the fields above: `pole`, `shelter`, `bench`, `boarding_kerb`,
`tram_platform`, `island_extra`, `signalled_crossing`, `zebra`, `ramp`,
`dropped_kerb`, `raised_road`, `tram_stop_signal`, `bus_bay`, `bay_paving`,
`canopy`, `markings` and `validator` (#1557: a stop's ticket validators, one
a berth).

### Signalling costs

(#1378, #1385, #1395; the track editor charges the turnouts, station
track is priced by `StationPricing` (see [TRANSIT.md](TRANSIT.md)); the
rest of the game does not build signalling yet.)
`signalling_costs` prices signalling with the same fields: `interlocking`,
`main_signal`, `distant_signal`, `shunting_signal`, `point_end`, `section`,
`trap_point`, `ground_frame`, `yard_point_motor`, `level_crossing_half`,
`level_crossing_full`, `ohle_over_turnout`, `etcs_l1`, `etcs_l2`,
`etcs_interlocking` and `cbtc` (per metre of line, S4). Its settings:

| Field | What it sets |
|---|---|
| `relay_interlocking` | a relay interlocking (before about 1985) at this share of a computer one, to build and to keep |
| `turnout_track_factor` | a turnout's track hardware at this many times its length of plain track (X5, default 2.5; the track editor and `RailSwitches.PriceCents` use it); its point end is the `point_end` item, charged beside it |
| `turnout_upkeep` | a turnout's yearly upkeep as a share of its price (S5) |
| `design_markup`, `live_line_markup` | shares added to every signalling job for design, and more where the line has timetabled service (S6) |
| `half_barrier_max_speed` | road level crossings take half barriers up to this line speed, full barriers above it or where the rules ask (S7) |
| `ground_frame_hold` | seconds a move through a ground-frame connection holds the main line (S2) |
| `interlocking_reach` | the switches of a station or yard and this many metres beyond it form one interlocking |

### Station staff

(#1377, #1394.) `station_staff` sets how stations are staffed and run (the
parts' `posts` are in `station_part_costs`):

| Field | What it sets |
|---|---|
| `fte_hours` | one full-time job's hours a year in the region: a station's jobs are its posts × hours open ÷ this (default 1650) |
| `regions` | the same by country (#1519): `name = { countries = { "GB" }, fte_hours = 1700 }`; the railway's country picks its region, a country in none keeps the table's `fte_hours`, and a country in two is refused. `core.rules` sets, as estimates rounded to 50 hours: France 1550, Germany 1600, UK, Spain, Portugal and Australia 1700, Canada 1800, US and Switzerland 1850, Japan and Korea 1900, Latin America 2050, China 2100, India 2300 |
| `skills` | the staff's skill mix in thousandths: `basic`, `skilled`, `professional`, `expert` (450/400/120/30; adds up to 1000) |
| `open_before_first` | minutes a station opens before its first call (30) |
| `cleaning` | `"city"` (cleaners and guards are city jobs) or `"contract"` (paid as upkeep at the basic wage, no city jobs) |
| `cleaning_m2_open`, `cleaning_m2_enclosed` | m² of open platform and of enclosed hall one cleaning post covers |
| `manager_from_posts` | posts from which a station has a manager |
| `passengers_per_counter`, `passengers_per_guard` | riders a day per extra counter post and per security post |
| `legacy_underground_jobs` | jobs an old underground station hires (X10) |
| `kwh_m2_open`, `kwh_m2_enclosed`, `kwh_m2_underground` | kWh a year per m²; `cooling` multiplies the underground one (1.0 temperate, 2 to 3 in hot climates) |

Wages are the labour market's, so need no factor; energy is the ruleset's one
electricity price. See "Station staff" in [TRANSIT.md](TRANSIT.md).

### Freight terminals

(#1363.) Three tables; every entry is optional and keeps the game's value
where left out. A name the table does not know is an error.

**`freight_track`** has a table per rail kind (`heavy`, `commuter`, ...), a
`regions` table, and in a kind `inherits = "<kind>"`. A field with a
`preferred_` twin warns at that value and refuses at the plain one; the
others never refuse. Distances are metres, grades fractions.

| Field | What it sets |
|---|---|
| `train_length` | the usual freight train, which terminals make their trains up to (740; US and Canada 2400, Australia 1800, the CIS 1050, China 850, India 650, Japan 520) |
| `parking_max_grade` | the steepest track where wagons stand (0 preferred); its limit, left out, is the kind's `parking_max_grade` in `platforms` |
| `min_radius` | the tightest yard curve (190 / 100); the limit, left out, is the kind's curve in stations and yards (100 m for main and commuter lines) |
| `loop_max_grade`, `loop_min_radius` | the same for a loop track |
| `bowl_max_grade`, `hump_descent`, `hump_min_radius` | sorting tracks below a hump, and the hump |
| `track_spacing`, `ladder_spacing` | between the centre lines of yard tracks, and at a yard's sides, where people walk between trains |
| `buffer_clearance` | metres of a track no train can use |
| `respot_minutes` | what each cut of a train longer than its loading track takes |
| `sorted_flat_per_track`, `sorted_flat_most`, `sorted_hump_per_track`, `sorted_hump_most` | wagons a yard sorts in a day, a figure on its card |
| `wagonload_direct_share`, `sorting_wait_hours` | for single wagons sorted in a yard (#1364): the share of a whole train of one class from which goods go by a direct train (0.5), and how many hours of the trains' clock a yard may be behind before new goods go direct (24); both are estimates |

A region has `countries` (ISO 3166 codes, each in one region only), may
`inherits` another, and sets single fields of single kinds:
`us = { countries = { "US", "CA" }, heavy = { train_length = 2400 } }`.

**`freight_places`** has the loading places, the stores and what is around
them: `dangerous_zone` and `preferred_dangerous_zone` (metres kept clear of
buildings, public roads and passenger platforms around dangerous goods, and the first
also around an airport's fuel farms and racks: under the first nothing is
built, under the second a loading place or a platform is warned about; what stands
already stays when a scenario changes them), `siding_handling` (euros a tonne on a firm's own siding),
`trailer_drop_minutes`, `parcel_t_per_m2`, `shunt_minutes`,
`parcel_shunt_minutes`, and `rolling_road` (`train_length`, `stand_minutes`,
`fare`, `lorry_per_km`, `beyond_kmh`, `lane_buffer_m`; the fare and the
lorry's kilometre only weigh in its choice, nobody is paid).

- `places`, by kind (`container_gantry`, `container_pad`, `container_platform`,
  `trailer_transfer`, `rolling_road_ramp`, `goods_dock_rail`,
  `goods_dock_road`, `vehicle_ramp`, `bulk_loader`, `bulk_pit`,
  `rotary_dumper`, `bulk_grab`, `tank_rack`, `gas_rack`, `timber_yard`,
  `steel_hall`, `livestock_ramp`, `parcel_platform`): `load_tph` and
  `unload_tph` (tonnes an hour each position; 0: it does not work
  that way) or `m3_per_hour` for hoses, `metres_per_position` (0: one
  position however long), `min_length`, `min_width`, `preferred_width` and
  `max_width`, `straight`, and `max_grade` with `preferred_max_grade` where it
  is stricter than its track.
- `storage`, by kind (`container_stack`, `stockpile`, `silo`, `tank`,
  `gas_tank`, `shed`, `car_park`, `log_deck`, `pen`, `trailer_park`,
  `lorry_park`): `kg_per_m2` (a container stack also `kg_per_m2_pad`, behind
  reach stackers), `m2_per_bay` for lorries, and `steps` with `fill` for what
  is built in sizes (tonnes of a silo, m³ of a tank).

**`freight_part_costs`** prices the parts, with the fields of
`station_part_costs`: `yard_track`, `flat_yard`, `hump_crest`, `bowl_track`,
`container_gantry_rmg`, `container_gantry_rtg`, `reach_stacker`,
`container_pad`, `goods_shed`, `dock_door`, `vehicle_ramp`,
`trailer_transfer`, `rolling_road_ramp`, `trailer_park`, `lorry_park`,
`parcel_platform`, `silo` (`per_m3`: a tonne it holds), `flood_loader`,
`track_hopper`, `rotary_dumper`, `grab_crane`, `tank_rack`, `gas_rack`,
`tank_steel`, `tank_stainless`, `tank_cryogenic`, `stockpile`, `timber_yard`,
`steel_hall`, `livestock_ramp`, `pen`, `car_park` and `gate_lane`. A loading
place is the sum of its positions and its ground. A hump track costs
`hump_crest` and each track of its bowl `bowl_track` on top of `yard_track`'s
metres. `posts` are people on duty
while the terminal is open (a hump's day and night); `small_gate_posts` are
those of a gate lane where only papers are checked. Design and live-line
markups are `signalling_costs`'.

### Tunnels

```lua
tunnels = {
  road_max_grade = 0.05,                    -- steepest grade inside a road tunnel, at any length
  road_short_max_grade = 0.07, road_short_ramp_length = 300,   -- a ramp this short (metres) may be this steep; 0, or left out beside a road_max_grade: none steeper
  road_gentle_grade = 0.03,                 -- a ramp asked to be gentle
  rail_short_ramp_times = 2,                -- a railway's short ramp: at most this many times its line's own limit
  rubber_short_max_grade = 0.12,            -- a short ramp of a metro on tyres
  underpass_cover = 0.6,                    -- metres of ground over a box with a street on its roof
  road_max_length = 25000,                  -- metres
  single_bore_two_way_max_length = 10000,   -- longer two-way roads need twin bores
  single_bore_max_lanes_each_way = 1,       -- more lanes each way: twin bores
  rail_twin_bore_from = 15000,              -- double-track lines this long get a bore per track
  rail_single_bore_max_tracks = 2,          -- lines with more tracks get twin bores, half the tracks in each
  loading_gauge_room = 0.2,                 -- metres a rail bore leaves round its line's loading gauge
  wide_shuttle_width = 4.1, wide_shuttle_height = 5.6,   -- the wagons a bore for car shuttles is dug for
  rail_height_to_width = 1,                 -- a fast line's box or arch grows wider too beyond this
  lighting_from = 100,                      -- lit inside from this length
  mechanical_ventilation_from = 500, jet_fan_spacing = 120,
  ventilation_shaft_from = 4000, ventilation_shaft_spacing = 3000,
  emergency_exits_from = 500, emergency_exit_spacing = 500,
  emergency_station_spacing = 150,
  lay_by_from = 1500, lay_by_spacing = 1000,   -- two-way bores
  immersed_tube_cover = 1.5,                -- metres of backfill over an immersed tube
  subsea_rock_cover = 25,                   -- metres of rock over a tunnel blasted under water
  exit_shaft_max_depth = 30,                -- deeper single bores get an escape gallery, not stairs
  fit_out_per_metre = 4000, jet_fan_pair = 250000, shaft_head = 3000000, shaft_per_metre_deep = 30000,
  cross_passage_per_metre = 60000, exit_shaft = 800000, exit_shaft_per_metre_deep = 20000,
  escape_gallery_per_metre = 25000, lay_by = 1500000, portal = 2500000,
  upkeep_per_metre = 150,                   -- euros a year per metre of bore, before energy
  lighting_kw_per_metre = 0.05, jet_fan_pair_kw = 60, shaft_fans_kw = 600,
  threshold_zone_kw = 120,                  -- bright zone at one mouth of a road of ...
  threshold_zone_speed = 120, threshold_zone_lanes = 4,   -- ... this speed and these lanes; less for slower and narrower roads
  ventilation_duty = 0.15,                  -- share of the time the fans run
  one_way_speed_limit = 100, two_way_speed_limit = 80,   -- km/h inside
  no_lane_changes = true,                   -- solid lines: traffic keeps its lane in road tunnels
  headway = 1.2,                            -- time gap in road tunnels against the open road (1 to 3)
  -- Dangerous goods (ADR categories A to E) of tunnels the traffic office has not set (issue #235)
  adr_under_water = "E", adr_very_long_from = 5000, adr_very_long = "D",
  adr_long_from = 1000, adr_long = "C", adr_short = "A",
  car_fires = 1.5, lorry_fires = 8,         -- fires a hundred million vehicle-km of cars, of lorries and buses
  major_fire_share = 0.03,                  -- of lorry fires, the share that become major (A to C)
  major_fire_share_restricted = 0.01,       -- the same in tunnels closed to goods that burn fiercely (D, E)
  car_fire_closure_hours = 2, lorry_fire_closure_hours = 8,
  major_fire_damage = 200,                  -- metres of lining a major fire damages (twice without jet fans)
  fire_repair_days = 30, fire_repair_days_per_metre = 0.2, fire_repair_per_metre = 30000,
  maintenance_interval_days = 365,          -- 0: no maintenance closures
  maintenance_days_per_km = 1,              -- closed this long a km (at least a day)
  -- Forms, floating tunnels and fittings (issue #1679)
  relief_duct_per_metre = 2000, cooling_per_metre = 4750,
  rail_service_bore_from = 30000,           -- fast lines this long get a service bore
  service_bore_inner = 4.8, service_cell_width = 3,
  service_bore_setup = 10000000, service_bore_per_metre = 22000,
  double_deck_clearance = 3, double_deck_per_metre = 8000, double_deck_speed_limit = 70,
  flat_arch_max_span = 25, flat_arch_premium = 0.2,
  immersed_max_water_depth = 60,
  floating_from_water_depth = 100, floating_ship_depth = 25, floating_bed_clearance = 5,
  floating_max_landfall = 400, floating_tether_max_water = 600,
  floating_upkeep_per_metre = 3000,         -- euros a year
  hood_per_metre = 60000,                   -- a metre of entrance hood for fast trains, for a 12 m wide bore
  uses = {                                  -- rules of each other use; roads take the keys above
    metro = {                               -- also bus_road, tram, light_rail, main_line, high_speed, rack, maglev, vacuum_tube, monorail, funicular, foot_cycle, canal
      max_grade = 0,                        -- steepest grade inside; 0 leaves it to the line's own rules
      short_max_grade = 0.057, short_ramp_length = 500, -- a ramp this short may be this steep (0, or left out beside a max_grade over 0: none steeper, on tyres neither)
      gentle_grade = 0,                     -- a ramp asked to be gentle; 0: half the steepest
      exits_from = 600, exit_spacing = 600, -- metres
      fit_out_per_metre = 4000,             -- euros a metre of bore; scaled with the table's own fit_out_per_metre
      upkeep_per_metre = 200,               -- euros a year a metre of bore, likewise
      renewal_years = 20, renewal_share = 0.6, -- the equipment's life, and the share of its price a renewal costs
    },
  },
}
```

Money in euros, lengths in metres. Defaults follow the EU road tunnel
directive (2004/54/EC) and the rail tunnel TSI; every key is optional. See
[TUNNELS.md](TUNNELS.md) for what each one does.

The table `tunnels.running` holds how tunnels run over the years; every key may be left out: `train_fires` (a hundred million train-km), `train_major_share`, `train_fire_hours`,
`train_fire_damage` (m), `rail_maintenance_from` (m), `rail_maintenance_days_per_km`, `breakdowns_per_year` (for each year overdue), `breakdown_hours`,
`renewal_days_per_km`, `renewal_days_least`, `renewal_days_most`, `tube_leaks` (a year in 100 km), `tube_valve_spacing` (m), `tube_repair_hours`,
`tube_pump_hours_per_km`, `tube_repair_cost` (euros), `tube_pump_kw_per_km`, `hot_train_km`, `cooling_kw_per_km`, `drag_from` (m),
`entrance_alter_share`, `entrance_days`, `hood_days_per_metre`. All are estimates; train fires are set after the Channel Tunnel's four.

The table `tunnels.lines` holds the utility lines a tunnel can carry (#1745, [TUNNELS.md](TUNNELS.md#services-utility-lines-through-the-tunnel)); every key may be left out, and all are estimates:

| Key | Default | Meaning |
| --- | --- | --- |
| `cable_room` | 1.4 | Cable trough in each bore, m: under two walkways, beside the tunnel's own cables |
| `cable_room_foot` | 0.6 | The same in a foot or cycle tunnel, m |
| `pipe_room_share` | 0.3 | Room for pipes in the invert, as a share of each bore's inside width |
| `service_cable_room`, `service_pipe_room` | 1.0, 1.2 | Room in a service bore or a box's service passage, apart from the traffic, m |
| `gallery_cable_room`, `gallery_pipe_room` | 0.6, 0.5 | Room in the gallery between a plain box's two cells, m |
| `later_premium` | 0.5 | Laying a line in a standing tunnel costs this much more than with the tunnel |
| `removal_share` | 0.2 | Taking a line out costs this share of laying it |
| `sidewalk_trench_share` | 0.6 | The trench under each sidewalk of a road tunnel dug wider for its sidewalks, as a share of the sidewalk's width; for the lines that must lie apart. 0: no line lies under a sidewalk |
| `sidewalk_gas_factor` | 1.5 | A gas main laid under a sidewalk costs this many times its price elsewhere (a filled trench with leak detection) |
| `sidewalk_gas_risk` | 0.1 | While a gas main lies under a sidewalk, a lorry's fire in that tunnel becomes a major one this much more often (0.1: a tenth more) |
| `cable_metres_per_day`, `pipe_metres_per_day` | 200, 60 | Metres of a standing tunnel a day a cable, and a pipe, is laid through, at realistic construction speed; the tunnel is closed for those days of works, one at least. 0: laid at once, nothing closes |
| `removal_days_share` | 0.33 | Taking a line out takes this share of the days laying it does, one day at least |
| `night_works_factor` | 3 | In a tunnel with twin bores or a service bore, a line beside the traffic or under a sidewalk is laid in night works: the tunnel is open by day, and the works take this many times the days. 0: no night works, the tunnel is closed for the days |
| `night_works_from`, `night_works_to` | 22, 5 | The hour of the day night works close the tunnel from, and the hour they open it again, over midnight when that is earlier; 0 to 24, with decimals (22.5 is 22:30). The same hour twice: no night works |
| `join_reach` | 60 | Metres from the entrance of a funicular's or a monorail's tunnel within which a line through it joins the nearest of its kind (#1763) |
| `<line>_width` | see TUNNELS.md | Room the line takes, m of trough (cables) or of invert (pipes) |
| `<line>_apart` | 0; `gas` and `transmission` 2; `high_voltage` 1 | 0: it may lie beside any traffic; 1: not beside a railway's, metro's or tram's track; 2: not beside any traffic. Apart means in a service bore or a box's gallery; a line of 2 may also lie in the trench under a road tunnel's sidewalk |

`<line>` is one of `water`, `sewer`, `storm`, `low_voltage`, `medium_voltage`, `high_voltage` (60 kV), `transmission` (the national grid's cable), `gas`, `heating`, `fibre`, `telephone`, `cable_tv`.
For example `lines = { gas_apart = 0, cable_room = 2 }` lets a gas main lie beside the traffic and widens the troughs.

The key `tunnels.overhead_reduction` (0.4 m, 0 to 3) is how much lower the contact wire runs in a tunnel than in the open. The table
`tunnels.overhead` holds how the overhead line is fixed to a tunnel's roof (#1757, [TUNNELS.md](TUNNELS.md#the-overhead-line-1757)); every key
may be left out. The clearances are the game's defaults for a mod to change, not figures quoted from a standard, and the prices and the pace
are estimates:

| Key | Default | Meaning |
| --- | --- | --- |
| `volts_1`, `volts_2`, `volts_3` | 1500, 3000, 15000 | Lines are grouped by voltage: up to `volts_1`, up to `volts_2`, up to `volts_3`, and above (25 kV). A line whose voltage is not known counts in the highest group |
| `rail_room_1` … `rail_room_4` | 0.30, 0.35, 0.42, 0.50 | Conductor rail: room from the contact wire up to the roof for each voltage group, m (the bar, its insulators and the air gap) |
| `rail_bar_height` | 0.11 | Height of the conductor rail's bar, m (drawn) |
| `rail_spacing`, `rail_spacing_fast`, `rail_fast_from` | 10, 8, 160 | Metres between the conductor rail's supports, and between them on lines faster than `rail_fast_from` km/h |
| `rail_speed_limit` | 250 | Trains run at most this fast under a conductor rail, km/h; faster lines get tunnel catenary when the game picks. 0: no limit, and the game always picks the conductor rail |
| `catenary_height` | 0.75 | Tunnel catenary: from the contact wire up to the carrying wire, m |
| `catenary_clearance_1` … `catenary_clearance_4` | 0.25, 0.30, 0.35, 0.45 | Tunnel catenary: from the carrying wire up to the roof for each voltage group, m |
| `catenary_spacing` | 40 | Metres between the roof brackets of tunnel catenary |
| `catenary_speed_limit` | 0 | Speed limit under tunnel catenary, km/h; 0: none |
| `wire_room` | 0.25 | Single wire: room from the contact wire up to the roof of a railway's bore, m. A road tunnel's street wires keep the room of `tunnel-profiles.toml` |
| `wire_spacing` | 12 | Metres between the hangers of a single wire |
| `wire_speed_limit` | 100 | Trains and trams run at most this fast under a single wire, km/h; 0: no limit |
| `wire_max_volts` | 1500 | A railway other than light rail may have a single wire only up to this voltage |
| `rail_price`, `catenary_price`, `wire_price` | 500, 400, 200 | Fitting the design in a standing tunnel, euros a metre of track |
| `metres_per_day` | 150 | Metres of a standing tunnel a day another design is fitted through, at realistic construction speed; the tunnel is closed for those days, one at least. 0: fitted at once, nothing closes |
| `transition` | 30 | Metres before a mouth over which the open line's wires come down to the tunnel's height; the open line's last mast stands that far out |
| `body_clearance_1` … `body_clearance_4` | 0.25, 0.25, 0.27, 0.27 | From the top of the tallest train the bores are for (the gauge's loading gauge, or car shuttles) up to the contact wire, for each voltage group, m. The wire hangs no lower than this over that train, however low the kind's own wire runs. From two real railways: Russia's rules under 3 kV in a structure (5.55 m over 5.3 m) and the Channel Tunnel at 25 kV (5.87 m over 5.6 m) |

A bore is dug as tall as the kind's `clearance` or, under wires, the taller of its `overhead_clearance` less `overhead_reduction` and what the
design needs: the kind's `contact_wire` less `overhead_reduction`, or the tallest train and its `body_clearance` where that is higher, plus the room above. With the defaults the conductor rail and the
single wire fit every railway's bore as it was dug before, and tunnel catenary digs a main line's bore 0.7 m taller at 25 kV.
For example `overhead = { rail_speed_limit = 200, catenary_spacing = 30 }`.

The table `tunnels.mouths` holds where a tunnel's mouths stand (#1763, [TUNNELS.md](TUNNELS.md#where-a-mouth-stands)); every key may be left
out. The numbers are the game's estimates. Slopes are rise over run:

| Key | Default | Meaning |
| --- | --- | --- |
| `straight_from` | 0.5 | The game goes straight into a hillside from this slope of its face; gentler ground gets a cutting |
| `straight_least` | 0.25 | The player may from this one (never more than `straight_from`) |
| `skew`, `skew_most` | 1, 2 | How many times as steep the hillside may be across the line as along it: when the game picks, and when the player does |
| `straight_depth` | 1 | How deep the road or rails lie under the ground at a straight mouth, m |
| `built_out`, `built_out_box` | 40, 60 | How far the tunnel may stand out of the hillside before a bored or blasted one, and before a box all the way, m; at most 76 |
| `cover` | 1 | Earth laid over that part, m |
| `alter_share` | 0.25 | Changing a built mouth costs this share more than building it |
| `removal_share` | 0.3 | Taking the box down costs this share of building it |
| `alter_days`, `alter_days_per_metre` | 60, 2 | Days a change takes at realistic construction speed, and for each metre built or taken down |

For example `mouths = { straight_from = 0.7, built_out = 25 }`.

And its keys for rescue platforms:

| Key | Default | Meaning |
| --- | --- | --- |
| `rescue_platform_from` | 20000 | Tunnel length from which they are offered, m |
| `rescue_platform_length` | 450 | Platform length, m |
| `rescue_platform_reach` | 20000 | How far a burning train still runs, m |
| `rescue_fire_share` | 0.5 | Closure and evacuation time left where a platform is in reach |
| `rescue_damage_share` | 0.5 | Chance of major damage left there |

### The road code

```lua
traffic = {
  sides = { road = "right", heavy_rail = "left", light_rail = "right", tram = "right", metro = "right" },
  junction_priority = "right",          -- right, left, first_to_arrive
  roundabout_priority = "circulating",  -- circulating (entries give way), entering (the ring gives way)
  turn_on_red = "where_signed",         -- never, where_signed, kerb_side_after_stop
  pedestrian_priority_at_crossings = true,   -- at zebras; crossings without markings never give priority
  emergency_signal_preemption = true,  -- emergency vehicles turn signals green for their approach (default true)
  transit_signal_priority = true,      -- trams, and buses on bus lanes, get green held or brought forward (default true)
  tram_priority = true,                -- trams have right of way at junctions without signals (default true)
  tram_signals = "bars",               -- tram signal heads (#1259): bars, bars_north_america, arrows, four_lights, t_lights (#1297), car_heads, or regions by country
  min_driving_age = 18,                -- recorded only: no rule of the game reads it yet (issue #1796)
  motorcycle_share = 0.04,             -- share of drivers (0 to 1) who ride a motorcycle or moped instead (issue #926; default 0), or by country:
  -- motorcycle_share = { default = 0.01, south_east_asia = { share = 0.8, countries = { "VN", "ID" } } },
  -- the ruleset's own country picks its region; a ruleset with no country goes by the map's (core.rules' default ruleset carries the world's table)
  motorcycles_in_bus_lanes = false,    -- whether bus lanes are open to motorcycles unless a lane is signed otherwise (issue #935; default false), or by country
  motorcycle_parking = "car_bays",     -- bays_only, car_bays (also car bays, several to one: the default) or pavements (also pavements at least 3 m wide), or by country
  motorcycle_filtering = "stopped",    -- none (the default), stopped, or { default = { up_to = 50, difference = 20 } } (km/h), or by country
  courier_motorcycle_share = 0.1,      -- share of loads up to 100 kg that go by motorcycle; left out, as motorcycle_share
  busy_hour_share = { cars = 0.1, lorries = 1.0 },   -- share of a day's trips that drives in an hour of play, 0.01 to 1 (issues #1949, #1783; default 1, all), each a number or by country
  blood_alcohol_limit = 0.5, novice_blood_alcohol_limit = 0.2,   -- grams per litre; recorded only too
  lorry_delivery_window = { from = 7, to = 11 },   -- hours a district's delivery window takes when turned on (issue #182)
  min_curve_radius = { [40] = 55, [60] = 130, [120] = 700 },   -- design speed (km/h) = metres
  road_classes = {
    { id = "autoestrada", name = "Autoestrada", owner = "state", urban = false, game_class = "motorway",
      speed_limit = 120, heavy_speed_limit = 90, design_speed = 120,
      max_grade = 0.04, min_clearance = 5.0, lorry_offside_ban_from = 3 },
  },
}
```

`sides` is what the new-game screen starts from; the player can still
change the side per mode. `turn_on_red` lets a vehicle facing red turn to
the near side (right where traffic keeps right, left where it keeps left)
after stopping and giving way to the traffic and pedestrians the signal
lets go: `kerb_side_after_stop` at every signal unless a sign forbids it
(US-style), `where_signed` only where a sign or flashing arrow allows it
(Portugal and the default ruleset), `never` (when left out) nowhere. A
ruleset without a `traffic` table (France, for now) never allows it.
`emergency_signal_preemption` (default true) lets emergency vehicles turn
signals green for their approach; turned off, they still go through red
with care and others still give way to them (design/TRAFFIC.md
"Junctions"). `transit_signal_priority` (default true) holds a green for
an approaching tram, or a bus on a bus lane, or ends a conflicting green
early once it has had its shortest green, within limits (trams before
buses); `tram_priority` (default true) gives trams right of way at stop and
give-way signs, roundabouts and junctions without control (design/TRAFFIC.md,
"Transit priority"). `tram_signals` (#1259) is the style of the tram signal
heads: `"bars"` (white bars on black, most of Europe), `"bars_north_america"`
(MUTCD bars, the upright one flashing before a stop), `"arrows"` (Japan's
yellow arrows under the car signal), `"four_lights"` (four white lights as a
T, Russian rules 6.8), `"t_lights"` (#1297: a letter T, red, yellow or
white, Australian Road Rules 274 to 278; for a city in the United States
whose light rail shows a T, name it there) or `"car_heads"` (no tram heads:
trams obey the car signals); or a table, `{ default = "bars", japan = { style = "arrows",
countries = { "JP" } } }`, taken for the ruleset's country, else the map's,
as `motorcycle_share` is (a country in two regions is an error). Left out,
the game's built-in regions choose: Japan's arrows, the United States' and
Canada's bars, Australia's and New Zealand's T lights, the four lights from Russia to Central Asia and the Baltic
states, else Europe's bars (design/TRAFFIC.md, "Tram signals"). The three
motorcycle rules (#935: `motorcycles_in_bus_lanes`, `motorcycle_parking`,
`motorcycle_filtering`) are each one value or a table by country, `{ default =
"stopped", germany = { rule = "none", countries = { "DE" } } }`, picked as
`motorcycle_share` is (a country in two regions is an error). A filtering rule
is `"none"`, `"stopped"` (past traffic up to 5 km/h) or `{ up_to = 50,
difference = 20 }`: past traffic going up to `up_to` km/h (5 to 130), at most
`difference` km/h faster than it (5 to 50, 20 when left out)
(design/TRAFFIC.md, "Motorcycles as motorcycles"). `busy_hour_share` (#1949, #1783)
is the share of a day's trips on the road in its busiest hour, for `cars` and for
`lorries` (vans too), each a number or such a table by country; each vehicle drawn
stands for those left out (design/TRAFFIC.md, "A vehicle stands for several"). No
source has been read yet for the shipped figures. `lorry_delivery_window` (hours, decimals for minutes; `to`
before `from` runs past midnight) is the window a district gets when the
players keep lorries to delivery hours there without giving their own
(docs/TRANSIT.md, "Freight"); left out, 07:00 to 11:00. A road class without `min_curve_radius` takes
it from the table at its design speed (or the next faster speed listed);
with neither, the standard R = V² / (127 (e + f)) with e = 0.07 and side
friction f falling from 0.16 at 40 km/h to 0.09 at 120 km/h. For a class
that names a `game_class`, a road curve tighter than that radius is refused
by the road tool unless the class is `urban`; on urban streets it is built,
and cars and buses slow on it to the design speed × √(R / R_min) (never
under 15 km/h). A road signed slower than its class's design speed is held
to the radius of its own limit (the class's radius × (limit / design)²).
The road class decides who may build the road: the player builds only
municipal classes and lobbies for the others. `game_class` names the game's
own kind of road the class governs (`local`, `collector`, `arterial`,
`rural`, `motorway` or `footway`): roads of that kind are held to its
`max_grade` and `min_clearance` when built (see [ROADS.md](ROADS.md),
"Heights and slopes"). The first class naming a kind wins; collectors and
footways no class names take the local street's limits, but a footway keeps
its own height under a bridge (`path_clearance` of the `bridges` table).

New roads of that kind get the class's `speed_limit`: a preset signed at
its kind's usual limit (50 km/h in town, 90 on rural and trunk roads, 120
on motorways) takes the class's instead. Presets signed otherwise (the
narrow street at 30, the expressway at 100), limits the player sets,
tunnel limits and the speeds of structures such as the Ponte 25 de Abril
keep their own, and roads already built keep theirs. Lorries, buses and
coaches keep to `heavy_speed_limit` where it is lower than the road's
limit (it defaults to `speed_limit`); a road signed lower holds for
everyone. Footways never take a class's limit. `bus_lane_speed_limit` and
`tram_speed_limit` (km/h, 0 by default: the road's) sign bus lanes and tram
track on roads of the class apart from the road (issue #923), for lanes with
no limit of their own; a road signed lower than its class holds them too. `design_speed` (defaulting
to `speed_limit`) does not change the signs: it sets the least curve radius.
`bus_stops` (true or false) says whether buses and trams may stop on roads of
that kind (the first of the two rules of a stop, [TRANSIT.md](TRANSIT.md),
"Where a bus stop may go"); left out, true except for the class whose
`game_class` is `motorway` (slip roads are motorway roads too). A road
preset's own `bus_stops` comes first ([MODDING.md](MODDING.md)).
`lorry_offside_ban_from` (2 to 8; left out or 0 for none) keeps lorries
(goods vehicles over 3.5 t) out of the overtaking lane of a road of that kind
with at least that many driving lanes one way: the leftmost where traffic
keeps right (Portugal's `autoestrada` and France's `autoroute`: 3). Routes and
lane changes for lorries then leave that lane alone (issue #166, see
design/TRAFFIC.md, "Lorries").
`link_max_grade`, `link_design_speed` (km/h) and `link_min_curve_radius` (metres) are
the class's slip roads' own limits (issue #1244): imported OSM `motorway_link`, `trunk_link`,
`primary_link` and other `*_link` ways keep their road's kind, but climb to `link_max_grade`
(left out: the class's `max_grade`), are designed for `link_design_speed` (left out: 60 km/h,
never above the class's `design_speed`) and curve to `link_min_curve_radius` (left out: the
standard radius of that speed).
`lamps` (`"lit"`, `"auto"` or `"dark"`) gives new roads of that kind their
street lamps (issue #1146): lit the whole way, automatic (lit through towns,
near junctions and in tunnels, dark across open country) or none. Left out,
the game's default: automatic for `rural`, `trunk` and `motorway`, lit for
streets, avenues and paths. A country that lights its whole motorways says
`lamps = "lit"` on its motorway class. The traffic table's
`lamp_junction_reach` (metres, 0 to 500, default 60) is how far from a
junction an automatic road is lit. Roads already built keep their lamps when
the ruleset changes; the road tool's lamp row has a one-click action that
gives every road its kind's lamps ([ROADS.md](ROADS.md), "Automatic street lamps").

### Bridges

```lua
bridges = {
  viaduct_from = 6.0,        -- metres above the ground from which a road goes on a bridge
  path_clearance = 2.7,      -- clear metres over a path for walking and cycling under a bridge
  path_max_grade = 0.0833,   -- the steepest such a path climbs on a bridge (1 in 12), steps left out
  min_span = 12, viaduct_spacing = 30, pier_margin = 2.0,   -- metres
  portal_clear = 29, portal_height = 15,                    -- metres between a portal's legs; the highest deck on one
  portal_beam = 0.097,       -- depth of its beam for each metre between its legs' middles, 1.6 m at least
  building_clearance = 2.5, freeboard = 1.0,                -- metres over roofs and still water
  per_metre_high = 60,       -- EUR per square metre of deck for each metre of pier height
  pier_heights = {           -- what a metre of the piers costs at that height against one of low piers
    { height = 10, factor = 1.0 }, { height = 15, factor = 1.11 }, { height = 20, factor = 1.34 }, { height = 25, factor = 1.49 },
  },
  rail_factor = 1.23, foot_factor = 1.57,                   -- a deck for trains, or for people on foot and cycles only, against a road's
  water_pier = 900000,       -- EUR per pier standing in water
  track_beam_span = 48, track_beam_width = 0.85,            -- a monorail's steel track beam: longest span, width of each, metres
  track_beam_depth = 3.3, track_beam_depth_least = 2.25,    -- its depth at that span, and at the least
  types = {                  -- max_span and main_span in metres, cost_per_m2 in EUR
    viaduct = { max_span = 50, cost_per_m2 = 2500 },
    girder = { max_span = 260, main_span = 80, cost_per_m2 = 3800 },
    arch = { max_span = 550, main_span = 150, cost_per_m2 = 5500 },
    cable_stayed = { max_span = 1100, main_span = 300, cost_per_m2 = 7000 },
    suspension = { max_span = 2000, main_span = 600, cost_per_m2 = 9500 },
    bascule = { max_span = 100, main_span = 60, cost_per_m2 = 12000 },   -- movable bridges (#39)
    swing = { max_span = 160, main_span = 80, cost_per_m2 = 10000 },
    vertical_lift = { max_span = 170, main_span = 100, cost_per_m2 = 13000 },
  },
  forms = {                  -- any design by its name (#1765); the first of each type has the type's
    suspension = { sag_ratio = 10, tower_share = 0.11 },
    stone_arch = { price_ratio = 0.2 },                     -- where labour is cheap and the stone is at hand
  },
  straight_within = 0.5,     -- metres a road may bow over a span and still be straight
  lines = {                  -- the pipes and cables a bridge carries (#1765)
    transmission_length = 100, transmission_span = 40,       -- metres: the 220 kV cable needs a bridge as long as the one, or a span as long as the other
    gas_under_closed_decks = false,                          -- whether a gas main may go under a deck with a closed box or fill
  },
  navigation = {             -- by width of water crossed: headroom and a channel free of piers
    { width = 25, clearance = 5.0, channel_share = 0.6, max_channel = 40 },
    { width = 80, clearance = 9.1, channel_share = 0.5, max_channel = 80 },
    { width = 300, clearance = 25, channel_share = 0.4, max_channel = 200 },
    { width = 1000, clearance = 45, channel_share = 0.3, max_channel = 300 },
  },
}
```

Every key is optional; the values above are the defaults (`BridgeRules.Default`).
`path_clearance` holds where no road class names `game_class = "footway"` (that
class's `min_clearance` holds then). Its default is the United Kingdom's: National
Highways CD 195, table E/4.35, asks 2.7 m over a cycle track in an underbridge
23 m long or more (2.4 m in a shorter one, 2.2 m at the very least); walkers alone
need 2.6 m there (CD 143, table E/1.3).
`path_max_grade` is the same manual's: National Highways CD 353 asks 1 in 20 of a
footbridge's ramps, allows 1 in 15 and, in extreme difficulty, 1 in 12, and permits
nothing steeper. On the ground a path keeps its class's `max_grade`.
`portal_clear` and `portal_height` bound the portals that carry a bridge over
the street it runs along. No design manual gives a limit; the defaults are the largest
built example with both figures published: the portal beam of the Mumbai to Ahmedabad high-speed
railway at Maninagar, Ahmedabad, 34 m long on piers about 15 m high (DeshGujarat,
8 April 2026), which leaves 29 m between two legs of the 2.5 m the game draws.
`track_beam_*` is the steel beam a straddle monorail runs on where its concrete beam is too short
(#1765), as Osaka Monorail's: up to 48 m as single spans, 2.25 to 3.3 m deep, beams 0.85 m wide (Osaka
Prefecture, pref.osaka.lg.jp, "track"; its continuous ones, up to 212 m, are not built in the game). No
price for one was found, so it costs what `girder` does for a deck as wide as its two beams (weak: the
game's own figure, not a source's).
`portal_beam` is the straddle bent of Indianapolis' North Split, 9 ft deep for a span
of about 93 ft (ASPIRE magazine, summer 2024).

`types` names the first design of each type, `forms` any design by its name
(`BridgeFormSpec.Key`: `viaduct`, `girder`, `arch`, `cable_stayed`,
`suspension`, `bascule`, `swing`, `vertical_lift` and those listed below); a
name the game does not have is an error. Both take the same keys:

| Key | Meaning |
| --- | --- |
| `max_span`, `main_span` | The longest span, and the usual one of a design the player chose, metres |
| `cost_per_m2`, `price_ratio` | EUR per square metre of deck at a short span; 0: `price_ratio` times the viaduct's |
| `long_span_share` | The share the price rises by at the longest span (0.5: half as much again) |
| `side_share` | A side span's length as a share of the main span; 0: the design asks for none |
| `depth_ratio`, `pier_depth_ratio` | The deck's depth is the span divided by this, at mid-span and over the piers; 0: the same at any span |
| `depth_least`, `depth_most` | Its least and greatest depth, metres |
| `rise_ratio`, `sag_ratio` | An arch's rise and a main cable's sag: the span divided by this |
| `rib_ratio` | How deep an arch's ribs are: the span divided by this; 0: not counted (the first arch) or a vault's own ring |
| `below_share` | The share of its rise by which an arch over the deck springs under the road (0 to 0.9) |
| `tower_share` | The height of pylons and towers over the deck, as a share of the span |
| `height_ratio`, `height_least` | The height of trusses or girders beside the deck over the road: the span divided by this, and the least, metres; 0: none. For the panel bridge `height_least` is the height of one storey of panels |
| `height_from_under` | The span divided by `height_ratio` counts from the deck's underside, not from the road |
| `tower_span` | The short span over each tower of a trestle, between two of the usual span, metres; 0: spans of one length |
| `least_width` | The least width of its deck, metres, however narrow the way on it: what is drawn, priced, kept up and kept clear of; 0: as wide as its way |
| `most_width`, `most_length` | The widest road it carries and the longest bridge from end to end, metres; 0: any |
| `setup_days` | Set-up of its site in days; 0: as its type |
| `upkeep_per_m2`, `upkeep_percent` | Yearly upkeep in EUR per square metre of deck, or, where that is 0, per cent of its price; both 0: as its type |
| `life_years` | Years it lasts; 0: as all bridges |
| `first_year` | The first year it can be built in; 0: always |
| `carries` | A list of `foot`, `road`, `tram`, `rail`, `high_speed`, `maglev`, `tube`, `monorail`, `funicular` (a design for `rail` that does not open carries one anyway), `canal`, `ground` (the first five) or `all` (all but `canal`) |
| `straight_only` | It carries only a road that is straight over its span |
| `deck_space` | What is under its deck, for the lines it carries: `open` (beams, trusses), `box` (a closed box) or `filled` (earth over an arch); left out: the design's own |
| `auto` | Whether the game picks it by itself where it is the cheapest that fits; `false`: only when the player asks |
| `pick_from`, `pick_until` | The years the game picks it in, for the player `first_year` counts; 0: no limit. One with a last year is not picked on a map without a year |
| `pick_least_span`, `pick_most_span` | The spans the game picks it for, metres; 0: any it can have. The most must not be below the least, also where one of them is the game's own |
| `pick_for` | As `carries`: the game picks it only for a road that carries nothing else; left out: as the game has it |
| `pick_first` | It goes before designs that are only cheaper |
| `bent_only` | It carries only a road that bows over its span, wholly beside the line between its ends (a tilting bridge) |
| `move_seconds` | For a span that opens: seconds it takes to open, and to shut; 0: as its type |

`navigation` replaces the whole list when given. How bridges use them is in
[ROADS.md](ROADS.md), "Bridges".

`lines` has only what a bridge has of its own ([ROADS.md](ROADS.md), "Utility lines on bridges"); the widths, prices and
days of the lines are the tunnels' (`tunnels.lines`). A large bridge, for the transmission cable, is that
of the Chinese general code for highway bridges ([JTG D60-2004](https://codeofchina.com/standard/JTGD60-2004.html),
table 1.0.11): 100 m or more in all, or a span of 40 m or more. No code says over which bridges a 220 kV cable may go; built
examples are all far longer (Auckland Harbour Bridge, [Jicable 2015](https://jicable.org/TOUT_JICABLE_FIRST_PAGE/2015/2015-D3-1_page1.pdf)).
That gas goes only under open decks is the game's own rule: real rules differ by country (Hawaii allows
a pipe of up to 6 inches inside a box girder, Haw. Code R. 19-105-13), so `gas_under_closed_decks` turns it off.
Lines at a span that opens lie under the channel, as
[submarine cables at movable bridges](https://heavymovablestructures.org/wp-content/uploads/2017/12/11SubCableHMS2.pdf) do;
no source was found for what that adds to the price, so it adds nothing.

#### Where the figures of the bridges are from

The first design of each type has the figures the game always had. The others (#1765) have only figures from a source
somebody opened and read. "Weak" marks one that rests on an encyclopedia, a newspaper, a maker's own word, or a stand-in
from another design, and is used only where there is nothing better.

- **Prices** are multiples of a prestressed beam bridge, which is the game's plain viaduct (1.0, EUR 2,500 a square
  metre), because the sources are in many currencies and years: `cost_per_m2` 0 takes `price_ratio` times the viaduct's
  price in the same ruleset. Where one table has both, the ratio is that table's, the newest first; else it goes through
  a third design that both were measured against. They do not rise with the span (`long_span_share` 0).
- **The longest span** is the top of the range the design is built for, not the record. **The usual span** is the middle of
  that range where no source names one.
- **Upkeep** is a share of the price a year and **life** in years, from the German rules for paying off a bridge's upkeep
  ([ABBV]) where they have the kind. They do not hold for spans that open, which have their type's.
- **Set-up** is the whole time a source gives for one bridge, less what the game's own rates take for that bridge's deck
  and piers; where the source does not give its size, the design has its type's.
- **First years** without a number of their own are what the source on the design says; those of the steel arch, the tied
  arch and the self-anchored bridge rest on an encyclopedia (weak).
- **Floors** of designs without a sourced depth are as deep as the viaduct's deck, 1.5 m.
- Railways 1.23: 387.70 against 314.10 EUR/m² for the same kind of deck, Spain ([122]). Foot and cycle bridges 1.57:
  550 against 350 USD/sq ft, Washington State, April 2025; others have 1.09 and 1.93 ([123]). For trams and light rail
  no source gives a clean ratio, so they pay what a road pays. Tall piers: material for a metre of a solid pier costs
  12,899, 14,347, 17,252 and 19,169 at 10, 15, 20 and 25 m of height, that is 1, 1.11, 1.34 and 1.49; over 25 m a
  hollow one is cheaper, and the last holds ([124], [124]).

- `concrete_slab`: Price 1.12: 241.36 against 215.90 USD/sq ft, slabs and prestressed girders over streams in
  Wisconsin, 2025 ([1], [1]). Spans 5 to 18 m ([2], [3]), usual 12, the middle. Depth 1/25 ([4]). Upkeep 0.8 %, 70
  years ([5]).
- `rigid_frame`: Price 1.085: the middle of 1.06 and 1.11, frames against other concrete bridges at the same two
  places, Swedish estimates of 2020 ([6]). Spans to 21 m ([7]), usual 16, from 11 ([8] weak). Depth 1/28 in the
  middle, 1/15 at the legs ([9]). Set-up 230 days: 8 months ([10]) less 13 days for a deck of 170 m². Upkeep 0.6 %, 70
  years ([5]). From 1922, the first in the United States.
- `integral_beam`: Price 0.835: 4,155,879 USD as bid, 821,000 less than with joints ([11]). At most 183 m from end to
  end ([12]). Upkeep 0.6 %, 70 years ([5]). Span, piers and depth are the viaduct's.
- `plate_girder`: Price 1.143: 400 against 350 USD/sq ft, medians of Washington State over water, April 2025 ([3],
  [3]); the same site gave 1.03 to 1.13 ([13]). Spans to 122 m ([4]), usual 55, the middle of 18 to 91 ([14]). Depth
  1/40, over piers 1/20 ([4]). Upkeep 1.2 %, 70 years ([5]). From 1846 ([15]).
- `half_through_girder`: No price by this name: the plate girder's, times the railway factor (weak). Spans 6 to 50 m
  ([16]), usual 28, the middle. Floor 1.3 m deep from the rail ([16]). Girders 1/12 of the span deep from the floor's
  underside, the deeper end of the 1/12 to 1/15 of railway girders under a deck ([16]; weak, a stand-in), and at least
  0.3 m over the rail, where they hold a train that left it ([16]). Upkeep 1.5 %, 100 years ([5]).
- `box_girder`: Price 1.143: 400 against 350 USD/sq ft, Washington State, April 2025 ([3]). Spans 30 to 76 m ([14]),
  usual 53, the middle. Depth 1/25 ([4]). Upkeep 1.3 %, 70 years ([5]).
- `cantilever_box`: Price 2.25: the middle of 750 to 1,500 against the middle of 400 to 600 USD/sq ft, Alaska 2023
  ([17], [17]). Florida had 1.57 to 1.60 in 2003 ([18]). Spans 61 to 213 m ([4]), usual 137, the middle; the longest
  of concrete is 301 ([19]). Depth 1/50, over piers 1/20 ([4]). Upkeep as the box girder ([5]). From 1952 ([20]).
- `segmental_box`: No ratio in one table: the cast box girder's price (weak). Spans 24 to 38 m ([21]), usual 31, the
  middle. Depth 1/21, between 1/18 and 1/25 ([22]). Upkeep as the box girder ([5]).
- `steel_trestle`: Price 1.73: 2.31 times a timber trestle, per metre of track ([23]), times its 0.75. Girders of 24.4
  m between towers 12.2 m long ([24]), at most 30.1 ([25]). Depth 1/8.9, legs leaning 1 in 8 ([24]). Upkeep as a steel deck, 1.5 %, 100 years ([5]).
  From 1882.
- `timber_trestle`: Price 0.75: the middle of 250 to 500 against the middle of 400 to 600 USD/sq ft, Alaska 2023
  ([17], [17]). Posts 3.7 to 4.9 m apart under a railway ([26]), 6 to 9 under a road ([27]); usual 6. Depth as timber
  beams. 40 years, treated ([27]); upkeep 1.3 % as timber beams ([28]).
- `timber_beam`: Price 0.75, as above ([17], [17]). Glued beams to 24 m ([27]), usual 14, the middle from the 4.6 of
  sawn ones ([27]). Depth 1/18.8 ([27]). Upkeep 1.3 % for planning ([28]), 50 years ([29]).
- `green_bridge`: Price 0.381: 915 EUR/m² on average for 66 in Germany, December 2014 ([30]), against 2,400 for a
  concrete bridge of 500 m² or more there in the same year ([BBSR]). Two spans of 25.25 m ([31]). Set-up 470 days: 18
  months ([32]) less 77 for 2,964 m². Upkeep 0.6 %, 70 years ([5]). From the 1950s. At least
  20 m wide, better 40 to 50 ([129]).
- `canal_bridge_concrete`: Price 1.28: 1,266 EUR/m² ([33]) against 989 for a prestressed box girder of about the same
  years ([34] weak). Piers 36 m apart ([33]), at most 40, depth 1/9 ([35], [35]). Set-up 1,400 days: 60 months ([33])
  less 420 for 22,908 m². Upkeep as a prestressed deck, 1.3 %, 70 years ([5]). From 1914. Both canal bridges are never
  shallower than the water of their class of boats divided by 0.52, whatever `depth_least` says. Cross beams 4.5 m apart, round columns ([33]).
- `canal_bridge_steel`: Price 3.33: 3,293 EUR/m² ([36]) against the same 989 ([34] weak). Spans of 36.5 to 54.4 m
  ([37]), usual 45, at most 106.2 ([36]). Depth 1/13 ([38] weak). Set-up 310 days: 63 months ([36]) less 1,614 for
  39,474 m². Upkeep as a steel deck, 1.5 %, 100 years ([5]).
- `stress_ribbon`: Price 1.62, for people on foot: 4,040 EUR/m², the middle of 3,617 and 4,470 ([39], [40]), against
  2,500; the years differ (weak). Spans to 101 m ([41]), usual 85 ([42]). Depth 1/248, sag 1/50 ([41], [43]). Upkeep
  1.3 %, 70 years ([5]). From 1965.
- `floating`: Price 2.71: 10,218 USD/m², a lower bound of about 2016 ([44] weak), against 3,770 in the same state in
  2025 ([3]). Pontoons 113 to 120 m apart ([45], [46]). Depth 1/21 ([45]). 75 years ([47] weak). Upkeep as its type.
- `deck_truss`: Price 1.286: 450 against 350 USD/sq ft, steel trusses and prestressed girders over water, Washington
  State, April 2025 ([48], [3]). Spans 91 to 213 m ([48]), usual 152, the middle. Depth 1/10, diagonals of 50 to 60
  degrees ([49], [49]). Upkeep as steel with a concrete deck, 1.2 %, 70 years ([5]).
- `pony_truss`: Price 1.31: 1.15 times a steel beam bridge ([50]), times its 1.143. Spans 15 to 30 m ([51]), usual 22,
  the middle. Height 1/9, between 1/8 and 1/9.75 ([52], [53]). At most 15 m wide ([54]). 75 years ([50]); upkeep as
  steel with a concrete deck ([5]).
- `through_truss`: Price 1.286, as the deck truss ([48], [3]). Spans to 213 m ([48]), the longest is 400 ([55]); usual
  45, the middle of 24 to 67 ([51], [51]). Parallel chords to 51 m, curved over it, bays cut in half over 67 ([51],
  [51], [51]). Height 1/10 ([49]), at least the 7.6 m of a short one ([53]). Set-up 180 days: 7 months for a span of
  36 m ([56]) less 30 for 288 m². Upkeep as steel with a concrete deck ([5]).
- `double_deck_truss`: No price of its own: a steel truss's 1.286 ([48]) (weak). Spans 125 to 150 m ([57]), usual 137.
  Depth 1/11, between 1/10 and 1/11.8 ([58], [59]). Upkeep as above ([5]).
- `cantilever_truss`: No present price: a steel truss's 1.286 ([48]), which stops at 213 m (weak); half as much again
  at the longest span, as the game's other long bridges. Spans to 549 m ([60]), usual 440, the middle from 334 ([61]).
  Towers 0.195 of the span, between 0.18 and 0.21 ([62], [63]); arms 0.36, between 0.32 and 0.40 ([64], [62]). The
  part hung between them 195 of 549 m ([64]), as high as a through truss of that length. Upkeep as above ([5]). From 1890, the oldest in the source.
- `panel_bridge`: Price 0.959: 5.23 against 7.01 million CAD for a steel truss at the same place ([65]), times its
  1.286. Spans to 61 m ([66]), usual 35, the middle from 9 ([67]). Panels 3.05 by 1.5 m ([67], [66]): one on each side
  to 9 m, two side by side to 24, three to 34, two by two storeys to 40, three by two to 46, over it three by three,
  the most for load class 40 ([67]). At most 9.15 m
  wide. Set-up 45 days: 2.5 months ([68]) less 30. 75 years ([65]); upkeep as a steel deck, 1.5 % ([5]).
- `covered_bridge`: Price 1.10 times a modern bridge ([69]). Spans 36 to 51 m ([69]), usual 43, the middle. Height
  of the trusses from their lower chord 1/5.5, at least 6.1 m ([70]), kept free over the road; the roof is drawn 2.4 m
  higher. Set-up 585 days: 24 months ([71]) less 145 for 2,904 m². Upkeep 2.0 %, 60 years ([5]).
  From 1820, the year of the Town patent.
- `glulam_truss`: Price 0.857: two thirds of a steel superstructure ([72]), times the steel truss's 1.286. Spans 28 to
  71 m ([73]), usual 49, the middle. Height 1/10 ([74]), at least 7.6 m as a steel one. Upkeep 1.3 % for planning
  ([28]), 80 years ([28]). From the mid-1990s.
- `stone_arch`: Price 1.75: the middle of 1.5 as estimated and 2.0 as built, Norway 1999 ([75]). Where labour is cheap
  and the stone is at hand it is 0.15 to 0.20 ([76]): a ruleset for such a place says so. Spans to 40 m ([77]), usual
  16, between 13.7 and 17.7 ([78] weak, [79] weak). Rise 1/5 ([80]). Upkeep 0.6 %, 130 years ([5]). Ring 0.57 m at a
  span of 10 m and 0.90 at 20 ([80]); piers 1.8 m thick at the springing for 13.7 m ([78] weak).
- `brick_arch`: No price in our time: the stone arch's (weak). Span 18.1 m, rise 8.38, ring 0.84 ([81]), at most 19.2
  ([82] weak). Set-up 485 days: 24 months ([81]) less 246 for 1,484 m² on 12 piers. Upkeep 0.6 %, 130 years ([5]).
  Piers 1.68 m thick at the springing and 2.80 at the foundation, 23.6 m lower ([81]).
- `concrete_deck_arch`: Price 1.92: the middle of 1.83 and 2.0 ([83]). Spans 40 to 150 m ([84]), usual 95, the middle;
  the longest is 600 ([85]). Rise 1/6 ([86]). Upkeep 0.5 %, 110 years, as a vault of reinforced concrete ([ABBV]).
  Ribs 1/72 at the crown ([130] weak).
- `steel_deck_arch`: Price 1.429: 500 against 350 USD/sq ft, Washington State, April 2025 ([48], [3]). Spans 61 to 549
  m ([87]), usual 305, the middle. Rise 0.18, between 0.16 and 0.2 ([88]). Set-up 260 days: 40 months ([89]) less 953
  for 19,500 m². Upkeep as steel with a concrete deck ([5]). From 1874.
  Ribs 1/60, between 1/57 and 1/63 ([88]); trusses from about 305 m up ([87]), a quarter deeper ([88]).
- `half_through_arch`: Price 2.42: the middle of 2.33 and 2.5 ([83]). Spans to 400 m ([86]), usual 242, the middle
  from 84 ([90]); the longest is 560 ([91]). Rise 1/4.5, between 1/4 and 1/5 ([86]). Upkeep as above ([5]). Ribs
  1/100: 3.0 m on 300 m ([86]). 0.4 of the rise under the road: worked out from the heights of the arch and of the
  headroom of two bridges, which put it between 0.36 and 0.49 ([131] weak, [132] weak).
- `tied_arch`: Price 2.42: the middle of 2.33 and 2.5 ([83]). Spans 137 to 274 m ([87]), usual 205, the middle. Rise
  0.2 ([88]). Set-up 660 days: 30 months ([92]) less 252 for 4,872 m². Upkeep as above ([5]). From 1849. Ribs 1/105: 1.2 to 1.8 m on 158 m
  ([133]). Tie 1/84 as drawn ([134]).
- `network_arch`: Price as the tied arch: what was built cost about the same ([93], [93]); that it saves 35 to 45 % is
  its inventor's opinion ([94] weak). Spans 80 to 170 m ([95]), usual 125, the middle. Rise 0.175 ([96]). Upkeep as
  above ([5]). From 1964 ([94]). Rib and tie together 1/72 ([96]): 1/150 and 1/138.
- `glulam_arch`: No ratio: the glued timber truss's price (weak). Spans to 61 m, usual 42 from 24 ([27]). Rise 1/6,
  between 1/7 and 1/5 ([97]). Upkeep 1.3 %, 80 years ([28], [28]). From the late 1940s. Ribs 1/45, between 1/50 and
  1/40 ([97]).
- `extradosed`: Price 1.87: 1.23 times a girder bridge at the same place ([98]), which there is a long one: times the
  1.52 of the game's own girder. Spans 61 to 183 m, on average 134 ([98]). Tower 1/7.7 ([98]). Depth 1/50, over the
  towers 1/30 ([98]). Upkeep 1.1 % as a deck with outer tendons ([5]), 75 years ([98]). From 1994.
- `one_pylon`: Price as the game's cable-stayed bridge, 2.8, inside the 2.5 to 3.3 of all of them ([17]). Spans 184 to
  303 m ([99] weak, [100] weak), usual 244, the middle. Pylon 0.38 of the span, between 0.28 and 0.49 ([100] weak,
  [101] weak). Depth 1/127 ([101] weak).
- `several_pylons`: Price as above ([17]). Spans 342 to 650 m ([102] weak), usual 496, the middle. Pylons 0.25 ([102]
  weak); end spans 0.6 of a main one.
- `self_anchored`: Price 2.94: 1.31 times a concrete box viaduct at the same place ([103]), which there is one of long
  spans: times the 2.25 of the cantilevered box. The source puts it over a cable-stayed bridge ([104]), and so does
  this. Spans 110 to 328 m ([105]), usual 219, the middle. Sag 1/6.5, between 1/8 and 1/5 ([104]). Depth 1/95 ([104]).
  Upkeep 1.5 %, 100 years ([5]). From 1859.
- `suspension_footbridge`: Price 1.49, for people on foot: 3,714 EUR/m² ([106] weak) against 2,500; the years differ
  (weak). A plain one in Ethiopia cost 755 USD/m² ([107]). Spans to 120 m ([108]), usual 85 ([107]). Sag 1/9.5,
  between 1/8 and 1/11 ([109]). 50 years ([109]); upkeep 2.5 % as an open timber deck ([5]).
- `single_bascule`: Price 5.0: over 2,500 USD/sq ft for any span that opens ([17]) against the middle of 400 to 600,
  Alaska 2023 ([17]). The machinery is in it and the game adds its own to that, which brings a span of 60 m to about 7:
  inside the 4.2 to 14 of the sources ([110]). Spans 3 to 61 m ([111]), usual 32, the middle. 75 years ([112]). Upkeep
  as its type. Moves in 70 seconds, the most a leaf may need in normal use ([110]).
- `rolling_bascule`: Price as above. Most to 30 m, up to 61 ([111]). 120 years (the Gull Wing in Lowestoft: Suffolk
  County Council, presentation of 8 May 2024). From 1893. Moves in 116 seconds, as the Gull Wing going up (the same
  presentation).
- `double_swing`: Price as the game's swing bridge: 18,770 and 24,100 USD/m² for two arms, 21,585 for one, in the same
  study ([113], [113]). Between pivots 130 to 340 m ([114], [115]), usual 235, the middle. Trusses 1/5.67 of the span
  between pivots high over them: 60 against 340 m ([115]). Turns in 12 minutes ([115]).
- `retractable`: Price as the single bascule ([17]). Spans 19 to 50 m ([116] weak, [117]), usual 35, the middle. Moves
  in a minute ([135]).
- `folding`: Price as the single bascule ([17]). Span 26 m ([118]). From 1891. Moves in 2 minutes ([118]).
- `curling`: Price as the single bascule ([17]). Span 12 m ([119]). From 2004. Moves in 2.5 minutes, the middle of 2 and
  3 ([136] weak).
- `tilt`: Price as the single bascule ([17]). Span 105 m ([120]). From 2001. Turns 40 degrees ([137]) in 4 minutes
  ([138] weak). The top of its arch is 0.48 of the span over the water ([139] weak: only seen quoted). Its deck's depth
  is the stress ribbon's (weak).
- `floating_draw`: No present price: the floating bridge's, with the machinery the game adds (weak). Opens 183 m
  ([121]). 75 years as the floating bridge ([47] weak). Moves as its type: no source gives its time.

##### When the game picks a design

- Prestressed beams (`viaduct`, `integral_beam`) from 1938, the first bridge of precast ones in Germany ([125]).
- `concrete_slab` first of all up to 12.2 m: "most economical type of bridge for spans up to 40 ft" ([2]); from 1910,
  the oldest that North Carolina's survey of historic bridges found ([126]).
- `stone_arch` first up to 1900: no viaducts of masonry were built in Britain after it, as they took too much labour
  ([127]).
- `cable_stayed` and `one_pylon` from 1956, the Strömsund Bridge, "considered to be the world's first large cable-stayed
  bridge of the modern type" ([128] weak).
- `cantilever_truss` up to 1979: 45 of the 61 longest cantilever bridges, of steel and concrete, were open by then
  ([61] weak).
- `deck_truss` from 91 m, the shortest of its range in the price table ([48]).
- The other designs have no years or spans of their own beyond those above. Which are for paths only, which open, and
  which wait for the player to ask is the game's choice, not a figure (docs/ROADS.md, "The game's own pick").

Left out, for want of a price or of anything in the game that would use them: the submersible bridge and the concrete
trough for a metro (no price), the transporter bridge (it has no deck, and its cost is known only per metre of span), the
pipe bridge (priced per metre; pipes are not on roads), and canal bridges of masonry and cast iron (no price to set
against another bridge's).

Sources:

1. <https://wisconsindot.gov/dtsdManuals/strct/manuals/bridge/ch5.pdf>
2. <https://dot.ca.gov/-/media/dot-media/programs/engineering/documents/caamendments/112026aashto_section-2-a11y.pdf>
3. <https://wsdot.wa.gov/publications/manuals/fulltext/M23-50/Chapter12.pdf>
4. <https://www.wsdot.wa.gov/publications/manuals/fulltext/M23-50/BDM.pdf>
5. <https://www.gesetze-im-internet.de/abbv/anlage.html>
6. <https://bransch.trafikverket.se/contentassets/601b8913ed504aab8d08278291951957/broskisser/borlange_djuras_vp_bilaga_lccanalys_bro_djurmo.pdf>
7. <https://www.roads.maryland.gov/OPPEN/IX-RgdFr.pdf>
8. <https://en.wikipedia.org/wiki/Rigid-frame_bridge>
9. <https://www.tac-atc.ca/wp-content/uploads/RBR-of-Concrete-Rigid-Frame-Structures.pdf>
10. <https://bransch.trafikverket.se/contentassets/601b8913ed504aab8d08278291951957/vagplan/borlange_djuras_vp_pm_byggnadsverk.pdf>
11. <https://www.bscesjournal.org/wp-content/uploads/BSCES-Civil-Engineering-Practice-Summer-2021-06.pdf>
12. <https://www.in.gov/dot/div/contracts/design/lrfd/14_Section%207.1_Integral%20Abutments(E).PDF>
13. <https://seattle.gov/documents/departments/sdot/bridgestairsprogram/bridges/magnolia/magstructuretypematrix_v11.pdf>
14. <https://dot.ca.gov/-/media/dot-media/programs/local-assistance/documents/hbp/2024/comp-br-costs-2022.pdf>
15. <https://www.roads.maryland.gov/OPPEN/VII-HD_1.pdf>
16. <https://www.SteelConstruction.info/images/e/e0/SCI_P318.pdf>
17. <https://dot.alaska.gov/stwddes/desbridge/assets/pdf/manual/ch8.pdf>
18. <https://www.fdot.gov/docs/default-source/structures/Manuals/SDG-Mar-2003.pdf>
19. <https://www.roadsbridges.com/bridges/article/10646556/international-bridges-long-standing>
20. <https://piles.cerema.fr/IMG/pdf/ponts_en_bp_construits_par_encorbellements_successifs_btno7_1972_cle5473c4.pdf>
21. <https://static.elsevier.es/congresoACHE2017/pon122.pdf>
22. <https://library.ctr.utexas.edu/digitized/texasarchive/phase1/121-3-chr.pdf>
23. <https://udspace.udel.edu/server/api/core/bitstreams/ecb82d40-03ee-4777-9800-3dd44bd0878d/content>
24. <https://www.american-rails.com/moodna-viaduct.html>
25. <https://en.wikipedia.org/wiki/Lethbridge_Viaduct>
26. <https://distantreader.org/stacks/trust/uc2/uc2_ark+=13960=t0js9jm37.txt>
27. <https://webarchive.library.unt.edu/eot2008/20081204192604mp_/http://www.fpl.fs.fed.us/wit/documents/em7700_8/em7700_8_chapter02.pdf>
28. <https://faculty.lsu.edu/vlosky/listserv/2020/20200115-viability-of-modern-timber-highway-bridges.pdf>
29. <https://cwims.intrans.iastate.edu/wp-content/uploads/2021/11/cost_competitive_timber_bridge_designs_t2.pdf>
30. <https://kleineanfragen.de/bundestag/18/3579-gruene-infrastruktur-nutzen-fuer-mensch-und-tier.pdf>
31. <https://www.autobahn.de/planen-bauen/projekt/gruenbruecke-oberhaid>
32. <https://www.fritz-spieker.de/referenzen/bruecken-und-troege/gruenbruecke-bei-koenigsforst.html>
33. <https://www.greisch.com/?p=128648>
34. <https://de.wikipedia.org/wiki/Talbr%C3%BCcke_Wiesental>
35. <http://e-ache.com/modules/ache/ficheros/Realizaciones/Obra41.pdf>
36. <https://www.wna-magdeburg.wsv.de/Webs/WNA/WNA-Magdeburg/DE/Projekte/03_Bauwerke-Anlagen/01_Bruecken/Kanalbruecke/Daten_KB.html>
37. <https://www.wsa-mittellandkanal-elbe-seitenkanal.wsv.de/Webs/WSA/Mittellandkanal-ESK/DE/Wasserstrassen/BauwerkeAnlagen/Kanalbruecken/kanalbruecken_node.html>
38. <https://de.wikipedia.org/wiki/Kanalbr%C3%BCcke_Magdeburg>
39. <http://e-ache.com/modules/ache/ficheros/Realizaciones/Obra67.pdf>
40. <https://cemento-hormigon.com/realizaciones/pasarela-peatonal-pedro-gomez-bosque-sobre-el-rio-pisuerga-en-la-ciudad-de-valladolid-un-nuevo-record-de-longitud-en-pasarelas-colgadas-de-banda-tesa/>
41. <https://sdrp.org/david-kreitzer-lake-hodges-bike-ped-bridge/>
42. <https://ceippedrogomezbosque.centros.educa.jcyl.es/aula/archivos/repositorio/0/114/Pasarela_peatonal_Pedro_Gomez_Bosque.pdf>
43. <https://www.avcr.cz/export/sites/avcr.cz/cs/veda-a-vyzkum/.content/dsc/dsc-teze/stransky_teze_dsc.pdf>
44. <https://wsdot.wa.gov/construction-planning/search-projects/sr-520-floating-bridge-and-landings-project>
45. <https://www.aaj.no/prosjekt/nordhordlandsbrua-2/>
46. <https://norconsult.com/projects/bjoernafjorden-floating-bridge/>
47. <https://en.wikipedia.org/wiki/Evergreen_Point_Floating_Bridge>
48. <https://www.wsdot.wa.gov/publications/manuals/fulltext/M23-50/Chapter12.pdf>
49. <https://nitsri.ac.in/Department/Civil>
50. <https://www.bridgewater.vt.gov/vertical/sites/%7B562C3348-6A49-4470-9BE0-69A4BB072D18%7D/uploads/February_10_2026_Selectboard_Meeting_Minutes_.pdf>
51. <https://www.roads.maryland.gov/OPPEN/V-P1900.pdf>
52. <https://tile.loc.gov/storage-services/master/pnp/habshaer/mi/mi0400/mi0470/data/mi0470data.pdf>
53. <https://tile.loc.gov/storage-services/master/pnp/habshaer/tx/tx0700/tx0798/data/tx0798data.pdf>
54. <https://www.conteches.com/knowledge-center/archived-pdh-articles/specifying-a-vehicular-prefabricated-steel-truss-bridge/>
55. <https://en.wikipedia.org/wiki/Ikitsuki_Bridge>
56. <https://en.wikipedia.org/wiki/Milton%E2%80%93Madison_Bridge>
57. <https://en.wikipedia.org/wiki/Padma_Bridge>
58. <https://www.devconbd.com/case-studies/pmb-padma-multi-purpose-bridge/>
59. <https://www.dsd-steel.com/en/projekt-bogibeel-bridge-over-the-brahmaputra-94-referenzen-0>
60. <https://www.canada.ca/en/housing-infrastructure-communities/news/2021/04/did-you-know.html>
61. <https://en.wikipedia.org/wiki/List_of_longest_cantilever_bridge_spans>
62. <https://en.wikipedia.org/wiki/Forth_Bridge>
63. <https://en.wikipedia.org/wiki/Howrah_Bridge>
64. <https://en.wikipedia.org/wiki/Quebec_Bridge>
65. <https://www.toronto.ca/legdocs/mmis/2025/ie/bgrd/backgroundfile-254868.pdf>
66. <https://grse.in/engineering/files/Engineering.pdf>
67. <https://www.cmea-agmc.ca/sites/default/files/bailey_bridge_primer_v2_0.pdf>
68. <https://www.onmanorama.com/news/kerala/2024/08/01/wayanad-landslide-army-constructs-bailey-bridge-in-chooralmala.html>
69. <https://www.intrans.iastate.edu/wp-content/uploads/sites/12/2019/03/ID_65_Pierce.pdf>
70. <https://www.govinfo.gov/content/pkg/GOVPUB-I29-PURL-gpo123315/pdf/GOVPUB-I29-PURL-gpo123315.pdf>
71. <https://en.wikipedia.org/wiki/Smolen%E2%80%93Gulf_Bridge>
72. <https://www.bridgeweb.com/Timber-takes-the-stage/402>
73. <https://puuinfo.ee/images/pdf/ettekanded/PuitHhomseElukeskkonnaVoti_2011_3_Holmestad.pdf>
74. <https://www.swedishwood.com/siteassets/5-publikationer/pdfer/glulamhandbook1-240508.pdf>
75. <https://nvfnorden.org/wp-content/uploads/2024/11/Stipend_Norway_Stone_Arch_Bridge.pdf>
76. <https://www.enabel.be/stone-arch-bridges-in-tanzania/>
77. <https://www.standardsforhighways.co.uk/tses/attachments/60408791-605b-45d7-980b-dfc570ee60f3>
78. <https://en.wikipedia.org/wiki/Ribblehead_Viaduct>
79. <https://en.wikipedia.org/wiki/Thomas_Viaduct>
80. <https://bridgeukraine.org/wp-content/uploads/2025/08/Manual-stone-arch-bridges.pdf>
81. <https://eprints.whiterose.ac.uk/id/eprint/42881/5/GC-074.pdf>
82. <https://en.wikipedia.org/wiki/Stockport_Viaduct>
83. <https://ddot.dc.gov/sites/default/files/dc/sites/ddot/publication/attachments/Appendix%20E_Bridge%20and%20Tunnel%20Concept%20Report%20B.pdf>
84. <https://www.partnershipborderstudy.com/pdf/Arch%20Bridges_2.pdf>
85. <https://journal.hep.com.cn/fsce/EN/10.1007/s11709-026-1270-3>
86. <https://arch-bridges.fzu.edu.cn/__local/E/04/FE/CCB188EEC1CCA754C03B6ACAAE4_41771514_47EA3.pdf?e=.pdf>
87. <https://rosap.ntl.bts.gov/view/dot/49744/dot_49744_DS1.pdf>
88. <https://pdfcoffee.com/steel-and-concrete-arch-bridges-design-8-pdf-free.html>
89. <https://web.archive.org/web/2024/https://www.nps.gov/neri/planyourvisit/nrgbridge.htm>
90. <https://www.aisc.org/media/2gqlqk41/khalil-2012-wsbs-final.pdf>
91. <https://www.engineering.org.cn/engi/EN/10.1016/j.eng.2024.05.019>
92. <https://www.afgc.asso.fr/app/uploads/2016/10/04-A-link-between-Germany-and-France-The-new-bridge-on-the-Rhine.pdf>
93. <https://cms8.revize.com/revize/cedarrapids/Purchasing/2017/Other%20Dept%20Projects/3316400%208th%20Ave%20Bridge%20Replacement/3316400%20Attachment%201%20-%208th%20Avenue%20Bridge%20Replacement.pdf>
94. <https://caminstech.upc.edu/sites/default/files/Reduce%20Costs%20by%20Building%20Optimal%20Network%20Arches.pdf>
95. <https://fenix.tecnico.ulisboa.pt/downloadFile/395146017000/Design_and_Analysis_of_a_Network_Arch_Bridge.pdf>
96. <https://www.mdpi.com/2076-3417/13/19/10966>
97. <https://repositorium.uminho.pt/server/api/core/bitstreams/7a48de19-ef2b-499b-8720-d22c1c967316/content>
98. <https://rosap.ntl.bts.gov/view/dot/38807/dot_38807_DS1.pdf>
99. <https://en.wikipedia.org/wiki/Margaret_Hunt_Hill_Bridge>
100. <https://en.wikipedia.org/wiki/Most_SNP>
101. <https://en.wikipedia.org/wiki/Erasmusbrug>
102. <https://en.wikipedia.org/wiki/Millau_Viaduct>
103. <https://www.lao.ca.gov/2005/toll_bridge/toll_bridges_012405.pdf>
104. <https://repository.tudelft.nl/file/File_34c962eb-1b7e-4689-a5ee-cfaaee6068e4>
105. <https://www.structuremag.org/article/efficiency-and-economy-in-bridge-and-building-structures-2/>
106. <https://en.wikipedia.org/wiki/Arouca_516>
107. <https://assets.publishing.service.gov.uk/media/57a08b23e5274a31e00009c6/AFCAP-GEN-04-Trail-Bridge-Capacity-Building-Ethiopia.pdf>
108. <https://assets.publishing.service.gov.uk/media/57a08ad5e5274a27b20007c7/Design-Manual-for-Low-Volume-Roads-Part-F.pdf>
109. <https://assets.publishing.service.gov.uk/media/57a08ccced915d622c0015a9/R8133.pdf>
110. <https://fdotwww.blob.core.windows.net/sitefinity/docs/default-source/structures/structuresmanual/currentrelease/2022/vol1sdg.pdf>
111. <https://heavymovablestructures.org/wp-content/uploads/2017/12/00826.pdf>
112. <https://www.constructiondive.com/news/lane-spc-complete-bronx-bridge-replacement/807959/>
113. <https://dot.alaska.gov/sereg/projects/gravina_access/assets/App_S_Movable_Report.pdf>
114. <https://www.asce.org/publications-and-news/civil-engineering-source/civil-engineering-magazine/issues/magazine-issue/article/2026/05/scotlands-renfrew-bridge-is-a-stunning-display-of-innovative-engineering>
115. <https://heavymovablestructures.org/wp-content/uploads/2017/12/00824.pdf>
116. <https://en.wikipedia.org/wiki/Carroll_Street_Bridge>
117. <https://www.e-architect.com/copenhagen/inner-harbour-bridge-in-copenhagen>
118. <https://www.sbp.de/en/project/three-segment-folding-bridge-kieler-hoern/>
119. <https://www.e-architect.com/london/rolling-bridge>
120. <https://newsteelconstruction.com/wp/the-gateshead-millennium-bridge>
121. <https://heavymovablestructures.org/wp-content/uploads/2017/12/Ten7.pdf>
122. <https://victoryepes.blogs.upv.es/wp-content/uploads/2018/12/Yepes-et-al-2011.pdf>
123. <https://wisconsindot.gov/dtsdManuals/strct/manuals/bridge/utxt1-15.pdf>
124. <https://etd.aau.edu.et/bitstreams/37202601-79a9-42a7-bb32-20ec6453a718/download>
125. <https://www.wf-ib.de/en/about-us/history/from-1910/1938/the-first-german-bridge-with-prestressed-precast-beams>
126. <https://www.ncdot.gov/initiatives-policies/Transportation/bridges/historic-bridges/bridge-types/Pages/reinforced-slab.aspx>
127. <https://arch-bridges.fzu.edu.cn/__local/5/63/12/8DC7E0973B3B89AE2112F044692_A410987B_1B0932.pdf?e=.pdf>
128. <https://en.wikipedia.org/wiki/Str%C3%B6msund_Bridge>
129. <https://www.eastleigh.gov.uk/media/6728/ed64-necr181_edition_1_greenbridges.pdf>
130. <https://en.wikipedia.org/wiki/Bixby_Bridge>
131. <https://en.wikipedia.org/wiki/Lupu_Bridge>
132. <https://en.wikipedia.org/wiki/Sydney_Harbour_Bridge>
133. <https://oklahoma.gov/content/dam/ok/en/odot/progress-and-performance/federal-grants/bridge-investment-program/2023_2024/bridging-the-gap-multimodal-connections-on-i-35-over-oklahoma-river/prelim-engineering/Long%20Span%20Bridge%20Type%20Study.pdf>
134. <https://niobium.tech/-/media/NiobiumTech/Documentos/Resource-Center/NT_Zandhazen-railway-bridge.pdf>
135. <https://ribaj.com/products/sliding-bridge>
136. <https://en.wikipedia.org/wiki/The_Rolling_Bridge>
137. <https://research.ncl.ac.uk/northerninnovation/exhibits/gatesheadmillenniumbridge>
138. <https://en.wikipedia.org/wiki/Gateshead_Millennium_Bridge>
139. <https://www.gateshead.gov.uk/article/4596/Gateshead-Millennium-Bridge-facts>

[ABBV]: https://www.gesetze-im-internet.de/abbv/anlage.html
[BBSR]: https://www.bbsr.bund.de/BBSR/DE/veroeffentlichungen/ministerien/bmvi/bmvi-online/2016/bmvi-online-01-16-dl.pdf?__blob=publicationFile&v=1

### Bridges: upkeep, parts and works

```lua
bridges = {
  upkeep = {
    per_m2_year = { viaduct = 20, girder = 30, arch = 45, cable_stayed = 60, suspension = 80, bascule = 120, swing = 100, vertical_lift = 120 },  -- EUR
    old_upkeep_factor = 2, ageing_years = 50, life_years = 60,
    inspection_years = { default = 6, US = 2, JP = 5 },   -- or one number for everywhere
    poor_inspection_years = 1, inspection_per_m2 = 3, inspected_m2_per_day = 5000,
    repair_below = 0.6, repair_share = 0.12, repair_setup_days = 14, repaired_m2_per_day = 60,
    deck_years = 40, deck_renewal_share = 0.348, deck_removed_m2_per_day = 87, deck_laid_m2_per_day = 102,
    joint_years = 20, joint_deck_m2_per_metre = 0.6, joint_days = 3,
    machinery_years = 25, stuck_share_new = 0.0019, stuck_share_worn = 0.059, stuck_worn_years = 50,
    stuck_hours_least = 2.1, stuck_hours_most = 5.1,
    removal_share = 0.172, removal_over_water_share = 0.202,
    widening_factor = 1.448, widening_rating = 5,
    no_lorries_rating = 3, half_open_rating = 2, closed_rating = 1, limited_speed = 60,
    wind_no_lorries = 21, wind_closed = 25,               -- mean wind, m/s
    ship_strikes_per_year = 0.001, ship_strikes_per_year_guarded = 0,
    pier_guard_deck_m2 = 9900, pier_guard_days = 360,
  },
}
```

Every key is optional; the values above are the defaults (`BridgeUpkeep`), except
that `inspection_years` has more countries built in. A price given as a share is
of a new plain (viaduct) deck, or of that many square metres of one, so it follows
`types.viaduct.cost_per_m2`. What each does is in [ROADS.md](ROADS.md), "Bridge upkeep".

Where the figures of #1765 come from (all open pages; US prices were turned into
shares of the same source's new bridge, 435 $/ft², or 470 over water):

| Keys | Source |
| --- | --- |
| `inspection_years` | US 2, and 1 when rated 3 or less: [23 CFR 650.311](https://www.law.cornell.edu/cfr/text/23/650.311); GB 6: CS 450, [standardsforhighways.co.uk](https://www.standardsforhighways.co.uk); DE 6: DIN 1076; FR 6: Assemblée nationale, question 10961; NL 6: Kamerstuk 34550-XII-60; JP 5: MLIT, road maintenance; AU 5: Queensland TMR, Structures Inspection Manual part 3; BR 5: DNIT 010/2024-PRO; CN 3: [JTG 5120-2021](https://jtg5120-2021.readthedocs.io); IN 1: IRC SP 18-1996. 6 elsewhere is the game's from before |
| `deck_years` | 40: [WisDOT Bridge Manual ch. 40](https://www.wisconsindot.gov/dtsdManuals/strct/manuals/bridge/ch40.pdf); the bearings under it 40 too: [AASHTO, Bridge Preservation Actions, errata](https://downloads.transportation.org/BPA-1-Errata.pdf) |
| `deck_renewal_share` | 150 of 435 $/ft² for the deck: [MDOT 2024 cost worksheet](https://mml.org/inside208/wp-content/uploads/sites/3/2024/02/Exhibit-4-2024-LAP-Bridge-Cost-Estimating-Worksheet.pdf); 1.2 $/ft² for the bearings: AASHTO, as above |
| `deck_removed_m2_per_day`, `deck_laid_m2_per_day` | 940 and 1,100 ft² a day: [WisDOT production rates](https://www.wisconsindot.gov/Documents/doing-bus/eng-consultants/cnslt-rsrces/tools/estimating/production-rate-table.pdf) |
| `joint_years`, `joint_deck_m2_per_metre`, `joint_days` | 20 years: AASHTO; 860 $ a foot: MDOT 2024; 3 days: [NCDOT working days guidelines](https://connect.ncdot.gov/resources/Structures/StructureResources/NCDOT%20Working%20Days%20Guidelines%20for%20Structure%20Construction,%2001-05-2016.pdf) |
| `machinery_years`, `stuck_worn_years` | rehabilitation at 25 years, a major one at 50: [Alaska DOT, Gravina movable bridge report](https://dot.alaska.gov/sereg/projects/gravina_access/assets/App_S_Movable_Report.pdf). Renewed at the price it is built for and in a repair's set-up days: no source gives either |
| `stuck_share_*`, `stuck_hours_*` | new: Botlek bridge, 7 to 16 failures in about 6,000 openings a year, Spijkenisse 11 in 1,700, mended in 2:06 to 5:05 hours on average (Rijkswaterstaat; [answers to the Dutch parliament](https://zoek.officielebekendmakingen.nl/ah-tk-20182019-3138.pdf)); worn: Walk Bridge (1896), 16 of 271 openings in 2013 |
| `removal_share`, `removal_over_water_share` | 75 of 435 $/ft², 95 of 470 over water: MDOT 2024 |
| `widening_factor`, `widening_rating` | 630 against 435 $/ft²: MDOT 2024; structure rated 5 or better: Texas DOT |
| `*_rating` | what each rating means: [FHWA SNBI, Indiana DOT course](https://secure.in.gov/indot/doing-business-with-indot/files/Session-7-SNBI-Section-7.pdf); closed when it cannot carry 3 tons: 23 CFR 650.313(m). No source ties a rating to a speed or a tonnage: the game's own reading, as is condition times 9 |
| `limited_speed` | 60 km/h: the Leverkusen Rhine bridge while it had limits |
| `wind_no_lorries`, `wind_closed` | 21 and 25 m/s of ten-minute mean wind: Øresund bridge ([oresundsbron.com](https://www.oresundsbron.com)); 25 also closes the Great Belt ([storebaelt.dk](https://storebaelt.dk)) and Akashi Kaikyo bridges |
| `ship_strikes_per_year` | the risk AASHTO accepts for a typical bridge, 1 in 1,000 a year: [NTSB MIR-25-10](https://www.ntsb.gov); none at a guarded pier: Texas DOT 0-4650-1 |
| `pier_guard_*` | four dolphins a pier at 93 million $ for eight and about three months each: Delaware Memorial Bridge ([drba.net](https://drba.net/drba-proceeds-new-bridge-ship-collision-protection-system)). They are drawn 80 ft across, as there ([ENR](https://www.enr.com/articles/61112-delaware-memorial-bridge-receiving-vessel-collision-protection)), and smaller beside short spans; how far they stand out of the water is the drawing's own |

Not rules but formulas, in `BridgeHazards`: the hole a flood digs at a pier is
[HEC-18](https://rosap.ntl.bts.gov/view/dot/41204/dot_41204_DS1.pdf), equation 7.1; the chance it brings
the bridge down the Hazus Flood Technical Manual's; the chance a tsunami washes a deck away
[Shoji and Nakamura 2017](https://www.jstage.jst.go.jp/article/jdr/12/1/12_79/_pdf/-char/en).

Left out for want of a source, and so not in the game: paint (a price for steel, but no
painted area), stay cables, hangers and suspender ropes, fire and ice.
`old_upkeep_factor`, `ageing_years`, `life_years`, the upkeep, inspection and repair prices are the
game's own from before (#153). A design with an `upkeep_per_m2`, `upkeep_percent` or `life_years` of its own in
`bridges.forms` has that instead, and one with `setup_days` has it for `bridge_setup_days` below.

### Road works

```lua
road_works = {
  paved_m2_per_day = 400, earth_m3_per_day = 2000, min_days = 2,
  half_open_extra_days = 0.25, half_open_extra_price = 0.1,     -- a lane kept open
  viaduct_setup_days = 30, viaduct_metres_per_day = 2,          -- a viaduct known by its length only
  bridge_setup_days = { viaduct = 30, girder = 45, arch = 60, cable_stayed = 90, suspension = 120 },
  abutment_days = 6, pier_days = 5, pier_metres_per_day = 2, water_pier_days = 25,
  deck_m2_per_day = 60, long_span_deck_m2_per_day = 25, main_span_metres_per_day = 3,
  structure_overlap = 0.5,                                      -- of the shorter of piers and deck
}
```

Every key is optional; the values above are the defaults (`RoadWorksRules`). Movable
spans are set up in a girder's days: no source gives their own.

### School calendar

```lua
school_calendar = {
  holidays = {                          -- schools and universities closed
    { from = "12-20", to = "01-02" },   -- "MM-DD", inclusive, may run over the new year
    { easter = -48, days = 3 },         -- days from Easter Sunday: Carnival
    { easter = -6, days = 12 },
    { from = "06-24", to = "09-13" },
  },
  day_care_closed = {                   -- day care closed (open through other school holidays)
    { from = "08-01", to = "08-15" },
  },
}
```

Weekends are always off. Each list holds at most 21 periods; a list left
out keeps the default's, and without a `school_calendar` the default closes
schools in July and August and from 24 December to 1 January, and day care
from 1 to 15 August and on 25 December and 1 January. Easter is the
Gregorian one. The day planner reads it as `SchoolCalendar.Current`
([PEOPLE.md](PEOPLE.md), "Every day: plans and trips").

### Public holidays

```lua
public_holidays = {
  { name = "New Year's Day", date = "01-01" },        -- "MM-DD"
  { name = "Good Friday", easter = -2 },              -- days from Easter Sunday
  { name = "Bastille Day", date = "07-14", festival = true },
  { name = "Memorial Day", month = 5, weekday = "monday", week = -1 },  -- week 1 to 4, or -1 for the last
  { name = "Christmas Day", date = "12-25", substitute = "next_monday" },  -- or "nearest_weekday"
  { name = "Eid al-Fitr", islamic = "10-01" },        -- Islamic "MM-DD": month 1 to 12, day 1 to 30
  { name = "Chinese New Year", chinese_new_year = 0 },  -- days from it, -20 to 60
  { name = "Diwali", diwali = 0 },                    -- days from it, -60 to 40
  { name = "Saint Stephen's Day", date = "12-26", region = "Alsace-Moselle" },
}
holiday_regions = { "Alsace-Moselle" }  -- the regions and municipalities the city lies in
```

At most 400. Each needs a `name` (in English; the shipped rulesets' names are
translated with the game, so two different holidays need two names: "Memorial
Day" is the United States', "Korean Memorial Day" Korea's) and one of `date`, `easter`, or `month`, `weekday`
and `week`, or `islamic`, or `chinese_new_year`, or `diwali`. `festival = true` marks a
day of celebrations. Left out, the game's default is New Year's Day only; an
empty list means none. Easter is the Gregorian one. `substitute` (`"none"`,
`"next_monday"` or `"nearest_weekday"`) also keeps a holiday that falls on a
weekend on a weekday. `region` ties a holiday to a region or municipality
(a municipality's own day is one such); it counts only when `holiday_regions`
lists it, and `holiday_regions` is empty when left out. `islamic` uses the
tabular Islamic calendar, so a date can be a day or two off the announced one;
`chinese_new_year` and `diwali` are known for 1900 to 2100. There are no years from which a
holiday counts. `countries = { "SA", "KW" }` keeps a holiday
in those countries only and `not_in` in all but those (ISO codes; the country is the
ruleset's, else the map's, issue #773). A day each country has on a date of its own is one entry with
`dates` instead of a rule: `{ name = "National Day", festival = true, dates = { CN = "10-01", SA = "09-23" } }`.
What a holiday does is in
[PEOPLE.md](PEOPLE.md), "Public holidays". School closures stay in
`school_calendar`.

The game's lists: **Portugal** has the thirteen compulsory holidays of the
Código do Trabalho, art. 234.º (Lei 7/2009, with the four Lei 8/2016 brought
back), without the optional Carnival Tuesday and municipal days (art. 235.º);
**France** has the eleven of the Code du travail, art. L3133-1 (as
service-public.gouv.fr, F2405, lists them), and the two of Alsace-Moselle
(art. L3134-13) for `holiday_regions = { "Alsace-Moselle" }`, without those
overseas. 25 April and 14 July are festivals.

The default ruleset has the main nationwide holidays of about 100 countries this way
(issue #773), written from general knowledge and not complete; a map of no known country keeps New Year's
Day only. The North America ruleset has the eleven federal holidays of the United States.

### Rest days

Which days of the week people have off (issue #773). One week for everywhere:

```lua
rest_days = { "friday", "saturday" }   -- one to three days
main_rest_day = "friday"               -- the one that is like a Sunday
```

or regions by country (ISO codes, each in one region only), as `tram_signals`:

```lua
rest_days = {
  default = { "saturday", "sunday" },
  gulf = { days = { "friday", "saturday" }, main = "friday", countries = { "SA", "KW" } },
}
```

The country is the ruleset's, else the map's. Left out, the rest days are
Saturday and Sunday. Without a main day it is Sunday if that is a rest day,
else Friday, else the first of them from Monday. The default ruleset
has the weeks of the countries that keep others: Friday and Saturday in most
Arab countries, Bangladesh and the Maldives; the same two with Saturday the
main one in Israel; Friday only in Iran; Thursday and Friday in Afghanistan;
Saturday only in Nepal; Friday and Sunday in Brunei. What follows from them is
in [PEOPLE.md](PEOPLE.md), "Rest days".

### Calendar hooks

`on_new_day`, `on_new_month` and `on_new_year` get a `date` table
(`year`, `month`, `day`) and run on the main thread at the start of each
calendar day, after player commands. They act through `game.command`, and
they are the only place a ruleset or scenario may: it is refused while the
file is read (every package's rulesets are read at every start and load,
chosen or not), in `tax_due`, seat functions and conditions (#509). Only
the chosen ruleset's and the running scenario's hooks run.

### Disasters

How often disasters happen under the ruleset (issue #342, see
[design/DISASTERS.md](design/DISASTERS.md)), on top of the frequency the
player chose when the game started (off, or 0.1 to 5 times the realistic
rate):

```lua
disasters = {
  frequency = 1.0,                                       -- times the new-game frequency, 0 to 100
  kinds = { earthquake = 2.0, ["flood.river"] = 0.5 },   -- per disaster kind id, 0 to 100; 0 stops one
},
```

Both default to 1. The player's own choice per kind (never to very often,
on the new-game screen and in the game; issue #765) multiplies these. Disasters set off by hand in god mode
(`Cheats.GodModeDisasters`) ignore them.

### Earthquakes

The country's seismic hazard and building codes (issue #346, see
"Earthquake" in [design/DISASTERS.md](design/DISASTERS.md)):

```lua
earthquakes = {
  reference_pga = 0.15,   -- g: the 475-year shaking on rock of the national seismic code (10 % in 50 years); sets how often quakes come
  max_magnitude = 8.7,    -- the largest quake the region's faults make (4 to 9.5)
  b_value = 1.0,          -- Gutenberg-Richter: each magnitude up is this power of ten rarer (0.5 to 2)
  region_km = 300,        -- quakes are counted this far from the map (10 to 1000)
  depth_km = 15,          -- typical focal depth (1 to 100)
  codes = {               -- the building codes by the year they came into force, in year order
    { from = 1958, code = "low" },        -- "pre_code", "low", "moderate", "high"
    { from = 1983, code = "moderate" },
    { from = 2019, code = "high" },
  },
},
```

`reference_pga`, `max_magnitude`, `region_km` and `depth_km` are for maps of the
ruleset's own country and invented ones: a real map elsewhere has its place's
(issue #1819), and so has any real map when the ruleset sets neither of the first
two. Every key is optional; without the table a game uses 0.10 g, magnitude
7.0, b = 1, 150 km, 10 km and the codes low from 1960, moderate from 1985
and high (Eurocode 8) from 2010. Buildings and bridges built (or last
renovated) before the first code have none. `core.rules-portugal` has
Lisbon's hazard and the RSCCS (1958), RSA and REBAP (1983) and Eurocode 8
(2019); `core.rules-france` metropolitan France's moderate zone and PS 69,
PS 92 and Eurocode 8 (2011).

### God mode

With the god-mode cheat (`Cheats.GodModeGovernment`, chosen when a game
starts) the player also acts as the central government. Everything a
ruleset gives to the `state` becomes the player's to build, demolish, buy
and sell: national roads and motorways, heavy rail, the national grid,
state health, police, courts and the rest (roads: `state.roads`, see
"Roads: costs and owners"). Decisions with `by = "state"`
become the player's alone. A governance file names the state's offices
that god mode makes playable with `playable = "god_mode"` (the head of
government with `state.*`, and the shipped files' ministers of transport,
telecoms and energy with `state.roads` and `state.rail`, `state.telecom`
and `state.grid`; [GOVERNANCE.md](GOVERNANCE.md#god-mode-ministers)). Local votes still apply, and intermunicipal and
private assets are still negotiated or bought. The exceptions to the local
votes: placing services, utility works and dams, expropriating, and listing
or delisting heritage skip contested-project consent and the other approvals
altogether. Rulesets need nothing extra
for this; the game reads it through `Rules.GodMode`, `PlayerBuilds`,
`PlayerControlsNetwork` and `PlayerApprovalFor`. It follows the setup of the
game being played (`GovernmentGodMode`, issue #1676): a save keeps it, a game
from a scenario's starting city has the new game's choice, not the city
author's, and it ends when the game is left.

**What god mode does not lift** (decided for issue #616, and said on the
new-game screen):

- a scenario's locked features (`RulesState.IsUnlocked`), and what an
  achievement unlocks;
- co-op roles: in multiplayer the head of government goes to one player
  and every player's permissions still hold; other players may take the
  state's sector ministries (transport, telecoms, energy: issue #1413,
  "God-mode ministers" in [GOVERNANCE.md](GOVERNANCE.md#god-mode-ministers)),
  and each acts as the state only through their own office;
- track eras: a railway preset is not offered before the first year of its
  kind (or rack system) in `RailRules`; only the scenario editor offers
  everything. The "every asset at any date" cheat covers assets
  ([ASSETS.md](ASSETS.md), "Overriding dates"), not track.

## A scenario

A package lists its scenarios in `manifest.toml` and depends on the
package of the ruleset the scenario imposes:

```toml
scenarios = ["scenarios/river-town.lua"]

[dependencies]
"core.rules-portugal" = "^1.0"
```

```lua
return {
  id = "river-town",
  name = "River town",
  description = "...",
  ruleset = "core.rules-portugal/portugal",        -- imposed: the player cannot change it
  start = { year = 2026, month = 1, day = 1, money = 2000000,
            city_name = "Vila Nova do Carvalhal" },  -- optional: the city's name (MAPS.md "City names")
  pace = "month",                                  -- optional: "day", "week" or "month" per hour of play
  construction_speed = "brisk",                    -- optional: "realistic", "brisk" or "fast"
  continue_with = "scenario",                      -- after a win: "scenario" (default) or "sandbox"
  map = "maps/river-town",                         -- optional: the map it starts on (a folder with map.json)
  city = "cities/river-town.ossave",               -- optional: the starting city, built on that map

  unlocks = {
    { feature = "service.fire", at_least = { population = 1000 }, message = "A fire station can now be built." },
    { feature = "transport.bus", at_least = { population = 3000, road_length_m = 20000 } },
    { feature = "service.education.secondary", at_least = { population = 4000 }, after = { "service.fire" } },
    { feature = "zone.industria_pesada", at_least = { jobs = 1500 }, date = { year = 2028 } },
    { feature = "service.parks", condition = "population >= 500 or households >= 200" },
    { feature = "service.deathcare", when = function() return game.stat("households") >= 800 end },
  },

  objectives = {
    { id = "town", text = "Reach 10 000 residents by 2036", at_least = { population = 10000 },
      by = { year = 2036, month = 1, day = 1 } },
    { id = "solvent", text = "No debt at 5 000 residents", at_least = { population = 5000 },
      at_most = { debt = 0 }, optional = true },
  },

  asset_dates = {                       -- assets offered or withheld whatever their dates
    ["core.europe-vehicles/diesel-bus"] = "never",
    ["core.europe-transit/*"] = "1990..",
  },

  on_new_year = function(date) end,     -- calendar hooks work as in rulesets
}
```

- Every feature in `unlocks` starts locked; everything else is available.
  Sandbox games have everything unlocked. A locked tool's tooltip puts its
  rule's condition in words ([ACHIEVEMENTS.md](ACHIEVEMENTS.md) "What a
  locked thing says").
- A condition is any mix of `at_least` and `at_most` (statistics, in
  script units), `condition` (a text in the achievements' condition
  language, [ACHIEVEMENTS.md](ACHIEVEMENTS.md): comparisons with `>=`,
  `<=`, `>`, `<`, `==`, `!=` joined by `and` and `or`; a statistic nothing
  provides yet never satisfies it, while `at_least`/`at_most` read it as
  0), `after` (features that must be unlocked first), `date` (on or after)
  and `when` (a function returning true). All parts must hold. The game checks once per calendar day; each feature unlocks once.
- An objective is met when its condition holds, and missed when its `by`
  date passes first. The scenario is won when every objective that is not
  `optional` is met, and lost when one of them is missed.
- When the scenario is won or lost the game pauses and asks the player
  whether to keep playing or go back to the main menu (asking to save
  first, as leaving always does). Until they answer, unlock rules,
  objectives and the scenario's hooks wait; a saved game that was never
  answered asks again when it opens. Keeping playing after a loss makes
  the game a sandbox (everything unlocked). After a win, `continue_with`
  decides: `"scenario"` (the default) keeps the scenario's rules, so
  features still locked unlock as their rules are met; `"sandbox"`
  unlocks everything. The choice is a command (`PlayOnAfterScenarioCommand`)
  and is kept in saves (`RulesState.PlayingOn`). The question also offers a
  debrief ([UI.md](UI.md#scenario-debrief)).
- `asset_dates` overrides asset dates for this scenario: keys are
  `"package/asset"` or `"package/*"`, values `"always"`, `"never"` or dates
  (`"1950..1990"`, `"1950.."`, `"..1990"`, a side left out keeping the
  asset's own). In force from the first day and saved with the game. A
  policy's ban and the "every asset at any date" cheat come before it; mods
  and achievements after (docs/ASSETS.md "Overriding dates"). A malformed
  entry stops the scenario loading.

`pace` and `construction_speed` (issue #653) set how fast the story plays:
the new game starts with them, whatever the player had chosen, and the player
can still change both during the game. Left out, the player's choice on the
new-game screen stands. Any other word stops the scenario loading. The
words are `"day"`, `"week"`, `"month"` and `"quarter"` (3 months, 90 days, an
hour; `CalendarPace.QuarterPerHour`). River town runs at a quarter an hour,
building brisk (a house in about a month of calendar): its ten years take
about 10 hours of play at 4× and under 3 at 16× (30 and 8 hours at a month an
hour). At a quarter an hour one trip in 90 is made on the streets, as
`TripSampling` does at the other paces. The clock button and F6 cycle day,
week and month only; the quarter is chosen on the new-game screen, by a
scenario, with the console's `pace quarter` or the script command
`set_calendar_pace`. See [design/LAND.md](design/LAND.md) "Construction
speed".

A saved scenario game names its scenario (#443, save section
`scripting.scenario`), and opening it starts the scenario's script again from its package,
read with the same clock as a new start, so its unlock rules, objectives
and calendar hooks go on after a load, in single player and for every
player who joins a multiplayer game. Nothing is queued again: what it
locked, unlocked and decided is in the save's rule state. A scenario that
is no longer installed is reported and the game goes on without it.
What a script keeps in its own Lua variables between hooks is **not**
saved: keep no state of your own across days, or read it back from the
game (statistics, the date, what is unlocked), so a loaded game goes on as
one played through. Plugins' calendar hooks run after a load too (every
load loads the plugins, as a new game does), with the same caveat.

### A scenario's map and city

Without `map` the player picks the map on the new-game screen. With it,
the scenario starts on its own map and the screen's map choice is not
used (its card says "Own map"):

- `map` is a folder inside the scenario's package holding a map as
  [MAPS.md](MAPS.md) describes it (`map.json`, `layer0/`, `layers/`,
  `water/`...), or `"package.id:maps/x"` for a map in another package,
  which the scenario's package should then depend on. A missing folder or
  `map.json` stops the scenario loading. A package that is a folder is
  used where it is; a packed `.osmod` is unpacked once into
  `<persistent data>/Cache/PackageMaps/<id>-<version>/` (unpacked again
  whenever the scenario starts, so games saved on it find it).
- `city` is a save game in the scenario's own package, made on that map
  (it needs `map`). A new game starts from it rather than an empty map
  (`GameFlow.RestoreStartingCity`): everything in the city comes from the
  save, and the new game keeps its own setup (cheats, pace), editor or game
  mode, an empty timeline and nothing terraformed so far. The city goes on
  from the day it was saved on, which wins over `start`'s date.
  `start`'s `money` wins over the city's: without it the city keeps the
  money it was saved with (#1793). The
  scenario's locks are queued before and apply on the first tick; real
  landmarks and the existing-city import are not placed again.

Code: `Scenario.MapPath`/`CityPath`, `ScenarioContent` (finding and
unpacking them), `ScenarioPackage.TryParseReference`.

### A scenario's card

Three more keys shape how a scenario is offered on the new-game screen
(issue #652). All are optional:

```lua
  picture = "pictures/river-town.png",  -- a PNG in the scenario's own package
  region = "Azores",                    -- a word or two: where or what kind of place
  challenges = false,                   -- whether the state's challenges (#651) come
```

- `picture` is the card's tile: a `.png` in the scenario's own package
  (another package's, or another kind of file, stops the scenario
  loading). A missing file is not an error: the tile then shows the
  layout of the scenario's generated map, or an icon. Keep it small (a
  640 by 360 screenshot is plenty; over 4 MB is not read).
- `region` (at most 40 characters) is shown under the name in the tile's
  tooltip. The game is played everywhere: name a region, or a kind of
  place ("Railway towns"), never "Europe" for all of it.
- `challenges` is read and kept (`Scenario.Challenges`) for the state's
  challenges; nothing else uses it yet.

The card's length is not written in the file: it is worked out from the
start, the latest `by` of its objectives and its `pace`, at 4× speed
(`ScenarioLength`), rounded to whole hours (halves below one), so it cannot
go stale when the objectives change. A scenario with no deadline shows no
length. The scenario editor's draft does not keep these three keys yet:
add them to the exported file by hand.

### The shipped scenarios' towns

`core.scenarios` ships six scenarios (#652, #1793), each on its own map
with a starting town: Congested town, After the flood, Rail town, The
island, Mill town and River town. The towns are not drawn by hand: a
scripted builder lays them, so that they can be made again after a change
to the game.
The plans (map layout and seed, ruleset, grid, residents, the twist) are
data in `Core/Setup/ScenarioTowns.cs`; the builder is
`UI/ScenarioTownBuilder.cs`, run from the player or the editor's player
with `-osscenariotown <id>` ([COMMANDS.md](COMMANDS.md)). It

1. generates the map (8 km square) into `<out>/maps/<id>/`;
2. starts a scenario-editor game on it under the scenario's ruleset (so
   building is free and the town can be filled in at once), at the
   scenarios' pace (a quarter an hour), and lays the road to the outside,
   the street grid, the services, the zones and plots. Each grid's blocks
   are a block for each service by the middle, the centre, shops beside it,
   workshops in a far corner, and homes: dense nearest the middle (the
   plan's `DenseShare` of the home blocks), houses round the edge
   (`ScenarioTowns.Blocks`);
3. puts buildings up from the middle out, in batches: each batch's sites
   are moved on until they are finished, then the town is filled, until it
   has its plan's residents and 4 % more for the first month's moves. The
   plots left over stay zoned and empty for the game to grow on. The
   zones must hold more than the plan: a test checks each town's room
   (`ScenarioTowns.Capacity`) against it;
4. plays the twist (the river flood the week before; the works pulled
   down the month before, right after the town is built), then runs the
   month to the scenario's start (1 January 2026; 1 May for After the
   flood, whose French town votes in March), flat out: each frame
   runs ticks for half a second, so the calendar goes as fast as the
   machine can take it. Nothing pauses it: an alert the settings pause for
   is logged and the game runs on;
5. writes the card's picture to `<out>/pictures/<id>.png` and the city to
   `<out>/cities/<id>.ossave`, the map's folder left out of the save (the
   scenario opens the map from its own package).

The town grows to about the planned residents; the log says how many it
has, and its calendar every 15 days with the real minutes taken, and
warns when it is more than 15 % off, or when the save is over 6 MB. A town
that takes longer than `-osscenariotownminutes` (90 by default), or whose
calendar stops for three minutes, fails with exit code 2 and says where
it stopped. Copy `<out>/maps`, `<out>/cities` and `<out>/pictures` into
`Assets/StreamingAssets/Packages/core.scenarios/` and let the editor make
their `.meta` files.

Mill town (issue #1170) plans 8 000 residents again: on 16 December 2026
its valley held 4 968, for its steep plots stayed empty; homes now take
hillsides up to 60 %, split-level, with their lower-ground floors lived in,
and dense zones grow denser buildings. Every town is rebuilt after such a
change. If Mill town's rebuild falls more than 15 % short of its plan, its
plan and its scenario's text are cut to what it reached. Its first rebuild,
on 21 December 2026, held 6 454: its grid, centred on the end of the road to
the outside, reached into a bend of the river, and a street that crosses
water is refused whole, so half its blocks were never closed and had no
plots. The builder now moves a grid laid on the road's end (a town with no
twist, or Mill town's and its works) until nothing within 70 m of it is water
or off the map (`ScenarioTowns.ClearOfWater`), leads the road on to it, and
logs any streets of a grid it could not build. The rebuild held 8 035.

Whether a scenario's goals can be met from its town in its time is checked
by playing it: `-osscenariocheck <id>` (`UI/ScenarioCheck.cs`) starts the
scenario as a player would and runs it to its end or its last deadline. Once a
month a plain mayor (`Core/Setup/ScenarioGrowth.cs`, without chance, so two
runs decide alike) adds blocks to the town's grid while three months' spending
stay in the bank: homes, or work when more than 8 % have none, and the usual
services as the town grows. Everything is paid, locked and voted on as for a
player. It is a yardstick: a goal it reaches is within anybody's reach. It
draws no lines, asks the state for nothing and repairs nothing, so a goal
about those needs a person. Goals and deadlines are changed from such runs
or from play, not from a sum on paper.

The island's town has no bridge to the mainland: its scenario locks
`tool.bridge` until the town has 8 000 people. While `tool.bridge` is
locked no road, street or track may be drawn over water: the road tool
says so before the click and the command refuses (`BridgeLock`,
`BuildRoadCommand.BridgeRefusal`). Tunnels under water are refused too
while it is locked, for the check is on the line, not its height.

### Exporting from the scenario editor

In the scenario editor the pause menu has **Export scenario** (or the
console: `exportscenario <package.id> [name] [--nocity]`). It writes a
package to the content folder (`<persistent data>/Mods/<id>-<version>/`, so it is
listed with the scenarios straight away) and a packed copy for sharing to
`<persistent data>/Exports/<id>-<version>.osmod` (`ScenarioExporter`):

| File | What |
| --- | --- |
| `manifest.toml` | Id, name, categories Scenarios and Maps, the scenario, and a dependency (`>=` the version used) on every non-core package the game loaded |
| `maps/<id>/` | The map as it is now (`MapStorage.WriteEdited`): layer 1 folded into layer 0, so the terraforming is the new map's original ground; the category layers with their changes (land-use plan, zoning, geology, the territory), tiles that are all 0 left out; the rest of the source map's folder (water, buildings, census, climate, territory names) copied. Districts are left to the city (their names belong to it); so is the terrain detail layer, finer than a map's cells. An untouched invented map stays a generator and a seed; a terraformed one also has its woods, nature reserves and land cover written whole (#1821), as they came from the generator. It is an ordinary map: copy the folder into `Maps/` to start sandbox games on it |
| `cities/<id>.ossave` | With "Start from this city": the city saved now, its map reference pointed at `maps/<id>` with layer 1 emptied (`MapChunk.Rebase`); layer changes and the detail layer stay as they were, since they read the same over the new ground |
| `scenarios/<id>.lua` | The scenario. When the editor has a draft (the Scenario panel) or was opened on an installed scenario, that scenario's Lua runs first, unchanged, as a function, and the file then sets `id`, `name`, `map`, `city` and the start date on the table it returns; otherwise a new file with an empty `objectives` and `unlocks` |

With a city the start date is the day of the export. The package is read
back as the game will (the manifest parsed, the scenario loaded with the
game's packages, its map and city found) before it replaces anything in
the content folder; exporting the same id and version again asks first.
Opening the exported scenario in the editor opens its map and city, so
work goes on from there; export the result as a new version (each
version has its own folder and games load the newest), since the open
map reads its tiles from the old one and is never replaced under it.

**A map alone** (issue #574): the same page's "The map alone, with no
scenario" (or the console: `exportmap <package.id> [name]`) writes a map
package instead (`ScenarioExporter.ExportMap`, `MapExport`): a manifest
(id, name, version, the Maps category, nothing to run) and `maps/<id>/`,
the map written as above, with no scenario and no city. Before it goes to
the content folder it is read back: the manifest must be the export's and
run no script, the package must hold exactly that map, and its `map.json`
must read as a map (`MapExport.CheckWritten`, `MapCreation.ReadListing`);
the same id and version is replaced only when asked, never the version
the open map comes from. A packed copy goes to the exports folder. The
new-game screen lists the maps of every installed community package after
the player's own, marked "(from <package>)" (`MapCreation.ListPackaged`,
`ScenarioPackage.MapFoldersIn`; a packed package's map is unpacked once into
the cache, as a scenario's is).

Not yet: exporting runs on the main thread, so folding layer 1 into a
large map (every tile of every level is written) freezes the game for a
while; and saves of a game on an unpacked `.osmod` map need the unpacked
copy in the cache (it is made again when the scenario starts).

### The scenario editor

In the scenario editor (a new game opened with "Open in the editor") the
City toolbar has a Scenario panel (`UI/Hud/ScenarioEditorPanel.cs`) with
three pages, so nobody has to write the file by hand:

- **Start**: id, name, description, the ruleset it imposes, start date and
  money (empty keeps the new-game setting), the pace and construction speed
  (`pace`, `construction_speed`; or the player's choice), and what happens
  after a win (`continue_with`).
- **Objectives**: id, text, condition, deadline (`by`), optional.
- **Unlocks**: feature, condition, message.

A condition is typed as statistics in the condition language
(`population >= 1000 and jobs >= 200`), features unlocked first
(comma-separated) and a "not before" date. The panel lists what would stop
the file loading as the player types (unknown statistics, features
`after` names that are never locked, unlocks waiting for each other in a
circle, duplicates, bad dates). **Check** writes the Lua and loads it the
way the game does; **Copy Lua** puts it on the clipboard; **Save Lua file**
writes `<persistent data>/Scenarios/<id>.lua`, ready to be listed under
`scenarios` in a package.

The model is `ScenarioDraft` (`Core/Rules/ScenarioDraft.cs`, Unity-free),
and `ScenarioLuaWriter` writes it: plain bounds joined by `and` become
`at_least`/`at_most`, anything else a `condition` text. `Scenario.ToDraft()`
reads a loaded scenario back into a draft, so opening the editor with a
scenario chosen starts from that scenario; writing a draft and loading it
gives the same draft. Lua functions (`when`, calendar hooks) cannot be
shown: the draft flags them, the panel says so, and the written file has a
comment where they were; an unlock or objective whose only condition was a
function needs one the editor can show before it can be written. The
draft is kept with the city in saves (`rules.scenario-draft`, see
[SAVES.md](SAVES.md)). Exporting a package with the map and city
(issue #73, "Exporting from the scenario editor" above) writes the same
draft with `ScenarioLuaWriter`.

### Features

Feature ids name what a scenario can lock: `service.<service id>`
(`service.police`, `service.education.primary`), `transport.<mode>` (`transport.bus`, `transport.tram`,
`transport.metro`, `transport.monorail`, `transport.airport`, `transport.ferry`, `transport.cable_car`, `transport.port` and `transport.parking` for car parks), `utility.<network>` (`utility.electricity`,
`utility.water`, `utility.sewage`), `zone.<land-use class id>`,
`policy.<id>` and `tool.<id>` (`tool.terraform`). Systems check them with
`RulesStateAccess.IsUnlocked`.

**Old names of schools and universities** (#1583). `education_primary`,
`education_secondary` and `higher_education` are other names for
`education.primary`, `education.secondary` and `education.higher`, in a
ruleset's `services` and, after `service.`, wherever a feature id is written
(scenarios, career tables, achievements, `game.is_unlocked`). Before #1583 they
were read but nothing followed them. When a file has both, today's name counts
in a ruleset. `Core/Services/ServiceIds.cs` holds the list. Use today's names in new content.

`tool.bridge` (#652) is roads, streets and tracks over water: locked, no
line may cross water (see "The shipped scenarios' towns" above).
`tool.motorway` (#654) is motorways: locked, none is built and no road becomes
one; those already there can still be changed.

A challenge modifier chosen for a new game ([design/GOALS.md](design/GOALS.md))
locks its features for the whole game: `unlock` does not open them.

A career game locks policies by group: `policy.<category>` is the feature of
every policy whose category is that word (`policy.traffic`, `policy.parking`,
`policy.taxes`, `policy.transport`, `policy.general`). A scenario can still lock
one policy by its own id, `policy.speed_limit`. Only enacting is locked:
repealing is not, and a policy already in force stays in force. A category no
step lists is open from the start.

#### A career table

A career game's steps are a TOML file that a package names with the `career`
key of its manifest (`career = ["career/career.toml"]`). The last package in
load order that names one decides, so a region's package can replace the
default in `core.rules`; the built-in table is used when none does or the
file is broken (the problem is logged). One `[table]` per step, named by its
id (lower-case letters, digits, `-` and `_`, up to 48 long):

| Key | Meaning |
| --- | --- |
| `name` | What the step is called (English, translated) |
| `population` | Residents the town needs |
| `features` | What opens: feature ids as above. A feature opens at one step only |
| `reward_bp` | The state's one-off grant, in basis points of the ruleset's starting cash (10 000 is all of it); optional |
| `picture` | A picture id for the goal card and the banner; optional |

Steps are read in rising order of residents, whatever order they are written
in, and two steps may not need the same number. Everything the steps list is
locked when a career game starts. The command that opens a step carries its
id, not its place in the table, so a table that is reordered cannot open the
wrong step. The grant is booked as `grant:career_<id>` in the Grants income
line. `game.query("career")` lists the steps for plugins.

## What scripts can call

| Function | What it does |
| --- | --- |
| `game.tick()` | The simulation tick |
| `game.date()` | `year`, `month`, `day`, `hour`, `minute` |
| `game.stat(name)` | A statistic, in script units (below) |
| `game.has_stat(name)` | Whether anything provides that statistic yet |
| `game.is_unlocked(feature)` | Whether a feature is available |
| `game.log(text)`, `print(...)` | Write to the log |
| `game.command(name, args)` | Queue a command for the next tick, like a player action |
| `game.can(name, args)` | Whether the command would be accepted now; `false` and why not ([PLUGINS.md](PLUGINS.md)) |
| `game.query(name, args)` | Read-only data: taxes, fees, loans, policies and more ([PLUGINS.md](PLUGINS.md)) |
| `game.api` | `{ version = "1", level = ... }`, the plugin API's version |
| `sortedpairs(t)` | `pairs` in a fixed key order: numbers, strings, then `false` and `true`; other keys are an error |

### Commands

| Command | Arguments | Effect |
| --- | --- | --- |
| `set_calendar_pace` | `pace`: `"day"`, `"week"` or `"month"` | Calendar time per hour of play |
| `set_tax_rate` | `tax`, `rate` | Sets a municipal tax inside the ruleset's range; state taxes refuse |
| `unlock` | `feature`, optional `message` | Unlocks a feature the scenario locked |
| `post_notification` | `title`, optional `body`, `importance` (`info`, `notable`, `warning`, `critical`), `area` (`general`, `finance`, `planning`, `transport`, `utilities`, `services`, `politics`, `environment`, `citizens`), `source` | A message on the notification timeline |
| `set_fee` | `fee`, `amount` (euros) | Sets a municipal fee inside the fiscal rules' range |
| `take_loan` | `amount` (euros), `years` | Borrows from the bank, within the debt limit |
| `repay_loan` | `loan` (its id, from the `loans` query), optional `amount` (euros; all of it when left out) | Repays a loan |
| `apply_for_grant` | `grant` | Applies for one of the fiscal rules' project grants |
| `enact_policy` | `policy`, optional `district` (0, the default, for the whole municipality), `value` | Puts a policy in force or changes its value |
| `repeal_policy` | `policy`, optional `district` | Repeals a policy there |
| `set_weather` | `weather` (`none`, `clear`, `cloudy`, `fog`, `rain`, `heavy_rain`, `snow`, `storm`, `wind`, `heat`, `cold`), optional `hours` (default 24) | Forces the weather for a while; `none` hands it back |
| `build_road` | `from`, `to` (places `{ x, z }`, metres, with `y` optional: the ground's height when left out), optional `via` (a place the road bends towards); at most 2 km, ends at least 1 m apart | Builds a road of the default kind, as the road tool does: graded, priced and paid by its owner |
| `zone` | `at` (a place), `radius` (1 to 1000 m), `zone` (a zone id of the ruleset, or `"none"`) | Paints a zone, or removes zoning, where the land-use plan allows it |
| `place_service_building` | `service` (a service type id or an asset's full id), `at` (a place), optional `yaw` (degrees, -360 to 360) | Places a service building as the service tool does; a contested one goes to politics first (from the rules it is already approved) |
| `demolish_building` | `at` (a place) | Starts pulling down the building or site standing there; a private building in use is paid for ([design/LAND.md](design/LAND.md), "Demolition"), and refused when the city cannot afford it; a protected historic building goes to a vote |
| `trigger_disaster` | `kind` (a disaster's id, such as `"flood.river"`), optional `at` (a place), `severity` (0 to 1; the disaster's own draw when left out), `radius` (metres, up to 100 000) | Sets off a disaster now, even with disasters switched off. Rulesets and scenarios only, never plugins; an unknown kind is refused when it applies |

A command with bad arguments stops the script with a message saying what
is wrong. From rulesets and scenarios these changes are the rules' own: no vote,
never refused by an office. From a plugin they go through politics and the
offices like the player's, and `unlock` is not available
([PLUGINS.md](PLUGINS.md)).

### Statistics

| Name | Unit in scripts | Meaning |
| --- | --- | --- |
| `population` | people | People living in the municipality |
| `households` | households | Households living in the municipality |
| `electors` | people | Residents old enough to vote in local elections |
| `jobs` | jobs | Jobs in the municipality, filled or not |
| `workers` | people | Residents with a job anywhere |
| `unemployed` | people | Residents looking for work |
| `buildings` | buildings | Finished buildings |
| `homes` | dwellings | Dwellings in finished buildings |
| `road_length_m` | metres | Length of road (every owner) |
| `transit_lines` | lines | Public transport lines of every mode |
| `bus_lines` | lines | Bus, trolleybus and coach lines |
| `tram_lines` | lines | Tram and light rail lines |
| `metro_lines` | lines | Metro lines |
| `rail_lines` | lines | Commuter, main-line and high-speed train lines |
| `ferry_lines` | lines | Ferry lines |
| `districts` | districts | Districts drawn on the map |
| `player_is_mayor` | 0 or 1 | 1 while the player's party holds the mayor's office |
| `mayor_terms` | terms | Terms in a row the player's party has held the office (0 out of office) |
| `promises_kept` | promises | Promises the player's party made and kept |
| `money` | euros | The municipality's cash |
| `debt` | euros | Outstanding loans |
| `monthly_income` | euros | Income over the last full month |
| `monthly_spending` | euros | Spending over the last full month |
| `approval` | fraction | Share of residents who approve of the mayor |
| `unemployment_rate` | fraction | Unemployed as a share of the labour force |
| `power_supplied` | fraction | Share of electricity demand met |
| `water_supplied` | fraction | Share of drinking water demand met |
| `sewage_collected` | fraction | Share of wastewater the sewers carry away |
| `sewage_treated` | fraction | Share of collected sewage treated rather than spilled |
| `served_primary_school` | fraction | Share of primary pupils whose home a primary school serves, with a place free |
| `served_secondary_school` | fraction | Share of secondary pupils whose home a secondary school serves, with a place free |
| `served_health` | fraction | Share of residents whose home a health centre or clinic serves |
| `served_fire` | fraction | Share of residents whose home a fire station serves |
| `served_police` | fraction | Share of residents whose home a police building serves |
| `commute_minutes` | minutes | Average one-way commute of the households that commute |
| `damaged_buildings` | buildings | Buildings damaged by a disaster or a flood and not yet repaired |
| `abandoned_buildings` | buildings | Finished buildings left empty to rot |
| `challenges_met` | challenges | State challenges met in this game (see "Challenges") |
| `car_free_share` | fraction | Share of the households with a home that own no car, from the daily recount (#659) |
| `transit_share` | fraction | Share of yesterday's trips made by public transport, those that drove or rode to a station among them (#659) |
| `walkability` | fraction | Share of everyday needs within a 15-minute walk of home, the residents' average, worked out on the first of the month (#659) |
| `green_space` | fraction | Share of the ground within 100 m of home that is green, the residents' average, worked out on the first of the month (#659) |
| `score` | points | The city's score as booked on the first of the month (#658, [design/GOALS.md](design/GOALS.md)) |
| `rebuilt_share` | share | Repaired share of the calamity the recovery goal is about (#769, [design/DISASTERS.md](design/DISASTERS.md)) |

The `served_` shares come from the services' monthly assignment: "served"
means within reach of a building of that service with a place free, not a
number of minutes. They are 0 while there is nobody to serve. They are
saved, so a loaded game reads what the saved game read.

A statistic no system provides yet reads 0, and `game.has_stat` says
false. Naming a statistic that does not exist is an error, so typos show
up when the file loads.

### Challenges

The goals the state offers the city (issue #651; for players,
[ECONOMY.md](ECONOMY.md) "Challenges"). A ruleset lists them under
`challenges`, either inline or as the path of a Lua file in the same
package that returns the list; the game's rulesets keep theirs in
`challenges/` (`core.rules/challenges/default.lua` is commented). Each
entry:

| Field | Meaning |
| --- | --- |
| `id` | snake_case, unique in the list, at most 48 characters |
| `name` | What it asks, in English (translated in game) |
| `picture` | The icon on the goal card (a Lucide name; `trophy` when left out) |
| `at_least`, `at_most` | The goal: statistics (see "Statistics") and their targets, in scripts' units; every part must hold. At least one part |
| `offer_when` | When the state offers it, in the achievements' condition language (`"population >= 1500 and served_primary_school < 0.8"`); always when left out |
| `deadline_months` | Months to meet it, from the day it is accepted (default 48) |
| `reward` | What it pays when met, all at once, in the ruleset's money (more than 0) |
| `cooldown_years` | Years before it may be offered again after it is declined, missed or left unanswered (default 3) |

On the first day of each month the game settles accepted challenges that
are met (paid as `grant:challenge_<id>`) or past their deadline (they cost
nothing), lets an offer unanswered for three months lapse, and offers at
most one new one, at least three months after the last: the first in the
list, starting at the month number's place in it, whose `offer_when` holds,
whose goal is not met already, that is not cooling down and was never met.
At most two offers are open, and three accepted. A statistic the condition
names that nothing provides makes it false. A bad entry (an unknown
statistic, no goal, no reward, an id twice) stops the ruleset loading.

Lua plugins may list challenges too (#811, [PLUGINS.md](PLUGINS.md) "Goals and
challenges"), and game systems add theirs through `ChallengeSources`; they
come after the ruleset's. One marked urgent in code (a recovery's) is offered
without waiting for the three months since the last.

## For the game's own systems (C#)

Other systems read the rules in force through `Rules.Current`
(`Assets/OpenSquare/Scripting/Ruleset.cs`) and the rule state of the
saved game through `RulesStateAccess` (`Core/Rules/RulesState.cs`).

| System | Calls |
| --- | --- |
| Economy and budget | `Tax(id)`, `TaxDue(...)`, `Debt.LimitCents(...)`, `RulesStateAccess.TaxRateBp(...)`, `SetTaxRateCommand` |
| Politics | `Elections.NextElection(...)`, `SeatsFor(...)`, `AllocateSeats(...)` (or `SeatAllocation.Allocate`), `ApprovalFor(action, cents)` |
| City services | `Service(id).Owner`, `.PlayerBuilds`, `.MunicipalCostShareBp` |
| Utilities, rail, roads | `NetworkOwner(network, part)`, `PlayerControlsNetwork(network, part)`, `RoadClass(id).Owner`, `.PlayerBuilds` |
| Anything the player is about to decide | `PlayerApprovalFor(action, cents)` (god mode turns state decisions into the player's) |
| Traffic | `Traffic.Sides`, `JunctionPriority`, `RoundaboutPriority`, `TurnOnRed`, `RoadClass(id).SpeedLimitCmPerS`, `MaxGradeBp`, `MinCurveRadiusCm` |
| Zoning | `LandUse(id)` |
| Any tool or building | `RulesStateAccess.IsUnlocked(entityManager, Features.Police)` |
| Disasters | `Ruleset.DisasterFrequency`, `DisasterKindFactor(id)`; the game reads `Core.Disasters.DisasterRules.Current` |
| Owners of statistics | `RuleStats.Register("population", () => count)` in `OnCreate`, `Unregister` in `OnDestroy` |

A scenario starts with `GameContent.StartScenario(requests, "package/id",
errors)`, which imposes its ruleset and queues the command that locks its
features; `ScenarioSystem` then checks its unlocks and objectives once per
calendar day. Politics ([POLITICS.md](POLITICS.md)) puts a vote, a
consultation or a referendum behind `ApprovalFor` wherever the ruleset
asks for one.

## Testing a ruleset

`Assets/OpenSquare/Tests/EditMode/RulesetTests.cs` loads every shipped
package, checks that they resolve and that every scenario's ruleset is
shipped, and tests the two rulesets and the example scenario. Copy its
patterns for your own package: `Ruleset.FromSource(packageId, source,
chunkName, clock)` and `Scenario.FromSource(...)` load a file without a
game, and `RuleStats.Register` stands in for the systems that provide
statistics.
