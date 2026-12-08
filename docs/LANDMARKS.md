# Landmarks to generate

The 109 real European structures built as unique landmark assets, the way
`core.landmarks-portugal` builds the Monsanto and Monte da Virgem towers (see [ASSETS.md](ASSETS.md), "Landmarks, real-world location
and broadcasting"). Each one is:

- **unique** (`[landmark] unique = true`) and carries its real name;
- **at its real place** (`[location]`, taken from OpenStreetMap when it is
  built), so a map made from that place puts it there by itself;
- **true to scale**, stylised like the rest of the base game, drawn by a
  script from published measurements and never from copied drawings;
- in a **pack per country**, `core.landmarks-<country>`, like
  `core.landmarks-portugal`.

**Status (8 December 2026): all 109 are built**, in the packs named in
each row. The list had 110 entries; no. 95, the Barragem do Alqueva, was
dropped (see "Infrastructure and statues"). Sizes in the tables are rough
guides; each generator's docstring gives the sourced figures, the
OpenStreetMap objects and what is an estimate, as
`Tools/assets/landmarks_portugal.py` does. Landmarks for the other
continents are a separate issue.

## Generators

Most structures share a shape with others, so a handful of generators with
per-structure measurements covers the list, as `transmitter_tower` covers
both Portuguese towers:

| Generator | What it draws | Count |
| --- | --- | --- |
| `transmitter_tower` (exists) | Concrete TV towers: shaft, head with platforms or a restaurant drum, steel mast | 25 |
| `lattice_tower` | Steel lattice towers and masts, from a frame of legs, rings and bracing | 5 |
| `bridge` | Suspension, cable-stayed, arch, cantilever and stone-arch bridges and aqueducts, in spans. A first suspension bridge exists (`ponte_25_de_abril`: towers, main cables on a parabola, hangers, a Warren stiffening truss, road and rail decks, cable bents, anchorages, the rail tunnel portal, and its curving dual-deck north viaduct as a connected landmark; both declare their motorway and railway as `[deck-*]`, so placing them puts the A2 and the Linha do Sul into the networks, #591, and their towers, piers and deck underside as `[clearance]`, #571), and a bascule (`tower_bridge` in `Tools/assets/landmarks_uk.py`: Gothic towers on piers, high-level walkways, chain-hung side spans and two moving leaves), and a two-deck arch (`ponte_luis_i` in `Tools/assets/landmarks_portugal.py`: the metro on the upper deck, a road below), to be generalised into per-structure measurements | 23 |
| `church` | Naves, transepts, apses, towers, spires and domes from a plan | 16 |
| `historic` | Castles, palaces, gates, arches, amphitheatres and temples | 17 |
| `modern` | Skyscrapers, stadiums and unusual modern buildings, each mostly its own shape | 19 |
| `infrastructure` | Dams, lighthouses, storm barriers, statues | 6 |

The counts add up to 111 because two structures need two generators. The **G** column of each table names the generator.

## Priority

1. **Portugal and Spain first**, for the Lisbon sandbox and Iberian maps
   (marked ★).
2. **Then one or two per country**, so every country has something on a
   real map.
3. **Then the rest**, generator by generator, so each new generator is
   used several times as soon as it exists.

## Rights

Most structures here are old or plain engineering, so a stylised model is
safe. Some recent buildings are still under their architect's copyright in
countries with no or limited freedom of panorama (France, Belgium, Italy
and others). Their models stay stylised, and they are checked before
release: Atomium, Grande Arche, the Louvre Pyramid, the Guggenheim Bilbao,
the Elbphilharmonie, the Oslo Opera House and the night lighting of the
Eiffel Tower (only the lighting is protected, and a model has none). These
are marked †. Tiago decided on 8 December 2026 that the designs that may
still be protected (the Eiffel Tower, without lighting, the Grande Arche,
the Shard, the Elbphilharmonie, the Atomium, the Turning Torso, the Oslo
Opera House, the Gare do Oriente and the Pavilhão de Portugal) stay in the
repository but are held out of release builds until their rights are
checked (a separate issue).

## Towers and masts

| # | Structure | Place | Country | Size | G |
|---|---|---|---|---|---|
| 1 | Torre de Telecomunicações de Monsanto (done) ★ | Lisbon | PT | 120 m | transmitter_tower |
| 2 | Torre de Telecomunicações do Monte da Virgem (done) ★ | Vila Nova de Gaia | PT | 177 m | transmitter_tower |
| 3 | Torre de Collserola ★ (done, `core.landmarks-spain`) | Barcelona | ES | 288 m | transmitter_tower |
| 4 | Torrespaña, "El Pirulí" ★ (done, `core.landmarks-spain`) | Madrid | ES | 231 m | transmitter_tower |
| 5 | Berliner Fernsehturm (done, `core.landmarks-germany`) | Berlin | DE | 368 m | transmitter_tower |
| 6 | Olympiaturm (done, `core.landmarks-germany`) | Munich | DE | 291 m | transmitter_tower |
| 7 | Rheinturm (done, `core.landmarks-germany`) | Düsseldorf | DE | 240 m | transmitter_tower |
| 8 | Heinrich-Hertz-Turm (done, `core.landmarks-germany`) | Hamburg | DE | 280 m | transmitter_tower |
| 9 | Fernsehturm Stuttgart (done, `core.landmarks-germany`) | Stuttgart | DE | 217 m | transmitter_tower |
| 10 | Europaturm (done, `core.landmarks-germany`) | Frankfurt | DE | 337 m | transmitter_tower |
| 11 | Žižkov Television Tower (done, `core.landmarks-central-europe`) | Prague | CZ | 216 m | transmitter_tower |
| 12 | Avala Tower (done, `core.landmarks-central-europe`) | Belgrade | RS | 205 m | transmitter_tower |
| 13 | Tallinn TV Tower (done, `core.landmarks-east-europe`) | Tallinn | EE | 314 m | transmitter_tower |
| 14 | Vilnius TV Tower (done, `core.landmarks-east-europe`) | Vilnius | LT | 326 m | transmitter_tower |
| 15 | Riga Radio and TV Tower (done, `core.landmarks-east-europe`) | Riga | LV | 368 m | transmitter_tower |
| 16 | Ostankino Tower (done, `core.landmarks-east-europe`) | Moscow | RU | 540 m | transmitter_tower |
| 17 | Kyiv TV Tower (steel) (done, `core.landmarks-east-europe`: OSM way 983918616 and its building parts) | Kyiv | UA | 385 m | lattice_tower |
| 18 | Donauturm (done, `core.landmarks-central-europe`) | Vienna | AT | 252 m | transmitter_tower |
| 19 | Euromast (done, `core.landmarks-north-europe`) | Rotterdam | NL | 185 m | transmitter_tower |
| 20 | Gerbrandytoren (concrete base, guyed mast) (done, `core.landmarks-north-europe`, with its guys and three anchor blocks) | IJsselstein | NL | 366.8 m | transmitter_tower |
| 21 | BT Tower (done, `core.landmarks-uk`) | London | UK | 177 m (189 m to the antenna top) | transmitter_tower |
| 22 | Emley Moor transmitter (done, `core.landmarks-uk`) | Kirklees | UK | 330 m | transmitter_tower |
| 23 | Kaknästornet (done, `core.landmarks-north-europe`; closed to visitors since 2018) | Stockholm | SE | 155 m, 170 m with the antenna | transmitter_tower |
| 24 | Näsinneula (done, `core.landmarks-north-europe`) | Tampere | FI | 168 m | transmitter_tower |
| 25 | Kamzík TV Tower (done, `core.landmarks-central-europe`) | Bratislava | SK | about 195 m | transmitter_tower |
| 26 | Vitosha Mountain TV Tower, on Kopitoto (concrete; done, `core.landmarks-central-europe`: OSM way 230625827, height 186) | Vitosha, above Sofia | BG | 186 m | transmitter_tower |
| 27 | Eiffel Tower † (done, `core.landmarks-france`) | Paris | FR | 330 m | lattice_tower |
| 28 | Blackpool Tower (done, `core.landmarks-uk`) | Blackpool | UK | 158 m | lattice_tower |
| 29 | Shukhov Radio Tower (hyperboloid) (done, `core.landmarks-east-europe`) | Moscow | RU | about 150 m | lattice_tower |
| 30 | Gliwice Radio Tower (wooden) (done, `core.landmarks-central-europe`) | Gliwice | PL | 111 m | lattice_tower |

## Bridges and aqueducts

| # | Structure | Place | Country | Size | G |
|---|---|---|---|---|---|
| 31 | Ponte 25 de Abril (suspension) (done) ★ | Lisbon | PT | 2 277 m, towers 190 m | bridge |
| 32 | Ponte Vasco da Gama ★ (done, `core.landmarks-portugal`, eight pieces: Norte, Expo, Principal, Central 1–3, Sul 1–2; each on the sea datum with its own place and heading, the motorway decks joined end to end) | Lisbon | PT | 12.3 km, with its viaducts 17 km | bridge |
| 33 | Ponte Luís I (two-deck iron arch) ★ (done, `core.landmarks-portugal`) | Porto | PT | 385 m, arch 172 m | bridge |
| 34 | Ponte da Arrábida (concrete arch) ★ (done, `core.landmarks-portugal`) | Porto | PT | 614 m, arch 270 m | bridge |
| 101 | Ponte Infante D. Henrique (flat concrete arch) ★ (done, `core.landmarks-portugal`) | Porto | PT | 371 m, arch 280 m | bridge |
| 102 | Ponte de São João (railway, concrete box girder) ★ (done, `core.landmarks-portugal`) | Porto | PT | 1 028 m, main span 250 m | bridge |
| 103 | Aqueduto das Águas Livres (stone arches over the Alcântara valley) ★ (done, `core.landmarks-portugal`) | Lisbon | PT | 941 m over the valley, tallest arch 65 m | bridge |
| 35 | Puente del Alamillo (cable-stayed) ★ (done, `core.landmarks-spain`) | Seville | ES | pylon 142 m | bridge |
| 36 | Aqueduct of Segovia ★ (done, `core.landmarks-spain`) | Segovia | ES | 28 m high | bridge |
| 37 | Tower Bridge (bascule, #40) (done, `core.landmarks-uk`) | London | UK | 244 m, towers 65 m | bridge |
| 38 | Forth Bridge (cantilever) (done, `core.landmarks-uk`) | Queensferry | UK | 2 528 m | bridge |
| 39 | Humber Bridge (done, `core.landmarks-uk`) | Hull | UK | 2 220 m | bridge |
| 40 | Øresund Bridge (done, `core.landmarks-north-europe`) | Copenhagen–Malmö | DK/SE | 7.8 km, pylons 204 m | bridge |
| 41 | Great Belt East Bridge (done, `core.landmarks-north-europe`) | Storebælt | DK | 6.8 km, pylons 254 m | bridge |
| 42 | Millau Viaduct (done, `core.landmarks-france`) | Millau | FR | 2 460 m, mast tops 343 m | bridge |
| 43 | Pont du Gard (done, `core.landmarks-france`) | Vers-Pont-du-Gard | FR | 49 m high | bridge |
| 44 | Erasmusbrug (done, `core.landmarks-north-europe`) | Rotterdam | NL | 802 m, pylon 139 m | bridge |
| 45 | Charles Bridge (done, `core.landmarks-central-europe`) | Prague | CZ | 516 m | bridge |
| 46 | Ponte Vecchio (done, `core.landmarks-mediterranean`) | Florence | IT | 95 m | bridge |
| 47 | Széchenyi Chain Bridge (done, `core.landmarks-central-europe`) | Budapest | HU | 375 m | bridge |
| 48 | Most SNP, with its "UFO" restaurant (done, `core.landmarks-central-europe`) | Bratislava | SK | 431 m, pylon 85 m | bridge |
| 49 | Rion–Antirion Bridge (done, `core.landmarks-mediterranean`) | Patras | GR | 2 880 m | bridge |
| 50 | Kapellbrücke and Wasserturm (done, `core.landmarks-central-europe`, with its footpath deck) | Lucerne | CH | 204 m | bridge |

## Churches and cathedrals

| # | Structure | Place | Country | Size | G |
|---|---|---|---|---|---|
| 51 | Mosteiro dos Jerónimos ★ (done, `core.landmarks-portugal`) | Lisbon | PT | 300 m front | church |
| 52 | Torre dos Clérigos ★ (done, `core.landmarks-portugal`) | Porto | PT | 76 m | church |
| 53 | Sagrada Família ★ (done, `core.landmarks-spain`) | Barcelona | ES | 172.5 m | church |
| 54 | Seville Cathedral and the Giralda ★ (done, `core.landmarks-spain`) | Seville | ES | Giralda 104 m | church |
| 55 | Cologne Cathedral (done, `core.landmarks-germany`) | Cologne | DE | 157 m | church |
| 56 | Notre-Dame de Paris (done, `core.landmarks-france`) | Paris | FR | 96 m spire | church |
| 57 | Strasbourg Cathedral (done, `core.landmarks-france`) | Strasbourg | FR | 142 m | church |
| 58 | Mont-Saint-Michel abbey and village (done, `core.landmarks-france`) | Normandy | FR | 92 m above the sands | church, historic |
| 59 | St Peter's Basilica (done, `core.landmarks-mediterranean`) | Vatican City | VA | 136.6 m dome | church |
| 60 | Milan Cathedral (done, `core.landmarks-mediterranean`) | Milan | IT | 108.5 m | church |
| 61 | Florence Cathedral (done, `core.landmarks-mediterranean`) | Florence | IT | 114.5 m dome | church |
| 62 | St. Stephen's Cathedral (done, `core.landmarks-central-europe`) | Vienna | AT | 136 m | church |
| 63 | St Paul's Cathedral (done, `core.landmarks-uk`) | London | UK | 111 m | church |
| 64 | Hagia Sophia (done, `core.landmarks-mediterranean`) | Istanbul | TR | 55 m dome | church |
| 65 | Hallgrímskirkja (done, `core.landmarks-north-europe`) | Reykjavík | IS | 74.5 m | church |

## Castles, palaces and monuments

| # | Structure | Place | Country | Size | G |
|---|---|---|---|---|---|
| 66 | Torre de Belém ★ (done, `core.landmarks-portugal`) | Lisbon | PT | 30 m | historic |
| 67 | Castelo de São Jorge ★ (done, `core.landmarks-portugal`) | Lisbon | PT | | historic |
| 68 | Palácio da Pena ★ (done, `core.landmarks-portugal`) | Sintra | PT | | historic |
| 104 | Arco da Rua Augusta and the Praça do Comércio ★ (done, `core.landmarks-portugal`) | Lisbon | PT | arch 30 m; square about 175 × 175 m with its arcades | historic |
| 105 | Praça de Touros do Campo Pequeno (neo-Mudéjar bullring) ★ (done, `core.landmarks-portugal`) | Lisbon | PT | | historic |
| 69 | Alhambra ★ (done, `core.landmarks-spain`) | Granada | ES | | historic |
| 70 | Colosseum (done, `core.landmarks-mediterranean`) | Rome | IT | 48 m | historic |
| 71 | Leaning Tower of Pisa (done, `core.landmarks-mediterranean`) | Pisa | IT | 56 m, 4° lean | historic |
| 72 | Parthenon and the Acropolis (done, `core.landmarks-mediterranean`) | Athens | GR | | historic |
| 73 | Palace of Westminster and the Elizabeth Tower (Big Ben) (done, `core.landmarks-uk`) | London | UK | 96 m tower | historic |
| 74 | Stonehenge (done, `core.landmarks-uk`) | Wiltshire | UK | 4 m stones | historic |
| 75 | Brandenburg Gate (done, `core.landmarks-germany`) | Berlin | DE | 26 m | historic |
| 76 | Neuschwanstein Castle (done, `core.landmarks-germany`) | Schwangau | DE | | historic |
| 77 | Arc de Triomphe (done, `core.landmarks-france`) | Paris | FR | 50 m | historic |
| 78 | Prague Castle and St Vitus Cathedral (done, `core.landmarks-central-europe`) | Prague | CZ | 99 m tower | historic, church |
| 79 | Hungarian Parliament Building (done, `core.landmarks-central-europe`) | Budapest | HU | 96 m | historic |

## Modern buildings and stadiums

| # | Structure | Place | Country | Size | G |
|---|---|---|---|---|---|
| 80 | Torre Vasco da Gama ★ (done, `core.landmarks-portugal`) | Lisbon | PT | 145 m | modern |
| 81 | Estádio da Luz ★ (done, `core.landmarks-portugal`) | Lisbon | PT | 65 000 seats | modern |
| 106 | Gare do Oriente (station and its platform canopy) ★ (done, `core.landmarks-portugal`) | Lisbon | PT | | modern |
| 107 | Oceanário de Lisboa ★ (done, `core.landmarks-portugal`: the main building over the water, the inclined covered walkway and the buildings on the quay, from their OSM outlines; every height an estimate until Tiago's photos and plans) | Lisbon | PT | 77 × 244 m | modern |
| 108 | Pavilhão de Portugal (the hanging concrete canopy) ★ (done, `core.landmarks-portugal`) | Lisbon | PT | canopy about 65 × 58 m | modern |
| 109 | MEO Arena ★ (done, `core.landmarks-portugal`) | Lisbon | PT | | modern |
| 110 | Arquivo Nacional da Torre do Tombo ★ (done, `core.landmarks-portugal`) | Lisbon | PT | | modern |
| 82 | Torre Glòries ★ (done, `core.landmarks-spain`) | Barcelona | ES | 144 m | modern |
| 83 | Guggenheim Museum Bilbao ★ † (done, `core.landmarks-spain`) | Bilbao | ES | | modern |
| 84 | The Shard (done, `core.landmarks-uk`) | London | UK | 310 m | modern |
| 85 | 30 St Mary Axe, "the Gherkin" (done, `core.landmarks-uk`) | London | UK | 180 m | modern |
| 86 | Commerzbank Tower (done, `core.landmarks-germany`) | Frankfurt | DE | 259 m | modern |
| 87 | Elbphilharmonie † (done, `core.landmarks-germany`) | Hamburg | DE | 110 m | modern |
| 88 | Turning Torso (done, `core.landmarks-north-europe`) | Malmö | SE | 190 m | modern |
| 89 | Palace of Culture and Science (done, `core.landmarks-central-europe`) | Warsaw | PL | 237 m | modern |
| 90 | Lakhta Center (done, `core.landmarks-east-europe`: OSM relation 18102137 and its building parts) | Saint Petersburg | RU | 462 m | modern |
| 91 | Atomium † (done, `core.landmarks-north-europe`) | Brussels | BE | 102 m | modern |
| 92 | Grande Arche de la Défense † (done, `core.landmarks-france`) | Paris | FR | 110 m | modern |
| 93 | Oslo Opera House † (done, `core.landmarks-north-europe`) | Oslo | NO | | modern |

## Infrastructure and statues

| # | Structure | Place | Country | Size | G |
|---|---|---|---|---|---|
| 94 | Cristo Rei ★ (done, `core.landmarks-portugal`) | Almada | PT | 110 m with its pedestal | infrastructure |
| 96 | Torre de Hércules (Roman lighthouse) ★ (done, `core.landmarks-spain`) | A Coruña | ES | 55 m | infrastructure |
| 97 | Grande Dixence Dam (done, `core.landmarks-central-europe`, on the sea datum) | Valais | CH | 285 m | infrastructure |
| 98 | Phare de Cordouan (done, `core.landmarks-france`) | Gironde estuary | FR | 68 m | infrastructure |
| 99 | Thames Barrier (done, `core.landmarks-uk`) | London | UK | 520 m | infrastructure |
| 100 | Maeslantkering (done, `core.landmarks-north-europe`) | Hook of Holland | NL | two 210 m gates | infrastructure |

No. 95, the Barragem do Alqueva, is no longer a landmark (Tiago, 8 December
2026): real maps already import it as a working dam with its reservoir
(#400), so a landmark model would stand on top of the game's own dam.

## Rechecks and estimates (8 December 2026)

Rechecked against the OpenStreetMap geometry:

- **Cristo Rei:** heading 359.3, not 0: the square base's sides bear 359.3
  and 89.3 degrees, and the Cruz Alta and the viewpoint on the esplanade
  stand due north of the lift, on the same axis, towards Lisbon.
- **Palácio da Pena:** heading 105.0 confirmed: the outline's smallest
  rectangle (116.5 by 59.4 m) has its long sides on 15.2 and 195.2 degrees.
- **Ponte Luís I:** OSM gives no level for either deck, so the upper deck
  at 60 m and the lower at 10 m above the sea stay estimates. Elevation
  models at the decks' ends fit the upper deck; they read the quays at the
  lower deck's ends at 1 to 10 m, so the lower deck may be a few metres
  high. The metro's limit is 25 km/h, as signed (OSM), not the 20 km/h
  estimated before.
- **Puente del Alamillo:** the pylon was 6 m into the river: OSM's road
  decks run 253.8 m and the river lies between 69 m west and 86 m east of
  the middle, so the pylon now stands on the west bank at the deck's west
  end, its 200 m main span reaching a pier just past the east bank. The
  deck's level (12 m) and the pylon's foot (9 m, from the EU-DEM) stay
  estimates. Its limit is 60 km/h (OSM), not 50.

Still estimates, marked in the generators: the transmitters' broadcast
ranges (game values), opening hours and tickets not read from the
operators, and every height of the Oceanário.

## The networks on the decks (8 December 2026)

Every landmark that carries traffic was checked against the OSM ways on it
(lanes, speed, railway kind, tracks, gauge, electrification and power):

- **Ponte 25 de Abril and its north viaduct:** the A2, three lanes each way,
  70 km/h; the Linha do Sul, two tracks, Iberian gauge (1668 mm), 25 kV
  50 Hz, 60 km/h. Matches.
- **Ponte Luís I:** Metro do Porto, two tracks, standard gauge, 750 V DC,
  now 25 km/h; the lower road one lane each way, 50 km/h. Matches.
- **Ponte da Arrábida** and **Ponte Infante D. Henrique:** their roads
  match; a footway each side added (`[deck-path-west]`, `[deck-path-east]`).
- **Ponte de São João:** the Linha do Norte, two tracks, 1668 mm, 25 kV
  50 Hz, 120 km/h. Matches.
- **Ponte Vasco da Gama:** three lanes each way, 120 km/h, except the North
  viaduct, now 90 km/h as OSM has it.
- **Øresund Bridge (five pieces):** the railway is now declared standard
  gauge (1435 mm) and 200 km/h; 25 kV 50 Hz is right for the whole bridge
  (OSM): the change to Sweden's 15 kV 16.7 Hz is a neutral section on land
  at Lernacken, about 600 m east of the Swedish abutment. The E20, two
  lanes each way, 110 km/h, matches.
- **Great Belt East Bridge:** the E20 only, two lanes each way, 110 km/h;
  the railway crosses in the tunnel. Matches.
- **Forth Bridge:** two tracks, standard gauge, not electrified, 80 km/h.
  Matches.
- **Humber Bridge:** the A15, two lanes each way, 80 km/h; its preset is now
  `core.expressway` (a trunk road), not `core.avenue`.
- **Millau Viaduct:** the A75, two lanes each way, 110 km/h. Matches.
- **Rion–Antirion Bridge (three pieces):** two lanes each way, now 80 km/h
  (OSM), not the 90 km/h estimated.
- **Tower Bridge** (one lane each way, 32 km/h), **Ponte Vecchio** and
  **Charles Bridge** (footpaths), **Széchenyi Chain Bridge** (one lane each
  way, 30 km/h) and **Most SNP** (two lanes each way, 50 km/h): match.
- **Erasmusbrug:** its road (two lanes each way, 50 km/h) and footways
  match, but its two tram tracks (OSM way 45662401: standard gauge, 600 V
  DC, 60 km/h) are not declared: they run between the carriageways, on the
  road deck's own line, and no road preset has two lanes each way with
  tram track (an open question).
- **Kapellbrücke:** a footpath deck along its bent line (new).

No landmark carries a mixed-gauge railway, so none needs the dual-gauge
preset or a second rail deck.
