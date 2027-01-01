# Sky, weather and seasons

The sun, the moon, day and night, the seasons and the weather, for the real
place a map is made from. Decided with Tiago on 19 November 2026: real sun and
moon positions from the map's latitude and longitude and the calendar clock;
a deterministic weather simulation from the seeded random streams with a
climate per map; the weather exposed to the other systems; climate change off
by default.

## Where things are

| Piece | File |
| --- | --- |
| Sun and moon positions, phases, sunrise and sunset | `Core/Sky/Astronomy.cs` |
| Civil time zones and summer time (calendar time is local time) | `Core/Sky/TimeZones.cs`; which place keeps which: `Core/Sky/WorldTimeZones.cs` |
| Climate normals per month, and the shipped stations | `Core/Sky/Climate.cs`, `Core/Sky/ClimateCatalog.cs` |
| The world grid of climate and hazards that ships with the game | `Core/Sky/WorldClimate.cs`, written by `Tools/climate/build_world_climate.py` |
| The seasons of rivers, and which lands are dry | `Core/Sky/RiverRegime.cs` |
| A map's own climate file (`climate.json`) | `Core/Sky/ClimateFile.cs`; written and read by `Core/Terrain/MapStorage.cs` |
| Weather state, the hourly weather model, its random stream | `Core/Sky/WeatherState.cs`, `WeatherModel.cs`, `SkyRandom.cs` |
| What the weather means for other systems | `Core/Sky/WeatherEffects.cs` |
| Sky at a moment, street lamps and lit windows | `Core/Sky/SkyNow.cs` |
| Current weather for managed code | `Core/Sky/WeatherReport.cs` |
| Map place, zone and climate; ECS singleton | `Core/Sky/Ecs/SkySession.cs`, `Core/Sky/Ecs/WeatherNow.cs` |
| The system that advances the weather, and its save section | `Simulation/Sky/WeatherSystem.cs`, `WeatherSaveSection.cs` |
| Commands that force weather or move time on | `Commands/SkyCommands.cs` |
| Console commands `time`, `weather`, `climate` | `UI/Console/SkyConsoleCommands.cs` |
| Light, sky, fog, lightning, shader globals | `Presentation/Sky/SkyPresenter.cs` |
| Street lamps | `Presentation/Sky/StreetLampPresenter.cs`, `Resources/Shaders/LampGlow.shader` |
| Festive lights | `Core/Festivities/FestiveLighting.cs`, `Presentation/Sky/FestiveLightPresenter.cs` |
| Building at night: the ambient lift and the cursor spotlight | `Presentation/Sky/NightWork.cs`, `CursorSpotlight.cs`, `Resources/Shaders/LampPool.shader` |
| Overlays, lamps and other flat colour, the same by day and night | `Presentation/Rendering/CityMaterials.cs`, `ViewColours.cs`, `Resources/Shaders/Overlay.shader` (no fog), `UnlitInFog.shader` |
| Rain and snow | `Presentation/Sky/WeatherParticles.cs`, `Resources/Shaders/Precipitation.shader` |
| Star sphere, star field, the moon's lit side; the cloud layer | `Core/Sky/NightSky.cs`, `Core/Sky/CloudLayer.cs` |
| Stars, the moon's disc, cloud shadows | `Presentation/Sky/SkyLayersPresenter.cs`, `Resources/Shaders/Stars.shader`, `Moon.shader` |
| Seasons, snow and wet ground on the terrain | `Resources/Shaders/Terrain.shader` |

Everything in `Core/Sky/*.cs` is plain C# and runs in the .NET tests
(`SkyTests`, `NightSkyTests`).

## Time and place

The calendar clock shows **local civil time**, the time on the clocks of the
map's place; the top bar's clock tooltip names the zone and today's offset
("Local time: Europe/Madrid (UTC+2)"). The simulation runs on that clock
(opening hours, rush hours, lit windows all follow local time). Only the sun
and the moon need UTC: `SkyNow.At` turns the local calendar moment into UTC
with the zone (`TimeZones.ToUtc`) and works out the sun from UTC and the
map's longitude, so solar time is never confused with clock time: in Madrid,
an hour west of its zone's meridian, the sun is highest at about 14:20 on a
summer clock, as it is there.

Zones are offline and compact (issue #1819): `Resources/Data/time_zones.bytes`
(159 KB, 287 zones) says for every twentieth of a degree of land, and some
50 km of sea beside it, which IANA zone it keeps, with each zone's standard
offset, to the minute (Mumbai's UTC+5:30, Kathmandu's +5:45), and its
summer-time rule: European, North American, Australian, New Zealand's,
Chilean, Cuban, Egyptian, Israeli, Lebanese or none (`DaylightSaving`; in the
south it runs over the new year). `Tools/climate/build_time_zones.py` makes it
from Natural Earth's states and provinces and the IANA database (2026f, both
public domain). The rules are the ones in force at the end of 2026, for every
year of the game: Manitoba, Alberta and British Columbia have since stopped
changing their clocks, the Northwest Territories too (Inuvik is on UTC-6), and
Morocco is back on UTC since 20 September 2026 (release 2026c of the IANA
database: "Morocco moves to permanent +00 on 2026-09-20"; its source is decree
2.26.530 in the kingdom's Bulletin officiel 7521,
https://www.sgg.gov.ma/BO/AR/3111/2026/BO_7521_Ar.pdf). Lord Howe Island has no
half hour of summer time. China is on its one official time, so its far west is up to 3 hours ahead of the sun;
the only other clocks more than 2.5 hours off are those of the Northwest
Territories, of the north of Greenland and of a few islands of Alaska. The
overseas parts of France and of the Netherlands have their own zones, not their
capitals'. The countries of Central Europe share the name `CET`, which the
building styles read. Far out at sea it is the nautical zone (longitude / 15, no
summer time), named `Etc/GMT-1` and so on.

A real map records its zone's name in `map.json` (`"TimeZone":
"Europe/Lisbon"`) when it is built, so the zone goes with the map and can be
changed by hand; `TimeZones.ForMap` uses it when it knows the name and the
place's zone otherwise (older maps have none). Maps made before the table
stored the nautical zone for most of the world; when a map opens with just
that name, it gets its place's zone (`TimeZones.Known`), and any other name
stays. Invented maps sit in Lisbon
and keep its clocks. (The tide still reads the calendar as UTC, which is the
same thing in Lisbon in winter.)

### Day and night at their own speed (issue #711)

At the faster calendar paces a calendar day passes in a couple of minutes (two
at a month an hour), so a sky that followed the calendar would flicker between
day and night. `StreetClock` (`Core/Sky/StreetClock.cs`) keeps the hour the sky,
the street lamps and the lit windows are drawn at to one turn in eight minutes
of play (`StreetDaySeconds`) whenever the calendar day would be shorter than
that: at a month or a quarter an hour. The date, so the season and the sun's
height for the time of year, still follows the calendar, and the hour carries
on smoothly through the calendar's midnights. At a day or a week an hour the
sky shows the calendar's own hour. It is a view of the movement clock, read
only by the sky presenter: people's days, opening hours and everything else
that is simulated keep the calendar's hour, so nothing saved or shared
changes. The street clock starts at the calendar's hour (`StreetClockAnchor`):
when a city opens, new or loaded, and whenever the pace turns from a slow one
to a fast one, it is set to show the hour the top bar shows, then runs its own
eight-minute day from there, so a saved town opened at four in the afternoon
is in daylight, not in whatever hour its tick count would give. A new game
therefore opens with its calendar and its sky at the same hour: new games,
sandbox or scenario, start the calendar at eight in the morning
(`GameCalendar.NewGameStartHour`), in daylight; a loaded save keeps its own
hour. Turning back to a slow pace shows the calendar's hour
again; `-ostime` anchors the street clock to the hour it asks for. Photo mode still shows the moment
it is given. Not yet: a setting to turn it off or to change the length of the
street day.

## Sun and moon

Meeus' low-precision formulas: the sun to about 0.01°, the moon to a few
arcminutes, with phase (lit fraction, waxing or waning, age) and distance.
Tested against the 2026 equinox and solstice, Lisbon's sunrise and sunset
times, and the eclipses of 17 February and 3 March 2026.

## Climate

`ClimateCatalog.ForPlace` gives a real map the normals of the nearest shipped
weather station within 40 km (Lisboa, Porto, Faro, Bragança, Funchal, Ponta Delgada:
rounded from the IPMA 1981-2010 normals), and everywhere else on land those of
the world grid ("The world grid" below). Only far out at sea and in Antarctica
is it a generic climate from the latitude. A climate holds, per month: mean temperature, daily range,
precipitation, wet days, fog days, thunder days, wind speed and its usual
direction. Monthly values are blended day by day, so the seasons turn
smoothly. Station height plus the standard lapse rate (6.5 °C per km) gives
the temperature and the snow line at other heights.

Adding a weather station is adding its normals to `ClimateCatalog`.

### The world grid (issue #1819)

`Resources/Data/world_climate.bytes` (925 KB) holds the climate and the
natural hazards of the whole world, so a real map needs no network for them.
`WorldClimate` reads it. The file holds whole numbers only, and a place is
blended from the four cells around it with sums and products, so every machine
reads the same climate.

| What | Cells | Source | Licence |
| --- | --- | --- | --- |
| Mean temperature, daily range, rain and wet days of each month, 1991-2020 | 0.5° | CRU TS 4.09 (Harris et al. 2020), Climatic Research Unit, University of East Anglia, and Met Office | Open Government Licence v3 |
| The height of the cells' land | 0.5° | Copernicus DEM GLO-90, the mean over the cell's land | Copernicus WorldDEM-90 licence: free, with notices |
| Wind speed and direction of each month, 2001-2020 | 2.5° | NASA POWER 10 (MERRA-2) | CC BY 4.0 |
| Earthquakes: 475-year shaking, largest magnitude, usual depth | 1° | the USGS's own entries of its catalogue (ComCat, `catalog=us`), 1973-2025; NOAA NCEI/WDS significant earthquakes for the largest magnitudes | public domain; "unrestricted" (no licence named) |
| Tornadoes a year | 1° | NOAA Storm Prediction Center 1996-2025; elsewhere national counts: Japan from Niino et al. (1997), Europe from Dotzek (2003), the rest from Goliger and Milford (1998) | public domain; figures cited |
| Storm surges of the coasts | 0.5° | COAST-RP v2 (Dullaart et al. 2022), less the tide of EOT20 | CC BY 4.0 |

The words that allow each:

- **CRU TS 4.09** (https://crudata.uea.ac.uk/cru/data/hrg/cru_ts_4.09/): "These
  datasets are made available under the Open Government Licence. You are free to
  use this dataset but you must acknowledge the source of the information. Please
  use the attribution Climatic Research Unit (University of East Anglia) and Met
  Office."
- **Copernicus DEM GLO-90** (licence COP-DEM-GLO-90-F, "Global 90m Full, Free &
  Open", articles 3 to 6): the rights of "reproduction", "distribution",
  "communication to the General Public" and "adaptation, modification and
  combination with other data and information" are "worldwide and without
  limitation in time" and "free of charge". It asks for a notice, for a sentence
  on liability and that no endorsement is implied: all in CREDITS.md.
- **NASA POWER** (https://nasa-power.s3.amazonaws.com/LICENSE.txt): "Attribution
  4.0 International"; "There are no restrictions on the use, access, and/or
  download of data from the NASA POWER Project. We request that you cite the NASA
  POWER Project" (https://registry.opendata.aws/nasa-power/).
- **USGS** (https://www.usgs.gov/information-policies-and-instructions/copyrights-and-credits):
  "USGS-authored or produced data and information are considered to be in the U.S.
  Public Domain." The catalogue also holds entries of other networks, ISC-GEM's
  (CC BY-SA) among them: none is used. The USGS published its own solution for
  the quakes of California and Alaska too, so these regions keep their quakes.
- **NOAA significant earthquakes** (record gov.noaa.ngdc.mgg.hazards:G012153,
  https://doi.org/10.7289/V5TD9V7K): "Access to this dataset is unrestricted". It
  names no licence and asks to be cited.
- **Tornadoes** (https://www.weather.gov/disclaimer): "The information on National
  Weather Service (NWS) Web pages are in the public domain, unless specifically
  noted otherwise, and may be used without charge for any lawful purpose".
- **COAST-RP** (https://doi.org/10.4121/13392314.v2): "Licence CC BY 4.0".

Full citations are in `Assets/ThirdParty/CREDITS.md`; how each hazard is worked
out is in [design/DISASTERS.md](design/DISASTERS.md) ("How strong a place's
hazards are"). WorldClim, TerraClimate and the GEM hazard map were left out:
their licences do not let the game pass them on, or not in every use. Later
releases of CRU TS have another licence too: stay with 4.09.

The temperature is brought from the cells' height to the map's mean land height
at 6.5 °C a km (`ForPlace`'s `height`), so a city in a valley has its own air.
A wet day has 1 mm of rain or more; CRU counts from 0.1 mm, and the script
turns one into the other. No open grid has days of fog and thunder: they are
estimated from the wet days and the warmth (`WorldClimate.ThunderDays`,
`FogDays`).

`WorldClimateTests` holds it to the published normals of 32 cities on every
continent, from sea level to Lhasa (WMO World Weather Information Service):
January and July within 3 °C, the year's rain within 35 %. A cell is some 50 km
across, so the rain of a place in the lee of hills or on a sharp coast can be
well off: Reykjavik has 1,093 mm (798 at the station), Honolulu 1,747 (434).
In the high valleys of the Andes the temperature may be 2 to 3 °C off (Quito,
Bogotá). In some 200 cells, 0.3 % of the land, it may be 1 °C off or more, 7 °C
at worst, because CRU's temperatures seem to have been worked out with another
height than the ground's: mostly the south of Venezuela, the coasts of Greenland
and the central Andes, then parts of Cameroon and Borneo. A map's `climate.json`
can be edited where that matters.

To make the tables again: `uv sync --extra climate`, then the two scripts in
`Tools/climate`, whose headers name each file to download (about 2 GB). The
heights come first, with `fetch_elevation.py`: it reads only the smallest overview
in each tile of the DEM, an average of the full one, and leaves out the sea (a
height of exactly 0) but not land below it. The DEM is of the surface, so woods
and roofs count, a few metres at most in a cell's mean.

### The seasons of rivers (issue #1819)

`RiverRegime` works out from a climate how the rivers that come in over the
map's edge swell and shrink through the year: twelve shares, thousandths of the
mean, that average 1000. It is a monthly water balance after Thornthwaite and
Mather (1955): rain and melting snow, less what the warmth evaporates
(Holdridge 1967: 58.93 mm a year for each degree above freezing, up to 30), fill
a soil that lets more run off the fuller it is, and springs give part of it
back later. No month has less than 150: deep springs and lakes upstream. In a
dry land none has less than 500: a river that reaches a desert town comes from
wetter land far off, whose seasons the town's own sky does not tell, and nearly
always by way of large dams (the Nile, the Colorado). That figure is assumed, not
measured. So a
river floods with the monsoon in Delhi, at the thaw in Moscow, in winter in
Lisbon and in June to September in Perth. The rivers' inflow, the start of a new
map's reservoirs and the driest month a dam is planned for all use it.

The same balance says which lands are dry (`RiverRegime.IsDry`: the year's rain
is under half of what the warmth could evaporate). There a real map's seasonal
rivers and lakes are dry ([MAPS.md](MAPS.md), "Dry river beds").

**Climate types** (issue #595). An invented map has no place, so the player
picks a climate type for it, named for anyone anywhere rather than by a
weather station: Temperate, Mediterranean (the default), Subtropical,
Continental, Subarctic, Tropical and Desert (`ClimateCatalog.Types`), each
with one line on its character under the choice. Temperate, Mediterranean and
Subtropical take the Porto, Lisboa and Funchal normals; the others take
approximate, rounded 1991-2020 normals of a representative station (Warsaw,
Oulu, Bangkok, Riyadh), which are never picked by place. Packages cannot add
types yet.

**A map's own climate.** A map folder can hold `climate.json`: the same
twelve monthly values of each series as a station (January first), a name,
the station height, and where the numbers came from:

```json
{
  "Version": 1,
  "Name": "Lisboa",
  "Source": "Weather station Lisboa, 4 km away: IPMA 1981-2010 normals, rounded",
  "StationHeight": 77,
  "MeanTemperature": [11.6, 12.6, 14.9, 15.9, 18.3, 21.4, 23.3, 23.8, 22.4, 19.3, 15.4, 12.8],
  "DailyRange": [...], "Precipitation": [...], "WetDays": [...], "FogDays": [...],
  "ThunderDays": [...], "WindSpeed": [...], "WindFrom": [...]
}
```

It is written when a real map is built (`MapStorage.WriteTiles`: a near
station's normals, or the world grid's at the map's height) and when a
generated map is saved to a folder with its chosen climate
(`MapStorage.WriteProcedural`). The new-game screen's generated map has a
**Climate** choice of the climate types; the map keeps the type's id in its
`map.json` (`"Climate": "mediterranean"`), which a save carries, so it needs no
folder. Maps and saves made before the types name a weather station there
(`"Climate": "Porto"`), which still loads. When a map opens, `SkySession`
takes the climate from its `climate.json`, else the chosen type or weather
station, else the weather stations near its place.
A real map made before the world grid has `"Source": "Generic climate from the
latitude"` in its file; when it opens it gets its place's climate from the grid
instead, a running city's map too. The file itself is left alone, and one with
any other source, or whose numbers are no longer those the game wrote, is used as
it says.
A file that is missing, newer, or wrong (a series that is not twelve
numbers, more wet days than days) is skipped with a warning and the stations
are used. The text is written in a fixed order with invariant numbers to four
decimals, so the same climate always gives the same file; the weather drawn
from it stays deterministic. The console's `climate` command shows the
climate in use.

## The weather model

`WeatherModel` runs once per **calendar hour**, whatever the pace:

- **At midnight** it plans the day from the climate's normals for that day of
  the year and from yesterday: wet or dry (a two-state chain, so wet and dry
  spells last), how much rain (exponential around the wet-day mean) and when,
  thunder, morning fog on calm dry days, the day's temperature anomaly
  (carries 70 % over to the next day), wind strength and direction, cloud.
- **Each hour** follows the plan: rain heavier mid-spell, clouds thicker
  around it, temperature from the normal, the anomaly and a daily swing
  smaller under cloud, wind stronger in the afternoon and in storms, fog
  densest after dawn. Rain, sleet or snow by temperature. Snow piles up below
  freezing and melts above it; rain wets the streets and sun and wind dry
  them.

Twenty simulated years of Lisbon reproduce its monthly temperatures within
1 °C and its rainfall within 15 % (`SkyTests`).

**Determinism.** Random numbers come from `SkyRandom` (integer SplitMix64)
seeded by the world seed and the day or hour number, so the weather of an
hour depends only on the seed, the map's place and the hours before.
`WeatherNow` (an ECS singleton) holds the state; the `sky.weather` save
section stores it with the climate-change setting.

**Climate change** is `GameSetup.ClimateChange`, off by default, chosen on the
new-game screen. When on, temperatures rise by 0.025 °C a year from the game's
start year, summers get warmer and drier, and storms and downpours heavier.

**A drought's dry spell** (issue #351) is on `ClimateSettings` too
(`DryFromDay`, `DryDays`, `DryStrength`, from `DroughtSession` through
`SkySession.Settings`): a blocking high for months. `DrynessOn(day)` rises
over 20 days, holds and eases off over the last 20; at full dryness the day's
plan has a fifth of the usual wet days (`DryWetDayCut`), 30 % less rain on
those (`DryAmountCut`), clearer skies, and a warm anomaly building to about
2 °C (more in summer). Outside a spell the weather is unchanged. See
"Drought" in [design/DISASTERS.md](design/DISASTERS.md).

## Reading the weather from other systems

```csharp
// Managed code (utilities, audio, economy):
WeatherState w = WeatherReport.Current;
float water = baseWater * WeatherEffects.WaterDemandFactor(w);
float power = basePower * WeatherEffects.ElectricityDemandFactor(w);
WeatherReport.HourChanged += OnWeatherHour;
WeatherReport.ConditionChanged += (from, to) => ...;

// Burst jobs and systems:
WeatherState w = SystemAPI.GetSingleton<WeatherNow>().State;

// The sky at a moment (sun height for solar panels, darkness for lights):
SkyNow sky = SkySession.SkyAt(clock.CalendarMs);
float sun = WeatherEffects.SolarIrradiance(sky.Sun.ElevationDegrees, w.CloudCover);
```

`WeatherEffects` has electricity, heating and water demand factors, a
traffic speed factor (rain, snow, ice, fog) and a headway factor (the longer
gap drivers leave in bad weather), an outdoor activity factor
(leisure, tourism), solar irradiance, wind at a height (turbines), runoff for
storm drains, and when roads need gritting or ploughing. `WeatherState` also
carries lightning strikes per hour (fires, power lines), wind direction (air
pollution drift), snow on the ground and recent rainfall (floods).

**The wind as things feel it** (`Core/Sky/WindField.cs`, #383). The weather
saves each hour's mean wind, strongest gusts and direction (`WindSpeed`,
`WindGust`, `WindFrom` in the `sky.weather` save section). `WindField.At(w,
seconds)` adds the gusts and veering within the hour as a fixed function of
the movement clock (three slow waves that rise to the gusts only now and
then; the direction swings up to 8° either way, less in a strong wind), so
nothing more is saved and every player sees the same wind. Views ask
`WindField.Now(seconds)` (from `WeatherReport.Current`; calm with no
weather), which gives a `WindSample`: `Speed` in m/s, `Strength` 0 calm to
1 a gale (18 m/s; the `wind` animation driver), `FromDegrees`, and unit
ground vectors `UpwindX/Z` and `DownwindX/Z` (X east, Z north). Smoke
drifts along the downwind vector; flags, vanes and turbines use it through
`WindParts` (see [ASSETS.md](ASSETS.md), "Wind-driven parts"). It also
has a turbine's curve: `TurbineRpm`, `TurbinePower` (cut-in 3 m/s, rated
12 m/s, cut-out 25 m/s at the hub) and `TurbinePermille(w)` for an hour's
output. The wind farms of the utilities (#43, `Core/Utilities/WindFarms.cs`)
use that curve for every turbine, with its own hub height, the site's
exposure, the open sea and the wakes of turbines upwind; see
"Wind farms, on land and offshore" in [design/NETWORKS.md](design/NETWORKS.md).

Traffic uses the speed and headway factors: `TrafficSystem` reads
`WeatherNow` once a tick and passes them to `TrafficSim.SetWeather`, so cars,
buses and bikes slow down and keep further apart in rain, snow, ice and fog
(people on foot slow half as much; trams and trains are not affected). It
reads the simulated state, not `WeatherReport` or the sky on screen, so the
traffic stays deterministic. See [docs/design/TRAFFIC.md](design/TRAFFIC.md).

### Weather in people's days, building sites and the economy (issue #339)

All of these read the simulated, saved weather (`WeatherNow`), never the sky
on screen, so they replay alike; none adds saved state. The numbers are pure
functions in `WeatherEffects`, tested in .NET (`WeatherActivityTests`).

- **The day's outlook.** Systems that decide a whole day at midnight use
  `WeatherEffects.DayOutlook`: the weather moved on, on a copy, to 15:00 of
  that day (`OutlookHour`), so it carries the day's plan (wet or not, how
  long and how hard it rains, a storm) and its afternoon heat. Forced weather
  counts. `WeatherOutlook.TryForDay` (`Core/Sky/Ecs/WeatherNow.cs`) reads it
  for the simulation.
- **Shopping and going out.** `DayPlanSystem` keeps each person's shopping
  trip with `ShoppingTripPercent` chance (100 on a dry day, 92 on a wet one,
  82 in a downpour, 75 in a storm, deep snow, a heat wave or hard frost) and
  their leisure outing with `LeisureTripPercent` (45 + 55 times
  `OutdoorDayFactor`, the outdoor factor weighted by the wet share of the
  day: indoor outings carry on). The trip home goes with the trip out (one
  seeded draw per person, day and purpose, `DayPlanSystem.KeepForWeather`).
- **How people travel.** Mode choice multiplies the walking and cycling time
  by `WalkWeatherFactor` and `BikeWeatherFactor` of the hour
  (`TripOptions`, set by `TransitDemandSystem`): rain, snow and ice, heat,
  cold and, for bikes, wind push people to the bus and the car.
- **Health.** `LifeCycleSystem` scales the day's death risk by
  `HeatColdMortalityPercent` of the outlook: 4 % more per degree of afternoon
  heat above 30 °C, 1.5 % per degree below 0 °C, at most 2.5 times. The
  excess is almost all among the old, who are almost all the deaths. The
  outlook is first warmed by the heat island where people live
  (`HeatIslandSession.HomesDegrees`, the mean over households, times
  `HeatIsland.WeatherFactor`; issue #116, see design/LAYERS.md): a heat wave
  kills more in a dense, treeless city, a frost a little less.
- **Building sites.** On the first tick of each calendar hour
  `ConstructionSystem.DelayForWeather` pauses building and demolition sites
  for the share of the hour the weather stopped work
  (`ConstructionWorkFactor`: none in thunderstorms, 30 % in heavy rain,
  snowfall and gales over 20 m/s gusts, 60 % in rain and frost below -2 °C,
  less in heat waves), moving their saved start and end on.
- **The economy.** `EconomySystem` sets `EconomyWorld.WeatherFieldWorkPermille`
  (`FieldWorkPermille`: farms make less in downpours, snow, hard frost,
  storms and great heat) and `WeatherSpendingPermille`
  (`DiscretionarySpendingPermille`: households buy fewer non-essentials,
  goods of necessity 20 or more, in rain, snow, storms and heat) before each
  hour. Heating, cooling and water demand were already weather-driven
  (utilities).

Tourism (`TourismSystem`) plans its day trips by the same day's weather.

Not yet: household satisfaction does not count the weather; fine days do not add
outings (bad days only take them away); farms read the weather of the hour
they work in, not the day's; and the household inspector's preview of a
day's trips ignores the weather.

### Snow on the roads: ploughing and gritting

Lying snow and black ice are per road, not city-wide. `RoadSnow`
(`Core/Sky/RoadSnow.cs`, pure, tested in .NET) keeps one cell per road
segment: loose snow, snow packed hard by traffic (mm of water, about 1 cm of
snow per mm) and the hours the salt still works. `RoadSnowSystem`
(`Simulation/Traffic/RoadSnowSystem.cs`) steps it once per weather hour:
the hour's snowfall piles up (less on salted roads), warmth, rain, sun on
dark asphalt (a little below freezing too) and salt melt it, and the road
users counted on the segment pack loose snow into slippery packed snow.
Cold wet roads without salt get black ice. The speed a road's snow takes
(`RoadSnow.SpeedFactor`: down to 0.35 under deep snow, 0.7 on ice) goes on
its lanes (`TrafficNetwork.SetSnowLoss`, applied by `TrafficSystem`), on top
of the city-wide factor, which with `snowPerRoad` leaves lying snow and ice
out and keeps only falling precipitation and fog. Cars, buses and bikes take
all of the loss, people on foot half, trams and trains none. Junctions
(turns) stay clear, and the gap drivers keep does not follow a road's snow
yet, only the city-wide weather.

The winter service is city-wide, a service level (`WinterServiceLevel`: off,
basic with 2 trucks, standard 5, full 12; basic by default and for older
saves). Each hour the fleet works through the roads by class: motorways and
trunk roads first, then arterial, rural and collector roads, then local
streets (footways and track never), in segment order within a round. A road
is ploughed once its snow reaches a few cm (0.3 mm of water on motorways,
0.8 on main roads, 1.5 on local streets: loose snow goes, packed snow
halves) and gritted when it freezes with snow or wet on it (salt lasts
12 hours, less in heavy rain). A truck ploughs about 15 lane-km an hour and
grits three times that. The fleet costs a monthly standing charge and each
hour's work (crew, fuel, salt) on the budget line `upkeep:winter`. State
roads are cleared by the city's fleet too, for now. Set the level with
`SetWinterServiceCommand` (permission `services.level`) or the console's
`winter` command, which also shows the roads with snow and the last hour's
work. Nothing runs while no snow or salt lies and nothing freezes.

Roads with snow look it: `RoadMeshPresenter` whitens each snowy segment's
carriageway (the submesh of its surface, so gravel, setts and earth roads
whiten as well as asphalt) with a material property block, only when the
snow changes; ploughed roads stay dark. Junction meshes are not tinted.

`NightLights.WindowLitShare(use, hour, darkness)` gives the share of a
building's windows lit by hour for homes, offices, shops and industry; the
shader globals `_OsDarkness` and `_OsHourOfDay` let a building shader do the
same on the GPU.

**Lit windows.** The sky view sets `_OsWindowShares` each frame (the
hour's share for home, office, shop, industry). After dusk the window glass
of buildings is drawn a second time, additively, with
`Resources/Shaders/WindowGlow.shader` (no shadows; not drawn at all by day).
Which windows are lit follows `Core.Assets.LitWindows`: the use's share,
varied by ±30 % per building (a hash of where it stands), and a hash per
window under that share, so the same windows stay lit and more light up as
the share grows. Homes glow warm, offices cool white, shops bright white.

- Package models: glass is any material named `window`, `glass`,
  `window_*` or `glass_*` on a building (props and vehicles never light
  up); the use comes from the asset's type (`LitWindows.UseOf`). At load
  each window box (faces joined by shared corners) gets its own seed in
  uv2.y, so a whole window is lit or dark. Materials named `fascia_*` are
  shop signs: they shine after dark while shops are open
  (`LitWindows.SignGlow`). In the base game the shop at the end of a row
  (`core.europe-blocks/shopfront-end-*`, a green sign that turns the corner)
  and the corner shop with flats (`corner-shop-*`, blue) have one
  (`Tools/assets/europe_blocks.py`, checked by `EuropeBlocksPackTests`).
- Generated buildings: the window bands and shop fronts carry their
  building's use and a seed per floor in uv2; the shader cuts each band
  into 2.6 m windows.
- Not yet: how full a building is. `LitWindows.BuildingShare` takes an
  occupancy, but the simulation has no per-building vacancy to give it.

## On screen

One directional light follows the sun, with its colour going orange near the
horizon, and fades over to the moon at night (brightness by phase). The
procedural sky, the ambient light and the haze follow the sun and the clouds;
fog density comes from the visibility (3.912 / visibility, so 30 km on a
clear day is a light haze at 1:1 scale). Lightning flashes light the scene in
storms and raise `SkyPresenter.LightningFlashed`, which the thunder follows;
the rain's sound follows the weather (both in [AUDIO.md](AUDIO.md)). With
**Reduced motion** on (Settings, General; `MotionComfort`) a flash shows 12 %
of its light, fades over a moment instead of strobing (1.5 a second, not 8)
and at most one strike every 6 real seconds lights the scene; every strike
still raises the event, so the thunder is as before.

`SkyLayersPresenter` draws what the procedural skybox does not, all on the
far plane just after the skybox so the city hides them:

- **Stars**: 3000 fixed random stars down to magnitude 5.5, the same on every
  map, about three times more per magnitude fainter, white, bluish or orange.
  `NightSky.EquatorialToWorld` turns the sphere for the map's latitude and the
  local sidereal time, so the pole star stands due north at the latitude's
  height and the sky wheels once a sidereal day. They come out as the sun goes
  from 3° to 14° below the horizon (`NightSky.StarVisibility`), dim in haze
  and near the horizon, vanish in fog, and twinkle a little. Each is a few
  pixels wide whatever the zoom.
- **The moon's disc** where `Astronomy.Moon` puts it, drawn about three times
  its real size (0.75° radius) so it reads on screen. It is lit as a half
  sphere by the sun's direction in the disc's frame
  (`NightSky.MoonSunInDiscFrame`), which gives both the phase and which side
  is lit (the right side of an evening crescent seen from the north), with
  darker seas and a faint earthshine at night (2.5 % of the lit side's
  brightness: at 6 % the dark side of a crescent stood out brighter than the
  evening sky). It shows pale by day. The skybox's own sun disc is switched
  off once the light has gone over to the moon. After dark the procedural
  skybox is lit by the main light, which is then the moon (or, with no moon
  up, a light straight overhead), so its exposure follows how much the moon
  lights the sky (`SkyPresenter.MoonSkyLight`: phase times height up to 20°):
  a full moon high up gives the old night exposure, no moon a third of it.
  Before that a low crescent wore a sunset glow and a moonless sky was a pale
  daytime blue.
- **Cloud shadows**: `CloudLayer` is a tiling noise field cut at the quantile
  that covers exactly the weather's cloud fraction, drifting downwind at
  twice the ground wind (real seconds). It becomes the main light's cookie
  (6 km tile), so URP Lit buildings and props and the terrain get the
  shadows. A cookie lies across the light's beam, which would stretch the
  shadows along the ground by 1 / sin(sun height) (long streaks under a winter
  sun); the tile is shrunk by sin(height) along the light's up axis, so a
  level cloud layer casts shadows of its own shape on level ground. They are darkest (60 % of the sun blocked) under broken cloud and
  fade out towards overcast, which is already evenly dim, and towards a clear
  sky, where the cookie is removed. The same layer, seen overhead at 1.5 km,
  hides stars and the moon where it covers the sky (globals `_OsCloudTex`,
  `_OsCloudMap`, `_OsCloudActive`). The water does not take the cookie yet.

Street lamps stand along every lit road (all of them, unless the player
turns a road's lamps off on its card's Features page, #435) at the pavement edge, 8 m high, every
32 m staggered from side to side, each the street light column of
`core.europe-starter` (`street-lamp-column`, its arm over the road; a
box pole stands in while it loads), and switch on at dusk like photocells,
earlier under heavy cloud or fog. Rain falls as streaks and snow as flakes
around the camera, slanted by the wind.

The terrain's grass follows the season from the climate (green when the
month is wet and mild, straw in a dry summer), the snow line follows the
temperature, fresh snow covers the lowlands, and wet ground is darker.
Shader globals: `_OsSkyActive`, `_OsGrassTint`, `_OsSnowLine`,
`_OsSnowCover`, `_OsWetness`, `_OsStreetLights`, `_OsDarkness`,
`_OsHourOfDay`.

The top bar shows a weather pictogram and the temperature; the tooltip has
the details.

### Festive lights (#785)

In the festive periods of the region's calendar ([MODDING.md](MODDING.md),
"Region calendars") the streets of the centre are decorated: a motif on every
lamp column, the period's motifs in turn, and strings of lights, lanterns or
bunting over the street every 32 m. Decorated are streets with shops or mixed
buildings along them (zones of the groups `commercial` and `mixed`) and every
street within 90 m of the middle of a town square. A string has posts of its own
on the pavement and comes in four spans; a street with no pavement to stand on,
or wider than 30 m, gets motifs only, and so does one with tram or trolleybus wires or
track. A street whose lamps the player turned off has no motifs. They glow after dark in
their own colours (`light_*` materials).

They are only drawn: nothing of them is simulated or saved, and the console's
`festive on`, `off` and `auto` is each player's own. The models are
`core.festive`'s ([ASSETS.md](ASSETS.md)).

Not yet: lights on facades and trees, a tree in the square, and what they
cost to hang and to run.

## Building at night

A new city starts at 08:00 in January (before #711 at 06:00, in the dark), and at night the ground, the roads and
the work under the pointer were hard to read (#596). So, only on screen:

- **The lift.** While a tool that works on the map is in hand (any but the
  panels kept as tools in the City, Camera and Politics menus; the HUD sets
  `ToolCoordinator.ToolInHand`), the night's main light (the moon, or light
  from overhead with no moon up) is at least 0.3, two and a half times a
  bright full moon (`NightWork.ShownMoonlight`), and the ambient is drawn as
  if the daylight were at least 0.3, about dusk with the sun 2° down
  (`NightWork.ShownDaylight`). The ambient alone did not show in a player
  build; the main light does. The procedural sky is lit by the main light
  after dark, so its exposure is scaled back by as much and the night sky
  looks the same. The lift comes in and goes over half a second
  (`NightWork.NextLift`). The sky, the fog, the street lamps and the lit
  windows keep the real night; by day nothing changes. Photo mode never
  lifts. The 0.3 is a setting, **Light while building at night** (Settings,
  Graphics), from Off to 0.6, 0.3 by default (`NightWork.LiftStrength`).
- **Tool overlays** (ghosts, guides, brushes, zone outlines, network
  previews, highlights, map modes) are flat colour (`CityMaterials.Unlit`,
  `ViewColours.Unlit`), so they read at full colour however dark it is,
  and the fog does not grey them. They use the game's own
  `Resources/Shaders/Overlay.shader`: URP/Unlit is used by nothing else, so
  players have no such shader and drew the overlays lit (#2129).
- **Flat things in the world itself**: the lamps of traffic, tram, rail and lane
  signals, level crossings, movable bridges and stopped cars, flames and lava,
  shut tunnel mouths and the ferry lines on the water. They are as bright by
  night, but fade into the fog with what they stand on
  (`CityMaterials.UnlitInFog`, `ViewColours.UnlitInFog`,
  `Resources/Shaders/UnlitInFog.shader`). It is a shader of its own, since a
  player build strips a keyword that only code sets. Water in canals and
  irrigation channels is lit, so it is dark at night.
- **Spotlight under the cursor at night** (Settings, Graphics; off by
  default): with a tool in hand while the street lamps are on, a soft pool of
  cool light follows the pointer on the ground, 100 m across near the
  ground and up to 200 m from high up (a quarter of the camera's height,
  `NightWork.SpotRadius`). It is one of the street lamps' light volumes
  (`LampPool.shader`), so it lights the terrain, roads and buildings alike
  and fades with the lamps. The light volumes read the camera's depth
  texture, asked for only while one is drawn (`Rendering/SceneDepth.cs`).

The clock and the simulation are untouched. Tests: `NightWorkTests`.

## Fireworks

Milestones and landmark openings are celebrated with fireworks after dark
(#782). Code: `Presentation/Sky/Fireworks.cs` (the rules, Unity-free,
`FireworksTests`) and `FireworksPresenter.cs` (drawn with the street lamps'
glow shader).

- **What asks for one:** an achievement unlocked
  ([ACHIEVEMENTS.md](ACHIEVEMENTS.md) "Celebration"), over the place that
  earned it or, with none, where the player is looking when the show starts;
  and a landmark placed during the game (an asset of type `landmark`), over
  it. A real landmark put where it stands in reality, as a new game on a real
  map does, was always there and asks for none. A big project's opening
  ceremony asks for one too (one show where both are near). Anything else may call
  `FireworksPresenter.Celebrate`.
- **When:** at once if the daylight is under 0.2, else on the next night the
  sky shows (photo mode's previewed night too). A show lasts 24 seconds of
  real time, also while the game is paused. One at a time; places within
  200 m share one, and at most three wait.
- **What shows:** 14 rockets climb 90 to 160 m and burst; from far off each
  point glows wider. With **reduced motion** nothing flies or flashes: a
  ring of still lights fades in, holds and fades out.

Local to each machine, never saved (a show still waiting for the night is
forgotten when the game is left), and nothing in the simulation listens.

Later, perhaps: bangs and crackles, yearly festivals, lights on the landmark
itself.

## Photo mode

`SkyPresenter` registers photo mode's time of day, day of the year and
weather (As it is, Clear, Cloudy, Rain, Snow, Fog) in `PhotoModeControls`.
While photo mode is open the presenter draws that moment and weather instead
of the city's: the sun and moon from `SkySession.SkyAt` at the chosen time,
the weather from `WeatherModel.Preview` (the forced-weather numbers on a copy
of the hour, with wet streets or lying snow to match). Everything that reads
`SkyPresenter.Sky`, `ShownWeather` and `StreetLights` (rain and snow, street
lamps, stars, the moon and cloud shadows) and the shader globals follow. It is a preview only: the clock and
`WeatherNow` are untouched, and closing photo mode shows the city's sky again
at once. See [CAMERA.md](CAMERA.md#photo-mode).

## Checked by eye

Issue #589 looked at a player build (CI run 91) with the developer switches
(`-osdemo -oszoningdemo -osdate -ostime -osweather -oscamera -osfollow
citizen,eyes -osscreenshot`, see [COMMANDS.md](COMMANDS.md)):

- Stars on a moonless night: right (a few thousand small white points,
  fainter towards the horizon, none in daylight).
- The moon on 21 January 2026 at 20:20 in Lisbon: a thin crescent low in the
  west-south-west with its lit edge at the lower right, towards the set sun,
  and its glitter path on the sea: right. The earthshine was too bright and
  the sky round the low moon had a sunset glow; both are changed above and
  not yet seen again in a build.
- Cloud shadows by day under broken cloud: soft patches of the right size
  drifting over land, none under a clear or an overcast sky; they were
  stretched along the sun's azimuth, changed above (not yet seen again).
- Lit windows after dark (21:00, the zoning demo): warm, a share of each
  building's windows lit, the same windows from frame to frame: right.
- The distant sea at night: a dark band at the horizon, darker than the
  hazed land. The water is see-through and was fogged in colour only, so far
  out the dark night sky showed through it; now fogged water turns opaque in
  step with the fog (`Water.shader`, #592), as the land does. Not yet seen
  again in a build.

Scripted shots need a tilt to see the sky from the RTS camera, and the
camera used to edge-scroll away while the pointer sat outside the window;
`-oscamera` now takes a tilt and screenshots stop edge scrolling. Road
surfaces could not be built from the command line then; `-ossurfacedemo`
is for the next look.

## Still to do

- Volumetric or layered clouds drawn in the sky (their shadows and the stars
  they hide already follow `CloudLayer`); cloud shadows on the water.
- Measured days of fog and thunder for the world grid; its rain on a finer grid
  where hills change it within a few kilometres.
