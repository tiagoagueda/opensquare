# The itch.io page

The text and settings for OpenSquare's page on [itch.io](https://itch.io) (issue
#858), and how a release gets there. The words come from
[OUTREACH.md](OUTREACH.md), so the page says what the website says; change them
there first, then here. The account, the page and its API key belong to the
maintainer: nothing here makes or holds them.

## Settings of the page

| Setting | Value |
| --- | --- |
| Title | OpenSquare |
| Short description | A free, open-source city builder on real places at their true size, where every household is simulated. |
| Classification | Games |
| Kind of project | Downloadable |
| Release status | In development (alpha) |
| Genre | Simulation |
| Tags | city-builder, simulation, open-source, strategy, management, sandbox |
| Pricing | "No payments", with a suggested amount the maintainer chooses (the page then asks for a donation on the download screen; the game stays free) |
| Platforms | Windows (zip) and Linux (tar.gz). macOS not yet. |
| Licence | MIT, said in the description |
| Cover | A banner or screenshot from the brand kit (`Branding/Banners/`), at the size itch.io asks for |
| Screenshots | The set of `Tools/showcase/`, the 1920 by 1080 pictures, in the order of their ids |
| Trailer | The trailer's link once it exists (`site/site.toml`, `trailer`) |

## Description

Paste this, as Markdown.

```markdown
OpenSquare is a free, open-source city builder, developed in the open under the MIT licence, and in alpha.

**Start anywhere.** Start on a real place: point at it on the map, draw a rectangle, and the game builds the ground from open elevation data and the rivers, lakes and coast from OpenStreetMap. Or start on an invented map. Everything has its real size: a 15 m road takes 15 m of ground.

**A town that lives.** Every household is simulated: where its people live and work, how they get there, what they earn and how they vote. Lay roads, bridges and tunnels, zone land, bring in power, water and sewers, and run schools, hospitals, fire and police, buses, trams, metros and trains. Firms trade, elections are held, and disasters strike.

**Play together.** Several players can share one city, with no server needed. Multiplayer is the newest part of the game and the least tested.

**Open to change.** Buildings, vehicles, roads, rules, scenarios and Lua plugins all come as packages, and a community package loads exactly as the game's own content.

**Alpha.** Many systems are first versions. Expect rough edges, missing art and bugs, and saves that may not carry over to later versions. Builds are for Windows (zip) and Linux (tar.gz); macOS is not yet available. Tell us what you find: the game has a report form in its menu.

The game is free, and the code, the issues and the roadmap are public.

- Website: https://tiagoagueda.github.io/opensquare/
- Source code: https://github.com/tiagoagueda/opensquare
- Support the project: Buy Me a Coffee and Bitcoin, in FUNDING.md of the source code. Nothing in the game is behind a donation. Thank you.

OpenSquare is not affiliated with Cities: Skylines or any other city-building game.
```

## Releases and the devlog

- **From CI.** The last job of `release.yml` pushes the Windows and the Linux build with
  [butler](https://itch.io/docs/butler/), as the `windows` and `linux` channels, with the release's version
  (see [CI.md](CI.md), "Upload to itch.io"). It needs the secret and the variable named there.
- **By hand, if that fails.** Download the zip and the tar.gz from the GitHub release, and on the page's
  **Edit game**, **Uploads**, add them; tick Windows and Linux. Name them with the version.
- **Devlog.** Each release's notes are posted as a devlog entry on the page, copied from the site's
  release notes, so the two say the same.
