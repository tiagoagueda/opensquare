# Chinese high-speed and maglev train assets

## Branding

All models use generic colours and carry no logos, wordmarks, manufacturer or
operator branding. In-game names and preview labels use `High-speed unit 01`
through `High-speed unit 57`, plus descriptive maglev names. Real class names
below are research references only; existing internal IDs are retained so
formation links remain stable. They are not painted on the models.

The China rolling-stock package now contains 57 named production classes and
major variants, with a cab car, an intermediate passenger car and a pantograph
car for each (171 new GLBs), plus six production maglev variants with cab and
middle cars (12 more GLBs, 183 total). These are original, stylised low-poly exteriors in
metres, with family-specific proportions and noses. They are not engineering
drawings or detailed replicas. The original `cn-high-speed-end` and `-car` IDs
remain available for existing saves.

![Representative cab profiles, sleeper cars and pantograph car](images/china-high-speed.png)

## Coverage

Includes CRH1, CRH2, CRH3, CRH5, the 200 km/h CRH6A intercity stock, CRH380A/B/C/D,
CR300AF/BF and CR400AF/BF. Long formations, cold-weather versions, smart upgrades,
sleepers and the MTR CRH380A configuration have their own selectable entries.
The roster includes the 2026 CR400AF/BF-X and CR400AF-EX production variants.
Batch numbers, individual train numbers and operator repaints are not separate
assets. Same-family variants share the exterior where their differences are
primarily equipment, interior or formation length.

Scope agreed for this collection: production families and major variants.
The collection also includes production maglev stock, including the urban and
tourist systems that operate below high-speed rail speeds.
Excludes historic prototypes, inspection trains, export-only stock,
CR200J and lower-speed CRH6F stock. CR450 is excluded as a development programme;
its design speed is not represented as a production passenger service.

## Geometry and game data

- Eighteen body/nose profiles, with bevelled bodies, cab windscreens, passenger
  windows, doors, skirts, bogies, lights, gangways and rooftop equipment.
- Sleeper windows use wider spacing; the new CRH2E uses two rows of berth
  windows within a single car body. Cold-weather variants have bogie fairings.
- Door leaves and wheels use the existing runtime animation node names.
  Pantograph cars use the existing articulated pantograph and wire animation.
- Each train names its full intermediate-car formation. Pantographs are on
  two cars in short formations and four in long formations; the exact vehicle
  positions are a gameplay approximation, not a reconstruction of every batch.
- Standard gauge and 25 kV / 50 Hz supply are explicit. Speeds are class
  operating ceilings (not record speeds, nor the speed of every route).
- Lengths use representative car dimensions. Body and coupling lengths vary
  between references and batches; small differences from published whole-train
  lengths are expected. Heights in asset metadata include rooftop equipment.
- Capacity, traction power, mass, acceleration, energy, cost and maintenance
  use the project's high-speed archetype estimates. Sleeper capacity is encoded
  as passenger places because the schema has no berth field. There are no
  modelled interiors, operator logos or downloaded textures.
- Availability is a representative introduction year, not a complete history
  of deliveries, rebuilds or withdrawals. Smart/cold labels distinguish the
  assets; they do not add autonomous-driving or weather-resistance mechanics.

## Regeneration and review

```powershell
python Tools/assets/country_vehicles.py --country china
python Tools/assets/check_generated.py --only country_vehicles
dotnet test DotNet/OpenSquare.Pure.Tests --filter FullyQualifiedName~CountryVehiclesPackTests
blender -b --factory-startup --python Tools/previews/china_high_speed.py -- PATH_TO_PREVIEW_FOLDER
python Tools/previews/china_high_speed_sheet.py PATH_TO_PREVIEW_FOLDER docs/images/china-high-speed.png
```

Edit `Tools/assets/china_high_speed.py`, which is registered by the existing
country generator; do not edit the generated GLBs/TOML. Preview composition
needs Pillow; generation itself uses only the Python standard library.
The contact sheet reviews one cab per profile, three intermediate cars and all
six maglev variants. A separate [maglev preview](images/china-maglev.png) shows
the additions together.
Live Unity placement, running formations and animations still need an in-game
visual review; automated package checks and Blender imports do not replace it.

## References

Consulted 21 December 2026 for class names, broad dimensions, formations and
visual family cues. Facts informed original geometry; source photographs and
models were not copied into the package.

- [CRRC high-speed EMU product catalogue](https://www.crrcgc.cc/crrcgc/71_5090/71_5091/71_5092/index.html)
- [UIC rolling-stock overview, June 2025](https://uic.org/IMG/pdf/20250618_high-speed_rolling_stocks_summary.pdf)
- [CRH1 variants](https://en.wikipedia.org/wiki/China_Railway_CRH1)
- [CRH2 variants](https://en.wikipedia.org/wiki/China_Railway_CRH2)
- [CRH3 and CRH380B/CL variants](https://en.wikipedia.org/wiki/China_Railway_CRH3)
- [CRH5 variants](https://en.wikipedia.org/wiki/China_Railway_CRH5)
- [CRRC CRH6A introduction](https://www.crrcgc.cc/sfgf/2013-12/03/article_0A5D97CB158545A99322D9AE851497D2.html)
- [CRH380A variants](https://en.wikipedia.org/wiki/China_Railway_CRH380A)
- [CR300AF](https://en.wikipedia.org/wiki/China_Railway_CR300AF), [CR300BF](https://en.wikipedia.org/wiki/China_Railway_CR300BF)
- [CR400AF variants](https://en.wikipedia.org/wiki/China_Railway_CR400AF), [CR400BF variants](https://en.wikipedia.org/wiki/China_Railway_CR400BF)
- [CR400AF-X](https://www.china-emu.cn/Trains/Model/CR400AF-X/), [CR400BF-X](https://www.china-emu.cn/Trains/Model/CR400BF-X/), [CR400AF-EX](https://www.china-emu.cn/Trains/Model/CR400AF-EX/)

## Roster

Each row generates `cn-<lowercase-class>-end`, `-car` and `-pan` in
`Assets/StreamingAssets/Packages/core.vehicles-china/assets`.

| Reference class | Generic display name | Cars | km/h | Year | Configuration |
| --- | --- | ---: | ---: | ---: | --- |
| CRH1A | High-speed unit 01 | 8 | 200 | 2007 | seated |
| CRH1B | High-speed unit 02 | 16 | 250 | 2009 | seated |
| CRH1E | High-speed unit 03 | 16 | 250 | 2009 | sleeper |
| CRH1A-A | High-speed unit 04 | 8 | 250 | 2016 | seated |
| CRH1E-NG | High-speed unit 05 | 16 | 250 | 2017 | sleeper |
| CRH2A | High-speed unit 06 | 8 | 250 | 2007 | seated |
| CRH2B | High-speed unit 07 | 16 | 250 | 2008 | seated |
| CRH2C | High-speed unit 08 | 8 | 350 | 2008 | seated |
| CRH2E | High-speed unit 09 | 16 | 250 | 2008 | sleeper |
| CRH2E-NG | High-speed unit 10 | 16 | 250 | 2017 | berth |
| CRH2G | High-speed unit 11 | 8 | 250 | 2016 | cold |
| CRH3C | High-speed unit 12 | 8 | 350 | 2008 | seated |
| CRH3A | High-speed unit 13 | 8 | 250 | 2017 | seated |
| CRH5A | High-speed unit 14 | 8 | 250 | 2007 | seated |
| CRH5G | High-speed unit 15 | 8 | 250 | 2016 | cold |
| CRH5H | High-speed unit 16 | 8 | 250 | 2017 | cold |
| CRH5E | High-speed unit 17 | 16 | 250 | 2021 | sleeper |
| CRH6A | High-speed unit 18 | 8 | 200 | 2013 | intercity |
| CRH6A-A | High-speed unit 19 | 4 | 200 | 2020 | intercity |
| CRH380A | High-speed unit 20 | 8 | 350 | 2010 | seated |
| CRH380AL | High-speed unit 21 | 16 | 350 | 2011 | seated |
| CRH380A-MTR | High-speed unit 22 | 8 | 350 | 2018 | cross-border |
| CRH380B | High-speed unit 23 | 8 | 350 | 2011 | seated |
| CRH380BG | High-speed unit 24 | 8 | 350 | 2011 | cold |
| CRH380BL | High-speed unit 25 | 16 | 350 | 2011 | seated |
| CRH380CL | High-speed unit 26 | 16 | 350 | 2013 | seated |
| CRH380D | High-speed unit 27 | 8 | 350 | 2015 | seated |
| CR300AF | High-speed unit 28 | 8 | 250 | 2020 | seated |
| CR300BF | High-speed unit 29 | 8 | 250 | 2020 | seated |
| CR400AF | High-speed unit 30 | 8 | 350 | 2017 | seated |
| CR400AF-A | High-speed unit 31 | 16 | 350 | 2018 | seated |
| CR400AF-B | High-speed unit 32 | 17 | 350 | 2019 | seated |
| CR400AF-C | High-speed unit 33 | 8 | 350 | 2020 | smart |
| CR400AF-G | High-speed unit 34 | 8 | 350 | 2020 | cold |
| CR400AF-Z | High-speed unit 35 | 8 | 350 | 2021 | smart |
| CR400AF-AZ | High-speed unit 36 | 16 | 350 | 2021 | smart |
| CR400AF-BZ | High-speed unit 37 | 17 | 350 | 2021 | smart |
| CR400AF-S | High-speed unit 38 | 8 | 350 | 2024 | smart |
| CR400AF-AS | High-speed unit 39 | 16 | 350 | 2025 | smart |
| CR400AF-BS | High-speed unit 40 | 17 | 350 | 2024 | smart |
| CR400AF-X | High-speed unit 41 | 8 | 350 | 2026 | smart |
| CR400BF | High-speed unit 42 | 8 | 350 | 2017 | seated |
| CR400BF-A | High-speed unit 43 | 16 | 350 | 2018 | seated |
| CR400BF-B | High-speed unit 44 | 17 | 350 | 2019 | seated |
| CR400BF-C | High-speed unit 45 | 8 | 350 | 2019 | smart |
| CR400BF-G | High-speed unit 46 | 8 | 350 | 2020 | cold |
| CR400BF-Z | High-speed unit 47 | 8 | 350 | 2021 | smart |
| CR400BF-AZ | High-speed unit 48 | 16 | 350 | 2021 | smart |
| CR400BF-BZ | High-speed unit 49 | 17 | 350 | 2021 | smart |
| CR400BF-S | High-speed unit 50 | 8 | 350 | 2024 | smart |
| CR400BF-AS | High-speed unit 51 | 16 | 350 | 2025 | smart |
| CR400BF-BS | High-speed unit 52 | 17 | 350 | 2024 | smart |
| CR400BF-X | High-speed unit 53 | 8 | 350 | 2026 | smart |
| CR400AF-AE | High-speed unit 54 | 16 | 350 | 2024 | sleeper |
| CR400AF-EX | High-speed unit 55 | 16 | 350 | 2026 | sleeper |
| CR400BF-GZ | High-speed unit 56 | 8 | 350 | 2021 | cold-smart |
| CR400BF-GS | High-speed unit 57 | 8 | 350 | 2024 | cold-smart |

## Production maglev additions

| Variant | Cars | Class ceiling, km/h | Service year |
| --- | ---: | ---: | ---: |
| Shanghai Transrapid | 5 | 430 | 2004 |
| Changsha original | 3 | 100 | 2016 |
| Changsha 2.0 | 3 | 140 | 2021 |
| Beijing S1 | 6 | 100 | 2017 |
| Fenghuang | 3 | 100 | 2022 |
| Qingyuan | 3 | 120 | 2024 |

Each has a cab model and a flat-ended intermediate model, an explicit maglev
formation, sliding doors and split levitation frames with a central guideway
channel. No railway wheels or pantographs are generated. The generic
`cn-maglev` asset remains unchanged. Shanghai uses a representative five-car
formation; its 430 km/h historical service ceiling does not imply today's
scheduled speed. Urban dimensions and capacities are representative estimates.

The existing game's maglev schema uses rail mode and an axle-count proxy for
mass checks, plus guideway supply metadata; these do not represent physical
railway axles or overhead-wire pickup on the models. The line kind is `maglev`.
The schema does not distinguish incompatible manufacturers' guideways, so these
models do not add real-world guideway interoperability restrictions.

The CRRC 600 km/h and superconducting demonstrators remain excluded as
prototypes under the production-only scope.

Sources consulted 21 December 2026:

- [Shanghai Transrapid](https://maglevboard.net/en/facts/26-transrapid-maglev-shanghai.html)
- [CRRC Changsha introduction](https://crrcgc.cc/en/2016-01/15/article_2D78857C354A4881A69889438EC86A4E.html)
- [CRRC Changsha 2.0 commercial operation](https://www.linkedin.com/posts/crrcelectric_crrc-crrcze-changsha-activity-6820551012223459328-WfC9)
- [Beijing S1 opening](https://english.scio.gov.cn/chinavoices/2017-12/29/content_50176202.htm)
- [CRRC Fenghuang service](https://www.crrcgc.cc/en/2022-08/13/article_D695BBFE23C64994A4489161DC545995.html)
- [CRRC Qingyuan service](https://www.crrcgc.cc/en/2024-03/06/article_AA65E7D578D44E25B7D83685A9946FF2.html)

Render the separate maglev sheet with:

```powershell
python Tools/previews/china_high_speed_sheet.py PATH_TO_PREVIEW_FOLDER docs/images/china-maglev.png --maglev-only
```
