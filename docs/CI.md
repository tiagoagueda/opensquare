# Continuous integration

**Status: running** (issue #379, 28 November 2026). Every push, and every pull
request from a fork, runs the plain .NET tests on the shared Linux runner, twice (the
second time under the pt-PT culture). Every push to this repository runs
Unity edit-mode tests on a Windows runner labelled `unity` (all of them, or
the fast ones: [Test tiers](#test-tiers)); pushes to `main` (and manual runs) also build the Windows player
there, in the same job. Pull requests don't run on those runners (see
[Pull requests and the Unity runner](#pull-requests-and-the-unity-runner)).
Pushing a version tag (`v0.1.0-alpha`) builds and publishes a release (see
[Releases](#releases)). See [The runners](#the-runners). Results are on the repository's **Actions**
tab.

## What is here

| Path | What it does |
| --- | --- |
| `DotNet/OpenSquare.Pure.sln` | Builds the Unity-free game code as plain .NET and runs its tests with NUnit, including the string and translation checks. No Unity, no license, about a minute. |
| `Tools/ci/unity.sh`, `Tools/ci/unity.ps1` | Run Unity in batch mode: edit-mode tests, or a Linux, Windows or macOS player of the game (`build`) or of the asset editor (`asset-editor`). Same commands on every OS. |
| `Tests/EditMode/*Benchmarks.cs`, and benchmarks inside some test classes | Benchmark tests (category `Benchmark`) of the hot paths; the full list is in [PERFORMANCE.md](PERFORMANCE.md). They run with the rest and fail only 25 times over budget; `OPENSQUARE_BENCH_STRICT=1` makes the budget the limit on the reference machine. On pegasus, runs of `main` also write `bench.csv`, and `Tools/ci/bench_history.py` warns when a median is more than twice that of the last ten runs (issue #1040). |
| `Tools/ci/check_pictures.py`, `check_audio.py`, `Tools/icon/draw_icon.py --check`, `Tools/people/tables.py --check` | What `check_generated.py` cannot run: the check `generated-extras` (issue #1036; [Generated files](#generated-files-outside-the-generators-check)). |
| `Tools/ci/check-pure-sources.sh` | Lists Unity-free files that the .NET build does not cover yet. |
| `Tools/ci/tuple-equality/` | An analyzer that fails the .NET build on tuples in assertions that Unity's NUnit never takes as equal ([Tuples in tests](#tuples-in-tests)). Tests: `test_tuple_equality.py`. |
| `Tools/assets/check_generated.py` | Runs every asset generator in a temporary copy and lists the package files that come out different from the repository's (issue #440; [ASSETS.md](ASSETS.md)). |
| `Tools/ci/github_readme.py` | Writes `.github/README.md` from `README.md`; `--check` fails when it is out of date (issue #622; [The GitHub mirror](#the-github-mirror)). |
| `Tools/ci/bitcoin_qr.py` | Writes `docs/images/donate-bitcoin*.svg`, the two theme variants of the Bitcoin QR code, from `Donations.BitcoinQr`; `--check` fails when either is out of date (issue #822; [UI.md](UI.md)). |
| `DotNet/OpenSquare.Pure.Tests/TestCulture.cs` | Runs the .NET tests under the culture `OPENSQUARE_TEST_CULTURE` names (`pt-PT` in CI). |
| `Assets/OpenSquare/Editor/PlayerBuild.cs`, `AssetEditorBuild.cs` | The build entry points the scripts and workflows call (game, asset editor). |
| Tests with the category `Timing` | Tests that use real sockets or processes and so depend on real-time deadlines (the LAN browser, the TCP transport, the lockstep sessions over TCP, the process-killing test). Each also has `[Retry(2)]`, since a timing failure costs a long run on the slower runner; their deadlines are 15 s, and a passing run leaves as soon as it can. Give a new test of this kind both attributes (issue #1040). |
| `.forgejo/workflows/dotnet-tests.yml` | Active: the plain .NET tests on the Linux runner (`ubuntu-latest`), in the invariant and the pt-PT culture, the asset generators' check, the mirror README's check, the workflows' check, the release and index tools' tests, the report relay's tests (.NET 10 serves both) and the static checks, all through `Tools/ci/check.sh`. |
| `Tools/ci/check_workflows.py` | Fails when a job on a host runner lacks the guard that keeps it to pushes here, or a workflow a pull request can start has one (issue #1042; tests in `test_check_workflows.py`). |
| `Tools/report-relay/ReportRelay.slnx` | The report relay and its tests (`dotnet test`, .NET 10), run by `dotnet-tests.yml` on every push (issues #1005, #1032). |
| `.forgejo/workflows/unity.yml` | Active: one job on pegasus, okeanos or frigg (label `unity`): edit-mode tests on every push, then the Windows player on `main` and on demand. |
| `.forgejo/workflows/release.yml` | Active: on a `v*` tag, the Windows player with the tag's version, the release notes, and the GitHub and Forgejo releases (issue #846; [Releases](#releases)). |
| `Tools/ci/release_notes.py`, `release_publish.py` | The release's version, checks and notes (tested by `Tools/ci/test_release_notes.py`, no network), and its publishing (tested by `test_release_publish.py` against a fake GitHub and Forgejo on the machine). Both run on every push, not only on a tag. |
| `Tools/modding/build_index.py` | Builds a package repository's `index.json`; `test_build_index.py` feeds it hostile packages (issue #1072). |
| `.forgejo/workflow-templates/unity-gameci.yml` | Not active: the same in GameCI's Docker images, with the license in Forgejo secrets, for a Linux box with Docker (option B below); also builds the asset editor for all three systems. |
| `.forgejo/workflow-templates/asset-editor-native.yml` | Not active: the asset editor's Linux and macOS players, each on its own system (see [Asset editor players](#asset-editor-players)). |
| `Tools/ci/check.sh`, `check.ps1` | One command that runs the Unity-free job's checks as CI does, then prints a summary ([Checking a change](#checking-a-change-as-ci-does)). The workflow calls the same script (issues #1033, #1035). |
| `pyproject.toml`, `uv.lock`, `.gitleaks.toml`, `.github/actionlint.yaml`, `DotNet/.editorconfig`, `Tools/ci/requirements-lint.txt`, `install-linters.sh`, `PSScriptAnalyzerSettings.psd1` | The static checks' settings and pinned tools ([Static checks](#static-checks)). |
| `.forgejo/workflows/health.yml`, `Tools/ci/health_check.py` | A daily check of the GitHub mirror, the release token, the website, the report relay and Weblate (issue #1020; [The health check](#the-health-check)). Tests: `test_health_check.py`. |
| `.forgejo/workflows/renovate.yml`, `renovate.json` | Weekly dependency updates by a bot: pinned actions and images, NuGet packages ([Dependency updates](#dependency-updates), issue #1019). |
| `.forgejo/workflows/vulnerable-packages.yml`, `Tools/ci/vulnerable_packages.py` | A daily check for NuGet packages with a known vulnerability (issue #1019). Tests: `test_vulnerable_packages.py`. |
| `Tools/ci/third-party-binaries.json`, `check_third_party.py` | The precompiled libraries, their versions and SHA-256 ([Updating third-party binaries](#updating-third-party-binaries), issue #1019). |
| `Tools/ci/test-summary.ps1` | The counts of a Unity test run in the job's log, with the name and message of each failed or inconclusive test; either fails the run. |
| `Tools/ci/run-timing.ps1`, `ci_times.py` | The timing line at the end of each Unity run, and the medians over many runs ([How long CI takes](#how-long-ci-takes), issue #1301). Tests: `test_ci_times.py`. |
| `.forgejo/workflows/unity-pr.yml`, `Tools/ci/test-tier.ps1`, `rerun_for_pull_request.py`, `slow_tests.py` | Which edit-mode tests a run plays ([Test tiers](#test-tiers), issue #1303). Tests: `test_slow_tests.py`. |
| `Tools/ci/runner-cleanup.ps1`, `runner-checkout.ps1`, `runner-prune.ps1`, `player-smoke.ps1` | The Unity workflows' shared steps ([The runners](#the-runners); issue #1021). |

All of it also works locally.

## Checking a change as CI does

```
Tools/ci/check.sh            # Linux, macOS, Git Bash
.\Tools\ci\check.ps1         # Windows (calls check.sh with Git's bash)
Tools/ci/check.sh --list     # the checks' names
Tools/ci/check.sh --only ruff,format
Tools/ci/check.sh --jobs 4   # up to four checks at once
```

It runs what the Unity-free job of `dotnet-tests.yml` runs, each
check even when an earlier one failed, and ends with a summary and a
non-zero exit when any failed: one build of the .NET solution, its tests
(`tests`, and `strings` for the string tools; each twice, the second time under
pt-PT), the translation template, the asset generators, the mirror's README,
the workflows' guard, the tuple analyzer's tests, the release and health-check tools' tests, the Bitcoin
QR code, the website, and the [static checks](#static-checks). A check whose
tool this machine lacks is skipped with a line saying what to install
([CONTRIBUTING.md](../CONTRIBUTING.md), "What to install"); in CI, or with
`--strict`, a missing tool fails it instead. It needs no Unity. The workflow
calls the same script, so the two cannot drift.

With `--jobs N` up to N checks run at once (CI: four): those that need the built solution start after it, `format` runs last,
and each check's output is printed whole, in the usual order. Each test run
writes a `.trx` of its own to `DotNet/TestResults`: `dotnet-results`,
`dotnet-results-pt-PT`, `strings-results`, `strings-results-pt-PT`. The same
tests therefore run in two processes at once. Each has a temporary folder of
its own, but **a test that opens a port asks for any free one** (port 0), and
one that writes anywhere else takes a name of its own.

**Memory sets the number, not processors.** CI's container has 3 GB and no
swap. Six at once went over it, and Linux then killed a process: a test run
ended with "Test host process crashed", or a check that only warns lost its
result without failing the job. With more than one job, .NET therefore leaves
no compiler waiting after a build (about 1 GB). In a container the summary
says how much memory was in use at most, and the job fails if any process was
killed for memory. It says whether the container reached its own limit (use fewer
jobs) or the whole machine ran out (run it again; issue #1778).

An optional `pre-push` hook
runs it before every push: `git config core.hooksPath Tools/hooks`.

## Running it locally

**Plain .NET tests** (needs the .NET 10 SDK and the Git LFS files: the
governance script tests load `Assets/ThirdParty/LuaCSharp/Lua.dll`, the
asset pack tests read the packs' models):

```
git lfs pull
dotnet test DotNet/OpenSquare.Pure.sln
```

**Edit-mode tests and players** (needs Unity 6000.3.29f1 from Unity Hub, with
the Linux, Windows and Mac *Mono* build support modules; close the editor
first, since Unity can't open the same project twice):

```
Tools/ci/unity.sh test-editmode              # Linux, macOS
Tools/ci/unity.sh build linux|windows|macos  # player into Build/<target>/
Tools/ci/unity.sh asset-editor linux|windows|macos  # asset editor into Build/AssetEditor<target>/

.\Tools\ci\unity.ps1 test-editmode           # Windows
.\Tools\ci\unity.ps1 test-editmode Logs\fast.xml '!Slow'   # the fast tier
.\Tools\ci\unity.ps1 build windows
.\Tools\ci\unity.ps1 asset-editor windows
```

The scripts find the editor under the default Unity Hub folder; set
`UNITY_EDITOR` to the editor executable to use another one. Unity's log goes
to `Logs/ci-*.log`, each line with its time (`-timestamps`), and test results to `Logs/editmode-results.xml` (both
ignored by git). Exit codes: 0 passed, 2 tests failed, 3 the run could not
start, 69 Unity not found.

The Unity commands underneath, if you prefer them directly:

```
Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults results.xml
Unity -batchmode -nographics -quit -projectPath . -buildTarget Linux64 -executeMethod OpenSquare.Editor.PlayerBuild.BuildFromCommandLine [-buildOutput <path>]
```

`-buildTarget` is `Linux64`, `Win64` or `OSXUniversal`.

## What a player build carries

Besides the game, every player build (from these scripts or the Build
Profiles window) gets its licence notices, copied after the build by
`Assets/OpenSquare/Editor/BuildLicences.cs`:

- a `Licences` folder next to the executable (next to the `.app` on macOS)
  with the repository's `LICENSE` (MIT), `Assets/ThirdParty/CREDITS.md`, and
  every licence or notice file under `Assets/ThirdParty/` (any name starting
  with LICENSE, LICENCE, NOTICE or COPYING), each in its project's folder:
  `Licences/ABStreet/LICENSE.txt`, `Licences/ABStreet/NOTICE.txt` and so
  on;
- the same files in the player's `StreamingAssets/Licences`, where the main
  menu's Credits page reads them.

The repository's files are the only source; nothing is generated under
`Assets/`. A new third-party project needs only its licence file in its own
folder under `Assets/ThirdParty/` and its line in `CREDITS.md`. A build stops
with an error when `LICENSE` is missing or the copy fails, and
`PlayerBuild` exits with code 1 in batch mode when the `Licences` folder is
not next to the executable afterwards. `LicenceFilesTests` checks the list.

## The plain .NET build

Much of the game's logic (economy, modding, calendar, localisation, setup,
GeoTIFF import, UI icon and date helpers) uses no Unity API. `DotNet/` compiles
those files straight from `Assets/`, nothing copied, as a .NET Standard 2.1
library with C# 9, the same profile and language version Unity 6 uses, so code
that builds here builds in Unity. The tests are the edit-mode test files that
only touch that code (`EconomyModelTests`, `ModdingTests`), run by plain
NUnit 3. They keep running in Unity's Test Runner too.

The same solution holds the string tools (`OpenSquare.I18n`) and their tests
(`OpenSquare.I18n.Tests`): the localisation code, plus a check of the whole
repository that fails on hard-coded player-facing text or a translation
template out of date with the code. Problems in a language file (`.po`) never
fail: translations come from Weblate (issue #594). The workflow's "Report
translation problems" step lists them (`I18n -- check`, lines starting with
`warning:`). See "Text" in
[UI.md](UI.md) and [TRANSLATING.md](TRANSLATING.md). It also builds `ossign`
(`OpenSquare.Sign`), the package signing tool for authors ("Signing" in
[MODDING.md](MODDING.md)).

**Culture.** The CI container has no `LANG`, so the first run is in the
invariant culture, but players run the game in their own: pt-PT writes `1,5`
for 1.5 and compares text by its own rules. CI therefore runs the suite a
second time with `OPENSQUARE_TEST_CULTURE=pt-PT`; the `[SetUpFixture]` in
`DotNet/OpenSquare.Pure.Tests/TestCulture.cs` (also linked into the string
tool tests) sets that culture on every test thread, and fails the run if the
runtime has no such culture. Locally:

```
OPENSQUARE_TEST_CULTURE=pt-PT dotnet test DotNet/OpenSquare.Pure.sln
```

Code that parses or formats numbers for files, saves or the network names
`CultureInfo.InvariantCulture`; a test that fails only in the second run is
such a bug (issue #525).

**Determinism.** The .NET run proves determinism on CoreCLR only. The game
runs on Unity's Mono (and IL2CPP, which may fuse multiply-adds), where float
code can round differently, so the Unity edit-mode run is the authority for
the determinism tests: a determinism test that passes in .NET and fails in
Unity is a real failure.

Rules for keeping it working:

- A file can join `OpenSquare.Pure.csproj` when it uses no `UnityEngine`,
  `UnityEditor` or `Unity.*` namespace and depends only on files already
  linked. `Tools/ci/check-pure-sources.sh` lists candidates.
- A test file can join `OpenSquare.Pure.Tests.csproj` under the same rule.
- `DotNet/OpenSquare.Pure/UnityShims.cs` stands in for the few Unity
  attributes and paths such files mention (`RuntimeInitializeOnLoadMethod`,
  `Application.streamingAssetsPath`). Add only attributes and plain values
  there; a file that needs real engine behaviour stays out.
- Not covered yet: `Scripting/` (uses `Unity.Mathematics.Random` and
  `SimClock`), `SimRandom`, terrain and roads (`Unity.Mathematics`). Moving
  their maths off `Unity.Mathematics` would bring them in, but it isn't worth
  changing game code for that alone.
- The lane network, the traffic network and the pathfinder are the exception
  (#1242): `MathematicsShim.cs` stands in for the part of `Unity.Mathematics`
  they use (`float2`, `float3`, `float4`, `math`, with the package's own
  `normalizesafe` threshold and `hash` constants) and `EntitiesShim.cs` for the
  few `Unity.Entities` names they carry (`Entity` as a plain value, buffer and
  component markers; no `EntityManager`). So junction fixtures cut from OSM
  (`Tools/osm/cut_clips.py`, `DotNet/OpenSquare.Pure.Tests/Fixtures/Osm`) are
  imported, built into lanes and routed in plain .NET
  (`DotNet/OpenSquare.Pure.Tests/JunctionFixtures`). Add to the shims only what
  a linked file needs, with the package's results outside Burst.
- Lines and their vehicles run there too (#1760): `TrafficSim` and `BusService`
  with `JobsShim.cs` (jobs run one after another, on arrays that behave as the
  package's) and `SimulationShim.cs` (stand-ins for the few systems of the world
  they name). `TerminalStandRunTests` runs whole days of trains in it.

### Tuples in tests

Unity's NUnit compares value tuples with `Equals`, so two tuples whose
elements are of other types are never equal: a `(long, int)` against
`(5, 5)`, or a class against `(object)null`. A list or an array in a tuple is
compared as the object it is, not by what it holds. The newer NUnit of the
.NET run compares element by element, so such a test passes there and fails in
Unity, an hour later.

`Tools/ci/tuple-equality` finds them. It is an analyzer that
`OpenSquare.Pure.Tests` is compiled with, so the build stops with the line and
the reason, on every machine:

```
error OSTUPLE: Unity's NUnit never finds these equal: element 1 is long, expected int. Cast, or compare the elements one by one
```

Write the expected number in the type of the value (`10_000L`, `(byte)1`), cast
a null to the class (`(Stand)null`), and assert lists on their own. It reads
`Assert.That` with `Is.EqualTo`, `Is.EquivalentTo`, `Has.Member` and the like,
`Assert.AreEqual` and `CollectionAssert`. **Test files that only run in Unity
are not compiled here and so not checked.**

It is built against the compiler of the installed .NET SDK, so it needs no
package. The check `tuples` compiles a file of wrong and right assertions with
it (`Tools/ci/test_tuple_equality.py`). On pegasus that takes 4 s, and the
build takes about 5 s longer with the analyzer (28 December 2026).

## The runners

**.NET tests: `ouranos`**, the server-wide Linux runner (labels
`ubuntu-latest`, `ubuntu-24.04`, `ubuntu-22.04`). The job runs in a
`node:22-bookworm` container, as Postulo's CI does, installs Git LFS, checks
out with the LFS files, sets up .NET 10 and runs `Tools/ci/check.sh`
([Checking a change](#checking-a-change-as-ci-does)): `DotNet/OpenSquare.Pure.sln`,
then again under pt-PT, and the other checks below, four at once. The test results (`.trx`, one per run) are an
artifact of the run. Last, it runs `Tools/assets/check_generated.py`, which
fails when an asset generator writes a package file other than the
committed one (a generator that is not byte-stable across machines, or a
generator change committed without its output), for every generator, and
`Tools/ci/github_readme.py --check` (see
[The GitHub mirror](#the-github-mirror)), and
`Tools/ci/bitcoin_qr.py --check`, which fails when
`docs/images/donate-bitcoin*.svg` no longer matches `Donations.BitcoinQr`
(issue #822). It also runs `Tools/ci/check_workflows.py` (issue #1042) and
the tests of the release tools and the package index builder (issue #1005).
The same job runs the **report relay**'s checks (since .NET 10 serves both,
issue #1032): `Tools/report-relay/ReportRelay.slnx` (the relay's own tests, and
its contract with the game's report form), then a publish as its `Dockerfile`
does it; the image itself is not built, since the job's container has no Docker.
The `Dockerfile`'s base images are pinned by digest, and its restore is locked.
`global.json` asks for the .NET 10 SDK (any later feature band), so a machine with
only .NET 8 says so instead of building with the wrong one. The Unity runners
need the .NET 10 SDK too, for the plugin template's step.

**Unity: `pegasus-unity`**, registered for this repository only, with the
label `unity`, kept for Unity tests and Windows builds. It runs
`C:\forgejo-runner\forgejo-runner.exe` in host mode on pegasus (Windows,
Unity 6000.3.29f1 with Windows and Linux build support, signed in to Unity
Hub as the runner's user). The project pins the same 6000.3.29f1 (since
27 November 2026), so `Tools/ci/unity.ps1` finds that editor itself.

**Another Windows runner: `frigg`** (since 5 December 2026, issue #873),
registered for this repository only, in host mode, with the labels
`unity`, `windows` and `frigg`. frigg is a small laptop
(i5-4200U, 2 cores, 8 GB) at the bottom of what Unity 6 accepts. It has
Unity 6000.3.29f1 with Windows and Linux (Mono) build support, Unity Hub,
Node.js LTS and Visual Studio 2022 Build Tools (C++ x64). The runner is
`C:\forgejo-runner\forgejo-runner.exe` v13.2.2, built from source (Forgejo
publishes no Windows binary), and runs as the scheduled task `forgejo-runner`
at startup as the runner's user, with its log in
`C:\forgejo-runner\runner.log`. Unity Hub is signed in as that user.

**Three `unity` runners:** pegasus, okeanos (since 17 December 2026, issue
#1225; `C:\forgejo-runner` as on frigg) and frigg carry the `unity` label. frigg
was out of the pool for some hours on 27 December 2026 (issues #1742, #1754).
To add or take off a label, edit `labels` in the runner's `.runner` file (it
also holds the runner's token) and restart the runner while it has no job: it
reads its labels only when it starts.
Forgejo does not balance between runners: a queued job goes to the first idle
runner with the label that asks for work, so a job may land on frigg, which
takes several times longer, just before a faster machine is free. Pushes to
several branches can run at once, one per machine, and when one machine is off
the others take everything. So that a run never splits across
machines, the tests and the build are one job (`unity.yml`, since 255ed91d;
the build steps run only on `main` and manual runs): the build needs the
clone the tests just left, and each machine has its own clone and its own
copies of results and players.

**Graphics for the screenshots:** the runners render the HUD screenshots
offscreen with Direct3D 11 (#912, #913, 7 December 2026). Direct3D 12 crashed
in session 0 (commit 887a0022), and a screen-size switch with no window hangs
the player.

**Slow tests:** frigg takes about three times as long as pegasus (the
edit-mode run took 50 minutes there on 5 December 2026). Unity's test
framework stops a test after 180 s unless the test method itself carries
`[Timeout]`; on a class or the assembly the attribute is ignored. So any test
that takes more than a minute on pegasus gets
`[Timeout(TestTimeouts.Slow)]` (15 minutes,
`Assets/OpenSquare/Tests/EditMode/TestTimeouts.cs`). Without it, it can
pass on pegasus and fail on frigg with "Timeout value of 180000 ms was
exceeded". The run's results list each test's duration.

How the Unity jobs work, and why:

- **Node.js** (LTS, installed with winget on 27 November 2026, on frigg on
  5 December) is on every machine for the `upload-artifact` steps. The runner
  is a scheduled task (`forgejo-runner-unity` on pegasus, `forgejo-runner` on
  frigg); restart it after changing the machine's PATH.
- **A clone that stays:** the checkout is done with git, not
  `actions/checkout`, into `%USERPROFILE%\forgejo-ci\opensquare`. Each run
  fetches the pushed ref, checks out its commit, removes every untracked and
  ignored file except `Library` and `Logs` (`git clean -ffdx -e /Library/ -e
  /Logs/`: baked EntityScenes, `Build`, `Temp`, `Assets/AssetStoreTools*` and
  the like go, so nothing one branch left is compiled into or shipped with
  the next) and pulls the LFS files. Git runs with `core.hooksPath` set to an
  empty folder outside the clone and `core.fsmonitor=false`, so no hook or
  command an earlier run wrote into `.git` runs. Unity's `Library` survives
  between runs; on the very first run it is copied from pegasus's own
  `unity-ci` clone when there is one.
- **Shared steps (issue #1021):** the clean-up, the check-out and the player's
  smoke test are scripts, `Tools/ci/runner-cleanup.ps1`, `runner-checkout.ps1`
  and `player-smoke.ps1`, that `unity.yml` and `release.yml` both call, so a fix
  reaches both. They are not read from the clone that stays on the runner (it
  does not exist on a first run, and the check-out replaces its files): each job
  begins with a step "Fetch the CI scripts", a sparse checkout of `Tools/ci`
  into `ci-scripts` in the job's workspace, at the commit being built. They run
  from there, with the same guards as before: values from the event reach them
  through `env:` only.
- **Leftover processes:** cancelling a run (a newer push to the same branch
  does) kills the step's shell but not `Unity.exe` or the smoke test's player,
  which keep the project locked. Each job therefore starts by stopping, with
  their process trees, every process whose executable is inside the clone and
  every `Unity*` or `bee_backend` process whose command line names it. That is
  safe because each runner takes one job at a time; a second runner on the
  same machine would need its own clone first (issue #522).
- **Half-compiled scripts:** a Unity killed while it compiles leaves new
  assemblies with an old record of what was built, and a later run can then load
  an old `OpenSquare.Core` (run 2459: 1,580 failed tests, issue #1740).
  `unity.ps1` therefore keeps a mark, `Library\ci-unity-running`, while Unity
  runs. If a mark is left by a Unity that was killed or crashed, it deletes
  `Library\Bee` and `Library\ScriptAssemblies` first, so all scripts are
  compiled again; the import cache stays.
- **Event values through `env:`:** the ref, commit, run number and server URL
  reach the scripts as environment variables (`$env:REF`), never pasted into
  the script text, where a branch name holding `$(...)` or quotes would run as
  code (issue #523).
- **Pinned actions and image:** every `uses:` names a commit, with its tag in
  a comment, and the .NET job's container image a digest, so a moved tag
  cannot change what runs (`upload-artifact` runs Node on the runner machine itself).
  To update one, look up the tag's commit with
  `git ls-remote https://data.forgejo.org/actions/<name> refs/tags/<tag>`
  (the same commits as on GitHub) and the image's index digest with
  `docker buildx imagetools inspect node:22-bookworm`. Pinned on
  28 November 2026: checkout v4.4.0, setup-dotnet v4.3.1, upload-artifact
  v3.2.1 (v4 needs GitHub's artifact service). A bot proposes newer pins
  every week ([Dependency updates](#dependency-updates)); doing it by hand
  is only for a pin the bot cannot read.
- **Results:** the artifact `editmode-results` (the NUnit XML and Unity's
  log), also kept on the machine that ran the job in
  `%USERPROFILE%\forgejo-ci\results\<run>\` with the run's timing line (`timing.txt`); the 50 newest run folders stay and
  `Tools/ci/runner-prune.ps1` removes the older ones when a run makes its own
  (issue #1021).
  The run's log prints the totals and every failed test with its message.
- **Players:** the artifact `OpenSquare-windows` (a zip, kept 14 days; the
  build log, with a time on each line, as `build-log-windows`, passed or failed), also kept on the
  machine that built it in `%USERPROFILE%\forgejo-ci\builds\`, the ten
  newest there. The run's log names the machine.
- **HUD screenshots:** the artifact `hud-screenshots` (PNGs at 1920x1080
  and 1366x768, kept 14 days), made after the player is uploaded by
  `Tools/hudrun/screens.ps1`. The step cannot fail the build
  (`continue-on-error`, a 100-minute timeout, a script that always exits 0);
  a state that did not come out is listed in its log. The step also writes
  what it did to `hud-screenshots.log`, and the script's summary to
  `hud-screenshots-summary.txt`, in the run's results folder on the runner
  (`%USERPROFILE%\forgejo-ci\results\<run>\`), since a job's log cannot be
  read through the API. The log names the Windows session. The players draw
  offscreen, with Direct3D 11 (see "Graphics for the screenshots" above): they
  run with `-batchmode` and need no window, so a runner started as a service
  or a scheduled task with no desktop (frigg's is an S4U task in session 0)
  can take the pictures. The log says which
  graphics device a probe player got, when each player starts and ends, its
  pictures and problems; with no device, it says so and the step skips the
  pictures. No picture player starts after 30 minutes, so the summary comes before
  the step's timeout. How to run it by hand is in [UI.md](UI.md),
  "Scripting and screenshots".
  The same run checks the git client shipped with the game: `git.hud` has
  the player make a small repository, clone it and read its commit back, with
  no network (LibGit2Sharp is a net472 build with a native library, which only
  a player can show loads). The player log has a line `OpenSquare: git
  self-check ok` or `FAILED`; a failure is a `FAIL` step in the summary.
- **Checks in a running game:** the same script, `Tools/hudrun/screens.ps1`, also plays
  the scripts in `Tools/hudrun/checks/` (Esc and the quit buttons, bus stops on decks,
  disaster notices; see [UI.md](UI.md), "Checks in a running game"). Pictures and checks
  play two players at once on a machine with four cores or more, one on frigg
  (`-Parallel`, issue #1304). The checks play once, at
  the first size, **after all the pictures**, on a time of their own
  (`-CheckMinutes`, 15 a player, and `-CheckBudget`, 40 minutes in all; CI uses both),
  so they cannot starve the pictures of their 30 minutes; the step's limit is 100
  minutes. `git.hud` takes no pictures and says `# hudrun-sizes: first`, so it plays
  once, not at each size. A check that answers wrongly is listed under `CHECKS FAILED`
  in the summary and written to `checks-failed.txt` (the script exits 4); the
  screenshot step copies the file to `screens` and to the run's results folder. **For
  now this only warns:** the step "Checks in a running game", after the upload,
  prints each failure and the run stays green. To make a failed check turn the run
  red, set `CHECKS_FAIL_RUN: true` in that step's `env` in `unity.yml`. The screenshots
  and their artifact are kept either way. Switch it on once #995 (a script step that
  can wait for ever) is fixed and the checks have passed on ten `main` runs in a row,
  the four `quit-*` checks first, which have the fewest timed steps (issue #1021). The
  scripts' fixed `wait N` before an `expect` (103 of them) are still to be replaced by
  waits until the thing is shown.
- **Play-mode tests:** after the edit-mode tests, on `main` and on demand, the step
  "Run play-mode tests" runs `Tools/ci/unity.ps1 test-playmode` (also
  `unity.sh test-playmode`): the tests under `Assets/OpenSquare/Tests/PlayMode`,
  which load scenes. A failure fails the run, and no player is built (issues #1021,
  #1654); its log and `playmode-results.xml` (in the run's results folder) say what
  failed. A pull request does not run them, so look at `main`'s run after a merge that
  changes the interface. A batch-mode editor has no game view, so the interface gets whatever small size
  Unity falls back to (640x480 by all signs): a test of the layout must set its own
  size, as `TutorialExitLayoutTests` does with a texture for the game's panel
  ([UI.md](UI.md)).
- **Checks on the player:** the build fails unless the executable was
  replaced with the shortcut-launch fix (issue #1; Unity's own executable
  hangs when started from a shortcut), which needs the **Visual Studio 2022
  Build Tools with the C++ x64 workload** (installed with winget on
  28 November 2026). Then the player is started in batch mode and must stay
  up for 40 s, which catches types the player's Mono cannot load; the run
  fails with its own message when the player or its log is missing.
- **The C# plugin template** (`Tools/modding/csharp-plugin-template`) is
  built against the player's `OpenSquare_Data\Managed` after the checks
  (issue #1014), so a change to the plugin API that breaks it turns the run
  red. It needs the .NET 10 SDK on the runner (`global.json` asks for it); on a runner without
  one the step prints a warning and passes (pegasus, frigg and okeanos all have it, checked 20 December 2026).
  Its packages are restored first, up to three times; when NuGet cannot be
  reached the step fails saying so, not that the plugin API changed.
- **One job at a time:** each runner takes one job at a time, and a newer push
  to the same branch cancels the older run. The workflow's Unity and a manual
  Unity run on pegasus (`unity-ci`) can overlap; they use separate clones.
- **Linux and macOS players:** `unity.yml` builds neither. The Release
  workflow cross-builds the Linux player on the Unity runner (see "Releases");
  pegasus has no Mac build support, so there is no macOS player. Nor is the
  asset editor built (see below).

## Test tiers

A hundred or so of the nearly ten thousand edit-mode tests take three quarters
of the time, so a run plays one of three sets (issue #1303):

| Tier | Plays | When |
| --- | --- | --- |
| full | every test | `main`, a run started by hand, and a branch with an open pull request |
| fast | all but the category `Slow`, about a quarter of the time | a push to any other branch |
| text | only the category `Text` | a push to `weblate`, which changes only translation files |

`Tools/ci/test-tier.ps1` chooses, asking the server for open pull requests;
when it cannot ask, the run is full. The log says which tier and why (`Test
tier: fast (no open pull request from ...)`), the test totals name it, and
`tier.txt` in the run's results folder keeps it. The .NET job always plays all
its tests, the slow ones too.

**When a pull request opens**, `unity-pr.yml` restarts the Unity run of its
head commit, which now finds the pull request and plays every test; the result
replaces the fast one in the commit's `(push)` status. So before merging, read
the status on the pull request, not an earlier one on the branch. Its job, "Ask
for the full Unity run", is a short script on the Linux runner and plays no
tests itself; it takes the script from `main`, so it also works for a pull
request onto an older branch that doesn't have it. If it fails, restart
the commit's Unity run by hand (Actions tab, "Re-run all jobs"). **To get a
full run without a pull request,** start **Unity** from the Actions tab on the
branch; that also builds the player, and Forgejo gives such a run no status on
the commit.

**Marking a test:** one that takes more than about 3 s on pegasus gets
`[Category(TestCategories.Slow)]`, on the method, or on the class when the
whole fixture is slow. One that reads the language files gets
`[Category(TestCategories.Text)]` (both in `TestTimeouts.cs`). After each full
run `Tools/ci/slow_tests.py` lists the tests over 5 s without the mark and
those with it under 1 s: a warning in the log, never a failure.

## How long CI takes

Every Unity run ends with one line that says where its time went (issue
#1301), in seconds; on a branch it stops after the tests:

```
Timing: checkout 45 s, tests 2080 s, playmode 74 s, build 1290 s, screenshots 1180 s, checks 810 s, rest 25 s, total 5504 s
```

Each part notes its start in `timing-marks.csv` in the run's results folder
(`Tools/ci/run-timing.ps1`), and lasts until the next one starts; uploads count
with the part before them. A part that is much longer than the times in Unity's
own log is waiting for something: until issue #1304 the build counted 18
minutes after Unity had finished, because `unity.ps1` also waited for a process
that Unity left behind. It now waits for Unity only. `Tools/ci/check.sh` prints the machine's processor
count first and each check's time last. For many runs at once:

```
python3 Tools/ci/ci_times.py --since 2026-12-09 --until 2026-12-19
```

prints, per workflow, kind of ref (a branch, `main`, a pull request, `weblate`)
and runner: how many runs, how long they ran and waited (median and 90th
percentile), the runner-hours, and the median of each part. It reads the
Forgejo API and the public job logs, so it needs no token.

**One Unity-free run per commit** (issue #1302): the job skips a pull request
whose branch is in this repository, since the push of the same commit already
ran it; the commit's `(push)` status is the one to read. Pull requests from a
fork, and AGit ones, which push no branch, still run. Pushes to `weblate`
change only translation files, so they run only `strings`, `strings-pt`, `i18n`
and `secrets`.

## Pull requests and the Unity runner

pegasus, okeanos and frigg run jobs in host mode, as the user who holds the Unity
licence, in the clone that later `main` builds and the shipped player come
from. A pull request's code (its own `Tools/ci/unity.ps1`, its editor scripts,
anything it writes into the clone) would run there too, so `unity.yml` has no
`pull_request` trigger (issue #521). It runs on pushes to this repository,
which only people with write access can make, and on manual runs.

**Leaving out the trigger is not enough** (issue #1042). For a pull request,
Forgejo reads the workflows from the pull request's own head commit, so its
author chooses the triggers and the `runs-on` of every workflow in it: one
changed line in `dotnet-tests.yml` (`runs-on: unity`) would send a pull
request's code to pegasus, okeanos or frigg. What stands in the way:

- **On the server (the lock):** a run from a fork or an AGit pull request
  waits until a maintainer approves it. **Approving a run is running its
  code.** Before approving, read the diff of `.forgejo/` (workflows and
  templates) and of anything a workflow runs (`Tools/ci/`, `Tools/hudrun/`).
  If a file there changed, don't approve: push the branch here after reading
  it (below), or ask the author to take the change out.
  Which runs wait (checked 16 December 2026, Forgejo 17.0.3): there is no
  setting for it. Every run of a fork or AGit pull request whose author has
  only read access waits, after every new commit, unless someone chose
  **Approve always** for that author. Authors with write access (collaborators,
  owners, admins) never wait; here that is the maintainer and the `weblate`
  bot. So: **never choose Approve always** on this repository, only **Approve
  once**, and give write access to no one else. A trust given by mistake is
  revoked from the pull request's page, and lapses by itself after three
  months without a pull request. When a trusted person starts a run on an
  untrusted author's pull request (by labelling it, for example), Forgejo
  uses the target branch's workflows, not the pull request's.
- **In the repository (the belt):** every job on a host runner carries
  `if: github.repository == 'tiagoagueda/opensquare' && (github.event_name ==
  'push' || github.event_name == 'workflow_dispatch')`, and
  `Tools/ci/check_workflows.py` (run by `dotnet-tests.yml`, tests in
  `test_check_workflows.py`) fails when a host job lacks that guard, when a
  workflow that a pull request can start has a host job, or when a job on
  the shared runner has no `container:`. A hostile pull request can change
  the check too, so this guards against mistakes, not against an attacker;
  but it fails loudly on an honest change that would open the door.
- **The safer set-up, if outside contributors arrive:** register the Unity
  runners to a separate private repository that builds this one's pushes,
  so no pull request here can name them, or run the Unity jobs in a
  throwaway virtual machine as a user with no other rights.

- **A branch in this repository** gets the fast Unity tests on every push, and
  all of them once its pull request is open ([Test tiers](#test-tiers)).
- **A pull request from a fork** gets the .NET tests (in a container on the
  shared runner) once a maintainer has read it and approved the run (see
  above). For the Unity tests, a maintainer reads the change,
  then pushes it to a branch here (`git fetch <fork> <branch>` and
  `git push origin FETCH_HEAD:refs/heads/pr/<n>`), or starts **Unity** from
  the Actions tab on such a branch.
- The GameCI template (`unity-gameci.yml`) has no `pull_request` trigger
  either: its runner is in host mode and its jobs hold the licence secrets.
  Its jobs, and the asset editor template's, carry the same guard.

What still carries over between runs is Unity's `Library` (its import cache,
compiled assemblies included) and `Logs`. Only trusted pushes write to them;
if anything there is in doubt, delete the clone's `Library` and the next run
imports from the seed again.

## The GitHub mirror

The project lives on Forgejo, at
[source.tiagoagueda.com/tiagoagueda/opensquare](https://source.tiagoagueda.com/tiagoagueda/opensquare):
the code, the issues, the pull requests and CI. The copy at
[github.com/tiagoagueda/opensquare](https://github.com/tiagoagueda/opensquare)
is a **read-only mirror** that Forgejo pushes to by itself (issue #622);
nothing is developed there, and its issues are turned off. A few things in the
repository exist only for that copy:

- **`.github/README.md`.** GitHub shows it in preference to the root README,
  and Forgejo ignores it. It is the root README with a notice on top (this is
  a mirror; issues, suggestions and pull requests go to Forgejo) and with
  every relative link and picture made absolute on Forgejo, since GitHub
  would resolve them from `.github/`. It is **generated**: never edit it by
  hand. After changing `README.md`, run

  ```
  python3 Tools/ci/github_readme.py
  ```

  (`python` on Windows; standard library only) and commit both files. CI runs
  it with `--check`, which fails when `.github/README.md` is out of date or
  when `README.md` links to a file that is not in the repository. The file is
  written with LF line endings on every system and the check ignores line
  endings, so it gives the same answer on Windows and Linux.
- **`.github/FUNDING.yml`.** The mirror's Sponsor button (issue #623): Buy Me
  a Coffee, and a custom link to [FUNDING.md](../FUNDING.md) on the mirror,
  which has the Bitcoin address (GitHub has no field for one). Correct the
  link if the mirror gets another name. Forgejo does not read this file here:
  its own donation button comes from **`.forgejo/FUNDING.yml`** (issue #835),
  with the same account and `FUNDING.md` on Forgejo. Forgejo looks in
  `.forgejo/`, then `.github/`, then the root, and uses only the first funding
  file it finds.
- **`.github/ISSUE_TEMPLATE/config.yml`.** Turns blank issues off on GitHub
  and makes its New issue button point at Forgejo's issue chooser. Forgejo's
  own templates are in `.forgejo/issue_template/`.

Being outside `Assets/`, none of these needs a Unity `.meta` file.

The mirror's own settings are on the servers, not in the repository: the push
mirror in Forgejo's repository settings, and on GitHub a description naming
Forgejo as the source, the project website as its website, and issues, wiki
and projects off.

When checking the mirror, compare the `main` commit on both servers and the
push mirror's last error in Forgejo. It should have **sync on commit** enabled;
the eight-hour interval is a fallback. Check GitHub's settings as well as the
generated files: a correct banner does not turn off GitHub's wiki or fill in
its website field. The description should call it a read-only mirror of the
Forgejo repository; with issues off on GitHub, the README's banner is what
sends issues and pull requests to Forgejo.

## Releases

A release is a version tag. Pushing one runs `.forgejo/workflows/release.yml`
(issue #846), which publishes the Windows player as a **GitHub Release on the
mirror**, so downloads cost nothing and stay off the Forgejo server, and a
**Forgejo release** with the same notes that links to the download there.

**Versions** follow [semantic versioning](https://semver.org): `v` and then
`major.minor.patch`, with an optional suffix (`v0.1.0-alpha`,
`v0.1.0-alpha.2`, `v0.2.0`). Every release, suffix or not, is published as
a normal release, not a pre-release (see "latest" below); only a release
candidate (`v0.1.0-rc.1`) is a pre-release. Write `rc.1`, not `rc1`: without
the dot, `rc10` comes before `rc2`. The player carries the version without the `v`
(`BuildInfo.Version`, stamped by `PlayerBuild` into `BuildInfo.txt` and shown in the menu and the issue report form): the workflow passes it
in `OPENSQUARE_VERSION`, and `PlayerBuild` uses it for that build only, so the
project's `bundleVersion` stays as it is. A publishing run stops when the
tag's `major.minor.patch` differs from `GameVersion.Current`
(`Core/Modding/ModPackage.cs`), the version packages check their `game` range
against; a dry run only warns. Change it in a commit on `main` before tagging.

**What the workflow does**, in five jobs (the Linux player, issue #847, is
items 3 and 4):

1. *Version and release notes* (Linux runner): runs the notes' unit tests,
   reads the version from the tag, and checks the commit (issue #1004,
   `release_notes.py check`). A publishing run stops, and nothing is built or
   published, unless all three hold: the commit is on `main` (an ancestor of
   `origin/main`); its **Unity** and **.NET tests** runs succeeded (every
   commit status on Forgejo whose name starts `Unity / ` or `.NET tests / `
   says success, and there is at least one of each); and the tag's
   `major.minor.patch` is `GameVersion.Current`. A dry run prints the same
   problems as warnings and goes on. Then it writes the notes from the issues closed
   since the previous `v*` tag (read from the Forgejo API with the workflow's
   own token), grouped as New (`type/feature`, `type/enhancement`), Fixed
   (`type/bug`), Documentation (`type/docs`) and Other changes; questions and
   tracking issues are left out. Every link to Forgejo in them uses its public
   address (`--public-server`): `github.server_url` is the runner's own
   address, good for the API only, and notes that hold any other address of the
   server are refused (issue #2107). The notes also carry the download, a
   thank-you line, the Support links from `.forgejo/FUNDING.yml` and the
   not-affiliated notice. When `docs/releases/<version>.md` is there (plain
   Markdown points, on `main` before the tag), they carry it as "Known
   problems", before the list of changes. For the first release, with no tag before it, they
   give only how many issues of each kind. Issue links point at Forgejo.
2. *Windows player* (label `unity`): the same clone, build, shortcut-launch
   check and 40-second smoke test as `unity.yml`, with `OPENSQUARE_VERSION` and
   `OPENSQUARE_RELEASE=1` set; the build log must say it built that version
   as a release build. It zips the player, without Unity's `*_DoNotShip`
   debug folders, as `OpenSquare-<version>-windows-x64.zip`. Then it runs the
   traffic state-hash trace in the player for 3,000 ticks
   (`Tools/ci/player-state-hash.ps1`) and keeps the file as the artifact
   `state-hash-windows`. The edit-mode tests
   do not run again: the first job has already checked that the commit's
   `unity.yml` run is green.
3. *Linux player (build)* (label `unity`, after the Windows job): the same
   build for Linux, cross-built with the runner's Linux Mono module, in a clone
   of its own (`forgejo-ci\opensquare-linux`). Building for Linux switches
   Unity's build target, and sharing the Windows clone would make every later
   Windows build import all assets again. The first run imports everything, so
   it is slow; after that its Library is kept. The player folder is passed on
   as an artifact. **Every runner with the label `unity` needs Unity's Linux
   (Mono) build support module**, as this job may land on any of them. Without
   it Unity stays on the Windows target, and the build stops at once
   (`PlayerBuild.BuildFromCommandLine`, issue #2107).
4. *Linux player (start it, pack it)* (Linux runner, a plain Debian
   container): starts the player with `-batchmode -nographics` for 40 seconds
   and fails if it exits or logs a crash. Then it runs the same state-hash
   trace in the Linux player and compares the file with the Windows player's
   (`Tools/ci/state_hash_compare.py`, issue #981). The two must be
   byte-identical, or Linux and Windows players would drift apart in a
   multiplayer game; if not, the job fails and names the first tick that
   differs, in each test grid, and the part of the traffic step that wrote
   it. The Linux file and log are kept as `state-hash-linux`. Then it packs
   `OpenSquare-<version>-linux-x64.tar.gz` (one folder inside, the executable
   bit kept, which a zip made on Windows would lose). The player is started
   but not played: the first alpha names Linux as tried on one distribution.
   Do a dry run before the first tag: the libraries the container installs
   are a best guess until it has run.
5. *Publish* (Linux runner): `Tools/ci/release_publish.py` waits up to 30
   minutes for the tag to reach GitHub through the push mirror (if only the
   commit has, it makes the tag there at the same commit), makes the GitHub
   Release as a draft, uploads the zip and the Linux archive (`--asset`), then
   publishes it; then makes the Forgejo release. Both carry the SHA-256 of
   each file. On a draft or releases left
   by an earlier run, it updates them and replaces the files.
   Last of the uploads is `OpenSquare-<version>-SHA256SUMS.txt`, one
   `<sha-256>  <file>` line per archive (sha256sum's format): the game's
   self-upgrade checks a download against it and against the notes' lines,
   and refuses a release that lacks either ([UPDATES.md](UPDATES.md), issue
   #869). Do not rename the archives or reword the notes' "SHA-256 of" lines
   without changing `Core/Updates/ReleaseFiles.cs` and `ReleaseInfo.cs`.
   Before it publishes, the job waits 45 minutes for the maintainer's
   signature of each archive (issue #2050), which `Tools/ci/release_sign.py`
   makes and uploads from the machine that holds the key
   ([UPDATES.md](UPDATES.md), "Signatures"). Unsigned, the release stays a
   draft and nothing is published (step 6 below publishes it once signed).

`OPENSQUARE_RELEASE=1` marks a public release build: `PlayerBuild.IsReleaseBuild`
is true, and build steps that must leave something out of public releases
(landmarks held back, issue #917) read it. Builds on `main` and from the editor
are not release builds.

**Cutting a release:**

1. Pick a commit of `main` whose Unity and .NET tests runs are both green
   (a newer push to `main` cancels an older Unity run, so not every commit
   has one), and check that `GameVersion.Current` matches the version. The
   workflow checks both again and refuses to publish otherwise.
2. Optionally, a dry run: **Actions > Release > Run workflow** on `main`, with
   the version typed in and "Dry run" ticked. It builds the player and writes
   the notes as the run's artifacts (`release-windows-x64`,
   `release-notes`), and publishes nothing. On a branch, a run is always a dry
   run.
3. Tag and push:

   ```
   git tag -a v0.1.0-alpha -m "OpenSquare 0.1.0-alpha"
   git push origin v0.1.0-alpha
   ```

4. Watch **Actions > Release**. When the last job says so, sign the archives
   with the command it prints ([UPDATES.md](UPDATES.md), "Signatures").
5. If the run fails before the archives are on GitHub (the mirror was late, a
   token expired), fix the cause, then use **Re-run all jobs**, or start a
   manual run on the tag with "Dry run" unticked. **Never re-run one job:**
   Forgejo (17.0.3) deletes every file a run has stored when any of its jobs is
   retried, so the later jobs find no players, no notes and no state-hash file.
   A run of all jobs builds other archives: on a draft they replace the earlier
   ones and must be signed anew, and a public release is never given them (the
   job stops and changes nothing).
6. **Publishing archives that are already on GitHub**, when the signatures came
   after the 45 minutes, or the GitHub release went public and the Forgejo one
   failed: run the publishing script by hand on those same archives. Do it
   before retrying anything, as a retry deletes the run's notes.

   - Download the `release-notes` artifact from the run's page and unzip it
     into a folder, here `publish`.
   - Check out the tag, and fetch the archives of the release (`gh` reads
     drafts too):

     ```
     git checkout v0.1.0-alpha
     gh release download v0.1.0-alpha --repo tiagoagueda/opensquare --pattern "OpenSquare-*-x64*" --dir publish
     ```

   - If they are not signed yet, sign them with the command the job printed
     ([UPDATES.md](UPDATES.md), "Signatures").
   - With `GH_RELEASE_TOKEN` (as under "Set up once" below) and
     `FORGEJO_TOKEN` (a Forgejo access token with the repository scope, read
     and write) set:

     ```
     python3 Tools/ci/release_publish.py --tag v0.1.0-alpha --version 0.1.0-alpha --zip publish/OpenSquare-0.1.0-alpha-windows-x64.zip --asset publish/OpenSquare-0.1.0-alpha-linux-x64.tar.gz --notes publish/release-notes.md --sha <the tag's commit> --prerelease false --sign-minutes 0
     ```

     `--prerelease true` for a release candidate. The script checks the
     signatures as the job does, uploads the same archives to a draft again,
     publishes it and makes the Forgejo release. Then upload to itch.io by hand
     ([ITCH.md](ITCH.md)).

**A rehearsal that publishes nothing.** `python3 Tools/ci/release_publish.py --rehearse --tag v0.1.0-alpha --version 0.1.0-alpha --sha <commit> --prerelease true`, with `GH_RELEASE_TOKEN` and `FORGEJO_TOKEN` set, only reads from both servers: it checks that both tokens work, that the tag or its commit is on GitHub, and says whether a real run would make or update each release. Run it before tagging; it needs no zip or notes.

**A rehearsal before the first public release** (issue #1005). The
publishing half has run only against the fake servers of
`test_release_publish.py`; once before the alpha, run it for real with a
throwaway tag:

1. Tag a green commit of `main` with a suffix that will never be used
   again and the `major.minor.patch` of `GameVersion.Current`, such as
   `v0.1.0-rehearsal.1`, and push the tag **with the release run held**:
   rather than letting the push publish it as the latest release, cancel that
   run and start **Actions > Release** by hand on the tag with "Dry run"
   unticked and **"Prerelease" ticked**, so `releases/latest` does not move.
2. Check both pages: the GitHub release on the mirror (the zip downloads,
   its SHA-256 matches the notes and `OpenSquare-<version>-SHA256SUMS.txt`)
   and the Forgejo release (same notes, the link reaches the zip on GitHub).
3. Delete both releases and the tag on both servers: on Forgejo
   (**Releases**, then the tag, then `git push origin :refs/tags/<tag>`) and
   on GitHub (the release, then the tag), and note the date here.

**Pre-releases and "latest".** GitHub's `releases/latest` link (used by the
README and the website) skips pre-releases, so a tag push makes one only of a
release candidate (`-rc.1`): `v0.1.0-alpha` is the latest release like any
other. The game never offers a pre-release as an upgrade. To publish another
pre-release on purpose, run the workflow by hand on the tag with "Dry run"
unticked and "Prerelease" ticked; `releases/latest` then keeps pointing at
the release before it.

**Set up once, by hand:**

- **The GitHub token.** On GitHub, signed in as the mirror's owner:
  **Settings > Developer settings > Personal access tokens > Fine-grained
  tokens > Generate new token**. Name it after its use (for example
  "Forgejo releases"); resource owner: the mirror's owner; expiration: a date
  you note down (at most a year); **Repository access: Only select
  repositories**, the mirror only; **Permissions > Repository permissions >
  Contents: Read and write** (Metadata: Read-only comes with it); nothing
  else. Generate it and copy it.
- **The Forgejo secret.** In the repository on Forgejo, **Settings > Actions
  > Secrets > Add secret**: name `GH_RELEASE_TOKEN`, value the token. Forgejo
  masks it in logs and does not pass it to pull requests from forks; no script
  prints it. When the token expires, make a new one and replace the secret.
- **The push mirror** should synchronise when commits are pushed (Forgejo,
  **Settings > Repository > Mirror settings**, "Sync when commits are
  pushed"), so a tag reaches GitHub within the 30 minutes the workflow waits.
- **Only if the Forgejo release fails** with a permission error: the
  workflow's own token could not create it. Make a Forgejo access token with
  the repository scope (read and write) and add it as the secret
  `FORGEJO_RELEASE_TOKEN`; the workflow uses it instead.

Locally, `python3 Tools/ci/test_release_notes.py` runs the notes' tests, and
`python3 Tools/ci/release_notes.py notes --tag v0.1.0-alpha --version
0.1.0-alpha --out notes.md` writes the notes a tag would get (reading the
public issues; no token needed).

## Static checks

`Tools/ci/check.sh` ends with checks that read the code and the scripts, none
of which runs them (issue #1035):

| Check | What it reads | Settings |
|---|---|---|
| `ruff` | every Python file: syntax errors and every pyflakes rule (`E9`, `F`: undefined names, unused imports and variables, repeated keys) | `pyproject.toml`, `[tool.ruff]` |
| `format` | the two tool projects, `OpenSquare.I18n` and `OpenSquare.Sign`, the string tools' tests and the report relay (`Tools/report-relay/ReportRelay.slnx`): `dotnet format --verify-no-changes` (whitespace, style, the `m_` and `s_` field names) | `.editorconfig`, `DotNet/.editorconfig` |
| `actionlint` | the workflows of both folders | `.github/actionlint.yaml` (the label `unity`) |
| `shellcheck` | every `Tools/**/*.sh` | |
| `powershell` | every `Tools/**/*.ps1` (PSScriptAnalyzer) | `Tools/ci/PSScriptAnalyzerSettings.psd1` |
| `secrets` | the latest 50 commits (gitleaks) | `.gitleaks.toml`; `Tools/report-relay/secrets/` is ignored by both git and the scan |

The two tool projects also treat compiler warnings as errors
(`TreatWarningsAsErrors`); the game's code follows when it is clean. The
rest of the C# is not checked by `dotnet format` yet: it holds hundreds of
existing differences. Widen `check_format` in `check.sh` as folders are
tidied. Ruff's rules are `E9` and all of `F`; the landmark generators are clean too. `E` and `W` style rules, and `B`, widen
later.

## Generated files outside the generators' check

`check_generated.py` runs the generators that write into the packages. Four
generated things cannot run in the Linux job, so each has a check that needs
only Python and compares what the generator recorded (check `generated-extras`
of `check.sh`; its tests are `Tools/ci/test_check_generated_extras.py`):

| Generated | Why not run | The check |
|---|---|---|
| The HUD's pictures (`core.pictures`) | They need Blender, and a new Blender may shade a pixel differently. | `render_pictures.py` records, for each picture, the models it imported and the SHA-256 of each `model.glb` in `Tools/assets/pictures-sources.json`. `check_pictures.py` compares them with the models now in the repository and names the pictures to render again; it also fails on a missing PNG, and for an asset's own picture (`asset/<package>/<asset>`, #1431) on an `asset.toml` that does not name it. A model that is a Git LFS pointer is hashed by the pointer's oid, so a checkout with or without LFS agrees. A change to the render script itself is not detected: render the pictures by hand. |
| The sounds (`core.audio`) | They need numpy and ffmpeg, whose versions decide the bytes. | `Tools/audio/sources.json` lists every sound file with its SHA-256, origin, author and licence, and for a file from outside its page, the day it was read, an archived copy and the SHA-256 of the original (#1934). `check_audio.py` fails on an unlisted, missing or altered file, on a licence that is not CC0, public domain or CC BY, on a file or author that the package's `CREDITS.md` does not cover, and on a licence there that differs from the list's (in the table row that names the file, else in the text of its section). A sound file elsewhere in `Assets/StreamingAssets` is held to the same, listed by its path from there (`Packages/core.x/sounds/a.ogg`). After making sounds again, `python Tools/audio/sources.py --update` refreshes the hashes; a new file's entry is written by hand. A full run of `synth.py` writes `Tools/audio/synth.sha256` (the script's hash and the number of files it wrote), and `loop_recordings.py` adds its own hash; the check fails when a script changed since. A sound can have several versions; `"recipe"` in the list names the one in the package when it is not the first, and `synth.py --use FILE=VERSION` (or the same for `loop_recordings.py`) makes it and updates list and stamp (#1932, #1933). `Tools/audio/measure.py` measures the loudness of the files. The four alerts also have their `loudest` level there, without gain: a test holds with the gains of `audio.toml` that each is at least 2 dB above the one before, and `--update` drops the level of a changed file, which then has to be measured again. A Git LFS pointer counts as its file. |
| The icon (`Branding/Icon/*.svg`) | Nothing: it is plain Python. | `Tools/icon/draw_icon.py --check` redraws and compares. The PNG, ICO and ICNS files (`export_icons.py`, which needs Pillow) are not checked. |
| The demography tables in `Core/People/Demography.cs` | They are pasted by hand. | `Tools/people/tables.py --check` computes the three arrays and compares them with the C#. |

`Tools/tides/build_tide_table.py` is left out: its input is a NetCDF file of
tide data that is not in the repository.

**In CI** the job installs the tools with `Tools/ci/install-linters.sh`: ruff
and shellcheck from Python wheels pinned with hashes
(`requirements-lint.txt`), actionlint and gitleaks as programs downloaded by
version and checked against the SHA-256 written in the script. `powershell`
is the one check CI skips (`--skip powershell`): the Linux container has no
PowerShell. Run it on a Windows machine with PSScriptAnalyzer
(`Install-Module PSScriptAnalyzer -Scope CurrentUser`).

**Updating the static checks.** Ruff and shellcheck: change the versions in
`Tools/ci/lint.in` and run `uv pip compile --python-version 3.11
--generate-hashes Tools/ci/lint.in -o Tools/ci/requirements-lint.txt`
(Renovate does this for ruff and shellcheck). actionlint and gitleaks: take
the new version's `linux_amd64` or `linux_x64` line from the release's
checksums file, and change the version and the SHA-256 at the top of
`install-linters.sh`.

**Python tools.** `pyproject.toml` names Python 3.11 or later (what CI runs)
and, as optional groups, the libraries each tool needs: `audio` (numpy),
`brand` (Pillow, fontTools, uharfbuzz, resvg-py), `icons` (Pillow), `tides`
(numpy, netCDF4) and `wiki` (Pillow, numpy); `uv.lock` pins them. For
example `uv run --python 3.11 --extra audio Tools/audio/synth.py`. Blender's
own modules (`bpy`, `bmesh`, `mathutils`), ffmpeg and rsvg-convert are not
Python packages and come with their programs. `synth.py` promises the same
bytes each time: a new numpy or ffmpeg can change them, so update `uv.lock`
on purpose and run `Tools/assets/check_generated.py`.

## Dependency updates

Everything CI runs is pinned (issue #523), and a bot now proposes newer pins
(issue #1019). **Renovate** reads `renovate.json` and runs from
`.forgejo/workflows/renovate.yml`, weekly (Monday morning, UTC) and by hand
("Dry run" lists what it would do without opening anything). It opens pull
requests for:

- the actions and container images in `.forgejo/workflows/` and
  `.github/workflows/`, keeping the commit or digest with the tag beside it;
- the base images in `Tools/report-relay/Dockerfile`;
- NuGet packages (`DotNet/**/*.csproj`, `Tools/report-relay/**/*.csproj`) and
  their lock files;
- the static checks' Python tools (`Tools/ci/requirements-lint.txt`) and
  `pyproject.toml`; `uv.lock` is refreshed monthly;
- Renovate's own version in `renovate.yml`.

Minor and patch updates, and refreshed digests, come as one pull request a
week; each major update is its own. Renovate never merges. **LibGit2Sharp** is
left out: its DLL under `Assets/Plugins` is replaced by hand, and the test
project must name the same version ([Updating third-party
binaries](#updating-third-party-binaries)).

**Not covered, by decision:** the Unity packages in `Packages/manifest.json`
and the editor in `ProjectSettings/ProjectVersion.txt` (both runners must have
that exact editor installed) stay manual. Look at them when a new editor
version is installed on both runners, and at least once a quarter. The
precompiled libraries under `Assets/` stay manual too.

**Vulnerable packages.** `.forgejo/workflows/vulnerable-packages.yml` runs every day
`dotnet list package --vulnerable --include-transitive` on the Unity-free solution and
the relay's (`Tools/ci/vulnerable_packages.py`). The run turns red when a package has a
known vulnerability, or when the list could not be read; Forgejo's failed-run e-mail is
the notice.

**NuGet lock files.** Every .NET project writes a `packages.lock.json`
(`RestorePackagesWithLockFile`), committed, and CI restores in locked mode
(`-p:RestoreLockedMode=true`), so a package version can change only in a pull
request that shows it. After changing a package reference, run
`dotnet restore --force-evaluate` on the solution and commit the changed lock
files.

**Set up once, by hand:** make a bot account on Forgejo, give it write access to
this repository, and make an access token for it with the scopes repository
(read and write) and issue (read and write). Add it as the secret
`RENOVATE_TOKEN` (**Settings > Actions > Secrets**). Without it the workflow
fails and says so.

## Updating third-party binaries

Some libraries are precompiled DLLs and native libraries kept in the
repository (Git LFS), which no bot can update. `Tools/ci/third-party-binaries.json`
lists each with its NuGet package, version and SHA-256, and
`Tools/ci/check_third_party.py` (part of `check.sh`) fails when a file differs
from the list, or when the test project's `LibGit2Sharp` version differs from the
DLL's. The versions are also in `Assets/ThirdParty/CREDITS.md`.

To replace one:

1. Download the new version's package from nuget.org (`.nupkg` is a zip) and
   take the DLL from `lib/<framework>/`. LibGit2Sharp and Lua-CSharp are for
   .NET Standard or .NET Framework builds Unity can load; use the folder the old
   file came from. For LibGit2Sharp, the native libraries come from
   `LibGit2Sharp.NativeBinaries`, under `runtimes/<system>/native/`.
2. Replace the file, keeping its name (and its `.meta`).
3. Take its SHA-256 (`sha256sum file`, or `Get-FileHash file`) and change the
   entry in `third-party-binaries.json` and the version in
   `Assets/ThirdParty/CREDITS.md`.
4. For LibGit2Sharp, change `PackageReference` in
   `DotNet/OpenSquare.Pure.Tests/OpenSquare.Pure.Tests.csproj` to the same version,
   and read its licence and the libgit2 commit again.
5. Run `python3 Tools/ci/check_third_party.py` and the edit-mode tests, and
   start a player: a type Unity's Mono cannot load only shows there.

`Microsoft.Bcl.AsyncInterfaces`, `Microsoft.Bcl.TimeProvider` and
`System.Runtime.CompilerServices.Unsafe` come with Lua-CSharp's dependencies, so
update them when Lua-CSharp is.

## The health check

Several things the public alpha leans on fail silently between pushes.
`.forgejo/workflows/health.yml` checks them every day (05:17 UTC) and on
demand, one step each, each run even when another failed
(`Tools/ci/health_check.py`, standard library only, tested by
`test_health_check.py` against a fake server on the machine; issue #1020):

| Step | Passes when |
|---|---|
| The mirror | `main` on GitHub is `main` on Forgejo, or Forgejo's newest commit is under 12 hours old; and the push mirror's last error, if the token may read it, is empty |
| The release token | `GH_RELEASE_TOKEN` can read the mirror, and its expiry (GitHub's `github-authentication-token-expiration` header) is more than 30 days away |
| The website | the published page answers, links to `releases/latest`, and the latest release (if any) has a file to download |
| The relay | `GET /healthz` answers `ok` and `/api/challenge` gives a challenge |
| Weblate | its source language has as many texts as `opensquare.pot` (so it has pulled the repository), read with `WEBLATE_TOKEN` |

**How a red run reaches the maintainer:** Forgejo's e-mail for a failed run,
and one issue, "The scheduled health check is red", that the last step opens
or comments on (it uses `FORGEJO_RELEASE_TOKEN` if that secret exists, else the
workflow's own token, which needs permission to write issues). Close the issue
when the cause is fixed; the next red run opens a new one.

The addresses are in the workflow's `env`; change them there if the website, the
relay or Weblate move. The release token is the same secret the release workflow
uses ([Releases](#releases)); a new token goes into that secret before the old one
lapses.

The Weblate server asks everyone to log in, its API too, so that check needs the
secret `WEBLATE_TOKEN`; without it the step fails and says so. Make it a project
token that may only view (Weblate 2026.12; it needs the right to manage the
project's access):

1. In the project on Weblate, **Operations > Users**, tab **Teams**, **Create new
   team**: a name such as "Read only", no roles, **All languages** ticked, no
   components, two-factor authentication not enforced.
2. Tab **API access**, **Create a project token**: a name such as "Forgejo health
   check" and an expiry date to note down. Copy the token (it starts with `wlp_`).
3. **Weblate puts a new token in the team Administration**, which may change
   everything in the project. In the token's row, the pencil: untick
   **Administration**, tick "Read only", and save.
4. On Forgejo, **Settings > Actions > Secrets > Add secret**: name
   `WEBLATE_TOKEN`, value the token.

When the token expires the step fails with HTTP 401; make a new one the same way.

To try a check on its own, set the environment variables the script's
docstring names and run `python3 Tools/ci/health_check.py relay` (and so on); no
check prints a token.

## Asset editor players

The asset editor (docs/ASSETS.md, "Builds") has the same three targets as
the game, through `OpenSquare.Editor.AssetEditorBuild.BuildFromCommandLine`
and `Tools/ci/unity.sh asset-editor <linux|windows|macos>`. No active
workflow builds it yet, since no Linux or Mac runner exists. To turn it on:

- **Native runners (preferred):** register a Linux and/or a Mac machine with
  Unity as in option A below, with the labels `unity-linux:host` and
  `unity-macos:host`, then copy
  `.forgejo/workflow-templates/asset-editor-native.yml` into
  `.forgejo/workflows/` (drop the matrix entry of a machine you don't have).
  It builds on `main` and on demand, starts the player for 40 s as a smoke
  test, and uploads a `.tar.gz` (Linux) or a `ditto` zip (macOS, which keeps
  the bundle intact).
- **GameCI:** the `asset-editor` job of `unity-gameci.yml` builds all three
  in Docker when that template is turned on (option B).
- **pegasus by hand:** `Tools\ci\unity.ps1 asset-editor linux` cross-builds
  the Linux player with the Mono module pegasus has; a Mac player needs the
  Mac Build Support module, which pegasus lacks.

Not verified yet: a Linux or macOS asset editor build has not been made on
any machine (none had the modules when issue #369 was done), so the first
run may meet the Burst cross-compilation limit below.

## Other ways to run Unity in CI

The current setup is option A on pegasus. The notes below are for adding or
moving a Unity runner.

**A. A machine that already has Unity (what pegasus is).** Any PC or Mac
where Unity 6000.3.x is installed with the build modules wanted and signed in
to Unity Hub. The workflow uses that machine's own license, so no Unity secret
goes into Forgejo.

1. Install [forgejo-runner](https://forgejo.org/docs/latest/admin/actions/),
   Git with Git LFS and PowerShell 7 (`pwsh`). `unity.yml` needs nothing else;
   Node.js only if you add JavaScript actions such as `upload-artifact`.
2. In Forgejo, **Settings > Actions > Runners**, create a registration token,
   then register in host mode with the `unity` label:

   ```
   forgejo-runner register --instance https://source.tiagoagueda.com \
     --token <registration token> --name unity-builder --labels unity:host
   ```

   Run it as the user who is signed in to Unity Hub, since the license is
   per user and machine.
3. Set `UNITY_EDITOR` in `unity.yml` to that machine's editor if its
   version differs.

A runner on a machine people also work on (freyja, for example) shares the
CPU and the Unity install with them; it checks out into its own folder, so it
never touches the main clones, but a build slows everything else down.

**B. GameCI in Docker, license in Forgejo secrets.** For a dedicated Linux
box with Docker (about 16 GB RAM, 50 GB free disk).

1. Install forgejo-runner, register it in host mode with the label
   `unity-docker` (`--labels unity-docker:host`). Host mode is required:
   GameCI starts Unity with its own `docker run`, which can't see the checkout
   from inside a job container.
2. Add the license secrets (see [Unity licensing](#unity-licensing)).
3. `git mv .forgejo/workflow-templates/unity-gameci.yml .forgejo/workflows/` and push.

Use A or B, not both, or every push runs the Unity tests twice.

## Unity licensing

- **Which license.** Unity Personal is allowed while the project's revenue
  and funding stay under Unity's Personal threshold, which an open-source
  project with no income does. CI uses the same license as the editor.
- **Option A** needs nothing extra: the editor on the runner machine is
  already activated through Unity Hub. If activation lapses, open Unity Hub
  on that machine as the runner's user and sign in again.
- **Option B** needs three repository secrets, set in Forgejo under
  **Settings > Actions > Secrets**:

  | Secret | Value |
  | --- | --- |
  | `UNITY_EMAIL` | Unity ID email |
  | `UNITY_PASSWORD` | Unity ID password |
  | `UNITY_LICENSE` | Contents of a `Unity_lic.ulf` file (Personal) |

  To get the `.ulf` for Personal, activate Unity once in Unity Hub on any
  machine and copy the file: Windows `C:\ProgramData\Unity\Unity_lic.ulf`,
  macOS `/Library/Application Support/Unity/Unity_lic.ulf`, Linux
  `~/.local/share/unity3d/Unity/Unity_lic.ulf`. GameCI's
  [activation guide](https://game.ci/docs/github/activation) has the details.
  With a Pro or Plus license, use `UNITY_SERIAL` instead of `UNITY_LICENSE`.
- **Seats.** Each activation takes a seat on your Unity ID. GameCI returns
  the seat when a job ends, but a crashed job can leave one taken; if
  activation starts failing, check and release seats at
  [id.unity.com](https://id.unity.com).
- **Keeping secrets secret.** Never commit a license file (`.gitignore`
  excludes `*.ulf` and `*.alf`). Keep credentials only in Forgejo secrets,
  which Forgejo masks in logs and, by default, does not pass to pull requests
  from forks.
  `Tools/ci/` scripts never take or print credentials. Don't add `set -x` or
  echo steps around the license.

## Cross-platform builds

- One machine can build all three players with the **Mono** scripting
  backend, as long as the three Mono build support modules are installed.
  **IL2CPP** needs the target's own OS, so it would need a Linux, Windows and
  Mac runner each.
- **Burst** compiles ahead of time for the target platform and may not
  support every cross-OS combination. If a cross build fails with a Burst
  AOT error, build that platform on its own OS, or turn Burst AOT off for that
  target in **Project Settings > Burst AOT Settings** for CI builds.
- **macOS players** from CI are unsigned and not notarised, so Gatekeeper
  warns on first launch (right-click > Open works). Signing and notarising
  need a Mac and an Apple Developer ID; leave that for release builds.

## Website

The project website and its press kit (issues #855, #853) are made from
files in this repository and published by GitHub Pages from the GitHub
mirror, at <https://tiagoagueda.github.io/opensquare/> until the project
has a domain. Nothing is hosted on the project's own server.

| Path | What it does |
| --- | --- |
| `site/build.py` | Writes the site into `site/_out/` (ignored by git). Standard library only, Python 3.11 or later. |
| `site/site.toml` | The fact sheet, the features, the links, the contact address and the donations of each month. |
| `site/templates/`, `site/style/` | The pages, and their styles. Colours and fonts are all in `style/brand.css`, so the brand kit can replace them in one file. |
| `site/media/` | Optional: `hero.png` (or `.jpg`, `.webp`) and `screenshots/*`. A screenshot's alt text comes from its file name (`02-traffic-at-dusk.png` becomes "Traffic at dusk"). |
| `site/test_build.py` | Tests of the generator. |
| `.github/workflows/pages.yml` | Builds and publishes the site on GitHub. |

**Where the texts come from.** The pitch, the descriptions, the pillars and
the questions come from `docs/OUTREACH.md`, by its level-2 headings
(`## One-liner`, `## Elevator pitch`, `## Description (50 words)`,
`## Description (150 words)`, `## Description (500 words)`, `## Pillars`
with a `### title` and a paragraph each, `## FAQ` with a `### question` and
its answer each); renaming one of those headings empties its place on the
site. The ways to give come from `FUNDING.md` and `docs/images/`, the
not-affiliated notice from `TRADEMARKS.md`, the icon from `Branding/Icon/`,
and the wordmark and banners from `Branding/Wordmark/` and
`Branding/Banners/` when they exist. Whatever is missing shows as a
"Coming soon" box, and the build lists it as a warning; `--strict` turns the
warnings into a failure.

**Donations, every month** (issue #2114). Once a month is over, add it at the end of
the `[[donations]]` entries of `site/site.toml`, also when nothing came in:

```toml
[[donations]]
month = "2027-01"
amount = "0.00"
```

The amount is one figure in euros for Bitcoin and Buy Me a Coffee together, after
their fees, with Bitcoin at its euro rate of the day it arrived; no donor is
named. The page adds up the total, and a month left out or written wrongly fails
the build. The figure is on the site once `main` has it and the mirror has run.

**Locally:** `python3 site/build.py`, then open `site/_out/index.html` in a
browser. The pages use no JavaScript, no cookies and nothing from other
servers, so they work from the disk as they do online.

**Checks.** The Unity-free job (`dotnet-tests.yml`) runs the generator's
tests and a build on every push, so a broken link or a source the generator
can no longer read fails CI on Forgejo before it reaches GitHub.

**Publishing.** `pages.yml` runs on GitHub only: Forgejo reads
`.forgejo/workflows/` and looks in `.github/workflows/` only when that
folder does not exist
([Forgejo Actions overview](https://forgejo.org/docs/latest/user/actions/overview/)).
It runs when the mirror brings a push to `main`, when a release is
published, and by hand (**Actions > Website > Run workflow** on GitHub). It
uploads the site as a Pages artifact (`actions/upload-pages-artifact`,
`actions/deploy-pages`): no `gh-pages` branch, which the push mirror would
delete. The pictures in Git LFS are fetched from Forgejo, since the mirror
may not hold LFS objects; if that fails, the site goes up with its
placeholders.

**Setup by hand, once** (the maintainer):

1. On Forgejo, the push mirror's GitHub token must have the **Workflows**
   permission (read and write) as well as **Contents**, or GitHub refuses
   the push that adds `.github/workflows/pages.yml`, and the mirror stops
   ([Forgejo: repository mirrors](https://forgejo.org/docs/latest/user/repo-mirror/)).
   Check the mirror's last sync after the first push.
2. On GitHub, **Settings > Actions > General**: allow actions (at least
   those by GitHub).
3. **Settings > Pages > Build and deployment > Source: GitHub Actions.**
4. **Settings > Environments > github-pages > Deployment branches and
   tags**: keep `main` and add the tag rule `v*`. A run started by a
   release runs on the release's tag, and without that rule GitHub refuses
   to deploy it.
5. Set the repository's **Website** field to the site's address.

**When the project has an address for the press**, put it in `contact` in
`site/site.toml` (it says `CONTACT_ADDRESS` until then).

## Alpha bar run

The alpha bar (#848) asks that a new player can draw roads, zone land and see
the town grow within fifteen minutes (it was ten until the first run: at the
default pace the first homes are finished about 12 minutes after zoning, and a
household moves in the day they are, see PEOPLE.md "Newcomers"). A scripted
run checks it (#975), not a playtest: `Tools/hudrun/alpha-bar.txt`, played and judged by
`Tools/hudrun/alpha-bar.ps1`.

- **What it plays:** a fresh profile (`-osfreshsettings`) and the new-game
  page as it opens, with nothing changed (default mode, difficulty, pace and
  construction speed). From the HUD only: a local street from the highway,
  homes, shops and light industry along it, then fifteen minutes at normal speed
  (1x). It takes about twenty minutes. It runs with `-osnoautosave`, so it
  writes no save into the profile it runs from.
- **When it fails:** a step is not ok (refused, failed, missing) or the script
  did not reach its end; fewer than `-MinPeople` residents (default 2); fewer
  than `-MinBuildings` plots built on the zoned land (default 2); or an error
  in the player log (an exception, `Debug.LogError`, a failed assertion, a
  crash). `-AllowLog <regex>` lists an error known to be harmless instead of
  failing on it. Exit code 0 passed, 1 failed, 2 could not run.
- **What it leaves:** the report, two pictures (`alpha-bar-zoned.png`,
  `alpha-bar.png`), the player log and `alpha-bar-summary.txt` in
  `Logs\alpha-bar` (`-Out` for another folder).

Passed: on 21 December 2026 on frigg (a slow laptop, own profile,
`-Offscreen`, `-NoSave`), in 15.8 minutes with 2 residents and 3 buildings
(3 low residential) and no log errors. This pass is the bar's confirmation.

The bar is timed in play at 1x, so a machine that cannot keep the game at
normal speed fails it on time alone. Pegasus (an old Intel GPU) held the game
at about 0.5x in a window: 3.9 game days passed in the fifteen minutes, where
the first homes need about 6, and it ended with no residents. Pegasus cannot
host the alpha bar; run it on frigg or a faster machine.

**Before a tag**, run it against a release build (`OPENSQUARE_RELEASE=1`,
see "Releases"): a dry run of the release workflow gives one as the artifact
`release-windows-x64`. Unzip it and run:

```
pwsh -File Tools\hudrun\alpha-bar.ps1 -Player <unzipped folder>\OpenSquare.exe
```

The player draws offscreen (`-batchmode`, as the HUD screenshots do), so it
needs no desktop; `-Window` plays it in a window to watch. It is not one of
the checks in a running game on `main`: fifteen minutes of play would take most
of their time.

## Upload to itch.io

The last job of `.forgejo/workflows/release.yml`, *Upload to itch.io* (issue #858), runs
after the GitHub and Forgejo releases are out and pushes both builds to the game's itch.io
page with [butler](https://itch.io/docs/butler/), versioned as the release: the Windows zip as the
`windows` channel, and the Linux archive, unpacked, as the `linux` channel. A pre-release, such as
a release candidate, is not pushed. It needs two settings of the repository, both the maintainer's:

- the **secret** `BUTLER_API_KEY`: an itch.io API key, made on the account's page for API keys;
- the **variable** `ITCH_TARGET`: the page's address as `user/game` (the account name and the game's
  address on itch.io).

With either missing the job says so and ends green, and the release is uploaded by hand
([ITCH.md](ITCH.md)). Butler is downloaded from itch.io's own address on each run.
