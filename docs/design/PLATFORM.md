# PLATFORM group: donations, upgrade check, Weblate help, street lamps

Design note for #863, #869, #870 and #1146 (phase 3 of the medium wave, #1161). Read against main at 72eac80d. Nothing here is built yet.

## 1. Where things stand

**Donations (#863).** Most of the base is there. `Core/Licences/Donations.cs` holds `BuyMeACoffeeUrl`, `FundingPageUrl`, the Bitcoin address and its QR modules. `UI/Menu/CreditsPage.cs` has the "Support the project" tab (`AddSupport`, reachable with `-osuipage credits -osuitab support`). `FUNDING.md` has the two channels and a short "Where the money goes" section, but it says only "to the maintainer" and has no thank-you. `docs/OUTREACH.md` already answers "Where does donated money go?" in its FAQ. `release_notes.py` already writes a thank-you line and the Support links from `.forgejo/FUNDING.yml` into each release's notes, so that part of the issue is done. Missing: any pointer from the main menu or after play, and a Support section on the site, the itch page and the README (the site generator reads `docs/OUTREACH.md`; `docs/ITCH.md` holds the itch text).

**Upgrade check (#869).** The issue says "nothing exists"; that is half out of date. Releases now exist: `release.yml` publishes on a `v*` tag, with a Windows zip and a Linux tar.gz, each with its SHA-256 in the notes, as a GitHub Release on the mirror plus a Forgejo release that links to it (`docs/CI.md`, "Releases"). Every release is published as a normal release, never a pre-release, even with a suffix such as `-alpha`. So the issue's "its attached player archives ... are the download" is wrong: the archives live on GitHub, and the Forgejo release only links to them. Also, there are no signature files: `ModSigning` signs mods, not players. `BuildInfo` (`Core/BuildInfo.cs`) gives the build's `Version`, `Commit`, `IsRelease` and `UserAgent`. `SystemHttp` (`Core/Terrain/Import/SystemHttp.cs`, curl first, `HttpClient` as fallback, size limit, https-only redirects) is the one way the game reaches the web, behind `IHttpTransport` so tests never touch a network. `UserSettings` holds every server address as a setting. `docs/PRIVACY.md` lists every request the game makes and says "Nothing at start": a launch check changes that sentence. Missing: the check, the notice, the setting, the installer, the updater.

**Weblate help (#870).** The extractor supports `// TRANSLATORS:` notes and `msgctxt` (`DotNet/OpenSquare.I18n/StringScanner.cs`, `Template.cs`). Counted in `opensquare.pot` today: 11,001 messages (the issue says 8,764), 100 with a `msgctxt`, about 2,350 lines of `#.` notes. The notes are mostly dates, holidays and asset descriptions, so the share of UI texts with a note is much lower than it looks; measure it with the check below before claiming a number. `TRANSLATING.md` says notes appear as `#.` lines but not how to write one, and its "How Weblate is wired" has nothing on screenshots or the glossary. There is a pt-PT glossary in the docs but none on Weblate. HUD pictures already exist in CI: `Tools/hudrun/screens.ps1` plays scripts and uploads the `hud-screenshots` artifact (1920x1080 and 1366x768) from `unity.yml`. They are not tied to texts.

**Street lamps (#1146).** `CrossSection.Unlit` is a bool, default false, so every road is lit. `CrossSection.Lit` is `!Unlit && Lanes.Count > 0 && Network == Road`. The supplement toggle is `RoadSupplement.StreetLights` (`Core/Roads/Lanes/RoadSupplements.cs`), applied to a stretch by `SetPieceFeatureCommand`. `RoadTool.Street.KeepingLamps` keeps lamps off on an upgrade. The lamps and tunnel lights are drawn by `Presentation/Sky/StreetLampPresenter.cs`, one decision per segment (`section.Lit`). The same bool feeds the simulation: `Simulation/Roads/StreetLighting.cs` builds a `StreetLightMap` (32 m cells, lit and unlit metres) that crime and night walking read. Saved per segment in `core.junctions` (version 8 added "lamps off"; the section is at version 11 now). `OsmStreetTags` reads `highway`, `lanes`, `tunnel` and more, but nothing reads `lit`. Placement of lamps within a road is settled and out of scope (`FurnitureSiting`, #1132, #1152; lamps no longer stand in lanes).

## 2. Per issue

### #863 Donations: visible, not pushy. Effort S

*Player sees.* After a first session of 30 minutes of play, once per version, a quiet line appears on the main menu's next visit, never during play: a small heart icon with the tooltip "Enjoying OpenSquare? Support it". Click opens the existing Credits "Support" tab. A tiny "x" hides it for good (setting `SupportHintDismissed`), and a new version shows it once more. No pop-up, no sound, no counter. Nothing is gated behind a gift, and the line says so on mouse-over ("Free, and it stays free").

*HUD.* The main menu's sidebar (`MainMenu.cs`, beside the version line) for the icon; the Credits Support tab is unchanged apart from a "where the money goes" paragraph. This follows the pictures-first rule: an icon, with text only on hover.

*Underneath.* Pure presentation. `UserSettings` gets two fields: playtime accumulated in whole minutes (`PlayMinutes`, written when a city closes or the game quits, not on a timer) and `SupportHintVersion` (the version for which it was last shown or dismissed). The decision is a small plain C# class (`SupportHint.ShouldShow(minutes, shownVersion, buildVersion)`) with tests. No save format change, nothing in commands, nothing in multiplayer (settings are per machine, never in the city).

*Elsewhere.* `FUNDING.md`: expand "Where the money goes" (servers, Weblate hosting, store fees later, time; honest that it goes to the maintainer) and add a thank-you. `docs/OUTREACH.md`: one new "Support" paragraph that the site generator can render; `site/build.py` adds a Support section from it; `docs/ITCH.md` and the README get the same text (the README's text is checked by `github_readme.py`, so run its test). Release notes already carry the links.

*Cost.* None on frame time; a few bytes in settings. Honest note: the hint reads playtime, which is a form of local tracking; it stays on the machine and is never sent (say so in `PRIVACY.md`).

### #869 Upgrade check at launch. Effort: check and notice S/M; installer L

Two parts with different risk. I propose to split them, and the second waits (section 6).

**Part A: the notice (S/M).**

*Player sees.* At launch nothing waits. A few seconds later, if a newer version exists, a small badge appears on the main menu (an arrow-up icon beside the version line). Hover: "Version 0.2.0 is out". Click opens a card: version, the first lines of the release notes, and three icon buttons with hover labels: Download (opens the release page in the browser), Later, Skip this version. Later asks again after 7 days or the next launch after that; Skip stays quiet until a newer version appears. In Settings > General: a toggle "Check for new versions" (on by default for a release build; always off for a dev build, `BuildInfo.IsRelease` false, and off when `-os...` scripted switches run so CI and screenshots never touch the network).

*What a check sends, exactly (to be written in `PRIVACY.md` and the toggle's tooltip).* One HTTPS GET to the latest-release address, with the `User-Agent` every request carries (`OpenSquare/<version> (+<project address>)`). Nothing else: no player id, no system details, no cookie, no list of packages. The server sees the player's IP address as any web server does. The address is a setting (`UpdateServer`), like the map servers, so a player or a mirror can change it. The answer is cached on the machine and asked at most once a day. A failed or slow request (8 s limit) is silent.

*Which source.* The Forgejo releases API, as the issue says: `.../api/v1/repos/tiagoagueda/opensquare/releases/latest`. It needs no login, and the page and notes are on Forgejo; the zip link inside it points at GitHub. The release address is moving with the rename (#867 is done; check the constants use the current one) and `BuildInfo.ProjectUrl` already holds the base. Pre-releases are skipped, which today means none exist; a setting "also tell me about test builds" is cheap but not needed for alpha (the rehearsal uses a pre-release on purpose, so the rule is tested).

*Underneath.* Plain C# in `Core/Updates/` (new): `ReleaseInfo` parser (JSON to version, notes, URLs; strict limits on size and length, since the answer is untrusted text and shown as plain text, never rich text), `VersionOrder` (semver with suffixes: `0.1.0-alpha.2` < `0.1.0` < `0.1.1`), `UpdateCheck` (uses `IHttpTransport`, so tests use a scripted transport, as `GeofabrikSourceTests` does) and `UpdateState` kept in `UserSettings` (`LastCheckUtc`, `SkippedVersion`, `RemindAfterUtc`, `CheckForUpdates`). A background thread, never the main one; the result is picked up by `MainMenu` on a later frame. Not in saves, commands or multiplayer. Multiplayer already compares builds in the handshake; the notice says nothing about it.

**Part B: upgrade from inside the game (L, risky).** A downloader with progress, SHA-256 check against the value in the notes, and a small updater executable that swaps the folder after the game quits and starts it again, with rollback. Things the issue skips and which decide the design:
- There are no signatures on players. A checksum read from the same server as the zip proves only that the download was not corrupted, not that it is ours. Real verification needs a detached signature (an Ed25519 key kept offline, the public key compiled into the game; `ModSigning` is a model) added to `release_publish.py`.
- Three platforms, three replace-and-restart steps; only Windows is a tested build today, Linux is "tried on one distribution", and macOS has no build at all.
- Installs the game does not own (itch app, Flatpak, a distro package) need detection; a portable zip in a folder the user cannot write to needs a message.
- It is code that replaces code. It deserves its own threat review (`claude-security`) before it ships.
Recommendation: part B is a later milestone; part A already removes the pain (a click to the right page) for the alpha.

*Cost.* One request a day, a few hundred bytes. No frame cost; the settings file gains five fields.

### #870 Weblate: context, notes and screenshots. Effort: notes and check S/M; screenshots M/L

*What a translator gets.* For each text: a note saying what it is and where it shows; a context where the English is ambiguous; a length hint where space is tight; a screenshot of the screen; and, once per project, the glossary and instructions on Weblate.

*Notes in code (M, mechanical, many files).* Add `// TRANSLATORS:` notes and `msgctxt` where needed, in this order: one- and two-word texts, button and tool labels, texts with placeholders (what each `{0}` holds), then the ambiguous words the issue lists (grid, deck, line, order, gauge, junction). Never touch `.po`. A context changes the key, so each addition loses the existing translations of that text on the next merge. So: add a context only when the English truly means two things, and otherwise use a note. State this in `TRANSLATING.md`.

*Check in the extractor (S).* `osi18n lint-notes` (a new command in `DotNet/OpenSquare.I18n/Program.cs`, tested in `OpenSquare.I18n.Tests`) lists texts that have a placeholder or at most two words and no note, and prints the count. First as a warning, with a baseline file listing today's texts without a note, so new ones fail the .NET tests while the old ones are worked off. The baseline shrinks as the notes are written (this avoids a flag day).

*Length hint (S).* A comment form `// TRANSLATORS: max-length 14; button` that the extractor turns into the PO flag `max-length:14` (Weblate checks it). Only for the dozen places where space is truly tight (toolbar tooltips are not; badges and column heads are).

*Screenshots (M/L).* Weblate's screenshot API takes a picture and links it to the source strings it shows. Mapping needs to know which texts a picture holds. Two ways:
1. Have the scripted HUD run (`Tools/hudrun`) log the texts it shows: UI Toolkit labels carry their final string; the reverse lookup string to msgid is possible for texts with no placeholders, and fuzzy otherwise. Cheap, partial, honest.
2. Give each screen a list of msgids by hand. Accurate, rots.
Recommended: option 1, with the English-only language, run from a manual workflow (not on every push) that uploads to Weblate with a token from a secret (never the translator key; a key limited to screenshots). A tool `Tools/weblate/upload_screenshots.py` with a dry-run test against a fake server, in the style of `test_release_publish.py`.

*Weblate settings (S, no code).* Source links to Forgejo, the component's instructions, a glossary of game terms. Done by the maintainer or through the API when he asks (the key is in his vault; never in the repo). `TRANSLATING.md` gets the writing guide and a copy of the glossary list.

*Cost.* No game cost. Template grows by a few hundred lines of notes; CI cost of the check is milliseconds.

### #1146 Street lamps: automatic by default. Effort L

*Player sees.* Every road has a lamp setting with three values: Lit, Dark, and Auto (a bulb with an "A"). A new road in the road tool shows its setting beside the preset before drawing, as a small three-state icon in the road tool's options row; the preset's default is the starting value (Auto for motorways, trunk, rural roads, tracks and gravel; Lit for streets and avenues; dark for none). Auto means lit where the road passes through built or zoned land, within a junction or interchange, or in a tunnel, and dark in open country. At night, a motorway runs dark between towns, with only the cars' headlights, then lit at an interchange and through a town. As houses are built beside a rural road, its lamps come on there, with no action by the player. In the supplement panel (`RoadSupplements`) the lamp toggle becomes the three-state control, and the area tool or the panel can set a whole route in one command.

*Regions.* Default per class is data in the ruleset, not code: some countries light whole motorways (parts of Belgium, the Netherlands, many Gulf states), others light almost nothing (most of rural North America, Australia, Africa). A ruleset gives a lamp rule per `RoadClass` (`Local`, `Collector`, `Arterial`, `Rural`, `Motorway`, `Footway`, `Trunk`): Lit, Auto or Dark; the game's default is the table above. The same class may differ by country: that is exactly what a ruleset is for (see `docs/RULESETS.md`).

*Underneath, simulation.* The city's lamps feed crime and night walking through `StreetLightMap`, so the Auto answer must be deterministic and the same on every machine in multiplayer. Therefore it is computed in the simulation side, never in the presenter:
- `CrossSection.Unlit` (bool) becomes `Lamps` (`LampChoice`: Auto, Lit, Dark), with `Unlit` kept as a computed read for old code. The section's `Lit` stays the answer for roads fixed Lit or Dark; for Auto it asks `LampCoverage`.
- `LampCoverage` (new, plain C#, `Core/Roads/`) turns one segment and its surroundings into a list of lit intervals along the segment. Inputs: the segment's curve, its tunnel spans, the nodes at its ends (an arm count of 3 or more, or a link road, counts as a junction; lit within about 60 m of it, a ruleset value), and a coarse "built or zoned" grid. That grid is the same 32 m cell size as `StreetLightMap`, filled from `Zoning` and the building footprints, so no new scan is needed: a rural road is lit in a stretch if that cell, or one beside it, has a zone or a building. Small hysteresis (lit stretches shorter than 40 m are merged, dark gaps shorter than 60 m are filled) so a lone farm does not make a flicker of lamps.
- `StreetLighting.Map` (`Simulation/Roads/StreetLighting.cs`) uses the intervals instead of one bool per segment. Its cache key gains the zoning version, so a new house re-evaluates only on the next change, never every tick. `StreetLampPresenter` reads the same intervals, so the picture and the crime effect agree.
- A command `SetLampChoiceCommand` (Auto/Lit/Dark for a list of segments or a route), through the existing `SetPieceFeatureCommand` path (`PieceFeatureCommands.cs`); undo goes through `NetworkEditUndo`. It is the player's, so multiplayer replays it like any command.
- Save: `core.junctions` section version 12 adds one byte per wired segment (the choice). Older saves load with every road `Lit`, which is exactly what they had: no old city changes. A new city's roads get the preset's default. (Note this means a loaded v11 city keeps lamps along its motorways; a one-time "set whole city to Auto" action in the road panel offers the change. See choice 2.)
- Import: `OsmStreetTags` reads `lit` (`yes`, `no`, `automatic` and `limited` read as Auto, `24/7`, `sunset-sunrise` as Lit) into `OsmStreetProfile.Lit`; `OsmStreetSections` writes it into the cross-section. Missing: the class default. Importing also helps the real import stress test (#1098, 78 km of Lisbon): most OSM roads carry `lit` in well-mapped regions (Europe) and almost none in others, which is why the class default must stay sensible without it.

*Night view.* The glow and pools are already shader-driven (`LampGlow`, `LampPool`). What is needed is the dark side: dark stretches get no pool and no head, and cars' headlights carry more. Check `Presentation/Traffic` for headlight strength at night first; if it is weak, raise it only when the nearest lamp is far, in the shader, not per car.

*Cost.* Coverage is computed per segment when the network or zoning changes, not per frame: one pass over a segment's samples every 8 m, against a cell lookup. A 78 km import is about 10,000 samples. Save size: one byte per wired segment, about 1 % of the roads section. Presenter cost drops on big cities, since fewer lamps are drawn in open country (that is a gain: the lamp instancing is today a visible share of the road presenter's work on an import).

*Test.* `LampCoverageTests` over every preset and both traffic sides; a coverage case for a town on a motorway, an interchange and a tunnel; the junction grid (`-osjunctiongrid`, #1122) rerun for the rural kinds as the issue asks, with `-osjunctionkinds` and a count of lamps per cell (a new line in its report).

## 3. Order and dependencies

- #863 stands alone and goes first (smallest).
- #869 part A and #870 share one thing, the settings and documentation edits, and the release flow: both need a published release to test against. The rehearsal of the first public release (#1005) should come before the first real check goes out; until a release exists the check finds nothing, which is fine.
- #870's notes (the long part) do not conflict with anything and can run in parallel with all of them; its check and baseline must land before the note-writing so new texts do not grow the baseline.
- #1146 touches road code that other lanes of this wave touch: `RoadSupplements.cs`, `CrossSection*.cs`, `RoadTool.*`. It should merge early, or its lane should be told which files others may not edit.
- `docs/PRIVACY.md` is edited by #869 (and one line by #863); add sections, do not rewrite.

## 4. Proposed lanes

| Lane | Model | Issues | Owns |
| --- | --- | --- | --- |
| A. Lamps | Opus | #1146 | `Core/Roads/Lanes/CrossSection*.cs`, `RoadSupplements.cs`, new `Core/Roads/LampCoverage.cs`, `Core/Roads/Osm/OsmStreetTags.cs`, `OsmStreetSections.cs`, `Simulation/Roads/StreetLighting.cs`, `JunctionSaveSection.cs`, `Commands/PieceFeatureCommands.cs`, `Presentation/Sky/StreetLampPresenter.cs`, `Presentation/Tools/RoadTool*.cs` (the lamp control only), the ruleset road-lamp data and its tests; docs: a section in `ROADS.md`, a line in `SAVES.md`, `RULESETS.md` |
| B. Update check | Sonnet | #869 part A | new `Core/Updates/`, `UI/Menu/UpdateNotice.cs`, the General settings tab (`SettingsPage.General.cs`) for the toggle, `UserSettings.cs` fields, tests; docs: `PRIVACY.md` section, `COMMANDS.md` if a switch is added |
| C. Translator help | Sonnet | #870 (notes, check, length hints, docs, upload tool) | `DotNet/OpenSquare.I18n/*`, `Tools/weblate/`, `docs/TRANSLATING.md`, the note comments across `UI/` and `Presentation/` (comment-only edits, no logic) |
| D. Support | Sonnet | #863 | `UI/Menu/MainMenu.cs` (the icon), `CreditsPage.cs`, new `SupportHint.cs`, `FUNDING.md`, `docs/OUTREACH.md` and `ITCH.md` text, `site/` |

Lane C's comment-only edits overlap with every UI file other lanes edit. To keep lanes apart: C writes notes only in files no other lane of the wave lists as owned, in the order the coordinator gives, or after the wave merges. B and D both edit `MainMenu.cs` and `UserSettings.cs`: have D go first, or merge B and D into one Sonnet lane (they are both small). I propose to merge them: **Lane B+D, one Sonnet lane**, and keep three lanes in all.

## 5. Choices for the maintainer

1. **Upgrade scope.** (a) Part A now (check, notice, link to the release page), self-upgrade later (recommended). (b) Both parts, with signatures, in one go. (c) Nothing until the first public release. Trade-off: (a) gives alpha testers the key value for a small cost; (b) is the issue as written but is a security-sensitive installer on three platforms.
2. **Old saves and lamps.** (a) An old city keeps every road lit, and the road panel has a "set the whole city to its roads' defaults" action (recommended). (b) Convert every old road to the new default when loaded. Trade-off: (a) never surprises a loaded city; (b) is simpler but darkens roads players built lit.
3. **Default for Auto on trunk roads.** (a) Auto, with a ruleset able to say Lit (recommended). (b) Lit. Trade-off: (a) matches the issue and most countries; (b) is safer for dense regions but gives the dark-road effect only on rural roads.
4. **Donation hint.** (a) The menu icon after 30 minutes of play, once per version (recommended). (b) No in-game hint, only the existing Credits tab and the web pages. (c) Also a line in the pause menu. Trade-off: (a) is findable without nagging; (b) is quietest; (c) risks feeling pushy mid-play, which the issue rules out.
5. **Screenshots on Weblate.** (a) Automatic mapping from the scripted HUD run, partial, with a manual workflow (recommended). (b) A hand-kept list per screen. (c) Skip screenshots for now: notes and the check give most of the value. Trade-off: (a) is the best effort-to-value; (b) is accurate but rots; (c) is cheapest.
6. **Check on by default.** (a) On in release builds, one clear line on first launch's settings and in `PRIVACY.md` (recommended). (b) Off until the player turns it on. Trade-off: (a) means testers hear about fixes; (b) is the strictest reading of "no network until asked", but few would ever see an update.

Decided without asking: the lamp rule data in the ruleset (not code); the 30-minute limit and once-per-version for the hint; weekly reminder for "Later"; contexts only for real double meanings; part A reads Forgejo releases and links to GitHub downloads, as the CI already publishes.

## 6. Milestones and what to leave out

- **#863: M14.** Small, no risk, and it should be in the first alpha.
- **#1146: M14.** It is a visible bug-like gap in the junction grid and a real realism win; the largest item here and the one lane that needs Opus.
- **#869: split.** Part A (check and notice) belongs in M14, or even M13.5, since the alpha's first testers need to be told of fixes; it costs little. Part B (self-upgrade) stays in M15, behind signing and the other platforms' builds.
- **#870: split.** The notes, the check, the length flag and the docs belong in M14 (translators on Weblate are working now, and each missing note costs a wrong translation). The screenshot upload and a full note pass over all 11,000 texts can wait for M15; the baseline makes the second safe to do slowly.
- **Left out entirely for now:** an opt-in "test builds" channel; an in-game donation of any kind (no new channels, per the issue); per-region lamp colour (sodium vs LED) and dimming at night (nice, but a separate rendering issue); hand-made screenshots.

## Decided (maintainer, 15 December 2026)

These answers settle the choices above; where they differ from a recommendation, they win.

- #869: check + notice AND self-upgrade, both in M14 (not the recommendation). Self-upgrade needs signed players (#2050, done: [UPDATES.md](../UPDATES.md), "Signatures") and the Linux build path.
- #869: update check on by default in release builds, with a switch to turn it off.
- #1146: old saves keep their lamps; a one-click action applies the new defaults.
- #863: a menu icon after 30 min of play, once per version.
- #1146: trunk roads Auto (lit through towns); a ruleset may say Lit.
- #870: Weblate screenshots mapped from the scripted HUD run.
