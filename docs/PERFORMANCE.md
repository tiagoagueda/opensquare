# Performance

What the game must run at, milestone by milestone, and the benchmark tests
that time its hot paths. The roadmap owns performance per milestone rather
than leaving it to the end (see [ROADMAP.md](ROADMAP.md), "Performance and
scale"); this page holds the figures. Issue #378.

The targets are design targets: each milestone may revise its own row before
it starts, never silently after. A milestone is not done while its row is
missed on the reference machine.

## The reference machine

A mid-range desktop of 2022: 6 cores and 12 threads at about 4.5 GHz (Ryzen 5
7600 or Core i5-12600 class), 16 GB of memory, a GTX 1660 Super or RX 6600
class graphics card, an SSD, 1920 × 1080. The minimum machine (4 cores, 8 GB,
integrated graphics of 2020) must stay playable at 30 frames a second with
lower graphics settings.

### Graphics on first launch

The first launch (no `settings.json` yet) chooses the graphics from the
machine (issue #1013, `Core/Setup/GraphicsPresets.cs`), saves them, and the
options page shows them for the player to change:

| Machine | Quality | Antialiasing | Shadows | Render scale |
| --- | --- | --- | --- | --- |
| Integrated graphics (Intel other than Arc, AMD APUs, Apple silicon, software rendering), under 3 GB of graphics memory, or unknown | Medium | off | 500 m, 2 cascades | 80 % above 1080p, else full |
| 3 to 6 GB | High | 2x | 1,000 m, 4 cascades | full |
| 6 GB or more | Ultra | 4x | 1,500 m, 4 cascades | full |

Integrated graphics are known by name: they report shared memory, often
several GB, which says little about their speed. The shadow cascades follow
the shadow distance (two at 500 m, four farther). A scripted or batch launch
keeps the defaults.

### Fewer frames when nobody is looking

Two rows under "Frame rate limit" on the graphics page (issue #1268;
`Core/Setup/FramePacing.cs` decides, `UI/Common/BackgroundFrameCap.cs` puts
it in force):

| Setting | Choices | Default | What it does |
| --- | --- | --- | --- |
| In the background | Off, 5, 15, 30 | 15 | While another window is in front, at most that many frames a second, without vertical sync (#1013). |
| When paused and idle | Off, Reduce | Reduce | In a paused city with no key, mouse or camera move for a second, the game loop runs at most 60 times a second and draws one frame in n (`OnDemandRendering.renderFrameInterval`), about 20 a second: one in 3 at 60 Hz or uncapped, one in 2 at a 30 cap. |

Input is still read every loop, so a key, the mouse, the camera moving, a
window resize or unpausing draws every frame again at once. Back to normal,
the frame cap and vertical sync are the settings as they are then, changed in
the meantime too. Neither applies in a multiplayer session (every machine must
keep up with the ticks), the editor, a batch run, a run with any `-os…`
switch, or while the scenario town builder runs; the idle one also waits
while a screenshot is taken, a city is imported, a tutorial plays or
fireworks go off. What still moves while paused (the clouds easing to the
weather, rain and snow particles, the stars twinkling, lightning in a storm) is
drawn at the idle rate.

Measured on frigg (i5-4200U, Intel HD Graphics with 2 GB, 8 GB of RAM; 21 December 2026, issues #1013, #1031, #816)
with `Tools/hudrun/tick-figures.ps1 -Offscreen -MachinePreset -Save <congested-town.ossave>` and `-osticklog` (docs/COMMANDS.md):
the shipped Congested town (`core.scenarios`) opened from its file, a release player drawing into a texture with no window, 40 s
at each speed. `-MachinePreset` gives the scripted launch what a first launch here chooses: **Medium, MSAA off,
shadows to 500 m in two cascades, render scale 1.0** (the machine reports 2048 MB; the same run at the scripted defaults, Ultra,
gave the same figures within noise, because the town is limited by the processor, not the graphics).

| Speed asked | Ticks median / 95th | Ticks over 33 ms, per 10 s | Worst tick | Speed reached | Frames (median, rate) |
| --- | --- | --- | --- | --- | --- |
| 1x | 1.5 ms / 19 to 25 ms | 5 to 7 | 0.57 to 3.3 s | 0.88 to 0.96x | 36 to 54 ms, 8 to 21 a second |
| 2x | 1.5 to 1.7 ms / 20 to 24 ms | 7 to 10 | 0.53 to 2.7 s | 1.66 to 1.71x | 36 to 50 ms, 13 to 22 a second |
| 4x | 1.4 to 1.6 ms / 19 to 25 ms | 9 to 14 | 0.57 to 3.2 s | 1.93 to 2.42x | 54 to 68 ms, 7 to 12 a second |

What this says. **#1013:** the Medium preset is what frigg gets, and it is the processor, not the picture, that holds it back:
the town draws 8 to 22 frames a second at 1x. **#1031:** ticks over 33 ms happen in a real town every few seconds, so the
guaranteed-one-tick rule matters: the budget keeps the picture going, game time falls behind (the speed button shows 1.9 to
2.4x at 4x) and nothing stalls for good. Most ticks cost 1.5 ms; once or twice in every 10 s one takes 0.5 to 3 s, far above
the 16 ms worst tick of the budget table below. The cause is not known: issue #1361. The first tick after loading took 3 s
and the first frames 18 s (a load).

**Simulation detail (#816), same town, same machine, 1x.** The menu button of the top bar opens the pause menu in a loaded
city (Esc did not open it there, so the old script never found the detail buttons); the buttons are then found. The menu
leaves the game paused, so the script presses 1x again. Each stretch lasts 40 s:

| Detail | Ticks median / 95th | Ticks over 33 ms, per 10 s | Worst tick | Speed reached | Frames (median, rate) |
| --- | --- | --- | --- | --- | --- |
| Full | 1.5 to 2.5 ms / 21 to 31 ms | 5 to 10 | 0.57 to 2.7 s | 0.85 to 0.99x | 36 to 60 ms, 10 to 23 a second |
| Reduced and Light | 1.7 ms / 26 to 31 ms | 6 to 16 | 0.69 to 1.6 s | 0.93 to 0.99x | 36 to 40 ms, 19 to 22 a second |

On this town the lighter settings are not told apart from Full by the tick: the median is the same 1.5 to 2 ms and the slow
ticks keep coming (#1361). The frame rate is a little steadier, within the spread of the Full stretches. Reduced and Light
were not separated in the reading, as they gave the same figures. So the size table under "Simulation detail" stays a design
figure: a city limited by its vehicles and people (tens of thousands of residents, not the shipped scenario) has not been
measured yet.

### Texture, filtering and shadow quality (issue #1268)

Three settings sit under the quality preset on the graphics page, stored in
`settings.json` as `TextureQuality`, `TextureFiltering` and `ShadowQuality`
(`Core/Setup/GraphicsQuality.cs`, put in force by
`UI/Common/GraphicsQualityOptions.cs` after the quality level, as
`SetQualityLevel` puts the level's own values back):

| Setting | Steps | Unity |
| --- | --- | --- |
| Texture quality | Full, Half, Quarter | `QualitySettings.globalTextureMipmapLimit` 0, 1, 2 |
| Texture filtering | Off, On, Forced | `QualitySettings.anisotropicFiltering` Disable, Enable, ForceEnable |
| Shadow quality | Low, Medium, High, Very high | URP main light shadow map 1024, 2048, 4096, 8192 (player build only, like the other pipeline values) |

Choosing a preset stores the preset's values (Very Low: half textures; filtering
off up to Low, on for Medium and High, forced for Very High and Ultra; shadow maps
1024 up to Low, 2048 for Medium and High, 4096 above), and each can then be
changed alone. A first launch picks them from the machine too: integrated
graphics get small shadow maps (1024), a card with under 2 GB half-size
textures. A settings file from before them has the value -1 ("follow the
quality level"): nothing is changed for that player until they choose.

Object detail distance (`ObjectDetail`: Near, Medium, Far, Very far) sets
`QualitySettings.lodBias` to 0.5, 1, 1.5, 2 and `QualitySettings.meshLodThreshold`
(Mesh LOD, Unity 6.2+; a higher value goes to coarser levels sooner) to 2, 1,
0.5, 0.25. Presets: Very Low and Low Near, Medium and High Medium, Very High
Far, Ultra Very far; a first launch gives the light tier Near and the middle
tier Medium. It currently affects only models that have detail levels (a
`LODGroup` or imported Mesh LODs): the game's own meshes are built at run time
without any, so today it changes nothing you can see; it is there for imported
glTF models and future assets with LODs. Walls have their own detail distance.
Soft shadows are not offered either: the URP
asset's soft-shadow switch and quality are not settable at run time (the
setters are internal) and the project's asset has them off.

### Upscaling and HDR (issue #1268)

Below 100 % render scale the Graphics tab shows **Upscaling**, the URP
asset's upscaling filter (`Core/Setup/UpscaleHdr.cs`,
`UI/Common/UpscaleHdrOutput.cs`); at 95 % and above URP draws at full size,
so the row hides and the asset gets Automatic:

| Choice | What URP does | Needs |
| --- | --- | --- |
| Automatic (default) | nearest pixel at whole-number scales (50 %), else bilinear | nothing |
| Bilinear | bilinear | nothing |
| FSR 1 | AMD FidelityFX Super Resolution 1: edge-aware upscale, then sharpening (**Sharpness** slider, 92 % by default) | shader model 4.5 |
| STP | Spatial-Temporal Post-processing: temporal upscale on URP's temporal antialiasing | compute shaders, not OpenGL ES |

A choice the machine cannot run is not offered (and a saved one falls back
to Automatic). FSR and STP run in URP's post-processing passes, and the game
camera draws without post-processing, so while one of them is in use the
game turns post-processing on for its screen cameras (no volume changes the
picture; the colour grading pass costs a little). STP needs URP's temporal
antialiasing, which does not run with MSAA, so STP sets MSAA off; it smooths
edges itself, and the page says so. Like the render scale, the upscaler
changes the URP asset, so it only applies in a player build.

**HDR output** shows only on an HDR screen whose HDR the game can switch
(`HDROutputSettings.main.available`, runtime switchable). The build allows
HDR (`allowHDRDisplaySupport`) but starts in SDR (`useHDRDisplay` off); the
setting asks Unity for HDR (`RequestHDRModeChange`), never in batch mode or
with an `-os…` switch. **Brightness of white** (80 to 400 nits, 200 by
default) is URP's paper white: the brightness of the interface and of a
white surface; brighter light, such as lit windows at night, goes above it
up to what the screen can show. URP reads it from the Tonemapping volume
(not from `HDROutputSettings.paperWhiteNits`), so a global volume of the
game's overrides the tonemapping's paper white. While HDR is on, the same
volume turns **Neutral tonemapping** on, so bright sunlight rolls off towards
the screen's peak instead of clipping, and the game turns post-processing on
for its screen cameras (tonemapping is a post-processing pass); in SDR the
project's tonemapping mode (None) stays and post-processing is only on for
FSR or STP.

## Frame and tick budgets

The simulation ticks 30 times a second at 1x (`SimConstants.TicksPerSecond`),
so at 4x it runs 120 ticks a second, two per frame at 60 frames a second.
From that:

- **Frame**: 60 frames a second (16.7 ms) at 1x on the reference machine;
  never under 30 (33 ms) at 4x or in the busiest moment of a milestone's
  largest city. At every speed a frame runs one tick whatever it costs and
  then stops running ticks after 20 ms of them (`FrameTickBudget`, issues
  #635 and #1031): a city too heavy for the speed runs slower than asked
  rather than stalling, and the speed button shows the speed reached. Before
  #1031 a frame always ran four, so ticks over about 33 ms took the picture
  down to 6 to 8 frames a second; now such a city keeps about one frame per
  tick and its game time falls behind. Measured on frigg, with a shipped town, in "Measured on frigg" above (issue #1361 for the tick spikes).
- **Average tick**: the simulation's share of the main thread, every system
  in `SimulationTickGroup` together. At most 4 ms from M2 on (2 ms in M1), so
  two ticks at 4x take at most half a frame.
- **Worst tick**: at most 16 ms, one frame, including the periodic work: an
  economy hour, a utility solve (every 10 calendar minutes, so every 25 ticks
  at the fastest pace), the morning's day plan, the month's close. Work that
  cannot fit is spread over ticks or moved into jobs, never left as a stall.
- **Saving** must not freeze the game for more than a second (writing to disk
  can go on in the background); **loading** a milestone's largest city takes
  at most the time in the table below.
- **Memory**: the milestone's largest city under 6 GB on the reference
  machine.

## Targets per milestone

Map is the whole loaded map (terrain, imported roads); the buildable area is
the governed municipality's. Agents are vehicles and pedestrians moving at
full detail at once; everyone else is summed (see the roadmap decisions on
1:1 population and sampled trips).

| Milestone | Map | Population | Agents at full detail | Also | Average tick | Worst tick | Load |
| --- | --- | --- | --- | --- | --- | --- | --- |
| M1. Roads that carry traffic | 4 km buildable (`SimConstants.MapSizeMetres`), terrain up to 24 × 16 km | None | 2 000 cars on 150 signalled junctions | Routes for 2 000 trips | 2 ms | 8 ms | 2 s |
| M2. A town grows | Real places up to 50 km a side | 20 000 residents, 8 000 households | 5 000 | 250 firms; power and water networks of 2 500 junctions | 4 ms | 16 ms | 5 s |
| M3. Below the surface | Up to 50 km, with geology | 40 000 | 6 000 | Sewage, storm drains and groundwater on the same networks | 4 ms | 16 ms | 6 s |
| M4. Services and a living population | Up to 100 km; neighbours coarse | 100 000 (40 000 households) | 10 000 | Service coverage by travel time, environment fields, weather | 4 ms | 16 ms | 10 s |
| M5. Getting around | Up to 100 km | 150 000 | 15 000, with buses, trams, metro and bikes | Mode choice per trip | 4 ms | 16 ms | 12 s |
| M6. The local economy and trade | Up to 200 km | 200 000 | 15 000 | 2 000 firms, cargo | 4 ms | 16 ms | 15 s |
| M7. Politics | Up to 200 km | 200 000 | 15 000 | Opinions of every household | 4 ms | 16 ms | 15 s |
| M8. Sea, air and the rest | Up to 200 km | 250 000 | 20 000, with ships and planes | | 4 ms | 16 ms | 20 s |
| M9. Natural disasters | Up to 200 km | 250 000 | 20 000 | A disaster's worst tick may reach 33 ms while it lasts | 4 ms | 16 ms (33 ms in a disaster) | 20 s |
| M10. Plugins | Up to 200 km | 250 000 | 20 000 | All plugins' Lua together at most 1 ms a tick | 4 ms | 16 ms | 20 s |
| M11. Multiplayer | Up to 200 km | 250 000 over up to 4 municipalities | 20 000 | State hash for desync checks at most 5 ms | 4 ms | 16 ms | 25 s |

## Simulation detail

Fewer agents on a weaker machine (issue #816): the pause menu's simulation
detail makes one in 1, 2 or 4 of the trips the pace samples on the streets,
each standing for the others in the figures (`Core/Calendar/SimulationDetail.cs`,
[PEOPLE.md](PEOPLE.md) "Sampling"). It is the city's setting, saved and sent
as a command, so every machine of a shared game runs the same agents.

| Setting | Trips on the streets | Suits, on a machine near the minimum |
| --- | --- | --- |
| Full (default) | All the pace samples | Up to about 125,000 residents |
| Reduced | One in 2 | Up to about 250,000 |
| Light | One in 4 | Up to about 500,000 |

The sizes are design figures; the shipped Congested town was measured at all three settings (see "Measured on
frigg") and showed no difference, being too small. Each step halves the
vehicles and people on the streets, so a city twice the size keeps them
within the 20,000 agents of the targets above. The rest of the simulation
(households, firms, the economy) does not shrink with it.

## Hot-path budgets and benchmarks

Each hot path has a budget on the reference machine at the current
milestone's scale, and a benchmark test that times it on a fixed seeded
scenario. The budgets follow from the tick budgets above: anything that runs
inside one tick fits the worst tick with room for the rest.

| Hot path | Scenario | Budget (median) | Test |
| --- | --- | --- | --- |
| Traffic step | 12 × 12 signalled grid (1.1 km), 2 000 car trips leaving over a minute, timed for 30 s after a minute | 2 ms a tick | `SimulationBenchmarks.TrafficTickOfABusyGrid` |
| Pathfinding | One car route between seeded lanes of a 20 × 20 grid | 0.5 ms a route | `SimulationBenchmarks.PathfindingAcrossATown` |
| Pathfinding, hierarchical | One car route over 3 km across a 60 × 60 signalled grid (28 000 lanes), cells worked out in the warm-up | 12 ms a route (plain search: 40 ms) | `PathfinderHierarchyBenchmarks.PathfindingAcrossACity` |
| Route overlay | One route over 40 km across a 200 km region of country roads and towns (100 000 nodes); every cell worked out again | 5 ms a route (plain A*: 60 ms); 5 s for every cell | `RouteOverlayBenchmarks.RoutesAcrossARegion` |
| Utility solve, power | 50 × 50 corners 100 m apart, a consumer at each, 100 transformer kiosks | 8 ms a solve | `CoreBenchmarks.PowerSolveOfATown` |
| Utility solve, water | The same streets as mains on rolling ground, two works on a hill | 16 ms a solve | `CoreBenchmarks.WaterSolveOfATown` |
| Economy day | 8 000 stand-in households, 244 firms, one road link, after a month | 48 ms a day (24 hours, 2 ms an hour) | `CoreBenchmarks.EconomyDayOfATown` |
| Economy first hour | The same town on its first hour: 240 firms just opened, every resident looking for work, the east of town cut off from the west; prints the commute questions asked in the hour and in the first day | 16 ms (one worst tick) | `CoreBenchmarks.EconomyFirstHourOfATown` |
| Asset catalogue | The shipped packages' assets read and parsed; then with the parsed files kept on disk; then the same packages again (#1030) | 1 000 ms; 500 ms; 1 ms | `CoreBenchmarks.AssetCatalogueOfTheShippedPackages` |
| Road deliveries (measurement) | A town of 10 firms and 300 stand-in households, supplied by drawn lorries on a 3.2 km grid of streets, 60 days at a day an hour and at a month an hour; prints the days on the way, the works short of inputs and what households buy outside (#1783) | none: it records, not times | `RoadDeliveryDaysBenchmarks.ATownSuppliedByRoad` |
| Economy worst hour | The town of the economy day, each hour of five days timed alone; prints each hour's median (#814) | 16 ms (one worst tick) | `CoreBenchmarks.EconomyWorstHourOfATown` |
| People day plan | 8 000 generated households with jobs and schools, a Monday, one thread, then the departure sort | 20 ms | `SimulationBenchmarks.DayPlanOfATown` |
| Save, economy | The economy above written into a save file (deflate included) | 150 ms | `CoreBenchmarks.EconomySavesAndLoadsThroughTheSaveFile` |
| Load, economy | Read back from that file | 150 ms | the same |
| Save, traffic | The busy grid's traffic written into a save file | 30 ms | `SimulationBenchmarks.TrafficSavesAndLoadsThroughTheSaveFile` |
| Load, traffic | Read back onto the network | 30 ms | the same |
| Road edit, lanes | A 4 × 4 grid of avenues built by the road code, one segment added at the edge and taken away again, each run one edit: lane network built with the untouched junctions kept, then the traffic network; also timed built from nothing, as before #1081 (budget 500 ms) | 100 ms | `SimulationBenchmarks.RoadEditLanesOfAGridOfAvenues` |
| Road edit, traffic | The busy grid's traffic (2 000 car trips, a minute in) following its roads rebuilt, every route checked and kept; also timed with every route searched again, as before #1012 | 50 ms | `SimulationBenchmarks.RoadEditWithTwoThousandCarsOnTheRoads` |
| Street import, pieces | OSM ways of a 70 × 70 block city with avenues across, to about 10 000 pieces | 3 s | `RoadSpatialGridTests.StreetImportOfACity` |
| Street import, lookups | The road editor's lookups for those pieces (end nodes, nearby segments, the crossing search) through the spatial index (plain scan: about 6 s) | 400 ms | the same |
| Street import, built | A 24 × 24 town with avenues and a dual carriageway built through the road editor (Unity) | 20 s | `OsmStreetImportTests.StreetImportOfATown` |
| Street import, a real place | The OSM file named by `OPENSQUARE_BENCH_OSM` read and built in batches as the city import sends them; prints the reading's steps and pieces a second at 1 000, 2 000, 5 000, 10 000 ... pieces (skipped without the variable) | none yet | `CityImportBenchmarks.StreetImportOfARealPlace` |
| Street lamps a frame | 195 000 lamps along motorways every 3.9 km each way over a 78 km map: the main thread's work and the lamps handed to the graphics card in a street view and from above, before #1124 (every lamp, every frame) and after (chunks in view) | 16.7 ms (one frame) | `LampDrawBenchmarks.LampsOfA78KmMotorwayMapDrawnEachFrame` |
| Geofabrik cut | A map's 0.3° box cut out of a generated 3° region (1.2 million nodes, 150 000 streets, 8 000-element blocks, as a Geofabrik extract); prints the time and memory on one thread and on several, and for 2.4° of it | 400 ms | `GeofabrikCutBenchmarks.CuttingAMapOutOfARegion` |
| Geofabrik cut kept | The 2.4° cut written to disk and read back, as a second build of a place reads it | 800 ms to read | `GeofabrikCutBenchmarks.CuttingMostOfARegion` |
| Geofabrik cut, a real extract | The `.osm.pbf` named by `OPENSQUARE_PBF_FILE` cut to the box in `OPENSQUARE_PBF_BOX` ("west,south,east,north"), then the cut kept and read back (explicit only; no download) | none | `GeofabrikCutBenchmarks.ARealExtract` |

In the game the day plan is a parallel Burst job, so the single-thread
figure is the upper bound.

### Last measured

On the development machine (Windows, .NET 8, under load from other work, so
noisy). 27 November 2026, before the traffic performance pass:

| Hot path | Release | Debug | Against budget |
| --- | --- | --- | --- |
| Utility solve, power | 6.2 ms | 9.2 ms | Within |
| Utility solve, water | 53 ms | 55 ms | **Over** (about 3 times) |
| Economy day | 49 ms | 119 ms | About at budget |
| Save, economy | 117 ms | 89 ms | Within |
| Load, economy | 29 ms | 25 ms | Within |

28 November 2026, after it (issue #143; Release, `dotnet test -c Release
--filter TestCategory=Benchmark`, the machine as busy):

| Hot path | Median | Against budget |
| --- | --- | --- |
| Utility solve, power | 1.7 ms | Within (21 %) |
| Utility solve, water | 5.8 ms | Within (37 %) |
| Economy day | 15 ms | Within (32 %) |
| Save, economy | 45 ms | Within |
| Load, economy | 14 ms | Within |

The same solves timed side by side in one process, old code against new,
steady state after warm-up: water 7.0 ms before, 2.1 ms after (3.3 times
faster); power 1.1 ms before, 0.7 ms after; both give exactly the same flows,
heads and service as before. The day-to-day spread on this machine is large
(the 53 ms above was the same old code under heavier load), so compare
figures from one run only.

28 November 2026, after the water pressure became a network solve (issue
238: four Newton steps, each a sparse Cholesky factor of 2 500 free heads,
in `Core/Utilities/WaterPressure.cs`): the water solve's median was 10.3 ms
(65 % of its budget) in a Release run where power took 2.7 ms (so the
machine was about 1.6 times busier than for the table above). Side by side
in one process, fastest of 20: 7.4 to 10 ms against 2.8 to 3.6 ms for the
highest-head estimate it replaces, about 2.5 times the old cost. Most of it
is the factorisations (about 1.2 million multiply-adds each); the order and
the factor's shape are worked out once and kept with the network, since it
is solved again every 10 minutes with the same pipes. If it ever needs to
be faster: a supernodal factor, or fewer factorisations by reusing one as a
preconditioner (tried: about even on this grid).

The Unity-side benchmarks (traffic step, pathfinding, day plan, traffic save
and load) have still not been run in the Test Runner. The traffic step was
timed in plain .NET instead, on the same scenario as
`SimulationBenchmarks.TrafficTickOfABusyGrid` built from the game's own
traffic sources: 0.41 to 0.43 ms a tick with 1 930 cars moving, a fifth of
the 2 ms budget, the same before and after the pass. Mono in the editor is
slower than .NET 8, so fill in the table from the Test Runner before calling
M1 met.

### Road edits with traffic on the roads (issue #1012)

Every road the player draws or removes replaces the lane network
(`LaneNetworkSystem`), and the traffic follows it (`TrafficSystem.FollowRoads`,
`TrafficSim.Rebuild`) on the main thread, in that tick. Until #1012 every
vehicle and pedestrian on the roads got a new route there, one path search
each: at about 0.5 ms a search, 300 agents in a small town were a pause at
every click and 2 000 were about a second (worked out from the figures above,
not measured).

Now an agent keeps the rest of its route when every lane and turn of it is
still there and open to it (`TrafficSim.KeptRoute`): lanes are matched by
their road key and kind, turns by their two lanes, ends and kind, and the
check is the one a search makes (mode, vehicle class, lane filter, flood
water, lane changes along the way). Only agents whose way the edit touched
are searched again, usually those passing the junctions at the edited
segment's ends. A kept route is the one the agent had: one that a new road
would make quicker is not taken at once, but the reroutes round jams still
find quicker ways. Lanes without a key of their own (more than one lane with
the same key, as in hand-built test networks) are searched again as before.
The check reads only the two networks and the agent, in id order, so every
machine keeps the same routes; `TrafficOnRoadsTests` covers a kept route, a
route searched again, and two runs of the same edit giving the same bytes.

`TrafficSim.EditRoutesKept` and `EditRouteSearches` count both after an edit
(`EditSearched` lists who was searched again); `KeepRoutesOnEdit = false`
searches every route again, for the benchmark to compare.

**The searches an edit still needs are spread over the ticks after it**
(`Simulation/Traffic/TrafficSim.RouteQueue.cs`). An edit makes at most
`TrafficSim.EditSearchesAtOnce` (32) searches in its own tick. A car, cyclist or
walker past those that is on its way carries on along what is left of its old
route, up to the end of the last lane before the first piece the edit took away,
and waits in a queue (`TrafficSim.WaitingForRoute`): the old waiters first, in
their order, then the new ones in id order. Each tick searches
`TrafficSim.WaitingSearchesPerTick` (16) of them from where they are, and one that
comes to the end of what is left of its way first is searched there and then,
so nobody arrives at the wrong place. Agents at a junction, on a turn or moving by
events in the coarse detail are left until their next lane. Buses, trams and
trains are always searched at once: their services and the signals read their
routes. The queue is saved (traffic section version 14), so a game loaded while
agents wait goes on as the saved one would; `TrafficRouteQueueTests` checks the
same bytes after a save and load and on a second run. On the busy 12 × 12 grid
of local streets with 2 000 cars, a street taken away in the middle (80 routes to
search) took 75 ms in its tick before and 15 ms after (.NET 8, freyja; 42 searches
waited, all but four made in the next two ticks).

**The lane network is built again only where the edit touched it** (#1081,
`Core/Roads/Lanes/LaneNetworkBuilder.Cache.cs`). Profiling one junction showed
where the 80 ms went: putting the turns kept by the merging-turn rule back in
order searched the whole turn list for each turn, comparing turns field by
field (95 % of a junction's build), then the conflict test of every pair of
turns. Now the order is kept by place, and two turns whose lines' boxes are
apart are not tested for a crossing (the traffic network's turns too,
`Polyline.Crosses`). Then the junctions: `LaneNetworkSystem` keeps the last
build's junctions (`JunctionCache`, not saved), each under a key of everything
its build reads (its node's place and shape, its arms, their sections' strips,
class, limits and ids, every field of its lanes, the player's settings and the
traffic sides), numbered from the junction, so roads added or removed elsewhere
do not change it. A junction whose key is the same is put back as it was; the
others are worked out. A road added usually builds its two ends and the
junctions whose lanes it changed (turn pockets). The result is the same,
bit for bit, as building from nothing (`JunctionCacheTests`: random edits, roads
numbered again, the player's stages and lane rules), so a loaded game, which
starts with no cache, builds the same lanes. A junction with a road from
itself back to itself, or a player's rule naming a road it does not meet, is
always worked out.

Grids of avenues, .NET 8 (freyja), one segment added at the edge:

| Grid | Built from nothing, before | After the two fixes | Edit with the junctions kept | Traffic network, before / after |
| --- | --- | --- | --- | --- |
| 4 × 4 (17 junctions) | 755 ms | 33 to 50 ms | 1.7 ms (2 built) | 29 / 9 ms |
| 12 × 12 (145 junctions) | 8 500 ms | 110 ms | 14 ms (4 built) | 560 / 160 ms |
| 30 × 30 (901 junctions) | | 710 ms | 120 ms (3 built) | 1 100 ms |

The same lanes, turns, conflicts and stages came out, compared byte for byte
on 105 networks of every built-in section, and on 1 500 random edits with and
without the cache. What is left of an edit's cost grows with the city: reading
the roads into the builder's input, the lanes of every segment and putting the
kept junctions back (about 0.13 ms a junction), then the traffic network,
built from nothing each time (`TrafficNetworkAdapter`, about 1.2 ms a junction
of avenues, most of it the crossing test of its turns). Building the traffic
network only where it changed is the next step.

### The city import's streets (issue #1100)

Importing the existing city of a 78 × 78 km place round Lisbon (511 494
pieces) built about 50 streets a minute in a player, slower as it went: days
for the whole place. Where the time went, and what was done:

- **Every batch was a road edit, and everything that follows road edits ran
  for the whole city after each one.** The lane network (every junction's
  turns, conflicts and signal stages; about 0.6 ms a junction of residential
  streets and 8 ms a signalled junction of avenues in .NET 8, several times
  that in the editor's Mono, #1081) and what follows it (traffic network,
  service reach, accessibility); the fire risk and heat island layers of the
  whole map, every cell (16 m and 32 m cells: tens of millions on a 78 km
  map), each tick the roads or the ground had changed; the land values along
  every road; the noise layers; the utility solve; the bridges over
  waterways; the road upkeep; the economy's road links; the landslide layer
  over the area graded since it last looked (most of the map); and the
  presenters that redraw every road, junction furniture, lamp, wire, noise
  wall, tunnel and label when the roads or the ground change. So the first
  batches already cost seconds on a big map (the batches fell to 10 streets,
  the least), and the total grew as the square of the streets. Now every
  batch but the last says more follow (`ImportStreetsCommand.MoreToCome`):
  `RoadImport.Holding` (`Simulation/Roads/RoadImportHold.cs`) is true, and
  those followers keep what they had until the last batch, then look once.
  The hold is a component of the world, set by the commands with the tick it
  lasts to (900 ticks unless renewed), so every machine holds over the same
  ticks, and an import that stops cannot leave the city without lanes. The
  road editor reads none of it, so the roads are the same.
- **Each graded segment's terraform commit scanned every terraformed tile
  of the map** (`TerrainMap.CommitDeltas`, `TerrainDetail.Commit`), to drop
  the tiles gone back to zero: O(ground graded so far) a segment. Now only
  the tiles written since the last commit are tested; the result is the same.
- **The spatial index (#566) was built from every road at each batch**; now
  it is kept for the next batch while the world's roads are as it left them
  (`RoadNetworkEditor.WithSpatialIndex(keep: true)`).
- **Batches shrank to 10 and stayed there.** A batch is now sized to take
  about 80 ms to apply, measured on the command itself (`ImportBatches`).
- **Reading was quadratic in two steps**: tram streets (every street against
  every tram line) and parallel railway tracks (every track against every
  other). On a place built from copies of two central Lisbon tiles
  (504 674 pieces, .NET 8 Release, freyja): 175 s to read before, 15.8 s
  after (parse 7.3 s, dual carriageways 1.8 s, trams 1.8 s, tracks 0.9 s,
  the rest under 1 s each); the pieces are identical (hashed, 20 000 and
  180 000 pieces). `OsmStreetNetwork.Timings` gives each step.

- **Each segment's grading worked out every 2 m detail sample within 75 m
  of it** (`Terraformer.CorridorDetail`): about 10 000 samples for a 100 m
  street, each read from the ground twice, though on most of them the street
  changes nothing. The editor benchmark (central Lisbon, flat 12 km map,
  freyja) built a steady 20 to 27 pieces a second, about 40 ms a piece,
  linear but too slow (5.5 h for 500 000); the same grading took 6 to 9 ms a
  street in .NET 8. Now a whole 16 m cell of the map is left out when no
  sample in it can change (`Terraformer.QuietCells`): the ground under it
  does not move, and it is far enough from the street that the street's
  slopes reach past its lowest and highest ground (its corners, plus the
  detail tiles' residual range) whatever the street's level. The rest are
  read once instead of twice, and the map keeps the height tile and layer-1
  tile it looked up last. In .NET 8: 4.6 to 6 ms down to 1.3 ms a street on
  flat ground, 7 to 10 ms down to 2.1 ms on hills. `RoadGradingQuietCellsTests`
  grades 160 roads (on the ground, cut and filled, on walls, partly on a
  viaduct) both ways and finds every height, the earth moved and the cost
  identical.
- **Where each piece's time goes** is now printed by the benchmark at every
  checkpoint (`ImportPhases`, timed only while the benchmark turns it on):
  planning (crossings, profiles, checks), ends and crossed roads split,
  segments made, grading and its detail samples, junction shapes, lane
  controls and names, the retries after a refusal; and, at the end, why
  pieces were refused, the commonest reasons first.
- **5.6 % of the pieces were refused**, most because a strict class (rural
  roads, trunks, motorways, railways) may not take the curve fitted to a
  single OSM segment, which bends to its neighbours' directions, and such a
  piece had no straight line to fall back on (only pieces of three OSM nodes
  or more had). Now it tries its own straight OSM segment too; in the two
  central Lisbon tiles about 770 more pieces have a straight line their class
  takes. This one change builds streets the import refused before.

`CityImportBatchTests` checks that streets built one at a time with the lanes
built after each, and held batches with the lanes built once, give the same
nodes, segments, junction settings and lanes; and that the same batches held
or not do, OSM's signals and crossings included (those are set at the end of
each batch, as before, so batches of other sizes may set a few otherwise).

What a hold changes: in the ticks of the import, the systems that follow the
roads see the lanes, layers and graphs of before it (the landmarks only); no
buildings or people exist yet. The road meshes draw the streets each batch
builds; those already drawn on ground a later street regraded are redrawn at
the end. Still to do: the lane network built once at the end is one long
frame for a whole region (with the junction build of #1081 about 0.8 ms a
signalled junction of avenues in .NET 8, much less for residential streets: a
minute or so for 300 000 junctions, several times that in Mono), the traffic
network built from it in the same frame, and the road presenter still reads
every segment's revision each batch.

**Railways imported about four times slower than streets** (7.5 pieces a
second against 25 to 33 in a player, #1100): not yet measured. The benchmark
now adds up a railway or tram piece's steps also apart, under "rail: ..."
(`ImportPhases.Kind`), and times the batch's railway and bridge heights
("batch: railway and bridge heights planned"), so a run on a rail-only file
(`OPENSQUARE_BENCH_OSM` set to the rail-only tiles of #1098) shows whether a
railway piece's time goes to planning, grading at the railway's low grade
limit, its structures or its retries after a refusal.

**The player laid streets about five times slower than the benchmark**
(25 to 33 pieces a second against 159, #1100). A batch was sized to take
80 ms, one batch a frame, and the rest of a frame on a big map (drawing,
the simulation's ticks) took about four times that: the import had a fifth
of the time. Now a batch's budget grows with the rest of the frame
(`ImportBatches.BudgetFor`): the import aims at three quarters of the
time (`ImportBatches.Share`), never under 80 ms and never over half a
second a batch (`ImportBatches.MostBudget`), so the game still answers
twice a second. Only batch sizes change, so the streets built are the
same. Not measured in a player yet; what fills the rest of the frame
during an import is still to find (the terrain's redraw of graded ground
is the first suspect).

**The terrain's redraw during an import (bug wave 2).** Each street's
grading tells the terrain renderer its ground changed, and the renderer
looked through every cached chunk (up to 2 000) for each street, throwing
away those under it, so the ground near the camera was built again in
every frame of the import. Now a change is only noted; once a frame,
before drawing, the chunks under the changes are found level by level from
each change's extent (`GridSpan`), or by looking through the cache when
that is fewer, and thrown away. While a city import's streets are still
coming, that happens at most every 2 s (`TerrainRenderer.HeldRedrawSeconds`),
so ground the batches keep grading is drawn again once in that time; the
roads' chunks likewise at most once a second. An ordinary edit redraws in
the same frame as before.

**Measuring the build phase in the player.** The network audit turns on
the import's step timings (`ImportPhases`) for the import it waits for,
and writes to `summary.txt`, after the frame time, "Import's build phase in
the player": the frames, their mean and worst, the street batches' share
of the time, each presenter's main-thread time a frame during the import,
the terrain changes redrawn and chunks thrown away, the road chunks put
together, and the import's 40 longest steps. The ground's commit is split
into "commit: detail layer", "commit: play-time water" and "commit: views
told of the change" (the renderers and other views that follow the
ground). A low street share with a large presenters' share points at
drawing; a large "views told" points at what follows each street's
grading.

**Retries after a refusal.** A piece the editor refuses was planned again
as straight pieces along its OSM points, whatever it was refused for.
Now that is skipped where the line's shape cannot change the answer (too
steep between the same ends, its cross-section, two rail systems kept
apart, a road already there): a railway on a hillside, refused as too
steep, was planned two or three times more for nothing. On the rail-only
78 km Lisbon map (#1098, 13 Dec) 824 of the 1 192 refusals were too steep.

To measure on the reference machine, in the editor's Test Runner or batch
mode, with the two central Lisbon tiles (or any Overpass `out geom` file or
folder of them):

```
set OPENSQUARE_BENCH_OSM=C:\path\to\tiles
Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testFilter CityImportBenchmarks -testResults bench.xml
```

Optional: `OPENSQUARE_BENCH_CENTRE=38.725,-9.15`, `OPENSQUARE_BENCH_MAP_METRES`
(12 000), `OPENSQUARE_BENCH_PIECES`, `OPENSQUARE_BENCH_MINUTES` (60), and
`OPENSQUARE_BENCH_BEFORE_1100=1` to import as before (lanes after every
batch, the old batch rule) for comparison. The editor compiles scripts for
debugging unless told otherwise; `-releaseCodeOptimization` on the command
line measures code optimised as a player's is.

### Drawing a big map (issue #1124)

The paused 78 km motorway map of #1098 (12 939 segments, no buildings, no
traffic) ran at about 2 s a frame; the 78 km map with only its railways did
not. The likeliest difference, read from the code (not yet profiled), is
street lamps: every road has them, a lamp every 16 m
on one side or the other, and railways have none. The lamp presenter handed
every lamp of the map to the graphics card in every frame, columns casting
shadows, in batches of 1 023 whose bounds spanned the map, so Unity could
never leave a batch out, of the view or of any shadow cascade; and it worked
out those bounds again each frame.

Now (`Core/Rendering/InstanceChunks.cs`, `Presentation/Rendering/ChunkedInstances.cs`):

- The lamps and their glow and pools of light are sorted
  once, when they are placed, into 256 m chunks and 4 096 m regions, each
  batch with its bounds worked out then.
- Each frame a region out of every camera's view (or of the reach of its
  shadow) is skipped whole; a region more than 2 km away is drawn whole in a
  few batches; nearer, only its chunks in view are drawn.
- Lamp columns and tunnel fixtures are not drawn beyond 2 km
  (`StreetLampPresenter.DetailDistance`): there a column is about four
  pixels high and a tenth of one wide at 1080p. The glow and pools of light
  are drawn at any distance, so a lit city still shows from afar.

`LampDrawBenchmarks` models it on 195 000 lamps: the main thread's
bookkeeping went from 63 ms a frame to under 0.1 ms in a street view and
0.2 ms from above (.NET, Debug, a busy machine), and the columns handed to
the graphics card from 195 000 (three parts each, in every shadow cascade
too) to 144 in a street view and none from above. From above at night the
195 000 glows now take 400 batches, one or more a region, against 191
before; the columns' 573 batches a frame are gone.

Also in #1124:

- **Road meshes.** Each segment and junction is a renderer with eleven
  materials, one per surface, most of them empty (a motorway has no
  ballast, rails, setts or gravel). Each now gets only the materials its
  mesh uses (`RoadMeshBuilder.ToCompactMesh`), so Unity sorts and batches
  three or four draws a road instead of eleven.
- **Junctions after a road edit.** The lane network is rebuilt after every
  road edit, and every junction of the map was drawn again for the track
  and paint through it (14 144 on the motorway map). Now only those whose
  lanes changed are (`JunctionDrawStamp`: their arms' lanes and turns by
  content, not by their place in the network). A roundabout's entries also
  count whether their lane comes from another roundabout, on which their
  give-way line depends (#1625).
- **Overhead wires and third rail** were built twice per road edit, the
  second time when the lanes followed a tick later. They now wait for the
  lanes (`LaneLag`, at most 8 frames) and build once.
- **Timings.** Each presenter's frame is timed (`DrawTimings`): a profiler
  marker `OpenSquare.Draw.<name>` for the Unity profiler, and a running
  total. The network audit measures up to 120 frames of the paused map
  before it starts (at most 20 s) and writes the frame time (median, 95th
  percentile, worst) and each presenter's main-thread share to
  `summary.txt`.

Still to measure in the game: the frame time of the paused motorway map
(the audit's summary now gives it) and of the 6-kind junction grid of
#1122. The props drawn through `AssetModels` were already chunked (#555);
the roads are drawn by chunk since bug wave 2 (below).

**Traffic signals (#1124, medium wave).** Read from the code, the likeliest
cause of the 2 s frame: the lane builder counts a junction of three or more
main roads as signalled, so many motorway splits and merges carry signals.
Every frame, for every signalled junction, the traffic presenter looked
through every lane of the network once for the lanes coming in and once more
for each approach's opposing lanes, and laid out every post and arm again:
thousands of junctions times tens of thousands of lanes, every frame. Now
(`TrafficPresenter.Signals.cs`) the posts, arms and heads are laid out once,
when the network, the junctions' signal settings or the ground under them
change, with the lanes into and out of each junction found in one pass. Each
frame only the 256 m chunks in a camera's view and within 2 km are drawn,
with the lamp of their phase lit; the masts and arms are drawn chunk by
chunk like the lamps.

Also from that reading:

- **Street names** looked through every road for names every 2 s while no
  street had one (an imported motorway map, paused, has none). They now look
  again every 10 s while there are none, and at once when the roads change.
- **The audit's timings** add the traffic signals (within the traffic's
  time), buildings, props, utilities and street names, and a line for the
  rest of the frame: what Unity's own culling and drawing, the interface and
  the views not timed take. A large rest points at the renderers (each road
  segment and junction was then its own GameObject: about 27 000 on the
  motorway map), not at our scripts.

Suspected but not proven: the 27 000 road renderers themselves, culled and
sorted by Unity every frame. The audit's "rest of the frame" line tells
whether they matter.

**Roads drawn by chunk (#1124, bug wave 2).** The roads are no longer one
renderer a segment and a junction. Each keeps its mesh as plain arrays
(`RoadMeshPiece`), and the roads of each 256 m square of the map, by the
middle of their mesh, are put together into one mesh with one renderer and
a submesh for each material used (`Core/Rendering/MeshChunkBook.cs`,
`RoadMeshPresenter`). Only the chunks whose roads changed are put together
again, in the same frame for an ordinary edit; while a city import's
streets are still coming, at most once a second. On the motorway map that
is roughly 3 000 to 5 000 renderers (1 029 km of road over 256 m squares)
instead of about 27 000, each with about as many submeshes as a road had:
several times fewer draws for Unity to cull, sort and submit. Snow now
whitens a road in eight steps of cover (`SnowSteps`): a snowy road's
carriageway goes in its chunk's part for its step, drawn with that step's
material, so the chunk is put together again only when a road's step
changes. Not measured in a player yet. A road edit in a dense city now
puts together the whole 256 m chunk it is in (a few hundred thousand
vertices at most), not only the road.

The audit's frame section now also gives Unity's own counts a frame
(batches, set-pass calls, draw calls, vertices: a development player counts
them, a release player may not), the mesh renderers in the scene and those
drawn, the roads' segments, junctions and chunks, and the terrain's chunks
drawn, kept and waiting.

### Ground changes and buildings (issues #1028 and #1029)

Any change of the ground used to make every road mesh of the city and about
twenty other views build again in the next frame, and the props were placed
again every half second whatever happened.

- **The map keeps the area of its recent ground changes**
  (`TerrainMap.Changes`, the last 256 revisions, each grown by one map cell,
  since the ground between samples moves with them).
- **Roads** draw again only the segments and junctions whose mesh meets a
  changed area.
- **Views that stand on the ground** (street lamps, junction furniture,
  give-way signs, overhead wires, third rail, noise walls, level crossings,
  rail signals, traffic signals, tunnels, fields, monorail, ropeway,
  utilities, the traffic flow view and the props) note where their last
  build read the ground (`TerrainMap.BeginReading`, in 32 m cells,
  `GroundWatch`), and build again only when a change meets one of those
  cells. A view more than 256 changes behind builds everything again.
- **Props** are placed again when they change, when the catalogue changes,
  when a model arrives for a structure cut at the map's edge, or when the
  ground moves under one; no longer on a timer.
- **Buildings** keep their models chunk by chunk (512 m). A new day with
  sites builds again only the chunks that hold one; models arriving build
  only the chunks waiting for them, looked for at most twice a second; a
  ground change builds only the chunks on it. A building placed, finished or
  removed, a new style, ageing, fire or flood still build every chunk.

Not measured in the game yet: one pad graded in a city of 2 000 roads, and
the first ten seconds after loading a city of 2 000 buildings.

### Findings of the traffic performance pass (issue #143)

- **Water solve, over budget: fixed.** Most of the time went to the maximum
  flow search (Dinic's algorithm, `Core/Utilities/FlowNetwork.cs`) searching
  the whole network breadth first in every phase, although every consumer has
  an arc to the sink, so the sink is near; and the heads' Dijkstra keeping a
  sorted set with removals. The breadth-first search now stops at the sink's
  level (nodes further out are dead ends for the paths it looks for, so the
  same paths and the same flows come out), the arcs live in arrays instead of
  lists, and the heads use a binary heap that skips stale entries (a node's
  final head does not depend on the order nodes settle in). Power and
  drainage, which use the same flow search, gain too.
- **Finished traffic agents: no longer kept for ever.** Every trip ever made
  stayed in memory and in saves, with its route; household trips add many a
  day. Finished agents are now kept for an hour of the movement clock after
  their trip ended (`TrafficSim.FinishedKeptTicks`), then forgotten
  (`Simulation/Traffic/TrafficSim.Agents.cs`). Ids are still handed out in
  order and never reused, so every id held elsewhere (household trips, parked
  cars, freight, bus runs, the inspector) keeps meaning the same trip; a
  forgotten id reads as a bare finished agent. What is forgotten depends only
  on the ticks trips ended, so the same city keeps the same agents and saves
  the same bytes, and a loaded game forgets the same agents at the same ticks
  (traffic save section version 5). In a 90-minute run with 150 new trips a
  minute on the 12 × 12 grid, the traffic save stops growing after the first
  hour (about 480 kB) instead of growing by about 60 kB every 15 minutes for
  ever, and the agents kept stay at about an hour's trips. The per-tick
  accelerations are also indexed by place in the active list rather than by
  id, so that array no longer grows with every trip made.
- **Traffic step: within budget; not moved to Burst yet.** The profile of the
  busy grid is flat: moving vehicles (car following, keeping clear, letting
  others in) is about 60 % of a step, junction requests 20 %, admitting at
  junctions 15 %, and no single loop stands out; the cost is walking
  agents, routes and queues that are C# objects. Burst cannot touch those, so
  moving the movement and junction loops to jobs means first moving the
  ticked agents' state (place, speed, step, leader) into native arrays kept
  in step with the objects, and then making sure a Burst-compiled
  car-following step gives bit-for-bit the floats the managed one gives on
  every machine (Burst's deterministic float mode, no fused multiply-add),
  or saves and replays would differ between the editor and a player. That is
  worth doing when the step leaves its budget (M4 and later, 10 000 agents
  at full detail), not before; the step is about a fifth of its M1 budget.
  **Checked again for #565 (28 November 2026):** no loop of the step moves to
  Burst without changing its results. Every hot loop (car following, keeping
  clear, the event-mode distances, junction admission's gap checks) does float
  arithmetic, and the managed step is the reference every saved game, replay
  and multiplayer peer agrees with: a Burst copy, even in its deterministic
  float mode, is a different compiler's floats, so it would have to *become*
  the only implementation (on every machine, editor and players, Mono and
  IL2CPP alike) in one change, proven by the state-hash and the
  `TrafficSnapshotDeterminismTests` in the Unity Test Runner, which this
  round could not run. What the round did instead, all managed and exact:
  each vehicle's place in its queue (#553: no searches of a queue), drawing
  from whole queues at once and culling what the camera can't see (#554), and
  no allocation in junction admission (#557). **Remaining for #565:** (1) the
  ticked agents' place, speed, step, leader and lane length in native arrays,
  kept in step with the objects at each enter, leave and lane change; (2) the
  IDM acceleration and `KeepClear` as one `[BurstCompile(FloatMode =
  FloatMode.Deterministic, FloatPrecision = FloatPrecision.Standard)]` job
  over them, replacing the managed loop everywhere at once; (3) the busy-grid
  benchmark (`SimulationBenchmarks.TrafficTickOfABusyGrid`) before and after,
  and the determinism tests and a two-machine state-hash run (Windows and
  Linux players) to accept it.
  **Built, switched off (#565, round 2):** `TrafficSim.Burst.cs` gathers each
  ticked vehicle's car-following inputs (`IdmInput`) into a native array and
  works every acceleration out in a Burst job (`FloatMode.Strict`, no fused
  multiply-add or reassociation) with `IdmMath.Accel`, the very function the
  managed step now calls, in the same order of operations. `math.pow` and the
  moving-block gap stay managed (Burst's own `pow` differs), so the job does
  only additions, products, quotients, `sqrt` and maxima, which IEEE rounds
  alike everywhere. `TrafficSim.BurstMovementByDefault` was false until round 5.
  `TrafficBurstTests` runs the same grids (signals; stop signs with half the
  map coarse) for 6 000 and 4 000 ticks both ways and asserts every agent's
  place, speed and step bit for bit every 250 ticks and the same saved
  bytes; `TrafficBurstBenchmarks.TrafficTickManagedAndInBurst` times both.
  Turn the default on only when they pass with the Burst compiler enabled
  (the test logs it) on the editor and the players; if they don't, it stays
  off and the reason goes here. The gather is managed, so the gain is bounded
  by the IDM's share of the step; moving the gap search (`GapAhead`, the
  queues) to native state is the next step if the benchmark says it pays.
  **Result (pegasus, 28 November 2026): not bit-identical, so it stays off.**
  Both grids differ by one ULP in some vehicles' speeds by tick 250 (agent
  222: 1068728274 managed against 1068728275 in Burst; agent 197: 1089292168
  against 1089292167), most likely a fused multiply-add or a reassociation in
  the Burst compile despite `FloatMode.Strict`. `BurstMovementByDefault` stays
  false and the two equivalence tests are `[Explicit]`, so they can still be
  run; trying again needs the job's generated code checked (Burst Inspector)
  for `vfmadd` and the order of the IDM's products.
  **Round 3 (M13, 7 December 2026): one formula that rounds every step.**
  The formula moved to `Core/Traffic/IdmMath.cs` (Unity-free) and is
  written so that no compiler has a choice left:
  - every operation is rounded to a float by an explicit `(float)` cast, one
    operation per line. C# lets a runtime keep float intermediates wider (Mono's
    JIT may work floats out in doubles), and only an explicit cast forces the
    rounding; Burst and IL2CPP work in floats, where the cast costs nothing.
    `IdmMathTests` shows the formula still gives the step's floats as before
    when worked out in floats, and that keeping the intermediates in doubles
    changes the last bit for about one vehicle in four: the likeliest cause of
    round 2's one-ULP differences, with the managed side, not Burst, being the
    odd one out;
  - no product feeds a sum in one expression, and the job is compiled with
    `FloatMode.Deterministic`, so there is nothing to fuse into a multiply-add;
  - the square root (`IdmInput.Braking`, 2 √(accel × decel)) is worked out in
    the managed gather like the power, so the job has only additions,
    products, quotients and comparisons, which IEEE 754 rounds exactly;
  - the maxima are comparisons that give `math.max`'s own answer for NaN and
    minus zero, not a library maximum (`maxss` treats those differently).

  The switch is still off. To decide whether it can default to on, run in the
  editor on pegasus, with Jobs > Burst > Enable Compilation on and
  Synchronous Compilation on:
  1. `TrafficBurstTests.TheBurstJobGivesTheManagedFormulasFloats` (a million
     inputs through the job against the managed formula);
  2. `TrafficBurstTests.BurstCarFollowingMatchesTheManagedStepOnASignalledGrid`
     (6 000 ticks) and `...WithStopSignsAndCoarseLanes` (4 000 ticks): every
     tick, every agent's place, speed and step bit for bit, then the saved
     bytes; a failure names the first tick and agent, and the first
     acceleration the job got wrong, with its inputs as bits;
  3. `IdmMathTests`, `TrafficSnapshotDeterminismTests` and the state-hash
     tests, which must still pass with the switch off;
  4. the Burst Inspector on `TrafficSim.IdmJob` (for the players' targets,
     X64_SSE4 and AVX2): no `vfmadd`/`vfmsub`/`vfnmadd`, no `rcpss`/`rsqrtss`,
     one `divss` for each quotient, no `sqrtss`;
  5. `TrafficBurstBenchmarks` (category `Benchmark`), before and after:
     the whole step both ways, and the formula alone for 10 000 vehicles.

  Each test logs whether the Burst compiler was on; with it off they prove
  nothing. If 1 to 4 pass, remove the `[Explicit]`s and set
  `BurstMovementByDefault` to true in the same change, then run a
  two-machine state-hash check (a Windows and a Linux player). If 1 fails,
  the job's code differs, and the Inspector shows where. If only 2 fails, the
  step around the formula differs between the two ways, and the message says
  where. Apart from Burst: if Mono does widen floats, the rest of the managed
  step can differ between the editor and IL2CPP players, which the
  two-machine check would catch.

  **Round 4 (M13, 8 December 2026): where the rest of the step goes.**
  Round 3 left 2.39 ms a tick with Burst car following, though the formula
  itself is 0.04 ms in Burst. The step is now timed part by part
  (`TrafficSim.MeasureParts`, `TrafficStepPart`). Shares of the busy grid's
  step (1 931 cars, .NET on freyja, managed; Mono's milliseconds are about
  five times .NET's, the shares much the same):

  | Part | Share | What it is |
  | --- | --- | --- |
  | Car following | about 31 % | the gather: the gap ahead (walking the queues and next steps), the free speed, the power; the formula is a small part |
  | Moving | about 23 % | every ticked agent moving, keeping clear, crossing onto its next steps |
  | Requests | about 27 % | front vehicles asking for their next turn; most of it the reroutes round jams (about 1.6 path searches a tick, `JamSearchesPerTick` caps them at 16) |
  | Admission | about 14 % | junctions letting agents through (`CanGo`, tails on crossing turns) |
  | The rest | about 5 % | signals, spawning, gridlock, removing finished agents, congestion |

  So the cost is walking objects (agents, queues, steps) and path searches,
  not arithmetic. Moving more arithmetic into Burst would not pay until the
  agents' state is in native arrays. This round only reorganises data, and
  every float is the same as before:
  - lengths, speed limits, heavy limits and time-gap factors are copied into
    flat arrays when the traffic is made (`TrafficSim.Flat.cs`). Only the
    network builder sets them, and a road edit makes a new traffic. Water
    still goes through the network;
  - the free speed the car-following half works out is kept for the moving
    half, which asked for the same number again (by place in the active
    list, and only while the vehicle is on the same traversable);
  - `IdmMath.Free` skips the power for a stopped vehicle and one at its free
    speed. pow(±0, 4) is +0 and pow(1, y) is 1 exactly, so the floats are
    the power's (`IdmMathTests.TheFreeTermGivesThePowersFloats`);
  - in admission, whether a tail is still on a turn is kept per turn until
    a queue changes;
  - removing finished agents looks each one up once; the Burst gather shares
    the managed gather, and its arrays are no longer cleared first.

  On .NET the managed step went from about 0.55 to 0.47 ms (car following
  and moving about 25 % less, admission about 11 % less). These are noisy,
  so pegasus's Mono numbers decide.
  `TrafficSim.ReuseWithinTick = false` runs the step as before, for the
  tests. Unity-free traces (every tick's state hash, and the saved bytes
  every 500 ticks, on signalled, stop-sign, coarse-lane, roundabout and
  two-lane grids) are identical before and after. `GridNetwork.Options.TwoLanesEachWay`
  is new, so the tests have lane changes; one-lane grids are unchanged.

  To check in the editor on pegasus:
  1. `TrafficBurstTests.RoundFourMatchesTheStepBeforeIt*` (three tests, not
     `[Explicit]`): before and after round 4, tick by tick, then the saved bytes;
  2. `IdmMathTests` and `TrafficSnapshotDeterminismTests`;
  3. with Burst on, the four `[Explicit]` Burst tests, now with
     `BurstCarFollowingMatchesTheManagedStepWithLaneChanges` (two lanes each way);
  4. `TrafficBurstBenchmarks`: `TrafficTickBeforeAndAfterRoundFour` (both
     ways, managed) and `TrafficStepByPart` (each part's milliseconds and share,
     managed and with Burst).

  **Next (round 5):** keep each agent's place, speed, step, leader and lane
  length in native arrays, and move the gap search and the formula into one
  job. The managed gap arithmetic would then need the same explicit casts,
  because Mono may widen floats. Separately, the jam reroutes are about a
  quarter of the step. How many there are each tick is a behaviour choice as
  well as a cost.

  **Pegasus, round 4 (8 December 2026):** the Burst job gave the managed
  floats on every grid, but Burst no longer saved time. For 1 931 cars the
  gather took 0.743 ms a tick, the job 0.055 ms and the write-back 0.096 ms,
  as much as managed car following (0.784 ms). The whole step took 2.08 ms
  with Burst and 1.88 ms managed. So the gather had to go.

  **Round 5 (M13 wave 4, 8 December 2026): the car table.** Every vehicle in
  a queue now keeps what the job reads in a car table
  (`Simulation/Traffic/TrafficSim.Cars.cs`), kept up to date as the game
  goes rather than gathered each tick:
  - each vehicle's place, speed and flags (moved every tick, on the network,
    finished, let through, waiting), its current step and the next two, and
    its profile's numbers. The agent's own setters write them
    (`TrafficAgent.Distance`, `Speed`, `Step`, `Route` and the rest), and
    the three lane-change lines that change a route step in place say so;
  - for each vehicle, the car ahead in its queue, and for each lane and
    turn, its last car. Every change to a queue goes through `QueueInsert`,
    `QueueRemoveAt` and `QueueSet`, which link them. A game loaded with the
    switch on makes the table from its queues. A car that crosses onto its
    next step keeps its place in the table;
  - its free speed, kept from tick to tick while it stays on the same lane
    or turn. Any change to the water (`WaterRevision`), the snow, the wear
    (`WearRevision`, new) or the weather makes every free speed be worked
    out again. While an emergency vehicle is about, none is kept, because
    its speed through red depends on the signals.

  Each tick only three things stay managed before the job: the free speeds
  that are not kept, each vehicle's power (1 - (v / v0)⁴, as before, since
  Burst's `pow` gives other floats), and copying the table into a native
  array in one block. One job (`TrafficSim.CarFollowingJob`) then finds the
  gap ahead, as `GapAhead` does (the car ahead, or the stop line, read
  from a flat array of its own since #1625, or the last car of the next two steps), and works out the acceleration with
  `IdmMath.Accel`. It leaves two cases to the managed step, which works
  them out as before:
  - a car ahead that is moved by events, whose place walks its queue (on
    coarse lanes);
  - a metro train on moving blocks, whose desired gap comes from its braking.

  Since #1625 a car behind one that has its turn, on a lane with a stop line, is the
  managed step's too (6 in 100 on a signalled grid), and so is one beside a tram track buses use.

  The gap search's sums are now rounded to a float one step at a time, in
  the managed step too (`IdmMath.GapBehind`, `Plus`, `Minus`), as round 4
  said they would have to be. This does not change the managed step's
  floats on runtimes that work floats out in floats, as .NET and IL2CPP
  do: the Unity-free traces of round 4 (every tick's state hash on six
  grids) come out identical before and after, and so does a new trace
  through weather, snow, water, wear, emergency vehicles, a load and a road
  edit. `IdmMathTests.TheGapStepsGiveTheFloatsOfTheSumsTheyReplace` checks
  it too. Round 4's gather is kept behind `TrafficSim.GatherForBurst`, for
  the benchmarks. Nothing new is saved.

  The new tests:
  - `TrafficBurstTests.RoundFiveMatchesTheManagedStep*` (five tests, not
    `[Explicit]`) run the table and the job's code as plain C#
    (`RunCarJobAsManaged`), so they need no Burst. The grids are a signalled
    grid, lane changes, lane changes with stop signs and coarse lanes,
    roundabouts, and the run through weather, floods, a load and a road
    edit. Every tick the table must agree with the agents
    (`CarTableDiscrepancy`), and every acceleration the job gives must match
    the managed step's own, worked out from the agent. Every agent must be
    in the same state bit for bit, and the saved bytes the same;
  - `TheCarTableComesAndGoesWithTheSwitch` turns the switch on, then over
    to round 4's gather, back, and off, with traffic moving;
  - the `[Explicit]` Burst tests run the table in Burst. There are two new
    ones, `...AtRoundabouts` and `...ThroughWeatherFloodsSavesAndRoadEdits`.

  On .NET (freyja, without Burst: the job runs as .NET code), car following
  on the busy grid takes about 0.04 ms before the job, 0.09 ms for the job
  with its copies, and 0.03 ms after it. Managed car following takes about
  0.20 ms, and round 4's gather alone about 0.21 ms. Moving is the same or
  up to a tenth slower, from keeping the table. These are noisy, and Burst
  and Mono differ, so pegasus's numbers decide.

  To check in the editor on pegasus:
  1. without Burst: `TrafficBurstTests.RoundFiveMatchesTheManagedStep*`,
     `TheCarTableComesAndGoesWithTheSwitch`, `RoundFourMatchesTheStepBeforeIt*`,
     `IdmMathTests` and `TrafficSnapshotDeterminismTests`;
  2. with Burst on (Enable Compilation and Synchronous Compilation), the six
     `[Explicit]` tests: `TheBurstJobGivesTheManagedFormulasFloats` and
     `BurstCarFollowingMatchesTheManagedStep` `OnASignalledGrid`,
     `WithStopSignsAndCoarseLanes`, `WithLaneChanges`, `AtRoundabouts` and
     `ThroughWeatherFloodsSavesAndRoadEdits`. A failure names the first
     tick and agent, and the first acceleration the job gave differently
     from the managed step, with its inputs as bits;
  3. the Burst Inspector on `TrafficSim.CarFollowingJob` and
     `TrafficSim.IdmJob`, as in round 3, step 4;
  4. `TrafficBurstBenchmarks.TrafficTickBeforeAndAfterRoundFive`: the step
     managed, with round 4's gather, and from the car table. Then
     `TrafficStepByPart`, each part's milliseconds for all three.

  If 1 and 2 pass, and the step from the car table beats the managed step,
  set `BurstMovementByDefault` to true and remove the `[Explicit]`s in the
  same change. Then run the two-machine state-hash check (a Windows and a
  Linux player). Jam reroutes stay at 16 a tick (`JamSearchesPerTick`,
  Tiago, 8 December 2026).
  **Pegasus, round 5 (10 December 2026): on.** Steps 1, 2 and 4 pass with
  the Burst compiler on (30 of 30, main at 61b99071): every Burst run is
  identical to the managed step every tick, up to 1356 agents, with no
  acceleration left to the managed step. The busy grid's step takes a
  median 1.44 ms from the car table, against 1.82 ms managed and 2.34 ms
  with round 4's gather (2 ms budget). The formula alone is about 16 times
  faster. So `BurstMovementByDefault` is true and the Burst tests are no
  longer `[Explicit]` (Tiago, 10 December 2026). Still to do: step 3, the
  Burst Inspector (it needs the editor's window), and the two-machine
  state-hash check. Managed step by part: car following 42 %, moving 22 %,
  requests 21 %, admission 11 %; moving, requests and admission are next.

  **Round 6 (M13 wave 8, 10 December 2026): admission's tails in Burst, the
  assembly saved, and a trace for two machines.**
  - **Junction admission** (`TrafficSim.AdmissionBurst.cs`). Admission is
    sequential: each vehicle let through changes what the next may do, and
    the rules read signals, emergency vehicles, trams and the ring. So the
    rules stay managed. What moved is the part that reads the queues: whether
    a long vehicle's tail is still on each turn (`TailOnTurn`). At the start
    of admission one job (`TrafficSim.TurnTailsJob`, one lane each) walks every
    lane's queue once from its back, from the car table, which now also keeps
    each vehicle's step before this one. The conflict check (`ConflictInUse`)
    then reads the answers, and each turn's conflicts from flat arrays rather
    than a `HashSet`. The managed way is still used:
    - for a turn whose last vehicle is moved by events (its place walks its
      queue);
    - once any queue has changed since the job (a vehicle moved by events
      let through moves on at once).

    `TailOnTurn` now rounds its two sums to floats, as the job does; this
    changes nothing where floats are worked out in floats. The switch is
    `TrafficSim.BurstAdmission` (`BurstAdmissionByDefault`, **off** until
    pegasus passes). It works only with the car table, so only with car
    following in Burst too. Nothing new is saved.
  - **Tests.** `TrafficBurstTests.RoundSixMatchesTheManagedStep*` (five
    tests, the jobs as plain C#) and `BurstAdmissionMatchesTheManagedStep*`
    (five, in Burst when it is on) cover a signalled grid, lane changes, stop
    signs with half the map coarse, roundabouts, and the run through weather,
    floods, a load and a road edit. Every tail the job told is checked against
    `TailOnTurn` where it is used; every agent must be in the same state bit
    for bit every tick, and the saved bytes must be the same. The runs must
    find buses' tails on turns (`TailsOnChecked`). On .NET (freyja), all of
    them pass, and so do the other traffic tests with the switch on.
  - **Benchmarks.** `TrafficBurstBenchmarks.TrafficTickBeforeAndAfterRoundSix`
    times the managed step, round 5, and round 6. `TrafficStepByPart` now
    also times round 6, with the job as its own part (`AdmissionJob`). On
    .NET without Burst (freyja), the managed part of admission fell from
    0.08 to 0.10 ms a tick to 0.07 ms on the busy grid, but the job, run as
    plain .NET with its copies, took 0.05 to 0.06 ms, so round 6 was slower
    than round 5 there. Most of the job's cost is copying the car table. In
    Burst the walk itself is a few microseconds, and Mono's managed
    admission is several times .NET's, so pegasus's numbers decide.
  - **Not moved: moving and requests.** Moving is sequential too. Each
    vehicle keeps clear of the one ahead after that one has moved this tick,
    in the active list's order, and crossing onto the next step changes the
    queues, the reservations and the requests. A job would have to repeat
    that order exactly. Requests are mostly searches for a way round jams
    and water (the pathfinder), which are not blittable. Both stay managed;
    a later round could move moving's arithmetic (speed, step, the room to
    the vehicle ahead) for queues whose front has not moved yet.
  - **The Burst assembly, in batch mode** (`Editor/BurstTrafficDump.cs`).
    For the Burst Inspector's look without its window, run:

        Unity.exe -batchmode -nographics -projectPath . -executeMethod OpenSquare.Editor.BurstTrafficDump.Run -logFile Logs/burst-dump.log

    It compiles every `[BurstCompile]` job in `OpenSquare.Simulation.Traffic`
    (`IdmJob`, `CarFollowingJob`, `TurnTailsJob`) through Burst's own
    Inspector calls, for the machine's own instruction set and for AVX2.
    It writes the assembly and LLVM's loop vectorisation remarks to
    `Logs/burst-traffic.txt` (`-osburstdump <file>` to change it). At the
    top of the file, for each job and instruction set, it gives:
    - its float mode;
    - how many fused multiply-adds (`vfmadd`…) and approximate reciprocals
      (`rcpss`, `rsqrtss`) it holds, each of which must be 0;
    - how many packed and scalar float operations it has;
    - how many loops were vectorised.

    It quits with 0 when all is clean, 2 when something must not be there,
    and 1 when a job could not be compiled. It is also in the menu:
    OpenSquare > Performance. Burst keeps these calls internal, so a later
    com.unity.burst that renames them makes the file say so.
  - **The two-machine state-hash check** (`TrafficStateTrace.cs`). A built
    player started with:

        OpenSquare.exe -batchmode -nographics -osstatehashtrace 6000 C:\trace\pegasus.txt -logFile C:\trace\pegasus.log

    It builds three test grids with no window: the benchmark's busy grid,
    two lanes each way with buses, motorcycles and people on foot, and
    roundabouts. It runs each for the given ticks with car following and
    admission in Burst, and writes every tick's state hash, and the saved
    bytes' hash every 500 ticks, to the file. Then it quits. Each grid is also
    run with the managed step, and the file says whether it matched every
    tick. The exit code is 0 when done, 2 when a grid differed from the
    managed step, and 1 when the arguments or a run failed. The file holds
    nothing of the machine, so **the files from two machines must be
    byte-identical** (`fc /b`). The processor and the time go to the log. In
    the editor, `-executeMethod OpenSquare.Simulation.Traffic.TrafficStateTrace.RunInEditor -quit`
    with the same switch does the same.
    Each tick's line also carries a hash of each part of every agent's
    state (#981): its place, speed, step, the turn it asked for, and
    admission (let through, why it waits). When two files differ,
    `python3 Tools/ci/state_hash_compare.py first.txt second.txt` names the
    first tick that differs in each grid and the part of the step that wrote
    it: place and step (moving), speed (car following), turn (requests),
    admission. The release workflow runs the trace in the Windows and the
    Linux player of every release, dry runs included, and fails when they
    differ ([CI.md](CI.md), "Releases").
    `TheStateHashTraceIsTheSameTwiceAndMatchesTheManagedStep` runs it twice for
    300 ticks.

  To check on pegasus (then freyja for the trace):
  1. all of `TrafficBurstTests`, with the Burst compiler on, and `IdmMathTests`
     and `TrafficSnapshotDeterminismTests`;
  2. `TrafficBurstBenchmarks.TrafficTickBeforeAndAfterRoundSix` and
     `TrafficStepByPart`;
  3. the Burst assembly dump above, which must quit with 0;
  4. the trace on pegasus and freyja from the same player build, whose files
     must be byte-identical.

  If 1 passes and round 6 beats round 5 in 2, set `BurstAdmissionByDefault`
  to true. The Linux player's check runs in the release workflow (#981):
  start a dry run (Actions > Release > Run workflow) to get both files.
- **OSM street import: a spatial index (issue #566).** Each imported piece
  goes through `RoadNetworkEditor`, whose `FindNode`, `FindSegment` and the
  crossing search scanned every road node and segment, so an import of n
  pieces cost about n² checks. Now `ImportStreetsCommand` runs inside
  `RoadNetworkEditor.WithSpatialIndex`: a grid (`Core/Roads/RoadSpatialGrid.cs`,
  64 m cells) of node points and segment bounds, built from the world when
  the batch starts and kept right by the editor's own `CreateNode`,
  `CreateSegment` and `RemoveSegment` (a split is a removal and two new
  segments; a segment's ground plan never changes once laid, only its
  heights). It only narrows the search: the candidates are tested exactly as
  the scan tests them, and ties among equally near nodes or segments now go
  to the lower persistent id in both the scan and the index (before, the scan
  took the last in the ECS query's order; until #1017 the lower entity index,
  which differs between machines), so the result is the scan's; the
  crossings found are sorted by segment (persistent id), then along it, then
  along the new road. `AddSegmentsAt` reads the node's own segment list under the index.
  Outside the batch (every road tool) nothing changes but that tie rule.
  `RoadSpatialGridTests` compares the grid with a plain scan (seeded boxes
  through adds, moves and removals; nearest nodes on a lattice, where ties are
  many) and times the import's lookups for a 70 × 70 block city (about
  10 000 pieces): 0.15 to 0.25 s through the index against about 6 s by plain
  scan (.NET, debug, freyja). `OsmStreetImportTests` checks in Unity that an
  import through the index builds exactly what the plain scan builds, and
  times a real import of a 24 × 24 town. The bridge obstacle search
  (`RoadNetworkEditor.Bridges`, only for elevated pieces) goes through the
  index too (#592): the roads it may pass over are the segments whose bounds
  meet its own, taken in the order of their persistent id with or without the
  index. So does the roundabout search (`AnalyseRoundabout`): the segments
  whose bounds come within the ring's search reach of its centre, in the
  order of their persistent id either way. A road's tunnel check keeps only
  the tunnel volumes whose bounds come within 100 m of the road's own under
  the index. Not yet indexed: the rail systems check (#433, only for
  railways), and collecting the tunnel volumes (`UndergroundIndex.Collect`),
  which still reads every one.

### The first-hour stall (issue #441) and the economy's hot spots (#550 to #557)

Not measured in the game (no Unity run in this pass); read from the code and
timed in .NET. On a new game the economy does nothing until the first
calendar hour, and then hires the whole town in one step, every resident
being a job seeker; each commute it asks is a car route search plus a public
transport search. What made that slow, and what changed:

- **Every seeker nearer than the best so far was asked** (`SeekerGrid.TakeNearest`),
  so a vacancy next to people who cannot get there asked about all of them,
  again for each hire. Now seekers are tried nearest first and the first who
  can come is hired: the same person as before (ties to the lower person id).
  Each home and workplace pair is asked once a day (`EconomyWorld.CommuteQueries`).
- **A drive between roads not joined at all searched everything reachable
  from the start** before giving up. Now lanes are grouped by turns, lane
  changes and roads in common, and such a drive is no way at once
  (`TrafficTravelTimes.Unjoined`).
- **The commute cache emptied at every fold of the expected congestion**
  (every 5 minutes), so every day's hiring started cold (#550). Drives are now
  routed at the traffic's daily copy of it (saved), and the cache lasts a day.
  Steps of about 12 % were tried first and did not do: in
  `CoreBenchmarks.ExpectedCongestionInStepsOverDaysOfTraffic` (20 000 lanes,
  a weekday's traffic with noise, five days) some lane changed step at 198 to
  204 of the day's 288 folds and 988 to 1 522 lanes a day changed step between
  midnights after the first day, so the cache would still have emptied all day.
- **One search a home** for out-commuters (one per home and region) and for a
  workplace its neighbours cannot reach (#550). Now one search backwards from
  the road link, or from the workplace after 8 refusals, read for every home
  (`Pathfinder.ReachTo`).
- **Each public transport commute re-hashed every line and refreshed every
  headway** before reaching its cache (#551). Now once a tick, then lookups.
- **A household that moved away rebuilt the household index at each lookup**
  (its shopping and wages for the rest of the day, #552). Now only when
  households came or went since the last rebuild.
- **Trip venues: every venue per outing** (#556). Now 1 km squares, ring by
  ring, the same picks.
- **Allocations per household per hour** (#557, the economy's part): the
  sales taxes are read once an hour into a kept list, `IndustryDef.Offers()`
  is a struct enumerator, and a day's leavers leave each firm in one pass.
  The junction admission part of #557 (traffic) is not done here.

`CoreBenchmarks.EconomyFirstHourOfATown`, Release, the same machine (busy
with other work) and the same seeded town, old code against new in one
session, two rounds: **4 399 commute questions before, 670 after**, for the
same 690 hires (the same staff, firm by firm, checked by a hash of who works
where). The time with the stand-in straight-line commutes is the grid's own
scanning, about the same before and after (25 and 72 ms before, 32 and 63 ms
after: the machine's load varied by three times between rounds), and over
the 16 ms worst tick: in the game each question is a car route search (the
pathfinding budgets above: 0.5 ms on a small town, up to 12 ms across a
city) plus a public transport one, so the questions are what the stall was
made of; the grid's scanning (about 40 µs a hire here) is the next thing to
look at. The
economy day of the same town: 38 and 59 ms before, 17 and 32 ms after.

Second pass: 652 questions and 3 searches for many (a stand-in that answers
many at once) for the same hires, the same staff hash.

Still to do: a play-mode measure of the demo town's first hour.

### No hitch at midnight (issue #814)

The day's job matching, the economy's biggest piece of daily work (each
commute asked is a route search in the game), was done at midnight in one
step. Now each firm hires in its own slice's hour, as it produces, and an
hour whose firms have nothing to fill gathers no seekers (docs/ECONOMY.md,
"Hiring through the day"). Midnight keeps the day's bookkeeping, the
leavers and the public posts; the regions take the residents still looking
at the day's last hour. Nothing new is saved.

`CoreBenchmarks.EconomyWorstHourOfATown` times each hour of the benchmark
town's day, and `EconomyFirstHourOfATown` a new town's first hour (Release,
this machine, busy with other work, so noisy; old and new code the same
afternoon):

| | Before | After |
| --- | --- | --- |
| A new town's first hour | 69 to 87 ms, 652 commute questions | 7 to 19 ms, 28 questions (653 over the first day, for 690 hires as before, though not all of the same people) |
| A steady town's ordinary hour | 0.7 to 1.0 ms | 1.1 to 2.6 ms |
| A steady town's midnight | 2.4 ms | about 3 ms |

The stand-in's commutes are straight lines and cost nothing, so the steady
town's midnight barely moves here; in the game each question is a route
search (0.5 to 12 ms, see the budgets above), and those now come a slice at
a time. The price is the ordinary hour: an hour whose firms have a post
open gathers the seekers again (a pass over the households, about 1.5 ms for
the benchmark town's 9 000 seekers), where the old code did it once a day.
Not yet measured in the game.

### Content read once (issue #1030)

Before the main menu shows, the game loads a whole default game; starting a
city loaded it all again. Now:

- **The same packages keep their catalogue.** The installed packages are
  opened once while their folders stay the same (#1011), so a city started
  with the packages the menu's game loaded gets the very same package
  objects, and `AssetCatalog.BuildOrReuse` hands it the catalogue already
  built, with the errors found then. Any change to a package's files opens
  new package objects, and the catalogue is built again. The rulesets, the
  economy and the rest are still loaded per game: the Lua rulesets hold
  state, so they are not shared.
- **The parsed asset files are kept on disk** (`ParsedAssetCache`, in
  `<persistent data>/Cache/Assets`, one file per package version and
  place). Each `asset.toml` is still read, and its kept tables used only
  while its text has the same SHA-256; a changed file is parsed again. A
  damaged cache file is ignored and written again.
- **A language file is parsed once per session** while its text is the
  same (`Translations.Parses`).

`CoreBenchmarks.AssetCatalogueOfTheShippedPackages` (the 73 shipped
packages, 1 071 assets; Release, this machine, busy): built from the files
800 to 1 100 ms; with the parsed files kept on disk 580 to 820 ms; the same
packages again under 0.01 ms. Timed in parts, reading the files takes 370
to 490 ms of it, parsing the TOML 75 to 150 ms and making the definitions
60 to 130 ms; the reading is the packed packages' part (#1011). Not yet
measured: launch to menu and menu to city in the player.

## Running the benchmarks

All benchmark tests carry the NUnit category `Benchmark`. They live in
`Tests/EditMode/`: `CoreBenchmarks.cs` (Unity-free, also in the .NET
solution), `SimulationBenchmarks.cs` (Unity only), `CityImportBenchmarks.cs`,
`GeofabrikCutBenchmarks.cs`, `LampDrawBenchmarks.cs` and
`TerrainDetailBenchmarks.cs`, and some inside test classes that also hold
ordinary tests: `OsmStreetImportTests.cs`, `PathfinderHierarchyTests.cs`,
`RoadSpatialGridTests.cs`, `RouteOverlayTests.cs` and `TrafficBurstTests.cs`.
The helper is `Benchmark.cs`. To list them all:
`grep -rl "Benchmark.Measure(" Assets/OpenSquare/Tests`.

```
dotnet test DotNet/OpenSquare.Pure.sln -c Release --filter TestCategory=Benchmark --logger "console;verbosity=normal"
dotnet test DotNet/OpenSquare.Pure.sln --filter TestCategory!=Benchmark      # everything else
Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testCategory Benchmark -testResults bench.xml
```

Each benchmark warms up, runs its hot path a fixed number of times and
prints one line per result (`[benchmark] name: median, mean, min, max over
n runs; budget, share of it`) to the test output.

**They do not fail on slow machines by default.** A benchmark fails only
when its median is 25 times over budget (`Benchmark.Slack`), which a working
build on any machine, Debug or Release, CI runner or laptop, does not reach
unless something became far slower (an accidental quadratic loop, say). So
they run with the other tests and still catch the worst regressions. On the
reference machine, with a Release build and nothing else running, set:

| Variable | Effect |
| --- | --- |
| `OPENSQUARE_BENCH_STRICT=1` | The budget itself is the limit: a benchmark over budget fails. |
| `OPENSQUARE_BENCH_REPORT=<path>` | Appends every result to a CSV file (`utc,name,runs,median_ms,mean_ms,min_ms,max_ms,budget_ms`), to keep a history. |

The scenarios are seeded (`Benchmark.Seeded`, SplitMix64, so the same on
every runtime) and never touch the game's own state; they don't change how
the simulation behaves. Each also checks its scenario is meaningful (most of
the town is powered, nearly every trip has a route, the streets are busy) so
a benchmark cannot pass by timing nothing.

## Benchmarks over time

A benchmark fails only far over budget, so a path ten times slower than it
was can still pass. To see that, `main`'s runs on **pegasus**, the reference
machine, set `OPENSQUARE_BENCH_REPORT` (in `.forgejo/workflows/unity.yml`),
and each leaves `bench.csv` in its folder of the runner's results folder; the
run's artifact `editmode-results` carries it too. A short script,
`Tools/ci/bench_history.py`, then compares each benchmark's median with the
median of the same benchmark in the last ten earlier runs, and the step's log
shows a `WARNING benchmark ...` line for each that is more than twice as slow
(it needs three earlier runs, and never fails the run). Runs on other
machines, or of other branches, write no report, so the history compares like
with like. Python must be on the runner; without it the step says so.

## Adding a benchmark

When a milestone adds a hot path, add its row to the budget table and a test
with `[Category(Benchmark.Category)]` that builds a seeded scenario at the
milestone's scale and calls `Benchmark.Measure(name, budgetMs, warmup, runs,
action)`. Put Unity-free ones in `CoreBenchmarks.cs` so the .NET run covers
them.

## Frame rate overlay and timings in reports (#1268)

Settings, Graphics, PERFORMANCE, **Show frame rate**: Off (the default), FPS,
or Detailed. It is a small label at the top right of the screen, under the top bar, in the
menus and in the city, refreshed four times a second, and it never takes a
click. `UI/Common/PerfOverlay.cs` collects the numbers every frame (also while
the overlay is off) with `FrameTimingManager` (player setting Frame Timing
Stats, kept on by `Editor/ProjectSetup.cs`) and the frame's own length
(`unscaledDeltaTime`); `Core/Setup/FrameTimings.cs` (Unity-free,
`FrameTimingsTests`) does the statistics.

- **fps and ms**: the average over the last second.
- **CPU main, render**: the average time the main thread and the render
  thread worked in a frame, over the same second. Whichever is near the frame
  time is what holds the frame rate back.
- **GPU**: the graphics card's time for the frame. A dash means the graphics
  API or the editor does not report it.
- **worst, 1% low**: the longest frame and the frame rate of the slowest 1 %
  of frames over the last 10 seconds; they show stutter that the average hides.

A bug report carries the same numbers as one line under its description
(average fps and frame time, CPU main and render time, GPU time, 1 % low), so
that "it runs slowly" comes with data. The developer overlay (Ctrl+F3) is
unchanged.

## Not yet covered

- Frame time: rendering, presentation and UI are not benchmarked. That needs
  play-mode tests in a player build (Unity's Performance Testing package or a
  scripted camera flight through a saved city) on the reference machine.
- A whole ECS world's save and load (`WorldSaver` with every section) on a
  saved M2 city; the benchmarks time the economy's and traffic's chunks and
  the save file, which are most of it.
- Average and worst tick of the whole `SimulationTickGroup` in a running
  city, which needs the same play-mode setup.
- A CI job on the reference machine with strict mode and the CSV history;
  see [CI.md](CI.md).
