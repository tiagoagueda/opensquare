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
| `core.rules-uk` | English councils (#1414): `core.rules-uk/district` (a district under a county council), `core.rules-uk/unitary` and `core.rules-uk/mayor` (a directly elected mayor): offices, elections, votes, council tax, business rates and stamp duty, with their fiscal profiles. See [England](#england) |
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
France show euros, the North American ruleset US dollars, the English ones pounds; the default ruleset declares no currency. A game whose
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
  régionales (every six years from 2028), the English district with its
  county council (every four years from 2025).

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

#### England

`core.rules-uk` (issue #1414) covers English local government. Scotland, Wales
and Northern Ireland have their own laws and are not in it. Each file's header
names its sources and the date they were checked, and its comments mark what
is unconfirmed and what is a game value.

| Ruleset | The town | Above it | Council tax the town sets | Business rates it keeps |
| --- | --- | --- | --- | --- |
| `core.rules-uk/district` | A district council, its leader elected by the councillors | The county council | 0.10 % of a home's value; county, police and fire add 0.69 % | 40 % |
| `core.rules-uk/unitary` | A unitary authority, its leader elected by the councillors | A combined authority with a mayor | 0.67 %; police and fire add 0.12 % | 49 % |
| `core.rules-uk/mayor` | A unitary authority, its mayor elected by the residents | A combined authority with a mayor | As the unitary authority | 49 % |

How England differs from what the game can do:

- **Elections.** Councillors are elected ward by ward, most votes first. The
  game counts one list per party for the whole town, so the first list gets a
  bonus of 15 % of the seats instead. Elections of a third of the council at a
  time, and a separate ballot for the mayor, are not modelled.
- **Council tax** goes by eight bands of 1991 values. The game charges a share
  of today's value.
- **The referendum limit** on council tax rises (3 % a year, or £5 if more, for a
  district, 5 % for a county or a unitary council, in 2026-27) is not modelled:
  the rate has a fixed range.
- **The county or combined authority** takes the region's place, so every
  member town has the same one, whatever kind of council it is.
- **Who pays.** Who lives in the home pays its council tax, a tenant too
  (`rented_home_payer = "resident"`).
- **The county's services.** In `core.rules-uk/district` the county pays for
  all of its schools, fire stations and care homes. They are `"state"` in the
  `services` table: the district cannot build, enlarge or close one, and asks
  for it as for any service of the state. The answer is the game's (or god
  mode's), not the county leader's. The county does decide on landfills,
  incinerators and quarries (`by = "region"`), and waste costs are shared.
- **Water, sewers, electricity and gas** belong to private companies in
  England. The town runs its local networks here, as in the default rules.

Zones, building times, costs, railways, holidays and the road code, the side of
the road included, are the default ruleset's or the game's.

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
    crossing = {                -- issue #1414: traffic from beyond the map to beyond it; none when left out
      cars_per_year = 0, coaches_per_year = 0, lorries_per_year = 0,   -- that want to cross, both ways together
      ferry_minutes = 150,      -- by ferry instead, from one terminal to the other: way to the port, check-in, wait, sailing
      ferry_car_fare = 30, ferry_coach_fare = 150, ferry_lorry_fare = 120,   -- euros a vehicle
      ferry_peak = 1.25,        -- times those fares in the peak season
      car_hour = 30, coach_hour = 200, lorry_hour = 45,   -- what an hour is worth to a vehicle and all aboard, euros
      stay_home = 2,            -- staying at home weighs like a crossing at this many times the ferry's cost
    },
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
operator does), `authority` (a regional or state operator: the municipality
neither pays nor earns) or `commercial` (issue #1414: a private railway
company on its own account, which keeps its fares and pays every cost; main-line
trains only, and only where an organisation of the governance file owns it;
see "Private railway companies" in [TRANSIT.md](TRANSIT.md)). `default_operator` names the operator new lines of a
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
budget with the lines' running costs (`transit:operations`). In a tunnel
that belongs to a company it is paid to that company, by the national
operator's trains too, and the company's own trains pay none. Without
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
and off, when boarding closes and the fares of lines whose operator set
none (issue #1197); its `crossing` the through traffic that they share with a
ferry (issue #1414; see "Car shuttles"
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

### Direct-current links

Direct-current cables and converter stations (issue #1756,
[NETWORKS.md](design/NETWORKS.md#direct-current-links-issue-1756-28-december-2026)) are types of
the package `core.utilities` (`utilities/power.lua`: `direct_current`, `role = "converter"`,
`loss`, `line_commutated`, `available_from`), not keys of a ruleset. Lines
join by their `rating` alone, so a direct-current voltage needs a rating no
alternating-current type has: a package that shares one is refused. A
ruleset sets who owns the national grid (`power.transmission`), the bulk
price of electricity they trade at (`road_costs.bulk_supply`), and the room
their cables take in a tunnel (`tunnels.lines`, `direct_current_width` and
`direct_current_apart`). Where the types' figures come from:

| Figure | Value | Source |
| --- | --- | --- |
| Rating | 1,000 MW at ±320 kV and at ±270 kV | ElecLink, 1,000 MW at ±320 kV; the first large cross-Channel link (IFA), 2,000 MW at ±270 kV in two links of 1,000 MW |
| Year, ±270 kV line-commutated | 1986 | IFA enters service |
| Year, ±320 kV voltage-source | 2015 | DolWin1 and the France–Spain link INELFE enter service |
| Voltage-source station | €210M | 0.21 M€ a MW, the average of ACER, *Unit Investment Cost Indicators 2026*, table I.1 (middle half 0.16 to 0.24) |
| Line-commutated station | €164M | The same, times 89,300 / 114,300: the two kinds' costs a MW in PSC, *Grid West HVDC Technology Review* for EirGrid (2014), table 10. A derivation: ACER does not tell the kinds apart |
| Cable | €1.31M a km | ACER 2026, table I.1, direct-current submarine cable, average (median 1.38). Used on land too, where no figure was found |
| Station losses at full load | 0.9 % voltage-source, 0.75 % line-commutated | PSC 2014, table 6 |
| Cable losses at full load | 0.005 % a km | PSC 2014: 25 W a metre for each of the two cables of a 1,000 MW link |
| Land | 130 m and 170 m square | PSC 2014: 220 × 150 m for a 2,000 MW voltage-source station, 240 × 180 m for a 1,500 MW line-commutated one, scaled by area to 1,000 MW |
| Starting a dead network | voltage-source only | The literature on converters: line-commutated ones have no black start of their own |
| Losses of a whole link, to check against | 2.3 %, 3 % | Loss factors of IFA (about 70 km) and BritNed (about 250 km) in the *MRC study on DC losses* published by Energinet; the game's line-commutated link loses 1.9 % and 2.8 % over those lengths |
| Income | difference in price, less losses | ElecLink's access rules (2023): price there × (1 − loss factor) less price here × (1 + loss factor) |
| Upkeep | 1.5 % of its cost a year | The game's own rate for substations, not a figure of real stations |
| Room in a tunnel | 0.5 m | An estimate, like the rest of `tunnels.lines` |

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
| `<line>_apart` | 0; `gas` and `transmission` 2; `high_voltage` 1; `direct_current` 3 | 0: it may lie beside any traffic; 1: not beside a railway's, metro's or tram's track; 2: not beside any traffic; 3: beside trains, not beside road traffic or people on foot. Apart means in a service bore or a box's gallery; a line of 2 or 3 may also lie in the trench under a road tunnel's sidewalk |

`<line>` is one of `water`, `sewer`, `storm`, `low_voltage`, `medium_voltage`, `high_voltage` (60 kV), `transmission` (the national grid's cable), `direct_current` (the cable of a direct-current link, 0.5 m wide in its shield; the second one has the same numbers), `gas`, `heating`, `fibre`, `telephone`, `cable_tv`.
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
footways no class names take the local street's limits.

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
  min_span = 12, viaduct_spacing = 30, pier_margin = 2.0,   -- metres
  building_clearance = 2.5, freeboard = 1.0,                -- metres over roofs and still water
  per_metre_high = 60,       -- EUR per square metre of deck for each metre of pier height
  water_pier = 900000,       -- EUR per pier standing in water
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
  navigation = {             -- by width of water crossed: headroom and a channel free of piers
    { width = 25, clearance = 5.0, channel_share = 0.6, max_channel = 40 },
    { width = 80, clearance = 9.1, channel_share = 0.5, max_channel = 80 },
    { width = 300, clearance = 25, channel_share = 0.4, max_channel = 200 },
    { width = 1000, clearance = 45, channel_share = 0.3, max_channel = 300 },
  },
}
```

Every key is optional; the values above are the defaults (`BridgeRules.Default`).
`navigation` replaces the whole list when given. How bridges use them is in
[ROADS.md](ROADS.md), "Bridges".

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

A key the file format does not have stops the scenario loading, and the
error names it: a misspelt key would otherwise be ignored in silence. This
holds for the file's own table, `start` and the tables of the next section.

### A scenario's own rules, towns and events

A scenario can add a company to its ruleset, give the towns on its map rules
of their own, seat the player in an office other than the mayor's, stop
the ferries for a few days and open a power link through a tunnel (issue #1414). Every key is optional; a scenario
without them plays as before.

```lua
return {
  id = "tunnel",
  ruleset = "core.rules-uk/district",

  rules = {                                        -- added to the ruleset, for this game only
    transit = {
      operators = {
        shuttle = { name = "Shuttle company", kind = "commercial" },
      },
      car_shuttles = { car_fare = 95, crossing = { ferry_car_fare = 80 } },
    },
    governance = {
      organisations = {
        { id = "shuttle_company", name = "Shuttle company", kind = "company", icon = "car",
          owns = { "transit_operator:shuttle" }, capital = 5000000, debt_limit = 2000000,
          offices = {
            { id = "shuttle_director", name = "Chief executive", icon = "briefcase", playable = true,
              permissions = { "transport.lines", "transport.remove", "company.tunnels" } },
          } },
      },
    },
  },

  neighbours = {                                   -- towns with rules of their own
    { number = 16, name = "Coquelles", ruleset = "core.rules-france/france" },
  },
  seat = "shuttle_director",                       -- the office a single player starts in
  lose_on_insolvency = "shuttle_company",          -- whoever runs this company loses with it
  ferry_stoppages = {                              -- days on which no ferry sails
    { from = { year = 2030, month = 3, day = 2 }, to = { year = 2030, month = 3, day = 4 }, reason = "storm" },
    { from = { year = 2030, month = 9, day = 14 }, reason = "strike" },
  },
  power_links = {                                  -- direct-current links that open by themselves
    { id = "link", on = { year = 2035, month = 5, day = 25 }, company = "shuttle",
      tunnel = { x = 0, z = 0 },                   -- a place over the tunnel
      stations = {
        { x = -1100, z = 300, grid = { { x = -1500, z = 600 } } },
        { x = 1100, z = 300, turn = 180, grid = { { x = 1500, z = 600 } } },
      } },
  },
}
```

- **`rules`** adds to the ruleset the scenario names; the ruleset's own files
  and other games are not changed. `transit.operators` takes new operators
  only (an id the ruleset has is an error), with the keys of the ruleset's
  `operators`; an id has at most 29 lower-case letters, digits, `_` or `-`.
  `transit.car_shuttles` takes the keys of the ruleset's `car_shuttles`, its
  `crossing` too; what it leaves out stays the ruleset's.
  `governance.organisations` takes organisations as a governance file does
  ([GOVERNANCE.md](GOVERNANCE.md) "Organisations"), after the ruleset's own:
  their ids and what they own may not be taken already, and a transit
  operator they own must exist. Nothing else of a ruleset can be changed here.
- **`neighbours`** names the ruleset a neighbour town takes its offices,
  elections, approvals and taxes from ([GOVERNANCE.md](GOVERNANCE.md)
  "Institutions per town"). `number` is the town's on the map's territory
  layer (2 to 254), `ruleset` a full id whose package the scenario's package
  must depend on, `name` what the lobby calls it before the map is loaded.
  The region a player can run is the main town's country's; there is one a
  game.
- **`seat`** is an office of the main town or of a company, one marked
  playable: not one above the town, of a district, or held with another. The
  game's own mayor then runs the town and the game acts in the offices nobody
  holds. The town's elections do not move the player, unless they have since
  taken the mayor's office or an opposition seat. Without `seat` the player is
  the town's head. In multiplayer the lobby seats everyone and `seat` is not used.
- **`lose_on_insolvency`** names an organisation, not a public company (its
  government covers its losses). When its books show an insolvency
  ([GOVERNANCE.md](GOVERNANCE.md)), the players who run it lose
  (`ScenarioLoss`):
  - They are the players holding one of its offices at that moment. Offices
    taken or left afterwards change nothing: a loser who becomes mayor has
    still lost, and a town's player who joins the company has not.
  - A single player loses the scenario, whoever ran the company, and so does
    everybody when no player is left who neither runs it nor lost before. The
    question is then the one after any loss, and playing on makes the game a
    sandbox.
  - In a game of several, the scenario goes on unchanged for the others. Only
    the losers are asked whether to keep playing. If they do, the scenario's
    rules stay, because what is unlocked is the same for every player. If the
    scenario is won later, they have still lost, and it does not count as won
    in their achievements.
  - When the game runs the company, no player of several loses.
  - The company starts again with its capital, as in every other game. Its next
    insolvency counts for whoever runs it then.
  - A missed objective and the town's bankruptcy still end the scenario for
    everybody.
- **`ferry_stoppages`** stops the ferry that competes with the car shuttles
  ([TRANSIT.md](TRANSIT.md)) from the start of `from` to the end of `to` (the
  same day when left out), because of a `"strike"` or a `"storm"`. Two may not
  share a day. The dates are the scenario's, so every player's machine and every
  replay stops it at the same tick; the change is a command
  (`SetFerryStoppedCommand`) and is saved with the crossing. A notice says when
  the ferries stop, until which day, and when they sail again.
- **`power_links`** opens direct-current links
  ([NETWORKS.md](design/NETWORKS.md#direct-current-links-issue-1756-28-december-2026))
  through a tunnel on the day `on`, finished and paid for by nobody
  (`OpenPowerLinkCommand`, `PowerLinkOpening`). Places are map metres.
  - The cable lies in the first bore, to the left as the tunnel was built. When
    a link lies there already it takes the second bore, and when both have one
    nothing is built. Further links are the players' to build.
  - `tunnel` is a place over the tunnel, on the map within the reach of a
    tunnel command.
  - `stations` are the two converter stations. Each has `x` and `z`, `turn`
    (the way its cable side faces, degrees clockwise from north; left out, it
    faces its cable's way), `type` (`power.converter_vsc` when left out),
    `cable` (where its cable bends on the way to the nearer tunnel entrance)
    and `grid` (the way of an overhead line of its own voltage from its back;
    the last place joins the pole, substation or grid connection within 12 m).
    Without `grid` nothing feeds the station until somebody connects it.
  - Where buildings, roads or other works stand on a station's place by then, it
    takes the nearest free ground within 600 m.
  - `company` is the id after `power_link:` in what an organisation of the
    government `owns`: it gets the stations and cables, their upkeep and what
    the link earns. Left out, they are the national grid's owner's. The line to
    the grid always is.
  - It opens whole or not at all. When it cannot (another cable being laid in the
    tunnel, no free ground), the player is told why on its day, and it is tried
    again each day. It opens even after the scenario was won or lost, as long
    as the game goes on, and once: the save says which have.

What depends on the ruleset (the seat, the company, the towns' rulesets) is
checked as the scenario starts, before the running game is touched; the game
does not start when it does not fit. A loaded game puts `rules` back over its
ruleset (`Scenarios.Resume`); the towns' rulesets, the seats and the ferry are
in the save. `ScenarioRules` (`Scripting/ScenarioRules.cs`) holds what `rules`
adds, `Core/Rules/ScenarioEvents.cs` the towns, the seat, the stoppages and the power links.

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
  The new game's cheats hold as on a new map, and the author's do not
  (`StartingCityChoices`, #2105): unlimited money and the state's offices of
  god mode are set from the new game, and "Take the municipality without an
  election" gives the player the mayor's office at once. A saved game that
  is loaded keeps what it was saved with.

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

The Channel Tunnel scenario's city (`-osscenariotown channel-tunnel`, issue
#1414) is laid by the same builder on a real map, from the plan in
`Core/Setup/TunnelTownsPlan.cs`: two towns, Folkestone and Hythe (about
8 000 residents) and Coquelles (about 3 000), a shuttle terminal by each,
one motorway and one railway a side from the map's edge, and the tunnel.
All of it is laid by the script; the map gives only the ground, the sea bed
and the municipalities.

- It is built in December 1997 and saved for 1 January 1998. A test
  (`EverythingThePlanNamesExistsOnTheDayItIsBuilt`) checks the trains, their
  cars and the buildings the plan names against the dates in their packages:
  the lorry trains are the first ones (`ct-hgv-shuttle-breda`, 1994).
- Elections follow the rulesets' own years, counted back: the English
  district votes in May 1999, as it did, and the county in May 2001 (really
  that June). Two
  dates are not the real ones, and no key of a scenario sets them: Coquelles
  votes in March 2002 (really 2001; France put its vote of 2007 off by a
  year), and the state's first election falls on a day drawn from the game's
  seed, 200 days to four years after the start.
- The builder reads the map folder `Channel Tunnel depths`
  (`-osscenariotownmap` names another) and refuses one of another size. It
  does not copy the map: put it into the package as `maps/channel-tunnel`.
- The tunnel is 49.3 km long, in twin bores, cut into 124 pieces of about
  400 m, because one piece of track is one signal block. It is no steeper
  than 1.21 %, and has at least 20 m of ground over the rails under the sea.
  It runs under the low coast rather than the hills behind it: a new
  track's end may be at most 120 m below the ground.
- Britain drives on the left: the builder gives the map's British
  municipalities (`TunnelTownsPlan.LeftHandAreas`) sides of their own before it
  lays anything ([ROADS.md](ROADS.md), "Sides by place"). They are saved with
  the city. Trains keep to the left on both shores and in the tunnel.
- The terminals, the tunnel and the two shuttle lines belong to the operator
  `shuttle`. The builder adds it for its own run; the scenario's `rules` must
  define an operator and a company with that id.
- Whatever the game refuses to build is logged with its place and reason, and
  the run fails before the towns are filled.
- The plan's tests (`TunnelTownsPlanTests`) hold heights sampled from the map,
  so they run without it. Sample them again if the map or a route changes.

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
comment where they were. The keys of "A scenario's own rules, towns and
events" cannot be changed in the panel either, but they are data: the draft
keeps them (`ScenarioDraft.Extra`) and the written file has them as they were.
Editing such a scenario puts its `rules` in force, so its company can build in
the city. An unlock or objective whose only condition was a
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
| `company_money` | euros | The cash of the company a player runs (issue #1414) |
| `company_profit` | euros | What its last twelve closed months earned less what they cost |
| `company_insolvencies` | times | How often it went insolvent |
| `shuttle_cars` | vehicles | Cars that took a car shuttle in the last twelve months, this one so far among them |
| `shuttle_coaches` | vehicles | Coaches, the same |
| `shuttle_lorries` | vehicles | Lorries, the same |
| `shuttle_punctuality` | fraction | Share of the car-shuttle trains due in the last twelve months that left on time |
| `shuttle_share` | fraction | The car shuttles' share of the through traffic that crossed in the last twelve months; the rest took the ferry |
| `shuttle_turned_away` | vehicles | Through traffic turned away at a car-shuttle terminal in the last twelve months |
| `shuttle_wait_minutes` | minutes | Average wait at the car-shuttle terminals in the worst of the last twelve months |
| `car_free_share` | fraction | Share of the households with a home that own no car, from the daily recount (#659) |
| `transit_share` | fraction | Share of yesterday's trips made by public transport, those that drove or rode to a station among them (#659) |
| `walkability` | fraction | Share of everyday needs within a 15-minute walk of home, the residents' average, worked out on the first of the month (#659) |
| `green_space` | fraction | Share of the ground within 100 m of home that is green, the residents' average, worked out on the first of the month (#659) |
| `score` | points | The city's score as booked on the first of the month (#658, [design/GOALS.md](design/GOALS.md)) |
| `rebuilt_share` | share | Repaired share of the calamity the recovery goal is about (#769, [design/DISASTERS.md](design/DISASTERS.md)) |

The `company_` figures are those of the first company in the rules' order
that someone plays, and 0 while nobody plays one. The `shuttle_` figures are
0 until there is something to count ("Car shuttles" in
[TRANSIT.md](TRANSIT.md)). An objective is met the first day its condition
holds, so ask for a good share, punctuality or wait together with a year's
vehicles, which take the year to reach:
`at_least = { shuttle_cars = 2000000, shuttle_punctuality = 0.9 }, at_most = { shuttle_wait_minutes = 45, company_insolvencies = 0 }`.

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
