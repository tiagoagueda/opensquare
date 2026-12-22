# Learning the game: map pointers, lessons per system, the guide (#642, #643, #673)

Design note for the medium wave, phase 3 (#1161). Group LEARN. Read against
main at 72eac80d. Agreed by the maintainer on 15 December 2026 (decisions at the end).

## Where things stand

**Tutorials exist and work** ([TUTORIALS.md](../../docs/TUTORIALS.md)).
`Core/Tutorials/` is Unity-free and linked into `DotNet/OpenSquare.Pure`:

- `Tutorial.cs`: `TutorialStep` (`Id`, `Title`, `Text`, `Highlight`, `Tool`,
  `Condition`, `Manual`), `Tutorial` (`PackageId`, `Id`, `FullId`, `Name`,
  `Icon`, `Order`, `Steps`), `Tutorial.ParseFile`, `TutorialCatalog.Build`.
  Unknown keys are ignored, so new step keys are backward compatible.
- `TutorialRun.cs`: `TutorialRun` (step index, counts, `Check`, `Next`,
  `Restart`, `Abandon`, `Changed`), `TutorialStats` (ten counted or read
  statistics), `TutorialHighlight.Matches` (tool ids, `*` prefixes, `zone:`).
- `TutorialProfile.cs`: `tutorials.toml` in persistent data, per tutorial
  state, step and steps; never in a save.

`UI/Tutorials/TutorialHud.cs` holds `TutorialSession` (`Next`, `Active`)
and the card, a `PanelFrame` in `HudSlot.Tutorial`. It counts commands from
`CommandQueue.History` itself (a `switch` over road, zone and utility
commands), lights panels by id, and moves the card up when it covers a lit
element. `UI/Menu/TutorialsPage.cs` lists tutorials and starts one only
through a new game (`TutorialSession.Next`). One tutorial ships:
`StreamingAssets/Packages/core.tutorials/tutorials/first-town.toml`.

What #642 asks for, checked in the code:

- **No places on the map.** `Highlight` only reaches `HudRegistry` ids
  (tools, options, `overlays`, `speed`) and `HudPanel` roots. Nothing draws
  in the world for a tutorial. The pieces exist elsewhere: `CityMarkers`
  draws screen-space markers over world points cheaply,
  `RtsCameraController.JumpTo(float3)` moves the camera (used by
  `ScenarioDebriefPage`, `LinesPanel.FlyTo`), and `TerrainMap.WaterLines`
  holds the rivers of both real and generated maps (`MapStorage`,
  `ProceduralHeightSource.RiverLines`).
- **No resume after a load.** `TutorialHud.Start` only begins a run from
  `TutorialSession.Next`; `CountCommands` resets its cursor when the history
  is cleared. Saves carry nothing. The precedent for one machine's own state
  in a save exists: `camera.bookmarks` (`Presentation/Cameras`), the
  advisors' `advisors.board`, all listed in `DesyncHashPlan.LocalOnly`
  (`Core/Multiplayer/DesyncJudge.cs`).
- **No start from the pause menu.** `Hud.PauseMenu.cs` has Resume,
  Settings, Save, Load, construction speed, Report, Quit.
- **No hints.** A step has no hint, no timer. `hint` is already one of
  `PackageTranslations.TextKeys`, so a `hint` key translates with no work.
- Smaller gaps from the doc's "Still to do": no step pictogram; the status
  bar's money and date have no HUD id.
- One bug found on the way: `CountCommands` skips only
  `GovernanceActors.Rules`, so in a shared game another player's roads count
  towards this player's step. It should count the local player's commands.

**#643 lessons: nothing.** No tutorial other than `first-town`, no "?"
anywhere. Step completion can only watch roads, zones, utilities and rule
statistics, so a lesson on lines, budget, politics or disasters has nothing
to wait on. The commands are there: `AddBusLineCommand` (and ferry, heli,
cable car, monorail), `SetBusLineTimetableCommand`, `SetBudgetSharesCommand`,
`SetTaxRateCommand`, `TakeLoanCommand`, `EnactPolicyCommand`,
`DecideProposalCommand`, `OrderEvacuationCommand`. Panels in a lesson need
their tabs and buttons lit; tabs already have stable names
(`PanelFrame.TabName`, `owner/tab`) and many buttons have script names
(`pause.resume`, `tutorial.next`, ...) for `-osuiscript`.

The five systems' panels: transit `transport.lines.panel` (`LinesPanel`),
budget `economy.budget` (`EconomyPanels`), politics `politics`
(`PoliticsHud`), disasters `city.options` (`DisasterHud`) and `EmergencyPanel`.
Utilities have **no manager panel**: they are dock menus (`UtilityHud`) and
map modes with legends (`MapLegend`, `LensHelp`).

**#673 guide: nothing.** The closest things are `LensHelp` (one Unity-free
"To improve" line per map mode, tested by `LensHelpTests`), the loading tips
(`Core/Setup/LoadingTips.cs`, which read ruleset facts through
`LoadingTipsHud.FactsOf`) and the tool search (`HudSearch`, Unity-free
matching, `ToolSearchBox`). `docs/*.md` are written for developers, so the
guide is new text drawn from them, not the docs shown as they are. F1 to F4
are taken (favourite map modes).

## #642 A tutorial that points at the map

**What the player sees.** A step can point at a place: a gold ring on the
ground with a slow-bobbing arrow over it, and when it is off screen a small
arrow at the screen edge pointing its way; clicking either flies the camera
there. "Zone along this street", "the river is here", "your town's road to
the outside". A step may also move the camera itself as it begins. After a
while on a step without finishing it, a bulb appears on the card and
pulses once; its hint shows on mouse-over (a click pins it open), and the
step's lit controls pulse. In a saved city the card comes back where it was.
The pause menu gains **Tutorials**: the list of tutorials (as the main menu
page, pictures and progress) with Start here, and **Resume** for the one
this city had.

**Where in the HUD.** The card stays where it is (`HudSlot.Tutorial`). The
pointer is a layer like `CityMarkers` (a HUD panel, takes no clicks except
the arrow, hidden by photo mode). The pause menu item opens a modal page
built from `TutorialsPage`'s list (shared, not copied).

**How it works.** Presentation only; the simulation is untouched.

- New step keys, parsed in `Tutorial.ParseFile`, all optional:
  - `place`: a named place or `[x, z]` in metres. Names resolved by a new
    Unity-free `TutorialPlaces` over a small facts interface:
    `river` (the nearest point of a `WaterLines` river to the town's start),
    `start` (the end of the road to the outside, else the map centre),
    `last-road` (the middle of the last road the player built in this
    tutorial, from `BuildRoadCommand.Curve`), `zone-here` (beside that road,
    on the side with no zone yet), `power-in` and `water-in` (the bulk
    connections a generated map puts at the start). A place that cannot be
    found (no river on this map) shows no pointer, and the step still works.
    A place is resolved once when the step begins, so it does not wander.
  - `camera = true`: fly there when the step begins, unless a tool is in
    hand.
  - `hint` (text) and `hint_after` (seconds, default 60): the bulb.
  - `icon`: the step's own glyph in the card's picture (the doc's
    "pictogram" gap; nearly free here).
- Highlight ids gain `status.money`, `status.date` (registered as
  `HudPanel`s by the status bar) and `#name`: any element with that
  `VisualElement.name`, which reuses the script names. Needed by #643 too.
- Hint timer: real seconds while the step shows and the game is not
  paused, kept in `TutorialRun` (Unity-free, tested). Paused time does not
  count, so a player reading is not nagged.
- **Resume.** A new local-only save section `tutorial.run` (in
  `Core/Tutorials`, `TutorialSaveSection`, version 1): the full id, the
  step, the counts and the player number who saved, like the advisors'
  owner check. Added to `DesyncHashPlan.LocalOnly`; a joiner of a shared
  game starts without the saver's tutorial. On load `TutorialHud` begins
  the run at that step with those counts and its history cursor at the
  history's end. A tutorial no longer installed, or with fewer steps now,
  is dropped quietly. TUTORIALS.md's "Saves need nothing" changes.
- **Start in a running city**: `TutorialHud.Begin` is already the entry;
  `TutorialSession` gains `StartHere(Tutorial)`, used by the pause menu and
  by #643. Starting one while another runs ends the first (its progress
  stays in the profile).
- Count only the local player's commands (the bug above).

**Cost.** One pointer: a world-to-screen projection a frame, nothing on a
big city. Place resolution once per step: a scan of the river points (a few
thousand at most). Save: under 200 bytes. Effort **M**.

`first-town.toml` gets `place`, `camera` and `hint` on its road, zone,
river-free steps (generated maps without a river simply show no pointer).

## #643 Short lessons per system

**What the player sees.** Each of five systems has a lesson of about five
steps, played in the city the player is in: transport lines, utilities, the
budget, politics, disasters. It starts from the "?" of the system's panel
(see #673: the "?" opens the guide page, whose first row is a big
graduate-cap "Play the lesson" button), from the pause menu's Tutorials
page, and from the Tutorials page of the main menu (which starts a new
town, as tutorials do today). A lesson is the same card as a tutorial, with
fewer dots. It never changes the city by itself: the player does each step.

**The five, sketched** (Sonnet lane writes them; words are the lane's):

| Lesson | Starts from | Steps |
|---|---|---|
| Transport lines | `transport.lines.panel` | open the bus tool; draw a line through two stops (`command = "AddBusLineCommand"`); open the timetable tab (by its `PanelFrame.NameTabs` name, as `economy.budget/treasury`; name the tab if `LinesPanel` does not yet); set the buses; read riders in the transit lines map mode |
| Utilities | the power and water map modes' legends (`UtilityHud` makes them with `lens: "power"`, `"water"`; lane A registers them as `HudPanel`s if they are not) | switch to the power map mode (`open = "power.legend"`); find a dark building (`place = "unpowered"`); lay a line (`power_lines >= 1`); same for water; read the "To improve" line |
| Budget | `economy.budget` | read the month's net; open the shares tab; move a share (`SetBudgetSharesCommand`); change a tax (`SetTaxRateCommand`); where loans are, without taking one |
| Politics | `politics` | approval and what electors mind; a proposal waiting (`DecideProposalCommand`) or a policy (`EnactPolicyCommand`); promises; the next election |
| Disasters | `city.options` and the emergency panel | the warning countdowns; the emergency panel; how evacuation is ordered (read, not done); how often disasters come (the settings row) |

The wording must hold in every region: the budget lesson reads the
ruleset's own facts (who sets taxes: the mayor, or the assembly's vote, as
`LoadingTipsHud.FactsOf` already knows; the debt limit), so a lesson played
under a US, Japanese or Brazilian ruleset says what is true there.

**Where in the HUD.** Nothing new: the tutorial card, the "?" from #673, the
pause menu page from #642.

**How it works.** Lessons are tutorials with two more top-level keys:
`lesson = true` (listed under Lessons, may start in a running city) and
`panel = "economy.budget"` (the guide page of that panel offers it), plus
`needs = "population >= 300"` (the lesson button is greyed with the reason
on mouse-over when not met). Two new step triggers, generic so content
needs no code:

- `open = "<panel id>"`: done once that `HudPanel` is open.
- `command = "<command type name>"`: done once the local player's command
  of that type is applied and not refused. "Refused" is read once per type
  by reflection: a command with a `Reason` property set was refused (the
  pattern most commands follow); a type without one counts as applied. The
  names are checked against the command registry when the file is parsed,
  so a typo is reported on the Tutorials page.

Counted from `CommandQueue.History` like the others. They live in
`TutorialRun` and `TutorialStats` (Core), tested in .NET. The `place`
names gain `unpowered` and `dry` (the nearest building the problem markers
already find, `ProblemFacts`), resolved by the UI and passed in.

**Cost.** Nothing while no lesson runs. Save: the same `tutorial.run`.
Effort: engine part **S** (inside lane A), content **M** (five files,
translations template, a parse test for each).

## #673 A searchable game guide

**What the player sees.** A book of short pages, each about one mechanic or
panel: a picture, a few short paragraphs, and the numbers that matter in a
small table ("a building connects 12 hours after it is finished"). Numbers
the region decides come from the city's ruleset, so the page says this
city's election term, debt limit, tax approver. Reached from:

- a **"?" in the header of every manager panel and legend** (beside the
  pin), opening that panel's page; a lesson's button at its top when one
  exists (#643);
- **Guide** in the pause menu, opening the contents with a search box;
- the **tool search**: guide pages are found there too, in a "Guide" group.

Links between pages, back and forward (the frame's `Tools`), and a search
that matches titles, keywords and text in the player's language and in
English (the `HudSearch` rules).

**Where in the HUD.** A `PanelFrame` "guide" in the **`Selected` slot**
(left), so the panel it explains stays open on the right (`Manage`). A
selected card in the way steps aside as pinned cards do today. Pictures
first is kept where it can be: each page leads with a picture (the
panel's glyph or a map-mode ramp), but a guide is reading matter, like the
settings pages, so words are its point.

**How it works.** Content as package data, like tutorials:

- A manifest key `guide = ["guide/budget.toml", ...]`, one page a file:
  `title`, `summary`, `keywords`, `panels = ["economy.budget"]`,
  `related = [...]`, `picture`, then `[[section]]` tables with `title`,
  `text` and an optional `[[section.figures]]` table (`label`, `value`).
  TOML, not Markdown, so `PackageTranslations` (keys `title`, `text`,
  `summary`, `label`) extracts every string for Weblate with no new code.
  Text allows `**bold**` and `[link](page-id)`, nothing else.
- Placeholders `{rule:election_term}`, `{rule:debt_limit}`,
  `{rule:tax_approver}`... filled from a `GuideFacts` built from the
  ruleset (extending what `FactsOf` reads). A fixed list, tested; an
  unknown name stays visible as is and is reported by the package check.
- `Core/Guide/` (Unity-free, linked into `OpenSquare.Pure`): `GuidePage`,
  `GuideCatalog.Build` (as `TutorialCatalog`), `GuideSearch` (reusing the
  `HudSearch` matching), `GuideFacts`. `UI/Guide/GuidePanel.cs` draws it.
- `PanelFrame.SetHelp(string pageId)` adds the "?" (a new `IconKind.Help`
  glyph); the frame hides it when no loaded page has that id. Every
  manager panel and `MapLegend` calls it with its own id.
- A package may add pages (a mod's own system) and they appear in the same
  guide, as custom content shares the HUD's categories.
- A test: every `HudPanel` id among the managers has a page
  (`GuideCoverageTests`, a list like `LensHelpTests`), so a new panel
  without one fails.

**Content.** A `core.guide` package written from `docs/` and
`docs/design/`. For M14, about 35 pages: one per manager panel (about 18),
the five lesson systems, and the mechanics players ask about most (demand
and zoning, land value, building growth and levels, utilities and
connection, traffic and gridlock, public transport fares, services and
coverage, pollution and noise, the calendar and pace, approval and
elections, loans and debt). Every number on a page is checked against the
code by the writer and cites the constant in a comment in the TOML, so a
later change can be found.

**Cost.** Nothing at play: pages are parsed once with the packages (35
small files). No save. Effort **L**, almost all in the writing.

## Order and dependencies

1. Lane A's format (step keys `place`, `camera`, `hint`, `hint_after`,
   `icon`, `open`, `command`; tutorial keys `lesson`, `panel`, `needs`;
   `#name` highlights; `TutorialSession.StartHere`) is the foundation of
   #643. This note fixes it, so lane C can write against it in parallel and
   merge after A.
2. Lane B's `PanelFrame.SetHelp` and guide page with a lesson button is how
   lessons are reached from panels. B finds lessons through the catalogue's
   `panel` key; until A lands, B shows no lesson button (it reads the key
   with a guard).
3. The pause menu's Tutorials page (A) and Guide item (B) both edit
   `Hud.PauseMenu.cs`: A owns the file; B adds one line there after A
   merges, or A adds the Guide item calling a hook B provides
   (`GuideHud.Open(null)`). Decided: A adds it, B provides the hook.

## Proposed lanes

| Lane | Model | Issues | Owns |
|---|---|---|---|
| A, tutorial engine | Opus | #642, #643's engine | `Core/Tutorials/**` (new `TutorialPlaces.cs`, `TutorialSaveSection.cs`), `UI/Tutorials/**` (new `TutorialPointer.cs`), `UI/Menu/TutorialsPage.cs`, `UI/Hud/Hud.PauseMenu.cs`, the status bar's two `HudPanel` lines, `core.tutorials/tutorials/first-town.toml`, `Tests/EditMode/TutorialTests.cs`; one line in `DesyncJudge.LocalOnly`; sections in `TUTORIALS.md`, `SAVES.md`, `UI.md` "Tutorial card" |
| B, guide | Sonnet | #673 (code) | `Core/Guide/**`, `UI/Guide/**`, `UI/Common/PanelFrame.cs`, the `SetHelp` call in each manager panel and in `MapLegend`, `IconKind.Help` and its glyph, the `guide` key in `Core/Modding/ModManifest.cs` (and `ModDiagnostics` listing), `ToolSearchBox` "Guide" group, `Tests/EditMode/GuideTests.cs`, a new `docs/GUIDE.md`, a `UI.md` section |
| C, content | Sonnet | #643 (lessons), #673 (pages) | `core.tutorials/lessons/*.toml`, the new `StreamingAssets/Packages/core.guide/**`, their translation templates, a parse test of every shipped lesson and page |

C needs both formats: it starts from this note and finishes after A and B
merge. If one lane must go, C's writing can be split: lessons to A's
lane after its engine, pages to B's.

## Choices for the maintainer

1. **One "?" per panel, or two?**
   - One "?" opens the guide page, with "Play the lesson" at its top
     (recommended): one control, the lesson found where the explanation is.
   - The "?" starts the lesson; the guide is reached from the pause menu and
     search: one click less, but the guide is harder to find.
   - Two buttons (book and cap): explicit, but two more icons in every header.
2. **How a tutorial comes back after a load.**
   - A local-only save section, as camera bookmarks (recommended): exact,
     per city; saves grow by a few bytes and the doc's "saves need nothing"
     goes.
   - The profile remembers it by save file name: saves untouched, but a
     renamed or copied save loses it.
   - Not at all; the pause menu offers "Resume from step 5": simplest, one
     extra click.
3. **Where the guide opens.**
   - The left (`Selected`) slot, beside the panel it explains
     (recommended): read and try at once; the selected card steps aside.
   - A modal page over a paused game: roomier, but hides the panel.
   - The `Manage` slot: no layout work, but it closes the panel it explains.
4. **The guide's scope for M14.**
   - About 35 pages: every manager panel, the five lesson systems and the
     main mechanics (recommended): covers what players ask; one lane's
     writing.
   - Every mechanic in `docs/` (well over 100 pages): complete, but L+ and
     slow to translate.
   - The manager panels only (about 18): quick, but mechanics without a
     panel (demand, land value) go unexplained.
5. **When a hint appears.**
   - After 60 s of unpaused time on a step, per step (`hint_after`)
     (recommended): helps without nagging a player who reads paused.
   - Only on request: the bulb is always there, no timer.
   - After two minutes of play time: fewer interruptions, but slow for a
     stuck newcomer.
6. **Lessons outside a city.**
   - From the "?" and the pause menu in a city, and also from the main
     menu's Tutorials page, which opens a new town (recommended): one list
     of everything to learn.
   - Only in a city: a lesson needs a city with something in it anyway.

Decided without asking: Esc still ends a tutorial (#477); starting one ends
the running one; pointers resolve once per step; only the local player's
commands count; TOML not Markdown for pages; ruleset placeholders.

## Left out

- **A tutorial map made for the tutorials** (TUTORIALS.md "Still to do"):
  a content and map-making job, best with the scenario work of M15.
- **Camera tours and scripted camera moves between steps** beyond
  `camera = true`: cinematic tooling (`camera.cinematic`) could do it, but
  it is polish.
- **Highlighting areas** (a block of cells to zone) rather than a point:
  needs a ground decal or an overlay layer; the ring says enough for now.
- **Links from refusals and advisor cards to guide pages** ("why can't I
  build here?"): natural once the guide exists; a follow-up issue in M15.
- **The guide in the main menu** (outside a city): ruleset placeholders need
  a ruleset; later, with a "default ruleset" mode.
- **Voice-over, video, achievements for lessons**: not needed for clarity.
- **Translating the guide**: Weblate's job after it lands, never in the
  repository's `.po` files.

## Decided (maintainer, 15 December 2026)

These answers settle the choices above; where they differ from a recommendation, they win.

- "?" on a panel opens its guide page, with "Play the lesson" at the top.
- Guide: about 35 pages in M14.
- Resume after load: a local-only save section.
- Guide opens in the left slot, beside the panel.
- Hints only when asked (a hint button), never by themselves (not the recommendation).
- Lessons also from the main menu's Tutorials page (opens a new town).
