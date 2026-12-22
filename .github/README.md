<!-- Generated from ../README.md by Tools/ci/github_readme.py; do not edit by hand. -->
> **This is a read-only mirror.** OpenSquare is developed at [source.tiagoagueda.com/tiagoagueda/opensquare](https://source.tiagoagueda.com/tiagoagueda/opensquare). Please open issues, suggestions and pull requests there.

# OpenSquare

<!-- Hero screenshot goes here once the screenshot set exists (#850). -->

A free, open-source city builder on real places at their true size, where
every household is simulated.

[![Latest release](https://img.shields.io/github/v/release/tiagoagueda/opensquare?include_prereleases&sort=semver&label=release)](https://github.com/tiagoagueda/opensquare/releases/latest)
[![Licence: MIT](https://img.shields.io/badge/licence-MIT-blue)](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/LICENSE)
[![Translation status](https://translate.tiagoagueda.com/widget/opensquare/svg-badge.svg)](https://translate.tiagoagueda.com/projects/opensquare/)

> **Not affiliated.** OpenSquare is an independent open-source project. It
> is not affiliated with, endorsed by or sponsored by Colossal Order, Paradox
> Interactive or the Cities: Skylines series, or any other city-building game.
> All trademarks belong to their owners. See [TRADEMARKS.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/TRADEMARKS.md).

Start on any real place, made at its true size from open elevation and map
data, or on an invented map up to 200 km a side. Lay roads, zone land, and
run the utilities, services, transport, budget and politics of a town where
every household lives, works and votes. Buildings, vehicles, rules and
scenarios come as packages, and mods load exactly as the game's own content.
More in [docs/OUTREACH.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/OUTREACH.md).

## Play

**[Download the latest release](https://github.com/tiagoagueda/opensquare/releases/latest)**
for Windows (64-bit): unzip it anywhere and run `OpenSquare.exe`. Linux
(64-bit) comes as a `.tar.gz` beside it: unpack it and run the executable.
macOS is not yet available.

> **Alpha.** Many systems are first versions. Expect rough edges, missing
> art and bugs, and saves that may not carry over to later versions. The
> first alpha is not out yet: until it is, the release page is empty, and the
> game can be built from source ([CONTRIBUTING.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/CONTRIBUTING.md#setting-up)).

W A S D or the arrow keys move the camera, Q and E turn it, and the mouse
wheel zooms. Keys can be changed in Settings; every key is in
[docs/COMMANDS.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/COMMANDS.md).

The game does not track you. At start it only checks the project's content
repository and, in a release, whether a new version is out (both can be
switched off); otherwise it contacts nobody until you ask for something that
needs the network: [what the game sends](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/PRIVACY.md).

## Contribute

The project lives on Forgejo, at
[source.tiagoagueda.com/tiagoagueda/opensquare](https://source.tiagoagueda.com/tiagoagueda/opensquare);
the copy on GitHub is a read-only mirror.

- **Report a problem** or suggest a change in the
  [issues](https://source.tiagoagueda.com/tiagoagueda/opensquare/issues).
  A form for players without an account, also behind **Report an issue** on
  the game's Credits page, is being set up
  ([#834](https://source.tiagoagueda.com/tiagoagueda/opensquare/issues/834)).
- **Found a security problem?** Tell the maintainer in private, not in a
  public issue: see [SECURITY.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/SECURITY.md).
- **Start small** with a
  [good first issue](https://source.tiagoagueda.com/tiagoagueda/opensquare/issues?labels=179&state=open).
- **Translate** the game on
  [Weblate](https://translate.tiagoagueda.com/projects/opensquare/), in the
  browser; any language can be added ([docs/TRANSLATING.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/TRANSLATING.md)).
- **Make mods**: buildings, vehicles, maps, rules, scenarios and Lua plugins
  ([docs/MODDING.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/MODDING.md), [docs/ASSETS.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/ASSETS.md)).
- **Code, art and sound**: read [CONTRIBUTING.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/CONTRIBUTING.md) first,
  especially the rules on third-party code and assets.

## Support

The game is free. If you would like to keep the work going, you can give
through [Buy Me a Coffee](https://buymeacoffee.com/tiagoagueda) or by
Bitcoin: [FUNDING.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/FUNDING.md) has the address, its QR code and where the
money goes. Nothing in the game is behind a donation. Thank you.

**Press:** the [press kit](https://tiagoagueda.github.io/opensquare/presskit/)
has the fact sheet, the descriptions, and the logo and icon.

## Status

**9 December 2026: pre-alpha, getting ready for the first public alpha.**
Work began on 19 November 2026. Milestones M1 to M12 are done: first versions
of roads and traffic, zoning and growth, utilities, the underground,
services, public transport, the economy, politics, sea and air, disasters,
plugins and multiplayer, all reachable from a new HUD. Current work makes the
first hour of play work well (M13), then prepares the first public alpha
(M13.5): release builds, the website and the launch. The plan is in
[docs/ROADMAP.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/ROADMAP.md).

OpenSquare is named after the open square at the heart of a town. It is an
original game in the city-builder genre; it reuses no art, UI or content of
any existing game.

## For developers

| Part | Choice |
| --- | --- |
| Engine | Unity 6 LTS (6000.3), Universal Render Pipeline |
| Simulation | DOTS: Entities, Jobs, Burst, Collections, Mathematics |
| Presentation | GameObjects for camera, input, tools and audio; the UI is UI Toolkit, built in C# |
| Input | Input System package |
| Content | Packages of assets, rules, scenarios and Lua plugins; community content loads the same way as the game's own ([docs/MODDING.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/MODDING.md)) |
| Translations | gettext PO files, translated on Weblate ([docs/TRANSLATING.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/TRANSLATING.md)) |
| Tests | Unity Test Framework (edit mode), and plain .NET tests of the code that uses no Unity API |
| CI | Forgejo Actions on our own runners: the .NET tests on Linux, the Unity tests and the Windows player on a Windows machine ([docs/CI.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/CI.md)) |
| Platforms | Windows, Linux and macOS desktop; CI builds the Windows and Linux players; macOS not yet |

Setting up a clone, opening it in Unity, the layout of the code and the
rules for changes are in [CONTRIBUTING.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/CONTRIBUTING.md). How each system
works is in [docs/](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/), starting with
[docs/ARCHITECTURE.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/docs/ARCHITECTURE.md).

## Licence

Code: [MIT](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/LICENSE). Third-party code, art, audio and data keep their own
licences, listed in [Assets/ThirdParty/CREDITS.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/Assets/ThirdParty/CREDITS.md)
and next to the files that use them. Names and trademarks:
[TRADEMARKS.md](https://source.tiagoagueda.com/tiagoagueda/opensquare/src/branch/main/TRADEMARKS.md).
