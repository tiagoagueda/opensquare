# Testing

How the game's checks run, and what they can promise. CI itself is in
[CI.md](CI.md); the switches are in [COMMANDS.md](COMMANDS.md).

## Clean settings

A game started by a script or by CI starts from default user settings. In wave 5
a CI machine remembered a seed and a map layout from an earlier run in its
settings file, and the in-game checks then ran on another map.

- `-osfreshsettings` starts from the defaults: the settings file is not read,
  and nothing is written to it. It is implied by `-osnewmap`, `-osdemo`,
  `-osuiscript`, `-osuishot`, `-osuipage`, `-osgraphicsprobe` and `-osmods` (`ScriptedLaunch`).
- To try community packages in such a game, name them: `-osmods a,b` or
  `-osmods last` (the packages the player's last setup has on, read from the
  settings file without writing it). For example
  `OpenSquare.exe -osmap "<Maps>/Tejo" -osmods last` (#983).
- `Tools/hudrun/run.ps1`, `Tools/hudrun/screens.ps1` and the player's smoke test
  in `.forgejo/workflows/unity.yml` also pass it by name.
- A player's own settings are never read or changed by such a launch. A normal
  launch, with none of these switches, works as before.
- A check that needs a particular map says so (`-osnewmap 8000,8000,2026`)
  instead of relying on what the machine remembers.

## Disaster notices

A disaster's notice shows an Evacuate button only when it lies within 50 m of its warning
(`EvacuationNotices.SamePlaceM`). `Tools/hudrun/checks/notices-near-warning.hud` waits for the
first notice that offers it. `disaster-notices.hud` goes further: it sets off a landslide, a
tsunami, a meteor and a volcano, and its `expect-notices-placed` step judges every warning-level
notice of each, as it is posted, by the rule in `NoticePlacement`: within 50 m with the button,
or farther with none. Both play in CI after the pictures and, for now, only warn
([CI.md](CI.md)). The rule itself is tested without Unity in `NoticePlacementTests`.

## What can be compared exactly

Heights of the default map, and anything else made of `Unity.Mathematics`
noise, are not the same number everywhere. In wave 5 heights pinned from a
.NET build differed from Unity's by 12 cm at (0, 0), and Burst's tiles differ
from Mono's by up to 92 cm on invented maps (#1630).

**Versions.** None of the projects in `DotNet/` references `Unity.Mathematics`:
`OpenSquare.Pure` compiles files that use none (terrain and `Scripting/` stay
out; see "The plain .NET build" in [CI.md](CI.md)), and the lane and traffic
networks against a small stand-in written from the package's documented
behaviour (`DotNet/OpenSquare.Pure/MathematicsShim.cs`, #1242), so there is no
version there to match. Unity resolves the package as a dependency of
`com.unity.entities` 1.5.0 (`Packages/manifest.json` does not name it) and
locks it at 1.3.3 (`Packages/packages-lock.json`). The pinned numbers came from
a one-off .NET build of the package made outside the repository, whose version
is not recorded, so the 12 cm cannot be traced to a version here. Nothing in
`DotNet/` needed changing, and the generator is untouched.

**What to trust.**

- Within one runtime and one build of the package, exactly: the managed test in
  `DefaultMapHeightsTests` runs a frozen copy of the old generator beside the
  new one in Unity's Mono and compares them with `Is.EqualTo`.
- Between Mono and Burst, not exactly. They round floats differently
  (Burst may fuse multiply-adds and uses its own `math` code paths), and the
  domain warp in the generator magnifies the difference to centimetres. The
  tile test allows 0.5 m: a change of formula moves the ground by metres.
- Between .NET and Unity, not exactly either: a different runtime, and perhaps a
  different version of the package. Do not pin heights in Unity tests from a
  .NET run; pin them from the same Unity run, or compare against a frozen copy of
  the formula as above.
- Counts, ids, strings, saved bytes and integer maths (including
  `math.hash`) are the same everywhere and can be compared exactly.
- A seed, a layout and a position fix the ground only to within these
  differences, so in-game checks that build at fixed points should not need
  the height to the centimetre.
