# Translating OpenSquare

OpenSquare is written in **British English (en-GB)**, the game's own
language. Every other language is a community file: anyone can translate the
game, or share a file of their own as a mod package. This page is for
translators; programmers adding text should read "Text" in [UI.md](UI.md).

**Translations of the base game come from contributions on Weblate**
(issue #594):
[translate.tiagoagueda.com/projects/opensquare](https://translate.tiagoagueda.com/projects/opensquare/).
Sign in, pick a language (or start one), and translate in the browser; your work
reaches the game through the repository on its own (see "How Weblate is wired"
below). How complete a language is depends only on those contributions, and no
language is promised. A translation never blocks a build or a release: each
release ships what Weblate has at the time, with no completeness gate. What is
not translated shows in English, and so does an entry the game cannot use
(see "Broken entries").

Editing PO files by hand, as the sections below describe, is for mod packages
and your own personal files, not for the base game's files.

## How it works

- Translations are **gettext PO files**, the most common format for open
  translations. Edit them in [Poedit](https://poedit.net), Weblate, Lokalize or
  any text editor.
- The English text is the key (the `msgid`). A text you have not translated
  yet shows in English, so a half-done file is still usable.
- One file per language, named with its code: `pt-PT.po`, `fr-FR.po`,
  `pt-BR.po`. A file for the bare language (`pt.po`) serves every region with
  no file of its own; a regional file only needs the texts that differ.
- `Assets/StreamingAssets/Languages/opensquare.pot` is the **template**:
  every text of the game, generated from the code. Start a translation from it.
  It also holds the names and descriptions of the game's own assets (from
  every `assets/*/asset.toml` in `Assets/StreamingAssets/Packages`) and
  achievements (the files their manifests list under `achievements`).

The game reads a language from these places, later ones winning text by text:

1. the game's own files, `<game>/OpenSquare_Data/StreamingAssets/Languages/`;
2. the `languages/` folder of each installed package: those of the game
   being played first, in load order, then the others (see "Translating a
   package" below and [MODDING.md](MODDING.md)). A package's file translates
   its own text first and only fills gaps in the game's;
3. the player's own files, `<persistent data>/Languages/`. On Windows that is
   `%USERPROFILE%\AppData\LocalLow\<company>\OpenSquare\Languages`.

Each file is read whenever the language is loaded (at each game start, and
when packages come or go), but parsed only once per session while its text
stays the same (#1030); a file you change while the game runs is parsed
again the next time it is read.

Choose the language in **Settings > General**, or in the console
(Ctrl+Shift+C) with `language pt-PT`. `language` alone lists what can be chosen.

The settings list every language that has a file, but one can be chosen only
once at least half its texts are translated (#1509, `Translations.MinimumShare`):
translated entries (a `msgstr` in every plural form, not `#, fuzzy`) over the
entries of `opensquare.pot`, or over the file's own entries where there is no
template. A language below that is greyed, its share on hover; a regional file
(`pt-BR.po`) counts with its base language's (`pt.po`). English and the made-up
test language can always be chosen, and so can the language in use, whatever
its share. The console's `language <code>` switches to any language that has a
file, so you can try yours from the first text. Each file is counted once while
its size and time written stay the same.

## Start a language

For a package or a file of your own (for the base game, start the language on
Weblate). With the .NET 10 SDK (no Unity needed), from a clone of the
repository:

```
dotnet run --project DotNet/OpenSquare.I18n -- update pt-PT --name "Português"
```

This creates `Assets/StreamingAssets/Languages/pt-PT.po` with every text, the
header filled in (language, its own name, its plural rule) and empty
translations. Run the same command later to bring the file in step with new
texts: your translations are kept, new texts are added, removed texts are kept
at the end as `#~` lines so no work is lost.

Without the repository: copy `opensquare.pot` from the game's
`StreamingAssets/Languages` folder, rename it `<code>.po`, open it in Poedit
(which fills in the header and plural rule when you pick the language) and
save it in your `<persistent data>/Languages` folder. The game lists it at the
next start.

The header matters:

```
msgid ""
msgstr ""
"Language: pt-PT\n"
"Language-Name: Português\n"
"Content-Type: text/plain; charset=UTF-8\n"
"Plural-Forms: nplurals=2; plural=(n != 1);\n"
```

`Language-Name` is the language's name in itself, shown on the settings page.
`Plural-Forms` is the [gettext plural rule](https://www.gnu.org/software/gettext/manual/html_node/Plural-forms.html);
if it is missing, the game uses the usual rule for the language.

## What to translate, and how

**Placeholders.** `{0}`, `{1}` are values the game fills in: a city name, a
number, a date. Keep every one, in any order your language needs:

```
msgid "Brush {0}: each step moves {1} for {2}."
msgstr "Pincel de {0}: cada passo move {1} por {2}."
```

`{0:N0}` and similar keep their format part. A literal brace is written `{{`.

**Plurals.** Counted texts have a singular, a plural and one `msgstr[n]` per
form of your language:

```
msgid "{0} household"
msgid_plural "{0} households"
msgstr[0] "{0} agregado"
msgstr[1] "{0} agregados"
```

A form may leave out `{0}` ("one household") but may not add placeholders.

**Contexts.** The same English can mean two things. A `msgctxt` line tells
them apart and each gets its own translation:

| Context | Used for |
| --- | --- |
| `unit` | Unit symbols around a number: `{0} km`, `{0} ft`, `{0} km/h`. Change only if your language writes them differently |
| `month`, `weekday` | Month names and short day names |
| `date` | The order of a date's parts, e.g. `{0} {1} {2} {3}` is weekday, day, month, year: write `{0}, {1} de {2} de {3}` for "qui, 1 de janeiro de 2026" |
| `settings tab` | A tab of the Settings page whose word also means something else ("Accessibility" is a map lens too) |
| `verb` and others | Added by programmers where a word is ambiguous |

**Notes for translators** appear as `#.` lines above a text (Weblate shows
them beside the text), and `#:` lines say which file
uses it. Read them: they say what a short text is and where it shows, and what
each `{0}` holds. A flag `max-length:14` means the text should be at most 14
characters; Weblate checks it as you type.

**Pictures.** Weblate may show a screenshot of the screen a text appears on
(see "Screenshots on Weblate" below). Not every text has one: the pictures
come from the game's scripted tour of its screens.

**Numbers** follow your language's style on their own (decimal comma,
thousands separator), from the language code. Units follow the player's
metric or imperial setting; translate only the symbols if needed.

**For programmers: units** (issue #776). No text writes a unit beside a
number, in a translation or not: `DisplayUnits` writes it and the finished
value goes into the text's `{0}`. It has `Length`, `Height`, `Elevation`,
`Kilometres`, `StripWidth`, `Area`, `SurveyArea`, `Volume`, `Speed`,
`WindSpeed`, `Flow`, `SmallFlow`, `Mass`, `Millimetres`, `Depth`, `RainRate`,
`Temperature`, `PricePerArea`, `PricePerMass`, `CentsPerPlaceDistance` and
`PerHundredLength`; add one there for a new kind of figure. A text kept in the
saved game (a proposal's title) keeps the figure as a value
(`LocalText.Area`, `Length`, `Height`, `Speed`, `Volume`, `Millimetres`,
`SmallFlow`, `Wind`) so it is written in the reader's units. The catalogue
writes a facility's or pipe's size in its name from its own figures
(`FacilityType.ShownName`, `LineType.ShownName`). A box a player types into
reads the same units (`DisplayUnits.TryParseHeight`,
`DistanceEntryMetres`). Units both systems share here (µg/m³, W/m², dB, W,
kW, MW, kWh, kV, MVA, bit/s) are written as they are.

`UnitsTests` (in `OpenSquare.I18n.Tests`) fails on a translatable text, or
an untranslated string in `UI/` or `Presentation/`, that writes a unit
itself. A line that rightly keeps one says why in a `// units-ignore: reason`
comment on it or on the line above. Kept metric: the developer console (its
commands are typed in metric), the debug overlays, and the asset editor with
its checks (asset files are written in metric). Not checked: names and
descriptions inside content packages, which are the package's own (the
European pack's speed limit signs read km/h; some station and block names
there give a length in metres). The game converts the lengths in such names
to the player's units where it shows them (`NameUnits.Shown`, see
[ASSETS.md](ASSETS.md), "Units in names"), and the package check warns about
a unit it cannot read.

**Style.** The interface is pictogram-first: most text is tooltips, menus and
messages. Keep translations about as short as the English; buttons have little
room. Use the informal or formal register your players expect, and keep it
the same across the file.

## Writing notes for translators (for programmers)

Every text a translator sees has the English and nothing else, unless you add
something. A text of one or two words, and a text with a `{0}`, is where a
translator is most likely to guess wrong. Write a note above the call:

```csharp
// TRANSLATORS: the Grid button of the road tool, a noun (a street grid), not the verb.
Ui.Text("Grid");
// TRANSLATORS: {0} is a city name, {1} a number of residents; shown in the load list.
Translations.T("{0}: {1} residents", name, people);
```

- **Say what it is and where it shows**: "button", "column head", "tooltip of
  the bus stop tool". One sentence.
- **Say what each `{0}` holds** (a name, a count, a date, a length already with
  its unit), and whether a number can be 1.
- **Name the word's sense** when it has several: grid, deck, line, order,
  gauge, junction, load.
- The note is the comment line or lines directly above the call (or above the
  `[Localised]` field or argument), starting `// TRANSLATORS:`. It reaches the
  template as a `#.` line when you run `extract`.
- **Length.** Where space is truly tight (a badge, a column head, a stamp), add
  `max-length N` to the note: `// TRANSLATORS: max-length 14; button`. The
  template gets the flag `max-length:14`, and Weblate warns a translator whose
  text is longer. Use it only where the room is fixed; a tooltip is not. It
  counts characters, and `lint-notes` reports an English text that already
  breaks its own limit.
- **A context (`TC`, `[Localised("verb")]`) is a last resort.** It changes the
  text's key, so every translation of it is lost on the next merge and
  translators must start again. Use one only when the same English means two
  different things in the game; for anything else write a note.

**The check.** `dotnet run --project DotNet/OpenSquare.I18n -- lint-notes`
lists the texts that have a placeholder, or are at most two words, and have no
note (a context counts as one). Since #870 every such text has one: the
baseline `DotNet/OpenSquare.I18n/notes-baseline.txt` is empty, so the .NET tests
fail on any new text without a note. Write the note with the text. The count is
printed at the top. Package files (assets, achievements, transport types,
holidays) get a generated note and need none by hand.

**The notes written in #870 are a first pass.** The 4,451 texts that had none
got a note from a script that read the code around each text: the kind of place
(button, tooltip, row, console output, asset check, message), the screen's
class, the icon or element name beside it, and what each `{0}` is given
(`DisplayUnits.Money(...)` is "an amount of money"). They say where a text
shows and what it holds, but not which sense of a word is meant. When you
touch a text, improve its note by hand (the sense of "grid" or "line", whether
a number can be 1). The script is not kept in the repository.

## Glossary: European Portuguese (pt-PT)

Terms settled by the maintainer (issue #452). Use them everywhere in `pt-PT.po`
so the same thing always has the same name.

| English | pt-PT | Notes |
| --- | --- | --- |
| host (multiplayer) | anfitrião | Also for the verb: "Host a game" is "Ser anfitrião de um jogo". A repository's or server's host (Git LFS) is "alojamento" or "servidor": not the multiplayer sense |
| lobby (multiplayer) | sala | "Lobby the state" (asking the state for something) is another sense: "fazer pedidos ao Estado" |
| office (a position a player holds) | cargo | "o cargo de presidente", "não compete ao seu cargo" |
| office or department (of the municipality: a department or portfolio, including the budget's departments) | pelouro | "definida pelo pelouro do trânsito", "o pelouro do urbanismo" (planning), "Pelouros: a sua parte do orçamento", "o pelouro dos transportes". A firm's or other non-municipal department stays "departamento"; an office as a room in a building stays "escritório" or "gabinete" |
| district (a player's district) | bairro | Never "freguesia"; a real Portuguese freguesia, the civil parish, stays "freguesia" |
| AI mayor | presidente virtual | Plural "presidentes virtuais" |
| pounds (of a canal, between locks) | patamares | |
| vent (of a volcano) | cratera | |
| not sandboxed (C# plugins) | não isolado | "plugin não isolado", "código C# não isolado". The sandbox game mode is "modo livre" |
| permission | autorização | Plural "autorizações"; feminine: "a autorização", "esta autorização" |

## Check your file

Look at it in the game: switch to your language, and also try
`language qps-ploc` in the console. That made-up language shows every
translated text accented and in brackets, so anything still in plain English
is a text the game forgot to send to translation (please report it).

Before offering a file, run the checks:

```
dotnet run --project DotNet/OpenSquare.I18n -- check
```

They report missing or extra placeholders, unmatched braces, plural forms that
do not match the plural rule, a broken rule, and a `Language` header that does
not match the file name. For language files these are lines starting with
`warning:` and do not fail the command (it fails only on the code's side:
hard-coded text and a stale template). Fuzzy entries (`#, fuzzy`) are not used
by the game until you remove the flag.

### Broken entries

When the game loads a language it leaves out every entry with different
placeholders from the English (a plural form may drop one, never add one), an
unmatched brace in a text it fills in, or the wrong number of plural forms. That
text shows in English (or as an earlier file in the load order translates it),
the rest of the file works, and the log names each entry left out. A
`Plural-Forms` header that cannot be read is replaced by the language's usual
rule.

## Share it

- **For the base game: on Weblate.** Translate at
  [translate.tiagoagueda.com/projects/opensquare](https://translate.tiagoagueda.com/projects/opensquare/).
  A new language is started from the template there ("Start new translation").
  Weblate's checks (placeholders, plurals) run as you type, so problems are
  caught at the source, and the project's instructions on Weblate say how the
  game likes to be translated. A wrong or odd translation is fixed there too,
  and so are choices of words (the glossary above).
- **As a mod package**: put the file in your package's `languages/` folder
  (`languages/pt-PT.po`). For a language the game does not have yet it
  translates everything; for one it has, it fills only the texts the game's
  own file leaves untranslated, unless an entry is flagged `#, override` and
  the package is part of the game. Packages that are not part of the base
  game are translated by their authors, not on the game's Weblate project.
  The base game's own packages need nothing of their own: their asset names
  and descriptions are already in the game's template.

## Translating a package

Every package, the game's own and yours, follows one rule (#821): **every
text a package shows is written in English in its content**, and every
other language is optional. A text with no translation shows in English, so
a package with English only is complete.

- **English in the content.** Names, descriptions, categories, scenario
  objectives, tutorial steps, ruleset and policy names, notices, plugin tool
  names and panel text, labels: write them in English in the `.toml` and
  `.lua` files. The English is the key (`msgid`) of every translation, so a
  package written in another language has no text anyone else can
  translate. The manifest may say so with `language = "en"` (any English
  code); another language there is refused.
- **Other languages in `languages/<code>.po`**, one gettext file each, named
  like the game's (`pt-PT.po`, `pt.po`, `fr.po`). Each text falls back on its
  own: the player's regional file (`pt-PT.po`), then the base language
  (`pt.po`), then the English in the content.
- **`languages/en.po` only corrects wording.** Changing an English text in
  the content changes its key and loses its translations; an `en.po` entry
  changes how it reads in English instead. It may only touch the package's
  own texts.
- **Your text is yours.** The game looks a package's name, description,
  achievements, tutorials, scenarios and plugin panels and tools up in that
  package's own files first, so another package cannot change their wording.
  Elsewhere (and for the game's text) the files share one table: a package's
  entry only fills a text nobody else translated, and replaces another's
  translation only when it is flagged `#, override` and the package is part
  of the game. When the same English means something else in your package,
  write a different English text.
- **Not the trust and consent prompts.** The words that decide whether code
  runs (the C# permission card, "Trust this signer", the signature, C# and
  compatibility badges and their explanations) come only from the game's own
  files and the player's community folder, never from a package, gap or
  `#, override` (#1060): otherwise a package could word them to mislead. A
  package file's entry for one of them is left out with a warning in the
  log. The list is `Translations.Guarded`, and `GuardedTextsTests` keeps it
  complete.
- **Where it shows.** From the moment the package is installed: the Content
  page, the new-game screen (scenarios, tutorials), the pre-flight dialog and
  in the game. A repository index may carry translated names and
  descriptions too (see "Repositories" in [MODDING.md](MODDING.md)).
- **Display only.** Translations never reach the simulation, saves or the
  multiplayer hashes, so each player sees their own language in the same game.

An example, a package of benches with Portuguese:

```
someone.benches/
  manifest.toml            name = "Benches", language = "en"
  assets/bench/asset.toml  name = "Park bench"
  languages/pt.po          msgid "Park bench"  msgstr "…" (the Portuguese)
  languages/pt-BR.po       only what Brazil says differently
```

### Tools

`osi18n` (`dotnet run --project DotNet/OpenSquare.I18n -- ...`) works on a
package folder or `.osmod`; it needs no copy of the game's repository:

| Command | What it does |
|---|---|
| `package-template PACKAGE` | writes `PACKAGE/languages/<id>.pot`, every text the package shows, with where it comes from (the game reads only `.po`, so the template can stay in the package) |
| `package-update PACKAGE CODE [--name "Native name"]` | creates or refreshes `PACKAGE/languages/CODE.po` from the package's texts, keeping what is translated |
| `package-check PACKAGE` | checks that the texts are English and each `.po` is sound: placeholders, plural forms, markup, size; exits 1 when the package is not in English |

What counts as a text: the manifest's `name` and `description`, and every
string value of the keys `name`, `description`, `title`, `text`, `message`,
`body`, `label`, `tooltip`, `summary`, `hint`, `caption`, `objective`,
`notice`, `subtitle` and `button` in the package's `.toml` files and, as
literals (`title = "Still no buses"`), in its `.lua` files. Text a script
builds at run time is not found: write it whole, with `{0}` for what
changes (plugin panels take `args`).

The same checks run in `ossign check` (a package that is not in English is
an error, a broken translation a warning), in the game's package
verification, and in the asset editor, which will not pack a package that
is not in English. Run `ossign check` in your content repository's CI.

### Limits

A package's language files are untrusted, so the game reads at most 64 of
them, each up to 2 MB and 20 000 entries, and texts up to 4 000 characters.
It leaves out an entry with placeholders the English does not have (no
format-string tricks) or rich-text markup the English does not have
(`<color>`, `<size>`), and ignores a package file's `Plural-Forms` for the
game's own text. The log names each entry left out.

## How Weblate is wired

Set up 27 November 2026 (issue #32), the same way as the Postulo project on the
same server:

- **Project** `opensquare`, **component** `game`: Weblate's copy of this
  repository's `main` branch, with `Assets/StreamingAssets/Languages/*.po` as
  the translations and `opensquare.pot` as the base for new languages.
  Language codes are written `pt-PT` (BCP style), matching the file names.
  Lines are not wrapped (`po_line_wrap` 65535), so Weblate's commits change only
  the lines that changed.
- **Into Weblate:** a webhook on the Forgejo repository (Settings > Webhooks,
  `https://translate.tiagoagueda.com/hooks/gitea/`, push events) makes Weblate
  pull after every push. Code changes bring only the new template
  (`opensquare.pot`); merging it into each language is Weblate's job, with
  the add-on "Update PO files to match POT" (`weblate.gettext.msgmerge`) on the
  component. After each push it merges the template into the language files,
  so new texts reach Weblate with nothing done by hand (seen on 7 December
  2026, when a push brought 185 new texts).
- **Out of Weblate:** Weblate commits translations an hour after the last
  change and pushes them, as the `weblate` account, to the `weblate` branch,
  then opens (or updates) a pull request into `main`. Review it like any other,
  and **merge it with a merge commit, never squash or rebase it**: Weblate
  rebases its own commits on `main`, and if they reach `main` as new commits
  instead, its history and `main` diverge. Its next rebase then conflicts in
  the `.po` files and Weblate locks the component, so nobody can translate
  until it is reset (this happened with #843 on 3 December 2026). Its commits
  only touch `*.po` files, whose problems are only warnings in CI.
- **If the pull request conflicts** (a `.po` was changed on `main` outside
  Weblate): resolve in favour of Weblate's translations, and Weblate rebases on
  the next pull. Or, on Weblate, *Repository maintenance > Reset* to throw its
  pending changes away (only if nothing there is worth keeping). Feature work
  does not edit `.po` files, so this should not happen.
- **If Weblate says the component is locked** ("This translation is currently
  locked", an alert about a failed rebase): its pull request was most likely
  squashed. Compare its `weblate` branch with `main`
  (`git diff origin/weblate origin/main -- Assets/StreamingAssets/Languages/`).
  If `main` already has everything, *Repository maintenance > Reset* and then
  *Unlock* on the component; nothing is lost. If not, merge `weblate` into
  `main` first.
- **A new language started on Weblate** arrives as a new `.po` without a Unity
  `.meta` file; Unity writes one the next time the project is opened, and it
  should be committed with the merge.

### Weblate settings to fill in by hand (#870)

These are in Weblate's own settings and are the maintainer's to apply; the
repository holds the content:

- **Glossary.** `docs/weblate-glossary.csv` holds the game's terms (district,
  zone, grid, segment, junction, transit line, landmark, deck, gauge...) with
  what each means here. Import it in the project's *Glossary* (Manage >
  Glossaries > Import); per language, add the settled translation (the pt-PT
  table above is the model).
- **Source links.** In the component `opensquare/game`, *Settings > Version
  control > Source code links* (`repoweb`): the Forgejo address of a file and
  line, `https://<the Forgejo address>/<owner>/opensquare/src/branch/main/%(file)s#L%(line)s`
  (the host and owner are those of the repository's own web address).
- **Translation instructions.** *Project > Settings > Translation instructions*
  (or the component's): say that `#.` notes explain each text, `{0}` stays
  as it is, and the glossary decides the words.
- **Screenshots.** The upload above, after a HUD run on a machine with Unity.

### Screenshots on Weblate

Weblate can link a picture to the texts it shows (project, "Screenshots").
They are made from the scripted HUD run (`Tools/hudrun/screens.ps1`, issue
#870), not by hand:

- Each `shot` step writes the picture and, beside it, `name.texts.txt`: every
  label and button on screen, and the tooltip of each shown element, one per
  line. It is written by `HudScript` in the game.
- `Tools/weblate/upload_screenshots.py` matches those texts to the template.
  A text without a placeholder matches its message exactly; one with a
  placeholder ("Welcome to Lisbon") is matched to its pattern ("Welcome to
  {0}"), so it is a best effort. What matches nothing (a name from a saved
  game) is left out. The same English in two contexts links both.
- It then uploads each 1920x1080 picture, or replaces the one of the same name,
  and links the messages. The source language is English (en-GB), so there is
  one set of pictures, not one per language.

```
python3 Tools/weblate/upload_screenshots.py --pictures Logs/screens/pictures --dry-run --verbose
WEBLATE_TOKEN=... python3 Tools/weblate/upload_screenshots.py --pictures Logs/screens/pictures
```

The dry run prints the mapping and sends nothing. The real run reads its key
from the environment variable `WEBLATE_TOKEN` and nowhere else: it takes no key
on the command line and reads no file, and never prints it. Use a project
key that is limited to screenshots, not a translator's or admin's. Run it by
hand after a HUD run, not on every push; the tool's test
(`python3 Tools/weblate/test_upload_screenshots.py`) uses a fake server and
needs no key, and runs in CI with the `ci-tools` check of `Tools/ci/check.sh` (#870). If the source language is not `en_GB` on the server, pass
`--source-language`.

## For maintainers

- `dotnet run --project DotNet/OpenSquare.I18n -- extract` rewrites the
  template from the code. Run it after adding or changing text; the test
  `dotnet test DotNet/OpenSquare.Pure.sln` fails while it is out of date,
  or on hard-coded text. Commit the template only: do not edit or `update` the
  base game's `<code>.po` files in feature work.
- Problems in a language file are warnings: `check` prints them (CI has a step
  that shows them), and neither the tests nor a release wait for them.
- Releases ship whatever Weblate has merged; there is no completeness gate.
- `... -- update <code>` refreshes a language file after the template changes,
  for package and personal files.
- `... -- audit` lists word-like strings in the code that are neither
  translated nor clearly technical, to look over by hand.
- `... -- lint-notes` lists the texts that want a translator note and have
  none; `--write-baseline` rewrites the list of the ones excused. Run
  `extract` after merging branches that add texts: the tests fail on a text
  with no note (the baseline is empty since #870; `--write-baseline` still
  exists for a deliberate exception).
