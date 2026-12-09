# Testing

How the game's checks run, and what they can promise. CI itself is in
[CI.md](CI.md); the switches are in [COMMANDS.md](COMMANDS.md).

## Clean settings

A game started by a script or by CI starts from default user settings. In wave 5
a CI machine remembered a seed and a map layout from an earlier run in its
settings file, and the in-game checks then ran on another map.

- `-osfreshsettings` starts from the defaults: the settings file is not read,
  and nothing is written to it. It is implied by `-osnewmap`, `-osdemo`,
  `-osuiscript`, `-osuishot`, `-osuipage` and `-osgraphicsprobe` (`ScriptedLaunch`).
- `Tools/hudrun/run.ps1`, `Tools/hudrun/screens.ps1` and the player's smoke test
  in `.forgejo/workflows/unity.yml` also pass it by name.
- A player's own settings are never read or changed by such a launch. A normal
  launch, with none of these switches, works as before.
- A check that needs a particular map says so (`-osnewmap 8000,8000,2026`)
  instead of relying on what the machine remembers.
