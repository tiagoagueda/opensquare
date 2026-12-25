# Vegetation growth and forestry (#311)

Trees grow over the years, land left to nature grows back, and forestry
fells mature woods and replants them. The logs go into the economy, and
the tree cover follows the trees.

Code: `Core/Forestry/ForestStands.cs` (`ForestStands`, `TreeKinds`,
`ForestResources`), Unity-free and tested in .NET by `ForestryTests`;
`Simulation/Zoning/ForestrySystem.cs` (`ForestrySession`, `ForestrySystem`,
the `forestry.stands` save section).

## Stands

The map is cut into 64 m stands (`ForestStands.CellMetres`, 0.41 ha). What
the land-use plan says at a stand's centre decides it: natural land (woods
and heath) holds a **managed** stand, protected land a **reserve**, any
other land none. A stand built over or ploughed up goes.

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

`forestry.stands` (version 1, Order 417, after the farm fields): whether
there are stands, then the format, the grid's origin and size, the last
day trees grew, whether they were laid out, the tonnes felled and stands
replanted all game, then every stand by index: use, kind, age, standing
timber, site factor. A save without it lays the woods out afresh,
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
