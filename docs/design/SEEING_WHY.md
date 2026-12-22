# Seeing why: design note (M14, phase 3 of #1161)

Group WHY: #664 "Why?" on every number, #666 traffic route tracing, #674
ridership flow map, #680 residents' thoughts, #681 farms, fisheries and
forests visible, #684 service levels visible, #758 named residents.
Checked against main at 72eac80d.

Each issue shows the player something the simulation already knows. The
work is reading existing state, splitting a few formulas into their parts,
and drawing the result cheaply. The only additions to saved state are
per-leg load counters (#674) and, if the maintainer picks it, service levels per
district (#684).

## Where things stand

**Already explained.** Land value: `LandValue.Explain` gives a
`LandValueExplanation` with signed `LandValueFactor`s and `Main(4)`, shown
by `LandValueOverlay` and `BuildingInspector`. Demand: one main reason
(#678, `DevelopmentDemand.MainReason`, the line under the demand bars in
`ZoningHud`), but no breakdown. Wellbeing: `WellbeingBreakdown` grades
eight parts, and the household card shows the weakest and the strongest.
Firm profit: `FirmAccounts` (sales, exports, inputs, freight, wages, rent,
taxes) sits in a tooltip on `FirmInspector`, and `FirmFacts` gives the
outlook. Votes: #763's `VoteExplanation.Why`.

**Missing for #664.** `Electorate.UpdateApproval` (`Core/Politics/Opinion.cs`)
adds five terms per household (mood, trust, ideological distance, news,
local projects) and keeps only the sum. `HouseholdRules.Satisfaction`
(`Core/People/Households.cs`) adds seven terms (jobs, rent share, debt,
quality of life, commute, health, worship) and returns the clamped score.
Budget categories have their ledger keys (`BudgetMonth.Income`/`Expenses`
grouped by `TreasuryCategories`), but no screen shows what is inside one.

**#680.** Nothing writes a household's own sentence. The inputs exist: the
satisfaction terms, the eight topic satisfactions per household
(`Electorate.TryGet(householdId)`), today's trip outcomes, homelessness,
job seeking, wellbeing. The town-wide citizen feed already exists: once a
month `PoliticsWorld` publishes "Residents complain about ..." for the worst
topic.

**#758.** The foundation was built under #774: `CultureNameCatalog`
(`Core/Naming/CultureNames.cs`) generates `person`, `firm` and `district`
names from `names/<culture>.toml` (package `core.names`: neutral, `pt`,
`us`, `ja`), keyed by the world seed and an id, display-only, with the
culture picked by `RegionKit.CultureFor`. MODDING.md says "nothing in the
game's screens asks for one yet". Two gaps remain. A `person` pattern
draws the sex from its pattern list, not from `Person.Sex`. The family
name is drawn per person, so a household's members do not share it.

**#666.** Agents keep their whole `Route` and a `Step` index
(`TrafficAgent`). The steps before `Step` are the way already driven,
unless a reroute replaced the route (`TrafficSim.Congestion.cs`). Every
lane keeps a queue. `HouseholdTraffic` maps agent to `Journey` (a
`TripRequest` with `From`, `To`, purpose, `Weight`), but the map is
private; only `IsHouseholdTrip` and `WeightOf` are public. Freight has
`TrafficFreightCarrier.TryOnBoard`. `VehicleRouteView` draws one vehicle's
remaining way. No screen shows where a road's traffic comes from or goes.

**#674.** `TransitStatsBook` / `LineDayStats` count by line and hour, not
by leg. `BusService.RecordBoarding` has the stop index and `StopCall.Load`
at every call but does not pass them on. `LineMapView` draws each line at
one width, and lines sharing a street are drawn on top of each other.

**#681.** The data is all there, Unity-free: `FarmFields` (crop, stage,
condition, yield, irrigation), `ForestStands` (`TryGetAt`, kind, age,
volume, canopy, wildfire scars) and `FishingGrounds` (`TryGetAt`, kind,
reserve, capacity, stock). All three docs list "no inspect panel, overlay,
console command or notification". `FieldPresenter` draws the fields;
stands and grounds are not drawn.

**#684.** Staffing is real (#299: `ServiceBuilding.Staffed`, `StaffingBp`).
`SetServiceLevelCommand` sets a level per category (`ServiceLevels`, saved,
permission `services.level`), but "No panel sets it yet" (SERVICES.md).
Response times per district exist (#741: `ResponseReport`, a map mode, the
Statistics Services tab). Coverage per district is in `DistrictComparison`.

## #664 "Why?" on every number

**What the player sees.** A figure that can be explained has a small why
glyph beside it. A click opens a **why card** with a row of bars: each
part's picture, then a bar going right (green, it adds) or left (red, it
takes away), longest first. Small parts are folded into "other". Names and
amounts appear on mouse-over. A part with a fix has a door to it: the lens
that shows it, or the panel or tool that changes it (high rents lead to
Housing, long commutes to the traffic lens).

| Figure | Where | Parts |
| --- | --- | --- |
| Approval | status bar, Politics | Mean over electors of mood (by its eight topics), trust, how close the party stands, news, local projects |
| Demand, per use | status bar, zoning legend | Would-be arrivals (jobs, quality of life, open jobs), homeless, the empty homes kept for moves, premises wanted, room for job seekers, taxes over neutral, minus vacant and building |
| Land value | overlay note, building card | `LandValueExplanation` as it is |
| Budget category | treasury bars | Its ledger lines; services: the five costliest buildings; transit: the lines |
| Firm profit | firm card | `FirmAccounts`, then the causes `FirmFacts` knows (outage, short of staff, inputs short, weak sales) |
| Satisfaction | household card | The seven terms |

**Underneath.** Presentation only: no command, nothing saved.
`Core/Explain/WhyParts.cs` (new, Unity-free) is a list of `WhyPart`
(icon, `[Localised]` label, signed value, unit, door id) with `Top(n)` and
the fold. The formulas are split so the parts and the result cannot drift:
`HouseholdRules.SatisfactionParts` returns the terms and `Satisfaction`
becomes `Clamp(Sum(parts))`, `Electorate.ApprovalParts` is what
`UpdateApproval` calls, and `DevelopmentDemand.Parts(use)` sits next to
`MainReason`. A test asserts `Sum(parts) == result` on seeded cities, so
the simulation and saves do not change. `UI/Explain/WhyCard.cs` (new) is
the card. A figure registers a `Func<WhyParts>`.

**Cost on a big city** (250 000 people, about 100 000 households). Parts
are built only when a card opens. The approval parts walk the electorate
once, about 1 ms, and are cached until the next game day. The rest is
constant work. No tick cost, no frame cost, no save. Effort **M**.

## #680 Residents' thoughts and #758 named residents

**What the player sees.** A household card is headed by its family name
("The Silva household"). Each person has a full name, and each firm a
trade name. Under the title is a speech-bubble glyph with **one sentence**
in the household's voice: "We can't keep up with the rent." "Three of us
are still looking for work." "The bus never came, so we gave up." "We
like it here: the school is close." A person's card has its own sentence
when one person stands out (a pupil with no school place, a two-hour
commute); otherwise it shows the household's. The why glyph beside it
opens the satisfaction card. The sentence is the top part of that
breakdown, in words.

**Underneath (#680).** `Core/People/Thoughts.cs` (new, Unity-free) weighs
the satisfaction parts, the topic satisfactions, today's trip outcomes
(gave up, cruised for a space, long trip), homelessness and the worst
wellbeing part. It picks the heaviest cause, good or bad, by the weights
the score uses, and maps it to one of about 40 marked, translated
templates. Ties are broken by household id, so the result is the same on
every machine and after a reload. Read only. Cost: constant per open card.
Effort **S**.

**Underneath (#758).** This extends #774, and names stay display-only and
unsaved. The toml format gains parts the code reads by name (`family`,
`given_m`, `given_f`), a `person_order` pattern over them
(`"{given} {family}"`, `"{family} {given}"`), and `spouses_keep_names`. A
file without them keeps its `person` patterns. `Core/Naming/ResidentNames.cs`
(new) is the API the cards call: `Household(householdId)`,
`Person(householdId, personId, sex, role)`, `Firm(firmId, industryId)`,
keyed by persistent ids. The culture comes from the region kit of the
municipality the home is in. Children take the household's family name.
An adult who moves out keeps the name, because the person key draws it.
Names may repeat for people, as in real cities; firms use the catalog's
`inUse` set. Cost: a hash and two lookups per name; no memory, no save.
Effort **S**, plus data. For a universal game, ship at least four more
cultures before release from outside Europe and North America (for
example Brazil, India, Nigeria, Indonesia), written as invented pairings,
as MODDING.md requires.

## #666 Traffic route tracing

**What the player sees.** A **trace** button (two arrows from a point) on
a road's or a junction's card. While it is on, the map dims and shows:

- the way ahead of the vehicles on the road, one ribbon per lane, wider
  where more go ("going to" colour);
- the way behind them, where it is known ("coming from" colour);
- discs at the trips' ends, sized by count, by kind: home, work, school,
  shop, leisure, firm or yard, the map edge (through traffic,
  in-commuters);
- at a junction, its turning counts: one arrow per movement, as wide as
  the vehicles that took it.

The card counts trips by purpose in pictures (work, school, shopping,
freight, bus, service, through); figures show on mouse-over. The trace
**accumulates** while it stays open, so a minute of watching gives a fair
sample. Closing the card clears it.

**Underneath.** Presentation only. No command and no save, so in
multiplayer each player traces on their own screen.
`Core/Traffic/RouteTrace.cs` (new, Unity-free) sums weighted lane lists
into counts per lane and per turn, and ends into a 100 m grid.
`Presentation/Traffic/RouteTraceView.cs` (new) reads the agents in the
segment's lane queues (a junction's approaches and turns) and adds
`Route.Steps[Step..]` ahead and `[0..Step)` behind. For a rerouted agent,
a dashed straight line joins the route behind back to the trip's origin.
The one change in `Simulation/` is a read accessor,
`HouseholdTraffic.TryTrip(agent, out TripRequest)`. Freight comes from
`TryOnBoard`, and line and service vehicles from their own lookups. Counts
use `Weight`, as the statistics do, and the card says the trace is sampled
at fast paces. Traffic summed beyond the municipality (`OutsideFlows`) has
no agents, so it shows as an arrow at the boundary.

**Cost on a big city.** A refresh reads one segment's agents (a few dozen,
rarely 300 on a jammed arterial) and walks their routes. That is under
100 000 dictionary adds, under 1 ms, every 2 s of real time while on. At
most 2 000 agents are kept. One ribbon mesh is rebuilt per refresh over
`TrafficFlowView`'s lane polylines. Off, it costs nothing. Effort **M**.

## #674 Ridership flow map

**What the player sees.** The Transit lines lens gains a legend row,
**Ridership**. Each line is drawn stop to stop, as wide as the riders on
that leg in a day (real trips, scaled as the statistics are). Its colour
goes from the line's own colour, through amber where vehicles ran over
comfort load, to red where riders were left behind. Lines sharing a street
are drawn side by side (new: today they overlap). Mouse-over a leg gives
the line, the two stops, riders a day, the busiest hour's load against
capacity, and crowded calls. A click opens the line as now. The lines
panel's "Yesterday" block gets the same picture as a strip of bars in stop
order.

**Underneath.** A small, saved simulation addition. `LineDayStats` gains
per-leg arrays (`LegRiders` = the sum of `StopCall.Load` leaving each stop
times `TripsPerRider`, plus `LegCalls`, `LegCrowded`, `LegLeftBehind`),
today and yesterday. `RecordCall` takes the leg index `RecordBoarding`
already has. Nothing in the simulation reads them. A line whose stops are
edited resets its arrays, and the panel says "counting since the change".
The `TransitStatsBook` save format goes to 2. Old saves start empty and
fill after a day. Ferries, monorails, cable cars, funiculars and
helicopters keep their own figures, so they are drawn at one width from
their day's riders.

**Cost.** In the tick: one array add per stop call, which is noise.
Memory and save: about 24 bytes per leg. A big network of 300 lines × 30
legs is about 220 KB before compression. Drawing reuses `LineMapView`'s
ribbons with a width per leg, rebuilt when the lens opens and once a game
hour. Effort **M**.

## #681 Farms, fisheries and forests visible

**What the player sees.** One new lens, **Food and timber** (Land and
planning group). Its legend's first row steps through three views, as the
accessibility lens steps through modes:

- **Fields** by stage (bare, sown, growing, ripe, fallow): darker where
  irrigated, hatched red where drought cut the last yield.
- **Woods** by maturity (young, growing, ready to fell), managed or
  reserve, wildfire scars.
- **Fish** grounds by stock against capacity (healthy, fished hard,
  collapsing), with marine reserves outlined.

Each view has its #685 "to improve" line. The note describes the place
under the camera. With the lens on, a click opens a small read-only card.
A field: crop picture, stage, expected and last yield, water, the farm (a
link). A stand: kind, age, timber, felling age, the yard working it. A
ground: stock and capacity bars, the fleets fishing it, reserve or not. A
farm building's card lists its fields with crop pictures.

**Underneath.** Presentation, plus one accessor: `FarmFields.TryGetAt`, a
scan of the fields' bounds on click only (fields number in the low
thousands). The lens is a `LayerLens` over derived layers (`harvest-fields`,
`harvest-woods`, `harvest-fish`). No command, nothing saved.

**Cost.** Stands are a dense 64 m grid: about 600 000 cells on a 50 km
map, 10 to 20 ms for a full paint. So the lens paints in slices of tiles
over frames, nearest the camera first. It repaints only when its session
changes: fields daily, stands monthly, grounds weekly (a 128 m grid, a
quarter of the work). Off, it costs nothing. Effort **M**.

## #684 Service levels visible

**What the player sees.** A new **Services** tab in the Finances manager,
next to Budget, because a level spends money. There is one row per
category (its picture). Each row has: the level with − and + in 10 % steps
(`SetServiceLevelCommand`), staff at work against posts as a bar, posts
open, the month's cost at this level, the share of households served, and
the mean emergency response time where the category answers calls.
District chips at the top switch the figures from the whole town to one
district. A row's why glyph explains short staffing: no skilled workers in
commuting reach, or the level cut. The tab is greyed with the reason where
the state runs the category or the office lacks `services.level`.

**Underneath.** `Core/Services/ServiceLevelReport.cs` (new, Unity-free)
sums `Staffed` and `ServiceStaffing.Posts` by category and by district
(the district cell at each building). It takes coverage from
`DistrictComparison` and response times from `ResponseReport`. The control
is an existing command, so multiplayer and permissions are already
handled.

**Cost.** It is rebuilt every 2 s while open: one pass over hundreds of
buildings and the 2 000-call log, under 1 ms. Effort **S** with a
city-wide control. Effort **M** per district (choice 3b): a new command,
`ServiceLevels` by district, staffing split in `ServiceMonthSystem`, and
`services.levels` version 2.

## Order and dependencies

1. `WhyParts` and the split formulas (#664) come first. #680's sentence
   is the top satisfaction part, and #684's why glyph uses them.
2. The `ResidentNames` API is fixed by this note. The card lane codes
   against a stub that returns "" and merges after NAMES.
3. #666 and #674 share no foundation with the rest and can start at once.
4. #681 and #684 are independent. #684's why glyph goes in at the merge.

## Proposed lanes

| Lane | Model | Issues | Owns |
| --- | --- | --- | --- |
| WHY | Opus | #664, #680 | `Core/Explain/` (new), `Core/People/Thoughts.cs` (new), `Households.cs`, `Opinion.cs`, `DevelopmentDemand.cs`, `UI/Explain/` (new), `HouseholdInspector.cs`, `HouseholdFacts.cs`, `FirmInspector.cs`, `FirmFacts.cs`, `Hud.StatusBar.cs`, `ZoningHud.cs`, `LandValueOverlay.cs`, `TreasuryView.cs` |
| NAMES | Sonnet | #758 | `Core/Naming/` (with new `ResidentNames.cs`), `StreamingAssets/Packages/core.names/`, `PeopleConsole.cs` |
| FLOWS | Opus | #666, #674 | `Core/Traffic/RouteTrace.cs`, `Presentation/Traffic/RouteTraceView.cs` (new), `RoadInspector.cs`, `JunctionInspector.cs`, `HouseholdTraffic.cs` (accessor only), `Core/Transit/TransitStats.cs`, `BusService.cs` (the one call), `LineMapView.cs`, `Core/Transit/LineMap.cs`, `LinesPanel.cs` |
| LANDS | Sonnet | #681, #684 | `UI/Hud/HarvestOverlay.cs`, `UI/Inspect/FieldInspector.cs`, `StandInspector.cs`, `FishGroundInspector.cs` (new), `BuildingInspector.cs`, `FarmFields.cs` (accessor), `LensTaxonomy.cs`, `LensHelp.cs`, `Core/Services/ServiceLevelReport.cs` (new), `EconomyPanels.cs`, `EconomyPanels.Services.cs` (new) |

Docs are added sections. WHY adds "Why cards" to UI.md. NAMES extends
MODDING.md "Names per culture". FLOWS adds to TRAFFIC.md and TRANSIT.md.
LANDS adds to FARMING.md, FORESTRY.md, FISHING.md and SERVICES.md, and
takes out the "no panel" and "no inspect panel" lines. New console
commands (`trace`, `harvest`) go into COMMANDS.md in the same commit.

## Choices for the maintainer

1. **How a why card opens.**
   - a) A why glyph beside each figure that has one *(recommended)*: easy to find, and the figure's own click still opens its panel; it adds small glyphs.
   - b) Right-click on any figure: nothing new on screen, but hard to discover.
   - c) The top three parts in the hover tooltip, with no card: cheapest, but no room for doors to the fix.
2. **What a leg's width shows on the ridership map.**
   - a) Riders a day, coloured by crowding *(recommended)*: where people travel and where it hurts, in one picture.
   - b) Average load per vehicle: crowding directly, but a busy, frequent line looks quiet.
3. **Service level control.**
   - a) City-wide per category, with figures by district to read *(recommended)*: the existing command and save, size S.
   - b) Per category and district: staff the centre's police more, but a new command, save version and staffing split, size M.
4. **Which names a city gets.**
   - a) The region kit's culture plus a data-set share from other cultures *(recommended)*: real cities are mixed; names stay display-only, with no ethnicity attribute and no effect.
   - b) Only the kit's culture: simplest, but a port city of millions has one style of name.
   - c) Picked on the new-game screen: flexible, but one more setting few will touch.
5. **Where thoughts appear.**
   - a) On the cards, and the monthly citizen feed quotes a named resident ("Ana Costa, Bairro Alto: the bus never comes") *(recommended)*: personal, at no cost.
   - b) The cards only: smallest.
   - c) Also bubbles over homes: lively, but noisy and a per-frame marker cost.

Decided without asking: the trace accumulates while open, and the way
behind is exact unless rerouted. Farms, woods and fish share one lens. The
Services tab lives in Finances. Names are never saved. Approval parts are
cached for a game day.

## Left out

- **A why over time** (how approval's parts moved month by month): this
  needs saved parts per month. It goes to M15 with polls by district,
  which POLITICS.md already lists as not yet.
- **Tracing riders' journeys** (where a stop's riders come from): rider
  records in `BusService` would have to carry an origin. Do it after #674
  shows where the loads are.
- **Per-leg loads for ferries, monorails, cable cars, funiculars and
  helicopters**: they run fixed cycles with their own figures. This waits
  for #434 to move them onto the shared model.
- **Notifications for bad harvests, felled-out woods and collapsing
  stocks**: these need advisor thresholds tuned against real seasons. They
  belong with the advisors' next pass.
- **Renaming households and firms, and names on vehicles and signs**: a
  rename needs a saved name table, which this design avoids.
- **Pedestrian traces**: the same code would work, but thousands of
  walkers on a square give unreadable ribbons. Later, if players ask.

## Decided (maintainer, 15 December 2026)

These answers settle the choices above; where they differ from a recommendation, they win.

- #664: a why glyph beside each figure opens the card.
- #674: leg width = riders a day; colour = crowding.
- #684: service levels city-wide per category, figures by district.
- #758: names from the region kit's culture only (not the recommended mix).
- #680: thoughts on cards and in the monthly citizen feed.
