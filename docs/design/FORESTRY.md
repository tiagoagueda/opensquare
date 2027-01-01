# Vegetation growth and forestry (#311)

Trees grow over the years, land left to nature grows back, and forestry
fells mature woods and replants them. The logs go into the economy, and
the tree cover follows the trees.

Code: `Core/Forestry/ForestStands.cs` (`ForestStands`, `TreeKinds`,
`ForestResources`), Unity-free and tested in .NET by `ForestryTests`;
`Simulation/Zoning/ForestrySystem.cs` (`ForestrySession`, `ForestrySystem`,
the `forestry.stands` save section). What is built over:
`Core/Forestry/ForestStands.Built.cs`, `Core/Forestry/WoodlandFelling.cs`
(both tested by `BuiltOverWoodsTests`) and `Simulation/Zoning/WoodlandWorks.cs`.

## Stands

The map is cut into 64 m stands (`ForestStands.CellMetres`, 0.41 ha). What
the land-use plan says at a stand's centre decides it: natural land (woods
and heath) holds a **managed** stand, protected land a **reserve**, any
other land none. Where the plan stops being natural the stand stays, as wood
on land **planned** for something else (`StandUse.Planned`): it is drawn, grows
and counts, forestry leaves it alone, and it goes when something is built there
("Building in the woods" below).

Land whose known cover is open holds no stand: sand and bare rock (below) and
**grassland** (prairie, steppe, savanna, mountain pasture; issue #1824,
`LandCover.TreePlan`, `LandCover.Grassland`). It is drawn as grass with lone
trees, with a canopy of 2 %. "Woods" are drawn on natural land only where
its cover is woods or not known. Grass that was not natural in the map's own plan and that
the player plans as Natural grows into woods. In a game from before #1824 the
woods wrongly standing on grassland go when it is loaded, without a sale.

A wood painted with the props tool's forest brush (issue #698) is a stand
too: a stand holding at least 41 trees placed by hand (100 a hectare,
`ForestStands.PaintedWoods`) is managed on any land, regrowing from age 0
when it is new. The trees are counted again whenever a placed asset changes;
thinned below 41, the stand goes. Its trees stay standing when it is felled.

Each stand has a kind of trees, an age, standing timber (m³ a hectare)
and a site factor from the soil under it (`ForestStands.SiteFactor`, the
mean soil fertility of the stand: 0.35 on bare ground rising in a straight
line to 1 from prime soil, 0.75; the fertility already holds the climate,
#120). Trees take poor soil better than crops.

| Kind | Most volume, prime soil | Curve tops at | Felled from | Canopy closes |
| --- | --- | --- | --- | --- |
| Conifer (pine, spruce, fir) | 550 m³/ha | 60 years | 45 years | 15 years |
| Broadleaf (oak, beech, chestnut) | 450 m³/ha | 110 years | 80 years | 20 years |

Which kind a stand is comes from a hash of its index and the climate
(`ForestStands.BroadleafPermille`): 600 thousandths broadleaf in mild, wet
climates (annual mean 6 °C or more, 700 mm or more), 300 in dry ones (under
600 mm), 250 in cold ones.

The first time the stands are laid out (a new game, or a save from before
#311), the woods already on the map come **uneven-aged**: each stand's age
from a hash of its index, 1 to 90 years (conifers) or 1 to 140
(broadleaf), with the timber the curve gives at that age. After that, a
new stand is land newly left to nature: it **regrows from bare ground**,
age 0, no timber, no canopy.

## Growth

Every 30 days (`GrowthIntervalDays`) the stands are brought in line with
the plan and the soil, then every stand ages by the days since and puts on
the timber its curve gives over them: volume = most x site x S(age / top),
S(x) = 3x² - 2x³ up to 1 (only + and x, so the same bits on every
machine). A stand partly felled puts on the same amount, so it grows back
only by its own age; none grows past the most its site holds.

## Forestry

The forestry industry (core.economy's goods.lua) needs the `forest`
resource and now stands on **agricultural** premises: a yard on a rural
plot. It opens where the managed stands of rotation age within 2.5 km of
its yard (`ForestStands.Reach`: the yard's disc and `ReachMetres`) hold at
least 1,000 t of logs (`MinimumMatureTonnes`; 0.7 t of logs a cubic metre
of standing timber, `TonnesPerCubicMetre`). The economy asks the map's
natural resources (`ForestResources`, in front of the deposits'
`ExtractionSites`, hooked up by `FirmSitesHookupSystem`) as for any
extraction site (docs/ECONOMY.md "Natural resources"): a day's logs come
out of the mature stands in reach, at the full rate while they hold a year
of output, slowing over the last year of them.

It fells the oldest mature stands first (ties by index). A stand felled to
the last tree is **replanted** at once, same kind, age 0; one only begun
keeps the rest for another day. Reserves are never felled. So a firm
working its woods harder than they grow runs short, and its output falls,
until the replanted stands come of age again: a rotation.

A forestry firm on a farm works the woods, not the fields: the farm's
fields lie fallow (`FarmingSystem.RoleAt`) and their yield does not scale
its output (`EconomyWorld`). The weather holds it up like other outdoor
work (#339). Under the unlimited-resources cheat it opens anywhere and
fells nothing, as before.

Logs go on to sawmills (lumber) as any other good.

## Building in the woods (issue #1823)

**A change of plan is free and fells nothing.** The same stand is there after a
change and its undo. The plan's legend says how much wood the brush would open
to building, and the request to the council says so too and is minded for it.

**What is built fells the wood under it.** Each stand keeps which of its 64
parts (8 m each) are built over. That share comes off its timber, its tree
cover and its growth, and off what forestry finds there. The ground is the one
the drawn trees keep clear of (`WoodlandWorks.AddEverything`): roads and
railways (not over deep tunnels), plots, services, placed things of 25 m² or
more, goods terminals and yards, airports, heliports and seaplane bases, power
stations and other utility buildings, depots, stations and platforms on the
ground (not those in tunnels), a solar farm's whole outline, a monorail depot,
and reservoirs at their full level. Not yet: dam walls, canals, cable car
stations, street lifts and the surface parts of tunnel halls.

**The fee and the timber** are those of an area cleared with the bulldozer
(`WoodlandFelling`): the ruleset's `road_costs.woodland.replanting_per_ha` for
each hectare with trees, and the logs sold once, at the price of logs
(`sale:timber` in the budget). Whoever pays the fee has the timber: the city
sells nothing from a work the state pays for, nor from woods the state clears
without a fee. The bulldozer shows the timber's money beside the cost.

| What is built | Who pays the fee, and when | Permit |
| --- | --- | --- |
| The city's roads, tracks, roundabouts, wider roads | The city: part of the price shown before | From the state, above 1 ha of wood in one work |
| The state's roads and railways | The state | None |
| Houses, shops, works on a plot | The developer, who keeps the timber | Comes with the building permit, so growth never waits for it |
| Public services | Whoever pays for the building, in its price | Comes with its approval |
| Airports and their parts, heliports, seaplane bases | The city, in the price | Comes with their approval |
| Goods terminals and freight yards | The city, in the price | From the state, above 1 ha for the whole yard |
| Power stations, solar farms and other utility buildings | The city, in the price; under a concession nobody | From the state, above 1 ha for each; under a concession none |
| Depots, stations, platforms, stations from parts or a preset | The city, in the price, at the order | From the state, above 1 ha for each; a preset station counts as a whole |
| Dams | Whoever pays for the dam, at the order, the streets it moves included | Comes with their approval |
| Anything else (props, what a scenario's script builds) | The city, once a day; under 0.1 ha nothing | None |

**The permit** is asked for with "Ask the state to build this", after a click
on a road, grid or building site that needs it (`LobbyForFellingCommand`). It costs nothing,
fells nothing and marks the stands. It lasts until a work fells wood in the
stand, and that uses it up; the next work there needs, and may ask for, its own.
Whoever holds `state.oversight` needs none, nor does a game without politics.
The road, utility, station and transport tools tell of it before the click
(`WoodOnClick`), with the fee, and the command refuses it again. It comes before
any vote on the work itself. No roundabout is large enough to need one (the largest is 0.4 ha).

One work is one command: a grid, a set of parallel strands or a pasted
blueprint counts as a whole, and nothing of it is built when it needs a permit
it has not got. So does a whole street widened at once (`RebuildStreetCommand`;
one of more than 256 pieces is sent, and counted, in several) and the roads
swapped over an area. Pieces of a road drawn one after the other are works of
their own, each measured alone.

**An undo gives everything back**: the fee, the timber's money and the very
same trees (`ForestStands.BeginTakingBack`). Each stand notes what a command
felled for as long as it can be undone, in the save too, so every machine
gives back the same. Commands are told apart by a number
(`ForestStands.LastFelling`), which the undo carries: those ordered while the
game is paused all apply in one tick. Ground that works share comes back with
the last of them to be undone, in any order, and the money goes to the
municipality that paid. A road's ground works stay paid, as for any undo.

**A dam's wood is felled at the order** and held as felled until its reservoir
is there (`ForestStands.Hold`), so nothing else built there pays for it again;
a dam given up lets it grow back.

**When a work goes**, its parts grow back as young growth where the land is
natural in the plan; elsewhere the ground stays bare. The stands are compared
with what stands on the map once a day (`WoodlandWorks.Reconcile`), and only
when something that is built, the ground or the plan changed. A second look
changes nothing, so a machine that joined and one that did not stay alike. Only
the tree cover and green space round the stands that changed are worked out
again (`GreenCover.Refresh`), at once when a forestry firm or a work fells. What
a wildfire burns the stands lose once a calendar hour, or when it is out
(`ForestStands.BurnLater`, `TakeBurnt`), and what waits is saved: whoever joins
sees the same trees.

**An exported map or scenario** keeps the woods painted on open land: its cover
says woods there (`LandCover.CoverWithPlanted`), or they would open as grassland.

**The scenario editor** fells free of charge, and natural land painted there
comes with a grown wood of mixed ages, which goes when it is painted over.

A game from before #1823 has everything already built taken off its stands on
the first day, without a fee or a sale.

## Tree cover

The tree cover layer (`tree-cover`, [LAYERS.md](LAYERS.md) "Tree cover and
green space") takes each stand's canopy on natural and protected land
(`ForestStands.CanopyOf`): 0.5 for managed woods and heath, 0.6 for
reserves (the land cover's old defaults), times the share of its canopy
closing age it has reached, times the share of the timber its age would
hold that is still standing. It is rebuilt every time the stands grow, so
felled woods thin the cover and the heat island, land value and wellbeing
follow within a month.

## Saving

`forestry.stands` (version 3, Order 417, after the farm fields): whether
there are stands, then the format, the grid's origin and size, the last
day trees grew, whether they were laid out, the tonnes felled and stands
replanted all game, then every stand by index: use, kind, age, standing
timber, site factor, the stands cleared with a permit, and (version 3) what
is built over, which stands may be felled, what the last minutes' commands
felled and paid (for their undo) and the ground held for dams. A save without it lays the woods out afresh,
uneven-aged. On a growth day the layout catches up before the trees grow,
so a loaded game grows as the saved one would.

## Seeing the woods (issue #681)

- **The woods view** of the Food and timber map mode ([FARMING.md](FARMING.md)
  has the other two) colours each 64 m stand: managed woods young (canopy
  not yet closed), growing, or **ready to fell** (old enough, with timber
  standing); reserves, which are never felled; and stands with no timber
  standing, felled or burnt and growing back. The note says what is under
  the camera (the trees, their age and the timber standing) and, for the
  town, the hectares, the timber and how much of it is ready.
- **A stand's card:** with the map mode on its woods view, a click on woods
  shows the trees, their age against the age they are felled at (a bar),
  the timber standing, and the yards (firms that work forest) whose reach
  covers it (`ForestStands.Reach`), or why none does.
- Stands that were burnt and stands that were felled look alike (no timber
  standing, young): the game does not tell them apart.

Invented maps made with woods (issue #956) start with Natural land where
their land cover is woods, heath, wetland or rock ([MAPS.md](../MAPS.md),
"Woods, heath and rock on invented maps"), so they get stands as real maps
do; heath, wetland and rock get stands too, on their poorer soil.

The beaches and dunes of a real map hold no stands (issue #1628, beaches of
pebbles #1652): where its `cover` layer says sand, or rock marked
`LandCover.Treeless`, at a stand's centre, the stands, the tree cover and
the landslides' roots read the plan as unplanned (`TerrainMap.TreePlanAt`,
`LandCover.TreePlan`).

The bare ground of an invented map's landforms (#961) holds none either
(issue #1651): dunes, salt pans and fresh lava, just where they are drawn so
(`LandformField.BareAt`). `TerrainMap.CoverForTrees` gives `TreePlanAt` that
ground as a layer on the plan's cells, kept and never saved. It is found in
the same pass as the plan's tiles, so a new game starts as fast as before;
worked out on its own it would take 3 to 5 s more on a map of 24 km all of
volcanic rock, and minutes on one of 100 km. Rock on cliffs and cold heights keeps its thin
stands: only the lava is bare.

**Only maps made since #1651.** The map says so itself: `TreelessGround` in
the `Landforms` block of its `map.json`, which every save carries, so all
players of a game read the same. A map made before does not have it, and its
games, also new ones started on it, keep the stands and the timber they had
on dunes, pans and lava.

## Not yet

- Placed tree props do not age or grow; only the stands do. Since #956 the
  stands are drawn ([MAPS.md](../MAPS.md) "Woods drawn"): young stands as
  small trees, felled and burnt ones bare, each stand's kind as its biome's
  conifers or broadleaves, in their seasons; a stand on a nature reserve
  of an invented map (#956) is a reserve, never felled.
- Abandoned farmland that stays farmland in the plan does not regrow:
  only land the plan gives back to nature does.
- One kind of tree per stand; no eucalyptus or cork rotations, thinning,
  coppice, wildfire, pests or storms.
- Forestry yards are only on agricultural premises (natural zones grow no
  buildings).
- No console command for stands yet. The map mode and the card are below.
- Fisheries now fish the map's water: [FISHING.md](FISHING.md) (#218).
