# Game UI

The start menu and the in-game interface, built with **UI Toolkit** (runtime
panels, no IMGUI). The design they follow is in
[design/PLAYER.md](design/PLAYER.md).

This is the guide to the HUD for modders, who add to it through package
data, and for contributors, who add tools, panels, keys and settings. It
goes from the outside in:

| To find | Read |
| --- | --- |
| How the screen is cut up | "The screen" |
| What is in the player's hand (Look and Build), and Esc | "The hand and Esc" |
| The build dock, its tiles and options | "The dock" |
| The cards: selected, options, network, junction, hover, by the cursor | "Cards" |
| The rail of managers on the right | "The Manage rail" |
| Money, people, the clock, the weather | "The status bar" |
| What needs the player now | "Toasts and advisor cards" |
| Map modes, layers and the minimap | "The lens box" |
| Pictures, glyphs and colours | "Pictures and glyphs", "Colours" |
| Keys, undo, markers over the city | "Keys", "Undo", "Markers over the city" |
| Tutorial and goals | "The tutorial card and goals" |
| Settings, accessibility, the three sheets | "Settings and accessibility", "Styling" |
| Text and translation | "Text" |
| Driving the player from a script, screenshots | "Scripting and screenshots" |
| The start menu and its pages | "Menus and start screens" |

## Rules

- **Gameplay UI is visual first** (Tiago, 19 November 2026). Pictograms
  carry the HUD; text is kept to what cannot be drawn (the city name, the
  date, numbers, notification text). Names and explanations go in
  tooltips. **No names or prices under tiles** (Tiago, 5 December 2026, #470):
  a dock tile shows its picture; its name, key and price show on mouse-over,
  as everywhere in the HUD. No setting turns names on. Icons are the game's
  own rendered glyphs (see "Glyphs"). Menus and settings screens may use words.
- **Styling lives in the stylesheets** (maintainer's decision, 23 November 2026): see "Styling".
- **Every in-game command is documented** (Tiago, 19 November 2026): console
  commands, keyboard and mouse controls and command-line switches live in
  [COMMANDS.md](COMMANDS.md), updated in the same commit as the change. A
  test fails when a console command is missing from it.
- **All player-facing text is British English and goes through the
  translations** (Tiago, 19 November 2026): see "Text" below. Other languages
  are community files, contributed on Weblate ([TRANSLATING.md](TRANSLATING.md)).
- **The UI never changes the simulation directly.** It reads it (the
  `SimClock` singleton, `MapSession`, `GameSession`) and acts through
  commands (`CommandQueue.Enqueue`), exactly like a tool. The only exceptions
  are the two moments a world is set up or thrown away, in `GameFlow`:
  starting a game (reset the clocks to the setup's seed, date and pace) and
  returning to the menu (dispose the ECS world and create a fresh one).
- **Game speed is local.** Pause and 1×/2×/4×/8×/16× change how many ticks run
  per real second (`GameSpeed`), never what a tick does. The calendar pace does
  change results, so it is a command (`SetCalendarPaceCommand`). A new game
  starts at a month an hour (`GameCalendar.DefaultPace`, see "Pace and
  speed").
- **Game settings and player preferences are kept apart.** `GameSetup`
  (Core/Setup) is what the new-game screen chooses and belongs to the game:
  mode, cheats, pace, traffic side per mode, disasters, seed, start date,
  ruleset, mods. It will be stored in the save. `UserSettings` (UI) is the
  person at this machine: language, units, interface size, advisors,
  notification filter, map data servers. Stored in
  `<persistent data>/settings.json`. It is written to a temporary file and
  swapped in, so a crash leaves the old file whole. A file that cannot be
  read is kept as `settings.json.bad`, the game starts from the defaults, and
  the main menu says so once (#1026).
- **One copy at a time** (#1026, `SingleInstance`): a plain launch claims
  `instance.lock` in the same folder and holds it open while the game runs.
  A second plain launch brings the running window forward and closes. A
  launch with any of the game's own `-os...` options, or in batch mode
  (HUD scripts, CI checks, a host and a joiner on one machine, a server), is
  not held to one copy. That is why Unity's `forceSingleInstance` stays off:
  it cannot make these exceptions.

## Code

| Where | What |
| --- | --- |
| `Core/Setup/GameSetup.cs` | `GameSetup`, `Cheats`, `TrafficSides` (defaults: roads right, heavy rail left, light rail, tram and metro right) |
| `Core/Setup/DisplayUnits.cs` | Metric or imperial text for every figure with a unit (lengths, areas, volumes, flows, weights, speeds, temperatures...), numbers in the language's style. Display only; a test (`UnitsTests`, [TRANSLATING.md](TRANSLATING.md)) fails on a text that writes a unit itself |
| `Core/Setup/WebMercator.cs` | Map-tile maths for the place picker |
| `Core/Localization` | `Translations.T/TC/N/Mark`, `[Localised]`, PO files, plural rules, language codes, the made-up test language. Plain C#, also built and tested in .NET by `DotNet/` |
| `Core/Notifications/NotificationFeed.cs` | The one timeline: `NotificationFeed.Post(...)`, filter by importance and area |
| `UI/Common` | Shared panel and stylesheet, builders (`Ui.Text`, `Ui.Button`...), vector icons, tooltips, charts (`Chart`, `ChartMaths`), user settings |
| `UI/Menu` | Start menu: new game (real place, generated, existing map), scenario editor (the same page, opening the city in the editor), tutorials (`TutorialsPage`, see [TUTORIALS.md](TUTORIALS.md)), load, content (packages; `ModsPage`), achievements, settings, credits |
| `Core/Licences/LicenceFiles.cs` | Which licence files ship (LICENSE, CREDITS.md, third-party notices), where the Credits page finds them |
| `UI/Hud` | Top bar, toolbar, overlays, notification timeline, pause menu |
| `UI/GameFlow.cs` | Menu to city and back |
| `UI/Resources/OpenSquareUI/Common.uss`, `Hud.uss`, `Panels.uss` | Every colour, size and spacing. Change the look here |

Screens are built in C# and styled only by these sheets, so the look can be
changed without touching code.

### Text others wrote

Much of what the game shows was written by someone else: package and
repository names and descriptions, plugin panels and notices, other players'
names, save titles, place names from the search server, git and download
messages, and translations from a package's language files. UI Toolkit reads
tags such as `<color>`, `<size>` or `<a href>` in any text unless told not to,
so such text could restyle, hide or forge the game's own words, or carry a link
(#1051). Text is therefore always shown as typed, tags and all:

- Every builder in `Ui` (`Ui.Text`, `Ui.Raw`, `Ui.Button`, `Ui.Checkbox`,
  tooltips...) makes plain text. `Ui.Rich` is the only label that reads tags,
  for the game's own markup written in code (the coloured name in the title).
- A text element made elsewhere goes through `Ui.Plain` (a `Button` given
  words) or `Ui.PlainAll` (a slider's or text field's label); a
  `DropdownField` through `Ui.PlainChoices`, whose list Unity draws itself:
  there `Ui.Defang` turns `<` and `>` into `‹` and `›`.
- `PlainTextTests` fails on a `new Label(...)`, on a `new Button(...)` given
  words, or on a `new DropdownField(...)` that skips these helpers.

## The screen

```
+--------------------------------------------------------------+
| Status: city, vital figures, clock                           |
|            Toasts (three at most, under the status bar)      |
| Selected                                            Manage   |
| (the card of                       (one manager) | rail      |
|  what was clicked)                                           |
| Tutorial                                  Lens (box, minimap)|
|        favourites bar                                        |
|        Dock: categories, tray, options card                  |
+--------------------------------------------------------------+
```

The status bar is the top bar; the news ticker is one line above the dock.
The paused banner and the import progress bar sit under the status bar; the
toasts sit below them.

### Slots

The HUD's screen is cut into named slots (issue #454, `UI/Hud/HudLayout.cs`,
the HUD design's "The screen"): `HudSlot.Status` (top), `Selected` (left,
the card of what was clicked), `Manage` (right, one manager panel), `Lens`
(bottom right), `Dock` (bottom), `Toasts`, `Tutorial` and `Modal`. A slot
shows one thing at a time. A panel asks for its slot when it opens and says
when it closes:

```csharp
HudLayout.Open(HudSlot.Manage, "statistics", () => SetOpen(false), shown => m_Panel.SetShown(shown));
...
HudLayout.Closed("statistics");
```

Opening something in a held slot closes what was there (its owner's close
is called), unless that is pinned: a pinned panel steps aside, hidden but
still open, and comes back when the newcomer closes. Pins are kept by id.
Esc closes the newest unpinned frame before it reaches the pause menu
(`HudLayout.CloseNewest`, from the HUD's Esc), and a click on nothing closes
the selected card unless it is pinned (`CloseUnpinned`). The tutorial card
(bottom left) shares the left edge with the selected card (top left): while a
card shows, the tutorial steps aside, still open, and comes back when the card
closes, so nothing on the left is drawn over anything else (#883). The bottom
corners never sit over the dock's tray either (#829): when a tray as wide as
roads, services, transport or zones reaches under the tutorial card, the
next-goal card or the lens box, that card rises to sit just above the tray, and
comes down when it closes (`HudLayout.SetDockTray`, told by the HUD where the
tray is). The bookkeeping is
`HudSlotBook` (`UI/Hud/HudSlots.cs`, Unity-free, `HudSlotsTests`).
`HudLayout.Place(element, slot)` positions an element by its slot's class
(`.os-slot-selected`, `.os-slot-manage`... at the end of `Panels.uss`, so
they win over a panel's own anchor).

Documents are drawn in a fixed order (`HudLayers`): the HUD (0), windows
with a document of their own (1: statistics, budget and economy), the
camera's (10), the modal layer (80), multiplayer notices (90) and the
console (100). The pause menu and its pages live in the modal layer
(`HudLayout.ModalRoot`), so no window covers its backdrop; tools ignore
clicks on it. That order only counts between documents on GameObjects with
no `UIDocument` above them: Unity nests a document under its parent's, where
it is ordered only among its siblings and shares the parent root's height. So
the modal layer's GameObject has no parent (issue #597, where the pause menu
sat low, behind the toolbar), and nor do the camera's short messages (10)
and photo mode's document (20): photo mode hides the HUD's document, and its
panel must stay. Every modal is a `.os-modal-backdrop`: the pause menu and its pages, the
save question and the scenario's end are in the modal layer; the content
pre-flight has a document of its own (95), the lobby one at 50, and the
new-game screen's map building and the join refusal sit on top of their
screen's own document.

The panel is always 1080 units high divided by the interface size, whatever the
window (`Ui.ApplyScale`), so a large interface size, not a small window, takes a
dialog's room away: at 160 % it is 675 units. No smallest window is set. A tall
dialog stays inside the screen and its buttons scroll under the title
(`.os-modal-scroll`, issue #1654); a dialog that can grow that high needs the
same, or the layout squashes its buttons.

**The pause menu** (#1995): Resume, Save, Load, Settings, Tutorials, Guide,
This city, Export scenario (editor only), Report a problem, Quit to the main
menu, Quit the game. The editor has no Tutorials. **This city**
(`pause.this-city`, back with `pause.city.back`) holds construction speed,
simulation detail, the cheat tools (only in a city started with cheats), the
score and, for the mayor, retiring; in the scenario editor it has speed and
detail only. While the menu or one of its pages is open, only the menu, quick
save, quick load, screenshot and debug overlay keys act
(`KeyMap.ActsUnderPauseMenu`); the camera does not move, turn or zoom (keys,
mouse or screen edges) and its bookmark keys do nothing; Enter and Space press
nothing behind the menu (`MenuSubmitHold`); the console still opens and acts
(its camera commands too), a shared game keeps running, and the "Paused"
banner is hidden.

In the slots:

- `Selected`: the selected card (with the junction and lane pages, #483),
  the lane editor for new roads, area bulldoze, evacuation, the follow chip
  and photo mode's panel. The follow chip shows only while the slot is free:
  an open card already says what the camera follows and has Stop following.
  Photo mode's panel is in the slot of its own document; opening it closes
  the card (a pinned card steps aside and comes back).
- `Manage`: the managers of the rail (see "The Manage rail" below: finances,
  economy, politics, team, lines, statistics, districts, emergency and the
  news), people, the scenario editor, plugin panels, disasters and ruins,
  god mode's disasters, city problems, tourism, repairs, viewpoints, city
  markers, chat, the players of a multiplayer game ([MULTIPLAYER.md](MULTIPLAYER.md#the-players-panel)), the district comparison, since you last played and the year
  in review. Opening one closes the other.
- `Tutorial`: the tutorial card, else the scenario's objectives, else the next-goal card (see "Tutorial card"); `Toasts`: the toasts and the celebration banner (see "Toasts and advisor cards").

None of these sets its own position in the style sheets: the slot's class
does, and the panel's own rule keeps only its width. A tool whose button
opens a frame of the same id in a slot does not hold Esc: Esc closes the
frame (the Panel rung of the Esc ladder, see "The hand and Esc"). 

## The hand and Esc

The hand has two states (issue #465, `ToolCoordinator.Hand`, worked out by
the HUD each frame in `UI/Hud/Hud.Hand.cs`):

- **Look**: no tool that takes clicks on the city is in hand. A click on the
  city inspects what is under it (see "Inspecting").
- **Build**: a tool is in hand. Drags and clicks build; a click on something
  built edits it where the tool offers that (see "Inspecting and editing
  network pieces").

The HUD's root carries `.os-hand-look` or `.os-hand-build`, so the dock shows
the state (its top edge lights in Build, a rule in `Hud.uss`).

**Esc** always steps back towards Look, one step per press, through one
ladder (`EscLadder`, `Presentation/Tools/EscLadder.cs`, Unity-free,
`EscLadderTests`). The HUD is the only thing that reads Esc in a city; each
press asks the rungs in this order and stops at the first that steps back:

1. **Modal**: the tool search closes; the open pause menu closes.
2. **Playback**: cinematic playback stops; photo mode closes.
3. **Follow**: the camera stops following (or waiting for a pick).
4. **Tool**: the tool in hand steps back: first its point or drag (the road
   started, the last stop of a line, the junction picked, a brush), then the
   tool itself, and the hand is in Look.
5. **Hand**: a tool still in hand with no step of its own is put down.
6. **Tray**: the lens list closes, then the open group's options.
7. **Panel**: the newest unpinned frame in a slot closes
   (`HudLayout.CloseNewest`): the selected card or a manager. Esc leaves the
   tutorial card alone (#1998).
8. **Pause**: nothing else was open, so the pause menu opens.

Within a rung the newest to join is asked first. Right click still cancels a
tool's point or the tool, as before, but only when the mouse did not move (a
drag turns the camera).

Typing is outside the ladder: a focused text field (the console, chat, the
tool search, a name, the level height) takes Esc to leave the field, and the
ladder is not pressed while one has the keyboard. The main menu has its own
Esc (back to its home page), as it has no HUD.

To join the ladder, give a callback that steps back and says whether it did:

```csharp
void OnEnable() => EscLadder.Join(this, EscRung.Tool, StepBack);
void OnDisable() => EscLadder.Leave(this);

bool StepBack()
{
    if (!Armed) return false;              // nothing to step back from: Esc goes on
    if (m_Points.Count > 0) m_Points.Clear();
    else Arm(false);                       // the hand is back in Look
    return true;
}
```

Never read `Keyboard.escapeKey` in a tool or panel. A panel that should close
on Esc opens through `PanelFrame` or `HudLayout.Open` in a slot, and the
Panel rung closes it.

## The dock

The bottom of the screen is the **build dock**: seven categories, a tray of
tiles, an options card, the favourites bar and the tool search. It is built
from data (categories, tabs and sections that packages can add to), and every
tool and option registers itself, so nothing is listed by hand. This section
covers the dock as the player sees it, then its data, then how a tool or a
package gets a tile.

### The build dock

The dock (issues #460, #461, #462, #464; `Hud.Dock.cs`, `OptionsCard.cs`,
`DockPictures.cs`) reads the dock's data (below); nothing is listed by hand.

- **The strip**: one button a category (Roads, Transport, Zones and plan,
  Utilities, Services, Landscape, More), then Undo (`BuildUndo`, #484; its
  mouse-over says what it takes back) and Bulldoze, the tool search and the
  lens. A category with nothing in this city is not shown. Transport is one
  button; its nine groups are its tabs (#419).
- **The tray** opens above the strip when a category is clicked (again, or
  Esc, closes it). Its **tabs** have names; Tab and Shift+Tab step through
  them. Below them, **one scrolling row of tiles**: the tools of the tab,
  and the options that pick what to build (road and track presets, props, a
  service category's buildings, parallel templates: `DockTray.IsTileRow`). A tab with sections (#419) shows them in their
  order, each with its picture and its name on mouse-over; a section with
  nothing is not shown. The player's **favourites** (right click) come
  first, then up to four tools **used last** (`UserSettings.RecentTools`),
  then the rest; the order is kept while the tab stays open.
- **Tiles** show a picture and nothing else (#470): the asset's own picture
  for a prop, else the rendered picture of the tool (road and track presets,
  zones, ready-made airports, heliports and seaplane bases; `PictureSources`), else its glyph until one is ready. The
  name, key and price are on mouse-over (`Tooltips.SetExtra` adds the
  price). A tile something locks (an achievement or the scenario) carries a
  lock and the short reason (#828); the whole of it is on mouse-over.
- **Custom content lives in the normal categories** (M13, maintainer's
  rule): a road preset, a railway formation, a prop, a transport type, a
  service building or a plugin's tool from a package that is not one of the
  game's own (the player's own content, or a package put in the content
  folder, installed from a repository or from git) sits in the same
  category, tab and row as the game's, with no group of its own. Its tile,
  button or row carries a small package glyph in its top right corner
  (`.os-custom-mark`, `Hud.CustomMarks.cs`); which package it is from is the
  last line of its mouse-over. The package is the entry's own
  (`HudTool.Package`, `HudMenuOption.Package`: a service type's, a plugin's)
  or found from its id (`ContentOrigin.PackageOfTile`: road and railway
  presets by `RoadPresets.PackageOf`, props by their asset's full id,
  transport types by `TransportContent.PackageOf`). A railway formation a
  package adds is one of the Tracks menu's presets, no longer a row of its
  own. Not covered yet: the vehicles of the lines panel's lists, which are
  text.
- **The options card** at the tray's right holds the options of the tab and
  of the tool in hand, a row each, as labelled controls with their keys
  (#462, `DockTray.KindOf`): a choice (the one in use named beside it), a
  stepper (less, the value, more), a switch, buttons or a read-out. The key
  is read from the end of the option's name ("Smaller brush ([)"). The
  first three rows show; rarer ones fold under More. The card is 360 units
  wide whatever it holds; in a row with a name the buttons wrap beside it
  and a long name wraps in its own part. Sized by their contents, rows
  overlapped at some screen sizes (#1703). An option greyed by a lock, the state or another office says why on mouse-over.
- **Taking a tool** in hand by its key, the search or the favourites bar
  opens the tray at its tab, unless the tab open shows it already.
- **Greyed or hidden** (#602): a category or tab whose every tile the
  scenario or an achievement locks is greyed, says what unlocks it and does
  not open; tiles follow the usual rules (below, "Hidden, greyed or refused").
- **Co-op** (#464): what another office holds stays in its place, dimmed
  (`.os-other-role`): a category, a tab or a tile, its mouse-over naming the
  holder; a tab that is wholly theirs says so in the tray. Nothing is
  reordered.

Scripted runs (`HudScript`) open a tool's or option's tab before clicking
it; the buttons are named `dock.<category>`, `dock.<category>/<tab>`,
`undo`, and a tile by its tool or option id.

### The favourites bar

The **favourites bar** (issue #695) is a short row above the dock. Right
click a tile or an option (a road preset among them) in the dock's tray to
pin it; pinned tiles also come first in their tab; right click it again, there or on the bar, to take
it off. Left click works as the original does, locked and greyed the same
way. At most 10 (`HudFavourites.Max`; a full bar says so by the pointer), kept
in the player's settings (`UserSettings.Favourites`, by id), so they are the
same in every city; an id not registered in the city is kept and not shown.
The list is `HudFavourites` (Unity-free, `HudFavouritesTests`). Not covered:
pinning from the tool search, pinning map modes, reordering, number keys,
and presets the player
makes themselves beyond the roads saved to My content (the bar pins the
road presets there are, those among them).

### The tool search

The **tool search** (Ctrl+F or the magnifier on the toolbar, `ToolSearchBox`,
issue #693) finds what is in `HudRegistry` as you type: toolbar tools and
panel buttons, submenu options (road presets among them), map modes, and
the panels with no button (residents, notifications, pause menu). Every
word must be in the name (the translated one or the English), the group or
the id; accents and case do not matter. Up, Down and Enter choose, Esc
closes. Choosing a tool takes it in hand (never off), an option opens its
tab of the dock and picks it, a map mode turns on (the others off). Beside each result is the dock tab it is in. What the
scenario, an achievement or the player's office locks, and map modes still
to come, are listed greyed with the reason and cannot be chosen; but an
entry of the state's this office may ask the state for is taken up as on
the toolbar, with the same tooltip (issue #829, `HudSearchEntry.AsksState`). A new
tool, option or overlay is found without doing anything. The matching is
`HudSearch` (Unity-free, `HudSearchTests`). Not covered: finding console
commands, settings, or things in the city (streets, lines, buildings).

### The variant row

A tool with variants shows them as **a row of named buttons** in its menu
while it is in hand, each with its price under it (issue #601): voltages,
pipe sizes, plant types, the sizes laid under roads. The button in use is
lit; `[` and `]` still step through them and move the light. A variant that
cannot be built now is greyed and its tooltip says why: the scenario's lock,
who owns it (the state's lines and substations, unless the player holds the
state's office), the year, or a map with no water of the kind it must stand
by (`UtilityEditor.TypeRefusal`; the spot clicked is still checked then). A
family of one has no row. The tool search lists every variant by name.

Any system gets the same row with `HudFamilyRow.Register(group, family,
shown, options)`; or give an option `Label` (the button's text), `Shown`
(whether the submenu shows it now), `Price` and `Refusal` itself. Not covered:
the row for the ropeways, ferries and other transport kinds as a family of
variants in hand; they are named rows of the Transport tabs instead (see "The
transport tools").

### Menus, options and the options card's rows

A `HudMenu` for a group says that the group is one tab of the dock (the
tab that takes the group, #459); the group's `HudMenuOption`s, choices
that are not tools (a road preset, a road's vertical mode, the brush size),
are shown in that tab's tray, grouped by `Row`: tiles for the rows that
pick what to build, the options card for the rest:

```csharp
HudRegistry.Register(new HudMenu { Group = "Roads", Name = "Roads", Icon = IconKind.Road });
HudRegistry.Register(new HudMenuOption
{
    Id = "road.slope.terrain", Group = "Roads", Row = "vertical", Order = 200,
    Name = "Follow the terrain (G)", Icon = IconKind.RoadFollowTerrain,
    IsSelected = () => RoadTool.Vertical == RoadVerticalMode.FollowTerrain,
    Select = () => RoadTool.SetVertical(RoadVerticalMode.FollowTerrain),
});
```

The options card never reaches past the middle of the screen, where the
camera looks: when there are more rows, they scroll (issue #875). The roads
tab shows only the rows of the tool in hand
(`Hud.RoadRowShown`, given to every "Roads" option with no `Shown` of its
own); their keys work either way:

| Road tool in hand | Rows shown |
|---|---|
| none | presets |
| road, curved road | presets, slope mode and walls; bridge types when the slope mode elevates; height of the ends unless it follows the terrain; dig method, bores, tunnel services and the lines a tunnel carries, one pictogram each (#1745), in tunnel mode, and with a road that has sidewalks whether its tunnel has them (footprints) or none (a ban sign, #1744); bare streets and utilities, street supplements and lane editor, speed limit, parking, chargers |
| upgrade, street grid, a second deck | presets, bare streets and utilities, street supplements and lane editor, speed limit, parking, chargers; the grid's block size and ring with the grid |
| roundabout | roundabout sizes |
| speed zone | the speed zone's limit |
| bulldoze, junctions | none |

A row the table does not name (a package's) is always shown.

The settings of the airport, heliport, seaplane, robotaxi, wall and canal
tools show only while a tool that reads them is in hand (issue #1719): the
side of the runway with a ready-made airport, the number of approach paths
with the pad tool. Which tool reads which is one table, `WorksOptions`
(Core/Dock, Unity-free, `WorksOptionsTests`); `PathToolsHud.WorksOption`
refuses an option the table does not list. What only shows something of an
airport (its terminals' inside, its staff) is there with every airport tool.
The tool search leaves out a setting that no tool in hand reads
(`ToolSearchBox.Offers`); one pinned to the favourites bar stays there. A
script takes the tool in hand first (`tool transport.airport.stand`, then
`option transport.airport.option.letter`).

An option with no `Select` is a read-out (the brush size); `Value` adds a
short text beside its pictogram. Roads and terraforming are folded this way:
roads offer straight, curved, bulldoze and roundabout, then a pictogram per road preset
(`Hud.RoadPresetIcon`, by preset id or road class), then the vertical
modes, then the roundabout sizes and the rest; terraforming offers its
five brush tools, the even slope and the level tool (see "Terraforming" in
[MAPS.md](MAPS.md)), then smaller brush, brush size and larger brush. Electricity,
water, sewage and storm drains (`UtilityHud`) are folded too, one menu each
with their families (listed from the catalogue, with the variant row above)
and the remove tool; their map modes, with groundwater,
are in the lens box.

### Hidden, greyed or refused

One rule for every entry in the HUD (issue #602): **hide only what does not
apply here; grey, saying why, what applies but cannot be built now; refuse
after the click only what depends on the spot or the shape.**

| Case | The entry | Where it is decided |
|---|---|---|
| The other traffic side's presets, props, signs and landmarks | hidden | `RoadPresets.Get(id, side)`, `AssetCatalog.FitsSide` |
| Scenario editor tools outside the editor; god mode's outside god mode | hidden | not registered (`ScenarioEditorPanel`, `DisasterHud`) |
| A type no loaded package brings | hidden | the menus list the catalogues |
| A prop, sign or landmark model not made yet, or made no more | hidden (one of many looks, not a thing the city needs) | `PropsHud`, `AssetCalendar` |
| A scenario's feature lock | greyed, "locked", with what unlocks it | `Feature` |
| A port's props (before the town has 20,000 residents in Career) | greyed, a lock alone on the tile, the reason on mouse-over | `Feature` (`transport.port`) on the prop's option |
| A model an achievement unlocks, or a service type whose every building one keeps back | greyed, a lock alone on the tile (`Hud.LockMarks.cs`), the reason on mouse-over only (#828); a type with other models on offer also shows each locked model as a tile of its own | `LockedWhy` (null while nothing locks it) |
| The year: track not built yet, a service with no building today, no vehicle that can be ordered, a utility type | greyed, with the reason | `HudMenuOption.Refusal` |
| No vehicle for a kind of line in any loaded package; no water of the kind a utility must stand by; no water at all for the ferry tools | greyed, with the reason | `HudMenuOption.Refusal`, `HudTool.Refusal` |
| The state's: trunk roads, main lines, the national grid, a state service | greyed, "(the state's)" or the reason | `Permission` (a `state.` one), or `Refusal` |
| Another office's (co-op roles) | greyed, "not your office's", naming who holds it | `Permission`, or `ToolPermissions` by the entry's id |
| The spot or shape: ground, slope, water under it, overlaps, a road at the entrance, the money | refused at the pointer | the tool's check, "Refusals at the pointer" |

An entry that says why (a submenu option or a toolbar tool) has `Refusal` return the reason in English, marked for
translation, or null; it is asked each frame while the button shows, so keep
it cheap. It says only what holds anywhere on the map today, with the check
the command makes (`ServiceTool.EntryRefusal` is the first part of
`ServiceTool.Check`). With several reasons, the toolbar and the tool search
say one (`HudAvailability`, `HudAvailabilityTests`): a lock, then the
entry's own reason, then who may.

One greyed entry is still chosen: the state's, where this office may ask
the state for it (`HudMenuOption.AsksState`, issue #608). It stays greyed,
its tooltip adds "Click to draw it and ask the state to build it", and the
tool it takes up builds nothing: see "From the tools" under "Lobbying the
state" in [POLITICS.md](POLITICS.md). A lock is never opened this way.

The ferry tools are greyed on a map with no water at all
(`UtilityEditor.MapWaterRefusal`, the utilities' cached look over the map,
done again when the terrain changes); where a line may go is still checked
at the pointer.

Not covered: car parks, depots, stops and stations carry no date, so none is
greyed for the year.

### Every type has an entry

`HudCatalogueTests` (Unity) lists the tools with the HUD's own code over
every core package, and fails when a type has no way into the HUD: utility
lines and facilities, every transport catalogue the tools build, road and
railway presets (a railway preset counts when a Tracks button or the picker's
rows lead to it), public services, and the zones buildings grow in. A type
left out on purpose goes on its `NoHudEntry` list with the reason (today only
the retired 5 MW solar farm); another test fails when a line there names no
type, or one that has an entry again.

The transport tools themselves are listed from the transport catalogues
(issue #610; [MODDING.md](MODDING.md), "Transport types"): one per type, named
as the type is, in the order of the nine groups of #419, which is also the
entry's dock tab (`rail`, `metro-and-light-rail`, `trams`, `buses`,
`individual`, `air`, `water`, `cable-cars`, `funiculars`), and listed again
when a game puts other packages' types in play. The tab's section comes from
the dock's data (see "The build dock as data"). Their ids are `transport.` and the type's id, as
tutorials and permissions know them.

### How a package's types reach the HUD

No package writes HUD code (Lua plugins aside): the HUD lists what the
content loaded for the game holds, and lists it again when another game
brings other packages.

| A package adds | In its manifest | How it shows |
| --- | --- | --- |
| Utility lines and facilities | `utilities` (Lua) | A variant in the menu of its kind: `family` names the button and `order` the place; without a `family`, by what it is; an unknown `family` makes a new button; `retired` shows nowhere ([NETWORKS.md](design/NETWORKS.md), "Utility types as package data"). The file's `needs` table gives the tool's checklist |
| Car parks, depots, stops and stations | `transport` (TOML, `facilities`) | A tool of its own, `transport.<type id>`, in the Parking menu (car parks) or Buses; its dock tab from `group` or its kind; its checklist from `needs` |
| Ferries, cable cars, balloon fields and the like, funiculars, monorails, street lifts, airports, helicopter services | `transport` (the catalogue's TOML) | A tool of its own for each type, in its transport tab of the dock (#419) |
| Road and railway presets | `roads` | A preset button in the Roads menu; railway presets under the track buttons and the picker's rows ([ROADS.md](ROADS.md)) |
| Public services and their categories | `services` | A tool for each type, under its category ([SERVICES.md](design/SERVICES.md)) |
| Plugins' tools | `plugins` | The Plugins group, or the dock's `category` and `tab` it names (MODDING.md, "Plugin tools") |
| Dock categories, tabs and sections, and where tools go | `dock` (TOML) | In the dock's data: a new tab or section, or tools moved into one (MODDING.md, "The build dock") |

A type with the id of one already loaded replaces it and stays in its place.
`HudCatalogueTests` fails when a core package's type has no way in.

### "To work, this needs"

A utility facility, depot, stop or station that needs other parts says so
(issue #609). The tool's hint lists them before placing. The selected card
has a "To work, this needs" section (`NeedsChecklist`): each row is ticked
from the networks as they are, refreshed with the card, and a missing one
has **Pick tool**, which takes in hand the tool that builds it (the utility
type at its variant, the dam tool, a transport tool or the line tool). The
lists are package data: [NEEDS.md](NEEDS.md) shows them all. Not covered: the
card does not highlight where the missing part should go.

### The transport tools

The transport tools are in the dock's Transport tabs (#419), with car
parks also in Roads, parking. They are not a fixed list:
there is one for each car park, depot, stop and station type in the
transport catalogue (`TransportHud`), and one for each ferry, cable car,
balloon field or other air tour site, funicular, monorail, street lift,
airport and helicopter service type (`FerryHud`, `RopewayHud`,
`AirTourHud`, `PathToolsHud`), so packages' types are among them (above,
"How a package's types reach the HUD"). Beside them are the line tool with
its kinds of line, car sharing bays, ski runs, robotaxi service areas,
helicopter flight corridors and the tools that remove each of these.
The one station tool (#1389, `StationHud`, `StationTool`) draws platforms
beside track of every kind and level; its tile is in the Rail tab and shown
in the Metro and light rail and Trams tabs too ([TRANSIT.md](TRANSIT.md),
"The station tool draws platforms").

Each Transport tab is a set of named rows, one for each kind of line it holds
(bus, coaches, tram, metro, light rail, monorail, passenger and freight rail,
ferries, cable cars, funiculars, lifts, airports, parking and so on). A row is
a picture, its name on mouse-over, and its facilities as picture tiles with
their names and prices on mouse-over. The rows are the dock's sections, which
are data (`DockDefaults`, or a package's `dock` file), not a list in the HUD:
a facility goes to the row that names its id, or else to the row of the kind of
line it serves (`TransportRows`: a bus stop's is `bus`, a depot with `metro`
yards `metro`), so a package's facility with an id of its own still lands in
the right row. A tile is greyed for its date, an unlocked feature or a map
with no water, with the reason on mouse-over, as before. `TransportRowsTests`
fails when a type of any transport catalogue is in no row of its tab.

### The freight tools

The Rail tab's Freight row builds goods terminals from parts (#1363;
`FreightHud`, `FreightTool`). The former tiles of `rail.freight.sidings` and
`rail.goods.shed` are gone: both are ready-made terminals now, and one in an
older city stays.

| Tool | Click or drag | Options |
|---|---|---|
| Freight yard | Drag from one end to the other; with the bend switch, a third click | Tracks, distance between them, what each track is for, side, bend |
| What tracks are for | Click a track, or paint along several | The roles and ordinary track |
| Loading places | Drag along a track or a street; a click builds the shortest. The ends and the back of a built one can be dragged | Kind, width, chilled, dangerous; for a tank wagon rack what it is for |
| Parcels (a kind of loading place) | Drag along a station platform; a click builds the shortest. The ends of a built one can be dragged | Kind; it is as wide as the platform |
| Goods storage | Drag a rectangle; a silo or a tank is a click | Kind, size, marks; for a tank what it is for |
| Lorry gate | Click by a street | Lanes |
| Ready-made terminals | Click; it runs on from a free end of track near the pointer | Which one |
| Remove | Click a place, a store or a gate | none |

- **R** turns what is in hand by 15 degrees (with Shift the other way); for a
  yard it puts the other tracks on the other side of the first. **Ctrl and the
  wheel** change the tracks, the width, the size or the lanes.
- The preview is green where it can be built, amber where it is warned about
  and red where it is refused, stretch by stretch. The card at the cursor has
  the size and the price, or the reason alone when it is refused.
- A lorry ramp goes to the nearer dead end of the track under the pointer. A
  lorry waiting area says how many lorries it holds.
- `FreightToolDraft` holds the settings and the drag, without mouse or screen.
  It asks the checks the commands ask (`FreightQueries`) and keeps the command
  it asked about, so what is sent is what was shown.
- A place that would be a firm's own siding outlines that firm's lot before the
  click, and the card at the cursor says which firm's it is and who pays the
  upkeep, which is left out of the price when the firm does
  (`FreightToolDraft.Sidings.cs`).
- While a freight tool is in hand, every track with a role shows the role's
  colour (`FreightRoleOverlay`).
- Once a terminal was pointed at, the loading place and ready-made tools also
  offer how its points to the line are worked: by hand or with signals.
- A kind that the rules do not enable (`FreightPlaceRules`) has no button.
- A tank and a tank wagon rack are for oil and fuel, for chemicals or for milk and
  other food; the choice stays for the next one. Gas has a rack and a tank of its
  own. The price on a tank's tile is that of the product in hand: one for food is
  of stainless steel.
- **Danger zones** (`FreightZoneOverlay`, lines from `HazardRings`). While a freight
  tool or one that puts up buildings or lays roads or tracks is in hand
  (`ToolCoordinator.BuildsInHand`, `Hud.Builds.cs`; the props tools only with a
  building in hand, and not those that paint speed limits, lorry routes or
  low-traffic neighbourhoods, `HudTool.PutsUpBuildings`), lines on the ground run round
  the sites of dangerous goods: amber at the distance to keep, red at the least
  one, one line round zones that meet. Round the part in hand run its own, and round
  each part of a ready-made terminal that can hold dangerous goods. With a
  part in hand the lines round the others are at the distances to that part: more
  than usual where their classes keep apart, one red line where the least is also
  the one to keep, none between a rack and a tank for one product in one terminal.
  The meshes are kept until a site, the part's sort or the ground changes; the
  sites are asked for again after an edit and every two seconds. Why a part is
  amber or red is on the card at the cursor, as for the rest.

### Entries as data

Every `HudTool` and `HudMenuOption` also says what it is, for the build dock
(#459) to read (issue #600): the dock shows each tile where these say.

| Field | What it holds | When left out |
|---|---|---|
| `Category` | One of the dock's seven: `roads`, `transport`, `zones`, `utilities`, `services`, `landscape`, `more`, or a package's (`HudTaxonomy`, `DockCatalog`) | from the tab or section that names the tool's id, else from the group; a group no tab takes goes under `more` |
| `Tab` | The tab inside it: `electricity`, `rail`, a service category, a transport group (#610) | with the category (`plugins` for an unknown group) |
| `Section` | The section of the tab, for the transport groups' sub-groups (#419): `high-speed` in `rail` | from the sections of that tab that name the id; else none |
| `Family` | The family of variants it stands for or is one of: `power.plant`, `services.health` | an option: its group and row (`roads.presets`); a tool: none |
| `Picture` | Its picture when none is rendered: a glyph's name | from `LucideIcon` or `Icon` |
| `Price` | `Func<HudPrice>`: an amount in cents, each or a kilometre (`HudPrice.Text()` writes it in the player's currency and units) | null: free, or it depends on what is drawn |

`HudRegistry.Register` fills what is left out, so a new entry needs only what
differs. A `HudMenu` gets the `Category` and `Tab` of its group too: in the
dock a menu becomes a tab (#459). Priced now: roads and tracks (a kilometre on open ground), the
utility types and their families (the variant last used), service buildings,
car parks, depots, stops and stations, and air tour sites. Not priced: tools
whose price depends on the shape drawn or the ground (cable cars, funiculars,
monorails, lifts, airports, ferries, pipelines, walls, canals, dams, cables
under roads, terraforming) and those that cost nothing.

**A package's types get these fields without code.** The utility menus are
listed from the utility catalogue: a type's `family` and `order` in its
content file put it in a menu (without them it goes by what it is;
[NETWORKS.md](design/NETWORKS.md), "Utility types as package data"), and its
category, tab, picture, price and variant button follow. Service types come
in the tab of their category, with its pictogram and their build cost.

### The build dock as data

The dock's categories, tabs and sections, and where each tool goes, are
data (issues #459, #461, #419): `Core/Dock/DockCatalog.cs`, with the game's
own in `DockDefaults.cs` and the packages' `dock` files read by
`DockContent.cs` when a game starts (MODDING.md, "The build dock"). The
dock (above) reads it.

- **Categories** (`DockCategory`): id, name, icon, picture, order, key. The
  seven: Roads, Transport, Zones and plan, Utilities, Services, Landscape,
  More.
- **Tabs** (`DockTab`): one category's, with the toolbar groups it takes
  whole (`Groups`), tool ids it holds (`Tools`, a trailing `*` for a prefix)
  and tool ids it shows as well as their own tab (`Also`). Roads: streets
  and roads, junctions and roundabouts, bridges and tunnels, parking. Zones:
  zones, land-use plan, districts, protected areas. Utilities: one tab a
  network, and networks in parallel. Services: the tools, then one tab per
  service category, added by `ServicesHud` from the loaded services.
  Landscape: terrain, walls and canals, trees and props, geology, and plazas,
  paths and paint (#701, #702). More: city,
  politics, underground, disasters (god mode), scenario editor, camera,
  plugins.
- **Transport** has the nine groups of #419 as tabs, each with its
  **sections** (`DockSection`): Rail (passenger, high-speed, freight,
  maglev and vacuum tube), Metro and light rail (metro, light rail,
  monorails and people movers), Trams and trolleybuses, Buses (buses, bus
  rapid transit, coaches), Taxis and individual vehicles (parking, car and
  bike sharing, taxis and robotaxis), Air (airports, airport buildings, air cargo,
  navigation and airspace, helicopters, seaplanes, balloons and airships), Water (ferries, cargo, cruise), Cable cars and ski lifts,
  Funiculars and lifts (funiculars, public lifts, rack railways). A section
  with nothing in it is not shown. The track tools are in Rail and also in
  Metro and Trams; the line tool, the lines panel and the stop remover are
  in Buses and also in Rail, Metro and Trams; car parks are in Taxis and
  individual vehicles and also in Roads, parking.
  The tanker jetty and its tank farm, placed assets, are in Water, Cargo ships and ports (#428).
- **Modes.** Each tab or section lists the transit modes it is for
  (`Modes`, kebab case: `high-speed-rail`), every mode in one place
  (`DockCatalogTests`). `PlaceOfMode` gives a mode's place, for transit
  systems as data (#434) to put their tools in.
- **Where a tile goes**, best first: what the entry names; the tab or
  section that names its id, the longest pattern winning, an exact id
  before a prefix, a package's before the game's on a tie; the tab that
  takes its group (`DockCatalog.Resolve`). `HudRegistry.PlacesOf(tool)`
  adds the tabs that show it as well.
- **Pictures.** Each category, tab and section has a glyph `Icon`, drawn
  until its rendered picture is ready; its `PictureKey` is `dock/<category>`,
  `dock/<category>/<tab>` or `dock/<category>/<tab>/<section>` unless it
  names a `Picture`. A tile's picture is known by its tool id; until then,
  `HudTool.Picture`.

Ids stay as tutorials and permissions know them: moving a tool to another
tab changes no id. The managers' tools (`DockDefaults.Managers`: finances,
economy, politics, team, lines, statistics, districts, emergency, news)
are on the Manage rail, not in the dock; they stay registered, so scripts
and tutorials open them by id. A transit system's `hud_subgroup`
(systems.toml) is its transport tab. There is no landmarks tab under More
(landmarks are props today). The categories' keys are Shift and a digit (the
plain digits are the road tool's; see "Keys").

### Adding to the HUD

New systems add their buttons without editing the HUD. A tool or overlay registers itself:

```csharp
HudRegistry.Register(new HudTool
{
    Id = "zoning.residential", Group = "Zoning", Order = 30,
    Name = "Residential zone", Icon = IconKind.LandUse, Key = "Z",
    IsActive = () => tool.IsOn,
    Toggle = () => tool.Toggle(),
    Hint = () => Translations.T("Paint where homes may grow."),
});

HudRegistry.Register(new HudOverlay
{
    Id = "traffic", Name = "Traffic",
    IsShown = () => overlay.Visible,
    Show = shown => overlay.Visible = shown,
});
```

A tool may name a glyph (`LucideIcon = "map-pin"`) instead of an
`IconKind`; Lua plugins' tools do (`PluginToolsHud`, MODDING.md "Plugin
tools"). A tool added at run time whose id the built-in prefixes of
`ToolPermissions` do not cover says what it needs with
`ToolPermissions.Register(id, permission)`.

### Panels, plugins, locks and notifications

A system with a panel of its own (politics, budgets, advisors) registers it
with `HudRegistry.Register(new HudPanel { Id = "politics", Root = element })`:
the HUD hosts it in its layer, so it blocks the tools under it, and the
owner shows and hides it.

Lua plugins add panels too, without C#: `PluginPanelsHud` gives every panel a
plugin declares a button in the Plugins group and a `HudPanel` (id
`plugin-panel.<package>/<plugin>/<panel>`), drawn from the lines the plugin's
`draw` function returns with the classes `.os-plugin-panel*`; its buttons act
through the command queue as the player. See "Plugin panels" in
[MODDING.md](MODDING.md).

A tool that a scenario can lock names its feature (`Feature =
Features.Terraform`, ids in `Core/Rules/RulesState.cs` and
[RULESETS.md](RULESETS.md)); the toolbar shows it greyed while
`RulesStateAccess.IsUnlocked` says no, and the tool itself should refuse too
(as `TerraformTool.Select` does, so its keys respect the lock). An overlay
registered with `Coming = "..."` is listed but disabled; the HUD
lists the planned map modes this way. Notifications come from anywhere with
`NotificationFeed.Post(calendarMs, area, importance, title, body, location)`;
an entry with a location moves the camera there when clicked. Advisors post
through the advisor board, which skips muted areas, and their entries carry a
"Mute this advisor" button; see [ADVISORS.md](ADVISORS.md).

### Co-op roles

Co-op roles (issue #375): a tool whose permission the local player lacks is
greyed and, in co-op, its tooltip names who holds it; a panel button that
needs no permission but belongs to an area (`CoopRoles.GrantsOfTool`: the
`economy.*` panels are finance's, `politics.panel` politics') is dimmed
(`.os-other-role`) when it is another role's, and still opens. Categories
and tabs that are wholly another role's stay in their place, dimmed, naming
the holder (#464, above, "The build dock"). The HUD rebuilds the dock when
`CoopRoles.Signature` changes. A new panel tied to an area should get an
entry in `CoopRoles.GrantsOfTool`. Outside co-op nothing of this shows. See
"Co-op roles" in [MULTIPLAYER.md](MULTIPLAYER.md#co-op-roles).

## Cards

A card tells the player about one thing: a picture first, a few figures, and
the rest on mouse-over. The **selected card** and the **network and junction
cards** are `PanelFrame`s in the `Selected` slot; the **options card** is
part of the dock (see "The build dock"); the **hover card** (see "Markers
over the city") and the **card by the cursor** follow the pointer.

### Panel frame

`PanelFrame` (`UI/Common/PanelFrame.cs`, issue #455) is the frame panels
share: a picture (`SetPicture`; a pictogram when there is no render) and a title with a line under it (`SetTitle`), a row
of tools (`Tools`: back and forward), a pin (keep it open while playing) and
close, a line under the header (`Under`: the selected card's trail), the
co-op line saying whose decisions these are (`SetRoleNote(toolId)`, from
`CoopRoles.PanelNote`; hidden outside co-op and for the player's own), tabs
through `Ui.TabView` (`SetTabs`) and the body (`Body`, in a scroll view
unless made without). The frame lives in a slot: `Open` takes it, `Close`
gives it back, `Closed` tells the owner however it closed. Styles are
`.os-frame-*` in `Panels.uss`. `SetTitle(text)` changes only the title,
`SetIcon(name)` draws a glyph by name (content's own: a
plugin panel's) instead of the kind. A frame taken off the screen stops
listening to the layout by itself and starts again when put back; `Dispose`
is for an owner that is destroyed.

```csharp
var frame = new PanelFrame("statistics", HudSlot.Manage, IconKind.Statistics, "Statistics");
frame.SetTabs(tabs, Tab.Population, (tab, page) => Fill(tab, page));
frame.SetRoleNote("statistics");
HudRegistry.Register(new HudPanel { Id = "statistics", Root = frame.Root });
frame.Open();
```

Used by the selected card, the dam and river cards and every panel
listed under "The screen" above, the managers too (their tabs are `Ui.TabView`).

### The freight terminal's card

`FreightTerminalInspector` (issue #1363, docs/TRANSIT.md "Freight terminals of
parts") opens on a click on any loading place, store or gate; the part clicked is
picked. A sorting yard (#1364) has none of them: a click on one of its tracks opens it. Everything is a picture, its name and figures on mouse-over:

- what the terminal still needs, in amber;
- for a firm's own siding (`FirmSidingCard`): the firm, or in amber why it is
  closed (a click opens the firm's card), who pays the upkeep, what handling a
  tonne costs there and at a public terminal, and which of the firm's goods it
  takes and does not;
- for parcels, how much of the platform each place has, in amber why it is closed,
  and the passenger lines that stop at the same platform
  (`FreightTerminalInspector.Parcels.cs`);
- a bar for each kind of goods, how full its room is, amber when more lies there
  than there is room for, the placards of the dangerous goods that lie there now,
  the kinds its places work that no wagon carries, or whose wagon makes a
  train too long for its track (#1364), and, faint, why live animals
  go by road where there is a goods dock, a livestock ramp or pens but not both
  of the last two (on a firm's siding only if the firm has animals);
- its trains, the wagons of one, how often it is divided, the lorries served at
  once, its staff and its upkeep, and where its tracks can sort, the wagons it
  sorts a day and the switch for it (`FreightTerminalInspector.Yard.cs`, #1364);
- at a sorting yard, a tile for each place that wagons wait there for, as many as
  are drawn on its tracks (`YardWagons.ByPlace`);
- with a lorry ramp, its rolling road (`RollingRoadCard`, texts in
  `RollingRoadFacts`): the lorries queueing and on their way there, the gate and
  its lanes (amber when full), what a train takes and how long it stands, each
  train with how full it is and which way its lorries go (and, on mouse-over, the real
  lorries and tonnes where one is drawn for several, #1694), and what was carried; or
  why no train runs, in amber. Where only lorries board, the rows of the goods
  train are left out. A click on one of its trains shows the lorries aboard;
- its hours (three choices), its points to the line (both amber until one is
  chosen, the price on mouse-over), whether it takes dangerous goods (a switch, lit
  when any part does; amber, with the reason, when some stand too near something;
  left out where no part can, #1695), and the train it sends, in the same rows as an
  old yard's (`FreightYardInspector.LocomotiveRow`, `WagonRow`);
- a tile for each part, amber where something is said against it as it stands
  (`FreightQueries.WarningOf`, the drawing checks without the buildings and roads around it).
  A click picks one, and the bulldozer below takes that one away;
- for the part picked (`FreightTerminalInspector.Hazards.cs`, texts in
  `HazardFacts`): what it is for, how much it works or holds, the goods it takes
  and, for a store, which of them are at the terminal now; the placard of each UN
  class it takes, with its goods, their UN numbers and the classes it keeps far
  from; the distances to keep; and, faint, what it turns away and why: no mark for
  dangerous goods, no sockets for chilled ones, another sort than the tank's, or
  animals at a goods dock. A
  lorry dock lists the loose goods the terminal takes, for it needs no mark; in amber,
  a place says which goods every store for them turns away for want of a mark.
  The amber warning of a part covers the distances too, for stores as for places.

A rolling road's rows say whether lorries with dangerous goods ride its trains: the
ramp and the lorry waiting area both need the mark, and what is missing is said in
amber. A firm's siding says which of the firm's dangerous goods go by train, amber
when some go by lorry, and whether a place, a wagon or a store's mark is missing.
The vehicle inspector shows the placards of the dangerous
goods aboard a goods train, the lorries of a rolling road's train, a delivery, and
a lorry on its way to or from such a train (`DangerousLoadCard`). Each lorry counts with the
load of one, also where it is drawn for several.

An old yard's card (`FreightYardInspector`) ends with what it would be as a
terminal of parts: the goods it would no longer take, its room for the others,
trains, people and upkeep before and after (`YardConversion.Preview`, kept for ten
seconds at most), and the button that rebuilds it, off with the reason where it
cannot be. Once it is rebuilt, by whichever player, the terminal's card opens in
its place (`ISucceededInspector`). The texts of both are in `FreightTerminalFacts` (Unity-free,
`FreightHudTests`), those of a firm's siding in `FirmSidingFacts` (`FirmLotsTests`).
The cards of a firm and of its building have a row for its siding, amber while it is
closed; a click opens the siding's card. Not covered: naming a terminal, and hours other than the three.

### Inspecting

With no tool in hand, a left click on the city opens the inspect panel
(`InspectPanel`, `UI/Inspect/`) on what is under the cursor, refreshed about
once a second; a click on nothing closes it (unless pinned), and so does Esc. Clicks on panels are left alone,
and so is any click while a toolbar tool is on, except the land-use plan
(Planning group) and the buttons that only open a window
(`InspectPanel.Windows`: statistics, budget, economy, politics, team, lines).
With the transit lines map mode on, a click near a line opens that line in
the lines panel instead.

Each kind of thing is an `IInspector`, registered with
`InspectPanel.Register`: it picks (the nearest hit along the camera ray, in
front of the ground) and fills an `InspectView` (a title, sections and rows
of a pictogram and a value, the explanation as a tooltip). The panel asks
every inspector and opens the nearest hit, so households, vehicles and firms
can add theirs without touching the frame.

The panel is the selected card (issue #458): a `PanelFrame` in the
`Selected` slot. It keeps a history (`SelectionHistory`, Unity-free,
`SelectionHistoryTests`): every thing opened, by a click or a link, goes
after the one shown (what was ahead of it is dropped); back and forward in
the header walk it, and a trail under the title (the last four, school >
pupil > household) jumps to any of them. Things that are gone leave the
history, and the card shows the one before. Closing the card forgets it; a
pinned card stays when the city is clicked where nothing is. While filling,
an inspector may also call:

- `view.Tab("Homes and jobs")`: the rows after it go on a page behind that
  tab (`Ui.TabView`); rows before the first tab are the key figures above
  the tabs. The tab opened stays open across refreshes.
- the action row along the card's foot: `view.Follow(target, following)`
  (the camera follows it), `view.GoTo(point)`, `view.Lens(overlayId)` (turns
  that map mode on, the others off), `view.Edit(toolId)` (takes that build
  tool in hand, greyed when the player's office may not use it, #412).
- `view.Role(toolId)` for the co-op line, `view.Picture(texture)` for a
  rendered picture, `view.Add(element)` for a chart or a row of buttons.

The building card's homes and jobs, services and surroundings are tabs; it
offers Go to and the land value lens. A road's card offers Go to, the
traffic lens (off rail) and Edit (its Lanes page; on a railway or tram
track the road tool's upgrade, with its section picked). A vehicle's offers Follow,
Go to and the traffic lens. A stop's or station's lists the lines calling
there and its next departures (issue #676; [TRANSIT.md](TRANSIT.md),
"Departure boards").

`WaterworksInspector` (#569) picks walls, levees, quays (`InspectTarget.Id`
the wall's id) and canals (the negative of the canal's id) within 12 m of
their line, and puts their gates and repairs on the card as buttons: repair
a breach (priced), open or close each gate or all of them, add a gate where
the wall was clicked (priced), remove the wall or fill in the canal, each
through the click tools' command, the command's answer shown under the card.
`DamInspector` and `RiverInspector` (#581) are the dam's and the river's
cards (see design/DAMS.md and MAPS.md): the dam's on a click within 30 m of
its wall, with its water account, operating buttons and the past year drawn;
a river's on a click on its stretch, with links down the river and to its
dams.

### Inspecting and editing network pieces

Issues #411, #412 and #435. Every piece of a network has a card:

- **A road, tram or rail track** (`RoadInspector`): its kind (a tram track
  or the railway's kind when unnamed), the owner, tunnel, viaduct or ground,
  lanes, bus and cycle lanes, parking, wires, noise walls, the utilities it
  carries with their load, upkeep, the surface's wear, incidents on it
  lately, its district, the transit lines using it (#411, `RoadPieceFacts`)
  and links to the junctions at its ends.
- **A junction or a road's end** (`JunctionInspector`): a click within the
  junction's own area picks it before its roads (`RoadTool.NodeAt`); a bend
  between two roads stays the road's. It shows the roads that meet, the
  control in force and whether you or the game set it, green time, toll,
  level crossing, the mean wait there since the roads last changed (#411),
  incidents near it, owner and district, links to each road's card, and the
  transit lines through it. **Waits by road** has a bar for each road coming
  in, clockwise from north, named by the way it comes from; the road's name,
  its mean wait and the vehicles through show on mouse-over, and a row names
  the longest wait. The traffic counts each lane's wait
  (`TrafficSim.Approaches`, `ApproachWaits`); the card adds up the lanes of
  each road (`TrafficSystem.SegmentOfLane`). Not saved: it starts again when
  the roads change or a game loads. **Waits over the last days** is a line
  for each road coming in, its mean wait hour by hour over the last three
  days; the hour and the vehicles through show on mouse-over. This history
  is saved, so the chart is there after a load (`WaitHistory`,
  `WaitHistorySystem`, `traffic.junction-waits`).
- **A pipe, cable or wire** (`UtilityLineInspector`): type, length,
  overhead or buried, owner, load against what it can carry, pressure,
  tripped or unable to drain, single-point warnings, the utility's lens and
  a Remove button (the remove tool's command; its refusal shows on the
  card). Lines that belong to a landmark have no Remove.
- **A stop or station** (`TransitStopInspector`): the lines calling, departures
  and changes. A drawn station (#1576), or any station with platforms, opens it
  by a click on a platform or a part (`StationCard.TryPick`; underground ones only
  with the underground view on) and adds its staff, cost, riders, platforms, parts
  and a platform picker beside each line (#1511): see "The station's card" in
  [TRANSIT.md](TRANSIT.md).

Walls, quays and canals keep `WaterworksInspector`.

While one of these cards is open, `NetworkPieceView` marks the piece in the
city in yellow: both edges of a road, a ring round a junction, a band along
a line. It also puts up the piece's network lens: traffic for a road, a
tram track or a junction, the utility's own for a line, none for a railway.
The lens follower does it (`LensRules.Selected`), as for a tool, so the
lens you had comes back when the card closes, and a tool in hand still
decides first.

**Edit from a card.** `InspectView.Edit(toolId, open)` takes the tool and
then runs `open`, so the edit starts on that very piece: a road opens its
Lanes page (a railway or tram track the upgrade with its section), a
junction opens the junction tool with it picked (`RoadTool.EditJunction`),
which opens its Rules page, a line opens its utility tool with its type.
With the road upgrade tool in hand, a click on a junction opens it too.
With a drawing tool in hand, a click on a road starts a road there, and a
double-click opens what is built there (#412, `RoadTool.Street.cs`): a
junction opens its Rules page, a road its card's Lanes page
(`RoadTool.RoadEditRequested`). With the upgrade tool, dragging rebuilds a
stretch and Shift+click the whole street; the Lanes page chooses between
this stretch and the whole street too.

**Edit pages** (issue #483). The road editing panels are pages of the
pieces' cards, in the card's frame and slot; none places itself:

| Card | Page | What it edits |
|---|---|---|
| junction | Rules | ready designs (#727), who goes first, signals and stages, tolls, each road's sign, crossing, filter and lorry ban, turn bans (`JunctionHud`) |
| junction | Lanes | the lane connector, its joins drawn over the junction while the page is on screen (`LaneConnectorHud`) |
| road | Lanes | the road's lanes in place, with the price of the rebuild (#733, `LaneEditorHud`, `LaneDraft`) |
| road | Toll or crossing | a toll or a crossing at the point the junction tool picked on it, while it is picked |
| railway | Electrification | overhead wires, a third rail or no power, as the ruleset offers its kind; the price on mouse-over (`TrackPowerPage`, `SetTrackElectrificationCommand`) |
| road, tram or rail track | Features | street lighting (roads only), noise walls, and the pipes, cables and ducts in the trench under it, each a picture lit when it has it; a click adds or takes it away, the name and price on mouse-over (`PieceFeaturesPage`, `SetPieceFeatureCommand`) |
| pipe, cable or wire | Upgrade | the types it may become where it lies: another size, or another cable of the same voltage; then, for power, each other voltage; what it carries and costs on mouse-over (`ChangeUtilityLinesCommand`) |

The junction tool (J) opens the card on what it picks, on its page, and
the card closes when the pick goes (Esc, another tool). A toll or crossing
put along a road makes a junction there, and the card moves on to it. The
lane editor for new roads (the roads menu's lane pictogram) is a frame of
its own in the Selected slot, shown while the road tool draws or upgrades.

**This piece, the run or a stretch.** The Upgrade, Electrification and
Features pages start with three pictures when the piece has a run
(`NetworkEditScope`): this piece only, the whole run, or a stretch. A run
is the pieces built alike joined end to end, up to a junction, a branch, a
facility or another type (`NetworkRuns`, `SegmentRuns`,
`UtilityLineChange.RunOf`); mouse-over says how many and how long. With the
stretch chosen, press on the run in the city and drag along it: the card
leaves those clicks alone, and the pieces taken are marked in yellow. The
next change takes them all in one command, priced together. A new piece on
the card starts again at this piece only.

A line keeps its route when its type changes, so the new type must join
its ends as the old one did (`LineTypeChanges`): the same utility, the same
voltage or gas pressure, overhead or buried as before. A power line may
also take another voltage: where only changed lines meet, the joint goes
with them; where it meets a transformer or a line left at the old voltage,
it comes loose, and a transformer joins it again. The city pays for the
new type along every line. Electrifying a railway rebuilds the stretch
like any change of its cross-section, keeping its buried lines, noise walls
and a speed limit set lower. A line laid under a road from the Features
page is paid by the utility's operator, as with the utility tool; noise
walls by the road's owner.

**Street lighting.** Every road is lit unless its lamps are turned off on
its Features page (the lamp picture; mouse-over gives what the lamps cost
a year, or save). Turning them off or on is free and takes the same piece,
run or stretch, with the same undo. A lit road's upkeep carries its lamps
(`RoadCostItem.Lighting`: one every 16 m, their electricity and care, about
€3 a metre a year), and at night each lit road draws its lamps' power from
the low-voltage cable under it (`UtilitySystem.AddStreetLamps`). The lamps
are drawn only on lit roads (`StreetLampPresenter`). Dark streets
(`StreetLighting`, `StreetLightMap`: the unlit share of road within a
cell or two) raise crime's target by up to 30 % (`Crime.DarknessShare`),
and at night make a walk feel up to a quarter longer in the choice of how
to travel (`StreetLightMap.NightWalkFactor`).

The three pages are kept across the card's refreshes (`KeptPage`, as the
junction and lane editors): their buttons are made again only when what
they offer changes, and otherwise updated in place, so no click is lost.

**Undo.** Each change from these pages is one entry on the undo stack
(#484, `NetworkEditUndo`): within the minute, Ctrl+Z or the dock's undo
puts the lines back to their type and voltage, rejoining the joints they
came loose from, or the stretches back to their cross-section, and gives
back what was paid, never more than the change costs now. A piece changed
again since stays as it is.

An editing page keeps its own element across the card's refreshes and
redraws it when the roads change, so a click is never lost to a refresh:
the fill hands it over with `InspectView.Keep(element)`.
`NetworkPieceCard.AddPage(kind, name, fill, shows)` offers a page only on
the pieces `shows` accepts, `NetworkPieceCard.Open(inspector, target, page)`
opens a card on a page, and `NetworkPieceCard.OnScreen(element)` says
whether a kept page is on screen.

**Pages for other code.** Another system adds a tab to every card of a kind:

```csharp
NetworkPieceCard.AddPage(NetworkPiece.Junction, "Lights", (em, target, view) => ...);
```

The name is English and translated when shown; adding the same name again
replaces the page. `RemovePage` takes it off.

Not covered: a change of type for a drawn line, electrifying a track from
its card, the network's lens turning on by itself, charts of a junction's
waits over the day.

### Inspectors for buildings, households, firms and vehicles

`BuildingInspector` (issue #88) picks buildings by a ray against their boxes
(no colliders; `InspectMaths.RayBox`, Unity-free and tested in .NET with
`InspectTests`). It shows the zone and main use, storeys and basements, its
building or demolition stage and date, floor area by use, parking and size,
homes and jobs, the firm in its premises (`FirmSiteSlot`) with its workers
(living in the city or commuting in), last month's profit and what holds it
back, each utility with an outage told from a building never connected
(`UtilityService`, `UtilityHookup.Missing`), with a Connect button
when electricity, water or sewers do not reach it at all (`ConnectRow`,
`ConnectToNetworkCommand`: one click lays what is missing under the streets,
from the street it fronts to the nearest street that has it, at the size of
that cable or main and at low voltage for power; a refusal says why by the
pointer), heating, broadband and
television, the land-use plan where it stands, quality of life and
healthcare there, and the harm of sewage and floods nearby. The texts are in
`BuildingFacts`, also Unity-free. Its homes list the households living
there (`Household.HomeBuilding`, issue #257), each a link to the household
panel. While households only live in stand-in homes (`StubHousingMarket`, on
a grid, not in buildings) the panel says so. Under the
surroundings it gives the plot's land value and the factors that weigh most on
it (issue #750, [design/LAND.md](design/LAND.md), "Land value").

`HouseholdInspector` (issue #89) shows a household (`InspectTarget.Id` 0) or
one of its people (`Id` = `Person.Id`). The household: its kind, members and
the day it moved in, its home (a link to the building when there is one),
last month's income, rent and its share of income, living costs, savings or
debt, satisfaction, commute, cars, each member (role, age, what they do, a
link to the person) and the day's trips. A person: sex and birthday, the
household (a link back), what they do, health, education, skill and days
worked, religion, the job (wage, shift start, the building they work in when
the job market is not the stand-in) or months looking for work, school or
university, and their own trips. The day's trips are planned again with
`DayPlanner.Plan` (same seed, so the same plan as the morning's, every trip
rather than only those driven at fast paces); those already begun are green.
Texts and tones are in `HouseholdFacts` (Unity-free, `HouseholdInspectTests`).
It opens from the building panel's residents, from the eye button on the
population panel (each click the next household by id), and from its own
links. It is not registered for clicks on the map: someone travelling is in
a car or on foot in traffic, which the vehicle inspector picks; it can open
the traveller's household with `HouseholdInspector.Open(household, personId)`.
The vehicle inspector also picks a service vehicle (an ambulance, a fire
engine, a police car, a refuse lorry, a hearse, a post van) and adds a
"Service call" section (issue #744, `ServiceCallFacts`): the building it came
from, what it is doing (on its way to the call, at the call, or driving
back), why it was sent, whether it has blue lights, and the address of the
call, with "Go to" on the card taking the camera there.
Not covered: picking pedestrians, and showing each trip's chosen mode and
real travel time (the panel estimates it from the distance).

`FirmInspector` (issue #91) shows a firm: `InspectTarget.Id` is the firm's id
(`EconomyWorld.FirmById`), the entity the building it works in. It opens from
the firm row of the building panel (a click on the map picks the building,
so it is not registered for clicks) and links back to the building. It shows
the industry and what it does, the day it was founded, whether it is open now
(its hours, an outage that shuts it, or closed for good) and its opening
hours (`Firm.Hours`, issue #272), how it is doing by the rules that close
firms (months idle or at a loss, debt), and what holds it back today: the
share of its usual work it does (`Firm.WorkPermille`), each utility missing
at its premises with what it would leave on its own (`FirmFacts.Holdbacks`,
from `FirmOutages`), and inputs with less than a day's worth in stock. Then
its jobs, workers and open jobs by skill with their average wages and where
they live; last month's and this month's accounts (sales, exports, inputs,
freight, wages, rent, taxes, profit), cash or debt and any tax relief; its
premises, rent and assessed value (`IFirmSites.TryGetSite`); its stock of
each good it makes, uses or sells, with days of stock, prices and yesterday's
sales, and a small lorry with the days its orders take where that is a day or more
(#1694); and the deliveries on their way from its suppliers and to its
customers (`EconomyWorld.ShipmentsOf`, the economy's shipments in transit).
Texts and tones are in `FirmFacts` (Unity-free, `FirmInspectTests`). Not
done yet: the owner (issue #274), a history longer than two months (the
economy keeps only `LastMonth` and `ThisMonth` per firm), and suppliers and
customers beyond the deliveries now on the way (the economy does not keep
who it traded with).

`VehicleInspector` (issue #90) picks vehicles in traffic by a ray against a
box per vehicle (each car of a train along the way it came,
`TrafficSim.GetPoseBehind`), plus a line's buses, trams and trains standing
at a stop, where `TrafficPresenter` draws them. A traffic agent is kept by
its id (`InspectTarget.Id` ≥ 0: a car, an electric car, a bicycle, a van or
lorry); a line's vehicle by its line and run (`VehicleFacts.RunTarget`, below
zero), since it leaves the traffic at every stop and each leg is a new agent.
The panel closes when the trip ends. It shows the kind and the model drawn
(picked the way the presenter picks it, or the line's vehicle type), the
speed against the limit where it is for a vehicle like it (heavy vehicles,
water on the street) or why it stands (a red light, giving way, a stop sign,
crossing traffic, no room past the junction, a level crossing, a queue, a
train held at a signal, a passing place), how far it still goes and how long
it has been on its way. A line's vehicle adds the line and operator, the next
stop and the terminus it heads for (stops numbered as in the lines panel),
passengers against seats and capacity, and a trolleybus's battery; a car its
parking where it goes and, electric, its battery (as it set off) and whether
it stops to charge or runs flat; a delivery the goods and weight
(`EconomyWorld.TryGetShipment`, else the cargo class), on mouse-over how many vehicles it
is drawn for (#1694), and the buying firm or the edge of the map. A button has the camera follow it
(`VehicleCameraTarget`, found again every frame by the same id), and
`VehicleRouteView` draws the rest of its route as a ribbon (in the line's
colour for a line's vehicle) with a disc where it ends. The read-only hooks
are `BusService.TryRunOf`, `ParkingTraffic.TryCarTrip` and
`TrafficFreightCarrier.TryOnBoard`. Texts and tones are in `VehicleFacts`
(Unity-free, `VehicleInspectTests`). Not covered: who is in a car (car
trips carry no household, so the panel cannot link to
`HouseholdInspector`), the origin of a trip and the route of a line's vehicle
standing at a stop (its next leg is not routed until it leaves). The
camera's own follow button and the citizen cam reach the same vehicles,
people and buildings through `UI/Camera/CityCameraTargets.cs` (see
docs/CAMERA.md).

### Why cards

A figure that can be explained has a small **why glyph** (an "i") beside it
(#664; [design/SEEING_WHY.md](design/SEEING_WHY.md)). A click opens a **why
card**: one bar per part, its picture first, green to the right where it
adds and red to the left where it takes away, longest first. Small parts
fold into "other"; names and amounts are on mouse-over. A part with a fix
has a door: a click opens the lens or panel that changes it (high rents lead
to the zoning lens, long commutes to the traffic lens). A second click on
the glyph, Esc or the close button shuts the card.

| Figure | Where its glyph sits | Parts |
| --- | --- | --- |
| Approval of the mayor | status bar | Undecided 50 %, then the average household's mood by its eight topics, trust, how close it stands to the mayor's party, the news and projects near home |
| Demand | status bar (the use in most demand), zoning legend (one per use) | Households who would move in or space firms did not find, room for job seekers, the homeless, empty homes for moves, taxes, less what stands empty, is being built or was started today |
| Land value | land value legend (where the camera looks) | An ordinary plot, then every factor (`LandValueExplanation`) |
| A budget category | treasury key (a click on its swatch) | This month's ledger lines in it, by the rule's own name |
| A firm's profit | firm card, last month | Sales and exports, less inputs, freight, wages, rent and taxes; the worst thing holding it back as the note |
| Satisfaction | household card, its thought and its satisfaction row | The neutral 50, then work, rent against income, debt, quality of life, commute, health and a place of worship |

The card opens across from its figure, so the figure stays in view: from
the selected card (left) it opens in the Manage slot, and from the status
bar, a manager or a legend it opens on the left (`WhyCard.Open(parts,
from)`, two frames `why.left` and `why.right`).

The parts come from the very formulas the simulation runs, split so they
cannot drift: `HouseholdRules.SatisfactionPartsOf` (the score is their
clamped sum), `Electorate.ApprovalOf` (what `UpdateApproval` adds),
`DevelopmentDemand.Parts(use)`. `WhyTests` and `WhySatisfactionTests` check
the split against copies of the old formulas. `Core/Explain/WhyBuilders.cs`
turns them into `WhyParts` (Unity-free); `UI/Explain/WhyCard.cs` draws them.
Presentation only: nothing is sent or saved.

**Cost.** Parts are built only while a card is open, every two seconds.
Approval's walk over the electorate (about 1 ms for 100 000 households) is
kept until the next game day; the rest is constant work.

**Adding one.** Give the figure a `Func<WhyParts>` and put
`WhyCard.Glyph(parts, slot)` beside it, never inside a button that is a door
of its own. Name each part in English with `Translations.Mark`, or with
`AddPlainPart` when the name is already in the player's language.

### The card by the cursor

While a tool is in hand, a small card follows the cursor (`CursorPriceTag.cs`,
issues #463, #598 and #413): the **length** of the line being drawn, its
**angle** and the ground's **slope**; below them what it would be and the
price; and last, smaller and dimmer, **what to do** and the keys, only while
**F7** (Show tool help, held; any tool in hand, rebindable in Settings, Keys)
is held. Otherwise a small "? F7" keycap at the card's foot says help is
there. There is no hint line above the toolbar any more. Tools and the HUD fill three Unity-free
stores each frame and the card only reads them, so a tool put down leaves
nothing on screen. The card hides while the cursor is over a panel:

- `CostPreview.Show(new CostQuote { Note, CostCents, AfterPrice, RefundCents, UpkeepPerYearCents, Refusal }, Time.frameCount)`:
  a note of what it would be (already translated, one line each); the price; more about it (`AfterPrice`);
  a refund (a demolition's money back, or its price if negative); the upkeep a
  year; the days to build (`BuildDays`); or a refusal, which stands alone. "Can't afford it" is said plainly,
  and the lines turn red, when the budget (`MunicipalBudget.CanAfford`) cannot
  pay. Amounts through `DisplayUnits.Money`. Under it, the pictures of the
  ways out a refused click will offer (see "Ways out of can't afford it").
  A roundabout and a rebuilt road show their whole price, the earthworks,
  wider deck and walls included (`Commands/RoadBills.cs`,
  `Presentation/Tools/RoadTool.Prices.cs`): the same sum the click is checked
  against. With Shift, a rebuild prices the whole street.
- `DrawAids.Show(aim, length, grade, Time.frameCount)`: the length in
  `DisplayUnits.Length`, the angle in `DisplayUnits.Angle` (with no line before
  it, the bearing from north), and "Up 4.5%" or "Down 2%" when the ground's
  slope from start to end is half a percent or more. `DrawAids.ShowArea` gives
  an area's size instead; `DrawAids.ShowFall` a gravity line's fall (below).
- `ToolHint.Show(text, Time.frameCount)`: what to do and the keys. Only the HUD
  calls it, with the tool in hand's `HudTool.Hint` (and the pick key's line),
  so a tool, a plugin's tool included, just returns its hint. Keep it short:
  figures, prices and refusals belong in the two stores above.

Who fills what:

| Tool | Readout | Card |
| --- | --- | --- |
| Roads | length, angle, slope of the road as planned | price and upkeep; the bulldozer's refund |
| Pipes, cables and galleries (`UtilityTool`) | length, angle, slope; a sewer's or storm drain's fall | price (cheaper inside a gallery); a facility's price and upkeep; removing a project concession's facility, the buy-back paid first (and "Can't afford it"); refusals |
| Paths: monorails, canals, walls, runways and the rest (`PathTool`) | length, angle, slope | the spec's quote as the note; refusals; for a tool that acts on what is built, what a click does |
| Cable cars (`RopewayTool`) | length, angle, slope of the next span | rope, towers and time end to end; price; refusals |
| Parallel strands (`ParallelTool`) | the path's length, angle, slope | a strand that cannot be laid |
| Service buildings | | price and upkeep a year (free in the scenario editor); refusals |
| Car parks, depots, stops and stations (`TransportTool`) | | price as placing charges it; refusals |
| Props in a row | the row's length, angle, slope | how many in the row; why a removal is refused |
| Zoning | a rectangle's size and area; a plot's size | why a block cannot be filled |
| Dams (`DamTool`) | | over a dam, its water account, or why it may not be removed; with the wall's line fixed, the wall, the reservoir, its filling and spillway, what it drowns and buys, the price (land and moving included; none for the state's) and days to build; or why it cannot be built |
| Ferries | | what a crossing carries; from the second pier, the line's length over the water, time end to end, vessels and price; why a pier cannot go there |
| Balloon fields and airship masts (`AirTourTool`) | | passengers a day and the ticket, price and upkeep; refusals |
| Evacuation | | the circle's reach from its centre while it is dragged |
| Measuring | | the distances, heights, climbing and falling, and the area |

The tools not in the table say only what to do.

The card sits above and to the right of the pointer; `CursorRefusalHud`'s
message is below it.

**Precision building** (`Core/Draw/DrawAids.cs`, `Presentation/Tools/LineAids.cs`,
`RoadTool.Aims.cs`, tested in `DrawAidsTests`): hold **Shift** and the line
snaps to the angle step (5°, 15° or 45°) as a turn off the line before (the
road it starts on, or the piece just drawn) or, with none, as a bearing from
north, and its length to a round number of the length step (off, 1, 5 or 10 m);
both steps are in Settings, Keys. Hold **Alt** and it goes on exactly straight
from the line before. While a snap holds, thin guide lines run through the
start along the line before and square to it (north-south and east-west with
none), in the palette's information colour. Neither key moves a point that
joins something already built (a road, a pipe's joint). The end point is moved
before the preview is made and checked, so what is shown is what is built.
Every network tool does this: roads, pipes, cables and galleries, paths
(monorails, canals, walls and the rest; a monorail keeps Shift for its bends
and has Alt only), cable cars, parallel strands and rows of props. The road
tool's curved mode snaps its bend point's direction and then the end.

**Fall and flow along a gravity line** (#413, `Core/Draw/GravityFall.cs`, tested
in `GravityFallTests`). While a sewer or storm drain is drawn (not a rising
main), the card says how the ground falls from the start to the cursor, as a
percentage and as "1 in N", and arrows along the preview show which way the
water goes. It judges the pipe by the drains' own rules (`DrainageSolver`): the
least fall for its size (1 in its diameter in millimetres, at least 1 in 1000)
and up to 3 m of extra depth. The warnings, in the warning colour:

- too level or a little uphill: it is laid deeper at its end, and by how much;
- uphill by more than that: it flows back towards the start, and a lift
  station can pump it up (the arrows turn round, in the refusal colour);
- steeper than 16 %: it carries no more for it.

Not covered: the run as a whole (each piece is judged from its own start), and
canals and irrigation channels, which have their own locks and weirs.

### Refusals at the pointer

When the game refuses something the player did, the reason shows by the
pointer for a few seconds (issue #632; `UI/Hud/CursorRefusalHud`,
`CursorMessage`: 3.5 s, longer for a longer text, up to 8 s; the same text
again starts over, so a brush held where it may not paint keeps one message).

Tools do nothing for it. `SentCommands` listens to every command that applies
and raises `SentCommands.RefusalRaised` for this machine's player's, both in a
single-player game and in multiplayer (read from the copy that applied):

- **A command's own reason.** A public string property the command sets itself,
  named `Reason`, `Refusal` or `Error` (`CommandRefusalText`), English marked
  for translation or already translated; null when nothing stopped it. It also
  carries "Proposed: ..." when politics takes the request first. **A new
  command that can be refused needs such a property** and nothing else. A
  proposal is no refusal: it makes neither the error sound nor the command's
  own.
- **Done in part, or nothing to do** (#1931). A command that can do part of its
  work and refuse the rest, or do nothing without a reason, also implements
  `ICommandOutcome`: `DidSomething`, worked out from its results with `=>`, never
  a field (fields are saved and sent). If it did something it plays its own sound
  and no error sound, and the reason still shows; if not, it does not sound done.
- **The office does not allow it**, or a cheat is off: `ApplyCommandsSystem`
  tells the same text as the timeline entry, which then makes no sound of its own.

A tool that checks before it sends (a red preview) still says why in its hint,
and on a press there calls `SentCommands.Tell(reason)`, so the click is answered
with the text by the pointer and the error sound (#1931).
Where the tool and the command can both refuse, they share one wording (the
road and track tool with `BuildRoadCommand`: `BuildProblemText`, #1181).
A before and after replay says nothing. A cross-section change off a road, and a
utility or mall removal that finds nothing, say so (#828). Not covered: many
changes to a thing that is gone still do nothing without a reason.

### Ways out of can't afford it

A refusal for money (issue #882; `UI/Hud/WaysOutHud.cs`, the rules in
`Core/Economy/WaysOut.cs`, Unity-free, `WaysOutTests`) says what to do: buttons,
one click each, stay where the click was refused for six seconds (longer while
the pointer is on them; Esc or another tool closes them). Only the ways that
apply to the thing refused are offered:

- **Borrow** (the loan picture and its sum): the smallest of the finances'
  offers (1, 5 and 20 million) that covers what is missing, or that in whole
  millions, within the legal debt limit. Where the rules want a vote, the loan
  goes to it (a town's first small loan passes, see ECONOMY.md).
- **Ask the state**: to build what the state builds (the button of #608), or,
  for roads and utility networks, to co-fund them (the state pays 70 % of the
  price; it answers at its next review).
- **This project** (a briefcase and the lowest monthly fee offered): a
  concessionaire builds and runs just the facility refused
  (`ConcedeFacilityCommand`), and the city pays it a fee each month of the
  term; then it is the city's. Not for a contested project, nor on a network
  a concessionaire already runs. A click puts the two or three
  concessionaires' offers in the buttons' place (M13 wave 2): each a
  briefcase, its monthly fee, a calendar and its years; who bids and what it
  comes to in all on mouse-over. A click on one takes it. Named
  `ways-out.bid.<n>` for scripted runs.
- **Concession**: a utility network the town runs itself, where the rules allow
  a concessionaire, handed to one; it then pays to build and run the network.

The concessions in force are on the finances' Concessions tab (below).

Before the click the card by the cursor shows the same pictures under "Can't
afford it". A refusal counts as one for money when it is one of the commands'
"cannot afford" texts (`WaysOut.IsMoneyRefusal`). The buttons sit in the HUD's
layer, so a click on them never reaches the tool.

## The Manage rail

A column of picture tiles on the right edge (`UI/Hud/Hud.ManageRail.cs`,
issue #457; the managers and the fold rule are `UI/Hud/ManagerRail.cs`,
Unity-free, `ManagerRailTests`). A tile opens its manager in the Manage slot
and closes it again; opening another replaces it, unless the first is pinned
(the pin in the frame's header, see "Panel frame"). While a tool that works on
the map is in hand the rail folds into a thin strip of pictures and an
unpinned manager is put away; both come back when the tool is put down. In
co-op a tile of another role's manager is dimmed and its tooltip says whose it
is. The Manage slot sits left of the rail.

A manager's id is its frame's id, its tool's id (so its key, P, B or H, opens
it) and the id its co-op grants are found by. The pictures are the thumbnail
service's `manager:<id>`; until there is one the tile draws its pictogram.

| Tile | Id | Tabs |
|---|---|---|
| Finances | `economy.budget` | Treasury (the status bar's money view, `TreasuryView`), Budget, Incentives (renovation grant, training, cheap land), Concessions (`ConcessionsView`) |
| Economy | `economy.economy` | Firms and jobs, Goods and trade (goods, trade with outside, electricity and water with the neighbours, oil pipelines), Housing (social housing) |
| Politics | `politics.panel` | Assembly, Parties, Public opinion, Interest groups (#756), Proposals, Campaign, The state, Policies, Agreements, Permits and heritage, Legacy (#656) |
| Team | `politics.team` | the offices |
| Lines and timetables | `transport.lines.panel` | the lines |
| Statistics | `statistics` | a tab per area |
| Places | `planning.districts` | Districts, Territory; open while the districts show on the map |
| Emergency | `emergency` | Warnings, Evacuation, Shelters, Water restrictions, Winter service; with the cheat, Disasters (god mode) |
| News | `notifications` | Urgent, Advisors, News, All; filters by importance and area under the header |

The weather forecast has a button to the Emergency manager. Scripted runs
(`-osuiscript`) press the rail's tiles by name, `rail.<id>`, and the politics
tabs are still `politics.tab.<name>`. Not covered: Content (no panel to put in
it). The dock leaves the managers out
(`DockDefaults.Managers`); their tools stay registered.

What the managers' newer tabs do (M12 wave 4, #488, #489, #490):

- **Acting on one building.** Permits and heritage (Politics) and Housing
  (Economy) act on the building whose card is open (`SelectedBuilding`):
  list it as heritage or lift its listing, expropriate it (with or without
  pulling it down, its compensation shown), take it into social housing or
  give it back. With no building selected the tab says to pick one. Each is
  the console's command, sent at the building's middle, and goes through
  politics where the rules say.
- **Policies.** Plus under a policy opens its draft: where (the town or a
  district, as the policy allows) and its value (− and + within its range, or
  a list of choices), then Propose (`PolicyDraft`, Unity-free, tested).
- **Agreements.** In force, with months left and End; talks broken off, and
  offers with Accept; then a draft: partner, kind (pictures), who gives it,
  the figure, the amount and the term, each with − and +, starting at the
  partner's own first word (`AgreementDraft`, Unity-free, tested). Propose is
  greyed with the reason when the terms cannot be agreed.
- **Shelters.** Every building that takes in evacuees, open or closed, with
  people in it, its places and Go to.
- **Disasters (god mode).** God mode's trigger (`DisasterHud`) as a tab. The
  dock's tile opens it. Picking a kind takes the trigger in hand, which
  folds the rail and puts the manager away unless it is pinned; right click
  or Esc puts the trigger down.
- **Goods and trade.** Contracts for electricity and water with End, and each
  neighbour a line of the city reaches, with Buy and Sell for a year's
  contract at the most it takes. The oil pipelines: a button per kind to lay
  one (the pipeline tools), each pipeline with Go to and Take out.
- **Territory.** The governed municipality and each neighbour with its
  residents: summed, governed in full, or merged in. Propose merging, and
  Annex land (the Annex land tool's brush); with god mode's government cheat,
  govern a neighbour in full or sum it again.

### Statistics window

The Statistics button in the City group (`UI/Hud/StatisticsWindow.cs`) opens
a window with a tab per area; it redraws every two seconds when the figures
change.

| Tab | Charts | From |
| --- | --- | --- |
| Population | Residents and households, workers and job seekers (every month kept, then now); births, deaths and moves (the last 24 months); residents by age, men and women | `PopulationMonth` (ten years), `PopulationStats`, `AgePyramidBand` |
| Budget | Income and spending; surplus or deficit; balance at the end of each month | `MunicipalBudget.History` (`BudgetMonth`, three years) |
| Economy | Firms; residents working, commuting in, jobs open, looking for work; imports and exports | `EconomyWorld.History` (`EconomyMonth`, three years, saved; see [ECONOMY.md](ECONOMY.md)) |
| Traffic | By month: trips by road vehicle, by bike, on foot and by public transport; the average trip; speed against the limit; trips given up and gridlocks. Now: moving, waiting to leave, average trip, tolls; how trips ended since the game began (arrived, no route, gridlock, stuck, flooded, road works) | `NetworkHistory.Traffic` (`TrafficMonth`, ten years, saved), `TrafficSim.Stats` |
| Utilities | Now: share of demand met for power, water, sewers, treatment, gas, heat and fibre; buildings not connected, with a problem, flooded. By month: share of demand met for each utility asked for; lines tripped, loads shed, buildings without water, buildings with a supply problem, at their worst. Electricity and water against capacity: by month (average and highest demand, average capacity) and the ten years ahead at the recent growth ([NETWORKS.md](design/NETWORKS.md), "Demand against capacity", #746) | `UtilityStatus`, `NetworkHistory.Utilities` (`UtilityMonth`, ten years, saved), `DemandOutlook` |
| Services | Emergency response times, the city's and each district's by service, with a chart by district (#741, also the Emergency response times map mode); waste: collection coverage, waste waiting, trucks free, where waste has gone since the game began, how full each facility is (#743) ([SERVICES.md](design/SERVICES.md)) | `ServiceDispatcher.Responses`, `WasteGlance` |
| Growth | The timelapse of the city (#712): the whole map with the land built by each month laid over it, played back (below) | `CityGrowth` (`statistics.growth`), `GrowthPlayback`, `UI/Hud/GrowthMap.cs` |
| Before and after | The day after a mark, played without and with the player's changes, side by side | `BeforeAfterSession`, below |

Traffic and the utilities' history (issue #590) is kept by
`NetworkHistorySystem` at the end of each tick of the game's own world: what
the traffic totals grew by (they restart on a load: a lower total counts from
zero), each new solve of the networks, and at the start of a month the month
before is closed (`NetworkHistory.CloseMonth`). It is saved
(`statistics.networks`, see [SAVES.md](SAVES.md)) but is each machine's own,
so a multiplayer game does not hash it. Trips on foot are the household
trips walked through traffic that arrived (`HouseholdTrafficStats.WalksArrived`,
saved with them in `people.trips-in-traffic` version 4); trips by road vehicle
are the arrivals that were neither bike rides nor on foot. Months from before
history version 3 show no trips on foot (a gap in the chart).

### The timelapse of the city

The Growth tab (issue #712) plays the city's growth back on a map of the
whole map, north up, its ground and water drawn as the minimap draws them.
At the start of each month the game notes where finished buildings stand
(`Simulation/Chronicle/CityGrowthSystem.cs`): the map is cut into 128 by
128 squares and each remembers the month a building first stood in it, with
the number of buildings standing each month, up to 1 200 months
(`Core/Chronicle/CityGrowth.cs`, saved as `statistics.growth`). The tab
opens on the city now. Play runs from the first month recorded to the last,
at least six months a second and never more than twenty seconds in all,
holds the last month a moment and starts again; the slider goes to any
month and pauses. Land built in the last twelve months of the month shown
is orange, fading to sand (`Core/Chronicle/GrowthPlayback.cs`). Beside the
map: the month and the buildings standing then. A square stays built after
its buildings are pulled down: the timelapse shows how far the city
reached. A save from before the timelapse starts it at the next month; one
from layout 1 (64 squares on a map taken as 4 km square) is read into the
new squares. Not yet: pictures of the city itself each month, and the
timelapse in the year in review.

### Events marked on the charts

Every chart whose columns are months marks what happened (issue #672):
elections (the winning party and the turnout), disasters that struck,
policies enacted, changed or repealed (city-wide or in a district) and big
builds. A big build is one project paid for at 5 % of the ruleset's
starting cash or more (`CityChronicle.BigBuildBp`; one command's payment,
so a long road drawn in several pieces counts piece by piece). The charts of
"now" figures, the age pyramid and the before-and-after tab are not marked.
A tooltip names up to six events of a month and counts the rest.

The events are the city's chronicle (`Core/Chronicle/CityChronicle.cs`,
Unity-free, `ChronicleTests`). `ChronicleSystem`
(`Simulation/Chronicle/ChronicleSystem.cs`) feeds it every five seconds of
play from the politics' elections, the disaster scheduler and the policy
book; big builds come from `MunicipalBudget.ProjectReported` for the local
municipality's budget. Nothing in the simulation reads it. It keeps the last
2 000 events and is saved (`statistics.chronicle`), each machine's own.
Loading a save from before it marks again the elections, the disasters the
scheduler still remembers (the last 32) and the policies still in force;
earlier repeals and big builds are not known. A policy enacted and repealed
between two looks is not marked.

### Charts

`Chart` (`UI/Common/Chart.cs`) is a line or bar chart any panel can use:

```csharp
var chart = new Chart { Format = v => DisplayUnits.Money(v / 100.0) };
chart.SetData(ChartKind.Line, monthLabels, monthTitles,
    new ChartSeries("Income", income), new ChartSeries("Spending", spending));
```

Series names are English, marked `[Localised]` and translated when shown; a
NaN value leaves a gap (a lone value between gaps is a dot). The value axis
has round ticks (1, 2, 2.5 or 5 times a power of ten) and reaches zero
unless `IncludeZero` is off (bars always do); a few column labels are shown,
the last always; two or more series get a legend; hovering a column shows
its title and every series' value. `AxisFormat` writes the axis shorter
than the tooltips (12 k, 3.5 M). The arithmetic is in `ChartMaths`
(`UI/Common/ChartMaths.cs`), Unity-free and tested in .NET
(`ChartMathsTests`). The look is `.os-chart` in `Common.uss`: the plot's
height, and the series, grid and zero-line colours as `--os-chart-1` to
`--os-chart-6`, `--os-chart-grid`, `--os-chart-zero` and `--os-chart-mark`,
read by the chart. `SetMarks` (after `SetData`) takes a note per column (or
null): a marked column gets a thin line with a flag, its tooltip ends with
the note, and the legend says so.

### District comparison

The district panel's **Compare districts** button (issue #671,
`UI/Hud/DistrictCompareHud.cs`) opens a table in the Manage slot, left of the
district panel: every district and the whole municipality (land in no
district included) side by side.

| Column | What it is |
| --- | --- |
| Residents | people whose home is in the district |
| Happiness | the households' average satisfaction, 0 to 100 |
| Crime | the crime index where residents live, a resident each, 0 to 100 |
| Land value | the average of the land-value layer at its buildings (those on building land) |
| Service coverage | the share of households served, averaged over the service categories that reach any home in the city; the tooltip lists each |

A heading sorts by its column, best first (most residents, least crime), with
districts that have no figure last. The best and worst district of each
column but residents are green and red. A district's name picks it. The table
is counted again every five seconds while open; it only reads. The adding up
is `Core/Districts/DistrictComparison.cs` (Unity-free,
`DistrictComparisonTests`). Not covered: how each figure changed over time, and
exporting the table.

### City problems

The **top problems list** (City problems in the City group, `CityProblemsPanel`,
issue #665) is a `PanelFrame` in the `Manage` slot with the five worst
problems ranked by people affected (then by places). Each row has the
problem, how many it affects, its commonest reason, **Go to** (the place
with the most people) and **Lens** (the map mode that explains it). It
counts again every three seconds while open. People are a building's
residents and the workers of the firm in it. What is wrong with a building
follows the same rules as the icons over the city (`ProblemFacts`, see
"Markers over the city"), so the two agree. The kinds: electricity,
water and sewage (for a building never connected, the lens is that map
mode), heating cut off, flood damage, households without a home,
residents looking for work (once unemployment passes the planning
advisor's threshold; lens: jobs within 30 minutes), high crime, traffic
gridlock (vehicles taken off the road in the last hour of play, one person
each), buildings no street reaches (#828; the same check as their icon,
lens: zoning) and abandoned buildings (they affect nobody, so they rank by
number, under every problem with people). The counting is `CityProblemTally`
(`UI/Inspect/CityProblems.cs`, Unity-free, `CityProblemsTests`). Not covered:
pollution and noise, missing public services, and the list for one
district.

### Tourism, lines and team

**Tourism** (City group, `TourismPanel`, issue #752) is a `PanelFrame` in the
same slot: visitors, cruise ships, hotels, attractions and the seasons (see
[ECONOMY.md](ECONOMY.md), "Tourism panel").

The lines and timetables panel (`LinesPanel`, B, on the Manage rail)
is one: every public transport line, its vehicle with what each choice
would need and cost, its timetable period by period, its stops and its
figures (see [TRANSIT.md](TRANSIT.md), "The lines panel").

The team panel (`TeamHud`, the Team button in the Politics group, or a
click on the player's role on the top bar) shows the offices, who holds
them and what the player may do about it (see [GOVERNANCE.md](GOVERNANCE.md),
"The team panel").

### Year in review

When a calendar year ends while playing, one screen shows it
(`UI/Hud/YearInReviewPanel.cs`, issue #655): the residents and their change,
the year's income, spending and what is left (loans taken and repaid left
out) and the cash at its end, approval of the mayor now and a year ago, the
happiest and unhappiest district (the average satisfaction of the households
living in it; a district needs five households, the unhappiest needs two
districts), and the year's events from the chronicle (up to 20, the rest
counted). It is a frame in the Manage slot: it does not pause the game, and
its close button or Esc dismisses it. "Do not show this each year", or the
General setting "Year in review", switches it off; the Statistics window's
Population tab opens the last one again either way. The figures are in
`Core/Chronicle/YearReview.cs` (Unity-free), taken at the first look of the
new year and saved with the chronicle, so loading a save does not open it.
A record that began part way through a year (a new game, an older save)
says so.

| Grade | A | B | C | D | E |
| --- | --- | --- | --- | --- | --- |
| Population, change over the year | +5 % or more | +2 % | no loss | down to -3 % | less |
| Budget, what is left of the income | 10 % or more | in balance | down to -5 % | down to -15 % | less, or overdrawn |
| Approval at the year's end | 65 % or more | 55 % | 45 % | 35 % | less |

The year as a whole is the average of the grades there are, a half going to
the worse. The budget is not graded with unlimited money or when no month of
the year closed, nor approval without politics.

A scenario's objectives are graded too, once any is settled: the share met
of those met or missed by the year's end (A all, B from 75 %, C from 50 %, D
some, E none; those still open count for nothing), and they take part in the
year as a whole. Each grade has an arrow against the year before (up, down or
equal, with last year's grade on mouse-over) when that review is kept. The
chronicle keeps the last 50 reviews (a save from before has none of the past
ones), and the panel lists them as buttons, a year and its grade, to open each.

Not covered: objectives that were not reached by the year's end and have no
deadline are not told apart from those still open (the review cannot see the
scenario's list), and the arrows compare only the grades, not the figures.

### Since you last played

When the player opens a saved city (the load page, Continue, the console), a
short summary of its last session of play opens in the Manage slot
(`UI/Hud/SinceLastPlayedPanel.cs`, issue #804): the in-game dates it ran from
and to, residents and their change, the money in the bank and its change
(not with unlimited money), the mayor's approval (with politics) and the
chronicle's events of that stretch (the latest 8, earlier ones counted). It
does not pause the game; its close button or Esc dismisses it. "Do not show
this on loading", or the General setting "Summary on loading", switches it
off.

A session begins when a city opens and its figures are there. A save keeps
where the session began (`statistics.session`), or, when under an hour of
the city's time has passed since, the mark it was loaded with, so loading
and saving straight back keeps the summary (`Core/Chronicle/SessionRecap.cs`,
Unity-free, `SessionRecapTests`). Nothing is shown for a new city, a save
from before this was kept, a save of the city already on screen (quickload),
the before and after comparison's return (the same session goes on) or a
multiplayer session's save.

### Before and after

The Before and after tab (`UI/Hud/StatisticsWindow.Compare.cs`) borrows A/B
Street's comparison: what would the same day have been without my change?

1. **Mark the city as it is now.** `BeforeAfterSession.Mark` keeps the save
   chunks of the city (`WorldSaver.Capture`) in memory, and from then on every
   command the game applies (`CommandQueue.History`) as a `ReplayAction`: a
   private copy of the command, with every `Entity` it names (fields of type
   `Entity`, `Entity[]`, `List<Entity>`) written down as a `PersistentId`.
   An action that names something with no id (built after the mark) cannot be
   replayed; the tab counts them.
2. **Change the city**, and play on or not.
3. **Compare the day after the mark.** The city pauses and saves itself to
   memory. `DayReplay` (Commands) restores the mark into a second world made of
   the simulation systems only (`SimulationTickGroup` and below; scripts,
   politics and mods' Lua are left out, in both halves) and runs a game day of
   ticks, a slice per frame: first without the actions, then with each on the
   tick it was first applied on. Each half's measures (`BeforeAfter.Measure`:
   trips made, average trip time, trips given up, gridlocks, still moving at
   the end, trips started, tolls, change in money, residents and unemployment
   at the end) are compared with `BeforeAfter.Compare`, which marks each change
   better or worse by the measure's direction.
4. The replays share the game's static sessions (economy, markets, politics,
   the notification feed's contents...), which their loads and systems write,
   so the city is then **reopened from the memory save**, exactly as loading a
   save opens it (`GameFlow.ReopenCity`), and the tab shows the result. The
   mark and the kept actions survive the reopen; unsaved changes stay unsaved.
   While the replays run, the paused city's panels may show the replay's
   figures. The replays' notifications raise no toasts
   (`NotificationFeed.Silent`), and their commands never touch the game's queue
   or history (`CommandQueue.Isolate`).

Not in a multiplayer game (issue #545): the replays write the shared static
sessions while the lockstep world keeps ticking (a session's city cannot
pause for one player), so that machine's state would diverge, and reopening
the city leaves the session. In a session the tab says so and offers neither
Mark nor Compare; `BeforeAfterSession.Mark` and `Start` refuse too
(`BeforeAfterSession.Unavailable`).

The mark is not saved: it lasts until the game quits, another city opens or
the player forgets it. Not covered: trip time percentiles and per-trip
comparisons (the traffic totals only give the mean), comparing a span other
than one day, keeping several marks, a chart of the two halves over the day,
and running the replays without reopening the city, which needs the
simulation's static sessions moved into the world.

### Opening ceremonies

A big project (a big build, as in "Events marked on the charts") opens with a small ceremony (issue
#762): news on the timeline and the ticker ("Opening ceremony: Primary
school", with its place where it is known), and the celebration banner with
its sound and camera glance ([ACHIEVEMENTS.md](ACHIEVEMENTS.md),
"Celebration"; the same **Look at achievements** setting turns the glance
off). Service buildings and transport facilities open at once, within a
second of play. An airport, heliport or seaplane base opens when it takes its
first flights (issue #1703), and at once where it is built at once. Roads and tracks (the `roads` and `transport` tags) open
when the road works that started as they were paid for are done, and the
tunnels dug with them too (`ChronicleSystem.StillBuilding`, `RoadTunnel`'s
works), at a place on them; pulled down before
then, they get no ceremony. One that took a day or more is also marked in the
chronicle on the day it opens. The payments of one project at one moment get
one ceremony. Openings waiting are saved with the chronicle. As the
chronicle, it is this machine's municipality's only, and nothing in the
simulation reads it. The editor's free builds have none.

Builders say what they built and where (`ProjectSite`): service buildings,
transport facilities, utility facilities and lines (at the middle of the
line), airports, monorails (at the first station), funiculars and utility
galleries. A utility pipe or cable laid under a road is named by its kind.

Not covered: nothing gathers at the site.

## The status bar

The top bar (issue #471; `Hud.Layout.cs` builds it, `Hud.StatusBar.cs` holds its pieces) has three
clusters, left to right:

1. **City**: the menu, the city's name (click to rename), the player's role (click for the team) and the
   cheats badge.
2. **Vital figures**, each a door to its panel: **money** with its average change a day (a chevron, green
   up or red down, and a short figure; the treasury opens on a click), **people** with their change over
   the last month (click for the statistics, right-click or H for who lives here), **approval** of the mayor
   (politics), and **demand** for homes, shops, offices and industry as four thin bars (the zoning lens).
   The trends need a few days of play to show (`Core/Calendar/FigureTrend` for people, the treasury's
   saved days for money). In a game with neighbours' governments the bar follows the local player's own
   municipality (#442); the money trend is the home city's only. Short figures here, in the treasury and on
   the vehicle cards are `DisplayUnits.ShortMoney` (840k, 1.2M, 18.0bn, 1.2tn: issue #1697), and on the
   charts' axes `DisplayUnits.AxisNumber`; the step is chosen from the rounded number, so none reads 1000k.
   Chinese, Japanese and Korean count in ten thousands and hundreds of millions instead, once both of those
   texts are translated; Hindi, Bengali and the other languages that do so count in lakhs and crores after the
   thousands, once their three are (#1710), and their full figures are grouped 12,34,567 by the language's own
   culture. A balance of more than 13 characters (`DisplayUnits.MoneyToFit`), as in a currency with a large
   price scale, is short on the bar too, with the full figure first in its tooltip.
3. **Clock**: the date and time (a click opens the calendar, below), the **four speed
   buttons** (pause, normal, fast, fastest; the lit one is the pace; past 4x the lit button carries the
   figure, amber with "~" when the city cannot keep up), the run-until button, the **weather** (a click opens
   the forecast), the music mini player and the notifications bell.

Keys are unchanged: Space pauses, comma and full stop step the speed (`GameSpeed.Steps`), F6 the calendar
pace. In a multiplayer game the buttons are requests (`GameSpeed.RequestPace`, `SetGameSpeedCommand`); they
are greyed for a player whose office does not allow it. The command carries who asked (`Issuer`), kept as
`GameSpeed.SharedRequester` where it applies, so it is the same on every machine; the bar shows a small
person chip with that player's name while the game is paused, or when another player set the speed.

### Calendar

A click on the date opens it (`UI/Hud/CalendarPanel.cs`, panel `calendar`, issues #761, #773, #785):
a month as a grid, the region's rest days shaded and public holidays marked, with a picture for each city
event and for festive lights. Names are on mouse-over. A click on an event shows its
last crowd and money below, with a switch (whether the city holds it) and the squares and parks that
can hold it; both are greyed for a player whose office does not run the services. The pace keeps its
own button. Its controls are `calendar.previous`, `calendar.next`, `calendar.day.<n>`,
`calendar.event.<id>`, `calendar.on` and `calendar.place`.

### Weather forecast

`Core/Sky/WeatherForecast.cs` (Unity-free) runs a copy of the current weather forward hour by hour
(`WeatherModel.Advance`, forced weather and dry spells included) for the next 48 hours and ten days, and
adds an error that grows with the lead time: about 0.4 degrees at once and 0.45 more a day, with the chance
of rain pulled towards the month's normal as the days pass. The error is seeded from the world seed and the
hour forecast, not from when the forecast was made, so it is the same in multiplayer and after a reload and
a day's forecast moves smoothly towards what happens. The panel (`UI/Hud/WeatherForecastPanel.cs`, in the
Manage slot; Esc or a click outside closes it) is built again once an hour, or when forced weather changes
the hour: the weather now with what it feels like, wind, humidity, rain, cloud, visibility, sunrise and
sunset; the warnings out (the disasters' `WarningSession`) and the ones the forecast gives (heat, cold,
heavy rain, snow, storms, strong wind), then the 48 hours as a strip of pictograms with a rain bar each and
a chart of the temperature with its likely range; ten days with the high, low, their range, the chance of
rain or snow and the wind; and how the next ten days compare with the month's climate normals, and climate
change when it is on. Units follow `DisplayUnits`. Details are on mouse-over.

### Treasury

`UI/Economy/TreasuryView.cs` (a view of its own; `TreasuryPanel` puts it in the Manage slot, opened by a
click on the money, closed by a second click or Esc; the finances manager can mount the view as a tab): the
balance with its trend and a warning when it is heading for zero (days by the daily trend, else the month
the budget forecast gives), a balance chart for the last twelve months or thirty days, income and spending
for the last months as stacked bars by category (`Core/Economy/TreasuryCategories`), the balance at the end
of the month and of the year (`BudgetForecast`), the loan payments due, what was not collected, the
overdraft, and the biggest recent movements. With the unlimited-money cheat it shows spending only. The
economy keeps the balance at the start of each day for two years and the last 24 big movements
(`Core/Economy/TreasuryHistory`, saved with the economy from version 13; [SAVES.md](SAVES.md)).

### Concessions

`UI/Economy/ConcessionsView.cs`, the finances' Concessions tab (M13 decision 6): a row for each concession in
force, a whole utility network or one project (marked with a briefcase). Pictures first: the network, the
years left (red in the last year of a contract that lapses), what a network's concessionaire paid in rent
last month or what a project costs the city a month, and the months below the service standard. Names,
dates and sums are on mouse-over. Two buttons: **renew** (a network only: on, the contract is renewed at
the end for another term; off, it lapses and the city takes the service back; greyed with the reason when
the rules or a default forbid it) and **buy back** now, its price on the tooltip, greyed with the reason
when the city cannot pay. A picture before them says that the company's player asks for another term or will
not take one (issue #1412; the latter greys **renew**). Rows are named `concession.<layer>` and `concession.project.<id>` for scripted runs.

The company's side is in the politics panel's Companies tab, under the player's own utility company
(`UI/Politics/PoliticsHud.Utilities.cs`, issue #1412): a row for each network it runs (years left, customers
served, condition, three upkeep buttons, ask for another term, decline one), one for each project (the
town's fee against its upkeep and staff), and one for each network it may bid for (a gavel to bid or stop, then
its term and margin with minus and plus).

### Pausing

A **new game starts with time running** at 1× (`GameFlow` resets the pace). A
loaded save, a multiplayer game before it begins, and anything else that
stops time show the **"Paused" banner** under the top bar (issue #639): "Paused:
press Space to run", with what stopped the game when a notification did
("Paused (Tornado warning): press Space to run"). A click on it is Space. In a
multiplayer game, a player who may not set the shared pace sees it without the
key, and a click does nothing.

**Auto-pause** (issue #709): Settings, General, "Pause the game for" chooses
among disaster warnings, elections and bankruptcy warnings (all on at first;
kept in `settings.json`, never in a save). What posts the notification says
what it warns of (`NotificationFeed.Post(..., alert: AlertKind...)`):

| Rule | Notifications |
| --- | --- |
| Disaster warnings | A disaster's warning, and the strike itself when it had none: floods (river and coastal), orange and red storms, tornadoes, tsunamis, volcano alerts and the eruption, meteors, landslides, earthquakes (the early warning, or a damaging quake without one), drought from its warning level, an epidemic's report from abroad, a wildfire threatening or reaching the city, a dam failing or breaking, and warnings from the city's warning network |
| Elections | The campaign opening and the result of a municipal election |
| Bankruptcy warnings | Debt passing the legal limit, the first month overdrawn, and insolvency |

A new warning added to the game should be posted with its `AlertKind`.
`Simulation.AutoPause` listens to the timeline while a city is open;
`PauseChoices` and `PauseBanner` (`Core/Notifications/PauseRules.cs`) hold the
rules. It only sets the pace, never what a tick does. In a multiplayer game
only a player who may set the shared pace (`game.pace`) pauses it, for
everyone, from their own settings; the others' rules do nothing.

**Run to the next notification** (issue #710) is the button beside the speed
button, or `/`: the fastest speed until a notification of the chosen
importance or higher arrives (everything, notable, warnings, which is the
default, or critical), then pause, with the earlier speed ready to resume at.
A right-click on the button, or Settings, General, chooses the importance. It
is the "run until something needs me" of issue #635 (`Simulation.RunUntil`);
advisors the player muted do not stop it. An auto-pause during a run ends it
too.

### Pace and speed

**The calendar pace** (a day, a week or 30 days of calendar per hour of play at
1×) belongs to the game. A new game starts at **a month an hour** (issue #634),
the pace that fits growth: under the default ruleset's realistic times a
house, permit and works, takes under six hours of play at 1× and about twenty
minutes at 16×, against about a week of play at a day an hour at 1×; with the
new-game screen's fast construction it takes minutes. The player's last choice
is remembered, and saved games keep their own pace. A clock no game has set up
(content checks, tests) runs at a day an hour (`GameCalendar.ClockPace`). At
faster paces trips are sampled (one in 7 or 30, [PEOPLE.md](PEOPLE.md)
"Sampling and statistics"), so the streets look quieter than the figures.

**What a pace means** (issue #713) is said in play terms by
`Core/Calendar/PaceExplanation` (Unity-free, `PaceExplanationTests`): how long
a calendar day and 30 days take to play, how long a typical house takes at 1×
and 16× (two floors, 150 m², from the ruleset's `construction` and
`building_permits` at the game's construction speed), and what happens to
trips. It shows under the pace choice on the new-game screen, in the clock
button's tooltip (which also names F6 and the next pace), in the timeline
entry posted when the pace changes, and from the console's `pace`.

**Speed** steps are 1×, 2×, 4×, 8× and 16× (issue #635). A frame stops running
ticks once they have used 20 ms (`FrameTickBudget`, after the first tick,
#1031) and drops what is left over, so on a city whose ticks are slow any
speed, 1× included, runs slower than asked instead of stalling the picture. How
many ticks a frame runs never changes what they do. In a multiplayer game the
speed is the shared pace ([MULTIPLAYER.md](MULTIPLAYER.md), "Pace"); a machine
that cannot keep up catches up as it can and the others wait for it. For
running until a notification, see "Pausing". When the frame budget holds the
game back, the lit speed button shows the speed actually reached in amber
("~11×", or in tenths at 1×: "~0.7×") and its tooltip says why (#828; `Core/Calendar/SpeedMeter`, Unity-free,
`PaceExplanationTests`): the tick loop counts each frame's ticks against its
real time over the last 2 s, and the figure shows once it is under 90 % of
the speed asked for.

### Grouped notifications and snoozing

The timeline shows notices that say the same thing as **one alert** with a
count, "×12" (issue #679; `Core/Notifications/NotificationGroups.cs`,
Unity-free, `NotificationGroupsTests`). Whoever posts a notification does
nothing for it: the alert is worked out from its area, importance, advisor
and message, the English template when it was posted as a `LocalText`
(`MessageId`), else its title with every number left out ("12 buildings
without water" and "3 buildings without water" are one). A graver notice is
never grouped with a milder one. An alert takes the entries up to 30 days
before its newest, which speaks for it; the plus button lists the older ones
(up to 30), each with its own place to look at. The unread badge counts
alerts, not entries. A title that names a different thing each time, posted as
plain text, is not grouped: post it as a `LocalText`.

The clock button **snoozes an alert for a month** of the city's calendar
(`NotificationSnoozes`, saved with the timeline): it leaves the list and the
badge, makes no interface sound and does not end "run until the next
notification". Its notices are still recorded. A line at the foot of the
timeline shows the snoozed ones, where the bell ends a snooze early. A
snooze of a title posted as plain text is kept by its translated words, so a
change of language ends it. The auto-pause rules are the settings' own and
still pause for a snoozed warning.

A warning's notice can also order or lift its evacuation ("From the HUD" in
[design/SERVICES.md](design/SERVICES.md)).

Not covered: snoozing for another length of time, grouping the alert sounds the
city plays at the place itself, and a list of everything snoozed with when
each comes back.

### News ticker

One line of news at a time above the toolbar (issue #668;
`UI/Hud/NewsTickerStrip.cs`, the rules in `Core/Notifications/NewsTicker.cs`,
Unity-free, `NewsTickerTests`):

- **Real causes only**: every line is an entry of the notification timeline.
  A click goes to the place it is about, or opens the timeline when it has
  none; the tooltip is the entry's text.
- **What it reads**: entries of importance Notable or higher, and what
  residents say. Saved games, new months and refused orders stay on the
  timeline.
- **One at a time**, 10 seconds each; the most important waiting goes first,
  a critical one at once. Five wait at most; past that the least important
  is dropped.
- **Local in tone**: a lead-in names the city, in one of two voices for each
  area ("Overheard in ...", "... town hall", "Getting around ..."), and the
  district it happened in.
- **Mutable**: the eye on the ticker, or **Settings -> News ticker**, turns it
  off; muted advisors post nothing, and an alert snoozed on the timeline is
  not read out. The bell beside it mutes the area of the line on screen
  (finance, transport, politics...) on the ticker only, and drops its lines
  waiting; the area buttons under **Settings -> News ticker** turn each back
  on (`UserSettings.TickerMutedAreas`, `TickerRules.Wants`). The timeline
  still shows a muted area.

(#759, #789) The citizens' news (a family moving in, a new business, a
graduate, a rare surprise) comes as Citizens entries, so the ticker reads it.
**Settings -> Surprises and life events** stops those lines being posted on
this machine (`UserSettings.SurprisesAndLifeEvents`); see
[PEOPLE.md](PEOPLE.md) "News of the city's people".

Not covered: lines of its own beyond the
timeline's (reporters' stories, residents by name). The News manager (#476)
is separate.

## Toasts and advisor cards

What needs the player now appears top centre under the status bar (slot
`Toasts`), three at most; the rest wait in a queue and show as a "+N" chip
that opens the notifications. Everything stays in the notifications feed.
Code: `Core/Notifications/ToastQueue.cs` (Unity-free: the rule, the queue,
grouping, times), `UI/Hud/Toasts.cs` (the layer and `NoticeCards`),
`UI/Hud/Hud.Toasts.cs`.

- **What is a toast.** A warning or critical notice (`ToastRules`), unless
  the player's importance filter hides it, its advisor is muted or its alert
  is snoozed. News and "notable" things go straight to the feed. The sounds
  are unchanged, by importance. The same notice again only raises a count.
- **A card** is a picture first: the advisor's face, or the importance
  pictogram. The title is the one line of words; the rest is the tooltip.
  Buttons: Go to (the camera moves there), the fix buttons, close. The
  pointer on a card keeps it up.
- **Advisors.** The advisor id is the area in lower case: `finance`,
  `planning`, `transport`, `utilities`, `services`, `politics`, `environment`,
  `citizens`, `general`. The face is the picture `advisor:<id>` (lane C2,
  `PictureSources`); without one, the area's glyph. Fixes are
  `NoticeAction`s (open a manager panel by tool id) that a check gives in its
  `Advice.Fixes`, or `AdvisorFixes.For(checkId)` gives by default. Advisor
  entries in the feed show the same small face and fix buttons. Fixes are not
  saved: an old entry keeps "Go to" only. Mutes and co-op routing are
  unchanged.
- **For other code.** `Toasts.Show(Translations.T("Undone"))` shows a short
  message (false when there is no city HUD); `Toasts.Status(id, text)` keeps a
  line up while something is so (multiplayer connecting or waiting), and
  `Toasts.Status(id, null)` takes it down. Posting with
  `NotificationFeed.Post(..., actions: ...)` adds fix buttons.
- **The paused banner** stays under the status bar; the toasts sit below it.
- **Import progress** is a thin bar under the status bar; its tooltip says
  what it is doing.
- Toasts close by time or their button, not by Esc.

## The lens box

**The lens box and its palette** (issue #478, `UI/Hud/LensBox.cs`,
`LensTaxonomy.cs`). The lens box lives in the Lens slot (`Hud.LensBox.cs`).
It shows while a lens, a legend or a layer is on, or while the palette is
open; the Layers button opens and folds the palette (Esc folds it, through the
slot). Its header shows the active lens (swatch, icon and name, or "No
lens"). The palette, when open, holds the
map modes in named groups (land and planning, transport, environment, people
and services, utilities, risk, ground, other), each a tile of its colour ramp's
swatch over its icon; the name and the "To improve" line show on mouse-over.
A `HudOverlay` has a `Group` and a `Swatch` (colours low to high). A package
or plugin sets its own; left empty, `HudRegistry.Register` takes them from the
table in `LensTaxonomy` by the overlay's id (a map mode nobody names goes in
"Other" with a grey swatch; a new id for a map mode that ships with the game
adds a line to the table, and `LensTaxonomyTests` checks the table). Rendered
swatch art comes later (#468).

*Legends* (#479). The box takes in every map-mode legend: `Hud.TickLensBox`
moves any element with the class `os-legend` on the HUD layer into the box
(`LensBox.AdoptLegend`), so a legend's owner changes nothing; one put back on
the layer by a rebuild of the HUD is taken in again. A legend still
shows and hides itself with its map mode, so a lens's legend and a layer's (the
underground view) stack in the box, one under the other. The palette and the legend scroll
together under the header, so the tall legends (underground, groundwater,
resources) fit 1366 by 768. The Zoning lens has its key, each zone of the
ruleset in its map colour, above the demand.

The box steps left of what stands beside it at its height: the Manage rail
when it is tall, and a manager open in the Manage slot (#829).

*Favourites* (#478). Ctrl-click a palette tile to put its lens on F1 to F4, or
take it off; the keys choose the lens. They are kept in `UserSettings.LensFavourites`.

*Layers* (#480). One lens at a time, but three layers sit over any lens, as
toggles in the box: contour lines, the underground view and district names.
They are not map modes: the underground view is not in the palette.

*Contour lines* (#413, `TerrainContours`, the terrain shader). Drawn in the
terrain shader from each pixel's height: a minor line, and a thicker major one
every fifth. The interval follows the camera's height (`ContourIntervals`) or
the player's own (`UserSettings.ContourInterval`; `ContourOpacity` for the
strength). Ground under water is drawn in blue, as a bed: below sea level, and
under a lake, river or reservoir above it (the terrain mesh carries the water's
depth in its second UV channel).

The major lines carry their height above the sea (`ContourLabels`, places found
by `ContourLabelPlaces`): a few small labels spread over the screen, each on
its line, found again a few times a second while the camera moves. Under water
a label also gives the depth below the surface, in the info colour.

Settings, Interface tab, *Contour lines*: the spacing (Automatic, or 1 to 50 m),
the strength, and the heights on the lines (`ContourHeights`).

*The lens follows the tool* (#481, `LensFollow.cs`). `LensRules` is a table from
a tool's id, else its group, to the lens and layers it wants (storm drains and
sewers: their network and contours; zoning: demand; services: coverage;
terraforming and dams: contours). When such a tool comes into hand the lens
box turns them on, remembering the player's; putting the tool away brings those
back, unless the player chose another lens meanwhile. The land-use plan and
geology lenses only show the map; a brush is armed only by picking a row of
their legend.

*The wind lens* (#836, `WindOverlay.cs`, `WindView.cs`, `Core/Utilities/WindMap.cs`). A map mode in the
Utilities group: a derived number layer, `wind`, of the wind at a turbine's hub over land and sea
(one cell is `WindMap.CellMetres`), read through `WindFarms.HubSpeed`, so it shows what the turbines get
(height over the ground round it on land, a fifth more at sea). Sea too deep for the offshore model is
dark. The legend's first two rows pick the wind now or the year's typical wind (the climate's monthly means);
its note gives the wind under the cursor and, with a turbine chosen, what that model would give there
(typical and now), the wake it would stand in and what it would take from turbines downwind
(`WindMap.Assess`). `WindView` draws arrows for the direction, the wake behind each turbine, a ring
round each turbine for the spacing (three rotors), and a ring on turbines not yet cabled. The four wind farm
tools (`power.wind`, `power.wind.cable`, `power.wind.substation`, `power.wind.substation_mv`) turn the lens on
through `LensRules`. Protected areas are not marked: the game does not refuse turbines there.

*Minimap* (#482, `Minimap.cs`). North up: terrain, water and roads, with the
lens laid over when it is a layer on the ground (the utility and traffic lenses
are drawn as lines and are not on it), and the camera's view outlined. Click or
drag to move the camera.

### Map modes and their legends

The Opinion map mode (`OpinionOverlay`) tints the
ground from households' opinions and hosts its legend (a `MapLegend`) as a
`HudPanel` (see [POLITICS.md](POLITICS.md)). The map button on an open
proposal's card turns it to that proposal (`OpinionOverlay.ShowProposal`,
issue #757), with a bar per area under the legend.
The Accessibility and Walkability map modes (`AccessibilityOverlay`) tint the
ground from the accessibility number layers: jobs within 30 minutes by one
mode at a time (the legend's last row steps through on foot, by bike, by
public transport and by car), and the share of everyday needs within a
15-minute walk (see [LAYERS.md](design/LAYERS.md), "Accessibility and walkability").
The Accident blackspots map mode (`AccidentOverlay`, issue #683) marks where
road incidents happen (see [DISASTERS.md](design/DISASTERS.md), "Accident
blackspots").
The Traffic map mode (`TrafficHud`, drawn by `TrafficFlowView`) colours
road lanes by how fast their vehicles go against their free speed, with its
legend as a `HudPanel` too (see [TRAFFIC.md](design/TRAFFIC.md), "The traffic map mode").
The Mobile coverage in the streets map mode (`PhoneCoverageOverlay`, issue #578)
tints the ground along every street, footway, cycle track, tram track,
railway, monorail, cable car and ferry line by what a phone gets there at the busy hour, with a `MapLegend` of the
bands and a note of the generations (see [NETWORKS.md](design/NETWORKS.md),
"Telecommunications").
The demand indicator (`ZoningHud`) is a `MapLegend` titled Demand, shown
while a zoning tool is in hand or the zoning map is on: homes, shops,
offices, industry (and farms when one looked for land), each with its
demand and what is still wanted, and one line under them with the single
biggest reason (see [LAND.md](design/LAND.md), "Who builds: demand").
The Parking and Walk from car to door map modes (`ParkingOverlay`, issue
#732; [TRAFFIC.md](design/TRAFFIC.md), "Parking map modes") and the Rent and
affordability and Displacement map modes (`AffordabilityOverlay`, issue #754;
[LAND.md](design/LAND.md), "Rent and affordability map modes") are built on
`LayerLens` (`UI/Hud/LayerLens.cs`): a map mode that paints a derived number
layer from a view built on demand, with its `MapLegend`.

**Every legend ends with one line on how to improve what it shows** (issue
#685). The lines are data in `UI/Hud/LensHelp.cs`, one per lens id; a new map
mode adds its entry and passes the id (`new MapLegend(icon, name, close,
lens: "noise")`; a `LayerLens` passes its `Id`). A panel that is not a
`MapLegend` adds `MapLegend.HelpLine(id)` (the districts panel does), and a
legend's own controls go in with `AddBelow`, so the line stays last.
`LensHelpTests` fails for a `MapLegend` without a line, or a line no legend
shows. The overlay menu's buttons end their tooltip with the same line.
**Every map mode has a legend** (issue #479). Each legend lists the colours
its map mode draws, with a name of one to three words, read from the same
colour code the map uses: the utility networks and groundwater (their keys,
from `UtilityView.BucketColour` and `GroundwaterLayer.Colour`), resources,
territory, protected areas and underground (`MapModeLegend.Host` in
`UI/Hud/MapModeLegend.cs` hosts a legend as a panel while its map mode is
on). Two map modes have a colour per item, not per map mode: districts and
transit lines. Their panels list each item with its swatch, and their
lines are in `LensHelp.ListedInPanel`. `LensHelpTests.EveryMapModeHasALegend`
fails for a map mode with neither a legend nor a place in that list. Not
yet: a line that names the biggest cause where the camera looks, or a
button to the tool that helps.

## Pictures and glyphs

A **picture** is a rendered or shipped image of a tool, category, manager, lens, advisor or asset. A **glyph** is a small rendered pictogram tinted with the button's text colour, the fallback when no picture is ready. The order is always: a picture a package ships, else one the game renders, else the glyph.

### Thumbnails

`ThumbnailService` (`Presentation/Thumbnails/`, issue #466) gives any view a
picture of an asset, and later of roads, zones and categories, instead of a
pictogram. `Request(id, ready, size)` returns the picture now when it is
made, else a plain placeholder, and calls `ready` once the real one is made
(on the main thread, a frame or more later; `Cancel` drops it when the view
closes first). The textures belong to the service: never destroy them.
Pictures are made a few a frame, newest request first, from the asset's own
`picture`, the disk cache, or a render of its model (docs/ASSETS.md,
"Pictures"). Another kind of picture is an `IThumbnailSource` added with
`Register`; it may render meshes with `ThumbnailRenderer` (same camera and
light) and gives a content hash so its pictures are cached too.

```csharp
Texture2D now = ThumbnailService.Request(asset.FullId, picture => tile.style.backgroundImage = new StyleBackground(picture));
tile.style.backgroundImage = new StyleBackground(now);
```

### Pictures of tools, categories, managers, lenses and advisors

Beside assets, the service answers these ids (`Core/Pictures/PictureIds.cs`
builds them; a menu asks with `PictureSources.Ask(id, ready, out picture)`):

| Id | What it is | Made from |
|---|---|---|
| `tool:road.preset.<preset id>`, `tool:track.preset.<preset id>` | a road or track preset | a short piece of that road or track, rendered from its lanes and surfaces |
| `tool:road.straight`, `tool:road.curved` | the road tools | a street, straight or bending |
| `tool:track.straight`, `tool:track.curved` | the track tools | tram track, straight or bending |
| `tool:zoning.zone.<zone id>` | a zone to paint | a patch in the zone's map colour with a few blocks |
| `tool:transport.airport.preset.<preset id>`, `tool:transport.heli.port.<preset id>`, `tool:transport.sea.preset.<preset id>` | a ready-made airport, heliport or seaplane base | its own layout seen from above (`AirportPresetPicture`), so a mod's preset has one too |
| `dock:<category>`, `dock:<category>/<tab>`, `dock:<category>/<tab>/<section>` | the dock | shipped picture only |
| `manager:<panel id>` | a manager's panel | shipped picture only |
| `lens:<overlay id>` | a map mode | shipped picture, else a small map painted with the lens's colour ramp |
| `advisor:<area>` | an advisor (the notification area, lower case) | shipped picture only |

`DockCatalog.PictureKey` (`dock/transport/rail`) and a bare key in a dock
file's `picture` are read as `dock:` ids too. Any other tool id has no
picture of its own: ask with `PictureIds.Tool(id)` anyway and it answers
`UseIcon`.

The order is always: a picture a package ships, else one the game renders,
else the glyph. `PictureSources.Ask` returns `Ready` (show the
picture), `Pending` (show the icon; the callback comes when it is ready) or
`UseIcon` (nothing can be made: keep the icon).

A package ships a picture as `pictures/<kind>/<key>.png` (or `.jpg`), where
the kind is `tool`, `dock`, `manager`, `lens` or `advisor` and a slash in the
key is a folder: `pictures/dock/transport/rail.png`,
`pictures/lens/traffic.png`. The rules are an asset picture's: square, 64 to
512 pixels a side, at most 256 KB, best on a transparent background. A later
package in the load order replaces an earlier one's, so a mod can restyle
the dock. A picture that breaks the rules is skipped, as if it were not
shipped. The game's own are in `core.pictures`: every category, tab and
section of the dock, the managers, the advisors and three lenses.

### Glyphs

`Icon` is the one place an icon is drawn, and every icon is a rendered glyph
(issue #469): a small flat drawing with a dark rim, shipped as a picture
(`pictures/glyph/<name>.png`, with 16- and 24-pixel drawings beside it) and
drawn at the size nearest its space, 16, 24 or 32 pixels, pixel for pixel.
It is tinted with the element's text colour, so it follows hover, on and
disabled states and the theme as the text does; the status glyphs (warning,
critical, info, done, refused) keep their own colours. A tool or a dock
entry names an `IconKind` or a glyph's name (`HudTool.LucideIcon`, `Picture`,
`Icon`); content names glyphs too (`trees`, `train-front`). A kind looks for
a glyph of its own key (`thumbs-up`), then its name in `Icon.Glyphs`; a few
names are other names of one glyph (`trash-2` is `remove`); a kind's word
used as a name (`transport`) is that kind's glyph; an unknown name shows a
package. `GlyphPictures.Has(name)` says whether a name has one, for code
that picks a fallback. Pictograms are 20 px by default (`.os-icon`;
`os-icon-sm`, `-md` and `-lg` change the size, and `os-lead-sm`, `os-lead`
and `os-lead-lg` the gap after it). Never size one in its constructor, or
the stylesheet's rules for icons in buttons and panels stop applying.

The glyphs are drawn in `Tools/assets/glyph_shapes.py` and rendered with the
dock's, managers', advisors' and lenses' pictures by
`Tools/assets/render_pictures.py` into `core.pictures`; add an icon by adding
a function there, rendering, and naming it (docs/ASSETS.md, "Glyphs").

## Colours

No UI code or stylesheet writes a colour of its own.

- **Sheets:** a sheet uses a token, `var(--os-...)` (see "Styling" for the
  list). The tokens live in `Common.uss`, including `--os-chart-1` to `-8`,
  with a block per palette.
- **C#:** code gets its colours from `UI/Common/UiColours.cs`:
  - `Tone(UiTone)` for a meaning;
  - `Ramp` and `Series` for lenses and charts (on top of
    `ColourPalettes.Ramp(t)` and `ColourPalettes.Series(i)`, described
    below);
  - `FromRgb` for data, such as a line's colour.
- **Lens ramps:** a lens ramp that means good or bad is marked
  `NumberRamp.Meaning` (`BadHigh` or `GoodHigh`), and its legend and swatch
  follow the palette. A ramp that only tells values apart keeps its colours.
- **The test:** `UiColourRulesTests` fails on a new literal colour in UI code
  or any sheet, outside a short allow list (menu scenery, the relief preview,
  the QR code). It also checks that the sheet tokens and `ColourPalettes`
  agree for every palette.
- **The 3D views** (issue #907): a colour in `Presentation/` that means
  something (a tool's preview where it can or cannot build, a snap or hover
  mark, good, warning or bad on a map mode, the traffic levels) is a
  `ViewTone`. Code gets it from `Presentation/Rendering/ViewColours.cs`:
  `ViewColours.Unlit(tone)` or `Lit(tone)` for a material, `Of(tone)` for a
  legend swatch. `ColourPalettes.View(tone)` gives the colour: the Normal
  palette keeps the colours the views always had; the others use the HUD's
  tones (a refused build is the price tag's red) and the lens ramp for
  traffic. The materials change colour when the palette changes
  (`ColourPalettes.Changed`), so a tool does not have to make them again.
  Colours that are art (sky, water, roads, crops, buildings) or data (a
  line's own colour) stay as they are. `UiColourRulesTests` lists them by
  file and by the exact line, so a new literal colour fails the test, even
  in a file on the list.

### Palettes and text size

The palette and the text size are classes on every document root, put there by
`Ui.ApplyAppearance` (called from `UserSettings.Apply`, and for each document
as it is made), so a change shows at once with nothing rebuilt:

| Choice | Class | What changes |
| --- | --- | --- |
| Deuteranopia, Protanopia | `os-pal-deuteranopia`, `os-pal-protanopia` | the tokens that carry a meaning (`--os-on`, `--os-warn`, `--os-danger`, `--os-info`) move to colours that stay apart |
| Tritanopia | `os-pal-tritanopia` | the same, for blue-yellow |
| High contrast | `os-pal-contrast` | black ground, white text and lines, brighter accents; button hover and pressed shades follow |
| Large, Larger | `os-text-large`, `os-text-larger` | the text size tokens `--os-size-*` grow (about 15 % or 30 %) |

The rules are the palettes block under `:root` in `Common.uss`. A rule in any
sheet that uses `var(--os-...)` follows the palette for free; one with a literal
colour does not.

**Text sizes** (#1997) are eight tokens in `Common.uss`: `--os-size-tiny` 13,
`-small` 14, `-body` 15, `-heading` 17, `-title` 20, `-figure` 24, `-display`
30 and `-hero` 64 px, redefined for Large and Larger. Every sheet uses them: a
test (`UiTextSizeTests`) refuses a plain `font-size`, and 13 px is the
smallest. Red words use `--os-danger-text`, set in each palette to read at
4.5:1 or better on `--os-panel` and `--os-panel-2`; bars, icons and grounds
keep `--os-danger`.

**At least 9 real pixels** (`Core/Setup/TextFit.cs`). In a small window the
text size is raised first, never below the one chosen; if Larger is still too
small, the whole interface is drawn bigger, up to 200 %. The saved settings do
not change. It is off in batch runs without a window. Colours drawn in C# (map lenses, charts) ask
`Core/Setup/ColourPalettes.cs`: `ColourPalettes.Ramp(t)` for a number from low
to high and `ColourPalettes.Series(i)` for the i-th line of a chart, both in the
palette in force (`ColourPalettes.Current`, set by `UserSettings.Apply`). The
colour-blind ramps climb in lightness as well as changing hue, and the chart
series are the Okabe and Ito set (`ColourPaletteTests`). Many hard-coded colours remain in
lens and chart code and in the sheets: new code uses the two calls and the
tokens.

## Keys

One table, `Core/Keys/KeyMap.cs`, lists every action the keyboard does and its
default key (issue #485). Code asks for an action by id (`KeyIds`) through
`KeyInput.Pressed` (`Presentation/Tools/KeyInput.cs`); `KeyBindings.Current`
says which key that is for this player (issue #486, saved in
`UserSettings.KeyOverrides`). The table, `KeyChord` and the bindings are
Unity-free and tested (`KeyMapTests`).

**The rule.** Every action has a context. Two actions that can be listening at
once never share a key; the test `NoTwoActionsShareAKeyInTheSameContext` fails
when they do. The contexts are *Everywhere* (the clock, the panels, the
camera, the lenses), *The dock*, *Any tool in hand* and one for each tool
(road, terrain, pipes and cables, transport, service buildings, props, dams,
parallel strands) and photo mode. Two different tools may use the same letter
for different jobs (O is the road tool's roundabout and a service building's
"face the road"); a tool's letter never takes one of the Everywhere keys.
Modifiers are part of the key: Shift+U is not U. R, [ and ] and Shift+F12 let
Shift through, because Shift changes what they do (the other way, a bigger
step) rather than which key they are.

**One meaning per key.**

| Key | Does | Context |
| --- | --- | --- |
| R (Shift: the other way) | Turn what is being placed | Any tool |
| [ and ] (Shift: a bigger step) | Less or more of the tool's main value: brush size, the road's end height, a dam's crest, a line's buses, a prop row's spacing, a strand's offset | Any tool |
| Enter | Finish and build | Any tool |
| Tab, Shift+Tab | The next or previous tab of the open dock category | The dock (the parallel tool takes Tab for its strands) |
| Shift+1 to Shift+7 | Open a dock category | The dock |
| 1 2 3, 4 to 8, 9 and 0 | The road tool's modes, the terrain tool's operations, overhead lines and mains | Those tools |
| F1 to F4 | The favourite lenses | Everywhere |
| Ctrl+F3 | The debug overlay (F3 is a lens, so this one moved) | Everywhere |
| U, K, I | Underground view, deeper, shallower | Everywhere |
| Shift+I | Hide the water, to see the beds (#1267) | Everywhere |
| Shift+U | The road tool's upgrade (U is the underground view) | Road tools |
| Shift+B, Shift+T, Shift+P, Shift+Y | A road's bridge type, a dam's type, design flood and gates (B, T, P are panels and tools) | Road tools, dams |
| Q E, Page Up Page Down, - = | The camera's turn, tilt and zoom: no tool uses them (the air tour turns with R, a dam's crest steps with [ and ]) | Everywhere |
| Backspace | Reverse a parallel strand (R turns) | Parallel strands |
| Shift+H | Hide the photo panel (H is the people panel) | Photo mode |

Not read through the key map, so listed but greyed in Settings: the
camera's move, turn, tilt and zoom keys (the camera reads them as input
actions), the console's Ctrl+Shift+C, the pick-from-the-world key, the camera
bookmarks (Ctrl and Alt with a digit), Esc (the ladder, never rebindable) and
the main menu's keys. Shift and Alt held while drawing (see "The card by the cursor") are modifiers, not
actions. Keys shown on tiles and option cards: the dock's category buttons and
the hints show the key in force; the other tool tiles still carry the key
written when they were registered (`HudTool.Key`), which a rebind does not
change.

Adding a key: add the id to `KeyIds`, one line to `KeyMap.Build` with its
context and default, and read it with `KeyInput.Pressed(KeyIds.X, keyboard)`;
`KeyMapTests` then keeps it clear of the others, and the Keys tab lists it.

### Pick from the world, and measuring

**Pick from the world** (#694, `Presentation/Tools/PickTool.cs`, the choice
between candidates in `PickChoice.cs`): the key left of 1 (`Key.Backquote`,
by position; the card by the cursor shows what the player's layout prints on it) takes up
the tool and options for what is under the cursor, as listed in
[COMMANDS.md](COMMANDS.md). It sends no commands. Locks and co-op roles
work as for the toolbar: the HUD puts a locked tool down again. The HUD adds
a line naming the key under what to do with the road, zoning, props, public
service, utility, transport and dam tools. Parking, stops, depots and
stations, dams, balloon fields and airship masts, and underground malls (while the
underground view shows) are picked too (#828), and so are ferries, cable cars
and ski runs (by a pier, station, tower or stretch of the way). Not covered: transit
lines, walls, canals and the other tools of their own;
a road's retaining walls, dig method, tunnel bores and end height are left
as the road tool had them; a prop's row spacing is not read back.

**Journey planner** (#717, `Presentation/Tools/JourneyPlannerTool.cs`, card
`UI/Hud/JourneyPlannerCard.cs`): click where a trip starts and where it ends
to see how residents would go ([TRANSIT.md](TRANSIT.md), "Journey planner").
Right click takes the last point back; so does Esc, which then puts the tool
down. For scripts its rows are named `journey.row.walk`, `journey.row.car` and
so on, and the traveller's buttons `journey.car` and `journey.bike`.

**Line wizard** (#715) and **suggested lines** (#716), in the line tool
(`Presentation/Transport/TransportTool.Wizard.cs` and `.Suggestions.cs`, card
`UI/Hud/LineWizardCard.cs`; [TRANSIT.md](TRANSIT.md), "The line wizard"). The
row above the kinds of line chooses how a line is drawn: for scripts
`transport.bus.line.mode.wizard`, `.stops` (a script that clicks each stop
needs it, as the wizard comes first) and `.suggest`. The card's figures are
named `line-wizard.stops`, `.length`, `.round`, `.vehicles`, `.price`,
`.riders` and `.depot`, its button `line-wizard.build`, and the numbers on the
map `line-suggestion.1` and so on. Right click and Esc go back a step.

**Measure** (#705, `Presentation/Tools/MeasureTool.cs`, maths in
`MeasureMath.cs`): a ruler button in the planning group of the toolbar.
Click point after point; the card by the cursor gives, with the point under the cursor,
the distance on the map and along the ground, the height difference from the
first point to the last, the slope, the straight line through the air, the
climbing and falling on the way and the range of heights, and from three
points the area inside the outline and the outline's length (none when it
crosses itself). All in the player's units (`DisplayUnits`; small areas by
`SurveyArea`). Heights are the ground's, the bed under water, sampled every
4 m. It changes nothing and needs no permission; while it is on, clicks do
not inspect and Esc is its own. Not covered: snapping to roads or buildings,
measuring on a bridge's deck or in a tunnel, figures drawn beside the lines
on the map, and keeping a measurement.



## Undo

Ctrl+Z takes back the last thing the player built (issue #484), for a
minute of real time after building it, and gives back all it cost. After
the minute the build is permanent: removing it is an ordinary demolition,
at what demolition costs (the road rules' `refund_days` and demolition
price, which undo does not read). The minute keeps running while the game
is paused: a minute is a minute. What undo covers:

- roads, streets and tracks drawn with the road tool, and street grids: the
  segments built then go, however short the pieces later crossings cut them
  into, and what was paid for them comes back; earthworks are not given back
  and the ground stays as graded. An older road it split is one segment again
  (#1604, `RoadNetworkEditor.JoinAgain`), unless something needs the junction
  or tells its two sides apart by then: another road, a junction setting, a
  utility point, a platform, loading place or drawn street stop on either
  side, a bridge, a tunnel, retaining walls, a modal filter, or another
  cross-section, street, height or lorry rule. Then a plain joint stays;
- zoning painted or laid over an area: the cells go back to what they were,
  except those zoned again since;
- props and trees placed by hand;
- a move of something placed by hand (#1688, `MoveUndo`): it goes back to where
  it stood and heading, if nothing was built or dug there since, and what moving
  pipes and cables cost comes back. Ground the move levelled stays level, and a
  real landmark moved from its own place on a real map is not put back;
- a public service building, with the city's share of its price;
- a utility line (a power line, cable or main), with the poles and joints
  only it held, and a utility building (a plant, substation, pump or
  connection), with what the city paid for each (nothing when the state or
  a concessionaire paid). A utility building stays while a line drawn since
  joins it: undo or remove the line first. A line that follows a road (#696)
  goes as a whole, as does a parallel build of nothing but lines;
- a stop, depot or car park, with its price. It stays while a line opened
  since runs from it or stops at it: remove the line first;
- a cargo part of an airport (a shed, a room's floor, truck docks, a lorry yard,
  a freighter stand; #1421), with its price; levelled ground stays level. A cargo
  building stays while something added since is in or at it;
- a transit line, with the stops the line wizard built with it and their price
  (#715). A stop another line calls at since stays. The vehicles bought stay
  in the fleet, idle. A line that politics approved is not undone.

What the game itself places as a new game opens is not the player's to undo:
the real landmarks, the outside road, an imported city (#1661). Those
commands are issued by the rules (`CommandQueue.EnqueueFromRules`), and undo
keeps only the player's own. A landmark is removed as any other is.

Each utility line and building, stop, depot and car park keeps the day it
was built and what the city paid (`NetworkBuilt`, saved with them; issue
#902), as roads keep theirs. Those in a game saved before that keep no
record, and cannot be undone.

What it does not cover, and why:

- demolitions and bulldozing: what came down (and the people who moved out)
  cannot be put back. The exception is the props and trees of an area bulldoze
  (#828): Ctrl+Z puts them back for a minute (see [ROADS.md](ROADS.md),
  "Clearing an area");
- roundabouts: building one cuts back the roads that meet it, which removing
  the ring does not mend;
- road upgrades, junction choices, lanes, the parallel tool (but for lines alone), terraforming
  and anything politics decides: nothing is paid back for them, or
  there is no single thing to take back. The changes made from a network
  piece's card are the exception (#435): another type or voltage for a
  line, a railway's electrification, noise walls and lines under a road
  (see "Inspecting and editing network pieces");
- the land-use plan and the geology brush keep their own undo: while either
  is shown, Ctrl+Z is theirs.

`BuildUndo` (Commands) keeps the stack: it follows `ApplyCommandsSystem.Applied`
and, for this machine's player's own builds, keeps the `UndoBuildCommand`
that takes each back (at most 32, newest on top) with the real time it was
built (`UndoHistory.WindowSeconds`, 60). Undo entries kept in files of
their own are registered in `BuildUndo`'s makers (`s_Makers`), each giving
the entry for a command of its own: `NetworkEditUndo` for the network piece
edits, whose inverse is `UndoNetworkEditCommand`. The minute is checked on the
player's own machine, before the command is sent; the HUD calls
`BuildUndo.Tick()` each frame, which drops builds past their minute. Undo
sends the command like any other, so a multiplayer game undoes it everywhere
(see [MULTIPLAYER.md](MULTIPLAYER.md), "Undo"). With nothing to undo the
pointer says so. The stack is not saved: a load or a new game empties it.
There is no redo.

The undo button (the dock's) reads `BuildUndo.CanUndo`, `BuildUndo.Icon()`
(the pictogram of what it would undo: road, grid, zoning, props, building,
utility line, utility building, stop, transit line)
and `BuildUndo.Tooltip()` ("Undo the road: 12,000 back (Ctrl+Z, 0:42)", in
the player's currency, with the time left), calls `BuildUndo.Undo()`, and
listens to `BuildUndo.Changed`, raised when a build is added, undone or
drops off past its minute, so the button can go. The stack itself is plain
data (`Core/Undo/UndoHistory.cs`, tested in `UndoHistoryTests`); the
command in `UndoBuildCommandTests`. Kinds beyond the command's own are
registered in `UndoKinds` (`Commands/UndoKinds.cs`): each is an `IUndoKind`
that makes its undo from the build command and carries it out, with an
`UndoKind` and its words in `UndoText`. The utility and transport kinds
are in `Commands/UndoNetworkBuilds.cs` (tested in `UndoNetworkBuildTests`;
the record's rules in `BuildRecordsTests`). The area bulldoze keeps entries
of its own with `BuildUndo.Keep` (`AreaClearUndo`, kinds 13 to 16 and 36: props and
trees, stops, walls, canals, parts of freight terminals; see [ROADS.md](ROADS.md), "Clearing an area").
Replacing in an area (#692) is taken back in one go: its roads as a network
piece edit, its trees, props and woodland by `AreaReplaceUndo` (kind 25; see
ROADS.md, "Replacing in an area").

## Map pins

A note on the map (#806), for co-players or for yourself. The Planning group's
"Map pins" tool opens a panel: write the words (at most 120 characters), pick
one of six colours, choose whether every player sees the pin (the eye; off, only
you do), then click the map. Esc stops. A pin is a coloured post with a disc at
its foot, kept a readable size from any distance; its words show only while
the pointer is on it, in a small label. The panel lists the pins you see, each
with Go to and, for your own, Take down. One player may have 64 pins, the map
256.

A pin is put up and taken down by commands (`PlaceMapPinCommand`,
`RemoveMapPinCommand`), so every machine of a game holds the same ones: they are
saved in `core.pins` ("SAVES.md"), reach a joiner with the city and are part of
the desync check. A pin that is not shared is drawn only for its owner, but the
other machines hold it too: it hides, it does not protect. Only a pin's owner
takes it down. The words are text another player wrote: they are cleaned
(line breaks and direction overrides go) and shown as plain text everywhere
(`Ui.Raw`, "Text others wrote"). Code: `Core/Pins/MapPins.cs`,
`Commands/MapPinCommands.cs`, `Presentation/Tools/MapPinTool.cs`,
`UI/Hud/MapPinsHud.cs`. Tests: `MapPinTests` (the book, saving, hostile saves),
`MapPinCommandTests`.

## Reference image

A plan or an old map laid on the ground to trace (#700). The "Reference image" tool
is in the Land-use plan tab of Zones and plan; its panel shows a thumbnail of each picture
(at most four, the file's name on mouse-over) and adds one from
`<persistent data>/ReferenceImages` (the plus lists the folder's PNG and JPEG
files, the folder button opens it) or from a file path copied to the clipboard.
A new picture lies in the middle of the view. While the tool is in hand, drag a
picture to move it. For the picked one the panel has sliders for opacity and
turn, its width in metres, show or hide, lock (it cannot be dragged), remove,
and **match to real size**: click two points on the picture, type how far apart
they really are, and it grows or shrinks about the first. Ctrl+F7 hides or
shows them all, and the console has `reference`.

The terrain draws the pictures on its own ground and water, so they follow every
slope, and roads, buildings and all else on the ground cover them. Streams and
ponds show over a picture, and the underground view's cut-away hides it.
They are kept inside the save (`planning.reference`, [SAVES.md](SAVES.md)), so
a save opens with them on any computer; each picture makes the save that much
larger. They are each computer's own: changes are not commands, co-players do
not see them (a player who joins starts with the host's), and they need no
office. Code: `Core/Planning`, `Presentation/Tools/ReferenceImageTool.cs`,
`UI/Hud/ReferenceImageHud.cs`, `UI/Console/ReferenceConsoleCommands.cs`,
`Resources/Shaders/ReferenceImage.shader`. Tests: `ReferenceImageTests`.

## Markers over the city

`UI/Markers/CityMarkers.cs` draws three things over the city in a HUD layer
that takes no clicks (photo mode and screenshots hide it with the interface;
the underground views hide it too). Markers over the city, in the City group,
opens a window that turns each of them off, and each kind of problem icon on
its own; the choices are this machine's (`UserSettings`), not the city's.

- **Problem icons** (issue #662) over finished buildings: abandoned, no road
  access, no power, water problems, sewage problems, not enough workers, too
  few customers, high crime. A building shows the icon of its most urgent shown
  problem, with "+2" for further ones; red where the inspect panel's line is
  bad, amber where it is a warning. An abandoned building shows only that. The
  rules are `ProblemFacts` (Unity-free, `CityMarkersTests`), which the city
  problems list uses too. A utility is in trouble when the inspect panel's
  line about it is a warning or bad (so low, high or short water counts); not
  connected counts only once the building is "never connected" by the game's
  rule (`UtilityHookup.Missing`: a network the city has, 12 hours after
  finishing) or after the network had reached it. Workers under half the jobs the firm
  wants, a week or more after it was founded; for a shop, last month's sales
  under `Firm.WeakSalesCents`, and for a service no takings last month, once it
  has traded 62 days; the crime index from the High level (30). No road access
  is worked out by the interface only: no street's edge within 30 m of the
  middle of the plot's front or of the building (`RoadReachGrid`; rail and
  tram track of their own and tunnels do not count).
- **Sites and road works** (issue #670): a bar and the days left over every
  building site (waiting for its permit, it is empty), demolition, road works
  (`RoadWorks`) and tunnel being dug (`SiteProgress`). Works on several
  segments close together share one bar on screen.
- **The hover card** (issue #663, `HoverCard`): with the pointer and camera
  still for a quarter of a second where a click would inspect, a short card on
  the building or road under it. A building: its zone, use and storeys, homes
  and jobs, then its site's stage and days left or its most urgent problem, in
  the inspect panel's words (and how many more). A road: its name, class,
  speed limit and length, then its works, a tunnel being dug or closed by a
  fire, or a worn surface. A vehicle in front gets no card.

The cost does not grow with the screen: 200 buildings are looked at a frame,
in rounds at least a second apart; five times a second `MarkerSelector` picks
what is drawn (on screen, within 1.2 km for icons and 2 km for bars, nearest
first, none on top of another, at most 150 icons and 40 bars); only those,
from pools, move each frame. The streets grid is rebuilt only when the road
network changes. The hover card searches the city once each time the pointer
comes to rest.

An icon is not drawn when the ground rises between the camera and it
(`TerrainOcclusion`: the line of sight is sampled every 24 m, leaving out the
last 20 m so the hill a building stands on does not hide it). With the camera
higher than 350 m over the ground, icons are seen from 3.5 km and those within
70 screen units of each other become one warning with the number of buildings
(`MarkerClusters`), red when any of them has an urgent problem; a lone icon
stays itself.

Not covered: icons hidden behind taller buildings (only hills hide them), and
bars over works other than building, demolition, road and tunnel works.

### Street names on the map

`UI/Hud/StreetLabels.cs` (issue #627) writes each street's name along it,
once per 400 m of street (a shorter street once, at its middle), turned to
the road's way where it stands and never upside down. Only at close zoom:
the 40 nearest on screen within 700 m of the camera. The window of markers
over the city has the switch that hides them ("Street names along the
streets", `UserSettings.ShowStreetNames`, on by default). Where the names go
is worked out again when the roads change; the names are read each frame.

A building's card is headed with its address (issue #627,
`UI/Inspect/Addresses.cs`) when it fronts a named street within 40 m: the
street and the house number ("Rua Direita 12"; translators set the order),
with its zone, use and storeys under it; the trail of the selected card
shows the address too. A notice with a place by a named street
(`Timeline`) shows that place's address under its title
(`Addresses.Near`).

### Zoning shapes

Picking a zone (or remove zoning) opens the shape button's submenu (issue
#687): **brush** (the round one, `[` `]` its size), **rectangle**, **along
a road** and **block fill**. The shape stays chosen as zones change, and all
four zone and remove.

- **Rectangle:** drag with the left button, along the map's axes, at most
  1 km a side. Esc or right click gives up a drag.
- **Along a road:** click a road, or the ground within the depth beside it.
  Beside it, that side is zoned from the road out to the depth; on the
  carriageway, both sides. The depth is 40 m, 16 to 80 m in 8 m steps (`[`
  `]` or the submenu). One stretch between junctions at a time; holding the
  button zones each stretch the pointer passes.
- **Block fill:** click inside land closed in by roads, or roads and water;
  the whole block is zoned, its road edges too, as the brush does. Land that
  runs to the map's edge or holds more than 10 000 cells (0.64 km²) is no
  block, and the hint says so. Footpaths close a block as roads do;
  railways and tram track of their own do not.

Strip and fill outline the cells a click would change. All three are one
`ZoneAreaCommand` (`planning.zone`): which cells it takes is worked out
from the roads and water when it applies (`ZoneAreas`, over the Unity-free
`ZoneSelection`, `ZoneSelectionTests`), and each cell then follows the
brush's rules (land-use plan, protected areas, the city's boundary).

Not covered: a rectangle turned to the street's angle, a strip along a whole
street at once, filling a block drawn over several zones' rules cell by
cell with a report of what was left out, undo, and a console command.

## The tutorial card and goals

### Tutorial card

One card, bottom left in `HudSlot.Tutorial`, shows whichever of these the
game has, never two at once: a **tutorial** step, else the **scenario's
objectives**, else the sandbox's **next goals**.

- The tutorial (`TutorialHud`, [TUTORIALS.md](TUTORIALS.md)) is a
  `PanelFrame`: graduate-cap picture, the step's title, a dot for each step
  (filled when done, ringed for this one; "3 of 15" on mouse-over), the text,
  then End, Restart, the hint bulb, Skip and Next as pictures with their words
  on mouse-over. Restart asks first. A step with `camera_keys` shows the
  camera's keys and mouse moves as pictures. The frame's cross does not end the
  tutorial: it folds the card to a button in the same corner
  (`tutorial.folded`) that brings it back. Names for scripts: `tutorial.close`,
  `.resume`, `.end`, `.restart`, `.restart.yes`, `.restart.no`, `.skip`,
  `.next`, `.hint`.
- A step may have its own pictogram (`icon`), and a **hint**: a bulb
  between Restart and Skip, shown only on steps that have one. The hint
  appears under the text when the bulb is pressed, never by itself, and
  goes away with the next step (#642).
- A step that names a **place** puts a pointer on the map
  (`TutorialPointer`, a HUD panel `tutorial.pointer` under the panels, so
  photo mode hides it): a gold ring on the ground with an arrow bobbing over
  it (still with reduced motion), or, while the place is off screen, an
  arrow in a disc at the screen's edge pointing its way. A click on either
  flies the camera there ("Show me" on mouse-over).
- The step's lit controls (`.os-highlight`, from `HudRegistry.Highlight`)
  are found by their ids, so they follow the dock and the rail. Every 0.25
  s the card looks whether a lit element lies under it and, if so, moves to
  the top left (`.os-tutorial-up`) for that step, so it never covers the
  tools the step asks for.
- A scenario's objectives (`NextGoalsHud`, model `ObjectiveCard`,
  Unity-free, `ObjectiveCardTests`) show when no tutorial runs: a trophy and
  "met / required", then up to five objectives, open ones first (required,
  then optional, by deadline), then met (a tick, dimmed), then missed (a
  cross, red). A clock marks one with a deadline; its date and the days left,
  and "Optional", are on mouse-over. The card's cross hides them until the
  city is opened again; the notifications keep them. Reads the rules state
  every five seconds; changes nothing, saves nothing. Not covered: a progress
  bar for each objective (a condition does not report how far it is).

### Pointing at controls

A tutorial step can light up any tool, submenu option or panel by its id
(`HudRegistry.Highlight`, gold outline `.os-highlight`; the overlay and speed
buttons answer to `overlays` and `speed`), so new buttons can be pointed at
without code; see [TUTORIALS.md](TUTORIALS.md).

### Next-goal card

In a sandbox (not in a scenario or the scenario editor, nor while a tutorial
is running, folded or not, or its finished card is open; it comes back when the
tutorial ends or that card is closed, also after a load), a small card in the bottom left (`NextGoalsHud`) offers **up to three
soft suggestions** from the city's state. Nothing requires or rewards them.
Each has a cross ("not this one": not offered again while the city is open),
those with a tool have a button that picks it (`goals.tool.<idea id>`),
those about a place have a button that moves the camera there, the card's
own cross hides it until the city is opened again, and **Settings →
Next-goal card** turns it off for good. It steps aside while the selected
card is open. It reads the simulation every five seconds and changes nothing;
nothing of it is saved. With the cheat "utilities everywhere" it asks for no
electricity, water or sewers, and the statistics and the advisors count every
building as supplied (`UtilityTotals.SupplyAll`, #2070).

**Promises as goals** (issue #657). While the player's party has open
promises, the same card lists them above the ideas, in scenarios too and
with the ideas off: up to four, each with its topic's pictogram, the day it
is judged by, a progress bar and the figures behind it, and "it counts once
your party governs" in opposition (`PromiseGoalView`, over
`PoliticsWorld.ProgressOf`, see [POLITICS.md](POLITICS.md)). The list has a
cross of its own that hides it until the city is opened again; the politics
panel's campaign tab shows every promise the same way. A promise made or
judged shows at once.

**The way back** (issue #764). In opposition the card also lists the four
goals for winning the office back (`OppositionGoals`, a `GoalCards` source),
which the politics panel's campaign tab shows too; see "Winning the office
back" in [POLITICS.md](POLITICS.md). A goal met is celebrated once for each
election, however often the polls waver.

What it says is `NextGoals.Suggest` (`UI/Hud/NextGoals.cs`, Unity-free,
`RewardsTests`), the most pressing first:

1. a first road, then zones beside it;
2. electricity and water for the first buildings;
3. buildings never connected to a network the city has, by their side of the
   city ("Connect water to the north block");
4. power, water or sewers short of demand (below 98 %);
5. jobs (more than 10 % out of work, from 200 residents);
6. a fire station (from 300 residents), health care, a first transit line
   and a park (500), police (1 000), a district (2 000).

The next population to reach ("Reach 500 residents": 100, 500, 1 000,
2 500 ... 1 000 000) always keeps one of the three places once there are
buildings. A service category the loaded packages do not have is never asked
for. Not covered: weighing each city's ruleset (what its residents expect), and
suggestions about traffic or the budget (the advisors warn about those).

**Career step and state challenges on the card** (issues #647, #651). In a
career game (`UnlockMode.CareerUnlocks`) the card's first row is the next
career step: a building pictogram, the pictures of what the step opens and a
bar of residents against the step's population, its name and figures in the
tooltip. Below it, when challenges run (the new-game page's **State
challenges** switch, saved in `core.game` v7; off by default in scenarios),
come up to two offers and up to three accepted challenges
(`ChallengeViews.Row`): the goal's picture, its words, the reward, a tick and
a cross on an offer (the tick greyed out with the reason when it cannot be
taken), a progress bar on one under way. The tick and cross send
`AcceptChallengeCommand` and `DeclineChallengeCommand`; the header's cross
hides the challenges until the city is opened again. The budget panel lists
the same rows under the grants, with the last six settled (met, missed,
declined or lapsed); a paid challenge's grant line reads "Challenge met: ...".

A step opened or a challenge met raises a banner on the celebration layer
(`CelebrationHud.Announce`, the achievement banner's place and sound): the
step's name and the pictures of what it opened, or the challenge's words and
the reward paid. The card reads the saved book and the rules state every five
seconds and changes nothing; see [RULESETS.md](RULESETS.md) for how a ruleset
defines challenges.

**Goals from elsewhere, and the score, on the card** (issues #811, #658).
Under the challenges come the goals other features and plugins give
(`GoalCards`, `GoalCardViews`): the picture, the words, a progress bar, the
figures and the deadline on mouse-over, a tick or a cross for a month once
settled. The last row is the city's score, with the icons of the challenge
modifiers in force; a click opens its page, which the **Score** button on the pause menu's "This city" page
opens too (`ScoreView`): a bar for each part, one for each January,
and **Share this challenge**, which copies the challenge code. A banner tells
the final score when the challenge's years are over, and a scenario's debrief
shows it.

## The guide

The game guide ([GUIDE.md](GUIDE.md)) is a `PanelFrame` named `guide` in the
left `Selected` slot, so the manager panel it explains stays on the right; a
selected card steps aside as a pinned one does. Its header has back, forward
and contents; a search box sits above the page. A page leads with its picture
and title, then **Play the lesson** (a primary button with a graduation cap,
only when a lesson explains the panel), the summary, each section and "See
also". Words are the point of a guide, so it is the one panel that reads like
a settings page; the pictures lead, and the figures sit in a small table.

Panels get their "?" from `PanelFrame.SetHelp()` (an `IconKind.Help` button
named `<panel id>/help` before the pin; hidden while no page explains the
panel). Map mode legends add the same button beside Hide. The tool search lists
pages in a "Guide" group. Text is plain labels: a package's page can never add
a tag.

## The first start

The very first start, when there is no settings file, shows one screen over the
main menu (`UI/Menu/FirstStartPage.cs`, `FirstStart.uss`): text size and
colours over a live sample. **Skip** leaves things as they were, **Done** saves.
A launch with any `-os...` switch, or a batch run, does not show it;
`-osuipage first-start` shows it for a picture.

## Settings and accessibility

Eight tabs, all saved in `settings.json`. A choice (a toggle, a segmented
button, a list) is applied and saved at once; a slider puts only its own
setting to work while it moves (a channel's volume, the interface size or
the render scale, each step of 5 %) and writes `settings.json` once it has
rested for 0.4 s or the page closes; the map server fields save on Enter or
on leaving the field, not on every key (issue #561). An old `settings.json`
without a newer setting keeps that setting's default.

**Adding a setting.** Each tab is its own file, `UI/Menu/SettingsPage.<Tab>.cs`
(`SettingsPage` is a partial class; the shell, the tab list and the helpers
`Check`, `Volume`, `SavedSlider` and `Changed` are in `SettingsPage.cs`), so
two settings in two tabs never touch the same lines. Add the field, with its
default, to `UserSettings`; add its row to the tab's `Build<Tab>` method; put it
in force in `UserSettings.Apply` if reading it is not enough; add a line below.
A new tab is a value of `SettingsPage.Tab`, a line in `SettingsPage.Tabs` and
a `Build<Tab>` in a new file. The class comment in `SettingsPage.cs` says the
same.

- **General**: language (a dropdown: English and every installed translation at least half translated, see [TRANSLATING.md](TRANSLATING.md); one less translated is listed greyed with its share on hover, unless it is in use (#1509), and widely spoken languages with none installed are listed greyed, from `Core/Localization/KnownLanguages.cs`), units (a toggle group), autosave, advisors, notification filter, what pauses the game and where a run to the next notification stops (see "Pausing"), multiplayer (save the city when it goes out of sync, [MULTIPLAYER.md](MULTIPLAYER.md#desync-detection)), map data servers.
- **Interface**: interface size (scales everything), the look-at-achievements glance, the next-goal card, the year in review, the news ticker and its areas, the summary on loading; **Contour lines**: the spacing (Automatic, or 1 to 50 m; `UserSettings.ContourInterval`), the strength (`ContourOpacity`) and the heights on the lines (`ContourHeights`).
- **Accessibility** (issue #487): **Palette** (Normal, Deuteranopia, Protanopia, Tritanopia, High contrast; `UserSettings.Palette`) with a strip showing the lens ramp and the chart colours it gives; **Text size** (Normal, Large, Larger; `UserSettings.TextSize`; `settings.textsize` for scripts, its tab `settings.tab.accessibility`); keys on buttons (off by default: shows each button's keyboard key beside its pictogram; the key is always in the tooltip); reduced motion.
- **Keys** (issues #485, #486): every action of the key map with its key, in groups; click a key and press the new one (Esc leaves it); an action that shares its key with another is marked and says which; Reset puts one back, Reset all every key. Below, **Angle step** (5°, 15° or 45°; `UserSettings.DrawSnapStep`) and **Length and angle by the cursor** (`UserSettings.DrawReadout`). The changed keys are `UserSettings.KeyOverrides`, as "action id=Chord" lines.
- **Graphics**: **Screen** (issues #1220, #1268): **Window mode** (Windowed, Borderless, Exclusive, Maximized; `UserSettings.WindowMode`, Borderless by default), **Monitor** (only with more than one), **Resolution** (Borderless and Exclusive only) and **Refresh rate** (Exclusive only), see "Window mode, monitor and refresh rate" below; then vertical sync, frame rate limit, quality preset, render scale, shadow distance, antialiasing, **Light while building at night** (how much the night is lit with a tool in hand, Off to 0.6, 0.3 by default) and **Spotlight under the cursor at night** (off by default; [SKY.md](SKY.md) "Building at night"). Render scale, shadows and antialiasing change the URP asset, so they only apply in a player build; the editor keeps the project's asset untouched.
- **Camera**: pan, turn and zoom speed; edge scrolling; inverted turning, tilt and zoom.
- **Sound**: master volume and the mixer's channels (city sounds, ambience, interface), **Lower other sounds for warnings** (on by default; [AUDIO.md](AUDIO.md), "Mixer"), mute in the background; problems in sound packages are listed here. See [AUDIO.md](AUDIO.md).
- **Music**: on or off, volume, shuffle, the music source (pictograms: game music, system media, automatic) and the playlist: previous, play/pause, next, tracks to leave out, click a track to play it, and **Look for new tracks**, which reads the packages and music folders again. `MusicPlayer` plays the music of the loaded packages and the player's own files in `<persistent data>/Music`. On the top bar a music button (a note, or headphones for the system media source) opens a mini player beside it with the track's name and previous, play/pause and next; with the system media source they pause and skip the music another app plays (see [AUDIO.md](AUDIO.md)). The top bar also shows the city's name and the player's role beside it: their office ("Mayor"), "Acting …" for one they run until someone is appointed, or "God" in god mode.

### Window mode, monitor and refresh rate

Issue #1268 replaced the *Full screen* checkbox. The choices, in `UserSettings`:

- `WindowMode`: **Windowed** (a window with a border, which keeps its size), **Borderless** (Unity's `FullScreenWindow`, the default), **Exclusive** (`ExclusiveFullScreen`: the monitor switches to the game's resolution and refresh rate; Windows only) and **Maximized** (`MaximizedWindow`; Windows and macOS). A platform without a mode does not offer it, and a saved one it lacks is read as the nearest (exclusive as borderless, maximized as windowed). Settings files from before have only `Fullscreen`: on reads as Borderless, off as Windowed. `Fullscreen` is still written, in step, for older versions.
- `MonitorName` and `MonitorIndex`: the monitor, from `Screen.GetDisplayLayout`, by name, and by place when two share a name or none is saved. When the saved monitor is gone the window stays where it opens, on the main one. The window moves with `Screen.MoveMainWindowTo`, which takes frames; the mode and size are set once it has landed, and the page lists the new monitor's resolutions.
- `ResolutionWidth`/`ResolutionHeight` (0: the monitor's own, its largest) and `RefreshNumerator`/`RefreshDenominator` (0: the monitor's own). Only exclusive full screen changes the refresh rate, so the row shows only there; changing the resolution resets it.

`Core/Setup/ScreenStart.cs` (Unity-free, `ScreenStartTests`) turns the settings into a plan; `UI/Common/WindowScreen.cs` carries it out. At start the plan is put in force over what Unity remembers, unless the launch sets the screen, is batch mode or is scripted ([COMMANDS.md](COMMANDS.md)).

## Styling

The stylesheets are the one place for the look (maintainer's decision, 23 November 2026): `UI/Resources/OpenSquareUI/`: `Common.uss` (the colour tokens at its top,
buttons, fields, menus), `Hud.uss` (top bar, toolbar, submenus, timeline,
console) and `Panels.uss` (in-game panels and windows), with `os-` classes,
then `Menu.uss` (the pause menu's pages), `FirstStart.uss` and `Tutorials.uss`,
added in that order (`Ui.Styles`), so a later rule wins as in one sheet. C# adds classes (`Ui.Box("os-row")`, `.Classes(...)`,
`AddToClassList`); it sets `element.style` only for what is computed while
playing: positions, a bar's length, a colour from the data (a line's
colour, a legend swatch), showing and hiding. Small helpers at the end of
the stylesheet cover the common cases: `os-icon-sm`/`-md`/`-lg` for an
icon's size, `os-lead-sm`/`os-lead`/`os-lead-lg` for the gap after it,
`os-grow`, `os-shrink`, `os-wrap-items`, `os-mt-s`/`os-mt-m`. Pictograms are
20 px by default (`.os-icon`); never size one in its constructor, or the
stylesheet's rules for icons in buttons and panels stop applying.

**Tokens.** The colour tokens are at the top of `Common.uss`, under `:root`:
`--os-bg`, `--os-panel`, `--os-panel-2`, `--os-panel-3`, `--os-line`,
`--os-text`, `--os-dim`, `--os-faint`, `--os-accent`, `--os-accent-dark`,
`--os-on`, `--os-on-dark`, `--os-warn`, `--os-danger`, `--os-info` and
`--os-radius`, and the chart's `--os-chart-1` to `--os-chart-6`,
`--os-chart-grid`, `--os-chart-zero` and `--os-chart-mark`. Write `var(--os-...)`
in a rule so it follows the palette; a literal colour does not.

**State classes the HUD sets** (style on them): `.os-hand-look` and
`.os-hand-build` on the root, `.os-slot-selected`, `.os-slot-manage` and the
other slot classes, `.os-other-role` (another office's), `.os-highlight` (a
tutorial's lit control), `.os-locked` (greyed with a reason), `.os-legend`
(adopted by the lens box), `.os-modal-backdrop`, `.os-overlay` (drawn over its
siblings on purpose) and `.os-pal-*` and `.os-text-*` (the palette and text
size). New rules go in a block headed with the feature's name, next to the
rules they relate to.

### Checkboxes and field layout

Build checkboxes with `Ui.Checkbox(english, value: initialValue)`. The label
wraps beside a fixed-size box with an 8 px gap. It remains part of the native
toggle, so clicking the words or submitting from the keyboard changes the
value. For text already translated by a plugin or another caller, use
`Ui.CheckboxRaw(text, value: initialValue)`. Attach value callbacks after
construction as usual. Do not construct `Toggle` directly outside `Ui`.

`Ui.Field(englishLabel, Ui.Checkbox(...))` gives an unlabelled checkbox its
own clickable, translated label. Other controls retain a separate 150 px
label column, with wrapping and a gap before the control.

`UiLayoutTests` renders to a 1366×768 texture using the game's theme and
scaling at 100% and 160%, in English and the shipped pt-PT translation.
It checks checkbox input/text separation, field bounds, sibling overlap,
application children against their parent's content box, text clipping,
and positive sizes for text, fields, buttons and images. Empty decorative
containers may have zero size. Deliberately broken controls verify overlap,
padding containment, clipping and zero-size detection; hidden trees are ignored.
Failures name the screen, language, scale, elements and rectangles.

`TutorialExitLayoutTests` (play mode) opens the pause menu and the prompt before
leaving in a tutorial, at 1920×1080 and 1366×768, and at 1366×768 with the largest
interface size (160%). It draws the game's own panel (`Ui.Panel`) into a texture of
that size, in English with the default appearance, so neither the machine's window
nor its settings count, and puts them back afterwards. Each dialog must be centred,
whole and over the toolbar's clicks, with buttons as high as at 1920×1080; the pause
menu must scroll to its last button. The prompt must be clear of the toolbar at every
size, the pause menu at 1920×1080. Failures name the dialog, size and rectangles.

In the test, the menu sidebar is built without starting network update checks and tested
with no save and with a fixed long saved-city description and error. It scrolls
when navigation exceeds the available height, including at 160% scale.
The 24 page/tab cases cover all Settings tabs, Multiplayer, standalone Git
and repository forms, all Content sections, generated and existing New game
maps, generated Scenario editor setup, Load, Achievements, Tutorials, and
all Credits tabs. Listings currently use installed packages and local data;
deterministic populated/empty/error fixtures remain to be added. Dialogs that
need no running city are checked in a modal backdrop over the whole screen:
the scenario export form and the refused-join screen (content, game version
and a plain refusal).

`UiLayoutAudit` walks application content inside scroll views even below the
viewport. It audits active tab and expanded foldout content. Tab and foldout
header labels are checked for positive size, containment and clipping, even
on closed foldouts; adjacent tab headers must not overlap. Deliberately clipped
headers verify detection. Native field internals, scroller tracks and foldout
arrows are not recursively audited: their theme geometry needs separate checks.
Checkbox internals are checked explicitly. Tab headers may extend outside their
scroll viewport but their labels must fit inside the headers.

An element drawn over its siblings on purpose (a badge, a marker) carries the
`os-overlay` class, and siblings do not count as overlapping it. A failure
that cannot be fixed yet goes on `UiLayoutTests.KnownExceptions` with its
screen, its element (a name or a class) and a reason; the test fails when an
entry names no element of its screen. The list is empty.

Not covered: real-place maps, the remaining native control geometry, and
the HUD panels and dialogs that need a running city (pause menu, save prompt,
scenario end, the city's windows). `CheckboxTests` checks that every
checkbox is built through `Ui` and follows language changes.

### Dropdown menus

Dropdown menus, here and everywhere else, are dark like the rest of the
interface (issue #832). Unity adds a popup to the panel's own root, outside the
game's stylesheet, so its rules are in `Resources/OpenSquareUI/Theme.tss`.
`Ui.Dropdown` is the choice with greyed entries.

### Achievements page

Each achievement is a card laid out as a package's on the Content page (issue
#833): a picture tile holding its icon, then the name with its locked or
unlocked badge and the details. An unlocked card's tile and icon take the
accent colour.

## Text

The game is written in **British English (en-GB)**, and that English is the
key of every translation (gettext style). Translators work from
`StreamingAssets/Languages/opensquare.pot`; their guide is
[TRANSLATING.md](TRANSLATING.md). **Every text a player can read goes through
the translations**; a check fails the build otherwise.

How to write UI text:

| You want | Write |
| --- | --- |
| A label, button, field or tooltip | `Ui.Text("Settings")`, `Ui.Button("Quit", ...)`, `Ui.Field("Resolution", control)`, `Ui.IconButton(icon, "Pause (Space)", ...)`, `Ui.LocaliseTooltip(element, "...")`. They translate, and re-translate when the language changes |
| Text built in code | `Translations.T("New game")` |
| Values in it | `Translations.T("Welcome to {0}", city)`: a format string with placeholders, **never** `$"Welcome to {city}"` (an interpolated string is a different key every time, so it can never be translated) |
| A count | `Translations.N(count, "{0} household", "{0} households")`: languages have up to six plural forms; never pick singular or plural yourself |
| The same English with two meanings | `Translations.TC("verb", "Load")` and `Translations.TC("electrical", "Load")` |
| English kept in a table or field, translated when shown | `Translations.Mark("Off")` (or `Mark("month", "May")` with a context) so the tools find it; show it with `T`/`TC` |
| A parameter or field that takes English | Mark it `[Localised]` (`[Localised("unit")]` for a context), as `Ui.Text`, `HudTool.Name`, `HudOverlay.Coming` and `ConsoleCommand.Help` are; the code that shows it translates it |
| Distances, areas, speeds, money | `DisplayUnits.Length(metres)`, `Height`, `Area`, `Volume`, `Speed`, `Temperature`, `Money`, `Number`: metric or imperial by the player's setting, numbers in the language's style |
| Dates | `GameDates.Day(ms)`, `GameDates.Short(ms)` |
| A name, a number, a key, a brand | `Ui.Raw(text)`; a literal with words in `Ui.Raw` needs `// i18n-ignore: why` on the line |
| A note for translators | A `// TRANSLATORS: ...` comment on the line above |

**Changing the language** keeps every screen as it is: nothing is built
again (#817). Text made with the `Ui` builders is translated again in
place. Text a screen writes straight from `Translations.T` must follow the
change itself: write a tooltip set once through a `LanguageTexts`
(`texts.Keep(() => el.tooltip = Translations.T("..."))`, then `RedoAll()`
on `Translations.Changed`), and put `Translations.Language` in the key of
any text cached until its figure changes. The HUD does both, and rebuilds
only its dock and the two painting legends in place; the pause menu writes
its settings page again.

**Fonts** (#1997). The interface's own font is the one of Unity's default
theme (`Theme.tss` imports it), a version of Inter called NotInter. It has the
Latin, Greek and Cyrillic letters, Vietnamese included, and none of Arabic,
Persian, Hebrew, Hindi, Bengali, Thai, Chinese, Japanese or Korean.
`Core/Localization/LanguageScript.cs` says what each language needs, and
`UI/Common/LanguageFonts.cs` loads that one Noto font from
`Assets/ThirdParty/NotoFonts` when the language is chosen, at the start or
while the game runs. It is asked only for letters the own font lacks; after it
come the fonts of the player's computer, as before. A font that is missing
changes nothing else.

- Chinese (simplified and traditional), Japanese and Korean have a font each:
  they draw many of the same characters differently.
- Arabic, Persian, Hebrew, Hindi, Bengali and Thai are drawn by Unity's
  Advanced Text Generator, which joins letters, orders and places vowel signs,
  mixes directions and breaks Thai lines; the standard generator does none of
  that. All other languages keep the standard one. The advanced one needs
  `m_EnableAdvancedText` in `ProjectSettings/UIToolkitProjectSettings.asset`
  (for the editor) and a `PanelSettings` asset that holds Unity's text data
  (for the build): `Resources/OpenSquareUI/Panel.asset`, which `Ui.Panel`
  copies. A panel made with `CreateInstance` has no such data in a built game.
- Arabic, Persian and Hebrew text runs from right to left; the layout is not
  mirrored (#775).
- The settings' list writes each language's name in its own letters, from a
  font of 40 letters that only such a list has (`LanguageFonts.ShowNames`):
  for any text, it would mix two fonts in one Chinese or Japanese name. After changing a name in
  `KnownLanguages.cs`, run `Tools/fonts/build_language_names.py`.
- A new language with other letters needs its font in that folder, a line in
  `LanguageScript.Of`, the font's line in `CREDITS.md` and
  `Tools/ci/third-party-binaries.json`, and a picture in `languages.hud`.

Rules of thumb: whole sentences, not pieces glued together (word order
changes between languages); no text in images; leave room, since other
languages run longer than English. Notification titles and bodies are
translated when posted (`NotificationFeed.Post(..., Translations.T("..."))`).
Developer-only text (logs, exceptions, the Ctrl+F3 debug overlay, console
command names) stays in English.

**Checks.** `dotnet test DotNet/OpenSquare.Pure.sln` (plain .NET 10,
no Unity) tests the localisation code and fails on:

- a literal with words reaching the screen untranslated: UI Toolkit `text`,
  `tooltip`, `label` or `title`, `new Label("...")` and other controls,
  `Ui.Raw("...")`, notification titles and bodies;
- an interpolated string given to `T`, `TC`, `N` or a `[Localised]` member;
- a template that is out of date with the code: run
  `dotnet run --project DotNet/OpenSquare.I18n -- extract` and commit
  `opensquare.pot` with your change (the template only: the `.po` files
  come from Weblate).

A language file with broken placeholders or plural forms does not fail
anything (issue #594): it is a warning, and the game leaves the broken entry
out and shows the English.

`dotnet run --project DotNet/OpenSquare.I18n -- check` prints the same
problems with file and line, and the language files' warnings; `-- audit` also lists word-like literals it cannot
classify, to look over by hand. In the game, the console command
`language qps-ploc` switches to a made-up language that shows every translated
text accented and in brackets: anything still in plain English skipped the
translations.

## Scripting and screenshots

### Developer switches

| Switch | Effect |
| --- | --- |
| `-osuipage new\|editor\|load\|content\|achievements\|tutorials\|settings\|credits` | Open a menu page (`mods` still opens Content; `editor` is the Scenario editor) |
| `-osuitab real\|generated\|existing` | Open a new-game tab |
| `-osuitab interface\|accessibility\|graphics\|camera\|sound\|music\|keys` | Open a settings tab (with `-osuipage settings`) |
| `-osuitab licence\|credits\|thirdparty\|support` | Open a credits tab (with `-osuipage credits`) |
| `-osuiconsole "command"` | Open the console and run a command |
| `-osuiconsoleclose` | With `-osuiconsole`: close the console once the command has run (to screenshot what it did) |
| `-osuistart` | Press Start on the new-game page |
| `-oschallenge code` | Play a challenge code at once (#658) |
| `-osuishot file.png` | Screenshot of the menu after a few seconds, then quit |
| `-osgraphicsprobe file` | Write which graphics device the player got (`ok ...` or `none ...`) to the file and quit (exit 3 with none) |
| `-osuitool road.straight` | Turn a toolbar tool on in the city, by its `HudTool.Id` (opens its submenu) |
| `-osuipanel people\|notifications\|pause` | Open a panel that has no toolbar tool in the city (the others open with `-osuitool`, e.g. `transport.lines.panel`, `politics.panel`, `economy.budget`) |
| `-osuiscript file [-osuireport file]` | Play a script of HUD actions, the way a person would, and write a report (see UI.md, "Scripting and screenshots") |
| `-osmap`, `-osnewmap`, `-osrealmap`, `-osdemo` | Skip the menu (see `MapBootstrap`, `DevCommandLine`) |
| `-osuioverlays` | Open the lens list once the city runs, for a screenshot |
| `-ossplashshot file.png` | Save the splash screen near its end and quit |
| `-osscreenshot file.png [-osscreenshotdelay s]` | Save a picture of the city after a few seconds (3 by default), then quit |

For example, the whole path from menu to city:
`OpenSquare.exe -osuipage new -osuitab generated -osuistart -osscreenshot city.png`.

### Scripted HUD runs

`-osuiscript file` (`HudScript`, issue #619) plays a text file of steps in a
player, using only what a person has: buttons are found by name (a tool's or
option's id) and clicked with the event a click sends, so their locks and
"ask the state" rules decide; on the map a virtual mouse and keyboard feed the
Input System, which the tools read like a real mouse. The console is never
opened. Each step's outcome goes to a report (the script's path with
`.report.txt`, or `-osuireport file`): `ok`, `FAIL`, `REFUSED` (with the
reason shown at the cursor), or `MISSING` (not on screen). A step the game takes as a
proposal ("Proposed: ...", waiting for a vote) stays `ok`, with the proposal after `proposed:`. The player quits
at the end, with exit code 1 if any step was not ok. Scripts live in
`Tools/hudrun/`. `Tools/hudrun/run.ps1` plays one; `Tools/hudrun/run-many.ps1 -Player <exe> -Parallel 3
<names>` plays several at once, each in its own player (they run in the background and take their input
from the script, so the windows may overlap), and prints each one's summary as it ends.

While a script runs, a banner along the top says so: the step and its number, and how far a `wait-days` has got
(issue #889). A long wait at full speed is not a hang; the banner is left out of screenshots.

No step can hang the run (issue #995): each has a time limit in real seconds, the limit a waiting step names (or its
default) plus 30 s, and 300 s for any other step. A step that goes past it is stopped and reported `FAIL`
("no end after N s, given up", with what it last waited on), and the run goes on to the next step.

One step a line; `#` starts a comment. A point is `x z`, metres from the
start point, or `@type` for the newest utility or transport facility of that
type, and `@type:A` / `@type:B` for its first or second point (a
transformer's high and low side), or `@node:type` for the road junction
nearest it (where a street is started off it), or `@deposit:resource` for the
nearest rich ground of that resource within 2.5 km, dry and not across water
from the start (where a player reading the resources map would look), or
`@mid:first~second` for halfway between two such points or `x,z` places (the
middle of a street drawn between them), and any of them `+dx,dz` for metres off it (`@deposit:aggregates+150,0`): what a player clicks on screen.

| Step | Does |
| --- | --- |
| `note text` | A heading in the report |
| `waitcity` | Wait until the city is open and the HUD is up; map points count from its start point |
| `wait s` | Wait s seconds (real time) |
| `wait-days n [s]` | Wait until n game days have passed, at most s seconds (300) of real time; time runs at the speed set with `key Period`. The report says how many real seconds it took |
| `wait-roads [s]` | Wait until no road is under works, at most s seconds (300) of real time. A road under works is closed to traffic, so in a game without instant construction a line drawn on a street still being built is refused |
| `wait-people n [s]` | Wait until the city has n residents, at most s seconds (300) |
| `press name[#n]` | Click the element with that name (or `.class`, the first shown element with that style class); `#n` the n-th button inside it (from 0) |
| `tool id` / `option id` | Turn a HUD tool on, or pick a submenu option, opening its menu first |
| `camera point [distance] [yaw]` | Frame the point |
| `walk metres` | Moves the free camera that far forward along its heading (back when negative), as the forward key does: into a tunnel by its mouth, along it and round its bends. The report says the heading after it and whether the camera is in a tunnel |
| `ride point [seconds]` | Puts the camera behind a vehicle within 150 m of where the view looks that is heading for the point (within 45 degrees of it), and follows it: a ride through a tunnel, round its bends and down and up its slopes. Waits up to so many seconds (90) for one to come by, and fails when none does. The report says what it follows, where, and how far it has to go. `key Escape` or `console follow stop` ends the ride |
| `click point` / `rclick point` | Left or right click there |
| `drag point point` | Press at the first, move, release at the second |
| `key Name` | Press and release a key (Input System `Key` name, e.g. `Escape`) |
| `set name value` | Type a value into a named field (whole number, number or text), e.g. `set newgame.year 2026`; for a drop-down, the row's place (0 is the first); a slider takes its value, a fold-out or a tick box 1 (open, on) or 0 |
| `expect-works type` | Every built utility or transport facility of that type has all it needs |
| `expect-count type n` | At least n of that type are built: utility and transport facilities, funiculars, cable car, ferry and monorail lines by type, airports |
| `expect-tool id` | That tool is in hand |
| `expect-served service [n]` | At least n buildings (default 1) get the service: `power`, `water`, `sewage`, `storm`, `heat`, `gas` or `fibre` |
| `expect-evacuations n` | Exactly n evacuation orders are in force (0: all lifted) |
| `expect-permits resource n` | Exactly n environmental permits for the resource are granted |
| `expect-firms industry n` | At least n firms of the industry (e.g. `quarry`) are open with workers |
| `shot file.png` | A screenshot, of the screen's size (the player's window; in batch mode, the run's `-screen-width` and `-screen-height`, drawn offscreen). Also writes `file.texts.txt`, the texts on screen and the tooltips of shown elements, for the Weblate screenshots (TRANSLATING.md) |
| `notify importance area text` | Post a notice to the timeline, as the console's `notify` does: `notify warning finance The budget is heading for zero`. A warning or critical one is a toast; the area (`finance`, `planning`, `transport`, `utilities`, `services`, `politics`, `environment`, `citizens`, `general`) names the advisor |
| `heights x0 z0 x1 z1 step file.txt` | Ground heights over a rectangle every step metres: where a slope or water is, to write scripts from |
| `dump file.txt` | Every HUD tool and option now, with its group, row and lock: to write scripts from |
| `expect-zone point zone` | Land within 60 m of the point is zoned that way (`residential_low`, `commercial`, `industrial_heavy`...): what a strip or brush click did |
| `lines` | Each transport line: its vehicles and how many are on the move; since the game was opened, departures from its termini, stop calls and km run on its track (not the day's figures, which start again every midnight: two minutes of movement in a new game, #1332); its headway now, or that there is no service at this hour; and whether it is suspended: to see that lines really run |
| `economy` | The economy in one line: firms by industry and who works there, the premises firms wanted and did not find, and the demand developers build to (with the full-demand cheat: full, with no limit) |
| `plots <point> [radius]` | The plots within the radius (150 m if left out) by zone, how many are built and free, and for a few free ones each part of a developer's daily chance, whether the ground is too steep and whether it is inside an airport; to see why nothing grows on zoned land. Never fails |
| `asks` | The city's proposals (a loan, a fee, a line) and where each stands, and the requests to the state (asked, accepted, building, built, refused), with the state's money left this year |
| `console command` | Runs a console command as if typed there (COMMANDS.md) and writes what it prints into the report, on one line: `console power`, `console tunnel` |
| `dump-vehicles file.txt` | Every line vehicle: its mode, gauge, whether it is on order today and its builds to other gauges |
| `fill x z [radius]` | The fill cheat (#879, `cheat.FillBuildings` on the new-game page): the buildings within the radius (50 m) get their households and workers now, as the building card's button does |
| `fillarea x0 z0 x1 z1` | The fill cheat over an area (#879): every building inside the rectangle between the two corners (at most 1 000 m a side) gets its households and workers now, as the toolbar's "Fill an area at once" tool does when its rectangle is dragged |
| `dump-lanes x z radius file.txt` | The traffic lanes with an end within the radius of the point, and the lanes each leads to: what vehicles and trains route on, to see why a line cannot run |
| `quit` | Stop here |

Named elements: tool buttons by `HudTool.Id`, options by `HudMenuOption.Id`,
group menus `menu.<group>`, the new-game page's `newgame.start`,
`cheats.onoff` (`#0` off, `#1` on), `cheat.<Cheats name>`, the mode cards
`mode-creative`, `mode-sandbox` and so on, and the difficulty presets
`difficulty.relaxed`, `difficulty.standard` and `difficulty.hard`; the finances panel's loan offers
`loan.take.1m`, `loan.take.5m` and `loan.take.20m` (open it with
`tool economy.budget`, close it with `economy.close`), and `state.ask`, "Ask the state to build this", for
what a tool has drawn of the state's, or big transport the national transport programme pays (a tram or
train depot, a station, a monorail, an airport the city cannot pay for; issue #887), and `state.ask.share`,
the coin beside it, for the share the city offers. Meeting the government about a waiting request is
`state.meet` in the request's inspector, or in the politics panel (`key P`, then `politics.tab.state`)
`state.meet.<what was asked for>`, for example `state.meet.tram.depot`, and `state.meet.rail.station.2` for
a second one of the kind; a name ending in `*` presses the first one whose name starts so
(`state.meet.core.rail.commuter*`). A `click` says when a text field holds the keyboard (most tools stand still
then) or when the view's ray finds no ground under the pointer.

A service building's card names its extension buttons `inspect.extend` and
`inspect.take-one-away` (#740); the lines panel's headway-holding toggle is
`lines.holding` (#718), and the statistics window's Growth tab plays its
timelapse with `growth.play` (#712).

In a script, a name that starts with a dot is a style class, not a name: the
first shown element with it. Use it only for what has no name yet.

**Names the new HUD gives.** The dock's category buttons are
`dock.<category>` (`dock.roads`, `dock.transport`, `dock.zones`,
`dock.utilities`, `dock.services`, `dock.landscape`, `dock.more`), its tabs
`dock.<category>/<tab>` (`dock.transport/rail`), its options card's fold
`dock.card.more`, and the buttons beside them `undo`, `search` and
`overlays`. The Manage rail's tiles are `rail.<manager id>`
(`rail.economy.budget`, `rail.statistics`). The lens box is `lens-box`, its
palette button `lens-palette-button`, a lens's tile `overlay.<lens id>`
(`overlay.traffic`), a layer's toggle `layer.contours`, `layer.underground`
or `layer.district-names`, and the minimap `minimap`. The weather
forecast's button to the Emergency manager is `forecast.emergency`.

A manager's tabs are `<manager id>/<tab>` (issue #908): `economy.budget/treasury`,
`statistics/traffic`, `emergency/winter`, `notifications/advisors`. The frame
names them, the tab written in lower case with hyphens between words;
Politics keeps its own, `politics.tab.<tab>`. Pressing a tab opens it.

The status bar's pieces are `status.<piece>`: `status.menu`, `status.city`
(the rename dialog, whose Cancel is `rename.cancel`), `status.role`,
`status.cheats`, `status.money`, `status.people`, `status.approval`,
`status.demand`, `status.date`, `status.pace`, `status.speed` (the group),
`status.pause`, `status.speed.1` to `status.speed.3` (normal, fast,
fastest), `status.run-until`, `status.pace-by`, `status.weather`,
`status.music` (`status.music#0` opens the mini player) and
`status.notifications`. The tutorial card's Next is `tutorial.next`.

### Checks in a running game

A check is a script in `Tools/hudrun/checks/` that asks the built player a question and
fails when the answer is wrong. `screens.ps1` plays each once, at the first size,
after all the pictures, on a time of its own (`-CheckMinutes`, `-CheckBudget`). A step
that is not `ok` fails the check; the summary lists it under `CHECKS FAILED` and
`checks-failed.txt` is written. For now CI only warns about it; a switch makes the
run red (see [CI.md](CI.md)). A script in `screens\` that takes no pictures can say
`# hudrun-sizes: first` to play at the first size only. A check can say which menu page the player opens on in its first
lines: `# hudrun-page: editor generated` (`run.ps1 -Page editor -Tab generated`).

These steps are for checks (`HudScript.Checks.cs`):

| Step | Does |
| --- | --- |
| `expect-shown name` / `expect-hidden name` | The named element (or `.class`) is shown, or is not |
| `key-until Key name [n]` | Press the key, up to n times (3), until the element is shown |
| `expect-paused` | The game is paused |
| `expect-modal` | The dialog in the modal layer is centred, inside the screen and clear of the toolbar |
| `expect-stop point [height h] allowed\|refused [on-deck] [text]` | Ask where a bus stop would go for a cursor there (`h` metres above the ground), as the stop tool does at the cursor; fails when the answer is the other one, when a refusal does not say `text`, or when `on-deck` is asked and the stop stands on the ground |
| `expect-bus-calls n [s]` / `expect-bus-riders n [s]` | Wait up to s seconds (300) for n stop calls, or n riders arrived; the numbers are the whole city's |
| `expect-bus-journey point point [s]` | Wait up to s seconds (60) until the trip planner, asked as a person's trip is, gives a journey by a line from the first point to the second that gets off at a stop on a deck or in a tunnel; it needs no riders in the city. A second point where a stop would stand on a deck is asked at the deck's height |
| `expect-deck-walk point [s]` | Wait up to s seconds (30) until the walk from the deck or tunnel stop a cursor at the point would place, over the streets and the decks' pavements, comes down to a walkway on the ground |
| `expect-state-line [s]` | Wait up to s seconds (300) until a line the national operator runs at the town's request (#893) has called at a station today or yesterday; the failure says how many lines the state runs and why the first is cut, if it is |
| `journey point point [mode]` | Plan a trip in the journey planner (#717) and write its rows in the report; with a mode (`Walk`, `PublicTransport`, `Car`…), draw that way, and fail when it is not to be had |
| `expect-diagram n [s]` | Open the network diagram (#675) and wait up to s seconds (30) until it shows n stations or more |
| `disaster kind [severity] [point]` | Set a disaster off, as god mode does, with no cheat needed. A kind the map cannot have is `SKIPPED`, which is listed but does not fail |
| `expect-evacuate kind [s]` | Wait for the city's warning of that kind (`volcano`, `landslide`, `tsunami`, `meteor`), then fail unless a warning-level notice within 50 m of that warning's own place offers Evacuate: a notice farther away, such as one about another order, does not count; the failure says how far the nearest notice lay |
| `expect-notices-placed kind [s]` | Wait for the city's warning of that kind, then judge every warning-level notice of that hazard as it is posted (up to s seconds, 120): within 50 m of the warning with an Evacuate button, or farther with none; fails on the first that is neither, and when none offers Evacuate (`HudScript.Disasters.cs`, rule in `NoticePlacement`) |

The pause menu is named for them: `pause.menu`, `pause.resume`, `pause.quit-menu` and `pause.quit-game`;
the question before leaving is `pause.save-first`, with `prompt.save`, `prompt.dont-save` and `prompt.cancel`.

| Check | Asks |
| --- | --- |
| `quit-tutorial`, `quit-city`, `quit-scenario`, `quit-editor` (#597) | Esc opens the pause menu; both quit buttons ask "Save first?"; every dialog is centred and clear of the toolbar; nobody leaves, each question is cancelled |
| `bus-stop-rules` (#824) | A stop is accepted on a street with pavements and on a viaduct, where it stands on the deck; refused on a motorway (stopping and pedestrians), a country lane and an unpaved track (pedestrians) |
| `bus-stop-service` (#824) | Buses pull in at a stop on a street and two on a viaduct, and the trip planner gives a journey from the homes to the last deck stop (it does not wait for riders: a city with homes only has no shop, job or park for them to ride to) |
| `notices-near-warning` (#829) | After a volcano, landslide, tsunami and meteor, a notice lies within 50 m of the warning, so its Evacuate button shows |

### Screenshots of every HUD state

`Tools/hudrun/screens.ps1` takes a picture of each state of the HUD, once at
1920x1080 and once at 1366x768, from a built player. CI runs it after every
build of `main` and uploads the pictures as the artifact `hud-screenshots`;
the pictures can never fail the build (see [CI.md](CI.md)), but a failed check does (below).

The states are scripts in `Tools/hudrun/screens/`:

| Script | Pictures |
| --- | --- |
| `dock.hud` | the dock in Look; each category's tray, and the road, transport and rail tabs; the hand in Build; the options card; Esc back to Look; the tool search |
| `cards.hud` | a street and a crossing built; the undo toast; the selected card on a street; the junction card; the hover card |
| `manage.hud` | the Manage rail; each manager (Finances, Economy, Politics, Team, Lines and timetables, Statistics, Places, Emergency, News), and each tab of those with tabs; the rail folded while a tool is in hand |
| `status.hud` | the status bar and what its pieces open: the Treasury, the statistics, the residents, the weather forecast, the music player, the news and the rename dialog; toasts and advisor cards (made with `notify`) |
| `lens.hud` | the lens box with its palette; the traffic, zoning and noise lenses with their legends; each layer; the minimap; a lens following a tool |
| `pause.hud` | the pause menu |
| `languages.hud` | the HUD and the treasury in each language with letters of its own (Arabic, Persian, Hebrew, Hindi, Bengali, Thai, Japanese, Korean, both Chinese), and the settings' list of languages; at the first size only (#1997) |
| `git.hud` | no picture: the git client shipped with the game clones a small local repository (`git-check`, #586) |
| `tutorial.hud` | the tutorial card, a step on, folded, finished, and the goals card after it |
| `menus.txt` | one line a menu page or Settings tab (General, Interface, Accessibility, Keys, Graphics, Camera, Sound, Music; Tutorials), each from a player opened straight on it |

**Run it on your machine.** It needs a Windows player (the CI build, or
your own: `Build\StandaloneWindows64\OpenSquare.exe`) and a GPU. No window
opens (#908): each player runs with `-batchmode` and draws the city camera
and the HUD into a texture, which it saves, so it also runs in a session with
no desktop (a service, a CI runner nobody is signed in to). The camera is
drawn at the end of LateUpdate (`OffscreenShots`), once every presenter has
queued the frame's terrain and models; earlier, a picture has only sky and
roads (#1703). A first player,
started with `-osgraphicsprobe`, says which graphics device it got; with
none, the script says so and takes no pictures. `-Window` plays the scripts
in borderless windows instead, as before.

```powershell
# every state, both sizes
Tools\hudrun\screens.ps1 -Player Build\StandaloneWindows64\OpenSquare.exe

# only some, at one size
Tools\hudrun\screens.ps1 -Player <exe> -Only dock,lens -Sizes 1920x1080
```

The pictures land in `Logs\screens\pictures\<size>\`; each script's report
and the player's log are in `Logs\screens\<size>\<script>\`. The summary at
the end, also saved as `Logs\screens\summary.txt`, lists every step that
found nothing (a renamed button) or was
refused, and what did not run; the exit code is always 0. `-Out` changes the
folder, `-Minutes` the time each player is given (15), `-Budget` the minutes
after which no more players start (the rest are listed as skipped), and
`-Log` names a file that gets every stage with its time: the probe, each
player's start and end, its pictures and problems, and the end of its log
when it made no report. One script at one size, by hand:
`Tools\hudrun\run.ps1 Tools\hudrun\screens\dock.hud <folder> <exe> -Width 1920
-Height 1080 -Offscreen` (or `-Borderless` to watch it).

**Add a state.** Add `shot name.png` after the steps that reach it, in the
script of its area (or a new `.hud` file in the same folder: the runner
plays every one). Name the picture for its area (`dock-...`, `manager-...`,
`lens-...`) so the names stay unique, as all the pictures of a size share one
folder. A step that fails is reported and the script goes on, so one change
never costs the other pictures. A menu page or Settings tab is one more line
in `menus.txt`.

## Menus and start screens

The screens before a city opens, and the pages the HUD shares with them.

### Scenes

`Assets/Scenes/Menu.unity` is the first scene of a build: just a camera; the
menu installs itself when it loads. `Sandbox.unity` is the city. Pressing Play
on the sandbox scene still goes straight into a city (default setup), which
is the quickest way to test tools. Press Play on the menu scene to test the
menu.

### Quick start

**Quick start** on the main menu (issue #636, `NewGamePage.QuickStart`) opens
a first city in one click, with no new-game screen: an 8 by 8 km generated
map (always the same one, seed 20: `GameSetup.QuickStartSeed`), its road to the outside and a planned
starter area beside it ([MAPS.md](MAPS.md)), Standard difficulty, sandbox
with no cheats, and the first tutorial on (`core.tutorials/first-town`, else
the first installed one). From the player's last new game it keeps only the
ruleset, the traffic sides and the packages switched on
(`GameSetup.QuickStart`); it does not change the remembered choices. It is
the highlighted button while there is no save to continue.

### The new-game screen

- **A generated map first** (issue #641): the screen opens on the generated
  map tab with an 8 by 8 km map (`NewGamePage.DefaultSource`,
  `DefaultGeneratedSide`), which opens at once and starts with a road to the
  outside ([MAPS.md](MAPS.md)). A real place is one click away on its tab;
  the first time, its data takes minutes to download, and both tabs say so.
- **Mode cards** (issue #644): four cards, one line each (`NewGameCard`,
  `NewGameCards` in `Core/Setup/GameSetup.cs`). **Creative** is a sandbox
  with unlimited money and resources, instant construction and every asset at
  any date (cheats, so some achievements are off); leaving it drops them.
  **Sandbox** and **Scenario** are the game modes. **Career** is a sandbox
  whose services and transport open as the town grows
  ([Career](#career)). The card is not saved: it only sets the mode, the
  cheats and whether the game is a career. Under the cards come the scenarios (on Scenario) and the
  difficulty presets; everything else on that side (difficulty sliders,
  construction speed, disasters, pace, cheats, traffic sides, climate change,
  rules, content, start date) is folded under **Advanced settings**, closed
  on every visit. The scenario editor has the Sandbox and Scenario cards and
  no difficulty.
- <a id="difficulty"></a>**Difficulty** (issue #645, `Difficulty`):
  **Relaxed**, **Standard** and **Hard** set these five, and each can then be
  changed under Advanced settings (the buttons then show none, and the line
  says "Your own settings"). The last choice is remembered.

  | | Relaxed | Standard (a new game's start) | Hard |
  | --- | --- | --- | --- |
  | Start money (25 to 400 % of the ruleset's) | 200 % | 100 % | 50 % |
  | Construction speed | Fast | Fast | Brisk |
  | Demand (50 to 200 %) | 125 % | 100 % | 75 % |
  | Upkeep (50 to 200 %) | 75 % | 100 % | 125 % |
  | Disasters | off | off | on, ×1.5 |

  The percentages are of what the ruleset says, so each region keeps its own
  figures. **Start money** scales the ruleset's starting cash (and so the
  floor of the debt limit, which is that sum); a scenario that sets its money
  keeps it. **Demand** scales the households that would move in (those who
  do, `HouseholdMonthSystem`, and those developers build for) and the
  business space wanted (`DevelopmentDemand`). **Upkeep** scales every
  monthly cost of the municipality as it is booked
  (`MunicipalBudget.SetRecurring`): upkeep, running costs and utilities
  bought in; not one-off costs, loans or what households and firms pay.
  Panels that work a cost out for themselves, before it reaches the budget,
  scale it the same way (`Difficulty.Upkeep`), so they show what the city
  pays: the running costs of service buildings, solar and wind farms,
  waterworks, the utilities' monthly costs and the console's summaries. The three percentages are saved with the city
  (`core.game`, so they reach everyone in a shared game) and fixed for the
  game; construction speed and disasters can still be changed during it.
- **Cheats** (issue #616) have their own section, **Off** on every visit
  whatever the last game had. **On** lists every `Cheats` value with a line
  explaining it (`GameFlow.CheatName`, `GameFlow.CheatExplanation`; god
  mode's says what it lifts and what it does not, see "God mode" in
  [RULESETS.md](RULESETS.md)); switching back to Off drops them all. They
  are fixed for the game. While a game runs with any, the status bar shows a
  **Cheats** badge beside the player's role, whose tooltip names them (god
  mode also shows as the role "God").
- <a id="challenge-rules"></a>**Challenge rules** (issue #654): under Advanced
  settings, a row of picture buttons, one a modifier, the name, what it does
  and what it adds to the score on mouse-over: car-free, island without
  bridges, tight budget, no motorways, frequent disasters, then those of the
  plugins switched on. None is chosen on a new visit. The island needs a
  generated map, and the preview shows its sea. Under them, after how many
  years the score is taken (no end at first). Fixed for the game.
- **Challenge code** (issue #658): a fold under the mode cards. A pasted code
  says what it starts, warns when this game or its packages differ from its
  maker's, and **Play this challenge** starts it at once, leaving the page's
  own choices as they were. Greyed with the reason when its scenario or
  rules are not installed. See [design/GOALS.md](design/GOALS.md).
- **Construction speed** (issue #633): Realistic, Brisk or Fast, under the
  pace; Fast is offered first and the last choice is remembered. The pace's
  explanation times a house at the chosen speed. The pause menu has the same
  three buttons (issue #714), which send `SetConstructionSpeedCommand`; in a
  shared game only an office with `game.pace` can press them. See
  [design/LAND.md](design/LAND.md) "Construction speed".
- **Simulation detail** (issue #816): the pause menu's Full, Reduced and
  Light buttons, under the construction speed, send
  `SetSimulationDetailCommand`; in a shared game only an office with
  `game.pace` can press them, and the mouse-over says why not. Each button's
  mouse-over says how many of the pace's trips it makes on the streets and
  the city it suits on a modest computer (`Core/Calendar/SimulationDetail.cs`,
  [PERFORMANCE.md](PERFORMANCE.md) "Simulation detail"). A new game starts at
  Full; the setting is the city's, saved with it.
- **Package lists are read once** (issue #813). Rulesets, scenarios,
  tutorials, the content counts and the packages' maps are kept between
  visits (`Core/Modding/PackageListingCache`) until a file in the shipped or
  user package folders is added, removed, renamed, resized or written, so an
  install, a git update, an exported scenario or an edit by hand shows on
  the next visit. Checking that reads only names, sizes and times. The first
  visit still reads everything, and the player's own maps folder is listed
  each time.
- **The generated map's preview is computed off the main thread** (issue
  #815): `MapPreview.Make` runs on a worker through
  `Core/LatestJob`, where a newer choice cancels the one before, and
  the picture is made on the main thread when it is ready; the previous one
  stays until then.
- **What the picture says** (issue #1822, `UI/Menu/MapPreview`,
  `NewGamePage.Map.cs`): relief, water, woods, heath, wetland and rock,
  nature reserves as green hatching, bare ground and lasting snow where the
  climate makes them, rivers never thinner than a pixel and a half (dry
  beds in sand), and, a moment later, the main road out with a ring at its
  town end. A click enlarges it (`newgame.map-enlarged`), with a swatch for
  each colour, named on mouse-over; a click or Escape closes it. Under it
  (`newgame.map-facts`), named on mouse-over: the dry land and the land
  level enough for every kind of building (15 %, the steepest a factory
  takes), as shares of the map, and whether a road leads out.
- **A poor map is said, not refused** (`Core/Setup/MapSurvey`): beside Start
  (`newgame.map-note`) when less than a quarter of the map is dry, when no
  dry land of 1 km² (a tenth of the map, on a small one) reaches near the
  middle, or when no road can lead out. Start stays open.
- **The seed row**: the dice (`newgame.seed-roll`) pass over up to 20 such
  seeds without a word and keep the first good one, or the best of them; a
  typed seed is kept. A choice changed during a roll starts it again on the
  new ground. Beside them, the seed before (`newgame.seed-before`),
  the map's code to copy and paste (`newgame.map-copy`, `newgame.map-paste`;
  [MAPS.md](MAPS.md) "The code of a map"; pasting a map that is no island
  switches the Island rule off and says so beside Start) and the usual size, climate and
  ground again (`newgame.map-reset`). The size and climate are remembered
  with the ground (`UserSettings.LastGeneratedWidth`...).
- **The generated map's ground** (issue #892): under the climate, the
  preview framed by four rows of small pictures, one on each of its sides,
  of what that side becomes: land, sea, a river or mountains (named on
  mouse-over, `newgame.side.<side>.<kind>`; `MapCreation.LayoutPicture`
  draws them from the shapes). Under it, two more pictures: **as the seed
  makes it** (every map made before #892, the default) and a **lake in the
  middle** (a toggle). Then three sliders: **Water level** (0 to 100 %),
  **Hills** (0 to 300 m) and **Mountains** (0 to 2,000 m). Then the shape of
  the land (issue #960): sliders for **Terrain scale** (1.5 to 10 km,
  `newgame.scale`) and **Base elevation** (0 to 1,500 m, `newgame.base`;
  for every layout since #960), and two
  rows of buttons, **Coast** (beach, cliffs, rocky, inlets, `newgame.coast`)
  and **River width** (with the water, narrow, medium, wide,
  `newgame.rivers`), then **Woods** (bare, some, much, `newgame.woods`;
  issue #956) and **Nature reserves** (none, a few, many,
  `newgame.reserves`; a few by default; issue #956) and **Landforms** (off,
  on, `newgame.landforms`; on by default; issue #961: the preview shows sand,
  salt and lava). Every change redraws
  the preview; since #960 the pictures of the sea sides show the coast
  chosen. The choices are remembered with the game started; see
  [MAPS.md](MAPS.md) "Layouts of invented maps".

### Loading tips

A new game gets tips about what was just chosen (issue #646,
`Core/Setup/LoadingTips.cs`, Unity-free, `LoadingTipsTests`): first about
the kind of map (generated, with or without its road to the outside; a real
place, with or without the existing city; a saved map), then about the loaded
ruleset, then about the settings (scenario, left-hand traffic, disasters,
climate change, realistic construction, unlimited money). The ruleset's tips
are read from its data (`LoadingTipsHud.FactsOf`: its description, the
election term, whether tax rates need the assembly's vote, who owns heavy
rail and the transmission grid, the debt limit), so each region's follow its
own rules. They show in two places (`UI/Hud/LoadingTipsHud.cs`):

- under the progress bar while a real place is built, one at a time. The
  packages are not loaded yet, so these are the map's and the settings' only;
- on a card at the bottom of the city as a new game opens (never for a loaded
  save or in the scenario editor), nine seconds each. It has Next and close
  buttons and goes by itself after the last tip. It does not pause the game.

Not covered: a loading screen while the city scene itself opens (the load is one
blocking frame), tips a ruleset or package writes itself, tips about the
chosen climate, and a setting to switch the card off.

### Scenarios

The new-game screen lists the scenarios of the installed packages
(`ScenarioCatalog`), and so does Load › Scenarios, whose Play button opens
the new-game screen with that scenario selected. A scenario sets the
ruleset (the rules dropdown is disabled), the start date and the starting
money (`GameSetup.StartMoneyCents`, for the budget to read). It may also
set the calendar pace and the construction speed (issue #653): its card
shows them and the screen's buttons for what it sets are disabled (the
player's own choices come back with Sandbox, and can still be changed during
the game). The player
picks the map unless the scenario brings its own (`map`, and maybe a
starting `city`; see "A scenario's map and city" in
[RULESETS.md](RULESETS.md)). Starting calls `GameContent.StartScenario`, which imposes the
ruleset and queues the command that locks the scenario's features; the
objectives are posted to the timeline. Unlocks and objective results arrive
as notifications from the rules commands.

#### Scenario pictures

The scenarios are a row of picture tiles (issue #652): the scenario's
`picture`, or the layout of its generated map, or an icon. The name, the
region, how long it takes at 4× and the objectives (optional ones marked)
are on mouse-over, not on the tile. Clicking a tile selects it (a light
border) and shows its card below the row, with the description, the
ruleset, the start and the pace. The pictures are read once when the page
opens and kept until the game quits. See "A scenario's card" in
[RULESETS.md](RULESETS.md).

#### Career

A **Career** game (issue #647) starts with the basics open (roads, zoning,
power, water, sewers and rubbish) and locks the rest with the same features
scenarios lock (`UnlockMode.CareerUnlocks`, `RulesStateAccess.IsUnlocked`).
The milestones are data: `core.rules/career/career.toml`, named by the
`career` key of the package's manifest ([RULESETS.md](RULESETS.md) "A career
table"). Village (300
residents) opens fire and buses; Small town (1 000) police, health, primary
schools and parks; Town (3 000) secondary schools, funeral services, trams, car parks, cable
cars and the traffic and parking policies; Large town (8 000) rail, gas, telecom, heating, ferries and the tax and
incentive policies; City (20 000) terraforming, ports and the transport and other policies; Big city (50 000) metro and monorails;
Metropolis (100 000) airports. Each step also sends the state's one-off grant, a share
of the ruleset's starting cash that grows with the step (1 % at Village, 20 % at Metropolis).
The placement commands check these too, not only
the dock (`FeatureGate.Refusal`), and refuse with the residents the step needs; so does
enacting a locked policy (`EnactPolicyCommand`). Repealing a policy is never locked, and a
policy already in force stays in force. A locked tile in the dock, the tool search and the
policies panel says "Opens at Town: 3 000 residents" on mouse-over
(`FeatureGate.CareerReason`, through `GameAchievements.WhyLocked`). Once a day `CareerSystem` reads the residents and
queues a `CareerMilestoneCommand` (carrying the step's id) for each milestone reached, which opens its
features, books the grant as `grant:career_<id>` and posts one notice. Nothing is saved but the rules state, so
an old career save keeps what it had open and shows the new policy groups as open (and
schools, which were not really locked before #1583). Career
has no objectives, so it cannot be won or lost, and bankruptcy does not end it.
Scripts read the steps with `game.query("career")` ([PLUGINS.md](PLUGINS.md)).
Not covered here: the progress row and the celebration banner on the goal
card, which belong to the goal card's own work.

#### Scenario debrief

The question at a scenario's end has a **Debrief** button (issue #661,
`UI/Hud/ScenarioDebriefPage.cs`); Back returns to the question. It shows:

- **What went well** and **what failed**: each objective met, missed or not
  reached; bankruptcy; the residents against the first month on record since
  the start; whether the city ended in the red, and in how many of the closed
  months it did not (neither with unlimited money); the mayor's approval at
  the end (well from 55 %, failed under 45 %); and the disasters that struck;
- **Key moments**, oldest first: the start, objectives met and missed,
  disasters, elections, big builds, policies and unlocks (from the saved
  rules state and the chronicle), and the end. At most 30 are listed, kept in
  that order of weight. **Replay** steps through them one by one, 2.5 seconds
  each, with the date and the residents of that month; Previous and Next
  moment step by hand.

It is worked out when asked for (`Core/Rules/ScenarioDebrief.cs`, Unity-free,
`ScenarioDebriefTests`) from what the save already keeps, so nothing new is
saved. The budget's months go back three years and the residents' ten.

A key moment with a place on the map (issue #829) has its entry in the list
as a button, and Replay, Previous moment and Next moment move the camera
there (`ScenarioDebriefPage`). A policy in a named district goes to that
district (`DebriefMoment.District`); a disaster, a big build and an opening go
to the spot the chronicle kept for them (`ChronicleEvent.HasPlace`; saves
from before kept none, so those moments stay list-only). Nearly every project the
city pays for now says where it is: a road (the middle of the stretch built; parallel roads, bridges and
tunnels, decks, rebuilds and roundabouts too) and social housing as well as
buildings, stations and utilities. Elections, objectives and
unlocks have no place. Not covered: opening the debrief again after keeping on
playing, and approval at the start to compare with.

### Scenario editor

The start menu's **Scenario editor** is the new-game screen (`NewGamePage`
with `editor: true`) under another heading: pick a map the same way (a real
place, a generated map or an existing map) and press **Open in the editor**.
`GameFlow.StartGame(..., editor: true)` opens the city with
`GameSession.IsScenarioEditor` on, so terraforming, roads, utilities,
transport and zoning are free and the land-use plan can be painted.

- **A new scenario:** leave the mode on Sandbox; the city starts empty on the
  chosen map with the chosen rules and date.
- **An existing scenario:** choose Scenario and pick one. Its ruleset is
  imposed and its start date and money are used, but it is not started: its
  features are not locked and its objectives are not posted or checked, since
  the editor is where its starting point is built.

Saving in the editor writes an ordinary save game (which keeps the editor
flag, see [SAVES.md](SAVES.md)). The pause menu's **Export scenario**
(`ScenarioExportPage`, `ScenarioExporter`) writes a package instead: the
map as edited, the city as the starting state (unless "Start from this
city" is off) and the scenario file naming both; see "Exporting from the
scenario editor" in [RULESETS.md](RULESETS.md). The package lands in the
content folder, so the new-game screen lists the scenario at once, and
opening it again in the editor opens its own map and city. A scenario
that brings its own map ignores the map tabs: the card says "Own map" (or
"Own map and city") and Start / Open in the editor goes straight to it.

For developers, `-oseditor` starts with editor pricing on, and F9 then
switches it off and on (`SwitchEditorPricingCommand`). Without the switch the
key does nothing, it is not in the player's key list, and the city keeps the
mode it was opened or loaded in. A city the key was used in keeps a mark of its
own (`GameSetup.UsedScenarioEditor`, saved): a small icon beside the score,
explained on mouse-over. The score still counts; achievements do not, as
after a console tool (#1809).

### Saved games, Continue and Content

Saved games appear on the load page through `GameCatalog.ListCities`, `Open`,
`Delete` and `DeleteCity`, set by `UI/Saves/SaveGames.cs` (see [SAVES.md](SAVES.md));
scenarios will set `ListScenarios` (M3). The pause menu's Save and Load pages
use the same code. The page groups saves by city, the city saved last first:
a picture of the city, its name, residents, date and when it was saved (and
**Delete the city**, for all its saves), then its saves (Delete, Open), and **Earlier versions** behind a button
([SAVES.md](SAVES.md) "Saves of a city"). A save from before pictures shows an
empty frame and no resident count.

The start menu has **Continue** above its pages (#640, `MainMenu`): one
click opens the newest save (`SaveGames.Newest`), named under the button,
through the same `GameCatalog.Open` as the load page, so the content
pre-flight asks first when it has to. Without a save there is no button.

The start menu's **Content** page (`ModsPage`, #593) has three tabs and
opens on the first each time: **Installed** ("Open the content folder",
"Refresh", the set's health check, the package list with its category tabs,
search and filter, and whether the set will load), **Browse repositories**
(`RepositoryPanel`) and **Git** (`GitContentPanel`, "Add from git"). A tab is
built when it opens. A job started from an installed item ("Update to",
"Update now") shows its progress on the Installed tab, with the question
before a Git LFS download.

### Splash screen

Unity's "Made with Unity" screen is off (issue #830): in the project settings,
and again by `Editor/PlayerBuild.cs` for command-line builds. The game shows
its own over the start menu, once per launch (`UI/Menu/SplashScreen.cs`):
square city blocks, in the logo's isometric view and colours (issue #916).
The logo's one square of land, its soil layers in section below, grows into a
grid of five by five blocks with streets between them. The square becomes a
park in the middle, the middle block and the four beside it joined with no
streets through them, with paths, a pond and round trees; the logo's own
buildings stand in the block at its far corner. Each other block then fills
in turn, its grass first, then the streets round it, then its buildings and
round trees, the later ones several at once, and the name comes in. Once every
street is paved, five cars drive along them. The blocks are plain coloured boxes, in no one country's
style. The colours are the logo's (`Core/Setup/LogoPalette.cs`; a test keeps
them equal to `Tools/icon/draw_icon.py`'s). It lasts five seconds; at the end,
or on a click, a key or a gamepad button, only its title, status line and skip
hint fade: the city stays as the start menu's background with no cut (issue
#866). The menu's background (`UI/Menu/Backdrop.cs`) is that same grid drawn
by the same code (`UI/Menu/SplashCity.cs`) at its finished state, so a skip
first jumps the grid to it, and its slow drift (the cars driving along the
streets) carries on from the splash's last frame. Launches without a splash,
and the CI's menu pictures, show the same finished grid; it is fitted to the
window's size and shape. With **Reduced motion** the finished grid is shown
still, for about two seconds, and the background stays still. The timing and
the lines are `Core/Setup/SplashPlan.cs`; the lines are
translated and belong to no one region.

It is not shown in batch mode, in the editor or with any of the game's `-os…`
switches, so automated runs are not delayed. The exception is
`-ossplashshot file.png`, which saves a picture near the end and quits.

Not covered: sound, and the same screen for the asset editor.

### Credits

The menu's Credits page has four tabs. The first three are **Licence** (the game's `LICENSE`,
MIT), **Credits** (`Assets/ThirdParty/CREDITS.md`) and **Third-party
notices** (every licence and notice under `Assets/ThirdParty/`, headed by
its project folder, such as `ABStreet/NOTICE.txt`). A player build reads them
from `StreamingAssets/Licences`, copied there after the build (see "What a
player build carries" in [CI.md](CI.md)); the editor reads the repository's
files where they are, so there is one copy to keep up to date. The page's
own words are translated; the licence texts are legal documents and are shown
as written, one label per paragraph with rich text off. Above the tabs are
**Source code** (issue #831), which opens the repository in the browser
(the tooltip shows the address), and **Report an issue** (issue #834),
which opens a short form in place of the tabs: a title, what happened, an
optional contact and a ticked box to attach the end of the game's log (the
home folder shown as `~`). The game fills in its version and the system, and
sends the report, with no account, to the report relay at the `ReportServer`
address of `settings.json` (`Tools/report-relay`). Before sending it solves
the relay's proof of work (`Core/Reports/AltchaSolver.cs`), off the main
thread; **Send** stays greyed until the title and the description are long
enough. Reports reach a private triage repository first, so **Sign in to
follow up** still opens the Forgejo new-issue page. The notice that
the project is not affiliated with other city-building games (issue #621) is
at the top of CREDITS.md.

**When something goes wrong** (issue #1009). The same form is **Report a
problem** in the pause menu, so a player in a city need not quit to report.
One log handler (`UI/Menu/ErrorWatch.cs`) counts exceptions; at the first one
of a session a small card at the bottom of the screen says **Something went
wrong. Report it?**, with **Report**, which opens the form over anything, and
a close button; it does not stop the game, and a scripted or batch launch
never shows it. The same exception's stack trace is written five times, then
only counted, so one thrown every tick does not fill the log. The log sent
with a report is its first 60 lines (the build, the graphics card, the
packages) and its end, read by seeking from the end of the file
(`ReportDraft.LogHeadAndTail`). A player marks its session as running in its
data folder and clears the mark on quit; when the mark is still there at the
next start, the form offers to attach the last session's log too
(`Player-prev.log`), where a crash is.

The fourth, **Support the project** (issues #407, #623), shows how to donate:
the Buy Me a Coffee address with a button that opens it, a button that opens
FUNDING.md (every way to give), the Bitcoin address
(`Core/Licences/Donations.cs`), its QR code and a **Copy address** button. The
QR code is stored in `Donations.BitcoinQr` as rows of modules and drawn into a
small point-filtered texture at run time, so it stays sharp at any scale and
needs no texture asset. The game has one dark theme, so the texture has white
modules on a transparent ground, the four-module margin included (issue #865):
the content panel (`--os-panel`, a dark blue at 94 % opacity) shows through,
with no bright square. Like FUNDING.md's dark variant this is an inverted code,
which some readers do not decode (see below); the address in text under it
always works. `CreditsQrTests` checks the pixels. Both were made offline with a standard QR encoder (error
correction M) and checked to decode back to the `bitcoin:` link.
`DonationsTests` checks the address's bech32 checksum, the code's structure and
format information, that FUNDING.md and the SVGs carry the same address and
code, and that the README, CONTRIBUTING, `.github/FUNDING.yml` and
`.forgejo/FUNDING.yml` lead there.
If the address ever changes, regenerate the code and the SVGs from the new
`bitcoin:` link and update FUNDING.md.

#### The QR code in FUNDING.md, in both themes (issue #822)

FUNDING.md shows **two files of the same code**, neither with a background, so
the page shows through. The page picks one by its theme:

| File | Modules | Shown when |
| --- | --- | --- |
| `docs/images/donate-bitcoin.svg` | black (`#000000`) | the page's light theme |
| `docs/images/donate-bitcoin-dark.svg` | white (`#ffffff`) | the page's dark theme |

This is the maintainer's choice (1 December 2026). In the dark theme the code
is **inverted** (light on dark), which some wallet apps and phone cameras do
not read, so scan both themes with real apps after any change; the address in
text above the code always works. The quiet zone has no colour of its own: it
is the page around the code. A renderer that ignores the link suffixes shows
both files, and one of them is then hard or impossible to see.

Both variants come from one source: `Tools/ci/bitcoin_qr.py` reads
`Donations.BitcoinQr` and writes both files, so they cannot encode different
addresses. `--check` fails when either is out of date with the code, and CI
runs it (see [CI.md](CI.md)). The test reads both files' modules and colours,
not the script's output.

The two Markdown lines carry GitHub's `#gh-light-mode-only` and
`#gh-dark-mode-only` link suffixes, which both GitHub and Forgejo read. Nothing
in the image itself follows a theme: an SVG's own `prefers-color-scheme` rule
follows the reader's system setting, not the site's, so the picture could
disagree with the page around it.

The game's Credits page draws the code itself, not these files, and is only in
scope here if it glares too; it still draws the code black on white.

### Console

**Ctrl+Shift+C** opens and closes the console, in the menu and in a city.
Enter runs a command, Up and Down walk the history, Tab completes, Esc
closes. `help` lists the commands: `cheats`, `pause`, `speed`,
`pace day|week|month`, `date`, `notify`, `language`, `version`, `clear`,
`save`, `load`, `saves`, `autosave`, `statehash`, and the utilities'
`power`, `water` and `utility`.

- **Cheats are not chosen in the console.** `cheats` only says which cheats
  the running game has; they are chosen on the new-game screen (see "The new-game screen").
- **Commands that change the simulation go through the command queue**
  (`pace` enqueues `SetCalendarPaceCommand`); local things (game speed,
  what the menus show) change directly. Systems add commands with
  `ConsoleCommands.Register(new ConsoleCommand { Name, Usage, Help, Run })`.
- While the console or any text field has the focus,
  `ToolCoordinator.TextInputActive` is set and the tools, the camera keys
  and the speed keys ignore the keyboard.

### Map data for the place picker

Tiles come from `tile.openstreetmap.org` and place search from
`nominatim.openstreetmap.org`, both with the "OpenSquare" user agent,
tiles cached for a week, search only on Enter (at most one a second), and the
OpenStreetMap attribution on the map. That is within their usage policies
for light use; both addresses are settings, to point at other servers for
heavy use.

## The main menu's corner: new versions and support

Beside the version line at the foot of the main menu's sidebar
(`UpdateNotice`, issues #869 and #863), two icons may show, each with its
name on mouse-over:

- **An up arrow** when a newer version is out. A click opens a small card
  with the version, the first lines of its notes and icon buttons: Upgrade
  (or the release page, with the reason when this copy cannot replace
  itself), Later, Skip this version. During a download the card shows the
  megabytes so far and a stop button; when ready, Restart now and Cancel.
  What it does underneath: [UPDATES.md](UPDATES.md).
- **A heart in a hand**, once per version, after 30 minutes with a city open
  (counted on this machine, [PRIVACY.md](PRIVACY.md)). Its tooltip: "Enjoying
  OpenSquare? Support it. Free, and it stays free." A click opens the Credits
  page's Support tab; the small "x" hides it. Never during play, never a
  pop-up or a sound.

A line above them says how the last upgrade went, when there was one.
