# Landmarks beyond Europe: proposal

A proposal, for review, of real structures outside Europe to build as unique
landmark assets, the same way as the European backlog in
[LANDMARKS.md](LANDMARKS.md) (issue #918). The game is universal and no
region comes first (decided 8 December 2026, #897): the Americas, East Asia,
South-East Asia, South Asia, the Middle East, Africa, Central Asia, the
Caucasus and Oceania each get a list.

Tiago decided the first proposal on 8 December 2026 (#918): the 48 ★
entries are built (marked "done" with their pack), one pack per country
with three or more of them (`core.landmarks-us`, `-br`, `-jp`, `-in`,
`-ir`, `-eg`, `-au`) and one per region for the rest
(`core.landmarks-north-america`, `-south-america`, `-east-asia`,
`-south-asia`, `-south-east-asia`, `-middle-east`, `-north-africa`,
`-sub-saharan-africa`, `-oceania`); docs/ASSETS.md lists what each holds.
He asked for more in the short regions and the regions with none: entries
270 to 336. Of these, the 23 ☆ were agreed and built on 8 December 2026
(now ★ and "done"), adding `core.landmarks-caribbean`, `-central-asia`,
`-caucasus` and `-ma` (Morocco, which then had three, so the Hassan II and
Koutoubia mosques moved there from `-north-africa`); the rest of 270 to 336
stay proposed. On 23 December 2026 Tiago asked for every entry without a †
(#1586): the 65 not built yet were built (now ★ and "done"), all but the
Hoover, Itaipu and Aswan dams (see "Notes on single entries"), adding
`core.landmarks-dz` (Algeria) and `core.landmarks-tn` (Tunisia). What is
left is the † entries and those three dams. See "Decisions for the built
packs" below.

This is a file of its own, not a section of LANDMARKS.md, because it has
more entries (226) than that file's whole backlog (110) and two more
columns (the opening date and the networks a structure carries); LANDMARKS.md
would more than double. Once an entry is agreed and built, it is marked
"done" here, as in LANDMARKS.md.

## How to read the tables

- **#** continues the numbering of LANDMARKS.md (1 to 110), so every
  landmark keeps one number across both files.
- **Structure**: ★ marks an agreed entry (built), ☆ a proposed next batch
  in the regions added later.
  † marks a design whose rights may still be protected: its architect is
  alive or died less than 70 years ago (after 1956), or its designer is a
  firm or not recorded and it is less than 70 years old, or its owner
  claims its name or image. The reason for each † is listed under
  "Rights" at the end. As in LANDMARKS.md, a † entry is not ruled out: its
  model stays stylised and it is checked before release; those built by
  23 December 2026 ship ("Rights").
- **CC**: the ISO 3166 country code, as Wikidata gives it.
- **Size**: height for towers and buildings, length (and main span and
  tower height) for bridges, in metres. "?" means no source gave it;
  the figure is measured or looked up when the entry is built.
- **G**: the generator kind of LANDMARKS.md ("Generators"):
  `transmitter_tower`, `lattice_tower`, `bridge`, `church` (here any place
  of worship: churches, mosques, temples, pagodas and stupas),
  `historic`, `modern` and `infrastructure` (dams, statues, towers that
  are not for broadcasting).
- **Opened**: the year the structure opened or was finished, for the
  asset's `available` date (docs/ASSETS.md, "Asset dates"). From Wikidata
  (date of official opening, else inception); "?" when it has none.
- **Networks**: what the structure carries, for its `[deck-*]` tables
  (#591) and for issue #823, which will let players change decks. Road
  lanes are per direction (forward + backward) where OpenStreetMap tags
  them so; rail gives tracks, gauge and electrification. "—" means it
  carries no network.

## Sources

Every figure was read on 8 December 2026:

- **Heights, lengths, spans, opening dates and architects** from Wikidata
  (`wdt:P2048` height, `P2043` length, `P2787` longest span, `P1619`
  opening, `P571` inception, `P84` architect and the architect's `P570`
  date of death), through the Wikidata query service. A figure marked
  "(OSM)" comes from the `height` tag of the OpenStreetMap object tagged
  with the structure's Wikidata id, used where Wikidata has none or where
  the two disagree (both are then given).
- **Networks** from the OpenStreetMap ways tagged `bridge` at the
  structure's OpenStreetMap object (or its Wikidata position), read through
  Overpass within 40 m and 250 m of it, along its outline, or with the
  OpenStreetMap API's map call: `highway` and `lanes`, `railway`, `gauge`,
  `electrified`, `voltage` and `frequency`. A track count is the number of
  parallel rail ways found there. These are read at one place on the
  bridge; a long bridge is checked along its whole length when it is
  built. The structure kinds in brackets (suspension, arch and so on) are
  OpenStreetMap's `bridge:structure` and `bridge` tags where it has them.
- No figure here is from memory. Positions and headings are not given yet:
  they are taken from OpenStreetMap when each entry is built, with the
  `osm` reference in `[location]`.

## North and Central America and the Caribbean

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 111 | CN Tower ★ † (done, `core.landmarks-north-america`) | Toronto | CA | 553.3 m (OSM 553 m) | transmitter_tower | 1976 | — |
| 112 | Space Needle † | Seattle | US | 184 m | transmitter_tower | 1962 | — |
| 113 | Golden Gate Bridge (suspension) ★ (done, `core.landmarks-us`; between the anchorages; the approach viaducts are left for #925) | San Francisco | US | 2 737 m (8 981 ft), main span 1 280 m, towers 227 m (746 ft) | bridge | 1937 | road: motorway 3 + 3 lanes; a shared walking and cycle path on the east side, a cycle track on the west (foot=no) (tagged cycleway) |
| 114 | Brooklyn Bridge ★ (done, `core.landmarks-us`; between the anchorages; the approach ramps are not built) | New York | US | 1 825 m (5 989 ft), main span 486.3 m, towers 84 m | bridge | 1883 | road: 3 + 2 lanes (trunk); the raised promenade (footway) and a two-way cycle path |
| 115 | Hell Gate Bridge (arch) ★ (done, `core.landmarks-us`; six pieces: the arch and its towers, and the viaducts of the approaches in Queens, on Wards and Randalls Islands and in the Bronx) | New York | US | arch 310 m, 93 m high | bridge | 1916 | rail: Northeast Corridor, 2 tracks, 1435 mm, 12.5 kV 60 Hz overhead; 1 freight track (Fremont Industrial Track), 1435 mm, not electrified |
| 116 | Quebec Bridge (cantilever) ★ (done, `core.landmarks-north-america`; three stages: 1917, 1929, today) | Quebec City | CA | 987 m, main span 549 m, 104 m high | bridge | 1917 | road: Route 175, 3 lanes, 1 + 1 and a reversible middle lane; rail: 1 track, 1435 mm, not electrified; a footway |
| 117 | Lions Gate Bridge (suspension) ★ (done, `core.landmarks-north-america`; two pieces, the bridge and its north viaduct) | Vancouver | CA | 1 823 m, main span 472 m, 111 m high | bridge | 1938 | road: 3 lanes, 1 + 1 and a reversible middle lane; a shared walking and cycle path each side |
| 118 | Empire State Building † | New York | US | 443.2 m (OSM; Wikidata 453 m) | modern | 1931 | — |
| 119 | Chrysler Building ★ (done, `core.landmarks-us`) | New York | US | 318.9 m | modern | 1931 | — |
| 120 | Statue of Liberty ★ (done, `core.landmarks-us`) | New York | US | statue 46 m on a 47 m pedestal | infrastructure | 1886 | — |
| 121 | Gateway Arch † | St. Louis | US | 192 m (630 ft) | infrastructure | 1967 | — |
| 122 | Hoover Dam | Boulder City | US | 221.4 m high, 379 m long | infrastructure | 1936 | road on the crest ? |
| 123 | Willis Tower † | Chicago | US | 442.1 m | modern | 1973 | — |
| 124 | Washington Monument ★ (done, `core.landmarks-us`) | Washington | US | 169.0 m (OSM 169.3 m) | historic | 1886 | — |
| 125 | United States Capitol ★ (done, `core.landmarks-us`) | Washington | US | 88 m (OSM 87.6 m) | historic | 1793 (begun) | — |
| 126 | Olympic Stadium and its inclined tower † | Montreal | CA | ? | modern | 1976 | — |
| 127 | Torre Latinoamericana † | Mexico City | MX | 182 m | modern | 1956 | — |
| 128 | El Castillo (Temple of Kukulcan), Chichén Itzá ★ (done, `core.landmarks-north-america`) | Tinúm | MX | 24 m (OSM 30 m) | historic | ? | — |
| 129 | Mexico City Metropolitan Cathedral ★ (done, `core.landmarks-north-america`) | Mexico City | MX | 67 m, 128 m long | church | 1570 (begun) | — |
| 130 | Bridge of the Americas ★ † (done, `core.landmarks-north-america`; three pieces: the main span with one span either side, and the two approaches) | Panama City | PA | 1 654 m, main span 344 m, 106 m high | bridge | 1962 | road: 4 lanes (trunk; direction split ?); a footway each side |
| 131 | El Capitolio † | Havana | CU | ? (OSM 30 m for the body, the dome not tagged) | historic | 1927 | — |
| 132 | Morro Castle ★ (done, `core.landmarks-caribbean`) | Havana | CU | 15 m (OSM), the lighthouse on it 25 m (OSM) | historic | ? | — |
| 270 | Castillo San Felipe del Morro ★ (done, `core.landmarks-caribbean`) | San Juan | PR (Wikidata: US) | ? | historic | 1539 (begun) | — |
| 271 | Catedral Primada de América (Santa María de la Encarnación) ★ (done, `core.landmarks-caribbean`) | Santo Domingo | DO | 16 m | church | 1514 (begun) | — |
| 272 | Faro a Colón † | Santo Domingo | DO | ? | modern | 1992 | — |
| 273 | Citadelle Laferrière ★ (done, `core.landmarks-caribbean`) | Milot | HT | ? | historic | 1820 | — |
| 274 | Brimstone Hill Fortress ★ (done, `core.landmarks-caribbean`; the citadel, Fort George, with its bastions, west outwork and east wall; the Prince of Wales Bastion, a lower work, the west walls, the barracks' ruins and the visitors' pavilions) | Saint Kitts | KN | ? | historic | ? | — |
| 275 | Queen Emma Bridge (swing bridge) ★ (done, `core.landmarks-caribbean`; fixed, the swing is not modelled; the short fixed span at the north-west end is left for #925) | Willemstad | CW | ? | bridge | 1888 | path: one shared walking and cycling way (highway=pedestrian, bicycle=yes) |
| 276 | Queen Juliana Bridge † | Willemstad | CW | 500 m, 56.4 m high | bridge | 1974 | road: lanes ? (not read) |
| 277 | Havana Cathedral ★ (done, `core.landmarks-caribbean`) | Havana | CU | 34 m long, height ? | church | 1777 | — |
| 278 | Gran Teatro de La Habana ★ (done, `core.landmarks-caribbean`) | Havana | CU | ? | historic | 1915 | — |
| 279 | Parliament Buildings ★ (done, `core.landmarks-caribbean`; both buildings, each a piece) | Bridgetown | BB | ? | historic | 1874 | — |
| 280 | The Red House ★ (done, `core.landmarks-caribbean`) | Port of Spain | TT | 34 m high, 152 m long | historic | 1907 | — |

## South America

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 133 | Cristo Redentor ★ † (done, `core.landmarks-br`) | Rio de Janeiro | BR | statue 30.1 m on an 8 m pedestal | infrastructure | 1931 | — |
| 134 | Ponte Rio–Niterói ★ (done, `core.landmarks-br`; ten pieces, 10.5 km: the stretch OSM tags as bridge; the ramps at both ends are left for #925) | Rio de Janeiro–Niterói | BR | 13 300 m, main span 300 m, 72 m high | bridge | 1974 | road: motorway 4 + 4 lanes |
| 135 | Ponte Hercílio Luz (suspension) ★ (done, `core.landmarks-br`) | Florianópolis | BR | 821 m, main span 340 m, 75 m high | bridge | 1926 | road: 1 + 1 lanes; two shared walking and cycling paths |
| 136 | Ponte Octávio Frias de Oliveira (cable-stayed) † | São Paulo | BR | 1 600 m, pylon 138 m | bridge | 2008 | road: two one-way decks of 2 lanes (motorway links); the Linha 17-Ouro monorail is tagged as a bridge within 250 m, whether on this structure ? |
| 137 | Catedral de Brasília † | Brasília | BR | ? | church | 1970 | — |
| 138 | Palácio do Congresso Nacional † | Brasília | BR | ? | modern | ? | — |
| 139 | Torre de TV de Brasília † | Brasília | BR | 224 m | lattice_tower | 1965 | — |
| 140 | Estádio do Maracanã ★ (done, `core.landmarks-br`; two stages: 1950, today) | Rio de Janeiro | BR | 319 × 284 m, 32 m (OSM) | modern | 1950 | — |
| 141 | Teatro Amazonas ★ (done, `core.landmarks-br`) | Manaus | BR | 31 × 69 m (OSM), height ? | historic | 1896 | — |
| 142 | Itaipu Dam | Foz do Iguaçu / Hernandarias | BR/PY | 7 700 m long, height ? | infrastructure | 1982 | road on the crest ? |
| 143 | Obelisco de Buenos Aires ★ † (done, `core.landmarks-south-america`) | Buenos Aires | AR | 67.5 m | historic | 1936 | — |
| 144 | Puente de la Mujer (movable footbridge) † | Buenos Aires | AR | 160 m, span 100 m, mast 34 m | bridge | 2001 | path: a footway |
| 145 | Teatro Colón ★ (done, `core.landmarks-south-america`) | Buenos Aires | AR | 37 m (OSM; 18.5 m for the body) | historic | 1908 | — |
| 146 | Palacio Salvo † | Montevideo | UY | 105 m | historic | 1928 | — |
| 147 | Torre Entel † | Santiago | CL | 127.35 m (OSM) | transmitter_tower | 1976 | — |
| 148 | Gran Torre Costanera † | Santiago | CL | 300 m | modern | 2013 | — |
| 149 | Santuario de Las Lajas ★ (done, `core.landmarks-south-america`) | Ipiales | CO | ? | church | 1949 | ? |
| 150 | Puente General Rafael Urdaneta † | Maracaibo | VE | 8 700 m, main spans 235 m, 92 m high | bridge | 1962 | road: 2 + 2 lanes (trunk) |
| 151 | Basílica del Voto Nacional ★ (done, `core.landmarks-south-america`) | Quito | EC | 83 m | church | 1988 (finished) | — |
| 152 | Catedral de Lima ★ (done, `core.landmarks-south-america`) | Lima | PE | 45 m (Rossi and others, 2020) | church | 1535 (begun) | — |

## East Asia

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 153 | Tokyo Skytree † | Tokyo | JP | 634 m | lattice_tower | 2012 | — |
| 154 | Tokyo Tower ★ † (done, `core.landmarks-jp`) | Tokyo | JP | 332.6 m | lattice_tower | 1958 | — |
| 155 | Akashi Kaikyō Bridge (suspension) ★ (done, `core.landmarks-jp`; three pieces; the approach viaducts are left for #925) | Kobe–Awaji | JP | 3 911 m, main span 1 991 m, towers 282.8 m | bridge | 1998 | road: Kobe-Awaji-Naruto Expressway, motorway 3 + 3 lanes |
| 156 | Rainbow Bridge (two decks) † | Tokyo | JP | 798 m, main span 570 m, towers 127 m | bridge | 1993 | upper deck: Shuto Expressway 11, 2 + 2 lanes; lower deck: road 2 + 2 lanes, the Yurikamome, 2 tracks tagged light rail, electrified by a rail at 600 V 50 Hz; a footway each side |
| 157 | Great Seto Bridge (a chain of bridges and viaducts) ★ † (done, `core.landmarks-jp`; nine pieces: six bridges and the three viaducts on the islands between them; the approach viaducts at the coasts are left for #925) | Kurashiki–Sakaide | JP | 13 100 m, 9 398 m of it built (OSM); towers up to 194 m | bridge | 1988 | upper deck, road: Seto-Chuo Expressway (E30), motorway 2 + 2 lanes, 80 km/h; lower deck, rail: Honshi-Bisan line, 2 tracks, 1067 mm, 1.5 kV DC overhead, 130 km/h |
| 158 | Himeji Castle ★ (done, `core.landmarks-jp`; seven pieces: the keeps, the Bizen-maru, the turrets and gates round them, the west bailey) | Himeji | JP | 46.4 m (OSM) | historic | 1347 (founded) | — |
| 159 | Tōdai-ji, the Great Buddha Hall ★ (done, `core.landmarks-jp`) | Nara | JP | 48.7 m | church | 752 (the hall of 1709) | — |
| 160 | Tō-ji, the five-storey pagoda ★ (done, `core.landmarks-jp`) | Kyoto | JP | 55 m | church | 1644 | — |
| 161 | Tokyo Station, the Marunouchi building ★ (done, `core.landmarks-jp`; three states: 1914, 1947 and 2012) | Tokyo | JP | 36 m (OSM) | historic | 1914 | — |
| 162 | Oriental Pearl Tower ★ † (done, `core.landmarks-east-asia`) | Shanghai | CN | 468 m | transmitter_tower | 1998 (Wikidata) | — |
| 163 | Canton Tower † | Guangzhou | CN | 600 m | transmitter_tower | 2010 | — |
| 164 | Shanghai Tower † | Shanghai | CN | 632 m | modern | 2014 | — |
| 165 | Nanjing Yangtze River Bridge (two decks) ★ (done, `core.landmarks-east-asia`; six pieces, with the rail and road approach viaducts) | Nanjing | CN | 6 772 m, main spans 160 m | bridge | 1968 | upper deck: road 2 + 2 lanes (trunk); lower deck: rail, the Beijing–Shanghai line (京沪线), 2 tracks, 1435 mm, 25 kV 50 Hz overhead |
| 166 | Tsing Ma Bridge (suspension, two decks) ★ † (done, `core.landmarks-east-asia`; its blueprint is the whole Lantau Link, with the Ma Wan Viaduct and the Kap Shui Mun Bridge) | Hong Kong | HK (Wikidata: CN) | 2 160 m, main span 1 377 m, towers 206 m | bridge | 1997 | upper deck: motorway 3 + 3 lanes; lower deck (covered): the Lantau and Airport Railway, 2 tracks, 1432 mm, 1.5 kV DC overhead, and the Lantau Link road, 1 + 1 lanes (one of them reversible) |
| 167 | Bank of China Tower † | Hong Kong | HK (Wikidata: CN) | 367.4 m | modern | 1990 | — |
| 168 | Temple of Heaven, the Hall of Prayer for Good Harvests ★ (done, `core.landmarks-east-asia`) | Beijing | CN | 38 m (OSM) | church | ? | — |
| 169 | Tiananmen ★ (done, `core.landmarks-east-asia`) | Beijing | CN | 32 m high, 66 m long | historic | ? | — |
| 170 | Beijing National Stadium † | Beijing | CN | ? | modern | 2008 | — |
| 171 | N Seoul Tower ★ † (done, `core.landmarks-east-asia`) | Seoul | KR | 236.83 m | transmitter_tower | 1980 | — |
| 172 | Lotte World Tower † | Seoul | KR | 554.5 m (OSM 555 m) | modern | 2017 | — |
| 173 | Sungnyemun (Namdaemun) ★ (done, `core.landmarks-east-asia`; four states: 1398, 1907, 2008 and 2013) | Seoul | KR | 20.3 m (a survey) | historic | 1396 (rebuilt 2013) | — |
| 174 | Taipei 101 † | Taipei | TW | 508 m | modern | 2005 | — |
| 175 | Ryugyong Hotel † | Pyongyang | KP | 323 m to the roof, 335 m to the spire | modern | ? (unfinished) | — |
| 176 | Genghis Khan Equestrian Statue † | Tsonjin Boldog | MN | statue 40 m on a 10 m base | infrastructure | 2008 | — |

## South-East Asia

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 177 | Petronas Towers ★ † (done, `core.landmarks-south-east-asia`) | Kuala Lumpur | MY | 452 m (1 483 ft) | modern | 1999 | — |
| 178 | Kuala Lumpur Tower † | Kuala Lumpur | MY | 421 m | transmitter_tower | 1996 | — |
| 179 | Penang Bridge ★ † (done, `core.landmarks-south-east-asia`; the 8 km that OSM maps as bridge, in eight pieces, with a stage of 1985 before the widening of 2009) | George Town–Seberang Perai | MY | 13.5 km | bridge | 1985 | road: motorway, a 3-lane one-way carriageway each way, and a 1-lane one-way motorcycle lane outside each |
| 180 | Marina Bay Sands † | Singapore | SG | ? | modern | 2010 | — |
| 181 | Shwedagon Pagoda ★ (done, `core.landmarks-south-east-asia`) | Yangon | MM | 112 m | church | ? | — |
| 182 | Angkor Wat ★ (done, `core.landmarks-south-east-asia`; the temple, not its moat and outer enclosure) | Siem Reap | KH | ? | church | 12th century (Wikidata: 1200) | — |
| 183 | Wat Arun ★ (done, `core.landmarks-south-east-asia`) | Bangkok | TH | ? | church | 1656 | — |
| 184 | Rama VIII Bridge (cable-stayed) † | Bangkok | TH | 475 m, pylon 160 m | bridge | 2002 | road: one-way carriageways each side of the pylon (lanes ?); a footway each side |
| 185 | Long Biên Bridge ★ (done, `core.landmarks-south-east-asia`, as it stands since 1973, with a stage of 1902 before the war's damage) | Hanoi | VN | 1 680 m, 13.5 m high | bridge | ? | rail: 1 track, 1000 mm, not electrified; road: a 1-lane one-way carriageway each side of it; a footway each side |
| 186 | Monas (National Monument) ★ † (done, `core.landmarks-south-east-asia`) | Jakarta | ID | 137 m | historic | 1975 | — |
| 187 | Suramadu Bridge † | Surabaya–Madura | ID | 5 438 m, pylons 146 m | bridge | 2009 | road: 2 + 2 lanes (trunk), and a 1-lane one-way secondary road each side |
| 188 | Borobudur ★ (done, `core.landmarks-south-east-asia`) | Magelang | ID | ? | church | about 800 | — |
| 189 | Manila Cathedral † | Manila | PH | ? (OSM 53 m) | church | 1958 (present building) | — |
| 281 | Ho Chi Minh Mausoleum † | Hanoi | VN | 21.6 m (OSM 7.8 m for the body) | historic | 1975 | — |
| 282 | Saigon Notre-Dame Basilica ★ (done, `core.landmarks-south-east-asia`) | Ho Chi Minh City | VN | ? | church | 1880 | — |
| 283 | Japanese Bridge (Chùa Cầu) ★ (done, `core.landmarks-south-east-asia`) | Hội An | VN | 18 m long | bridge | ? | path: a footway |
| 284 | Ananda Temple ★ (done, `core.landmarks-south-east-asia`) | Bagan | MM | ? | church | 1091 | — |
| 285 | Pha That Luang ★ (done, `core.landmarks-south-east-asia`) | Vientiane | LA | ? | church | 1566 | — |
| 286 | Patuxai † | Vientiane | LA | ? (OSM's 174 m is not a height) | historic | 1968 | — |
| 287 | Wat Phra Kaew ★ (done, `core.landmarks-south-east-asia`; the temple in seven pieces, its gallery among them, not the Grand Palace) | Bangkok | TH | ? | church | 1785 | — |
| 288 | Ampera Bridge † | Palembang | ID | 1 117 m, main span 61 m | bridge | 1965 | road: lanes ? (not found in OSM by its Wikidata id) |
| 289 | Istiqlal Mosque † | Jakarta | ID | ? | church | 1978 | — |
| 290 | San Agustin Church ★ (done, `core.landmarks-south-east-asia`) | Manila | PH | 28 m (OSM), 67.14 m long | church | 1571 (begun) | — |
| 291 | Rizal Monument ★ (done, `core.landmarks-south-east-asia`) | Manila | PH | ? | historic | 1908 | — |
| 292 | Omar Ali Saifuddien Mosque † | Bandar Seri Begawan | BN | 52 m, 69 m long | church | 1958 | — |
| 293 | Cristo Rei of Dili ★ † (done, `core.landmarks-south-east-asia`) | Dili | TL | 27 m (OSM) | infrastructure | 1996 | — |
| 294 | Masjid Sultan ★ (done, `core.landmarks-south-east-asia`) | Singapore | SG | ? | church | 1932 | — |

## South Asia

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 190 | Taj Mahal ★ (done, `core.landmarks-in`; the mausoleum, the mosque, the guest house, the great gate and the garden) | Agra | IN | 73 m | historic | 1653 | — |
| 191 | Howrah Bridge (Rabindra Setu, cantilever) ★ (done, `core.landmarks-in`) | Kolkata | IN | 655.7 m, 85 m high | bridge | 1943 | road: one two-way carriageway (primary), lanes not tagged (?) |
| 192 | Qutb Minar ★ (done, `core.landmarks-in`) | Delhi | IN | 72.5 m | historic | ? | — |
| 193 | India Gate ★ (done, `core.landmarks-in`) | New Delhi | IN | 42 m | historic | 1931 | — |
| 194 | Gateway of India ★ (done, `core.landmarks-in`) | Mumbai | IN | 26 m | historic | 1924 | — |
| 195 | Bandra–Worli Sea Link † | Mumbai | IN | 5.6 km (3.5 mi), pylon 126 m, main spans 250 m (820 ft) | bridge | 2009 | road: motorway 4 + 4 lanes |
| 196 | Chenab Rail Bridge (arch) ★ † (done, `core.landmarks-in`; the arch and both approaches, 1 315 m in three pieces) | Reasi | IN | 1 315 m, height ? | bridge | 2025 | rail: Katra–Banihal line, 1 track, 1676 mm, 25 kV 50 Hz overhead |
| 197 | Pamban Railway Bridge (the new one) † | Rameswaram | IN | 2 065 m (the old bridge; the new one ?) | bridge | ? (the old bridge 1914) | rail: the new bridge, 1676 mm, 25 kV 50 Hz overhead, track count ? (OSM has two ways); the old bascule bridge beside it is disused |
| 198 | Lotus Temple † | New Delhi | IN | ? | church | 1986 | — |
| 199 | Faisal Mosque † | Islamabad | PK | 90 m | church | 1986 | — |
| 200 | Minar-e-Pakistan † | Lahore | PK | 62 m | historic | 1968 | — |
| 201 | Lotus Tower † | Colombo | LK | 356 m (OSM) | transmitter_tower | 2018 (Wikidata) | — |
| 202 | Jatiya Sangsad Bhaban † | Dhaka | BD | ? (Wikidata gives 155 m, doubtful for a building of this kind) | modern | 1982 | — |
| 203 | Padma Bridge (two decks) ★ (done, `core.landmarks-south-asia`; three pieces; the end viaducts and the rail link are left for #925) | Munshiganj–Shariatpur | BD | 6 150 m | bridge | 2022 | upper deck: road, motorway 2 + 2 lanes; lower deck: rail, 1 track, 1676 mm, not electrified |
| 204 | Boudhanath ★ (done, `core.landmarks-south-asia`) | Kathmandu | NP | 36 m | church | ? | — |

## Middle East

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 205 | Burj Khalifa ★ † (done, `core.landmarks-middle-east`) | Dubai | AE | 828 m (Wikidata also 829.8 m) | modern | 2010 | — |
| 206 | Burj Al Arab † | Dubai | AE | 321 m | modern | 1999 | — |
| 207 | Sheikh Zayed Grand Mosque ★ † (done, `core.landmarks-middle-east`) | Abu Dhabi | AE | ? | church | 2007 | — |
| 208 | Dubai Frame † | Dubai | AE | 150 m | modern | 2018 | — |
| 209 | Kingdom Centre † | Riyadh | SA | 302 m | modern | 2000 | — |
| 210 | Abraj Al Bait (the clock tower) † | Mecca | SA | 601 m (OSM; Wikidata 607 m) | modern | 2011 | — |
| 211 | Masmak Fort ★ (done, `core.landmarks-middle-east`) | Riyadh | SA | towers 18 m | historic | 1865 | — |
| 212 | Milad Tower ★ † (done, `core.landmarks-ir`) | Tehran | IR | 435 m | transmitter_tower | 2008 | — |
| 213 | Azadi Tower ★ † (done, `core.landmarks-ir`) | Tehran | IR | 45 m high, 63 m long | historic | 1971 | — |
| 214 | Si-o-se-pol (arch bridge) ★ (done, `core.landmarks-ir`) | Isfahan | IR | 297.76 m, spans 5.6 m | bridge | 1602 | path: a shared walking and cycling way (foot and bicycle designated) |
| 215 | Kuwait Towers † | Kuwait City | KW | 187 m | infrastructure | 1977 | — |
| 216 | Dome of the Rock ★ (done, `core.landmarks-middle-east`) | Jerusalem | PS | dome 34 m (OSM) | church | 691 | — |
| 217 | Al-Shaheed Monument † | Baghdad | IQ | ? | historic | 1983 | — |
| 218 | Museum of Islamic Art † | Doha | QA | ? (OSM 20 m) | modern | 2008 | — |
| 219 | Bahrain World Trade Center † | Manama | BH | 240 m | modern | 2008 | — |
| 220 | Sultan Qaboos Grand Mosque † | Muscat | OM | ? | church | ? | — |
| 221 | Temple of Bacchus ★ (done, `core.landmarks-middle-east`) | Baalbek | LB | 31 m | historic | ? (Roman) | — |
| 222 | Chords Bridge (cable-stayed) † | Jerusalem | IL | 360 m, pylon 118 m | bridge | 2008 | rail: light rail, 2 tracks, 1435 mm, 750 V DC overhead; a footway |

## North Africa

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 223 | Great Pyramid of Giza ★ (done, `core.landmarks-eg`; one landmark in seven pieces with 224, the pyramids of Khafre, Menkaure and the queens and the valley temple) | Giza | EG | 138.8 m now (OSM), 146.7 m when built | historic | about 2560 BC | — |
| 224 | Great Sphinx of Giza ★ (done, `core.landmarks-eg`; a piece of 223) | Giza | EG | 20.2 m high, 73.5 m long | infrastructure | about 2560 BC | — |
| 225 | Cairo Tower ★ † (done, `core.landmarks-eg`) | Cairo | EG | 187 m | transmitter_tower | 1961 | — |
| 226 | Aswan High Dam | Aswan | EG | ? | infrastructure | 1960 (begun) | road on the crest ? |
| 227 | Muhammad Ali Mosque ★ (done, `core.landmarks-eg`) | Cairo | EG | 82 m | church | 1848 | — |
| 228 | Hassan II Mosque ★ † (done, `core.landmarks-ma`) | Casablanca | MA | ? | church | 1993 | — |
| 229 | Koutoubia Mosque ★ (done, `core.landmarks-ma`) | Marrakesh | MA | 68 m | church | 1147 | — |
| 230 | Maqam Echahid † | Algiers | DZ | 92 m | historic | 1982 | — |
| 231 | Djamaa el Djazaïr † | Algiers | DZ | 265 m (the minaret) | church | 2019 | — |
| 232 | Sidi M'Cid Bridge ★ (done, `core.landmarks-dz`) | Constantine | DZ | 159 m long (OSM), 175 m above the gorge | bridge | 1912 | road: 1 lane (secondary), taken in turns; OSM maps no footway on it |
| 233 | Great Mosque of Kairouan ★ (done, `core.landmarks-tn`) | Kairouan | TN | 125 m long, height ? | church | 670 | — |
| 234 | Amphitheatre of El Jem ★ (done, `core.landmarks-tn`) | El Djem | TN | ? | historic | 238 | — |
| 295 | Hassan Tower ★ (done, `core.landmarks-ma`) | Rabat | MA | 44 m (OSM) | historic | 1190 (begun) | — |
| 296 | Bab Mansour ★ (done, `core.landmarks-ma`) | Meknes | MA | 32 × 29 m (OSM) | historic | 1732 | — |
| 297 | Notre-Dame d'Afrique ★ (done, `core.landmarks-dz`) | Algiers | DZ | 33 × 58 m (OSM) | church | 1872 | — |
| 298 | Santa Cruz Fort ★ (done, `core.landmarks-dz`) | Oran | DZ | 121 × 48 m (OSM) | historic | 1604 (Wikipedia) | — |
| 299 | Al-Zaytuna Mosque ★ (done, `core.landmarks-tn`) | Tunis | TN | 43 m | church | 698 | — |
| 300 | Ribat of Monastir ★ (done, `core.landmarks-tn`) | Monastir | TN | ? | historic | 796 | — |
| 301 | Arch of Septimius Severus, Leptis Magna ★ (done, `core.landmarks-north-africa`) | Khoms | LY | 11.8 × 11.1 m (OSM) | historic | about 203 (Wikipedia) | — |
| 302 | Red Castle (Assaraya al-Hamra) ★ (done, `core.landmarks-north-africa`) | Tripoli | LY | 162 × 156 m (OSM), 21 m (The Libya Observer) | historic | ? (16th-century ramparts) | — |
| 303 | Mosque of Ibn Tulun ★ (done, `core.landmarks-eg`) | Cairo | EG | minaret 40.44 m, 92 m long | church | 879 | — |
| 304 | Bibliotheca Alexandrina † | Alexandria | EG | ? | modern | 2002 | — |
| 305 | Pyramids of Meroë ★ (done, `core.landmarks-north-africa`; one landmark in two pieces, the north cemetery with all 38 pyramids OSM maps and the south one: see the notes) | Begrawiya | SD | ? | historic | ? | — |
| 306 | Chinguetti Mosque ★ (done, `core.landmarks-north-africa`) | Chinguetti | MR | 31 × 40 m (OSM), 12 m (plizio.com) | church | 13th or 14th century (Wikipedia) | — |

## Central Asia

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 307 | Po-i-Kalyan: Kalyan Minaret ★ (done, `core.landmarks-central-asia`; with the Kalyan Mosque and the Mir-i-Arab Madrasa) | Bukhara | UZ | 46.5 m (OSM) | historic | 1127 | — |
| 308 | Registan ★ (done, `core.landmarks-central-asia`; the three madrasas and the paving between them, before and after the dome of 1975) | Samarkand | UZ | ? | historic | 1417 (the first madrasa) | — |
| 309 | Gur-e-Amir ★ (done, `core.landmarks-central-asia`) | Samarkand | UZ | 30 m | historic | 1404 | — |
| 310 | Ark of Bukhara ★ (done, `core.landmarks-central-asia`) | Bukhara | UZ | 20 m (Wikidata, OSM) | historic | ? | — |
| 311 | Tashkent Tower † | Tashkent | UZ | 375 m (OSM) | transmitter_tower | 1985 | — |
| 312 | Bayterek † | Astana | KZ | 105 m | modern | ? | — |
| 313 | Khan Shatyr Entertainment Center † | Astana | KZ | 150 m | modern | 2010 | — |
| 314 | Mausoleum of Khoja Ahmed Yasawi ★ (done, `core.landmarks-central-asia`) | Turkistan | KZ | ? (OSM 19 m for the body) | historic | about 1400 | — |
| 315 | Burana Tower ★ (done, `core.landmarks-central-asia`) | Tokmok | KG | 25 m now (Wikidata also gives 45 m, the original) | historic | about 1100 | — |
| 316 | Turkmenistan Tower † | Ashgabat | TM | 211 m (OSM) | transmitter_tower | 2011 | — |
| 317 | Arch of Neutrality † | Ashgabat | TM | 95 m (Wikidata also 75 m) | modern | 1998 and 2010 (Wikidata gives both) | — |
| 318 | Minaret of Jam ★ (done, `core.landmarks-central-asia`) | Shahrak | AF | 65 m | historic | 1194 | — |

## The Caucasus

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 319 | Tbilisi TV Broadcasting Tower ★ † (done, `core.landmarks-caucasus`) | Tbilisi | GE | 274.5 m | lattice_tower | 1972 | — |
| 320 | Bridge of Peace † | Tbilisi | GE | 156 m | bridge | 2010 | path: pedestrian, cycling permitted |
| 321 | Holy Trinity Cathedral (Sameba) † | Tbilisi | GE | 87 m (OSM), 77 m long | church | 2004 | — |
| 322 | Svetitskhoveli Cathedral ★ (done, `core.landmarks-caucasus`) | Mtskheta | GE | 49 m (OSM) | church | 1001 (Wikidata) | — |
| 323 | Flame Towers † | Baku | AZ | ? | modern | 2013 | — |
| 324 | Heydar Aliyev Center † | Baku | AZ | ? | modern | 2012 | — |
| 325 | Maiden Tower ★ (done, `core.landmarks-caucasus`) | Baku | AZ | 29.5 m | historic | 12th century (Wikidata: 1200) | — |
| 326 | Baku TV Tower † | Baku | AZ | 310 m | transmitter_tower | 1996 | — |
| 327 | Etchmiadzin Cathedral ★ (done, `core.landmarks-caucasus`) | Vagharshapat | AM | 27 m, 29 m long | church | 303 | — |
| 328 | Yerevan Cascade † | Yerevan | AM | 78 m | modern | 2009 (finished) | — |
| 329 | Mother Armenia † | Yerevan | AM | statue 22 m on its pedestal, 54 m in all (OSM) | infrastructure | 1967 | — |

## Pacific islands

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 330 | Haʻamonga ʻa Maui ★ (done, `core.landmarks-oceania`) | Tongatapu | TO | 5.2 m high, 5.8 m long | historic | about 1300 | — |
| 331 | Sacred Heart Cathedral ★ (done, `core.landmarks-oceania`) | Suva | FJ | ? | church | 1902 | — |
| 332 | Aloha Tower ★ (done, `core.landmarks-us`) | Honolulu | US | 56 m (Wikidata, OSM) | infrastructure | 1926 | — |
| 333 | ʻIolani Palace ★ (done, `core.landmarks-us`) | Honolulu | US | 23 m (OSM) | historic | 1879 | — |
| 334 | Dulce Nombre de Maria Cathedral Basilica † | Hagåtña | GU (Wikidata: US) | ? | church | 1959 | — |
| 335 | Nouméa Cathedral (Saint-Joseph) ★ (done, `core.landmarks-oceania`) | Nouméa | NC (Wikidata: FR) | ? | church | 1887 | — |
| 336 | Immaculate Conception Cathedral † | Apia | WS | ? | church | 2014 | — |

## Sub-Saharan Africa

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 235 | Hillbrow Tower ★ † (done, `core.landmarks-sub-saharan-africa`) | Johannesburg | ZA | 269 m (OSM 270 m) | transmitter_tower | 1971 | — |
| 236 | Sentech Tower † | Johannesburg | ZA | 234 m (OSM) | transmitter_tower | 1962 | — |
| 237 | Moses Mabhida Stadium † | Durban | ZA | ? | modern | 2009 | — |
| 238 | Nelson Mandela Bridge † | Johannesburg | ZA | ? | bridge | 2003 | road: 2 lanes (tertiary; direction split ?) |
| 239 | Ponte Maputo–Katembe ★ † (done, `core.landmarks-sub-saharan-africa`; three pieces: the suspension bridge and the viaducts on either side) | Maputo | MZ | 3 041 m, main span 680 m, towers 141 m | bridge | 2018 | road: two one-way carriageways (trunk), lanes ? |
| 240 | Estação Central dos CFM ★ (done, `core.landmarks-sub-saharan-africa`) | Maputo | MZ | ? | historic | 1910 | — |
| 241 | Fort São Sebastião ★ (done, `core.landmarks-sub-saharan-africa`; with the chapel of Nossa Senhora do Baluarte) | Ilha de Moçambique | MZ | walls 247 × 215 m (OSM) | historic | 1558 (begun) | — |
| 242 | Ponte Dona Ana (railway) ★ (done, `core.landmarks-sub-saharan-africa`; the 40 truss spans, in two pieces; the approaches are left for #925) | Sena–Mutarara | MZ | 3 670 m, the trusses 2 993 m, spans 33 × 80 m and 7 × 50 m | bridge | 1935 (en.wikipedia: 1934) | rail: 1 track, 1067 mm, not electrified; a path |
| 243 | Fortaleza de São Miguel ★ (done, `core.landmarks-sub-saharan-africa`) | Luanda | AO | ? | historic | ? | — |
| 244 | Memorial António Agostinho Neto † | Luanda | AO | ? | historic | ? | — |
| 245 | Royal Fortress of São Filipe ★ (done, `core.landmarks-sub-saharan-africa`) | Cidade Velha | CV | walls 111 × 102 m (OSM) | historic | 1593 | — |
| 246 | Kenyatta International Convention Centre † | Nairobi | KE | 105 m | modern | 1974 | — |
| 247 | Fasil Ghebbi (Fasilides' castle) ★ (done, `core.landmarks-sub-saharan-africa`; eight pieces: the castles, the halls, the library, the chancellery and the wall) | Gondar | ET | 32 m (Lonely Planet) | historic | 17th century | — |
| 248 | Great Mosque of Djenné ★ (done, `core.landmarks-sub-saharan-africa`) | Djenné | ML | 16 m, 75 m long | church | 1907 | — |
| 249 | Basilica of Our Lady of Peace † | Yamoussoukro | CI | 158 m | church | 1989 | — |
| 250 | Third Mainland Bridge † | Lagos | NG | 10 500 m | bridge | 1990 | road: two one-way motorway carriageways, lanes ? |
| 251 | African Renaissance Monument † | Dakar | SN | 60 m | infrastructure | 2010 | — |
| 252 | Victoria Falls Bridge (arch) ★ (done, `core.landmarks-sub-saharan-africa`; two stages: 1905 with two tracks and no road, 1930 with its deck raised by 1.4 m and widened for one alternating lane) | Victoria Falls–Livingstone | ZM/ZW | 198 m | bridge | 1905 | road: 1 lane (trunk, alternating ?); rail: 1 track, 1067 mm, not electrified |
| 253 | Independence Arch † | Accra | GH | ? (OSM 30 m) | historic | ? | — |

## Oceania

| # | Structure | City | CC | Size | G | Opened | Networks |
|---|---|---|---|---|---|---|---|
| 254 | Sydney Harbour Bridge (arch) ★ (done, `core.landmarks-au`, with its five approach spans on either side) | Sydney | AU | 1 149 m, arch span 503 m, 134 m high | bridge | 1932 | road: Bradfield Highway, motorway 4 + 2 lanes, and the Cahill Expressway's carriageway beside it (lanes not tagged, ?); rail: 2 tracks, 1435 mm, 1.5 kV DC overhead; a two-way cycle path and a footway |
| 255 | Sydney Opera House ★ † (done, `core.landmarks-au`) | Sydney | AU | 67 m | modern | 1973 | — |
| 256 | Sydney Tower † | Sydney | AU | 306 m | transmitter_tower | 1981 | — |
| 257 | Telstra Tower (Black Mountain Tower) † | Canberra | AU | 195.2 m | transmitter_tower | 1980 | — |
| 258 | Story Bridge (cantilever) ★ (done, `core.landmarks-au`; the steel structure; the approaches are left for #925) | Brisbane | AU | 444.4 m (OSM, the steel structure), main span 281.7 m, 74 m high | bridge | 1940 | road: Bradfield Highway, 3 + 3 lanes (trunk); two-way cycle paths and footways |
| 259 | West Gate Bridge † | Melbourne | AU | 2 582.4 m | bridge | 1978 | road: West Gate Freeway, motorway 5 + 5 lanes |
| 260 | Flinders Street Station ★ (done, `core.landmarks-au`) | Melbourne | AU | ? | historic | 1854 (the first station; the present building ?) | — |
| 261 | Royal Exhibition Building ★ (done, `core.landmarks-au`) | Melbourne | AU | 67 m (OSM, the dome; 20 m for the body) | historic | 1879 | — |
| 262 | Parliament House † | Canberra | AU | ? | modern | 1988 | — |
| 263 | St Mary's Cathedral ★ (done, `core.landmarks-au`, with a stage of 1928 before the spires of 2000) | Sydney | AU | 74.6 m | church | 1838 (the first church) | — |
| 264 | Sky Tower ★ † (done, `core.landmarks-oceania`) | Auckland | NZ | 328 m | transmitter_tower | 1997 | — |
| 265 | Auckland Harbour Bridge (cantilever truss) ★ (done, `core.landmarks-oceania`, with a stage of 1959 before the clip-ons; its reversible lanes wait for #926) | Auckland | NZ | 1 020 m, main span 243.8 m | bridge | 1959 | road: Auckland Northern Motorway, 8 lanes on three carriageways: 4 on the middle one (tagged two-way, 1 + 1 given a direction) and 2 one-way on each outer one |
| 266 | Cardboard Cathedral † | Christchurch | NZ | ? | church | 2013 | — |
| 267 | Dunedin Railway Station ★ (done, `core.landmarks-oceania`) | Dunedin | NZ | ? (OSM 8 m for the body) | historic | 1906 | — |
| 268 | National Parliament House † | Port Moresby | PG | ? | modern | ? | — |
| 269 | Jean-Marie Tjibaou Cultural Centre † | Nouméa | NC (Wikidata: FR) | ? | modern | ? | — |

## Decisions for the built packs

Tiago decided these on 8 December 2026 (#918); the packs follow them.

- **Approaches are not built.** A bridge is built from end to end of its
  main structure; its approach viaducts and ramps are built in the game by
  snapping ordinary viaducts to the deck ends (#925). This covers the
  Golden Gate, Brooklyn, Akashi Kaikyō, Padma, Rio–Niterói, Sydney Harbour
  and Queen Emma bridges. Nanjing, Maputo–Katembe, Chenab, the Lantau Link,
  Hell Gate, Lions Gate and the Bridge of the Americas come whole since
  #1682, each in several pieces.
- **Odd lanes wait for #926**: the Auckland Harbour Bridge's reversible
  lanes, the Victoria Falls Bridge's single alternating lane and Long
  Biên's motorcycle-only roads keep ordinary decks until then.
- **Sources**: OpenStreetMap for geometry (positions, lengths, spans,
  outlines), Wikidata for heights. Where Wikidata has no height, OSM's is
  used and the generator says so. The disagreements are listed below.
- **Names**: `name` and `real_name` are the usual English names, also
  where the local name is in Latin script (Queen Emma Bridge, not Koningin
  Emmabrug; Christ the Redeemer, not Cristo Redentor). Local and native
  forms come later as the asset's translations (#821). Where English uses
  the local name itself (Castillo San Felipe del Morro, Wat Arun,
  Si-o-se-pol), that is kept.
- **Estimates**: heights no source gives stay estimates, marked in each
  generator (Tiago, 8 December 2026).
- **Shared walks**: a path OSM tags for walking and cycling together is a
  `core.shared-path` deck (the Golden Gate's east sidewalk, Si-o-se-pol,
  both Hercílio Luz paths, the Queen Emma Bridge).

### Where OpenStreetMap and Wikidata disagree

| # | Structure | Figure | OSM | Wikidata | Used |
| --- | --- | --- | --- | --- | --- |
| 114 | Brooklyn Bridge | tower height | 82.9 m | 84 m | Wikidata |
| 111 | CN Tower | height | 553 m | 553.3 m | Wikidata |
| 128 | El Castillo | height | 30 m | 24 m | Wikidata |
| 128 | El Castillo | base | 55.7 × 56.3 m | 55.5 m wide | OSM |
| 134 | Ponte Rio–Niterói | length | 10.5 km | 13.3 km (with the ramps) | OSM |
| 135 | Ponte Hercílio Luz | length | 816 m | 821 m | OSM |
| 155 | Akashi Kaikyō Bridge | length | 3 953 m (outline) | 3 911 m | OSM |
| 155 | Akashi Kaikyō Bridge | main span | 1 990 m (tower centres) | 1 991 m | OSM |
| 155 | Akashi Kaikyō Bridge | tower height | 298.3 m | 282.8 m | Wikidata |
| 165 | Nanjing Yangtze River Bridge | rail length | 6 802 m | 6 772 m | OSM |
| 171 | N Seoul Tower | height | 236.7 m | 236.83 m | Wikidata |
| 186 | Monas | height | 132 m | 137 m | Wikidata |
| 185 | Long Biên Bridge | length | 1 730.7 m | 1 680 m | OSM |
| 190 | Taj Mahal | height | 68 m | 73 m | Wikidata |
| 191 | Howrah Bridge | length | 663 m | 655.7 m | OSM |
| 196 | Chenab Rail Bridge | length | 493 m (the arch's way), 1 315 m (all three ways) | 1 315 m | both |
| 213 | Azadi Tower | height | 62 m | 45 m | Wikidata |
| 213 | Azadi Tower | length | 68.9 × 40 m (outline) | 63 m | OSM for the plinth |
| 214 | Si-o-se-pol | length × width | 295.6 × 13.5 m | 297.76 × 13.75 m | OSM |
| 223 | Great Pyramid of Giza | height now | 138.8 m | 137.5 m (146.7 m original) | Wikidata |
| 224 | Great Sphinx | length × width | 75 × 19.1 m | 73.5 × 19 m | OSM |
| 229 | Koutoubia Mosque | height | 71 m | 68 m | Wikidata |
| 248 | Great Mosque of Djenné | height | 10 m | 16 m | Wikidata (OSM's 10 m for the walls) |
| 248 | Great Mosque of Djenné | plinth | none (building 60 × 58 m) | 75 × 75 m | Wikidata |
| 235 | Hillbrow Tower | height | 270 m | 269 m | Wikidata |
| 239 | Ponte Maputo–Katembe | length | 3 061 m | 3 041 m | OSM |
| 240 | Maputo station | storeys | 1 | 2 | Wikidata |
| 252 | Victoria Falls Bridge | length | 202.4 m | 198 m | OSM |
| 254 | Sydney Harbour Bridge | width | 51.7 m | 48.8 m | OSM |
| 265 | Auckland Harbour Bridge | length | 1 101.4 m | 1 020 m | OSM |
| 265 | Auckland Harbour Bridge | main span | 241.7 m | 243.8 m | OSM |
| 277 | Havana Cathedral | plan | 33.3 × 53.1 m | 34 × 36 m | OSM |
| 303 | Mosque of Ibn Tulun | plan | 120.1 × 141.6 m (courtyard 89 × 90 m) | 92 × 92 m | OSM |
| 314 | Khoja Ahmed Yasawi | date | 1385 | 1400 | Wikidata |
| 318 | Minaret of Jam | date | ~11th century | 1194 | Wikidata |
| 322 | Svetitskhoveli | date | 1010 | 1001 | Wikidata |
| 327 | Etchmiadzin | plan | 56 × 35 m (with joined buildings) | 29 × 23 m | OSM |
| 330 | Haʻamonga ʻa Maui | size | 10.2 × 5.3 m (the site) | 5.8 m long, 5.2 m high (the stones) | both: OSM for the pad, Wikidata for the stones |
| 280 | The Red House | length | 142.0 m (outline) | 152 m | OSM |
| 166 | Tsing Ma Bridge | length | 2 179 m | 2 160 m | OSM |
| 166 | Tsing Ma Bridge | main span | 1 378 m (tower centres) | 1 377 m | OSM |
| 169 | Tiananmen | height | 35 m (building parts) | 32 m | Wikidata |
| 169 | Tiananmen | length | 117.7 m (the platform) | 66 m | OSM |
| 193 | India Gate | height | 45 m | 42 m | Wikidata (OSM's levels scaled) |
| 204 | Boudhanath | height | 51 m | 36 m | Wikidata (OSM's levels scaled) |
| 309 | Gur-e-Amir | height | 31 m | 30 m | Wikidata |
| 310 | Ark of Bukhara | gate towers' height | 33 and 36 m (the walls 20 m) | 20 m (the whole) | Wikidata |
| 315 | Burana Tower | date | 10th–11th century | 1100 | OSM ("an 11th-century minaret" in the description) |
| 157 | Great Seto Bridge | length | 9 398 m (the bridges and the island viaducts) | 13 100 m (with the approaches at the coasts) | OSM |
| 157 | Shimotsui-Seto Bridge | length | 1 475 m | 1 447 m | OSM |
| 157 | Shimotsui-Seto Bridge | main span | 941 m (tower centres) | 940 m | OSM |
| 157 | Kita Bisan-Seto Bridge | main span | 990 m | 990 m (OSM has the southern tower 24 m too far north) | the owner's drawings |
| 157 | Minami Bisan-Seto Bridge | length | 1 720 m | 1 723 m | OSM |
| 159 | Tōdai-ji | plan | 73.7 × 65.6 m (the terrace) | 57 × 50.5 m (the hall) | both |
| 232 | Sidi M'Cid Bridge | length | 159.1 m | 164 m | OSM |
| 306 | Chinguetti Mosque | place | 20.4548, -12.3637 (the old town) | 20.4633, -12.3667 (the new town, 1 km north) | OSM |
| 115 | Hell Gate Bridge | span | 302 m (between the towers) | 310 m | OSM |
| 115 | Hell Gate Bridge | opened | 1917 | 1916 | Wikidata |
| 117 | Lions Gate Bridge | main span | 455.2 m | 472 m | OSM |
| 117 | Lions Gate Bridge | length | 1 553.7 m | 1 823 m (with its viaduct) | OSM (all of it built, in two pieces) |
| 124 | Washington Monument | height | 169.294 m | 169.046 m | Wikidata |
| 125 | United States Capitol | height | 87.6 m | 88 m | Wikidata |
| 125 | United States Capitol | plan | 229.1 × 107.8 m | 500 × 400 m | OSM |
| 130 | Bridge of the Americas | length | 1 676.3 m | 1 654 m | OSM (all of it built, in three pieces) |
| 151 | Basílica del Voto Nacional | height of the towers | 115 m (crossing 74 m) | 83 m | Wikidata, OSM's proportions kept (crossing 53.4 m) |
| 258 | Story Bridge | length | 444.4 m (the steel structure) | 777 m (with approaches) | OSM |
| 179 | Penang Bridge | length | 7 985 m (what is mapped as bridge) | 13.5 km (with the roads on land) | OSM |
| 290 | San Agustin Church | length | 69.6 m | 67.14 m | OSM |
| 290 | San Agustin Church | width | 30.8 m | 24.93 m | OSM |
| 242 | Dona Ana Bridge | length | 3 671 m with the approaches, 2 993 m of trusses | 3 670 m | OSM, the trusses only |
| 227 | Muhammad Ali Mosque | height (minarets) | 64 m | 82 m | Wikidata |
| 233 | Great Mosque of Kairouan | plan | 73.6 × 127 m | 85 × 125 m | OSM |
| 331 | Sacred Heart Cathedral, Suva | place | -18.1398, 178.4254 (Pratt Street) | -18.1416, 178.442 (a suburb 1.7 km east) | OSM |

Wikidata has no height for these, so OSM's is used: Hassan II Mosque
(190 m), Hassan Tower (44 m), Sheikh Zayed Grand Mosque, Himeji Castle,
Flinders Street Station, the Auckland Harbour Bridge, Chenab, Cristo Rei of
Dili, ʻIolani Palace, Svetitskhoveli, the Kalyan Minaret, Registan, the
Yasawi mausoleum, Havana's Morro Castle, the Maracanã, the Teatro Colón, the
Royal Exhibition Building, Tokyo Station, the Hall of Prayer for Good
Harvests, the Dome of the Rock, Angkor Wat, Borobudur, the Ananda Temple,
San Agustin Church, the Rizal Monument, Masjid Sultan, the Penang Bridge's
pylons and the Great Mosque of Kairouan's minaret.

Neither has one for Wat Arun, Pha That Luang, Wat Phra Kaew, Meroë, El
Morro, the Citadelle, Havana Cathedral, Brimstone Hill Fortress, the Gran
Teatro de La Habana, Bridgetown's Parliament Buildings, the Teatro
Amazonas, Fort São Sebastião, the Royal Fortress of São Filipe, the Dona
Ana Bridge (its 12 m deep trusses are from a CLME 2017 paper), the Ribat of
Monastir, the Sacred Heart Cathedral in Suva, Notre-Dame d'Afrique, the
Santa Cruz Fort and the Arch of Septimius Severus: those are estimates,
said so in their generators.

Neither has one, but another source does: the Story Bridge (74 m,
Wikipedia; trusses 47.34 m, Queensland Heritage Register), Lima Cathedral
(45 m, Rossi and others, International Journal of Architectural Heritage
14, 2020; OSM's 27 and 25 m are not used), the towers of the Hitsuishijima
and Iwakurojima bridges (148 to 161 m, ja.wikipedia), Sungnyemun (20.3 m, a
Korean survey paper), Masmak Fort (towers 18 m, en.wikipedia; the walls
estimated), the Saigon Notre-Dame Basilica (crosses 60.5 m), Fasilides'
Castle (32 m, Lonely Planet), the Amphitheatre of El Jem (36 m), Dunedin
Railway Station's clock tower (37 m), Nouméa Cathedral (25.75 m), the
Muhammad Ali Mosque's dome (52 m), Bab Mansour (16 m, a travel guide), the
Red Castle (21 m, The Libya Observer) and the Chinguetti Mosque (12 m,
plizio.com).

The Tsing Ma Bridge's width differs too: about 34.3 m on OSM's outline,
41 m on en.wikipedia and Structurae (used; narrower between the towers'
legs and at the Tsing Yi anchorage).

### Broadcasting

Milad Tower and Cairo Tower have no `[broadcast]` table: no station,
power or coverage could be sourced for either, and none is estimated
(Tiago, 8 December 2026). One is added when a licence register gives it.

| # | Tower | What it carries | Source |
| --- | --- | --- | --- |
| 111 | CN Tower | 8 digital TV stations (up to 106.9 kW ERP), 9 FM stations (class C1, 36.2 kW the commonest); antennas 526 m up; TV range 97 km (grade B contour), FM 86 km (class C1 protected contour) | ISED broadcasting database extract of 2 December 2026; Industry Canada's GTA FM report (2001) |
| 154 | Tokyo Tower | 2 FM stations (TOKYO FM, 125 kW ERP; InterFM897); TV moved to Tokyo Skytree in 2013 and the tower is only its standby | MIC licence data as cited in ja.wikipedia; MIC Kanto press release, 24 June 2015; Tokyo FM. Range 70 km is an estimate |
| 171 | N Seoul Tower | KBS 1TV, KBS 2TV and SBS; 2 FM stations | YTN (the operator); ko.wikipedia; OhmyNews 2010. No ERP; ranges (TV 50, FM 40 km) are estimates |
| 212 | Milad Tower | built for FM, TV and DVB, but no station, power or coverage could be sourced; no `[broadcast]` | — |
| 225 | Cairo Tower | no service could be sourced (OSM tags it an observation tower); no `[broadcast]` | — |
| 264 | Sky Tower | 22 FM licences (16 at 30.6 kW ERP), 5 digital TV multiplexes (0.31 kW ERP); antennas 263 to 298 m; no mobile | RSM licence database (December 2022) and RSM's TV channel table (November 2024). Ranges are derived from the radio horizon (FM 80 km) or estimated (TV 30 km) |
| 319 | Tbilisi TV Tower | 2 DVB-T2 multiplexes at 11.54 kW ERP from 130 m; 1 FM station | GNCC/EBRD switchover study (2014); the operator, tvrcenter.ge; OSM `communication:*`. Ranges are estimates |

## Notes on single entries

- **122, 142, 226 (dams)**: not built. Real maps import a dam as a working
  dam; the Hoover, Itaipu and Aswan dams wait for #400, where a landmark
  model replaces the generic dam (Tiago, 8 December 2026). Three Gorges is
  left out for the same reason (below).
- **134 (Ponte Rio–Niterói)**: the road has the levels of the longitudinal
  section published in Informes de la Construcción 304: 24.8 m above the
  sea from the port of Rio, 2.5 per cent up to 71.4 m over the main span
  and down to 25 m on the island of Mocanguê, 24.8 m over the Niterói
  channel and 13 m at the last end. At the Rio end it comes down to 22 m,
  where the ramps of the Caju interchange (elevated on OSM) meet it: a
  city that joined the end at the 12 m it had before has to lay those
  roads again. Over the bay each pier is a pair of hollow shafts, one
  under each box girder and as wide (6.86 m), on one block, longer
  towards its foot: the steel spans' as in the section's drawing, the
  others' scaled from photographs on Wikimedia Commons. On land the piers
  are taken as the same pairs.
- **157 (Great Seto Bridge)**: nine pieces, as the Ponte Vasco da Gama is
  in eight: the six bridges and the viaducts on Hitsuishijima, Iwakurojima
  and Yoshima that link their decks. The approach viaducts at the two
  coasts are not built (#925). The pieces are laid out in the game's own
  metres (111 320 to a degree), so they meet within 2 cm on the map.
  The piers stand where the owner's general drawings have them (Honshi
  Technical Report 25, 31, 33, 41 and 129): 30 under the Hitsuishijima
  Viaduct and 10 under the Yoshima Viaduct. The Shimotsui-Seto Bridge has
  no anchorage block on Honshu: its cables go into two tunnels in the hill.
  The levels are theirs too: the road 54.6 m above the sea in the middle
  of the Shimotsui-Seto Bridge, 47.6 m at its lowest near the end of the
  Hitsuishijima Viaduct, then up 1 per cent to 93 m over the anchorage the
  Kita and Minami Bisan-Seto Bridges share and down to 81 m at the
  Shikoku end.
- **165 (Nanjing)**: built with its approaches (25 December 2026), the
  railway's to their embankments and the road's down to the banks; the
  ramp at Huilongqiao is not built.
- **166 (Tsing Ma)**: the main span and the Ma Wan side span hang from the
  cables; the four 72 m spans on Tsing Yi stand on piers (Highways
  Department factsheet). OpenStreetMap tags one lower road
  `oneway=reversible` without hours; the deck uses the importer's own hours.
- **166, 167 (Hong Kong) and 269 (Nouméa)**: Wikidata gives the country as
  CN and FR; ISO 3166 has codes of their own (HK, NC), which the packs
  would use.
- **182 (Angkor Wat)**: the temple only, not its moat and outer
  enclosure.
- **197 (Pamban)**: OpenStreetMap has the old bridge (disused, with its
  bascule span) and the new railway bridge beside it, electrified. The new
  one is the one proposed; its length and date are not on Wikidata yet.
- **202 (Jatiya Sangsad Bhaban)**: Wikidata's 155 m is not taken: it is
  more likely a plan dimension than a height.
- **216 (Dome of the Rock)**: keeps Wikidata's country code, PS (Tiago,
  8 December 2026, #918).
- **232 (Sidi M'Cid)**: the road stands 48 m above the ground at its middle,
  not 175 m: the game's elevation data smooths the narrow gorge away, and at
  48 m the road meets both rims. The rock under its towers goes down to that
  ground and stands inside the slopes on a real map.
- **274 (Brimstone Hill)**: the citadel, Fort George, stands on its hilltop;
  the Prince of Wales Bastion, a lower work, the west walls, the barracks'
  ruins and the visitors' pavilions are pieces of their own on the slopes
  below, on the ground as it lies. OSM names only the barracks; the Prince of
  Wales Bastion is known by its shape. The Magazine Bastion, the road's gates
  and the lime kiln are not mapped under those names and are left out.
- **305 (Pyramids of Meroë)**: built as the 38 pyramid footprints
  OpenStreetMap maps inside the site's outline (way 313649889); OSM does
  not number them and tags no heights. No height per pyramid is published
  freely: Hinkel (Sudan & Nubia 4, 2000), the Qatari mission's report
  (Riedel et al., Sudan & Nubia 20, 2016) and Sudan's World Heritage
  documents give none, and Dunham's Royal Cemeteries of Kush IV and V and
  Hinkel's plans in the DAI archive are not freely available. The group's
  figures come from Sudan's documents for World Heritage site 1336: most
  pyramids stand to half their original height (nomination text,
  whc.unesco.org/document/168998) and their faces incline at about 70°
  (state of conservation report 2019, whc.unesco.org/document/219108).
  Most are drawn as half the pyramid their footprint would carry at 70°,
  the largest 12.5 m; which are mounds, which stand taller and which five
  are restored is estimated (#1682). The south cemetery is a second piece
  of the site, its pyramids placed from an aerial photograph: OSM maps
  none of them. The west cemetery, now rubble, is not built. Matching each
  footprint to its Beg. N number and its surveyed height waits for Dunham's
  volumes or Hinkel's plans (Tiago, 8 December 2026).
- **Hong Kong's MTR gauge** is 1432 mm in OpenStreetMap, not 1435 mm; the
  rail preset or `gauge_mm` must say so.

## Rights

Why each † is marked. "Not recorded" means Wikidata names no architect
or designer; the structure is younger than 70 years, so its designer's
rights may run. "Firm" means Wikidata names only a company. The
death dates are Wikidata's.

**They ship.** Tiago decided on 23 December 2026 (#1586) that the † landmarks
of this file built by then are released with the game, the mark kept as the
record: 111, 130, 133, 143, 154, 157, 162, 166, 171, 177, 179, 186, 196, 205,
207, 212, 213, 225, 228, 235, 239, 255, 264, 293 and 319. None of them is in
`Tools/assets/release_hold.py`. A † landmark built later is decided when it
is built.

| # | Structure | Why |
|---|---|---|
| 111 | CN Tower | architect John Andrews died 2022 |
| 112 | Space Needle | firm (John Graham & Company), 1962; its owner protects its name and image as trademarks (check) |
| 118 | Empire State Building | its owner protects its name and image as trademarks (check); the design itself is old enough |
| 121 | Gateway Arch | Eero Saarinen died 1961 |
| 123 | Willis Tower | Bruce Graham died 2010, Fazlur Khan 1982 |
| 126 | Olympic Stadium, Montreal | Roger Taillibert died 2019 |
| 127 | Torre Latinoamericana | Augusto H. Álvarez died 1995 |
| 130 | Bridge of the Americas | firm (Sverdrup & Parcel), 1962 |
| 131 | El Capitolio | Eugenio Rayneri Piedra died 1960 |
| 133 | Cristo Redentor | Paul Landowski died 1961; the Archdiocese of Rio de Janeiro licenses its image (check) |
| 136 | Ponte Octávio Frias de Oliveira | not recorded, 2008 |
| 137, 138 | Catedral de Brasília, Congresso Nacional | Oscar Niemeyer died 2012 (recorded for 137; 138's Wikidata item is the institution, not the building) |
| 139 | Torre de TV de Brasília | Lúcio Costa died 1998 |
| 143 | Obelisco de Buenos Aires | Alberto Prebisch died 1970 |
| 144 | Puente de la Mujer | Santiago Calatrava, alive |
| 146 | Palacio Salvo | Mario Palanti died 1978 |
| 147 | Torre Entel | not recorded, 1976 |
| 148 | Gran Torre Costanera | César Pelli died 2019 |
| 150 | Puente General Rafael Urdaneta | not recorded, 1962 |
| 153 | Tokyo Skytree | firm (Nikken Sekkei), 2012; name and image may be trademarks (check) |
| 154 | Tokyo Tower | Tachū Naitō died 1970 |
| 156 | Rainbow Bridge | firm, 1993 |
| 157 | Great Seto Bridge | not recorded, 1988 |
| 162 | Oriental Pearl Tower | firm (East China Architectural Design & Research Institute) |
| 163 | Canton Tower | firm (Information Based Architecture), 2010 |
| 164 | Shanghai Tower | firm (Gensler), 2014 |
| 166 | Tsing Ma Bridge | firm (Mott MacDonald), 1997 |
| 167 | Bank of China Tower | I. M. Pei died 2019 |
| 170 | Beijing National Stadium | Herzog & de Meuron; Ai Weiwei, alive |
| 171 | N Seoul Tower | not recorded, 1980 |
| 172 | Lotte World Tower | firm (Kohn Pedersen Fox), 2017 |
| 174 | Taipei 101 | C. Y. Lee, alive |
| 175 | Ryugyong Hotel | firm (Baikdoosan Architects & Engineers) |
| 176 | Genghis Khan Equestrian Statue | not recorded, 2008 |
| 177 | Petronas Towers | César Pelli died 2019 |
| 178 | Kuala Lumpur Tower | not recorded, 1996 |
| 179 | Penang Bridge | not recorded, 1985 |
| 180 | Marina Bay Sands | Moshe Safdie, alive |
| 184 | Rama VIII Bridge | not recorded, 2002 |
| 186 | Monas | not recorded, 1975 |
| 187 | Suramadu Bridge | not recorded, 2009 |
| 189 | Manila Cathedral | Fernando H. Ocampo died 1984 |
| 195 | Bandra–Worli Sea Link | not recorded, 2009 |
| 196 | Chenab Rail Bridge | not recorded, 2025 |
| 197 | Pamban Railway Bridge (new) | not recorded, recent |
| 198 | Lotus Temple | Fariborz Sahba, alive |
| 199 | Faisal Mosque | Vedat Dalokay died 1991 |
| 200 | Minar-e-Pakistan | Nasreddin Murat-Khan died 1970 |
| 201 | Lotus Tower | not recorded, 2018 |
| 202 | Jatiya Sangsad Bhaban | Louis Kahn died 1974 |
| 205 | Burj Khalifa | Adrian Smith and others, alive |
| 206 | Burj Al Arab | Tom Wright, alive; its outline may be a trademark (check) |
| 207 | Sheikh Zayed Grand Mosque | Yusef Abdelki, alive |
| 208 | Dubai Frame | firm (Hyder Consulting), 2018; who designed it is disputed (check) |
| 209 | Kingdom Centre | firms (Ellerbe Becket, Bechtel), 2000 |
| 210 | Abraj Al Bait | Dar Al-Handasah; Mahmoud Bodo Rasch, alive |
| 212 | Milad Tower | Mohammad Reza Hafezi died 2019 |
| 213 | Azadi Tower | Hossein Amanat, alive |
| 215 | Kuwait Towers | Malene Bjørn died 2016, Sune Lindström 1989 |
| 217 | Al-Shaheed Monument | Ismail Fatah Al Turk died 2004 |
| 218 | Museum of Islamic Art | I. M. Pei died 2019 |
| 219 | Bahrain World Trade Center | firm (Atkins), 2008 |
| 220 | Sultan Qaboos Grand Mosque | not recorded, recent |
| 222 | Chords Bridge | Santiago Calatrava, alive |
| 225 | Cairo Tower | Naoum Shebib died 1985 |
| 228 | Hassan II Mosque | Michel Pinseau died 1999 |
| 230 | Maqam Echahid | Bachir Yellès died 2022 |
| 231 | Djamaa el Djazaïr | firm, 2019 |
| 235 | Hillbrow Tower | not recorded, 1971 |
| 236 | Sentech Tower | not recorded, 1962 |
| 237 | Moses Mabhida Stadium | firm (gmp), 2009 |
| 238 | Nelson Mandela Bridge | not recorded, 2003 |
| 239 | Ponte Maputo–Katembe | not recorded, 2018 |
| 244 | Memorial António Agostinho Neto | not recorded, recent |
| 246 | Kenyatta International Convention Centre | Karl Henrik Nøstvik died 1992 |
| 249 | Basilica of Our Lady of Peace | Pierre Fakhoury, alive |
| 250 | Third Mainland Bridge | not recorded, 1990 |
| 251 | African Renaissance Monument | Pierre Goudiaby Atepa, alive |
| 253 | Independence Arch, Accra | not recorded |
| 255 | Sydney Opera House | Jørn Utzon died 2008, Peter Hall 1995 |
| 256 | Sydney Tower | Donald Crone died 1994 |
| 257 | Telstra Tower | not recorded, 1980 |
| 259 | West Gate Bridge | not recorded, 1978 |
| 262 | Parliament House, Canberra | Romaldo Giurgola died 2016 |
| 264 | Sky Tower | not recorded, 1997 |
| 266 | Cardboard Cathedral | Shigeru Ban, alive |
| 268 | National Parliament House, Port Moresby | not recorded |
| 269 | Jean-Marie Tjibaou Cultural Centre | Renzo Piano, alive |
| 272 | Faro a Colón | not recorded, 1992 |
| 276 | Queen Juliana Bridge | not recorded, 1974 |
| 281 | Ho Chi Minh Mausoleum | not recorded, 1975 |
| 286 | Patuxai | not recorded, 1968 |
| 288 | Ampera Bridge | not recorded, 1965 |
| 289 | Istiqlal Mosque | Friedrich Silaban died 1984 |
| 292 | Omar Ali Saifuddien Mosque | not recorded, 1958 |
| 293 | Cristo Rei of Dili | not recorded, 1996 |
| 304 | Bibliotheca Alexandrina | firm (Snøhetta), 2002 |
| 311 | Tashkent Tower | not recorded, 1985 |
| 312 | Bayterek | Norman Foster, alive; Akmyrza Rustembekov died 2020 |
| 313 | Khan Shatyr Entertainment Center | firm (Foster and Partners), 2010 |
| 316 | Turkmenistan Tower | firm (Polimeks), 2011 |
| 317 | Arch of Neutrality | firm (Polimeks), 1998 |
| 319 | Tbilisi TV Broadcasting Tower | not recorded, 1972 |
| 320 | Bridge of Peace | Michele De Lucchi, alive |
| 321 | Holy Trinity Cathedral, Tbilisi | not recorded, 2004 |
| 323 | Flame Towers | firm (HOK), 2013 |
| 324 | Heydar Aliyev Center | Zaha Hadid died 2016 |
| 326 | Baku TV Tower | not recorded, 1996 |
| 328 | Yerevan Cascade | Jim Torosian died 2014; Aslan Mkhitaryan, alive |
| 329 | Mother Armenia | Rafael Israelyan died 1973 |
| 334 | Dulce Nombre de Maria Cathedral Basilica | not recorded, 1959 |
| 336 | Immaculate Conception Cathedral, Apia | not recorded, 2014 |

## Not proposed, and why

| Structure | Place | Why not |
|---|---|---|
| Great Wall of China | CN | thousands of kilometres of wall, not one structure; a stretch could be a prop |
| Forbidden City | Beijing, CN | a walled district, too large for one asset; its gate, Tiananmen (169), is proposed |
| Machu Picchu | PE | a whole town on a mountain ridge: the ground is the landmark |
| Al-Khazneh, Petra | JO | cut into a cliff face, not a free-standing structure |
| Rock-hewn churches of Lalibela | ET | cut down into the rock, below the ground's level |
| Mount Rushmore | US | carved into a mountain, not a structure |
| Hollywood Sign | US | letters on a hillside; its owners license its name and image |
| Palm Jumeirah | Dubai, AE | land, not a structure |
| Three Gorges Dam | CN | a working dam and ship lift, waiting on #400 like the other dams |
| Panama Canal locks | PA | working locks, part of the canal's water network, not a landmark asset |
| Hong Kong–Zhuhai–Macau Bridge | CN | tens of kilometres with tunnels and artificial islands: too large for one asset |
| Danyang–Kunshan Grand Bridge, Lake Pontchartrain Causeway | CN, US | very long plain viaducts: better built as track or road than as a landmark |
| Statue of Unity | IN | recent, its sculptor alive (rights); could be added with a † |
| Golden Bridge (Cầu Vàng) | VN | a recent footbridge whose giant hands are an artwork (rights) |
| Jeddah Tower | SA | not finished |
| Moai of Rapa Nui | CL | small and many: better as props in a region kit (#771) |
| Merdeka 118 | Kuala Lumpur, MY | recent and protected; the Petronas Towers (177) stand for the city |
