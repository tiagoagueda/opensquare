# Asset editor and community assets

For the Chinese production high-speed rolling-stock collection, its roster,
sources and regeneration commands, see [Chinese high-speed trains](CHINA_HIGH_SPEED.md).

The asset editor is the separate, lightweight tool for making community
assets (roadmap decision: "The asset editor is a separate, lightweight tool,
not part of the game"). It imports a glTF model, checks it is true to scale,
describes it for the game, previews it, and packs it as a `.osmod` package
(see [MODDING.md](MODDING.md)).

## Where it lives, and why

**Same Unity project, own scene, own player build.**

| Piece | Where |
| --- | --- |
| Rules shared with the game | `Assets/OpenSquare/Core/Assets` (asset schema, glTF measuring, checks, package folders) and `Core/Modding` (`ModManifestDraft`, `TomlWriter`) |
| The editor program | `Assets/OpenSquare/AssetEditor` (own assembly, `OpenSquare.AssetEditor`) |
| Its scene | `Assets/Scenes/AssetEditor.unity`, not in the game's build list |
| Its builds | `OpenSquare.Editor.AssetEditorBuild.BuildWindows64`, `BuildLinux64`, `BuildMacOS` → `Build/AssetEditorWindows64/`, `Build/AssetEditorLinux64/`, `Build/AssetEditorOSX/` (see [Builds](#builds)) |

Why not a second Unity project: the editor must read and write exactly what
the game reads. In the same project it compiles against the game's own
`Core` code (manifest, version ranges, asset schema, checks), so the two can
never disagree, and one test run covers both. A second project would need
that code moved into a package first, and a second Unity import on every
machine.

What makes it light: its build contains only its own scene, starts no ECS
world (`UNITY_DISABLE_AUTOMATIC_SYSTEM_BOOTSTRAP` for that build only), and
none of the city's bootstraps install themselves in its scene. It reuses the
game's UI pieces (the glyphs, the style sheets, tooltips, translations)
and adds `AssetEditor/Resources/OpenSquareAssetEditor/AssetEditor.uss` for
its layout. The build runs under the product name "OpenSquare Asset
Editor", so its settings stay apart from the game's. It puts the game's
name back and takes its glTF shaders out of Always Included Shaders when it
ends; a build killed before then leaves a note in
`Library/OpenSquare/AssetEditorBuildRestore.json`, and the next build
undoes it first (`AssetEditorBuild.RestoreProjectSettings`, issue #524).

To try it in the Unity editor, use **OpenSquare > Asset Editor > Open
Scene** and press Play.

### Builds

The asset editor builds for Windows, Linux and macOS (issue #369), from the
menu **OpenSquare > Asset Editor > Build Windows / Linux / macOS
Player**, or from the command line:

```
Tools/ci/unity.sh asset-editor linux|windows|macos [output path]     # Linux, macOS
.\Tools\ci\unity.ps1 asset-editor linux|windows|macos [output path]  # Windows

Unity -batchmode -quit -projectPath . -buildTarget Win64 -executeMethod OpenSquare.Editor.AssetEditorBuild.BuildWindows64
Unity -batchmode -quit -projectPath . -buildTarget Linux64 -executeMethod OpenSquare.Editor.AssetEditorBuild.BuildLinux64
Unity -batchmode -quit -projectPath . -buildTarget OSXUniversal -executeMethod OpenSquare.Editor.AssetEditorBuild.BuildMacOS
Unity -batchmode -quit -projectPath . -buildTarget <target> -executeMethod OpenSquare.Editor.AssetEditorBuild.BuildFromCommandLine [-buildOutput <path>]
```

| System | Player | Needs in Unity Hub |
| --- | --- | --- |
| Windows | `Build/AssetEditorWindows64/OpenSquareAssetEditor.exe` | Windows Build Support |
| Linux | `Build/AssetEditorLinux64/OpenSquareAssetEditor.x86_64` | Linux Build Support (Mono) |
| macOS | `Build/AssetEditorOSX/OpenSquareAssetEditor.app` (universal) | Mac Build Support (Mono) |

Every build gets the `Licences` folder next to the executable (next to the
`.app` on macOS), like the game's ([CI.md](CI.md), "What a player build
carries"); in batch mode a build without it exits with code 1. The
Windows-only shortcut-launch fix (issue #1) is applied to the Windows build
only. On macOS the bundle identifier follows the product name, so the
editor's `.app` is not taken for the game's. The rules for cross builds
(Mono from any OS; Burst; unsigned macOS bundles) are in CI.md,
"Cross-platform builds".

What differs at run time is in `Core/Assets/AssetEditorPlatform.cs`, tested
in plain .NET by `AssetEditorPlatformTests`:

- **Documents**: Windows uses the shell's Documents folder (also when it is
  redirected, e.g. to OneDrive), macOS `~/Documents`, Linux
  `XDG_DOCUMENTS_DIR` (from the environment or `~/.config/user-dirs.dirs`,
  so a German desktop gets `~/Dokumente`), else `~/Documents`. .NET's own
  "My Documents" is the home folder itself on Linux, which would have put
  `OpenSquare Assets` straight into `~`.
- **The file browser** climbs to `C:\` on Windows and to `/` on Linux and
  macOS (where a backslash is part of a name, not a separator). Above that
  it lists the drives on Windows; on Linux and macOS `/`, the home folder and
  the mounted disks one would look in (`/media`, `/run/media`, `/mnt`;
  `/Volumes`), not every mount point (`/proc`, `/sys`, snaps). Its home
  button opens Documents, or the home folder when there is none.
- **The game's Mods folder**, for the install button, is found next to the
  editor's own data folder on all three (`%USERPROFILE%\AppData\LocalLow`,
  `~/.config/unity3d`, `~/Library/Application Support`, then
  `OpenSquare/OpenSquare`).

CI: the active workflows build only the Windows game. The asset editor's
players are in two inert templates, to copy into `.forgejo/workflows/` once
a runner exists: `.forgejo/workflow-templates/asset-editor-native.yml`
(each player built on its own system, on host-mode runners labelled
`unity-linux` and `unity-macos`, with a 40-second start-up smoke test) and the
`asset-editor` job of `unity-gameci.yml` (all three in GameCI's Docker
images). See CI.md, "Asset editor players".

Not verified yet, for want of a Linux and a Mac with Unity: that the Linux
and macOS players build and start (the Burst cross-compilation note in CI.md
applies), and the asset editor on a real Linux and macOS desktop (text input,
the glTF preview, packing). Check those on the first runner or machine.

## Using it

1. **New package** (package-plus icon): an id such as `yourname.lisbon-houses`
   and a name. It becomes a folder in `Documents/OpenSquare Assets`.
   **Open** (folder icon) takes any package folder.
2. **Import** (file-up icon) a `.glb` or `.gltf`. A `.gltf` brings its
   `.bin` and textures along; they must sit next to it. The game reads only files inside the asset's own package or folder: a model that names a web address, another drive or a folder above its own is not loaded. Each model becomes one
   asset of the package.
3. **Check the size.** The editor measures the model and shows width, depth
   and height in metres on the model, next to a 1.75 m person and a metre
   grid. If the model was made in the wrong units (centimetres, millimetres,
   inches, feet), pick the units: the size is converted, never scaled. The game
   is 1:1.
4. **Describe it** with the pictograms on the right: building type, the zones
   it may grow in, storeys, capacity (households, jobs, visitors or places),
   basement levels, depth below ground, and the underground footprint, or
   the foundations of a structure on piers (one a line).
   - **Landmarks** (any asset that is not a vehicle): unique (not for
     buildings that grow on zoned land), its own real name, and where it
     stands in the real world. Type or paste the latitude and longitude as
     maps copy them (`38.7272065, -9.1890835`, `38.7272065 -9.1890835` or
     `38.7272065° N, 9.1890835° W`, rounded to 7 decimals); empty removes
     the `[location]`. Heading, elevation and the OpenStreetMap reference
     (`node/…`, `way/…`, `relation/…`, or a pasted openstreetmap.org link)
     open once there is a location; moving the point keeps them. Text that
     is not read puts the field back and says so.
   - **Vehicles** show the `[vehicle]` tables instead of storeys, capacity
     and underground: mode, role (or "guessed"), top speed, seats and
     standing (the passengers are their sum), wheelchair spaces, crew,
     doors, boarding time, step-free, payload, cargo volume and kind,
     loading time, units that run together; for rail, the gauges, cabs,
     electrification systems (`25kV 50Hz, 1.5kV DC`), line kind and train
     make-up; then performance, energy (a second source and powertrain for
     hybrids), emissions and costs. Making an asset a vehicle fills these
     with the typicals for its role (`VehicleSpec.Defaults`) and drops its
     zones, location and landmark table, which vehicles cannot have. While
     every figure is still the typical one, changing the mode, role, top
     speed, payload or length moves them to the new typicals; once you type
     one, they stay (the restore button takes the typicals again).
   - **Dependencies and conflicts** of the package, on the left: one row each,
     package id and version range (`^2.1`, `>=1.0, <2.0`, `*`), with a note
     under a row the game would refuse (not an id, the package itself, not
     a range). An empty row is not written.

   The rules for these edits live in `Core/Assets/AssetEditing.cs`, tested
   in `AssetEditorTests`.
5. **Look underground** (layers icon): the footprint is drawn at ground level,
   at every basement floor and at the bottom; a structure's foundations as a
   box each.
6. **Pack** (package icon): saves, checks, and writes
   `<id>-<version>.osmod` to `Documents/OpenSquare Assets/Packed`. The
   play icon then copies it into the game's content folder (`Mods` on
   disk); switch it on in the main menu's Content page. Packing also
   renders the asset in the preview, alone and from its front corner, to
   `thumbnail.png` (640×360) and names it as the package's `thumbnail`,
   the picture the Content page shows. To use your own picture instead,
   put a 16:9 PNG or JPEG of at most 640×360 in the package under any
   other name and enter it in the package's Thumbnail field; it is then
   checked and kept. Packing from the command line (`-osassetpack`) waits
   for the model to load first; without a GPU (`-nographics`) no thumbnail
   is rendered and the listing shows the category placeholder.

The checks list at the bottom updates as you type. Errors (red) block
packing; warnings (amber) are worth a look; notes (blue) are information.

## Package layout

A package folder is a package as the game reads it during development, and
the `.osmod` is that folder zipped:

```
manifest.toml
thumbnail.png                        (optional: the Content page picture)
assets/<asset id>/asset.toml
assets/<asset id>/model.glb          (or name.gltf, its .bin and textures)
assets/<asset id>/picture.png        (optional: its own picture for the menus)
```

The game reads every `assets/*/asset.toml` with
`AssetDefinition.ReadAll(package)`. An asset's full id is
`<package id>/<asset id>`.

## asset.toml

Lengths are metres, in the model's own axes: glTF has +Y up and the front
facing +Z; width runs along X and depth along Z. Values are rounded to the
centimetre.

```toml
id = "pombaline-corner"
name = "Pombaline corner building"
type = "residential"
zones = ["residential", "mixed"]
model = "model.glb"
model_units = "m"
width_m = 12.0
depth_m = 18.0
height_m = 21.5
storeys = 5

[capacity]
households = 10
jobs = 4
visitors = 0

[underground]
basement_levels = 1
depth_m = 5.0
footprint = [[-6.0, -9.0], [6.0, -9.0], [6.0, 9.0], [-6.0, 9.0]]
```

| Key | Meaning |
| --- | --- |
| `icon` | Optional: the pictogram the game's menus show for it, the name of a glyph such as `trees` or `lamp` (see "Glyphs" under "In the game"). A name no package ships a glyph for shows a package |
| `picture` | Optional: the asset's own picture for the game's menus and cards, a PNG or JPEG in its folder (the path relative to it, such as `picture.png`), square, 64 to 512 pixels a side, at most 256 KB, best on a transparent background. Without one the game renders the model (see "Pictures" under "In the game"). Not `icon`, which names a pictogram. A missing or unusable picture is a warning in the asset editor, not an error: the game renders one instead |
| `props_menu` | Optional, `true`: the props menu offers it whatever its type, for a building no service type, network or other menu puts up (the base game's railway signal box and high-street pharmacy). It also marks a prop meant only for the props menu, such as street furniture, a tree or a sign, so the asset checks count it as used (#1476). Placed so, it is scenery: it gives no service |
| `type` | `residential`, `commercial`, `office`, `industrial`, `agricultural`, `service`, `transport`, `utility`, `landmark`, `prop` (street furniture and trees) or `vehicle`. The first five grow on zoned land and need `zones` |
| `zones` | Land-use groups it fits: `residential`, `commercial`, `industrial`, `mixed`, `agricultural`, `natural`, `protected` (the ruleset groups; a test keeps them in step) |
| `placement` | Optional, for growables in zones of attached buildings (no side gap): where in a row it goes, left and right as seen from the street. `middle` (party walls both sides), `end-left`, `end-right` (the last of a row, its gable windowed on that side), `corner-left`, `corner-right` (a corner building, its second street front on that side). Empty: anywhere, detached or attached. Detached zones grow only models without one |
| `traffic_side` | Optional: `right` or `left` for an asset made for one road traffic side (a bus with its doors on the kerb side); its counterpart is the same id with or without `-lh` |
| `available`, `discontinued` | Optional: when the real thing first existed (a model's launch, a building type's first one) and when it stopped being made or built. A year, a year and month, or an ISO date, as a string: `"1966"`, `"1966-08"` or `"1966-08-06"` (a bare year `1966` is read too; the editor writes strings). Years have four digits. Only as precise as you know it: dates are compared at the precision both share, so `"1966"` and `"1966-08"` count as the same. Leave `discontinued` out while it is still made. The game calendar gates growth, the pickers and orders by them (see "Dates" under "In the game") |
| `model_units` | `m`, `cm`, `mm`, `in` or `ft`: what the file was made in. Converted to metres once, at load |
| `width_m`, `depth_m`, `height_m` | Measured from the model; height is above ground |
| `capacity` | Households, jobs, and visitors or places at once (shoppers, pupils, beds) |
| `basement_levels` | Levels below ground (default 1). Every building takes at least its foundations |
| `depth_m` | How deep it goes, foundations included (default: 3.5 m a level plus 1.5 m) |
| `footprint` | Outline of what is underground, `[x, z]` corners, for clash checks with tunnels, pipes and cables ([UNDERGROUND.md](design/UNDERGROUND.md)). Defaults to the building's rectangle. A landmark or a building placed by hand keeps the box around it, down to `depth_m`, clear of new tunnels, stations, galleries, car parks and buried lines (#1684), and is itself refused over a tunnel, a station, a car park or a gallery (#1688): for a landmark below ground (catacombs, a crypt), give the outline and depth of its rooms. Not for props, transport buildings, nor a structure with decks |
| `foundations` | For a structure on piers (a bridge, a viaduct): the box below each foundation, which new works below ground may not enter and may pass between ([below](#foundations-of-a-structure-on-piers)). It takes the place of `footprint` |

### Vehicles

A `vehicle` has a `[vehicle]` table instead of `[capacity]` and
`[underground]`. Its length runs along Z with the front facing +Z; it stands
with its wheels on y = 0 (rail vehicles on the rail head, ships at the
waterline with the hull below it, aircraft on their landing gear).

```toml
type = "vehicle"
# ...size keys as above...

[vehicle]
mode = "road"          # road, rail, water or air
max_speed_kmh = 80.0   # top speed in service
passengers = 90        # seated and standing, not counting the driver or crew
cargo_t = 0.0          # payload in tonnes
role = "bus"           # what it is for (optional, guessed when left out)
seats = 30             # passengers = seats + standing; give either, the other is the rest
standing = 60          # at about 4 people per m²
wheelchair_spaces = 1
crew = 1               # driver and staff on board: jobs for the operator
cargo_m3 = 0.0         # cargo volume
cargo_kind = "general" # only with cargo, see below
food_grade = false     # a tank for food liquids only (#1363): with cargo_kind = "liquid"
doors = 3              # doorways on the kerb or platform side, whatever their leaves (#1371)
boarding_s = 2.0       # seconds per passenger per door, boarding or alighting
step_free = true       # low floor or level boarding: today's answer (see "Boarding data" below)
floor_mm = 320         # boarding (#1382): the floor at the doors above rail or road, mm, empty
door_width_mm = 1250   # a doorway's clear width, mm: one boarding channel for each 650 mm
door_height_mm = 2000  # a doorway's clear height, mm
boarding_aid = "ramp"  # none, ramp, powered_ramp, bridge_plate, lift, sliding_step, gap_filler, or a list of them
kneel_mm = 70          # buses: how far the body lowers at a stop (0 or left out if it does not kneel)
# door_sides = "right"  # both (default), right or left: doors on one side only; a road vehicle's are on its kerb side
loading_min = 0.0      # minutes to load or unload a full cargo
max_units = 1          # rail: most whole trains of train_cars that run coupled as one (#1571)
gauge_mm = 1435        # rail only: track gauge it runs on (1435 standard, 1000 metre, 0 with running_gear = "central_rail"); default 1435
cabs = 2               # rail only: driving cabs, 1 single-ended (a tram turns on a loop) or 2 double-ended; default 2
# second_gauge_mm = 1668          # rail only: a variable-gauge train's other gauge
# power_systems = ["25kV 50Hz", "3kV DC"]  # rail only, needed for electric ones: every electrification system it runs on
# line_kind = "high_speed"        # rail only: tram, light_rail, metro, commuter, intercity, high_speed, rack, maglev or vacuum_tube
# system = "metro"                # the transit system whose lines it joins, by id, a package's too (#434; docs/TRANSIT.md "Transit systems")
# train_cars = 8                  # rail only: cars in its usual train (a whole unit or trainset), 0 to 100
# end_cars = 2                    # rail only: cars of this model at the ends, 2 (a cab each end) or 1 (a locomotive)
# middle_car = "my-trainset-car"  # rail only: the asset (same package) of the cars between, when they differ
# rack_only = true               # rail only: a rack-only locomotive, no adhesion drive: its train keeps to rack track (#427)
# pushes_uphill = true           # rail only: the locomotive stays at the downhill end, pushing its coaches up (#427)
# push_pull = true               # rail only: a locomotive with a driving trailer at the far end: the train reverses instead of running round (#592)
# formation = ["my-car", "my-bar", "my-car"]  # rail only: the cars between the end cars, in order, when they differ (#932)
# coupler = "scharfenberg-10"    # rail only: its coupler, a type or a family's name; units couple when theirs match (#932, #933, "Couplers" #1571)
# tilt_max_deg = 8.0             # rail only: a tilting train's most body lean on curves, 0 to 15 (#932)
# articulated = true             # rail only: a car of an articulated unit, sharing its bogies: drawn with both ends on the track (#941)
# running_gear = "rubber_tyred"  # rail only: "steel" (default), "rubber_tyred": a rubber-tyred train keeps to track equipped for it (#1189), "central_rail": a guided tram keeps to tram track with a central rail (#1261), or "trough": a maglev keeps to maglev track laid as a trough (#1178)
# tram_train = true              # rail only: a tram-train, also running from the street onto commuter and main-line track of its gauge (#1263)
# carries_vehicles = ["car", "coach", "car"]  # rail only: a car-shuttle wagon's places for road vehicles, front to back ("car", "coach", "lorry"; a coach's place also takes a car), one for each load part it shows (#1197)

[vehicle_performance]
acceleration_ms2 = 1.3       # from standstill at full load; 0 when hauled
braking_ms2 = 1.3            # normal service braking, comfortable for passengers
emergency_braking_ms2 = 5.0  # at least the service braking
power_kw = 220.0             # 0 when hauled
empty_mass_t = 11.5
gross_mass_t = 19.0
axles = 2                    # on the ground; 0 for ships and aircraft
turning_radius_m = 11.0      # see below
max_gradient_pct = 15.0      # steepest start at full load; 0 if not applicable
min_curve_radius_m = 0.0     # rail only: tightest curve, track centre (#1258); 0 or left out for no check

[vehicle_energy]
primary = "diesel"           # see the sources below
primary_per_km = 0.42        # in the source's unit; per car, a train's cars add up (#1373)
primary_range_km = 500.0     # on a full tank or battery; 0 when not stored
# secondary = "battery"      # hybrids and dual-mode vehicles only
# secondary_per_km = 0.0
# secondary_range_km = 0.0
powertrain = "single"        # single, series, parallel or dual_mode

[vehicle_emissions]          # tailpipe; power stations count their own
co2_g_per_km = 1110.0
nox_g_per_km = 0.6
pm_mg_per_km = 15.0
noise_db = 77.0              # dB(A) at 7.5 m in normal running

[vehicle_costs]              # euros at 2024 prices
price_eur = 280000.0
life_years = 15.0            # service life: years or km, whichever comes first
life_km = 900000.0
depreciation = "straight_line"   # or "declining_balance" with depreciation_pct_per_year
residual_pct = 3.0           # resale or scrap value at the end of its life
maintenance_eur_per_km = 0.35
maintenance_eur_per_year = 3000.0
maintenance_growth_pct_per_year = 4.0  # of the new cost, for each year of age
mdbf_km = 15000.0            # reliability: mean km between failures when new
repair_eur = 1500.0          # optional: one repair after a breakdown; left out, the kind's typical sum
wear_pct_per_year = 2.4      # condition lost with age...
wear_pct_per_100k_km = 6.0   # ...and with distance, when maintained
```

#### Boarding data (#1382, #1371)

The platform tool and the boarding model compare a vehicle's doors with the
platform or kerb it stops at (research and decisions on #1346, comments
36433 and 36527). All in whole millimetres; heights above the top of rail
for rail vehicles and above the road for road vehicles, empty, at the doors.

- `doors` counts **doorways a side**: one doorway, however many leaves it
  has. How many people pass it side by side comes from its width: boarding
  channels = max(1, floor(`door_width_mm` ÷ 650)), so 800 mm gives 1,
  1,300–1,900 mm 2 and 1,950 mm 3 (X15; `VehicleSpec.BoardingChannels`).
  The dwell model uses the channels (#1368, #1393; docs/TRANSIT.md), and
  the door counts the research found wrong
  (`Tools/assets/vehicle_boarding.py`, `DOORS_WITH_1368`) landed with it, so
  dwell times shifted once (X16): a train or coupled set adds its cars'
  channels (`VehicleSpec.ChannelsOfTrain`).
- `floor_mm` is the floor at the doors. A file without it gets its role's
  default (V4): bus and trolleybus 330, coach 370 (its first step), tram 350,
  metro 1,100, train 1,150, a double-deck train (4.25 m or taller) 600, a
  high-speed train (`line_kind = "high_speed"`) 1,250; other roles board at
  no platform (0). Monorails, maglevs, funiculars and vacuum tubes have no
  standard platform heights: their platforms follow the floor of the
  vehicles on their track.
- `boarding_aid` is what the vehicle carries: `ramp` (put out by the crew),
  `powered_ramp`, `bridge_plate`, `lift`, `sliding_step` or `gap_filler`.
  A file without it: buses and trolleybuses `ramp` with `kneel_mm = 70`,
  everything else `none`. Coaches are never level; they are step-free only
  with a `lift`.
- `door_sides`: `both` unless only one side has doors (single-ended trams
  such as Toronto's and Hong Kong's). A road vehicle's doors are on its kerb
  side, from `traffic_side`, unless it says otherwise. A line through streets
  that keep right and streets that keep left takes only `both` (#1729).
- `[[vehicle_doors]]`, optional, for a car whose doorways differ in floor or
  width (a partly low-floor tram, the RER NG's narrower first door): one
  table per kind of doorway, each with `count` (a side), `floor_mm`,
  `width_mm`, `height_mm`, optionally `at_m` (centres from the car's middle,
  metres, + forward) and `accessible = true` for the wheelchair door. The
  counts add up to `doors`; a step-free rider boards at the accessible door,
  else the lowest. Put them after every other table of the file.
- `step_free` stays today's answer, kept by old platforms until they are
  converted (X18). Once stops compare platform heights with `floor_mm`
  (#1391, #1393), step-free is worked out per stop and the flag is only an
  override for files without a floor (V2). A file with a floor and no flag
  is step-free at a kerb or tram stop when its floor, less kneeling, is at
  most 380 mm (a road vehicle also needs a ramp, or a lift).

The asset checks (`vehicle-boarding`) warn about a floor outside its kind's
range (road 200–450 or 850–1,400, tram 200–1,300, other rail 200–1,800),
doors under 650 × 1,650 mm (650 × 1,100 for a road vehicle of at most 22
passengers, a minibus or van, #1548), door groups that do not add up to `doors`, and
`step_free` on a high-floor tram or bus without a ramp or lift. The shipped
vehicles' figures, with their sources, are in
`Tools/assets/vehicle_boarding.py`.

Not yet: step-free worked out per stop from platform heights (#1391,
#1393); dwell by channels and steps, and the corrected door counts (#1368);
loading heights of car-shuttle decks for their end ramps.

`role` is one of `car`, `taxi`, `police`, `van`, `lorry`, `bus`,
`trolleybus`, `coach`, `fire`, `ambulance`, `refuse`, `bicycle`,
`motorcycle`, `tram`, `metro`, `train`, `locomotive`, `wagon`, `ship`,
`aircraft` or `other`. Traffic draws a `car` for a car trip, a `van` or
`lorry` for freight, a `bus` for a bus and a `bicycle` for a bike; taxis and
trolleybuses wait for their own services. A vehicle without a role is guessed from its mode, size
and load (`AssetDefinition.GuessRole`): rail is `train` or `wagon`, water
`ship`, air `aircraft`; on the road, narrow and short is a `bicycle` (or a
`motorcycle` above 45 km/h), over 20 passengers a `bus` (`coach` when long and
fast), 3 t of cargo a `lorry`, some cargo a `van`, else up to 5.5 m a `car`.

**Maintenance and repairs (#1374).** `maintenance_eur_per_km` and `maintenance_eur_per_year` are routine maintenance of a new vehicle; `maintenance_growth_pct_per_year` grows both parts with age (of the new cost, for each year). `repair_eur` is one corrective repair after a breakdown, for the whole vehicle (a whole train for a train); left out, the kind's typical sum applies (`FleetEconomics.KindRepairEuros`: bus EUR 1 500, tram 6 000, metro, EMU and monorail 8 000, locomotive-hauled train 10 000, high-speed, maglev, tube train and ferry 20 000, wagon 800). `mdbf_km`, life and growth are per vehicle on the road and per **train** on rails: a train takes them from its lead car (its end car), whatever its length, and a coupled train breaks down as often as one unit. A train's maintenance is the sum of its cars' (an 8-car high-speed set is about EUR 3.5 a km and EUR 150 000 a year; a metro car EUR 0.6 and 20 000; a locomotive EUR 1.0 and 40 000, diesel 1.5 and 50 000; a diesel railcar car EUR 1.12 and 35 000, 1.4 times the electric car; a shunter, which runs few km, EUR 0.2 and 60 000). Values are for Western Europe at 2024 prices (estimates; sources in #1346's maintenance research). Overhauls, refurbishment and battery replacement are not modelled yet (#1380).

**Every key after `role` is optional.** One left out takes the default for
the vehicle's role (`VehicleSpec.Defaults`: rough European typicals, mass
from length), so a community vehicle with only mode, speed and capacity
still runs, costs money and wears out. The game reads them into
`AssetDefinition.Spec` (`Core/Assets/VehicleSpec.cs`).

The same keys serve every mode:

- **Rail.** A powered car's acceleration and power are for its usual
  train (a locomotive with its train, a power car with its trainset); hauled
  coaches and wagons have `power_kw = 0`, no acceleration and
  `primary = "none"`, but brakes of their own. Energy and emissions a
  kilometre (`primary_per_km`, `secondary_per_km`, the `co2`, `nox` and `pm`
  figures) are **per car** in every file (#1373), as price and maintenance
  are: a train adds its cars up (`TransitVehicleCatalog.Consist`), a
  multiple unit is `train_cars` of its one model, a locomotive carries its own
  draw and its hauled coaches none, and the end and middle cars of a trainset
  or formation carry a share each (a middle car of its own names the source
  and `power_systems` of the train too). A mod written for the older rule,
  with the whole train's energy on the end car and none on the middle cars,
  now runs its train for its end cars' energy only: divide it over the cars.
  A two-ended freight locomotive draws once for each end. `turning_radius_m` is the
  tightest curve it can take; `min_curve_radius_m` (#1258) the same for
  the curve check: a tram line through a street corner tighter than any of
  its vehicles' is refused, with the reason on its card, and its trams keep
  off such corners where another way leads on (5 to 2000 m; a rail vehicle
  without it is not checked; a tram without it gets a note from the asset
  checks; road vehicles may not have it). Every shipped tram has it: the
  Lisbon two-axle car 10 m, the others their turning radius; `max_units` how many run coupled;
  `gauge_mm` the track gauge (a metre-gauge tram only runs on metre-gauge
  track, see the rail presets; a train with none runs on the rules' gauge
  for its kind and is built to the other gauges that kind's track is laid
  to, as `<id>@<gauge>`, so an Iberian-gauge commuter line gets
  Iberian-gauge trains, issue #619); `cabs` whether it can change ends (a
  single-ended tram, `cabs = 1`, always turns on a loop; docs/TRANSIT.md,
  "Termini"). A train for lines says what the route rules check
  (`TrainRoutes`): `second_gauge_mm` for a variable-gauge train (it
  passes gauge changers), `power_systems` the electrification it takes
  (read with `PowerSystem.TryParse`: "25kV 50Hz", "15kV 16.7Hz", "3kV DC",
  "750V DC"...; a bi-mode or dual-voltage train also has a `dual_mode`
  secondary source, diesel or `third_rail`). Every electric rail vehicle
  names its systems, a multi-system one every system it runs on (a
  Eurostar e320 or a Thalys TGV: 25 kV 50 Hz, 15 kV 16.7 Hz, 3 kV and
  1.5 kV DC), and the checks warn when one names none (#932); its trains
  keep to wires and third rails of those systems (one that names none takes
  any; the deck upgrade checks them too, #823), `line_kind` the kind of line it
  is built for (it then joins lines of that kind), and its usual formation:
  `train_cars`, `end_cars` and the `middle_car` model, so a line runs it as
  a whole train (docs/TRANSIT.md, "Choosing a line's vehicle"); a rack
  locomotive may be `rack_only` and push its coaches (`pushes_uphill`,
  docs/TRANSIT.md, "Rack railways"). A locomotive (`end_cars = 1`) runs
  round its coaches at every terminus unless it works `push_pull`, with a
  driving trailer at the far end (docs/TRANSIT.md, "Running round").
  `running_gear` is `steel` unless it says `rubber_tyred` (#1189: the Paris,
  Montreal, Mexico City, Santiago and Lausanne metros' trains); a
  rubber-tyred train runs only on metro track equipped for rubber tyres,
  pistes and guide bars beside the rails, while steel-wheeled trains run on
  that track too (docs/TRANSIT.md, "Rubber-tyred metro"). `central_rail`
  (#1261) is a guided tram on rubber tyres steered by one central rail, of
  the Translohr type: it runs only on tram track with a central rail, and
  no tram on steel wheels runs there; its `gauge_mm` is 0 or left out, as that
  track has none; the running gear decides, so a 0 on steel wheels is only
  warned of and runs as standard gauge (#1307) (docs/TRANSIT.md, "Guided trams on a central rail").
  Another word is refused. A tram with `tram_train = true` (#1263) also runs from street
  track onto commuter and main-line track of its gauge, under a wire of one
  of its `power_systems` (docs/TRANSIT.md, "Single track, gauntlet track and
  tram-trains"). Only rail vehicles take these keys; a second gauge must differ from the first.
- **Water.** Acceleration and braking are tiny (a ferry's crash stop is
  about 0.1 m/s²); `turning_radius_m` is the turning circle; no axles.
- **Air.** Acceleration is on the take-off run and braking on the landing
  roll (emergency: a rejected take-off); a jet's `power_kw` is its take-off
  thrust times speed. Noise is at take-off power.

**Energy sources** and their units per km: `petrol`, `diesel`, `kerosene`
(jet fuel), `avgas` and `fuel_oil` (marine) in litres; `lpg`, `cng`, `lng`
and `hydrogen` in kilograms; `battery`, `overhead_wire` and `third_rail` in
kWh; `muscle`, `wind` and `none` use nothing. Wires and conductor rails are
drawn only where the network has them and have no range. Road vehicles
cannot use conductor rails, ships and aircraft no wires, only aircraft
kerosene or avgas, only ships fuel oil.

**Powertrains** say how a secondary source works with the primary:

| `powertrain` | Meaning | Energy drawn |
|---|---|---|
| `single` | One source, no secondary | primary per km |
| `parallel` | Both drive the wheels together (a hybrid car or bus) | both per km, all the way |
| `series` | The secondary only makes electricity for the primary's electric drive (a range extender, a fuel cell); it can run on the primary alone for its range | both per km, all the way |
| `dual_mode` | One or the other: a trolleybus on its wires or its battery, a bi-mode train on wires or diesel | each per km only while in use |

A self-charging hybrid's battery (secondary `battery`, series or parallel)
may draw 0 per km: the engine charges it, and its range is how far it can go
on electricity alone.

**Cargo kinds** decide where a vehicle can load: `general`, `parcels`,
`container`, `liquid`, `gas`, `bulk`, `chilled`, `livestock`, `vehicles`
(ro-ro), `refuse`, `water` or `mail`. A road vehicle of `livestock` that is not
of role `lorry` carries the game's live animals (#1365): as a rigid lorry up to
11.5 m long, as an articulated one up to 18.65 m.

**Turning radius**: road kerb-to-kerb turning radius, rail minimum curve
radius, a ship's turning circle radius, an aircraft's ground turn; 0 if not
applicable.

**Ageing.** The simulation keeps money, distance and condition as integers
(`VehicleEconomics`, deterministic on every machine): value follows the
depreciation curve and never drops below the residual; maintenance is the
yearly plus per-km cost, growing with age; condition starts at 100 % and
loses the wear rates (three times as fast when maintenance is not paid);
failures come every `mdbf_km` when new and four times as often when worn
out, as odds the simulation rolls with its seeded RNG; a stop's dwell is
the boarding time of the busiest door. A vehicle reaches the end of its
service life at `life_years` or `life_km`, whichever comes first.

Vehicles skip the storey and underground checks. The `vehicle` check needs a
top speed between 1 and 1 200 km/h and no negative figures; the
`vehicle-capacity`, `vehicle-performance`, `vehicle-energy` and
`vehicle-costs` checks flag seats and standing that do not add up to the
passengers, missing doors or cargo kind, impossible acceleration or braking
(over 15 and 12 m/s²), emergency braking weaker than service braking, gross
mass under empty mass, more than 11.5 t on a road axle, the rail axle limit
of the package's place (32.5 t in North America, 25 t in Europe and by
default; the manifest's `country`, the rules' `rail.axle_loads`) or 44 t on
the road, a source the mode cannot use, a hybrid without a second
source, missing consumption or range, and a missing price, life or
reliability. The asset editor edits every one of these fields (see "Using
it") and shows the checks as you type.

#### Aircraft data (`[vehicle_aircraft]`, #1425)

An aircraft (`mode = "air"`) may carry a `[vehicle_aircraft]` table with what an
airport's checks need to know of it (`docs/AVIATION.md`). Every key is optional: the
game derives what a mod leaves out (the code letter from the wingspan, the rest from
size and mass). Keys are snake_case. The generator tables are `AIRCRAFT` in
`Tools/assets/europe_vehicles.py`.

```toml
[vehicle_aircraft]
code_letter = "E"          # ICAO aerodrome reference code letter A-F by wingspan: A < 15 m, B < 24, C < 36, D < 52, E < 65, F < 80 (FAA design groups I-VI are the same scale)
omgws_m = 10.9             # outer main gear wheel span, metres
omgws_band = 4             # its band, which sets pavement widths: 1 below 4.5 m, 2 to 6, 3 to 9, 4 to 15
tail_height_m = 18.5       # tail height on the ground
approach_speed_kt = 149    # reference landing speed, knots (FAA approach category A to E follows from it)
wake_category = "H"        # ICAO wake turbulence category: L, M, H or J
length_m = 73.9            # overall length and widest fuselage: the airport's fire category
fuselage_width_m = 6.2
boarding_doors = 4         # doors a stand serves with bridges, stairs or an ambulift
holds = 3                  # cargo compartments a loader serves (a freighter's main deck counts as one)
fuel_l_per_km = 10.3       # fuel burned per km: the same figure as [vehicle_energy] primary_per_km

# Helicopters and eVTOL (instead of the fixed-wing keys):
d_m = 13.7                 # largest dimension with the rotors turning: sizes the pad (FATO 1.5 D)
rd_m = 11.0                # rotor diameter
ucw_m = 2.2                # undercarriage contact width
perf_class_capable = true  # can fly performance class 1 (twin engine or redundant lift)
perf_class = 1             # the best performance class it can fly, 1 to 3
rtod_m = 120.0             # rejected take-off distance, metres

# Seaplanes:
tod50_water_m = 490.0      # take-off distance to 50 ft over water, metres: sizes the waterlane
min_depth_m = 1.2          # least water depth
max_wave_m = 0.3           # highest wave it takes
max_current_kt = 6         # strongest current, knots; the ruleset's limit when left out
amphibian = false          # can also use a runway
```

The shipped aircraft carry them: `narrow-body-airliner` and `regional-turboprop` (code C,
bands 3 and 1), the code E `wide-body-airliner` and `air-freighter` (64.8 m span, 10.9 m
main gear span, 18.5 m tail, wake H), the code C `narrow-body-freighter` (the airliner's airframe
with a cargo door, 22 t), `helicopter`, `police-helicopter` and `evtol-air-taxi`
(D and rotor), the `floatplane` (a high-wing six-seater on floats, 250 km/h, so not a runway
plane), the `flying-boat` (a twin-turboprop amphibian for 30, code C by its 28.6 m span, 290 km/h),
the `light-aircraft` and `light-trainer` (code A, with a `field_length_m`, so they fly
as light traffic: docs/AVIATION.md "Light aircraft"), and `hot-air-balloon` and `airship` (length and width only). Values are those of a
typical aircraft of the kind, rounded; those the makers do not publish are estimates.

### Body sections of articulated vehicles (#1330)

A multi-section tram, a bendy bus, a lorry and its semi-trailer are each
one asset, one model and one vehicle to the simulation, with one length,
one set of doors and one cost. To bend at its joints when drawn, the model
keeps each body section in a node of its own and `asset.toml` says where
the joints are and what carries each section. A model without the table
is drawn in one rigid piece, as it always was. (A train whose cars are
models of their own uses `train_cars` and `articulated` instead; a car of
such a train may itself have sections, as each car of two coupled
articulated trams does.)

**The nodes.** Build the vehicle straight, standing where it always
stood: its middle at the origin, the front towards +Z.

| Node | Holds |
|---|---|
| `section-1`, `section-2`, ... | One body section each, `section-1` at the front (+Z). Everything that belongs to the section is inside its node, at any depth: body, glass, `wheel` and `bogie` nodes, door leaves, lamps, `mirror+z`, the `pantograph` with its arms, `load-*` parts. They keep their own motions and move with their section |
| `bellows-1`, `bellows-2`, ... | The gangway bellows at each joint, `bellows-1` between sections 1 and 2, beside the section nodes and not inside one. Give the node several thin rings along z (child nodes of any name, or nodes called `bellows-1.1`, `bellows-1.2`...): each ring turns by its place between the two ends of the bellows, the first with the section in front and the last with the one behind, so they fan out on a curve. One solid block turns half-way between the two sections. Bellows are optional; leave 0.3 to 0.6 m between the bodies for them |

- A section node may have any transform; what counts is where its meshes
  are in the whole model. Generators leave it at the origin, so every
  place inside it is the same as before: `m.child("section-1", (0, 0, 0))`
  and then build in it with the coordinates of the whole vehicle.
- Blender's suffixes are ignored (`section-1.001` is also section 1), and
  two nodes of the same number are one section.
- A bogie that two sections share, under the joint, may sit in the
  `bellows-N` node as a `bogie` node with its wheels: it then turns half-way
  between them, as a real one does. Otherwise put it in one of the two.
- Leave no mesh outside the sections and bellows. One that is goes with the
  section its node's origin is in, and the checks warn of it.
- Round or cut back the corners of each body where it meets a gangway, or
  leave a wide enough gap: on the vehicle's tightest curve
  (`min_curve_radius_m` on rail, `turning_radius_m` on the road) the inside
  corners of two square-ended bodies run into each other. The shipped
  vehicles cut them back 0.3 m across 45 degrees, deeper where a long
  section turns far (`round_joint_ends` in `Tools/assets/europe_vehicles.py`),
  and `ShippedSectionsTests` checks every shipped vehicle in sections on its
  tightest curve, over a crest and in a dip at its steepest gradient (#1531).

**The table**, in `asset.toml` after the `[vehicle_costs]` table. All
places are z in metres in the model as built, and every list runs from the
front (+z) to the back:

```toml
[vehicle_sections]
joints_m = [10.0, 3.0, -3.0, -10.0]          # each joint: the turning point, in the middle of the gap; one fewer than the sections
carried_m = [[12.8], [], [0.0], [], [-12.8]] # one list for each section: the centres of its bogies, or its axles
```

| What carries a section | Write | How it is placed |
|---|---|---|
| One bogie fixed under it (a low-floor tram's carried section) | `[12.8]` | The bogie's centre on the track, the body along the track there. Joined straight to the section in front with no hung one between: from that joint to its bogie |
| Two bogies or axles | `[12.0, 4.0]` | Both on the track, the body along the line between them |
| Nothing: hung between its neighbours (a suspended module) | `[]` | From joint to joint. Both neighbours must be carried; the first and the last section always are |
| A bogie or guided axle shared with the next section, under the joint (Jacobs) | The joint's place, in both lists: `[[11.0, 0.0], [0.0, -11.0]]` | That joint is on the track |
| Road: the front section | `[6.3, 0.4]`, its front axle first | The front axle follows the lane, the others trail behind it |
| Road: each section behind a hinge | `[-6.8]`, or a trailer's `[-4.2, -5.5, -6.8]` | Towed by the hinge, its axles (their middle) trailing as real ones do, cutting the corner. On the road every section needs an axle |

A bogie is written once, at its centre, whatever its number of axles; a
two-axle tram's or a road vehicle's axles are written one by one. `axles`
in `[vehicle_performance]` still counts every axle. `mode` decides which
rules hold: `rail` follows the track, `road` trails. The file is refused
when a section would have nothing to stand on (`VehicleSections.Problem`);
the asset checks say when table and model disagree: a section node
missing, numbered from the wrong end or not reaching its joint, bellows
where there is no joint, a bogie beyond the ends.

The game slides each bogie the few centimetres along the track that keep
every joint closed, so joints meet exactly on the tightest street corner,
and bends the vehicle up and down the same way over crests and dips
(#1331). On the road the turn is worked out afresh from the way behind the
front, so a vehicle looks the same at every game speed. Over 1.5 km from the
camera it is drawn rigid, and after a crash too. `-osmotiondemo` shows every
vehicle with sections bent round a tight corner that climbs.

**Vehicles on slopes (#1331).** A vehicle in one piece tilts by the height of
the road under its first and its last `wheel` nodes, so give them their true
places along z; without wheel nodes the game takes 30 % of the length on each
side of the middle. Each car of a train tilts for itself, an `articulated`
one by its two ends. Doors, lamps, pantographs, loads and a cyclist on the
bicycle tilt with it, and a tilting train's lean comes on top.

**Example: a five-section tram**, 32 m, three carried sections and two
hung between them:

```python
L, JOINTS = 32.0, (10.0, 3.0, -3.0, -10.0)
ends = (L / 2,) + JOINTS + (-L / 2,)
for i in range(5):
    s = m.child(f"section-{i + 1}", (0, 0, 0))
    z1 = ends[i] - (0.2 if i > 0 else 0)          # 0.4 m between bodies at each joint
    z0 = ends[i + 1] + (0.2 if i < 4 else 0)
    s.box("paint_white", -1.32, 1.32, 0.35, 3.2, z0, z1)   # in the whole tram's coordinates
    if i in (0, 2, 4):
        zb = {0: 12.8, 2: 0.0, 4: -12.8}[i]
        bogie = s.child("bogie", (0, 0, zb))
        for dz in (0.9, -0.9):
            for sx in (-1, 1):
                spin_wheel(bogie, "steel", sx * 0.72, 0.3, dz, 0.3, 0.12)
        # doors, lamps, mirrors and the pantograph go in `s` too
for j, z in enumerate(JOINTS):
    b = m.child(f"bellows-{j + 1}", (0, 0, 0))
    for k in range(4):                            # four rings, each a node of its own
        ring = b.child("ring", (0, 0, z - 0.15 + 0.1 * k))
        ring.box("rubber", -1.2, 1.2, 0.45, 3.0, -0.045, 0.045)
```

with the `[vehicle_sections]` table above.

**Example: an articulated bus**, 18 m, its front part on two axles and its
rear part on one, the hinge behind the middle axle:

```python
front, rear = m.child("section-1", (0, 0, 0)), m.child("section-2", (0, 0, 0))
bus_body(front, -2.0, 9.0, "paint_teal", rear=False)
bus_body(rear, -9.0, -2.6, "paint_teal", front=False)
wheels(front, 2.55, (6.3, 0.4), 0.5, 0.3)         # the doors go in their own part too
wheels(rear, 2.55, (-6.8,), 0.5, 0.3)
```

```toml
[vehicle_sections]
joints_m = [-2.3]
carried_m = [[6.3, 0.4], [-6.8]]
```

A semi-trailer is the same: `section-1` the tractor with its front and
drive axles, `section-2` the trailer, and the joint at the kingpin, which
is over the drive axle, so the two bodies overlap along z.

A rail vehicle in one piece may have the table with one section and no
joints (`joints_m = []`, `carried_m = [[4.0, -4.0]]`), and then needs no
section nodes: it keeps both its bogies on the track through a curve
instead of turning with the track at its front.

### The shipped vehicles in sections (#1330)

Every articulated tram, bus, lorry and wagon of the base packages is built in
sections, and every tram has the table, the one-piece ones with one section.

| Vehicles | Sections | Carried by |
|---|---|---|
| `core.europe-vehicles`: the long modern tram | 3 | two axles under each end section, the middle one hung |
| its articulated bus and trolleybus (and their left-hand twins) | 2 | road: the front section's two axles, then the trailing one |
| its bi-articulated bus | 3 | road, as above, one axle for each trailing section |
| its articulated lorry and timber lorry | 2, no bellows | road: a tractor of three axles and a semi-trailer of three, turning about the kingpin |
| `cn-tram`, `de-tram`, `es-tram`, `it-tram`, `jp-tram`, `pt-tram`, `uk-tram` | 5 | three bogies, sections 2 and 4 hung |
| `fr-tram`, `ch-tram`, `pt-light-metro` | 7 | four bogies, every second section hung |
| `ca-toronto-streetcar` (#1317) | 5 | three bogies, sections 2 and 4 hung |
| `us-streetcar` | 3 | two bogies, the middle section hung |
| `us-light-rail` | 2 | three bogies, the middle one shared under the joint |
| `pt-lisbon-articulated-tram` | 3 | three bogies, one to a section |
| `fr-articulated-bus` | 2 | road |
| `tram-train` | 3 | four bogies, the two middle ones shared under the joints |
| Translohr STE3, STE4, STE5, STE6 | 7, 9, 11, 13 | one guided axle under each cab and each axle module, the passenger modules hung |
| Articulated wagons (#1341): `trailer-wagon` and its `-1520`, `-1668` and `-1676`, `at-`, `de-`, `es-`, `fr-` and `pt-car-carrier`, `ct-car-carrier`, `ct-megafret` | 2 | three bogies, the middle one shared under the joint; the car carriers' gangway is their only bellows |
| Twin freight locomotives (#1736): `ru-freight-electric-dc`, `-ac` and `-dual`, `cn-freight-electric`, `jp-freight-dual`; `ru-freight-diesel` | 3 | two bogies under each half; between the halves a short section hung from both, the drawbar with the gangway on it, so each half stays on its own bogies where a curve begins; a pantograph on each electric half |
| the heritage tram, hill tram and streetcar, `pt-lisbon-two-axle-tram`, `hk-double-deck-tram`, `au-w-class-tram` | 1 | both axles or both bogies |

The joints and bogies are where the drawing has them; where a real type's
drawing was not to hand, their places are estimates. What types like these
have: Siemens' Combino alternates wheeled and suspended sections, five
modules on three bogies in Poznań; CAF's Urbos of five cars stands on three
bogies; Porto's seven-module Eurotram stands on eight axles (Wikipedia,
"Siemens Combino", "CAF Urbos", "Socimi Eurotram"). So `axles` in some
files was corrected to two for each bogie drawn: 6 for `es-tram`, `uk-tram` and
`cn-tram` (were 10), 8 for `ch-tram` (was 14), 4 for `us-streetcar`
(was 6), 2 for `pt-lisbon-two-axle-tram` (was 4) and 4 for `tram` (was 6, #1341). The semi-trailer's
kingpin follows Directive 96/53/EC: at most 12.00 m from it to the
trailer's rear and 2.04 m from it to any point of the trailer's front.

In the generators, `europe_vehicles.split(m, joints, carried)` makes the
section nodes and `bellows(m, n, z, gap, ...)` the rings between two of them
(`twin_wagon` in `country_vehicles.py` makes both bodies and the three bogies
of an articulated wagon, and `box_loco(..., twin=True)` the two halves of a
locomotive, whose ends all stay square);
`vehicle_toml(..., sections=m.sections)` writes the table. `check_sections`
stops the generator at a part outside the sections, a section that does not
reach its joints or is carried outside its body, or a door outside its own
section. `ArticulatedVehiclePackTests`
checks the table, the model's nodes and the axles of each.

### Nothing over a vehicle's doors (#1712)

Panels along a vehicle's side (a glass band, a stripe, a skirt) stop at each
door and go on after it: one drawn across a door leaf hides it, and the
vehicle has no doors to see, shut or open. In the generators draw the panel
whole; `open_doorways` in `Tools/assets/europe_vehicles.py`, which every
generator's `check_doors` runs before the model is written, cuts it 5 cm
clear of each leaf, and draws one that runs from side to side 4 cm behind
it, so an open doorway is dark glass and not a hole. A leaf goes a little
proud of the body, or the two flicker. `check_doorways` then stops the
generator at anything still over a leaf, and `ShippedDoorsTests` looks at
the doors of every shipped vehicle, however its model was made.

### Car parks, depots and stops

Car parks, bus and tram depots and stops add a `[transport]` table with what they
hold; any type may carry it (a stop is usually a `prop`, a car park or depot a
`transport` building). Keys left out are 0.

```toml
[transport]
parking_spaces = 152   # bays for cars, all levels together
parking_levels = 2     # levels the bays are on: decks above ground and basements (default 1 with spaces)
bus_bays = 0           # buses a depot holds overnight
tram_bays = 0          # trams a tram depot holds overnight
stop_bays = 0          # buses that can stop at a stop at once
```

The `transport` check warns when a car park gives a car less than 20 m² of
floor (a 2.5 x 5 m bay and its share of the aisle) or a depot gives a bus less
than 45 m² (a tram less than 135 m²). What the game does with them is in
[design/TRAFFIC.md](design/TRAFFIC.md) ("Parking" and "Buses").

### Ports and piers

A port facility (issue #213) adds a `[port]` table; any type placed by hand
may carry it. Its berths are along the model's front (+Z) edge, the water
side; its back (-Z) stands on the shore. Keys left out take the kind's
defaults (`PortSpec.Defaults`).

```toml
[port]
kind = "quay"                       # quay, ferry-terminal, linkspan, marina, crane, jetty, tank-farm
handles = ["general", "bulk"]       # containers, general, bulk, passengers, vehicles, fish, leisure, cruise, liquid, gas
berths = 1                          # berths along the front edge, 1 to 64 (a crane or tank farm has none)
berth_length_m = 50.0               # a berth's length; alone (or stern-to), the longest ship it takes
min_depth_m = 4.0                   # the shallowest water at low tide it works in: less refuses the placing
max_draught_m = 11.0                # the deepest draught it is built for
keel_clearance_m = 1.0              # water kept under the keel
berth_offset_m = 3.0                # where the water is sounded: metres out from the front edge (negative: inside, a pontoon's walkway)
tonnes_per_hour = 100.0             # also teu_per_hour, passengers_per_hour, vehicles_per_hour
storage_tonnes = 0.0                # jetties and tank farms (#428): what the tanks hold
food_grade = false                  # jetties and tank farms (#1363): food liquids only (milk)
exclusion_m = 0.0                   # jetties and tank farms: the safety distance kept clear of homes
upkeep_cents_per_year = 4000000     # the city's yearly upkeep besides the staff (issue #570; each kind has a default)
```

Quays join end to end into one quay; a linkspan's and a marina's ships lie
stern-to, the rest alongside; a crane stands on a quay and adds what it
handles. A jetty (#428) is a tanker berth in deep water; a tank farm stands
wholly on dry land and adds its storage to the nearest jetty within 2 km
handling what it holds (`PortSiting.JettyFor`).

### Helipads

Any building may carry a helipad (issue #425), an office tower's roof for
passenger helicopter shuttles:

```toml
[helipad]
height_m = 120.0        # the pad above the ground (the roof); 0 at ground level
size_m = 20.0           # across, 10 to 60
approach_heading = 0.0  # the way helicopters come in and leave, degrees from the model's +Z
passengers = true       # false: emergency services only
```

Its approach and departure surface rises one in eight from the pad's edge
for 1 km, widening to 100 m either side; buildings that pierce it are
obstructions (`HelipadSpec.Obstructions`). core.europe-airports has a ground-level
`heliport` (a prop) for passenger shuttles; its pads, and any building's
passenger helipad, are where `heli line` may fly (see TRANSIT.md "Passenger helicopters").

A structure placed by hand (a landmark bridge, a viaduct, an aqueduct) may
say what of it is solid and where its deck is (issue #571,
`ClearanceSpec`), so things are built under it and new bridges pass over
it. Without the table its whole footprint is in the way, as before.
Coordinates are the model's axes (as `[lights]`: glTF's, the game mirrors
x), heights above the asset's base (the ground, or the sea with
`[structure] datum = "sea"`):

```toml
[clearance]
# boxes [x, z, half_x, half_z, top_m]: towers, piers, anchorages; nothing stands in them
solids = [[0.0, -41.15, 28.2, 10.65, 4.5], [0.0, 41.15, 28.2, 10.65, 4.5], [0.0, -41.15, 11.3, 6.55, 68.3], [0.0, 41.15, 11.3, 6.55, 68.3]]
# the deck's underside along the model's z axis, [z, underside_m], z in order
deck = [[-143.25, 11.9], [143.25, 11.9]]
deck_half_width_m = 9.0   # each side of deck_x
deck_x = 0.0
deck_depth_m = 37.9       # underside to the top of what stands on the deck
```

The overhead check (`OverheadStructures`, docs/ROADS.md "Under bridges")
reads the solids as supports and the deck, cut into 8 m pieces, as decks:
services, utility works, transport facilities, placed assets and growing
buildings fit under it with `building_clearance`. A new elevated road keeps
clear of the solids and, where it passes over the deck, over its top plus
`building_clearance`. At most 256 solids and 512 deck points, numbers within
100 km; a wrong key or value refuses the asset. A deck that curves (a
viaduct) gives its points as `[x, z, underside_m]`, in the deck's order
(issue #591; the Ponte 25 de Abril's north viaduct), and `deck_x` is then
unused.
A pier of separate columns gives each column its own solid, so a street
can pass between them under the cross beam (the north viaduct's twin
columns, issue #1112). Where no surveyed pier places exist, the generator
keeps the piers clear of the streets that really pass under the structure:
the north viaduct spans Rua Primeiro de Maio and Rua Leão de Oliveira whole,
between two piers (`VIADUCT_UNDERPASSES` in `Tools/assets/landmarks_portugal.py`).

### Foundations of a structure on piers

A bridge stands on its piers, towers, anchorages and abutments, not on its
whole deck, so it lists what is below ground under each (issue #1686,
`AssetFoundation`):

```toml
[underground]
basement_levels = 0
depth_m = 8.0
# [x, z, half_x, half_z, depth_m], and a heading in degrees when it is turned
foundations = [[0.0, -39.65, 15.25, 10.65, 8.0], [0.0, 39.65, 15.25, 10.65, 8.0, 12.0]]
```

- `x`, `z` are its middle and `half_x`, `half_z` half its size, in metres in
  the model's axes, as `[clearance] solids` has them (glTF's: the game
  mirrors x, and a turned one's heading with it).
- `depth_m` is how deep it goes below the ground at that place, or below the
  river or sea bed: **not** below the water.
- The **heading** turns it about its middle from the file's `+z` towards its
  `+x`: clockwise on a plan of the file with x to the right and z up. At 90
  its long side `half_z` lies along x. It is given in the file's own axes,
  before the game mirrors x.
- **No `foundations`:** not said. A structure with decks then keeps nothing
  clear below ground, and anything else goes by its `footprint`.
  **`foundations = []`:** nothing is below ground (a floating bridge).
- With a list, `footprint` is not needed: leave it out.
- One may lie past the asset's own box (an anchorage behind the end of the
  deck) and two may overlap, also those of two pieces of a bridge where they
  meet: foundations never stand in each other's way.
- At most 256. The asset checks refuse one with no size or depth, over 250 m
  a side or 150 m deep, and warn past 60 m beyond the asset's box.

New tunnels, stations, galleries, car parks and buried lines are refused in
the boxes and pass between or below them
([UNDERGROUND.md](design/UNDERGROUND.md)). A placed asset's size scales them.

The shipped bridges' lists come from `Tools/assets/bridge_foundations.json`:
the real size and depth of every foundation, where it is from, and whether
it is published, derived or estimated ([the table](design/BRIDGE-FOUNDATIONS.md)).
`europe_city.write_pack` puts them into each `asset.toml` it writes, from the
asset's own solids, so a generator does nothing for them.
`Tools/foundations/bridge_foundations_tool.py` does the rest: `join` takes
research files into the data, `check` compares it with the shipped bridges
(CI runs it), `apply` rewrites the shipped `asset.toml` files without
building the models, `table` writes the table. After a bridge's piers move,
its entry must follow: the solids are named by their place in the list.

### Decks a structure carries

A bridge, viaduct or tunnel placed by hand may carry its own networks
(issue #591, `StructureDeck`): one `[deck-<name>]` table per deck. Placing
the asset puts each deck into its network at its own level, joined to the
roads, railways or paths built up to its ends, as segments the game does not
draw (the model is the bridge); removing the asset removes them (docs/ROADS.md,
"Landmark structures carry their own networks"). The line is the centre of
the running surface (the road, the top of the rails) in the model's axes,
as `[lights]` and `[clearance]` (glTF's: the game mirrors x, so a generator
that draws in real-world axes mirrors its line with its model), heights
above the asset's base, from the deck's start to its end; forward lanes and
tracks run that way. Curves through its points follow a vertical curve (a
parabola) exactly with three points, and a curving line smoothly; each point
is a node.

A model that carries a road draws the road's surface, its divider and its
lane markings itself, where the game drives the lanes: the deck's preset
with its `lanes` and `lane_width_m`, centred on the deck's `line`
(`lane_lines` in `Tools/assets/landmark_kit.py`). They are part of the model,
so they do not follow a deck whose lanes the player changes. For a deck that
runs one way (`lanes = [n, 0]`), take a preset whose lanes stay in the middle,
such as `core.trunk-road` or `core.rural-road`: `core.motorway` keeps its
central reserve and stands its lanes 2.5 m to one side, `core.one-way-street`
1.1 m, beside a parking lane. Every
driving lane has to have the model's surface under it, which
`LandmarkDeckSurfaceTests` checks for every shipped road deck (#1601): a road
split by something wider than its preset's reserve (a gap, a spine) takes one
one-way deck a roadway.

Since the game draws nothing of a deck, a model that carries railway track
draws it whole: ballast, rails and sleepers (issue #988). Sleepers come from
`Tools/assets/track_sleepers.py`, the game's own (`Core/Rail/SleeperLayout.cs`: 2.6 m long on standard gauge, every 0.65 m,
a flat strip on the ballast, two triangles each); a track longer than 1.5 km
in one model, and a depot's yard roads, get every other one, to keep the
triangle count down. The landmark rail decks, the depots' yards, the tram
depots' yard roads and the Lisbon canopied station use them; track in a
street (trams in a road deck, a tram yard in asphalt) has none, as in the
game. `infra.py`'s `track()` (core.europe-railways) draws its own, as boxes.

```toml
[deck-motorway]
network = "road"                  # road, rail, path, utility or monorail
preset = "core.motorway"          # road and path: the road preset (its lanes, class, pavements)
lanes = [3, 3]                    # optional, road: driving lanes forward and backward, replacing the preset's
stopping = false                  # optional, road: allow or forbid stops; omit to inherit the road preset
lane_width_m = 3.4                # optional, road: their width, 2.5 to 5
speed_kmh = 70                    # optional: the limit; [structure]'s road or rail speed otherwise
advisory_speed_kmh = 40           # optional, road: drivers' target; [structure]'s otherwise
lane_speed_kmh = ["light-rail 60"]          # optional, road and path: every lane of a kind at its own limit (#923)
lane_users = ["driving motorcycle+bike"]    # optional, road and path: every lane of a kind for those users only (#926)
utilities = ["water:600", "power:150"]   # optional, up to 8: kind:rating along it, as under a road
line = [[0.0, 71.01, -1198.0], [0.0, 81.27, 0.0], [0.0, 72.0, 1138.82]]
join = "both"                     # both (the default), start, end or none: which ends join

[deck-railway]
network = "rail"
rail = "heavy"                    # light_rail, metro, commuter, heavy, high_speed, rack...
tracks = 2                        # 1 to 4
electrification = "overhead"      # none, overhead or third-rail
power = "25kV 50Hz"               # optional: the rules' system for the kind otherwise
gauge_mm = 1668                   # optional: the kind's gauge otherwise
second_gauge_mm = 1435            # optional: dual gauge, a third rail for a second gauge
line = [[0.0, 61.14, -1198.0], [0.0, 71.4, 0.0], [0.0, 62.67, 1105.0]]
```

A railway is the rules' preset for its kind, tracks, electrification, power
and gauge (or `preset`, a railway preset's id); a path's preset is a footway
or cycle track (no driving or bus lanes). Utility kinds are water, power,
sewage, heating, fibre, gas, storm, copper and coax; the rating is the
line's (`UndergroundModule.Rating`: pipes in millimetres, power in units of
100 V, so 150 is 15 kV). At most 16 decks, 256 points a line, points at
least 1 m apart across the ground; a wrong key or value refuses the asset,
and a deck whose preset the game does not have is left out when placed
(`ossign check` and the game's verification warn of one that is neither the
package's, the game's nor a dependency's, #1681).
A road deck's preset may be tram track of its own (`core.tram-track`) or a
road with trolleybus wires or tram track (`core.trolleybus-avenue`); a deck
with `network = "utility"` is a pipe or cable bridge of its own, one line
(its one `utilities` entry, no preset), joined at its ends to the utility
network; one with `network = "monorail"` (only its `line`) carries a
monorail's beams, a monorail drawn along it running at its height with no
piers or beams of the game's own on it (see ROADS.md). A joining end under the map's terrain is cut back to where the line
comes out of it. The Ponte 25 de Abril and its north viaduct carry the A2 motorway (three
lanes each way) and the Linha do Sul (double track, Iberian gauge, 25 kV
50 Hz); Tower Bridge its road and footways.

A structure need not model its approaches. The road, rail and path tools
snap to each joining end of its decks, at the deck's height, and build on
from there with the deck's own cross-section (its preset and lanes, or its
railway's gauge and power), as a viaduct along the deck's heading; a real
map's approach roads are joined the same way, and a mapped way the deck
carries is left out (issue #925; docs/ROADS.md, "Building on from a deck's
end"). So a generator gives the deck's ends where the structure ends, with
`join` on, and leaves the ramps and approach viaducts to the game.

`second_gauge_mm` makes a rail deck dual gauge (a third rail for a second
gauge, as `gauge_mm = 1668` with `second_gauge_mm = 1435`).

**Choices the player makes** (#823). A deck may offer choices besides its
own: the player picks them in the props tool's deck rows before placing the
asset, and changes them later from the asset's card, as a priced upgrade.

```toml
[deck-lower-conventional]
network = "rail"
rail = "heavy"
tracks = 2
electrification = "overhead"
gauge_mm = 1668                        # its own; a deck offering gauges must state it
gauges = ["1435", "1668+1435"]         # rail: gauges in mm, "a+b" for dual gauge
electrifications = ["none"]            # rail: none, overhead, third-rail
powers = ["3kV DC"]                    # rail: power systems
track_counts = [1]                     # rail: 1 to 4 tracks
line = [[-6.0, 60.0, -1198.0], [-6.0, 60.0, 1105.0]]

[deck-motorway]
network = "road"
preset = "core.motorway"
presets = ["core.avenue"]              # road and path: the presets that fit the deck
line = [[0.0, 71.0, -1198.0], [0.0, 72.0, 1138.8]]
```

The deck's own values always count as offered; each list holds up to 8.
Every track of one deck is alike: two pairs that may differ (one pair
conventional and Iberian gauge, one high speed and standard gauge, as a
future Lisbon to Barreiro bridge would carry) are written as two decks, each
with its own choices. A rail deck with choices names its railway by `rail`,
`tracks`, `gauge_mm` and `electrification`, not by `preset`. Another road
preset is taken as it is: the deck's own `lanes` and `lane_width_m` were
written for its own. A choice no wider than the asset (or its own deck,
where that is wider) fits.

The choices belong to the placed asset, not to the file: they are saved with
it and kept when it is moved. An upgrade is refused, with the reason (shown
on mouse-over before the click), when a train on the deck could not run on
the new track (its gauge or its power); when a transit line is routed over
the deck with vehicles that could not, though none is on it now; when the
track joined at either end would share no gauge with it (a gauge changer,
or that track rebuilt first, lets it); or when that track is powered
otherwise (overhead wire, third rail or none, or another power system:
25 kV 50 Hz AC against 3 kV DC) and a vehicle in use could not run on both.
A train must take the deck's new system (its pack's `power_systems`, as
above; one that names none takes any). A power change at a joint is let where every vehicle in use takes
both systems, or carries its own power where one side is unelectrified. A
deck's `power` and `powers` are read into the same `PowerSystem` the
vehicles' `power_systems` are, and written back as it writes them
("25kV 50Hz AC"). It is priced as new
track when the track is relaid (another gauge, a third rail, other tracks),
as the wiring alone when only that changes, a tenth of it when wires come
down; a road as any road rebuilt. The rebuild takes roadworks, as any. The
model stays as it is: only what the deck carries changes. A save opened
after the asset changed keeps the choices it still offers and says what it
dropped. The asset editor writes the choices back with the rest of the file.

### Self-driving vehicles

A road vehicle whose `[vehicle]` has `crew = 0` drives itself (issue #423):
as a line vehicle it costs a share of a remote supervisor an hour, not a
driver, and is offered only where the `autonomous_vehicles` policy (or the
ruleset) does not ban self-driving vehicles. core.europe-vehicles has the
`autonomous-shuttle` and the `robotaxi`. How the game places and uses them is in [TRANSIT.md](TRANSIT.md)
"Ports and piers". A wrong key or value refuses the asset with the reason.

### Landmarks, real-world location and broadcasting

Three optional tables, for any asset placed by hand (not vehicles, not
buildings that grow on zoned land):

```toml
[landmark]
unique = true            # at most one on a map
real_name = "Torre de Telecomunicações de Monsanto"   # its own name, untranslated
hold_from_release = "rights not yet checked"   # optional: the reason; a release build leaves the asset out

[location]
latitude = 38.7272065    # WGS 84 degrees, north positive
longitude = -9.1890835   # WGS 84 degrees, east positive
heading_deg = 0.0        # optional: where the model's front (+Z) faces, clockwise from north (default north)
elevation_m = 187.0      # optional: ground above sea level there, for reference only
osm = "node/1165292664"  # optional: the OpenStreetMap object it stands for
stands_in_for = []       # optional: full ids of located assets this one replaces on real maps (#977)

[broadcast]
antenna_height_m = 116.0 # highest transmitting antenna above the ground (default: the model's height)
tv_range_km = 60.0       # each service: a range, and optionally its power and how much it carries
tv_erp_kw = 0.0          # effective radiated power per channel, kW (0: not given)
tv_channels = 1          # TV multiplexes
radio_range_km = 70.0
radio_erp_kw = 0.0
radio_stations = 10      # FM and DAB stations
mobile_range_km = 6.0
mobile_erp_kw = 0.0
mobile_operators = 3     # operators sharing the site
```

`former_id = "package/old-id"` in `[landmark]` (#917) names the full id an asset had
before it was renamed or moved: a saved game that placed the old id loads the
new asset (the catalogue's alias, as for a package's `replaces`). The six
generic buildings of LANDMARKS.md use it (any other asset uses `aliases`, below), and have no `real_name` and no
`[location]` and are not `unique`, so they stand for no real place and a player
places them by hand, as many as they like.

`hold_from_release` keeps a landmark whose design may still be protected out
of release builds (#917). The asset stays in the repository, the editor, CI
builds and local builds; a build with `OPENSQUARE_RELEASE=1` in its environment
(or `-releaseBuild` on Unity's command line) drops it when the packages are
packed. The reason must not be empty. The generators write it from
`Tools/assets/release_hold.py`; see [LANDMARKS.md](LANDMARKS.md) "Rights".

On a map made from a real place the game places the asset at its location,
turned to `heading_deg` as the map draws north there: the map scales each
point's longitude by its own latitude, so away from the map's middle
meridian true north leans by a few hundredths of a degree, and the heading
leans with it (`AssetLocation.MapHeading`, issue #945). Placed assets keep
their heading to a hundredth of a degree (`PlacementSnap`). The projection
also stretches and shears the map a little away from that meridian (up to
0.03 % along the Ponte Vasco da Gama on a map centred on Lisbon), which a
rigid model cannot follow, so the asset also keeps the projection's local
map at its place (issue #951, `AssetLocation.MapFrame`, `PlacementFrame`: a
2 x 2 matrix within a thousandth of a turn), and its model, lamps,
clearance and decks are drawn and built through it. The pieces of a long
structure then meet end to end on any map of the place: the Vasco da
Gama's joins within 2 cm, and 5 cm at one join from its files' own rounding,
on maps centred on the bridge, on Lisbon and 20 km around it (rigid, they
opened by 0.4 to 1.5 m). The frame is set only when a new game on a real
map places the asset; moved by the player, or placed by hand, an asset is
rigid. Close every surface at a piece's ends all the same: a road drawn as
a sheet over a hollow shows that hollow through any gap, as a faint line
across the deck (issue #979). The Vasco da Gama's pieces still reach 1.5 m
under each other (#945), and that sleeve stays: through the frame, a join
still opens by a centimetre or two (1.6 cm at Central 2/3 on the Tejo map)
or overlaps by as much. Draw a sleeve's road and lines at the running
surface's own height, not a little below it: where pieces overlap, two
coplanar surfaces of one colour show as one, while a sleeve a centimetre
lower showed the step down and back up through a gap as a faint line
across both carriageways (#979). A dash that crosses a join is drawn on
both sides of it.

The sleeves stay on purpose (issue #951, decided 20 December 2026): the frame
removes the projection's stretch, but a model's heading is kept to a hundredth
of a degree and a piece over 2 km long then misses its neighbour by up to 5 cm
(about 1.6 cm at Central 2/3 on the Tejo map), so a join can still open and a
sleeve is what fills it. Without sleeves a 5 cm gap would show the ground or
the slab's underside. The placement-refusal footprint of a copy placed with a
frame goes through it too (`PlacementFrame.Footprint`), and
`LandmarkJoinTests` checks every pair of located assets in the catalogue whose
decks meet (the Vasco da Gama, the Oresund, the Great Belt, the Rio-Niterói
bridges, ...): the join is kept to 10 cm on maps centred 15 to 20 km away. Not
yet: an asset moved or placed by hand stays rigid, whatever its place.

**Standing in for a shipped landmark** (issue #977). A located asset may
name, in `[location] stands_in_for`, the full ids of other located assets
it replaces: a what-if rebuild of a real landmark, at the shipped one's
place. While its package is on, a new game on a real map places it and
none of those it names (`AssetCatalog.StoodIn`, `LocatedOn`); with its
package off, the shipped ones come back. Package `replaces` and
`former_id` are for saves and renames; this is only about what a real map
places. Several stand-ins naming one asset are decided by load order: the
first takes it, and a later one that names any asset already taken is not
placed at all (reported with the package errors), so every machine in a
multiplayer game places the same set. A stand-in may name several assets
(nine new pieces for eight shipped ones), up to 64. The checks refuse an
entry that is not a full id (`package/asset`), an asset that names itself,
and a named asset that has no location; they warn when the two stand more
than 1 km apart. A named asset that is not loaded is passed over. A saved
game keeps what was placed.

A landmark that ships as one blueprint of several pieces (the Vasco da
Gama bridge) is replaced by a blueprint, not by an asset: your own
version names the shipped blueprint's key in its `landmark.stands_in_for`,
takes its place from its own date, and is built over a standing one as an
upgrade (issue #1677; docs/MODDING.md, "Your own version of a shipped
landmark").

A real structure longer than the map (issue #1110: the Ponte 25 de Abril's
north viaduct, nearly a kilometre, on a map 500 m across) stands on every
map its road, railway or path decks run onto by 30 m or more, its centre
on the map or not, and the same rule decides which mapped ways its decks
take the place of. Its decks are built only as far as the map goes: each
is cut 1 m inside the map's edge, and an end cut there joins nothing, as
the imported streets are cut at the same edge (`LandmarkMapFit`). Its
model is cut along the map's edge too: deck, piers and all, its lamps past
the edge left out (`MapEdgeClip`, drawn by `PlacedAssetPresenter`). This
holds for landmarks and any structure with decks; a model whose meshes the
game cannot read is still drawn whole.

**Lights and structures.** Two more optional tables:

```toml
[lights]                 # points in the model's axes that glow at night
warm = [[11.1, 93.9, -1126.3], [-11.1, 93.9, -1101.3]]   # street lamps, floodlights: a warm halo
beacon = [[12.2, 191.1, -506.4]]                         # aviation obstruction lights: a red flash, 40 a minute

[structure]              # a structure that carries traffic: its real limits, km/h
road_speed_kmh = 70      # the speed limit across it (god mode may change it)
road_advisory_speed_kmh = 40   # the speed drivers are asked to keep, below the limit
rail_speed_kmh = 90      # trains across it
datum = "sea"            # optional: the model's heights are above sea level ("ground", the default: above the ground at its origin)
```

At dusk each light gets a halo, the street lamps' glow, so it shows from
far off, and beacons flash. Materials named `light_*` or `beacon_*` in the
model (the generators' `light_warm` and `beacon_red`) glow the same way
close to, so a lamp's head lights up as well as its halo. A train's
headlights and tail lights (`light_head*`, `light_tail*`) shine day and
night, as real trains run with them on, brightest after dark
(`ModelMotion.LampGlow`, #932). The structure's
speeds are the limits of the decks it carries (`[deck-*]`, issue #591,
"Decks a structure carries"): roads take the road speed, with the advisory
speed as drivers' target, railways the rail speed. A structure with `datum = "sea"`
stands on the map's sea level instead of on the ground under its origin
(`StructureSpec.BaseHeight`): a bridge's origin is over a river bed and a
viaduct's over a slope, and two assets that meet, such as the 25 de Abril
bridge and its north viaduct, must stand at one level.

**Roles** (#418). A landmark often does several jobs at once, and each is
its own section, any combination of them, on any asset type: `[structure]`
for the networks it carries (a bridge's road and railway), `[broadcast]`
for the telecom network (a transmitter), and `[attraction]` for tourism
(`AssetAttraction` in `Core/Assets/AssetRoles.cs`):

```toml
[attraction]
kind = "landmark"        # landmark, museum, park, beach, venue, other
points = "auto"          # how much it draws, 1 to 1000; "auto": a landmark's size-based points
capacity = 3000          # visitors a day
open = 9.5               # hours of the day, decimals for minutes; optional with close and days
close = 18
days = "daily"           # "weekdays", "mon-sat", "tue-sun", "fri,sat"...
ticket = 16              # euros; left out: free
stay = 90                # minutes
outdoor = false          # bad weather keeps some visitors away

[attraction]             # or: not open to visitors (a tower closed to the public)
none = true
```

Without the section a landmark keeps the guess from its size (docs/ECONOMY.md,
"Tourists and attractions") and any other asset is no attraction, so
existing packages do not change. More keys: `owner = "municipal"`
(the default; its tickets come in on the city's budget), `"state"` or
`"private"` (their tickets are not the city's), and `storm_closes = true`
(closed on a day of storms, #348, as an observation deck is; the asset's
other roles go on).

A fourth role, `[commerce]`, puts business units inside an asset:

```toml
[commerce]
kinds = ["restaurant", "shop"]   # restaurant, cafe, bar, shop: one unit each (at most 32)
floor_area_m2 = [400, 150]       # each unit's floor, whole square metres
owner = "private"                # who lets them: "municipal" (the rents are the city's), "state" or "private" (the default)
```

A placed asset gets its units the first tick it stands
(`AssetCommerceSystem`; site ids from the buildings' registry, given in
placed-asset id order so every machine agrees), saved in the
`assets.commerce` section. The economy lets them to firms like a mall's
shop units (`FirmSites` offers them with the buildings' premises:
commercial, no pollution), so their customers are the tourists and
residents nearby; a municipal asset's rents come in on the budget line
`assets:rents`. The kind is what the unit is built for; which commercial
firm takes it is the economy's choice, as for any shop premises.

The roles are simulated each on its own and meet where they should: the
transmitter covers its area whether visitors come or not; works that
close a road across a structure asset close its visits too (whole-closure
road works on its footprint; phased works leave it open); a storm closes
an attraction with `storm_closes`. A click on a placed asset with roles
opens its inspector (`UI/Inspect/PlacedAssetInspector.cs`) with a section
per role: the networks it carries and their speeds, the transmitter's
services and ranges, the visitors' terms, who runs it, its visitors and
tickets so far, and each business unit with the firm in it. The asset
editor's *Roles* fields set the attraction (unsaid, open on these terms,
or not open) and the business units ("restaurant 400, shop 150").

Tower Bridge (`core.landmarks-uk`) declares the Tower Bridge Exhibition (a
16 euro ticket, 09:30 to 18:00 every day) and its shop (municipal: the City
of London's Bridge House Estates). The Portuguese landmarks (the Monsanto
and Monte da Virgem towers, Ponte 25 de Abril) are not given roles yet:
their package has its own owner.

**Unique.** A real building exists once. `PlaceAssetsCommand` refuses a
unique asset that already stands on the map (`Placed = -3`) and places only
the first copy of a row. Removing it with the props tool frees it to be
placed again, anywhere. The props menu lists landmarks after the street
furniture.

**Real-world location.** When a new game starts on a map made from a real
place (`MapDefinition.IsGeographic`), every asset whose location lies on the
map, at least 50 m from its edge, is placed there by itself, turned to its
heading (`GameFlow.PlaceRealWorldAssets`, `AssetCatalog.LocatedOn`). The
position uses the map importer's own projection (local equirectangular:
north from latitude at 111 320 m a degree, east from longitude scaled by
the cosine of the point's latitude, `AssetLocation.ToMap`), so a landmark
lands among the terrain, water and land use that surround it in reality; a
test keeps the two in step. It stands on the map's terrain, not on
`elevation_m`. Generated maps and loaded saves place nothing: a save keeps
what the player left standing. Any community asset can carry a location (a
real bridge, a real church); one with a location should be unique (the
`location` check warns otherwise).

**Broadcasting.** Transmitters (TV and radio towers, mobile masts) describe
the services they give. The simulation does not draw coverage yet (mobile
coverage is on the adopted genre list, see [ROADMAP.md](ROADMAP.md)); the
figures are there for when it does. `BroadcastSpec.EffectiveRangeKm` is the
designed range cut to the radio horizon, 4.12 (√h1 + √h2) km with the
antenna height plus how far the site stands above the land around it as h1
and the receiver as h2 (a 10 m rooftop aerial for TV and radio, a 1.5 m
handset for mobile); `Covers(kind, distance)` answers for one point. Ranges
are design values for open ground: terrain shadows, buildings and power
come later.

The `landmark`, `location` and `broadcast` checks: a growable building or
vehicle cannot be unique; latitude and longitude must be on Earth and the
heading from 0 to 360; vehicles have no location; a transmitter needs an
antenna height and at least one service with a range, none negative; a
warning when the antennas sit above the top of the model or a range is
beyond the radio horizon even from a 500 m hill.

## In the game

Every game loads the assets of its packages, the base game's and the mods
alike (see [MODDING.md](MODDING.md) for where packages are found and how a
set is resolved). `GameContent.StartGame` builds an `AssetCatalog` from the
packages in load order; an asset that does not read, or whose model is
missing from its package, is left out and reported (console: `assets
errors`), never the whole package. Each asset is known by its full id
(`core.europe-starter/tree-plane`) and a key, FNV-1a of the full id, which
buildings, placed props and saves keep.

The parsed `asset.toml` files are kept in `<persistent data>/Cache/Assets`
(#1030), one file per package version and place: each file is read at every
launch, and its parsed form used only while its text is the same. Deleting
the folder is always safe. A city started with the packages the main menu's
game loaded keeps that game's catalogue (see [PERFORMANCE.md](PERFORMANCE.md),
"Content read once").

**Pictures** (issue #466). The menus, the selected card and the lists show
each asset as a small picture. An asset's own `picture` is used as it is;
otherwise the game renders its model once, off-screen, always the same way:
a three-quarter view of its front from the right (as the asset editor's
package thumbnail), framed to fit, by day with one sun and no weather, wheels
and doors as modelled, on a transparent background. Rendered pictures are
kept in `<persistent data>/Cache/Thumbnails`, one PNG per asset and size,
named by a hash of the files in the asset's folder: change the model, a
texture or `asset.toml` and the picture is rendered again the next time the
game runs; deleting the folder is always safe. A few are made each frame,
newest request first, so opening a menu never stalls the game; until then
a plain placeholder shows. A game without a GPU (a dedicated server) makes
none. The base game's airport parts and ground vehicles, its light aircraft,
floatplane, wide-body and freighter ship pictures of their own (issue #1431):
`Tools/assets/asset_pictures.py` lists them and the side each is seen from
(ground vehicles from their right, where they serve; aircraft from their left,
where they board), their generators write the `picture` line, and
`Tools/assets/render_pictures.py -- --only asset/` renders them.
Code: `Core/Assets/AssetPictures.cs` (the key, rules and hash),
`Core/Assets/PictureQueue.cs` (queue and cache names, Unity-free),
`Presentation/Thumbnails/` (service, renderer, cache).

**Pictures for the dock, managers, lenses, advisors and tools** (issues #467,
#468). These have no model of their own. A package may ship any of them as
`pictures/<kind>/<key>.png` (or `.jpg`) next to `assets/`, with the same
rules as an asset's `picture`: square, 64 to 512 pixels a side, at most
256 KB. Kinds and keys: `tool/<tool id>` (`pictures/tool/road.straight.png`),
`dock/<category>[/<tab>[/<section>]]` (`pictures/dock/transport/rail.png`),
`manager/<panel id>`, `lens/<overlay id>`, `advisor/<area>` and
`glyph/<name>` (below). Without a shipped picture the game renders one where it can (road and track presets,
zones, lenses), else the menu keeps its pictogram. Ids and the order are in
docs/UI.md, "Thumbnails". Code: `Core/Pictures/`.

**Glyphs** (issue #469). Every icon of the interface is a small rendered
picture, a glyph, drawn by `Icon`, the one place that draws an icon. A glyph
has a name, the word content and code use for the icon (`trees`,
`train-front`, `os-bridge-arch`), and a package ships it as
`pictures/glyph/<name>.png`, 64 pixels, drawn at 32 and up, with
`pictures/glyph/16/<name>.png` and `pictures/glyph/24/<name>.png` for the
small sizes: the 16- and 24-pixel drawings blown up four and three times
with no smoothing (64 and 72 pixels, as a picture must have at least 64), so
the game draws them pixel for pixel. `Icon` takes the size nearest the space
it has (16 up to 18 pixels, 24 up to 27, else 32), and falls back to the
64-pixel file when a size is missing.

An `IconKind` looks first for a glyph of its own key (`IconKind.ThumbsUp` is
`glyph/thumbs-up`), so a mod can restyle one kind alone, then for its name in
`Icon.Glyphs` (several kinds share one: `Money` and `Finance` are both
`coins`). A few names are other names of one glyph (`trash-2` is `remove`,
`x` is `close`; `GlyphNames.Aliases`), and a kind's word used as a name
(`transport`) is that kind's glyph. A name no package ships draws `package`.
Glyphs are white shapes with a dark rim; the game tints them with the text
colour of the button or label they sit in, so they follow its state (hover,
on, disabled) and the theme. The status glyphs whose meaning is their colour
(`warning`, `critical`, `info`, `check-circle`, `ban`) are drawn as they are.
A mod that restyles a glyph ships the 64-pixel file and, to be sharp in
small places, the 16 and 24 ones. Code: `Core/Pictures/GlyphNames.cs`,
`UI/Common/GlyphPictures.cs`, `Icon.cs`.

*The game's own pictures* are in the package `core.pictures`, rendered by
`Tools/assets/render_pictures.py` in Blender (run in the background:
`blender -b --factory-startup --python Tools/assets/render_pictures.py --
[--only glyph/ dock/transport] [--previews FOLDER]`). Each picture is a small
scene built from the core packages' own models, so it follows the art: re-run
the script and commit the PNGs when a model it shows changes. It is not one
of the byte-stable generators `check_generated.py` runs, since it needs
Blender. Each run records which models each picture imported, with their
hashes, in `Tools/assets/pictures-sources.json`; `Tools/ci/check_pictures.py`
(no Blender) fails in CI when a model changed and names the pictures to render
again (docs/CI.md, "Generated files outside the generators' check"). The sounds
of `core.audio` (`Tools/audio/synth.py`) are stamped the same way:
`synth.sha256` beside the script. A mod restyles any of them by shipping a picture of the same id.

- The dock, managers, advisors and lenses: three-quarter view, flat-shaded,
  transparent background, 256 pixels.
  - `dock/` for the seven categories, every tab of every category and the
    sections of the transport tabs;
  - `manager/` for the nine managers of the Manage rail;
  - `advisor/` for the nine areas, a person on a plinth of the area's colour
    with a sign of the area;
  - `lens/` for traffic, zoning and land value, which a plain colour map does
    not say well enough; the other lenses keep the map the game paints from
    their ramp.
- The glyphs: flat drawings seen from above, in `Tools/assets/glyph_shapes.py`
  (one function each, on a 24-unit canvas; strokes of 3 units, 2 pixels at
  16), rendered once at 768 pixels and boxed down to 16, 24 and 64, each
  with a dark rim of 1, 1.25 and 2 pixels so it reads on the dark, the
  high-contrast and the accent ground. Every icon the game uses has one:
  every `IconKind`, every name content and code give (goods, services,
  props, transit systems, lanes and turns, bridges), about 270 in all.
  `--previews` writes sheets of every glyph at 16, 24 and 32 pixels on the
  panel, black and accent grounds, tinted as the game tints them, for a look.
  A new icon is a new function there and a run of the script.

Models load in the background with glTFast the first time something shows
them, using the game's own materials (base colour, its texture, alpha
cut-out), so a player build needs none of glTFast's shaders. They are drawn
at their real size, never scaled, and GPU-instanced. Until a model has
loaded, the game shows its stand-in (a generated building, a box).

Before glTFast reads a model, the game checks what it would have to decode
(`GltfLimits`, #1091), and a model past a limit keeps its stand-in. Each
image's pixel size is read from its PNG or JPEG header: at most 8192 on a
side, and 67 million pixels (one 8192 x 8192 image) for all of a model's
images together. Every buffer must hold the bytes it says, every buffer
view and accessor must lie inside what holds it, no accessor may have more
than 33 million elements, and all accessors together may hold at most four
times the model's own bytes plus 16 MB. Every model the game ships passes
(`GltfLimitsTests`).

**Zoning grows package buildings** (`PackBuildings`). When the zoning grows
a building on a plot, it first looks for a model that fits:

- the zone's group is one of the model's `zones`, and the zone allows the
  model's use (`residential` is housing, `commercial` shops, `office`
  offices, `industrial` industry, `agricultural` farming);
- it stands inside the setbacks (width across the frontage, depth from the
  front setback), under the height limit, the site coverage and the floor
  area ratio, and uses at least a quarter of the floor area the zone allows
  there (a lone house does not take a plot zoned for a block);
- its mix of uses is within the zone's shares: homes take 85 m² of floor
  each, the rest is the model's use (in a housing model, its jobs are shops
  on the ground floor where the zone allows shops, else offices);
- the parking the zone asks for fits on the plot or in its basements.

Among the models that fit, one is picked from the plot's random stream, so
the same plot, world seed and packages give the same building on every
machine. The building gets the model's homes, jobs and basement levels,
faces the street (the model's +Z towards the road) and stands at the
street's level, with a plinth or stepped base down a slope (see "Slopes" in
[design/LAND.md](design/LAND.md)). When no model
fits, a building is generated as before.

**Placed trees and props can be swapped over an area** (issue #692): "Replace in
an area" in the roads menu puts another tree or prop in the place of every one
of a model inside a rectangle, each keeping its place, heading and size (see
[ROADS.md](ROADS.md), "Replacing in an area").

**Props and trees are placed by hand** with the props tool (toolbar button
with the trees pictogram, or T): one at a time, or a row at an exact
spacing; turned in 15° or 1° steps; snapped to a 0.5 to 5 m grid if wanted;
the hint reads out position, heading, spacing and count. A prop at least a
metre wide and twice as wide as it is deep (a hedge, a railing, a stretch of
wall) is a run piece: a row of it is a fence, wall or hedge, its pieces laid
end to end along the line, their long side along it, as many as cover the
line without a gap (the last ones overlap a little), and the next line
carries on from the end of this one (`RunPieces`, issue #703). R turns them
half a turn to face the other way. Any asset that is
not a vehicle or a growable building can be placed this way
(`PlaceAssetsCommand`); the menu lists the `prop` type, landmarks, port
facilities and assets that say `props_menu = true`. The menu's move tool
picks up any hand-placed asset (click it: of several under the pointer, the
smallest footprint), keeps its heading (R and G work as in placing) and puts
it down at the next click (`MovePlacedAssetCommand`; a structure's decks go
with it, docs/ROADS.md, and a landmark's own exempt platforms on them with
their stations, `LandmarkPlatforms`, #1524; a platform a player drew there
refuses the move); right-click or Escape lets go. A move off the map,
under a bridge where it does not fit, or of a port facility to where it
could not be placed, is refused and the tool says why. So is placing or moving
a landmark or a building onto a tunnel, a station, a car park or a gallery
that its rooms below ground would cut into; pipes and cables there are moved
at a price, which undoing the building or the move gives back (#1688,
[UNDERGROUND.md](design/UNDERGROUND.md)). A copy or a blueprint held shows the
same before the click. Nothing is placed on a
carriageway, a track, a junction, a building or a facility (`PropSiting`,
`PropObstacles`); pavements and verges stay free, so street trees and lamps
work. A tall prop such as a tree stands on its trunk (its underground foot, at
most 1 m each way), anything lower on its whole width and depth. A row across
a road skips the points that fall on the road and keeps its spacing on both
sides; the ghost marks each skipped point with a red ring and the card by the
cursor counts them, and one prop on a road is refused with its reason before the
click. Real landmarks, structures with decks, port facilities and vehicles are
not checked.

**Rows along a curve or a kerb** (#704): two switches in the props menu while
a row is being drawn. *Curved row* takes a bend point between the two ends, as
the curved road tool does. *Follow the kerb of a road* makes a row started on
or beside a road run along it on the cursor's side (at the back of a pavement,
or just outside an edge without one), through junctions while the cursor stays
with the road. The spacing is measured along the curve, each prop faces the
way of the row there, and fences, walls and hedges are laid end to end round
it (`RoadChain`, `AlongPath`). Skipped points are marked as on a straight row.

**The forest brush** (issue #698) paints woods. Its radius is 10 to 200 m
(`[` and `]`) and its density 50 to 800 trees a hectare (Shift+`[` and
Shift+`]`, or the menu). Clicking tree tiles in the menu while the brush is
in hand puts them into the mix or takes them out; the brush plants the mix in
equal shares, or the tree picked last when the mix is empty. Holding the
button plants a dab where it is pressed and another each time the brush has
moved three quarters of its radius. Trunks keep a minimum distance (half the
mean spacing, at least 1.5 m) from each other and from anything placed by
hand, trees already in the circle count towards the density, and points on
water are left out; the place commands leave out roads, tracks, buildings and
facilities as for any prop. Each tree gets a random heading and a size up to
15 % smaller or larger than its model, kept to a hundredth (the place
command's sizes, saved with each placed asset). Points come from
a seeded stream (`ForestBrush`) and travel in ordinary place commands, one
per species, at most 2000 trees a dab; each is undone as props are. With Ctrl
held, the brush thins the hand-placed trees under it down to its density
(`ThinPlacedTreesCommand`): which trees go is drawn from the command's seed
and each tree's id, so every machine takes the same ones; props and
structures stay.

A painted wood is a forest stand. Any 64 m stand holding at least 41
hand-placed trees (100 a hectare) is a managed stand even on land the plan
gives to neither nature nor a reserve: it starts at age 0 and grows, and once
mature a forestry firm within reach fells and replants it, as any managed
woodland (`ForestStands.PaintedWoods`, docs/design/FORESTRY.md). The trees
themselves stay standing when it is felled. Thinned below 41, or cleared, the
stand goes. On natural or protected land the stand is already there and
nothing changes.

Placed props and trees are drawn by 256 m chunk (`PropDrawing`): a chunk no
camera sees costs nothing; a chunk more than 700 m from every camera is drawn
from batches made once, its trees standing still in the season's look (made
again every four days of the year, or when snow comes or goes); only nearer
chunks are drawn tree by tree, swaying in the wind. Painting elsewhere keeps
the batches of chunks that did not change.

**Copy** (issues #706 and #688) takes every hand-placed prop, tree and placed
building within the reach of a click (`[` and `]`), or inside a rectangle
dragged on the ground (R turns the rectangle while it is dragged; at most
1 km a side), except real landmarks, with the roads and tracks and the
utility lines that have both ends in it, the utility facilities and the
service buildings standing in it
(at most 200 of these, and 2,000 props), and holds the copy at the cursor.
R turns it as a whole about its middle (15°, or 1° with Shift), M mirrors it
across its north–south line, and each click puts a copy down as one command
(`PasteBlueprintCommand`): its roads first (one road per segment, joining as
drawn roads do), then its lines, facilities and service buildings, each
built, priced and refused as by its own tool, then one place command per
asset, each skipping what is in the way, as placing by hand does. What is
refused is skipped and the pointer says how much and why; one undo takes
back everything the copy built, with its refund. Right-click or Esc lets it
go. Heights are kept above the ground, so a copy follows the ground where it
lands. Mirroring flips the layout and the headings; a model itself is not
mirrored, so a lamp's arm still reaches the same way from its post, and a
road keeps its cross-section, so traffic keeps to its side (`PlacedGroup`,
`CopyPieces`). A landmark's own decks stay with it.

A drawn station wholly inside is copied too (#1523). The copy is then put
down as a station preset is: it snaps to the railway or tram track under
the cursor, with everything else in the copy placed about the station, and
no railway or tram track is copied with it. docs/TRANSIT.md "Station
presets" says what of a station comes along. Saving it keeps it as it was
copied, whichever way it is turned or mirrored in the hand.

**Blueprints** (issue #688) are copies kept as files. The props menu's
blueprint buttons save the copy held as a blueprint of the player's own
content (`player.<player>.my-content`, a git repository; each save is a
commit), with a picture of the place it was copied from; copy the copy held
to the clipboard as text, to share it in a message; hold a blueprint pasted
from the clipboard; and delete one of the player's own. Every blueprint of
the enabled packages has a tile in the props tray, the player's own first,
with its picture and its name on mouse-over; picking one holds it as a copy,
to turn, mirror and put down. A real landmark that ships as a blueprint
(the Vasco da Gama bridge) is the exception (issue #1665): it is never
put down by hand. It has one tile among the landmarks and none in the
blueprints row, and the assets that are its pieces have no tile of their
own. The tile is there from the date the landmark was built, on a map
that holds its real place. Picking it takes the camera there and shows
the whole where it stands in reality; a click opens its card, with its
picture, the build price its file holds and a build button, which alone
builds it. The city pays for its own (short of money, a loan is offered);
a landmark on the state's roads or railways is the state's to pay, and a
mayor asks the state for it from the card. One that already stands is
only gone to. A road is laid out for the traffic side of the
city it is put down in. A road whose cross-section cannot be built here (its
package is missing) or a piece this game does not know is left out, and the
hint says how many and why. The file format is in docs/MODDING.md
"Blueprint files"; the `blueprint` console command lists, saves, puts down
and deletes them (docs/COMMANDS.md).

Not yet in copies and blueprints: zoned land and the buildings that grew on
it (an M15 issue), transit lines and their stops, service buildings'
extension wings, track electrification, and red marks on the ghost where a
piece would be refused.

Placed assets are
saved (section `assets.placed`) with their full id; a save opened without
the package keeps them, hidden, until it is back.

**Traffic draws package vehicles** of the agent's role (above) that fit the
lane space the agent takes (its length, plus 10 % and 0.5 m), picked from the
agent's id, so a car looks the same for its whole trip; the front of the
model is at the front of the agent.

**Dates: the calendar gates what can be built and ordered**
(`AssetAvailability`). On a game date an asset is offered only when its
`available` date has come and its `discontinued` date has not. Dates
compare at the precision both share: `available = "1966"` is offered from
1 January 1966, `"1966-08"` from 1 August; `discontinued = "1990"` is no
longer offered from 1 January 1990. An asset without dates is always
offered. The calendar gates:

- zoned growth: only offered models grow on new plots (filtered once a day);
  plot widths are still laid out from every model, so the plots of a street
  do not move when a model comes or goes;
- the props menu (and its first prop), the prop presets of parallel strands,
  the `prop` console command and `PlaceAssetsCommand` itself, which refuses
  an asset not offered today (`Placed = -4`); so a new game on a real map
  started before a landmark existed does not place it;
- vehicle orders: a line's vehicle cards list only types whose model (and
  middle cars' model) is offered, besides the one it runs; choosing another
  type, a new line's first vehicle and ordering more vehicles of a model no
  longer made are refused (`TransitVehicleCatalog.Offered`, `TransportEditor`).

What already stands or runs stays: buildings, placed props and vehicles are
never removed or changed by their dates, and a line keeps its discontinued
vehicles until the player picks another. Traffic still draws every vehicle
model of its role (households' cars are not ordered by the player).
Rules plug in as `IAssetDateRule`s with `AssetAvailability.AddRule`: the
first rule with a say (`Allow` or `Deny`) decides, else the dates do. Rules
judge from the asset, the date and saved game state only, so every machine
agrees. The game's own rule is `AssetDateOverrides.Game` (below); an
achievement's lock on what it unlocks (`AchievementAssetRule`,
[ACHIEVEMENTS.md](ACHIEVEMENTS.md)) comes after it.

### Overriding dates

An override offers or withholds assets whatever their dates
(`Core/Assets/AssetDateOverrides.cs`, issue #83). Each names its assets and
says what applies to them:

| Assets | Meaning |
| --- | --- |
| `"package/asset"` | one asset, by full id |
| `"package/*"` | every asset of a package |
| `"*"` | every asset (the cheat only) |

| Value | Meaning |
| --- | --- |
| `"always"` | offered whatever its dates |
| `"never"` | not offered |
| `"1950..1990"`, `"1950-03.."`, `"..2030"` | offered between these dates; a side left out keeps the asset's own date. Dates are written as in asset.toml and compare the same way |

**Who may say what, and who decides.** Five sources, in the order they
decide (the first that covers an asset and has a say wins; within a source,
one asset before its package, then by source id):

| Order | Source | Says | Set by | Lifetime |
| --- | --- | --- | --- | --- |
| 1 | **Policy** | `always` or `never` for assets or packages: a ban on diesel buses, keeping a model in production | `SetAssetDateOverridesCommand` / `RemoveAssetDateOverridesCommand` (source `Policy`, the policy's id) when a policy is enacted or repealed | game state, saved |
| 2 | **Cheat** | `"*" = "always"`: every asset at any date | the `AnyEraAssets` cheat (`any_era_assets` in `allows_cheats`), chosen when the game starts | follows the setup (`core.game`) |
| 3 | **Scenario** | anything for assets or packages | the scenario's `asset_dates` table (docs/RULESETS.md), in force from its first day | game state, saved |
| 4 | **Mod** | anything for assets or packages, its own or another package's | the package's `[asset_dates]` table in mod.toml | follows the loaded packages (pinned by the save) |
| 5 | **Achievement** | grants only: `always` or dates; where its dates would withhold, it has no say | the achievement's `asset_dates` list, once the game has the achievement (`GameSetup.Achievements`: the profile's when the game started, plus those earned in it) | follows the setup (`core.game`) |

So a ban the city enacted holds even with the cheat; the cheat beats the
scenario's settings (that is what cheats are for, and they turn achievements
off); a scenario's settings beat installed mods; an achievement only ever
brings an asset in earlier or keeps it longer. Anything another source
offers (the cheat included) also lifts an achievement's lock on that asset,
since the overrides come first.

```toml
# mod.toml of a package that keeps the Routemaster in production and brings in trams early
[asset_dates]
"core.europe-vehicles/routemaster" = "..2030"
"tiago.trams/*" = "1890.."
```

```lua
-- a scenario
asset_dates = {
  ["core.europe-vehicles/diesel-bus"] = "never",
  ["core.landmarks/expo-tower"] = "always",
}
```

```toml
# an achievement
[tram-fan]
name = "Tram fan"
condition = "population >= 10_000"
asset_dates = ["tiago.trams/heritage-car = 1880.."]
```

Broken entries are left out and reported (a package's with the asset
errors; a scenario's stops the scenario loading).

**Lifecycle.** `GameContent.StartGame` (a new or loaded game) calls
`AssetDateOverrides.BeginGame`: every rule of the last game goes, the
game's override rule is put in force and the packages' tables are read.
The cheat's and achievements' overrides follow `GameSetup.Current` and
`AchievementCatalog.Current` by themselves (`SyncDerived`, checked before
each judgement). A scenario's are set when it starts; policies' by command.
Leaving for the menu calls `EndGame`, which drops every rule and override.
Section `assets.dates` (`Core/Saving/AssetDateSaveSection.cs`) saves the
policy and scenario overrides; the others are derived again on loading.
Every change bumps `AssetAvailability.Version`, so cached lists (zoned
growth, the props menu) refilter. `AssetAvailability.WhyNot` gives the moved
date when an override's dates withhold an asset.

**Policies** (issue #318): a city-wide policy with `asset_dates` lines
issues `SetAssetDateOverridesCommand(Policy, id, lines)` when enacted and
`RemoveAssetDateOverridesCommand` when repealed (docs/POLITICS.md "Policies"). The console
and the UI do not list overrides yet.

**For other systems** (car parks, depots, stations): `AssetModels.Draw(fullId
or key, position, yaw)` draws any asset's model for the frame and returns
false until it has loaded; `AssetModels.YawOf(forward)` turns a ground
direction into the yaw that faces the model's front along it;
`AssetCatalog.Current.Find(fullId)` gives its definition. A view with many
instances that stand still (grown buildings, masts, signals) keeps them in a
`ModelSet` instead (#555): `Add` them when they change, `Draw(pose)` each
frame; the set works out its still parts' matrices once, in batches of one
map chunk (`AssetModels.ChunkSize`, 256 m), rebuilt by itself when a model
loads, and poses only moving parts and living effects each frame (an
instance's tag picks its own pose, a building's shutters by its firm's
hours). Assets with seasonal looks are drawn whole each frame. Everything
drawn, queued or cached, is batched by chunk and a batch out of every
camera's view, widened by three times its height (at most 600 m) for the
shadows it casts, is skipped; Unity culls the rest by their tight bounds.

## Checks

`AssetChecks.Run` is the one list of rules; the editor shows it and refuses
to pack with errors, and the game can run it when loading packages.

| Code | Error when | Warning when |
| --- | --- | --- |
| `units` | The model is over 1 200 m or under 2 m (0.3 m for a prop): the editor names the units that would make it real | |
| `size` | The declared size differs from the measured one by more than 5 cm (or 1 %) | |
| `ground` | The whole model is below ground | It floats more than 25 cm above ground (a note when it reaches below ground, like a modelled basement) |
| `origin` | | The origin is not in the middle of the footprint |
| `storeys` | Fewer than 1 | Under 2.4 m a storey, or over 9 m for ordinary buildings (props are not judged) |
| `capacity` | Negative | Homes under 20 m², jobs under 5 m², or a growable building with nobody in it |
| `zones` | A growable type with no zone, or an unknown zone | |
| `underground` | Under 1 m deep (0.3 m for a prop's footing or roots), too shallow for its basement levels, or shallower than the model reaches below ground | |
| `footprint` | Fewer than 3 corners, or no area (under 1 m², or 0.05 m² for props and utilities such as poles) | Covers under half the building (not judged for props and utilities, which spread wider than their footing), or reaches over 20 m beyond it |
| `foundations` | A size, depth or heading that cannot be, more than 256, or any on a prop | Reaches over 60 m beyond the asset |
| `name_units` | | The name writes a figure with a unit the game cannot read (knots, tonnes, areas, acres...). Lengths (m, km, cm, mm, in, ft, yd, mi) are written in the player's units, and speeds stay as written (a sign's face); see "Units in names" below |
| `extension` | The model needs a glTF extension the game cannot load (Draco, Basis, meshopt compression) | |
| `files` | A `.gltf` refers to a file that is not next to it | |
| `triangles` | | Over 500 000 triangles |
| `picture` | | The named `picture` is missing, not a PNG or JPEG, not square, outside 64 to 512 pixels a side or over 256 KB (the game renders one instead; `AssetPictures.Check`, run with the package checks) |
| `transport` | Negative spaces, levels or bays, or parking spaces on no level | Under 20 m² of floor a parking space, under 45 m² a bus bay, or under 135 m² a tram bay |
| `landmark` | A unique growable building or vehicle | |
| `dates` | (an unreadable `available` or `discontinued` stops the file loading) | `discontinued` is before `available` |
| `location` | Latitude or longitude off the Earth, a heading outside 0 to 360, or a vehicle with a location | A location on an asset that is not unique |
| `broadcast` | Negative figures, no antenna height, no service, or a service with no range | Antennas above the model's top, or a range beyond the radio horizon from a 500 m hill |
| `vehicle` | A vehicle with no mode (an unreadable file), a top speed outside 1 to 1 200 km/h, or negative passengers, cargo or other figures | |
| `vehicle-capacity`, `vehicle-performance`, `vehicle-energy`, `vehicle-costs` | Implausible or inconsistent vehicle figures (see "Vehicles" above); a source the mode cannot use or a hybrid without a second source is an error | |
| `manifest` | The manifest would not load (id, version, ranges), uses the `core.` prefix, conflicts with itself or lists a package twice | |

**Units in names** (issue #776). A name is the package's own text, so a
figure in it is in the author's units ("Rail station, 160 m platform"). The
game writes the lengths in a name in the player's units
(`NameUnits.Convert`: m, km, cm, mm, in, ft, yd and mi; a figure already in
the player's units is left as written, so nothing is rounded for a metric
author's metric player). Speeds (km/h, mph) stay as written: a sign's name
says what its face reads. A unit the game cannot read (knots, tonnes, areas)
stays as written and is warned about: by the `name_units` check above, and as
a `warning:` line in the package check's log (`ModVerification`, which does
not fail for it). The tool hints for props, services and transport
facilities and the opening ceremonies show names so
(`NameUnits.Shown`). Not yet: other places that show a package's names (the
lists, lines panels and the console) write them as they are, and the
transport facilities file (`facilities.toml`) is not read by the package
check.

## Worldwide content: the pack plan

**Planned, not built** (#920). This section describes where the shipped content is going.
The sections after it describe the packs as they are today.

Today the base content is the 16 `core.europe-*` packs. Country rolling stock is in
`core.vehicles-<country>`, and landmarks are in the `core.landmarks-*` packs. Growables, props
and vehicles come from every loaded pack, so a Tokyo map grows Dutch canal houses. No
`asset.toml` says which region it belongs to.

The plan splits the content into three layers:

- **A neutral base** that plays anywhere on its own.
- **Region packs** that add assets and swap the look of base assets.
- **Personal and community packages** in git repositories, published through
  `opensquare-content`.

The 8 Dec 2026 audit found that about half of the 819 assets were already neutral (utility
works, ports, airports, construction, underground, depots, cable cars and most vehicles). About
a sixth were European in style: housing, street-furniture details, trees, signs, the signal box
and the station buildings. The rest were tied to one country.

### What is built (#962)

Points 2 to 5 below are built. No pack ships a region look yet: the engine draws them, and the
packs that move the European designs out of the base (wave 2) will bring the first.

- **Tags.** An `asset.toml` may say `regions = ["north-america"]` and, to narrow further,
  `countries = ["US", "CA"]` (ISO 3166 codes). The region ids are `europe`, `north-america`,
  `latin-america`, `east-asia`, `south-east-asia`, `south-asia`, `middle-east`, `africa` and
  `oceania`. An unknown or repeated id is an error. An asset with no `regions` shows everywhere.
  `countries` narrows only on a real map, whose country is known.
- **Where each place is.** `core.regions` holds `world-regions/places.toml`: the countries of each
  region, then boxes of latitude and longitude for places with no country (the first box that
  holds the point wins). Turkey and Cyprus are in both `europe` and `middle-east`.
- **The active regions.** A real map takes its place's regions. Failing that, the ruleset's
  `region` is used, then the regions of the ruleset's `country`. An invented map with none of
  these gets every region. Only a sandbox game may add regions (the new-game page, the `regions`
  console command, `-osallregions`). The game saves its regions in the `core.regions` section.
- **Region looks.** An asset with `look_of` is drawn in place of the asset it names; see "Region
  looks" below.
- **Styles finer than a region.** `core.regions` also holds `world-regions/styles.toml`: the building
  tradition of Europe's countries, time zones and boxes (the Low Countries). Everywhere else a place
  builds in its region's own style, so Lima and Monterrey are Latin American and no `America/*` time
  zone counts as North America by itself.
- **Sign conventions** are `signs/*.toml` in a package: `vienna`, `us` and `uk` in `core.europe-signs`. The
  region kit in force picks one, or has signs of its own (MODDING.md, "Sign conventions").
- **Region first.** Where some regions are active, growth, traffic and the AI's services pick the
  active regions' own models before untagged ones. Models of other regions never show: not in
  menus, growth, traffic or the bought rolling stock. A service type or a transport tool whose
  buildings are all of other regions is hidden or greyed out.
- **The shared writers** (`europe_starter.asset_toml`, `europe_city.asset`, `europe_blocks.block`,
  `europe_vehicles.vehicle`, `country_vehicles.vehicle_toml`) take optional `regions=` and
  `countries=` arguments. Country rolling stock is tagged by region. The UK and French buses are
  narrowed to `GB` and `FR`.

### Principles

1. **The base is neutral and complete.** Every model that code names points at a base pack.
   A game with only the base draws everything.
2. **Region packs swap looks and add.**
   - **Swap.** A region asset says `look_of = "<base full id>"` and `region = "<region>"`.
     Where its region is active it is drawn in place of the base asset. Saves keep the base
     asset's key, as they do for seasonal looks (`variant_of`) and left-hand (`-lh`) models.
     This is presentation only, so the simulation never sees which look is drawn.
   - **Add.** Growables, props and vehicles tagged `regions = ["north-america"]` enter the menus
     and growth only where one of their regions is active.
3. **The active region** comes from these sources, in this order:
   1. The map's real place: `BuildingStyles.RegionAt`, turned into a region table in a package.
   2. Otherwise, the ruleset's new `region` field, next to `country`.
   3. Otherwise, the player's choice on the new-game page.

   Several regions may be active at once.
4. **Region packs are always loaded.** Menus and growth show only the active regions' assets.
   A sandbox switch shows every region.
5. **Sign conventions are data.** `core.signs` is the Vienna Convention set, the international
   default. MUTCD, Japanese, Chinese and the other conventions come in region packs.
   - A `signs/*.toml` names a convention, its units and its model prefixes.
   - The region picks the convention. The display units only break a tie.
   - This replaced the code list in `SpeedSignStyles`, which picked signs by the player's units.

### Base packs

The base keeps today's split into themed packs, under neutral names. The new names avoid
`core.transport`, `core.roads`, `core.utilities` and `core.creatures`, which are data packs
already.

| Base pack | From | Content |
|---|---|---|
| `core.city` | europe-city, -starter, -workplaces, -blocks (neutral parts) | Office blocks and towers, villas, business parks, point and slab blocks, retail, petrol and EV stations, hotels, warehouses and industry, farm sheds and silos |
| `core.services` | europe-services, the services in europe-city, the europe-waste plants | Hospitals, clinics, schools, university, fire, police, ambulance, prisons, library, sports, places of worship, crematorium, civil protection, waste plants |
| `core.street` | Props from europe-starter and europe-city, europe-waste's street bins | LED lamp column, bench, bollard, cycle stands, litter and wheelie bins, bus shelter, kiosk, planter, statue, fountain, traffic signal |
| `core.parks` | europe-parks (neutral parts) | Pitches, courts, skate park, pond, playground, picnic, whole parks |
| `core.nature` | Trees from starter, city and parks; new species | Trees, hedges and shrubs tagged by climate (wild animals are in `core.wildlife`, not drawn yet) |
| `core.people` | europe-people | As is |
| `core.signs` | europe-signs | The Vienna Convention set, with its `-lh` variants |
| `core.railways` | europe-railways (neutral parts) | Buffer stop, sidings, goods shed, depot, footbridge, colour-light signals, gantry, tram signal heads by region and the tram points indicator (#1259) |
| `core.catenary` | europe-catenary | Generic AC and DC masts, tram and trolleybus poles; later one family per power system |
| `core.transit` | europe-transit (neutral parts) | Stops, BRT, depots, metro entrances, cable cars, monorail, maglev, tube, platforms |
| `core.ports`, `core.airports` | europe-ports, europe-airports | Renamed only |
| `core.networks` | europe-utilities, -underground, the poles and pylons in starter | Utility works, pylons, poles, chambers, pipes |
| `core.construction` | europe-construction | Renamed only |
| `core.vehicles` | europe-vehicles (neutral parts) | Cars, vans, lorries, buses, coaches, generic trains and wagons, trams, ships, aircraft |
| `core.vehicles-airport` | (new, neutral parts) | Airport ground support vehicles with electric versions (#1425) |

These stay as they are:

- **Country rolling stock and landmarks** stay in their own packs. Each manifest declares its
  region (`region = "europe"`), so a map can prefer it.
- **Landmarks are unique and located,** so they need no gating by region.

### Region packs

Region kits (#771) are separate from these asset packs: a `regions/<id>.toml` in any package bundles a region's units, signs, markings, currency, building tradition, culture of names and the packages it needs. `core.kit-us` is the first. See MODDING.md, "Region kits and names per culture".

There are nine regions:

| Region pack | Covers |
|---|---|
| `core.region-europe` | Europe |
| `core.region-north-america` | North America |
| `core.region-latin-america` | Latin America (built in wave 15: see "Latin America" below) |
| `core.region-east-asia` | East Asia |
| `core.region-south-east-asia` | South-East Asia |
| `core.region-south-asia` | South Asia |
| `core.region-middle-east` | The Middle East, with North Africa: built, see below |
| `core.region-africa` | Sub-Saharan Africa (built in wave 15, see "`core.region-africa`" below) |
| `core.region-oceania` | Oceania: built (#974), see "The Oceania pack" below |

**Built:** `core.region-south-asia` (#971, wave 15), see "South Asia: `core.region-south-asia`" below.

Europe stays one region. The finer European styles of `BuildingRegion` (Iberian, British,
Nordic and so on) remain looks within it.

**What each region pack holds:**

- **`core.region-europe`** holds today's European look, with no new models (the gap-filling models of
  the east and north are in `core.region-europe-extra`, below):
  - housing: canal houses, terraces, Haussmann blocks, Georgian townhouses, polykatoikia,
    chalets, Nordic houses, perimeter and courtyard blocks, Lisbon terraces, corner pubs;
  - street furniture: the heritage lamp, the advertising column, the pillar box, EU waste
    colours, the pharmacy cross, hydrants;
  - railways: the station buildings, the signal box, the level-crossing look;
  - EU emergency liveries, pylon looks, the olive mill and winery, calçada paving.
- **`core.region-north-america`** is built (wave 15, #965; see "The North American region pack"
  below). It was first because US speed
  signs, US rolling stock and a North American building region already exist. It needs:
  - the MUTCD sign set (stop, yield, one-way, diamond warnings, regulatory signs);
  - yellow centre lines, which needs a palette of road markings per region;
  - detached houses, strip malls, garden apartments and big-box stores;
  - a school bus, a pickup, a US fire engine and police;
  - cobra-head lamps, wooden H-frame poles and pole-top transformers;
  - 12 and 25 kV 60 Hz catenary.
- **The other seven** follow, at about 40 to 60 models each. The audit lists each region's
  first needs. Two of those needs are engine work:
  - Latin America needed `BuildingStyles.RegionOfZone` to stop mapping every `America/*` zone to
    North America: done (#962).
  - Several regions need new rail gauges in `RailRules`: 1520, 1600 and 1676 mm.

### The Oceania pack

`core.region-oceania` (#974, wave 15) holds 113 generic models in the look of Australia, New Zealand
and the Pacific islands. Every model is tagged `regions = ["oceania"]`, and `countries = [...]` where it is
truly one country's. None carries a real operator's name, livery or logo. `Tools/assets/region_oceania.py`
writes the pack, and `Tools/assets/check_generated.py` checks it. It reuses the vehicle builders of
`country_vehicles.py` and the building builders of `europe_city.py`, and edits neither.

| Kind | Models |
|---|---|
| Long-distance and regional rail | A 160 km/h diesel high-speed set, an outback train and a scenic train with their coaches, two regional railcars (1435 and 1067 mm) |
| Commuter and metro | A double-deck suburban EMU (1435 mm, 1.5 kV DC), a 1600 mm broad-gauge EMU, a 1067 mm 25 kV EMU, a driverless metro |
| Freight | Heavy, broad-gauge and 1067 mm diesel locomotives, a 1067 mm electric locomotive, a shunter, and grain, coal, fuel, container, open, log, cattle and sheep wagons |
| Trams and buses | A low-floor tram, a light-rail vehicle, and left-hand city, articulated and double-deck buses |
| Road vehicles | Cars, utes, dual cabs, taxis, motorbikes, vans, lorries, a B-double, a stock truck, a livestock semi-trailer and road train, and the fire, police, ambulance, tow, refuse, school and touring-coach vehicles |
| Homes | Queenslander, weatherboard bungalow, brick-veneer home, split-level, Pacific fale compound, terraces, flats, slab block, podium apartments |
| High-rise | Three residential towers (the `residential_tower` zone) and two office towers (the `business_district` zone) at their real heights, up to 176 m; they grow on plots of 40 to 90 m |
| Commercial, mixed and industrial | Milk bar, awning shops, corner pub, roadhouse, shopping centre, big-shed store, offices, shop-top terraces, tilt-slab units, distribution centre, sugar mill, sawmill |
| Services | Primary and secondary schools, clinic, base hospital, police, fire, two churches, produce market, town hall |
| Farm and street | Woolshed, homestead, lamp, utility pole, bus shelter, bins, stall, hydrant marker, rainwater tank, windmill, wildlife sign, jacaranda and pohutukawa |

Three kits (`regions/au.toml`, `nz.toml`, `pacific.toml`) set metric units, left-hand traffic (right-hand
in Vanuatu, Palau, Micronesia and the Marshall Islands: `traffic_exceptions` of the Pacific kit; Norfolk Island is in the Australian kit, Tokelau and Pitcairn in the Pacific one, #1713), white centre
lines, a currency, the building tradition `Oceania`, a picture, and a `[models]` table that swaps the street
lamp and distribution pole for the pack's own. Three cultures of names (`names/au.toml`, `nz.toml`,
`pacific.toml`) and `services/oceania.lua` (ten service types in the existing categories) go with them. The
Vienna-style speed signs already serve the three kits. `default.lua` has a `new_zealand` rail region
(1067 mm main and commuter lines, standard gauge offered), and Australia now offers 1067 mm too.

**Livestock** (#1365). `oc-cattle-wagon` is Queensland's 1067 mm bogie wagon for 20 cattle (13.23 m, 14 t, 1977-2000),
`oc-cattle-wagon-1600` Victoria's four-wheeler (6 t, 1897-1985) and `oc-sheep-wagon` New Zealand's two-deck
four-wheeler for 60 sheep (1940-1980). By road, `oc-stock-truck` (four axles, two decks, 11 t) and
`oc-livestock-semi` (12.5 m of deck, 24 t) are as long as the game's rigid and articulated deliveries. The 54 m
`oc-road-train` carries livestock alone and is too long for any delivery, so none is drawn as one. The script names the
sources and what is an estimate.

### `core.region-africa`

Sub-Saharan Africa (issues #973 and #779), generated by `Tools/assets/region_africa.py`: 113 generic models after local designs,
none a real operator's livery or a copy of a real building. Every model carries `regions = ["africa"]`, so it grows and is offered
where the region is active; a few carry `countries` as well (the mud-brick mosque is for the Sahel and the Gulf of Guinea).

| Group | Models |
|---|---|
| Rail (24) | Cape-gauge (1067 mm) 3 kV DC electric locomotive with a long-distance coach, suburban electric unit and regional diesel railcar; a metre-gauge (1000 mm) suburban railcar; standard-gauge (1435 mm) diesel locomotive and coach, intercity and airport express units; heavy-haul 25 kV, 3 kV, diesel and shunting locomotives; container, covered, open, hopper, tank and ore wagons, and livestock wagons for the Cape and the metre gauge |
| Trams and light rail (3) | Classic tram, low-floor tram, standard-gauge light rail vehicle |
| Buses (10) | City bus and bus-rapid-transit articulated bus, painted midibus, intercity coach, minibus taxi; every bus with doors has a `-lh` twin for the left-hand countries |
| Road vehicles (23) | Small cars, hatchbacks, saloons, SUVs, people carriers and pick-ups (bakkies), taxi cars, boda-boda motorbike taxis, three-wheeled kekes, vans, box, flatbed, container and livestock lorries, an articulated lorry, a tanker, a refuse truck, a tractor, a recovery truck, an ambulance, a fire engine and a police pick-up |
| Housing (12) | Low density: face-brick bungalow, Swahili house, round-house homestead, self-built house. Medium: compound rooms, townhouse cluster, maisonettes. High: walk-up block, estate slab, 14-storey block, and two towers of 105 and 79 m |
| Shops and offices (11) | Lock-up shops, general store, neighbourhood mall, shopping centre, hotel, department store, offices of six to eight storeys, and towers of 30 and 45 storeys (118 and 180 m) |
| Mixed use (4) | Shophouse row, colonial arcade block, flats over lock-ups, courtyard shophouses |
| Industry (4) | Warehouse, jua-kali workshops, agro-processing plant, light factory |
| Services (10) | Primary and secondary schools, clinic, district hospital, police station, fire station, hall church, mud-brick mosque, covered market, town hall |
| Farms (2) | Farmstead with windpump, granaries and cattle kraal |
| Street (10) | Solar street light, pole with transformer, taxi rank shelter, steel bin, bench, container kiosk, market stall, standpipe, baobab and umbrella thorn |

- **Towers at real height.** `af-residential-tower-32`, `af-point-tower-24`, `af-office-tower-30` and `af-glass-tower-45`
  stand 79 to 197 m, above what today's zones allow (residential 60 m, commercial 25 m). The generator skips the fit check for them;
  they grow once the high-rise zones of #962 exist. Every other growing model is checked against the default plots by the
  generator, which refuses one that fits none.
- **Kits.** `regions/africa.toml` is the region's own kit, and lists the countries with no kit of their own that drive on the
  left (#1713: Botswana, Eswatini, Lesotho, Malawi, Mauritius, Mozambique, Namibia, Saint Helena, Seychelles, Zambia, Zimbabwe); `za`, `ng`, `ke`, `gh`, `et`, `tz`, `ug` and `sn` give each country its
  currency, its name culture and its driving side (`traffic`: left in South Africa, Kenya, Tanzania and Uganda). Each kit's `[models]`
  replaces the game's street light and distribution pole with the pack's solar light and transformer pole.
- **Names.** `names/` holds invented Yoruba, Swahili, Zulu, Akan and Amharic cultures in Latin letters.
- **Services.** `services/africa.lua` offers the region's schools, clinic, hospital, police, fire, worship and town-hall types in the
  shared categories; their vehicles are the pack's ambulance, police pick-up and fire engine.
- **Livestock** (#1365). `af-livestock-wagon` has the sizes, the empty mass and the first year (1971) of South Africa's livestock wagon
  GZ-10; 17 cattle fill its floor. `af-livestock-wagon-metre` is after the wagons with two compartments for up to 30 cows with which
  Kenya's railway took up cattle again in 2021; its sizes are estimates. `af-livestock-lorry` is an ordinary lorry with a slatted
  body open above and no ramp, as at Kenya's cattle markets. The sources stand beside each in the generator.
- **Dates.** The dates are in `region_africa.py` (the `available` of each model), not in `asset_dates.py`.
#### `core.region-east-asia` (#969)

East Asia: China, Japan, Korea north and south, Taiwan, Mongolia, Hong Kong and Macau.
`Tools/assets/region_east_asia.py` writes the pack, with its helper modules
`region_east_asia_buildings.py`, `region_east_asia_signs.py`, `region_east_asia_vehicles.py`
and `region_east_asia_data.py`. Every asset carries `regions = ["east-asia"]`; a model of one
country or a few also carries `countries`. Every model is generic: no real building, firm,
operator or brand.

- **Homes, low density:** a Japanese suburban house, a narrow three-storey house, a hanok, a
  Chinese village house and a two-storey timber block of flats (apāto).
- **Homes, medium and high density:** a Chinese walk-up, danchi flats of four and eleven
  storeys, a small mansion block, a Korean villa block, a Korean apartment slab of 15 storeys
  and a twin-wing block of 16.
- **Towers, at real height:** a podium tower of 40 storeys (123 m), a Korean tower (107 m) and
  a Chinese estate tower (106 m) for `residential_tower`; an office tower (214 m) and a mall
  with a tower (142 m) for `business_district`. Each lists its zone group (residential or
  commercial), since an asset's zones are groups.
- **Shops and offices:** a convenience store, a roadside restaurant, an amusement hall, a
  petrol station, a multi-tenant shop building (zakkyo), a department store, a covered market,
  small and mid-size offices and a business hotel.
- **Mixed use:** an arcade shophouse (qilou), a shop with a home above, a Korean sangga and a
  Chinese street block of shops under flats.
- **Works and farms:** a neighbourhood workshop, an electronics plant, a ramped logistics
  centre, a steel and chemicals works, a farmhouse and plastic greenhouses.
- **Public services** (`services/east-asia.lua`, the region's own types): primary and
  secondary schools, a doctors' clinic, a general hospital, a police box, a fire station, a
  ward office, a shrine and a Buddhist temple.
- **Street furniture:** a street light, a concrete utility pole, a bus shelter, vending
  machines, recycling bins, a bench, a food stall and a hydrant.
- **Road signs:** Japan's speed limits (blue figures, 20 to 120 km/h), 止まれ, 徐行, the
  pedestrian crossing and three diamond warnings; China's 停 octagon, 让, four warning
  triangles, no horn and the crossing. The characters are drawn from strokes, as they read
  from the front: a sign's face is never mirrored for the game's negated X (#1504).
- **Vehicles (59):** a 25 kV 60 Hz high-speed train, intercity, tilting, commuter and private
  railway EMUs, a DMU, a third-rail metro, a light metro, electric and diesel freight
  locomotives, a 1520 mm diesel for Mongolia, a shunter and five wagon types; a classic tram,
  a three-section LRT and a battery tram; six buses, each with a `-lh` twin for left-hand
  traffic; kei cars and trucks, saloons, taxis, scooters, a cargo tricycle, vans, lorries and
  the emergency and refuse vehicles.
- **Livestock** (#1365): `ea-cattle-wagon` is China's J6 of 1986 (two decks, 24.6 t empty, 16.6 t of load, a room for the
  attendants; its length is that of the car carriers made from such wagons), `ea-cattle-wagon-1067` Japan's four-wheeled KA 3000
  for 15 beef cattle (8.2 m, 1954 to 1977). `ea-livestock-lorry` and `ea-livestock-artic` have the sizes and the empty masses of a
  Chinese 9.74 m lorry and a 13 m semi-trailer and carry what stands on their floors, 6.2 and 23 t. Each is for its own
  country; the rest of the region has the base game's. The sources and the estimates stand beside each in the generator.
- **Region kits:** `regions/east-asia.toml` (the region's own, no countries), `jp.toml`,
  `cn.toml`, `kr.toml`, `tw.toml`, `mn.toml` and `hk.toml` (Hong Kong and Macau): traffic side,
  `[models]`, currency, centre-line colour, culture and Japan's speed signs. The name cultures `zh`, `ko`, `zh-tw`, `mn` and `zh-hk` are in the pack's `names/`.
### South-East Asia (`core.region-south-east-asia`, #970)

Written by `Tools/assets/region_south_east_asia.py`: 112 generic models inspired by the designs of the ASEAN
countries and Timor-Leste, with no operator's livery, logo or name. Every asset carries
`regions = ["south-east-asia"]`, and `countries = [...]` where a model is truly national (the tuk-tuk, the
songthaew, the jeepney, the Vietnamese tube house, the Filipino bahay na bato, the wat).

- **Homes (14).** Stilt house, colonial bungalow, semi-detached house, bahay na bato, tube house, link
  terrace, walk-up flats, townhome, slab block, rusun block, mid-rise condominium, and three residential
  towers (35 to 50 storeys, 95 to 200 m).
- **Shops, offices and mixed use (17).** Kopitiam, wet market, minimart, hawker centre, shopping mall,
  business hotel, electronics plaza, office block, science park, two office towers (up to 244 m), shophouse,
  ruko, tube shop and podium flats.
- **Industry and farms (6).** Factory shed, electronics plant, logistics warehouse, palm-oil mill, paddy
  farmstead and plantation lodge.
- **Services (10, no zones).** Primary and secondary schools, health post, hospital, police post, fire
  station, wat, masjid, church and town hall, registered as service types in `services/south-east-asia.lua`.
- **Street (9).** Lamp, utility pole with wires, bus stop, bin, bench, food cart, spirit shrine, coconut
  palm and rain tree.
- **Rail (21).** Metre-gauge (1000 mm) diesel and electric intercity, commuter and regional trains, 1067 mm
  commuter stock, standard-gauge high-speed, metro and light-rail cars, and freight: locomotives, shunter and
  seven wagons, with a sugar-cane wagon and a cattle wagon.
- **Trams (3), buses and shared taxis (8), road vehicles (26).** City and BRT buses for both road sides
  (`-lh`), angkot, songthaew, jeepney, double-deck coach; cars, taxi, tuk-tuk, bajaj, sidecar tricycle,
  cyclo, motorbike, scooter, vans, lorries, cattle lorry, container lorry, tanker, refuse lorry, tow truck, fire engine,
  police car, ambulance and hand tractor.
- **Livestock** (#1365). `sea-cattle-wagon` (metre gauge, 16 head, 7.2 t) and `sea-cattle-lorry` (a ten-wheeler with a teak cage open to
  the sky, 14 head, 5.6 t) are typical ones and all their figures estimates: no source with a real wagon's sizes was found.

The towers grow in the default ruleset's high-rise zones: the residential ones in `residential_tower` (200 m) and the
office ones in `business_district` (350 m), which the generator checks against those zones' limits.

`core.kit-south-east-asia` holds one region kit for each of the eleven countries
(`regions/th.toml`, `my`, `sg`, `id`, `vn`, `ph`, `kh`, `la`, `mm`, `bn`, `tl`): metric units, round
limit signs, the world region (`region = "south-east-asia"`) and its new-game picture (the shophouse), the
side the traffic keeps (`traffic = "left"` for TH, MY, SG, ID, BN and TL), the `[models]` table (the
region's street lamp and utility pole), the `SouthEastAsia` building tradition, local currencies and a
names culture. The pack's `names/` holds four cultures: Thai (`th`), Malay and Indonesian
(`ms`), Vietnamese (`vi`) and Filipino (`fil`).

### Nature

`core.nature` is one base pack:

- Each tree carries `climates = [...]`, the climate types it grows in (`ClimateCatalog`'s seven,
  #595). The map's climate picks the species.
- Species of one world region are here too, with `regions`; the region packs of wave 15 brought seven of their own.
- **The first new species** fill the missing climates: tropical, desert, boreal, eucalyptus,
  bamboo and shrubs.
- **Animals**: the models are made ("Wildlife" below); drawing them in the world, birds
  then livestock in fields, with simple motion, comes later.

### Renamed ids

Saves store each asset as the FNV-1a hash of `<package>/<asset>` (`AssetCatalog.KeyOf`), so
the move would change every key. Old ids are kept for good, in two ways:

- **Package `replaces`** (built, #921; see MODDING.md "Replaces"). Each new base or region pack
  lists the `core.europe-*` packs it takes assets from.
- **Asset `aliases`** (to build). An asset key `aliases = ["core.europe-starter/tree-plane"]` in
  `asset.toml`:
  - It points the old key and full id at the new asset, through `AssetCatalog.AddAlias`. It is
    checked before `replaces`.
  - It is needed where an asset changes its short id, or moves to a package that does not
    replace its old one.
  - A generator writes the aliases from one table, `Tools/assets/renames.toml`.
  - The checks refuse an alias that equals a live id.
- **Duplicated short ids** need one survivor each, with the other made its alias. Seven exist
  today: fountain, picnic-table, playground, tree-lime, tree-olive, heliport and water-tower.
- **Transit line vehicle types** keep their short ids. The `~n` numbers given to base vehicles
  are frozen, so a new load order cannot swap two types.
- **Translations:** English msgids do not change, so Weblate keeps its work.
- **A save-compatibility test** loads a save made before the move and expects no missing assets.

### Personal and community packages

- **One git repository may hold several packages** (`packages.toml`, #921; see MODDING.md).
- **Private.** `tiagoagueda-opensquare-mods` stays private. It holds real operators' liveries
  and anything under terms that don't allow distribution.
- **Public.** Shareable packages go to `opensquare-content`, the game's default package
  repository:
  - They are released under MIT, as the game.
  - Each has a NOTICE saying it is unofficial and carries no logos.
  - The owner signs each package on their own machine with `ossign`. The signing key never
    goes to CI.
  - The private repository's CI checks each release and opens a pull request on
    opensquare-content, which the owner merges.
  - Nothing is published yet.
- **Graduating.** An experiment that moves into the base is rewritten as a `Tools/assets/`
  generator with a `core.*` id. Its old id becomes an alias.

### Waves

| Wave | Work |
|---|---|
| 1 | **Engine.** Asset `aliases`; the `region`, `regions` and `look_of` fields; choosing the active region (map, then ruleset, then player); sign conventions as data; the zone-to-region table as data, which fixes Latin America |
| 2 | **Rename and split, with no new models.** The generators write the base packs and `core.region-europe`. Code and content references are repointed, and the aliases are generated |
| 3 | **Nature.** Climate tags on trees, 15 to 20 new species, then the first animals |
| 4 | **`core.region-north-america`**, about 65 models |
| 5 and on | The other regions, about 40 to 60 models each, and the new rail gauges |
| Ongoing | Catenary masts per power-system family |

## Latin America (`core.region-latin-america`, #968, #779)

Wave 15's pack for Mexico, Central and South America and the Caribbean. It holds 112 generic
models drawn in the manner of the region's own designs (no operator's name, livery or logo, and no
real building copied), every one tagged `regions = ["latin-america"]`. It is written by
`Tools/assets/region_latin_america.py`, with the models in `region_latin_america_vehicles.py` and
`region_latin_america_buildings.py`.

| Group | Models |
|---|---|
| Homes, low | casa de laje, colonial patio house, concrete house, Caribbean criolla house, Andean adobe house |
| Homes, medium | informal hillside cluster, cortiço tenement, colonial sobrados, brick walk-up |
| Homes, high | pilotis block, multi-family slab (1950-1990), stepped rental block |
| Residential towers | three towers of 97 to 137 m for the high-rise zones |
| Shops and mixed | arcaded shops, corner pulpería, petrol station, tyre shop, shopping centre, shopping arcade, supermarket, municipal market, and four mixed-use blocks and shophouses |
| Offices | brise-soleil block, glass block, bank branch, and two office towers of 152 and 187 m |
| Industry | logistics shed, maquila factory, sugar mill, ore concentrator |
| Services | primary and secondary school, health centre, regional hospital, police station, fire station, colonial church, evangelical temple, town hall |
| Farms | hacienda, estancia with corral |
| Street furniture | lamp, pole with transformer, bus shelter, bin, bench, kiosk, hydrant, plaza bandstand |
| Rail, 20 | long-distance diesel loco and coach on 1676 mm, bi-mode intercity (1435), regional DMU (1000), commuter EMUs on 3 kV DC (1600) and 25 kV AC (1676), steel-wheel and rubber-tyred metros, heavy and metre-gauge diesels, shunter, and covered hopper, ore, tank, container, gondola, box, cane and cattle wagons (1676 and 1000 mm) |
| Trams, 3 | low-floor tram, heritage *bonde* on 1000 mm, light rail |
| Buses, 9 | city bus and its left-hand twin, microbus and its twin, articulated BRT bus, colectivo, school bus, double-deck coach, *chiva* |
| Road, 25 | cars, taxis, pickup, SUV, motorbike, scooter, mototaxi, vans, lorries up to a three-section bitrain, cattle truck and semi-trailer, tanker, refuse truck, fire engine, police car, ambulance, tow truck |

- **Towers** (3 residential, 2 office) name the zone groups `residential` and `commercial`, so they grow in
  the high-rise zones `residential_tower` (200 m) and `business_district` (350 m) at their real heights, not
  in the lower zones.
- **Growth check.** Every growable, towers included, must fit some plot of every zone group it lists under
  the default ruleset (the game's own `PackBuildings.TryFit`), or the generator stops. That is why
  the pasaje is three storeys in the mixed zone and the Copacabana block is a slim ten-storey slab.
- **Gauges and loading gauges.** 1676 mm stock fits the Indian loading gauge, 1600 mm stock the
  Irish one, and the heights count a raised pantograph. 1435 mm stock fits the standard gauge.
- **Kits.** `regions/` holds a kit for Mexico, Brazil, Argentina, Colombia, Chile and Peru, one for
  the rest of the mainland and Cuba (`latin-america`, with the Falkland Islands, which keep left:
  `traffic_exceptions`), and one for the Caribbean and Guianas that
  drive on the left (`caribbean-left`, `traffic = "left"`; Bermuda too, #1713). Each names `region = "latin-america"`,
  the building tradition `LatinAmerica`, its culture of names and the `[models]` the game places
  by itself (lamp and distribution pole; stop signs, give-way signs and the signal box stay the
  base's). They use the base's metric signs: the regional sign sets are wave 13's.
- **Names.** `names/` holds Mexican, Brazilian, Argentine, Colombian, Chilean and Peruvian
  cultures, in Spanish and Portuguese, with invented given names, family names, firms and districts.
- **Services.** `services/latin-america.lua` registers nine service types, each pointing at the
  region's own building and vehicle (`education.primary.latam`, `health.hospital.latam` and so on).
- **Livestock** (#1365). `lat-cattle-wagon` (1676 mm, 21 head, to 1993), `lat-cattle-wagon-metre` (15 head), and the
  open-topped lorries of Brazil, `lat-cattle-truck` (18 head, 9 t) and `lat-cattle-semi` (one deck of 30, 15 t). The heads
  of the lorries and of the broad-gauge wagon have a source, named in the script; the wagons are typical ones, their sizes estimates.
- **Left-hand twins.** `lat-city-bus-lh` and `lat-microbus-lh` carry `traffic_side = "left"`.

## `core.region-middle-east`: the Middle East and North Africa (#972)

Generated by `Tools/assets/region_middle_east.py` (the buildings, props and signs are drawn in
`region_middle_east_city.py`), from the parts of `country_vehicles.py`, `europe_vehicles.py`,
`europe_city.py` and `europe_signs.py`. 114 generic models inspired by the region's own designs, from
Morocco to Iran; no real make, operator, livery, logo or building is copied. Every asset is tagged
`regions = ["middle-east"]` (#962), so it is grown or offered only where the Middle East is active;
a few buildings also carry `countries` (the khan, the Hejazi rawshan house), which narrows them
to those countries. Traffic is on the right. The same script writes the package's four name
cultures (`names/`), its region service types (`services/middle-east.lua`) and `core.kit-middle-east`.

| Kind | Models |
|---|---|
| Trains | `me-cement-hopper`, `me-commuter-dd`, `me-commuter-emu`, `me-container-flat`, `me-covered-wagon`, `me-dmu`, `me-freight-diesel`, `me-freight-electric`, `me-gondola`, `me-hs-car`, `me-hs-end`, `me-intercity-coach`, `me-intercity-emu`, `me-intercity-loco`, `me-metro-car`, `me-metro-driverless`, `me-phosphate-hopper`, `me-shunter`, `me-sleeper-coach`, `me-tank-wagon` |
| Trams | `me-tram-classic`, `me-tram-lightrail`, `me-tram-lowfloor` |
| Buses | `me-articulated-bus`, `me-brt-bus`, `me-city-bus`, `me-coach`, `me-microbus`, `me-midibus` |
| Road vehicles | `me-ambulance`, `me-artic-container`, `me-artic-curtain`, `me-box-lorry`, `me-city-car`, `me-classic-saloon`, `me-fire-engine`, `me-flatbed`, `me-fuel-tanker`, `me-hatchback`, `me-livestock-artic`, `me-livestock-lorry`, `me-minitruck`, `me-motorbike`, `me-panel-van`, `me-pickup`, `me-police-car`, `me-refuse-lorry`, `me-saloon`, `me-scooter`, `me-suv`, `me-taxi-grand`, `me-taxi-petit`, `me-tipper`, `me-tuktuk`, `me-water-tanker` |
| Low and medium density housing | `courtyard-house`, `gulf-villa`, `adobe-dome-house`, `riad`, `maghreb-apartments`, `hejazi-rawshan-house`, `tower-house`, `cairo-block-medium` |
| High density housing | `cairo-block-high`, `tehran-slab`, `gulf-apartments` |
| High-rise towers | `gulf-tower-30`, `gulf-tower-45`, `curved-tower`, `business-bay-office`, `office-tower-35`, `skyscraper-45`, `mixed-podium-tower` |
| Commercial and offices | `souk-arcade`, `shop-row`, `gulf-strip-mall`, `tea-house`, `khan-bazaar`, `shopping-mall`, `glass-office-block`, `bank-block` |
| Mixed use | `mashrabiya-shop-flats`, `fondouk-mixed`, `mixed-midrise` |
| Industry and farms | `workshop-row`, `factory-hall`, `logistics-hub`, `phosphate-works`, `palm-grove-shed`, `greenhouse-oasis` |
| Services | `courtyard-primary-school`, `courtyard-secondary-school`, `flat-roofed-clinic`, `wing-hospital`, `flat-roofed-police-station`, `flat-roofed-fire-station`, `mosque-large`, `mosque-maghreb`, `church-eastern`, `governorate-building` |
| Street furniture and trees | `street-lamp-gulf`, `street-lamp-lantern`, `pole-transformer`, `bus-stop-ac`, `litter-bin-me`, `stone-bench`, `vendor-stall`, `sabil`, `hydrant-me`, `tamarisk` |
| Signs | `sign-stop-ar`, `sign-school-ar`, `sign-hospital-ar`, `sign-exit-ar` |

- **Rolling stock** is for standard gauge (1435 mm), the gauge of Egypt, Morocco, Algeria, Saudi Arabia,
  Iran and Iraq, at 25 kV 50 Hz, 3 kV DC (Morocco, Algeria), 1.5 kV DC (Cairo's metro) and 750 V DC.
  Tunisia's metre gauge and the Hejaz Railway's 1050 mm gauge are not built; the rules already hold
  the first and the second was left out (wave 15).
- **Livestock lorries** (#1365): `me-livestock-lorry` with two decks of sheep open to the sky and `me-livestock-artic` with three.
  They are typical lorries, all their figures estimates; no real rail wagon for animals was found, so the region's
  railways use the general livestock wagon of `core.freight-parts`.
- **Buildings** are drawn to fit the default zones (`europe_city.growth` prints the share of plots each
  fits). The towers (30 to 45 storeys, 82 to 217 m) are at real height and grow in the high-rise zones: the residential ones in `residential_tower`, the office ones in `business_district`, and the generator checks them against both like any other growable. Houses are low, flat-roofed and have a parapet, a roof water tank and often a courtyard; the khan and
  fondouk are built round one.
- **The signs** have Arabic words drawn in strokes (a simple letter set of the generator, in its own block,
  not a font): the red octagon of stop, and school, hospital and exit plates. The speed signs of
  the kits are the Western-digit metric ones of `core.europe-signs`, as most of the region uses them.
- **Names** (`names/ar-maghreb`, `ar-mashriq`, `ar-gulf`, `fa`): Latin-letter pairings of common given
  and family names, firms and districts, invented, no one in particular.
- **Region service types** (`me.education.primary`, `me.health.hospital`, `me.worship.mosque` and so on)
  point at this pack's own schools, clinic, hospital, police and fire stations (with the pack's engine,
  ambulance and patrol car), the two mosques, the church and the governorate building.
- **Region kits** (`core.kit-middle-east`): Egypt, Morocco, Algeria, Tunisia, Libya, Saudi Arabia,
  the Emirates, Iran, Iraq and Jordan, each with metric units, a names culture, the building tradition
  `MiddleEast`, the region, traffic on the right, white centre lines, its currency, the Western-digit
  speed signs and, in `[models]`, this pack's decorative lamp and Arabic stop sign. Turkey and
  Cyprus are in both Europe and the Middle East and have no kit here.

## The North American region pack (#965, #779)

`core.region-north-america`, written by `Tools/assets/region_north_america.py` (with its helpers
`region_north_america_buildings.py` and `region_north_america_signs.py`), holds 175 models of the
United States and Canada, every one tagged `regions = ["north-america"]` (#962): they grow and are
offered only where North America is active, and on invented maps (every region). All are generic
types in the region's colours; none copies a real make, operator, livery or building.

| Kind | Models |
|---|---|
| Rail (19) | stainless rail diesel car, regional diesel unit, commuter cowl diesel with gallery bilevels (push-pull), gallery electric unit (1.5 kV DC), corridor electric (25 kV and 12.5 kV 60 Hz, 12 kV 25 Hz) with corridor coaches, streamlined cab unit with streamliner coaches and dome cars (1939-1960), elevated car (600 V third rail), four-axle road switcher, caboose, refrigerator boxcar, centerbeam flat, piggyback flat, ore car, 40 ft stock car (to 1972) and 86 ft two-deck stock car (1966-1985) |
| Trams (3) | streamlined streetcar (1936-1960, trolley pole), interurban (1905-1940), low-floor light rail vehicle |
| Buses (7) | conventional and flat-front school buses, 40 ft transit bus with bike rack, 60 ft articulated, trolleybus, 45 ft intercity coach, cutaway shuttle |
| Road (30) | compact and mid-size sedans, crossover, full-size SUV, pickup, minivan, 1950s sedan, woodgrain wagon, yellow cab and accessible cab, cruiser motorcycle, postal van, cargo van, step van, box truck, flatbed, sleeper semi with dry van, doubles, fuel tanker, stock truck, 40 ft and 53 ft livestock semis, front-loader garbage truck, fire engine, tractor-drawn aerial, police cruiser and utility vehicle, ambulance, tow truck, snowplough |
| Homes (21) | ranch, colonial revival, craftsman bungalow, Cape Cod, Queen Anne, 1990s suburban house, mobile home, brownstone, three-decker, garden apartments, townhouse row, courtyard apartments, mid-rise condo, tower in the park, glass condo tower (124 m), pre-war tower (78 m), concrete rental tower (90 m), and the mixed-use Main Street block, corner tenement, five-over-one and cast-iron loft |
| Shops and offices (13) | strip mall, gas station, diner, drive-through, motel, supermarket, car dealership, big box, suburban office, mid-century office, Art Deco office, Art Deco skyscraper (190 m), glass skyscraper (240 m) |
| Industry and farms (6) | distribution centre, brick mill, steel shop, grain elevator, gambrel barn, I-house farmhouse |
| Services (10) | elementary and high schools, clinic, hospital, police station, firehouse, steepled meeting house, A-frame church, farmers' market, city hall; placed through the pack's own service types (`services/north-america.lua`) |
| Street and railway (14) | cobra-head lamp, timber utility pole, transformer pole, H-frame, hydrant, mailbox, litter bin, bus stop sign, bus bench, mast-arm signal, hot dog cart, newspaper boxes, interlocking tower, crossing signal |
| Signs (52) | 42 MUTCD-style signs (regulatory, warning, guide) and Canada's 10 km/h MAXIMUM plates |

The growables fit the zones of `core.rules-north-america` (single-family, townhouse, garden
apartments, apartments, residential towers, Main Street, highway and general commercial, the
business district, light and heavy industry, farmland), many also the default ruleset's; the
generator refuses one that fits no plot of a zone group it names, under either ruleset. The
towers are drawn at real height for the `residential_tower` (200 m) and `business_district`
(350 m) zones. The kits `core.kit-us/regions/us.toml` and `regions/ca.toml` put the lamp, the
stop, yield, no-turn-on-red and road-closed signs, the utility pole and the interlocking tower
in their `[models]` slots; each is drawn in the frame of the model it replaces.

**Livestock** (#1365). Farms' animals ride in `na-stock-truck` (one deck, 5 t) and `na-livestock-semi` (a 40 ft trailer with
two decks, 18 t, 16.7 m over all). `na-livestock-semi-53`, with the belly slung low between its axles (three
`slatted_body` bodies, each with its `part` of the load) and 25 t, is 23 m long, longer than the game's articulated
delivery, as the pack's other sleeper semis are. The two stock cars were gone by 1985: the wagon of
`core.freight-parts` carries the animals since. The script names the sources and what is an estimate.

## The base packs' dates

Every building and vehicle in the `core.europe-*` packs has an `available`
date, and the styles and vehicles no longer made a `discontinued` one. The
generators share one table, `Tools/assets/asset_dates.py`, so regenerating a
pack keeps them; change the dates there, not in asset.toml. Nothing in the
packs copies a real make or model, so each date is that of the kind of
thing: the first 100 % low-floor tram (1990), battery midibuses (2013),
cross-laminated timber flats (2009), Haussmann blocks (1853 to 1914),
Georgian townhouses (1714 to 1837), two-axle trolley-pole trams (1895 to
1930). Years only. Trees, people, ponds, plain paving, benches and
fountains have none.

The default start, 1 January 2026, must leave a sensible set:
`BasePackDatesTests` checks that every building and vehicle has a date, that
nothing is still to come on that day, that every zone still grows at least
four models, that every place in a row (`placement`) is still filled, that
each zone of attached buildings in the default ruleset (residential terraces,
town centre, shops and offices) has a current model for every place in a row
that passes the game's own fit test there (a model for anywhere fills the
middle; a corner or end needs one made for it), and that
every vehicle role can be bought for either traffic side. So only styles that
are truly gone are discontinued, and only where a current one takes their
place: brick terraces stay current because they are the rows' only ends left
once Flemish gables go. Landmarks and services are never discontinued (a city
has them as it finds them), and the metre-gauge hill tram has no end date, as
it is the only vehicle for those lines. The real landmarks of the
`core.landmarks-*` packs share one date on purpose, `available = "0001"`
(`LANDMARKS_AVAILABLE` in the same table): the earliest day a game can
start, so each can be placed whatever year a game starts in. It is not the
year each was built, as a city takes a landmark as it finds it on the map.
Discontinued on the default start:
canal houses, Georgian townhouses, Haussmann and Gründerzeit perimeter
blocks, Flemish gabled terraces, Victorian terraced houses, corner pubs,
1930s semis, prefabricated slab blocks, iron market halls, sawtooth and
chimneyed factories, harbour warehouses, and the heritage tram and
streetcar.

## The base game's starter assets

`core.europe-starter` (in `Assets/StreamingAssets/Packages`) is the base
game's first set of models: 40 assets in styles from across Europe, not one
city. Homes (Mediterranean townhouse and apartment block, Central European
detached house and perimeter block, Nordic wooden house and apartments,
British terraced houses, Dutch canal house, post-war slab block), shops and
work (high-street shops, supermarket, office block, light industrial unit),
street furniture (heritage and modern street lights, bench, litter bin,
bollard, bus shelter, bus stop without a shelter, advertising column, pillar
post box, cycle stands, recycling bins), trees (plane, Italian cypress, stone
pine, silver birch, Norway spruce), parking and buses (surface car park of 24
bays, multi-storey car park of 280 on five levels, underground car park of 152
on two basement levels, bus depot for 40 buses) and utilities (400 kV and 132 kV pylons, distribution pole,
compact and fenced substations, water tower, pumping station).

Three stand at road works (#730, `RoadWorksPresenter`): `traffic-cone` (75 cm),
`works-barrier` (a red and white board 2 m wide with a yellow lamp at each end) and `pedestrian-barrier`
(2 m, round a closed pavement).

They are made by a script, not by hand, so anyone can change and re-run it:

```
python3 Tools/assets/europe_starter.py          # writes the package folder, .meta files included
python3 Tools/assets/europe_starter.py --list   # also prints each size and triangle count
```

`Tools/assets/lowpoly.py` holds the building blocks (boxes, roofs, cylinders,
beams, rows of windows) and a dependency-free `.glb` writer; Python 3.11 or
later (what CI runs, `pyproject.toml`) is all it needs. Sizes in each `asset.toml` are measured from the
generated model, and the output is the same byte for byte on every run and
on every machine: the writer rounds every stored position (4 decimals) and
normal (6), and never writes -0.0, so the last-bit differences of `math.cos`
between C runtimes don't reach the file; `.meta` files keep the GUID they
already have; text is written with LF, which `.gitattributes` pins
(issue #440). `python3 Tools/assets/check_generated.py` runs every generator in a
temporary copy and lists any package file that comes out different, without
touching the repository; CI runs it on Linux. `EuropeStarterPackTests` (plain .NET and Unity) reads the package with
`AssetDefinition.ReadAll`, runs `AssetChecks` on every asset and fails on any
error or warning, checks sizes against real ones, and packs it into an
`.osmod` that must read back. Every building has at least one basement level
(a surface car park is paved ground, not a building); street furniture and
trees declare a footing.

The landmark generators (`landmarks_*.py`) share their helpers in
`Tools/assets/landmark_kit.py` (issue #1037): `coord`, `rows`, `move`,
`lerp_table`, `poly_prism`, `mirror_x`, and a `Kit` bound to the generator's
own lights and shifts for `to_game_axes`, `finish`, `origin_at` and `beacon`.
The mirror for the game's negated X lives there once: a new generator imports
it rather than copying it. A generator that needs something different says
so in a comment (the UK's beacon, the Mediterranean's `origin_at`).

Every landmark is also a **blueprint that brings its ground** (issue #1656,
[BLUEPRINTS.md](design/BLUEPRINTS.md) section 7.2). `Tools/assets/landmark_blueprints.py`
writes them after a package's assets, from the `asset.toml` files, so a new
landmark gets its own without a line in its generator:

- one with no `[structure]` and no decks stands on a flat pad, its width and
  depth and a band round them; `NO_PAD` names the few that span a valley all
  the same;
- `HILLS` gives those on a rock or hill a height of their own, which is
  made only at their real place (every real landmark stands only there,
  issue #1665). `Tools/assets/survey/landmark_ground.py` measures
  the heights and bands from the elevation data the maps use;
- `WHOLES` makes the pieces of one bridge one landmark. Their decks must meet
  to 10 cm on the game's map, which has 111,320 m to a degree: lay the pieces
  out with `landmark_kit.GAME_SCALE` (issue #1594);
- `Tools/assets/landmark_figures.py` has a row for each at a real place: the
  date it was built (`since`) and its price (`build_price_eur` and
  `rebuild_price_eur`, the same sum), and the generator stops without one
  (issue #1669). Prices are in euros of 2025. One built since about 1900
  whose cost is on record has that cost, brought to 2025 with its country's
  consumer prices, and the row says the original sum. The others are
  estimates of building them today, from their size, kind and finish. The
  game counts years from 1, so one built before our era has `"0001"`.

`LandmarkBlueprintTests` checks all of them.

Asset names and descriptions are en-GB. `osi18n extract` adds the name and
description of every asset in the game's own packages to the translation
template, so they are translated like the rest of the game.

## The base game's vehicles

`core.europe-vehicles` holds 52 generic European vehicles, none copying a
real make: hatchback, saloon, estate, taxi, police car, panel van, rigid and
articulated lorries, city, articulated and trolley buses, an 18 m
articulated trolleybus (#429), a battery-electric
midibus (8.5 m) and minibus (7 m) for low-demand lines and outlying
neighbourhoods, coach and a 14 m double-deck coach (80 seats, #431), fire engine, ambulance, refuse lorry, a long estate
hearse with a raised rear compartment, a three-axle tank lorry for liquids
(`cargo_kind = "liquid"`), bicycle and motorcycle; the long modern tram and three single-car heritage-style trams
(a two-axle heritage tram, a compact metre-gauge hill tram for steep, tight
old-town streets, and a 14 m double-ended streetcar on two bogies), metro car, commuter
train car, high-speed power car and coach, electric locomotive, container,
tank and hopper wagons; ro-pax ferry, container feeder ship, fishing
trawler, a 40 m high-speed passenger catamaran (the `ferry.passenger`
vessel), the boats of `BoatTypes` (motor launch, sailing yacht, river
barge, harbour tug) and a cruise ship for each class of `CruiseCalls.Fleet`
(expedition 110 m, small 180 m, mid-sized 240 m, `cruise-ship` 290 m and
giant 360 m: hull and portholes, lifeboats hung along a recess above it,
decks of balcony cabins, bridge wings, a sun deck with pools, funnel and
mast, each the length, beam and air draught of its class); narrow-body
airliner, regional turboprop, a code E wide-body airliner and freighter
(64.8 m span, 18.5 m tail, #1425), a floatplane, a twin-engine flying boat (#1439), a high-wing light aircraft and a low-wing trainer
(11 and 10 m span, #1430), helicopter, police helicopter,
hot-air balloon and a 75 m semi-rigid tourist airship (the `air.airship-mast` craft). Ships
stand at the waterline, their hulls below it; every boat type and cruise
class is drawn with the model of its id (`BoatType.Model`). Sizes follow typical European dimensions and EU road limits (2.55 m
wide, 4 m high, 16.5 m articulated lorry, 18.75 m bus).

Each also has generic European performance, energy, emissions and costs at
2024 prices (the `CAPACITY`, `PERFORMANCE`, `ENERGY` and `COSTS` tables of
the script): most road vehicles run on diesel or petrol, the estate car on a
battery, the refuse lorry on CNG, the taxi and articulated bus are parallel
hybrids with a self-charging battery, the trolleybus is dual-mode (wires,
or 20 km on its battery), trams and trains draw from overhead wires, the
metro from a third rail, wagons and high-speed coaches are hauled. Their
power systems (the `POWER` table, #932): the modern tram and the metro car
750 V DC; the heritage trams and streetcar 600 or 750 V DC, on whichever
network they run today (an estimate); the commuter car 25 kV 50 Hz; the
high-speed power car the four systems of a multi-system TGV power car
(Thalys PBKA: 25 kV 50 Hz, 15 kV 16.7 Hz, 3 kV and 1.5 kV DC) and the
electric locomotive the same four, as a multi-system four-axle locomotive
(Siemens Vectron MS). Wear is
set so that each is about 90 % worn at the end of its service life.

```
python3 Tools/assets/europe_vehicles.py [--list]
```

`EuropeVehiclesPackTests` checks them the same way as the starter assets and
spot-checks real dimensions.

## The base game's airport vehicles (#1425)

`core.vehicles-airport` (`Tools/assets/airport_vehicles.py`, 45 vehicles) holds the apron's ground
support equipment, drawn at true size from a few shared parts, none copying a make:
pushback tugs with a tow bar (`gse-tug-towbar`, 6 m and its 6 m bar) and towbarless
(`gse-tug-towbarless`, `gse-tug-towbarless-heavy`), `gse-baggage-tractor` with its
`gse-baggage-cart`, `gse-uld-dolly` and `gse-pallet-dolly`, the loaders (`gse-belt-loader`,
`gse-hold-loader`, `gse-main-deck-loader`), catering high-loaders (`gse-catering-truck`,
`gse-catering-truck-a380`), `gse-stairs`, `gse-apron-bus` (110 passengers, three doors),
`gse-ambulift`, `gse-fuel-truck` and `gse-hydrant-dispenser`, `gse-gpu`, `gse-pca`,
`gse-lav-truck`, `gse-water-truck`, `gse-cleaning-van`, `gse-deicer` and `gse-follow-me`. They
are road vehicles with `role = "other"`: no traffic draws them; the airport's turnaround
tasks do. The tail stand and the chocks and cones, which are only drawn, are props in
`core.europe-airports` (`gse-tail-stand`, `gse-chocks-cones`).

Every model has:

- **A livery slot**, the `handler_livery` material (neutral yellow in the file), which the
  game draws in the ground handler's colours as it draws `line_livery` in a line's;
- **A flashing amber beacon**, a lamp of the `beacon_amber` material (a `beacon_*` material
  glows and flashes at night, as a landmark's `beacon_red` does);
- **An electric version** `<id>-e` of everything with an engine (the trailers have none): the
  same body with a green charge flap and a blue "e" plate (`gse_electric`, `gse_label_e`) in
  place of the diesel's exhaust pipe, battery energy (kWh per km, a shorter range), no tailpipe
  emissions, and a price a third higher. Its date is 2010 or the kind's, whichever is later.

The service side, the one a vehicle presents to the aircraft, is the game's right-hand side,
which is glTF -X (the game negates X). Parts the game moves are child nodes, at rest lowered:
`boom` (a belt loader's or a de-icer's: pivots about X at its foot, the +Z end rising), `lift`
(a hold or main-deck loader's deck, a catering truck's box, an ambulift's cabin: rises along
+Y to the door's sill height, up to 6 m, 8.5 m for the upper-deck truck) and `load` (a dolly's
container or pallet, shown or hidden). Sizes are the research's (#1405); masses, power, prices
and consumption are estimates of the typical vehicle of each kind (the `DATA` table of the
script). `AirportVehiclesPackTests` checks all of this.

## The rolling stock packs by country

Ten packs, `core.vehicles-<country>`, hold each country's typical trains,
metro and trams (and buses for France and the UK), and its freight
locomotives and wagons, as stylised low-poly
models at true scale with general livery colours: original designs in the
manner of the country's stock, with no operator's logos, names or exact
liveries. Ids start with the country's code (`pt-`, `es-`, `fr-`, `it-`,
`ch-`, `at-`, `de-`, `uk-`, `us-`, `cn-`, `jp-`).

| Pack | Trains | Metro, trams, buses |
| --- | --- | --- |
| `core.vehicles-portugal` | Iberian-gauge 25 kV suburban unit and double-deck commuter unit, a 1.5 kV DC riverside unit, diesel railcar, tilting intercity unit, locomotive and coaches; a standard-gauge high-speed train available from 2031 | Lisbon-style metro (third rail), Porto-style light metro, articulated tram; Lisbon's 900 mm two-axle and articulated trams (#568) |
| `core.vehicles-spain` | Iberian-gauge 3 kV commuter unit and diesel unit, metre-gauge units of the north (1977-2008 and current), standard-gauge high-speed train, a variable-gauge high-speed train (1435 and 1668 mm, 25 kV and 3 kV), dual-system (3 kV DC and 25 kV) locomotives for Iberian and standard gauge with their coaches | Metro (overhead), tram |
| `core.vehicles-france` | Double-deck suburban unit, the six- and seven-car double-deck RER unit (#997) and regional bi-mode unit (25 kV and 1.5 kV DC), double-deck high-speed trainset with power cars, dual-voltage locomotive and coaches | Rubber-tyred and steel-wheeled metros; every type of the Paris metro from 1900 to the MF 19 (#1189); 43 m tram, city bus and battery articulated bus |
| `core.vehicles-italy` | 3 kV double-deck and single-deck regional units, high-speed train (25 kV and 3 kV), locomotive and coaches | Metro (overhead), 600 V tram |
| `core.vehicles-switzerland` | 15 kV 16.7 Hz double-deck commuter unit, locomotive and double-deck coaches, metre-gauge mountain unit (7 %), metre-gauge rack railcar (25 %), rack-only locomotive pushing two coaches (25 %) | Automated rubber-tyred metro, metre-gauge tram |
| `core.vehicles-austria` | Metre-gauge rack-only diesel locomotive pushing two coaches (25 %), diesel rack railcar (25 %), for Abt rack track | none |
| `core.vehicles-germany` | S-Bahn units for 15 kV wire and for 750 V third rail, double-deck regional unit, high-speed train, locomotive and coaches | U-Bahn (third rail), tram |
| `core.vehicles-united-kingdom` | Third-rail and dual-voltage commuter units, regional diesel unit, slam-door unit (1951-1974), bi-mode intercity train, domestic high-speed unit, all to the smaller loading gauge | Deep-level tube, tram, double-deck and single-deck buses with `-lh` versions |
| `core.vehicles-united-states` | Diesel push-pull bilevel commuter train, overhead and third-rail commuter unit, diesel intercity train with bilevel coaches, high-speed trainset, to the large loading gauge | Subway, light rail, streetcar |
| `core.vehicles-china` | 350 km/h high-speed trainset (3.36 m wide), suburban unit, six-axle locomotive and long-distance coaches | Wide-bodied metro, tram |
| `core.vehicles-japan` | 1067 mm commuter units (current and 1963-1984), limited express unit, diesel car; 16-car standard-gauge Shinkansen | Subway, tram |
| `core.vehicles-guided-trams` | none | Guided trams on a central rail of the Translohr type (#1261, below): STE3 25 m, STE4 32 m, STE5 39 m (#1285), STE6 46 m |
| `core.vehicles-channel-tunnel` | The Channel Tunnel's shuttles for cars, coaches and lorries, Eurostar's Class 373 and 374, the Class 92, through-freight wagons, diesel rescue locomotives (#1196, below) | none |
| `core.vehicles-narrow-gauge` | Generic narrow-gauge diesel locomotives at 600 and 762 mm, with open, covered and (762 mm) log wagons (#966, below) | none |

Every rail vehicle has a `line_kind`, its gauge (and `second_gauge_mm`
for variable-gauge trains), its `power_systems` and, for trains, its
formation (`train_cars`, `end_cars`, `middle_car`): multiple units are one
model coupled `train_cars` times; high-speed trains an `-end` car at each
end and `-car` middle cars; locomotive trains the locomotive and its
coaches. Figures are per car, except a powered car's acceleration and power,
which are for its usual train (energy too is per car, #1373). Lines of each kind offer these
trains whole (docs/TRANSIT.md). Trains have doors on both sides, so
left-running countries need no mirrored trains (the platform side opens);
the UK buses come twice, doors right and doors left (`-lh`), and the French
buses are for right-hand traffic only. Dates (#31) are those of each kind of
train, kept in the script with each vehicle.

**Freight stock (#919).** Each pack also has the country's freight
locomotives and the wagons it uses, generic kinds true to the real ones in
gauge, loading gauge, power system and dates, with no maker's class names:

| Pack | Freight locomotives | Wagons |
| --- | --- | --- |
| `core.vehicles-portugal` | Iberian-gauge 25 kV electric (2009), six-axle diesel (2008) | Iberian gauge: container flat, sliding-wall covered, tank, open hopper, open, car carrier |
| `core.vehicles-spain` | Iberian-gauge 3 kV DC and 25 kV electric (2008), six-axle diesel (2006) | Iberian gauge: the same six kinds |
| `core.vehicles-france` | 25 kV and 1.5 kV DC electric (2001), four-axle diesel (2006) | Container flat, covered, tank, covered hopper (grain), open, car carrier |
| `core.vehicles-italy` | 3 kV DC on three bogies (1989-1996), four-axle 3 kV DC (2007), diesel shunter (1982) | Container flat, covered, tank, open hopper, open |
| `core.vehicles-switzerland` | Multi-system 15 kV, 25 kV and 3 kV DC (2004), six-axle 15 kV mountain locomotive (1972-1980), diesel shunter (2003); 1000 mm: 11 kV 16.7 Hz mountain locomotive (1993) | Container flat, covered, tank, open hopper, open, stanchion; 1000 mm: stanchion |
| `core.vehicles-austria` | 15 kV 16.7 Hz four-axle electric (2000), diesel shunter (1995); 760 mm: diesel locomotive (2005) | Container flat, covered, tank, open hopper, open, stanchion, car carrier; 760 mm: stanchion, open, covered (all 1975) |
| `core.vehicles-germany` | Multi-system 15 kV, 25 kV, 3 kV and 1.5 kV DC (2012), 15 kV and 25 kV (2000), six-axle diesel (1973-1982), diesel-hydraulic shunter (2010) | Container flat, covered, tank, open hopper, open, car carrier |
| `core.vehicles-united-kingdom` | Six-axle diesel (1998), 25 kV and 750 V third-rail electric (1993), six-wheeled shunter (1953-1962) | Low-deck container flat, bogie hopper, tank, box wagon, all to the small loading gauge |
| `core.vehicles-united-states` | Six-axle road diesel (2005), four-axle switcher (1966-1987); no electric freight | Double-stack well car, tank car, covered hopper, coal hopper, 50 ft boxcar, mill gondola, three-deck autorack |
| `core.vehicles-china` | Eight-axle 25 kV heavy-haul locomotive in two halves (2006), six-axle diesel (2008) | 70 t open, covered, tank, coal hopper and container wagons, two-deck car carrier, 3.2 m wide |
| `core.vehicles-japan` | 1067 mm: 1.5 kV DC electric on three bogies (1996), two-section 1.5 kV DC and 20 kV AC electric (1997), eight-axle diesel (1992), centre-cab shunter (1966-1978) | 1067 mm: container flat for five 12 ft boxes, tank |

**Stanchion wagons for logs (#939).** Every pack with open wagons (all but
Japan's) also has a four-axle flat wagon with stanchions for
logs and sawn timber (`<code>-log-wagon`, `us-log-car`), on the pack's gauge
and of the `timber` cargo kind. The European ones follow the Snps 719 (DB
Cargo's wagon catalogue): 19.0 m loading length, 2.72 m between eight pairs
of 2.0 m stanchions, 25 t tare, 63 t, 100 km/h. Britain's has a low deck and
1.9 m stanchions for its loading gauge (64 t); the American log car nine
pairs of 2.4 m stanchions and 99.7 t, a 286 000 lb car; China's 70 t on
3.1 m. Switzerland also has a metre-gauge one for its mountain lines
(`ch-metre-log-wagon`, an RhB Rp-w kind: about 14.85 m over buffers from
LGB's 1:22.5 model, six pairs of stanchions, centre couplers, 28 t on 11 t,
80 km/h; all but the length estimates), the usual train of a metre-gauge
11 kV locomotive (`ch-metre-freight`, an RhB Ge 4/4 III kind: 16.0 m, 62 t,
2 400 kW, 100 km/h, from de.wikipedia), so a metre-gauge yard under wires
can send logs. Austria's pack has a 760 mm one too, with its own
locomotive (`at-narrow-log-wagon`, `at-narrow-freight`, #947). The load is modelled: four layers of logs, `load-25` to `load-100`
(Moving parts, below), so a wagon is drawn empty, half or fully loaded, and
its logs come and go layer by layer while it is worked at a yard.
Austria's 760 mm stock follows the Zillertalbahn (de.wikipedia: 760 mm, a
12.5 t axle load, goods wagons at 50 km/h, trains of about eight wagons for
timber); its locomotive, wagons, tares, payloads, prices and dates are
estimates kept to that axle load, and its standard-gauge locomotive is of the
Taurus family (figures from memory, to be checked against the source).

**Load stages on the other wagons** (#944). Every freight wagon that shows what it carries
uses the same `load-NN` parts: a container flat has a node for each container (the first
from a tenth of a full load on a five-box Japanese flat, a lone container from half), a
well car its lower box and then its top one, a hopper or an open wagon a heap in four
layers (`load-25` to `load-100`, the hopper's heap inside its rim and the open wagon's up
to the top of its sides, so neither is taller than when empty), and a car carrier a car for
each place on its decks, the lower deck first. Tanks, covered wagons, boxcars, covered
hoppers and the works flat carry what cannot be seen and have no load parts. The base pack's
container flat shows its 40 ft box from a quarter of a load and its 20 ft one from three
quarters, and its hopper a heap in four layers (#944).

**Doors and hatches on freight wagons** (#944). A wagon that carries what cannot be seen opens
while the yard works it: a boxcar's sliding door each side (`door+z`), a sliding-wall wagon's middle
panels (`door-z`, `door+z`; the Cargowaggon's too), a tank wagon's dome lid and a covered hopper's
four roof hatches (`hinge-x-100`, a lid on a hinge across the wagon that lifts). They follow
`ModelPose.DoorsOpen` as a bus's doors do, set from `WagonLoads.Working`: a wagon whose load changes
at a call opens 3 s (`DoorEaseSeconds`) before the yard starts on it, stays open for the seconds it
takes (in the order `WagonLoads.AtCall` works the wagons) and shuts 3 s after; the other wagons stay
shut. Only the works flat has nothing to open. Every wagon that hides its load has such a part
(`CountryVehiclesPackTests.EveryWagonThatHidesItsLoadOpensWhileItLoads`), every other freight wagon
shows its load in stages. The lorries that carry one in the open are below.

**Open lorries of the region packs** (#944). A lorry that carries its load in the open shows it as it grows, and
none of it when it drives empty: a tipper a heap in four layers inside its body (`tipping_body` in
`country_vehicles.py`: `tipper`, `dump-truck`, `ea-dump-truck`, `me-tipper`), a flatbed its sacks, pallets or timber
a slot at a time (`goods_on_deck`: `af-flatbed-lorry`, `ea-crane-flatbed`, `lat-flatbed`, `me-flatbed`, `oc-flatbed`,
`sea-flatbed`), a car transporter its six cars, the upper deck first. A container lorry's box is on it as soon as it
carries anything (`load-1`, `CONTAINER_LOAD`), for the box goes with whatever is in it. Pickups and vans still show
theirs always: the game sets a load on lorries only (`TrafficPresenter.WithRoadLoad`).

**Livestock vehicles** (#1365). Every livestock wagon, lorry and trailer is built from the same
parts of `Tools/assets/europe_vehicles.py`: `slatted_body` (a body of one or more decks with a
kicking board and bars, posts and gates between the pens), `livestock_load` (the animals, a
`load-NN` node a pen, the lowest deck first and each from the front) and `tail_ramp` (the ramp at a
lorry's back, `hinge-x-110`, folded in two with a `hinge-x+180` flap where the body is lower than
the ramp is long, never steeper than 20 degrees; it goes down with the vehicle's doors).
The animals are cattle, sheep or pigs (`ANIMALS`: shapes for the drawing, their sizes estimates).
Three builders make whole vehicles of them, all sizes, decks and colours given by the caller:

- `livestock_wagon(L, W, deck, H, gauge, coupling, liv, decks=, pens=, animal=, door=, roof=, axles=)`
  in `country_vehicles.py`, with a sliding door (`door+z`) each side; `axles=1` is a four-wheeled wagon.
- `livestock_rigid(L=, W=, H=, paint=, liv=, decks=, pens=, animal=, axles=, cab_build=, ramp=)` and
- `livestock_artic(...)`, the same with a semi-trailer about a kingpin, in `europe_vehicles.py`.

`roof=False` leaves any of them open above. A vehicle of several bodies calls `slatted_body` for each with
`part=(from, to)`, the stretch of the whole load that body takes, so that its pens fill one body after the other.

A pack adds its own in its own generator, without a change to these files:

```python
wagon(EU, "ru-livestock-wagon", "Livestock wagon, 1520 mm", "...",
      livestock_wagon(14.73, 3.1, 1.3, 4.6, RUSSIAN, COUPLER, dict(body="livery_brown", frame="paint_black"), decks=2),
      speed=120, gauge=RUSSIAN, tare=25.4, payload=26.4, kind="livestock", m3=80.0, loading=60, available="1975")
road("af-livestock-lorry", "Livestock lorry", "...", ev.livestock_rigid(L=9.0, W=2.4, paint="af_green"), "livestock-lorry", "other", 80)
```

A road vehicle for animals has the role `other` and `cargo_kind = "livestock"`, so ordinary goods never
travel in it. The base pack has two, `livestock-lorry` (one deck, three pens, 9 t) and
`livestock-lorry-artic` (two decks, eight pens, 25 t), for the regions without their own.
Their empty weights follow two Chinese ones (auto-che.com: a 9.74 m lorry of 7.5 t, a 13 m trailer of
6.65 to 7.3 t); their other figures and their dates are estimates.

**Timber lorries** (#943, #944). Road lorries show a load only where it can be seen. A timber lorry
(`timber-lorry`, a three-axle rigid with 9 t of logs, and `timber-lorry-artic`, a tractor and
semi-trailer with 25 t) has a stanchion bed, the logs in four layers (`load-25` to `load-100`, as on the
log wagons) and a rear knuckle crane (#943: three nested hinges, the inner boom `hinge-x-25`, the outer boom
`hinge-x-110` and the grapple `hinge-x+135`, so that the grapple hangs again when the crane is out), folded
over the load while it drives. Shipments of timber by road go in them
(`LorryLoads.TimberAsset`), and each is drawn as full as its payload (`LorryLoads.Share`), so a lorry
that leaves a camp shows its logs. They have the role `other`, so ordinary lorry traffic never picks
them. Box lorries, vans, tankers and refuse lorries carry what cannot be seen and have no load parts.
The other lorries and vans are picked among those that fit the vehicle's length by their `cargo_kind`
(`LorryCargo.Keep`): one built for a kind of goods (`liquid`, `bulk`, `livestock`, `vehicles` and so on; a
`food_grade` tank for food liquids alone) is drawn with those goods only, and wherever none is
loaded for a delivery's goods, and for ordinary goods, it goes in one of `general`, `container`,
`parcels`, `mail` or no kind. So a lorry model for one kind of goods must name its `cargo_kind`.
While a timber lorry loads it stands beside the road where its route starts, on the side of the firm
it loads at (3.4 m off the lane, `DrawBayLorries`), from the start of its loading at the bay to the
tick it sets off: the crane unfolds over the first 8 % of the loading, works, and folds over the last
8 % (`LorryLoads.CraneWork`), and the logs go on layer by layer meanwhile (`LorryLoads.Handled`), up to
the share of its payload the shipment fills. Standing in its lane to unload at the kerb, the crane works
the same way and the logs come off a layer at a time (`TrafficFreightCarrier.TryUnloading`). The
loading times are those of the bay (`Deliveries.HandlingSeconds`). At a buyer with its own docks or yard
the lorry's trip ends, and it stands beside the road there in the same way for as long as its bay is
booked, the logs coming off (#1358, `TrafficFreightCarrier.UnloadingLorries`); one that waits for a bay is
shown when it gets it. Up to three stand at one firm at a time, loading or unloading, 20 m apart along the
road (`LorryLoads.BaySlots`, `SlotAlong`, `FreeSlot`); more are handled unseen. A lorry at a bay is drawn,
not simulated: it is not on the road and holds nobody up, and it is not saved, so a loaded game shows
lorries at bays again from the next loading or arrival.

**Livestock lorries at a bay** (#1365) stand beside the road in the same way, among the same three a firm: the
ramp comes down over the first 8 % of the loading or unloading and goes up over the last 8 %, and between them the
animals come aboard or leave a pen at a time. Which lorries stand there goes by what the model can do, not by its
name: one sent as a model of its own (`AgentProfile.AssetKey`: timber, animals, and liquids in a tank lorry) is
shown at a bay when that model has a load stage (`load-NN`) or a part that opens with the doors (`door+z`,
`door-z`, `door+y`, `door-y`, `hinge-x`, `hinge-z`), as `LorryLoads.ShowsWork` says; a tank lorry without any is not.
So a tank lorry given a lid, or another kind of lorry once its goods choose it a model, needs no code for this.
Estimates: the European wagon's 20.8 m over buffers (from a 1:87 model),
every figure of the British, American and Chinese ones, the dates, prices and
loading times.

European wagons have side buffers (the UIC kinds: 60 ft container flat,
sliding-wall covered wagon, 95 m³ tank, open hopper, high-sided open wagon,
two-unit car carrier on three bogies, 22.5 t an axle); American, Chinese and
Japanese ones a centre coupler. Wagons are hauled (`power_kw = 0`,
`primary = "none"`) and carry `cargo_t` of one `cargo_kind`: `container`,
`general` (covered and open wagons, boxcars, gondolas), `liquid` (tanks),
`bulk` (hoppers, and Britain's and China's open wagons for stone and coal),
`vehicles` (car carriers) or `timber` (stanchion wagons for logs and sawn
timber, #939). A main-line freight locomotive names its usual
train (`train_cars`, `end_cars = 1` and a wagon as `middle_car`), which its
acceleration and energy are for; shunters have none. Freight stock names
the `freight` transit system (`system = "freight"`), so no passenger line is
offered it; `TransitVehicleCatalog.FromTrain` makes a freight train of a
locomotive and its wagons (mode `Freight`), which the route rules run on
main-line and commuter track of its gauge, under its wires (or on the third
rail, for the British dual-voltage locomotive), anywhere it fits for a
diesel. Each freight yard sends out the base pack's container train
(`RailFreight`) unless the player picks a locomotive and wagons for it from
the loaded stock that fits the yard's gauge and power (#919, docs/TRANSIT.md
"Freight yards").

Estimates: prices, energy, maintenance and the usual trains; the dates of the
wagon kinds (when the kind came into general use); the power of the Italian
four-axle locomotive and the Italian shunter's figures and dates; the length
and tare of the British, Chinese and Japanese wagons where the script says
so. Each pack's manifest names its country (`country = "US"`), and the
asset checks hold its axles to that place's limit (#919): the North American
cars carry their real weights, up to 129.7 t (a 286 000 lb car, 32.4 t an
axle), and the road diesel 192 t; everywhere else 25 t an axle.

```
python3 Tools/assets/country_vehicles.py [--country portugal] [--list]
```

`CountryVehiclesPackTests` reads every pack, runs the asset checks (no
warnings), checks each country's kinds, gauges, power systems and loading
gauges, and builds the line types from all ten packs to check that lines
run them as whole trains and that the route rules let them through where
they should. It checks each country's freight locomotives and wagon kinds,
and makes up a freight train of each locomotive and its wagons that the
route rules let run on its own gauge and power and nowhere else. Narrow gauges (#568): the rail rules offer cape-gauge
(1067 mm, `RailRules.CapeGaugeMm`, "cape" in a ruleset's `gauges`) track for
light rail, commuter and main lines, which Japan's narrow-gauge units run
on, and 900 mm (`LisbonGaugeMm`) for light rail only, which Lisbon's trams
run on; a street's tram track takes 900 mm with `road gauge 900`. A train
that names its power systems keeps to wires of those systems (#932): a
wire's system comes from its rail preset, and a train for 25 kV 50 Hz counts
1.5 kV DC wires as none (`TrainRoutes.SystemFits`). Track whose system is
not known takes any electric train, as before. Light-rail track may be
wired at 750 V DC (the first choice), 1.5 kV DC or 600 V DC, the last for
older tram networks such as Lisbon's, Milan's and Basel's, whose 600 V trams
run only on it (`RailRules`, `core.rules` and `core.rules-portugal`).

**Portugal's articulated commuter unit** (#941, `pt-articulated-emu`,
after the CP 3400 series built by Siemens and Bombardier at Amadora in
2001 to 2004, in service from 2002 on Porto's commuter lines and now and
then on regional trains to Coimbra): four stainless-steel cars joined for
good on five bogies, the three they share at their joints (Jacobs
bogies) motored, 2'(Bo)'(Bo)'(Bo)'2'; 66.8 m, 3.122 m wide, 3.946 m
high, 116 t empty, 1400 kW, 1 m/s², 140 km/h, 180 seats and 435
standing (CP's 615 places) and four places for reduced mobility, on
Iberian gauge at 25 kV 50 Hz only; two double-leaf doors a side on every
car, 1.4 m clear; wheels of 850 mm (Portuguese and German Wikipedia, CP).
Its line kind is `commuter`: a vehicle has one line kind, and its trains
may still run over main lines. Boarding is step-free: CP raised Porto's
platforms for these trains. It is three models: the driving car
(`pt-articulated-emu`, 18.34 m, three axles), the pantograph car (`-pan`,
car 2, 15.06 m) and the middle car (`-car`, car 3, 15.06 m, drawn turned
round), each middle car two axles; `formation` puts them in order. Each
car draws half of each shared bogie, its wheelset and its half of the
frame, under its own inner end, so two cars meet over a whole bogie, and
each car says `articulated = true`, so the view sets it with both its
ends on the track (`CarPlacement`) and the joints stay closed on curves. The one pantograph (`pantograph`)
stands on car 2 at its end towards car 3, as in a photograph of a whole
unit, and stays up under wires whichever way the unit runs. Two
lamp clusters sit on a black band under the raked windscreen, a
headlight outboard and a red tail light inboard in each; an automatic
coupler sits below them. Rear-view mirrors (`mirror+z`) on the cab sides
fold out on the leading cab only. Up to three units run coupled
(`max_units = 3`, CP's figure; Portuguese Wikipedia says two), three on
a few services only; the line says how many. The coupler is
`scharfenberg-10`, the CP 3500 series', so it may couple with the
double-deck unit too.
Its livery has grey sides, yellow cabs and door areas, a black window
band and black cab window frames, without the operator's name or marks
(an operator's livery belongs in a personal package, #920). Estimates:
each car's length (the middle cars' 15.06 m is the Portuguese infobox's
length, the driving cars take the rest of the 66.8 m), each car's seats,
standing places, mass and wheelchair place, the floor height, the door,
window and pantograph places (from photographs), the coupler type (no
source names it), energy and prices.

**Portugal's tilting unit** (#932, `pt-tilting-emu`, after the CP 4000
series of 1999, refurbished from 2017): six cars, motor cars at both ends
and two trailers in the middle, 158.9 m, 2.92 m wide, 298.3 t empty,
4000 kW, 220 km/h, 301 seats and two wheelchair places, 8° of tilt, on
Iberian gauge at 25 kV 50 Hz only (English and Portuguese Wikipedia, CP,
railway-technology.com, loco-info.com). It is four models: the end car
(`pt-tilting-emu`, 27.65 m), a plain car (`-car`, 25.9 m), the bar car
(`-bar`, car 3, a pantograph at its end towards car 2) and the other
pantograph car (`-pan`, car 4, drawn turned round so its pantograph is at
its end towards car 5); `formation` puts them in order. Its livery is
silver with a dark window band and a lime line, no operator's marks. Two
headlights sit low on each nose with a red tail light beside each; each
car has single-leaf plug doors on both sides. Estimates: each car's length
(from the Italian ETR 460, which the cars match in sum), seats and masses
per car, the floor and body heights, the nose's shape, door, window and
bogie places (from photographs), the coupler type (`pendolino`, a family
name: no source names it) and `max_units = 2` (CP runs them singly).

**Portugal's double-deck commuter unit** (#936, `pt-double-deck-emu`,
after the CP 3500 series built by Alstom and CAF in 1998 to 2000, in
service from 1999, the units that cross Lisbon's 25 de Abril bridge):
four cars, a motor driving car at each end and two trailers, 106.6 m,
225.2 t empty, 3475 kW, 140 km/h, 0.9 m/s², 480 seats (476 fixed and 4
folding) and 680 standing (CP's 1156 places in all; 142 a driving car
and 198 a trailer), a wheelchair place at each end, on Iberian
gauge at 25 kV 50 Hz only; two double-leaf doors a side on every car,
1.3 m wide on the driving cars and 1.8 m on the trailers; wheels of
920 mm (motor) and 850 mm (trailer); automatic Scharfenberg type 10
couplers (`coupler = "scharfenberg-10"`) and two units coupled at most
(`max_units = 2`) (Portuguese and German Wikipedia, CP). Any unit that
declares the same coupler type may couple with it (`Couplers.CanCouple`
matches by type). It is two
models: the driving car (`pt-double-deck-emu`, 26.9 m) and the
intermediate trailer (`-car`, 26.4 m), twice in its `formation`. Each
car has a low lower deck between its bogies and high-floored ends over
them, where the doors are. A driving car has a boxy cab with a raked
windscreen, a white equipment room behind it, two lamp clusters low on
the nose (a headlight and a red tail light in each) and the coupler
below them; its pantograph (`pantograph-z`) stands on a lowered roof at
its inner end. The back half of the unit is drawn turned round, so under
wires the leading driving car's pantograph, at its trailing end, rises
and the other folds; with two units coupled each unit's leading car
raises its own, and the noses where they meet stay dark. Its livery is
blue with white driving ends and white lower door panels, without the
operator's name, marks or stripes (an operator's livery belongs in a
personal package, #920). Estimates: each car's length (they add up to
the 106.6 m and match the Spanish 450 series of the same family), the
width and height (2.92 m and 4.30 m, the 450 series'), the mass and
standing places of each car, the gross masses, the folding seats' places, the door,
window, bogie and pantograph places (from a photograph of a whole
unit), energy and prices.

**Portugal's and Spain's intercity locomotives** (#940): one four-axle
family, built together from 1991 by Siemens and Krauss-Maffei (a forerunner
of the EuroSprinter), drawn alike: a raked two-pane windscreen, a twin
headlight in a housing on the roof edge above it, two lamp clusters low on
the nose (a white headlight and a red tail light) beside small grilles, a
cab door behind each cab, a long row of grilles along the upper side, two
single-arm pantographs, buffers and a screw coupling (`coupler =
"uic-screw"`, so two such trains of one gauge may run coupled), on
coil-spring bogies 10.5 m apart. The lamps are `headlight±z` and
`taillight±z` parts and the pantographs `pantograph±z`, so the train's
leading end shows white lights, its back end red, and the trailing
pantograph rises. Each hauls coaches of its own gauge.

- `pt-intercity-loco`, after the CP 5600 series (30 built 1993-1996, with
  SOREFAME): 5600 kW, 25 kV 50 Hz only, Iberian gauge, 87 t, 20.45 m over
  the buffers, 1250 mm wheels, 220 km/h, the speed CP runs them at (Tiago:
  they are built for about 300 km/h; the Spanish 252-009 reached 303 km/h
  in a 1994 test). It hauls five Iberian-gauge intercity coaches, as
  before. A neutral livery in CP's red and grey, without its marks or the
  advertising some carry.
- `es-intercity-loco` and `es-intercity-loco-standard`, after the 252
  series (75 built: 252.001-015 for standard gauge by Siemens and
  Krauss-Maffei, for the Madrid-Seville high-speed line; 60 for Iberian
  gauge under licence by CAF and Macosa): 5600 kW, 90 t, 20.38 m over the
  buffers, 3.0 m wide, approved for 220 km/h (200 km/h in service), 3 kV
  DC and 25 kV 50 Hz. The Iberian-gauge one is an intercity train; the
  standard-gauge one names the high-speed line kind, so it runs on the
  high-speed lines and on standard-gauge main lines. Each hauls seven plain
  intercity coaches of its gauge (`es-intercity-coach`,
  `es-intercity-coach-standard`). Liveries after photographs: white and
  light grey with a dark grey cab surround and roof, a thin blue line on the
  standard-gauge one and a purple one on the Iberian, no operator's marks.

Sources: English, Portuguese and Spanish Wikipedia; a railway forum
(tranvia.org) for which 252s are dual-system (252.001-031: so all the
standard-gauge ones and sixteen Iberian ones; the other 44, DC only, are
not modelled, nor the four later fitted for 1.5 kV DC). Estimates: the
5600's width and heights (the 252's), the cabs' shape and the places of
lamps, grilles, doors and roof equipment (from photographs), the 3.0 m
bogie wheelbase and 1250 mm wheels for both, the dates of the 252's two
versions (1991 and 1992), energy, prices, and the Spanish trains (the real
ones hauled Talgo, Arco and other sets).

**France's double-deck RER unit** (#997, `fr-rer-ng-6` and `fr-rer-ng-7`,
after the RER NG built by Alstom with Bombardier: the SNCF Z 58000 of six
cars, 112 m, on RER E from 13 November 2023, and the Z 58500 of seven
cars, 130 m, on RER D from 13 December 2024). A single-deck motor end car
at each end with the cab, a double-deck motor car inside each, and two or
three double-deck trailers in the middle, every car on two bogies of its
own (not articulated): 2.996 m wide, 140 km/h, 25 kV 50 Hz (5000 kW) and
1.5 kV DC (4000 kW; `power_kw` holds the 25 kV figure), 1.18 m/s² for six
cars and 1.04 m/s² for seven, on standard gauge; two double-leaf doors a
side on every car, 1.3 m (behind the cab, with a gap filler for level
boarding) and 1.95 m on an end car, 1.95 m on the others; Scharfenberg-type
couplers by Dellner (`coupler = "scharfenberg-10"`) and two units coupled
at most (`max_units = 2`, Tiago's decision) (English Wikipedia, Railway
Gazette, Alstom). It is four models: the two end cars (20 m), each with its
train's figures and `formation` (`fr-rer-ng-motor`, then two or three
`fr-rer-ng-trailer`, then the motor car again), and the two double-deck
cars (18 m, the rest of the length shared alike). A double-deck car has a
vestibule at platform level over each bogie, where its doors are, the lower
deck in the well between them and the upper deck over it; a motor car has
its motor bogies and the converter's housing on its roof. An end car has a
single deck at platform level with tall windows, the transformer and
converters under its floor, the cab with a black mask, a wide raked
windscreen and a lamp strip each side under it (`headlight+z`,
`taillight+z`), cab mirrors that fold out on the leading cab (`mirror+z`),
the coupler on the nose, and its pantograph (`pantograph-z`) on a lowered
roof at its inner end. The back half of the unit is drawn turned round, so
under wires of either voltage the leading end car's pantograph rises and
the other folds; with two units coupled each unit's leading end car raises
its own, and the noses where they meet stay dark. The two lengths share
the coupler, so a six-car and a seven-car unit may couple. Its livery is
white with dark window bands, a black cab mask and turquoise doors, without
the operator's name or marks (an operator's livery belongs in a personal
package, #920). The cars come in pairs, so the places are 1564 and 1862
(1563 and 1861 by the sources) and the seats 502 and 602 (Alstom: 501 for
six cars). Estimates: the height (4.32 m), the double-deck cars' length,
each car's seats, standing places, mass (300 t and 344 t; Railway Gazette
gives 300 t and 350 t) and wheelchair places (two by each cab's door), the
wheels, the places of doors, windows, bogies and pantographs (from
photographs), the coupler type, energy and prices. The older
`fr-suburban-double-deck` stays as it was.

**The Paris metro's rolling stock** (#1189, `fr-paris-*`): every type that
has run on it, each available and discontinued by its real years, in its
era's colours, with no operator's name or marks (an operator's livery
belongs in a personal package, #920). The type names stay in names and
descriptions.

| Type | Train (end car id) | Years | Cars | Length | Running gear | Power |
| --- | --- | --- | --- | --- | --- | --- |
| Wooden train of 1900 | `fr-paris-1900` | 1900-1931 | 4 (motor car and three trailers) | 33.65 m | steel, two axles | 600 V |
| Sprague-Thomson | `fr-paris-sprague` | 1908-1983 | 5 | 71.0 m | steel | 600 V, 750 V |
| Nord-Sud | `fr-paris-nord-sud` | 1910-1983 | 5 | 68.0 m | steel | wire and third rail, 600 V, 750 V |
| MA 51 | `fr-paris-ma51` | 1952-1994 | 3, articulated | 36.6 m | steel | 600 V, 750 V |
| MP 51 | `fr-paris-mp51` | 1952-1956 | 1 | 15.4 m | rubber | 600 V |
| MP 55 | `fr-paris-mp55` | 1956-1999 | 4 | 59.0 m | rubber | 600 V, 750 V |
| MP 59 | `fr-paris-mp59` | 1963-2024 | 6 | 90.4 m | rubber | 600 V, 750 V |
| MF 67 | `fr-paris-mf67` | 1967 on | 5 | 73.45 m | steel | 600 V, 750 V |
| MF 67 "Zébulon" | `fr-paris-mf67-zebulon` | 1968-1975 | 5 | 73.45 m | steel | 600 V, 750 V |
| MP 73 | `fr-paris-mp73` | 1974-2026 | 5 | 73.45 m | rubber | 750 V |
| MF 77 | `fr-paris-mf77` | 1978 on | 5 | 77.44 m | steel | 750 V |
| MF 88 | `fr-paris-mf88` | 1993-2026 | 3 | 46.5 m | steel | 750 V |
| MP 89 CC | `fr-paris-mp89cc`, `fr-paris-mp89cc-5` | 1997 on (5 cars 2023) | 6 or 5 | 90.28 m, 75.4 m | rubber | 750 V |
| MP 89 CA (driverless) | `fr-paris-mp89ca` | 1998 on | 6 | 90.28 m | rubber | 750 V |
| MP 05 (driverless) | `fr-paris-mp05` | 2011 on | 6 | 90.28 m | rubber | 750 V |
| MF 01 | `fr-paris-mf01` | 2008 on | 5 | 75.8 m | steel | 750 V |
| MP 14 | `fr-paris-mp14-ca8`, `-ca6`, `-cc5` | 2020 on (6 cars 2022, 5 cars 2023) | 8, 6 or 5 | 120.3 m, 90.2 m, 75.2 m | rubber | 750 V |
| MF 19 | `fr-paris-mf19-5`, `-4`, `fr-paris-mf19-long` | 2025 on (4 cars 2026, long cars 2027) | 5 or 4 | 76.0 m, 60.8 m, 77.4 m | steel | 750 V |

All are standard gauge (1435 mm) and `line_kind = "metro"`, 2.40 m to
2.47 m wide (the network's narrow loading gauge). The network was at 600 V
until 1969 and at 750 V DC since, so stock that ran on both sides of 1969
takes both (`power_systems`). The rubber-tyred types say
`running_gear = "rubber_tyred"` and run only on track equipped for rubber
tyres (TRANSIT.md, "Rubber-tyred metro"); the steel-wheeled types run on
both. A rubber-tyred bogie is drawn with its tyres on the pistes, 1.98 m
apart, steel safety wheels inside them on the rails, and horizontal guide
wheels against the guide bars, whose inner faces are 2.42 m apart
(`ThirdRailLayout.PisteOffset`, `GuideBarOffset`; the generator's
`PM_PISTE` and `PM_BAR` must agree with them).

Each train is an end car with the train's figures and its `formation` of
middle cars (first-class cars in their own colours, as the era had them),
the back half turned round; the middle cars carry no power of their own, so the train's
power is the end cars', and each car its share of the energy (#1373). The trains of
1900 turned on loops at the termini, so one motor car leads
(`end_cars = 1`); the MA 51 is articulated on shared bogies; the MP 51 is
a single car. Doors are double-leaf sliding doors on both sides
(`door+z`, `door-z`), each leaf sliding its own width, and only on the
platform's side (TrafficPresenter's door side; #1192 for island
platforms); the leaf is drawn outside the doorway's recess and the side's
bands and windows each on its own layer, so nothing shows through when the
doors are open or closed. Cab cars carry headlights and tail lights
(`headlight+z`, `taillight+z`; three headlights on the MP 14 and MF 19), the
Nord-Sud its pantograph for the wire.

Sources: French and English Wikipedia's article on each type, Marc
Dufour's "Principe du métro sur pneumatiques", French Wikipedia's "Métro sur
pneumatiques" and "Ligne 14 du métro de Paris", and techno-science.net's pages
on the M1 and the MP 89. Estimates (marked E in the
generator): widths and heights where no source gives them, the oldest
stock's doors and speeds, the MP 59, MP 73 and MP 89 cars' lengths (from the
trains' lengths), the MF 19's cars (from the trains), the rubber-tyred
track's sizes (pistes, guide bars, safety and guide wheels), seats and
standing places per car, masses no source gives, energy and prices; the
MF 67's train is the sum of its bodies, 2 x 15.145 m and 3 x 14.39 m,
73.45 m (the sources' 75.40 m is the overall length, with the ends' projections); the Zébulon's and the Nord-Sud's last years. Left out: the BOA and
MF 67 CX prototypes.

**Narrow-gauge stock** (#966, `core.vehicles-narrow-gauge`, ids `ng-`). Generic
stock for the two narrowest gauges the rules name, with no country: at 600 mm a
four-wheel diesel (5 t, 30 kW, 20 km/h) with open and covered wagons for field,
mine and peat railways, and at 762 mm a four-axle diesel (14 t, 120 kW, 30 km/h)
with open, stanchion (logs) and covered wagons for estate, forest and tourist
lines. Sizes and figures are estimates, the models small (a 1.3 m wide wagon on
600 mm track, 2 m on 762 mm). Narrow-gauge stock is never regauged (#1151), so
these are the stock for those gauges; the other gauges' own stock comes with the
region packs (wave 15), as 1520, 1600 and 1676 mm get standard-gauge stock on
new bogies where its body fits their loading gauge. Generated by
`country_vehicles.py --country narrow-gauge`.

**The Channel Tunnel's stock** (#1196, `core.vehicles-channel-tunnel`, ids
`ct-`): the trains, locomotives and wagons that run through the tunnel, in
one cross-border pack, as stylised models at true scale, in general livery
colours with no operator's name or marks (an operator's livery belongs in a
personal package, #920). The shuttles' carriers list their places in
`carries_vehicles` (a car, a coach and a car on a single-deck carrier, eight
cars on a double-deck one, a lorry on a lorry carrier), so a line of these
trains is a car shuttle (#1197, [TRANSIT.md](TRANSIT.md), "Car shuttles"):
their carriers show the road vehicles really aboard.

| Train or vehicle | Ids | Years | Cars | Length | Power |
| --- | --- | --- | --- | --- | --- |
| Passenger shuttle for cars and coaches | `ct-pax-shuttle` (Class 9 at each end), `ct-pax-sd-loader`, `-sd-carrier`, `-dd-loader`, `-dd-carrier` | 1994 on | 30: a single-deck half (loader, 12 carriers, loader) and a double-deck half (loader, 12 carriers, loader) | 775 m | 25 kV |
| Lorry shuttle, Breda carriers | `ct-hgv-shuttle-breda`, `ct-hgv-carrier-breda` | 1994-2020 | 34: club car, loader, 14 carriers, loader, 14 carriers, loader | 701.7 m | 25 kV |
| Lorry shuttle, Arbel carriers | `ct-hgv-shuttle-arbel`, `ct-hgv-carrier-arbel` | 2000-2012 | 36, 15 carriers a half | 741.7 m | 25 kV |
| Lorry shuttle, open Arbel carriers | `ct-hgv-shuttle-arbel-open`, `ct-hgv-carrier-arbel-open` | 2008 on | 36 | 741.7 m | 25 kV |
| Lorry shuttle, third generation | `ct-hgv-shuttle-wbn`, `ct-hgv-carrier-wbn`, `ct-hgv-loader-wbn`, `-wbn-middle` | 2017 on | 38, 16 carriers a half | 785.0 m | 25 kV |
| Club car of the lorry shuttles | `ct-hgv-club-car` | 1994 on | | 25.72 m | |
| Eurostar Class 373 | `ct-class373` (with third-rail shoes), `ct-class373-e300` (refurbished), `-end-coach`, `-coach` | 1994-2015; e300 2015 on | 20: two power cars, 18 trailers | 393.5 m | 25 kV, 3 kV, 1.5 kV; 750 V third rail until 2015 |
| Eurostar Class 373 "North of London" | `ct-class373-nol` | 1995-2014 | 16 | 318.7 m | as the 373 |
| Eurostar Class 374 | `ct-class374`, `-motor`, `-trailer` | 2015 on | 16, distributed power | 397.2 m | 25 kV, 1.5 kV, 3 kV |
| Class 92 | `ct-class92`, `ct-class92-red` (later livery) | 1994 on; red 2009 on | | 21.36 m | 25 kV wire, 750 V third rail |
| Through-freight wagons | `ct-megafret`, `ct-multifret`, `ct-cargowaggon`, `ct-car-carrier` | 1977 on | | 36.44 m, 20 m, 21.7 m, 27 m | |
| Diesel rescue and works locomotives | `ct-class0001` (Class 0001), `ct-class0031` (Class 0031 shunter) | 1992 on, 1994 on | | 14.4 m, 7.5 m | diesel |
| Works flat | `ct-works-flat` | 1994 on | | 14 m | |

All are standard gauge. The shuttle wagons are built to the tunnel's own
loading gauge, about 4.0 m wide and 5.5 m high (the double-deck carriers
too), so they belong to no other line; everything else fits the lines either
side (under 3 m wide). The shuttles take only the tunnel's and the
terminals' 25 kV; the Class 373 took the third rail into Waterloo until
2007 (`ct-class373` keeps the shoes, the e300 has none); the Class 92 takes
the wire and the third rail; the Class 0001 and 0031 are diesels, so they
reach a train when the current is off.

Each train is a cab car (a Class 9, a 373 power car, a 374 end car) with
its `formation`, `end_cars = 2`, the back half turned round. Back-half
carriers of the lorry shuttles come as `-b` variants built facing back, so
their lorries still face the way the train runs; the passenger shuttle's
double-deck carrier is built facing back, as its half is the back one.

**Loading and unloading.** The shuttles carry their vehicles as load parts
(`load-NN`): the single-deck carrier a car, a coach and a car, the
double-deck carrier four cars on each deck, each lorry carrier one lorry.
Places are people: about 2.5 for each car and 55 for a coach and its cars,
20 on a double-deck carrier; the lorry drivers ride in the club car's 52
seats. Running, the carriers fill from the front by the train's occupancy;
standing, the vehicles drive off the front carrier first over the first
half of the stop, then drive on front first over the second half
(`CarrierLoads`, Moving parts). As the train stands its wagons open:

- every carrier has a fire barrier at each end of each deck, hung from the
  lintel (`hinge-x+90`, `hinge-x-90`), that folds up under the roof;
- the passenger loaders have sliding side doors (`door+z`, `door-z`: two
  6 m doors a side on the double-deck loader, a 10 m opening with two
  leaves on the single-deck one), a bridging plate behind each that folds
  down over the gap to the platform (`hinge-z90`), and on the single-deck
  loader a hood over its outer end that lifts for coaches (`hinge-x-70`);
  the double-deck loader has a ramp inside to the upper deck;
- the lorry loaders lower a side flap to the platform (`hinge-z90`) and
  four propping jacks (`door-y`).

Doors, flaps and plates open on the platform's side only; barriers, hoods
and jacks on both. The coaches of the 373, 374 and club car have double
sliding doors on both sides (`door+z`, `door-z`), the leaves just outside
the body's side so nothing shows through. The cab cars carry headlights
and tail lights, the power cars and Class 9 their pantographs.

Sources: English, French and German Wikipedia on the Class 9, LeShuttle,
the Class 373, Class 374, Class 92, Class 0001 and Class 0031 and the
Channel Tunnel; Getlink's rolling stock pages and press releases; the
BEA-TT and RAIB fire and accident reports (2007, 2009, 2010, 2016); JRTR
26; Kent Rail; Lococarriage's 1995 lecture; Siemens' Velaro e320 sheet;
VTG's Megafret sheet; Network Rail's "International Rail Freight" (2023);
Eurotunnel's Network Statement 2027. Estimates: the shuttle wagons' and
loaders' sizes (the sources give 25 m to 28 m), the hinges' axes, angles
and sizes, the side flaps, the jacks, the ramp and the hood, the Multifret
and Cargowaggon lengths, the Arbel and open-carrier dates, the club car's
seats, people per vehicle, masses no source gives, energy and prices. The
lorry shuttles' lengths are the cars' sum: sources give 650 m for the first
ones and about 800 m for the third generation. The North of London set is
318.7 m against the sources' 312.36 m. Left out: the Class 373's other
variants, the ICE 3 and other trains tested in the tunnel, the construction
locomotives.

### Guided trams on a central rail (#1261)

`core.vehicles-guided-trams`, made by `Tools/assets/guided_trams.py`, holds
trams of the Translohr type: rubber tyres on the road, steered by one
central guide rail that pairs of steel guide wheels clamp on every axle
(`running_gear = "central_rail"`, docs/TRANSIT.md, "Guided trams on a
central rail"). They run only on tram track with a central rail. No gauge
is written: that track has none.

| Asset | Length | Axles | Places | In service from | Runs in |
| --- | --- | --- | --- | --- | --- |
| `translohr-ste3` | 25 m | 4 | 34 seats, 93 standing | 2007 | Paris T5, Padua |
| `translohr-ste4` | 32 m | 5 | 44 seats, 126 standing | 2006 | Clermont-Ferrand, Venice-Mestre |
| `translohr-ste5` (#1285) | 39 m | 6 | 54 seats, 159 standing | 2015 | Medellín (Ayacucho) |
| `translohr-ste6` | 46 m | 7 | 64 seats, 190 standing | 2014 | Paris T6 |

Sourced (#1257: the NTL 2013 comparison and an Alstom Translohr brochure):
the lengths, 2.20 m wide, 2.9 m to the roof, the tightest curve of 10.5 m
(`min_curve_radius_m` and `turning_radius_m`), the steepest grade of 13 %,
at most 9 t an axle, 750 V DC overhead with one pantograph. The years are
each length's first line (Wikipedia, "Translohr"). Estimates: 70 km/h
(French Wikipedia only), places (about 5 standing a square metre), masses
(0.95 t a metre, which keeps every axle under 9 t), power, energy and
prices. The STE5 (#1285) has its length, five modules and five double doors
a side from Spanish Wikipedia's list of the Valle de Aburrá's vehicles, six
axles and 213 places in all from a published comparison of the four lengths,
and 35.7 t empty from Translohr's press dossier for Medellín (the last two
read in search extracts only); its share of seats is an estimate.

The models are stylised and the same on both sides: a cab module at each
end with a sloped nose and a deep windscreen in a black mask, headlights
and tail lights named for their end (`headlight+z`, `taillight-z`, ...),
passenger modules with glazing and a double sliding door each side
(`door+z`, `door-z`), short axle modules between them with the gangway's
dark bellows, twin tyres on each axle 1.7 m apart over the tyre paths, the
guide wheels in a V over the rail, and the pantograph on the middle
passenger module. White with a dark glazing band and grey skirts, as the
Paris trams run; no operator's logo or name. How many modules each length
has is a drawing choice, not the maker's. Each module is a body section of
its own (#1330), so an STE3 bends at six places and an STE6 at twelve.

## Trams of the world (#1264)

`core.vehicles-trams` (`Tools/assets/world_trams.py`) holds trams the
country packs and `core.europe-vehicles` do not cover, each after a real
type in its real colours, without logos. They are drawn from the country
packs' parts (bogies, sliding doors, pantographs, lamps `headlight±z` and
`taillight±z`) and their `asset.toml` is written by
`country_vehicles.vehicle_toml`, so they read like the rest of the stock.

| Id | After | Size | Gauge, power | Tightest curve |
|---|---|---|---|---|
| `tram-train` | the Karlsruhe-type dual-system tram-trains (GT8-100D/2S-M, Stadler CITYLINK VDV TramTrain) | 37.2 × 2.65 m, three sections, 4 doors a side, 100 km/h | 1435 mm; 750 V DC and 15 kV 16.7 Hz | 22 m |
| `hk-double-deck-tram` | Hong Kong Island's double-deck trams | 8.84 × 1.9 m, two decks (4.25 m roof), one two-axle truck, a trolley pole | 1067 mm; 550 V DC (600 V too) | 11.0 m |
| `au-w-class-tram` | Melbourne's W-class (W5/W6) | 14.6 × 2.74 m, drop centre, two bogies, a pantograph | 1435 mm; 600 V DC | 15 m (estimate) |
| `ca-toronto-streetcar` | Toronto's low-floor streetcars (Flexity Outlook), #1317 | 30.2 × 2.54 m, five sections on three bogies, 4 doors on the right, a pantograph and a trolley pole | 1495 mm; 600 V DC | 10.97 m |

- Every one sets `min_curve_radius_m` in `[vehicle_performance]`, the tightest curve
  it takes (#1258 reads it and refuses a corner tighter than the vehicle).
  Sources: Stadler's CITYLINK VDV TramTrain data sheet (2025, "smallest
  traversable curve radius" 22 m, for the Karlsruhe, Saarbrücken and
  Heilbronn networks; 37.2 m, 2.65 m, 750 V DC + 15 kV AC, 100 km/h); a
  1967 Hong Kong Government report as quoted on railforums.co.uk (cars
  "29 feet long, 14 feet 9 inches in height ... designed for ... 36 foot
  radius curves"), with the University of Hong Kong's record of the
  fifth-generation car (8.8 × 1.9 m); for the W class no figure was found:
  Melbourne's old street corners are tighter than the 25 m that Yarra
  Trams' standard CE-019-ST-0006 sets for new track, and 15 m is an
  estimate for a 14.6 m bogie car. W-class size: Tramway Museum Society of
  Victoria (48 ft, 52 seated and 93 standing) and railtram.com.au (the W5's
  2.74 m body against the W2's 2.29 m).
- The tram-train is a tram (`role = "tram"`, `line_kind = "tram"`) marked
  `tram_train = true`, the key the tram-train rule (#1263) reads; its
  `power_systems` take the main line's 15 kV 16.7 Hz as well as the
  street's 750 V DC, as it runs onto main-line track only under a wire it
  takes.
- The Hong Kong car has its doors on its left only (+x in glTF, which the
  game mirrors: the right of a vehicle facing +Z is -x), so it is
  single-ended (`cabs = 1`) and turns on loops, as Hong Kong's do.
- Toronto's streetcar (#1317) is for 1495 mm track, whose curves may be 11 m
  (docs/TRANSIT.md, "What a gauge allows"); the standard-gauge trams also
  built to 1495 mm need wider ones. Its doors are on its right only (-x in glTF) and it has one cab, so a
  line of it needs a loop at each end. Sources: Transit Toronto's page on
  car 4506 (smallest horizontal curve 10,973 mm) and the Toronto Transit
  Commission's operating statistics of 2014, with Wikipedia ("Flexity
  Outlook (Toronto)") and the 2007 specification as quoted on
  stevemunro.ca: 30.20 × 2.54 × 3.84 m, 48.2 t empty, 70 seats, 251
  places at crush load, grades of 8 %, 70 km/h. Estimates: the length of each
  section, the places of bogies, doors and pantograph, 600 kW, energy
  and upkeep.
- The other figures (power, masses, costs, energy) are estimates in the
  manner of the country packs.

`TramAssetsTests` checks the pack (the checks pass without warnings, the
gauges, sizes, power systems and tightest curves), and the wall fittings
below.

## South Asia: `core.region-south-asia` (#971, #779)

`Tools/assets/region_south_asia.py` writes the pack of South Asia: India, Pakistan, Bangladesh, Sri Lanka, Nepal, Bhutan and the Maldives. Every asset says `regions = ["south-asia"]`, so it enters the menus and growth where that region is active. All of it is generic: shapes, sizes and colours come from the region's own designs, with no operator's livery, logo or name, and none copies a real building. Rolling stock is drawn with the parts of `country_vehicles.py`, buildings are fitted to the default ruleset's plots with the same test as `europe_city.py`, and the output is byte-stable on Python 3.11.

- **Rolling stock on 1676 mm** (the Indian broad gauge; 25 kV 50 Hz): an electric and a diesel express locomotive with an express coach, a semi-high-speed set, a suburban EMU, a MEMU and a DEMU, a freight electric, a freight diesel and a shunter, a covered, a tank, a hopper, a container, an open and a covered-hopper wagon, a guard van. There is no cattle wagon (#1365): India's rules put up to ten cattle in an ordinary goods wagon, no source gave the sizes of a wagon of their own, and the general livestock wagon of `core.freight-parts` serves. The generator refuses a 1676 mm body wider than 3.66 m or higher than 4.27 m (the Indian loading gauge with a raised pantograph).
- **Other gauges:** a standard-gauge bullet train, metro cars (a 25 kV overhead metro, a third-rail metro) and a light-rail unit on 1435 mm, a Kolkata-type classic tram with a trolley pole and a low-floor tram on 1435 mm, and a 762 mm hill railway locomotive and coach.
- **Road vehicles:** a mini hatchback, a hatchback, a saloon, a compact SUV, a people carrier, a pickup, a taxi, an auto-rickshaw, an e-rickshaw, a cycle rickshaw, a motorbike and a scooter, minivans, mini trucks, a cargo auto, box, truck-art, container, tanker, refuse, fire, police, ambulance and tow lorries, a tractor with its trolley, and a cattle lorry (#1365): `in-cattle-lorry`, a painted wooden body open to the sky with the 6.9 by 2.4 m floor on which India's rules allow 12 cattle of 300 to 400 kg, its other figures estimates.
- **Buses** keep left, with their doors on the left (+X in the model): a city bus, an air-conditioned low-floor bus, a midibus, a bus-rapid-transit articulated bus, a double-decker, a school bus, a sleeper coach and a shared minibus.
- **Homes:** a colonial bungalow, a courtyard house, a tile-roofed house, a self-built house, a village house, a chawl, stilt-and-four flats, an old-city house, colony flats, a gated-society block, a resettlement slab, podium flats. **Towers at their real height** (24 to 45 floors; 80 to 200 m): residential towers, twin towers, a stepped tower, a glass office tower and a twin-crown office tower. The towers grow in the high-rise zones `residential_tower` and `business_district`; the generator fits them to those zones with the game's test, as it does every other growable.
- **Shops, offices and mixed:** bazaar shops, a dhaba, a fuel station, street-market stalls, a market complex, a mall, a hotel, a government office, a technology campus block, a mid-rise office, a shophouse, an arcade block, a haveli with shops, podium shops and flats.
- **Industry and farms:** a godown, a textile mill, a brick kiln, workshop lanes, a farmstead, a rice mill.
- **Services** (`services/south-asia.lua`, own service types in the existing categories): primary and secondary schools, a health centre, a district hospital, a police station, a fire station, a municipal office, a grain market, a Hindu temple, a Buddhist stupa and vihara and a gurdwara. The game offers a type only where one of its buildings is in an active region.
- **Street props:** a street lamp and a transformer pole (drawn in the frame of the game's own street light column and distribution pole, so a kit's `[models]` can set them in their place), a bus shelter with its stop bay, a bin, a stone bench, a tea stall, a hand pump and a roadside shrine.
- **Name cultures** in `names/*.toml` (`in`, `pk`, `bd`, `lk`, `np`, `bt`, `mv`): invented pairings of common names, in Latin letters.
- **Region kits** in `regions/*.toml`: one for each country, and `south-asia`, the region's own, for a map with no country. They set metric units, `traffic = "left"`, the building tradition `SouthAsia`, the country's currency and names, and the lamp and pole in `[models]`.
- **Gauge glyphs:** `core.pictures` gains `os-gauge-1600` and `os-gauge-1676` for the Irish and Indian broad gauges (`GlyphNames.GaugeGlyphsMm`). With the Iberian 1668 mm they carry their last two figures, 00, 68 and 76, between the rails (#1488).

Not built, and why: street cattle (the game has no animals on roads yet), a Kolkata 1676 mm metro, and the regional road signs (the kits keep the game's metric signs).

## The base game's city assets

`core.europe-city` widens the choice for every zone, so streets do not
repeat, and adds the first public service buildings. 47 assets, again from
across Europe and none a copy of a real building:

- **Homes:** semi-detached houses, Alpine chalet, Dutch and Belgian brick
  row houses, Georgian townhouse, Mediterranean balcony block
  (polykatoikia), post-war residential tower (10 storeys), modern timber
  apartments, grand boulevard block with a mansard, and a courtyard block
  of 60 flats.
- **Shops:** corner café (town centres), petrol station (tanks below the
  forecourt), market hall, department store, city hotel.
- **Offices:** small office building, business park offices, a 23-storey
  office tower.
- **Industry and farming:** workshop, logistics warehouse, sawtooth-roofed
  factory with a chimney, grain silos, farmhouse, timber barn, glasshouse.
- **Services** (type `service`, placed by the services that will use them):
  primary school, kindergarten, health centre, district hospital, fire
  station, police station, town hall, public library, sports hall; and a
  parish church (`landmark`).
- **Street and park:** fountain, playground, picnic table, planter, traffic
  signal, statue, newspaper kiosk, hedge; trees: English oak, lime, olive,
  Canary Island date palm, Lombardy poplar.

Each built-up zone has small and large models (from a small office or a
workshop to a courtyard block or a warehouse), so a plot of any size finds
one. Every model grows on some plot of each zone group it lists under the
default ruleset: the script runs the game's fit test (`PackBuildings.TryFit`
with parking, as `europe_workplaces.py` does) over every plot size, plus
attached plots cut to the model's width, refuses to write a model that fits
none, and `--list` prints the share of plot sizes each one grows on.
`EuropeCityPackTests` checks the size limits again. That is why the models
were cut down to what the zones allow (issue #30): wider than 20 m never
grows in a town centre (`mixed` plots are 8 to 20 m), wider than 40 m or
taller than 25 m never in `commercial`, a model using less than a quarter
of the floor area a plot allows never grows on it (so the kiosk is street
furniture and the workshop has an upper floor), and farmland lets a
building cover only 5 % of its plot. One exception remains: the 23-storey
office tower fits no zone of the default rules (none allows a mainly office
building over 25 m), so it does not grow until a high-rise business zone
exists.

`core.europe-construction` is the **site kit**: site cabin, portable
toilet, skip, tracked excavator, long-reach demolition excavator, concrete
mixer lorry, pallets of bricks, rebar and formwork, mobile crane, and the
slewing top of a tower crane (`tower-crane`: cab, 50 m lattice jib,
counter-jib with its counterweights, tower head, trolley and hook). They are
ordinary `prop` assets (they can be placed by hand too); the game draws them
on building and demolition sites, below. `SiteStages.KitAssets` names the
ones it uses and a test keeps the package in step.

Both packs come from one script:

```
python3 Tools/assets/europe_city.py [--list]
```

`EuropeCityPackTests` checks them like the starter assets: every asset
passes every check with no warning, buildings from 20 m² have a basement,
real sizes are spot-checked, and each package packs and reads back.

## Europe, further assets (`core.region-europe-extra`)

Wave 15 (#1348, issue #1453) filled the gaps the audit found in Europe's own packs, in one pack, 121
assets, written by `Tools/assets/region_europe.py` from `region_europe_rail.py`,
`region_europe_road.py` and `region_europe_buildings.py`. Every asset carries
`regions = ["europe"]`; the models of a nation or a few also carry `countries = [...]`, so a Lisbon map
does not grow Soviet panel blocks (the tags are written into each `asset.toml` by the script until the
shared writers take the arguments). Generic designs in the manner of the region: no operator's name,
livery or mark, no star, hammer and sickle, flag or lettering.

- **Rolling stock, 39 rail vehicles:** 1520 mm stock for the post-Soviet states (3 kV DC, 25 kV and
  dual-voltage freight electrics, a diesel, a shunter, intercity locomotives and coaches, suburban
  and regional units, a high-speed set, a metro car, and ten wagons), Finland's 1524 mm unit and
  locomotive, Nordic 15 kV units and intercity set, Dutch double-deck and intercity units, 3 kV units
  and a locomotive for Poland and Czechia, and Irish 1600 mm units, locomotive and flat wagon under
  the small Irish loading gauge. Freight locomotives name wagons of their own gauge only.
- **Livestock** (#1365): `ru-livestock-wagon` (two decks of sheep, 1975) and `ru-livestock-wagon-long` (29 cattle, 1987) have the
  sizes, empty masses and years of Russia's types 11-240 and 11-267, and carry what stands on their floors, not their rated load;
  `uk-cattle-wagon` is Britain's four-wheeled wagon for seven cattle (1949 to 1975, `countries = ["GB"]`); `livestock-artic-14m` is a
  lorry with a 14 m two-deck trailer.
- **Road, bus and tram, 36 vehicles:** articulated, city and trolleybuses of the east, a shared taxi
  minibus, sightseeing buses (with `-lh` twins), an SUV, a people carrier, a city car, a saloon, a
  4x4 and a two-stroke estate, a scooter, a cargo bike, a touring motorcycle, box, camper and loaf
  vans, a tipper, a curtainsider, a container lorry, a car transporter, a dump truck, a ladder fire
  engine, a tow truck, a gritter, a road sweeper, a tractor and trailer, a combine harvester, a
  London-style cab, and five trams (high-floor and low-floor standard gauge, an articulated one,
  one of 1524 mm, one of 1000 mm).
- **Homes, 22:** a log house, a dacha, cube and Balkan family houses, a courtyard house, a family
  house, a sandstone tenement, a rented town block, brick and gallery-access flats, a house with
  wooden balconies, five, eleven, twelve and sixteen-storey panel blocks, a stepped masonry block, a
  ten-storey gallery block, a market-square townhouse, a stepped-gable house, an arcaded block, and
  two towers of 19 and 25 storeys.
- **Work and farms, 12:** a shopping centre, a department store, a covered bazaar, a hotel slab, a
  six-storey and a 30-storey office tower, a heat and power plant, machine works, lock-up garages, a
  collective farm, a cross-roof farm and a yurt camp.
- **Services, 6** (`services/europe-extra.lua`): a church with onion domes, a timber church, a panel
  school, a polyclinic, an ice rink and a house of culture.
- **Street furniture, 6:** a concrete bus shelter, a glazed wind shelter, a concrete lamp post, a
  play frame, a wayside cross and a bicycle shelter.

The two towers and the 30-storey glass tower are drawn at their real height (59, 78 and 137 m). They grow in
the high-rise zones of the default ruleset (`residential_tower`, 200 m, and `business_district`, 350 m;
#962): the residential towers name the group `residential`, the glass tower `commercial`. The generator
adds both zones to the fit check's table with the ruleset's figures, so every growable fits some plot of
every zone group it lists; the panel blocks fit only the largest plots.

## The base game's road signs

`core.europe-signs` holds 43 vertical traffic signs after the 1968 Vienna
Convention, as most of Europe uses them, each on its own galvanised post:
warnings (red-bordered triangles: other danger, traffic signals, pedestrian
crossing, roundabout, bend), priority (give way, stop, priority road and its
end), prohibitions (red rings: speed limits from 20 to 120 km/h, no entry,
closed to all vehicles, no parking, no stopping, no left or right turn),
mandatory (blue discs: ahead only, turn left or right, keep right,
roundabout, footpath, cycle path) and information (blue squares: pedestrian
crossing, one-way street, parking, no through road). Sizes are the usual
ones for town streets: 600 mm discs, octagons, squares and diamonds, 900 mm
triangles, the bottom edge 2.2 m above the pavement. Each faces +Z, towards
the traffic it speaks to.

Four more stand where the player's junction settings put them
(`JunctionFurniturePresenter`, #563, #564): turning on red allowed (a green
arrow on a small black plate, `turn-on-red`, and `turn-on-red-lh` pointing
left where traffic keeps left), no turn on red (`no-turn-on-red`, a red light
over a turning arrow struck through in a red ring) and the bus gate of a
modal filter (`bus-gate`, a white bus on a blue disc).

Lorry orders (#736) have `lorry-route` (a white lorry under an arrow on a blue square),
`no-through-lorries` and `no-lorries`; road works (#730) have
`warning-road-works`. Each has a mirrored twin ending in `-lh` for countries
that drive on the left, whose picture faces the other way.

**Rail speed boards** (#1002). Lineside boards for speed restrictions on
railway track: black figures on a white board with a black border, on a post
with the board's lower edge 1.6 m up, wider for three figures. One plain look
for every region, in km/h every 10 from 10 to 200 (`rail-speed-10` to
`rail-speed-200`) and in mph every 5 from 5 to 125 (`rail-speed-mph-5` to
`rail-speed-mph-125`), as `RailBoardStyles` names them; a region kit may name
boards of its own (`[rail_boards]`, docs/MODDING.md). Drawn at each end of a
restriction by `JunctionFurniturePresenter` (docs/TRANSIT.md, "Signs").

The faces are flat coloured plates stacked a few millimetres apart (border,
fill, symbol), so they need no textures; digits and letters are drawn from
straight strokes, like a segment display. They are ordinary `prop` assets
(the props menu places them). Generated by `Tools/assets/europe_signs.py`
(sign colours are the `sign_*` materials in `lowpoly.py`); the sign designs
are public regulatory symbols, the models original work. Tests:
`EuropeSignsPackTests` (the checks pass, every family is there, heights and
sizes, the `.osmod` reads back).

## Festive lights (`core.festive`, #785)

Generated by `Tools/assets/festive_lights.py`: seven motifs for the side of a
lamp column (`motif-star`, `-snowflake`, `-bell`, `-flower`, `-crescent`,
`-lantern`, `-diya`) and four runs over a street in spans of 10, 16, 22 and 30 m
between their posts (`string-warm-<n>`, `string-colour-<n>`,
`string-lantern-<n>`, `bunting-<n>`). The game hangs them by the region's calendar
([SKY.md](SKY.md), "Festive lights"). The figures, spans and depth are
`Core/Festivities/FestiveLighting.cs`'s too: change both. The calendars in the
package's `calendars/` are written by hand; the generator leaves them alone.

## The base game's utility works, street blocks, transit stops, catenary and underground

- **`core.europe-utilities`** (`Tools/assets/europe_utilities.py`): a model
  for every utility facility the game builds (`UtilityCatalog`), each
  filling its facility's square site, the asset id being the facility id
  with dashes (`power.grid_hv` is `power-grid-hv`); three smaller facilities
  are drawn as `core.europe-starter`'s models instead, named by their
  `model` (#436): `power.substation_compact` (60/15 kV, 1 × 20 MVA) as
  `substation`, `power.transformer_compact` (250 kVA) as
  `compact-substation`, `water.pump_small` (50 L/s) as `pumping-station`. `UtilityView` draws them
  in place of the facility boxes; the utility map modes keep the coloured
  boxes, and a facility without a model stays a box. A drawn solar plant's
  service building is `power-solar-plant` (its panels and fence are drawn by
  `SolarPlantView`). The pack also has the 60 kV, 150 kV and 220 kV lattice pylons
  (`pylon-60kv`, 22 m; `pylon-150kv`, 32 m; `pylon-220kv`, 40 m), in the style of
  `core.europe-starter`'s 132 kV and 400 kV ones. `UtilityView` stands every
  overhead line on models by voltage (`UtilityView.SupportOf`): the
  distribution pole below 60 kV, the 60 kV pylon (the 132 kV one from a rating of 1320), and the 150,
  220 and 400 kV pylons, turned along the line (to the bisector where two
  lines meet), the wires hanging from the conductor points of each model
  (the generator's `PYLON_CONDUCTORS`, printed by `--list`; keep the view's
  table in step); a box only while a model loads or where no pack has it.
  A downed line's supports (#580) lie where they stood, the same models laid
  down across the line along the ground (`FallenSupports`, #890: a yaw, a
  pitch about the turned X axis and a roll about the support's length,
  `UtilityView.ModelPlace`); on a high-voltage line only one or two pylons
  fall (`DownedPylons`), the others standing with the wires down. The pack
  also has the pieces flood walls, retaining walls, levees, quays and walled
  canal banks are drawn with (#890,
  `NetworkLinesView`, laid out by `WallPieces`): `flood-wall` and
  `flood-wall-coping`; `retaining-wall` (concrete cantilever),
  `retaining-wall-gravity` (masonry), `retaining-wall-sheet-pile` and their
  `retaining-wall-coping` (with a railing) or `sheet-pile-capping`;
  `levee-crest` and `levee-slope`; `quay-wall` and `quay-coping`,
  `quay-coping-bollard` and `quay-coping-fender`; `wall-pier` and
  `wall-pier-cap` at a wall's ends, either side of a gate and over a bend too
  sharp to mitre, and `wall-pier-masonry` and `wall-pier-masonry-cap` for
  gravity walls, quays and canal walls;
  `flood-gate-sill` and `flood-gate-leaf`; `canal-wall` and
  `canal-wall-coping` (a white lock edge), `canal-wall-coping-ladder` and
  `canal-wall-coping-ring`. Each is a metre long along +Z;
  the faces (and a gate leaf) are a metre tall and are stretched in height
  from the ground or bed to the crest, so they carry no detail; the copings,
  caps, railing, bollards and fenders are not stretched and have their top at
  the crest (y = 0). A levee side is a wedge a metre high and 3 m out,
  stretched across and in height alike so its slope stays 1 in 3. The ground
  a piece holds (a retaining wall's high side, a quay's land, a levee side's
  run) is on glTF +X, the left of the line once the import mirrors X; the
  game turns a piece half round for a wall that holds its ground on the right.
  The game shears a piece so its ends meet the next on a bend's bisector;
  each piece that runs along the line (not the piers, caps, bollards,
  fenders, ladders or rings) also has a `-taper-plus` and a `-taper-minus`,
  its far end slanting a quarter metre more or less for each metre across
  (`TAPER_SKEW`, game axes), for the one piece on a stretch whose bends turn
  differently. Tapers are dated as their piece.
  `EuropeUtilitiesPackTests` fails when a facility type has no model, or one
  that does not fit its site.
- **`core.europe-blocks`** (`Tools/assets/europe_blocks.py`): buildings that
  make a street: corner blocks, corner shops and a corner pub (left and right
  hands, a second street front on +X or -X), brick, Flemish and Lisbon
  terraces with end units in both hands, two semi-detached pairs (a whole
  pair per model, since one model stands on one plot), and mid-rise blocks
  with shops below. For shopping streets (the commercial zone, attached):
  corner shops (four storeys, shops all round the ground floor and the cut
  corner, offices and stockrooms above) and the shop at the end of a row (a
  shopfront, offices above, a windowed gable), both hands. These are type
  `commercial` with no flats, so they grow only in `commercial`: a town
  centre lets shops take at most 60 % of a building and the commercial zone
  lets homes take at most 20 %, so no one model suits both. The corner, end
  and middle units carry `placement`, so they grow on corner plots, at the
  ends of rows and between neighbours. The terrace end with a shop (four
  storeys, a shop below three floors of flats, both hands) is the row end
  of the town centre as well as of terraces: homes take three quarters of
  it, within the town centre's 90 % and the terraces' 70 %, where the
  brick terraces' ends, all homes, do not fit a town centre.
- **`core.europe-transit`** (`Tools/assets/europe_transit.py`): tram stop,
  metro entrance, small rail station, rail platform and canopy (20 m
  sections to repeat), bus interchange, taxi rank, bike-share dock and an
  underground mall's glazed stair pavilion (`mall-entrance`, 5 x 8 m, open at
  both ends, drawn by `MallPresenter` at each mall entrance, #572). +Z
  faces where the vehicles stop. The transit tools place stops from
  `TransportCatalog`, which does not list these yet; the props menu shows
  the `prop` ones. `Tools/assets/transit_lifts.py` adds the street lifts
  and funiculars, drawn by their views from the types' asset keys
  (`core.transport/transport/street-lifts.toml`, `funiculars.toml`): an
  iron lift tower in the style of around 1900 and a glass panoramic one,
  each built for one climb (`model_rise`, its upper landing above its foot,
  shaft on the origin, the footbridge leaving at +Z), the cabin (origin on
  its floor), a street and a hill funicular car and a station for each,
  used at either end (origin at rail level in the middle of the car or
  berth, +Z uphill, floors and treads level on the line's design gradient
  when tilted to the track: 18 % street, 40 % hill), all type `transport`.
  `Tools/assets/transit_lines.py` adds the cable cars and monorails, drawn
  by `RopewayView` and `MonorailView` from the types' asset ids
  (`cable-cars.toml`, `monorails.toml`): a 10-seat gondola and a 30-seat
  tricable cabin (type `prop`, drawn by the line, not bought; origin at the
  rope grip, the cabin hanging 4.4 m to its floor, +Z the way it travels,
  hanger and doors on its right, glTF -X); a gondola and a tricable station
  and tower, each built for its type's figures (station 36 x 14 m with the
  rope 6 m above its floor, 50 x 20 m with it at 8 m; the rope on the
  tower's sheaves or saddles 20 m and 40 m up at 5.5 m and 7 m gauge); a
  straddle and a suspended monorail car (type `prop`, one model a car;
  origin at the middle of the car on the beam's top or at the rail), a
  station for each (platforms 7.5 m up, 3.85 m either side of the line;
  70 m and 40 m long) and a pier for each, built with the running surface
  at the type's beam height (a straddle column with beam seats 8.5 m up, a
  suspended portal whose girder clears the bogies 2 m over the rail). The
  structures stand at a typical height and the views stand them where the
  rope or beam needs them, carrying masts, columns, lifts and stairs on
  down to the ground as boxes of the same section. Cabins and cars have a
  `line_livery` material (neutral grey in the file) that the views draw in
  the line's colour.
- **`core.stations`**: the station presets (#1381, kept by hand) and the
  parts of drawn stations, written into its `assets/` folder by
  `Tools/assets/transit_station_parts.py` with europe_transit.py's helpers
  (#1390, docs/TRANSIT.md "Station parts"): `station-part-<key>` for the 26
  parts the station tool places (stairs, escalator, lift, ramp, footbridge,
  underpass, foot crossing, concourse, concourse over the tracks, building,
  street entrance, stairs from the street, canopy, bench, end barrier, end
  ramp, mini-high, airlock, half- and full-height screen doors, ticket gate,
  validator, ticket machine, staff point, control room, vacuum plant) and four
  pieces the view adds (`station-part-support`, a trestle under a deck;
  `station-part-crossing-light`; `station-part-canopy-column`; and
  `station-part-street-stair-well`, a flight of the stairs from the street,
  #1525); type `transport` (dated) but for the
  furniture and the low parts, which are props (`PROPS`). They are drawn in
  the game's axes and mirrored for the glTF X the game negates (on a
  platform the edge is the game's +X); origin on the part's floor in the
  middle of its footprint, length along +Z (an end ramp's top at -Z). The
  props among them show in the props menu too. Each is built for one size, the
  module's `DESIGN` table, which `StationPartModels` repeats and
  `StationPartModelsTests` checks against the asset.toml: the view stretches
  them to the placed part (stairs, escalators and ramps by their rise too)
  or repeats a section along it (footbridge 4 m, underpass 5 m, canopy 10 m,
  screen doors 5 m).
- **`core.freight-parts`** (`Tools/assets/freight_parts.py`, #1363): what drawn
  freight terminals are built from, and the stock no other pack has.
  `freight-<part>`: the rail-mounted gantry and its runway, a rubber-tyred
  gantry, a reach stacker, 40 ft containers in four colours and a chilled one,
  the goods shed, open dock and lorry dock door, ramps for new cars and for
  whole lorries, the bulk loader, conveyor, unloading pit, rotary dumper and
  grab crane, tank and gas racks, tanks for fuel, food and liquefied gas, a
  silo, a stockpile, a log stack, the livestock ramp, an animal pen and the
  cattle that stand in it (#1365), the steel hall and its crane, a forklift, the trailer
  transfer module (its bed is a `gate-left` node) and a parked trailer, new
  cars, a lorry bay, roll cages, the parcel lift and belt, the gate, the
  floodlight, the buffer stop, the hump's control tower, the sign for dangerous
  goods and the bar that shows how full a tank is. Machines and
  buildings are `transport` (dated), the rest props (`PROPS`), which the props
  menu shows too. Drawn in the game's axes and mirrored, like the station
  parts: the track is on the game's +X, the length along +Z, but the origin is
  the ground in the middle of the model's own bounding box, and the size in the
  module's `DESIGN` table is exactly that box. `FreightPartModels` repeats the
  table and says where each stands at a place or a store, stretched, repeated,
  or as many as it is full; a machine that works over the track reaches up to
  5.3 m past its place's edge. `FreightPartModelsTests` checks both.
  Vehicles, with `country_vehicles.py`'s freight bodies: `milk-tank-wagon` and
  `milk-tank-lorry` (`food_grade`), `gas-tank-wagon`, `parcel-wagon`,
  `livestock-wagon` (27 cattle on one deck; twenty are drawn behind the slats as
  load parts), `trailer-wagon` (two semi-trailers on three bogies, the trailers as load
  parts) and `rolling-road-wagon` (`carries_vehicles`: one lorry). The plain id
  is standard gauge; `-1520`, `-1668` and `-1676` are the broad gauges, and the
  milk, gas, parcel and livestock wagons come in `-1600` (Ireland, Victoria, South
  Australia, Brazil; #1695), `-1000` and `-1067` too. Side buffers on
  1435 and 1668 mm, a centre coupler on the others. The 1600 mm gas wagon's
  barrel is slimmer (104 m³), to pass under Ireland's 4.3 m. The livestock
  wagons and the ramp are available from year 1, the first a
  game can start in: live animals go by rail at any date. The ramp climbs across
  its place, from the back up to a landing 1.1 m high at the track, so it needs no
  dead end; two groups of eight cattle fill a pen. The cattle are `animal-cattle`,
  which keeps them out of the props menu like every `animal-` prop. Lengths, masses and
  prices are estimates of the usual kind of each wagon.
  Their glyphs are `os-freight-...` in core.pictures (`FreightGlyphs`), and the
  placards of the UN classes `os-hazard-<class>` (`os-hazard-2-1`): our own simple
  drawings with the class's number, in one colour like every glyph.
  `air-<part>` (`Tools/assets/air_cargo_parts.py`, #1421) are an airport's
  cargo parts, beside the sheds of core.europe-airports: `air-truck-dock` (one
  door, 3.75 m), `air-uld-rack` (one 18 m bay of a high-bay store, 22 m high),
  `air-sort-hub` (126 by 72 m), `air-mail-centre` (54 by 36 m), all dated
  `transport`; and one 18 by 12 m bay of each room, a prop that is its tool's
  picture and stands on no map by itself: `air-cargo-room` (cold),
  `air-dangerous-goods-room`, `air-animal-centre`, `air-vault` and
  `air-bonded-zone`. Origin on the ground in the middle of the box, the front
  (airside; a dock's lorry side) at +Z, mirrored. The game stretches each to
  the drawn part, so the size in `DESIGN` is exactly the model's box, as
  `AirportCargo.ModelSize` repeats it (`AirCargoModelsTests`). Their glyphs are
  `os-air-cargo-...` (`AirCargoGlyphs`).
- **`core.europe-catenary`** (`Tools/assets/europe_catenary.py`): supports
  for traction wires, type `utility` like the power poles. Railway: single
  and twin cantilever masts, 2- and 4-track portals, and a tension mast that
  ends a wire section. Tram: centre and side poles. Trolleybus: a span-wire
  pole and a bracket pole. The wires run along X and each support's +Z
  faces the track it reaches over (turn the far-side copy 180°); the
  generator's `ATTACH` table, printed by `--list`, gives where each mast
  stands and where each wire hangs (rail contact wire 5.5 m, messenger
  6.7 m; tram 6 m; trolleybus 5.8 m, span-wire eye 7 m). The road wire
  presenter stands the span-wire pole along streets with trolleybus wires.
  Railway masts come in families by the wire's power system (#967,
  `CatenaryFamilies`): 25 kV 50/60 Hz, 15 kV 16.7 Hz, 3 kV DC, 1.5 kV DC and the US
  bridges; a family's models are `<family>-rail-...` and any missing one falls back to the
  original set. Each family has all five railway parts (cantilever, twin cantilever, 2- and
  4-track portals, tension mast) with the same wire points as the original set, so the game
  places them alike: `ac-16hz7-` round spun-concrete masts with tubular swivel cantilevers and
  box-beam portals; `dc-3kv-` four-legged lattice masts, heavy braced cantilevers and deep
  lattice portals; `dc-1500v-` slim steel-pipe poles with beam brackets and V-truss beam
  portals; `us-bridge-` built-up lattice columns, lattice cantilever trusses and the north-east
  corridor's catenary bridges. `OverheadWirePresenter` picks the family per mast from the
  line's power system (`RailCrossSection.MastFamily`), or from its kind's rules where a
  ruleset names one (`catenary` in the kind's `rail` table, docs/RULESETS.md, the only way
  to the US bridges); the 1.5 kV DC and US families hang two tracks from a portal rather
  than a twin mast (`CatenaryFamilies.PrefersPortal`). The wires are the same for every family.
  Third-rail rolling stock carries collector shoes on its bogies (#967), dual-mode units and
  locomotives that also run on a third rail too (`shoe()` in `country_vehicles.py`, the
  europe metro car's own in `europe_vehicles.py`); rubber-tyred stock has its lateral shoes
  on the guide bars (#1189).
  Round tight tram corners, as in Lisbon (#1264), two fittings that hang
  where the wires need them, type `prop` (drawn by the wires, not bought)
  and drawn about their fixing rather than the ground: `tram-wall-rosette`,
  a cast rosette bolted to a building's front with a rod insulator and a
  turnbuckle (wall face 0.29 m behind its origin, eye 0.31 m in front, +Z
  out to the street), and `tram-curve-pull-off`, the clamp, registration
  arm and insulator where a pull-off wire holds a tram's contact wire on a
  curve (clamp 0.367 m behind its origin, pulled along +Z). On a street
  with tram wires whose pavement on one side is narrower than 2.1 m (a pole
  0.6 m from the kerb, the pole and 1.2 m to walk past it:
  `TramWireAnchors`), the presenter fixes that side's span wires, and the
  pull-off wires at its junction corners and curves, to a rosette on the
  building's front, 7 m up, instead of a pole; a
  street with a rosette on either side hangs its tram wires from span wires,
  not tram poles. The rosette goes on the wall itself, where a finished
  building's front stands within 3 m of the street's edge and reaches above
  it (#1281, `TramWireAnchors.FrontInReach`, `BuildingFronts`); anywhere
  else a pole stands on the narrow pavement after all. A building going up
  or coming down there has the wires strung again. Every pull-off wire over a tram's contact wire (not a
  railway's, nor one shared with trolleybus wires) clamps it with a
  pull-off fitting.
  On streets with tram wires only it stands a centre pole between two
  tracks on a reservation (a median, planting or buffer between them, or
  tram track of its own), otherwise a side pole at the kerb for each track;
  the arms are stretched or shortened along their length to reach the
  track (centre 0.75 to 1.5 times, side 0.6 to 1.6 times), and where they
  cannot reach, the span-wire poles and a span wire hold the tram wire.
  A street with trolleybus wires one way only (one wire pair) hangs them
  from bracket poles at the nearer kerb, the arm stretched 0.6 to 1.6
  times to reach the pair (#436). Railways (#436): a single track has the
  cantilever mast beside it; on the ground two tracks share a twin
  cantilever mast between them (stretched 0.8 to 1.5 times its 4.5 m, else
  the 2-track portal), three tracks the 2-track portal stretched over the
  outer two and four or more the 4-track portal (0.6 to 2.2 times); on a
  bridge each track keeps its mast on the parapet. Tension masts stand
  beside each track where a wire section ends: at the line's ends and
  junctions (nodes where other than two wired railway segments meet) and
  every 1 400 m along the line (`OverheadWirePresenter.TensionLength`,
  measured along the line, whatever its segments: `OverheadRun`, #837).
- **`core.europe-underground`** (`Tools/assets/europe_underground.py`):
  chambers and fittings (sewer manhole, storm inspection chamber, road
  gully, water valve chamber and cover, gas valve pit, fire hydrant pillar
  and underground hydrant, cable joint bay, telecom chamber), y = 0 at the
  street surface with their pipe stubs along local Z, and 1 m pipe
  sections (water DN150, gas DN125, sewer DN300 and DN600, storm DN400, a
  power duct bank, a fibre duct) that are the same all along, so a run is
  one section stretched along the line (scale Z = length in metres, origin
  on the pipe's underside). Typical depths to the axis: sewer 2.75 m, storm
  1.5 m, water 1.2 m, gas 0.8 m, fibre 0.6 m. All are `prop` for now, so
  they show in the props menu until it can hide them; the underground view
  still draws its own pipes.

Each has a review page made from the generated models and tests like the
other packs (checks without warnings, sizes, the `.osmod` reads back).

## The base game's people, services, parks, waste, workplaces, ports, airports, railways and landmarks

- **`core.europe-people`** (`Tools/assets/europe_people.py`): 22 people at
  true size, all `prop`: 14 walkers (`walker-*`: adults of 1.55 to 1.90 m,
  a teenager, a child, an older man with a stick, people with a bag, a
  briefcase or a backpack, a parent with a pushchair, a wheelchair user),
  three cyclists (`rider-*`, modelled in the coordinates of
  `core.europe-vehicles/bicycle` and drawn at its origin), and people
  standing (`waiting-*`) or sitting on a 0.49 m bench seat (`seated-*`).
  Traffic draws pedestrians as any `walker-*` prop and cyclists as a
  `rider-*` on their bicycle, so a mod adds people by naming them that way;
  wheelchair users and pushchairs are each a quarter as likely. Their limbs
  walk and pedal (Moving parts, below). Props need a 0.3 m footing to pass
  the checks, so each person declares a token one. Waiting passengers and
  people on benches are not drawn yet.
- **`core.europe-services`** (`europe_services.py`): public services beside
  those of `core.europe-city`: secondary school, university faculty and
  research block, medical clinic, pharmacy, care home, post office,
  courthouse, prison, cemetery with chapel, a modern church, a small
  chapel, a mosque and a synagogue (generic, original), small and large fire
  stations (bay doors that rise, `door+y`) and police stations, an
  `ambulance-station` (four bays whose doors rise, crew building, roof sign;
  #890), a `swimming-pool` (glazed 25 m pool hall, entrance and changing wing,
  outdoor leisure pool with a slide on a fenced terrace; #890), a
  `post-sorting-centre` (100 x 76 m: low hall with twelve loading docks and
  trailers, vans' doors, office, a trestle conveyor to a parcel hub; #890,
  the model of `post.sorting`), and two
  ground heliports (#221: `heliport`, an air ambulance's, red; and
  `police-heliport`, blue): a raised 22 m pad with its touchdown circle and
  H, a hangar, a crew building, a fuel tank and a windsock. A
  `crematorium` (chapel of rest, low committal hall, a discreet flue), and
  civil protection's facilities: `emergency-shelter` (a two-level bunker
  32 x 22 m under a lawn, 8 m down, with its entrance pavilion, vents and
  sign: the model reaches below ground, declared as 2 basement levels and
  8.5 m; only the 3.5 m pavilion counts as its height), `warning-siren` (a
  10 m mast), `river-gauge` and `tide-gauge` (huts with a staff gauge or a
  radar arm; the water is on the front, +Z, side, and their bank or quay
  wall reaches a little below ground), `fire-watch-camera` (a 24 m lattice
  mast), `seismic-station`, `weather-radar` (a radome on a 26 m tower) and
  `civil-protection-centre` (operations building, three-bay garage whose
  doors rise, radio mast, helipad marking). Masts and towers declare enough
  storeys to stay under 9 m a storey. Type `service`, centred, front (+Z)
  to the street; `services/*.lua` maps them to their service types
  (docs/design/SERVICES.md), the unstaffed facilities with no jobs.
- **`core.europe-parks`** (`europe_parks.py`): playground (swings and a
  roundabout that move by day), football pitch, five-a-side cage,
  basketball and tennis courts, skate park, fountain, bandstand, allotments,
  pond, square paving (granite and Portuguese wave) and steps, park railing
  and gates (open by day), picnic table, and trees: lime, horse chestnut and
  cherry in summer, autumn and winter (cherry also in blossom), birch in
  autumn and winter, a row of cypresses, an old umbrella pine, an olive and
  two palms. The seasons of a species share one skeleton, as separate
  models, each a seasonal look (`season`, `variant_of`) of the summer tree
  (for the birch, `core.europe-starter`'s), so a placed tree turns with the
  year (see "Seasonal looks"); the looks themselves are not in the menu.
  And whole parks, one model each, that the park service types place
  (`services/parks.lua`, docs/design/SERVICES.md): a small park
  (`pocket-park`, 30 x 30 m), a town square (`town-square`, 40 x 30 m,
  with the fountain's jet) and a town park (`town-park`, 120 x 90 m, with a
  pond and groves). All `prop`.
- **`core.style-rewards`** (`style_rewards.py`, #659): what the achievements of
  the three playing styles unlock ([ACHIEVEMENTS.md](ACHIEVEMENTS.md) "Playing
  styles"), of no country's look: for transit a hall of glass on timber arches
  (`interchange-hall`), an old tram on a plinth, a wheelset sculpture and a
  platform clock; for green a palm house (`great-glasshouse`), a flower clock,
  an insect hotel and a rain garden; for walkable a ramped tower
  (`lookout-spiral`), compass paving, a pergola walk and chess tables. The
  first of each is a `landmark`, the rest are `prop`; none does anything a
  building open to everyone does not.
- **`core.europe-waste`** (`europe_waste.py`): landfill, household recycling
  centre, materials recovery facility, incinerator (#890: tipping hall and bunker,
  furnace hall, flue-gas cleaning, a 70 m stack), transfer station, composting site and
  refuse depot (type `service`), and street containers (`prop`): bring banks
  for four waste streams, underground containers, wheelie and communal bins,
  a recycling litter bin, a clothes bank, a hooklift container. The refuse
  depot is the waste collection service (`services/waste.lua`, issue #283,
  docs/design/SERVICES.md "Garbage"); the other facilities wait for #284.
- **`core.europe-workplaces`** (`europe_workplaces.py`): growable
  workplaces: supermarket, retail park unit, service station, EV charging
  hub, two hotels, covered market, garden centre, a café row with flats
  above; small, mid-rise and headquarters offices and a coworking
  warehouse; three warehouses, a factory with chimneys, food plant, quarry
  and concrete plants, harbour warehouses; a look for each heavy industry
  of the economy (`core.economy/economy/goods.lua`), all current on the
  default start date: mine headframe, oil and gas wellsite
  (`oil-pumpjack`, whose three beam pumps nod, `beam-pump` and
  `pump-crank`), refinery, steel mill, chemical plant, paper mill,
  textile mill, car plant, sawmill and brickworks, their jobs the floor
  area over the industry's `floor_area_per_worker`; vineyard and winery,
  orchard, dairy, olive mill, polytunnels and livestock sheds. The
  generator runs the game's fit test (`PackBuildings.TryFit`, with parking)
  over every plot size of the default ruleset and refuses a model that fits
  none, so farm models are compact yards (farmland covers at most 5 % of a
  plot, at most 1000 m²). The largest heavy-industry plot (120 x 150 m)
  leaves 100 x 125 m inside its setbacks, of which 60 % may be built on and
  45 m high: the refinery and steel mill (96 x 104 m) and the car plant
  (75 x 88 m on two levels) are single-plot units of plants that are far
  bigger in life, and grow only on the largest plots. Of the industry
  looks only the textile mill and sawmill fit light industry too; the rest
  are too big or too tall for it, as their pollution class would keep their
  firms out of it anyway. Chimneys, vents and flares are named
  in `[animation-points]` for the planned smoke, steam and heat haze.
- **`core.europe-ports`**, **`core.europe-airports`**, **`core.europe-railways`**
  (`europe_ports.py`, `europe_airports.py`, `europe_railways.py`, sharing
  `infra.py`): quay sections, a ship-to-shore container crane and a harbour
  crane, container stacks, ferry terminal and linkspan, a passenger ferry
  pier (`ferry-pier`: a 16 m pontoon on guide piles, a gangway hinged at a
  3 m landing on the shore, a shelter; the ferry lines draw it at their own
  piers), a car ferry berth (`car-ferry-pier`: a 44 m two-lane linkspan
  with a footway climbing from a 3 m quay to the ro-pax's car deck 9 m up,
  a lifting gantry on two dolphins with the fenders the ship's stern lies
  against, and a 14 m shore apron with marshalling lanes, a ticket booth
  and a shelter; the car ferry lines draw it at their own piers), marina
  pontoons, lighthouse and bollards (quay edge along X, water on +Z; every
  asset with a `[port]` table, cranes and the ferry terminal included, is
  offered in the props menu, where port facilities are placed, and the
  harbour lighthouse is a landmark, placed from the landmarks menu, #436); two terminals,
  a hangar, a control tower, an airport fire station, a jet bridge, a
  windsock, an airship mooring mast (`airship-mast`: a lattice tower on a
  wheeled truck, its nose cup 12 m up facing +Z, inside a rail circle) and
  a 90 × 30 × 25 m airship hangar (`airship-hangar`, door at -Z), which the
  `air.airship-mast` sites draw, a balloon field's crew hut (`balloon-crew-hut`: a timber hut with an
  awning and an open trailer bay holding basket, envelope, fan and gas cylinders, front at +Z; with
  `windsock` it is the `air.balloon-field` site, and `heliport` is `air.helicopter-tours`' pad, #890),
  and stand, taxiway, runway and threshold pieces, and the parts of #1425: navigation aids
  beside a runway, low and frangible (`ils-localiser`, `ils-glide-path`, `papi`,
  `approach-lights` in 60 m pieces, `vor-beacon`, `rvr-sensor`), `surveillance-radar` and
  `ground-radar` (a turning `antenna` node), `met-station` and `adsb-mlat-mast`; the tower tiers
  `windsock-mast` (`vane`), `afis-hut`, `control-tower-small`, `control-tower` and
  `remote-tower-mast`; `airport-fire-station-small`; fuel parts (`fuel-tank` in its bund,
  `fuel-farm` with three tanks, a pump house and a tanker gantry, `hydrant-pit`, `bowser-bay`);
  the cargo sheds by grade, `cargo-shed-manual`, `cargo-shed` (standard) and
  `cargo-shed-automated` (#1421: walls exactly 90 by 40 m, a 5 m canopy over the airside doors beyond them at +Z,
  a blank back wall for the truck docks the player draws); the piers `terminal-pier` (code C,
  gates 40 m apart) and `terminal-pier-wide` (code E, 80 m apart), bridgeheads 4 m up on both
  long sides; the drawn-only stand props `gse-chocks-cones` and `gse-tail-stand`; the parts of
  heliports and vertiports (#1443: `heli-pad` and `vertipad`, a 26 m site for a 13 m helicopter
  that the game scales, `heli-stand`, `heli-charger`, `heli-fire-station`, `heli-fire-post`,
  `heli-deck`, `heli-column` and `heli-core`, the last three stretched to a roof pad's height)
  and `gbas-station`. The new ones that are not symmetric are mirrored across X at the end
  (`mirror_x`), because the game negates glTF X. Parts face
  +Z with their working side towards the aircraft; a rail depot,
  goods shed, freight sidings, a level crossing with half barriers,
  signals, a signal gantry, a buffer stop, a footbridge and a signal box
  (track along X). Their cranes, barriers, hangar doors and windsock are
  named moving parts the game does not move yet (see Moving parts). The
  level crossing's two posts are nodes of their own (`crossing-post`, at
  the post's foot, the lights facing the approaching traffic), each with
  its `barrier` arm nested in it, both declared in `[animation]` parts:
  the game's level crossings and movable bridges draw one post and its
  arm at each barrier on their own roads, the arm turned up about its
  hinge as it rises and stretched to the road's width
  (`CrossingBarrierModel` in `LevelCrossingPresenter.cs`). The
  quay, cranes, ferry terminal, ferry piers, linkspan and marina carry a `[port]` table
  and work as port facilities when placed on the shore (issue #213, see
  "Ports and piers" above); the airport and railway pieces are not in
  play yet.
  `core.europe-railways` also carries the tram signal heads of #1259, from
  `tram_signals.py` (which europe_railways.py imports): `tram-signal-bars`,
  `tram-signal-bars-north-america`, `tram-signal-arrows`,
  `tram-signal-four-lights`, `tram-signal-t-lights` (#1297) and
  `tram-points-indicator`, only the head (back
  at z = 0, facing +Z, the game stands it on a post), its lenses dark: the
  game lights them itself where Core's `TramSignals.ShapeOf` puts the lamps
  (docs/design/TRAFFIC.md, "Tram signals").
  It also carries the car-shuttle terminal of #1197, `shuttle-terminal`
  (810 by 70 m, from 1930): six check-in booths under a canopy at the road
  gate (the back, -Z), ten marshalling lanes, a service road and concrete
  ramps at both ends of the 800 m platform, symmetric about X; the facility
  `rail.shuttle.terminal` places it ([TRANSIT.md](TRANSIT.md), "Car
  shuttles").
- **`core.europe-landmarks`** (`europe_landmarks.py`): fourteen original,
  generic landmarks for any map, placed by hand: gothic cathedral,
  romanesque church, ruined abbey, hilltop castle, town walls and gate,
  baroque palace, town hall with belfry, clock tower, triumphal arch, opera
  house, a 30 000-seat stadium, lighthouse on a headland, tower windmill
  (its sails turn, `rotor`) and war memorial. They stand for nothing real:
  none is unique or has a location.
- **Left-hand traffic.** Buses board on the kerb side, so
  `core.europe-vehicles` has each bus with doors twice: the base model with
  its doors on the right (-x in glTF) and an `-lh` version with them on the
  left (`city-bus-lh`, `articulated-bus-lh`, `electric-midibus-lh`,
  `trolleybus-lh`), with the same figures and role. `core.europe-signs` has
  `roundabout-lh` and `warning-roundabout-lh` (clockwise) and `keep-left`.
  An asset made for one side says so with `traffic_side = "right"` or
  `"left"`; its counterpart is the same id with or without `-lh`
  (`AssetCatalog.ForSide`). Traffic draws the version for the rules' road
  side (a line's bus the one for the street of its first stop, #1729), a line keeps its base vehicle (the `-lh` buses are not extra line
  types), and role picks leave out the other side's models. The props menu
  offers only the props that fit the road side (`roundabout` with right-hand
  traffic, `roundabout-lh` with left-hand), and lists them again when the
  side changes.

Each has a review page and tests like the other packs.

## The base game's nature (issue #956)

`core.nature` (`Tools/assets/nature.py`) holds what grows wild on every
map's woods, heath, marsh and bare rock, drawn by the thousand
(`WoodsPresenter`, [MAPS.md](MAPS.md) "Woods drawn"), so each model is
low-poly (24 to about 260 triangles): wild spruce, Scots pine and juniper;
oak, beech and birch, each with `-autumn` and `-winter` looks (`season`,
`variant_of`); holm oak, eucalyptus, laurel, a rainforest tree, a wild palm
and an acacia; heather and gorse, scrub, a desert saltbush and reeds; a
boulder, a rock slab and an outcrop.

Two modules add more (issue #964). `nature_west.py`: larch with its seasons,
silver fir, hazel, bilberry and tall grass for every map; Douglas fir, giant
sequoia, sugar maple, aspen, live oak, saguaro, Joshua tree and sagebrush
(North America); yellow ipê, kapok, araucaria, prickly pear, agave and
bougainvillea (Latin America); banksia, ghost gum, grass tree, tree fern and
bottlebrush (Oceania). `nature_east.py`: mangrove (in tropical marshes),
bamboo, banana, oleander, thorn bush and desert tussock for every map; ginkgo,
Japanese maple, Japanese cedar, weeping willow, camphor and azalea (East
Asia); banyan, neem, mango, flame tree, teak and hibiscus (South Asia);
frangipani, dipterocarp and sugar palm (South-East Asia); cedar of Lebanon,
ghaf and pomegranate (Middle East); fever tree, candelabra euphorbia, quiver
tree, protea and papyrus (Africa). A species of one part of the world carries
`regions` and is placed by hand; the biomes, which know only the climate, name
the general ones. The same script writes the package's `vegetation/*.toml`, the seven
biomes that say which of these stand for each climate's conifers,
broadleaves, lone trees, shrubs, reeds and rocks; a package may add its own
biomes or replace one by its id. (The shapes of the ground by climate, `landforms/*.toml`, work the
same way: [MAPS.md](MAPS.md) "Landforms by climate and rock", issue #961.) They are props too, so a player may place
them by hand. Tests: `NaturePackTests`, `VegetationTests`.

## Wildlife

`core.wildlife` (`Tools/assets/wildlife.py`, issue #1690) holds 98 models of
wild animals: on land (`wildlife_land.py`: deer, boar, fox, wolf and bear, and
each region's own, such as moose, jaguar, giraffe, dromedary, tiger, panda and
kangaroo), in fresh and salt water (`wildlife_water.py`: ducks, otters,
crocodiles, fish, dolphins, whales, seals, turtles, penguins) and in the air
(`wildlife_air.py`: gulls, pigeons, crows, storks, birds of prey, parrots,
bats, a flock). The game does not draw them yet.

- They are `prop`s whose id starts with `animal-`, which keeps them out of the
  props menu (`AssetCatalog.AnimalPrefix`): they live on the map by themselves.
- `fauna/<id>.toml` says where each lives: `habitats` (land, fresh-water,
  salt-water, air), `climates` (the biomes of `core.nature`), `covers`,
  `regions` (none: everywhere its climate is), `group` (fewest and most seen
  together), `speed_mps`, `head_down_deg` (how far the head pitches before the
  muzzle meets the ground) and `pose_of` (a standing or swimming pose of
  another).
- Moving parts are nodes named for what they are: `arm-l`/`arm-r` (front legs),
  `leg-l`/`leg-r`, `head`, `tail`, `wing-l`/`wing-r` with `wingtip-l`/`wingtip-r`
  nested in them, `tail-fin`, `fluke`, `flipper-l`/`flipper-r`. The generator's
  docstring gives each one's axis and the exceptions.

## The base game's creatures

`core.creatures` (`Tools/assets/creatures.py`) holds the giant monsters of
god mode's monster attack (issue #356, see "Giant-monster attack" in
[DISASTERS.md](design/DISASTERS.md)): for now one, the **Lodomar**
(`creature-lodomar`), the game's own original creature, a beast of
estuary mud 41 m tall and 127 m long with a ridge of basalt columns, four
barbels and three eyes that glow at night (`light_` material). It is a
`prop`, but props whose id starts with `creature-` are left out of the
props menu: the disaster draws them. Its front legs are `arm-l`/`arm-r`
and its hind legs `leg-l`/`leg-r` (Moving parts), swung at its own stride.
Symmetric across X, so the game's mirrored X does not change it. Tests:
`MonsterAttackTests`.

## The base game's landmarks

`core.landmarks-portugal` holds the first unique landmarks, each at its
real place. They are drawn by a script like the other base-game assets,
stylised and true to scale, from published measurements; what the sources
do not give (shaft diameters, the shape of the equipment head) is drawn in
the same style. Their description in the script lists the sources.

| Asset | Real structure | Height | Where |
| --- | --- | --- | --- |
| `monsanto-telecom-tower` | Torre de Telecomunicações de Monsanto, Lisbon (Altice) | 120 m: a 62 m concrete shaft and equipment head, a 14 m FM section added later, a 20 m triangular VHF tower, and a mast with the 1.65 m UHF sleeve. Designed in 1993 at 106 m | 38.7272065, −9.1890835; ground about 187 m above sea level |
| `monte-da-virgem-telecom-tower` | Torre de Telecomunicações do Monte da Virgem, Vila Nova de Gaia (Altice), the tallest structure in Portugal | 177 m: a 126 m concrete shaft with a viewing room 104 m up, and a 51 m steel mast. Built 1993 to 1995 | 41.11326, −8.59838; ground about 208 m |

The two look alike apart from their height, so one generator
(`transmitter_tower`) draws both from each tower's measurements: the
transmitter hall at the foot, the tapering concrete shaft, the equipment
head with its platforms and microwave link dishes, the steel lattice
sections with their FM and VHF panels, and the UHF sleeve in aviation red
and white with its light and lightning rod. The 177 m often quoted for
Monsanto is Monte da Virgem's height.

Both broadcast digital TV (one national multiplex), FM radio and mobile;
the ranges (Monsanto 60 km TV, 70 km radio; Monte da Virgem 80 km and
90 km; 6 km mobile) are game-design values for open ground, cut to the
radio horizon by the game. Transmitter powers are left out until a
reliable public source gives them.

More stand in the same pack (`LandmarksPackTests`), each at its
OpenStreetMap position (Nominatim; the origin is the centre of the object's
outline), with its heading from the structure's real axis:

| Asset | Real structure | Size | Where |
| --- | --- | --- | --- |
| `torre-de-belem` | Torre de Belém, Lisbon | 30 m; 27 x 43.5 m on the shore; `datum = "sea"`; mirrored for the game's X; [attraction] | 38.6916007, −9.2159255 (way/24341353); 189.5° |
| `ponte-25-de-abril-pilar-7` | Experiência Pilar 7, Lisbon (2017), the visitor centre of the 25 de Abril bridge: a lift tower beside Pilar 7 to a glass viewpoint at the level of the road, the walk to it and two pavilions (#1682) | 101 × 65 m, 75.6 m; `datum = "sea"`; mirrored; `[attraction]` 500, 10–18 h, 6 EUR, closed in storms; `[clearance]` | 38.7002138, −9.1792827 (way/1385138192); 170.2° |
| `ponte-25-de-abril-1966` / `ponte-25-de-abril-viaduto-norte-1966` | The 25 de Abril bridge and its viaduct as they opened in 1966: one pair of main cables, no railway. The first of three stages; the second is today's bridge without the visitor centre (July 1999) | 2 398 m, towers 191 m; `[deck-motorway]` 2 + 2 lanes; `[clearance]` | the places of today's bridge and viaduct |
| `torre-vasco-da-gama` | Torre Vasco da Gama, Lisbon, since the hotel (2012) | 145 m to the flag mast (concrete mast 122 m, crow's nest about 89 to 99 m, 78 m Myriad hotel); 30 x 77.6 m with its sail and hotel; mirrored for the game's X; beacon light; `[attraction]` 600, 10–24 h, 10 EUR | 38.7747411, −9.0912903 (way/1387098203); 92.3° |
| `torre-vasco-da-gama-1998` | … as Expo 98 opened it, with its three-storey base over the river and no hotel: the first of two stages (#1682) | 145 m; 25.2 × 95.3 m; mirrored; beacon light; `[attraction]` 1 000, 10–20 h, 2.50 EUR (estimates) | 38.774738, −9.0911907 (way/1387098203); 92.3° |
| `torre-dos-clerigos` | Torre e Igreja dos Clérigos, Porto | 75.6 m, six storeys, with the baroque church | 41.1457556, −8.6142579 (way/211337881); 70.0° |
| `cristo-rei` | Santuário de Cristo Rei, Almada | 110 m: statue 28 m on an 82 m pedestal; [attraction] | 38.6786025, −9.1713376 (way/87891338); 359.3° |
| `praca-do-comercio` | Praça do Comércio, Lisbon: the paved square with the statue of King José I, the main piece of a site of six (#1682; the streets between the square and its wings are left free) | 134 × 141 m, 16.25 m; mirrored; `[attraction]` 29 300, free | 38.7075295, −9.1364552 (way/677181958); 162.8° |
| `praca-do-comercio-arco-da-rua-augusta` | … Arco da Rua Augusta (1873) with the stone bays beside it and its viewpoint (2013) | 34.8 × 36.9 m, 31 m to the terrace, 39 m to the figures; `[attraction]` 700, 10–19 h, 3.50 EUR | 38.7085213, −9.1368487 (way/41683195); 162.8° |
| `praca-do-comercio-ala-norte-poente` / `-ala-norte-nascente` | … the north wing's two blocks, ten bays of arcade each | 48.6 × 38 m, 17 m to the cornice; no attraction | 38.7084071, −9.137304 (way/96313048) / 38.7086278, −9.1363903 (relation/3282309); 162.8° |
| `praca-do-comercio-ala-poente` / `-ala-nascente` | … the west and east wings, 28 bays of arcade and a 28 m riverside tower each | 36.25 × 157.7 m, 17 m to the cornice; no attraction | 38.7073628, −9.1375367 (way/96315896) / 38.7078688, −9.1354422 (relation/275363); 162.8° |
| `ponte-luis-i` | Ponte Dom Luís I, Porto, two-deck iron arch, since the metro took the upper deck (2005) | 385.25 m deck, arch 172.5 m; `datum = "sea"`; upper deck `[deck-metro]` (light rail, 750 V DC, 2 tracks, standard gauge, 25 km/h as signed, OSM) with a shared pedestrian and cycle path each side at rail level (`[deck-path-west]`, `[deck-path-east]`, `core.footpath`: no shared walking and cycling preset exists yet, so cycling is not declared); lower `[deck-road]` (`core.local-street`: a two-way road with a sidewalk each side, 50 km/h), at 12.9 m above the sea (the APDL's 9.40 m clearance at a 4.40 m tide over a hydrographic zero 2 m below the sea); `[clearance]` | 41.1401159, −8.6095425 (way/835566871); 166.2° |
| `ponte-luis-i-1886` | … as it was from 1886, with a road on both decks: the first of two stages (#1682) | the same size; `datum = "sea"`; upper `[deck-street]` and lower `[deck-road]` (`core.local-street`, 1 + 1 lanes, 50 km/h); `[clearance]` | 41.1401159, −8.6095425 (way/835566871); 166.2° |
| `ponte-da-arrabida` | Ponte da Arrábida, Porto (1963), concrete twin-rib arch | 497 m deck, arch 270 m, deck 70 m up; `datum = "sea"`; `[deck-motorway]` (core.motorway, 3 + 3 lanes, 80 km/h) and a footway each side open to cycles (`[deck-path-west]`, `[deck-path-east]`); `[clearance]` | 41.1474324, −8.6403414 (way/460839285); 169.5° |
| `ponte-infante-d-henrique` | Ponte Infante D. Henrique, Porto (2003), shallow concrete arch under a box beam | 371 m deck, arch 280 m, deck 75 m up; `datum = "sea"`; `[deck-road]` (core.avenue, 2 + 2 lanes) and a footway each side (`[deck-path-west]`, `[deck-path-east]`); `[clearance]` | 41.1410443, −8.6016719 (way/835566537); 171.1° |
| `ponte-de-sao-joao` | Ponte de São João, Porto (1991), railway concrete box girder | 1 073 m, main span 250 m, rails 66 m up; `datum = "sea"`; `[deck-railway]` (heavy, 2 tracks, 25 kV 50 Hz, 1668 mm, 120 km/h); `[clearance]` | 41.1388597, −8.5954222 (way/690242771); 48.6° |
| `aqueduto-das-aguas-livres` | Aqueduto das Águas Livres, Lisbon (1748), stone arcade over the Alcântara valley | 941 m, 35 arches, tallest 65 m; `datum = "sea"`; no deck; mirrored; `[clearance]` | 38.7298991, −9.1700268 (way/675995512); 146.5° |
| `mosteiro-dos-jeronimos` | Mosteiro dos Jerónimos, Lisbon (1501–1601): the church of Santa Maria de Belém with its south portal, domed tower and west porch, the main piece of a site of three (#1682, mirrored) | 104 × 44 m, 48.2 m; `[attraction]` 1 000, free | 38.697729, −9.2054456 (relation/11318402); 162.0° |
| `mosteiro-dos-jeronimos-claustro` | … the two-storey cloister round its garden | 86.5 × 58.6 m, 21.2 m; `[attraction]` 1 700, 10–18 h, closed on Mondays, 18 EUR | 38.6981102, −9.205752 (relation/11318401); 162.0° |
| `mosteiro-dos-jeronimos-ala-dos-museus` | … the long west wing with its four turrets and the ranges round the court (Museu de Marinha, Museu Nacional de Arqueologia) | 191 × 117.8 m, 36.4 m; `[attraction]` museum, 300, 10–18 h, 8 EUR | 38.6977542, −9.2072431 (relation/3258300); 162.0° |
| `castelo-de-sao-jorge` | Castelo de São Jorge, Lisbon, the walled hilltop compound with eleven towers (mirrored) | 142 × 270 m, 26 m; `[attraction]` 9–21 h, 8.50 EUR | 38.7130815, −9.1335723 (way/83388539); 185.0° |
| `palacio-da-pena` | Palácio da Pena, Sintra (1850), the Romantic palace on its peak (stylised layout, mirrored) | 145 × 80 m, 46 m; `[attraction]` 9.5–18.5 h, 20 EUR | 38.7875818, −9.3904924 (way/612095421); 105.0° (the outline's long axis, rechecked) |
| `praca-de-touros-do-campo-pequeno` | Campo Pequeno bullring, Lisbon (1892), neo-Mudéjar brick round with domed towers (mirrored) | 108 × 109 m, 40.6 m; `[attraction]` 6 848 | 38.7425782, −9.1452114 (relation/8872281); 270.0° |
| `estadio-da-luz` | Estádio da Luz, Lisbon (2003), oval bowl, red tiers, roof ring, four arches | 236 × 280 m with plaza and ring road, 43.7 m; `[attraction]` venue 68 100 | 38.7526904, −9.1846893 (way/71229178); 336.0° |
| `canopied-station` | Canopied Station (generic since #917, was `gare-do-oriente`): a railway station on a concrete-arch bridge under a canopy of glass "trees" (stylised) | 78 × 260 m, deck 19 m up, 31.7 m; 8 tracks, 4 platforms | no real place: placed by hand; held from release builds |
| `pavilhao-de-portugal` | Pavilhão de Portugal, Lisbon (1998), building and hanging concrete canopy (stylised) | 85.7 × 176.3 m, canopy 65 × 50 m, 14.75 m | 38.7662636, −9.0950774 (relation/3266709); 183.5° |
| `meo-arena` | MEO Arena, Lisbon (1998), low-slung dome over an oval hall | 233 × 156 m, 34.6 m; `[attraction]` venue 20 000 | 38.7684694, −9.0938956 (way/821784762); 184.5° |
| `arquivo-nacional-da-torre-do-tombo` | Torre do Tombo archive, Lisbon (1990), H-plan white building | 95.4 × 144.3 m, 21.6 m | 38.7547008, −9.1564706 (way/54753984); 158.0° |
| `oceanario-de-lisboa` | Oceanário de Lisboa (1998, Edifício do Mar 2011): the main building on its pier in the dock, the covered walkway and the buildings on the quay, from their OSM outlines (heights are estimates, to refine from Tiago's photos and plans; mirrored) | 77 × 244 m, 21.5 m; `[attraction]` museum, 10–18 h | 38.7627681, −9.093712 (relation/3084517); 359.7° |
| `ponte-vasco-da-gama-viaduto-norte` | Ponte Vasco da Gama (1998), north viaduct | 488 m, 11 spans; the deck 40 m up at the north abutment, on the Sacavém hill where the ground is, rising gently to the main span and 28 m over Linha do Norte (#991); `datum = "sea"`; mirrored; `[deck-motorway]` core.motorway-viaduct 3 + 3 lanes of 3.5 m with a 2.2 m hard shoulder, painted on the model (#946), 90 km/h here (OSM), 120 km/h on the other pieces; each later piece reaches 1.5 m under the one before (#945); `[clearance]` | 38.7862279, −9.1032992 (way/917157032); 83.34° |
| `ponte-vasco-da-gama-viaduto-expo` | … Expo viaduct | 672 m, 12 spans, the road 43 to 51 m up; same decks | 38.7865661, −9.096651 (way/917157032); 90.77° |
| `ponte-vasco-da-gama-ponte-principal` | … cable-stayed main bridge | 826 m, main span 420 m, three pier lines in each side span (72 and 70.6 m out from the pylon, then the end), pylons 147 m, their legs upright over the cross beam and splayed under it to a pointed wall in the water, the road 52 m up, which leaves 47 m under the deck at high tide over the Cala do Norte (#1705); beacon lights | 38.7858457, −9.0880926 (way/405372510); 98.33° |
| `ponte-vasco-da-gama-viaduto-central-1` / `-2` / `-3` | … Central viaduct in thirds (6 531 m, 80 spans; from 51 m at the main bridge down over the Barcas channel, 42 m up there, to 14 m; 30 m over the Samora channel) | 2.1 / 2.2 / 2.2 km | 38.7816475, −9.0721634 (118.33°) / 38.7694412, −9.0527763 (133.65°) / 38.7558615, −9.0345273 (133.68°), all way/917157032 |
| `ponte-vasco-da-gama-viaduto-sul-1` / `-2` | … South viaduct in halves (3 825 m, 45 m spans, four round columns of 2.0 or 1.8 m in every line under one crosshead) | 1.9 km each | 38.7433326, −9.0177017 (133.65°) / 38.7324439, −9.0007739 (123.44°), way/917157032 |

The Vasco da Gama bridge is split into eight pieces because the game's map is a flat plane: over a chord of length L the Earth's surface falls L²/8R below it (R = 6 371 km), 0.1 m over the longest piece (2.2 km) but 5.8 m over the whole 17 km crossing. Each piece has its own place, heading and sea datum, and its deck line ends where the next begins (all within the game's 8 m join tolerance). The claim that it was the first project to allow for the Earth's curvature appears only on tourism and blog pages, with no engineering source, so it is not written into any asset.

The eight pieces are also the units of one blueprint, `blueprints/ponte-vasco-da-gama.json` of the same package (#1623, written by the same generator from the same numbers): a new game on a real map places the bridge as one landmark, with one name and one removal, and no longer as eight assets that nothing links. The props dock shows it once, among the landmarks, and none of the eight pieces; it is not put down by hand, only proposed at its real place (#1665). Its file holds the date it was built (March 1998), its build price and its rebuild price (1,540 million euros of 2025 each, #1669). See docs/MODDING.md, "Units and real places".

Figures not from a source (storey and wall heights, the two decks' levels
over the river, the statue and sail shapes) are stylised; the script's
docstring lists them. Cristo Rei's heading is its square base's, which is
also the monument's axis north to Lisbon (OSM, rechecked 8 December 2026).

[LANDMARKS.md](LANDMARKS.md) lists the structures and which are built.

```
python3 Tools/assets/landmarks_portugal.py [--list]
```

`LandmarksPackTests` checks the pack (every check without a warning, the
heights, the positions, a real map of Lisbon placing Monsanto but not Gaia's
tower, packing) and the landmark, location and broadcast tables themselves.

`core.landmarks-uk` (`Tools/assets/landmarks_uk.py`, `UkLandmarksPackTests`)
holds the United Kingdom's, a pack of their own as LANDMARKS.md asks:

| Asset | Real structure | Size | Where |
| --- | --- | --- | --- |
| `tower-bridge` | Tower Bridge, London (1894), bascule and suspension bridge (#40) | 286.5 m with the abutments; towers 65 m above high water on piers in the Thames, 56.4 m across the bridge and 21.3 m along it; a 61 m opening closed by two bascule leaves (8.6 m headroom shut, 42.5 m open, under the high-level walkways); 82.3 m side spans hung from curved lattice chains; blue and white steelwork | 51.5055166, −0.0753637, the middle of the opening where OSM's two bascule ways meet; heading 202.8°, from the north bank to the south |
| `30-st-mary-axe` | 30 St Mary Axe (the Gherkin): The City of London's bullet-shaped office tower by Foster and Partners, built 2001 to 2004 for Swiss Re on the site of the Baltic Exchange: 180 m and  | 56 × 56 m, 181 m | 51.5144752, -0.0803326 (way/4959489); 0.0° |
| `blackpool-tower` | Blackpool Tower: Blackpool's seaside landmark on the Promenade, opened in 1894 and modelled on the Eiffel Tower: a lattice of four legs painted red rising from the roo | 93 × 62 m, 158 m | 53.8159315, -3.0552424 (way/213940301); 266.0° |
| `bt-tower` | BT Tower: The telecommunications tower in Fitzrovia, London, opened in 1965 as the Post Office Tower: a round concrete shaft of 177 m, 189 m with its aerials, w | 24 × 24 m, 188 m | 51.5214424, -0.1388044 (way/5022282); 0.0° |
| `emley-moor-transmitter` | Emley Moor transmitting station: The Arqiva transmitter above Huddersfield in West Yorkshire, 330 m tall and the tallest freestanding structure in the United Kingdom: a tapered concre | 24 × 24 m, 330 m | 53.6120648, -1.6644672 (way/476925020); 0.0° |
| `forth-bridge` | Forth Bridge: The railway bridge over the Firth of Forth between South and North Queensferry, opened in 1890: Sir John Fowler and Benjamin Baker's cantilever bridge | `datum = "sea"`; 56 × 2529 m, 113 m; towers 583 m apart between their middles, 521 m between their columns, each on four round piers with a `[clearance]` box each; both viaducts with their masonry arches (#1705) | 55.9996435, -3.388206 (way/4074164); 345.0° |
| `humber-bridge` | Humber Bridge: The suspension bridge over the Humber estuary between Hessle and Barton-upon-Humber, opened in 1981 and for 16 years the longest in the world: 2,220 m | `datum = "sea"`; 38 × 2330 m, 160 m | 53.7068526, -0.449921 (way/3996808); 357.1° |
| `palace-of-westminster` | Palace of Westminster: The Houses of Parliament on the Thames: Charles Barry and Augustus Pugin's Gothic Revival palace of 1840 to 1876 around the medieval Westminster Hall, | 290 × 124 m, 98 m | 51.4994725, -0.1247604 (relation/1567699); 97.0° |
| `st-pauls-cathedral` | St Paul's Cathedral: Sir Christopher Wren's cathedral on Ludgate Hill, built 1675 to 1710: 158 m long, its great dome 34 m across over the crossing, the colonnade at 53 m, | 89 × 158 m, 112 m | 51.5137756, -0.09844 (way/369161987); 264.0° |
| `stonehenge` | Stonehenge: The prehistoric stone circle on Salisbury Plain in Wiltshire, begun about 5,000 years ago: the outer ring of 30 sarsen uprights about 4.1 m high carry | 82 × 98 m, 7 m | 51.1790267, -1.825846 (way/37118074); 50.6° |
| `thames-barrier` | Thames Barrier: The flood barrier across the Thames at Woolwich, between Silvertown and New Charlton, built 1974 to 1982 and opened in 1984: 520 m across, nine concre | `datum = "sea"`; 66 × 540 m, 18 m | 51.4973377, 0.0369668 (way/4970577); 174.6° |
| `glass-spire-tower` | Glass Spire Tower (generic since #917, was `the-shard`): a glass tower of 95 floors narrowing to a steel spire | 68 × 73 m, 310 m | no real place: placed by hand; held from release builds |
| `tower-bridge` | Tower Bridge: London's bascule and suspension bridge over the Thames by the Tower of London, opened in 1894: two Victorian Gothic towers 65 m high on piers in the r | `datum = "sea"`; 56.4 × 286.5 m, 68 m | 51.5055166, -0.0753637 (way/378541210); 202.8° |

Its heights are above the sea (`datum = "sea"`, high water taken as 3.3 m),
its road's limit is 20 mph (`[structure] road_speed_kmh = 32`) and its lamps
are `[lights]`. Its two leaves are moving parts, `bascule+z` and `bascule-z`
(each node on its hinge, the leaf reaching to the middle, its counterweighted
tail behind), driven by `bridge`, and its `[movable]` table makes the game
run it as a movable bridge (#39): ships taller than its headroom ask it to
open, the traffic across it waits at barriers while it is open, and the
leaves rise to 86°. Its axis comes from OpenStreetMap (the road's bearing
over the bridge and the outline's agree); the check against the piers in
elevation data, done for the 25 de Abril, is still to do.

```
python3 Tools/assets/landmarks_uk.py [--list]
```

**Movable structures** (#39). A structure asset whose span opens for boats
says so in a `[movable]` table (`MovableSpec`):

```toml
[movable]
kind = "bascule"            # bascule, swing or lift
span_m = 66.6               # the road that moves, along the model's Z: the opening and the leaves' ends over the piers
width_m = 18.0              # the deck's width: the lanes within it stop at the barriers
closed_clearance_m = 8.6    # headroom over the water shut
open_clearance_m = 42.5     # headroom open; 0 for unlimited
motion = 86.0               # a bascule's leaf angle, a swing's turn (degrees); a lift's rise (metres)
warning_s = 120             # lights and barriers before it moves
raise_s = 90                # seconds to open, and to shut
lower_s = 90
centre = [0.0, 13.5, 0.0]   # the middle of the opening on the road, model axes
```

Placed, it becomes a movable bridge like those the bridge tool builds (see
[ROADS.md](ROADS.md), "Movable bridges"): the road segments under its span
are its traffic and its boats' crossings, and a road's own movable span
under it (an OpenStreetMap bascule way) is taken as the asset's. Its moving
parts are driven by `bridge`, how open it is (each instance its own, found
by where it stands, `MovableBridgeParts`), with motions by node name:
`bascule+z` and `bascule-z` (a leaf reaching from its hinge towards +Z or
-Z, tipping up about X), `swingspan` (turns about Y), `liftspan` (rises).

`core.landmarks-spain` (`Tools/assets/landmarks_spain.py`, `SpainLandmarksPackTests`)
holds Spain's:

| Asset | Real structure | Size | Where |
| --- | --- | --- | --- |
| `torre-de-collserola` | Torre de Collserola, Barcelona (1992) | 288.4 m; 13-floor pod to 152 m on a 4.5 m shaft; guyed mast; [broadcast], viewing floor | 41.4172598, 2.1142642 (relation/20725097); north |
| `torrespana-el-piruli` | Torrespaña "El Pirulí", Madrid (1982) | 231 m (220 m shaft); 8-floor head; [broadcast]; closed to visitors | 40.4205164, −3.664196 (way/309746187); north |
| `torre-glories` | Torre Glòries, Barcelona (2005) | 144.4 m, 40 x 37 m oval; Mirador at 125 m | 41.4035197, 2.1895204 (way/44213122); 1.6° |
| `torre-de-hercules` | Torre de Hércules, A Coruña (Roman, restored 1790) | 55 m; 12.7 m square; 34 m Roman and 21 m 18th-century | 43.3859355, −8.406519 (way/255916025); 59.1° |
| `aqueduct-of-segovia` | Aqueduct of Segovia (Roman) | 44 double arches, 22.5 m high plus 6 m foundations, the 53.4° bend; mirrored for the game's X; `[clearance]` | 40.9477132, −4.1173779 (relation/18134148; the mid-run point moved 21 m because the model is recentred); 148.3° |
| `puente-del-alamillo` | Puente del Alamillo, Seville (1992) | 254 m deck (OSM), 200 m main span from the pylon on the west bank, pylon 142 m leaning 32°, 13 cable pairs; `datum = "sea"`; `[deck-road]` and `[deck-road-back]` core.rural-road, 3 lanes each, one way either side of the spine, 60 km/h, at 12 m (the EU-DEM's ground on the approaches); `[deck-path-spine]` core.shared-path, the public walk on the spine (OSM way 332163730) | 37.4133592, −5.9906341 (way/453809114); 90.8° |
| `sagrada-familia` | Sagrada Família, Barcelona (Gaudí), as built in 2026 | Tower of Jesus Christ 172.5 m, Virgin Mary 138 m, Evangelists 135 m, eight apostle towers; the Glory facade is not built; beacon; `[attraction]` | 41.4035614, 2.1743493 (relation/9194723; origin recentred); 134.5° |
| `sagrada-familia-1930` | The same in 1930: the Nativity facade with its four towers and the apse's open walls on an empty plot | 107 m; `[attraction]` | 41.4035578, 2.1743636 (same relation; recentred); 134.5° |
| `sagrada-familia-1976` | The same in 1976: the Passion facade with its four towers faces the Nativity, no nave between | 112.2 m; `[attraction]` | 41.4035543, 2.1743589 (same relation; recentred); 134.5° |
| `sagrada-familia-2010` | The same in November 2010: nave, transept and apse roofed, two cranes, none of the six middle towers | 112.2 m; `[attraction]` | 41.4035382, 2.1743808 (same relation; recentred); 134.5° |
| `seville-cathedral-giralda` | Seville Cathedral, main piece of the site with the Giralda | Gothic body 126 x 76 m, Capilla Real, Patio de los Naranjos; `[attraction]`, the one ticket on both pieces | 37.3859254, −5.9931194 (relation/5641600; recentred); 264.7° |
| `seville-giralda` | The Giralda | 14 m square, 104 m; `[attraction]`, the same ticket | 37.3861883, −5.9925537 (way/310065910); 264.7° |
| `alhambra` | The Nasrid Palaces, main piece of the Alhambra, Granada | Comares tower 45 m, Court of the Myrtles, Court of the Lions; `[attraction]`, the one ticket on each piece it opens; the site has 6 600 visitors a day in all, no Generalife | 37.1774095, −3.5895548 (way/279110939; recentred); 115.8° |
| `alhambra-alcazaba` | The Alcazaba of the Alhambra | 116 x 111 m, Torre de la Vela 26.8 m; `[attraction]` | 37.1771184, −3.5917713 (way/26935518; recentred); 115.8° |
| `alhambra-palace-of-charles-v` | The Palace of Charles V in the Alhambra | 63 m square, 17 m high, round court; `[attraction]` museum, free | 37.1767601, −3.5899387 (relation/2640220); 281.0° |
| `alhambra-partal-and-upper-town` | The Partal and the upper Alhambra | 590 x 211 m on OSM's footprints: the Partal's portico, tower and pool, the church of Santa María (tower 30 m), the convent of San Francisco (Parador), the Calle Real's houses, the Puerta del Vino, gardens with hedges, paths and trees; `[attraction]` | 37.1763401, −3.5880878 (way/117357971; recentred); 115.8° |
| `alhambra-walls` | The Alhambra's walls and towers | 745 x 256 m, walls 9 m, towers 15 m; no visitors of its own | 37.1765197, −3.5887368 (way/92528618; recentred); 115.8° |
| `guggenheim-museum-bilbao` | Guggenheim Museum Bilbao †, a stylised mass of straight-edged blocks | 199 x 138 m, atrium 55 m; `[attraction]` museum | 43.2686492, −2.9335853 (way/118499485; recentred); 152.7° |

The two towers' broadcast ranges, the attractions' hours and tickets and the
Alamillo's deck level are estimates, and no elevations are given; the
script's docstring lists them. The Alamillo's deck ends and its pylon's
place on the west bank were rechecked against OSM on 8 December 2026.

### `core.landmarks-france`

Unique landmarks of France, 12 assets (heading = where the model's front faces, clockwise from north).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `arc-de-triomphe` | Arc de Triomphe: Napoleon's triumphal arch at the centre of the Place Charles de Gaulle in Paris, begun in 1806 and finished in 1836: 49.5 m high, 44.8 m wide and 22.2 | 47 × 25 m, 51 m | 48.8737788, 2.2950402 (way/226413508); 115.3° |
| `eiffel-tower` | Eiffel Tower: The wrought-iron lattice tower on the Champ-de-Mars in Paris, Gustave Eiffel's company, 1889: four curved lattice legs on a 125 m square, joined by ar | 128 × 128 m, 330 m | 48.8582606, 2.2944985 (way/5013364); 44.2° |
| `hollow-cube-arch` | Hollow Cube Arch (generic since #917, was `grande-arche`): a hollow-cube office building with a 70 m opening | 108 × 113 m, 112 m | no real place: placed by hand; held from release builds |
| `millau-viaduct` | Millau Viaduct: The cable-stayed motorway viaduct of the A75 over the Tarn valley near Millau (2004, Michel Virlogeux and Norman Foster): 2,460 m long on seven piers  | `datum = "sea"`; 70 × 2508 m, 397 m | 44.0799773, 3.022642 (way/4296812); 173.6° |
| `mont-saint-michel` | Abbey of Mont-Saint-Michel, main piece of the site: the granite rock on its real ground heights (IGN RGE ALTI), wooded on the north slope, with La Merveille and the abbey church under its spire of 1897 | 281 × 235 m, 151 m | 48.6359686, -1.5114074 (way/211285890); 176.5° |
| `mont-saint-michel-village` | Village and ramparts of Mont-Saint-Michel, the other piece: 74 slate-roofed houses on OSM's footprints up the south and east slopes, the ramparts with their named towers, the Porte du Roy | 267 × 217 m, 56 m | 48.6358761, -1.5112946 (way/41667871); 176.5° |
| `notre-dame-de-paris` | Notre-Dame de Paris: The Gothic cathedral on the Ile de la Cite in Paris, begun in 1163: 128 m long and 48 m across the transept, a west front 43.5 m wide with two towers; as reopened in December 2024 | 48 × 130 m, 96 m | 48.8528979, 2.3498345 (way/201611261); 296.6° |
| `notre-dame-de-paris-1864` | The same as Viollet-le-Duc's restoration left it, until the fire of 2019: the cock on the flèche is green, not gilded | 48 × 130 m, 96 m | the same place |
| `notre-dame-de-paris-2019` | What the fire of April 2019 left: no roof, no flèche, black vaults open over the crossing, scaffolding and a crane; no visitors | 49 × 130 m, 84 m | the same place |
| `phare-de-cordouan` | Cordouan Lighthouse: The lighthouse of Cordouan on its rock in the mouth of the Gironde estuary, begun in 1584 and raised in 1789: 67.5 m high in a ring of stone walls 41  | 43 × 43 m, 68 m | 45.5863198, -1.1733254 (way/100219438); 0.0° |
| `pont-du-gard` | Pont du Gard: The Roman aqueduct bridge over the Gardon near Vers-Pont-du-Gard, about the 1st century AD, carrying the aqueduct of Nimes: three tiers of limestone a | 33 × 278 m, 49 m | 43.947266, 4.5352948 (way/143771287); 131.9° |
| `strasbourg-cathedral` | Strasbourg Cathedral: The Gothic cathedral of Our Lady in Strasbourg, built from 1015 to 1439 in pink Vosges sandstone: 112 m long, a nave 32.6 m high, a west front 51.5 m  | 56 × 118 m, 142 m | 48.5818538, 7.7510029 (relation/3541088); 240.4° |

### `core.landmarks-germany`

Unique landmarks of Germany, 11 assets (heading = where the model's front faces, clockwise from north).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `berliner-fernsehturm` | Berlin Television Tower: Berlin's Fernsehturm at Alexanderplatz, 1969: a concrete shaft 249 m tall carrying a stainless steel sphere 32 m across, with a viewing floor at 204 m | 32 × 32 m, 368 m | 52.5208202, 13.4094214 (way/556435241); 0.0° |
| `brandenburger-tor` | Brandenburg Gate: Berlin's neoclassical triumphal gate on Pariser Platz, 1788 to 1791: twelve Doric columns forming five passages under an attic crowned by the Quadriga | 62 × 13 m, 26 m | 52.5162749, 13.3777024 (way/518071791); 83.0° |
| `commerzbank-tower` | Commerzbank Tower: Frankfurt's Commerzbank headquarters, 1997: a triangular office tower 56 storeys and 259 m high, 300 m with its antenna, round a glazed atrium with ni | 62 × 56 m, 300 m | 50.1112314, 8.6743547 (way/183060777); 358.0° |
| `wave-roof-concert-hall` | Wave-Roofed Concert Hall (generic since #917, was `elbphilharmonie`): a glass concert hall on an old brick warehouse, on a harbour quay | 84 × 110 m, 111 m | no real place: placed by hand; held from release builds |
| `europaturm-frankfurt` | Europaturm Frankfurt: Frankfurt's telecommunications tower, 1979, nicknamed the Ginnheimer Spargel: a concrete shaft 295 m high with a stack of platforms that once held a r | 56 × 56 m, 338 m | 50.1353244, 8.6546342 (way/673138931); 0.0° |
| `fernsehturm-stuttgart` | Stuttgart Television Tower: The world's first television tower of reinforced concrete, 1956, in the hills above Stuttgart: a slim shaft carrying a basket 15 m across with its two | 15 × 15 m, 217 m | 48.7557595, 9.1901682 (way/203951586); 0.0° |
| `heinrich-hertz-turm` | Heinrich Hertz Tower: Hamburg's telecommunications tower, 1968: a concrete shaft 204 m high with a revolving-restaurant platform at 128 m (closed for good), an operating pl | 29 × 29 m, 279 m | 53.5631307, 9.9758122 (node/2720636699); 0.0° |
| `koelner-dom` | Cologne Cathedral: Cologne's Gothic cathedral, begun in 1248 and finished in 1880: a cross-shaped church 144.6 m long with a polygonal choir and its ring of chapels, a f | 87 × 145 m, 157 m | 50.9413042, 6.9581153 (way/4532022); 268.0° |
| `olympiaturm` | Olympic Tower: Munich's television tower in the Olympic Park, built for the 1972 games: a slim concrete shaft carrying a head with a revolving restaurant, a viewing  | 28 × 28 m, 291 m | 48.1744185, 11.5537557 (way/164084344); 0.0° |
| `rheinturm` | Rhine Tower: Duesseldorf's television tower on the Rhine harbour, 1982: a slender concrete shaft with a pod holding the viewing floor and the revolving restaurant  | 38 × 38 m, 240 m | 51.2179516, 6.76165 (way/161648930); 0.0° |
| `schloss-neuschwanstein` | Neuschwanstein Castle: King Ludwig II's fairy-tale castle above the Pollat gorge near Schwangau, begun in 1869 and never finished: a ridge of white limestone buildings some  | 62 × 155 m, 65 m | 47.5575484, 10.7495463 (way/221601969); 249.0° |

### `core.landmarks-mediterranean`

Unique landmarks of Italy, the Vatican, Greece and Turkey, 23 assets (heading = where the model's front faces, clockwise from north).

Four of them are sites of several assets, each one blueprint that keeps the name it had as a single model: `leaning-tower-of-pisa` (the tower, the cathedral, the baptistery and the Camposanto), `st-peters-basilica` (the basilica, the square and the two colonnades), `florence-cathedral` (the cathedral, the campanile and the baptistery) and `parthenon-and-acropolis` (the Parthenon, the Propylaea, the Temple of Athena Nike, the Erechtheion and the walls). A site is one attraction at its main building; the walls and the colonnades say `none = true` under `[attraction]`, so that their size draws nobody.

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `acropolis-walls` | Walls of the Acropolis: The flat top of the rock of Athens, 320 m long, inside its ancient walls, with the Roman Beulé Gate at the foot of the way up and the tall pedestal of | 166 × 318 m, 10 m | 37.9716473, 23.7263816 (relation/4423249); 77.0° |
| `camposanto-of-pisa` | Camposanto of Pisa: Pisa's monumental cemetery, begun in 1277 and finished in 1464, the last building of the cathedral square: a plain white marble wall 128 m long with f | 144 × 46 m, 22 m | 43.7239931, 10.3949837 (relation/154289); 185.7° |
| `colosseum` | Colosseum: The Flavian Amphitheatre of Rome, opened in AD 80: an ellipse 189 by 156 m with an outer wall 48 m high in three arcaded storeys (Doric, Ionic, Corint | 143 × 192 m, 48 m | 41.8903327, 12.49236 (relation/1834818); 82.0° |
| `erechtheion` | Erechtheion: The temple of Athena and Poseidon on the north side of the Acropolis (421 to 406 BC), with three porches of different shape: six Ionic columns to the  | 24 × 29 m, 11 m | 37.9721031, 23.7264497 (way/910010334); 86.0° |
| `florence-baptistery` | Florence Baptistery: The Baptistery of St John in front of the cathedral, one of the oldest buildings of Florence, crowned with its lantern in 1150: an octagon of white an | 35 × 39 m, 39 m | 43.7731482, 11.2550095 (way/166821303); 91.0° |
| `florence-cathedral` | Florence Cathedral: The cathedral of Santa Maria del Fiore in Florence, begun in 1296: 153 m long and 90 m across the transept, a nave 38 m wide under a polychrome marble | 86 × 160 m, 114 m | 43.7731168, 11.2565561 (way/43768260); 271.0° |
| `giottos-campanile` | Giotto's Campanile: The bell tower of Florence Cathedral, begun by Giotto in 1334 and finished in 1359: a square shaft 85 m high and 14.5 m a side in white, pink and gree | 17 × 17 m, 85 m | 43.7728498, 11.2556964 (way/251650632); 271.0° |
| `hagia-sophia` | Hagia Sophia: The great church of Constantinople, built by Justinian in 532 to 537 and a mosque since 1453: a nave 70 m long under a dome 31 m across rising to 55 m | 80 × 100 m, 60 m | 41.0086873, 28.9801633 (way/109862851); 304.0° |
| `leaning-tower-of-pisa` | Leaning Tower of Pisa: The campanile of Pisa's cathedral, begun in 1173 and leaning 3.97 degrees to the south ever since the soft ground gave way under it: 8 storeys of whit | 18 × 20 m, 57 m | 43.7229986, 10.3966324 (relation/12982355); 180.0° |
| `milan-cathedral` | Milan Cathedral: The Duomo of Milan, begun in 1386 and finished in 1965: 158 m long and 92 m across the transept, five aisles in white marble, a facade of five bays be | 90 × 158 m, 108 m | 45.4641844, 9.1916022 (relation/18017026); 270.0° |
| `parthenon-and-acropolis` | Parthenon: The temple of Athena on the Acropolis of Athens (447 to 432 BC): 69.5 by 30.9 m on its stylobate with 8 by 17 Doric columns, shown as it stands today, | 34 × 73 m, 19 m | 37.9715033, 23.7266177 (way/910010406); 77.0° |
| `pisa-baptistery` | Pisa Baptistery: The Baptistery of San Giovanni, begun in 1152 and finished in 1363, the largest in Italy: 107 m round and 55 m high, Romanesque arches below, Gothic g | 39 × 39 m, 55 m | 43.7232678, 10.3941964 (way/22945162); 90.0° |
| `pisa-cathedral` | Pisa Cathedral: The cathedral of Santa Maria Assunta, begun in 1063 and consecrated in 1118, the model of the Pisan Romanesque: white marble banded with grey, blind a | 72 × 101 m, 51 m | 43.7232851, 10.3957162 (way/22945163); 270.0° |
| `ponte-vecchio` | Ponte Vecchio: Florence's medieval bridge over the Arno, rebuilt in stone in 1345: three segmental arches of 27, 30 and 27 m, 95 m long, lined on both sides with gol | 29 × 95 m, 22 m | 43.768023, 11.2531475 (relation/5342094); 25.0° |
| `propylaea` | Propylaea: The monumental gate of the Acropolis, built by Mnesikles from 437 to 432 BC and never finished: six Doric columns to the west, a hall with two rows of | 47 × 32 m, 13 m | 37.9717516, 23.7251191 (relation/12352555); 77.0° |
| `rion-antirion-bridge-antirrio` | Rion–Antirion Bridge, Antirrio side: The Rion-Antirion Bridge (Charilaos Trikoupis Bridge, 2004), which crosses the Gulf of Corinth's strait between the Peloponnese and the mainland: 2,88 | `datum = "sea"`; 48 × 805 m, 161 m | 38.3283976, 21.7689586 (way/1313119980); 336.69° |
| `rion-antirion-bridge-centre` | Rion–Antirion Bridge, middle: The Rion-Antirion Bridge (Charilaos Trikoupis Bridge, 2004), which crosses the Gulf of Corinth's strait between the Peloponnese and the mainland: 2,88 | `datum = "sea"`; 48 × 1120 m, 161 m | 38.3204483, 21.773325 (way/1313119980); 336.69° |
| `rion-antirion-bridge-rio` | Rion–Antirion Bridge, Rio side: The Rion-Antirion Bridge (Charilaos Trikoupis Bridge, 2004), which crosses the Gulf of Corinth's strait between the Peloponnese and the mainland: 2,88 | `datum = "sea"`; 48 × 958 m, 161 m | 38.3118672, 21.7780383 (way/1313119980); 336.69° |
| `st-peters-basilica` | St Peter's Basilica: The papal basilica of the Vatican, rebuilt from 1506 to 1626: 220 m long and 150 m across the transept, a facade 115 m wide and 45 m high with eight c | 156 × 224 m, 137 m | 41.902162, 12.4537408 (way/244159210); 89.0° |
| `st-peters-square` | St Peter's Square: The square in front of the basilica, laid out by Bernini from 1656 to 1667: a paved oval between the two colonnades and a second court up to the steps | 193 × 274 m, 41 m | 41.9022213, 12.4566452 (relation/7012828); 89.0° |
| `st-peters-square-north-colonnade` | St Peter's Square, North Colonnade: The north colonnade of St Peter's Square, by Gian Lorenzo Bernini, 1656 to 1667: four rows of Tuscan columns 13 m high round half the oval, seventy sa | 76 × 283 m, 24 m | 41.9029765, 12.4565648 (way/255907697); 89.0° |
| `st-peters-square-south-colonnade` | St Peter's Square, South Colonnade: The south colonnade of St Peter's Square, by Gian Lorenzo Bernini, 1656 to 1667: four rows of Tuscan columns 13 m high round half the oval, seventy sa | 76 × 283 m, 24 m | 41.9014644, 12.4566036 (way/149958437); 89.0° |
| `temple-of-athena-nike` | Temple of Athena Nike: The small Ionic temple of about 420 BC on the bastion beside the gate of the Acropolis, with four columns in front and four behind. The Ottomans took  | 6 × 9 m, 7 m | 37.9715293, 23.7248881 (relation/12352554); 95.0° |

### `core.landmarks-central-europe`

Unique landmarks of Czechia, Hungary, Slovakia, Austria, Poland, Serbia, Bulgaria and Switzerland, 26 assets (heading = where the model's front faces, clockwise from north). Prague Castle is one landmark in eight pieces, with its cathedral unfinished until 1929; the Avala Tower, the Chain Bridge and the Kapellbrücke have earlier stages too (1965; 1849 and 1915; 1898 and, burnt, 1993), and a stage without a row of its own here shares today's model.

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `avala-tower` | Avala Tower: Belgrade's television tower on Avala hill, rebuilt in 2010 after the 1999 bombing destroyed the 1965 original (Uglješa Bogunovic): a reinforced concre | 22 × 19 m, 205 m | 44.6961778, 20.5144512 (way/656543148); 0.0° |
| `avala-tower-1965` | Avala Tower (1965): the first tower, the same design with a shorter mast, destroyed on 29 April 1999 | 22 × 19 m, 203 m | 44.6961778, 20.5144512 (way/656543148); 0.0° |
| `charles-bridge` | Charles Bridge: Prague's medieval stone bridge over the Vltava, begun by Charles IV in 1357 and finished about 1402 (Peter Parler): 516 m long and nearly 10 m wide on | 16 × 516 m, 47 m | 50.0865874, 14.4105344 (way/119016167); 103.0° |
| `donauturm` | Donauturm: Vienna's Danube Tower in the Donaupark (Hannes Lintl, 1964): a concrete shaft 12 m across at its foot and 6 m at the head, a platform at 150 m, two re | 27 × 27 m, 252 m | 48.2402478, 16.4100567 (way/46965660); 0.0° |
| `gliwice-radio-tower` | Gliwice Radio Tower: The tallest wooden structure in Europe, on the grounds of the old Gleiwitz radio station (Telefunken, 1935): a lattice of impregnated Siberian larch j | 8 × 8 m, 112 m | 50.3133397, 18.6887633 (way/89954086); 0.0° |
| `grande-dixence-dam` | Grande Dixence Dam: The concrete gravity dam at the head of the Val des Dix in Valais, built from 1950 to 1961 by 3,000 workers: 285 m high, the tallest gravity dam in the world, i | `datum = "sea"`; 673 × 220 m, 286 m | 46.0812418, 7.402845 (way/26306915); 0.0° |
| `hungarian-parliament-building` | Hungarian Parliament Building: Imre Steindl's Gothic Revival parliament on the Pest bank of the Danube, finished in 1904: 268 m long, 96 m high under a sixteen-sided central dome, w | 267 × 119 m, 96 m | 47.5070732, 19.0459223 (relation/3199085); 96.0° |
| `kamzik-tv-tower` | Kamzik TV Tower: Bratislava's television tower on the Kamzik hill in the Little Carpathians, opened in 1975: a reinforced concrete core 7 m across carries a head of pl | 23 × 23 m, 194 m | 48.1825739, 17.0947305 (way/230944086); 0.0° |
| `kapellbruecke` | Kapellbrücke and Wasserturm: Lucerne's covered wooden footbridge across the Reuss where it leaves the lake, built about 1365: 204.7 m with its end roofs, bent twice on its way from the sout | 123 × 158 m, 35 m | 47.0516194, 8.3074098 (way/396669328); 0.0° |
| `kapellbruecke-1993` | Kapellbrücke after the fire (1993): the two bridge heads, the Wasserturm and charred piles between them; a footpath on either bank | 123 × 158 m, 35 m | 47.0516194, 8.3074098 (way/396669328); 0.0° |
| `most-snp` | Most SNP (Bridge of the Slovak National Uprising): Bratislava's cable-stayed bridge over the Danube, opened in 1972: 432 m long with a main span of 303 m, a single steel pylon 84.6 m high on the Petrza | 35 × 432 m, 100 m | 48.1381292, 17.104531 (way/378574918); 178.1°. The viaducts and slip ramps beyond both ends are not built: the player builds them with the road tools, or the import brings them (#1715, docs/LANDMARKS.md) |
| `palace-of-culture-and-science` | Palace of Culture and Science: Warsaw's tallest building, a gift of the Soviet Union built in 1952 to 1955 (Lev Rudnev): a stepped tower of 42 floors rising to a roof at 187.68 m an | 267 × 216 m, 237 m | 52.2317111, 21.0059392 (relation/1319250); 249.9° |
| `prague-castle` | New Royal Palace of Prague Castle, the main piece: the ranges round the honour court and the second court and along the south front, the Matthias Gate, the Spanish Hall, the chapel of the Holy Cross | 184 × 262 m, 29 m | 50.0904234, 14.3997719 (way/1568419131); 70.8° |
| `prague-castle-golden-lane` | Golden Lane and its towers: the little houses under the wall walk, the White Tower, Daliborka, the Burgrave's House, the Black Tower | 72 × 143 m, 36 m | 50.0918773, 14.4041894 (way/1568419097); 70.8° |
| `prague-castle-lobkowicz-palace` | Lobkowicz Palace, at the castle's east end | 36 × 73 m, 20 m | 50.0916022, 14.4048726 (relation/3367881); 70.8° |
| `prague-castle-old-royal-palace` | Old Royal Palace: the Vladislav Hall, the Ludwig Wing, the Diet and the church of All Saints | 73 × 116 m, 32 m | 50.0906251, 14.4018929 (way/1568419129); 70.8° |
| `prague-castle-powder-tower` | Powder Tower (Mihulka) and Vikarska Street, with the Chapter Deanery and the New Provost's House | 56 × 190 m, 35 m | 50.0912645, 14.4007865 (way/1568419103); 70.8° |
| `prague-castle-rosenberg-palace` | Rosenberg Palace, the Institute of Noblewomen, round three courts | 62 × 159 m, 23 m | 50.0911481, 14.4034035 (relation/28649); 70.8° |
| `prague-castle-st-george` | St George's Basilica, its red front and two white towers, and the convent | 75 × 150 m, 40 m | 50.0913646, 14.4023218 (way/1568419057); 70.8° |
| `prague-castle-st-vitus` | St Vitus Cathedral as finished in 1929: the Gothic choir with its flying buttresses, the south tower (102.8 m), the west front, and the obelisk before it | 79 × 124 m, 103 m | 50.0907385, 14.4006542 (way/1568419039); 69.4° |
| `prague-castle-st-vitus-1899` | St Vitus Cathedral, unfinished (1899): choir, south tower and west front complete, the nave and transept walls without vaults, tracery or roof | 59 × 124 m, 103 m | 50.0908401, 14.4005947 (way/1568419039); 69.4° |
| `stephansdom` | St. Stephen's Cathedral: Vienna's Gothic cathedral on Stephansplatz, the seat of the archbishop: 107 m long under a roof 38 m high, its south tower rising 136.7 m, the unfinis | 72 × 109 m, 137 m | 48.2084653, 16.3731843 (way/212496461); 305.0° |
| `szechenyi-chain-bridge` | Szechenyi Chain Bridge: Budapest's oldest bridge over the Danube, opened in 1849 (William Tierney Clark, Adam Clark): 375 m with a 202 m main span hung from iron chains betwe | 20 × 375 m, 48 m | 47.4987173, 19.0423323 (way/172699280); 73.9° |
| `szechenyi-chain-bridge-1849` | Szechenyi Chain Bridge (1849): the first iron on the same pylons: lighter chains, a hanger every 1.8 m, a shallow deck between railings of crossed timbers | 20 × 375 m, 48 m | 47.4987173, 19.0423323 (way/172699280); 73.9° |
| `vitosha-tv-tower` | Vitosha TV Tower (Kopitoto): Sofia's television tower on Kopitoto, a rock outcrop of Vitosha mountain above the city at 1,348 m, built in 1985 and 1986 to replace the old Sofia tower: a rei | 18 × 16 m, 186 m | 42.6368975, 23.2438504 (way/230625827); 0.6° |
| `zizkov-television-tower` | Zizkov Television Tower: Prague's television tower on the Mahlerovy sady hill (Vaclav Aulik and Alois Bubak, 1992): three steel tubes with a double wall carry nine pods and a  | 28 × 28 m, 216 m | 50.0810184, 14.4510579 (node/2060618801); 0.0° |

### `core.landmarks-north-europe`

Unique landmarks of the Netherlands, Belgium, Denmark, Sweden, Norway, Finland and Iceland, 20 assets (heading = where the model's front faces, clockwise from north).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `nine-sphere-pavilion` | Nine-Sphere Pavilion (generic since #917, was `atomium`): nine steel spheres joined by tubes, 102 m with its mast | 84 × 94 m, 102 m | no real place: placed by hand; held from release builds |
| `erasmusbrug` | Erasmus Bridge: Rotterdam's cable-stayed bridge over the Nieuwe Maas, 1996, 802 m long with its ramps and 33.8 m wide: near the south bank a single pale blue steel py | `datum = "sea"`; `[deck-road]` core.tram-avenue, 2 + 2 lanes, 50 km/h, with the two tram tracks between them at 60 km/h (`lane_speed_kmh`; OSM way 45662401: standard gauge; its 600 V DC is not declarable on a road deck); 119 × 708 m, 139 m | 51.9096027, 4.4861654 (way/315069701); 122.73° |
| `euromast` | Euromast: Rotterdam's observation tower on the Nieuwe Maas, 1960 by Hugh Maaskant, 185 m with its Space Tower: a concrete shaft 9 m inside with 30 cm walls, a v | 26 × 26 m, 185 m | 51.9054049, 4.4666141 (way/238220164); 0.0° |
| `euromast-1960` | Euromast (1960): the same tower before the Space Tower of 1970, with a flagpole on its roof | 26 × 26 m, 107 m | the same place |
| `gerbrandytoren` | Gerbrandytoren: The Netherlands' main broadcasting tower at IJsselstein, near Lopik, 1961: a concrete tower about 100 m high, its 25 floors full of transmitters, carrying a guy | 389 × 339 m, 367 m | 52.0105045, 5.0532473 (way/54688034); 338.1° |
| `great-belt-east-bridge-sprogoe` | Great Belt East Bridge, Sprogoe approach: A stretch of the Great Belt East Bridge between Zealand and Sprogoe, 6.8 km in all (chainage 5206 to 6760 m from the Zealand end): an approach viaduct | `datum = "sea"`; 50 × 1559 m, 58 m | 55.337635, 11.0029458 (way/379382570); 257.08° |
| `great-belt-east-bridge-zealand-1` | Great Belt East Bridge, Zealand approach 1: A stretch of the Great Belt East Bridge between Zealand and Sprogoe, 6.8 km in all (chainage 0 to 1354 m from the Zealand end): an approach viaduct of | `datum = "sea"`; 42 × 1359 m, 39 m | 55.3481778, 11.0848267 (way/378889740); 258.09° |
| `great-belt-east-bridge-zealand-2` | Great Belt East Bridge, Zealand approach 2: A stretch of the Great Belt East Bridge between Zealand and Sprogoe, 6.8 km in all (chainage 1354 to 2515 m from the Zealand end): an approach viaduct | `datum = "sea"`; 52 × 1162 m, 58 m | 55.3457395, 11.0653819 (way/378889740); 257.58° |
| `great-belt-east-bridge` | Great Belt East Bridge, suspension bridge: A stretch of the Great Belt East Bridge between Zealand and Sprogoe, 6.8 km in all (chainage 2515 to 5206 m from the Zealand end): the suspension brid | `datum = "sea"`; 50 × 2694 m, 254 m | 55.3419128, 11.0356787 (way/378892120); 257.04° |
| `hallgrimskirkja` | Hallgrimskirkja: Reykjavik's Lutheran parish church on Skolavordholt, designed by Gudjon Samuelsson in 1937 and built 1945 to 1986: a concrete tower 74.5 m high, the t | 50 × 68 m, 74 m | 64.1417426, -21.9266397 (relation/6184378); 329.0° |
| `kaknastornet` | Kaknästornet: Stockholm's television tower on Ladugardsgardet, 1967: a square concrete shaft with a star-shaped plan, 34 floors and 155 m, 170 m with its antenna tower. It is | 66 × 73 m, 170 m | 59.3350588, 18.1269022 (way/593144774); 1.8° |
| `maeslantkering` | Maeslant Barrier: The storm surge barrier across the Nieuwe Waterweg at Hook of Holland, 1997, the movable heart of the Delta Works: two hollow gates 210 m long and 22  | 790 × 260 m, 21 m | 51.9547084, 4.1634302 (relation/279919); 309.5° |
| `nasinneula` | Näsinneula: Tampere's observation tower in the Sarkanniemi amusement park, 1971, 168 m with its antenna, the tallest free-standing structure in Finland: a tapering concrete | 67 × 41 m, 168 m | 61.5048929, 23.7429113 (way/680725378); 0.0° |
| `oresund-bridge-denmark-1` | Oresund Bridge, Danish approach 1: A stretch of the Oresund Bridge between Sweden and Denmark (7.8 km in all, chainage 4822 to 6364 m from the Swedish abutment): an approach of 1542 m o | `datum = "sea"`; 45 × 1544 m, 68 m | 55.5797011, 12.8076211 (way/912575184); 293.98° |
| `oresund-bridge-denmark-2` | Oresund Bridge, Danish approach 2: A stretch of the Oresund Bridge between Sweden and Denmark (7.8 km in all, chainage 6364 to 7826 m from the Swedish abutment): an approach of 1462 m o | `datum = "sea"`; 38 × 1467 m, 44 m | 55.5858098, 12.7863103 (way/912575184); 299.61° |
| `oresund-bridge-sweden-1` | Oresund Bridge, Swedish approach 1: A stretch of the Oresund Bridge between Sweden and Denmark (7.8 km in all, chainage 0 to 1765 m from the Swedish abutment): an approach of 1765 m on p | `datum = "sea"`; 49 × 1769 m, 37 m | 55.5666286, 12.878654 (way/370256014); 279.65° |
| `oresund-bridge-sweden-2` | Oresund Bridge, Swedish approach 2: A stretch of the Oresund Bridge between Sweden and Denmark (7.8 km in all, chainage 1765 to 3731 m from the Swedish abutment): an approach of 1966 m o | `datum = "sea"`; 56 × 1967 m, 68 m | 55.5705481, 12.8498407 (way/370256014); 287.19° |
| `oresund-bridge` | Oresund Bridge, cable-stayed bridge: A stretch of the Oresund Bridge between Sweden and Denmark (7.8 km in all, chainage 3731 to 4822 m from the Swedish abutment): the cable-stayed bridge | `datum = "sea"`; 30 × 1094 m, 204 m | 55.5751321, 12.8269416 (way/370256014); 292.0° |
| `oslo-opera-house` | Oslo Opera House: The home of the Norwegian opera and ballet on the fjord at Bjorvika, opened 2008, designed by Snohetta: a faceted white building whose roof slopes dow | 226 × 123 m, 55 m | 59.9074735, 10.7526474 (way/810259696); 198.0° |
| `twisting-tower` | Twisting Tower (generic since #917, was `turning-torso`): a residential tower whose nine segments turn 90 degrees | 46 × 46 m, 190 m | no real place: placed by hand; held from release builds |

### `core.landmarks-east-europe`

Unique landmarks of Estonia, Latvia, Lithuania, Russia and Ukraine, 7 assets (heading = where the model's front faces, clockwise from north).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `kyiv-tv-tower` | Kyiv TV Tower: Kyiv's television tower in Syrets, 1973, 385 m: the first all-welded steel tower, four inclined lattice legs carrying a round lattice shaft with technical level | 76 × 76 m, 385 m | 50.4711837, 30.4534684 (way/983918616); 2.4° |
| `lakhta-center` | Lakhta Center: Gazprom's headquarters tower on the Gulf of Finland at Lakhta, Saint Petersburg, finished in 2019: an office tower of 87 storeys, 462 m to the top of its spire. | 71 × 71 m, 462 m | 59.9870308, 30.1781007 (relation/18102137); 0.0° |
| `ostankino-tower` | Ostankino Tower: Moscow's television tower, 1967: ten concrete legs carrying a prestressed concrete shaft to 385 m, a head with an enclosed deck at 337 m, the Seventh  | 59 × 59 m, 540 m | 55.8197298, 37.6116555 (relation/3440930); 0.0° |
| `riga-radio-tv-tower` | Riga Radio and TV Tower: Latvia's broadcasting tower on Zakusala, an island in the Daugava, 1989: three concrete pillars and a central building up to 88 m, a middle section cl | 74 × 74 m, 368 m | 56.9239661, 24.1369244 (way/87780397); 0.0° |
| `shukhov-tower` | Shukhov Tower: Moscow's radio tower on Shabolovka, Vladimir Shukhov's steel hyperboloid lattice of 1922: six stacked sections of straight rods that cross in a net, 1 | 44 × 44 m, 154 m | 55.7173218, 37.6115936 (relation/1453198); 0.0° |
| `tallinn-tv-tower` | Tallinn TV Tower: Tallinn's television tower in Pirita, built for the 1980 Olympic regatta: a concrete shaft 190 m high carrying a head with a viewing deck at 170 m and | 50 × 50 m, 314 m | 59.4712122, 24.8874391 (way/26918147); 0.0° |
| `vilnius-tv-tower` | Vilnius TV Tower: Vilnius's television tower on the Karoliniskes hill, 1980: a hollow reinforced concrete shaft about 190 m high with a rotating restaurant at 165 m and | 30 × 30 m, 326 m | 54.6871468, 25.214721 (node/4515277514); 0.0° |

The packs below hold landmarks outside Europe (docs/LANDMARKS_WORLD.md, #918): one pack per country with three or more
of their entries, one per region for the rest. Entries marked † there are stylised from overall sizes only; those built
by 23 December 2026 ship with the game (docs/LANDMARKS_WORLD.md, "Rights"). Geometry (positions, lengths, spans, outlines) comes from
OpenStreetMap and heights from Wikidata. Bridge approaches are not built: they are built in the game by snapping
ordinary viaducts to the deck ends (#925). Lanes the game cannot yet express (reversible, single alternating,
motorcycle-only) wait for #926. Names are the usual English names, also where the local name is in Latin script; local and native forms come later as
each asset's translations (#821).

### `core.landmarks-us`

Unique landmarks of the United States, 14 assets (heading = where the model's front faces, clockwise from north).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `aloha-tower` | Aloha Tower: The observation tower on Honolulu Harbor, opened in 1926 and once its lighthouse: a square tower 56 m high to the top of its mast, with a clock on each face und | 14 × 14 m, 56 m | 21.3070596, -157.8660115 (way/61956192); 333.44° |
| `brooklyn-bridge` | Brooklyn Bridge: New York's suspension bridge over the East River from Brooklyn to Manhattan, opened in 1883: a main span of 486.3 m between two towers 84 m high, each pierced b | `datum = "sea"`; 44 × 1211 m, 84 m; decks `core.trunk-road`, one way each, 3 lanes to Brooklyn and 2 to Manhattan, `core.cycle-track`, `core.footpath`, 48 km/h | 40.7055977, -73.9962386 (way/375157262); 316.33° |
| `chrysler-building` | Chrysler Building: The Art Deco skyscraper on Lexington Avenue in Manhattan by William Van Alen, completed in 1930 and for a few months the world's tallest building: a tower of white brick rising from its setbacks, steel eagles at its corners, a crown of stainless steel arches with triangular windows like a sunburst, and a spire to 318.9 m. | 63 × 64 m, 318.9 m | 40.7515966, -73.975342 (way/42500770); 299.0° |
| `golden-gate-bridge` | Golden Gate Bridge: San Francisco's suspension bridge across the Golden Gate, opened in 1937: a main span of 1 280 m between two towers 227 m high, painted orange, the deck about 8 | `datum = "sea"`; 48 × 2295 m, 227 m; decks `core.motorway 3+3 lanes`, `core.shared-path`, `core.cycle-track`, 72 km/h | 37.8192647, -122.4785064 (relation/21407754); 354.71° |
| `hell-gate-bridge` | Hell Gate Bridge: New York's steel arch railway bridge over the Hell Gate, from Wards Island to Queens, opened in 1916: a deep red trussed arch of 310 m, its top 93 m above the water, between two stone towers, the floor hung from it 41 m up. The Northeast Corridor crosses it on two electrified tracks, with a freight track beside them. | `datum = "sea"`; 44 × 357 m, 93 m; decks `heavy` 2 tracks 1435 mm overhead 12.5 kV 60 Hz, `heavy` 1 track 1435 mm not electrified (16 km/h), 97 km/h | 40.7825334, -73.9220211 (way/394608567); 134.7° |
| `hell-gate-bridge-bronx` | Hell Gate Bridge, Bronx viaduct: The end of the Hell Gate Bridge's approaches in the Bronx: a viaduct of red plate girders over the streets of Port Morris, with the two electrified tracks of the Northeast Corridor. | `datum = "sea"`; 14 × 496 m; rails 20 m to 15 m; deck `heavy` 2 tracks overhead 12.5 kV 60 Hz, 97 km/h | 40.80184, -73.9112786 (way/1025016756); 217.37° |
| `hell-gate-bridge-bronx-freight` | Hell Gate Bridge, Bronx freight viaduct: The end of the Hell Gate Bridge's approaches in the Bronx: the viaduct of red plate girders that takes the freight track down over the streets of Port Morris, beside that of the Northeast Corridor. Built for two tracks, it has one left. | `datum = "sea"`; 16 × 498 m; rails 20 m to 15 m; deck `heavy` 1 track not electrified, 16 km/h | 40.8017447, -73.9111232 (way/5703125); 218.04° |
| `hell-gate-bridge-queens` | Hell Gate Bridge, Queens viaduct: The long viaduct that brings the railway down from the Hell Gate Bridge across Astoria, built with it: 1.8 km of red plate girders on tall arched piers of concrete, over some twenty streets, the elevated subway and the Grand Central Parkway, to the embankment beyond. The Northeast Corridor's two electrified tracks and the freight track carry on along it from the arch. | `datum = "sea"`; 146 × 1814 m; rails 44.5 m to 31 m; decks `heavy` 2 tracks overhead 12.5 kV 60 Hz, `heavy` 1 track not electrified (16 km/h), 97 km/h | 40.7751306, -73.9136508 (way/340283552); 144.34° |
| `hell-gate-bridge-randalls-island` | Hell Gate Bridge, Randalls Island viaduct: The approach to the Hell Gate Bridge across Randalls Island, built with it: red plate girders on arched concrete piers, and the bridge over the Bronx Kill, two spans of through trusses between blocks of stone. On the Bronx shore the viaduct forks in two. The Northeast Corridor's two electrified tracks and the freight track carry on along it from the arch. | `datum = "sea"`; 62 × 1073 m; rails 33 m to 20 m; decks `heavy` 2 tracks overhead 12.5 kV 60 Hz, `heavy` 1 track not electrified (16 km/h), 97 km/h | 40.7967094, -73.9175815 (way/1256780010); 223.99° |
| `hell-gate-bridge-wards-island` | Hell Gate Bridge, Wards Island viaduct: The approach to the Hell Gate Bridge across Wards Island, built with it: thirty spans of red plate girders in a wide curve on arched concrete piers up to 36 m high, and the bridge over the Little Hell Gate, since filled in: four spans whose trusses hang under the floor like bows, on pairs of round piers between stone towers. The Northeast Corridor's two electrified tracks and the freight track carry on along it from the arch. | `datum = "sea"`; 268 × 1080 m; rails 44.5 m to 33 m; decks `heavy` 2 tracks overhead 12.5 kV 60 Hz, `heavy` 1 track not electrified (16 km/h), 97 km/h | 40.7885464, -73.9240698 (way/1256780010); 187.84° |
| `iolani-palace` | ʻIolani Palace: The former royal residence and capitol of Hawaii in Honolulu, completed in 1879: a building of three storeys with verandas round it, a tower at each corner and  | 43 × 33 m, 23 m | 21.3068155, -157.8587646 (way/67136074); 229.16° |
| `statue-of-liberty` | Statue of Liberty: Liberty Enlightening the World, the copper statue by Frederic Auguste Bartholdi on Liberty Island in New York Harbor, dedicated in 1886: a robed woman 46 m high | 97 × 101 m, 93 m | 40.6892326, -74.0445353 (way/32965412); 150.0° |
| `united-states-capitol` | United States Capitol: The seat of the United States Congress on Capitol Hill in Washington, begun in 1793: a white marble building 229 m long, the Senate in its north wing and the House of Representatives in its south wing, porticoes and broad stairs on its East Front, and over the rotunda the great dome with the statue of Freedom, 88 m high. Open to visitors Monday to Saturday. | 266 × 138 m, 88 m | 38.8898148, -77.009122 (way/66418809); 90.0° |
| `washington-monument` | Washington Monument: The marble obelisk on the National Mall in Washington to the first president, begun in 1848 and finished in 1884: 169 m high, its stone changing shade where the work stopped for years, with windows at the foot of its point and fifty flags in a ring round it. A lift takes visitors up; entry is by timed tickets, free on the day. | 81 × 81 m, 169.05 m | 38.889475, -77.0352421 (way/766761337); 90.0° |

Generated by `Tools/assets/landmarks_us.py`; docs/LANDMARKS_WORLD.md entries 113 to 115, 119, 120, 124, 125, 332 and 333. The approaches of the Golden Gate Bridge (the viaducts from the Presidio and to Vista Point) and the Brooklyn Bridge's approach ramps are not built: they will be built in the game by snapping ordinary viaducts to the deck ends (#925). The Golden Gate's south anchorage stands beyond the end of its deck, where the approach from the Presidio passes over it. The Brooklyn Bridge's anchorages are 40 m long; the approaches' masonry behind them, up to the deck's ends, stops short of the Brooklyn-Queens Expressway, which passes under the Brooklyn end on a slant. The Hell Gate Bridge is six pieces, 4.9 km from the embankment in Queens to the streets of Port Morris: the curved viaducts are swept along OSM's tracks and meet the arch and each other to the centimetre. The Golden Gate's East Sidewalk is a shared path (OSM: foot and bicycle designated), its West Sidewalk a cycle track.

### `core.landmarks-north-america`

Unique landmarks of Canada, Mexico and Panama, 11 assets (heading = where the model's front faces, clockwise from north).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `bridge-of-the-americas` | Bridge of the Americas: The steel bridge over the Pacific entrance of the Panama Canal at Balboa, opened in 1962 and for decades the only fixed road between the two continents: a main span of 344 m with a tied arch in its middle, 106 m high, on cantilever arms reaching out from the piers. It carries four lanes, with a footway on each side. | `datum = "sea"`; 29 × 580 m, 106 m; decks `core.trunk-road 2+2 lanes`, 2 × `core.footpath`, 60 km/h | 8.9432286, -79.5649256 (way/745707421); 67.16° |
| `bridge-of-the-americas-east` | Bridge of the Americas, east approach: The approach to the Bridge of the Americas from Panama City: five spans of steel deck trusses on concrete piers and a short one of girders, over the hill and the streets of Balboa. Its four lanes and two footways are the bridge's own; it joins the bridge end to end. | `datum = "sea"`; 26 × 664 m, the road from 58 m down to 27 m; the bridge's decks, 60 km/h | 8.9453851, -79.5597424 (way/147612377); 67.16° |
| `bridge-of-the-americas-west` | Bridge of the Americas, west approach: The approach to the Bridge of the Americas from the west bank of the canal: four spans of steel deck trusses on concrete piers and a short one of girders, over the road along the bank. Its four lanes and two footways are the bridge's own; it joins the bridge end to end. | `datum = "sea"`; 26 × 441 m, the road from 58 m down to 36 m; the bridge's decks, 60 km/h | 8.9414604, -79.5691752 (way/863696429); 67.16° |
| `cn-tower` | CN Tower: Toronto's communications and observation tower, opened in 1976: a concrete shaft braced by three wings in a Y, the main pod with its observation decks some 350  | 51 × 52 m, 553 m | 43.6425658, -79.3871215 (way/32742038); 46.3° |
| `el-castillo-chichen-itza` | El Castillo, Chichen Itza: The step pyramid of Kukulcan at Chichen Itza, Mexico: terraces on a square base 55.5 m wide, a stair up the middle of each side to a platform with a temple on i | 71 × 72 m, 24 m | 20.6829897, -88.5686416 (relation/3370923); 24.07° |
| `lions-gate-bridge` | Lions Gate Bridge: Vancouver's green suspension bridge over the First Narrows of Burrard Inlet, from Stanley Park to the North Shore, opened in 1938: two steel towers 111 m high, the deck some 61 m above the water and two concrete lions at its south end. The road has three lanes, the middle one reversible, with a path for walking and cycling on each side. | `datum = "sea"`; 44 × 886 m, 111 m; decks `core.trunk-road 2+1 lanes` (the middle one reversible, lane signals), 2 × `core.shared-path`, 60 km/h | 49.3152249, -123.1387664 (way/497479013); 30.95° |
| `lions-gate-bridge-north-viaduct` | Lions Gate Bridge, north viaduct: The viaduct that brings the road down from the Lions Gate Bridge to the North Shore: 669 m of green plate girders in 25 spans on tall braced steel towers, over the railway and Welch Street, its deck renewed in steel in 1975. The bridge's three lanes, the middle one reversible, and its two paths carry on along it. Joins the bridge at the end of its north side span. | `datum = "sea"`; 27 × 670 m, the road from 58 m down to 20 m; the bridge's decks, 60 km/h | 49.321207, -123.1332635 (way/497479013); 30.95° |
| `mexico-city-metropolitan-cathedral` | Mexico City Metropolitan Cathedral: Mexico City's cathedral on the north side of the Zocalo, begun in 1570: a nave 128 m long between aisles of side chapels, a dome over the crossing 55 m up, and  | 80 × 137 m, 67 m | 19.4343825, -99.1331349 (way/862852010); 187.76° |
| `quebec-bridge` | Quebec Bridge: The riveted steel bridge over the Saint Lawrence between Quebec City and Levis, opened in 1917 after two collapses while it was built: 987 m long, its main span of 549 m still the longest cantilever span in the world, with a suspended span between two arms and steel peaks 104 m high over the piers. It carries a railway track, a road of three lanes, the middle one reversible, and a footway. | `datum = "sea"`; 60 × 987 m, 104 m; decks `core.trunk-road 1+2 lanes` (the middle one reversible, lane signals), `heavy` 1 track 1435 mm not electrified, `core.footpath`, 70 km/h by road, 97 km/h by rail | 46.745724, -71.2880008 (way/487189031); 337.66° |
| `quebec-bridge-1917` | Quebec Bridge (1917): The riveted steel bridge over the Saint Lawrence between Quebec City and Levis as it opened for the railway in December 1917, after two collapses while it was built: two tracks between its trusses and no road, the river seen through the floor. 987 m long, with the longest cantilever span in the world, 549 m. | `datum = "sea"`; 60 × 987 m, 104 m; decks 2 × `heavy` 1 track 1435 mm not electrified, 80 km/h | 46.745724, -71.2880008 (way/487189031); 337.66° |
| `quebec-bridge-1929` | Quebec Bridge (1929): The railway bridge over the Saint Lawrence between Quebec City and Levis with its first road: from September 1929 the cars, till then on the ferry, crossed it slowly on a narrow roadway of two lanes between the two tracks, for a toll. 987 m long, with the longest cantilever span in the world, 549 m. | `datum = "sea"`; 60 × 987 m, 104 m; decks `core.trunk-road 1+1 lanes`, 2 × `heavy` 1 track 1435 mm not electrified, `core.footpath`, 25 km/h by road, 80 km/h by rail | 46.745724, -71.2880008 (way/487189031); 337.66° |

Generated by `Tools/assets/landmarks_north_america.py`; docs/LANDMARKS_WORLD.md entries 111 (†), 116, 117 and 128 to 130. The CN Tower's `[broadcast]` is from ISED's broadcasting database (2 December 2026): eight digital TV stations (CICA-DT's 106.5 kW and grade B contour, 97 km) and nine FM stations (class C1, 36.2 kW, 86 km), the highest antenna 526 m above the ground; no mobile service is declared. El Castillo is 24 m to the top of its temple (Wikidata; OSM says 30 m). The Quebec Bridge is built whole, in three stages told apart by its floor: two tracks (December 1917), a narrow road between them (September 1929), one track and the wide road (May 1952). The Lions Gate Bridge is two pieces, the bridge and the steel viaduct on the North Shore, and the Bridge of the Americas three, its main span with one span either side and the approach on each bank; they meet to the centimetre, and their outer ends stand at the real abutments. The middle lanes of the Lions Gate (drawn northbound) and the Quebec Bridge (drawn southbound) are reversible, `reversible_by = "signals"`; they run the other way from 06:00 to 10:00, an estimate. OpenStreetMap maps no piers for the Quebec Bridge and the Bridge of the Americas: their main spans are centred on the water between the shores.

### `core.landmarks-caribbean`

Unique landmarks of the Caribbean, 16 assets (heading = where the model's front faces, clockwise from north).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `barbados-parliament-buildings` | Parliament Buildings, Bridgetown: The west building of the Parliament of Barbados, finished in 1872: coral stone walls with a rounded end, a pointed arcade on the court, and the clock tower, moved here from the east building in 1886. | 62 × 64 m with the railing across the court, 34 m to the flagpole's top (tower 29 m) | 13.0972098, -59.6141629 (way/385175773); 177.1° |
| `barbados-parliament-east-building` | Parliament Buildings, east building: The east building of the Parliament of Barbados in Bridgetown, finished in 1873, where both its chambers sit: coral stone walls with a rounded end, a pointed arcade on the court and a gabled hall between pinnacles. | 29 × 73 m, 15 m to the pinnacles' tops | 13.0973366, -59.6139647 (way/385175774); 157.9° |
| `brimstone-hill-barracks` | Barracks of Brimstone Hill: The ruins of a barracks of Brimstone Hill Fortress, the British hilltop fortress on Saint Kitts: broken walls of dark stone with round arches, open to the sky and the sea. | 29 × 14 m, 9 m, walls 5 m into the slope | 17.3479375, -62.8348929 (way/1377080660); 62.7° |
| `brimstone-hill-fortress` | Brimstone Hill Fortress: Fort George, the citadel of the British hilltop fortress on Saint Kitts: black volcanic stone with pale limestone corners, cannons, arcaded casemates round the parade; its west outwork and east wall | 118 × 69 m, 19 m to the flagpole's top (walls 10 m) | 17.3477498, -62.8360048 (relation/9330515); 172.6° |
| `brimstone-hill-lower-work` | Lower Work of Brimstone Hill: A long vaulted work of black volcanic stone on a ledge below the bastions of Brimstone Hill Fortress, the British hilltop fortress on Saint Kitts, facing the sea. | 49 × 10 m, 6 m, walls 7 m into the slope | 17.3459931, -62.8376124 (way/670829577); 287.8° |
| `brimstone-hill-pavilions` | Pavilions of Brimstone Hill: The three houses at the head of the road below the citadel of Brimstone Hill Fortress, the British hilltop fortress on Saint Kitts, for its visitors: stone walls, white verandas and grey hipped roofs. | 44 × 33 m, 7.5 m, walls 6 m into the slope | 17.3471008, -62.8359157 (way/670829573); 173.3° |
| `brimstone-hill-prince-of-wales-bastion` | Prince of Wales Bastion: A bastion of Brimstone Hill Fortress, the British hilltop fortress on Saint Kitts: a gun platform round a lawn on high walls of black volcanic stone, its cannons pointing out to sea, with two small stone houses at the back. The first part to be restored, reopened in 1973. | 29 × 62 m, 14 m to the flagpole's top (platform 5 m), walls 14 m into the slope | 17.3468592, -62.837031 (way/670829576); 240.9° |
| `brimstone-hill-west-walls` | West Walls of Brimstone Hill: The walls across the road that climbs to Brimstone Hill Fortress, the British hilltop fortress on Saint Kitts: black volcanic stone with loopholes, stepping down the slope beside the hairpin bends. | 44 × 103 m, walls 3.6 m high, from 13 m over to 11 m under its middle | 17.3473746, -62.838403 (way/683564480); 270° |
| `castillo-san-felipe-del-morro` | Castillo San Felipe del Morro: The fortress at the north-west tip of Old San Juan, Puerto Rico, begun in 1539: stone walls and bastions some 200 m across, sentry boxes on their corners, and a | 177 × 201 m, 26 m | 18.4707731, -66.1241645 (way/561634537); 103.2° |
| `citadelle-laferriere` | Citadelle Laferrière: The mountaintop fortress above Milot in northern Haiti, completed in 1820: massive stone walls some 190 m long, pierced by rows of gun ports, their prow towards | 102 × 193 m, 30 m | 19.5736988, -72.2431995 (way/220820148); 28.09° |
| `gran-teatro-de-la-habana` | Gran Teatro de La Habana: Havana's great theatre on the Paseo del Prado, opened in 1915: a neo-baroque front over an arcade, and three white corner towers, each with a winged bronze figure | 67 × 80 m, 39 m | 23.1368924, -82.3595827 (relation/19355360); 81° |
| `havana-cathedral` | Havana Cathedral: The cathedral of San Cristobal on the Plaza de la Catedral in Havana, completed in 1777: its front between two unequal bell towers, and a dome over the crossing | 33 × 53 m, 31 m | 23.141354, -82.3518496 (way/23870813); 156.4° |
| `morro-castle-havana` | Morro Castle: The fortress on the rock at the mouth of Havana's harbour, its red-roofed barracks and the round lighthouse of 1845 on its seaward bastion | 171 × 158 m, 40 m | 23.1505474, -82.3564113 (way/23918434); 202° |
| `queen-emma-bridge` | Queen Emma Bridge: Willemstad's pontoon bridge over St. Anna Bay, Curaçao, opened in 1888: a timber walk 153 m long on sixteen pontoons, lit along both sides, that swings aside to | `datum = "sea"`; 11 × 153 m, 5 m; decks `core.shared-path` | 12.106104, -68.9353841 (way/894738774); 132.13° |
| `red-house-port-of-spain` | The Red House: The seat of the Parliament of Trinidad and Tobago, rebuilt in 1907: rust red walls, arcaded galleries between slate-roofed pavilions, a square rotunda under a copper dome | 143 × 46 m, 34 m | 10.6531639, -61.511711 (way/138155533); 89.5° |
| `santo-domingo-cathedral` | Cathedral of Santo Domingo: The Catedral Primada de America, begun in 1514: golden coral stone, a battlemented front with twin round doorways, the stump of an unfinished tower | 42 × 75 m, 16 m | 18.4729942, -69.883975 (way/41565898); 259° |

Generated by `Tools/assets/landmarks_caribbean.py`; docs/LANDMARKS_WORLD.md entries 132, 270, 271, 273 to 275 and 277 to 280. The heights of Santo Domingo's cathedral (16 m) and the Red House (34 m) are Wikidata's, those of Havana's Morro Castle (walls 15 m, lighthouse 25 m on them) OSM's; neither gives one for the other seven, whose heights are estimates. Of Brimstone Hill only the citadel is built, with the outwork and the wall beside it: the park's other works stand lower on the hillside. The Queen Emma Bridge's walk is a shared path (OSM: highway=pedestrian, bicycle=yes, segregated=no); its 12 m fixed span at the north-west end is left for #925, and its swing is not modelled.

### `core.landmarks-br`

Unique landmarks of Brazil, 15 assets (heading = where the model's front faces, clockwise from north): Cristo Redentor, the Rio-Niterói Bridge in ten pieces joined end to end along the middle line between its two OSM carriageways, the Hercílio Luz Bridge, the Maracanã and the Teatro Amazonas (docs/LANDMARKS_WORLD.md entries 133 to 135, 140 and 141). Geometry (positions, outlines, lengths), lanes and limits are OpenStreetMap's, heights Wikidata's: the Rio-Niterói Bridge is the 10.5 km OSM tags as bridge (Wikidata's 13.3 km includes the ramps), the Hercílio Luz Bridge 816 m along its road (Wikidata 821 m). The Rio-Niterói Bridge's clearances (63 m under the main span, 60 m under the side spans, 19 m over the Niterói channel) are the OSM seamarks', and its piers stand where OSM maps them, every 80 m over the bay, each a pair of shafts as wide as the box girders they carry (Informes de la Construcción 304); the viaduct on the shore at Rio stands on pairs of columns every 32 m, the port's avenue between them. Its links (the interchange ramps at both ends) are not built: they are left for #925, which snaps ordinary viaducts to the deck ends. The Hercílio Luz Bridge's two walkways are shared paths (`core.shared-path`), as OSM designates both for walking and cycling. The decks' levels away from those clearances, the statue's arm span and the Hercílio Luz Bridge's towers' places are estimates, listed in the script's docstring. Cristo Redentor is † (rights): a stylised mass, held out of release builds until the rights check (#917). The Maracanã is OSM's bowl (319 × 284 m, stands 32 m), its roof of 2013 a plain ring; its outer ramps and the bridges to the stations are not built. No source gives the Teatro Amazonas a height: its 36 m and every level below them are estimates on the OSM outline.

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `cristo-redentor` | Christ the Redeemer: The statue of Christ with open arms on the summit of Corcovado, 710 m above Rio de Janeiro, completed in 1931: reinforced concrete clad in soapstone, … | [attraction]; 28 × 20 m, 38.1 m | -22.9519173, -43.2104585 (node/4919986733); 81.0° |
| `maracana-stadium` | Maracanã Stadium: Rio de Janeiro's great football stadium, opened in 1950: an oval concrete bowl on a ring of ribs, 78 838 seats, and since 2013 a light white ring roof over all of them, open above the pitch | [attraction] (venue, 78 838); 15 lamps; 319 × 284 m, 32 m | -22.9121558, -43.2301777 (relation/4587734); 300.9° |
| `maracana-stadium-1950` | Maracanã Stadium (1950): Rio de Janeiro's great football stadium as it opened in June 1950 for that year's World Cup: an oval concrete bowl 319 by 284 m on a ring of ribs, two rings of bare concrete stands, the high one hanging over the low one, and a flat concrete roof that reaches out nearly 30 m over the high ring alone. | [attraction] (venue, 155 000); 320 × 285 m, 30 m | -22.9121558, -43.2301777 (relation/4587734); 300.9° |
| `ponte-hercilio-luz` | Hercílio Luz Bridge: The suspension bridge between the mainland and the island of Santa Catarina at Florianópolis, opened in 1926 and the longest in Brazil: 816 m, a main … | `datum = "sea"`; `[deck-road]` core.rural-road, 1 + 1 lanes, 40 km/h; `[deck-path-north]` core.shared-path; `[deck-path-south]` core.shared-path; `[clearance]`; 4 beacon lights; 31 × 822 m, 75 m | -27.5939069, -48.5658546 (way/376367899); 77.95° |
| `ponte-rio-niteroi` | Rio-Niterói Bridge, navigation spans: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (chainage 66 … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 30 × 719 m, 83.7 m | -22.8711847, -43.1547799 (way/37312440); 95.66° |
| `ponte-rio-niteroi-niteroi-1` | Rio-Niterói Bridge, Niterói approach: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (chainage 73 … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 29 × 1724 m, 78 m | -22.8722385, -43.143103 (way/37312440); 95.59° |
| `ponte-rio-niteroi-niteroi-2` | Rio-Niterói Bridge, Niterói channel 1: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (after a sh … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 33 × 1070 m, 25.8 m | -22.87362, -43.1278982 (way/44688865); 96.2° |
| `ponte-rio-niteroi-niteroi-3` | Rio-Niterói Bridge, Niterói channel 2: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (after a sh … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 38 × 354 m, 19.3 m | -22.8746485, -43.1212123 (way/44688876); 110.54° |
| `ponte-rio-niteroi-rio-1` | Rio-Niterói Bridge, Rio approach 1: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (chainage 0 to … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 29 × 1594 m, 37.1 m | -22.878496, -43.2108667 (way/1064954353); 40.73° |
| `ponte-rio-niteroi-rio-2` | Rio-Niterói Bridge, Rio approach 2: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (chainage 1590 … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 34 × 443 m, 37.1 m | -22.8715998, -43.20438 (way/5082900); 42.61° |
| `ponte-rio-niteroi-rio-3` | Rio-Niterói Bridge, Rio approach 3: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (chainage 2025 … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 43 × 412 m, 37.1 m | -22.869215, -43.20132 (way/5082900); 58.71° |
| `ponte-rio-niteroi-rio-4` | Rio-Niterói Bridge, Rio approach 4: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (chainage 2423 … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 50 × 492 m, 37.1 m | -22.8678654, -43.1973613 (way/5082900); 79.74° |
| `ponte-rio-niteroi-rio-5` | Rio-Niterói Bridge, Rio approach 5: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (chainage 2902 … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 30 × 1928 m, 37.1 m | -22.868394, -43.1857611 (way/5082900); 95.48° |
| `ponte-rio-niteroi-rio-6` | Rio-Niterói Bridge, Rio approach 6: A stretch of the Rio-Niterói Bridge (Ponte Presidente Costa e Silva, 1974) over Guanabara Bay, 10.5 km of bridge in all (chainage 4816 … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 4 lanes, 80 km/h; `[clearance]`; 29 × 1898 m, 77.9 m | -22.8700555, -43.1673015 (way/5082900); 95.55° |
| `teatro-amazonas` | Amazon Theatre: The opera house of Manaus, opened in 1896 with the wealth of the rubber boom: pink walls and white columns on a high terrace, and a dome of glazed tiles in green, yellow and blue | [attraction]; 31 × 72 m, 36 m | -3.1302692, -60.0233934 (way/794449274); 93.0° |

### `core.landmarks-south-america`

Unique landmarks of South America beyond Brazil, 5 assets (heading = where the model's front faces, clockwise from north): the Obelisk of Buenos Aires (real name Obelisco de Buenos Aires), the Colón Theatre (Teatro Colón), Las Lajas Sanctuary (Santuario de Las Lajas), the Basilica of the National Vow in Quito (Basílica del Voto Nacional) and Lima Cathedral (Catedral de Lima) (docs/LANDMARKS_WORLD.md entries 143, 145, 149, 151 and 152). The Obelisk's height is Wikidata's (OSM agrees) and its base the OSM outline. No source gives Las Lajas a size beyond its OSM outline, so its heights (the spire 100 m above the river, the church floor 45 m) are estimates, measured from the river at the origin. The Colón Theatre's heights are OSM's (18.5 m, the gabled part 37 m). The Quito basilica's towers are Wikidata's 83 m, with OSM's proportions (it has them 115 m and the crossing tower 74 m) kept at that scale. Lima Cathedral's towers are 45 m, from a published seismic study of them (Rossi and others, 2020), not OSM's 25 and 27 m. The Obelisk is † (rights): a stylised mass, held out of release builds until the rights check (#917).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `basilica-del-voto-nacional` | Basilica of the National Vow: The great neo-Gothic basilica above the old town of Quito, finished, as far as it is, in 1988: twin towers with clocks and spires over the front, a rose window, flying buttresses and a third spire over the crossing | [attraction]; 37 × 138 m, 83 m | -0.2146966, -78.5072968 (way/107938444); 218.0° |
| `lima-cathedral` | Lima Cathedral: The cathedral on the Plaza Mayor of Lima: a carved stone portal over broad steps, two bell towers of the 1790s under slate spires, low domes over its naves and the Sagrario church at its side | [attraction]; 78 × 108 m, 45 m | -12.0467292, -77.0296397 (relation/8531715); 303.5° |
| `obelisco-de-buenos-aires` | Obelisk of Buenos Aires: The white obelisk on the Plaza de la República, where the Avenida 9 de Julio meets Corrientes, raised in 1936 for the fourth centenary of the cit … | 8 × 8 m, 67.5 m | -34.6037093, -58.3816296 (way/1332861812); 0.0° |
| `santuario-de-las-lajas` | Las Lajas Sanctuary: The Gothic Revival basilica of Our Lady of Las Lajas near Ipiales, built from 1916 to 1949 on a stone arch bridge across the gorge of the Guáitara, w … | [attraction]; 34 × 75 m, 100 m | 0.8054524, -77.5861914 (way/531600820); 220.3° |
| `teatro-colon` | Colón Theatre: The opera house of Buenos Aires, opened in 1908: an Italianate block 115 m long with a porch and a columned front on the Calle Libertad and the gabled roof of the hall and the stage over it | [attraction]; 59 × 115 m, 37 m | -34.6010873, -58.3831826 (way/23633911); 267.2° |

### `core.landmarks-jp`

Unique landmarks of Japan, 24 assets (docs/LANDMARKS_WORLD.md entries 154, 155 and 157 to 161; heading = where the model's front faces, clockwise from north; a bridge's runs from its start to its end). Generated by `Tools/assets/landmarks_jp.py`; † marks a design whose rights may still run (docs/LANDMARKS_WORLD.md, "Rights"). Heights from Wikidata (Himeji Castle's and Tokyo Station's from OSM, Wikidata having none; the towers of the Hitsuishijima and Iwakurojima bridges from ja.wikipedia), geometry from OpenStreetMap; names are the usual English ones (the Japanese come as translations, #821). Himeji Castle is seven pieces, each on a level pad of its own height, so that the baileys step down the hill. The Akashi Kaikyō Bridge is three pieces that join end to end, the Great Seto Bridge nine, from the Shimotsui-Seto Bridge in the north to the Minami Bisan-Seto Bridge in the south, with the viaducts on the islands between them; the approaches at the coasts are not built (ordinary viaducts snapped to their ends, #925). The Great Seto Bridge's heights are above the sea: placed by hand on an island its piers go into the ground.

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `akashi-kaikyo-bridge` | Akashi Kaikyō Bridge, main span: the 1 990 m main span (OSM) between the two 282.8 m towers | `datum = "sea"`; 64 × 2015 m, 282.8 m; road (`core.motorway`, 3 + 3 lanes) | 34.6167187, 135.0209486 (way/400448368); 35.27° |
| `akashi-kaikyo-bridge-awaji` | Akashi Kaikyō Bridge, Awaji side span: the Awaji anchorage (OSM) and the 943 m side span to the south tower | `datum = "sea"`; 64 × 951 m, 277.54 m; road (`core.motorway`, 3 + 3 lanes) | 34.6058353, 135.0115983 (way/400448368); 35.27° |
| `akashi-kaikyo-bridge-kobe` | Akashi Kaikyō Bridge, Kobe side span: the 943 m side span from the north tower and the Kobe anchorage (the Awaji one's mirror) | `datum = "sea"`; 64 × 989 m, 277.54 m; road (`core.motorway`, 3 + 3 lanes) | 34.6277423, 135.0304192 (way/400448368); 35.27° |
| `great-seto-bridge-hitsuishijima` | Great Seto Bridge, Hitsuishijima Bridge: a cable-stayed bridge with a main span of 420 m between towers 148 and 152 m high, the first of a pair of twins, from Hitsuishijima to Iwakurojima. | `datum = "sea"`; 44.04 × 781.99 m, 152 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.4094808, 133.8071637 (relation/11161386); 167.93° |
| `great-seto-bridge-hitsuishijima-viaduct` | Great Seto Bridge, Hitsuishijima Viaduct: the concrete viaduct that curves across the island of Hitsuishijima. | `datum = "sea"`; 132.44 × 1304.46 m, 60.93 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.41864, 133.8047411 (relation/11161385); 172° |
| `great-seto-bridge-iwakurojima` | Great Seto Bridge, Iwakurojima Bridge: a cable-stayed bridge with a main span of 420 m between towers 157 and 161 m high, the second of a pair of twins, from Iwakurojima to Wasajima. | `datum = "sea"`; 44.13 × 815.03 m, 161 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.4016132, 133.8091918 (relation/11161388); 168.07° |
| `great-seto-bridge-iwakurojima-viaduct` | Great Seto Bridge, Iwakurojima Viaduct: the short viaduct on the island of Iwakurojima, between the two cable-stayed bridges. | `datum = "sea"`; 28.81 × 97.49 m, 65.89 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.4056205, 133.8081652 (relation/11161387); 167.84° |
| `great-seto-bridge-kita-bisan-seto` | Great Seto Bridge, Kita Bisan-Seto Bridge: the northern of two suspension bridges in line over the Bisan strait, a main span of 990 m between towers 176 and 184 m high, from Yoshima to the anchorage in the sea that the two share. | `datum = "sea"`; 50.19 × 1613.83 m, 184 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.3786664, 133.8205014 (relation/11161392); 164.57° |
| `great-seto-bridge-minami-bisan-seto` | Great Seto Bridge, Minami Bisan-Seto Bridge: the southern of two suspension bridges in line over the Bisan strait, a main span of 1 100 m between towers 194 and 186 m high, the road 90 m above the sea at its middle, from the anchorage the two share to Shikoku. | `datum = "sea"`; 50.15 × 1722.26 m, 194 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.3642236, 133.8253157 (relation/11161393); 164.67° |
| `great-seto-bridge-shimotsui-seto` | Great Seto Bridge, Shimotsui-Seto Bridge: a suspension bridge with a main span of 940 m between two towers 149 m high, from Honshu to the island of Hitsuishijima. | `datum = "sea"`; 50.0 × 1476.47 m, 149 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.4309515, 133.8059838 (relation/11161384); 192.05° |
| `great-seto-bridge-yoshima` | Great Seto Bridge, Yoshima Bridge: a continuous truss of five spans, the longest about 240 m, curving from Wasajima to the island of Yoshima. | `datum = "sea"`; 99.04 × 841.77 m, 82.66 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.3946715, 133.8121068 (relation/11161390); 149.96° |
| `great-seto-bridge-yoshima-viaduct` | Great Seto Bridge, Yoshima Viaduct: the concrete viaduct that curves across the island of Yoshima. | `datum = "sea"`; 79.98 × 738.56 m, 90 m; road (`core.motorway`, 2 + 2 lanes); under it rail (heavy, 2 tracks, 1067 mm, overhead 1.5kV DC) | 34.3887027, 133.8166339 (relation/11161391); 153.86° |
| `himeji-castle` | Himeji Castle, the keeps (1609): the main keep, six floors under five tiers of roofs on a battered stone base, and three small keeps joined to it by ranges round a court; the south-eastern range and the Bizen gate; the ticket | 70.11 × 46.12 m, 46.4 m | 34.8393955, 134.6940037 (way/23707900); 185.4° |
| `himeji-castle-bizen-maru` | The Bizen-maru, the terrace before the keeps behind its high stone wall, and the Drum Turret below it | 67.87 × 58.73 m, 15.5 m | 34.8389174, 134.6940043 (way/363164099); 185.4° |
| `himeji-castle-chi-turret` | The Nu gate and the row of turrets south of it, the Chi and the Ri | 22.99 × 46.56 m, 13.95 m | 34.8386323, 134.6934759 (way/236855797); 156.0° |
| `himeji-castle-hishi-gate` | The Hishi gate, the castle's largest, and the white wall east of it | 65.61 × 10.2 m, 12.45 m | 34.8386344, 134.6927047 (way/236787752); 188.3° |
| `himeji-castle-ni-gate` | The Ha and Ni gates and the Ro turret, with the white walls between | 43.1 × 50.01 m, 10 m | 34.8397522, 134.6930815 (way/279502237); 15.0° |
| `himeji-castle-north-turrets` | The northern line: the I turret, the Ro and Shio ranges, the range that bends to the east | 77.14 × 23.12 m, 14.85 m | 34.8397228, 134.6940605 (way/23707905); 185.4° |
| `himeji-castle-west-bailey` | The west bailey (about 1618): a lawn behind high stone walls, the Range of a Hundred Ken along its edge, the Kesho, Wa and Ka turrets; seen on the keep's ticket | 131.1 × 175.7 m, 26.25 m | 34.838811, 134.6916138 (way/282198602); 193.0° |
| `to-ji-pagoda` | To-ji Pagoda: The five-storey pagoda of To-ji in Kyoto, rebuilt in 1644 and at 55 m the tallest timber tower in Japan: five tiled roofs, each a little smaller than the one below, on dark brackets, under a bronze finial of nine rings. The precinct is open to visitors. | 20.4 × 20.7 m, 55 m | 34.9798712, 135.7487228 (way/187657226); 180° |
| `todai-ji-great-buddha-hall` | Todai-ji, the Great Buddha Hall: The Great Buddha Hall (Daibutsuden) of Todai-ji in Nara, founded in 752 and rebuilt in 1709, one of the largest timber buildings in the world: 57 m wide, 50 m deep and 48.7 m high, under two sweeping tiled roofs with gilded ridge ends and a curved gable over its doors. It houses the bronze Great Buddha. Open to visitors. | 73.7 × 69.32 m, 48.74 m | 34.6889764, 135.8398732 (way/43558119); 179.8° |
| `tokyo-station-marunouchi` | Tokyo Station, Marunouchi Building: The Marunouchi side of Tokyo Station, designed by Tatsuno Kingo and opened in 1914: more than 300 m of red brick banded in white stone under slate roofs, with a domed octagonal hall at each end, 36 m high, and the carriage entrance in the middle. Its blueprints are three dated states: 1914, 1947 and, restored, October 2012; the first and the last share this model. Entrance halls, a hotel and a gallery; the platforms behind it are not part of it. | 316.74 × 60.24 m, 36 m | 35.6811898, 139.7660872 (relation/4856156); 287.1° |
| `tokyo-station-marunouchi-1947` | The same building as repaired after the air raid of May 1945: two storeys, plain eight-sided roofs in the domes' place; it stood so until 2007 | 316.74 × 60.24 m, 26.6 m | 35.6811898, 139.7660872 (relation/4856156); 287.1° |
| `tokyo-tower` | Tokyo Tower (†): Tokyo's lattice tower in Shiba Park, 1958, four legs 82 m apart rising in orange and white bands, the main deck at 120 m and the top deck at 250 m; FM radio (TOKYO FM and InterFM897; the standby for Tokyo's television, on Tokyo Skytree since 2013); Foot Town between its legs | 91 × 91 m, 332.6 m; `[broadcast]` 2 FM stations, ERP 125 kW (TOKYO FM, MIC licence), range 70 km (estimated) | 35.658594, 139.7454607 (relation/4247312); 33.7° |

### `core.landmarks-east-asia`

Unique landmarks of China, Hong Kong and South Korea, 19 assets (heading = where the model's front faces, clockwise from north; a bridge's runs from its start to its end). Generated by `Tools/assets/landmarks_east_asia.py`; † marks a design whose rights may still run (docs/LANDMARKS_WORLD.md, "Rights"). Heights from Wikidata, geometry from OpenStreetMap; names are the usual English ones (the Chinese and Korean come as translations, #821). The Nanjing Yangtze River Bridge is six pieces: the double-deck stretch, where the road rides on the railway, three of the railway's approaches and two of the road's, whole, to where they reach the banks; the ramp at Huilongqiao is not built. The blueprint `tsing-ma-bridge` is the Lantau Link: the Tsing Ma Bridge, one piece from abutment to abutment, the Ma Wan Viaduct and the Kap Shui Mun Bridge, their decks joined; the Tsing Yi interchange's slip roads, which fork from the upper deck, are not built. Sungnyemun has four dated states: with the city walls (1398), without them (1907), burnt (February 2008) and restored with short walls (May 2013). The Hall of Prayer stands on its three-tier terrace, without the rest of the Temple of Heaven; Tiananmen carries no portrait or slogans.

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `hall-of-prayer-for-good-harvests` | Hall of Prayer for Good Harvests, Temple of Heaven, Beijing (1420, rebuilt after 1889): a round hall with three roofs of blue tiles and a gilded ball, on a white marble terrace of three tiers with eight flights of steps | 97.8 × 97.8 m (the terrace 91 m across), 38 m; `[attraction]` (OSM's summer hours; the ticket and visitors estimated) | 39.8822511, 116.4066238 (way/43921139); 177.8° |
| `kap-shui-mun-bridge` | Kap Shui Mun Bridge, Hong Kong (1997), part of the Lantau Link: cable-stayed, a main span of 430 m between concrete H-shaped towers 150 m high, 176 stays; a motorway over a deck with open sides | `datum = "sea"`; 62 × 822 m, 150 m; the decks of `tsing-ma-bridge`; `[clearance]` | 22.3440108, 114.055258 (way/635348629); 54.84° |
| `ma-wan-viaduct` | Ma Wan Viaduct, Hong Kong (1997), part of the Lantau Link: six spans on piers of two columns, in a curve | `datum = "sea"`; 55 × 502 m, 64.5 m with its lamps; the decks of `tsing-ma-bridge`; `[clearance]` | 22.3471669, 114.0606405 (way/636356919); 64.89° |
| `n-seoul-tower` | N Seoul Tower (†): Seoul's tower on the summit of Namsan, 1980, a slender shaft, the observatory's drums 88 to 112 m up, a mast; the plaza building at its foot; KBS and SBS television, two FM stations | 72 × 76 m, 236.83 m; `[broadcast]` 3 TV channels (50 km), 2 FM stations (40 km), ranges estimated | 37.5512605, 126.98822 (relation/16474080); 0.0° |
| `nanjing-yangtze-river-bridge` | Nanjing Yangtze River Bridge, double deck (1968): ten steel truss spans over the Yangtze, one of 128 m and nine of 160 m, and two-level viaducts at the ends, the road on top, the railway inside; on each bank a pair of great bridgehead towers under red flags and a pair of small ones | `datum = "sea"`; 47 × 1958 m, 77 m; road (`core.expressway`, 2 + 2 lanes); rail (heavy, 2 tracks, 1435 mm, overhead 25kV 50Hz); 2 × path (`core.footpath`) | 32.1157463, 118.7382223 (way/756599299); 120.78° |
| `nanjing-yangtze-river-bridge-rail-north-1` | Nanjing Yangtze River Bridge: the railway's northern approach, far half, from its embankment: girders of 32 m on frames of two columns | `datum = "sea"`; 77 × 1 699 m, 1 705 m along the line; rail (heavy, 2 tracks, 1435 mm, overhead 25kV 50Hz, 140 km/h) | 32.1320695, 118.706092 (way/385362711); 123.78° |
| `nanjing-yangtze-river-bridge-rail-north-2` | Nanjing Yangtze River Bridge: the railway's northern approach, near half, to the double deck | `datum = "sea"`; 12 × 1 706 m; rail (heavy, 2 tracks, 1435 mm, overhead 25kV 50Hz, 140 km/h) | 32.1241635, 118.7215376 (way/385362711); 120.74° |
| `nanjing-yangtze-river-bridge-rail-south` | Nanjing Yangtze River Bridge: the railway's southern approach, from the double deck to its embankment | `datum = "sea"`; 14 × 1 441 m; rail (heavy, 2 tracks, 1435 mm, overhead 25kV 50Hz, 140 km/h) | 32.1079452, 118.7537061 (way/385361532); 120.75° |
| `nanjing-yangtze-river-bridge-road-north` | Nanjing Yangtze River Bridge: the road's northern approach: out from over the railway in a curve, then down to the bank on double-curved arches with open spandrels | `datum = "sea"`; 1 110 m along the line; road (`core.expressway`, 2 + 2 lanes); 2 × path (`core.footpath`) | 32.12484, 118.7272484 (way/153998211); 161.04° |
| `nanjing-yangtze-river-bridge-road-south` | Nanjing Yangtze River Bridge: the road's southern approach, as the northern | `datum = "sea"`; 1 611 m along the line; road (`core.expressway`, 2 + 2 lanes); 2 × path (`core.footpath`) | 32.1044038, 118.7493179 (way/313911855); 169.27° |
| `oriental-pearl-tower` | Oriental Pearl Tower (†): Shanghai's television tower, three columns and three inclined legs, a lower sphere 49 m across, six small spheres, a middle sphere 40 m across at 275 m and a top sphere on the mast; TV and radio | 104 × 90 m, 468 m; `[broadcast]` TV and radio, 70 km (estimated) | 31.2420026, 121.4953229 (way/40778038); 22.0° |
| `sungnyemun` | Sungnyemun (Namdaemun), Seoul (1390s, restored 2013): a granite base with an arched passage, a timber pavilion of two storeys, five bays by two, under two hipped roofs of grey tiles | 34 × 21.2 m, 20.3 m (a survey's figure: no Wikidata or OSM height); `[attraction]` free (estimated terms) | 37.5599887, 126.9753596 (relation/10647050); 222.4° |
| `sungnyemun-2008` | Sungnyemun as the arson of 10 February 2008 left it: the stone base, a scorched lower storey, the upper one fallen in, a works fence and a cover on scaffolds | 34 × 21.2 m, 19.2 m (estimated) | 37.5599887, 126.9753596 (relation/10647050); 222.4° |
| `sungnyemun-wall-east` | The city wall east of Sungnyemun, rebuilt 2013: granite blocks, a parapet with loopholes | 8.3 × 56.2 m, 8 m | 37.559631, 126.9754704 (way/1279010589); 182.7° |
| `sungnyemun-wall-east-1398` | The city wall east of Sungnyemun before 1907 (its 70 m estimated) | 8.3 × 70 m, 8 m | 37.5595689, 126.9754667 (way/1279010589); 182.7° |
| `sungnyemun-wall-west` | The city wall west of Sungnyemun, rebuilt 2013 | 8.3 × 27 m, 8 m | 37.5600555, 126.9750638 (way/1279010589); 259.2° |
| `sungnyemun-wall-west-1398` | The city wall west of Sungnyemun before 1907 (its 70 m estimated) | 8.3 × 70 m, 8 m | 37.5600193, 126.9748241 (way/1279010589); 259.2° |
| `tiananmen` | Tiananmen, Beijing: the red gate platform with five arched passages, a gatehouse of nine bays by five under two tiers of yellow-tiled roofs; no portrait, slogans or emblem | 117.7 × 38.8 m, 32 m; `[attraction]` (estimated terms) | 39.9073384, 116.3912652 (relation/8847697); 178.5° |
| `tsing-ma-bridge` | Tsing Ma Bridge, Hong Kong (1997): two concrete towers 206 m high, the main span of 1 378 m (OSM) and the Ma Wan side span hung from the cables, the Tsing Yi spans on piers; a motorway over a covered deck with the airport railway and two sheltered roads | `datum = "sea"`; 66 × 2 179 m, 206 m; road (`core.motorway`, 3 + 3 lanes, 80 km/h); rail (metro, 2 tracks, 1432 mm, overhead 1.5kV DC, 135 km/h); 2 × road (`core.rural-road`, 1 lane each, 50 km/h; the eastbound one reversible); `[clearance]` | 22.3508334, 114.0730109 (way/635348630); 73.3° |

### `core.landmarks-central-asia`

Unique landmarks of Central Asia (Uzbekistan, Kazakhstan, Kyrgyzstan and Afghanistan so far), 12 assets (heading = where the model's front faces, clockwise from north). The Po-i-Kalyan and the Registan are one landmark each in three pieces, and the Registan has an earlier stage, without the blue dome finished in 1975 (`registan-1660`). Geometry from OpenStreetMap outlines and building parts, heights from Wikidata where it has one (the Minaret of Jam, the Gur-e-Amir, the Ark of Bukhara, the Burana Tower), else OSM's; all stylised, drawn in real axes and mirrored for the game's X.

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `kalyan-minaret` | Kalyan Minaret: Bukhara's great minaret (1127), a round brick tower 9 m across at the foot, tapering and banded, under an arcaded lantern (OSM's seven parts, stylised) | 9 × 9 m, 46.5 m (OSM; Wikidata has none); `[attraction]`, outdoor | 39.7756836, 64.4150096 (node/3628025870); 0.0° |
| `kalyan-mosque` | Kalyan Mosque (1515), a piece of the Po-i-Kalyan: galleries under small brick domes round a courtyard with four iwans, the blue dome over the sanctuary | 84 × 131 m, 39 m; `[attraction]`, outdoor | 39.7758966, 64.4141507 (relation/5335620); 83.4° |
| `mir-i-arab-madrasa` | Mir-i-Arab Madrasa (about 1535), a piece of the Po-i-Kalyan: two storeys of loggias, a tall portal, two blue domes, and the paving between it and the mosque | 53 × 110 m, 25 m; closed to visitors | 39.7760135, 64.4155564 (relation/2002353); 263.4° |
| `registan` | Ulugh Beg Madrasa (1417), the main piece of the Registan, Samarkand: portal, four minarets, courtyard, and the paving of the square | 82 × 150 m, 33 m; `[attraction]`, outdoor | 39.654794, 66.9752292 (relation/2437665); 79.0° |
| `registan-sher-dor` | Sher-Dor Madrasa (1636), a piece of the Registan: the tigers and suns over its portal, two ribbed domes, two minarets | 61 × 72 m, 32 m; `[attraction]`, outdoor | 39.6549195, 66.9765167 (relation/2437666); 259.0° |
| `registan-tilla-kari` | Tilla Kari Madrasa (1660), a piece of the Registan: two storeys of arches on the square, and its mosque with the blue dome of 1975 | 80 × 74 m, 33 m; `[attraction]`, outdoor | 39.6555476, 66.9755274 (relation/2437664); 169.0° |
| `registan-tilla-kari-1660` | Tilla Kari Madrasa before 1975: the drum of its mosque without the dome (the blueprint `registan-1660`) | 80 × 74 m, 30 m; `[attraction]`, outdoor | 39.6555476, 66.9755274 (relation/2437664); 169.0° |
| `khoja-ahmed-yasawi-mausoleum` | Mausoleum of Khoja Ahmed Yasawi, Turkistan (late 14th century): a brick body 19 m high under two blue domes (31 and 26 m), behind a portal 39 m high with round corner towers | 49 × 67 m, 39 m (OSM, the portal; Wikidata has none); `[attraction]` 8–19 h | 43.2977123, 68.2709422 (way/117854803); 125.0° (out through the portal) |
| `minaret-of-jam` | Minaret of Jam (1194): a brick shaft 10.8 m across at the foot, tapering in stages divided by balconies, a band of blue tiles (stages estimated) | 10.6 × 10.6 m, 65 m (Wikidata and OSM); `[attraction]`, outdoor | 34.3964794, 64.5157246 (way/533125855); 0.0° |
| `ark-of-bukhara` | Ark of Bukhara: the citadel's battered walls with rounded buttresses and battlements, the western gate between two towers with its ramp, the houses and the Friday mosque on the mound | 256 × 288 m, 20 m (Wikidata and OSM; the walls 17 m); `[attraction]`, outdoor | 39.7778911, 64.4109515 (way/904471943); 256.1° (out through the gate) |
| `burana-tower` | Burana Tower, near Tokmok (11th century): the brick stump of a minaret with patterned bands on an octagonal foot, the steel stair to its door | 13.7 × 13.7 m, 25 m (Wikidata and OSM; 45 m once); `[attraction]` 8.5–20 h, weekdays (OSM) | 42.746425, 75.2500792 (way/163524875); 180.0° (the door's side) |
| `gur-e-amir` | Gur-e-Amir, Samarkand (1403–1404): the ribbed azure dome of Timur's mausoleum (64 ribs) on its lettered drum, two minarets, the courtyard and its blue portal | 47 × 69 m, 30 m (Wikidata; OSM 31 m); `[attraction]` | 39.6486352, 66.9691482 (relation/17849587); 343.4° (out through the portal) |

### `core.landmarks-in`

Unique landmarks of India, 12 assets (heading = where the model's front faces, clockwise from north). Generated by `Tools/assets/landmarks_in.py`; geometry (outlines, lengths, places, headings) from OpenStreetMap, heights from Wikidata (OSM's where Wikidata has none). The Howrah Bridge's approaches are not built: they are to be snapped to its deck ends in the game (#925); the Chenab Bridge is whole, 1 315 m in three pieces that join end to end. The Taj Mahal is a site of five pieces, the mausoleum its main one (#1682). The Chenab Bridge is † (no designer recorded, 2025): stylised from published overall dimensions, held out of release builds by #917.

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `taj-mahal` | Taj Mahal, Agra (1653): the marble mausoleum, its double dome, four chhatris and four minarets on the plinth | 105 × 105 m, 73 m (Wikidata; OSM's parts reach 68 m); no deck; `[attraction]`, its ticket is for the whole site | 27.175009, 78.0420899 (way/375257537); 180.0° |
| `taj-mahal-garden` | Gardens of the Taj Mahal: the terrace by the river, the four quarters with their long pools and the raised marble tank, the red sandstone wall with its six towers and two side pavilions | 311 × 426 m (OSM), 26.2 m (estimate); no deck; `[attraction]`, outdoor | 27.173631, 78.0420899 (way/27044943); 180.0° |
| `taj-mahal-great-gate` | Great Gate of the Taj Mahal, the Darwaza-i Rauza: a great arch on each front under eleven little domes, a kiosk on each corner | 41 × 32 m (OSM), 33.92 m; no deck; `[attraction]` | 27.1716833, 78.0420899 (way/59156688); 180.0° |
| `taj-mahal-guest-house` | Taj Mahal Guest House, the jawab that answers the mosque on the east side | 56 × 27 m (OSM), 31.6 m (estimate); no deck; `[attraction]` | 27.175018, 78.0434755 (way/376367511); 270.0° |
| `taj-mahal-mosque` | Taj Mahal Mosque, on the west side: red sandstone, a tall iwan and three marble domes | 56 × 27 m (OSM), 31.6 m (estimate); no deck; `[attraction]` | 27.175018, 78.0407043 (way/376367510); 90.0° |
| `howrah-bridge` | Howrah Bridge (Rabindra Setu), Kolkata (1943), steel cantilever truss over the Hooghly | 27 × 663 m (the OSM outline; Wikidata 655.7 m), towers 85 m (Wikidata); `datum = "sea"`; `[deck-road]` core.avenue, 2 + 2 lanes (OSM: one two-way carriageway, lanes not tagged: the lane count is an estimate), 40 km/h (OSM maxspeed); `[clearance]`; 4 beacons, street lamps; `[attraction]` | 22.5851031, 88.3468033 (way/325369042); 284.87° |
| `gateway-of-india` | Gateway of India, Mumbai (1924), basalt arch on the waterfront | 44 × 20 m, 26 m; no deck; `[attraction]` (free) | 18.9219628, 72.8345609 (way/28845634); 142.0° |
| `chenab-bridge` | Chenab Bridge †, Reasi (2025), the steel arch (OSM B44) of the Katra–Banihal line over the Chenab gorge: a span of 467 m | 52 × 494 m (OSM), the rails 359 m above the river bed (OSM; no height in Wikidata) at 860 m above the sea (the bed's 501 m is estimated from a terrain model); sea datum; `[deck-railway]` heavy, 1 track, 1676 mm, overhead 25 kV 50 Hz (`gauge_mm = 1676`, `power = "25kV 50Hz"`); mirrored; `[clearance]`; joins the two approaches | 33.1509767, 74.8826718 (way/973116007); 304.57° |
| `chenab-bridge-bakkal` | Chenab Bridge, Bakkal side: the three spans of 55, 65 and 65 m before the arch | 14 × 172 m (OSM), sea datum; `[deck-railway]` as the arch's; `[clearance]` | 33.1492799, 74.8856127 (way/1370424940); 304.57° |
| `chenab-bridge-kauri` | Chenab Bridge, Kauri side: two spans beside the arch and the viaduct of 530 m, bending to the right | 36 × 649 m (OSM), sea datum; `[deck-railway]` as the arch's; `[clearance]` | 33.1539226, 74.8776531 (way/973116006); 307.41° |
| `india-gate` | India Gate, New Delhi (1931): Lutyens's sandstone memorial arch, an arch through its middle and one across it, INDIA over the great arch, a stepped top | 30 × 19 m, 42 m (Wikidata; OSM's parts reach 45 m, scaled); no deck; `[attraction]`, outdoor | 28.6129327, 77.229492 (way/361709652); 272.2° (west down Kartavya Path) |
| `qutb-minar` | Qutb Minar, Delhi (begun about 1199): five tapering storeys divided by balconies on brackets, the lower three of fluted red sandstone banded with carving, the upper two in marble (the storeys' heights estimated) | 14 × 14 m, 72.5 m (Wikidata and OSM); no deck; `[attraction]`, outdoor | 28.5244177, 77.1854504 (way/369140381); 0.0° |

### `core.landmarks-south-asia`

Unique landmarks of South Asia beyond India (which has `core.landmarks-in`), 4 assets (heading = where the model's front faces, clockwise from north). Generated by `Tools/assets/landmarks_south_asia.py`. The Padma Bridge's main bridge, 41 spans of 150 m between its two transition piers (6 150 m) along the middle line between its two OSM carriageways, is three pieces, each under the 5 km limit, joining end to end; each piece is drawn along the line in its own chord frame (no shear) and mirrored for the game's X. Its approaches (the expressway's end viaducts and the Padma Bridge Rail Link) are not built: they are to be snapped to the deck ends in the game (#925). Sea datum, the river taken as sea level. Boudhanath is drawn from its OSM ring wall, terraces and dome, its levels scaled to Wikidata's 36 m.

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `padma-bridge-south` | Padma Bridge (2022), southern stretch: 14 spans, 0 to 2 100 m from the southern end | 104 × 2 109 m (the line bends in it), 27 m; `datum = "sea"`; `[deck-road]` core.trunk-road 2 + 2 lanes on the upper deck; `[deck-railway]` heavy, 1 track, 1676 mm, not electrified, 120 km/h (OSM maxspeed), on the lower deck inside the truss; `[clearance]` | 23.4250694, 90.2604686 (way/821981466); 5.15° |
| `padma-bridge` | Padma Bridge, middle stretch: 13 spans, 2 100 to 4 050 m | 34 × 1 970 m, 27 m; decks as above | 23.4433284, 90.2612237 (way/821981466); 1.9° |
| `padma-bridge-north` | Padma Bridge, northern stretch: 14 spans, 4 050 to 6 150 m | 55 × 2 116 m, 27 m; decks as above | 23.4615408, 90.2629332 (way/821981466); 8.26° |
| `boudhanath-stupa` | Boudhanath, Kathmandu: the white dome on three stepped terraces, the gilded cube with its eyes, thirteen steps, the parasol, strings of prayer flags that swing in the wind (`bunting`), the ring wall with its prayer wheels | 103 × 99 m, 36 m (Wikidata; OSM's parts reach 51 m, scaled); no deck; `[attraction]`, outdoor | 27.7214763, 85.3620099 (way/56688295); 9.0° (out through the entrance) |

### `core.landmarks-south-east-asia`

Unique landmarks of Malaysia, Singapore, Myanmar, Thailand, Cambodia, Vietnam, Laos, Indonesia, the Philippines and Timor-Leste, 39 assets (heading = where the model's front faces, clockwise from north). Generated by `Tools/assets/landmarks_south_east_asia.py` from Wikidata (heights) and OpenStreetMap (geometry, places, headings), read 8 December 2026 and, for Angkor Wat and the rows after it, 23 December 2026; docs/LANDMARKS_WORLD.md entries 177, 179, 181, 182, 183, 185, 186, 188, 282 to 285, 287, 290, 291, 293 and 294. Names are the usual English ones; native-script names wait for the assets' translations (#821). The Petronas Towers, Monas and the Cristo Rei of Dili (†) are stylised masses from the published overall dimensions, held out of release builds until their rights are checked (#917). Heights with no source (Wat Arun, Pha That Luang, Wat Phra Kaew) are estimates. The Saigon basilica's heights are published figures (36.6 m towers, 60.5 m crosses), in neither Wikidata nor OSM. The Long Biên's two roads are for motorcycles and bicycles only (#926). The Long Biên's rails are at Wikidata's 13.5 m (taken as their level above the river) and the bridges stand on the ground under their origins, as the Chain Bridge, not on the sea datum. Wat Phra Kaew is a site of seven pieces, the hall of the Emerald Buddha its main one, the Long Biên Bridge has a stage of 1902, before the war (#1715), and the Penang Bridge has a stage of 1985, before its widening: eight pieces more, which end where today's do (#1682).

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `petronas-towers` † | Petronas Towers, Kuala Lumpur (1999): twin towers on eight-pointed plans stepping in to their pinnacles, a round annex each, the skybridge at 170–180 m | 166 × 83 m, 452 m (Wikidata; OSM's parts agree); 3 beacons; `[attraction]` | 3.1580035, 101.7117192 (way/279944536); 139.33° |
| `shwedagon-pagoda` | Shwedagon Pagoda, Yangon: the gilded stupa on its square plinth, terraces, octagonal dais, bell, lotus, banana bud and hti | 133 × 131 m, 112 m (Wikidata; OSM's parts to 70 m, the rest estimated); beacon; `[attraction]` | 16.7983376, 96.1496009 (way/117379705); 0.0° |
| `wat-arun` | Wat Arun, Bangkok: the central prang on its square base with four satellite prangs | 75 × 75 m, 72 m (estimate: no height in Wikidata or OSM); `[attraction]` (OSM hours) | 13.7436944, 100.4889019 (way/1020893594); 71.3° |
| `long-bien-bridge` | Long Biên Bridge, Hanoi, as it stands since March 1973 (#1715): the cantilever trusses the war left, 758 m on the Hanoi side, 104 m in the middle and 194 m at the eastern end, with 7 and 10 plain girder spans on extra piers between them | 18 × 1 731 m (the OSM outline; Wikidata 1 680 m), 29 m; `[deck-rail]` heavy, 1 track, 1000 mm, not electrified, 80 km/h (OSM maxspeed); `[deck-road-westbound]` and `[deck-road-eastbound]` core.rural-road, 1 lane each, either side of the rails (traffic keeps left), each lane for motorcycles and bicycles only (`lane_users`, #926); `[deck-path-south]` and `[deck-path-north]` core.footpath outside them; `[clearance]`; lamps (OSM lit) | 21.0430916, 105.8580212 (way/874082896); 67.23° |
| `long-bien-bridge-1902` | Long Biên Bridge (1902), the earlier stage: the steel cantilever truss as it was built, 19 spans of 75 and 106.2 m by turns, 1 682 m in all | 15 × 1 731 m, 29 m; decks, place and heading as above, so what joins one stage joins the other | 21.0430916, 105.8580212 (way/874082896); 67.23° |
| `monas` † | National Monument (Monas), Jakarta (1975): the marble obelisk on its cup and platform, the gilded flame | 92 × 92 m, 137 m (Wikidata; OSM 132 m); 2 beacons; `[attraction]` (OSM hours) | -6.1754049, 106.8271669 (way/1159084257); 0.0° |
| `japanese-covered-bridge` | Japanese Covered Bridge (Chùa Cầu), Hội An: the roofed footbridge with its temple on the north side | 14 × 18.2 m (OSM; Wikidata 18 m), 6.4 m (estimate); `[deck-path]` core.footpath end to end (OSM highway=footway); `[clearance]`; mirrored; `[attraction]` | 15.8771572, 108.3260262 (way/39268284); 94.45° |
| `pha-that-luang` | Pha That Luang, Vientiane (1566): the gilded stupa on its terraces inside a cloister with four gates | 102 × 98 m (OSM: the cloister 100.4 × 95.6 m, the stupa's base 57.8 × 59.2 m), 45 m (estimate); `[attraction]` (OSM hours) | 17.9766611, 102.6364964 (relation/273288); 76.4° |
| `wat-phra-kaew` | Hall of the Emerald Buddha, the ordination hall of Wat Phra Kaew, Bangkok (begun 1783): gilded walls behind 48 columns, three tiers of blue, yellow and orange roofs | 28 × 63 m (OSM), 31.4 m (estimate); `[attraction]` (OSM hours), its ticket is for the whole temple | 13.7511775, 100.492606 (way/23482983); 87.0° |
| `wat-phra-kaew-chedi` | Phra Si Rattana Chedi (1855), a golden bell under a ringed spire | 18 × 18 m (OSM), 40 m (estimate); `[attraction]` | 13.7516185, 100.492287 (way/23482988); 87.2° |
| `wat-phra-kaew-gallery` | Ramakien Gallery: the painted gallery with its two gates and its court, the raised terrace, the belfry and the Ho Phra Khanthararat | 151 × 144 m (OSM), 21.3 m (estimate); mirrored; `[attraction]` | 13.7515263, 100.4926149 (relation/10124); 84.3° |
| `wat-phra-kaew-halls` | Northern Halls of Wat Phra Kaew: Ho Phra Monthian Tham, the Wihan Yot and Ho Phra Nak | 26 × 92 m (OSM), 20.2 m (estimate); mirrored; `[attraction]` | 13.7519891, 100.4925153 (way/23482986); 84.3° |
| `wat-phra-kaew-mondop` | Phra Mondop, the library: twenty columns under a tapering spire | 16 × 16 m (OSM), 30 m (estimate); `[attraction]` | 13.7516168, 100.4924831 (way/23482989); 87.2° |
| `wat-phra-kaew-pantheon` | Royal Pantheon, Prasat Phra Thep Bidon: a cross of halls under a prang, and the two golden chedis before it | 42 × 43 m (OSM), 42 m (estimate); mirrored; `[attraction]` | 13.7516588, 100.4927676 (way/23482990); 87.4° |
| `wat-phra-kaew-prangs` | Eight Prangs of Wat Phra Kaew, each in porcelain of its own colour | 135 × 16 m (OSM), 22.1 m (estimate); mirrored | 13.7515436, 100.4931482 (way/23482991); 84.3° |
| `cristo-rei-of-dili` † | Cristo Rei of Dili (1996): the copper statue of Christ on a globe, on its round summit platform | 36 × 36 m (OSM platform), 27 m (OSM; no height in Wikidata); mirrored; `[attraction]` (free) | -8.5206264, 125.6081884 (node/503791961); 221.72° (estimate: towards Dili) |
| `ananda-temple` | Ananda Temple, Bagan (1091): a white Greek cross with four gabled halls, stepped terraces and a gilded corn-cob tower | 87 × 87 m, 46 m (OSM; no height in Wikidata); `[attraction]` | 21.1708382, 94.8676956 (way/243007907); 76.6° |
| `angkor-wat` | Angkor Wat, Siem Reap (12th century): three galleries rising one inside the other, the stepped pyramid with its stairways, five lotus-bud towers, the cruciform cloister and the terrace before the western front; not the moat and outer enclosure | 213 × 284 m (OSM outlines), 62 m (OSM; no height in Wikidata); mirrored; `[attraction]` | 13.41249, 103.8666291 (relation/1535019); 270.5° |
| `borobudur` | Borobudur, Magelang (about 800): five square terraces with balustrades of niches, three round terraces with 72 small stupas, the great stupa, a stairway on each side | 126 × 126 m, 34 m (OSM; no height in Wikidata); `[attraction]` | -7.6079399, 110.2038182 (relation/22176009); 90.0° |
| `masjid-sultan` | Masjid Sultan, Singapore (1932): a cream prayer hall between two golden onion domes, four minarets | 54.5 × 61.8 m, 29 m (OSM; no height in Wikidata); mirrored; `[attraction]` (OSM hours, without the midday break) | 1.3022327, 103.8589868 (way/155990076); 113.6° |
| `penang-bridge` | Penang Bridge, main span: cable-stayed, spans of 107.5, 225 and 107.5 m, four free-standing pylon legs | 42 × 441 m, 101 m (OSM); 33 m of clearance (published); 4 beacons | 5.353987, 100.3464456 (way/601267471); 98.84° |
| `penang-bridge-east-1` | Penang Bridge, mainland viaduct 1, coming down from the main span | 26 × 825 m, 43 m | 5.3531335, 100.3520898 (way/336762725); 98.57° |
| `penang-bridge-east-2` | Penang Bridge, mainland viaduct 2, with the long bend | 72 × 1 423 m, 19 m | 5.3517587, 100.3621326 (way/706111877); 95.54° |
| `penang-bridge-east-3` | Penang Bridge, mainland viaduct 3 | 27 × 2 002 m, 19 m | 5.3522271, 100.3775094 (way/706111877); 84.39° |
| `penang-bridge-east-4` | Penang Bridge, mainland viaduct 4, turning north-east | 39 × 314 m, 19 m | 5.3533326, 100.3878881 (way/706111877); 78.41° |
| `penang-bridge-east-5` | Penang Bridge, mainland viaduct 5, to the shore | 38 × 278 m, 19 m | 5.354283, 100.3903134 (way/706111877); 57.31° |
| `penang-bridge-west-1` | Penang Bridge (1985), island viaduct 1: concrete viaduct on piers about 40 m apart. Every piece: `[deck-road-eastbound]` and `[deck-road-westbound]` core.trunk-road, 3 lanes one way, 70 km/h (eastbound 80 km/h from `east-2` on, OSM); `[deck-motorcycles-eastbound]` and `[deck-motorcycles-westbound]` core.rural-road, 1 lane for motorcycles only (`lane_users`), outside them; traffic keeps left; `[clearance]`; sea datum; lamps (OSM lit); mirrored; the pieces join end to end (laid out in the game's metres, 0.11 % longer than OSM's lengths) | 26 × 1 361 m, 19 m (road at 8 m, estimate) | 5.3570926, 100.3263054 (way/336762725); 98.74° |
| `penang-bridge-west-2` | Penang Bridge, island viaduct 2, climbing to the main span | 27 × 1 358 m, 43 m | 5.3552328, 100.3384278 (way/336762725); 98.82° |
| `penang-bridge-west-1-1985` | Penang Bridge, island viaduct 1 (1985): the bridge before its widening. Every viaduct: the two carriageways with 2 lanes each instead of 3, no motorcycle lanes, 19.3 m wide on three columns a pier (estimates) | 19 × 1 361 m, 19.05 m; sea datum; `[clearance]`; mirrored | 5.3570926, 100.3263054 (way/336762725); 98.74° |
| `penang-bridge-west-2-1985` | Penang Bridge, island viaduct 2 (1985) | 25 × 1 358 m, 42.65 m; sea datum; `[clearance]`; mirrored | 5.3552291, 100.3384272 (way/336762725); 98.82° |
| `penang-bridge-main-1985` | Penang Bridge, main span (1985): 3 lanes each way from the start, no motorcycle lanes | 42 × 441 m, 101 m; sea datum; `[clearance]`; mirrored | 5.353987, 100.3464456 (way/601267471); 98.84° |
| `penang-bridge-east-1-1985` | Penang Bridge, mainland viaduct 1 (1985) | 25 × 825 m, 42.66 m; sea datum; `[clearance]`; mirrored | 5.3531336, 100.3520898 (way/336762725); 98.57° |
| `penang-bridge-east-2-1985` | Penang Bridge, mainland viaduct 2 (1985) | 65 × 1 422 m, 19.22 m; sea datum; `[clearance]`; mirrored | 5.3517589, 100.3621306 (way/706111877); 95.54° |
| `penang-bridge-east-3-1985` | Penang Bridge, mainland viaduct 3 (1985) | 20 × 2 002 m, 19.05 m; sea datum; `[clearance]`; mirrored | 5.3522271, 100.3775095 (way/706111877); 84.39° |
| `penang-bridge-east-4-1985` | Penang Bridge, mainland viaduct 4 (1985) | 32 × 313 m, 19.05 m; sea datum; `[clearance]`; mirrored | 5.3533324, 100.3878868 (way/706111877); 78.41° |
| `penang-bridge-east-5-1985` | Penang Bridge, mainland viaduct 5 (1985) | 32 × 277 m, 19.05 m; sea datum; `[clearance]`; mirrored | 5.3542837, 100.3903133 (way/706111877); 57.31° |
| `rizal-monument` | Rizal Monument, Manila (1908): a granite obelisk on a stepped base, a plain bronze figure before it | 6.4 × 6.2 m, 12.7 m (OSM; no height in Wikidata); mirrored; `[attraction]` (always open, free) | 14.5817945, 120.9770257 (relation/18787903); 241.3° |
| `saigon-notre-dame-basilica` | Saigon Notre-Dame Basilica, Ho Chi Minh City (1880): red brick, two square bell towers with iron spires, a transept and a ring of chapels | 35 × 90 m (OSM outline 34.2 × 88.9 m), 60.5 m (published; none in Wikidata or OSM); `[attraction]` | 10.7797691, 106.6990212 (way/801950766); 134.0° |
| `san-agustin-church-manila` | San Agustin Church, Manila (begun 1571): a baroque front of paired columns and the one bell tower that stands | 32 × 69 m (OSM; Wikidata 24.93 × 67.14 m), 28 m (OSM); mirrored; `[attraction]` | 14.5889192, 120.9753414 (way/89571506); 318.7° |

### `core.landmarks-ir`

Unique landmarks of Iran, 3 assets (heading = where the model's front faces, clockwise from north; names romanised, the Persian ones come as translations, #821). The Milad and Azadi towers are † (rights, #917): stylised masses from the published overall dimensions. Heights from Wikidata, geometry from OSM.

| Asset | Structure | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `milad-tower` | Milad Tower, Tehran (2008): octagonal shaft, head widening to 58 m at 280 m, teal dome, mast to 435 m (Wikidata and OSM) | 89.79 × 89.65 m, 435 m; no `[broadcast]` (no service could be sourced); beacons; `[attraction]` (estimated terms) | 35.7447016, 51.3752738 (relation/8122457); 0° |
| `azadi-tower` | Azadi Tower, Tehran (1971): a pale tapering mass with one pointed arch; 45 m (Wikidata; OSM's parts reach 62 m) | 68.92 × 39.96 m, 45 m; `[attraction]` (estimated terms) | 35.6997384, 51.3380605 (relation/7814369); 88.07° |
| `si-o-se-pol` | Si-o-se-pol, Isfahan (1602): 33 arches of 5.6 m (Wikidata) on OSM's 295.6 by 13.5 m outline, arcades along the walk; approaches not built (#925) | 13.5 × 295.6 m, 14.8 m; path deck `core.shared-path` (OSM: foot and bicycle designated, segregated=no); `[clearance]` 32 piers; `[attraction]` free, outdoor | 32.644587, 51.6675143 (way/757378380); 6.5° |

### `core.landmarks-middle-east`

Unique landmarks of the Middle East outside Iran, 5 assets (heading = where the model's front faces, clockwise from north; names romanised, the Arabic ones come as translations, #821). The Burj Khalifa and the Sheikh Zayed Grand Mosque are † (rights, #917): stylised masses from the published overall dimensions.

| Asset | Structure | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `burj-khalifa` | Burj Khalifa, Dubai (2010): three stepped wings round a middle that carries on into the spire; 828 m (Wikidata, OSM maxheight 828) | 159.79 × 149.46 m, 828 m; beacons; `[attraction]` (estimated terms) | 25.1970388, 55.2741995 (way/446646206); 0° |
| `dome-of-the-rock` | Dome of the Rock, Jerusalem (691): an octagon of marble and blue tiles with four porches, a drum of sixteen windows and a golden dome 24 m across; without the raised court round it | 56.6 × 56.6 m with the porches (the octagon 49.2 m), 37.5 m to the finial (the dome 34 m, OSM); `[attraction]` free (estimated terms) | 31.778016, 35.2352963 (way/4709536); 171.7° |
| `masmak-fort` | Masmak Fort, Riyadh (1865, finished 1895): mud-brick walls with vents and merlons, four round corner towers, the palm-wood gate, rooms round three courtyards, a square tower inside | 54.2 × 70.2 m, 18 m; `[attraction]` free (estimated terms) | 24.631206, 46.7133482 (way/1385940120); 251.3° |
| `sheikh-zayed-grand-mosque` | Sheikh Zayed Grand Mosque, Abu Dhabi (2007): OSM outline round the courtyard, 42 domes (main dome 85 m), four minarets 104 m (OSM heights: Wikidata has none) | 184.1 × 239.6 m, 104 m; beacons on the minarets; `[attraction]` free | 24.4124181, 54.4749196 (relation/1635169); 77.5° |
| `temple-of-bacchus` | Temple of Bacchus, Baalbek (2nd century), the ruin: nineteen of its 42 columns standing and one leaning, the cella's walls, doorway and back gable, no roof; the podium and its great steps | 34.8 × 66 m, 31 m; `[attraction]` outdoor (estimated terms) | 34.0061139, 36.2040169 (way/244881407); 75.6° |

### `core.landmarks-caucasus`

Unique landmarks of Georgia, Azerbaijan and Armenia (docs/LANDMARKS_WORLD.md entries 319, 322, 325 and 327), 4 assets (heading = where the model's front faces, clockwise from north). Heights from Wikidata (Svetitskhoveli: OSM's, Wikidata has none), geometry from OpenStreetMap; names are the romanised English ones (#821 adds the native scripts). The Tbilisi TV Broadcasting Tower is † (rights): a stylised mass from the published overall dimensions, to be checked before release (#917); its `[broadcast]` comes from the regulator's 2014 DVB-T2 plan (antennas at 130 m, 11.54 kW ERP, two multiplexes on air) and the operator's page (FM: Radio 1), its ranges estimated. Generated by `Tools/assets/landmarks_caucasus.py`.

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `etchmiadzin-cathedral` | Etchmiadzin Cathedral: The mother cathedral of the Armenian Apostolic Church in Vagharshapat, founded in the early 4th century: a cross-shaped church with apses on three sides and a central drum and conical dome 27 m high, with a belfry over its west entrance. Part of a World Heritage Site. | 34.92 × 56.12 m, 27 m | 40.1618374, 44.2911002 (way/133909119); 278.4° |
| `maiden-tower` | Maiden Tower: The 12th-century tower of Baku's Old City: a round tower 29.5 m high and about 16.7 m across, with a long buttress on its east side. | 26.83 × 17.05 m, 29.5 m | 40.3661472, 49.837272 (way/299418016); 0.0° |
| `svetitskhoveli-cathedral` | Svetitskhoveli Cathedral: The Georgian Orthodox cathedral of Mtskheta, built in the early 11th century: a long church 54 m by 27 m with a porch on its west front, its roofs crossing under a tall drum and conical dome 49 m high. | 27.54 × 63.01 m, 49 m | 41.8422726, 44.7209851 (way/20593299); 271.3° |
| `tbilisi-tv-tower` | Tbilisi TV Broadcasting Tower: Tbilisi's television tower on Mtatsminda, opened in 1972 and run by the Georgian Teleradio Center: a steel lattice 274.5 m high whose western legs lean in to the eastern one above 70 m, braced by struts from the west, with a drum at 137 m and a mast to the top. It carries digital television, FM radio and mobile networks. The model is a stylised mass from the published overall dimensions, not a replica. | `[broadcast]` antenna_height_m = 130.0; tv_range_km = 50.0; tv_erp_kw = 11.54; tv_channels = 2; radio_range_km = 40.0; radio_stations = 1; 70.02 × 66.12 m, 274.5 m | 41.6958161, 44.7849609 (way/437940450); 0.0° |

### `core.landmarks-eg`

Unique landmarks of Egypt, 10 assets (heading = where the model's front faces, clockwise from north; names romanised, the Arabic ones come as translations, #821). The Cairo Tower is † (rights, #917): a stylised mass from the published overall dimensions. Heights from Wikidata, geometry from OSM. The Pyramids of Giza are one landmark in seven pieces, each on its own level pad: the three great pyramids, the small pyramids of their queens, the Sphinx and the temples below it (#1682).

| Asset | Structure | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `great-pyramid-of-giza` | Great Pyramid of Giza (about 2560 BC): OSM's four corners, 146.7 m when built, cut at 137.5 m now (Wikidata; OSM 138.8 m) | 224.6 × 229.8 m, 137.5 m; `[attraction]` state-owned, ticket from OSM's charge | 29.9791601, 31.1342122 (way/4420397); 0° |
| `great-sphinx-of-giza` | Great Sphinx of Giza (about 2560 BC): OSM's outline 75 by 19.1 m (Wikidata 73.5 by 19 m), 20.2 m (Wikidata) | 19 × 75 m, 20.2 m; `[attraction]` state-owned | 29.9752813, 31.1375947 (way/540058405); 90° |
| `pyramid-of-khafre` | Pyramid of Khafre: The second pyramid of Giza, built for the pharaoh Khafre about 2530 BC: 136 m high on a base of 215 m a side. Its top still has the smooth casing of white limestone that once covered all three. | 212.72 × 212.72 m, 136.4 m; `[attraction]` outdoor (estimated terms) | 29.9759782, 31.1307235 (way/4420396); 0° |
| `pyramid-of-menkaure` | Pyramid of Menkaure: The third and smallest of the great pyramids of Giza, built for the pharaoh Menkaure about 2510 BC: 61 m high, its foot cased in red granite, with the breach that was cut into its north face in the 12th century. | 102.2 × 109.55 m, 61 m; `[attraction]` outdoor (estimated terms) | 29.9725318, 31.1282609 (way/4420398); 0° |
| `khufu-queens-pyramids` | Pyramids of Khufu's Queens: The three small pyramids at the foot of the Great Pyramid's east side, built for the queens of the pharaoh Khufu; they stood 30 m high and are now ruins. | 56.9 × 156 m, 17.5 m | 29.9783655, 31.1362617 (way/219797724); 0° |
| `menkaure-queens-pyramids` | Pyramids of Menkaure's Queens: The three small pyramids south of the Pyramid of Menkaure: one with smooth sides, begun in granite, and two of four steps. | 129.5 × 51.1 m, 21.5 m | 29.9715906, 31.1278585 (way/25416067); 0° |
| `khafre-valley-temple` | Valley Temple of Khafre: The temple at the lower end of the causeway to the Pyramid of Khafre, beside the Sphinx: walls of huge limestone blocks round halls on pillars of red granite, open to the sky. The ruined Temple of the Sphinx stands next to it, before the paws. | 102.5 × 45.5 m, 13.7 m; `[attraction]` outdoor (estimated terms) | 29.9749893, 31.1383017 (way/1238523832); 90° |
| `cairo-tower` | Cairo Tower, Gezira (1961): round lattice shaft, head and mast, 187 m (Wikidata and OSM) | 24.4 × 25.4 m, 187 m; no `[broadcast]` (OSM: observation tower; no service could be sourced); beacons; `[attraction]`, closes in storms | 30.04603, 31.2243127 (way/767933342); 0° |
| `mosque-of-ibn-tulun` | Mosque of Ibn Tulun, Cairo (879): OSM's outline 120 by 142 m round the 90 m courtyard and its domed fountain; the minaret outside the north-west wall, 40.44 m (Wikidata) | 120.1 × 163.87 m, 40.44 m; `[attraction]` free (estimated terms) | 30.0287366, 31.2495381 (relation/74081); 141.5° |
| `muhammad-ali-mosque` | Muhammad Ali Mosque, Cairo (1848): OSM's building parts, the great dome (52 m, published) among half domes and corner domes, the arcaded courtyard with its fountain and iron clock tower; the two pencil minarets 82 m (Wikidata; OSM 64 m) | 56.92 × 112.1 m, 82 m; `[attraction]` state-owned (estimated terms) | 30.0290501, 31.2596481 (relation/446128); 312.9° |

### `core.landmarks-north-africa`

Unique landmarks of North Africa outside Egypt, Morocco and Algeria (Sudan, Libya and Mauritania; docs/LANDMARKS_WORLD.md entries 301, 302, 305 and 306), 5 assets (heading = where the model's front faces, clockwise from north). The Pyramids of Meroë are one landmark in two pieces, the north and the south cemetery, each on its own level pad (#1682). The Moroccan mosques moved to `core.landmarks-ma`.

| Asset | Structure | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `arch-of-septimius-severus-leptis-magna` | Arch of Septimius Severus, Leptis Magna, Libya (about AD 203): four like fronts over the crossing of the main streets, each a round arch between free columns with the halves of a broken pediment; plan from OSM's outline, height estimated | 11.1 × 11.8 m, 13.4 m; `[attraction]` outdoor (estimated terms) | 32.6356344, 14.289154 (way/893077486); 231° |
| `chinguetti-mosque` | Chinguetti Mosque, Mauritania (13th or 14th century): low hall and walled court of dry stone on OSM's plan, the square minaret 12 m to its ostrich eggs (plizio.com: neither source has a height) | 31.41 × 40.31 m, 12 m; `[attraction]` outdoor (estimated terms) | 20.4548455, -12.3636692 (way/312611332); 280° |
| `pyramids-of-meroe` | Pyramids of Meroë: The royal pyramids of Meroë in Sudan, part of the World Heritage site of the Island of Meroë: some forty small, steep pyramids in the desert, the largest about 18 m a side, with offering chapels on their east sides. Most lost their tops to a treasure hunter in 1834; a few have been put up again. | 302.9 × 262.1 m, 12.49 m; `[attraction]` outdoor (estimated terms) | 16.9382727, 33.7499073 (way/313649889); 0° |
| `pyramids-of-meroe-south` | South Cemetery of Meroë: The older royal cemetery of Meroë, across the valley from the northern one: a dozen small pyramids, the first kings' of the 3rd century BC among them, most of them ruined, beside graves under heaps of stones. | 165.4 × 178.35 m, 8.93 m; `[attraction]` outdoor (estimated terms) | 16.9345696, 33.7510716 (way/313649889); 0° |
| `red-castle-of-tripoli` | Red Castle (Assaraya al-Hamra), Tripoli, Libya: the sloping ramparts and bastions on OSM's outline and the seven ranges OSM maps round the courts; 21 m (The Libya Observer: neither source has a height) | 162.5 × 156.3 m, 21 m; `[attraction]` museum, indoor (estimated terms) | 32.896097, 13.1803462 (way/100827834); 126.4° |

### `core.landmarks-ma`

Unique landmarks of Morocco, 4 assets (heading = where the model's front faces, clockwise from north; names romanised, the Arabic ones come as translations, #821). The Hassan II and Koutoubia mosques were in `core.landmarks-north-africa` before (same ids). The Hassan II Mosque is † (rights, #917): a stylised mass from the published overall dimensions.

| Asset | Structure | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `hassan-ii-mosque` | Hassan II Mosque, Casablanca (1993): prayer hall under a green roof, the courtyard's ring, the minaret's lantern to 190 m (OSM: Wikidata has no height) | 267.45 × 177.4 m, 190 m; beacon; `[attraction]` OSM's hours | 33.6081904, -7.6324126 (relation/6002963); 2.5° |
| `koutoubia-mosque` | Koutoubia Mosque, Marrakesh (1147): 17 naves to the qibla wall from OSM's parts; the minaret 12.5 m square, 68 m (Wikidata; OSM 71 m) | 94.6 × 64.55 m, 68 m; `[attraction]` free, outdoor | 31.6237342, -7.9935774 (relation/12255861); 158° |
| `hassan-tower` | Hassan Tower, Rabat (begun 1190): the unfinished minaret, OSM's 15.6 m square, 44 m (OSM: Wikidata has no height) | 16.8 × 16.8 m, 44 m; `[attraction]` free, outdoor, always open | 34.0241355, -6.8227884 (way/253426261); 156° |
| `bab-mansour` | Bab Mansour, Meknes (1732): the gate's horseshoe arch under green tilework, between two bastions on marble columns, on OSM's outline; height estimated (a travel guide says 16 m) | 32.45 × 29.15 m, 16 m; `[attraction]` free, outdoor, always open | 33.8925573, -5.5645703 (way/1491842180); 321.5° |

### `core.landmarks-dz`

Unique landmarks of Algeria, 3 assets (docs/LANDMARKS_WORLD.md entries 232, 297 and 298; heading = where the model's front faces, clockwise from north; the Arabic names come as translations, #821). The Sidi M'Cid Bridge's road stands 48 m above the ground at its middle, not the real 175 m above the river: the game's elevation data smooths the narrow gorge of the Rhumel away, and at 48 m the road meets both rims. The rock under its towers and anchorages goes down to that ground and stands inside the slopes on a real map.

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `notre-dame-d-afrique` | Notre-Dame d'Afrique, Algiers (1872): three rounded arms and a short nave round the drum and dome, the porch and the square bell tower, on OSM's building parts; all heights estimated | 33.16 × 57.9 m, 39 m; `[attraction]` free, indoor (estimated terms) | 36.8010389, 3.0426095 (way/26614341); 53.4° |
| `santa-cruz-fort-oran` | Santa Cruz Fort, Oran (1577 to 1604): the outer walls, the two bastions and the keep on the walls OSM maps; all heights estimated; the peak it stands on is not drawn | 121.2 × 47.95 m, 23.1 m; `[attraction]` outdoor (estimated terms) | 35.709241, -0.6650773 (node/12433045874); 153° |
| `sidi-m-cid-bridge` | Sidi M'Cid Bridge, Constantine (1912): suspension bridge, 175 m above the gorge in reality (Wikidata) and 48 m above the game's smoother ground, hung from cables and stays between two stone towers (their height estimated) | 26.2 × 217 m, 66.75 m; `[deck-road]` core.local-street, 159.06 m, one lane taken in turns (`alternating`, 2.5 m), 10 km/h; `[attraction]` free, outdoor, always open | 36.3725277, 6.6144317 (way/368499974); 46.13° |

### `core.landmarks-tn`

Unique landmarks of Tunisia, 4 assets (heading = where the model's front faces, clockwise from north; names romanised, the Arabic ones come as translations, #821). Geometry from OSM. Wikidata has a height for Al-Zaytuna Mosque only: Kairouan's minaret is OSM's, El Jem's 36 m is the published figure, and the Ribat of Monastir's heights are estimates. Generated by `Tools/assets/landmarks_tn.py`.

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `al-zaytuna-mosque` | Al-Zaytuna Mosque, Tunis (698): the arcaded courtyard, the hall of 15 aisles with two ribbed domes, the loggia over the street; the minaret 43 m (Wikidata and OSM) | 80.2 × 78.6 m, 43 m; `[attraction]` free, outdoor (estimated terms) | 36.7973322, 10.1712554 (relation/1552764); 59.4° |
| `amphitheatre-of-el-jem` | Amphitheatre of El Jem (about 238): the ruin as it stands on OSM's ellipse of 150 by 128 m, three storeys of arches round about two thirds of it, the breach on the north, the arena and its trench; 36 m (published) | 151.2 × 128.75 m, 36 m; `[attraction]` OSM's winter hours, state-owned | 35.2964163, 10.7069358 (relation/2894555); 171.9° |
| `great-mosque-of-kairouan` | Great Mosque of Kairouan (670): OSM's outline 73.6 by 127 m and its courtyard, the prayer hall of 17 aisles under ribbed domes, buttressed walls; the three-tier square minaret 31.5 m (OSM: Wikidata has no height) | 78.8 × 129.5 m, 31.5 m; `[attraction]` free, outdoor (estimated terms) | 35.6816024, 10.103956 (relation/1369784); 328.7° |
| `ribat-of-monastir` | Ribat of Monastir (796): every tower and bastion of OSM's outline of 87 corners round its courtyard, walls with merlons, the round watchtower (25 m; heights are estimates) | 83.77 × 81.37 m, 25 m; `[attraction]` outdoor, state-owned (estimated terms) | 35.7761662, 10.8329567 (way/29152256); 231° |

### `core.landmarks-sub-saharan-africa`

Unique landmarks of South Africa, Mozambique, Angola, Mali, Zambia, Zimbabwe, Cape Verde and Ethiopia (docs/LANDMARKS_WORLD.md entries 235, 239 to 243, 245, 247, 248 and 252), 21 assets (heading = where the model's front faces, clockwise from north). Heights from Wikidata where it has them, geometry from OpenStreetMap. Fasil Ghebbi is one landmark in eight pieces on one level pad: Fasilides' Castle, five more castles and halls of Gondar's emperors, the library, the chancellery and the enclosure's wall (#1682). The Maputo-Katembe Bridge is one landmark in three pieces that meet on piers: the suspension bridge with the viaduct spans under its backstays, and the viaducts from Maputo and from Katembe (#1682). The Dona Ana Bridge is its 40 truss spans, in two pieces that meet on a pier (laid out in the game's metres, 0.11 per cent longer, so that they do); its plate-girder approaches (564 m and 114 m) are left the same way. Its heights are above the sea, the river lying 42 m up there (SRTM): placed by hand on low ground it stands high. The Victoria Falls Bridge has two stages, one blueprint each (#1667): 1905, with two railway tracks and no road, and today's, its deck raised by 1.4 m and widened in 1930 for one lane that is taken in turns (#926). The Hillbrow Tower and the Maputo-Katembe Bridge are † (rights): stylised masses from the published overall dimensions, to be checked before release (#917). Generated by `Tools/assets/landmarks_sub_saharan_africa.py`.

| Asset | What | Size and decks | Place (OSM); heading |
| --- | --- | --- | --- |
| `dona-ana-bridge-mutarara` | Dona Ana Bridge, Mutarara side: One of the two parts of the railway bridge over the lower Zambezi between Sena and Mutarara in Mozambique, finished in 1934 and 3.67 km long with its approach viaducts: nineteen spans of 80 m to the Mutarara bank, steel trusses with curved upper chords on concrete piers. One track of 1067 mm gauge, not electrified, and a walkway for people and bicycles. Joins the other part end to end. | `datum = "sea"`; `[deck-railway]` heavy, 1 track, 1067 mm, not electrified; `[deck-path]` core.shared-path; 11.6 × 1522.26 m, 27.97 m | -17.4400328, 35.058864 (way/32776288); 74.2° |
| `dona-ana-bridge-sena` | Dona Ana Bridge, Sena side: One of the two parts of the railway bridge over the lower Zambezi between Sena and Mutarara in Mozambique, finished in 1934 and 3.67 km long with its approach viaducts: seven spans of 50 m and fourteen of 80 m from the Sena bank, steel trusses with curved upper chords on concrete piers. One track of 1067 mm gauge, not electrified, and a walkway for people and bicycles. Joins the other part end to end. | `datum = "sea"`; `[deck-railway]` heavy, 1 track, 1067 mm, not electrified; `[deck-path]` core.shared-path; 11.6 × 1474.27 m, 27.97 m | -17.4436974, 35.0452892 (way/32776288); 74.2° |
| `fasil-ghebbi` | Fasilides' Castle: The oldest and largest castle of Fasil Ghebbi, the royal enclosure of Gondar in Ethiopia, built for Emperor Fasilides in the 17th century: two storeys of brown basalt with round corner towers under egg-shaped domes, battlements and a square tower that rises over the roof, 32 m high in all. A World Heritage Site. | 49.43 × 33.9 m, 32 m | 12.6074567, 37.4699825 (way/267159704); 61.4° |
| `fasil-ghebbi-iyasu-palace` | Palace of Iyasu I: The palace of Emperor Iyasu I in the royal enclosure of Gondar, of the end of the 17th century: a hall of two storeys, now roofless, with a tower under a barrel vault and a round one with a dome. | 31.32 × 14.36 m, 17.95 m | 12.6076859, 37.4702796 (way/267159675); 319.9° |
| `fasil-ghebbi-library` | Library of Yohannes I: The library of Emperor Yohannes I in the royal enclosure of Gondar, of about 1670: a square house of two storeys in ochre plaster under a pierced balustrade, with walled yards beside it. | 56 × 14.56 m, 10.8 m | 12.6079109, 37.4698069 (way/267159693); 230° |
| `fasil-ghebbi-chancellery` | Chancellery of Yohannes I: The chancellery and archive of Emperor Yohannes I in the royal enclosure of Gondar, of about 1670: a small hall over two arches, now without its roof, with a slender square tower. | 19.69 × 16.02 m, 17.8 m | 12.6082471, 37.4694096 (way/182025517); 200° |
| `fasil-ghebbi-dawit-hall` | Dawit III's Hall: The hall that Emperor Dawit III built for song and dance in the royal enclosure of Gondar, about 1720: a long hall with a round corner tower, now without its roof. | 30.83 × 15.81 m, 8.93 m | 12.6086415, 37.470073 (way/182025103); 213° |
| `fasil-ghebbi-bakaffa-castle` | Bakaffa's Castle: The long banqueting hall of Emperor Bakaffa in the royal enclosure of Gondar, of the 1720s: a flat roof behind close battlements, a round tower with a dome, and the stables across the court. | 56.53 × 37.56 m, 15 m | 12.6092549, 37.4696768 (way/267159678); 345° |
| `fasil-ghebbi-mentewab-castle` | Mentewab's Castle: The castle of Empress Mentewab in the royal enclosure of Gondar, of the second quarter of the 18th century: two storeys of brown stone with red dressings and Gondar's crosses, and a square tower over the front. | 16.4 × 23.65 m, 18.4 m | 12.6095429, 37.4701801 (way/267159703); 255° |
| `fasil-ghebbi-walls` | Walls of Fasil Ghebbi: The wall round the royal enclosure of Gondar, about 1 km long, and its gates. | 311.97 × 290.41 m, 6.9 m | 12.6081559, 37.4699762 (way/1536242568); 61.4° |
| `fortaleza-de-sao-miguel` | Fortress of São Miguel: Luanda's Portuguese fortress: a ring of bastioned ramparts round a courtyard, with a central building and barracks inside. It houses the Museum of the Armed Forces. | 183.16 × 301.7 m, 12 m | -8.8078785, 13.2230967 (way/1124468591); 0.0° |
| `fortaleza-de-sao-sebastiao` | Fort São Sebastião: The Portuguese fortress on the northern tip of the Island of Mozambique, begun in 1558: ramparts with four bastions, the largest towards the town and the harbour, round a courtyard with a church and an open cistern. On the platform outside, at the water, stands the chapel of Nossa Senhora do Baluarte of 1522. Part of a World Heritage Site. | 247.48 × 215.11 m, 17.6 m | -15.0290624, 40.7434659 (way/206235094); 298.0° |
| `fortaleza-real-de-sao-filipe` | Royal Fortress of São Filipe: The fortress on the plateau above Cidade Velha on Santiago, Cape Verde, built from 1587 to 1593 after Francis Drake's raid: walls of brown stone along the cliffs' edge and a high platform with bastions and guns on the side of the land, a cistern, the governor's house and a chapel inside. Part of a World Heritage Site. | 111.39 × 101.55 m, 14.8 m | 14.9160415, -23.6018374 (way/77275911); 72.5° |
| `great-mosque-of-djenne` | Great Mosque of Djenné: The mosque of Djenné in Mali, built of adobe in 1906 and 1907 in the Sudano-Sahelian style, 75 m long and wide: its prayer hall and courtyard stand behind an east front of three tower-like minarets 16 m high, the walls bristling with palm-wood beams and crowned with pinnacles. Part of the Old Towns of Djenné World Heritage Site. | 75 × 75 m, 16 m | 13.9050989, -4.5554393 (relation/11916275); 91.0° |
| `hillbrow-tower` | Hillbrow Tower: Johannesburg's telecommunications tower in Hillbrow, opened in 1971 as the J. G. Strijdom Tower and owned by Telkom: a concrete shaft rising from a low block to a head of several drums and a steel mast, 269 m high. The model is a stylised mass from the published overall dimensions, not a replica. | 27.16 × 27.89 m, 269 m | -26.1870139, 28.0492798 (node/764557028); 0.0° |
| `maputo-katembe-bridge` | Maputo-Katembe Bridge: The suspension bridge over Maputo Bay between Maputo and Katembe, opened in 2018: a main span of 680 m, 60 m over the ships, between two pylons 141 m high, its cables carried down over the first spans of the viaducts to two round anchor blocks. It carries the trunk road on two carriageways. The viaducts on either side are pieces of their own. The model is a stylised mass from the published overall dimensions, not a replica. | `datum = "sea"`; `[deck-road]` core.expressway, 2 + 2 lanes; 60 km/h; 50.43 × 1355.44 m, 141 m | -25.9728535, 32.5575452 (way/378386159); 196.17° |
| `maputo-katembe-bridge-north` | Maputo-Katembe Bridge, north viaduct: The viaduct that climbs from Maputo in a wide curve to the suspension bridge over the bay: eight short spans on beams and then spans of 119 m built out from their piers, 780 m of its 1.1 km. The model is a stylised mass from the published overall dimensions, not a replica. | `datum = "sea"`; `[deck-road]` core.expressway, 2 + 2 lanes; 60 km/h; 174.77 × 705.84 m, 61.18 m | -25.9639066, 32.5603797 (way/378386159); 182.74° |
| `maputo-katembe-bridge-south` | Maputo-Katembe Bridge, south viaduct: The viaduct that comes down from the suspension bridge over the bay to Katembe: spans of 45 m and 30 m on beams, 870 m of its 1.2 km. The model is a stylised mass from the published overall dimensions, not a replica. | `datum = "sea"`; `[deck-road]` core.expressway, 2 + 2 lanes; 60 km/h; 56.24 × 869.06 m, 49.63 m | -25.9823473, 32.5541124 (way/378386159); 198.28° |
| `maputo-railway-station` | Maputo Railway Station: Maputo's railway terminus on Praça dos Trabalhadores, opened in 1910 and run by Caminhos de Ferro de Moçambique: a Beaux-Arts building of two storeys with three pavilions on its front to the square and a long wing along the platforms. The Pretoria-Maputo, Goba and Limpopo railways end here; it is still in use. | 76.54 × 148.04 m, 25 m | -25.9707267, 32.5640134 (way/248970809); 124.0° |
| `victoria-falls-bridge` | Victoria Falls Bridge: The steel arch bridge over the Zambezi's gorge below the Victoria Falls, on the border between Zimbabwe and Zambia, designed by Ralph Freeman and opened in 1905: an arch of 152 m between its bearings, 202 m from end to end. Since its deck was raised and widened in 1930 it carries, 128 m above the river, a single railway track (1067 mm gauge, not electrified), one lane of road for both directions and a walkway on each side. | `[deck-railway]` heavy, 1 track, 1067 mm, not electrified; `[deck-road]` core.trunk-road, 1 + 1 lanes; 60 km/h; 26.38 × 202.38 m, 131.2 m | -17.9282883, 25.857152 (way/1425593384); 324.46° |
| `victoria-falls-bridge-1905` | Victoria Falls Bridge (1905): The steel arch bridge over the Zambezi's gorge below the Victoria Falls as it was opened in September 1905, for the railway alone: two tracks (1067 mm gauge, not electrified) on timber baulks over a narrow floor of planks, 1.4 m lower than today's deck. There is no road on it. | `[deck-railway]` heavy, 2 tracks, 1067 mm, not electrified; 26.38 × 202.38 m, 129.7 m | -17.9282883, 25.857152 (way/1425593384); 324.46° |

### `core.landmarks-au`

Unique landmarks of Australia, 7 assets (heading = where the model's front faces, clockwise from north): the Sydney Harbour Bridge, the Sydney Opera House, Flinders Street Station, the Story Bridge, the Royal Exhibition Building and St Mary's Cathedral in Sydney (docs/LANDMARKS_WORLD.md entries 254, 255, 258, 260, 261 and 263). Geometry is OpenStreetMap's and heights Wikidata's (Flinders Street Station's and the Royal Exhibition Building's are OSM's, as Wikidata has none; the Story Bridge's are Wikipedia's and the Queensland Heritage Register's, as neither has one). The Harbour Bridge is 1 149 m from its south end to the north abutment and 51.7 m wide (the OSM outline; Wikidata 48.8 m); its decks are read along every OSM way on it. The curved northern approach is not built: it is left for #925, which snaps ordinary viaducts to the deck ends. The Story Bridge is the steel cantilever structure alone, the 444 m of OSM's outline (Wikidata's 777 m takes in approaches), between Kangaroo Point and Fortitude Valley; its approach viaduct and ramps are left for #925. The Opera House is † (rights): a stylised mass, held out of release builds until the rights check (#917). St Mary's Cathedral has a stage of 1928, when its nave was finished without the spires that came in 2000 (#1682).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `flinders-street-station` | Flinders Street Station: Melbourne's central railway station on Flinders Street, by the Yarra, where the city's first station opened in 1854: a building 309 m long of fou … | 309 × 31 m, 35 m | -37.8182809, 144.965635 (way/271939456); 339.8° |
| `royal-exhibition-building` | Royal Exhibition Building: The great hall in Melbourne's Carlton Gardens, finished in 1880 for that year's international exhibition: a long nave and transepts that cross under an eight-sided dome, with a great fanlight between the two towers of its southern entrance | [attraction]; 169 × 97 m, 67 m | -37.804636, 144.9715175 (way/4817059); 187.8° |
| `st-marys-cathedral-sydney` | St Mary's Cathedral: Sydney's Catholic cathedral beside Hyde Park, English Gothic in honey-coloured sandstone: twin southern towers with spires, a square central tower | [attraction]; 53 × 116 m, 74.6 m | -33.8712647, 151.2134016 (way/16749128); 186.6° |
| `st-marys-cathedral-sydney-1928` | St Mary's Cathedral as it stood from 1928 to 2000: the same church, its two southern towers without spires | [attraction]; 53 × 116 m, 46.5 m | -33.8712647, 151.2134016 (way/16749128); 186.6° |
| `story-bridge` | Story Bridge: Brisbane's steel cantilever bridge, opened in 1940: 444 m of trusses that sweep up to peaks 74 m high over the two main piers, with a main span of 282 m between them | `datum = "sea"`; `[deck-road]` core.trunk-road, 3 + 3 lanes, 60 km/h; `[deck-path-west]` core.shared-path; `[deck-path-east]` core.shared-path; `[clearance]`; 26 lamps; [attraction]; 33 × 444 m, 74 m | -27.4637061, 153.0357455 (way/507264554); 358.7° |
| `sydney-harbour-bridge` | Sydney Harbour Bridge: Sydney's arch bridge across the harbour, opened in 1932: 1 149 m long and 51.7 m wide, its arch spanning 503 m and rising 134 m above the water bet … | `datum = "sea"`; `[deck-road]` core.trunk-road, 4 + 2 lanes; `[deck-cahill]` core.trunk-road, 0 + 2 lanes; `[deck-railway]` rail (heavy), 2 tracks, 1435 mm, 1.5kV DC overhead; `[deck-cycleway]` core.cycle-track; `[deck-footway]` core.footpath; `[clearance]`; 2 beacon lights; [attraction]; 138 × 1415 m, 134 m | -33.8532623, 151.2096529 (relation/3178788); 27.4° |
| `sydney-opera-house` | Sydney Opera House: Sydney's performing arts centre on the harbour, opened in 1973 to the design of Jorn Utzon: a podium with broad steps up from the city, under white sh … | [attraction]; 114 × 170 m, 67 m | -33.8571033, 151.2151204 (relation/9596872); 193.3° |

### `core.landmarks-oceania`

Unique landmarks of Oceania beyond Australia, 7 assets (heading = where the model's front faces, clockwise from north): the Sky Tower, the Auckland Harbour Bridge and Dunedin Railway Station in New Zealand, Haʻamonga ʻa Maui in Tonga, the Sacred Heart Cathedral in Fiji and Noumea Cathedral in New Caledonia (docs/LANDMARKS_WORLD.md entries 264, 265, 267, 330, 331 and 335). Geometry is OpenStreetMap's and heights Wikidata's: the Harbour Bridge is 1 101 m along the ways OSM tags as bridge (Wikidata 1 020 m), its main span 242 m between the piers the seamarks place (Wikidata 243.8 m). Its middle carriageway is two lanes each way here; its real 1 + 1 and two reversible lanes wait for #926. The Sky Tower's `[broadcast]` is from New Zealand's Radio Spectrum Management register: 22 FM stations (most at 47 dBW e.i.r.p., 30.6 kW ERP, antennas 263 m up) and five digital TV multiplexes (0.31 kW ERP, antennas 298 m up); the FM range is the antennas' radio horizon, the TV range (30 km) an estimate. Haʻamonga ʻa Maui is Wikidata's 5.2 m high and 5.8 m long on the OSM outline of its site (10.2 × 5.3 m); the stones' sections are estimates. Neither OSM nor Wikidata has a height for Dunedin's clock tower or the two cathedrals: Dunedin's 37 m and Noumea's 25.75 m are published figures, Suva's 21 m is an estimate. Suva's cathedral stands on Pratt Street, where OSM maps it; Wikidata's point is 1.7 km too far east. The Sky Tower is † (rights): a stylised mass, held out of release builds until the rights check (#917). The Auckland Harbour Bridge has a stage of 1959, four lanes without the clip-ons of 1969 (#1682).

| Asset | What | Size | Place (OSM); heading |
| --- | --- | --- | --- |
| `auckland-harbour-bridge` | Auckland Harbour Bridge: Auckland's cantilever truss bridge across the Waitemata Harbour between Westhaven and Northcote, opened in 1959: 1 101 m long in nine spans, the … | `datum = "sea"`; `[deck-west]` core.trunk-road, 2 + 0 lanes; `[deck-middle]` core.trunk-road, 2 + 2 lanes; `[deck-east]` core.trunk-road, 0 + 2 lanes; `[clearance]`; 1 beacon lights; 38 × 1101 m, 50.8 m | -36.8312662, 174.7452369 (way/302049182); 27.84° |
| `auckland-harbour-bridge-1959` | Auckland Harbour Bridge as it opened in 1959: the truss bridge with its four lanes, before the two clip-ons were added | `datum = "sea"`; `[deck-middle]` core.trunk-road, 2 + 2 lanes; `[clearance]`; 1 beacon; 20 × 1 101 m, 50.83 m | -36.8312662, 174.7452369 (way/302049182); 27.84° |
| `dunedin-railway-station` | Dunedin Railway Station: Dunedin's railway station on Anzac Square, opened in 1906 to George Troup's design in the Flemish Renaissance style: dark basalt dressed in pale Oamaru stone, an arcade on pillars of pink granite … | [attraction]; 124 × 24 m, 37 m | -45.8752213, 170.5089847 (way/88748723); 313.4° |
| `haamonga-a-maui` | Haʻamonga ʻa Maui: The stone trilithon on Tongatapu, Tonga, raised about 1300: two upright stones carrying a lintel across their tops, 5.2 m high and 5.8 m long. An open … | [attraction]; 10 × 5 m, 5.2 m | -21.1365896, -175.0480804 (way/687265667); 38.6° |
| `noumea-cathedral` | Noumea Cathedral: Saint Joseph's Cathedral on the hill over Noumea's harbour, New Caledonia, built from 1887 to 1897 by convict labour: a Gothic cross of limewashed walls under a red roof, with two square towers … | [attraction]; 40 × 72 m, 25.75 m | -22.2727668, 166.4446288 (way/37794199); 237.8° |
| `sacred-heart-cathedral-suva` | Sacred Heart Cathedral, Suva: The Catholic cathedral of Suva, Fiji, on Pratt Street in the middle of the city, blessed in 1902 and built of sandstone shipped from Sydney: a nave and transept behind a gabled front … | [attraction]; 27 × 43 m, 21 m | -18.139837, 178.4253641 (way/720329965); 256.1° |
| `sky-tower` | Sky Tower: Auckland's observation and communication tower, opened in 1997, 328 m to the top of its mast: a concrete shaft 12 m across on eight legs carries a pod of obser … | `[broadcast]` antennas 298 m, FM 22 stations, 30.6 kW ERP, 80 km, TV 5 multiplexes, 0.31 kW ERP, 30 km; 5 beacon lights; [attraction]; 40 × 40 m, 328 m | -36.8484658, 174.7621843 (relation/19745928); 0.0° |

## Building and demolition sites

Construction is placed instantly and takes realistic time (the ruleset's
`construction` days); demolition is ordered instantly and takes realistic
time too (its `demolition_*` days, see [RULESETS.md](RULESETS.md)). What a
site looks like is a pure function of its progress,
`Core/Zoning/SiteStages.cs`, so every machine draws the same site for the
same calendar time and the view keeps no state. It is redrawn once a
calendar day while there are sites.

**Building**, in phases whose length follows the building (digging grows
with basements, the frame and envelope with storeys):

| Phase | What shows |
| --- | --- |
| Set-up | Hoarding round the plot, site cabins and toilet, materials arriving |
| Excavation | Bare ground, an excavator, a spoil heap growing with the pit, a skip |
| Foundations | The slab cast back to front, a mixer lorry; the tower crane goes up |
| Structure | The concrete frame rises a storey at a time (slabs, columns, a core a storey ahead) inside scaffolding; a tower crane from four storeys or 12 m, a mobile crane below that |
| Envelope | The finished building (its model, or the generated one) appears inside the scaffolding |
| Finishing | Scaffolding and crane gone; fit-out and landscaping behind the hoarding |

**Demolition:**

| Phase | What shows |
| --- | --- |
| Strip-out | The building behind hoarding, wrapped in scaffolding and debris netting |
| Take-down | The frame comes down from the top a storey at a time, a long-reach demolition excavator works, the rubble heap grows |
| Clearance | Rubble carted away, basements broken out and the pit filled; then the plot is free |

A site abandoned part-built is demolished from what stands (only cleared
if nothing rose yet) in the share of the time its progress calls for.

Sites are saved with their buildings (section `zoning.buildings`, see
[SAVES.md](SAVES.md)): their start and end times, and for a demolition the
height that stood, so a loaded city's sites carry on at the same stage.

Sites near the camera are heard by day, with cranes and drills
([AUDIO.md](AUDIO.md) "Building sites").

Tower cranes are the only moving part: the jib slews back and forth, the
trolley runs along it and the hook rises and falls. That motion is
presentation only (frame time, no effect on the city). Hoarding,
scaffolding, netting, frame, rubble and the tower crane's lattice mast
(as tall as the building needs) are part of the building chunk meshes;
cabins and plant are the kit models above, instanced, and simply missing
if `core.europe-construction` is not loaded. The crane's top is the
`tower-crane` model, stood on the mast (boxes stand in while it loads or
without the package). `BuildingPresenter` moves its parts itself, by
their glTF nodes, declared in `[animation]` with the `use` driver so that
anything else drawing the model shows it at rest: `slewing` (the whole
top, turned about its node's origin, the mast's axis), `carriage` (inside
it: the trolley, run along the jib's +Z), `rope` (inside the carriage:
modelled 1 m long down from its node, stretched to the hook's depth) and
`hook` (inside the carriage, at the ropes' foot). Its `[animation-points]`
say where the axis is (`mast`), where the trolley is drawn (`trolley`) and
the furthest it runs (`jib-tip`), so a replacement model can have another
jib.

Code: `Core/Zoning/SiteStages.cs` (phases, what each shows, demolition
days), `UnderDemolition` in `Core/Zoning/Building.cs`,
`BuildingPlacement.Demolish` and `ConstructionSystem` in
`Simulation/Zoning/ZoningSystems.cs`, and `BuildingPresenter` /
`BuildingMeshBuilder.AddSite` in `Presentation/Buildings`. Tests:
`SiteStagesTests` (plain .NET) and `ZoningTests`.

## Asset animations

Assets will animate in three kinds. The first exists, and so do the first
moving parts of the second (wheels and doors, below); the rest is designed
here so that the asset format, the simulation and the view leave room for
it. All three follow the same rules: driven by
simulation state (never by chance in the view), so every player sees the
same city; cheap enough for thousands of buildings (state changes rebuild a
mesh or swap a material, per-frame motion only for a few nearby objects);
and optional for asset makers, with a generic fallback the game draws for
any asset.

**Lifecycle** (built, above): building and demolition sites. A community
asset gets them for free; later an asset may ship its own site stages
(for example a timber frame instead of concrete).

**Living** (planned): what an asset does while it is in use.

- Chimney smoke and steam (industry, heating plants), heat shimmer.
- Turning parts: fans, wind turbines, port and site cranes, a water wheel
  (vehicle wheels and doors are built: see Moving parts).
- Doors and roller shutters opening with opening hours, barriers at car
  parks, level crossings.
- Lit windows and signs by time of day and occupancy, from the
  simulation's hours (see [SKY.md](SKY.md)). Built for windows: on a
  building, materials named `window`, `glass`, `window_*` or `glass_*`
  light up at night, each window box on its own (no mask or UVs needed).
  Shop signs are materials named `fascia_*` (built, none in the base
  game's models yet); per-building occupancy is not in yet.
- Flags and awnings in the wind, trees swaying, fountains running,
  following the weather.
- Seasonal looks: leaves turning and falling, snow on roofs (with the
  weather's snow cover). Built (#387): see "Seasonal looks" below.

**Moving parts** (built): any model can have parts that move, found by
the name of their glTF node, so a model made in Blender only needs its
parts named. The part's mesh sits on that node, about the node's origin.

| Node name | Moves | Driven by |
|---|---|---|
| `wheel` (also `wheel.001`, `wheel_front`...) | Turns about its own X axis (the axle) through its origin, forwards as the vehicle goes forwards | The distance the vehicle has travelled; its radius is the mesh's half height |
| `door+z`, `door-z` | Slides by its own depth along +Z or -Z (a door leaf; two leaves make a double door) | Doors open over 1.5 s once a bus, trolleybus or tram has stopped, and are shut by the time it leaves (`ModelMotion.DoorOpening`); a freight wagon's open while the yard works it (#944) |
| `door+y` | Rises its own height (a sectional bay door) | Nothing yet (a fire station's engines leaving, when there is a fire service); shut |
| `door-y` | Comes down its own height (the mesh's height), the mirror of `door+y`: the props under a loading wagon, on both sides (`ModelMotion.LiftBy`) | The doors of the vehicle it belongs to, as `door+z` (#1196) |
| `hinge-x+90`, `hinge-x-75` (a sign and whole degrees from 1 to 360; no sign is +) | Turns about the node's X axis, across the vehicle, through its origin (the hinge line), by the angle in its name times how open the doors are: an end plate, a canopy or a ramp inside. Positive by the right-hand rule about +X as the glTF file has it, so `hinge-x+90` lays a plate standing up (+Y) down along +Z. A name with no angle, 0 or more than 360 does not move (`ModelMotion.HingeDegrees`, `HingeTurn`). Hinges nest (#943): a `hinge-x` node inside another turns with it, about the other's origin, as a knuckle crane's boom does (`AssetModel.Part.HingeParents`) | The doors, as `door+z`, whichever side the platform is on (#1196); a freight wagon's, while the yard works it (`WagonLoads.Working`, #944); a timber lorry's crane or a livestock lorry's ramp, while it loads or unloads (`LorryLoads.CraneWork`, #943, #1365) |
| `hinge-z90` (whole degrees from 1 to 360; a minus turns the other way) | Turns about the node's Z axis, along the vehicle, through its origin by the angle in its name times how open the doors are, its top (+Y) swinging out away from the vehicle's centre line on whichever side the node is, so a plate standing up on its hinge lies down to bridge to the platform; `hinge-z-90` swings a flap hanging below its hinge out and up instead. The side comes from where the node is, so the author need not mind the X the importer negates | The doors, as `door+z`, and only on the platform side, as door leaves (#1196) |
| `leg-l`, `leg-r`, `arm-l`, `arm-r` | Swing about X at the hip or shoulder, left and right in opposite phase, arms against legs | Distance walked, one stride per 1.5 m, scaled by walking speed (`ModelMotion.SwingDegrees`) |
| `pedal-l`, `pedal-r` | A cyclist's legs rise and fall about the hip | Distance ridden, one pedal turn per 4.4 m |
| `swing` | A pendulum about X through its origin (the top bar), 25° each way | The movement clock, while the place is open (7:00 to 21:00) |
| `spin` | Turns about Y, a turn every 3.5 s | The movement clock, while the place is open |
| `gate-left`, `gate-right` | Hinged at the origin, turn 90° about Y, the two leaves opposite ways | Open by day, shut at night (`ModelMotion.PlaceOpen`) |
| `rotor` | Turns about Z (the shaft) through the hub, 12 turns a minute | The movement clock |
| `beam-pump` | A beam pump's walking beam nods about X through its origin (the bearing on the samson post), 18° either way, 8 strokes a minute: its -Z end (the horse's head) goes down as the +Z end goes up | The movement clock, day and night, when declared in `[animation]` parts (`"beam-pump:clock"`); each pump of a model at its own phase, from its node's X (`ModelMotion.PumpPhase`) |
| `pump-crank` | The pump's cranks and counterweights turn about X (the gearbox shaft), a turn a stroke; modelled pointing up (+Y), level towards +Z when the beam is level, at the top as the beam's +Z end is | As `beam-pump` (`"pump-crank:clock"`), at the phase of the beam at the same X |
| `pantograph`, `pantograph-z`, `pantograph+z` | The pantograph's frame on the roof, which stays put; inside it `pan-lower` (the lower arm, its origin at its hinge on the frame), `pan-upper` (the upper arm, its origin at the knee) and `pan-head` (the head, its origin where the upper arm holds it), modelled raised. Away from wires the head comes straight down until the arms lie nearly flat, the knee keeping the side it was modelled on and the arms their lengths (`ModelMotion.FoldPantograph`); they rise and fold over 3 s of game time, eased, each vehicle's own (`ModelMotion.PantographStep`). A pantograph without the three arm nodes stays as modelled. Pictures show it as modelled: raised | Raised only while the vehicle runs under overhead wires (the lane it is on, or stands at). A vehicle with two names them for their end, `-z` at the back and `+z` at the front, and raises only the trailing one: `-z` going forwards, `+z` going backwards, so a train's far end car, drawn turned round, raises its other one (`ModelMotion.PantographRaised`, #919). When a train reverses, the one that trailed folds as the other rises: the view keeps each car's by its place in its run's train (`TrainPantographs`). Declared in `[animation]` parts with the `wire` driver (`"pantograph-z:wire"`); moved the same way when not declared |
| `bogie` | Stays upright on the track while the body above it tilts; it holds its wheels | A tilting train's lean (below) |
| `section-1`, `section-2`..., `bellows-1`... | A body section of an articulated vehicle with everything nested in it, and the bellows between two (#1330): see "Body sections of articulated vehicles" | Where its bogies, axles and joints are on its way |
| `load-25`, `load-50`, `load-75`, `load-100` (any share from 1 to 100; also `load-half`, `load-full`) | A part of the vehicle's load, a layer of logs on a stanchion wagon, a container, a layer of a heap or a car on the other freight wagons (#944): drawn only while the vehicle is at least that full (`ModelMotion.LoadShare`, `LoadShown`); a bare `load` only when full. Pictures and anything that does not know the load draw it full, as modelled | How much the vehicle carries (#939): a freight train's wagons fill one after another with the goods aboard, the first behind the locomotive as it leaves the yard. At a call the goods for the stop come off from the last loaded wagon forwards, then those there go on from the first empty one back, as many wagons at once as the yard has positions for the cargo, each over the seconds a wagon takes there (`WagonLoads`), so the layers leave and appear one by one. A passenger train's cars with load parts (#1196: the Channel Tunnel shuttles' carrier wagons, the vehicles on their decks) show the vehicles aboard by its occupancy, passengers out of capacity, filling the carriers one after another from the leading end and skipping the cars without load parts; at a stop the vehicles drive off over the first half of the stop, the front carrier first, and drive on over the second half, filling from the front again (`CarrierLoads`). On a car shuttle (#1197, wagons with `carries_vehicles`) each carrier shows instead the road vehicles really on it, out of its places, as they drive off and on (`ShuttleRun.Fill`). Not declared in `[animation]` |
| `headlight+z`, `headlight-z`, `taillight+z`, `taillight-z` | Lamps at the +Z or -Z end, white and red (`light_head`, `light_tail` materials, lit day and night, brightest after dark). A lamp not lit is not drawn | The end that leads shows its headlights, the end that trails its tail lights; a reversal swaps them, and the ends where two cars or two coupled units meet stay dark (`ModelMotion.CarLamps`, #932). A vehicle alone shows both: headlights in front, tail lights behind |
| `mirror+z`, `mirror-z` | A cab's rear-view mirror at the +Z or -Z end, hinged at the node's origin on the cab side and modelled folded along the body towards the vehicle's middle. It swings 80° out about its Y axis, away from the body on its side, eased at both ends (`ModelMotion.MirrorDegrees`) | Out on the cab that leads the train, the one showing headlights, and folded on every other cab, the trailing one and those where coupled units meet (`ModelMotion.MirrorTarget`, #941). When a train reverses the old leading cab's fold as the new one's swing out, over 2 s of game time: the view keeps each run's (`TrainMirrors`). A model drawn outside a train, as in pictures, keeps them folded |

`AssetModels.Draw` takes a `ModelPose` (distance travelled, doors open 0
to 1); a model without moving parts draws as before.

**Body tilt** (#932): a rail vehicle with `tilt_max_deg` leans into curves,
the whole model rolling about its length 1.5 m above the rail, except its
wheels, `bogie` nodes and pantographs, which stay upright under the wire.
The lean wanted is 0.65 of the angle that would cancel the sideways pull,
`atan(v² κ / g)`, never more than the car's most. It fades in from 50 to
80 km/h, so a train stays upright in stations and on slow track, and it
moves at most 4° a second (`BodyTilt.TargetDegrees`, `BodyTilt.Step`). Each
car leans by the curve under it, measured between its two ends
(`BodyTilt.Curvature`), and keeps its own lean from frame to frame
(`TrainTilt`). These figures are estimates, near those of the hydraulic
tilting trains of the 1990s.

**Formations and couplers** (#932): `formation` names the cars between a
unit's end cars when they are not all one model. With two end cars, the
back half of the formation is drawn turned round
(`TransitVehicleCatalog.FormationCarTurned`), as the real cars face the
unit's nearer end; the line's length, seats and masses add up each car.
A car with `articulated = true` (#941) is drawn with both its ends on the
track, turned along the chord between them (`CarPlacement`), so the cars
of an articulated unit meet end to end on curves over the bogies they
share; any other car is drawn as before, turned the way the track points
at its front.
A coach that no train names as its `middle_car` or in its `formation` would
be offered as a train without a locomotive, so every shipped coach is named
by one (#1574; `ShippedCouplersTests`): the Middle East's sleeper coaches
run three at the back of `me-intercity-loco`'s train, behind six day coaches.
`coupler` names a coupler type: two units couple when they name the same
type (case aside), and a unit that names none couples only with its own
model (`Couplers.CanCouple`). `max_units` says how many units may run
together; running them coupled is #933.

**Couplers** (#1571): the shipped rail vehicles take their `coupler` from
one table, `Tools/assets/vehicle_couplers.py`, which gives the source of
each or marks it an estimate. The name decides which different models run
as one train, so it is a type from the list below only where such units
really run together, and otherwise the type and a family
(`scharfenberg-10-de-s-bahn-emu`): the same coupler, but it works in
multiple with its own kind only. A mod's unit meant to run with a shipped
one takes that one's whole name. The names several shipped units share are
`scharfenberg-10` (the two lengths of the RER NG; the Portuguese
articulated and double-deck units, though no source says those two mix), `scharfenberg-cr400` (CR400AF with
CR400BF, eight cars each) and `uic-screw` (the Portuguese and Spanish
intercity locomotives). A matching name is not enough: units of
different kinds of train, gauges or energy never couple, nor units
with no power system in common
(`TransitVehicleCatalog.MixRefusal`). Wagons and freight locomotives name
their railway's plain type; the cars inside a unit name none, and neither
does a vehicle whose coupler was not found, which couples with its own
model only. Street trams do not couple on lines yet, and all but the
tram-train name none. `ShippedCouplersTests` keeps the names to the list
and the mixed trains to the ones meant.

| Coupler type | What it is |
|---|---|
| `uic-screw` | side buffers, hook and screw coupling (UIC, British, Irish) |
| `unilink` | an SA-3 head that also takes a screw coupling (Finnish locomotives) |
| `sa-3` | the Willison-type automatic coupler of the 1520 mm railways |
| `aar-knuckle` | the Janney or AAR knuckle coupler |
| `aar-tightlock` | the AAR type H knuckle without slack, for passenger stock |
| `buckeye` | the British drop-head knuckle coupler |
| `scharfenberg` | a Scharfenberg-type automatic coupler, its head type not found |
| `scharfenberg-10` | the Scharfenberg type 10 head, main-line units |
| `scharfenberg-330` | the Scharfenberg type 330 head, light rail |
| `dellner` | a Dellner automatic coupler, its head type not found |
| `dellner-10` | a Dellner coupler with the type 10 head |
| `schwab` | the Schwab FK automatic coupler (Switzerland) |
| `bsi` | the BSI automatic coupler (British diesel units) |
| `shibata` | the Shibata close coupler (Japan, Korea) |
| `tomlinson` | the Tomlinson automatic coupler (metros, electric units) |
| `wabco-n` | the WABCO N-type pin-and-cup coupler |
| `abc` | the automatic buffing contact coupler (narrow gauge) |
| `centre-buffer` | one central buffer with a hook, chain or link (narrow gauge) |
| `pendolino` | the tilting trains' own (a family name: no source names the type) |

`max_units` counts whole trains of `train_cars`, and a line couples four at
most. Many shipped files still have the number of cars there, from before
lines ran coupled units, so the game couples more of those units than the
real railways do. `python Tools/assets/vehicle_couplers.py` lists them with
the real count. They stay for now: a saved line that runs more units than
its model's limit loses its train when the game loads.

The traffic view keeps
an odometer per vehicle for its wheels and draws buses and trams standing
at a stop, where they used to vanish while they dwelt. In
`core.europe-vehicles` every wheel turns (a lighter cross on each face
shows it) and the buses, trolleybuses, trams, metro and commuter cars have
sliding doors, flush with the side so the vehicles keep their legal width;
bus doors are on the right-hand side (-x in the generator, glTF), for
driving on the right. The generator refuses a door whose leaves would open
beyond the body. The electric rail vehicles of `core.europe-vehicles` and
of the rolling stock packs by country have their pantographs as moving
parts, declared with the `wire` driver. `-osmotiondemo` shows them all at
rest and moving, the moving row under wires.
Trains open their doors at their stops on the side of the platform laid beside
them (one side, or both where platforms stand on both sides; an island platform
is on the inner side of each of its two tracks). Only where no platform is
known (an underground station, or track with no platform laid) do they guess:
the outer side of a double track, both sides on a single track.
Named in `core.europe-ports`, `-airports` and `-railways`: `boom`, `jib`,
`ramp`, `barrier` (hinge about the horizontal axis through the origin,
positive raises the tip), `slew` and `vane` (turn about Y), `trolley`
(slides along its boom; nested inside it) and `door+x`, `door-x` (slide
their own width along X). The port cranes' `boom`, `trolley`, `slew` and
`jib` move (see "Port cranes" below), and the level crossing's `barrier`
does at the game's own level crossings (drawn on their roads, not as a
placed model; see `core.europe-railways` above); the others are not moved yet.
Wind-driven parts (`vane`, `windsock`, flags, turbine rotors, windmill
sails) move when an asset declares them with the `wind` driver: see
"Wind-driven parts" below.

**Degradation**: what happens to an asset. Ageing and neglect (issue
#389), fire and flood (issue #391) are drawn.

- **Fire:** smoke and flames while a fire burns, then scorch marks, and a
  burnt-out shell if it is lost; renovation or rebuilding removes them.
  Done (`Core/Assets/DamageMarks.cs`, `Presentation/Buildings/DamageView.cs`,
  `Presentation/Assets/WeatheredMaterials.cs`, shader
  `Resources/Shaders/Flame.shader`), from the fire service's record
  (issue #288, docs/design/SERVICES.md "Fire": `BuildingFire`, its `State`
  and, while burning, `IntensityPercent`). While it burns, upright tongues
  of flame (additive, so they glow by day and night) flicker over its roof
  from one point on a house to five on a big block, taller and brighter the
  fiercer the fire, and thick dark smoke (`DamageMarks.FireSmoke`, drawn
  by the plume view like chimney smoke) rises and drifts on the wind.
  Once the fire has done a quarter of its damage, and after it is out,
  every material is blackened towards soot and dulled (scorched); a
  burnt-out shell is charred nearly black, its glass black (empty
  window holes), with no lit windows, lamps or signs. Like wear, the
  marks are copies of the materials, so alike buildings still draw in
  one batch. The flames follow the movement clock and the fire's
  intensity, never chance.
- **Flood:** from the flood damage record (issue #241,
  `FloodDamageSession`, `FloodDamageRecord`): while water stands in the
  building its walls are dark and wet up to the water line; once it has
  gone, mud and stains up to a darker tide line stay until the repair
  ends. The line stands at the deepest water the flood reached inside
  plus the doorstep (`FloodDamage.DoorstepMm`), never above the walls'
  top. Drawn as a band round the footprint's rectangle, a few centimetres
  proud of the walls (on a model narrower than its footprint, or a
  building with a cut outline, the band follows the rectangle).
- **Disasters (#360):** a building with a damage record
  (`CityDamage`, docs/design/DISASTERS.md "Damage") shows it until it is
  repaired: fire among the causes scorches it (a shell once destroyed),
  water leaves stains and a tide line higher the worse the damage
  (`DamageMarks.WithDisaster`); the worse of these and the building's
  own fire and flood marks shows. The view reads the records through
  `DamageView.Disasters` (by default `DisasterDamage.City`).
- An asset without `fire` in its `degradation` list is never scorched,
  without `flood` never stained; the flames and smoke of a fire burning
  now always show, since they are the event, not a mark.
  **Later:** a model's own `state:burnt` meshes, collapsed roofs and
  floors, smouldering after the fire, embers at night, firefighters'
  water jets, and mud on the pavement round a flooded building.
- **Ageing and weathering:** dirt and faded paint growing with the
  building's condition (`BuildingCondition`, which falls with age, vacancy
  and poor land; docs/design/LAND.md); renovation resets it. Done
  (`Core/Assets/Weathering.cs`, `Presentation/Assets/WeatheredMaterials.cs`):
  as new from 60 % up, then three steps of grime, at worn (below 60 %),
  derelict (below 30 %) and near the bottom (below 10 %). Each step fades
  every material towards its own grey and towards a sooty grey-brown, and
  dulls its shine, as a weathered copy of the material, so alike buildings
  still draw in one batch; works on package models and on the game's own
  building boxes alike. Lamps and signs keep their glow while lived in.
  **Later:** moss, patina on copper, rust on steel and streaks by texture
  (a weathering shader with per-instance amounts).
- **Neglect and abandonment:** an abandoned building's windows and shop
  front are boarded up (window glass, named as for lit windows, drawn as
  plywood), it looks at least derelict, and nothing in it lights up at
  night: no lit windows, lamps or signs (aviation beacons stay on). Done
  (same files). **Later:** graffiti, broken glass, an overgrown garden and
  finally a derelict shell.

An asset's `degradation` list (below) picks what it shows: without
`ageing` it stays clean, without `neglect` it is never boarded up. Windows
still go dark when nobody is inside, since that is not damage.

### Animation keys in asset.toml

An asset declares its living animations and damage states in two tables
of `asset.toml`. The game reads and writes them (`AssetAnimation`), the
asset checks look them over and the asset editor edits them; each effect
is drawn by its own view, which is not built yet for most of them (see
below). TOML in asset files has one level of tables, so the points are a
table of their own, `[animation-points]`, not `[animation.points]`.

```toml
[animation]
living = ["smoke:chimney-1", "steam:vent", "water:basin:hours"]  # effect:point[:driver]
parts = ["vane:wind", "shutter:hours", "boom:use", "leaves:season"]  # glTF node:driver
degradation = ["fire", "flood", "ageing"]  # damage states it shows; leave out for all, [] for none

[animation-points]
chimney-1 = [22.52, 38.6, -12.0]  # metres from the model's origin, model axes (+Y up, front +Z)
vent = [-4.0, 12.5, 3.0]
basin = [0.0, 0.6, 0.0]
```

- **`living`**: effects that come from a named point: `smoke`, `steam`,
  `water` (a fountain's jet, a weir) and `shimmer` (heat haze). Each names a
  key of `[animation-points]`, and may name a driver; without one, water
  runs in opening hours and the rest while the building is in use.
- **`parts`**: moving parts, the glTF node of that name (matched like
  moving parts below: `vane` also moves `vane.001` and `vane_left`) and the
  driver that moves it. A node with a built-in motion (`door+y`, `gate-left`,
  `swing`, `rotor`...) takes the driver's value as how open or how active
  it is; any other name (a vane, a shutter, a boom, a tree's crown) is
  moved by whatever its effect registers (`AnimatedParts.Register`) and
  stays still until then.
- **`degradation`**: the generic damage states it shows: `fire`, `flood`,
  `ageing`, `neglect`. Leave it out for all of them; `[]` for none (a
  monument kept pristine).

Drivers, each a value from 0 to 1 read from the simulation
(`AnimationInputs`), never from chance in the view:

| Driver | Value | For |
|---|---|---|
| `clock` | always 1; the movement clock gives the phase | sails, fans, a water wheel |
| `wind` | wind strength, calm to a gale | flags, windsocks, vanes, wind turbines, trees swaying (#383, #386) |
| `use` | how much the building is in use (occupancy, a plant working) | smoke and steam (#382), port and site cranes |
| `time` | the time of day, midnight to midnight | signs, clocks |
| `hours` | open (1) or shut (0), easing over two minutes at opening and closing; a building with a firm in it keeps that firm's hours, anything else 7:00 to 21:00 | shutters and doors (#384), barriers, fountains (#386) |
| `season` | the time of year from 1 January (half a year on south of the equator) | leaves turning, snow (#387) |
| `bridge` | how open the movable bridge the model stands for is, shut (0) to open (1), each instance its own | bascule leaves, swing and lift spans (#39) |
| `wire` | how far the vehicle's pantographs are up (under wires, eased over 3 s) and which way it goes, each car its own, kept across frames by its place in its run's train so a reversal folds one and raises the other (`TrainPantographs`; `ModelPose.PantographUp`, `PantographUpPlusZ`, `PantographUpMinusZ`) | pantographs (#919) |

Unknown effects, drivers and damage states still load (a package made for
a newer game keeps working) and are written back as they were; the checks
warn about them, refuse an effect whose point is missing, and warn about a
part the model has no node for, a point outside the model, or a part listed
twice. In the editor's Animation section each key is a text box, one entry
per line (points as `name = x, y, z`; damage states as a list, empty for
all, `none` for none).

**Shutters and opening hours** (issue #384). A building's `hours` driver
comes from the real opening hours of the firm working in it
(`SiteOpenHours`, built from `EconomyWorld.Firms` and rebuilt once a
calendar day and whenever a firm is founded; with several firms, the most
open one); a building with no firm, a placed prop or a park keeps the
generic table (`ModelMotion.PlaceOpen`). It eases over two calendar
minutes (`SiteOpenHours.EaseMs`), and a firm an outage shuts today stays
shut. `BuildingPresenter` gives each model its premises
(`FirmSiteSlot`) only when the asset declares something driven by `hours`
(`Shutters.SiteFor`), and `Shutters.PoseFor` sets the driver. Parts named
`shutter` (`shutter.001`, `shutter_left`...) have a built-in mover: model
the shutter down (shut), with its node's origin at its top edge under the
roller box; open, it rolls up into the box (scaled towards the origin,
leaving 4 % showing), and comes down again at closing:

```toml
[animation]
parts = ["shutter:hours", "door+z:hours"]
```

Lit shop windows and signs can read the same value with
`Shutters.OpenNow(siteId, calendarMs, fallback)`; the window glow is still
drawn for every building at once (one material per use), so per-building
shop lights are left for when the glow takes a per-instance value.

**The runtime hook.** `ModelPose` carries the drivers' values
(`ModelPose.Drivers`; `ModelPose.Standing` fills them from the calendar,
with the wind's strength from the weather (`WindField.Now`) and every
building in use until buildings have occupancy; a view passes its own with
`WithDrivers`).
`AssetModels` marks each mesh under a declared part with its driver, and
`AnimatedParts.Move` turns the value into the part's motion when it is
drawn. `AnimatedParts.Effects` lists an asset's effects for a pose, each
with its point in the world and its strength, for the smoke, steam and
water views to draw. A declared part nested in another declared part (a
jib inside its slew) also keeps that outer part's name and node frame
(`AssetModel.Part.OuterNode`, `OuterPivot`), so a view can move it with
its outer part; the crane view does. Still to do, in its own issue: damage
states (#389).

**Port cranes** (#390). Cranes declare their moving parts with the `use`
driver, and move while ships are worked (`CraneParts`, called by
`AssetModels.Draw` with the instance's world matrix; the arithmetic is
`CraneMotion`, pure and tested in plain .NET):

```toml
[animation]
parts = ["boom:use", "trolley:use"]  # container crane; a harbour crane: ["slew:use", "jib:use"]
```

| Node name | Moves |
|---|---|
| `boom` | A container crane's boom, modelled level, hinged at its node's origin: raised 80° when the crane is idle, lowered as work starts |
| `trolley` | Along its boom's +Z (model it 18 m out from the hinge), only once the boom is down: out over the ship to a row across its beam (6 to 30 m from the hinge), a pause to pick up the box, back over a lane under the portal (8 to 24 m behind the hinge), a pause to set it down, about 72 s a move, a different row and lane each time; at the end of work it parks 6 m behind the hinge, on the fixed backreach, before the boom rises |
| `slew` | A harbour crane's superstructure, about Y through its origin: from the ship (the jib out over a hatch, within 20° of as drawn) to the quay behind it (150° to 200°) and back, about 90 s a lift; idle, parked at 90° (along the quay) |
| `jib` | Luffs about X at its foot (model it at 50°): out to 28° to 45° over the ship, in to 55° to 70° over the quay, raised to 80° when idle; inside a `slew`, it turns with it |

How hard a crane works (0 idle to 1) is its driver, or what the port says
for the place it stands (`CraneParts.Source`, a callback from world x, z
to the work there: whether a ship is being worked at that berth; set by
the ports of issue #213). Until a source knows, a crane drawn with `ModelPose.Standing`
works all the time, like every building is in use. The value eases over 40
seconds of the movement clock (`CraneMotion.Ease`), so a ship berthing
brings the boom down and then starts the trolley, and its sailing parks the
trolley and raises the boom. Each crane has its own phase and a slightly
different cycle from where it stands, so cranes along a quay do not move in
step. Like the other moving parts they follow the movement clock: still
while paused, quicker at high speed. Presentation only: nothing is saved.
Not yet: the hoist (the spreader and hook keep their height; they would
need a node of their own), containers carried, the crane travelling along
its rails, and the trolley passing through the portal beam over the
waterside legs (the base model has no gap for it).

**Wind-driven parts** (#383). Parts declared with the `wind` driver whose
node is named below move with the weather's wind (`WindParts`, called by
`AssetModels.Draw` with the instance's world matrix, since they need the
wind's direction in the model). Model them as if the wind blew from the
front (+Z in glTF): a vane's arrow and a rotor's face point +Z, a flag or
windsock streams towards -Z from its node's origin (the pole or ring).

| Node name | Moves |
|---|---|
| `vane`, `weathervane` | Turns about Y through its origin to point into the wind |
| `windsock` | Turns downwind about its origin; hangs down in a calm (80°), straight out from a fresh breeze (about 7 m/s), swinging a little |
| `flag`, `banner`, `pennant` | Like a windsock, and flaps: wide and lazy in a light wind, quick and tight in a strong one |
| `awning` | Ripples a few degrees about X (its hinge) |
| `bunting` | A string of flags hung between two points (prayer flags, garlands): swings about the line between them, leaning up to 50° with the wind across it, and flutters, each string of a model at its own phase. Its node is turned (glTF `rotation`) so that X runs from one end to the other and Y up; strings of one shape can share a mesh |
| `sail` | A boat's or a shade sail: luffs a few degrees about Y (its mast) |
| `rotor`, `blades` | A wind turbine's: turns into the wind about the model's vertical axis through its origin (the tower), and about its own Z by the wind at an 80 m hub: still below 3 m/s, up to 15 turns a minute from 12 m/s, feathered (still) from 25 m/s |
| `sails` | A windmill's: faces the wind like a rotor; still in a calm, 4 to 15 turns a minute, furled in a gale |
| `nacelle`, `cap` | A turbine's or windmill's head: turns into the wind about the tower, like the rotor |

A `rotor` with any other driver keeps the built-in 12 turns a minute.
Any other node with the `wind` driver (a tree's crown) sways like a tree
(below) unless a view registers a mover for its name with
`AnimatedParts.Register`; a view that registers one of the names above
takes it over too. The direction eases over about four seconds of the
movement clock; rotor angles and flapping are summed frame by frame, so a
change of wind never jumps a blade, and each instance is offset by where it
stands so a wind farm does not turn in step. All of it reads the weather
only (`WindField`, see [SKY.md](SKY.md)); nothing is saved or fed back.
Not yet: real cloth (flags are rigid and turn as a whole).

**Trees swaying** (#386). Trees bend in the wind as a whole, a cheap
transform sway: a shear about the model's origin (its foot), so the trunk
stays planted, the top moves most, and it costs one matrix per instance
with GPU instancing kept (`WindSway`, from `AssetModels.Draw`; the
arithmetic is `LivingMotion.Sway`). A prop is a tree when its id is `tree`
or starts `tree-`, or its icon is `trees`, `tree-pine`, `tree-deciduous`,
`tree-palm` or `palmtree`, and it declares no `[animation]` parts: it needs
no key in asset.toml. A tree that declares parts sways only the parts it
gives the `wind` driver (`parts = ["crown:wind"]`), bent about the model's
origin as if the whole tree leant. Still in a calm; a gentle to-and-fro in
a breeze; a steady lean downwind (about 0.5 m at the top of a 16 m tree)
with a stronger sway in a gale; slow gusts swell and fade it. The strength
is the pose's `wind` driver, the direction the weather's
(`WindField.Now`). Gusts cross the city downwind at 7 m/s and every tree
has a small delay of its own from where it stands, so a row of trees ripples
rather than moving in step. Vertex sway in a shader (leaves fluttering,
branches bending separately) would need the trees' own material, and is
not done.

**Fountains** (#386). Every `water` effect of an asset drawn through
`AssetModels.Draw` throws a jet of drops from its point (`FountainView`,
drops from `LivingMotion.JetDrop`): up to 1.8 m above the nozzle, falling
back 0.9 m below it in a ring within a metre, each of its 48 drops on its
own phase of the arc, so the jet is a steady stream. The driver's value
(`hours` by default: 7:00 to 21:00 for a placed prop, easing at opening
and closing) makes it lower and thinner as it starts and stops, and off
while shut; the wind blows the water downwind. Drops are small lit
octahedra, instanced, worked out from the movement clock each frame, so
nothing is kept or saved; they are drawn within 700 m of the camera, at
most 12,000 a frame, nearest jets first. Both base-game fountains
(core.europe-city and core.europe-parks) declare one:

```toml
[animation]
living = ["water:jet:hours"]

[animation-points]
jet = [0.0, 2.6, 0.0]  # the nozzle, metres from the model's origin
```

Not yet: a weir's sheet of water, ripples on the basin, splash sound.

**Smoke and steam** (#382). Every `smoke` and `steam` effect of an asset
drawn through `AssetModels.Draw` with a pose gives off a plume of soft,
camera-facing puffs (`PlumeView`, shader `Resources/Shaders/Plume`). Each
puff's place in its life comes from the movement clock and a seed fixed by
the point's position (`Plumes.At`), so nothing is kept between frames,
saved or pooled, and neighbouring chimneys puff out of step. Smoke is grey,
slow and lingers about ten seconds; steam is white, rises faster and clears
in six. The driver (`use` by default) thins the plume: at 0 nothing shows,
weakly used buildings let out fewer, fainter puffs. The wind
(`WindField.Now`, with its gusts and veering) carries the puffs downwind,
further and laid lower the stronger it blows; in a calm they drift
slowly south. Plumes show in full within 700 m of the
camera and fade out by 2.6 km; at most 6,000 puffs are drawn a frame,
nearest plumes first. Shimmer (heat haze) is not drawn yet. Like the
other moving parts, plumes follow the movement clock, so they stop while
the game is paused and hurry at high speed.

A model may also carry glTF animations or extra meshes named after a
state (`state:burnt`, `state:derelict`) for makers who want their own; the
game would use the generic effect where an asset has none (not read
yet). The generic effects read per-building state that the simulation
keeps: the fire record (`BuildingFire`, issue #288), the flood damage
record (issue #241), disaster damage records (#360), the condition and
vacancy (`BuildingCondition`).

### Aliases: an asset renamed or moved

`aliases` lists the full ids an asset had before (#962); an id alone is one of its own package:

```toml
id = "bench"
aliases = ["core.europe-starter/bench", "park-bench"]
```

A saved game that holds an old id loads this asset, and keeps the new id from then on
(`AssetCatalog.Canonical`). Anything that names the old id finds it too. An asset's aliases come before
its package's `replaces`, so one asset of a replaced package can go to another name. An alias
that is still the id of a loaded asset, or that an earlier asset already has, is refused: the
catalogue reports it when content loads.

### Region looks

An asset can be drawn differently where its region is home (#962), without being another asset:

```toml
id = "lamp-japan"
look_of = "core.europe-starter/street-lamp-column"   # or an id in this package
region = "east-asia"       # or regions = ["east-asia", "south-east-asia"]
countries = ["JP"]         # optional: only in these countries (the map's, else the ruleset's)
```

Where the region is home, everything that draws the base asset draws the look's model, and the
menus show the look's picture. Saves and the simulation keep the base asset and never see the
look: its size, capacity, price and dates are the base's. So **draw a look in the base's frame**:
the same origin, facing and footprint, and close to its height. Lamps and animated parts are the look's own.

- **Home regions** are the map's place, else the ruleset's. Regions a sandbox player adds change no
  look, and on an invented map where every region is home the base is drawn.
- **Which look.** One that names the game's country, else one for the whole region; the first in load order
  of several. With two home regions (Turkey, Cyprus) the region of
  the kit in force goes first, then the order of the world regions.
- A look is never offered in the menus, grown, bought or placed by itself.
- A look whose model cannot be loaded leaves the base drawn. A look of a look, of an asset of another type, or of
  an asset that is not loaded is reported and never drawn.
- **Seasons** (below) are the look's own: a look with no seasonal variants stays the same all year.
  A variant names the look in `variant_of`.
- An asset with a left-hand version (`-lh`) is two assets, so each needs a look of its own.

`RegionLooks` (Core) holds which looks are shown, and `AssetModels` asks it.

### Seasonal looks

Trees (or any asset) can change with the time of year (#387). Each look
is an asset of its own, with its own model, that names the asset it is a
look of and the season it is for:

```toml
id = "tree-lime-autumn"
season = "autumn"          # spring, summer, autumn or winter
variant_of = "tree-lime"   # an id in this package, or a full id: "core.europe-starter/tree-birch"
```

Placed, the base asset (`tree-lime`) is drawn as the look for the day; a
season with no look shows the base itself (the summer look, unless a
variant claims summer), so an evergreen needs none and a lime with no
blossom stays in leaf in spring. The looks are not offered in the menus
(`AssetCatalog.Props` leaves them out; `AssetCatalog.Seasons` maps each
base to its looks), but a saved game that placed one keeps it, and it
turns with the seasons too. A look whose base is not loaded, or whose
season the game does not know, is an ordinary asset; the checks warn about
a `season` without `variant_of` and the other way round.

When each look shows (`SeasonalLooks.LookOn`) follows a deciduous tree in
temperate Europe, not the astronomical seasons: bare from mid-November to
the end of March, in blossom in April, in leaf from May, turning in
October, half a year on south of the equator. The map's climate moves
these dates by about 2.5 days a degree of its coldest month's mean above
3 °C (`ClimateShiftDays`: Lisbon's trees are bare three weeks less, Oslo's
a fortnight and more longer), a tropical climate (coldest month 18 °C or
more) keeps the summer look, and each tree is up to six days early or late
by where it stands, so a park turns over a fortnight. The view reads the
day the sky shows, so photo mode's day of the year changes the trees as
well. Presentation only (`SeasonalModels.Pick`, called by
`AssetModels.Draw`): nothing is saved, and the simulation never sees which
look is drawn. A look's model loads the first time it is wanted; until it
is ready the tree keeps the look it had.

**Snow on roofs.** While snow lies (the weather's snow cover, as on the
terrain, patchy where it is thin) or a model stands above the snow line,
snow is drawn over every upward face of buildings, props and trees, roofs
up to about 55°, by the `SnowCover` shader (`Resources/Shaders`), the same
mesh drawn again blended on top. Walls, glass, water, lamps, cut-out
materials, vehicles and people get none. It costs nothing without snow:
the overlay is not drawn at all. An asset needs nothing for it. Not yet:
snow as its own look of a model (`state:snow`), icicles, and snow that
melts off heated roofs first.

## The manifest and achievements

The editor writes `manifest.toml` through `ModManifestDraft`, and validates
it by reading it back with the game's `ModManifest.Parse`. It sets
`kind = ["assets"]`.

There is no achievements flag in a manifest, by design ([MODDING.md](MODDING.md)):
each achievement declares which kinds of packages it allows. The editor
says so next to the trophy icon: an asset package counts for every
achievement that allows asset packages.

## Code

| File | What |
| --- | --- |
| `Core/Assets/AssetDefinition.cs` | The schema, `Parse`, `ToToml`, `ReadAll(package)` |
| `Core/Assets/AssetCatalog.cs` | The assets of a game's packages, keys and lookups |
| `Core/Assets/AssetAvailability.cs` | What the calendar offers on a date (`available`, `discontinued`), and the hook for override rules |
| `Core/Assets/AssetDateOverrides.cs` | Overriding dates: policy, cheat, scenario, mod and achievement overrides, who may say what, their order and lifecycle |
| `Core/Zoning/PackBuildings.cs` | Which models fit a plot, and the building they make |
| `Simulation/Assets/PlacedAssets.cs` | Hand-placed props: component, add and remove, save section |
| `Commands/AssetCommands.cs` | `PlaceAssetsCommand`, `RemovePlacedAssetsCommand`, `ClearPlacedAssetsCommand` |
| `Presentation/Assets/AssetModels.cs` | Loading models from packages and drawing them, instanced, in batches of one 256 m map chunk each, skipping batches out of every camera's view (with room for their shadows); `ModelSet` keeps the still parts of instances that stand for many frames in cached batches and poses only the moving parts each frame (#555) |
| `Tests/EditMode/CoreAssetUseTests.cs` | Every core asset is used (grown, chosen by its tables, named by code or content), says `props_menu = true`, or is listed as found by a prefix or not placed yet (#436, #1476) |
| `Presentation/Assets/PlacedAssetPresenter.cs` | Draws the placed props |
| `Presentation/Tools/PropTool.cs`, `UI/Hud/PropsHud.cs` | The props tool, its menu and console commands |
| `Core/Assets/ForestBrush.cs`, `RunPieces.cs`, `PlacedGroup.cs` | The forest brush's scatter and thinning, fences laid end to end, and copies that turn and mirror (Unity-free, tested in .NET) |
| `Tests/EditMode/AssetCatalogTests.cs`, `PackAssetsInGameTests.cs` | The catalog, fitting models to plots, placing and saving props |
| `Core/Assets/GltfInfo.cs` | Size, triangles, files and extensions of a `.glb`/`.gltf` without loading it; throws only `FormatException`, and walks the nodes with an explicit stack and a budget of `MaxVisits` (200,000) nodes and parts, so repeated children or a 100,000-node chain neither hang nor overflow (`Tests/EditMode/ParserFuzzTests.cs`) |
| `Core/Assets/JsonLite.cs` | The JSON reader `GltfInfo` uses |
| `Core/Assets/AssetChecks.cs` | The checks above |
| `Core/Assets/AssetAnimation.cs` | `[animation]` and `[animation-points]`: effects, driven parts, points, damage states; the drivers' values (`AnimationInputs`) |
| `Presentation/Assets/AnimatedParts.cs` | The runtime hook: moves a declared part by its driver, lists effects to draw, movers that effects register |
| `Core/Assets/CraneMotion.cs` | Port cranes at work: boom, trolley, slew and jib from the work, the clock and the crane's phase; easing the work |
| `Presentation/Assets/CraneParts.cs` | Poses the cranes' parts when drawn; the port's hook for whether a ship is being worked (`Source`) |
| `Tests/EditMode/CraneMotionTests.cs` | The cranes' arithmetic and the base game's cranes declaring their parts (plain .NET) |
| `Core/Assets/Plumes.cs` | Smoke and steam plumes: each puff's place, size and opacity from the clock, use and wind; fading with distance |
| `Presentation/Assets/PlumeView.cs` | Draws the plumes of the assets drawn this frame, instanced (`Resources/Shaders/Plume.shader`) |
| `Tests/EditMode/PlumesTests.cs` | The plumes' arithmetic (plain .NET) |
| `Tests/EditMode/AssetAnimationTests.cs` | Reading, writing, checking and editing the animation keys; the drivers' values |
| `Core/Assets/VehicleSpec.cs` | Vehicle performance, capacity detail, energy, emissions and costs; defaults by role |
| `Core/Assets/VehicleEconomics.cs` | Integer value, maintenance, wear, failure odds, energy and dwell of a vehicle |
| `Core/Assets/AssetPackageFolder.cs` | Import a model, read and write a package folder, check, pack |
| `Core/Modding/ModManifestDraft.cs`, `TomlWriter.cs` | Writing manifests and TOML the game reads |
| `AssetEditor/AssetEditorApp.cs` | The editor's screens |
| `AssetEditor/AssetPreview.cs` | The 3D view (glTFast) |
| `AssetEditor/FileBrowser.cs` | File and folder picker |
| `Editor/AssetEditorBuild.cs` | Scene and the Windows, Linux and macOS player builds |
| `Core/Assets/AssetEditorPlatform.cs` | What differs per system: build paths, Documents, the file browser's top folders, the game's data folder |
| `Tests/EditMode/AssetEditorTests.cs` | Schema, measuring, checks and packing |
| `Tests/EditMode/AssetEditorPlatformTests.cs` | The per-system rules (plain .NET) |
| `Tests/EditMode/EuropeStarterPackTests.cs` | The base game's starter assets pass every check |
| `Tests/EditMode/EuropeVehiclesPackTests.cs` | The base game's vehicles pass every check and have plausible figures |
| `Tests/EditMode/CountryVehiclesPackTests.cs` | The rolling stock packs by country pass every check, carry their route figures and run on lines as whole trains |
| `Tests/EditMode/BasePackDatesTests.cs` | The base packs' dates leave every zone, row place (in each zone of attached buildings, by the game's fit test) and vehicle role offered on the default start date |
| `Tests/EditMode/VehicleSpecTests.cs` | Vehicle tables, defaults, checks and the ageing arithmetic |
| `Tests/EditMode/EuropeCityPackTests.cs` | The city assets and the site kit pass every check |
| `Core/Zoning/SiteStages.cs` | The stages of building and demolition sites |
| `Tests/EditMode/SiteStagesTests.cs` | Site stages and demolition days (plain .NET) |
| `Core/Assets/AssetLandmark.cs` | `AssetLocation` (real-world position, projection onto a map) and `BroadcastSpec` (TV, radio and mobile services, radio horizon) |
| `UI/GameFlow.cs` | `PlaceRealWorldAssets`: a new game on a real map places the landmarks that stand on it |
| `Tests/EditMode/LandmarksPackTests.cs` | The Portuguese landmarks, unique placement data, locations, coverage and their checks |
| `Tools/assets/` | The generators of `core.europe-starter`, `core.festive`, `core.europe-vehicles`, `core.europe-city`, `core.europe-construction`, `core.europe-signs`, `core.europe-utilities`, `core.europe-blocks`, `core.europe-transit`, `core.europe-catenary`, `core.europe-underground`, `core.europe-people`, `core.europe-services`, `core.europe-parks`, `core.style-rewards`, `core.europe-waste`, `core.europe-workplaces`, `core.europe-ports`, `core.europe-airports`, `core.vehicles-airport`, `core.europe-railways`, `core.europe-landmarks`, `core.landmarks-portugal`, `core.landmarks-uk`, `core.landmarks-spain`, `core.landmarks-france`, `core.landmarks-germany`, `core.landmarks-mediterranean`, `core.landmarks-central-europe`, `core.landmarks-north-europe`, `core.landmarks-east-europe`, `core.nature` and the world landmark packs (`landmarks_us.py` to `landmarks_oceania.py`, with `landmarks_caribbean.py`, `landmarks_central_asia.py`, `landmarks_caucasus.py` and `landmarks_ma.py`; docs/LANDMARKS_WORLD.md) |

glTF models load through Unity's glTFast package (Apache-2.0). Its URP
shader graphs are added to the always-included shaders for the asset
editor's build only.
