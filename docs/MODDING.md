# Packages, scripts and rulesets

How content and rules reach the game. The decisions behind this are in
[ROADMAP.md](ROADMAP.md) ("Mod packages" and "Plugin scripting").

## Packages (`.osmod`)

Every mod, and the game's own content, is one package: a zip file named
`<id>-<version>.osmod` with a `manifest.toml` at its root. During
development a package can also be a plain folder with the same layout.

```toml
id = "tiago.lisbon-metro-stations"   # lower-case, reverse-name style
name = "Lisbon metro stations"
version = "1.2.0"                     # semantic versioning
game = ">=0.4, <0.6"                  # compatible game versions (default "*")
api = "1"                             # plugin API version, if it has scripts
kind = ["assets", "lua"]              # assets, lua, csharp (default assets)
category = "transport"                # Content page tab(s); see "Categories" below
thumbnail = "thumbnail.png"           # Content page picture; see "Listings" below
country = "PT"                        # the place its assets are made for: an ISO code or a rail region (asset checks)
rulesets = ["rulesets/portugal.lua"]  # Lua rulesets it provides
economy = ["economy/goods.lua"]       # goods and industries it adds
fiscal = ["economy/fiscal.lua"]       # fiscal profiles: fees, transfers, grants, bank terms per ruleset
services = ["services/health.lua"]    # public service categories and types (see design/SERVICES.md)
utilities = ["utilities/power.lua"]   # utility line and facility types, each with its menu family (see design/NETWORKS.md "Utility types as package data")
scenarios = ["scenarios/river-town.lua"]  # Lua scenarios it provides (a scenario may bring a map and city, see RULESETS.md)
governance = ["governance/portugal.lua"]  # government hierarchies (see GOVERNANCE.md)
policies = ["policies/transport.lua"]     # policy definitions (see POLITICS.md "Policies")
plugins = ["plugins/hello.lua"]       # general Lua plugins, run in load order (see "Plugins")
roads = ["roads/presets.toml"]       # road and railway presets (see "Road and rail presets")
blueprints = ["blueprints"]          # blueprint files, or folders of them (see "Blueprint files")
parallel_templates = ["parallel"]    # parallel-network templates, files or folders of them (see "Parallel template files")
transport = ["transport/depots.toml"]  # car parks, depots, stations, ferries, airports... (see "Transport types")
dock = ["hud/dock.toml"]              # build dock categories, tabs and where tools go (see "The build dock")
assemblies = ["bin/Heavy.dll"]        # trusted C# plugin code; implies kind csharp (see "Trusted C# plugins")
replaces = ["tiago.old-stations"]     # packages whose assets it takes over in saves (see "Replaces" below)

[dependencies]
"core.rail" = ">=1.0"
"someone.station-props" = "^2.1"

[conflicts]
"other.metro-overhaul" = "*"
```

- **Ranges** follow Cargo: `*`, comparators joined by commas
  (`>=0.4, <0.6`), `^2.1` (compatible: below 3.0.0; for 0.x the minor is the
  breaking part), `~1.2` (patch updates), `=1.2.3` (exact). A bare version
  means `^`. Pre-releases only match ranges that name one.
- **Replaces** (`replaces`, #921, `ModManifest.Replaces`): the packages
  whose assets this one takes over, for an author who splits, merges or
  renames packages. Saves keep each asset as the FNV-1a hash of
  `<package>/<asset>` (`AssetCatalog.KeyOf`). When a save names
  `old/x`, `old` is not loaded and an active package that replaces `old` has
  an asset `x`, the save uses that asset: `AssetCatalog` maps the old key
  and full id to it, and the building, service building and placed-asset
  save sections turn the old key into the new one as they read it
  (`AssetCatalog.Canonical`), so the next save stores the new key. While
  `old` itself is loaded its own assets win. When several active packages
  replace `old` and have an `x`, the first in load order wins; the
  mapping depends only on the package set, so every machine in a
  multiplayer game makes the same one. Opening a save that names `old`,
  the pre-flight switches on, in its place, the installed packages that
  replace it and hold an asset the city uses (`ModPreflight.ForSave`,
  `assetKeys`), and says so: a package split in two loads only the parts
  the city needs. The keys come from the save's `content.usage` section
  (version 2 lists every asset key the city's buildings, service
  buildings and placed assets use); an older save gives its placed assets'
  keys, read from the `assets.placed` section without loading it
  (`ModContentUsage.AssetKeysOf`). A save that says neither gets every
  replacing package. Each value is a package id; a package
  may not replace itself, and only the game's own packages may replace a
  `core.*` one. Per-asset aliases (#920) are meant to sit next to this
  (`AssetCatalog.AddAlias`), checked before it. To redraw one real
  landmark of a package that holds others (the shipped pieces of a bridge
  in `core.landmarks-portugal`), a located asset names what it stands in for
  instead: `[location] stands_in_for` (#977, docs/ASSETS.md "Standing in
  for a shipped landmark"), which changes what a real map places, not what
  a save loads.
- **Achievements**: packages carry no achievements flag. Each achievement
  declares which kinds of packages it allows; a resolved set reports the
  kinds loaded beyond the game's own (`ModResolution.ModdedKinds`, `None`
  for an unmodded game). A package defines achievements in TOML files listed
  under `achievements = ["achievements/city.toml"]`; the format, the
  conditions and how they are tracked are in [ACHIEVEMENTS.md](ACHIEVEMENTS.md).
- **Tutorials**: one TOML file per tutorial, listed under
  `tutorials = ["tutorials/first-town.toml"]`: its steps, what each lights
  up on the HUD and when it is done. See [TUTORIALS.md](TUTORIALS.md).
- **Career**: one TOML file listed under `career = ["career/career.toml"]`,
  the steps of a career game: what opens at how many residents, and the
  state's grant for each. See [RULESETS.md](RULESETS.md) ("A career table").
- **Guide pages**: one TOML file per page of the in-game guide, listed under
  `guide = ["guide/budget.toml"]`: a title, short sections, figures, and the
  panel it explains. See [GUIDE.md](GUIDE.md).
- **Translations**: every text a package shows is written in **English** in
  its content; other languages are optional gettext PO files in `languages/`
  (`languages/pt-PT.po`), and `languages/en.po` may only correct the English
  wording. A text with no translation falls back on its own: regional file,
  base language, English. They count from the moment the package is
  installed (Content page, new-game screen, pre-flight) and in the game,
  after the game's own files and before the player's community files; a
  package's own text is looked up in its own files first, and its entries
  never replace the game's or another package's translation unless flagged
  `#, override` (`PackageTranslations`, `PackageLanguages`). The manifest may
  state `language = "en"`; a package that is not in English (another
  `language`, or texts with no Latin letters) fails `ossign check`,
  verification and the asset editor's pack. Template, update and check
  tools (`osi18n package-template`, `package-update`, `package-check`) and
  the limits: "Translating a package" in [TRANSLATING.md](TRANSLATING.md).
- **Where packages are found**: the game's own in
  `StreamingAssets/Packages` (folders in the editor, packed into `.osmod`
  files by every player build), community packages in
  `<persistent data>/Mods`. Ids starting with `core.` belong to the game's
  own packages, which load without being switched on: a `core.*` package
  found anywhere else (the content folder, from git, a repository or a
  copied file) is left out and reported (`ModSigning.DropForeignCore`,
  #1047), and the git installer refuses one.
- **Players see "Content"**: the main menu entry, its page and the new-game
  side panel call packages *content* (maps, buildings, vehicles, rules and
  plugins), not mods. The on-disk folder stays `Mods` and code keeps the
  `Mod*` names, so existing installs and saves need no migration; the
  Content page's "Open the content folder" button opens it.
- **Categories** (`category`, `ModCategories`): the Content page's
  *Installed* tab (the one it opens on) shows one
  tab per category with its package count, "All" first, and the new-game
  side panel counts what will load the same way. The values are `maps`,
  `buildings`, `vehicles`, `transport` (roads, rail, ports, airports:
  stations, depots, track and quay pieces, overhead lines), `props` (street
  furniture, trees, signs, people), `sounds`, `rules` (rulesets, government,
  goods, fiscal profiles), `scenarios`, `plugins` and `other`; anything else
  is an error. Give one string, or a list with the main category first for
  a mixed package (`category = ["buildings", "props"]`); it then shows under
  each. A package that declares none is sorted by what it contains: a
  `map.json` makes it a map; `scenarios`, then `rulesets`, `governance`,
  `economy` or `fiscal` make it Scenarios and Rules; `plugins`, C#, or Lua
  with nothing else make it a plugin; its assets count by `type` (`vehicle`,
  `prop`, `transport`, every other type a building), the largest share first
  plus any other with at least a quarter of them; an `audio.toml` adds
  Sounds; nothing recognised is Other. The game's own packages declare
  theirs, set by their generator scripts in `Tools/assets/`.
- **Search and origin** (#408, `ModListFilter`): above the tabs, a search
  field filters as you type (every word must appear in a package's name,
  id, author or description, ignoring case; at most 200 characters are
  used), and an origin choice shows *All origins*, *Core* (the game's own
  packages) or *Custom* (community packages, whether put in the content
  folder, installed from a repository or from git). Both combine with the
  tabs, the tab counts follow them, an empty result says so, and the
  choices are kept while the game runs, like the last tab. Each community
  item says where it came from: "content folder", "repository" or "git".
  The status line under the list only gives the outcome ("N packages will
  load" or "This set cannot load: ..."); the load order goes to the log
  (and the troubleshooting report). The new-game side panel shows counts
  only, so it has no search.
- **Listings** (#404, `PackageListItem`): each package on the Content page
  shows a thumbnail and a compatibility badge against the running game.
  - *Thumbnail* (`thumbnail`, `ModThumbnail`): a path inside the package to
    a PNG or JPEG, 16:9 (within 2%), at most 640×360 and 512 KB, at least
    160×90. A package without one, or with one that breaks these rules or
    is missing, shows a placeholder icon for its main category; a path
    that is not a `.png`/`.jpg`/`.jpeg` or leaves the package is a manifest
    error. The asset editor renders `thumbnail.png` when it packs, unless
    the manifest names a picture of another name (see ASSETS.md).
  - *Badge* (`ModCompatibility`), worst first: **Incompatible** (the `game`
    range excludes this version across a breaking release, i.e. a new
    major, or a new minor while the major is 0, or the package needs a
    newer game; or its `api` is not one this build has), **Missing
    dependencies** (a dependency is not installed, not at a version in
    range, or cannot load itself, checked with the resolver on the
    dependencies alone), **Untested on this version** (the range ends
    before this version but on the same compatibility line, such as
    `<=0.2.1` on game 0.2.3: `VersionRange.IsOutgrownBy`), **Compatible**.
    A package installed at several versions shows its best version's badge.
    The reasons are the badge's tooltip and, unless compatible, are listed
    under the description. The badge does not change what loads: the
    resolver still keeps to declared ranges, so an untested package does
    not load until its author widens the range. Each package is checked on
    its own; whether the enabled set loads together is the status line
    under the list. The repository browser (#362) shows the same item for
    what a repository offers. Still to do: letting players load untested
    packages anyway.
  - *Verified compatibility* (#409, `ModVerification`,
    `Core/Modding/ModVerification.cs`): the badge above only repeats what
    the manifest declares. "Check" on an item loads the package against
    this build: its manifest (game range, plugin API, dependencies against
    what is installed), every file the manifest lists being there, road
    and rail presets the game would take (built as `RoadPresetLoader` builds
    them, #1681: one it would leave out fails the package, with the loader's
    sentence), every `assets/<id>/asset.toml` parsing with its model
    present, the road presets that decks (#1681) and blueprints (#1711) name
    being the package's own, the game's or a dependency's (a warning in the
    log, not a failure; a blueprint's road that brings its own cross-section
    needs none), and Lua plugins calling only `game.*` functions this game has
    (`ModVerification.LuaGameFunctions`, kept in step with
    `Scripting/LuaSandbox.cs`; comments and strings are ignored). The
    result is kept in `<content folder>/verification.toml`
    (`ModVerificationStore`) for that package version, its content hash
    (`ModContentHash`) and the game version, and a second badge says where
    the claim comes from: **Verified** (with the date and what was checked
    on hover), **Failed check** (the reasons under the description) or
    **Declared** (compatible by its manifest, never checked here). A
    changed file or another game version makes the result stale, and the
    badge goes back to Declared until the check runs again. `ossign check`
    runs the same verification (without dependencies), so CI and repository
    maintainers get it headless. The Lua half (`Scripting/LuaContentVerification.cs`,
    registered with `ModVerification.Register`) reads the package's
    rulesets, scenarios, governance hierarchies and policies as a game
    start does, with the packages it depends on, each in its own sandbox
    with `game.command` refused, and keeps nothing (the hierarchies loaded
    before are put back, `GovernanceCatalog.Isolate`). C# assemblies are
    read from their metadata, never loaded or run (`AssemblyReferences`, a
    bounded reader of the TypeRef, MemberRef and AssemblyRef tables): every
    type and member they use from an `OpenSquare*` assembly must exist in
    this game (`ModVerification.GameTypes`, by reflection over the
    assemblies loaded now; an assembly the game has not loaded is not
    checked); a damaged or hostile file is refused, not trusted. The asset
    editor runs the check before it packs and does not pack a package that
    fails it. *Simulation tick* (Unity only, `Scripting/PackageSimulationCheck.cs`):
    puts the package's content in force as a game start does
    (`GameContent.StartResolved`: rulesets, assets, presets, catalogues,
    policies, Lua plugins) with the core packages and its dependencies, makes
    a throwaway entity world with every game system (simulation, commands,
    scripting) on an empty flat 1 km map, and runs N ticks (300 by default)
    with the clock set so a new year (so a month and a day too) starts half
    way, so the day, month and year hooks run (#592), collecting exceptions,
    errors the systems log and plugin hooks that fail. The same run without
    the package goes first, and what fails there too is not counted. A
    trusted C# plugin's code runs too (#592): its plugins start in the
    check's world (`TrustedPlugins.Load`), the systems they add tick with
    the game's, and what `OnLoad` or those systems throw fails the check.
    The code is not sandboxed, so it runs only when it would load in a game
    on this computer (signed by a key you trust and allowed), or when you
    ask with `-osruncsharp` (an author checking an unsigned build); the
    check's log says whether it ran. It is
    slow next to the load checks, so it runs only from its test
    (`PackageSimulationCheckTests`), the editor menu *OpenSquare >
    Packages > Check a package…* and headless:
    `Unity -batchmode -quit -projectPath . -executeMethod OpenSquare.Editor.PackageCheckMenu.RunFromCommandLine -ospackage PATH [-osticks N] [-osruncsharp]`
    (exit 0 passed, 1 failed), never on install, and refuses in play mode
    (it replaces the content in force; afterwards no game is loaded). An
    assembly it loaded stays loaded in the editor until scripts reload. Not
    covered: a dependency's C# code, presentation,
    and what only a built city reaches (an empty map
    has no roads, buildings or people for content to act on); `ossign`
    cannot run it (no Unity). *Repository results*: a repository can
    publish its own signed check per version in the index (see
    "Repositories", `verified`); a check run here wins. Members
    used on generic instantiations (`List<T>.Add`, a game's generic type)
    are read through their TypeSpec signatures (GENERICINST of a TypeRef;
    other TypeSpecs, such as arrays, are not followed). After an install or
    update from a repository or git (manual, at game start, or from the
    pre-flight), the package is checked by itself the next time the
    Content page fills (`ModsPage.VerifyWhenShown`, `ModVerificationJob`,
    #1092): its files are read on a worker thread, so the page does not
    stop, and only the Lua check, which needs it, runs on the main thread
    once they are read. Until then a line at the top of the page says what
    is being checked; then it says what was checked and what failed, and
    the badges show it.
- **Troubleshooting** (#406, `ModDiagnostics` in `Core/Modding/ModDiagnostics.cs`,
  drawn by `UI/Menu/ContentHealthView.cs`): the Content page opens with a
  *Content health* panel for the enabled set (the game's own packages plus
  the enabled ones, as a game start would resolve them).
  - *Problems* are structured (`ModProblem`): a kind (incompatible or
    untested game version, unsupported API, missing dependency, dependency
    version, dependency that cannot load, declared conflict, overlapping
    content, broken file, plugin error, content error, set cannot load), a
    severity (error: it or the set does not load; warning: it loads, but
    something of it is left out or replaced), the packages involved and
    one-click fixes (`ModFix`): *Disable* (it, plus the enabled packages that
    need it, since a disabled package still loads while an enabled one
    depends on it; never a core package), *Get* a dependency (opens the
    content folder, or what `ContentHealthView.GetDependency` installs
    from), *Keep* one of overlapping packages (turns the others off). Each
    listed package also gets a health badge (problems as its tooltip) and a
    *Dependencies* fold-out: what it needs and which version is used, what
    needs it, and what stops working without it.
  - *Overlaps* (`ModOverlaps`): content ids provided by several packages,
    with the winner (the last in load order). Assets, achievements and
    plugins are named `package/id` and cannot overlap; road and rail presets
    can (their top-level tables). An overlap is a problem only between two
    community packages: replacing the game's own preset is what such a
    package is for. Other content can add a source with
    `ModOverlaps.Register`. Lua-registered ids (goods, services, rulesets)
    are not read statically; their loaders' errors come in as content errors.
  - *Errors of the last game* (`ModRuntimeErrors`): `GameContent.StartGame`
    attributes the load errors of rulesets, goods, assets, presets,
    achievements, services and plugins to the package whose id starts the
    message, and a plugin's calendar hook that fails is recorded under its
    package. Not saved; cleared when the next game starts.
  - *Safe mode* turns off every community package (kept to restore), and
    *Find the culprit* (`ModBisect`) turns half of the suspects on at a time;
    after each try the player says whether the problem is still there, and
    the suspects halve until one is left. It assumes one culprit, and the
    state lives only while the game runs.
  - *Copy a troubleshooting report* copies (and saves as
    `content-report.txt` in the persistent data folder) the game version,
    every package with version, state and source file name (no folders), the
    load order, the problems, overlaps and the end of the player log.
  - Saves: `ModDiagnostics.CompareWithSave` lists how a save's packages
    differ from what is installed (missing, other versions only, cannot load
    on this version); the pre-flight below shows it before a save loads.
  - *Pre-flight* (#410, `ModPreflight` in `Core/Modding/ModPreflight.cs`,
    the dialog `UI/Menu/PreflightDialog.cs`, wired in `UI/GameFlow.cs`):
    before a new game, a scenario (played or opened in the scenario
    editor) or a saved game loads, the exact set that would load is
    diagnosed. With no problem, the game starts as before, with no extra
    screen. Otherwise a dialog lists the problems grouped by package, the
    recommended fix first, and offers *Fix and continue*, *Continue anyway*
    (only when the set loads as it is), *Open the Content page* (from the
    menu) and *Cancel*.
    - New games and scenarios: the recommended fix is the smallest change
      to the enabled set that makes it load (`ModPreflight.SmallestFix`:
      round by round, the first error's cheapest "disable" fix, so a
      package that is fine stays on); a missing dependency that a
      repository or git source can provide (`GameFlow.CanGetPackage`) is
      offered to *Get* first, since getting it beats turning anything off.
      *Fix and continue* saves the new enabled set and starts.
    - Saves: the save's recorded packages are compared with what is
      installed. The recommended way to open it uses each package at its
      recorded version, else the best installed version that works on this
      game (said: "loads instead of ..."), else leaves it out (said:
      "buildings, vehicles and anything else this city has from it will be
      missing"). Nothing the save uses is left out without saying so.
    - After loading, when content failed to load (`ModRuntimeErrors`), the
      city's timeline says how many errors there were and points to the
      Content page, not only the log.
    - Saves made since this version record how much of the city comes
      from each package, and since version 2 (#921) the keys of the assets
      it uses (the `content.usage` section, `ModContentUsage`):
      buildings and placed assets by their asset's package. Leaving a
      package out then says what it means for this city: "city.props 1.2.0
      is left out: 142 buildings and 3 placed assets from it will be
      missing from this city." Older saves get the general wording.
    - Getting a package and going on: `GameFlow.CanGetPackage` asks the
      repositories (an index read this run lists a version in range that
      works on this game, `RepositoryPanel.CanGet`; the indexes are read at
      start whenever repositories are set up) and git (the package was
      installed from git, so an update may bring a version that fits,
      `GitContentPanel.CanUpdate`). *Get* installs it (with what it needs)
      or updates it in the background, then runs the pre-flight again and
      starts or opens the save when nothing is wrong any more.
    - Version switches: a dependency installed at a version out of range
      is got at a version in range; a package that does not work on this
      game version is got at a version that does ("Get a version of ...
      that works on this game version, instead of turning it off"); a save
      gets the version it was made with first, else any that works.
    - Multiplayer starts, on top of the lobby's handshake (#377): the set
      every machine agreed on cannot be changed here, so the dialog only
      says what is wrong when that set does not resolve
      (`ModPreflight.ForRequests`), and the start then fails as before.
    - Unattended runs (batch mode) never show the dialog.
  - *Choosing an overlap's winner* (#410): where two enabled community
    packages provide the same content, the pre-flight asks which one wins
    ("a.roads wins"), and the Content page's *Keep* does the same, without
    turning the other off. The choice is kept in `GameSetup.LoadLast`
    (the player's settings): those packages ask to load after the others
    (`ModRequest.Order`, `ModRequest.WithLoadLast`; dependencies still load
    first), the last chosen last. The resolved order is what a save
    records, and a save asks for its recorded order again
    (`ModSetRecord.ToRequests`), so a city keeps its winner. Multiplayer
    loads the agreed set in its plain order.
  - Still to do: keeping safe mode
    and the culprit search across a crash; attributing errors of C# plugins
    and of meshes decoded after the game started.
- **Limits** (code audit #492): a package is untrusted input, so what it can
  make the game do is bounded, and a bad package is skipped and reported,
  never the whole set.
  - *TOML* (`TomlLite`): arrays nest at most 64 deep (#507).
  - *Archives* (`ModPackage`): at most 1 GB once unpacked and at most
    65 536 entries (#508); an entry that inflates past the size it
    declares is refused, so the bytes actually inflated are bounded too.
    A file that cannot be read (locked, unreadable, broken) skips only its
    package (`ModPackage.OpenFolder`). Opening an archive reads only its
    directory; a file is inflated when it is read (#1011). The archive
    stays open, shared for reading and deletion only, so an update that
    replaces it does not change what the game reads; read again after
    the package was let go of, a changed archive is refused.
  - *Names* inside a package are plain (#1063): no `.` or `..`, no
    whitespace at either end of a folder or file name, no dot at the end,
    no control character or `<>"|?*`, and no Windows device name (`CON`,
    `NUL`, `COM1`...). A package with such a name does not open. Files
    unpacked to disk (a map, a sound) are also checked to stay under their
    folder.
  - *One set for the game* (#1011): the installed packages are opened once
    (`InstalledPackages`), shared by the menu, the game and the sound, and
    opened again only when a file in the content folders changes. The log
    says how long loading took, in two lines starting `OpenSquare timing:`
    (launch to menu, and menu to city, each with how many times the
    packages were opened and the managed heap).
  - *Folder packages* read only the files they list, the ones a signature
    covers: never a `.meta` file or anything under `.git/`, whatever the
    spelling (#517). A signed folder package is read into memory once by
    its signature check, so what was checked is what loads, even if git
    updates the folder meanwhile; and a game does not start while an
    install or update from git runs (`GitInstaller.AnyJobRunning`).
  - *Dependencies*: at most 256 packages per `[dependencies]` or
    `[conflicts]` table; the resolver keeps its own stack of choices
    instead of recursing, so a long chain cannot overflow the call stack,
    and a repository index lists at most 10 000 packages, 100 versions
    of each and 20 000 versions in all (#516, #1067).
  - *A package's own text is bounded* (#1068): `manifest.toml` is at most
    128 KB and every list in it (assemblies, rulesets, plugins...) at most
    4096 entries; an id ends exactly at its last letter (no line break
    after it) and a version's pre-release tag holds letters, digits, dots
    and hyphens only, so a package can never write a line into a save's
    package list that cannot be read back. A dependency cycle is an error
    in the resolver's result ("Dependency cycle between ..."), not an
    exception. The check of a C# assembly's metadata reads at most 400 000
    references and 16 million characters of names, and refuses a type name
    over 1024 characters; the check of translations does not grow with the
    square of a package's texts.
  - *What loads*: a game nobody chose packages for (the one at boot) loads
    the game's own packages and those switched on, never one only
    installed (#514, `ModRequest.Enabled`).
  - *Helpers* (`ChildProcess`): git and secret-tool run with a time limit
    that holds while they wait (both outputs are read as they run), and on
    time-out the whole process tree is stopped, so no helper is left with
    a token in its environment (#518). ssh user names are plain names: no
    leading `-`, no `=`, no `%` escapes (#520).
  - *Signing keys* are written readable by their owner only: mode 0600 on
    Linux and macOS, an owner-only ACL on Windows; a key that cannot be
    made private is not written (#519, `PrivateFile`). On Linux and macOS
    the key is written inside a folder only its owner may enter and moved
    into place when complete, so no other account can open it before it is
    restricted (#1068).
  - *Shipped packages* (#1025): the player build writes `shipped.txt` beside
    the game's own packages (`id version`, one line each). At start the main
    menu compares it with the packages it could open and, when one is missing
    or cut short, says "This copy of the game is incomplete. Extract the zip
    again." (the packages on mouse-over). Packages that fail to open are also
    listed on the Content page (stage "install") and counted in the notice
    "content errors while loading".
- **Installing from git** (#405, `GitInstaller` in `Core/Modding/GitSources.cs`,
  UI in `UI/Menu/GitContentPanel.cs`): "Add from git", on the Content page's
  *Git* tab, takes a repository address and an optional branch or tag. The repository
  must be one package (`manifest.toml` at its root) or list several in a
  `packages.toml` at its root (below).
  - *Several packages in one repository* (#921, `GitPackageLayout` in
    `Core/Modding/GitPackageLayout.cs`): a root `packages.toml` lists the
    folders that are packages, each with its own `manifest.toml`:
    ```toml
    packages = ["packages/tiagoagueda.bridges.tejo-ttt", "packages/tiagoagueda.bridges.arouca-516"]
    ```
    ```
    someone-mods/
      packages.toml
      packages/
        tiagoagueda.bridges.tejo-ttt/     manifest.toml  assets/...
        tiagoagueda.bridges.arouca-516/   manifest.toml  assets/...
      tools/                              generators, never loaded
      .forgejo/workflows/check.yml        CI, never loaded
    ```
    - Only listed folders are packages: `tools/`, `.forgejo/` and the rest
      stay in the clone but never load, even with a `manifest.toml`.
    - Each entry is a plain relative folder: forward slashes; letters,
      digits, `.`, `_` and `-`; no `..`, no absolute path, no hidden folder
      (`.git`, `.forgejo`), at most 8 folders deep; no entry twice (ignoring
      case) and none inside another; at most 64. Each must be a folder with
      a valid `manifest.toml`, and no two may have the same id.
    - A repository with a root `manifest.toml` is one package, as before.
      One with both files, or neither, is refused, saying why.
    - The whole-tree checks (symbolic links, Git LFS pointer files, 1 GB)
      run once per repository and cover every file, listed or not; the
      package checks run on each listed package.
    - Each package shows on the Content page as its own item and is
      switched on by itself; installing switches none on. The git item of
      each says how many packages come from the repository; *Update now*,
      the pin and *Remove* act on the whole repository, which is one clone,
      one commit and one entry in `git-sources.toml`.
    - An update is one commit for the whole repository: it is refused and
      undone when an installed package newly adds C# (unless *Update
      now*), or is signed with another key, or is no longer signed
      (always). A package new to the repository may bring C#: it arrives
      switched off, and its code still needs the player's trust before it
      runs. A package the new commit no longer lists disappears as if
      uninstalled; a new one appears switched off. Packages are matched by
      id, so renaming one makes it a new package (see `replaces` above, for
      saves); a rename may not change the key: when a signed package
      disappears, every package that appears must be signed with the key
      of one that disappeared, or the update is refused (always).
    - The key each package was first seen signed with is remembered per
      repository (`signed_by` in `git-sources.toml`, #1066) and kept after
      the package disappears: a package that comes back under the same id,
      in any later update or check-out, must be signed with that key, or it
      is refused (always). An install from an older game starts its record
      at its next update, from what is installed.
    - A package finds its repository by walking up from its folder to the
      folder right inside the content folder (`GitInstaller.SourceOf`), and
      the content folder scan (`ModPackage.OpenFolder`) opens the listed
      folders of any folder with a `packages.toml`.
    - Saves record the repository's address and commit for each of its
      packages (`ModGitRecord`, below).
  - *Addresses* (`GitAddress`): only `https://`, `ssh://` and
    `user@host:path`; plain http, `file://`, local paths, `transport::`
    helpers, anything starting with `-` and passwords in the address are
    refused. Branch and tag names are plain (letters, digits, `. _ / + -`).
  - *Install*: cloned into `<content folder>/.git-staging/<name>`, its
    Git LFS files filled in (below), checked (`GitPackageCheck`: no
    symbolic links, no Git LFS pointer files left, at most 1 GB and
    100 000 files, then a valid manifest for each package, none with a
    `core.*` id), then moved to
    `<content folder>/<name>`, where `<name>` comes from the address
    (`station-props`, `station-props-2`...). Nothing is written outside the
    content folder, nothing in the repository runs, and the package is not
    switched on: the player does that, as for any package.
  - *Registry*: `<content folder>/git-sources.toml` keeps each folder's
    address, branch or tag, pin, installed commit and the signing key of
    each package ever seen signed (`signed_by`, "id fingerprint"), and the
    global `auto_update` switch. The Content page reads it, and sets the
    pin and the switch, without waiting for a git job that is running
    (#1066). Entries that fail the address or folder checks
    are ignored, so a hand-edited file cannot point outside the folder.
  - *Updates*: when the main menu first opens (`GitContentPanel.UpdateOnLoad`,
    in the background) every package not pinned is fetched and
    fast-forwarded (never merged or rewritten; a force-pushed branch is
    reported, not followed). An update that fails the checks is undone
    (`reset --hard` to the previous commit), and so is one that adds C# to
    a package that had none; "Update now" on the item updates a pinned
    package and accepts new C#. Offline or with the server down, the
    installed version stays and the Content page says so. An update that
    git could write only part of (a fast-forward writes files before it
    moves to the new commit), or where anything else goes wrong, is undone
    the same way, never left half new (#1066); one that cannot be undone
    is moved into the hidden staging folder and forgotten, so files nobody
    checked never load, and the player is told to install it again. One
    package that fails never stops the others from updating. A git package's
    item shows a "git" badge, its address, branch, commit and last update.
  - *Private repositories* (`Core/Modding/GitCredentials.cs`): ssh
    addresses use the player's keys or ssh agent as git normally does, in
    BatchMode, so a key that needs a passphrase and is not in an agent fails
    with a hint to `ssh-add` it rather than waiting for input. https
    addresses use a token the player typed (below); without one, when the
    server wants a login and git is installed, the player's own credential
    helpers (Git Credential Manager and the like); a manual install or "Update now" lets the
    manager show its sign-in window, updates at game start do not
    (`GCM_INTERACTIVE=never`). Or the player types a user name (default
    `git`; Forgejo, GitHub and GitLab accept any with a token) and an
    access token in the panel:
    - the token field is a password field, emptied once Install is pressed;
      the token never goes into `git-sources.toml`, the address, a log or
      the screen again;
    - the shipped client hands it to libgit2 only when that origin asks
      for a login; the system's git gets it only through its environment (`OS_GIT_USERNAME`,
      `OS_GIT_PASSWORD`), read by a credential helper given on the command
      line by variable name only, scoped to that one host
      (`credential.https://host.helper`, with the other helpers cleared for
      that host) and that one command, so it never shows in process lists;
    - it is kept (only once the install worked) in the system's store
      behind `ICredentialStore`: Windows Credential Manager
      (`WindowsCredentialStore`), libsecret through `secret-tool` over stdin
      on Linux (`SecretToolCredentialStore`); elsewhere (macOS for now) only
      until the game closes, which the panel says. Keyed by repository
      address (`GitAuth.StoreKey`);
    - git's errors and every update message go through `GitRedact`, which
      removes the token and any `user:password@` from addresses; passwords
      typed into the address itself are still refused;
    - "Forget token" on the item, or removing the package (once no other
      branch of that repository is installed), deletes the stored token.
  - *Git itself* (`IGitRunner`, #586): the game ships its own git client,
    so installing from an https address needs no git on the computer.
    `DefaultGitRunner` (`Core/Modding/GitRunners.cs`) chooses:
    - https addresses, and all local work (the commit checked out, going
      back to a commit), use the shipped client, `LibGit2Runner`
      (`Core/Modding/LibGit2Runner.cs`): libgit2 through LibGit2Sharp
      0.32.0, in `Assets/Plugins/LibGit2Sharp` (the managed library for
      every desktop player, and one native library each for Windows x64,
      Linux x64 and macOS, x64 and Apple silicon in one file; licences in
      `Assets/ThirdParty/LibGit2Sharp`, listed in CREDITS.md). It fetches
      only the branch or tag asked for, no other tags and no submodules;
      writes symbolic links as plain files (`core.symlinks` off in the
      clone); runs no hooks or filters (LFS files stay pointers for the
      game's own LFS client, below); reads neither the player's nor the
      system's git settings (libgit2 looks for them in an empty
      `Git/no-config` folder in the game's data folder, never in the shared
      temporary folder, #1052); and an update only fast-forwards, refusing to
      overwrite changed files, like `merge --ff-only`. A token goes only to
      its own host. Before any file is written, the commit's tree is counted
      from git's objects: more than 1 GB or 100 000 files and the clone,
      update or checkout stops (#1057), and a fetch stops once it has
      received 1 GB. Its ten-minute limit holds even when a server accepts
      the connection and then sends nothing (#1066): each operation runs on
      a thread of its own, and is given up 15 seconds past the limit, after
      which it writes no file of the working tree. Its https (and http) is
      the game's own (`LibGit2Runner.Http.cs`, #1093): libgit2's smart
      protocol over .NET's `HttpClient`, so the game reads every byte. At
      the limit, or once given up, the connection is closed, so a server
      that sends references for ever no longer keeps the thread and its
      memory growing; a list of references over 16 MB is refused. Redirects
      are followed only for the first request, at most five times and never
      from https to plain http; a token is sent only over https, and only to
      its own host and port, never to a host a redirect names. The system's
      git (below) has the same ten-minute limit, by stopping the process.
    - ssh addresses use the system's git (`ProcessGitRunner`): libgit2 as
      shipped has no ssh. So does everything when the shipped client cannot
      start; and an https repository that wants a login when the player
      gave no token is tried again with the system's git, which can ask the
      player's credential manager. The system's git runs with only https
      and ssh allowed, no submodules, symbolic links checked out as plain
      files, git's own LFS downloads off and no prompts.
    - Without the system's git, ssh addresses say git is needed.
    Tests use a fake runner, and `LibGit2RunnerTests` runs the shipped
    client against a bare repository on disk (a `file://` address, which
    the installer itself refuses). Clones and fetches report the phase and
    its percentage ("git: receiving 45%"): the shipped client from
    libgit2's progress, the system's git from its `--progress` lines on
    stderr (`GitProgress`; stderr read line by line, each line cut to 1024
    characters and at most 64 KB kept for the error message,
    `ChildProcess.ReadLines`). The shipped libraries add about 2.5 MB to a
    Windows or Linux player and about 3 MB to a macOS one.
  - *Saves remember the commit* (#586, `ModGitRecord`, saved in the
    `content.git` section by `Scripting/GitContentSaveSection.cs`): each
    git-installed package of the loaded set with its address and commit.
    Before the save loads, the pre-flight says when one has moved on
    ("installed from git at commit b…; this city was made with commit
    a…") and offers *Check out*: `GitInstaller.CheckOut` puts the package
    at that commit (fetching first when the clone does not have it), runs
    the checks of "Update now" (the package checks, and the same signing
    key as the installed version and as the repository ever had, #1066;
    undone when they fail) and pins it, so updating at game start leaves
    it there; "Update now" moves it on again.
  - *Signing across updates* (#586): an update whose package is signed
    with another key than the installed one, or no longer signed, is
    refused and undone, even with "Update now" (a repository that commits
    a `signature.toml` is checked like any folder package, see "Signing";
    most git packages are unsigned and trusted as far as their https or
    ssh host). Starting a game while an install or update runs is held
    (`GitInstaller.AnyJobRunning`).
  - *Git LFS* (#416, `GitLfs` in `Core/Modding/GitLfs.cs`): a repository
    may keep its large files (meshes, textures, sounds, maps) in Git LFS.
    git itself still never runs LFS (its filters stay off); the game reads
    the pointer files of the checkout and downloads their files itself with
    the LFS batch API, without `git-lfs` installed:
    - the LFS server is the repository's own host
      (`https://host/path.git/info/lfs`; an ssh address uses https on the
      same host); `.lfsconfig` and `lfs.url` are never read, so a
      repository cannot send the game elsewhere;
    - only https, for the batch call, the download addresses and every
      redirect; a redirect goes only to the LFS server's host or the host
      of the address it gave (signed storage on S3 or a CDN is common: it is
      allowed, and the panel names it after the install);
    - the token for the repository (if any) is sent only to the LFS server's
      own host, never to a storage host; a download gets only the headers
      the server's answer gave it (bounded in count and length);
    - the sizes in the pointers are added to the other files and checked
      against the 1 GB limit before anything downloads, each against what
      is left of the limit, so a pointer claiming an absurd size cannot
      overflow or wrap the sum (#1066); at most 20 000 LFS files; every file
      is checked against its pointer's SHA-256 and size, and refused on a
      mismatch or when it is larger;
    - every wait on the network has a limit (#1066): a server that sends
      nothing for two minutes, or a download still running after 30
      minutes (counted from the player's approval), is stopped, and what
      came is kept to resume; "Stop the download" ends a wait at once;
    - files download into the clone's `.git/opensquare-lfs/` folder: an
      interrupted download resumes (an http range request), "Stop the
      download" in the panel stops it, and before an update the game puts
      the pointers back (so git sees no local change) and keeps the files
      there, so an update downloads only what changed; a partial download
      of an object the checkout no longer needs is deleted;
    - the package checks and signing (#361) run on the files after LFS
      filled them in, never on the pointers;
    - clear errors for an object missing on the server, a host that has
      used up its LFS quota, and a login that LFS needs but git did not.
    - logging in (`Core/Modding/GitLfsLogin.cs`): for an ssh address the
      game runs `git-lfs-authenticate <path> download` over the player's
      own ssh login (BatchMode, a time limit), and uses the LFS address
      and headers it answers, only when they are https on the same host;
      an https LFS server that wants a login git did not need is asked for
      one from the player's git credential helpers (`git credential fill`,
      no terminal prompt), once; a token saved for the repository is used
      first;
    - before anything downloads, a manual install or "Update now" shows
      how many LFS files there are, their size and what is left to
      download, and waits for *Download* or *Do not download* (updates at
      game start download without asking, within the same limits).
- **Signing** (#361, `Core/Modding/ModSigning.cs`; the author tool
  `ossign` in `DotNet/OpenSquare.Sign`): a package may carry a
  `signature.toml` at its root that says who vouches for its files.
  - *What is signed*: one text with a header, the signer's name and one
    line per file (every file but `signature.toml`, sorted by path) with its
    SHA-256 (`ModSigning.SignedText`). The signature is RSA PKCS#1 v1.5 over
    SHA-256 of that text, made and checked with .NET's
    `System.Security.Cryptography` (RSA because Unity's Mono profile has
    neither Ed25519 nor working ECDSA). Changing, adding or removing any
    file, the manifest included, or the signer's name breaks it. A folder
    package is hashed as it packs (no `.meta`, no `.git/`), so signing a
    folder and packing it gives a package that still verifies.
  - *The file*:
    ```toml
    format = 1
    algorithm = "rsa-pkcs1-sha256"
    signer = "Tiago"                  # the author's name, covered by the signature
    key = "rsa:AQAB:..."              # public key: base64 exponent and modulus, 2048 to 8192 bits
    signature = "..."                 # base64
    ```
  - *Keys and trust*: a key is known by its fingerprint, the SHA-256 of
    the `key` text (64 hex digits; the screen shows the first 16 in groups
    of four). The game trusts its own keys (`ModTrust.GameKeys`, empty
    until the project makes a release key, whose private half never goes
    into this repository) and those the player trusted, kept in
    `<content folder>/trusted-keys.toml`, one table per fingerprint with the
    name the player knows it by. The signer's name alone proves nothing:
    anyone can make a key called anything, so trust is per key.
  - *In the Content page* (`PackageListItem.SignatureBadge`): **Signed:
    &lt;name&gt;** (a trusted key, under the name it was trusted as),
    **Signed, unknown key** (valid, but the key is not trusted; "Trust this
    signer" trusts it, after checking the fingerprint in the tooltip with
    the author), **Unsigned** (every community package without a signature;
    the game's own unsigned packages show no signature badge, just "game"),
    **Signature broken**. A package with a broken signature (changed after
    signing, or an unreadable `signature.toml`) does not load at all:
    `GameContent.FindInstalled` leaves it out and the Content page lists it
    among the errors (`ModSigning.DropInvalid`). "Stop trusting" on a
    trusted package removes its key (not one of the game's).
  - *C#*: C# packages keep their "not sandboxed" badge, and say "not from
    a trusted signer" unless signed by a trusted key. C# runs only from a
    package `ModSigning.MayRunCSharp` allows, signed by a trusted key, and
    then only once the player has allowed that exact code (#368, see
    "Trusted C# plugins").
  - *For authors* (`dotnet run --project DotNet/OpenSquare.Sign -- ...`):
    `keygen my.oskey --signer "Your name"` makes a key (RSA 3072, never
    overwrites a file), `fingerprint my.oskey` prints what players check,
    `sign FOLDER my.oskey` writes `FOLDER/signature.toml`, `pack FOLDER
    out.osmod my.oskey` signs and packs, `verify PACKAGE [--trusted FILE]`
    checks one. `attest FILE.osmod repo.oskey [--game VERSION]` runs the
    game's verification on a package file and prints the result signed for
    a repository index ("Repositories", *Verification results*). `check PACKAGE [--git] [--require-signature]` runs the
    game's own checks on a folder or `.osmod` (it opens as the game opens
    it; the asset editor's checks on every asset; the signature, unsigned
    being a warning unless `--require-signature`; with `--git`, PACKAGE
    is a clone and gets what "Add from git" checks: the whole tree once,
    its layout, then every check above on each package its
    `packages.toml` lists, #921) and exits 1 on an error: the CI of
    `opensquare-content` and of private git package repositories runs
    it. The key file (`.oskey`) is private: keep it out of every
    package and repository (`.gitignore` ignores `*.oskey`, and signing
    refuses a package that contains a key file, or a key file kept inside
    the folder being signed). Sign last: any later change, even re-packing
    with an edited file, needs a new signature.
  - *For the repository index* (#362): `ModSigning.Verify(package, trust)`
    gives the status, the key's fingerprint and the signer; the repository
    client refuses a broken signature, a download whose key differs from
    the one its index entry names, and an update that drops or changes the
    key of what it installed before (see "Repositories").
  - Still to do: the asset editor signing as it packs; a project release
    key in `ModTrust.GameKeys` and signing the game's own packages with it;
    revoking a key (a list of revoked fingerprints shipped with the game
    and the index); a signature over a package's git commit; refusing a git
    update that changes the key.
- **Repositories** (#362, `RepositoryClient` in `Core/Modding/ModRepository.cs`,
  UI in `UI/Menu/RepositoryPanel.cs`): a repository is a plain file,
  `index.json`, listing packages and their versions, served over https
  next to (or pointing at) the `.osmod` files. The Content page's
  *Browse repositories* tab lists the repositories used (add one by the
  address of its `index.json`, or remove it), "Check repositories" reads
  them, and a search box filters what they offer, each shown as the same
  item as installed packages, with its compatibility badge, size, source
  and *Install*, or *Update* when a newer version would load.
  - *Where mods are shared*: decided (#362) as self-hosted, plain files,
    any host. The game's own index is `RepositoryRegistry.DefaultRepository`,
    the `index.json` of the repository `tiagoagueda/opensquare-content`
    on the project's Forgejo (`source.tiagoagueda.com`), served raw from
    its `main` branch; contributions arrive there as pull requests adding a
    package file and its index entry. Anyone can host another index (a
    Forgejo or GitHub repository, release attachments, any static web
    server) and players add it by address; download addresses may point to
    other https hosts. No server code is needed, and the index is easy to
    mirror. The repository keeps packages in Git LFS, so its index points
    at Forgejo's `/media/` addresses (`/raw/` serves only the LFS pointer),
    and its CI checks every pull request with `tools/check_index.py`; its
    README says how to add a package.
  - *Format* (`RepositoryIndex`, format 1). Package fields: `id`
    (community ids only, never `core.*`), `name`, `description`, `author`,
    `homepage` (https), `category`. Version fields: `version`, `url`
    (absolute https, or relative to the index), `sha256`, `size` (bytes, at
    most 1 GB), and the manifest's `game`, `api`, `kind`, `dependencies`
    and `conflicts`, so the game can resolve and badge a version before
    downloading it; optional `key`, the fingerprint of the signing key the
    file must carry. Optional `translations` (#821): the package's name and
    description in other languages, `{ "pt-PT": { "name": "…",
    "description": "…" } }`, at most 64 languages, clipped like the English
    ones, which stay required; the browser shows the player's language,
    falling back text by text to the base language and then the English.
    `build_index.py` fills it from the package's `languages/<code>.po`.
    Entries that are not valid are skipped and listed, not
    the whole index; an index of another format is refused with a hint to
    update the game. At most 16 MB.
  - *Verification results* (#409, `RepositoryVerification` in
    `Core/Modding/RepositoryVerification.cs`): a version may carry
    `verified`, the repository's run of the game's check
    (`ModVerification`, as `ossign check`) on that file:
    `{ "game": "0.5.0", "passed": true, "checked": "2026-11-28T10:30:00Z",
    "failures": [], "signer": "…", "key": "rsa:…", "signature": "…" }`.
    It is signed with a package signing key (RSA PKCS#1 v1.5 over SHA-256)
    over a text naming the package id, version and the file's `sha256` from
    the same entry, the game version, the outcome, the date and every
    failure line, so it cannot be moved to another file or edited. The
    text is one field per line, so a field with a line break is refused,
    when signing and when reading (a version or game version is letters,
    digits, dots and hyphens after its numbers; `build_index.py` skips
    one that is not, #1067). The
    Content page shows **Verified by &lt;name&gt; on &lt;version&gt;** (or
    **Failed check by …**, with the failures on hover) only when the
    signature checks against a key the player trusts (the same trusted keys
    as package signatures; the name is the one the player gave the key);
    a result from another game version shows with the untested colour; an
    untrusted key gives only a faint note; a broken signature nothing. A
    check the player ran here on the same version takes precedence. Read
    bounded: at most 20 failure lines of 300 characters, a key of 4096 and
    a signature of 2048 characters, a valid signer and date; a malformed
    result is dropped and listed, the version stays. The signature is
    checked when shown, once per trust change.

    ```json
    { "format": 1, "name": "OpenSquare community content",
      "packages": [ { "id": "someone.station-props", "name": "Station props",
        "author": "Someone", "category": ["props"],
        "versions": [ { "version": "1.2.0", "url": "someone.station-props-1.2.0.osmod",
          "sha256": "…", "size": 123456, "game": ">=0.1", "kind": ["assets"],
          "dependencies": { "core.rail": ">=1.0" } } ] } ] }
    ```

  - *Publishing*: `python Tools/modding/build_index.py FOLDER --name "…"
    [--pin-keys] [--base-url https://…/]` writes `FOLDER/index.json` from
    every `<id>-<version>.osmod` in it (fields copied from each manifest,
    checksums computed; `--pin-keys` records each signed package's key).
    Upload the folder as it is. Declare `category` in the manifest: a
    listing cannot look inside the package to infer one. `--attest KEYFILE`
    adds each version's signed `verified` result: it runs
    `ossign attest FILE KEYFILE` per file (the .NET check of the ossign
    build; `--ossign "…"` says how to run it, by default `dotnet run
    --project DotNet/OpenSquare.Sign --`), which prints the JSON object.
    `--verification results.json` takes results made earlier instead (a
    JSON object of file name to that object). Either way each result is
    checked for shape and the same bounds as the game reads; one that is not
    is left out with a message. The game version in a result is the one
    ossign was built as, unless `--game VERSION` (passed on to `ossign
    attest`) names another: the manifest is then checked against that
    version, but the checks are still the build's, so rebuild ossign when a
    release changes them. The Lua half and the
    simulation tick need Unity and are not part of a repository's result.
  - *Installing* (`RepositoryClient.Plan`, `Install`): the same resolver a
    game start uses, over the installed packages plus every indexed
    version, picks the newest version that loads on this game with its
    dependencies and lists what to download (an installed version that is
    the one chosen is not downloaded again; otherwise the newest
    dependencies are). Each file goes to `<content folder>/.repo-staging`
    under a random name of the game's own (#1046), and is deleted there if
    any check fails. It must have the listed size and SHA-256, be a valid package whose
    manifest has the listed id and version, and pass the signature check
    (#361, `ModSigning.Verify` against the player's trust): a broken
    signature is refused, and so is a file not signed with the index's
    `key`, or, for an update, with the key of the version installed before.
    That earlier key always holds: an index that names another key for a
    package you already have is not an update (it says so; remove the
    installed package first to change publisher), and an update is taken
    only from the repository the package was installed from, so a second
    repository cannot take a package over by listing a higher version
    (#1067).
    Only then is it moved to `<content folder>/<id>-<version>.osmod`; a
    version whose text could not be such a file name (a pre-release tag is
    letters, digits, dots and hyphens only) is skipped when the index is
    read (#1045). All or
    nothing: if one file fails, the ones already moved in are removed. Nothing
    downloaded runs, and nothing is switched on; the player does that.
  - *Registry*: `<content folder>/repositories.toml` keeps the repository
    addresses (in priority order: the first to list a version wins), the
    `check_on_start` switch and, per installed file, its id, version,
    repository, SHA-256 and signature status, signer and key. Entries that
    fail the address or file-name checks are ignored. Each index's last copy
    is kept in `<content folder>/.repo-cache/` (named by a hash of its
    address), so the page can still browse offline and says so.
  - *Updates*: when the main menu first opens (`RepositoryPanel.CheckOnLoad`,
    in the background, only if something was installed from a repository
    and checking is on) the indexes are read and newer versions found
    (`RepositoryClient.Updates`: the version a fresh install would choose,
    when newer than the newest installed). Updates are never installed by
    themselves: the player presses *Update* on the item (or in the browser)
    or *Update all*; a version that adds C# says so first. After an update
    the older files the client installed are deleted, unless another
    installed package depends on an older version the new one does not
    satisfy. Installed items from a repository show a "repository" badge,
    their source, *Update to x* and *Remove* (two clicks; only files the
    registry lists).
  - *Downloads* (`IRepositoryTransport`): `HttpRepositoryTransport`
    (.NET's HttpClient, https only, never following a redirect to http,
    stopping at the listed size, with an overall deadline that grows with the
    size allowed and a slowest pace after 30 seconds, so a server that
    drips bytes cannot hold a job open; an install does not hold the
    client's lock while it downloads, so the Content page stays usable,
    #1067); tests serve files from a local folder.
  - Still to do: download progress and cancelling; preferring an installed
    dependency over a newer download; ratings, screenshots and thumbnails in
    the index (the browser shows the category icon); a revocation list for
    keys and yanked versions; offering updates for packages copied in by
    hand; holding a game start while an install runs.
- **Resolving** (`ModResolver.Resolve`): picks the newest version of every
  requested package and its dependencies that satisfies every range, the
  game version and the plugin API, with no conflicts; backtracks when the
  newest choice leads nowhere; explains failures in words. Load order puts
  dependencies first, then `core.*`, then by id, so it never depends on the
  file system.
- **Saves** keep a `ModSetRecord` (one `id version` line per package, in load
  order). Opening a save resolves exactly those versions, or lists what is
  missing.
- **Multiplayer requires the same set**: every player needs the same game
  version, packages (by version and content hash) and C# plugins as the host,
  or the join is refused with what to change (`ModSetDigest`, `ModSetMatch`;
  [MULTIPLAYER.md](MULTIPLAYER.md), "Same content for everyone").

Code: `Assets/OpenSquare/Core/Modding/`.

**Road and rail presets.** A package adds or replaces road and railway
presets with TOML files listed under `roads`; the base game's road presets are
the package `core.roads` (`roads/presets.toml`). Every new game forgets the
previous game's presets and registers each package's in load order, so a later
package replaces a preset with the same id (`RoadPresetLoader`, called by
`GameContent.StartGame`). A broken preset is left out and reported, not the
package. One table per preset, named by its id:

```toml
["someone.boulevard"]
name = "Boulevard"                  # translated through the package's languages
class = "arterial"                  # local, collector, arterial, rural, motorway, footway, trunk
speed = 50                          # signed limit, km/h (a class's usual limit takes the ruleset's)
lanes = [                           # left to right looking forward, right-hand traffic
  "sidewalk both 4 calcada",        # <type> <direction> <width m> [surface] [turns=<turn>+<turn>...] [speed=<km/h>] [users=<user>+<user>...] [gauntlet]
  "parking backward 4.8",
  "driving backward 3.5",
  "median both 2",
  "driving forward 3.5 turns=left+straight",
  "driving forward 3.5 turns=right users=car+motorcycle+bus+taxi+bike",   # no lorries (#926)
  "parking forward 4.8",
  "sidewalk both 4 calcada",
]
supplements = ["water", "trees"]    # optional: road menu supplements switched on in order
starter = ["water", "low-voltage"]  # optional: utility lines the road tool adds when a player picks the preset; not part of it
overhead = ["trolleybus"]           # optional: trolleybus, tram, rail, third-rail
gauge = 1000                        # optional: tram track gauge, mm (left out: 1435, standard); 0 is a central guide rail (#1307)
parking = "angled"                  # optional: bays of every parking strip: parallel (default), angled, perpendicular
bays = ["disabled 2", "ev-charging 1"]  # optional: reserved bays per 100 m of kerb, 1 to 20 each
charger = "dc-fast"                 # optional, with ev-charging bays: ac-slow (default), ac-fast, dc-fast, dc-high
left_parking = "parallel"           # optional: the left kerb's own layout, bays and charger (#585);
left_bays = ["loading 1"]           #   each one left out is the right kerb's
bus_stops = false                   # optional: whether buses and trams may stop on it (left out, the ruleset's rule for its class)
# steps = true                      # optional: outdoor stairs (#701); every lane must be a sidewalk

["someone.rail.heritage"]
network = "rail"                    # a railway preset (default "road")
name = "Heritage line"
kind = "heavy"                      # light-rail, metro, commuter, heavy, high-speed
electrification = "none"            # none, overhead, third-rail
power = "25kV 50Hz"                 # when electrified (default: the ruleset's for the kind)
speed = 60                          # line speed, km/h
clearance = 4.8                     # metres above the rails
strips = ["cess 3", "track both main 4 1000", "cess 3"]  # track <direction> <role> <width> <gauge>[+<second gauge>]
# rubber_tyred = true              # optional, third-rail only: pistes and guide bars for rubber-tyred trains (#1189)
# glazed = true                    # optional, vacuum tube only: a glass-topped tube, its pods seen running (#1179)
# trough = true                    # optional, maglev only: laid as a U-shaped trough, for trough maglevs (#1178)
```

Lane types: `driving`, `parking`, `sidewalk`, `shoulder`, `biking`, `bus`,
`shared-left-turn`, `construction`, `buffer`, `median`, `light-rail`,
`planting`; directions `forward`, `backward`, `both`; surfaces `asphalt`,
`concrete`, `setts`, `calcada`, `gravel`, `dirt`, `pavers`, `grass`,
`ballast`.

*Tram gauge* (`gauge`): the width of the street's tram track in millimetres,
standard gauge (1435) when left out. Since #1307, 0 is a single central guide
rail, for guided trams of the Translohr type. The game has never written a 0
for standard gauge, so files it made read as before; in a file written by hand,
take a `gauge = 0` meant as standard gauge out. A `gauge = 1`, the guide rail
of builds just before #1307, is read as 0.

*Turn markings* (`turns=`, after the surface if there is one) are the
arrows painted on a lane before the junction it leads into, like OSM's
`turn:lanes`: `u-turn`, `left`, `slight-left`, `straight`, `slight-right`,
`right`, joined by `+`, each at most once. Traffic in that lane makes only
those movements; a lane without markings makes every movement the junction
offers. Only `driving`, `bus` and `biking` lanes running one way take them;
they are written for right-hand traffic like the lanes and mirrored with
them (left becomes right) for left-hand traffic. These are the markings the
lane editor sets (`LaneSpec.Turns`).

*A lane's own limit and users* (issues #923, #926; after the turns): `speed=`
signs the lane at its own limit in km/h (5 to 200; only lanes vehicles move
on), and `users=` names the road users it is for: `car`, `motorcycle`,
`lorry`, `bus`, `taxi`, `bike`, joined by `+`, within those its kind carries
(a bus lane never takes cars). Without them a lane keeps the road's limit and
all its kind's users. A landmark deck's preset keeps them on the deck.

*Gauntlet tram track* (#1280; the last word): `light-rail both 3.2 setts
gauntlet` lays both tracks interlaced in the room of one, as a preset whose id
starts with `tram-gauntlet` does. Only tram track that runs `both` ways takes it.

*Kerb parking* (`parking`, `bays`, `charger`) is the kerb layout the road
menu sets (`CrossSection.Kerb`, `KerbParking`), and applies to every parking
strip of the road. Its sides are where the `parking` strips stand in
`lanes` (or both sides, from the `parking` supplement), so a preset that
gives these keys needs a parking strip; a strip in `lanes` must be as deep as
its kerb's bays (2.2 m parallel, 4.8 m angled, 5 m perpendicular), and the
supplement lays its strips out at that depth. The left kerb (left of the
middle of `lanes`) can have its own layout (#585): `left_parking`,
`left_bays` and `left_charger` each replace what the plain keys give, for
the strips on the left only (so `left_bays = []` reserves none there), and
the plain keys are then the right kerb's. `bays` reserves bays per 100 m
of kerb for `disabled`, `ev-charging`, `loading`, `taxi`, `police` and
`ambulance` drivers and for `motorcycle` riders (#935; each use once; the rest of the kerb is general bays);
`charger` is the charger at the charging bays. A bad word, a value out of
range, a key that does not fit the lane, or a shallow strip leaves the preset
out with the reason.

`RoadPresetFile.Write` writes presets (road and railway) back in this format,
leaving keys at their defaults out, and reading what it wrote gives the same
presets. Supplements take the `road` console words (`water`, `gas`, `fibre`,
`low-voltage`, `sewer`, `storm`, `parking`, `bike`, `bus`, `trees`, `tram`,
`trolleybus`...). Track roles: `main`, `fast`, `slow`, `reversible`. The
game's railway presets are not in `core.roads`: they are composed from the
ruleset's engineering rules for every kind, track count, electrification,
power system and gauge (`RailPresets`, rail rules in [RULESETS.md](RULESETS.md)), and package
railway presets follow them. A package that declares no category and lists
`roads` is sorted under Transport. A road the player built or drew is saved
in this format from the lane editor (#585, `RoadPresetExport`; [ROADS.md](ROADS.md),
"A road saved to My content"), into the player's own package (below,
"Your own content").

**Your own content** (M13, `PlayerContent`). The lane editor's save button
keeps the roads a player makes in a package of their own, *My content*:
the folder `player.<your-name>.my-content` in the content folder, which is also a git
repository. The first save makes it: its `manifest.toml` (listing
`roads/roads.toml` under `roads`), a short `README.md` and the repository,
on a branch named `main`, and switches it on for the games to come. Each
save adds the road to `roads/roads.toml` and commits it ("Add road
Avenue"), with the git client shipped with the game (`LibGit2Runner`,
local work only: `IGitLocal`); with no git the road is still saved, and
the message says it was not committed. The road is loaded at once: it
shows in the Roads menu among the game's presets, with the custom mark
(docs/UI.md, "The build dock"). Commits are signed by the repository's own
`user.name` and `user.email` when set there, else "OpenSquare".

To share your content:

1. Make an empty repository on any git host.
2. In that folder: `git remote add origin <its address>`
   and `git push -u origin main` (the system's git, or any git tool).
3. Others add that address on the Content page: *Git* tab, "Add from git".
   Updates come as for any git content.

The package's id is made for you, so yours is not another player's: the first
save asks what to call your content, once, and names the package
`player.<that-name>.my-content` (a short random suffix when you leave it empty;
Cancel cancels the save), and the folder has the same name.
`player-content.id` in the content folder remembers it. Change `name` in
`manifest.toml` as you like, but leave `id`: saved roads use it. A folder
called `player.my-content`, made before this, keeps that id. Content from any
package that is not the game's own, this one too, sits in the HUD's normal
categories, marked as custom (docs/UI.md, "The build dock").

A road's id carries the package's: saved roads are "player.<your-name>.my-content.avenue", not "player.avenue", so
two players' roads of one name do not clash. Roads saved before keep the old id and load as they did. When a
package's "player." id is already taken by another package's, the later one loads as "<package>.<id>" instead of
replacing it. The custom mark also shows on custom vehicle models in the lines panel.

**Parallel template files** (issue #708). A template lays several networks
side by side along one path (a street, trees and a cycle track). A package
lists its templates under `parallel_templates` in `manifest.toml`: a path
ending in `.json` is one file, any other path a folder whose `.json` files
(not those of its subfolders) are each one, at most 200 a package and 64 KB
each. The format is that of the player's saved templates
([PARALLEL.md](PARALLEL.md) "Templates"). The template's id is
`<package id>/<file name>`, whatever the file's `id` says, so a package
cannot replace the game's templates or another's; two files of one name in a
package are one too many. A broken file is left out and reported in the log.
`parallel reload` reads them again.

**Blueprint files** (issue #688). A blueprint is a copy kept as a file:
props, trees and placed buildings, roads and tracks with their
cross-sections, utility lines and facilities, and service buildings, laid
out about its middle. A package lists its blueprints under `blueprints` in
`manifest.toml`: a path ending in `.json` is one file, any other path a
folder whose `.json` files (not those of its subfolders) are each one, at
most 500 a package. The player's own content saves into `blueprints/`
(`PlayerContent.SaveBlueprint`), so blueprints are shared by git as saved
roads are; any enabled package's blueprints show in the props menu with the
custom mark.

```json
{
  "format": 1,
  "name": "Corner café",
  "author": "Ana",
  "created": "2026-12-20",
  "picture": "corner-cafe.png",
  "traffic": "right",
  "size": [42.5, 30],
  "packages": {"ana.blocks": "1.2.0"},
  "props": [{"asset": "ana.blocks/bench", "x": -4, "z": 2.5, "yaw": 90, "size": 1.1}],
  "roads": [{"points": [-20, 0, 0, -7, 0, 0, 7, 0, 0, 20, 0, 0], "vertical": "FollowTerrain",
             "preset": "ana.blocks.lane", "section": "[[road]]\nid = \"blueprint.section\"\n..."}],
  "lines": [{"type": "power-low", "a": [0, 8, 0], "b": [12, 8, 0]}],
  "facilities": [{"type": "substation-small", "x": 5, "y": 0, "z": 6, "yaw": 0}],
  "services": [{"asset": "ana.blocks/clinic", "x": 10, "z": -8, "yaw": 180}]
}
```

Positions are metres from the middle, x east and z north, with heights
(`y`, a line's ends' second number) above the ground, so a blueprint
follows the ground where it is put down; headings are degrees clockwise
from north. A road's four control points are x, height, z each. Its
`section` is the road preset text (as "Road and rail presets") laid out
for right-hand traffic, and is mirrored for a city that drives on the left;
when it is empty or cannot be read the road is built as its `preset`, and a
road with neither is left out. `traffic` says where the blueprint was
made, `packages` which packages its pieces come from and their versions,
so a repository can offer them. `picture` names a PNG or JPEG beside the
file (at most 2 MB).

A blueprint is read strictly, as text others wrote: at most 4 MB, 2,000
props and 200 other pieces, positions within 2 km of the middle and
heights within 1 km, names and ids at most 400 characters and a
cross-section at most 32 KB. A piece that cannot be read is left out and
said; a file of a newer format, or one that is not a blueprint, is refused
with the reason. Zoned land, the buildings that grew on it and transit
lines are not in blueprints. A copy holds no real landmark; a blueprint a
package ships may list landmark assets as its units ("Units and real
places" below).

**Station presets: blueprint format 3** (issues #1381, #1590). A blueprint may
also hold a station: its transport facilities, platforms, stations and
station parts, pre-modelled units among them. Such a file is written as
`"format": 3`; one without them, and without a landmark block, is still written
as format 1. Format 1 files load as before (any station keys in them are
ignored), and so do files of format 2, which no release wrote. The props
menu's blueprints row shows them beside the others; one held is put down
on a railway, its platforms snapping to the track under the cursor. The copy
tool writes such a file from a station the player drew (#1523).

```json
{
  "format": 3,
  "name": "Ordinary station",
  "preset": {"tracks": "fit", "replaces": ["rail.station"]},
  "stations": [{"name": ""}],
  "platforms": [{"a": [-80, 0], "b": [80, 0], "side": 1, "width": 0, "end_width": 0,
                 "height_mm": 0, "station": 0}],
  "parts": [{"kind": "canopy", "platform": 0, "from": 60, "to": 100, "width": 3},
            {"kind": "bench", "platform": 0, "along": 30, "out": 1.5, "yaw": 0},
            {"kind": "underpass", "platform": 0, "on_track": true, "along": 80,
             "level": -1, "length": 25, "width": 3, "links": [{"platform": 1}]},
            {"kind": "unit_facade", "asset": "rail-station", "platform": 0,
             "along": 80, "out": 7, "yaw": 180, "length": 13, "width": 18.8}]
}
```

- `preset.tracks`: `fit` (the platforms snap to the railway it is put on:
  a platform's `a` to `b` runs along the track, `side` +1 on the right of
  that direction, −1 on the left; turned more than a quarter it runs the
  other way, mirrored it swaps sides) or `own` (the file's `roads` bring
  the track; not yet used by a shipped preset). `replaces` names the old station facility
  types it stands for, so "convert to preset" finds it.
- `transport`: transport facilities put down with it (`type`, `x`, `y`,
  `z`, `yaw`, and `levels` for a car park), as the transport tool would.
- `platforms`: ends in metres from the middle (along the track when
  fitted), width and end width in metres and height in mm, 0 for the
  rules' own (the width the track's speed needs), and the index of its
  station in `stations`.
- `parts`: `kind` is a `StationPartKind` key (`stairs`, `lift`,
  `canopy`, `unit_facade`, …, as in the model); a unit (`unit_*`) needs an
  `asset`. A part is placed on its `platform` by `from`/`to` (along it),
  by `along` and `out` (metres out from the platform's back), by
  `on_track` (over or under the track at `along`), or by `x`, `y`, `z`;
  `level` is −1 below, 0 on and 1 above the platform, `rise` the height a
  stair, escalator, lift or ramp climbs. `links` join it to other
  platforms or parts.
- A platform or part may have an `id` no other piece of the file has:
  letters, digits, `-` and `_`, at most 60 characters. A part's `platform` and its `links` name a piece by its index (a
  number, from 0) or by its `id`. The game writes indices.
- No turnout, crossover or signal is ever in a preset (X4): the throat is
  drawn and paid for separately, and a file with one is refused.

**Landmark block and required features** (format 3, issue #1590). Any
blueprint may say which real thing it is:

```json
"requires": ["landmark"],
"landmark": {"real_name": "Estação do Rossio", "unique": true, "exempt": ["platforms"],
             "location": {"latitude": 38.7143, "longitude": -9.1409, "elevation_m": 20, "osm": "way/1"},
             "stands_in_for": [], "hold_from_release": "",
             "since": "1890", "until": "", "attraction": {"kind": "landmark"}},
"former_ids": []
```

- `exempt` lists the sets of limits it is free of. The game knows
  `platforms`, the platform rules (X1), and keeps other names; `true` is
  read as `["platforms"]`. It counts only
  for a blueprint a package ships, never for one in the player's own
  `blueprints/`. It is the only key the game acts on so far; the others are
  read and written back unchanged.
- The keys mean what they mean in an asset's `[landmark]` and `[location]`;
  `since` and `until` are from when until when it stands, as asset dates are written (`"1998"`, `"1998-03"`). `attraction` is the visitor data of the
  whole, an object of at most 16 KB.
- `"preset": {"landmark": true}` of format 2 is read as `{"exempt": ["platforms"]}`.
- `former_ids`, beside the block, lists the ids the blueprint was shipped
  under before. It is read and written back too.
- `requires` names the features the file cannot do without. This game knows
  `landmark`, `units` and `ground`; a file that names any other is refused, with the names.

**Units and real places** (format 3, issues #1587 and #1623). A landmark
in several pieces is one blueprint whose pieces are its *units*: assets
of their own, each with its `asset.toml`, that belong to the whole and
stay whole. The Vasco da Gama bridge ships this way
(`core.landmarks-portugal/blueprints/ponte-vasco-da-gama.json`): eight
assets, one landmark.

```json
"requires": ["landmark", "units"],
"datum": "sea",
"real_map": {"off_map": "clip"},
"landmark": {"real_name": "Ponte Vasco da Gama", "unique": true,
             "location": {"latitude": 38.7858457, "longitude": -9.0880926, "elevation_m": 0},
             "since": "1998-03", "build_price_eur": 1540000000, "rebuild_price_eur": 1540000000},
"units": [
  {"id": "main", "asset": "core.landmarks-portugal/ponte-vasco-da-gama-ponte-principal",
   "at": {"latitude": 38.7858457, "longitude": -9.0880926, "heading_deg": 98.33}},
  {"id": "pier", "asset": "my.package/a-pier", "x": 0, "z": -420, "yaw": 98.33}
]
```

- A unit names an asset by its full id and gives its place: `x`, `z`
  (metres east and north of the landmark's location) and `yaw`, or `at`
  with its own latitude, longitude and heading from true north. `at` needs
  the landmark's `location`. At most 256 units, within 50 km of the
  location.
- Units come only in a file a package ships. Pasted text holds none: they
  are left out, and said.
- **On a real map** a new game places a blueprint that has a `location` and
  units by itself, as one. Each unit goes through the map's projection as a
  located asset does, so it stands exactly where its asset would stand by
  itself and its decks meet its neighbours'.
- The blueprint **stands in** for the assets that are its units, and for
  what its landmark lists under `stands_in_for` (assets or other
  blueprints, by key): the map does not place those a second time. It does
  so whether or not it fits the map. Two blueprints for the same thing: the
  first in the catalogue's order is placed, but one that names the other
  under `stands_in_for` has its place whatever the order. The pieces of a
  blueprint that gives way are not placed by themselves.
- **Your own version of a shipped landmark** (#1677). A package of yours,
  from your own git repository, replaces a shipped landmark by naming its
  key in `landmark.stands_in_for`
  (`"core.landmarks-portugal/blueprints/ponte-vasco-da-gama"`). Its units
  may be your own assets or the shipped pieces. It takes the shipped one's
  place only while its own dates say it stands: with `"since": "2030"` the
  shipped bridge is the one placed and offered until 2030, and yours from
  2030. A new game dated 2030 or later has yours, free. In a game that
  reaches 2030 with the shipped bridge standing, the bridge's tile shows
  yours and it is proposed as an upgrade: its owner builds it (the state
  is asked for a bridge on its motorway or railway), and the standing
  bridge is replaced in place. The upgrade costs `upgrade_price_eur`, the
  price of turning the standing one into yours; without that key it costs
  the whole `build_price_eur`. Make the decks of your version end where
  the shipped one's end, so the roads and railways built up to it join
  yours. Without `since` yours replaces the shipped one in every year.
- `real_map.off_map`: `refuse` (the default) places the blueprint only when
  every unit is on the map. `clip` leaves out the units that are off it. A
  unit is on the map when its centre is, or when one of its decks runs onto
  it (#1110).
- **All or nothing.** When a unit cannot stand (its asset is missing, is a
  vehicle or a growing building, or already stands in the city) nothing is
  placed and the reason is logged.
- `datum` says what heights are measured from: `ground` (the default),
  `origin` or `sea`. For now a unit stands as its asset stands by itself
  (`[structure] datum`), and a unit with a `y` other than 0 refuses the
  blueprint: placed assets keep no height of their own yet.
- **Placed, it is one thing.** The game remembers the blueprint, its
  package's version and its units. Nobody moves or removes one unit: the
  removal tool on a unit, with nothing else under it, removes the whole,
  and so does the console (`blueprint remove <number>`). Its card shows the
  name of the whole. It draws its visitors once, at the unit that draws the
  most; the `attraction` of the landmark block is not read yet.
- A save from before the landmark shipped as one blueprint has its pieces
  grouped when it is opened, if every one of them still stands at its
  place. Nothing moves.
- A check for package authors: the deck ends of neighbouring units must
  meet within 10 cm (`Blueprint.DeckEndProblems`; the shipped packages are
  tested for it).
- **What every such landmark holds** (#1665), in its `landmark` block:
  `since`, the date it was built (`"1998"` or `"1998-03"`);
  `build_price_eur`, what building it costs; `rebuild_price_eur`, what
  rebuilding the whole after damage costs (sums of euros, 0 and up; the
  shipped landmarks give them in euros of 2025, #1669). One
  that no longer stands also has `until`, the date it was destroyed. A
  file without the first three is said to lack them, and a landmark
  without a build price cannot be proposed.
- **Never by hand** (#1665). A real landmark is built only at its real
  place. A new game places those built by its date, free. In play the
  props dock has one tile for the landmark, among the landmarks, with its
  own picture (or that of the unit nearest its place) and its name; the
  assets that are its units have none, and it has none in the blueprints
  row. The tile is there from the date in `since`, on a map that holds
  the place. Picking it shows the whole where it stands in reality. A
  click on the map opens its card: its picture, its build price and a
  build button, which alone proposes it. The owner of what it carries
  pays: the city for its own and for a landmark that carries nothing
  (budget line `construction:landmarks`; short of money, a loan is
  offered), the state for one on its roads or railways. A mayor asks
  the state for such a landmark from the same card, offering a share of
  the price; the state weighs it as a national project, outside the
  town's yearly money. It is not turned, moved or undone. A landmark with a unit
  missing from the loaded packages has no tile, and its other units'
  assets keep theirs.

**Ground** (format 3, issue #1656). A blueprint may level or shape the
ground it stands on. The ground is made first, then the units stand on it.

```json
"requires": ["landmark", "units", "ground"],
"ground": [
  {"id": "pad", "mode": "level",
   "outline": [[-60, -45], [60, -45], [60, 45], [-60, 45]], "blend_m": 8},
  {"id": "terraces", "mode": "shape", "datum": "sea", "file": "my-fort.terraces.ground.bin",
   "x": -260, "z": -170, "yaw": 0, "spacing_m": 2, "columns": 261, "rows": 171, "blend_m": 12}
]
```

- `level` is a flat pad at the median height of the ground along its
  `outline`. It holds no heights, so it fits any site. Make the outline
  larger than the building by `blend_m` on every side: the ground fades
  back over that band, inside the outline. `blend_m` is 6 when left out.
- `shape` gives the heights the ground must have, above the `sea` or above
  the ground at the `origin` (its `datum`). They are moved up or down as one to meet the
  ground around them, unless `"absolute": true`. `offset` gives heights
  added to the ground that is there.
- The heights are 32-bit floats, little-endian, row by row from the
  south-west corner (`x`, `z`), in a file beside the blueprint whose name
  ends in `.ground.bin`, or as base64 under `heights` (4,096 at most in one
  blueprint). NaN leaves the ground alone. `spacing_m` is 0.5, 1, 2 or 4.
- One height for the whole patch is `"height_m": 226.6` in place of the
  heights and their grid: a hill to stand on. It needs an `outline`.
- A pad leaves the ground under water, roads, tracks and buildings as it
  is and fades to it over `blend_m`. It is not made on a site so steep that
  it would rise or fall more than 2 m per metre of `blend_m`. Shaped ground
  refuses the whole blueprint where it meets water or anything that stands;
  in a new game the landmark then stands on the ground as it lies.
  Shaped ground with `"datum": "sea"` and `"absolute": true` is the real
  hill: the game takes it for solid rock, which no landslide brings down.
  `"reclaim": true` lets a patch fill water.
- The ground a new game makes at a landmark's real place is free, and so
  is that of a landmark the player proposes: its build price covers it.
  Put down by hand (the scenario editor apart) or from the console it is
  priced as terraforming. Removing the landmark leaves it.
- A blueprint with a `landmark` block and one unit is that asset with its
  ground. With a `location` it is a real landmark and stands only at its
  real place (see "Never by hand" above); placing its asset proposes it
  there wherever the player points, and it is not moved. In the scenario
  editor and in god mode it is put down and moved by hand as any asset,
  and a `level` pad is made where it goes; shaped ground is made only at
  the real place.
- `"offered": false` keeps a blueprint out of the menu: the asset's own tile
  puts it down.
- Ground comes only in a file a package ships, not in pasted text.
- A check for package authors: no unit may stand partly on the flat of a
  pad and partly off it (`Blueprint.GroundProblems`).
- Not built yet: its keeper and who may change it, the state's support
  and a private partner as ways to fund it, building time, stages (a
  model and a date for each), its removal by vote, and the other sections
  of [the format](design/BLUEPRINTS.md).

At most 64 platforms, 512 parts, 16 stations and 16 links a part. A
preset put down costs the sum of its parts (platforms, structure, parts
and facilities at the ruleset's prices) and is undone in one step. The
shipped presets are in `core.stations`: the ordinary, main, high-speed,
underground and vacuum-tube stations rebuilt from platforms and parts.

The rest of format 3 (landmarks of several models, ground, water, layouts
from parameters) is specified in
[design/BLUEPRINTS.md](design/BLUEPRINTS.md). It is not built yet.

**Transport types.** Car parks, bus, tram and train depots, stops and
stations, coach terminals and freight yards, ferries, monorails, cable cars,
balloon fields and airship masts, street lifts, funiculars, airports, their
ready-made layouts and the airliners they plan for, and the figures tunnel bores are sized with,
are package data (issue #79): TOML files listed under `transport`. The base
game's are the package `core.transport` (`transport/facilities.toml`,
`ferries.toml`, `monorails.toml`, `cable-cars.toml`, `air-tours.toml`,
`street-lifts.toml`, `funiculars.toml`, `airports.toml`, `airport-presets.toml`, `aircraft.toml`,
`tunnel-profiles.toml`, `mobility.toml`, `tankers.toml`, `helicopters.toml`). Every new game reads the base game's first, then
each package's in load order (`TransportContent.Load`, called by
`GameContent.StartGame`): a type whose id is already there replaces it where
it stands, whole; a new id goes at the end of its catalogue. The base game's
are always read, even when a game's set leaves `core.transport` out. A
broken file or type is left out and reported, not the package. Until a game
starts (and in tests) the game uses the base game's, read from
`core.transport` in the base packages folder. Placed facilities, lines and
airports keep their type's id, so a save needs nothing more; a type that is
gone (its mod switched off) is not found, as with any unknown id.

A type may have `first_year` (a whole year, `TransportEra`): its tool is
greyed in the HUD before it, saying so; left out, it is open in any year. The
base game's types have theirs (a tram depot 1880, a rail station 1840, a bus
depot 1920, a funicular 1870, a helicopter service 1950s). Facilities, ferries,
monorails, cable cars, street lifts, funiculars and helicopter services have it.

Each file names its catalogue (`facilities`, `ferries`, `monorails`,
`cable-cars`, `air-tours`, `street-lifts`, `funiculars`, `airports`,
`airport-presets` (`AirportPreset`, ready-made airports of parts, #1415:
docs/AVIATION.md "Presets" has the keys and the code's rules a preset must keep),
`aircraft`, `tunnel-profiles`, and `mobility` (`MobilityServiceType`:
ride-hailing apps, robotaxi fleets, car sharing schemes, #422 to #424),
`tankers` (`TankerType`, #428) and `helicopters` (`HelicopterServiceType`, #425))
and has one table per type, named by its id
(by its class, `turboprop` or `narrow-body`, for aircraft). The keys are the
type's fields in snake_case (`BusBays` is `bus_bays`; the field lists are
`TransportFacilityType`, `FerryType`, `MonorailType`, `RopewayType`,
`AirTourType`, `StreetLiftType`, `FunicularType`, `AirportType`,
`AircraftCategory`), in their own units: metres, m/s, money in cents, times
of day in minutes after midnight. Choices are kebab-case. A key left out
keeps the field's default; each catalogue needs a few (a facility its
`name`, `kind`, `asset_id`, `cost_key`, `width` and `depth`). An unknown
key, a negative number or an unknown choice is an error.

A facility's `needs` list says what must be there before anything runs
(`"line"`, `"stops"`, `"depot"`, `"power"`; TRANSIT.md "What a depot or stop
needs"). Utility types declare theirs in a utilities file's `needs` table
(design/NETWORKS.md "Utility types as package data"). Both feed the tool's
hint, the card's checklist and [NEEDS.md](NEEDS.md).

```toml
catalog = "facilities"

["someone.bus.depot.small"]
name = "Small bus depot, 12 buses"     # translated through the package's languages
group = "buses"                        # where the toolbar lists it; left out, its kind's group
kind = "bus-depot"                     # surface-parking, parking-garage, underground-parking, bus-depot,
                                       # bus-stop, tram-depot, rail-depot, rail-station, coach-terminal, freight-yard
asset_id = "someone.depots/small-depot"  # the model (its footprint should match width and depth)
cost_key = "bus_depot"                 # its row in the ruleset's transport_facilities table
width = 30.0
depth = 40.0
bus_bays = 12
jobs = 30
```

Every type the tools build (all catalogues here but `aircraft`, `tunnel-profiles`,
`mobility`, `tankers` and `airport-presets`, which the airport tool offers) is listed on the toolbar from these files (#610),
so a package's type appears on its own: car parks in the Parking menu, the
rest in the public transport menu, ordered by `group`: `rail`,
`metro-and-light-rail`, `trams`, `buses`, `individual`, `air`, `water`,
`cable-cars` or `funiculars` (the nine of #419; also the entry's dock tab,
docs/UI.md). Left out, a type takes its kind's group (`TransportGroups.Of`).
A facility's icon and the feature a scenario locks it with follow its `kind`.

**Freight yard parts** (#1363). A `freight-yard` may say what it is made of,
as two lists of inline tables. `parts` is the yard as it is, squeezed into its
own ground: what it becomes when a player converts it into a freight terminal.
Its places should have the counts of the yard's `cranes`, `hoppers`, `pumps`,
`forklifts`, `ramps` and `lorry_gates`. `preset` is the same yard at its true
size, a ready-made terminal, checked like any drawing. Inline tables may run
over several lines and end in a comma.

```toml
parts = [
    { kind = "track", role = "loading", x = 0, z = 8.5, length = 60 },
    { kind = "container_pad", x = -20, z = 2.8, length = 20, width = 8, track = 1, count = 1 },
    { kind = "container_stack", x = -20, z = -6.2, length = 20, width = 9, cap_tonnes = 960 },
    { kind = "gate", x = 10, z = -11, count = 1 },
    { kind = "ground_frame" },
]
```

| Key | What it says |
|---|---|
| `kind` | `track`, `gate`, how the tracks join the line (`ground_frame` or `signalled`), or a loading place or store as named in the ruleset's `freight_places` ([RULESETS.md](RULESETS.md)) |
| `x`, `z` | its middle, metres from the yard's middle: +x along the tracks, +z to the railway, -z to the road |
| `length`, `width`, `yaw` | along x and along z, before a turn of `yaw` degrees clockwise |
| `role` | of a track: `arrival`, `departure`, `loading`, `holding`, `siding`, `loop`, `bowl`, `hump`, `depot` |
| `track` | of a place beside a track: which `track` of the list, from 1 |
| `count` | positions, dock doors or gate lanes; left out, as many as the size gives |
| `product` | of a tank or rack: `oil`, `chemicals`, `food`, `gas` |
| `size` | of a silo (tonnes) or tank (m³): one of the ruleset's `steps` |
| `cap_tonnes` | what a store holds, where its ground is too small to say so |

At most 256 parts a list. `parts` must lie within the type's `width` and
`depth`.

A rail depot names the kinds of line its yards serve (issue #433): `yards =
["metro"]`, or a combined site's `yards = ["metro", "light_rail"]` with
`yard_bays = [16, 8]` (the trains each yard holds; left out, they share
`train_bays`). A line runs only from a depot with a yard of its kind; a
rail depot without `yards` runs every train. `bay_length` (metres, issue
#1372) is the length of one bay's shed road: a train longer than that takes
as many bays as it needs (a 400 m set in 200 m bays takes two); left out, a
vehicle takes one bay whatever its length. `below_ground = true` with
`platform_metres` (its stabling roads) makes it an underground depot, dug
like an underground station. A cable car type's `kind` is `gondola`,
`chairlift`, `drag-lift` or `magic-carpet` (issue #426), with
`wind_hold_ms`, `snow_water_mm`, `summer_service`, `travellers` and
`max_length_metres` for when it runs and who rides it, and `lift_pass_cents`
for the day pass tourists buy (docs/TRANSIT.md, "Ski lifts and runs"). Any
facility may give `power_kw` (what it draws from the city's grid) and a
surface one `noise_db` (its sound power); a rail station `airlocks` (a vacuum
tube's pods call only where there are some).
A rail station with `shuttle_booths`, `shuttle_lane_metres` and
`shuttle_loading_lanes` (all above 0) is a car-shuttle terminal (issue
#1197): its check-in booths, metres of queueing lanes and the vehicles that
drive on or off at once; road vehicles board car shuttles only there
(docs/TRANSIT.md, "Car shuttles").

A `tunnel-profiles` file sets any of the figures, by table (`[circular]`
`lining_share`, `min_lining`, `annulus_gap`; `[box]` `wall`, `gallery`,
`inner_wall`; `[horseshoe]` `lining`; `[wires]` `trolleybus`, `tram`,
`suspension`; see [TUNNELS.md](TUNNELS.md)); a later package's value wins.
Not yet: removing a base type, a kind of facility the code does not know,
prices in the type rather than the ruleset's `transport_facilities` table,
and a type's model checked against its footprint when a mod loads (the base
game's are checked by `TransportModelTests`).

**Transit systems.** The kinds of public transport (bus, tram, metro,
intercity...) are a `systems` catalogue (issue #434; the base game's in
`core.transport/transport/systems.toml`, its keys in
[TRANSIT.md](TRANSIT.md), "Transit systems"). A table with a base system's id
(`[metro]`) replaces it whole, keeping its place and its number; a new id adds
a system after the base game's. List the systems file before the facilities
file that names it in a depot's `yards`.

```toml
catalog = "systems"

[regional_express]                    # its id: lower case, '_' between words
name = "Regional express line"        # a line's name in the line tool, translated
guideway = "rail"                     # road, rail, water, cable or beam
track_kind = "heavy"                  # rail only: light_rail, metro, commuter, heavy, high_speed, rack, maglev, vacuum_tube
depots = ["rail-depot"]               # bus-depot, tram-depot, rail-depot, coach-terminal
yard = true                           # a rail depot may have a yard for it
line_tool = true                      # the line tool offers it
automatic_rank = 9                    # an automatic train line tries it after the base game's eight
aliases = ["rx"]                      # other words for the console and scripts
walk_reach_metres = 1500.0
stop_spacing_metres = 3000.0         # how far apart the line wizard puts its stops (#715)
timetable = "intercity"               # urban, frequent, suburban, intercity, high-speed
icon = "train"                        # a HUD glyph: train, tram, coach, electric, freight, transport
line_letter = "RX"
hud_group = "transport"
hud_subgroup = "rail"                  # a transport tab of the dock (docs/UI.md)
ruleset_network = "rail"
ruleset_part = "heavy"                # its types and prices in the ruleset
vehicle_role = "train"                # its vehicles' assets' role
line_group = "rail"                   # counted with the rail lines in the city's statistics
leaves_map = true                     # its lines may run to towns beyond the map...
outside_by_rail = true                # ...by a railway
outside_kmh = 140                     # speed there; the other outside_ keys as in TRANSIT.md
vehicles_name = "trains"              # its vehicles in a message
depot_refusal = "A train line runs from a train depot."
gtfs_route_types = ["106"]            # real lines of these GTFS route types are its own
osm_routes = ["train service=regional_express"]  # and OSM routes with this tag
```

**What a kind of line needs.** Each kind of line or service lists what must be
there before it runs, in a `line-needs` catalogue (issue #829; the base game's in
`core.transport/transport/line-needs.toml`, the words in the file's own header).
A table is named by a system's id, or `lift` or `air`; one with a base id replaces
that list. A line-tool system with no table keeps a depot and two stops.

```toml
catalog = "line-needs"

[regional_express]
name = "Regional express line"
needs = ["depot", "stops"]           # depot, stops, piers, stations, beam, cable, slope, levels, pads
```

A vehicle joins the lines of a system by naming it: `system =
"regional_express"` in the asset's `[vehicle]` table (a road vehicle for a
road system, a rail one for rail, beam or cable).

An unknown guideway, track on a road system, a depot kind that is not a
depot, a `default_at` not in `depots`, an unknown timetable or line group,
an icon that is no glyph name, figures beyond the map out of range, or a
word two systems use is an error of the systems file; a vehicle whose
`system` is not one in play, or runs on another way, is a warning of the
asset checks. Not yet: a new guideway or kind of track, and behaviour beyond
the keys above (a system runs as the base system its guideway and track are
like).

**The build dock.** The dock (docs/UI.md, "The build dock as data") has
seven categories (`roads`, `transport`, `zones`, `utilities`, `services`,
`landscape`, `more`), each with tabs; the transport tabs have sections
(`rail` has `heavy`, `high-speed`, `freight`, `future`). A package changes it with TOML
files listed under `dock`, without code (issue #459). Each table is a
category, a tab or a section, named by its path:

```toml
["transport/space"]                    # a new tab of Transport
name = "Spaceports"                    # translated through the package's languages
icon = "plane-takeoff"                 # a glyph the game ships (docs/ASSETS.md)
order = 9                              # its place: lower first (the nine groups are 0 to 8)
tools = ["transport.someone.spaceport*"]   # tool ids it holds; a trailing * for every id that starts so
also = ["transport.lines.panel"]       # tools shown here as well as in their own tab
groups = ["Spaceports"]                # toolbar groups whose tools come here (a plugin's group)
modes = ["rocket"]                     # transit modes it is for, kebab case

["transport/rail/heritage"]            # a new section of Rail
name = "Heritage railways"
icon = "train-front"
tools = ["transport.someone.steam-shed"]

["transport/buses"]                    # a tab that exists: only what is given changes
tools = ["transport.someone.minibus*"] # lists add to its own

["harbour"]                            # a new category (rarely)
name = "Harbour"
icon = "waves"
order = 7

["harbour/quays"]
name = "Quays"
```

- **Keys**: `name` (a new entry needs one), `icon`, `picture` (kept for the
  rendered pictures, #466), `order`, `key` (a category's or tab's
  shortcut), and the lists `tools`, `also`, `groups` (tabs only) and `modes`
  (tabs and sections). Ids are 1 to 64 of a-z, 0-9 and `-`.
- **Where a tool goes**: where its own entry says, then the tab or section
  whose pattern matches its id best (the longest; an exact id before a
  prefix; a later package before the game and earlier packages), then the
  tab that takes its group. A transport type goes to the tab of its
  `group` ("Transport types" above), in the section that names it.
- **Taking over**: a group or a mode is in one place; a package that names
  one takes it from where it was.
- **Errors** (an unknown key, a new entry with no name, a tab of no category,
  a section with `groups`, a `*` not at the end) leave that table out and are
  listed against the package on the Content page, under "build dock".

Code: `Core/Dock/` (`DockCatalog`, `DockDefaults`, `DockContent`; tested in
.NET by `DockCatalogTests`).

**Sounds and music.** A package adds or replaces sounds and music tracks with
an `audio.toml` at its root; the base game's are the package `core.audio`. A
sound is replaced by giving its id, `[gain]` (0 to 1) turns a sound or a music
track down, and the package's `CREDITS.md` names each file's author, source and
licence (CC0, public domain or CC BY). Its sounds are heard only while the
package is switched on, or in a city loaded with it. See
[AUDIO.md](AUDIO.md), "Sounds in packages".
Asset packages (buildings, props, trees and vehicles from glTF models) are
made with the separate asset editor; their `assets/<id>/asset.toml` format is
in [ASSETS.md](ASSETS.md). Every game loads the assets of all its packages,
the base game's (`core.europe-starter`, `core.europe-vehicles`) exactly like
a mod's: zoning grows the buildings that fit a plot, the props tool places
props and trees, and traffic draws the vehicles ([ASSETS.md](ASSETS.md), "In
the game"). To try a package, put its `.osmod` (or its folder) in
`<persistent data>/Mods`, switch it on in the main menu's Content page and
start a new game.

## Region kits and names per culture

A region kit bundles what makes a place feel like itself (issue #771). A package adds one with a
`regions/<id>.toml`; a later package's kit with the same id replaces an earlier one. A kit is data
only: no country is named in the code. The game ships, among others,
`core.kit-us` (the United States) and the Canada kit in `core.region-north-america` (#779), and the
culture names in `core.names`.

The `ruleset` of a kit is what a new game on a map of its countries plays by when neither a scenario
nor the player chose one (#1795). In order: the scenario's ruleset; the player's; the one the map's
country's kit names; a loaded ruleset whose own `country` is the map's (the first by id); the default
one. The new-game page picks it in the list beforehand and says why. When the package of a kit's
ruleset is missing or switched off, the game says so and goes on to the next in order. A saved game
keeps the ruleset it was made with.

```toml
id = "us"                        # lower case letters, digits and '-'
name = "United States"
countries = ["US"]               # ISO 3166 codes: what picks the kit for a map's place or a ruleset's country
units = "imperial"               # "metric" or "imperial"
culture = "us"                   # the names culture below; left out, the country's own code, else the neutral one
buildings = "NorthAmerica"       # a building tradition: Generic, Iberian, LowCountries, British, Nordic, CentralEurope, Mediterranean, NorthAmerica
ruleset = "core.rules/default"   # optional: the ruleset the region plays by, as "package/ruleset"
packages = ["core.europe-signs", "core.vehicles-united-states"]   # packages the kit's models and vehicles come from
region = "north-america"         # optional (#962): the world region the kit is of; left out, the region of its countries
picture = "core.kit-us/strip-mall"   # optional (an example id): an asset whose picture stands for the region on the new-game page
traffic = "right"                # optional: "left" or "right", the side a new game on the kit's country drives on
# traffic_exceptions = ["VU"]    # optional (#1503): those of the kit's countries that drive on the other side
calendar = "core.festive/north-america"   # optional (#761, #785): its festive lights and city events, "Region calendars" below

[signs]                          # speed limit signs of its own (SpeedSignStyle); or, above the first table,
                                 # signs = "vienna" for a convention of a package ("Sign conventions" below)
id = "us"                        # left out: the kit's id
model_prefix = "core.europe-signs/speed-limit-mph-"   # the model of a limit is this plus its number
limits = [5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80]
# zone_prefix = "...", zone_limits = [...]   plates for entering a speed zone
# lane_signs = true                           a sign for each lane signed otherwise than its road

[rail_boards]                    # lineside speed boards on railway track (RailBoardStyle, #1002); optional
id = "us-rail"                   # left out: the kit's id
model_prefix = "core.europe-signs/rail-speed-mph-"   # the board of a speed is this plus its figure, in the kit's units
limits = [5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95, 100, 105, 110, 115, 120, 125]

[markings]                       # road markings (RoadMarkingStyle); every key is optional
centre_colour = "yellow"         # "white" or "yellow"; lane_colour the same
dash_length = 3.0                # metres; dash_gap, fast_dash_length, fast_dash_gap, fast_from (m/s)
parking_edge = "none"            # "none", "solid" or "dashed"; also shoulder_edge, buffer_edge, bike_edge, mouth_edge
give_way_teeth = true            # also outer_edge_lines, compound_turn_lane_lines, solid_where_change_banned,
                                 # unmarked_crossing_edges, lane_arrows, zebra_bar, zebra_gap, zebra_length,
                                 # stop_line_width, give_way_dash, give_way_gap, centre_line_from_width, double_line_spacing,
                                 # level_crossing_stop_line
bus_lane_colour = "red"          # "none", "red", "green", "blue" or "yellow" (#1406); also tram_lane_colour, bike_lane_colour
lane_symbols = true              # the word on bus lanes and the bicycle on cycle lanes; bus_lane_text = "BUS"
bay_lines = true                 # lines between parking bays; taxi_text, police_text, loading_text for reserved ones
box_colour = "yellow"            # "white" or "yellow": box junctions and stretches kept clear; hatch_colour the same
words = "STOP, SLOW, LOOK RIGHT" # what the text tool offers: Latin capitals, digits and - / ! + .

[currency]                       # money shown when the ruleset names no currency; display only, as the ruleset's table is
code = "USD"
symbol = "$"
format = "{symbol}{amount}"
price_scale = 1.1                # how many of it one unit of the simulation's money is shown as

[models]                         # optional (#962): the models the game places by itself, as full asset ids (these ids are examples)
lamp = "core.kit-us/cobra-head-lamp"
stop = "core.kit-us/stop-sign"
# give_way, turn_on_red, no_turn_on_red, bus_gate, road_closed, bollard,
# distribution_pole, pylon_132kv, pylon_400kv, buffer_stop, signal_box,
# lorry_route, no_through_lorries, no_lorries, road_works, no_entry,
# traffic_cone, works_barrier, pedestrian_barrier
```

The Canada kit, `core.region-north-america/regions/ca.toml`, sits beside the US kit. Both build
North American buildings and play by `core.rules-north-america/north-america` (see "The North
American ruleset" in [RULESETS.md](RULESETS.md)). Canada differs where the country does: it reads
km/h (`units = "metric"`), its speed signs are the white MUTCD Canada Rb-1 plates in km/h
(`core.region-north-america/na-ca-speed-limit-<n>`), it shows Canadian dollars, and it names people,
firms and districts in English and French (the culture `canada`, in
`core.region-north-america/names/canada.toml`). One kit covers the whole country; Quebec's ARRÊT
stop signs are not drawn yet. Its road markings are the US kit's: yellow centre lines.

- **Checked when loaded.** An unknown key, a number out of its range, a list over 200 entries, a
  control character or a bad id leaves the kit out, and the reason is logged with the file and key.
  A kit that asks for a package that is not loaded is kept, and the missing package is logged.
- **Signs, markings and boards are the kit in force's** (#962), whatever units the player reads: Japan's
  signs stand in Japan and nowhere else. A kit without signs gets the default convention in its own units, and
  one without `[markings]` the markings that go with its signs. A kit without `[rail_boards]` uses the game's
  plain board for its units (#1002); a speed with no board of its own shows the highest board below it.
  With no kit in force a real map is signed by the default convention, in km/h. On an invented one the
  player's units choose: the Vienna signs in km/h, the United States' in mph.
- **East Asia's kits** (#969) are in `core.region-east-asia`: `east-asia`, the region's own kit
  with no countries (for an invented map), and `jp` (Japan, with its own speed
  signs `jp-speed-limit-<n>` in blue figures), `cn`, `kr`, `tw`, `mn` and `hk` (Hong Kong and
  Macau), each with its region, picture, traffic side, `[models]` (the street light, the
  utility pole, and Japan's or China's stop and give-way signs), currency, centre-line colour
  and culture of names (`ja` from
  `core.names`; `zh`, `ko`, `zh-tw`, `mn` and `zh-hk` from the pack's own `names/`). The pack
  writes them from `Tools/assets/region_east_asia_data.py`.
- **The kit in force** (#962) is chosen when a game starts or loads: the kit of the map's country
  (or the ruleset's), else the kit of the game's first home region (`id` equal to the region's,
  else the last kit naming that region with no countries). Regions a sandbox player adds do not
  count, and an invented map where every region is home has no kit. `RegionKitCatalog.InForce` holds it, and
  `CultureFor(country)` gives the culture to name things in.
- **`[models]`.** A slot names the model the game places by itself: a street `lamp`, the `stop` and
  `give_way` signs, `turn_on_red` and `no_turn_on_red` plates, `bus_gate`, `road_closed`, `bollard`,
  the `distribution_pole` and the `pylon_132kv` and `pylon_400kv` towers, the `buffer_stop` and the
  `signal_box`; the lorry signs `lorry_route`, `no_through_lorries` and `no_lorries` (#736); at
  road works the `road_works` and `no_entry` signs, the `traffic_cone`, the `works_barrier` and the
  `pedestrian_barrier` (#730). The model must be in a loaded package; otherwise the game's own is placed. The
  model's frame is the game's own model's: the same origin, facing and size class. An unknown slot
  leaves the kit out.
- **`[currency]`.** A game shows its ruleset's currency; when the ruleset names none, as the default one,
  it shows that of the kit in force (#1629); when neither names one, bare numbers. It is not saved: a
  game saved before its kit had a currency shows it once loaded. Only how money is written changes, never an
  amount. The keys are the ruleset's ([RULESETS.md](RULESETS.md#currency)).
- **`traffic`.** A new game on the kit's country drives on that side when the player left the
  sides at their defaults. A save keeps its own sides. A kit for several countries lists those that
  drive on the other side in `traffic_exceptions` (#1503): the Pacific kit keeps left, and Vanuatu,
  Palau, Micronesia and the Marshall Islands keep right. A country in no kit keeps right, so every one that
  drives on the left is in one (#1713): `europe-left` in `core.europe-signs` says it for Ireland, Malta and
  Cyprus and says nothing else, and the `africa` kit for those of its countries with no kit of their own.
- **One country, one kit.** No two shipped kits list the same country. A kit for a whole region
  names no countries, or those that have no kit of their own and need something said (`africa`, `latin-america`).
- **Not in a kit yet:** rail gauges. Which assets show is the asset's
  own `regions` and `countries` (ASSETS.md, "Worldwide content"), not the kit's `packages`.

### Sign conventions

A convention is a set of speed limit signs that several region kits can share (#962). A package adds one with
a `signs/<id>.toml`; a later package's convention with the same id replaces an earlier one. A kit picks it with
`signs = "<id>"`.

```toml
id = "vienna"
name = "Vienna Convention"

[metric]                         # the signs in km/h; [imperial] the ones in mph. At least one of the two
model_prefix = "core.europe-signs/speed-limit-"   # the model of a limit is this plus its number
limits = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120, 130]
zone_prefix = "core.europe-signs/zone-"           # optional: plates for entering a speed zone
zone_limits = [20, 30, 40, 50]
lane_signs = true                # optional: a sign for each lane signed otherwise than its road
```

The place picks the convention, and the player's units only choose between its two sets. A convention with
one set shows it to every player: American signs are in mph for someone who reads km/h too. The game ships
`vienna`, the default, `us`, and `uk` (the red ring in mph), all in `core.europe-signs`; its `gb` kit there names
`uk` for the United Kingdom, Guernsey, Jersey and the Isle of Man, and says nothing else yet. A convention a kit names but no package has is
reported, and the default is used.

### Region calendars

A region's festive lights (issue #785) and the events its cities hold (issue #761) are a file
`calendars/<id>.toml` of a package; a kit names it with `calendar = "package/id"`. Rest days and
public holidays are not in it: they are the ruleset's ([RULESETS.md](RULESETS.md)). The game's own
are in `core.festive`, written by hand.

id = "somewhere"
countries = ["KW"]               # optional: countries with no region kit of their own

[[festive]]                      # the first that covers a day is hung
name = "Christmas lights"        # English, translated when shown
from = "12-01"
to = "01-06"
motifs = ["core.festive/motif-star", "core.festive/motif-bell"]   # up to 6, in turn on the lamp columns
strings = "core.festive/string-warm-"   # over the street: this and 10, 16, 22 or 30, metres between its posts

[[event]]
id = "market"                    # saves name it
name = "Weekly market"
kind = "market"                  # "festival", "market", "concert" or "race"
day = "main_rest"
start = "08:00"
hours = 6                        # it must end by 02:00
stay = 60                        # minutes one person stays; a concert's or run's whole length when left out
draw = 40                        # thousandths of the residents in reach
visitors = 5                     # from outside, per cent of the residents who come
capacity = 4000
catchment = 3000                 # metres; left out, the whole city
population = 1000                # held from this many residents on
places = ["square", "park"]      # the kinds of place that may hold it, the best first
closes = 80                      # metres round the place shut to vehicles; left out, none
# route = 10000                  # a race's length, metres; only a race has one
needs = ["police", "health"]     # service categories; without one near, half the people come
cost = 300                       # the simulation's money, each day
cost_per_head = 0.3
income_per_head = 0.5

**When** is one of these, in either table:

| Keys | Days |
| --- | --- |
| `date = "MM-DD"`, or `from` and `to` | A date, or a stretch, which may run over the new year |
| `easter`, `chinese_new_year` or `diwali` = days | So many days from it (negative before) |
| `islamic = "MM-DD"` | A date of the Islamic calendar |
| `month`, `weekday` and `week` | The nth such weekday of a month, -1 the last |
| `on = "festivals"`, with `before` | Every holiday of the ruleset with `festival = true`, and so many days before |
| `day`, with `every_weeks`, `season` and `week_of_season` | A day of the week by its part: `main_rest`, `other_rest`, `rest`, `eve` (the last working day), `workday` or `any`. Seasons turn round south of the equator |

`days` makes any of the dates (not a weekly day) a stretch of up to 120.

- **Which one is in force:** the kit's of the place's country, else the one that lists the country,
  else the region's, else `core.festive/world`. The world's events are held everywhere; one with
  the same id in the region's calendar takes its place. Festive periods are the region's alone, or the
  world's when it lists none.
- **Where events are held:** a service type says so with `holds = "square"` or `holds = "park"`
  ([design/SERVICES.md](design/SERVICES.md)).
- **Your own motifs.** A motif is a prop as `Tools/assets/festive_lights.py` makes them: a figure
  1.4 m deep in all, its brackets towards -Z, its bottom at 0, with `light_*` materials, which glow
  at night in their own colour. A string runs along X between two posts of its own.
- **Checked when loaded.** An unknown key, a value out of its range or an id used twice leaves the
  file out, and the reason is logged. At most 40 periods and 40 events.

Not yet: dates of the Hebrew calendar, of Holi and of Vesak, and a stretch that begins or ends
relative to another holiday.

### Names per culture

People, firms and districts are named in the region's style (issue #774). A package adds a culture
with `names/<culture>.toml`; a later file for a culture replaces it. The patterns are those of street
names (`docs/MAPS.md`, "Street names"): each `{part}` is replaced by one entry of the part's list, and
one entry of each kind of name is picked from the world seed and a key (a household's, a firm's, a
district's id), so every machine gives the same name.

```toml
culture = "ja"                   # "" is the neutral culture every other one falls back on

[patterns]
person = ["{family} {given_m}", "{family} {given_f}"]   # family name first; two lists keep masculine and feminine apart
firm = ["{family} {trade} Co.", "{place} {trade} K.K."]
district = ["{place}-cho", "Shin-{place}"]

[parts]
family = ["Sato", "Suzuki"]
given_m = ["Haruto", "Ren"]
given_f = ["Yui", "Hina"]
trade = ["Shoten", "Insatsu"]
place = ["Sakuragi", "Matsubara"]
```

- **Kinds:** `person`, `firm` and `district`. A kind a culture leaves out takes the neutral culture's.
- **Culture lookup:** the culture itself, else the language before a `-` ("pt" for "pt-br"), else the neutral one.
- **Plausible and respectful:** write invented pairings of common names. Never name a real living
  person, a real firm or a name that is a slur. A culture with grammatical agreement (gender, case)
  keeps the agreeing words in separate lists, as the Portuguese file does for given names.
- **Display only:** names never reach the simulation or a save by themselves.
  `CultureNameCatalog.Current.Generate(culture, kind, seed, key, inUse)` gives a name for a district or
  a firm. Names are cleaned as street names are and cut to 40 characters.
- **Residents (issue #758):** the cards name households, people and firms through `ResidentNames`
  (`Household(householdId)`, `Person(householdId, personId, sex, role)`, `Firm(firmId, industryId)`).
  A name is a hash of the world seed and the persistent id, so it is the same on every machine and
  after a reload, and nothing is saved. Only the culture of the region kit of the home's country is
  used, with no mix of other cultures; a country with no culture of its own gets the neutral names.
  A file opts in with three more keys, written before `[patterns]`:

```toml
person_order = ["{family} {given}"]   # "{given} {family}" for given name first; {family2} for a second family name
spouses_keep_names = true             # a partner draws their own family name; false: they take the household's
# [parts] needs family, and given or given_m and given_f (the sex picks the list)
```

  Children and the head of a household take the household's family name; a lodger always draws their
  own. A file without `person_order` keeps its `person` patterns, and every resident is then named whole.
  People's names may repeat, as in real cities. Firm names do not avoid each other, so that a name never
  depends on the order the cards were opened in.
- **Shipped cultures** (`core.names`): neutral, Portugal (`pt`), the United States (`us`) and Japan
  (`ja`, in Latin letters, family name first).

## Lua

Lua 5.2 through [Lua-CSharp](https://github.com/nuskey8/Lua-CSharp), wrapped
by `LuaSandbox` (`Assets/OpenSquare/Scripting/`), the only class that
touches the interpreter.

- Available: base library without `dofile`, `loadfile`, `load`, `require`,
  `collectgarbage`; `string` (no `string.dump`), `table`, `math`, `bit32`,
  `coroutine`. Not available: `os`, `io`, `debug`, `package`.
- `math.random` uses the game's seeded random streams, reseeded on every
  entry from the world seed, the package id and the tick. `math.randomseed`
  does nothing. There is no wall clock.
- `game.tick()`, `game.date()`, `game.log(text)`, `game.stat(name)`,
  `game.is_unlocked(feature)`, and `game.command(name, args)`, which queues a
  command for the next tick like a player action. Scripts change the world
  only this way. The commands they may call are registered in
  `ScriptCommands` and listed in [RULESETS.md](RULESETS.md).
- `game.query(name, args)` reads the world (taxes, fees, loans, policies,
  who the script acts for...), `game.can(name, args)` asks whether a
  command would be accepted now, and `game.api` holds the plugin API's
  version and level: see [PLUGINS.md](PLUGINS.md).
- `sortedpairs(t)` iterates in a fixed key order: numbers ascending, then
  strings (by character code), then `false`, then `true`. A table, function
  or other key has no order that is the same on every machine, so it is an
  error. Use it whenever the result depends on iteration order.
- **Only from hooks.** `game.command` is refused while a file is read: a
  ruleset, scenario, goods, fiscal, service, utility, governance or policy
  file, or a plugin's. Every package's files are read at every start and
  load, chosen or not, so a command there would act again and again, without
  a vote. A ruleset or scenario may act only from its calendar hooks
  (`on_new_day`, `on_new_month`, `on_new_year`), and only the chosen ones'
  hooks run; its `tax_due`, seat functions and conditions may not act. A
  plugin acts from its calendar hooks, event handlers, tools and buttons
  (`LuaSandbox.CommandsOpen`, `RunWithoutCommands`).
- **Budgets** (`Scripting/LuaLimits.cs`). Every entry has an instruction
  budget (5 million by default). A script that runs past it is stopped in a
  way Lua cannot catch: its entry's cancellation token is cancelled, so
  neither `pcall`, `xpcall` nor `coroutine.resume` keeps it going, and a
  loop of them stops too. The hook runs inside coroutines as well, and
  making one (`coroutine.create`, `coroutine.wrap`) costs 1000
  instructions, since a short coroutine ends before its own count reaches
  the hook. The built-ins whose work the hook cannot see are replaced by
  budgeted ones:
  `string.find`, `match`, `gmatch` and `gsub` run on the game's own port of
  Lua 5.2's matcher (`LuaPattern`), which counts each step against the
  entry's instructions (each character of a `[...]` set it reads counts
  too), so a pattern that backtracks without end is stopped, and the
  watchdog below is checked while a long match runs;
  `string.rep`, `string.format`, `table.concat` and `gsub` refuse a result
  longer than 1 Mi characters (an ordinary error), and an entry may build at
  most 16 Mi characters with them in all. The string functions that copy
  (`sub`, `upper`, `lower`, `reverse`, `char`) count against those 16 Mi
  characters too, and `string.byte`, `table.unpack`, `pack`, `insert` and
  `remove` at a position, `sort` and `sortedpairs` charge an instruction
  per value they move (`sort` and `sortedpairs` n log n); `table.unpack`
  gives at most 2^20 values. `string.format` turns a table with
  `__tostring` into its text before it bounds the result. Character classes (`%a`, `%d`...)
  are ASCII, as in C, so a pattern means the same on every machine. A
  wall-clock watchdog stops an entry that takes over 2 seconds whatever it
  does; it is a last resort, since real time differs between machines (and
  so a game stopped by it can desync). The state stays usable after a stop.
- **Allowances.** A plugin's calendar hooks and event handlers share 10
  million instructions per tick (`Plugin.TickBudget`), and its panel draws,
  buttons and tool callbacks 4 million per frame (`Plugin.FrameBudget`); an
  entry gets at most what is left, and none runs once it is spent. Every
  entry costs at least 1000. When its hooks and handlers are stopped for
  their budget three times in a row (`Plugin.MaxBudgetFailures`), they are
  turned off for the rest of the game, with a message on the timeline; that
  is saved (section `plugins`, `PluginSaveSection`), so a loaded game and a
  joiner call the same handlers. Panels and tools that keep running over are
  turned off until the game is loaded again (local, not saved).
- **Strings built with `..`** are bounded as well (`LuaConcatGuard`): every
  chunk is compiled, then each concatenation in it is followed by a probe
  that refuses a result over 1 Mi characters (an ordinary error) and charges
  the copy to the entry's instructions. The string metatable is hidden
  (`getmetatable('')` is `false`) so the probe cannot be undone.
- **Memory.** What a Lua state holds is estimated (`LuaMemory`: everything
  reachable from its globals, registry and running locals, through tables,
  upvalues (what a kept `gmatch` or `sortedpairs` iterator holds included)
  and coroutines, each object counted once, the same on every machine)
  after a file is read, after an entry of 250 000 instructions or more,
  every 16 entries, and during a long entry (at about 256 000, 512 000,
  1 million... instructions, the same points on every machine). Over 64 MB (`LuaSandbox.MemoryCap`) the entry fails
  (`LuaStop.Memory`). A plugin is then stopped at once: its hooks and
  handlers are turned off (saved, as for budgets) and its state is rebuilt
  empty (`LuaSandbox.Rebuild`), so what it grew is let go; when its panels
  or tools grew it, those are turned off and their state rebuilt. A
  ruleset's failing hook is reported like any other failure.
- **Reading what a file returns.** The table a content, ruleset,
  scenario, governance or policy file returns is read after the script has
  ended, so the reading has its own limits: at most 100 000 values per file
  (`LuaData.MaxValues`), a table counted every time it is reached, and at
  most 10 000 entries in one list or table that a ruleset or scenario field
  reads whole (`LuaTableReader.MaxItems`). Reusing a small table in a few
  places is fine; sharing one at every level of a deep table, or one long
  list from every entry of another, is refused with a message.
- Numbers crossing into the simulation are converted to fixed point
  (cents, basis points, centimetres) once, at the boundary, rounding half to
  even. Avoid `math.sin` and friends in results that matter: they may differ
  between platforms.

## Rulesets and scenarios

Country and local rules are Lua rulesets; scenarios add a starting point,
unlock rules and objectives. A package lists them under `rulesets` and
`scenarios` in its manifest. The game ships `core.rules/default` (the
municipality runs every service and sets every tax),
`core.rules-portugal/portugal`, `core.rules-france/france` and the
example scenario `core.scenarios/river-town`. Government hierarchies
(offices, who appoints whom, what each office may do) are listed under
`governance` and described in [GOVERNANCE.md](GOVERNANCE.md).

Everything a ruleset or scenario can contain, every hook, command and
statistic, and the C# calls other systems use, is in
[RULESETS.md](RULESETS.md).

`Rules.Choose` picks the ruleset for a game: a scenario's choice is imposed
and locked; otherwise the player's; otherwise the default. `Rules.Activate`
puts it in force, and `RulesetHookSystem` runs its calendar hooks on the
main thread after player commands, every new day, month and year.

## Plugins

A general Lua plugin is a file listed under `plugins` in the manifest. It
runs in its own `LuaSandbox` with exactly what rulesets have (the libraries
and `game.*` calls above); it can also add UI panels (see "Plugin panels"
below), add toolbar tools (see "Plugin tools" below), react to events (see "Plugin events" below) and
list goals, challenges and new-game modifiers ([PLUGINS.md](PLUGINS.md) "Goals
and challenges", #811). The plugin API
proper, versioned and kept stable (what a plugin may read with
`game.query`, which commands it may issue, the permissions it declares and
whose office its commands need), is in [PLUGINS.md](PLUGINS.md). A tiny
plugin, `plugins/hello.lua`:

```lua
return {
  id = "hello",          -- optional: defaults to the file name ("hello")
  name = "Hello",        -- optional: shown when it fails
  permissions = { "game.pace" },  -- what its commands may need (PLUGINS.md)
  on_load = function()
    game.log("hello loaded")
  end,
  on_new_month = function(date)
    if game.stat("population") > 1000 then
      game.command("set_calendar_pace", { pace = "week" })
    end
  end,
  on_unload = function()
    game.log("hello unloaded")
  end,
}
```

- **Lifecycle.** When a game starts or a save is opened, every plugin of the
  game's packages is read and its `on_load` called, in package load order
  and then in the order the manifest lists them (`Plugins.Load`, from
  `GameContent.StartGame`). `on_new_day`, `on_new_month` and `on_new_year`
  receive `{ year, month, day }` and run on the main thread every new day,
  month and year, after the ruleset, the scenario, politics and governance
  (`PluginHookSystem`). `on_unload` runs when the game's packages are
  replaced, last loaded first. Every hook is optional.
- **`on_load` and `on_unload` may not call `game.command`**: they also run
  when a save is opened or left, so a command there would change the world
  twice. Such a plugin is reported and left out. Change the world from a
  calendar hook. The clock `on_load` sees is not the city's.
- **Errors never stop the game.** A plugin that cannot be read or whose
  `on_load` fails is left out; the reasons are logged and kept in
  `Plugins.Errors`. A calendar hook that fails is logged and posted to the
  timeline once per message, and the plugin keeps running on later days:
  dropping it would make a city played on differ from the same city loaded
  from a save. The one exception is a plugin stopped for its budget three
  times in a row, whose hooks and handlers are turned off, and that is saved.
- **No state of its own.** A plugin must keep nothing between calls in Lua
  globals, upvalues or tables: they are not saved, so a loaded game would
  behave differently from one played on. Decide every hook from what the
  world says now (`game.date()`, `game.stat(...)`, `game.is_unlocked(...)`)
  and keep anything to remember in the world, changed through
  `game.command`. Constants and lookup tables set up while loading are fine.
  The same holds for rulesets and scenarios (see [SAVES.md](SAVES.md)).
- **Panels and tools run in a Lua state of their own** (issue #513): when
  a plugin has `panels` or `tools`, its file is read twice, once for its
  hooks and handlers and once for its panels and tools (`on_load` and
  `on_unload` run in both). Panel draws, buttons and tool callbacks run
  only on the machine of the player who uses them, so whatever they leave
  in a global never reaches the hooks and handlers, which run on every
  machine and must agree. Share nothing between the two except through the
  world.

Code: `Assets/OpenSquare/Scripting/Plugin.cs`.

## Trusted C# plugins

For heavy new systems (a new DOTS system, a traffic model) a package can
carry C# assemblies (issue #368). They are **not sandboxed**: the code can
do anything the player's account can. So the game loads them only with
both of these, and never quietly:

1. **A signature by a key the player trusts** (see "Signing"). Unsigned
   packages, packages signed by a key nobody here has trusted and packages
   whose signature is broken never run C#, whatever else.
2. **The player's explicit permission for exactly that code.** On the
   Content page a C# package's item says **C# allowed**, **C# needs your
   permission** or **C# blocked**, with the reasons, the code's hash and its
   assemblies. "Allow its C# code..." first shows what not sandboxed means
   and who signed it; only "Allow and load it" grants it. The permission is
   bound to the package id, the SHA-256 of its assemblies (each one's path,
   length and bytes, in manifest order: `TrustedCode.Hash`) and the signing
   key's fingerprint, so an update or the same code signed by another key
   asks again. "Revoke C# permission" takes it back. Permissions live in
   `<persistent data>/trusted-plugins.toml` (`TrustedCodeConsents`), outside
   the content folder, so no package can bring one; entries that do not
   parse are dropped. A change takes effect when the next game starts.

The package lists its assemblies; listing any makes it a C# package
whatever `kind` says, so the mod manager always marks it:

```toml
id = "someone.heavy-traffic"
version = "1.0.0"
api = "1"
assemblies = ["bin/HeavyTraffic.dll"]   # .dll paths inside the package, loaded in this order
```

The assembly references the game's (`OpenSquare.Scripting.dll` and
whatever else it uses, from the game's `Managed` folder) and has public
classes implementing `ITrustedPlugin` with a public parameterless
constructor:

```csharp
public sealed class HeavyTraffic : ITrustedPlugin
{
    public void OnLoad(TrustedPluginContext context)
    {
        context.AddSystem<HeavyTrafficSystem>();   // runs in the simulation tick until unloaded
        context.Log("ready");
    }

    public void OnUnload() { }
}
```

- **Lifecycle.** After the Lua plugins, `GameContent.StartGame` calls
  `TrustedPlugins.Load`: for each package in load order it checks the code
  (`TrustedCode.Check`), loads exactly the bytes it hashed
  (`Assembly.Load(byte[])`, never a second read of the file), creates every
  plugin class in order of full type name and calls `OnLoad`. When the
  game's packages are replaced, `OnUnload` runs, last loaded first, and the
  systems added with `context.AddSystem` are removed and destroyed. .NET
  cannot unload an assembly from the running game: the same bytes are
  loaded once per run, and a changed plugin needs the game restarted.
- **The context** (`TrustedPluginContext`): the package (to read its own
  files), the simulation `World`, `Log`, `Issue(command)` (queued for the
  next tick for the game's host, like a Lua plugin's commands, so the host's
  offices decide whether it applies) and `AddSystem`. Unity does not scan
  late-loaded assemblies for systems, so add them this way. Events: see
  "Plugin events"; Lua queries can be added with `ScriptQueries.Register`
  (and commands with `ScriptCommands.Register`) under the package's id as
  prefix; the game's own cannot be replaced, and what a plugin added while
  it loaded is removed when it unloads (#587). A project to start from:
  `Tools/modding/csharp-plugin-template`.
- **Same rules as the game's own code.** Deterministic (no wall clock, no
  unseeded randomness, no iteration order of hash sets deciding results),
  state that matters kept in the world and saved, the world changed through
  commands. `OnLoad` and `OnUnload` also run when a save is opened or left,
  so they must not issue commands. A save records its packages
  (`ModSetRecord`), not whether their code ran: opening a save whose C#
  package is not allowed runs it without that code, and the Content page
  says why.
- **Errors never stop the game.** A package whose code may not load, an
  assembly that fails to load, a plugin whose `OnLoad` throws: each is left
  out, logged, kept in `TrustedPlugins.Errors` and shown on the Content page
  under "Errors of the last game".
- **Builds.** Loading assemblies needs the Mono scripting backend, which
  player builds use; an IL2CPP build refuses C# plugins and says so.
- **For authors**: sign the package with your own key (`ossign`, see
  "Signing"), trust that key on the Content page, allow the code. Every
  rebuild changes the hash, so re-sign and allow it again.
- In multiplayer every player must run the same C# plugins as the host
  (same code hash, run on both sides or neither; [MULTIPLAYER.md](MULTIPLAYER.md)).
- Still to do: removing the Lua queries a plugin registered when it
  unloads, and an author template project.

Code: `Assets/OpenSquare/Core/Modding/TrustedCode.cs` (the gate and the
permissions, plain .NET), `Assets/OpenSquare/Scripting/TrustedPlugins.cs`
(loading), `Assets/OpenSquare/UI/Menu/TrustedPluginPanel.cs` (the
Content page).

## Plugin events

Beyond the calendar hooks, a plugin can react to what happens in the city
(issue #364): a building finished, an election, a disaster. Handlers go in
the plugin's table, under `on` by event name, and `on_event` hears every
event:

```lua
return {
  permissions = { "game.pace" },   -- the command below needs it (PLUGINS.md)
  on = {
    building_finished = function(e)
      if e.homes >= 50 then game.log("a big block at " .. e.x .. ", " .. e.z) end
    end,
    disaster_impact = function(e)
      if e.kind == "earthquake" and e.severity > 0.7 then
        game.command("set_calendar_pace", { pace = "day" })
      end
    end,
  },
  on_event = function(e) game.log(e.name) end,   -- every event
}
```

A handler gets one table: `name`, `date` (`{ year, month, day, hour,
minute }`) and the event's fields. An unknown name under `on` is a load
error, so a typo is caught. The events, and their fields:

| Event | Fields |
| --- | --- |
| `disaster_scheduled`, `disaster_warned`, `disaster_impact`, `disaster_aftermath` | `id`, `kind` (`earthquake`, `tornado`...), `severity` (0 to 1), `origin` (`natural`, `by_hand`, `chained`, `scripted`), `cause` (the disaster that brought it on, or 0), `x`, `z`, `radius` (metres) |
| `disaster_toll` | as above, plus what was just added: `damaged`, `destroyed`, `deaths`, `injured`, `evacuated`, `cost` (cents) |
| `disaster_over` | as above, with the whole toll |
| `building_finished` | `id` (the building's persistent id), `zone` (zone id, empty for none), `floors`, `homes`, `jobs`, `x`, `z` |
| `election_held` | `day`, `electors`, `turnout`, `mayor_party` (id), `mayor_party_name`, `player_won` |
| `proposal_enacted`, `proposal_settled` | `id`, `kind`, `cost` (cents), `stage` (`rejected`, `withdrawn`...), `sponsor_party`; `x`, `z` when it has a place |
| `news` | `id`, `kind` (`election`, `scandal`, `protest`...), `headline` (the English template, `{0}` unfilled), `args` and `arg1`, `arg2`... (its values: strings, numbers, booleans), `party`, `sentiment` (-10 000 to 10 000), `importance` (0 to 3); `x`, `z`, `radius` when local |
| `notification` | `area`, `importance` (`info`, `notable`, `warning`, `critical`), `source`, `message` (the title's English template, `{0}` unfilled; empty when it was posted as plain text), `args` and `arg1`, `arg2`... (its values); `x`, `z` when it has a place. No title or body: they are in the player's language (#513) |
| `economy_month` | `year`, `month` (the month just closed), `firms`, `employed`, `in_commuters`, `vacancies`, `seekers`, `imports`, `exports` and `balance` (cents) |

- **When.** Systems publish to the bus (`PluginEvents`, in
  `Core/Modding/PluginEvents.cs`) while a simulation tick runs; at the end
  of that tick, before the clock moves on, every event is handed out in the
  order it happened, each to every listening plugin in load order (named
  handler first, then `on_event`) by `PluginEventSystem`. A handler may call
  `game.command`; the command applies at the start of the next tick, like a
  calendar hook's.
- **Deterministic.** The bus only takes events while a tick runs
  (`PluginEventBeginSystem` opens it first thing in the tick), so nothing
  done in a menu, while loading or between ticks reaches a plugin, and no
  event outlives its tick, so there is nothing to save. Every field except
  the display texts is counted from saved simulation state, and events come
  in a fixed order (finished buildings by persistent id), so a city played
  on and the same city loaded from a save, or replayed from its command log,
  hear the same events. **No display text**: a story's text and a
  notification's title and body are in the player's language, so a plugin
  that branched on them would act differently for players in other
  languages; events carry instead the English template (`news.headline`,
  `notification.message`) and its values (`arg1`...), the same everywhere
  (#513). The timeline keeps each entry's message id and values, saved with
  it (`Notification.MessageId`); code that posts from the simulation should
  post its title as a `LocalText` (`NotificationFeed.Post(..., new
  LocalText("Template {0}", value), ...)`), which is shown translated as
  `Translations.T` would show it. Titles still posted as plain text have an
  empty `message`. The rule about keeping
  no state of your own (above) holds for handlers too; `math.random` gives
  the same numbers to every call within one tick.
- **Bounded.** A tick hands out at most 512 events (`PluginEvents.MaxPerTick`);
  the rest are dropped. Each handler call has the usual instruction budget,
  and all of a plugin's handlers and hooks share its allowance per tick;
  handlers stopped three times in a row are turned off (see "Budgets" and
  "Allowances" above).
  The bus stays closed, costing nothing, while no plugin has a handler.
- **Errors** are treated as a calendar hook's: logged, posted to the
  timeline once per message, and the plugin keeps its handlers. The
  plugins' own failure notices are not published as events.
- **C# plugins** (trusted ones, issue #368) hear the same events by
  subscribing to `PluginEventDelivery.Heard` in `OnLoad` (and unsubscribing
  in `OnUnload`); they too change the world only through commands.
- **Adding an event**: add its name to `PluginEvents.Names`, publish it with
  `PluginEvents.Publish(name)?.Set(...)` from simulation code that runs in
  the tick, in a fixed order, from saved state only, and list it here.

Code: `Assets/OpenSquare/Core/Modding/PluginEvents.cs`,
`PluginEventSources.cs`, `Assets/OpenSquare/Scripting/PluginEventHooks.cs`.

## Plugin panels

A plugin can add panels to the city's HUD (issue #367) by listing them under
`panels` in its table. Each panel gets a button in the toolbar's **Plugins**
group (one button with a submenu, the package pictogram, the title as its
tooltip) and opens in the game's shared panel frame on the right, where the
manager panels open: one of them, or one plugin panel, at a time; Esc
closes it. A panel is described, not built: its `draw`
function returns the panel's lines as data, and the game draws them with its
own look (`Common.uss`, `Hud.uss`, `Panels.uss`), so every plugin panel looks like the game's.

```lua
return {
  id = "pace",
  permissions = { "game.pace" },   -- the button's command needs it (PLUGINS.md)
  panels = {
    {
      id = "pace",                 -- lower-case letters, digits, - and _; unique in the plugin
      title = "Calendar pace",     -- English, translated when shown; also the button's tooltip
      icon = "gauge",              -- optional: a glyph the game ships, for the header
      refresh = 1,                 -- optional: seconds between draws while open (0.25 to 60, default 1)
      draw = function()
        local d = game.date()
        return {
          { type = "heading", text = "Today" },
          { type = "text", text = "Day {0} of month {1}", args = { d.day, d.month } },
          { type = "value", label = "Population", value = game.stat("population"), format = "integer" },
          { type = "bar", label = "Of the goal", value = game.stat("population") / 10000, tone = "good" },
          { type = "separator" },
          { type = "button", text = "Play in weeks", icon = "calendar",
            on_click = function() game.command("set_calendar_pace", { pace = "week" }) end },
          "A plain text is a paragraph.",
        }
      end,
    },
  },
}
```

The lines `draw` may return, at most 200 (texts are cut at 1000 characters):

| Line | Fields |
| --- | --- |
| a string | A paragraph |
| `heading` | `text`, `args`, `icon` |
| `text` | `text`, `args`, `icon`, `dim = true` for a note in grey |
| `value` | `label`, `args`, `value`, `format`, `tone`, `icon`: a label with a number on the right |
| `bar` | `label`, `args`, `value` (0 to 1, clamped), `tone`, `icon`: a label, the share and a bar |
| `button` | `text`, `args`, `icon`, `enabled` (default true), `on_click` (a function, required) |
| `separator` | A thin line |

- **Formats** of a value: `number` (default, up to two decimals), `integer`,
  `money` (in the currency's units), `percent` (0.25 is 25%), `length`
  (metres), `area` (square metres), `speed` (km/h), `temperature` (°C), each
  written in the player's units and the language's number style, and `text`
  (`value` is then a string shown as given). **Tones** colour a value or
  a bar: `good`, `warning`, `bad`.
- **Text is English and goes through the translations.** `text`, `label` and
  `title` are looked up as written in the game's language files and the
  package's own `languages/*.po` (see "Translations" above and
  [TRANSLATING.md](TRANSLATING.md)), so write a fixed format string and put
  what changes in `args` (`"Day {0}"` with `args = { d.day }`), never glue
  numbers into the text: `"Day " .. d.day` is a new key every day and can
  never be translated. Numbers in `args` are written in the language's style.
  A line takes at most 16 `args`, and only `{0}`, `{1}`... are placeholders
  (no widths or formats such as `{0:N0}`; `{{` and `}}` write braces).
  `print` and `game.log` lines are cut to 500 characters, with line breaks
  shown as `\n`, and a plugin writes at most 10 lines a frame and 2,000 in all.
- **Drawing reads, never changes.** `draw` runs on the main thread in the
  plugin's sandbox, with everything rulesets have (`game.stat`, `game.date`,
  the plugin API's queries), every `refresh` seconds while the panel is open,
  and the panel is rebuilt only when what it shows changed. A panel may be
  drawn any number of times or never (closed, another player's machine, a
  replay), so `draw` may not call `game.command` (the draw fails and says
  so), and it must keep nothing between calls, like every hook.
- **A button is the player's action.** `on_click` runs in the plugin's
  sandbox when the button is pressed; the commands it issues with
  `game.command` are queued with the player's own commands
  (`CommandQueue.Enqueue`), so they are checked against the player's office
  and the plugin's declared permissions, recorded, replayed and saved like a
  click on any other button. An `on_click` that fails issues none of its
  commands. The panel is drawn again right after a click.
- **Errors never stop the game.** A malformed `panels` entry leaves the
  plugin out at load, with the reason in `Plugins.Errors`. A `draw` or
  `on_click` that fails, or lines that are malformed, show the message in the
  panel, are logged once and are listed next to the package on the Content
  page; the panel tries again at its next refresh.

**Inputs** (plugin API level 2, #587): three more kinds of line keep a value
the player sets. The game keeps it, in the plugin's UI state on this
machine only (never saved, never seen by its hooks), by the line's `id`:

```lua
{ type = "toggle", id = "only_mine", label = "Only my districts", value = false },
{ type = "slider", id = "radius", label = "Radius", min = 50, max = 2000, step = 50, value = 500 },
{ type = "input", id = "name", label = "Name", value = "", max_length = 40,
  on_change = function(value, inputs) end },   -- optional; may not issue commands
```

`value` is where it starts; a slider's value is kept inside `min`..`max`
and on its `step`, an input's text is cut to `max_length` (at most 200) and
loses control characters. `draw(inputs)` and a button's
`on_click(inputs)` get the panel's inputs as a table, id to value, so a
button acts on what the player chose: commands still come only from a
button, as the player's own action. Input ids are unique within a panel.

Not done yet: charts, panels outside the city (main menu), placing a panel
elsewhere than the right, and a keyboard key per panel.

Code: `Scripting/PluginPanelContent.cs` (reading panels and lines,
Unity-free, tested in .NET by `PluginPanelContentTests`),
`Scripting/PluginPanels.cs` (`Plugin.Panels`, `DrawPanel`,
`ClickPanelItem`; `PluginPanelTests`), `UI/Hud/PluginPanelsHud.cs` (the
toolbar buttons and the panels).

## Plugin tools

A plugin can add tools to the toolbar (issue #366) by listing them under
`tools` in its table. The game handles the pointer, the preview and
cancelling; the plugin only hears what the player did on the map: a click,
a dragged line or a dragged rectangle.

```lua
return {
  id = "survey",
  tools = {
    {
      id = "spot",                  -- a-z, 0-9, _ and -, starting with a letter; unique in the plugin
      name = "Survey a spot",       -- toolbar tooltip, English, translated (default: the id)
      hint = "Click a spot to survey it. Right click to stop.",  -- shown while on (optional)
      icon = "map-pin",             -- a glyph the game ships (optional; unknown names show a package)
      shape = "point",              -- point (default), line or area
      radius = 50,                  -- ring drawn around the pointer, metres (optional, 0 to 5000)
      group = "Plugins",            -- toolbar group (optional; "Roads", "Planning"... put it beside the game's)
      category = "landscape",       -- the build dock's category and tab (optional; see "The build dock")
      tab = "terrain",
      permission = "planning.zone", -- greyed for players whose office lacks it (optional)
      feature = "tool.survey",      -- a feature a scenario can lock it with (optional)
      on_click = function(at, keys)
        game.command("post_notification", { title = "Surveyed", body = "Ground at " .. at.y .. " m" })
      end,
      on_hover = function(at)       -- optional: the hint on the card by the cursor while it is over the map
        return "Ground at " .. math.floor(at.y) .. " m"
      end,
    },
    {
      id = "measure", shape = "line",
      on_line = function(from, to, keys) game.log(math.sqrt((to.x - from.x)^2 + (to.z - from.z)^2)) end,
    },
    {
      id = "mark", shape = "area",
      on_area = function(area, keys) game.log(area.min_x .. ".." .. area.max_x) end,
    },
  },
}
```

- **Shapes and callbacks.** A `point` tool calls `on_click(at, keys)` on
  every left click on the map. A `line` tool calls `on_line(from, to, keys)`
  when the button is released after a drag; an `area` tool calls
  `on_area(area, keys)`, where `area` is the rectangle dragged out, square
  to the map: `min_x`, `min_z`, `max_x`, `max_z`, and the two corners as
  `from` and `to`. Points are `{ x, y, z }` in metres (`y` is the ground's
  height), `keys` is `{ shift, ctrl, alt }`. A tool must have the callback of
  its shape and no other's. While a line or area is dragged the game draws
  it; right click or Escape drops the drag, and again turns the tool off. A
  drag released over a panel or off the map is dropped.
- **A tool is the player's action.** Its callbacks run on the main thread
  in the plugin's sandbox, with everything plugins have (`game.query`,
  `game.can`, `game.stat`...), acting for the player at the keyboard
  (`LuaSandbox.ActFor`): the commands it issues are queued as that player's
  (`CommandQueue.Enqueue`), so they need the plugin's declared permissions
  and the player's office, and are recorded, replayed and saved like a
  click with any game tool. A callback that fails issues none of its
  commands. `math.random` is seeded by the tick, as everywhere.
- **`on_hover` reads, never changes.** It is asked again only when the
  pointer has moved a metre, at most ten times a second, and may run any
  number of times or never, so it may not call `game.command` (it fails and
  says so). What it returns (a string, or nil for the tool's own hint) is
  the hint, shown on the card by the cursor (docs/UI.md, "The card by the
  cursor").
- **On the toolbar.** Every tool gets a button in its `group`; the plugins'
  group is the **Plugins** menu, shared with plugin panels. The button's id
  is `plugin.<package>/<plugin>/<tool>`, which is also what a tutorial lights
  up (`HudRegistry.Highlight`). In the build dock it goes under the
  `category` and `tab` it names, when the dock has them (a package's own
  `dock` file may add them), else where its group goes: More, Plugins for
  the Plugins group. A `tab` needs its `category`. `permission` only greys the button (through
  `ToolPermissions.Register`); the commands are checked anyway when they
  apply. `feature` locks it like a game tool while a scenario keeps the
  feature locked.
- **No state of its own.** Like every hook, a tool keeps nothing between
  calls: a line or area tool gets both ends at once for that reason.
- **Errors never stop the game.** A malformed `tools` entry (a bad id, a
  repeated id, an unknown shape, a missing or wrong callback, more than 16
  tools) leaves the plugin out at load, with the reason in `Plugins.Errors`.
  A callback that fails shows the message as the tool's hint, is logged and
  posted to the timeline once per message and listed next to its package on
  the Content page; the tool stays, and a failing `on_hover` is not asked
  again until the tool is turned on again.

Not done yet: keyboard shortcuts for plugin tools, previews the plugin
draws itself (a footprint, a route), snapping to roads or the grid, tools
that pick an object (a building, a road) rather than a point, and options
in the tool's submenu (brush sizes, choices; a panel can stand in for now).

Code: `Core/Modding/PluginToolRules.cs` (ids, shapes, limits; tested in .NET
by `PluginToolRulesTests`), `Scripting/PluginTool.cs` (`Plugin.Tools`,
reading and calling a tool; `PluginToolTests`),
`Presentation/Tools/ScriptedTool.cs` (the pointer and the preview),
`UI/Hud/PluginToolsHud.cs` (the toolbar buttons and the hints).

## Goods, industries and fiscal profiles

A package lists economy content under `economy`; each file returns
`{ goods = {...}, industries = {...} }` and adds to what earlier packages
defined. Fiscal profiles (fees, transfers, grants, bank terms, minimum wage
and starting money for a ruleset) go under `fiscal`. The base game's
`core.economy/economy/goods.lua` and `fiscal.lua` document every field; see
[ECONOMY.md](ECONOMY.md).
