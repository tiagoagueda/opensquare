# Blueprint files, format 3

**Status: design, not built.** This is the agreed specification of the next blueprint file format (issue #1590; decisions 1 to 48 of 23 December 2026, listed in section 17). The game today reads format 1 ([MODDING.md](../MODDING.md), "Blueprint files"). The station part of format 3 is being built first (section 16). Where this text says **new**, the game cannot do it yet. Numbers marked (t) are starting values to tune in the trials.

A blueprint is a piece of city kept as a file. Format 1 holds a player's copy. Format 3 lets one file, or several files put together, describe anything from a bench to the Panama Canal: a station with its platforms, a bridge of ten modelled spans with real roads over it, a hillside shaped into terraces, an airport laid out from a few numbers.

Case studies the format was checked against: a player's copy, station presets, a landmark station (Rossio), a long bridge (Vasco da Gama), Machu Picchu, an airport, a cargo terminal, the Panama Canal, the Channel Tunnel, the Forbidden City, the Port of Amsterdam, and the 78 km map of Lisbon (section 14).

## 1. Files

| File | What | Required |
| --- | --- | --- |
| `<name>.json` | the blueprint | yes |
| `<name>.png` or `.jpg` | its picture, at most 2 MB | no |
| `<name>.lua` | its layout script, at most 256 KB (t) | no |
| `<name>.<patch>.ground.bin` | the heights of one ground patch | no |

- Side files stand beside the JSON, start with its name, and are named in it. A name with a path separator is refused.
- A package lists blueprints under `blueprints` in `manifest.toml`, as today. A blueprint's id is the package id and the path without the extension: `core.stations/presets/main`.
- Clipboard text is the JSON alone. It may hold inline ground of at most 4,096 samples (t). A `script` in pasted text is refused: scripted blueprints come from packages, the player's own included.
- The catalogue reads only a blueprint's head when the game loads (name, picture, landmark, parameters). The body and the side files are read when it is first held or placed.

## 2. Versions

- `"format": 3`. A file is written in the lowest format that holds its content, as today: a plain copy without junction settings stays format 1.
- Format 2 was the station format of the platforms work. It never ships: that work writes format 3 (section 16). A format 2 file still loads.
- `"requires": ["ground", "script"]` names the features the file cannot do without. A game that lacks one refuses the file and says which. Feature names: `landmark`, `units`, `ground`, `include`, `script`, `dated`, `junctions`, `walls`, `water`, `underground`, `areas`, `connectors`, and each reserved section's name (section 7.9). The station sections have no feature name: they are base format 3.
- Unknown keys are ignored. A piece that cannot be read is left out and said, as today.
- `"former_ids": ["old.package/old/path"]` at the top level: a save that placed the old id finds this blueprint. A manifest's `replaces` also carries blueprint ids.
- Ids are letters, digits, `-` and `_`, at most 60 characters. `/` appears only where an include prefixes its pieces (`station/p1`).
- Translated through the package's language files: `name`, `description`, parameter and choice labels, station names. The template tool reads them from the JSON.

## 3. Frame, heights and geography

- Positions are metres east (`x`) and north (`z`) of the origin. The origin is the middle of a copy, or the landmark's `location`.
- Headings (`yaw`) are degrees clockwise from north.
- Heights (`y`) are measured from the file's `"datum"`. A piece may give its own.

| `datum` | Heights are |
| --- | --- |
| `ground` (default) | above the ground under the point |
| `origin` | above the ground at the origin |
| `sea` | above the map's zero (not the tide), from -500 to 6,050 m. Put down by hand, they are taken relative to `location.elevation_m` at the origin |

- A bridge over a river far above the sea uses `origin`, not `sea`.
- A piece or an include may give `"at": {"latitude": …, "longitude": …, "heading_deg": …}` in place of `x`, `z`, `yaw`. Allowed only in a file with a `location`.
- **On a real map**, a blueprint with a `location` is placed through geography. Each piece's place becomes latitude and longitude, then goes through the game's own projection (`AssetLocation.ToMap`, `MapHeading`), so long structures meet the ground and the imported streets along their whole length:
  - latitude = lat0 + z / 111,320
  - longitude = lon0 + x / (111,320 × cos(lat0))
- Ground patches go through the same transform. Units keep the local frame of #951.
- Put down by hand, a blueprint is rigid: turned with R, mirrored with M. `"mirror": false` forbids mirroring, for a blueprint whose units are not symmetric.
- **Driving side.** `"traffic"` says which side the file was drawn for. A blueprint with one-way roads or junction settings is mirrored as a whole in a city of the other side. Each included blueprint keeps its own `traffic`. A landmark on its real map is never mirrored.

## 4. Top level

```json
{
  "format": 3,
  "requires": ["landmark", "units"],
  "name": "Vasco da Gama Bridge",
  "author": "OpenSquare",
  "description": "…",
  "created": "2026-12-23",
  "picture": "ponte-vasco-da-gama.png",
  "category": "bridges",
  "offered": true,
  "traffic": "right",
  "mirror": false,
  "size": [1200, 17300],
  "packages": {"core.landmarks-portugal": "1.4.0"},
  "datum": "sea",
  "keeper": "state",
  "concession": { … },
  "former_ids": [],

  "landmark": { … },
  "preset": { … },
  "real_map": { … },
  "connectors": [ … ],
  "params": { … },
  "script": "ponte-vasco-da-gama.lua",

  "include": [ … ],
  "units": [ … ],
  "ground": [ … ],
  "props": [ … ], "roads": [ … ], "lines": [ … ], "facilities": [ … ], "services": [ … ],
  "transport": [ … ], "stations": [ … ], "platforms": [ … ], "parts": [ … ],
  "junctions": [ … ],
  "walls": [ … ], "water": { … }, "underground": { … }, "areas": [ … ]
}
```

- `props` to `services` are format 1, unchanged. `transport` to `parts` are the station sections of the platforms work (#1362, #1381), unchanged.
- `category` names the menu the blueprint shows in, beside the assets of its kind, with the custom mark where it is not shipped.
- `"offered": false` marks a module that is only for including (bus bays, one lock), or a landmark whose asset already has its tile (#1656): it gets no tile of its own.
- `keeper` names the kind of actor that keeps it (section 9). Left out: whoever puts it down.
- `concession` says the keeper hands its running to a company for a term (section 9.1). Left out: the keeper runs it.

### 4.1 `landmark`

```json
"landmark": {
  "real_name": "Ponte Vasco da Gama",
  "unique": true,
  "exempt": ["platforms"],
  "location": {"latitude": 38.7858457, "longitude": -9.0880926, "elevation_m": 0, "osm": "way/405372510"},
  "stands_in_for": ["core.landmarks-portugal/ponte-vasco-da-gama-ponte-principal"],
  "hold_from_release": "",
  "since": "1998-03", "until": "",
  "build_price_eur": 1540000000, "rebuild_price_eur": 1540000000,
  "attraction": {"points": 40, "capacity": 0, "hours": "", "ticket": 0}
}
```

- The keys mean what they mean in `asset.toml` (`[landmark]`, `[location]`, `[attraction]`). The location has no heading: the file's frame faces north and each piece has its own `yaw`.
- **`unique`** counts the whole. A unit's own `unique` reads as "part of the whole".
- **`exempt`** lists the sets of limits the landmark is free of, so a file cannot waive more than it declares. Sets (t): `platforms` (the region's platform limits, X1 of #1362), `waterworks` (cutting and embankment depth, chamber size, wall and dam heights), `tunnels`. `true` is read as `["platforms"]`. It is honoured only for a file a package ships, never the player's own. That last rule rests on the package id (`player.*.my-content`): it is a convention, not a guard.
- **`stands_in_for`** names assets or blueprints. A located blueprint also stands in, without listing them, for every located asset it uses as a unit and for every included blueprint with a location. It does so whether or not it fits the map, so a file that asks for all of it (`off_map`) is not replaced by loose pieces at a map's edge. Two blueprints for one place: the first in load order is placed, as for assets, but one that names the other has its place whatever the order, so a package's version may reuse the shipped pieces. An asset of another package that stands in for one of its units (#977) wins: that asset is placed, and the blueprint is not. The pieces of a blueprint that gives way to another are not placed by themselves.
- **A package's own version of a shipped landmark** (decided 25 Dec 2026, #1677) names the shipped blueprint's key under `stands_in_for`. It takes its place only while its own dates say it stands: a version of the Vasco da Gama bridge with a railway, dated `"since": "2030"`, leaves the shipped bridge in every game before 2030 and takes its place from 2030. The same rule holds everywhere: what a new game places, the props dock's one tile, the whole a piece leads to, and what can be proposed (`LocatedBlueprints.GivingWay`, `LandmarkBlueprints.On`). A landmark another stands in for on the day is not offered and not built.
- **`since`, `until`**: the date the real thing was built and, for one that no longer stands (the Twin Towers), the date it was destroyed, written as asset dates are (`"1998"`, `"1998-03"`). They win over its units' `available`. Before the date it was built a landmark is absent, from the map and from the props dock; when the date comes it is offered to its keeper, who proposes it (section 8.2). A new game dated after it was destroyed does not have it. What happens to one standing when that date comes in play is open (section 18).
- **`build_price_eur`, `rebuild_price_eur`**: what building it costs and what rebuilding the whole after damage costs, euros, from 0 to 10^12. The build price is what a proposed landmark is paid for (section 8.2); the rebuild price is for its repair (section 8.8). These two are a landmark's own figures and not worked out by the game (section 6). The shipped landmarks give them in euros of 2025, from `Tools/assets/landmark_figures.py` (#1669).
- **`upgrade_price_eur`** (#1677), optional: what turning the standing landmark it stands in for into this one costs, euros. It is the price when the landmark is built over the one that stands (section 8.2). Without it, the upgrade costs the whole `build_price_eur`.
- **`loss`** (#1667), optional: this is the state a fire or a war left the real thing in (Notre-Dame without its roof, 2019 to 2024). A new game dated then has it. Nobody proposes it, so it has no build price, and a city whose own landmark was spared is not offered the burnt one. The card of the next stage is offered from that one's date.
- **Every real landmark with units holds** `build_price_eur`, `since` and `rebuild_price_eur`. A file without them is said to lack them (`Blueprint.LandmarkGaps`; the shipped packages are tested for it), and a landmark without a build price cannot be proposed.
- **`attraction`** is the visitor data of the whole. Until the game reads it, the units speak for the whole (`AssetAttraction.OfWhole`, #1682): a landmark is one attraction, with the terms of the unit open to visitors that draws the most, the places of all those units together and the average of their tickets by places. A unit that says nothing of visitors (`[attraction]`) counts only when none does. Upkeep and damage stay per unit (section 8.8).
- **`hold_from_release`**: the hold stays on each unit's asset, which is the file that must not ship. A blueprint is held when any of its units is; the key here holds a whole whose units are free.
- **A real landmark is never put down by hand** (decided 24 Dec 2026; before, this held only for one with a ground patch of mode `shape`). One with a `location` stands only at its real place, on a real map that holds it: a new game places it there, or the player proposes it there (section 8.2). It is never moved (section 8.7). On a map that does not hold its place it is absent, except in the scenario editor and god mode. `PlaceBlueprintCommand` itself refuses one put down by hand (not proposed) in any other game, whoever sends it (#1688). This holds for a landmark of one unit as for one of many.
- Real names follow [TRADEMARKS.md](../../TRADEMARKS.md).

### 4.2 `preset`

`tracks` (`fit` or `own`) and `replaces`, as the station work defines them. `"landmark": true` here is the old spelling: it is read as a `landmark` block that is exempt from `platforms`.

Generic station presets include no throat (rule X4 of #1362). Landmark blueprints, and blueprints that are not stations (tunnels, yards, interchanges), may include turnouts and crossovers, priced as their parts. A signal block is one track piece, so a file sets its blocks by where it cuts its track.

### 4.3 `real_map` and `connectors`

```json
"real_map": {
  "networks": "own",
  "claim": {"outline": [[-600, -500], [600, -500], [600, 500], [-600, 500]],
            "of": ["road", "rail"]},
  "replaces_osm": ["way/917157032"],
  "off_map": "clip"
},
"connectors": [
  {"id": "west", "network": "road", "x": -600, "y": 0, "z": 40, "yaw": 270,
   "preset": "core.motorway", "osm": "way/…"},
  {"id": "sea-end", "network": "water", "x": 0, "y": 0, "z": -11000, "yaw": 180, "canal": "approach"}
]
```

- `networks`: `fit` (default) puts platforms and parts onto the roads and tracks the import laid. `own` lays the blueprint's own.
- With `fit`, a road of the file marked `"fallback": true` is laid only when the import laid nothing to fit onto. Importing the city is off by default, so a landmark station carries its own track this way and stands complete on every real map.
- `claim`: the import lays nothing of the networks in `of` (`road`, `rail`, `path`, `utility`, `buildings`) inside the outline. It cuts its own ways at the outline and joins each to a connector: the one that names its OpenStreetMap way, else the nearest of the same network and level. A claim has an area limit (section 12).
- When a way cannot be joined, the import falls back to its own roads for that blueprint and reports the failed join.
- `replaces_osm` names single objects where an outline is too coarse. Units' decks need neither: the import already leaves out, cuts and joins ways at landmark decks by geometry (#925). An id that is not in the map's extract is reported and the geometry decides.
- `off_map`: `refuse` (default) places the blueprint only when all of it is on the map. `clip` leaves out the pieces that are off it and cuts roads and decks at the edge (#1110).
- **Water is adopted, not claimed.** A real map has its water carved and its dams standing before any package is known. A blueprint's canals, locks, dams and basins are fitted to that water where it exists, and nothing is dug again. Maps stay independent of which packages are enabled.
- `claim`, `replaces_osm` and `connectors` of included blueprints are merged into the parent, moved by the include's pose.
- `connectors` also say where an included blueprint joins its parent (section 7.3). Put down by hand, they are where the ghost snaps to roads, tracks and water.
- The real-place tab of a new game lists the located blueprints that will be placed, each with a switch.

## 5. Common fields of a piece

Every piece of every section, and every include, may have:

| Field | Meaning |
| --- | --- |
| `id` | A name unique in the file, stable between versions. Links refer to it. Required on every piece a script returns. |
| `since`, `until` | First and last year the piece exists, as asset dates (section 8.6). |
| `datum` | Overrides the file's. |
| `at` | Geographic place in place of `x`, `z`, `yaw` (section 3). |

- Platforms and parts may be referred to by their index in the file (a number) or by `id` (text).
- `from` and `to` always mean metres along something (a platform, a canal), never years.
- A point in `line`, `points`, `a` or `b` may be a connector of an included blueprint: `{"connector": "locks/upper"}`. A parent's canal then follows a lock flight's end when the flight's parameters move it.

## 6. What stays out of a blueprint

Vehicles, fleets and services (the trains that run through a tunnel belong to their companies). Rivers, which are the map's. Costs, opening days, stocks, operators and ids the game gives: it works them out. The exception is a real landmark's build and rebuild price, which its file holds (section 4.1). Yard settings and equipment counts of an airport or terminal are part data and stay in.

## 7. Sections

### 7.1 `units`

A pre-modelled asset that belongs to the blueprint and stays whole: a bridge span, a façade, a palace wing.

```json
"units": [
  {"id": "main-span", "asset": "core.landmarks-portugal/ponte-vasco-da-gama-ponte-principal",
   "x": 0, "y": 0, "z": 0, "yaw": 98.33},
  {"id": "central-1", "asset": "core.landmarks-portugal/ponte-vasco-da-gama-viaduto-central-1",
   "at": {"latitude": 38.7816475, "longitude": -9.0721634, "heading_deg": 118.33}, "y": 0}
]
```

- The assets stay ordinary assets with their own `asset.toml`. The unit's decks, clearance, lights and speeds come from there. Roads and tracks of the blueprint join its deck ends as drawn ones do.
- A unit differs from a prop: nobody removes or moves it alone, the keeper included.
- A unit's `y` is **new**: placed assets are saved as x, z and heading today and stand on the ground.
- Models have flat bases and assume level ground under their whole plan. `"own_base": true` marks a unit that carries its own rock or plinth.
- Station units (`unit_facade` and the like) stay in `parts`, where they carry the links people walk.
- Port equipment (cranes, jetties, tank farms: assets with `[port]`) are units.

### 7.2 `ground`

```json
"ground": [
  {"id": "pad", "mode": "level",
   "outline": [[-60, -45], [60, -45], [60, 45], [-60, 45]], "blend_m": 8},
  {"id": "terraces", "mode": "shape", "datum": "sea",
   "file": "machu-picchu.terraces.ground.bin",
   "x": -260, "z": -170, "yaw": 0, "spacing_m": 1, "columns": 520, "rows": 340,
   "outline": [[-260, -170], [260, -170], [260, 170], [-260, 170]],
   "blend_m": 12}
]
```

- `mode`: `level` is a flat pad at the height of the ground around it (below). `shape` gives the heights the ground must have; the game works out the change where it lands. `offset` gives heights added to the ground that is there.
- `outline` is the ground the patch may touch, in the blueprint's frame. A `level` patch needs one; the others take the whole grid when it is left out.
- `x`, `z` is the patch's south-west corner; rows run south to north, columns west to east, `spacing_m` apart (0.5, 1, 2 or 4).
- The file is `columns × rows` 32-bit floats, little-endian, in metres. NaN means "leave the ground alone". Its size must be exactly `columns × rows × 4` bytes.
- Inline, for small patches: `"heights": "<base64 of the same bytes>"` in place of `file`.
- One height for the whole patch: `"height_m": 704` in place of `file` or `heights`. It needs an `outline` and has no grid. A landmark on a hill is mostly this: a `shape` with `datum: "sea"`, `absolute` and a wide `blend_m`.
- `blend_m` is the band inside the outline over which the patch fades into the surrounding ground; 6 when left out.
- A `shape`'s `datum` is `sea` or `origin`, or when left out the blueprint's. In a blueprint by the `ground` datum a `shape` must name its own; without one the patch is left out, and said. Heights above the ground under each point are an `offset`, which has no `datum`.
- Several patches: the height of every `level` pad and the shift of every `shape` are read first, from the ground as it is before any of them. Then they are made in the file's order, a later one over an earlier one.
- On a real map a `shape` patch is shifted up or down to fit the ground along its outline before blending, unless `"absolute": true`. The map's heights come from 30 m data and will not match a survey.
- An `absolute` shape above the sea is the real hill, so its ground is solid rock (the map layer `geology-rock`, docs/GEOLOGY.md), not made ground: loose fill that steep would give way in the first hours of a game with disasters on.
- `"reclaim": true` lets a patch land in water: reclaimed land, priced as fill. Otherwise a `shape` or `offset` patch is refused where it meets water. It is always refused where it meets standing roads, buildings or tunnels. (A patch does not look at tunnels yet; the terraforming tools, walls and canals do, #1808.) In a new game no landmark goes missing for this: where its ground is refused, it stands on the ground as it lies, and the log says so.
- A patch is written in one go, past the terraformer's 5 m step. It is priced as terraforming, and free when a new real map places it.
- The ground is a height field: no vertical faces. Terrace walls are units or `walls` at the steps.
- A blueprint without a real place that carries ground (a copied cutting or mound) may be put down anywhere.

**`level`: a flat pad (#1656).** For a building that stands on level ground: it carries no heights, so it fits any site and any map. A real landmark stands only at its real place whatever its ground (section 4.1); where one is put down by hand, in the scenario editor and in god mode, a pad is made wherever it goes.

- The pad's height is the median of the ground along its outline, read every 4 m (t), and rounded to the centimetre. The median, so that a cliff at one corner, or a tower in the height data (which is a surface model and holds buildings), does not move the whole pad. Points under water or off the map do not count. If none is left there is no pad.
- The flat part is what lies `blend_m` (1 or more) inside the outline. A unit stands wholly on it or wholly off it (section 11).
- It gives way instead of refusing the whole: ground under water (without `reclaim`) and under standing roads, tracks, junctions, buildings and facilities stays as it is, and the rest is levelled. Beside what stands the pad fades to the kept ground over `blend_m`, as at its outline, so a street is left neither in a trench nor on a wall. At a shore it ends in a bank, as a quay does.
- `reclaim` lets a pad fill the water inside its outline. Its height still comes from the dry ground on the outline, so a pad wholly in water is never made: reclaimed land in open water is a `shape`.
- A pad may rise or fall 2 m (t) per metre of `blend_m` to meet the ground on its outline, measured at nine tenths of the points so that one neighbour's roof does not decide. On a steeper site it is not made and the units stand on the ground as it is: such a site needs a `shape`, or a wider band. A bump inside the outline is cut whatever its height: it is most often the landmark itself in the height data.
- A pad keeps no limit of the region's, as the terraforming tool keeps none. The `waterworks` set of `exempt` (section 4.1) is about canals and dams.
- `datum`, `file`, `heights` and `absolute` have no meaning here, and a `level` patch with one of them is left out.
- No pad for a bridge, nor for any unit that stands by the sea datum: only, where wanted, one at each abutment.

### 7.3 `include`

```json
"include": [
  {"id": "station", "blueprint": "core.stations/presets/main", "x": 0, "z": 0, "yaw": 0,
   "with": {"platform_m": 300}},
  {"id": "bus", "blueprint": "core.stations/presets/bus-bays", "x": 45, "z": 20, "yaw": 90,
   "with": {"bays": 6}, "since": "1985"},
  {"id": "locks", "blueprint": "core.canals/lock-flight", "join": {"lower": "cut/end"},
   "with": {"chambers": 3}}
]
```

- The blueprint named comes from the same package or one listed in `packages`.
- `with` sets the included blueprint's parameters. `"mirrored": true` mirrors it.
- `join` poses an include by joining one of its connectors to a connector or piece end of the parent, in place of `x`, `z`, `yaw`.
- Nesting is free to a depth of 8 (t). A cycle is refused. Expansion counts as it goes and stops at the first limit of section 12.
- Ids inside an include are prefixed with the include's `id` (`station/p1`), so they stay unique.
- An included blueprint may have its own keeper (section 9). Of the outermost file's blocks, `landmark` and `preset` alone count for the whole.
- An included blueprint that is missing counts as a refused piece (section 8.2).

### 7.4 `params` and `script`

```json
"params": {
  "platform_m": {"type": "length", "min": 120, "max": 400, "step": 10, "default": 240, "label": "Platform length"},
  "canopy":     {"type": "bool", "default": true, "label": "Canopies"},
  "letter":     {"type": "choice", "choices": ["C", "D", "E"], "default": "C", "label": "Largest aircraft"},
  "stands":     {"type": "count", "min": 2, "max": 12, "default": 4, "label": "Stands"}
},
"script": "side-platform.lua"
```

- Types: `length` (metres, shown in the player's units), `number`, `count`, `bool`, `choice`. At most 32 parameters (t). `step` sets the grain (a runway is whole pieces of 60 m).
- Parameters are declared in the JSON, so the game shows the controls without running any code.

```lua
-- side-platform.lua
return function(p, ctx)
  local half = p.platform_m / 2
  local out = {
    platforms = {
      { id = "p1", a = {0, -half}, b = {0, half}, side = 1 },
      { id = "p2", a = {0, -half}, b = {0, half}, side = -1 },
    },
    parts = {},
  }
  for i = 1, math.floor(p.platform_m / 50) do
    out.parts[#out.parts + 1] = { id = "bench-" .. i, kind = "bench", platform = "p1", along = i * 50 - 25, out = -1 }
  end
  if p.canopy then
    out.parts[#out.parts + 1] = { id = "canopy-1", kind = "canopy", platform = "p1", from = half - 60, to = half + 60, width = 3 }
  end
  return out
end
```

**What a script is**

- It returns a function, or a table `{layout = …, fit = …}`. `layout(p, ctx)` returns a table with the same sections and fields as the JSON. Its pieces are added to the file's fixed ones. Every returned piece needs an `id`.
- `fit(site, ctx)` is optional: it works out parameter values for a place. The import calls it for an interchange type it recognises at a junction (trumpet, diamond, cloverleaf, stack).
- A script only returns pieces. It gives no commands (`LuaSandbox.RunWithoutCommands`). It may return `include` entries. It may not return ground heights: it may only switch on patches the JSON declares.
- A `script` is refused unless its package's manifest declares Lua and the API level.

**What it may read**

- `ctx` holds `rules` (the ruleset's values), `region`, `traffic`, `year` and `site` (where it is being put down).
- The plugin interface is open for reading, as far as its answers are the same on every machine: no camera, panels, local settings or local player.
- That interface gains **new** layout queries at a new API level: ground heights along a line or over a grid, water, and roads and track near a place with their kind and gauge. Rulesets and plugins gain them too.
- `math.sin` and the like may differ between platforms: layouts use the game's own deterministic functions.
- Game code may be offered as a library. The airport layout is the first: the script calls the game's own layout code and does not rewrite it (section 7.9).

**Where and when it runs**

- On every machine, inside the command. A package blueprint's command carries its id, pose, parameter values and year stage, nothing else: a command is 512 KiB at most, and every machine holds the same package files. Only clipboard text and plain copies carry their pieces.
- So the exemption, `unique`, the keeper and heritage status are given only to pieces expanded from the named file.
- Each expansion runs in a fresh state of its own, never in the package's simulation state. The whole expansion, includes and their scripts together, shares one instruction and memory allowance.
- It runs for the ghost while the player sets parameters (again only when the controls rest), when the blueprint is put down, and when a parameter of the placed blueprint changes (section 8.4).
- What a script returns is read under the limits of section 12, not the smaller ones of today's table reader.

### 7.5 `junctions`

What is set at the junctions of the blueprint's own roads. It follows the game's junction settings field by field (`JunctionSettings`, `ArmSettings`). The exact fields of `stages` and `lanes` are to be agreed with the motorway work (#1238, #1592).

```json
"junctions": [
  {"id": "main-cross", "x": 0, "z": 0, "y": 0,
   "control": "signal", "signal_mode": "actuated", "green_s": 30, "offset_s": 12,
   "transit_priority": "trams",
   "arms": [{"road": "street-east", "rule": "yield", "turn_on_red": "forbidden", "crossing": "marked"}],
   "stages": [ … ],
   "lanes": [ … ]}
]
```

| Field | Values |
| --- | --- |
| `x`, `z`, `y` | where roads of the file meet; `y` tells stacked junctions apart |
| `control` | `auto` (the game chooses, default), `uncontrolled`, `priority`, `all_way_stop`, `signal`, `roundabout`, `toll_barrier`, `toll_gantry` |
| `signal_mode` | `fixed`, `actuated`, `adaptive` |
| `green_s`, `offset_s` | green of every stage (5 to 120 s) and the cycle offset for a green wave; left out: the game's |
| `toll_cents`, `toll_service_s` | at a toll |
| `transit_priority` | `auto`, `off`, `trams`, `trams_and_buses` |
| `switch` | the size of railway switches here; left out: by the line's speed |
| `arms` | per road: `rule` (`major`, `yield`, `stop`), `turn_on_red` (`allowed`, `forbidden`), `crossing` (`auto`, `marked`, `unmarked`, `none`) |
| `stages` | the signal stages in order, each a list of movements from one road to another |
| `lanes` | lane links, as the lane connector keeps them |

A plain copy keeps the settings of every junction wholly inside it; the file is then format 3. A junction cut by the copy's edge goes back to the game's own choice.

### 7.6 `walls`

A structure along a line. Every wall has `id`, `kind` and `line` (points `[x, z]`, at most 512 and 20 km).

```json
"walls": [
  {"id": "north-quay", "kind": "quay", "line": [[0, 0], [420, 0]], "berth_depth_m": 14},
  {"id": "cut-wall", "kind": "retaining", "type": "cantilever", "line": [[0, 40], [300, 40]],
   "high_side": "left", "top": 12.5, "foot": 6.0, "datum": "origin"},
  {"id": "river-defence", "kind": "levee", "line": [[-200, 90], [600, 110]], "height_m": 4,
   "gates": [{"along": 310, "width_m": 10, "closed": false}]}
]
```

| `kind` | Fields | Limits | Game today |
| --- | --- | --- | --- |
| `retaining` | `type` (`gravity`, `cantilever`, `sheet_pile`; left out: the cheapest that stands), `high_side` (`left`, `right`), `top`, `foot`, or one per point in `tops`, `feet` | gravity 6 m, cantilever 10 m, sheet piles 8 m | yes |
| `flood_wall` | `height_m` above the highest ground under the line, or `top`; `gates` | 8 m | yes |
| `levee` | as a flood wall | 10 m | yes |
| `quay` | `berth_depth_m` below low water; `top` (left out: a metre over high water) | berth 1 to 25 m | yes |
| `breakwater` | `top`, `crest_width_m`, `type` (`rubble`, `caisson`) | | **new** |
| `enclosure` | a free-standing wall round a place (a city wall, a palace wall): `height_m`, `width_m`, `gates` with an optional `asset` for a gatehouse | | **new** |

- `top`, `foot`, `tops` and `feet` are heights by the wall's `datum`. With `datum: "ground"` only `height_m` makes sense.
- A gate is `along` (metres from the first point), `width_m` and `closed`.
- Bollards, copings, piers and tapers are not in the file: the game lays them out. A road's own retaining walls are not written either: the road brings them.

### 7.7 `water`

An object with one list per kind of works: `canals`, `locks`, `lifts`, `dams`, `basins`, `channels`. It follows the game's waterworks model. What the game cannot build yet is also listed on #1591.

**`canals`**

```json
{"id": "cut", "use": "navigation", "bank": "earth",
 "line": [[0, 0], [2400, 300], [12600, 900]],
 "width_m": 190, "depth_m": 13,
 "levels": [{"to": 12600, "level": 26.0}],
 "fills_from": {"body": "lake"},
 "gates": [{"along": 400, "closed": false}],
 "stretches": [{"from": 5200, "to": 5460, "kind": "aqueduct"}]}
```

| Field | Meaning | Game today |
| --- | --- | --- |
| `use` | `navigation`, `drainage`, `irrigation`, `mill_race`, `storm` | yes |
| `bank` | `earth` or `walled` | yes |
| `line` | at most 512 points and 50 km | yes |
| `width_m`, `depth_m`, or `widths`, `depths` per point | 1 to 200 m wide, 0.3 to 15 m deep | yes |
| `levels` | `"planned"` (default): the game works out pounds and locks from the ground, as the canal tool does. Or a list of pounds, each `to` (metres along the line where it ends) and `level` | planned: yes. Given levels: **new** |
| `fills_from` | `"start"` (the water at its first point, default), `"none"` (starts dry), or `{"body": id}`: a dam's reservoir or a basin of this file | start and none: yes. A named body: **new** |
| `gates` | stop gates, at least 20 m apart | yes |
| `stretches` | parts of the line that are an `aqueduct` over a valley, road or river, or a `tunnel` through a hill; an optional `asset` for the model | **new** |

- With `"levels": "planned"` the file gives no locks: the game places them.
- With levels given, each change of level needs a lock or weir of this file there, and their rises must add up to the change. A pound is at least 150 m long, or 60 m in a flight. Otherwise the canal is refused with the reason.
- A canal is refused past a 25 m cutting or a 10 m embankment unless the landmark is exempt from `waterworks`.
- A canal longer than 50 km is written as several that meet end to end.

**`locks`**

```json
{"id": "north-flight", "kind": "lock", "canal": "approach", "along": 9800,
 "chambers": [8.7, 8.7, 8.6],
 "lanes": 2,
 "chamber_m": {"length": 320, "width": 33.5, "depth": 12.8},
 "saving_basins": 0,
 "tidal": false,
 "gate_type": "mitre",
 "asset": ""}
```

| Field | Meaning | Game today |
| --- | --- | --- |
| `kind` | `lock` (boats pass) or `weir` (a drop on a canal that is not navigable) | yes |
| `canal`, `along` | the canal it stands on and where | yes (by hand, at a point) |
| `chambers` | the rise of each chamber, lowest first. One number is a single lock; several are a staircase | 12 m a chamber, 5 chambers |
| `lanes` | sets of chambers side by side | 1. More: **new** |
| `chamber_m` | length, width and depth. Left out: from the canal (its width less a metre each side, six times as long) | at most 25 by 190 m. Larger: **new** |
| `saving_basins` | basins beside each chamber that keep part of the water | **new** |
| `tidal` | a sea lock: its rise follows the tide, and `chambers` gives the largest | **new**: the map has a tide and quays read it, but play-time water and locks do not follow it yet |
| `gate_type` | `mitre`, `rolling`, `sector`, `guillotine`: how it is drawn | mitre |
| `asset` | a model for the control house and gates in place of the game's own | **new** |

- Two locks closer than 60 m are a staircase and must be written as one lock with several chambers.
- A flight is several locks with short pounds between them: write each lock and each pound.

**`lifts`**

```json
{"id": "lift", "kind": "vertical", "canal": "upper", "along": 0, "rise_m": 73,
 "caissons": 2, "caisson_m": {"length": 112, "width": 12, "depth": 3.4}}
```

`kind` is `vertical`, `rotating`, `inclined_plane` or `water_slope`. All **new**.

**`dams`**

```json
{"id": "main-dam", "type": "embankment", "line": [[-1100, 0], [1200, 40]],
 "crest": 32.0, "full_level": 26.5,
 "spillway": {"return_years": 1000, "gated": true},
 "asset": ""}
```

| Field | Meaning | Game today |
| --- | --- | --- |
| `type` | `embankment`, `gravity`, `arch`, `weir`; left out: what the ground suits | yes |
| `line`, `crest` | the wall across the valley and its crest | yes |
| `full_level` | left out: a little below the crest, as the dam tool sets it | set by the game. Given: **new** |
| `spillway` | `return_years` (the design flood), `gated`, `gate_mode` | yes |
| `asset` | a landmark model that stands for the generic dam | planned in #400 |

The reservoir is not written: the game works it out from the ground and the crest.

**`basins`**: still water in a dug or walled hollow.

```json
{"id": "moat", "kind": "moat", "outline": [[-480, -400], [480, -400], [480, 400], [-480, 400]],
 "inner": [[-430, -350], [430, -350], [430, 350], [-430, 350]],
 "level": 43.5, "depth_m": 3, "bank": "walled", "fills_from": "rain"}
```

| `kind` | What | Extra fields |
| --- | --- | --- |
| `pond` | an ornamental or storm pond | |
| `moat` | a ring of water: `inner` is the island it leaves | |
| `dock` | a harbour basin, open to the water or behind a gate | `gate` |
| `dry_dock` | a dock that is pumped dry | `gate`, `ship_m` (length, width, draught) |
| `saving` | a lock's water-saving basin written out by hand | `lock` |

- Common fields: `outline`, `level`, `depth_m` (or `bed`), `bank`, `fills_from` (`"rain"`, `"none"`, `{"body": id}` or `{"canal": id}`), `gate` (`at`, `width_m`, `closed`).
- All **new** as things a player or a file can build: the game has the basin as a body of water, made only by a flooded open pit.

**`channels`**: a way for boats through open water, dredged where the bed is too high.

```json
{"id": "sea-approach", "line": [[0, 0], [0, -11000]], "width_m": 225, "depth_m": 15,
 "speed_kmh": 15, "one_way": false}
```

- The lane is today's fairway lane, which facilities add for themselves. Written in a file, and dredged along its length: **new** (the game dredges only 24 m out from a quay).
- Streams pass under roads in culverts by themselves. Water pipes, storm drains and pumps stay in `lines` and `facilities`.

**Order and owner**

- Put down in this order: ground patches, dams, basins, canals, locks and lifts, walls, channels, then roads and tracks (which grade the ground themselves), then units, parts and props.
- Each is priced as its own tool prices it, and owned by whoever the ruleset gives that kind of work.

### 7.8 `underground`

Tunnels are roads and tracks, as in format 1: points with their heights and the tunnel mode. Format 3 adds a `tunnel` object to a road, and a section for what is not a road.

```json
"roads": [
  {"id": "running-north", "points": [ … ], "vertical": "Tunnel", "preset": "core.rail-high-speed",
   "tunnel": {"method": "tunnel_boring", "bores": "single"}}
],
"underground": {
  "caverns": [
    {"id": "crossover", "kind": "crossover", "x": 0, "y": -45, "z": 0, "yaw": 118,
     "length_m": 160, "width_m": 18, "height_m": 10, "method": "drill_and_blast",
     "roads": ["running-north", "running-south"]}
  ],
  "passages": [
    {"kind": "cross_passage", "between": ["running-north", "service", "running-south"], "every_m": 375}
  ],
  "shafts": [
    {"id": "coast-shaft", "x": 0, "z": 0, "diameter_m": 55, "depth_m": 65, "use": "ventilation"}
  ]
}
```

| Element | Fields | Game today |
| --- | --- | --- |
| `tunnel` on a road | `method` (`cut_and_cover`, `tunnel_boring`, `drill_and_blast`, `immersed_tube`), `bores` (`auto`, `single`, `twin`) | yes |
| `caverns` | `kind` (`crossover`, `station`, `hall`), place, size, `method`, the `roads` that pass through | the game mines a chamber round every junction of bored or blasted tunnels by itself (#1153). Sizes given by the file, and halls with no junction: **new** |
| `passages` | `cross_passage` or `relief_duct` between named bores, every so many metres | placed by the safety rules. Given by the file: **new** |
| `shafts` | place, diameter, depth, `use` (`ventilation`, `access`, `pumping`) | placed by the safety rules. Given by the file: **new** |

- Left out, the safety works come from the ruleset as today (exits, fans, shafts, a service bore under water). A file writes them only where the real work differs.
- A service tunnel is a road of its own with a service preset.
- A long bore is written as many track pieces, since a signal block is one piece: about every 400 m for a busy tunnel.
- Underground stations stay in `parts`, with a negative `level`.

### 7.9 `areas`, and the reserved sections

**`areas`**: ground with a surface and what grows on it. **New**: the game has no surface drawn over an area today. It is to be a player tool as well (#701), and blueprints carry the same thing.

```json
"areas": [
  {"id": "court", "kind": "paved", "outline": [[-90, -60], [90, -60], [90, 60], [-90, 60]],
   "surface": "stone-slabs"},
  {"id": "garden", "kind": "garden", "outline": [[-60, 200], [60, 200], [60, 290], [-60, 290]],
   "surface": "gravel",
   "trees": {"assets": ["core.europe-city/cypress"], "per_ha": 120, "seed": 7}}
]
```

- `kind`: `paved`, `garden`, `lawn`, `gravel`, `sand`, `woods`, `field`.
- `trees` scatters the named assets by a seed, so the file stays small. Scattered trees count against the props limit. Single trees and hedges that matter are written as `props`.

**Reserved sections.** Named now so that files and games agree on them; each is specified with its own work. A game that does not know one ignores it, unless the file lists it in `requires`.

| Section | Holds | Specified with |
| --- | --- | --- |
| `zones` | zoned land and the buildings that grew on it | #1353 |
| `transit` | transit lines and their stops | #1354, #1523 |
| `airport` | one airport: its parts and settings | #1405, with the airport trial |
| `cargo` | track roles, loading places, stores, gates and terminal settings | #1363, after its phase 1 merges |

What is known of `airport` (from the airports work):

- Part kinds by name (the game's `AirportPartKind`), never by number. Per part: kind, points, width, heading, letter, stand kind, bridges, flags, footprint, value, count, asset. Links between parts (a navaid to its runway) are ids.
- Per airport: type id, main runway, side, and yard settings.
- A recipe (today `airport-presets.toml`) becomes a blueprint with `params` and a script that calls the game's layout as a library. The call takes a surveyed runway from the game, not only parameters. Mods' recipe catalogues in TOML keep loading, read as such blueprints.
- **New**: the layout must name its pieces (`runway`, `stand-contact-3`). Part ids are plain numbers in adding order today, and flights number stands by them.

What is known of `cargo`: places are given by the file's track id and metres along the whole track, or by two end points, because a blueprint track can become several segments.

## 8. Placed blueprints

### 8.1 What is remembered

A blueprint is remembered where it is put down when it uses any format 3 feature or has a `landmark` or `preset` block. A plain copy is not: its pieces are loose, as today.

The record (save section `blueprints.placed`) holds: the blueprint's id and package version, pose, parameter values, year stage, keeper (kind and id) and granters, and its pieces by `id`.

- **One card, one name, one removal.**
- Every entity made from a blueprint carries a mark: the placed blueprint's number and the piece's id. Both halves inherit it when a road is cut in two. (**New**: roads have no lasting id today.)
- An **edit by hand** is a change of the piece's own geometry, cross-section or kind by its own tool, or its removal. A join or crossing made by another road is not an edit. An edited piece is no longer the script's.
- Units stay whole. Roads, tracks, platforms and parts may be edited.
- A landmark in **one piece** (one unit and its ground, #1656) is remembered too, but its asset is the whole: the tools that move, remove or replace placed assets take it as any other, and its card has no row about pieces.
- When the package is missing, the pieces stay, the card says so, and actions on the whole are closed except removal.
- No save stores blueprint text today (checked by the platforms work), so no save needs converting to format 3.
- Old saves: a landmark's separate pieces are grouped into the blueprint at load when every piece stands at its place.

### 8.2 Putting down

- **All or nothing.** The whole is checked and priced once before anything is built. If a piece is refused (no money, no permission, something in the way, a missing asset or include), nothing is built and the reason is given. Plain copies keep skipping refused pieces, as today.
- A piece that needs a vote makes the whole blueprint one proposal.
- Acting on a whole blueprint is a **new** permission that each ruleset gives to an office.
- **A real landmark is proposed, not put down** (decided 24 Dec 2026). The props dock has one entry for it, and none for the assets that are its units, from the date it was built and on a map that holds its place. Picking it shows the whole where it stands in reality; nothing follows the pointer and nothing turns. A click on the map spends nothing: it opens the landmark's card, with its picture, its price and a build button, and only that button proposes it there, for its `build_price_eur` (decided 25 Dec 2026). A new game on a real map places the landmarks built by its date, and nothing is taken from the budget for them.
- **The owner of what it carries builds it and pays it** (decided 25 Dec 2026; `PlaceBlueprintCommand.OwnerOf`). The owner is that of the greatest length of its units' decks, by the rules of roads and railways (`RoadCosts.OwnerOf`). A landmark that carries nothing, or the city's streets, is the city's: the city proposes it and pays it. A bridge on a state motorway or a state railway is the state's: proposing it needs the state's permission (`state.roads`, or `state.rail` for a rail bridge), and the state pays. A mayor does not propose such a landmark but asks the state for it, from the same card, offering a share of the price (`LobbyForLandmarkCommand`). The request is a national project (`PoliticsWorld.IsNationalProject`): the state weighs it by its politics, and its share comes out of neither the town's yearly money nor the transport programme, so the size of a great bridge never keeps it from being granted. Granted, the state builds the whole at its real place (`StateLandmarkCommand`, payload `state.landmark`) and the city pays the share it offered.
- **Built over the one it stands in for, it is an upgrade** (decided 25 Dec 2026, #1677). When a landmark takes the place of one that already stands in the city (its date came in play, or its package was added to an older save), its tile and card propose it as any landmark: its owner builds it, the state being asked for one of its own, with the same ways to fund it. The price is its `upgrade_price_eur`, or its build price when the file gives none. Built, the standing landmark's units go with their decks and the new one's stand, in one step (`PlaceBlueprintCommand.Upgraded`); what was built up to the old decks' ends stays and joins the new decks. It is refused whole, and the old one stays, when the old one cannot go: a platform or a loading place the player drew beside its track, or, for the city's own, a line of the state's buried under its decks. Nothing is replaced by itself when the date comes. A new game dated on or after the date simply has the new one, free.
- **Nothing below ground may be in its way** (decided 25 and 28 Dec 2026, #1688). When what one of its units keeps below ground would cut into a tunnel, a station, a car park, a mall or a gallery, the whole is refused, at no cost, and the refusal names the thing and shows the place, so the player can move it and build the landmark. This holds in god mode and in the scenario editor, and a new game leaves such a landmark out and says so. Pipes and cables are moved at a price, shown as part of its price. An upgrade answers only for the rooms the standing landmark does not have ([UNDERGROUND.md](UNDERGROUND.md)).
- **Short of money, it is never simply refused.** The player is offered ways to fund it: a loan, the support of the central government, or a partnership with a private company that pays for the building and shares the income from visitors' tickets for a term. The player must always be able to get a landmark built without the money in hand. Built so far: the loan, through the game's ways out of a refusal for money (#882).

### 8.3 Building time

- Put down by hand, each piece takes the time its own tool gives (a bored tunnel its set-up and boring, a dam its stages). The card shows the whole as under construction, and parameters cannot change until it is finished.
- A new game on a real map places everything finished. A dam stands full, as imported dams do.

### 8.4 Changing a parameter

The script runs again and the new pieces are compared with the standing ones by `id`:

| Piece | What happens |
| --- | --- |
| Same `id`, same data | untouched |
| Same `id`, changed | moved or rebuilt |
| `id` no longer returned | removed |
| New `id` | built |
| Edited by hand since | left as the player made it, and said |

- The change is agreed and priced as one. If a new piece needs the place of one edited by hand, or anything is refused, nothing changes and the reason is given.
- **Today's rules, with a preview.** The new layout follows the rules of the day, which may differ from those it was built under. The card shows every part that would move, be added or go, with the price, before the keeper agrees.
- **In use, through works.** New parts are built with their building times. Parts that must move are rebuilt in stages and closed only when free, as airport works do today.
- A standing part keeps the id the game gave it, and a removed part's id is never used again.
- When the change rebuilds a piece that belongs to another owner, the keeper pays and that owner must agree; refused, the whole change does not happen.

### 8.5 A new version of the package

Nothing that stands changes by itself. The card offers its keeper "update to the new version", reconciled by `id` as a parameter change is. Corrections to shipped landmarks reach old saves this way.

### 8.6 Dated pieces

- A blueprint is put down as it was in the current year. Pieces with a later `since` are left out.
- **A real landmark that changed over time is one blueprint a stage** (#1667), each with its own model or pieces and its own date. The 25 de Abril bridge is `ponte-25-de-abril-1966`, without its railway, `ponte-25-de-abril-1999`, with it, and `ponte-25-de-abril`, with the viewpoint of 2017 in its pillar 7. Each stage names **every** stage before it under `stands_in_for`, in order, and gives its `upgrade_price_eur`. The rules of section 4.1 do the rest: a new game has the stage of its date, and from a later stage's date the props dock offers that one, built over the one that stands for its upgrade price. Stages may share pieces.
- A stage another follows has no `until`: the later one takes its place from its own date. `until` is for a stage that was destroyed with nothing after it for a time: the Avala tower fell in 1999 and was built again in 2010. A new game of 2005 has no tower. In a city that has the first one still standing, the second is built over it from 2010.
- What a fire or a war left has `loss` (section 4.1): it stands in new games of its time and is offered to nobody.
- The name of today's stage is the landmark's own (`ponte-25-de-abril`), so that saved games keep it; an earlier one's ends in its year or in what it was.
- The shipped ones are written by `Tools/assets/landmark_blueprints.py` from `STAGES` in the generators, and the works of several buildings (the Acropolis, the Registan) from `SITES`.
- The year stage is part of the placed record: the record holds the stage's own key.
- Dated pieces inside one blueprint (`since` on a piece) are not built yet.

### 8.7 Moving and copying

- A placed blueprint may be moved as a whole, for a price. A real landmark is never moved (decided 24 Dec 2026, in place of "only if the assembly agrees").
- The copy tool on a placed blueprint makes a new one of the same, with its parameter values; pieces edited by hand go along as loose pieces. Real landmarks stay out of copies.

### 8.8 Undo, removal and money

- **Undo** within the minute takes back everything, the earlier ground included, which is kept for that minute. (**New**: terraforming, dams, canals, walls and tunnels have no undo today.) Not built for the ground yet: undo leaves it as the blueprint made it (#1657).
- **Removal** later leaves the ground and filled reservoirs as they are, and fills canals in at a price.
- **Refunds** follow every tool's rule: only what was paid for a piece, and only within the undo minute. Later a removed piece costs its demolition. Nothing comes back for pieces a new real-map game placed free, or the editor.
- **A real landmark is not undone.** Built, it goes only as a landmark goes: removed for a price when public opinion agrees (section 9, #1662). A plain blueprint is put down as often as wanted, moved for a price, damaged and removed as its pieces are.
- **Upkeep** is the sum of the units' and pieces' own. **Damage** is per unit: a fire, flood or earthquake damages the unit it hits, and the landmark stays open with that unit closed or under repair.

## 9. Who may change a placed blueprint

- **The keeper** is one actor: a municipality, a region, the state or a company. It is stored as a kind and an id (a game can have several played towns). The file may name the kind with `"keeper"`; otherwise it is whoever put the blueprint down.
- For a blueprint that a new game places on a real map: the file's keeper, else the lowest level of government whose territory holds all of it.
- **Across borders: one keeper, several granters.** A work that crosses towns or states has one keeper, and the placing may list several granters (two states for a tunnel between them). It is never split at a border.
- **The keeper alone decides what concerns the whole**: changing a parameter, taking a later stage or a new version, moving it, removing it. In co-op that is the player in the office the ruleset gives the permission to.
- **A single piece** edited by hand follows that piece's own office and owner, as today: the state's railway by the state, the municipality's street by public works, a conceded work by its concessionaire.
- **Units** stay whole for everyone.
- **Included blueprints** may have keepers of their own. The outer keeper still decides what concerns the whole.
- **Changing the keeper** is a concession, by the rules of utility and airport concessions. A keeping company that goes bust gives it back to the first granter, else the municipality. Changing the keeper never changes who owns the lines and trains that use it.
- **A company nobody plays**: the town's offices act for it, as for everything a company owns.
- **Where the game already records who runs a thing** (an airport's city or concession), that record is the keeper: one stored fact.
- **A real landmark** that a new game placed on its real map is heritage. Changing its units, moving it or removing it is a proposal that the assembly of the town it stands in decides, as pulling down a listed building is today. Its ordinary pieces follow the rules above.
- **God mode and the scenario editor** may change anything.
- **The file** is another matter: only its package changes a blueprint file. A player may save what stands as a blueprint of their own.

**New** on the governance side: a company holding a placed thing (ownership is by fixed keys today), a saved granter, and a company as an approver.

### 9.1 A concession in the file

A blueprint may say that its keeper does not run it: a company does, for a term (#1680). The keeper stays the owner. First case: the Third Tagus Crossing, the state's, its revenue and maintenance a private company's for 50 years.

```json
"keeper": "state",
"concession": {
  "years": 50,
  "revenue": ["tolls", "track_charges"],
  "upkeep": true,
  "build_share": 0.5
}
```

- **`years`**: the term, 1 to 99, counted from the day the blueprint is built. In a new game that places it already built, from its `since`; a term that has run out by the game's start leaves it with its keeper.
- **`revenue`**: what the company takes while the term runs, one or more of `tolls` (a toll from every vehicle on the road decks of its units), `track_charges` (a charge from every train on their rail decks) and `tickets` (the visitors' tickets of its `attraction`). What is not listed stays with whoever has it today.
- **`upkeep`**: the company pays the upkeep of the whole and its repairs after damage. Left out: true. With `false` the keeper goes on paying them.
- **`build_share`**: the part of `build_price_eur` the company pays when the blueprint is built, 0 to 1. Left out: 0, the keeper pays it all. The keeper pays the rest, by the rules of section 8.2. An upgrade or a later stage built during the term is shared the same way.
- **The company is chosen by bids**, as utility and facility concessions are: when the keeper approves the building, companies bid and the keeper takes one. The file names no company. With no bid the keeper builds and runs it.
- **The end.** When the term runs out, the running and the revenue go back to the keeper. A company that goes bust gives it back at once (section 9). Removing the blueprint or buying the concession out early compensates the company for the years left, as ending a utility concession early does.
- **Who decides.** The keeper alone still decides what concerns the whole. The company sets what it charges within what the keeper's contract allows.
- **Not a required feature.** `concession` is not listed in `requires`: a game that does not know it builds the blueprint with its keeper paying and running everything.

Not built yet: this section is the file's side. The contract in the game is #1680.

## 10. Who may ship what

| | Clipboard text | The player's own package | Any other package |
| --- | --- | --- | --- |
| Plain pieces | yes | yes | yes |
| Script, includes, ground files, large limits | no | yes | yes |
| `landmark` | no | yes | yes |
| Exemption from limits | never | never | yes, as listed in `exempt` |
| Claims on a real map | no | yes | yes, each with a switch for the player |

## 11. Checking

- A JSON Schema (`docs/schema/blueprint-3.schema.json`) for editors, and a `blueprint check` console command.
- CI checks every shipped blueprint, and runs every shipped script with its default, lowest and highest parameters: the result must stay within the limits and give every piece a unique `id`.
- The deck ends of neighbouring units meet within 10 cm. (Most asset generators use 111,195 m per degree and the game 111,320; pieces placed by latitude and longitude stand up to 2.6 m apart in six shipped bridges: #1594.)
- The ground is level under each unit's footprint, unless the unit has `own_base`. For a `level` patch: no unit stands partly on its flat and partly off it.
- Given canal levels add up, and pounds are long enough.

## 12. Limits

A blueprint is content someone else wrote. Starting values (t):

| | Clipboard text | File in a package (the player's own included) |
| --- | --- | --- |
| JSON size | 4 MB | 4 MB |
| Reach from the origin | 2 km | 50 km |
| Heights | within 1 km | -500 to 6,050 m by `sea`, else within 1 km |
| Props, scattered trees included | 2,000 | 20,000 |
| Roads, lines, facilities, services | 200 | 5,000 |
| Platforms / parts / units | 64 / 512 / 0 | 256 / 2,048 / 256 |
| Junctions | 200 | 512 |
| Walls / areas | 0 | 256 / 256 |
| Canals / locks / lifts / dams / basins / channels | 0 | 64 / 64 / 8 / 8 / 64 / 32 |
| Caverns / passages / shafts | 0 | 16 / 64 / 64 |
| Connectors / `replaces_osm` / `stands_in_for` | 0 | 64 / 256 / 64 |
| Points in an outline or line | 512 | 512 |
| Claim area | none | 4 km² |
| Ground samples, one patch / all | 4,096 / 4,096 | 4,194,304 / 16,777,216 (4,096 in the JSON itself) |
| Ground patches / width of one | 64 / 4 km | 64 / 4 km |
| Includes / depth | 0 | 64 / 8, counted over the whole expansion |
| Parameters / script | 0 / none | 32 / 256 KB |

The copy tool's own limits (1 km a side, 200 pieces, 2,000 props) are the tool's and do not change here.

## 13. Multiplayer

- Package files are the same on every machine (the content hash covers them), so a blueprint is named, not sent.
- A layout is the same everywhere: it reads only shared state, in a fresh sandbox, with one allowance (section 7.4).
- The placed record, the keeper and the marks are simulation state and are part of the save and the hash.

## 14. The case studies in this format

| Case | Written as |
| --- | --- |
| Player's copy | format 1 sections; `junctions` when any were set, which makes it format 3 |
| Generic station preset | `preset`, `platforms`, `parts`; `params` and `script` for platform length and options |
| Landmark station (Rossio, Gare do Oriente, Santa Apolónia) | `landmark` with `location`, `real_map.networks: "fit"` with fallback track, `platforms`, `parts` with station units |
| Compact landmark in units (Palace of Westminster) | `landmark`, `units` |
| Long bridge (Vasco da Gama) | `landmark`, `datum: "sea"`, `units` with `at`, `roads` for the approaches, `real_map` with `own` and `clip` |
| Road over rail, built in stages (25 de Abril) | as above, with the railway's pieces `"since": "1999"` |
| Bridge, tunnel and island (Øresund) | `units`, `roads` below ground, `ground` with `reclaim` for the island |
| Ground is the work (Machu Picchu) | `landmark` with `location`, `ground` of mode `shape`, `units` for walls and buildings, `roads` for paths |
| Airport | `params`, `script`, `airport` |
| Cargo terminal, yard, depot | `roads` (track), `cargo`, `params` and `script` for train length |
| Hub of several modes | `include` of a station preset, bus bays, a tram stop |
| District | format 1 sections, `zones`, `transit` |
| Panama Canal | One blueprint with `landmark` and `datum: "sea"`. It includes a blueprint for each set of locks (a short canal with given levels, one lock with `chambers`, `lanes: 2`, a large `chamber_m`, a connector at each end), and is exempt from `waterworks`. Its own `water`: `dams`, `canals` for the cut, `channels` across the lake and out to sea. On its real map all of that adopts the water already there. Bridges are `units`; the railway is `roads`. |
| Channel Tunnel | One blueprint that includes two terminal blueprints, the tunnel blueprint and two crossover blueprints. Terminals: a car-shuttle terminal in `transport`, `roads` for track loops and motorway links, `platforms`. Tunnel: three `roads` with `tunnel` (two running bores cut into blocks, one service tunnel), `underground.passages`. Each crossover: turnouts between the bores, a `caverns` entry for its size, and connectors to the bores. One keeper, two granters. |
| Forbidden City | One blueprint with `landmark`. Halls, gates and towers are `units`; the palace wall is `walls` of kind `enclosure`; the moat and the inner river are `water.basins`; sunken courts and terraces are `ground`; courts and gardens are `areas`; trees, lamps and bronze vessels are `props`. |
| Port of Amsterdam | One blueprint that includes a blueprint for each terminal, each dry dock and the sea lock. A terminal: `walls` (quay), cranes and tank farms as `units`, `cargo`, `roads`. A dry dock: `water.basins` of kind `dry_dock`. The sea lock: `water.locks` with `tidal`. |
| Lisbon, 78 km (#1592) | Not one blueprint: the map is imported, and blueprints with a `claim` stand in where the import does badly. Interchanges: hand-made for the hard, famous places (Alcântara first) and parametric types the import fits with the script's `fit`. The two bridges and the landmark stations as above. |

Landmarks beyond Europe that would use these (from the work on #1586): approach roads for Hell Gate, Lions Gate, Penang and Tsing Ma; ground for Brimstone Hill, Sidi M'Cid and Borobudur; water for Angkor Wat; walls, courts and gardens for the Temple of Heaven, Fasil Ghebbi and the Registan; tracks and platforms for Tokyo Station and Dunedin.

## 15. What the game must gain

Beyond reading and writing the format:

| Area | New |
| --- | --- |
| Placing | a unit's height; the mark on every entity made from a blueprint; all-or-nothing placing with one price; undo for ground, water and tunnels |
| Scripts | layout queries in the plugin interface; a layout reader with the format's limits; the airport layout as a library with named parts |
| Real maps | claims and connectors in the import; adoption of the map's water; the list with switches on the real-place tab |
| Governance | a keeper per placed thing, for companies too; granters; a company as approver; the permission for acting on a whole; a concession over a placed blueprint (#1680): bids, the term, tolls and track charges paid to a company, its upkeep, its share of the building, the end of the term |
| Water (#1591) | given canal levels, named sources, aqueducts and canal tunnels, lock lanes and large chambers, saving basins, tidal locks, lifts, basins as built things, dredged channels, breakwaters, enclosure walls |
| Underground | caverns with given sizes, passages and shafts given by a file |
| Surfaces (#701) | areas drawn by the player and carried by blueprints |

## 16. Trials and order of work

Old content is not converted at once. Eight trials come first, and the rest follows what they teach.

1. **A long bridge**: the Vasco da Gama as one blueprint. First. Done (#1623, closed 24 Dec 2026): the bridge ships as `core.landmarks-portugal/blueprints/ponte-vasco-da-gama.json`, a new game on a real map places it as one, it is remembered (`blueprints.placed`), removed as one, and old saves' pieces are grouped. Built of this document so far: `units` by `x`/`z` or `at`, `datum` and `real_map.off_map` read and written, the stand-in rule, the deck-end check, the placed record with its units. Since then (#1665): one entry in the props dock for the whole and none for its units; proposing it at its real place for the build price its file holds, with a loan offered when the city is short; the dates and prices of section 4.1. Not yet: a unit's own `y`, the keeper and section 9, the state's support and the private partner of section 8.2, building time, stages, the removal by vote (#1662), a new game's landmarks that can still be undone (#1661), damage and repair by unit (#1663), `attraction` of the whole (#1664; the unit that draws most stands for it), the marks on roads, the real-place tab's switches. Ground (#1656) is built for a package's file at its real place and, for a landmark in one piece, where it is put down or moved by hand in the scenario editor or god mode; not yet in pasted text, and undo leaves the ground as the landmark made it (#1657).
2. A landmark station.
3. An airport recipe. After PR #1582 is on main, agreed with the airports work before it starts.
4. A flight of locks.
5. A crossover cavern.
6. A walled court with a moat.
7. A dry dock with a quay terminal. The `cargo` section is not fixed before cargo phase 1 (#1363) merges.
8. The Alcântara interchange (#1115, #1592).

**Order with the station work.** The platforms work makes the station part of format 3 on its own branch before it merges (PR #1593): the format number, ids beside indices, the `landmark` block (exempt from `platforms` only when a package ships the file; its other keys read and written back unchanged), and `requires`, where its reader knows `landmark` and refuses any other name. The rest of format 3 is built afterwards on main.

The Channel Tunnel scenario of the roles work is a saved city and does not wait for any of this.

## 17. Decisions

All by Tiago, 23 December 2026, on #1590, unless the row says otherwise.

| # | Decision |
| --- | --- |
| 1 | Fully parametric; airport recipes move into the standard |
| 2 | Free nesting of includes, to a depth limit |
| 3 | Side files beside the JSON; small ground inline |
| 4 | A landmark with ground stands at its real place only (narrowed by 49 to ground of mode `shape`) |
| 5 | Layout rules are a Lua script in the game's sandbox |
| 6 | Dated pieces; a later stage is offered on the card |
| 7 | Trials first |
| 8 | Any package may ship landmark blueprints; the player's own never get the exemption |
| 9 | The script runs again on each parameter change and reconciles with hand edits |
| 10 | The script may read the whole plugin interface |
| 11 | Scripted blueprints come from packages, never clipboard text |
| 12 | Interchanges: hand-made for the hard places and parametric types |
| 13 | Four more trials: lock flight, crossover cavern, walled court with moat, dry dock with quay terminal |
| 14 | A keeper for the whole, each piece's own office for single pieces |
| 15 | Real landmarks are changed or removed through politics |
| 16 | The no-throat rule holds only for generic station presets |
| 17 | The script runs on every machine, inside the command |
| 18 | The platforms work writes format 3 before it merges; format 2 never ships |
| 19 | The airport layout is the game's code as a Lua library |
| 20 | Included blueprints may have their own keepers |
| 21 | The keeper changes by concession, with a fallback |
| 22 | The keeper pays for rebuilding another owner's piece, and that owner must agree |
| 23 | Moving is allowed, for a price; a landmark only if the assembly agrees |
| 24 | A landmark before its year is absent, then offered |
| 25 | A failed join on a real map falls back to the import |
| 26 | An interchange type's parameters are fitted by the blueprint's own script |
| 27 | Old saves' separate bridge pieces are grouped at load |
| 28 | The copy tool makes a new placed blueprint of the same |
| 29 | Drawn areas are a player tool too (#701) |
| 30 | The first trial is the long bridge |
| 31 | All or nothing at placing; one proposal when a vote is needed |
| 32 | Each piece takes its own tool's building time |
| 33 | A parameter change in use goes through works |
| 34 | Undo within the minute takes back everything; removal later leaves the ground |
| 35 | On a real map a blueprint adopts the map's water |
| 36 | A landmark station carries its own track for when the city is not imported |
| 37 | The real-place tab lists located blueprints with switches; claims have a size limit |
| 38 | Mirrored as a whole on the other driving side; never a landmark on its real map |
| 39 | One keeper, several granters; a new permission for acting on the whole |
| 40 | `exempt` is a list of named sets of limits |
| 41 | A new package version is offered on the card |
| 42 | Visitor data sits on the blueprint |
| 43 | This specification lives in the repository's docs |
| 44 | A parameter change follows today's rules, with a preview of what moves |
| 45 | Refunds as every tool today |
| 46 | Layout scripts get new queries in the plugin interface |
| 47 | Upkeep and damage are per unit |
| 48 | A plain copy keeps the settings of its junctions |
| 49 | Every landmark gets a blueprint with its ground: a flat pad (`level`), which stands on any map, for most; `shape` for those built on a rock or a hill, which alone are tied to their real place (24 December 2026, #1656) |
| 50 | A real landmark is never put down by hand: it is proposed and built at its real place, one unit or many; this takes the place of decision 49's "alone": every real landmark is tied to its place, whatever its ground |
| 51 | A real landmark is never moved; it can be damaged, and is removed by vote |
| 52 | A new game has the landmarks built by its date, free; before that date a landmark is absent from the map and the dock |
| 53 | Every landmark blueprint holds its build price, the date it was built and its rebuild price; one that was destroyed, that date too |
| 54 | A proposed landmark is paid for; short of money it is never simply refused: a loan, the state's support, or a private partner paid from visitors' tickets for a term |
| 55 | A landmark that changed over time has a model and a date for each stage; a stage with a price is proposed and funded as the first build |
| 56 | A plain blueprint is put down by hand as often as wanted, moved for a price, damaged and removed |
| 57 | The props dock shows one entry for a real landmark and none for its units |
| 58 | The owner of what a landmark carries builds it and pays it: the state for a bridge on its motorway or railway, the city for its own and for one that carries nothing |
| 59 | A landmark of the state's is asked of the state as a national project: weighed by its politics, paid outside the town's yearly money, the city paying the share it offers |
| 60 | A proposed landmark is not undone; a click opens its card, and only the card's build button spends the money |
| 61 | A landmark stands in for another only while its own dates say it stands: a package's version dated 2030 takes the shipped one's place from 2030, in new games, in the dock and in what is proposed |
| 62 | Where the one it stands in for already stands, it is proposed as an upgrade and built over it in place by its owner; nothing is replaced by itself when the date comes |
| 63 | The upgrade costs the file's own `upgrade_price_eur`; without it, the whole build price |
| 64 | A blueprint's keeper may hand its running to a company for a term: the file's `concession`, with the term in years. The keeper stays the owner (25 Dec 2026, #1680) |
| 65 | The company takes the revenue the file lists: road tolls, track charges, visitors' tickets. It pays the upkeep and the repairs |
| 66 | Building may be shared: the company pays the file's `build_share` of the build price, the keeper the rest |
| 67 | The company is chosen by bids and the keeper picks; the file names none |
| 68 | The concession is recorded in the standard and in the files first; the game's contract is built after #1674 |
| 70 | A landmark that changed over time is one blueprint a stage; each names all the stages before it under `stands_in_for` and gives its upgrade price (#1667) |
| 71 | The state a fire or a war left (`loss`) stands in new games of its time and is offered to nobody |
| 72 | One that still stands in a city past the date it was destroyed is built over by the next stage from that one's date |

## 18. Open points

- The exact fields of `stages` and `lanes` in `junctions`, with the motorway work (#1238).
- The `cargo` section, after cargo phase 1 (#1363); the `airport` section's final shape, with the airport trial.
- The contents of each `exempt` set.
- Every limit marked (t), and the save size of large ground patches.
- Airports placed before this format do not record their recipe, so they get no parameter card.
- A landmark standing in play when the date it was destroyed comes: whether it goes by itself, and how.
