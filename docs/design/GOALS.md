# Goals: career, challenges with grants, five scenarios

Design note for #647 (Career mode with milestones), #651 (Challenges with
grants) and #652 (Five short scenarios), M14. Read at main 72eac80d.
Agreed by the maintainer on 15 December 2026 (decisions at the end).

## Where things stand

More exists than the issues say (they were filed at 3bb34bbb, before #829
and #914).

**Career (#647) is mostly built.** `NewGameCard.Career` is a mode card on
the new-game screen (`UI/Menu/NewGamePage.cs`). `GameFlow` queues
`BeginRulesCommand(UnlockMode.CareerUnlocks, CareerMilestones.LockedAtStart())`.
`Core/Setup/CareerMilestones.cs` is a table in code with seven steps, from
Village (300 residents: fire, buses) to Metropolis (100 000: airports).
`Scripting/CareerSystem.cs` reads the population once a day and queues
`CareerMilestoneCommand(index)` (`Commands/CareerCommands.cs`). That command
adds `UnlockedFeature` entries and posts one notice. The placement commands
refuse a locked feature through `Core/Rules/FeatureGate.Refusal`, which names
the residents needed. Tests: `CareerMilestonesTests`, `FeatureGateTests`.
Nothing is saved except `rules.state`. What is missing, as UI.md "Career"
says itself:

- A locked tile in the dock gets its tooltip from
  `GameAchievements.WhyLocked` (`Scripting/AchievementSystem.cs`). That
  reads only a scenario's `UnlockRule`s, so in a career game it says
  "locked by the scenario".
- There is no progress line for the next milestone.
- A ruleset or mod cannot choose its own milestones, because the table is
  C# and the command carries an index into it.
- The issue says "services, transport modes **and rules**". `Features.PolicyPrefix`
  (`policy.`) is declared in `Core/Rules/RulesState.cs`, but nothing checks
  it: `EnactPolicyCommand` (`Commands/PolicyCommands.cs`) never calls
  `IsUnlocked`.
- A milestone posts a notice and nothing else. There is no reward or
  celebration beyond that.

**Grants exist, but they pay first and check later.** `GrantRule` lives in
`Core/Economy/Seams.cs` and `Grant`/`GrantStatus` in `MunicipalBudget.cs`. The
fiscal profile in `core.economy/economy/fiscal.lua` lists `grants` with
`amount`, `co_funding`, `deadline_months`, `requires` (a `ProjectTags` tag)
and `min_population`. The player applies from the budget panel's Grants
section (`UI/Economy/EconomyPanels.cs`, `ApplyForGrantCommand`). The grant
is decided in about two months, paid, and clawed back unless the project's
spend is reported. That rewards *spending* on a tag, not an *outcome*. #651
asks for the opposite: a goal the state offers, paid when it is met.
`MunicipalBudget.Receive(line, cents)` already books one-off income.

**Scenarios are a full system with one example.** `Scripting/Scenario.cs`
loads Lua with `unlocks`, `objectives` (`by` deadlines, `optional`), `pace`,
`construction_speed`, `continue_with`, `asset_dates`, an optional `map` and
a starting `city` (`.ossave` in the package). `ScenarioSystem`
(`Scripting/Rules.cs`) checks them once a day. The end question, the debrief
(`ScenarioDebriefPage`), the objectives card (`NextGoalsHud`,
`ObjectiveCard`), the scenario editor panel and the export all work.
`core.scenarios` ships only `river-town.lua`: no map and no city, Portuguese
rules, ten years. Scenarios can call `build_road`, `zone`,
`place_service_building`, `demolish_building`, `set_weather` and more
(`Scripting/ScriptCommands.cs`). They cannot trigger a disaster, although
`TriggerDisasterCommand` has a rules-only `Scripted` flag for exactly that.
They cannot lay track either. Scenario cards have no picture.

**Statistics the five scenarios and the challenges need, and don't have.**
`RuleStats` (`Scripting/RuleStats.cs`) is a fixed list. It has no service
coverage, commute time, damaged buildings or abandoned buildings. The data
behind all four is already in saved state:

- `ServiceCoverageMap`, assigned monthly by `ServiceMonthSystem.RunMonth`
  and saved, with `ServiceCoverageLayer.ServedShareBp`;
- each household's commute, in `people.households`;
- the disaster damage records;
- `BuildingCondition.Abandoned`.

**Maps.** The island layout already exists (MAPS.md "Layouts of invented
maps"): four sea sides, with a mainland headland 200 m across a strait.
Rivers and lakes are there too. A train line can leave the map by a railway
end (`OutsideLinks`). Ferries cannot leave the map.

## #647 Career: finish it

**What the player sees.** At the top of the bottom-left goal card
(`NextGoalsHud`) sits a row with the next step's picture (a skyline that
grows with each step) and a bar of residents against the target. Mouse-over
shows the step's name, "1 240 / 3 000 residents" and the pictures of what
it opens. A locked tile in the dock shows the lock and, on mouse-over,
"Opens at Town: 3 000 residents". When a step is reached, the celebration
banner (`CelebrationHud`, as for achievements) shows the new tools' pictures,
and the camera does not move. The notice stays on the timeline. Some
policies now come later as well (see choice 4).

**Where in the HUD.** No new panel. The progress row goes on the existing
goal card, above promises and ideas, and only in career games. Locked
tiles keep the dock's existing lock style (UI.md, `Hud.Dock.cs`). The policy
panel greys locked policies with the same `LockedBecause`.

**Underneath.**

- *Milestones as data.* Move the table into the ruleset's package, as
  `career = "career/career.toml"` next to `rulesets` in the manifest. Each
  step has an `id`, `population`, `name`, `features`, an optional `reward`
  (money) and an optional `picture`. `core.rules` ships today's seven steps.
  A region's ruleset may ship its own, and the default is used otherwise.
  The table is read when the game starts, like the scenario.
- `CareerMilestoneCommand` carries the step's **id** (a `FixedString64`),
  not an index, so a mod reordering the table cannot open the wrong step.
  It stays rules-queued. `Validate` checks the id's length. No save change:
  what is open stays in `rules.state`. An old save's career game reads the
  default table, and its features are already unlocked or locked by name.
- `GameAchievements.WhyLocked` asks `CareerMilestones` (the loaded table)
  when the mode is `CareerUnlocks`. `FeatureGate.Refusal` already does.
- *Policies.* `EnactPolicyCommand.Apply` checks
  `RulesStateAccess.IsUnlocked(em, "policy." + id)`, and so does the
  policies panel. Repealing is never locked. A policy already in force when
  a scenario or career locks it stays in force.
- *Reward.* `CareerMilestoneCommand` books the step's `reward` as
  `grant:career_<id>` with `Budget.Receive` (choice 3). It is paid on the
  same tick on every machine. With unlimited money it is paid and ignored,
  as everything else is.
- Lua: `game.query("career")` returns the steps and which are open, for
  plugins.

**Cost.** Simulation: nothing new (still one daily population read). The
card reads the rules state every five seconds, as it does now. Save: none.
Effort **M** (the data move, the policy gate and the HUD row).

## #651 Challenges with grants

**What the player sees.** A few times a year, the state or region offers a
goal on the goal card. It shows a picture (the service's or utility's
pictogram, or a bus for transport), a tick to accept and a cross to decline.
Mouse-over gives the words, the reward and the deadline, for example:

- "Every child within reach of a primary school, by 2031: 1 500 000";
- "All sewage treated by 2030: 2 000 000";
- "Commutes under 25 minutes on average, within 4 years".

An accepted challenge stays on the card with a progress bar, like a promise
(`PromiseGoalView`). When it is met, the money arrives with a coin sound and
a short banner. When it is missed it goes quietly, with a notice, and costs
nothing. The budget panel's Grants section lists challenges under the
existing grants: offered, accepted with progress, paid and missed.

**Where in the HUD.** On the goal card, and nowhere new. It is the city's
goal surface already (objectives, promises, next goals), so offers sit
where the player looks for "what next". The card shows at most two offers
and three accepted challenges. Accepting from the budget panel works as
well.

**Underneath.**

- *Data.* A `challenges` list goes in the fiscal profile, beside `grants`
  (choice 1), so each region's state offers its own: France, Portugal and
  the generic profile used by the US kit and every other region. Each entry
  has:
  - `id`, `name` (English, for translation) and `picture`;
  - `goal`: `at_least`/`at_most` over statistics, the scenario syntax, so
    progress can be measured as the lowest part's share;
  - `offer_when` (a condition text);
  - `deadline_months`;
  - `reward` (money);
  - `cooldown_years` after a decline or a miss.

  The generic profile ships about eight: schools, health, sewage, water,
  power, commute, a first transit line, unemployment. France and Portugal
  ship regional versions, named like their state programmes and scaled to
  their money.
- *Model.* Unity-free `Core/Goals/ChallengeBook`: offers, accepted (day,
  deadline), outcomes and cooldowns. It is tested in .NET.
  `ChallengeProgress.Of(goal, stat reader)` gives the bar.
- *System.* `Scripting/ChallengeSystem` runs on the first day of each month.
  It queues rules commands, as `CareerSystem` does:
  - `OfferChallengeCommand(id)` for each rule whose `offer_when` holds and
    that is not cooling down, at most two open offers. The order is fixed:
    the list's order, rotated by the month number, with no RNG.
  - `ChallengeResultCommand(id, met)` when an accepted goal holds (pays
    `grant:challenge_<id>` through `Budget.Receive`) or its deadline passes.
  - An offer not accepted within three months lapses.
- *Player commands.* `AcceptChallengeCommand(id)` and
  `DeclineChallengeCommand(id)`. Both need `Permissions.FinanceGrants`, the
  same office as `ApplyForGrantCommand`, so in co-op the finance office
  decides. Each is refused when there is no such open offer.
- *Statistics* (a shared foundation with #652), added to `RuleStats`'s known
  list:
  - `served_primary_school`, `served_secondary_school`, `served_health`,
    `served_fire`, `served_police`: shares from the saved coverage map,
    computed when `ServiceMonthSystem` assigns it and cached;
  - `commute_minutes`: mean one-way commute of residents who work, from the
    daily people recount;
  - `damaged_buildings` and `abandoned_buildings`: counts from saved state.

  All of them read saved state, so a loaded game checks the same way. "Within
  10 minutes" in the issue becomes "within the school's reach with a place
  free", which is what coverage means in this game. The tooltip says that,
  not "10 minutes".
- *Modes.* Challenges are on in sandbox and career, with a new-game toggle
  under Advanced settings ("State challenges", on by default). It is saved in
  `core.game` version 7. A scenario has them off unless it says
  `challenges = true`, so its story stays its own. Cheats do not turn them
  off.
- *Save.* New section `goals.challenges` (`Core/Goals/ChallengeSaveSection`,
  version 1, after `rules.state`). A save without it starts with an empty
  book. Under 2 kB.
- *Achievements.* The new statistic `challenges_met` goes into the
  achievements' extra statistics, with one achievement in
  `core.achievements` ("Five state challenges met"), allowing assets.

**Cost.** One check a month over about ten rules, reading each statistic
once. The coverage shares are worked out in the monthly assign that already
walks every site: an extra pass over the sites per category. At 100 000
sites and five categories that is under 1 ms a month. The commute mean adds
one sum to the daily recount, which already walks every household. Card: a
five-second read, as now. Save: under 2 kB. Effort **L** (model, system,
four commands, save, statistics, data for three profiles, HUD).

## #652 Five short scenarios

**What the player sees.** Under the Scenario card on the new-game screen
there are six picture cards: these five and River town. Name, region, length
("1 to 3 hours at 4×") and the goals are on mouse-over. Each one opens on
its own map and town, with its objectives on the goal card and the debrief
at the end. Each takes 3 to 5 calendar years at a quarter an hour, so it
runs 1 to 3 hours at 4×. The five use more than one ruleset and region, so
the game does not read as European:

| Scenario | Map and town | Ruleset | Objectives (required; optional) | Twist |
| --- | --- | --- | --- | --- |
| Congested town | Generated, river and hills; 6 000 residents on a car-only grid, one bridge | generic | `commute_minutes <= 22` and `approval >= 0.5` within 4 years; a tram or 3 bus lines | Bus and tram lines are open from the start; parking policies come at year 1 |
| After the flood | River valley; 4 000 residents, the low town flooded the week before | France | `damaged_buildings == 0` and residents back to 4 000 within 3 years; no debt | `trigger_disaster` threatens a second flood in year 2 if no levee stands |
| Rail town | Flat plain; a main-line railway crosses, with a halt and 300 residents | generic (Indian, Japanese, American railway towns) | 5 000 residents and a commuter line leaving the map within 5 years; `commute_minutes <= 30` | Roads to the outside are poor (one rural road); rail is the way in |
| The island | Island layout; 1 500 residents on the island, the outside road on the headland | Portugal (Azores-like) | 4 000 residents and `water_supplied >= 0.98` within 4 years; a ferry line | Bridges locked (choice 6); the town lives by the ferry |
| Mill town | Generated, river; 8 000 residents (#1170), the big works closed last month | generic (Rust Belt, Ruhr, Northern England, Brazilian ABC) | `unemployment_rate <= 0.08` and `abandoned_buildings <= 40` within 5 years | Heavy industry zones locked; offices and tourism open |

**Where in the HUD.** The existing scenario list on the new-game screen, now
with pictures. A new `picture` key in the scenario file points to a PNG in
the package, and without one the card shows the map's preview. The rest
(objectives card, debrief, end question) exists.

**Underneath.**

- *Starting towns* (choice 5). A scripted builder in C#,
  `Tests/EditMode/ScenarioTowns/`, run by hand on pegasus, never in CI.
  For each scenario it makes the map from a seed and layout and lays the
  town with ordinary commands. It runs the simulation until the town
  settles, then saves with the scenario editor's export
  (`ScenarioExporter`), writing into `core.scenarios`. This covers roads,
  zones, track, the river flood and the closed works. It is deterministic,
  so it can be run again when the save format or the sim changes. The
  packages then hold `maps/<id>/` (a generator and seed, a few kB) and
  `cities/<id>.ossave`.
- *Scenario file keys*: `picture`, `challenges` (above) and `region` (a word
  for the card). The length on the card is computed from `pace` and the
  latest objective deadline, so it is not a key.
- *Script commands*: `trigger_disaster { kind, at, severity, radius }` queues
  `TriggerDisasterCommand { Scripted = true }`. It is for scenarios and
  rulesets only and refused from plugins, like `unlock`. There is nothing
  for track; the builder does it in C#.
- *Feature* `tool.bridge`, which a scenario can lock: the road and track
  commands refuse a span over water (`FeatureGate.Refusal`). The island
  uses it.
- Each scenario gets a .NET-free load test (in `RulesetTests`' style: loads,
  its ruleset ships, its statistics exist, its map and city are found) and
  one Unity test that starts it and runs 30 days without an error.
- The names come from `core.names` for the ruleset's region. The texts go
  through `osi18n extract`, like River town's.

**Cost.** No new simulation per frame. A flood runs as any flood does.
Repository: five deflated `.ossave` files. They are not measured yet; the
lane measures them, and each must stay under 6 MB (towns of at most 6 000
residents; the limit was 5 MB until the towns were built, 16 December 2026). Effort **L**. The builder is most of it, and the flood and mill
town need tuning so they are winnable in the time.

## Order and dependencies

1. **Statistics first** (lane 1's first commit): the seven new `RuleStats`
   names. Scenario and challenge files that name an unknown statistic fail
   to load, so lanes 2 and 3 need these before their content merges.
2. Challenges (#651) and career (#647) share the goal card and the money
   path (`Budget.Receive` with `grant:` lines). Lane 1 owns the card, and the
   career row is built there against `CareerMilestones.Next`, whose
   signature lane 2 keeps.
3. Scenarios (#652) need the statistics, `trigger_disaster` and
   `tool.bridge`. The builder can start at once on today's statistics, and
   the objectives are switched on once step 1 is merged.

## Proposed lanes

- **Lane 1, goals-sim (Opus)**: #651, the statistics, and the goal card
  for all three. Owns:
  - `Core/Goals/` (new) and `Scripting/ChallengeSystem.cs`;
  - `Commands/ChallengeCommands.cs`, and the challenge lines appended in
    `CommandPermissions.cs`;
  - `Scripting/RuleStats.cs`, `PeopleRuleStats.cs`, `ZoningStats.cs`, a new
    `ServiceRuleStats.cs`, and `Simulation/Services/ServiceMonthSystem.cs`;
  - the challenge parsing in the fiscal profile reader and
    `core.economy/economy/fiscal.lua`;
  - `UI/Hud/NextGoalsHud.cs`, `NextGoals.cs` and the Grants section of
    `UI/Economy/EconomyPanels.cs`;
  - `Core/Setup/GameSetup.cs` (the toggle and `core.game` v7) and the
    toggle's row in `NewGamePage.cs`;
  - `core.achievements`;
  - docs: ECONOMY.md "Challenges", UI.md "Next-goal card", RULESETS.md
    statistics rows, SAVES.md rows.
- **Lane 2, career (Sonnet)**: #647. Owns:
  - `Core/Setup/CareerMilestones.cs`, `Scripting/CareerSystem.cs`,
    `Commands/CareerCommands.cs` and `Core/Rules/FeatureGate.cs`;
  - `GameAchievements.WhyLocked` in `Scripting/AchievementSystem.cs`;
  - `Commands/PolicyCommands.cs` and the policies panel's lock;
  - `core.rules/career/career.toml` and the manifest key it is read through;
  - docs: UI.md "Career", RULESETS.md "Features".
- **Lane 3, scenarios (Opus)**: #652. Owns:
  - `Scripting/Scenario.cs` (the new keys) and `Scripting/ScriptCommands.cs`
    (`trigger_disaster`);
  - `tool.bridge` in `Core/Rules/RulesState.cs` `Features`, and its refusal
    in the road and track commands;
  - `UI/Menu/ScenarioCatalog.cs` and the scenario card's picture in
    `NewGamePage.cs` (a different method from lane 1's toggle; if that
    is too close, lane 1 hands its row to lane 3);
  - `Tests/EditMode/ScenarioTowns/` and `core.scenarios/`;
  - docs: RULESETS.md "A scenario" and UI.md "Scenarios".

  It needs Unity on pegasus for the builder.

`FeatureGate.cs` belongs to lane 2. Lane 3 adds only the feature constant
and calls `FeatureGate.Refusal` from road and track code it owns. If the
dock's `Hud.Dock.cs` needs a change for `tool.bridge`, lane 3 makes it.

## Choices for the maintainer

1. **Where challenges are defined.** (a) In the region's fiscal profile
   beside `grants` *(recommended)*: one place per region, so region kits
   carry it. (b) Their own TOML files, as achievements are: easy for mods,
   but a second place for the state's money. (c) In ruleset Lua: flexible,
   but no editor can show it.
2. **How a challenge pays.** (a) All on success, nothing up front
   *(recommended)*: simple and outcome-based, unlike today's grants. (b)
   Half up front and the rest on success, clawed back if missed: closer to
   real programmes, but it punishes a miss. (c) Money on success, plus an
   early career unlock: more pull, but it muddles the two systems.
3. **Career milestone reward.** (a) A one-off state grant at each step,
   scaled to the ruleset's starting cash, plus the banner *(recommended)*:
   felt at once. (b) Unlocks and banner only: purer, but less rewarding.
4. **"Rules" in career.** (a) Lock policies by group: parking and traffic at
   Town, taxes and incentives at Large town, the rest at City
   *(recommended)*: matches the issue, at the cost of more locks to explain.
   (b) Leave policies open and lock only services and transport: less to
   learn, but the issue's "rules" is dropped.
5. **Starting towns for the scenarios.** (a) A scripted C# builder that
   saves `.ossave` files and can be run again *(recommended)*: repeatable,
   with no hand work. (b) the maintainer builds them in the scenario editor: more
   character, but they break silently when the sim changes. (c) Lua lays
   the town on the first tick: no binary files, but the town is empty at
   the start, which does not work for congestion or decline.
6. **The island's bridge.** (a) Locked until an optional objective (8 000
   residents) unlocks it as the reward *(recommended)*: a clear goal. (b)
   Never allowed: the purest "no bridge", but the end feels capped. (c)
   Allowed but costly: no lock, but players may simply bridge on day one.

Decided here without asking:

- Challenges are on by default in sandbox and career, and off in scenarios
  unless they opt in.
- A missed challenge costs nothing.
- Scenarios are spread over the generic, French and Portuguese rulesets.
- The length on a scenario card is computed.
- There are no per-scenario achievements; the existing "scenario won"
  covers them.

## Left out

- **Ferries that leave the map** (MAPS.md "Not yet"). The island uses the
  headland's road instead. This is a transit feature for later.
- **Progress bars for scenario objectives** written as free `condition`
  text. Challenges use `at_least`/`at_most` so they can have a bar. Objective
  bars can reuse `ChallengeProgress` later, for objectives in that form.
- **Riders of each line as a statistic.** Daily line counts are not saved
  (ACHIEVEMENTS.md), so no goal here uses them. Saving them belongs to #674
  (ridership flow map). The share of trips made by transit is one since #659
  (below).
- **Career steps beyond 100 000 and per-region step names.** The data
  format allows both, but only the default table ships now.
- **A `build_track` script command.** The builder lays track in C#, and
  there is no other need for it yet.

## Decided (maintainer, 15 December 2026)

These answers settle the choices above; where they differ from a recommendation, they win.

- #651: challenges defined in ruleset Lua (not the recommended fiscal profile).
- #651: a challenge pays all on success.
- #647: a step gives a one-off state grant, its unlocks and the banner.
- #647: policy groups unlock at the Town, Large town and City steps.
- #652: starting towns from a scripted builder (I run it in Unity on pegasus).
- #652: the island's bridge is locked until an optional objective opens it.

# Modifiers, a score to share, playing styles and plugin goals

Issues #654, #658, #659 and #811 (wave 13). Decided by the maintainer: the
score is of the whole city; car-free means the residents own no cars and
parking is locked; the styles unlock new models made for it; whoever shares a
challenge picks its years, ten to begin with, and the score is then frozen
while play goes on.

## What a game keeps: `GoalRun`

`Core/Goals/GoalRun.cs` (Unity-free) holds the modifiers in force, the code,
the start and end months, the score and the settled plugin goals, saved in
`goals.run` ([SAVES.md](../SAVES.md)). `GameFlow.StartGame` makes it once, when
the packages are loaded; nothing changes a game's modifiers afterwards. The
scenario editor has none.

## Challenge modifiers (#654)

Chosen on the new-game page ([UI.md](../UI.md) "Challenge rules"). Several may
be chosen; what they add to the score adds up.

| Modifier | Score | What it does |
| --- | --- | --- |
| Car-free (`car_free`) | +40 % | `HouseholdOps.CarTarget` is 0, so no resident owns a car; `transport.parking` is locked. Buses, lorries, taxis, service vehicles and visitors still drive |
| Island without bridges (`island`) | +20 % | The generated map is land with sea on all four sides, whatever its layout was; `tool.bridge` is locked. Dropped on a real place, a saved map or a scenario's own |
| Tight budget (`tight_budget`) | +30 % | A quarter of the starting money, a scenario's own sum and a starting city's too; no bank lends (`MunicipalBudget.NoLoans`) |
| No motorways (`no_motorways`) | +15 % | `tool.motorway` is locked: none is built, no road is made into one |
| Frequent disasters (`frequent_disasters`) | +30 % | Natural disasters on, three times as often as usual or more, every kind; the disaster commands refuse anything less |

A lock is asked through `FeatureGate`, like a scenario's, and says which
modifier it is from. Unlike a scenario's it never opens. Plugins add their own
([PLUGINS.md](../PLUGINS.md) "Goals and challenges").

## The city's score (#658)

`GameScore` (Unity-free, whole numbers only), booked on the first of each month
by `ScoreSystem` through `RecordScoreCommand`:

| Part | Points | From |
| --- | --- | --- |
| Residents | 300 for each doubling, counted from 100; no most | `population` |
| Approval | up to 1 000 | the mayor's approval; half when there is no politics |
| Services | up to 1 500 | the mean of power, water and sewage supplied and of the served shares of health, fire, police, primary and secondary school |
| Budget | up to 1 000 | half for owing nothing (none left at a year's income of debt), half for a month without a loss and money in the bank |
| Goals | 100 each, up to 1 000 | scenario objectives and state challenges met |

Approval, services and budget count in proportion under 1 000 residents, so an
empty map scores nothing. The sum is multiplied by what the modifiers add. So
a town of 6 000 that is run well beats a poor city of 100 000.

When the challenge's years are over, the next booking is the **final score**:
frozen, told in a notice and a banner, and the city goes on.

## Sharing a challenge (#658)

A **challenge code** (`ChallengeCode`, Unity-free) is a line of text starting
with `OSQ-`: the scenario, or the generated map's size, grid, seed, ground and
climate; the ruleset, difficulty, pace, sides, disasters, regions and
modifiers; the years; and the game version and a fingerprint of the packages.
Base 32 without look-alike letters, with a checksum, so a mistyped code is
refused rather than played wrong. Its first byte is its format: 2 for a
generated map of generator 4 or newer (#1822) or with natural hazards other
than the usual (#1819), so that 0.1.0-rc.1, which looks at neither, says a newer
version made the code instead of making other ground or playing other rules; 1
for every other code. A generator or a kind of hazards this game does not have
is refused with the same reason. No server takes part. A map made from a real
place, drawn by hand or saved has no code, as a text cannot carry it.

Pasting it on the new-game page (or `-oschallenge`,
[COMMANDS.md](../COMMANDS.md)) starts the same map with the same rules. A
different game version, other packages or a missing plugin's modifier are
warned about, not refused.

Scores are compared by the players themselves. **A score proves nothing**: the
game is offline and open, and anyone can change it. A game with any cheat or
any console tool used has its score marked, on the page and in the final
notice; that is a courtesy, not a guard. A city partly built in the scenario
editor (`GameSetup.UsedScenarioEditor`, #1809) shows a small icon beside its
score, and the score counts as any other. Two players' cities on the same code
differ as soon as they play differently.

## Playing styles (#659)

Four statistics measure how people live (`Scripting/StyleRuleStats.cs`,
`StyleShares`): `transit_share`, `car_free_share`, `walkability` and
`green_space` ([RULESETS.md](../RULESETS.md) "Statistics"). The last two are the
residents' averages of the walkability and green layers read at every home,
worked out on the first of the month before any rule reads them, and saved.
Six achievements use them, a town's step and a city's for transit, green and
walkable ([ACHIEVEMENTS.md](../ACHIEVEMENTS.md) "Playing styles"). What they
unlock is made for it: `core.style-rewards`, from
`Tools/assets/style_rewards.py`. It only looks different: no tool or building
type waits behind a style.

## Goals from plugins and other features (#811)

- **A goal that pays nothing** is a `GoalCard` from a provider registered in
  `GoalCards`: its owner judges it, the card only shows it. Plugins' goals are
  judged by `PluginGoalSystem` and settled once by `GoalResultCommand`.
- **A goal that pays** goes through the challenge book: `ChallengeSources` adds
  rules after the ruleset's, and the same monthly check offers, settles and
  pays them. `ChallengeRule.Urgent` skips the wait between two offers.

Both registries only read simulation state, so every machine shows and offers
the same.

The first feature to use them is the recovery goal (#769, [DISASTERS.md](DISASTERS.md)
"The recovery goal"): a `ChallengeSources` provider with one urgent rule a calamity.

## Left out of these

- **A table of scores**, online or on this machine. It needs a server or an
  account to mean anything.
- **Modifiers in scenarios as part of the scenario file.** The player chooses
  them; a scenario locks features itself.
- **Codes for real places.** The place would have to be downloaded and built
  the same on both machines, and the source data change.
- **Achievements for car-free cities.** The statistic is there; the modifier
  gives the score instead.
- **Tuned figures.** The modifiers' percentages and the styles' thresholds are
  first guesses until cities have been played with them.
