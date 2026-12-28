"""When each of the base game's generic assets existed: the `available` and
`discontinued` keys of asset.toml (docs/ASSETS.md), shared by every
core.europe-* generator so regenerating keeps them.

Nothing here copies a real make or model, so the dates are those of the
kind of thing each model is: the year the first of its type appeared in
Europe (a low-floor tram, a battery midibus, a Haussmann block), and, for a
type that is no longer made or built, the year that stopped. A year is
enough; these are generic. Left out: things that are not made (trees,
people, ponds) and the timeless (a bench, a fountain).

The game starts on 1 January 2026 by default (GameCalendar.DefaultStartMs).
Only styles that are truly gone are discontinued, and only where a current
one fills the same place, so a new game still grows every zone, fills every
place in a row (corners, ends, middles) and can buy a vehicle in every role.
Landmarks and heritage services are never discontinued: a city places them
as it finds them. The metre-gauge hill tram has no end date, as it is the
only vehicle for metre-gauge lines.
"""

# id: (available, discontinued or None). Left-hand traffic versions ("-lh") share their base's dates.
DATES = {
    # --- core.europe-starter -----------------------------------------------
    "advertising-column": ("1855", None),       # Litfass, Berlin
    "bollard": ("1850", None),
    "bus-depot": ("1960", None),
    "bus-garage": ("1920", None),                # a town's first bus lines (#884)
    "bus-shelter": ("1960", None),
    "bus-stop-pole": ("1930", None),
    "canal-house": ("1600", "1800"),            # Amsterdam's canal houses, 17th-18th c.
    "compact-substation": ("1960", None),
    "cycle-stands": ("1970", None),
    "distribution-pole": ("1900", None),
    "high-street-shops": ("1880", None),
    "light-industrial-unit": ("1970", None),
    "litter-bin": ("1950", None),
    "mediterranean-apartments": ("1950", None),
    "multi-storey-car-park": ("1955", None),
    "neighbourhood-supermarket": ("1960", None),
    "nordic-apartments": ("2000", None),
    "nordic-wooden-house": ("1800", None),
    "office-block": ("1955", None),
    "perimeter-block": ("1860", "1914"),        # Gruenderzeit blocks, until the First World War
    "pillar-box": ("1879", None),               # the round British pillar box
    "pumping-station": ("1870", None),
    "pylon-132kv": ("1928", None),              # the British 132 kV grid
    "pylon-400kv": ("1952", None),              # the first 380 kV line, Sweden
    "recycling-bins": ("1977", None),           # bottle banks
    "slab-block": ("1955", "1990"),             # prefabricated slabs, 1950s to 1980s
    "steep-roof-house": ("1900", None),
    "street-lamp-column": ("2010", None),       # LED heads
    "street-lamp-heritage": ("1850", None),
    "substation": ("1930", None),
    "surface-car-park": ("1950", None),
    "terraced-houses": ("1850", "1939"),        # Victorian and Edwardian terraces
    "tram-depot": ("1900", None),
    "tram-depot-small": ("1900", None),          # four trams (#884)
    "underground-car-park": ("1960", None),
    "water-tower": ("1920", None),              # concrete water towers
    "whitewashed-townhouse": ("1800", None),

    # --- core.europe-blocks ------------------------------------------------
    "corner-shops-left": ("1880", None),         # commercial corner, shops on both street fronts
    "corner-shops-right": ("1880", None),
    "shopfront-end-left": ("1880", None),        # commercial row end, shopfront with a windowed gable
    "shopfront-end-right": ("1880", None),
    "shop-terrace-end-left": ("1880", None),    # town-centre row end: shop below, flats above
    "shop-terrace-end-right": ("1880", None),
    "corner-block-left": ("1860", None),        # Cerda's chamfered corners, Barcelona
    "corner-block-right": ("1860", None),
    "corner-pub-left": ("1830", "1939"),
    "corner-pub-right": ("1830", "1939"),
    "corner-shop-left": ("1850", None),
    "corner-shop-right": ("1850", None),
    "midrise-shops-12": ("1880", None),
    "midrise-shops-18": ("1950", None),         # post-war yellow brick
    "semi-detached-1930s": ("1919", "1939"),    # the inter-war suburb
    "semi-detached-mediterranean": ("1950", None),
    "terrace-brick-end-left": ("1850", None),   # the ends and middles of rows stay current
    "terrace-brick-end-right": ("1850", None),
    "terrace-brick-middle": ("1850", None),
    "terrace-flemish-end-left": ("1550", "1750"),  # stepped gables, Bruges to Amsterdam
    "terrace-flemish-end-right": ("1550", "1750"),
    "terrace-flemish-middle": ("1550", "1750"),
    "terrace-lisbon": ("1850", None),           # azulejo fronts

    # --- core.europe-city and core.europe-construction ----------------------
    "tower-crane": ("1950", None),               # top-slewing tower cranes on post-war sites
    "alpine-chalet": ("1800", None),
    "business-park-offices": ("1985", None),
    "corner-cafe": ("1900", None),
    "courtyard-block": ("1860", None),
    "department-store": ("1890", None),
    "farmhouse": ("1700", None),
    "fire-station": ("1950", None),
    "georgian-townhouse": ("1714", "1837"),     # Georgian, George I to William IV
    "glasshouse": ("1960", None),               # Venlo glasshouses
    "grain-silos": ("1900", None),
    "haussmann-block": ("1853", "1914"),        # Haussmann's Paris to the Belle Epoque
    "health-centre": ("1970", None),
    "hospital": ("1960", None),
    "hotel": ("1960", None),
    "kindergarten": ("1960", None),
    "kiosk": ("1860", None),
    "logistics-warehouse": ("1980", None),
    "market-hall": ("1850", "1914"),            # iron and glass market halls
    "office-tower": ("1970", None),
    "office-villa": ("1960", None),
    "parish-church": ("1100", None),
    "petrol-station": ("1950", None),
    "picnic-table": ("1950", None),
    "planter": ("1970", None),
    "playground": ("1900", None),
    "point-tower": ("1950", None),
    "police-station": ("1950", None),
    "polykatoikia": ("1950", None),
    "primary-school": ("1950", None),
    "public-library": ("1990", None),
    "rowhouses-brick": ("1950", None),
    "sawtooth-factory": ("1880", "1960"),       # north-light sheds, before steel portal frames
    "semi-detached-houses": ("1920", None),
    "sports-hall": ("1965", None),
    "statue": ("1800", None),
    "timber-apartments": ("2009", None),        # cross-laminated timber flats
    "timber-barn": ("1800", None),
    "town-hall": ("1900", None),
    "traffic-signal": ("1950", None),           # three aspects and a push button
    "workshop": ("1900", None),
    "brick-pallets": ("1950", None),
    "demolition-excavator": ("1985", None),
    "excavator": ("1960", None),                # hydraulic tracked excavators
    "mixer-lorry": ("1970", None),
    "mobile-crane": ("1976", None),             # all-terrain cranes
    "rebar-stack": ("1950", None),
    "site-cabin": ("1960", None),
    "site-toilet": ("1970", None),
    "skip": ("1960", None),

    # --- core.europe-landmarks (never discontinued) --------------------------
    "baroque-palace": ("1680", None),
    "clock-tower": ("1850", None),
    "football-stadium": ("1990", None),         # roofed all-seater stadiums
    "gothic-cathedral": ("1140", None),
    "headland-lighthouse": ("1850", None),
    "hilltop-castle": ("1000", None),
    "opera-house": ("1860", None),
    "romanesque-church": ("1000", None),
    "ruined-abbey": ("1540", None),             # the dissolution of the monasteries
    "tower-windmill": ("1750", None),
    "town-hall-belfry": ("1300", None),
    "town-walls-gate": ("1100", None),
    "triumphal-arch": ("1791", None),
    "war-memorial": ("1919", None),

    # --- core.europe-services ------------------------------------------------
    "crematorium": ("1876", None),               # Milan, the first modern crematorium in Europe
    "emergency-shelter": ("1938", None),         # public air-raid and civil defence shelters
    "warning-siren": ("1930", None),             # electric motor sirens
    "river-gauge": ("1900", None),
    "fire-watch-camera": ("2005", None),         # automatic wildfire cameras
    "seismic-station": ("1960", None),
    "tide-gauge": ("1850", None),
    "weather-radar": ("1960", None),
    "civil-protection-centre": ("1970", None),
    "campus-research-block": ("1990", None),
    "care-home": ("1970", None),
    "cemetery": ("1800", None),
    "courthouse": ("1800", None),
    "fire-station-large": ("1960", None),
    "fire-station-small": ("1950", None),
    "medical-clinic": ("1980", None),
    "modern-church": ("1950", None),
    "mosque": ("1960", None),
    "pharmacy": ("1960", None),
    "police-headquarters": ("1970", None),
    "police-heliport": ("1970", None),
    "police-post": ("1950", None),
    "post-office": ("1900", None),
    "prison": ("1850", None),
    "secondary-school": ("1960", None),
    "small-chapel": ("1500", None),
    "synagogue": ("1850", None),
    "university-faculty": ("1960", None),

    # --- core.europe-workplaces ------------------------------------------------
    "mine-headframe": ("1880", None),            # steel pithead frames
    "oil-pumpjack": ("1925", None),              # beam pumps on onshore fields
    "refinery": ("1950", None),
    "steel-mill": ("1970", None),                # electric arc furnace steelworks
    "chemical-plant": ("1950", None),
    "paper-mill": ("1900", None),
    "textile-mill": ("1960", None),              # modern single-storey mills
    "car-plant": ("1960", None),
    "sawmill": ("1950", None),
    "brickworks": ("1950", None),                # tunnel-kiln brickworks by a clay pit
    "livestock-sheds": ("1960", None),           # open-sided cattle sheds
    "cafe-row": ("1900", None),
    "concrete-plant": ("1950", None),
    "covered-market": ("1955", None),           # folded concrete shells
    "coworking-warehouse": ("2005", None),
    "dairy-farm": ("1970", None),               # free-stall barns
    "ev-charging-hub": ("2015", None),
    "factory-chimneys": ("1850", "1960"),
    "food-plant": ("1950", None),
    "garden-centre": ("1960", None),
    "harbour-warehouses": ("1850", "1930"),
    "hotel-midrise": ("1960", None),
    "hotel-small": ("1900", None),
    "office-headquarters": ("1995", None),
    "office-midrise": ("1960", None),
    "office-small": ("1900", None),
    "olive-mill": ("1800", None),
    "orchard-packhouse": ("1950", None),
    "polytunnels": ("1970", None),
    "quarry-plant": ("1950", None),
    "retail-park-unit": ("1980", None),
    "service-station": ("1960", None),
    "supermarket": ("1960", None),
    "vineyard-winery": ("1800", None),
    "warehouse-large": ("1980", None),
    "warehouse-medium": ("1970", None),
    "warehouse-small": ("1970", None),

    # --- core.europe-vehicles ----------------------------------------------
    "cruise-ship-expedition": ("1990", None),
    "cruise-ship-small": ("1970", None),
    "cruise-ship-midsize": ("1980", None),
    "cruise-ship": ("1995", None),
    "cruise-ship-mega": ("2009", None),          # ships of over 200 000 gross tons
    "passenger-catamaran": ("1990", None),       # high-speed passenger catamarans
    "hearse": ("1950", None),
    "police-helicopter": ("1970", None),
    "airship": ("1997", None),                   # semi-rigid tourist airships
    "motor-launch": ("1920", None),
    "sailing-yacht": ("1900", None),
    "river-barge": ("1950", None),               # motor barges of the European waterways
    "harbour-tug": ("1950", None),
    "tank-lorry": ("1960", None),
    "timber-lorry": ("1960", None),
    "timber-lorry-artic": ("1970", None),
    "livestock-lorry": ("1950", None),           # estimates: when lorries took over from the cattle trains
    "livestock-lorry-artic": ("1965", None),
    "hatchback": ("1965", None),
    "saloon": ("1946", None),
    "estate": ("2012", None),                   # battery-electric
    "taxi": ("2000", None),                     # hybrid
    "police-car": ("1985", None),
    "panel-van": ("1995", None),                # 3.5 t high-roof vans
    "rigid-lorry": ("1970", None),
    "articulated-lorry": ("1989", None),        # 40 t at 16.5 m
    "city-bus": ("1989", None),                 # low-floor
    "articulated-bus": ("2006", None),          # diesel hybrid
    "electric-midibus": ("2013", None),
    "electric-minibus": ("2015", None),
    "trolleybus": ("2014", None),               # with a battery for wire-free stretches
    "coach": ("1980", None),
    "articulated-trolleybus": ("2008", None),    # low-floor, with a battery for wire-free stretches
    "double-deck-coach": ("1985", None),
    "fire-engine": ("1975", None),
    "ambulance": ("1995", None),
    "refuse-truck": ("1995", None),             # gas-powered
    "bicycle": ("1890", None),
    "motorcycle": ("1950", None),
    "heritage-tram": ("1895", "1930"),          # two-axle trolley-pole cars
    "heritage-streetcar": ("1925", "1960"),     # bogie streetcars
    "hill-tram": ("1901", None),
    "tram": ("1990", None),                     # 100 % low-floor
    "metro-car": ("1970", None),
    "commuter-train-car": ("1980", None),
    "high-speed-power-car": ("2000", None),     # 320 km/h
    "high-speed-coach": ("2000", None),
    "electric-locomotive": ("1996", None),
    "container-wagon": ("1985", None),
    "tank-wagon": ("1950", None),
    "hopper-wagon": ("1950", None),
    "ro-pax-ferry": ("1980", None),
    "container-feeder": ("1975", None),
    "fishing-trawler": ("1960", None),          # stern trawlers
    "narrow-body-airliner": ("1988", None),
    "regional-turboprop": ("1989", None),
    "wide-body-airliner": ("1995", None),       # the first twin-jet 777 (#1425)
    "air-freighter": ("2009", None),            # the first twin-jet freighters (#1425)
    "narrow-body-freighter": ("1987", None),    # the first single-aisle twin-jet built as a freighter (#1421)
    "floatplane": ("1947", None),               # float-equipped bush planes (#1425)
    "flying-boat": ("1994", None),              # turboprop amphibian flying boats (#1439)
    "light-aircraft": ("1956", None),           # all-metal four-seat tourers on a nosewheel (#1430)
    "light-trainer": ("1969", None),            # two-seat low-wing school aircraft (#1430)
    "helicopter": ("1970", None),
    "hot-air-balloon": ("1960", None),
    "biarticulated-bus": ("1990", None),        # double-articulated buses on busways (#421)
    "autonomous-shuttle": ("2016", None),       # self-driving shuttles in service trials (#423)
    "robotaxi": ("2018", None),                 # paid driverless rides (#423)
    "oil-tanker": ("1950", None),               # product tankers (#428)
    "lng-carrier": ("1964", None),              # the first LNG trades (#428)
    "river-tank-barge": ("1955", None),         # motor tank barges (#428)
    "evtol-air-taxi": ("2026", None),           # electric air taxis (#425)

    # --- core.europe-transit ----------------------------------------------------
    "tricable-tower": ("1991", None),
    "gondola-station": ("1975", None),
    "monorail-pier-suspended": ("1901", None),
    "monorail-station-suspended": ("1901", None),
    "funicular-station-street": ("1885", None),
    "street-lift-tower": ("1900", None),         # iron street lifts, as in Lisbon
    "street-lift-cabin": ("1900", None),
    "street-lift-panoramic": ("2000", None),     # glass panoramic lifts
    "gondola-cabin": ("1975", None),             # detachable gondolas
    "tricable-cabin": ("1991", None),            # tricable gondolas
    "ropeway-station": ("1975", None),
    "ropeway-tower": ("1975", None),
    "chairlift-chair": ("1936", None),           # Sun Valley's first chairlift (#426)
    "chairlift-chair-bubble": ("1985", None),    # detachable chairlifts with bubbles
    "tbar-hanger": ("1934", None),               # Davos's first T-bar
    "ski-lift-tower": ("1934", None),
    "chairlift-station": ("1936", None),
    "tbar-station": ("1934", None),
    "snowmaking-station": ("1980", None),        # fan snow guns on alpine runs (#426)
    "metro-depot-small": ("1900", None),         # depots per system (#433)
    "metro-depot": ("1900", None),
    "metro-depot-large": ("1900", None),
    "metro-depot-access": ("1970", None),
    "light-rail-depot": ("1978", None),
    "metro-tram-depot": ("1990", None),
    "maglev-depot": ("2004", None),              # future rail (#420)
    "tube-depot": ("2020", None),               # built ahead of the pods (2045): the vehicles date the lines
    "tube-station": ("2020", None),
    "funicular-car-street": ("1885", None),
    "funicular-car-hill": ("1880", None),
    "funicular-station": ("1880", None),
    "monorail-train-straddle": ("1960", None),   # straddle-beam monorails
    "monorail-train-suspended": ("1901", None),  # Wuppertal
    "monorail-station": ("1960", None),
    "monorail-pier": ("1960", None),
    "bike-share-dock": ("2007", None),
    "car-share-station": ("2000", None),       # car sharing bays with chargers (#424)
    "bus-interchange": ("1970", None),
    "metro-entrance": ("1990", None),
    "mall-entrance": ("1990", None),            # glazed stair pavilion of an underground mall (#572)
    "platform-canopy": ("1960", None),
    "rail-platform": ("1990", None),            # tactile edges
    "rail-station": ("1850", None),
    "taxi-rank": ("1950", None),
    "tram-stop": ("1990", None),                # for low-floor trams
    "tram-stop-kerbside": ("1990", None),       # kerbside stop furniture, tactile edge (#1262)
    "tram-stop-cape": ("1990", None),           # boarding capes, Vienna from the 1990s (#1262)
    "tram-stop-central": ("1990", None),        # central platform for low-floor trams (#1262)
    # The parts of drawn stations (#1390): their kind's first years. The props among them (furniture, ramps) are undated.
    "station-part-stairs": ("1830", None),
    "station-part-escalator": ("1911", None),    # the first on a metro, London 1911
    "station-part-lift": ("1890", None),
    "station-part-footbridge": ("1850", None),
    "station-part-underpass": ("1860", None),
    "station-part-support": ("1850", None),
    "station-part-concourse": ("1900", None),
    "station-part-concourse-over-tracks": ("1960", None),
    "station-part-building": ("1830", None),
    "station-part-street-entrance": ("1960", None),
    "station-part-street-entrance-stairs": ("1900", None),
    "station-part-street-stair-well": ("1900", None),
    "station-part-canopy": ("1850", None),
    "station-part-airlock": ("2020", None),      # with the vacuum tube's station
    "station-part-screen-doors-full": ("1987", None),   # Singapore's first metro line
    "station-part-staff-point": ("1900", None),
    "station-part-control-room": ("1960", None),
    "station-part-vacuum-plant": ("2020", None),

    # --- core.europe-railways ---------------------------------------------------
    "buffer-stop": ("1870", None),
    "footbridge": ("1900", None),
    "freight-sidings": ("1930", None),
    "goods-shed": ("1850", None),
    "level-crossing": ("1961", None),           # automatic half barriers
    "rail-signal": ("1920", None),              # colour-light signals
    "shunting-signal": ("1930", None),
    "shuttle-terminal": ("1930", None),         # car-shuttle terminals: Alpine car trains (#1197)
    "signal-box": ("1860", None),
    "signal-gantry": ("1930", None),
    "train-depot": ("1950", None),
    "tram-signal-bars": ("1960", None),          # white-bar tram signals, BOStrab and R17 (#1259)
    "tram-signal-bars-north-america": ("1981", None),   # light rail signals, San Diego's first modern line (#1259)
    "tram-signal-arrows": ("1960", None),        # tram arrows under the car signal, Japan (#1259)
    "tram-signal-four-lights": ("1960", None),   # four white lights as a T, the Soviet rules (#1259)
    "tram-signal-t-lights": ("1999", None),      # T lights; an estimate, the year of the first Australian Road Rules, whose rules 274 to 278 they are (#1297)
    "tram-points-indicator": ("1950", None),     # electric points with an indicator for the driver (#1259)

    # --- core.europe-catenary ---------------------------------------------------
    "rail-cantilever-mast": ("1950", None),
    "rail-portal-2-track": ("1950", None),
    "rail-portal-4-track": ("1950", None),
    "rail-tension-mast": ("1950", None),
    "rail-twin-cantilever-mast": ("1950", None),
    "tram-centre-pole": ("1900", None),
    "tram-side-pole": ("1900", None),
    "tram-wall-rosette": ("1895", None),         # span wires fixed to house fronts, from the first electric tramways (#1264)
    "tram-curve-pull-off": ("1895", None),
    "trolleybus-bracket-pole": ("1930", None),
    "trolleybus-span-pole": ("1930", None),
    # The catenary families (#967): the first lines of each system on masts of this kind.
    "ac-16hz7-rail-cantilever-mast": ("1960", None),     # spun-concrete masts with swivel cantilevers, Germany
    "ac-16hz7-rail-twin-cantilever-mast": ("1960", None),
    "ac-16hz7-rail-portal-2-track": ("1960", None),
    "ac-16hz7-rail-portal-4-track": ("1960", None),
    "ac-16hz7-rail-tension-mast": ("1960", None),
    "dc-3kv-rail-cantilever-mast": ("1920", None),        # lattice masts, the Italian and Belgian 3 kV lines
    "dc-3kv-rail-twin-cantilever-mast": ("1920", None),
    "dc-3kv-rail-portal-2-track": ("1920", None),
    "dc-3kv-rail-portal-4-track": ("1920", None),
    "dc-3kv-rail-tension-mast": ("1920", None),
    "dc-1500v-rail-cantilever-mast": ("1925", None),      # steel-pipe poles and beams, the Japanese and Dutch 1.5 kV lines
    "dc-1500v-rail-twin-cantilever-mast": ("1925", None),
    "dc-1500v-rail-portal-2-track": ("1925", None),
    "dc-1500v-rail-portal-4-track": ("1925", None),
    "dc-1500v-rail-tension-mast": ("1925", None),
    "us-bridge-rail-cantilever-mast": ("1907", None),     # the New Haven's catenary bridges, 1907
    "us-bridge-rail-twin-cantilever-mast": ("1907", None),
    "us-bridge-rail-portal-2-track": ("1907", None),
    "us-bridge-rail-portal-4-track": ("1907", None),
    "us-bridge-rail-tension-mast": ("1907", None),

    # --- core.europe-airports ---------------------------------------------------
    "airship-mast": ("1997", None),
    "airship-hangar": ("1997", None),
    "ils-localiser": ("1946", None),            # navigation aids, surveillance, tower tiers, fuel, cargo and piers (#1425)
    "ils-glide-path": ("1946", None),
    "papi": ("1974", None),
    "approach-lights": ("1950", None),
    "vor-beacon": ("1946", None),
    "surveillance-radar": ("1950", None),
    "ground-radar": ("1960", None),
    "met-station": ("1950", None),
    "rvr-sensor": ("1960", None),
    "adsb-mlat-mast": ("2005", None),
    "windsock-mast": ("1930", None),
    "afis-hut": ("1950", None),
    "control-tower-small": ("1950", None),
    "remote-tower-mast": ("2015", None),        # the first remote towers in service (Sweden, 2015)
    "airport-fire-station-small": ("1950", None),
    "fuel-tank": ("1930", None),
    "fuel-farm": ("1930", None),
    "hydrant-pit": ("1960", None),
    "bowser-bay": ("1930", None),
    "cargo-shed": ("1950", None),
    "cargo-shed-manual": ("1930", None),        # the grades of a drawn shed (#1421); the first sheds for air freight
    "cargo-shed-automated": ("1970", None),     # with the wide-bodies' containers
    "terminal-pier": ("1960", None),
    "terminal-pier-wide": ("1970", None),       # wide-body piers, from the first jumbo jets
    "gse-chocks-cones": ("1930", None),
    "gse-tail-stand": ("1990", None),
    "heli-pad": ("1946", None),                 # heliport and vertiport parts, and the GBAS station (#1443)
    "vertipad": ("2024", None),
    "heli-stand": ("1946", None),
    "heli-charger": ("2024", None),
    "heli-fire-station": ("1950", None),
    "heli-fire-post": ("1960", None),
    "heli-deck": ("1950", None),
    "heli-column": ("1950", None),
    "heli-core": ("1950", None),
    "gbas-station": ("2012", None),             # the first in service with airlines (Bremen, 2012)
    "aircraft-stand": ("1960", None),
    "airport-fire-station": ("1960", None),
    "control-tower": ("1960", None),
    "hangar": ("1960", None),
    "heliport": ("1960", None),                 # passenger heliports (#425)
    "jet-bridge": ("1959", None),
    "runway-section": ("1950", None),
    "runway-threshold": ("1950", None),
    "taxiway-section": ("1950", None),
    "terminal-large": ("1990", None),
    "terminal-small": ("1970", None),
    "windsock": ("1920", None),

    # --- core.europe-ports ------------------------------------------------------
    "car-ferry-pier": ("1960", None),
    "ferry-pier": ("1900", None),
    "container-block": ("1966", None),
    "container-crane": ("1959", None),
    "container-row": ("1966", None),
    "ferry-terminal": ("1970", None),
    "harbour-crane": ("1920", None),            # level-luffing cranes
    "lighthouse": ("1850", None),
    "linkspan": ("1960", None),
    "marina-pontoon": ("1970", None),
    "mooring-bollard": ("1850", None),
    "quay-section": ("1966", None),
    "tanker-jetty": ("1950", None),             # tanker berths with loading arms (#428)
    "tank-farm": ("1930", None),                # floating-roof storage tanks (#428)

    # --- core.europe-utilities --------------------------------------------------
    "power-solar-plant": ("2008", None),         # utility-scale solar
    "pylon-150kv": ("1950", None),
    "pylon-220kv": ("1930", None),
    "coax-headend": ("1975", None),
    "copper-exchange": ("1890", None),
    "fibre-exchange": ("1995", None),
    "gas-city-gate": ("1960", None),
    "gas-regulator": ("1960", None),             # district regulating stations, with the city gates (issue #254)
    "gas-well": ("1950", None),                  # onshore gas wells feeding town gas networks (issue #256)
    "heat-biomass-plant": ("1980", None),
    "heat-boiler-plant": ("1950", None),
    "heat-waste-heat-exchanger": ("1970", None),   # waste heat into district heating, Scandinavia 1970s
    "power-battery": ("2015", None),             # grid-scale lithium-ion storage (issue #248)
    "power-biomass": ("1990", None),             # forest biomass plants (issue #247)
    "power-coal": ("1920", None),
    "power-gas-ccgt": ("1990", None),            # combined cycle
    "power-gas-peaker": ("1970", None),
    "power-large-hydro": ("1910", None),
    "power-nuclear": ("2025", None),             # small modular reactors
    "power-pumped-storage": ("1960", None),      # reversible pump-turbines (issue #248)
    "power-grid-hv": ("1930", None),
    "power-grid-mv": ("1920", None),
    "power-small-hydro": ("1900", None),
    "power-solar": ("2005", None),
    "power-substation": ("1930", None),
    "power-grid-150": ("1950", None),            # the national grid (issue #249)
    "power-grid-220": ("1955", None),
    "power-grid-400": ("1975", None),
    "power-substation-150": ("1950", None),
    "power-substation-220": ("1955", None),
    "power-substation-400": ("1975", None),
    "power-substation-400-220": ("1975", None),
    "power-substation-400-150": ("1975", None),
    "power-converter-lcc": ("1986", None),       # direct-current links (issue #1756)
    "power-converter-vsc": ("2015", None),
    "power-dc-270-landing": ("1986", None),
    "power-dc-320-landing": ("2015", None),
    "power-transformer": ("1950", None),
    "power-waste-to-energy": ("1970", None),
    "power-wind-substation": ("1995", None),
    "power-wind-substation-mv": ("1995", None),
    "power-wind-turbine": ("2000", None),           # multi-megawatt onshore turbines
    "power-wind-turbine-offshore": ("2010", None),  # 8 MW class at sea
    "radio-cell-mast": ("1991", None),          # GSM
    "radio-small-cell": ("2012", None),
    "radio-tv-transmitter": ("1950", None),
    "sewage-connection": ("1960", None),
    "sewage-lift": ("1950", None),
    "sewage-treatment-large": ("1950", None),
    "sewage-treatment-small": ("1950", None),
    "storm-basin": ("1970", None),
    "storm-outfall": ("1870", None),
    "storm-pump": ("1900", None),
    "water-bulk-connection": ("1950", None),
    "water-desalination": ("1975", None),       # reverse osmosis
    "water-pump": ("1870", None),
    "water-reservoir": ("1880", None),
    "water-river-works": ("1900", None),
    "water-river-intake": ("1870", None),
    "water-lake-intake": ("1880", None),
    "water-reservoir-intake": ("1900", None),   # multi-level towers at drinking water dams
    "water-treatment-works": ("1900", None),
    "water-well": ("1900", None),
    "water-wellfield": ("1900", None),

    # --- core.europe-underground ------------------------------------------------
    "cable-joint-bay": ("1950", None),
    "fibre-duct": ("1985", None),
    "fire-hydrant-pillar": ("1900", None),
    "gas-main-dn125": ("1970", None),           # polyethylene
    "gas-valve-pit": ("1970", None),
    "hydrant-underground": ("1900", None),
    "power-duct-bank": ("1950", None),
    "road-gully": ("1870", None),
    "sewer-dn300": ("1870", None),
    "sewer-dn600": ("1870", None),
    "sewer-manhole": ("1870", None),
    "storm-dn400": ("1900", None),
    "storm-inspection-chamber": ("1900", None),
    "telecom-chamber": ("1920", None),
    "water-main-dn150": ("1900", None),
    "water-valve-chamber": ("1900", None),
    "water-valve-cover": ("1900", None),

    # --- core.europe-waste ------------------------------------------------------
    "clothes-bank": ("1980", None),
    "communal-bin": ("1965", None),
    "composting-site": ("1985", None),
    "hooklift-container": ("1970", None),
    "landfill": ("1980", None),                 # lined landfills
    "litter-bin-dual": ("2000", None),
    "materials-recovery-facility": ("1990", None),
    "recycling-centre": ("1975", None),
    "recycling-point": ("2000", None),
    "refuse-depot": ("1950", None),
    "transfer-station": ("1970", None),
    "underground-containers": ("1995", None),
    "wheelie-bin": ("1970", None),

    # --- core.festive (#785): light figures and strings of bulbs, and what hung before them -----
    **{f"motif-{m}": ("1950", None) for m in ("star", "snowflake", "bell", "flower", "crescent", "lantern", "diya")},
    **{f"string-{kind}-{span}": ("1900", None) for kind in ("warm", "colour", "lantern") for span in (10, 16, 22, 30)},
    **{f"bunting-{span}": ("1850", None) for span in (10, 16, 22, 30)},

    # --- core.europe-parks ------------------------------------------------------
    "allotments": ("1850", None),
    "bandstand": ("1850", None),
    "basketball-court": ("1900", None),
    "five-a-side-pitch": ("1990", None),        # artificial turf
    "football-pitch": ("1863", None),
    "park-gate": ("1800", None),
    "park-railing": ("1800", None),
    "plaza-paving-wave": ("1849", None),        # Lisbon's calcada, Rossio
    "skate-park": ("1976", None),
    "pedestrian-barrier": ("1985", None),       # plastic barriers with a tapping board (#730)
    "traffic-cone": ("1958", None),             # on Europe's first motorway openings (#730)
    "works-barrier": ("1930", None),            # #730
    "tennis-court": ("1880", None),

    # --- core.style-rewards (#659) ------------------------------------------------
    "chess-tables": ("1950", None),
    "flower-clock": ("1903", None),             # Edinburgh's
    "great-glasshouse": ("1845", None),         # the curved palm houses of iron and glass
    "insect-hotel": ("1990", None),
    "interchange-hall": ("2000", None),         # glulam vaults with solar cells
    "lookout-spiral": ("2010", None),           # ramped tree-top towers
    "platform-clock": ("1880", None),
    "rain-garden": ("1990", None),              # Prince George's County, Maryland
    "tram-monument": ("1960", None),            # trams of the 1900s, retired
    "wheelset-sculpture": ("1850", None),

    # --- core.europe-people -----------------------------------------------------
    "waiting-phone": ("2007", None),            # a smartphone

    # --- core.europe-signs: the Vienna Convention's designs ---------------------
    **{sign: ("1968", None) for sign in (
        "ahead-only", "cycle-path", "dead-end", "end-of-priority-road", "footpath", "give-way",
        "keep-left", "keep-right", "no-entry", "no-left-turn", "no-parking", "no-right-turn",
        "no-stopping", "one-way", "parking", "pedestrian-crossing", "priority-road", "road-closed",
        "roundabout", "roundabout-lh", "speed-limit-100", "speed-limit-120", "speed-limit-20",
        "speed-limit-30", "speed-limit-40", "speed-limit-50", "speed-limit-60", "speed-limit-70",
        "speed-limit-80", "speed-limit-90", "speed-limit-10", "speed-limit-110", "speed-limit-130", "stop", "lorry-route", "no-lorries", "no-through-lorries", "warning-road-works", "turn-left-ahead", "turn-right-ahead",
        "warning-bend-right", "warning-danger", "warning-pedestrian-crossing", "warning-roundabout",
        "warning-roundabout-lh", "warning-traffic-signals")},
    **{f"speed-limit-mph-{mph}": ("1935", None) for mph in range(5, 85, 5)},     # the US MUTCD's first white speed signs
    **{f"zone-{kmh}": ("1983", None) for kmh in (20, 30, 40, 50)},               # the first 30 km/h zones, Netherlands 1983
    # --- the first batch of #890 (stations, depots, plants, services) ------------
    "ambulance-station": ("1950", None),
    "post-sorting-centre": ("1960", None),      # mechanised letter sorting
    "swimming-pool": ("1880", None),            # the public indoor baths of the 1880s
    "incinerator": ("1900", None),              # Hamburg's waste incinerator, 1896
    "bus-brt-station": ("1974", None),          # Curitiba's bus rapid transit
    "bus-charger": ("2015", None),              # fast charging at the terminus (Hamburg, 2014)
    "carpet-station": ("1980", None),           # the magic carpet ski lift
    "carpet-support": ("1980", None),
    "coach-terminal": ("1950", None),
    "metro-lightrail-depot": ("1980", None),
    "rail-station-main": ("1850", None),
    "rail-station-highspeed": ("1981", None),   # the TGV's first line
    "gas-regasification": ("1964", None),       # Canvey Island, the first LNG terminal in Europe
    "power-oil": ("1950", None),
    "pylon-60kv": ("1920", None),
    # --- #890: the pieces of walls, levees and quays (estimates for each kind of work) ---
    "flood-wall": ("1900", None),               # reinforced concrete
    "flood-wall-coping": ("1900", None),
    "retaining-wall": ("1900", None),           # the reinforced concrete cantilever wall
    "retaining-wall-coping": ("1900", None),
    "retaining-wall-gravity": ("1000", None),   # masonry walls are older than any date the game starts at
    "retaining-wall-sheet-pile": ("1902", None),  # steel sheet piles (Larssen, Bremen)
    "sheet-pile-capping": ("1902", None),
    "wall-pier": ("1900", None),
    "wall-pier-cap": ("1900", None),
    "wall-pier-masonry": ("1000", None),        # stone piers, as old as masonry walls
    "wall-pier-masonry-cap": ("1000", None),
    "flood-gate-leaf": ("1900", None),
    "flood-gate-sill": ("1900", None),
    "levee-crest": ("1000", None),              # earth dikes, medieval and older
    "levee-slope": ("1000", None),
    "quay-wall": ("1000", None),                # masonry quays
    "quay-coping": ("1000", None),
    "quay-coping-bollard": ("1800", None),      # cast-iron bollards
    "quay-coping-fender": ("1930", None),       # rubber fenders
    "canal-wall": ("1700", None),               # masonry canal walls (the Canal du Midi's locks, 1681)
    "canal-wall-coping": ("1700", None),
    "canal-wall-coping-ladder": ("1850", None),  # iron ladders down the wall
    "canal-wall-coping-ring": ("1700", None),   # wrought-iron mooring rings
    # --- #1363: the buildings and machines of freight terminals (core.freight-parts), estimates for each kind ---
    "freight-rmg-portal": ("1968", None),       # the first container terminals' gantries
    "freight-rtg-portal": ("1970", None),
    "freight-dock-door": ("1950", None),
    "freight-dock-shed": ("1840", None),
    "freight-bulk-loader": ("1900", None),
    "freight-unloading-pit": ("1900", None),
    "freight-rotary-dumper": ("1905", None),    # car dumpers of the ore and coal docks
    "freight-grab-crane": ("1900", None),
    "freight-tank-rack": ("1900", None),
    "freight-gas-rack": ("1950", None),
    "freight-tank": ("1890", None),
    "freight-tank-food": ("1960", None),
    "freight-gas-tank": ("1959", None),         # liquefied natural gas first shipped
    "freight-silo": ("1900", None),             # slip-formed concrete elevators
    "freight-steel-hall": ("1890", None),
    "freight-gate": ("1960", None),
    "freight-hump-tower": ("1920", None),
    "freight-parcel-lift": ("1900", None),
    # Live animals go by rail at any date (#1365): the ramp has no first year.
    "freight-livestock-ramp": ("0001", None),
    # --- #1421: air cargo (core.freight-parts), estimates for each kind ---
    "air-truck-dock": ("1930", None),
    "air-uld-rack": ("1970", None),             # container stores with stacker cranes, with the wide-bodies
    "air-sort-hub": ("1973", None),             # the first overnight parcel airline's hub
    "air-mail-centre": ("1930", None),
}


# The real landmarks of the core.landmarks-* packs (docs/LANDMARKS.md) share one
# date on purpose, not the year each was built: the earliest day a game can
# start (1 January of year 1, the first year a scenario may give), so every one
# can be placed whatever year a game starts in. A city takes a landmark as it
# finds it on the map. Never discontinued.
LANDMARKS_AVAILABLE = "0001"


def dates_of(asset_id, real_landmark=False):
    """(available, discontinued) for an id, a left-hand version's or a taper's being its base's.
    A real landmark (one with a `real_name`), or a generic one (generic_landmarks.py), takes the shared landmark date."""
    import generic_landmarks
    if real_landmark or asset_id in generic_landmarks.FORMER:
        return (LANDMARKS_AVAILABLE, None)
    if asset_id in DATES:
        return DATES[asset_id]
    if asset_id.endswith("-lh") and asset_id[:-3] in DATES:
        return DATES[asset_id[:-3]]
    for taper in ("-taper-plus", "-taper-minus"):   # a wall piece's taper (#890) dates as the piece
        if asset_id.endswith(taper) and asset_id[:-len(taper)] in DATES:
            return DATES[asset_id[:-len(taper)]]
    return (None, None)


def date_lines(asset_id, real_landmark=False):
    """The asset.toml lines for an asset's dates: none, `available`, or both."""
    available, discontinued = dates_of(asset_id, real_landmark)
    if discontinued and (not available or discontinued < available):
        raise SystemExit(f"{asset_id}: discontinued {discontinued} before available {available}")
    lines = [f'available = "{available}"'] if available else []
    if discontinued:
        lines.append(f'discontinued = "{discontinued}"')
    return lines
