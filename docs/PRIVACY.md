# What the game sends

OpenSquare does not track its players (#864). It has no analytics, no
accounts and no advertising. At start it makes two requests, both to the
project's own servers and both of which the player can switch off (below);
apart from those it contacts nobody until the player asks for something that
needs the network. This page lists every such request (issue #1015).

## At start

Starting the game, the menu, and a new city on an invented map make no
network connection except these two:

- **The content repository's index.** When the main menu opens, the game
  fetches the index of the default content repository (the
  `opensquare-content` repository's `index.json` on the project's Forgejo) as
  one HTTPS request, to show which packages are new or updated (issue #362).
  It does this because **Check the repositories for updates when the game
  starts** is on by default; the player switches it off on the Mods page,
  **Browse repositories** (it is `check_on_start` in `repositories.toml`). The
  request sends the index's address and the User-Agent below, nothing else.
  With the box off, or with no repository in the list, nothing is fetched
  until the player opens or refreshes a repository.
- **The update check.** A release build asks for the latest version at most
  once a day (see [The update check](#the-update-check) below).

Unity's own services are off in
the project:

- **Hardware statistics** (Player settings, "submit hardware statistics",
  `submitAnalytics` in `ProjectSettings/ProjectSettings.asset`): off.
- **Analytics, crash reporting, performance reporting, ads and purchasing**
  (`ProjectSettings/UnityConnectSettings.asset`): off, and the project has no
  Unity cloud project id.
- **The splash screen** is the game's own, with no Unity logo
  (`PlayerBuild.ApplySplash`).

`FirstLaunchPrivacyTests` fails if any of these settings is switched on again,
or if the unused AI and Animation modules come back.

To check a build: start it with a traffic monitor running (Wireshark, or
`Get-NetTCPConnection -OwningProcess (Get-Process OpenSquare).Id` on
Windows), go to the menu and into a new city on an invented map. The only
connections should be to the project's Forgejo, at the menu.

Captured on 21 December 2026 on a test machine (pegasus), for 17.7 minutes
from a fresh first launch through the menu into a new city on an invented map
and play: the only remote endpoint was the project's Forgejo host on port 443,
contacted about 2 seconds after the menu opened and closed within two minutes,
while the menu was still up. Nothing else outside the machine was contacted:
no UDP at all, and no connection during play. The other sockets were the
player's own on the loopback address.

## When the player asks

Every request carries the same User-Agent,
`OpenSquare/<build version> (+<project address>)` (`BuildInfo.UserAgent`,
issue #1010), and nothing that names the player.

| What the player does | Who is asked | What is sent | Setting |
| --- | --- | --- | --- |
| Picks a real place (new game) | OpenStreetMap tile server | the map tiles in view | `TileServer` |
| Searches for a place | Nominatim | the words searched | `SearchServer` |
| Builds a map of a real place | Copernicus elevation on AWS, Geofabrik (the region's OpenStreetMap file; Overpass servers only when `OverpassForRealMaps` is on), geological surveys and cadastres where they exist | the rectangle of the map (to Geofabrik: only which region's file) | `ElevationServer`, `ExtractIndex`, `OverpassServers`, `OverpassForRealMaps` |
| Opens or refreshes a package repository, installs a package | the repository's server, and git or Git LFS hosts | the package and repository addresses | the repositories in the list (the default content repository is there from the first launch) |
| Joins or hosts a multiplayer game | the other players, or the server the player names; a LAN game is announced on the local network only | the player's name, the build, the packages in use, the game's commands | none |
| Sends a report (Credits, **Report an issue**; pause menu, **Report a problem**) | the report relay (`ReportServer`) | the title, the description, the contact if given, the build, the system and graphics card, the frame rate and timings of the last seconds, and, if ticked, the start and end of the game's log with the home folder hidden | `ReportServer` |
| Opens a link (source code, donations) | the system's browser | the address | none |
| Presses **Upgrade** on the new-version card | the release server again, then the downloads host (GitHub by default) | the two requests for the release's checksum file and archive, with nothing else | `UpdateServer`, `UpdateDownloads` |

Map data and search answers are cached, so the same place asks again only
when the cache has expired ([MAPS.md](MAPS.md), "Map services").

## The update check

A release build of the game asks, at start and at most once a day, whether a
newer version is out (issue #869, [UPDATES.md](UPDATES.md)). Exactly this is
sent:

- **One HTTPS GET** to the release server: by default
  `https://source.tiagoagueda.com/api/v1/repos/tiagoagueda/opensquare/releases/latest`
  (setting `UpdateServer`, **Settings > General > New versions**).
- **The User-Agent every request carries**, `OpenSquare/<build version>
  (+<project address>)`. Nothing else: no player id, no system details, no
  cookie, no list of packages, no city. The server sees the player's IP
  address, as any web server does.

The answer is kept in the settings file (the latest version, the first lines
of its notes and its page), so the next launches do not ask again that day.
A failed or slow request (8 seconds) is silent and sends nothing more.

It is **on by default in release builds** and switched off with **Check for
new versions** in **Settings > General**. Development builds never ask, nor
does any scripted or batch launch (`-os` switches, `-batchmode`), so CI and
screenshot runs make no request. Nothing is downloaded until the player
presses **Upgrade**.

## Counted on this machine only

- **Minutes of play**, for the support heart on the main menu (issue #863):
  the minutes a city has been open, kept as one number in the settings file
  (`PlayMinutes`) and never sent anywhere.
