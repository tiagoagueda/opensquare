# Third-party assets

OpenSquare is an independent open-source project. It is not affiliated with,
endorsed by or sponsored by Colossal Order, Paradox Interactive or the Cities:
Skylines series, or any other city-building game. All trademarks belong to their
owners.

Every art, audio or font file not made for this project is listed here with its
author, source and license. Allowed licenses: CC0, CC BY (with attribution here).
One exception, decided for #1165: the Noto Emoji images of the picture code,
under the Apache License 2.0. No Asset Store content.

| File or folder | Author | Source | License |
| --- | --- | --- | --- |
| `Assets/StreamingAssets/SessionCode/pictures.png` (256 Noto Emoji images, scaled to 64 pixels and put in one atlas by `Tools/sessioncode/build_pictures.py`: the multiplayer picture code, #1165) | Google LLC and the Noto Emoji contributors | https://github.com/googlefonts/noto-emoji at commit 41e31b110b4eb929dffb410264694a06205b7ad7 | Apache-2.0, text in `NotoEmoji/LICENSE.txt` |

## Sounds and music

The game's sounds and music are the package
`Assets/StreamingAssets/Packages/core.audio`, whose `CREDITS.md` lists every
file: interface sounds by Kenney (CC0), field recordings from Wikimedia Commons
(CC0, public domain, CC BY 3.0 and 4.0, authors named there), music by Kevin
MacLeod (CC BY 3.0), and sounds and music synthesised for this project by
`Tools/audio/synth.py` (CC0). The vehicle sounds are synthesised by the game
itself at load (`VehicleSynth`, CC0), with no files. Sound packages carry their
own `CREDITS.md`.

## Code libraries

Allowed licenses: MIT, BSD, Apache-2.0 (with its notice). Full texts sit next
to the files. One exception, decided for #586: libgit2, under the GPL version
2 with its linking exception, which allows shipping it linked into the game
unchanged.

The precompiled files' versions and SHA-256 are also in `Tools/ci/third-party-binaries.json`,
which CI checks; how to replace one is in docs/CI.md, "Updating third-party binaries".

| File or folder | Author | Source | License |
| --- | --- | --- | --- |
| `LuaCSharp/Lua.dll`, `Lua.Annotations.dll` (Lua-CSharp 0.5.8) | Yusuke Nakada | https://github.com/nuskey8/Lua-CSharp | MIT |
| `Assets/OpenSquare/Core/Roads/Lanes/` (lane types, junction geometry, turns, crossings, conflicts and signal stages, ported from Rust to C# and changed; see `ABStreet/NOTICE.txt`) | The A/B Street contributors | https://github.com/a-b-street/abstreet and https://github.com/a-b-street/osm2streets | Apache-2.0, text in `ABStreet/LICENSE.txt` |
| `com.unity.cloud.gltfast` 6.21.0 (Unity package, glTF loading in the asset editor preview) | Unity Technologies | https://docs.unity3d.com/Packages/com.unity.cloud.gltfast@6.21 | Apache-2.0, notice in the package's `LICENSE.md` |
| `LuaCSharp/Microsoft.Bcl.AsyncInterfaces.dll` (6.0.0), `Microsoft.Bcl.TimeProvider.dll` (8.0.0), `System.Runtime.CompilerServices.Unsafe.dll` (6.0.0) | .NET Foundation | https://github.com/dotnet/runtime | MIT |
| `Assets/Plugins/LibGit2Sharp/LibGit2Sharp.dll` (LibGit2Sharp 0.32.0, the git client for content installed from git) | The LibGit2Sharp contributors | https://github.com/libgit2/libgit2sharp | MIT, text in `LibGit2Sharp/LICENSE.md` |
| `Assets/Plugins/LibGit2Sharp/Windows`, `Linux`, `macOS` (libgit2 at commit 5853918c4c6a7b12f8becf4bd11ff4362ebb9020, unchanged, built by LibGit2Sharp.NativeBinaries 2.0.324; the macOS file joins its x64 and arm64 builds) | The libgit2 contributors | https://github.com/libgit2/libgit2 (source of that commit), https://github.com/libgit2/libgit2sharp.nativebinaries | GPL-2.0 with the linking exception; the bundled zlib, PCRE, llhttp and other parts under their own licences; all in `LibGit2Sharp/LICENSE-libgit2.txt` |

## Data shipped with the game

- **Tide constants** (`Assets/OpenSquare/Resources/Data/tides_eot20.bytes`):
  derived from EOT20, Hart-Davis, M., Piccioni, G., Dettmering, D., Schwatke,
  C., Passaro, M., Seitz, F. (2021). *EOT20 - A global Empirical Ocean Tide
  model from multi-mission satellite altimetry*. SEANOE.
  https://doi.org/10.17882/79489. Licensed under CC BY 4.0
  (https://creativecommons.org/licenses/by/4.0/). Changes: kept only ocean
  points next to land every 0.25 degrees, and only the M2, S2, N2, K1 and O1
  constituents, rounded to 1 mm and 0.01 degree. Built by
  `Tools/tides/build_tide_table.py`.
- **World climate and hazards** (`Assets/OpenSquare/Resources/Data/world_climate.bytes`,
  issue #1819), made by `Tools/climate/build_world_climate.py`, which rounds, averages and
  joins these to grids of 0.5 to 2.5 degrees:
  - Temperature, daily range, rain and wet days: CRU TS 4.09, 1991-2020. Climatic Research Unit (University of East Anglia) and Met Office. Harris, I.,
    Osborn, T. J., Jones, P., Lister, D. (2020). *Version 4 of the CRU TS monthly
    high-resolution gridded multivariate climate dataset*. Scientific Data 7, 109.
    https://doi.org/10.1038/s41597-020-0453-3. From
    https://crudata.uea.ac.uk/cru/data/hrg/cru_ts_4.09/: "These datasets are made available
    under the Open Government Licence. You are free to use this dataset but you must
    acknowledge the source of the information." Contains information licensed under the Open
    Government Licence v3.0
    (https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/).
  - The height of the cells: produced using Copernicus WorldDEM-90 © DLR e.V. 2010-2014 and
    © Airbus Defence and Space GmbH 2014-2018 provided under COPERNICUS by the European Union
    and ESA; all rights reserved. The organisations in charge of the Copernicus programme by
    law or by delegation do not incur any liability for any use of the Copernicus WorldDEM-90.
    Changes: averaged over the land of each half degree. From
    https://copernicus-dem-90m.s3.amazonaws.com/. Whoever passes the table on, changed or not,
    keeps this notice (licence COP-DEM-GLO-90-F, article 6).
  - Wind: NASA POWER Data v10, climatology 2001-2020 from MERRA-2. The data was obtained from
    National Aeronautics and Space Administration (NASA) Langley Research Center's Prediction
    Of Worldwide Energy Resources (POWER) project funded through the NASA Earth Science
    Division. https://power.larc.nasa.gov/. Its LICENSE.txt
    (https://nasa-power.s3.amazonaws.com/LICENSE.txt): "Attribution 4.0 International"
    (CC BY 4.0, https://creativecommons.org/licenses/by/4.0/). Changes: averaged to 2.5 degrees.
  - Storm surges: Dullaart, Job; Muis, S. (Sanne); Bloemendaal, Nadia; Chertova, Maria;
    Couasnon, Anais et. al. (2022): COAST-RP: A global COastal dAtaset of Storm Tide Return
    Periods. Version 2. 4TU.ResearchData. dataset. https://doi.org/10.4121/13392314.v2.
    "Licence CC BY 4.0" (https://creativecommons.org/licenses/by/4.0/). Changes: less the
    spring tide of EOT20 (above), fitted to a Gumbel law, by half degree.
  - Earthquakes: the U.S. Geological Survey's own entries of the ANSS Comprehensive Earthquake
    Catalog, https://doi.org/10.5066/F7MS3QZH. "USGS-authored or produced data and information
    are considered to be in the U.S. Public Domain."
    (https://www.usgs.gov/information-policies-and-instructions/copyrights-and-credits).
    Data courtesy of the U.S. Geological Survey.
  - Largest earthquakes: National Geophysical Data Center / World Data Service (NGDC/WDS):
    NCEI/WDS Global Significant Earthquake Database. NOAA National Centers for Environmental
    Information. https://doi.org/10.7289/V5TD9V7K. Its record names no licence and says:
    "Access to this dataset is unrestricted".
  - Tornadoes of the United States: Severe Weather Database, NOAA Storm Prediction Center,
    https://www.spc.noaa.gov/wcm/. "The information on National Weather Service (NWS) Web
    pages are in the public domain, unless specifically noted otherwise, and may be used
    without charge for any lawful purpose" (https://www.weather.gov/disclaimer).
  - Tornadoes elsewhere, yearly numbers from: Goliger, A. M., Milford, R. V. (1998). *A review
    of worldwide occurrence of tornadoes*. Journal of Wind Engineering and Industrial
    Aerodynamics 74-76, 111-121. https://doi.org/10.1016/S0167-6105(98)00009-9. Niino, H.,
    Fujitani, T., Watanabe, N. (1997). *A Statistical Study of Tornadoes and Waterspouts in
    Japan from 1961 to 1993*. Journal of Climate 10, 1730-1752. Dotzek, N. (2003). *An updated
    estimate of tornado occurrence in Europe*. Atmospheric Research 67-68, 153-161.
    https://doi.org/10.1016/S0169-8095(03)00049-8.
  - Not endorsed by the Copernicus programme, the European Union, ESA, DLR, Airbus, NASA, NOAA
    or the USGS.
- **Time zones of the world** (`Assets/OpenSquare/Resources/Data/time_zones.bytes`): made by
  `Tools/climate/build_time_zones.py` from Natural Earth 5.1.1, 1:10m states and provinces
  (https://www.naturalearthdata.com/), and the IANA Time Zone Database 2026f
  (https://www.iana.org/time-zones), both public domain.
- **Figures by country** (`Assets/StreamingAssets/Packages/core.regions/people/`, issue #1870):
  how people live in each country, made by `Tools/people/countries.py`. Changes to all of
  them: rounded to whole numbers, grouped into fewer classes, and some figures derived from
  others (docs/PEOPLE_SOURCES.md says how). Each figure in the files names its source and year.
  - Life expectancy, births, ages and natural change: United Nations, Department of Economic
    and Social Affairs, Population Division (2024). *World Population Prospects 2024, Online
    Edition*. https://population.un.org/wpp/. Copyright (c) 2024 by United Nations, made
    available under a Creative Commons license CC BY 3.0 IGO
    (http://creativecommons.org/licenses/by/3.0/igo/).
  - Households: United Nations (2026). *Database on Household Size and Composition 2026*. UN
    DESA/POP/2026/DC/NO.15. https://population.un.org/Household/. Copyright (c) 2026 by United
    Nations, made available under a Creative Commons license CC BY 3.0 IGO
    (http://creativecommons.org/licenses/by/3.0/igo/).
  - School ages: The World Bank, *World Development Indicators* and *Education Statistics*
    (SE.PRM.AGES, SE.SEC.AGES, SE.SEC.DURS, SE.SEC.DURS.LO), from the UNESCO Institute for
    Statistics. https://data.worldbank.org/. Licensed under CC BY 4.0
    (https://creativecommons.org/licenses/by/4.0/).
  - Leaving home, where Eurostat has no figure: The World Bank, *Gender Statistics*
    (SP.DYN.SMAM.FE, SP.DYN.SMAM.MA), from United Nations, *World Marriage Data 2019*.
    https://data.worldbank.org/. Licensed under CC BY 4.0
    (https://creativecommons.org/licenses/by/4.0/). Changes: the mean of men's and women's age
    at first marriage stands in for the age of leaving home.
  - Chances of dying by age (`Assets/OpenSquare/Core/People/LifeTables.cs`): The World Bank, *World Development
    Indicators* (SP.DYN.IMRT.IN, SH.DYN.MORT, SP.DYN.AMRT.MA, SP.DYN.AMRT.FE), 1970-2023.
    https://data.worldbank.org/. Licensed under CC BY 4.0
    (https://creativecommons.org/licenses/by/4.0/). Changes: medians over countries of like life
    expectancy, rounded, smoothed and fitted to curves.
  - Leaving home in European countries: Eurostat, *Estimated average age of young persons
    leaving the parental household* (yth_demo_030), https://doi.org/10.2908/YTH_DEMO_030,
    accessed 2 January 2027. Licensed under CC BY 4.0
    (https://creativecommons.org/licenses/by/4.0/). Eurostat is not responsible for the
    changes, nor for any use of the figures.
  - Education: KC, S., Moradhvaj, Potancokova, M., Adhikari, S., Yildiz, D., Mamolo, M.,
    Sobotka, T., Zeman, K., Abel, G., Lutz, W., Goujon, A. *Wittgenstein Center (WIC)
    Population and Human Capital Projections - 2023*, version WIC3.005 (V15), scenario SSP2.
    Zenodo. https://doi.org/10.5281/zenodo.20447835. Licensed under CC BY 4.0
    (https://creativecommons.org/licenses/by/4.0/).
  - Not endorsed by the United Nations, UNESCO, the World Bank, Eurostat, the European Union
    or the Wittgenstein Centre.
- **Official place names** (names only, so the city name generator never gives
  a real municipality's, issue #828; docs/MAPS.md "City names"):
  - Portugal, `Assets/StreamingAssets/Packages/core.rules-portugal/city-names/pt-official.txt`:
    the municipalities and parishes of the Carta Administrativa Oficial de
    Portugal (CAOP 2025), (c) Direcao-Geral do Territorio, from
    https://dados.gov.pt/ , fetched 7 December 2026. Licensed under CC BY 4.0
    (https://creativecommons.org/licenses/by/4.0/). Changes: kept only the
    names, sorted, repeated names dropped.
  - France, `Assets/StreamingAssets/Packages/core.rules-france/city-names/fr-official.txt`:
    the communes of the Code officiel geographique 2026 (1 January 2026),
    INSEE, https://www.insee.fr/fr/information/8740218 , fetched 7 December
    2026. Licence Ouverte / Open Licence 2.0 (Etalab)
    (https://www.etalab.gouv.fr/licence-ouverte-open-licence/). Changes: kept
    only the names (column LIBELLE), sorted, repeated names dropped.

## Data downloaded when making a map (not shipped)

- **Elevation**: Copernicus DEM GLO-30, and GLO-90 for the squares with no
  public 30 m tile (docs/MAPS.md "Real places", #1820), (c) DLR e.V. 2010-2014 and (c) Airbus
  Defence and Space GmbH 2014-2018, provided under COPERNICUS by the European
  Union and ESA. Each imported map records this in its `map.json`.
- **Sea floor** (docs/MAPS.md "The sea floor", #1266): NOAA National Centers
  for Environmental Information, DEM global mosaic: ETOPO 2022 15 Arc-Second
  Global Relief Model (doi:10.25921/fd45-gt74) and NOAA's coastal digital
  elevation models, public domain; over European seas, EMODnet Bathymetry
  Consortium, EMODnet Digital Bathymetry (DTM),
  https://emodnet.ec.europa.eu/en/bathymetry, CC BY 4.0
  (https://creativecommons.org/licenses/by/4.0/). Each imported map records
  the grids it used in its `map.json`.
- **Water, coastlines and land use**: (c) OpenStreetMap contributors, ODbL 1.0.
- **Test fixtures** (`Assets/OpenSquare/Tests/EditMode/Fixtures/*.osm`, #1257):
  cuts of OpenStreetMap, (c) OpenStreetMap contributors, ODbL 1.0.
- **Plots** (land parcels, docs/MAPS.md "Plots"): (c) OpenStreetMap
  contributors, ODbL 1.0; in France the cadastre (plan cadastral informatisé),
  (c) DGFiP, Licence Ouverte / Etalab 2.0, through IGN's API Carto; in
  Portugal the Carta Cadastral Digital – Sistema Nacional de Informação
  Cadastral – Direção-Geral do Território (INSPIRE cadastral parcels), CC BY 4.0. Each map records the attributions of what it used in `plots.bin`.
