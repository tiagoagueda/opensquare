# Security policy

OpenSquare runs content made by other people by design: packages from git
repositories, Lua rulesets and plugins, C# plugins, saved cities and
multiplayer sessions. If you find a way for any of these to do more than they
should, please tell the maintainer in private first, so a fix can ship before
the problem is public.

## Reporting a vulnerability

**Don't open a public issue.** Use one of these instead:

- **The report form**, at [report.tiagoagueda.com](https://report.tiagoagueda.com)
  or behind **Report an issue** on the game's Credits page. No account is
  needed. Start the title with **"Security:"**. Reports from the form go to a
  private repository that only the maintainer reads
  ([Tools/report-relay](Tools/report-relay/README.md)); nothing in them is
  public until the maintainer copies it. Leave a way to reach you in the
  contact field if you want an answer or credit.
- **GitHub's private vulnerability reporting** on the mirror,
  [github.com/tiagoagueda/opensquare](https://github.com/tiagoagueda/opensquare)
  (**Security > Report a vulnerability**), if you have a GitHub account. The
  mirror takes no issues or pull requests, but this channel is on.

Please include:

- what an attacker can do, and what they need first (a package the player
  installs, a save the player opens, a seat in a multiplayer session...);
- the steps, or a small package, save or script that shows it, described in
  the report (the form takes text and a log or save, not other files);
- the game's version (on the Credits page) and your system.

## What to expect

OpenSquare is made by one maintainer in their spare time, so these are aims,
not promises:

- an answer within **7 days** saying whether the report is understood and
  accepted;
- a fix in the next release for anything serious, and word from the
  maintainer when it is out;
- the issue made public, with credit if you want it, once the fix has
  shipped.

Only the **latest release** gets fixes. There are no older branches.

## What the game trusts, and what it does not

- **A C# plugin the player trusts** runs with the player's own rights. It is
  not sandboxed: trusting one is like running a program. It loads only when
  its package is signed by a key the player trusts and the player allowed it
  ([MODDING.md, "Trusted C# plugins"](docs/MODDING.md#trusted-c-plugins)).
  What a trusted plugin can do to the computer is not a vulnerability;
  getting C# code to run **without** that trust is.
- **A Lua ruleset, a Lua plugin and a content package** must not be able to
  read or write outside the game's own folders, run programs or other code,
  reach the network, or stop the game from starting
  ([MODDING.md](docs/MODDING.md), [PLUGINS.md](docs/PLUGINS.md)). A package
  is untrusted input; so is a git repository it comes from, and a repository
  index.
- **A saved city** is untrusted input: opening one must not run code or
  touch files outside the game's folders ([SAVES.md](docs/SAVES.md)).
- **A multiplayer peer**, and the server of a session, must not be able to do
  more than its player may in the game: no commands beyond the player's
  role, no files, no code, no crash of the other players' games
  ([MULTIPLAYER.md](docs/MULTIPLAYER.md)).
- **The report relay** must not let anyone do more than file a report: not
  read other reports, not reach the bot's token, not use it for anything
  else ([Tools/report-relay](Tools/report-relay/README.md)).
- **Builds and releases**: the release zips are built by CI from tagged
  commits on `main` ([docs/CI.md](docs/CI.md#releases)). A way for someone
  outside the project to get code onto the build machines or into a release
  is in scope.

Out of scope: problems that need the player to install something they were
told is unsafe, or to change their own game files; and denial of service by
a peer the player chose to play with, beyond crashing the game.
