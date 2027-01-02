# Figures by country: sources and licences

The files in `Assets/StreamingAssets/Packages/core.regions/people/` hold what the game knows about each country's
people (issue #1870). `Tools/people/countries.py` makes them. The game's own licence is MIT (`LICENSE`), so a
source is used only when its terms allow the numbers to be shipped in a program anyone may copy, change and sell.
Checked on 2 January 2027, and every downloaded figure worked out a second time from the sources by another script.

## Used

| Source | What | Year | Licence |
|---|---|---|---|
| [UN World Population Prospects 2024](https://population.un.org/wpp/), medium variant | life expectancy, births by age, age bands, natural change, and the populations used as weights | 2025 | CC BY 3.0 IGO |
| [UN Database on Household Size and Composition 2026](https://population.un.org/Household/) | household kinds, sizes, average size | the newest of each country's censuses and surveys | CC BY 3.0 IGO |
| [World Bank](https://data.worldbank.org/) World Development Indicators and Education Statistics (from UNESCO UIS) | school start, upper secondary, school end | up to 2025 (lower secondary's length: 2020) | [CC BY 4.0](https://datacatalog.worldbank.org/public-licenses) |
| World Bank Gender Statistics (from UN World Marriage Data 2019) | age at first marriage, as a stand-in for leaving home | up to 2019 | CC BY 4.0 |
| [Wittgenstein Centre projections 2023, V15](https://doi.org/10.5281/zenodo.20447835), scenario SSP2 | adults' education in three age groups | 2025 | CC BY 4.0 |
| [Eurostat `yth_demo_030`](https://ec.europa.eu/eurostat/databrowser/view/yth_demo_030/default/table) | age of leaving the parental home: EU, EFTA and candidate countries only | up to 2025 | [CC BY 4.0](https://ec.europa.eu/eurostat/web/main/help/copyright-notice) |

**Where each licence is stated.** UN: the foot of the World Population Prospects download page and the first sheet of
the household workbook. World Bank: the metadata of each series gives `License_Type` "CC BY-4.0", also for
[lower secondary's length](https://api.worldbank.org/v2/sources/2/series/SE.SEC.DURS.LO/metadata?format=json), whose
numbers come from [Education Statistics](https://datacatalog.worldbank.org/search/dataset/0038480/education-statistics)
("Creative Commons Attribution 4.0"). Wittgenstein Centre: the [Zenodo record](https://zenodo.org/records/20447835)
("Creative Commons Attribution 4.0 International"). Eurostat: its copyright notice, which also asks for a statement of
changes and that Eurostat is not responsible for them.

**Attribution.** Each of these asks that the source be named and that changes be said. The credit is in
`Assets/ThirdParty/CREDITS.md` ("Figures by country"), which the game shows under Credits; a new source goes there too.
Every `.toml` file also lists its sources with their licences, and each figure names its source and year. The numbers
are changed from the sources': rounded to whole numbers, grouped into fewer classes, and derived as said below.

## What is worked out rather than published (`stand_in = true`)

- **Degree age:** four years after school ends. No source gives one figure for each country.
- **Leaving home** outside the countries Eurostat covers: the mean of men's and women's age at first marriage.
- **School ages** are marked too: upper secondary and school end are sums of starting ages and durations. Lower
  secondary's length is of 2020 and the rest newer, so where the system changed since (BI, BT, GI, KM, MV, RW, SO, UZ)
  the start of upper secondary is the least certain.
- **World figures** that the source lacks: households are the countries' figures weighted by their number of households
  (people by average size), leaving home by their people; school ages are those of the system most people live under.

Births under 15 and over 49 are counted in the first and last group, so the total stays the published one.
Education: tertiary is any post-secondary diploma, secondary is upper secondary, basic is primary or lower
secondary (finished or not), none is no schooling. Household kinds: "other" is extended families, other households
and those the source could not class. A row whose average size contradicts its own shares by size gives no average
(Pakistan 2017, 0.81 members: 2013's is used). Each household key takes its own newest row, so kinds can be older than
sizes and disagree with them on people living alone (China: kinds of 2000, sizes of 2020; also AL, BR, RU).

## By hand

No downloadable table with free terms holds these: **retirement ages**, **share who are religious**, **share of homes
lived in**, **school holidays**, and what the tables above lack for a country. They go in
`Tools/people/recorded/hand.tsv` (country, key, numbers, year, page, licence or note), one page each, and replace a
downloaded figure for the same country and key. Take a single published fact from a national statistics office,
ministry or law; do not copy a compiled table whose terms forbid it.

| Where to look | Terms |
|---|---|
| National statistics offices, ministries, laws | facts; note the office's own licence |
| [OECD](https://www.oecd.org/en/about/oecd-open-by-default-policy.html) data and publications from July 2024 | CC BY 4.0, unless the dataset says otherwise |
| US SSA, *Social Security Programs Throughout the World* (to 2019) | a work of the US government |

## Not used

- **[Pew Research Center](https://www.pewresearch.org/about/terms-and-conditions/)** (religion): its terms allow only
  excerpts of its data, not a table in full, and forbid reuse as a file of its own. Its figures are left out.
- **[ISSA Country Profiles](https://www.issa.int/databases/country-profiles/about)** (retirement): only short
  excerpts for non-profit use without asking.
- **[UNESCO UIS](https://databrowser.uis.unesco.org/terms-and-conditions)** directly: CC BY-SA 4.0, whose
  share-alike would bind our files. The World Bank publishes the same ages under CC BY 4.0.
- **Eurostat rows for other countries** (the United Kingdom among them, and Kosovo, a potential candidate): reuse is
  non-commercial only.

## Format

Each `[XX]` table (ISO 3166) and `[world]` holds `key = { v = [...], source = "...", year = ..., stand_in = true }`.
A key that is missing takes the world's figure. Whole numbers only.

| Key | `v` |
|---|---|
| `life_expectancy` | men, women: tenths of a year |
| `births` | births a year per 1,000 women aged 15-19, 20-24 … 45-49 |
| `ages` | percent aged 0-14, 15-24, 25-44, 45-64, 65-79, 80 and over |
| `natural_change` | births less deaths a year per 10,000 residents |
| `household_kinds` | percent: one person, couple only, couple with children, single parent, other |
| `household_sizes` | percent of households of 1, 2-3, 4-5, 6 or more |
| `household_size` | average members, hundredths |
| `school_ages` | school starts, upper secondary starts, school ends, degree |
| `education_25_34`, `education_35_54`, `education_55_plus` | percent tertiary, secondary, none (basic is the rest) |
| `leaving_home` | age, tenths of a year |
| `retirement` | men, women: tenths of a year |
| `religious`, `homes_lived_in` | percent |
| `holidays` | summer from, summer to, year-end from, year-end to: month × 100 + day |

## Making the files again

```
python Tools/people/countries.py --fetch <folder outside the repository>   # about 250 MB, resumes
python Tools/people/countries.py --from <that folder>
python Tools/people/countries.py --check                                    # CI; no network
```
