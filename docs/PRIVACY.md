# What the game sends

OpenSquare does not track its players (#864). It has no analytics, no
accounts and no advertising, and it contacts nobody until the player asks for
something that needs the network. This page lists every such request
(issue #1015).

## Nothing at start

Starting the game, the menu, and a new city on an invented map make no
network connection. Unity's own services are off in the project:

- **Hardware statistics** (Player settings, "submit hardware statistics",
  `submitAnalytics` in `ProjectSettings/ProjectSettings.asset`): off.
- **Analytics, crash reporting, performance reporting, ads and purchasing**
  (`ProjectSettings/UnityConnectSettings.asset`): off, and the project has no
  Unity cloud project id.
- **The splash screen** is the game's own, with no Unity logo
  (`PlayerBuild.ApplySplash`).

To check a build: start it with a traffic monitor running (Wireshark, or
`Get-NetTCPConnection -OwningProcess (Get-Process OpenSquare).Id` on
Windows), go to the menu and into a new city on an invented map. There
should be no connection at all. Not yet captured for the alpha build: the
result is to be added here.

## When the player asks

Every request carries the same User-Agent,
`OpenSquare/<build version> (+<project address>)` (`BuildInfo.UserAgent`,
issue #1010), and nothing that names the player.

| What the player does | Who is asked | What is sent | Setting |
| --- | --- | --- | --- |
| Picks a real place (new game) | OpenStreetMap tile server | the map tiles in view | `TileServer` |
| Searches for a place | Nominatim | the words searched | `SearchServer` |
| Builds a map of a real place | Copernicus elevation on AWS, Geofabrik (the region's OpenStreetMap file; Overpass servers only when `OverpassForRealMaps` is on), geological surveys and cadastres where they exist | the rectangle of the map (to Geofabrik: only which region's file) | `ElevationServer`, `ExtractIndex`, `OverpassServers`, `OverpassForRealMaps` |
| Opens or refreshes a package repository, installs a package | the repository's server, and git or Git LFS hosts | the package and repository addresses | the repositories the player added |
| Joins or hosts a multiplayer game | the other players, or the server the player names; a LAN game is announced on the local network only | the player's name, the build, the packages in use, the game's commands | none |
| Sends a report (Credits, **Report an issue**; pause menu, **Report a problem**) | the report relay (`ReportServer`) | the title, the description, the contact if given, the build, the system and graphics card, and, if ticked, the start and end of the game's log with the home folder hidden | `ReportServer` |
| Opens a link (source code, donations) | the system's browser | the address | none |

Map data and search answers are cached, so the same place asks again only
when the cache has expired ([MAPS.md](MAPS.md), "Map services").
