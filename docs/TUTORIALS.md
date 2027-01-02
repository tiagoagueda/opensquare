# Tutorials

Tutorials are data in packages: a list of steps, each with text to read,
the HUD controls to light up and a condition that says when it is done.
They are played in a new city or the one on screen, kept for the player
across games and in the city's saves, and never change the simulation.
**Lessons** are short tutorials on one system (bus lines, utilities, the
budget, politics, disasters, #643). The code is in `Assets/OpenSquare/Core/Tutorials/`
(Unity-free, tested in .NET by `TutorialTests`), the in-game card in
`UI/Tutorials/TutorialHud.cs` and the list in the main menu
(`UI/Menu/TutorialsPage.cs`).

## Playing one

- **Main menu › Tutorials** lists the tutorials of the installed packages
  (newest version of each) with how far the player got. **Start** opens the
  new-game page with that tutorial chosen and the generated-map tab open
  (quick, needs no download); pick a map and press Start.
- **Quick start** on the main menu opens a new town with the first tutorial
  on ([UI.md](UI.md) "Quick start").
- **Main menu › Tutorials** lists the lessons too, under **Lessons**; they
  start a new town like the tutorials (a lesson's `needs` is not checked
  there).
- **Pause menu › Tutorials** (#642) shows the same list for the city on
  screen: **Start here** plays one in this city from its first step (one
  already running ends; its progress stays). A lesson the city is not ready
  for (`needs`) is greyed, with the reason under its name and on
  mouse-over: its `needs` does not hold, a tool it asks for is locked, or a
  command it asks for is not the player's office's to give. When this city's
  tutorial was ended or folded, a **Resume** row at the top takes it up at the
  step it stopped on. A guide page's "Play the
  lesson" starts a lesson the same way (`TutorialSession.StartHere`). The
  scenario editor has no Tutorials item.
- **New game** has a **Tutorial** choice (None by default) above the
  mode cards, so any new city, on any map, can start with one. The scenario
  editor does not offer it.
- In the city the tutorial is a card at the bottom left, above the
  toolbar, the same card the scenario's objectives and the next goals use
  ([UI.md](UI.md), "Tutorial card"): the step's title and text, a dot for
  each step (filled when done; "3 of 15" on mouse-over), and
  - **Next** on a step to read (one with no trigger);
  - **Skip step** (an arrow) on the others, which otherwise move on by
    themselves once done (an hourglass says so on mouse-over);
  - **End the tutorial**: Tutorials in the pause menu takes it up again;
  - **Restart** (from the second step on, after asking): back to the first
    step, the counts at zero; the city is left as it is;
  - **Hint** (a bulb), on a step that has one: the hint shows under the
    text when pressed, and only then (hints never appear by themselves);
  - the card's cross, which does not end the tutorial: it folds the card to a
    button that brings it back (Esc leaves the card alone). A folded tutorial
    counts what the player does but passes no step until the card is back.
    Once finished the card says so, with Restart and the cross to close it.
  The card's picture is the step's own `icon` when it has one.
  A step with a `place` puts a pointer on the map: a gold ring with an arrow
  over it, or an arrow at the screen's edge while the place is off screen.
  Clicking it flies the camera there; with `camera = true` the camera flies
  there by itself as the step begins, unless a tool is in hand.
  The card never covers what the step lights up: if a lit tile, option or
  panel lies under it, it moves to the top left for that step.

A tutorial runs in the city it was started in. Leaving the city ends it
(its progress stays in the profile). A save keeps it: loading the city
brings the card back at the same step with the same counts (see "Saves").

## Format

A package lists its tutorial files in its manifest; each file is one
tutorial, its id the file name without `.toml`:

```toml
id = "core.tutorials"
version = "1.0.0"
tutorials = ["tutorials/first-town.toml"]
```

The keys at the top of the file describe the tutorial; each `[table]` after
them is a step, in the order written. The table name is the step's id.

```toml
name = "Your first town"                 # required, English
description = "Streets, zones, power and water."
icon = "graduation-cap"                  # a glyph name; this one otherwise
order = 1                                # place in the list, lower first (100 if left out)

[welcome]
title = "Welcome"                        # optional heading
text = "Press Next when you are ready."  # required, English

[road-tool]
text = "Open the Roads menu and pick the road (key 1)."
highlight = "road.straight"              # a HUD id, or a list of them
tool = "road.straight"                   # done once this toolbar tool is on

[roads]
text = "Lay three streets."
highlight = ["road.straight", "road.curved"]
condition = "roads_built >= 3"           # done once this holds
place = "start"                          # a pointer on the map (see "Places")
camera = true                            # fly there as the step begins
hint = "Start at the end of the road out." # shown only when the bulb is pressed
icon = "construction"                    # the step's own pictogram
plan = true                              # draw the land-use plan while it shows
camera_keys = true                       # show the camera's keys as pictures
skip_if = "power_sources >= 1"           # left out when this holds as it begins
```

A lesson adds three keys at the top, and its steps may wait for a panel or
a command:

```toml
name = "The budget"
lesson = true                            # listed under Lessons; may start in a running city
panel = "economy.budget"                 # the guide page of this panel offers it
needs = "population >= 300"              # greyed in a city until this holds (not checked from the main menu)

[open]
text = "Open the budget."
tool = "economy.budget"                  # a manager panel's dock button is a tool
open = "utility-key-Power"               # or: done once this HUD panel, tab name or legend is open

[shares]
text = "Move a share."
command = "SetBudgetSharesCommand"       # done once your command of this type is applied, not refused
highlight = "#economy.budget/budget"     # any element by its name
```

- Ids (file names and step names) are lower-case letters, digits, `-` and
  `_`, at most 64 characters. The full id the profile records is
  `package/id` (`core.tutorials/first-town`).
- A step needs every one it has of `tool`, `open`, `command` and
  `condition`. A step with none of them waits for **Next**.
- `skip_if` is a condition in the same language as `condition`. The step is
  left out when it holds as the step begins (judged again after a restart, or
  when an ended tutorial is taken up again; a step on screen when the city was
  saved stays after the load). While a statistic that decides it is not known
  yet, just after a load, the card says "Looking at your city..." and lights
  nothing; after six checks, three seconds, the step shows as if it did not
  hold, and stays. So a statistic nothing measures never leaves a step out. A
  syntax error rejects the file.
- `plan` turns the Land-use plan map mode on, with its legend, when no other
  map mode than the zoning is on, and off again after the step. It stays while
  the player zones, with the zones striped over it. The player may turn it off
  or choose another map mode; one they open themselves, or pick a class of, is
  theirs and stays (`LandUseTool.ShowForLesson`).
- `{key:id}` in `title`, `text` or `hint` prints the player's key for that
  action of the key map (`{key:road.straight}`, `{key:camera.zoomIn}`), filled
  in after translating. An unknown id or a missing closing brace rejects the
  file. The arrow keys are not in the key map: write them in words.
- `open` names a HUD panel by id (`transit.lines.key`,
  `utility-key-Water`), a tab by its name (`economy.budget/treasury`: done
  when that tab shows), or `<map mode>.legend` (`power.legend`: done when
  that map mode is on).
- `command` is a command's type name (`AddBusLineCommand`), checked against
  the game's commands when the file is read, so a typo is reported. Only the
  local player's commands count. A command with a `Reason` set was refused
  and does not count; one without a `Reason` counts once applied. Two steps
  on the same command need two such commands, so a player ahead passes both;
  a step left out or skipped needs none.
- `hint`, like `text`, is translated.
- `name`, `description`, `title` and `text` are English and go through the
  translations like other package text (a package's own `languages/*.po`
  can translate them).
- Keys this version does not know are ignored. A broken file is reported
  (on the Tutorials page) and left out; the others load. The same full id
  twice keeps the first.

### What a step lights up

`highlight` names HUD elements by id; they get a gold outline
(`.os-highlight` in `Panels.uss`) while the step shows:

| Entry | Lights up |
|---|---|
| a toolbar tool id: `road.straight`, `power.connection`, `water.road` | that tool's button, and the folded menu holding it until the menu is open |
| a manager's id: `economy.budget`, `emergency` | its tile on the Manage rail, folded or not, until it is open, and then its panel |
| a submenu option id: `road.preset.avenue` | that option |
| a panel id: `politics`, `transit.lines`, `inspect` | that panel |
| `overlays`, `speed` | the overlay (map modes) button, the game speed button |
| `#` and an element's name: `#economy.budget/treasury`, `#politics.tab.policies`, `#pause.resume` | that element, wherever it is (tabs are named `owner/tab`, buttons have script names) |
| `status.money`, `status.date` and the other status bar names | that figure on the status bar |
| an id ending in `*`: `power.*` | every id it begins |
| `zone:` and a zone group: `zone:residential`, `zone:commercial` | the zoning tools of the ruleset's zones in that group, whatever the ruleset calls them |

Tool ids are the `HudTool.Id`s ([UI.md](UI.md), "Adding to the HUD"); the
`-osuitool` developer switch takes the same ids. `LearningContentTests`
checks that what the game's own lessons name exists in the code. The HUD asks
`HudRegistry.Highlight` (set by the tutorial panel) for every tool, option,
the overlay and speed buttons, so any system's buttons can be pointed at
without code.

### Conditions

The achievements' condition language ([ACHIEVEMENTS.md](ACHIEVEMENTS.md),
"Conditions"): comparisons joined by `and` and `or`. They read the rule
statistics (`population`, `buildings`, `homes`, `jobs`, `money`... in
[RULESETS.md](RULESETS.md)) and these, which tutorials add
(`TutorialStats`):

| Name | Meaning |
|---|---|
| `roads_built` | the player's streets built since the tutorial started that still stand: a drawn road or a roundabout is one, a grid one for each block side; paths, tracks, motorways and trunk roads do not count, a wide walking street does; a removed one is taken off again (a passed step stays passed) |
| `zone_cells_painted` | cells given a zone since the tutorial started (removing zoning does not count) |
| `home_zone_cells` | of those, zones for homes: the ruleset's `residential` and `mixed` groups |
| `job_zone_cells` | of those, zones for jobs: `commercial`, `industrial` and `mixed` |
| `power_facilities` | electricity facilities placed since the tutorial started (grid connections, plants, transformers) |
| `power_lines` | power lines and cables built, under roads too |
| `water_facilities` | water facilities placed (sources, reservoirs, pumps) |
| `water_mains` | water mains built, under roads too |
| `powered_buildings` | buildings with electricity now, at the last check of the networks |
| `watered_buildings` | buildings with drinking water now |
| `unpowered_buildings`, `dry_buildings` | buildings with no electricity, or no drinking water, now; like the two above, not known in a new or loaded city until time has run a moment |
| `power_sources`, `power_transformers`, `water_sources` | grid connections and plants, transformers, and water connections and sources standing in the city |
| `streets_without_power`, `streets_without_water` | streets with no cable or main under them: bought, built free or imported; not the generated map's own road, motorways, trunk roads, tunnels, tracks or paths. Not known until the map's own road is found |

The counts come from the player's commands as applied
(`CommandQueue.History`): a road refused, a zone painted where the plan
forbids it or a facility that could not be placed does not count, and nor
do commands the rules issue. They start at zero when the tutorial starts or
restarts. What is built while it is finished or ended, or before a load, is
not counted later (`TutorialLog`), though conditions on what stands in the city
see it. Steps are checked twice a second; a player ahead of the tutorial
passes every step already done at once.

A statistic nothing measures never satisfies a comparison, so a step on
it waits for Skip.

### Places

`place` points at a place on the map, found once when the step begins (so
the pointer does not wander), by `TutorialPlaces` (Unity-free, tested) from
the city's facts (`UI/Tutorials/TutorialPlaceFinder.cs`):

| Place | Where |
|---|---|
| `[x, z]` | metres from the map's centre (x east, z north) |
| `start` | where the road to the outside ends in town (its grid and water connections); the map's centre on a map without one |
| `river` | the point of the map's rivers, canals and streams nearest `start` |
| `last-road` | the middle of the last road the player built in this tutorial |
| `zone-here`, `zone-here-jobs` | 20 m beside that road, on a side where homes (or shops or industry) may be zoned, one with no zone yet if there is one |
| `power-in`, `water-in` | the grid or water connection to the outside nearest the map's centre |
| `unpowered`, `dry` | the finished building with no electricity, or no water, nearest the camera (as the problem icons find it) |

A place the city does not have (no river on this map, no road built yet)
shows no pointer, and the step works all the same. Unknown names are
reported when the file is read.

## The player's progress

Kept in `tutorials.toml` in the game's persistent data folder, beside
`achievements.toml`, never in a save:

```toml
["core.tutorials/first-town"]
state = "started"                        # started, finished or ended
step = 4                                 # the step reached, from 0
steps = 13
updated = "2026-11-28T10:15:00Z"         # real time, UTC
```

It is written whenever the step changes (written to a temporary file and
swapped in; an unreadable file is copied aside as `tutorials.toml.bad`).
A tutorial once finished stays finished, even when played again and ended
early. The Tutorials page shows "Not started", "Reached step 5 of 13",
"Ended at step 5 of 13" or "Finished".

## Saves

A save keeps the city's tutorial in the local-only section `tutorial.run`
([SAVES.md](SAVES.md)): its full id, step (its number and its id), counts,
whether it was ended or folded, and the player who saved. The step is found by
its id, so steps may be added to a tutorial; by its number when the id is gone
or the save is older (for the first tutorial of such a save, by the steps it
had then). Loading brings the card back at that step, with
the history of commands counted from the load on. A tutorial no longer
installed, one with fewer steps now, or another player's (a joiner of a
shared game) is dropped quietly. A finished tutorial is not kept. The
section is one machine's own, so the multiplayer hash leaves it out.

## The game's own

`core.tutorials` ships **Your first town** (`first-town.toml`): a welcome,
the road tool, three streets, a residential zone and a zone for jobs (with the
land-use plan drawn), a source of electricity, a transformer and the line
between them, cables under the streets, a water source, mains under the
streets, time until the first building, the electricity map mode, a population
of 50 and a closing note. A step for what the city already has is passed or
left out: a new generated map starts with a grid connection, a transformer and
a water connection, so there only the cables and mains steps remain to read,
and a town already supplied shows none of them.

## Still to do

- A tutorial map made for the tutorials (now the player picks any map).
- Highlighting areas (a block of cells to zone) rather than a point, and
  camera tours between steps.
