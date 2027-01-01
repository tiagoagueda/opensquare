# Contributing to OpenSquare

Thanks for helping. OpenSquare is run by one person for now, so reviews may
take a few days. Small, focused changes get merged fastest.

## Where the project lives

The repository, its issues and its pull requests are on Forgejo:
[source.tiagoagueda.com/tiagoagueda/opensquare](https://source.tiagoagueda.com/tiagoagueda/opensquare).
The copy on GitHub is a read-only mirror: please open
issues and pull requests on Forgejo. See "The GitHub mirror" in
[docs/CI.md](docs/CI.md).

## Before you start

- For anything bigger than a bug fix, open an issue first and say what you plan
  to do. The roadmap moves one milestone at a time, and work outside the current
  milestone may have to wait.
- Read the [roadmap](docs/ROADMAP.md) and the design files in
  [docs/design](docs/design/). They record what was decided and why. If your
  change goes against a decision there, raise it in an issue first.
- Follow the [code of conduct](CODE_OF_CONDUCT.md).
- By contributing you agree that your contribution is licensed under the
  project's [MIT license](LICENSE).

## Ground rules on code and assets

These protect the project's license. A pull request that breaks them cannot be
merged, however good it is.

1. **Write your own code.** Do not copy or translate code from other games or
   engines unless its license is MIT-compatible (MIT, BSD, Apache 2.0, zlib, CC0)
   and you keep its notice. In particular, **do not port code from Egregoria**
   or any other GPL project: reading it for ideas is fine, translating it is not.
2. **No Asset Store content in the repository.** Its license does not allow
   redistribution in an open-source repo.
3. **Art, audio and fonts** must be your own work or CC0 / CC BY. Add the source
   and license to `Assets/ThirdParty/CREDITS.md` in the same pull request.
   **No sound or music made with AI tools**; sounds computed by our own code
   are welcome. A sound file also needs its entries in its package's
   `CREDITS.md` and in `Tools/audio/sources.json`
   ([docs/AUDIO.md](docs/AUDIO.md), "Adding a sound").
4. **Original look and name.** This is a game in the city-builder genre, not a
   copy of a specific one. Do not reproduce another game's logos, UI, icons,
   building designs or text.

## Setting up

1. Install [Git LFS](https://git-lfs.com) and run `git lfs install` once.
2. Clone: `git clone https://source.tiagoagueda.com/tiagoagueda/opensquare.git`
3. Open the folder with **Unity 6 LTS** from Unity Hub. The exact editor version
   is in `ProjectSettings/ProjectVersion.txt`.
4. Open `Assets/Scenes/Sandbox.unity` and press Play to go straight into a
   city, or `Assets/Scenes/Menu.unity` to start from the main menu.
5. Optional, for fewer scene and prefab merge conflicts: register Unity's merge
   tool with Git.

   ```
   git config merge.unityyamlmerge.name "Unity SmartMerge"
   git config merge.unityyamlmerge.driver "'<path to Unity>/Editor/Data/Tools/UnityYAMLMerge' merge -p %O %B %A %A"
   ```

**What to install.** Only the first three are needed to change the game;
the rest are for the tools named.

| Tool | Version | What needs it |
|---|---|---|
| [Git](https://git-scm.com) and [Git LFS](https://git-lfs.com) | any recent | everything (models, libraries and pictures are LFS files) |
| Unity | the editor in `ProjectSettings/ProjectVersion.txt` (6000.3.29f1), with the Linux, Windows and Mac *Mono* build support modules | playing from the editor, the edit-mode and play-mode tests, players |
| .NET SDK | 10 or later (`global.json` allows later feature bands; one SDK serves the plain tests, the string tools, `ossign` and the report relay) | `dotnet test DotNet/OpenSquare.Pure.sln`, the translation template, `Tools/ci/check.sh` |
| Python | 3.11 or later | the asset generators, `Tools/ci/*.py`, the website, `check.sh` |
| [uv](https://docs.astral.sh/uv/) | any recent | the Python tools' libraries (`uv run --extra audio ...`, see `pyproject.toml`) and the static checks when they are not installed |
| Blender | 4.2 or later | the wiki's and the asset pictures' renders (`Tools/wiki`, `Tools/assets/render_pictures.py`) |
| ffmpeg, numpy | numpy from `uv.lock` | the sounds (`Tools/audio`); their versions decide the bytes |
| Pillow, rsvg-convert (librsvg) | Pillow from `uv.lock` | the icons and the brand pictures (`Tools/icon`, `Tools/brand`) |
| Visual Studio C++ build tools (x64 workload) | 2022 or later | a Windows player: without them the player keeps the shortcut hang (`Assets/OpenSquare/Editor/WindowsPlayerExecutable.cs`) |
| ruff, shellcheck, actionlint, gitleaks; PSScriptAnalyzer on Windows | `Tools/ci/lint.in`, `install-linters.sh` | the static checks of `Tools/ci/check.sh` (optional: it skips what it cannot find) |

Keys and mouse are in [docs/COMMANDS.md](docs/COMMANDS.md); Ctrl+Shift+C opens
the console and Ctrl+F3 the developer overlay. How the project was first
brought up, before the editor had generated its settings, is in
[docs/FIRST_OPEN.md](docs/FIRST_OPEN.md).

## Layout

```
Assets/OpenSquare/
  Core/          plain data and ECS components; part of the save format
  Simulation/    ECS systems on a fixed tick
  Commands/      player actions, applied at tick boundaries
  Scripting/     packages, Lua rulesets and plugins
  Presentation/  camera, input, tools, rendering, audio; reads simulation, never writes it
  UI/            menu, HUD and panels
  AssetEditor/   the separate asset editor
  Editor/        editor tooling and the build entry points
  Tests/         edit-mode and play-mode tests
Assets/StreamingAssets/
  Packages/      the game's own content, as packages
  Languages/     the translation template and the language files
DotNet/          the Unity-free code built and tested as plain .NET; the string tools
Tools/           asset generators and CI scripts
docs/            how each system works, the roadmap and the designs
```

Each folder under `Assets/OpenSquare` is its own assembly: see "How the code
is organised" below and [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Text and translations

The game is written in British English. Every text a player reads goes through
the translations (`Translations.T`, the `Ui` builders): see "Text" in
[docs/UI.md](docs/UI.md). After adding or changing text, run

```
dotnet run --project DotNet/OpenSquare.I18n -- extract
dotnet test DotNet/OpenSquare.Pure.sln
```

(.NET 10 SDK, no Unity needed) and commit the updated
`Assets/StreamingAssets/Languages/opensquare.pot`.

Change only the template. The game's translations (`<code>.po` beside it) are
contributions made on
[Weblate](https://translate.tiagoagueda.com/projects/opensquare/), which
picks the new texts up from the template: don't edit them in a code change.
They never block a build or a release: a problem in one is reported as a
warning, and the game shows the English text instead of a broken entry.
Editing PO files by hand is for your own packages and personal files. To
translate the game, see [docs/TRANSLATING.md](docs/TRANSLATING.md).

## How the code is organised

Four layers, each its own assembly. References only point down:

| Layer | Assembly | May reference |
| --- | --- | --- |
| Presentation | `OpenSquare.Presentation` | Commands, Simulation, Core |
| Tools and commands | `OpenSquare.Commands` | Simulation, Core |
| Simulation systems | `OpenSquare.Simulation` | Core |
| Core data | `OpenSquare.Core` | Unity packages only |

- **Presentation never writes simulation state.** It reads components and
  enqueues commands.
- **Every player action is an `ISimCommand`.** Tools build a command and call
  `CommandQueue.Enqueue`; the simulation applies it at the start of the next tick.
- **Simulation systems run in `SimulationTickGroup`**, on a fixed tick. Do not
  read `Time.deltaTime` or wall-clock time in simulation code; use `SimClock`.
- **Randomness comes from `SimRandom`**, seeded by world seed, a stream id unique
  to your system, and the tick. Never use `UnityEngine.Random` or
  `System.Random` in the simulation.
  `SimulationRulesTests` reads the sources and fails on the wall clock, the current
  culture, unseeded random, ordering by `Entity.Index`, two streams with one id, the
  interface writing a simulation static, or an assembly referencing one above it;
  an exception goes in its allow-list with the reason.
- **Prefer `ISystem` and Burst** for anything that touches many entities. A
  managed `SystemBase` is fine for glue code that runs rarely.

More detail in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Style

- Follow `.editorconfig`. Braces on their own line, four spaces.
- Private fields: `m_Name`; private static fields: `s_Name`; constants: `PascalCase`.
- One public type per file, file named after the type.
- Comments explain why, not what.

## Tests

- Simulation rules get edit-mode tests in `Assets/OpenSquare/Tests/EditMode`.
- Keep maths out of MonoBehaviours where you can, so it can be tested without a
  scene (see `RtsCameraMath`).
- Run tests from **Window > General > Test Runner** before opening a pull request,
  or `Tools/ci/unity.sh test-editmode` (`unity.ps1` on Windows) with the editor closed.
- Code that uses no Unity API also builds and tests as plain .NET in seconds:
  `dotnet test DotNet/OpenSquare.Pure.sln`. Link new Unity-free files there
  (see [docs/CI.md](docs/CI.md)).
- CI runs the .NET tests on every push and pull request, and the Unity tests on
  every push to this repository. A pull request from a fork gets the Unity
  tests once a maintainer has read it and pushed its branch here; see
  [docs/CI.md](docs/CI.md).

## Commits and pull requests

- Branch from `main`; name it after what it does (`roads/bezier-segments`).
- Write commit messages in the imperative: "Add lane graph", not "Added".
- Keep pull requests to one change. Include a short note on how you tested it
  and, for anything visible, a screenshot or clip.
  The pull request form lists what a reviewer looks for.
- Do not commit `Library/`, `Temp/`, `UserSettings/` or IDE files; `.gitignore`
  covers them.
- Binary files go through Git LFS automatically via `.gitattributes`. If you add
  a new binary type, add it there too.
- Before you push, run `Tools/ci/check.sh` (`Tools\ci\check.ps1` on Windows): it
  does what CI's Unity-free job does and ends with a summary
  ([docs/CI.md](docs/CI.md), "Checking a change"); `--jobs 4` runs four checks
  at once. Three checks fail on something
  easily forgotten: the mirror's README, the translation template and the
  generated packages. To run it before every push:
  `git config core.hooksPath Tools/hooks`.
- After changing `README.md`, run `python3 Tools/ci/github_readme.py` and
  commit `.github/README.md` with it: the mirror's README is generated from
  the root one, and CI fails when it is out of date.

## Reporting bugs and writing issues

No account? The [report form](https://report.tiagoagueda.com), or
**Report an issue** on the game's Credits page, which fills in the version,
the system and the log for you, is being set up
([#834](https://source.tiagoagueda.com/tiagoagueda/opensquare/issues/834)).
Reports go to the maintainer first, who moves the real ones here (see
[Tools/report-relay](Tools/report-relay/README.md)).

**A security problem** (a package, save, plugin or multiplayer peer that
can do more than it should) is not reported in a public issue: see
[SECURITY.md](SECURITY.md) for the private ways and what the game trusts.

With an account, open an issue here with: what you did, what you expected,
what happened, your OS and GPU, and the `Player.log` (or `Editor.log`) if there
was an error. The issue templates ask for exactly that.

Every issue here has the same four parts, and the templates in
`.forgejo/issue_template/` lay them out:

- **What**: the problem or the change, in a few sentences.
- **Where it stands** (filed *date*; check before starting): what the code does
  today, with paths, and for a bug the version, save and log.
- **To do**: a checklist of what finishes the issue.
- **Links**: Related, Depends on, Follows, and Tracking (the area's tracking
  issue).

Labels: one `type/*` (bug, feature, enhancement, docs, chore), the `area/*`
labels it touches (listed in `.forgejo/issue_template/config.yml`), and
optionally a `priority/*` and `security`. Milestones say which release; the
area tracking issues (label `tracking`) say which area. An area tracking
issue stays open for as long as its area has open issues, and lists them in
its body; it is closed only when the last one is, and reopened when new work
is filed against it. A new issue names its area's tracker under Links
("Tracking: #50"). Closing a milestone does not close trackers.

Close an issue only when every To do item is done, or moved to a follow-up
issue linked from it (and back). Work left to "the docs" is not done: give it
an issue.

## Other ways to help

Not everyone can write code, draw or test, and that's fine. You can also help
by reporting bugs, translating the game on Weblate
([docs/TRANSLATING.md](docs/TRANSLATING.md)), or donating:
[FUNDING.md](FUNDING.md) lists the ways to give.
