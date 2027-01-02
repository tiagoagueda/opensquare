# The game guide

The guide is a book of short pages, one for each manager panel, map mode and
main mechanic, written as data in packages. Each page has a picture, a few
short paragraphs and a small table of the numbers that matter. Numbers that
the region decides (the election term, the debt limit, who sets taxes) come
from the city's ruleset, so a page says what is true in this city. The code is
in `Assets/OpenSquare/Core/Guide/` (Unity-free, tested in .NET by
`GuideTests`) and `UI/Guide/`. The design is in
[design/LEARNING.md](design/LEARNING.md) (#673).

## Reading it

- **The "?" in a panel's header** (beside the pin) opens that panel's page.
  Map mode legends have one too. The button is hidden while no loaded page
  explains the panel.
- **Guide** in the pause menu opens the contents with a search box.
- **The tool search** (Ctrl+F) finds pages too, in its "Guide" group.
- The guide opens in the **left slot** (the same place as the selected card),
  so the panel it explains stays open on the right. Back, forward and the
  contents are in its header. Links in the text and the "See also" row at the
  foot open other pages.
- When a lesson explains the same panel (#643), **Play the lesson** is the
  first thing on the page, with a graduation cap. Lessons are tutorials with a
  `panel` key ([TUTORIALS.md](TUTORIALS.md)); a game without lessons shows no
  button.
- The search finds a page by title, keyword and text, in the player's language
  and in English, with the tool search's rules (every word must be found; case
  and accents do not matter; a title that starts with the words comes first).

## Writing pages

A package lists its pages in its manifest, one file each:

```toml
guide = ["guide/budget.toml", "guide/loans.toml"]
```

The page's id is its file name without `.toml` (lower-case letters, digits,
`-` and `_`). A page file:

```toml
title = "The budget"
summary = "Where the money comes from and where it goes."
keywords = ["tax", "money", "income"]
panels = ["economy.budget"]
related = ["loans"]
picture = "coins"
order = 10

[[section]]
title = "Taxes"
text = "Taxes are set by {rule:tax_approver}.\nSee [loans](loans) for borrowing."

[[section.figures]]
label = "Debt limit"
value = "{rule:debt_limit}"
```

| Key | Meaning |
|---|---|
| `title` | Required, at most 120 characters. |
| `summary` | A line under the title and in the contents. |
| `keywords` | A word or a list the search finds the page by. |
| `panels` | HUD panel ids this page explains: its "?" opens it. A map mode's legend asks by its lens id (`power`, `zoning`), so list that too. |
| `related` | Ids of pages to read next, shown as buttons at the foot. |
| `picture` | A glyph name (as `icon` in tutorials); an open book otherwise. |
| `order` | Place in the contents, lower first; 100 when not given. |
| `[[section]]` | `title` (optional) and `text`, then `[[section.figures]]` tables of `label` and `value`. |

- A line break (`\n`) in `text` starts a new paragraph.
- The only markup is `**bold**` and `[words](page-id)`. Anything else, tags
  and web addresses included, is shown as written: a package's text never adds
  a link out of the game.
- A page needs a `summary` or a `[[section]]` with text. At most 40 sections
  and 40 figures a page, 6 000 characters a text, 64 entries a list.
- A panel finds its page by `panels` first, then by a page whose id is the
  panel's id. Pages of different packages share one guide; a link by id finds
  the first package's page of that name (`package/id` names one exactly).
- Every string (`title`, `summary`, `text`, `label`) is English and
  translated through the package's own language files like other package text.
  Keep `value` short.
- A page's numbers are checked against the code by whoever writes it; name the
  constant in a TOML comment, so a later change can be found.

### Ruleset placeholders

`{rule:name}` in any text is replaced with the city's own value. The list is
fixed (`GuideFacts.Names`); a name that is not in it stays as written and the
loading log says so.

| Placeholder | Reads as |
|---|---|
| `{rule:election_term}` | "4 years", or "no fixed term" |
| `{rule:debt_limit}` | "1.5 times a year's revenue", or "no limit" |
| `{rule:tax_approver}` | "the mayor" or "the assembly's vote" |
| `{rule:heavy_rail_owner}` | "the state" or "the city" |
| `{rule:power_grid_owner}` | "the state" or "the city" |
| `{rule:ruleset_name}` | the ruleset's name |

They are the facts the loading tips read (`LoadingTipsHud.FactsOf`).

`{key:id}` is the key in force for an action of the key map (`KeyMap`), as in
lessons ([TUTORIALS.md](TUTORIALS.md)): write it instead of naming a key.

## Panels that ask for a "?"

A manager panel calls `frame.SetHelp()` once, after making its frame
(`PanelFrame.SetHelp(string panelId = null)`; the frame's own id when null).
`GuideTests` fails for a manager panel in `UI/` that does not, and, once
`core.guide` is in the checkout, for one with no page that lists it under
`panels`. The ids today:

`economy.budget`, `economy.economy`, `city.problems`,
`city.options`, `districts.compare`, `planning.districts`, `emergency`,
`transport.lines.panel`, `people`, `city.repairs`, `city.preparedness`, `statistics`,
`notifications`, `city.tourism`, `weather.forecast`, `calendar`, `politics.panel`,
`politics.team`.

Left without a page on purpose (`GuideTests.NoPage`): chat, the players list,
"Since you last played", the year in review, the scenario editor and plugin
panels. Map mode legends ask by the lens id for each lens they show. The treasury and the district comparison ask for their parent's page (`economy.budget`, `districts.compare`); viewpoints and the markers window have none yet.

## Code

- `GuidePage`, `GuideCatalog` (`Build`, `Find`, `ForPanel`, link checks),
  `GuideText` (paragraphs, bold, links), `GuideFacts` (the placeholders),
  `GuideHistory` (back and forward): `Core/Guide/`.
- `GuideSearch` (title, keyword and text through `HudSearch`): `UI/Guide/`,
  Unity-free.
- `GuideHud` (the loaded pages, the city's facts, `Open`, `OpenForPanel`),
  `GuidePanel` (the window), `GuideLessons` (finds a page's lesson): `UI/Guide/`.
- `TomlLite` reads `[[section]]` and `[[section.figures]]`: arrays of tables,
  one level deep.
- Pages are read once for each game started, and drawn only while the guide is
  open. A page is a few hundred labels (a paragraph is a row of words, so bold
  and links sit in the line); nothing runs while it is closed. Nothing is saved.
