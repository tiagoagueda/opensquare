-- The United States and Canada: Euclidean zoning, 60 Hz main-line wires on
-- the north-east corridor's catenary bridges, and the dollar (issue #965).
-- Everything else is the default ruleset's (core.rules/default), copied here
-- because a ruleset that leaves a section out has none of it, not the default's.
--
--   Standard State Zoning Enabling Act (US Department of Commerce, 1926)   zoning districts
--   Village of Euclid v. Ambler Realty Co., 272 U.S. 365 (1926)            single-use districts
--   Amtrak's north-east corridor: 12 kV 25 Hz, 12.5 kV and 25 kV 60 Hz on portal bridges
--
-- Units: rates are fractions (0.004 = 0.4 %), money in the game's prices
-- (euros, shown as dollars), lengths in metres, speeds in km/h, grades as
-- fractions. The full format is in docs/RULESETS.md.

return {
  id = "north-america",
  name = "United States and Canada",
  -- One country a ruleset (Ruleset.Country): the United States. Canada's kit
  -- (core.region-north-america/regions/ca.toml) names this ruleset too.
  country = "US",
  -- The US dollar (docs/RULESETS.md "Currency"): shown before the amount.
  currency = { code = "USD", symbol = "$", format = "{symbol}{amount}", price_scale = 1.1 },
  description = "Euclidean zoning: single-family lots, townhouses, garden apartments, apartment and tower districts, Main Street, " ..
    "highway commercial for strip malls and big boxes, and industry; 25 kV and 12.5 kV 60 Hz main-line wires on catenary bridges. " ..
    "The town runs every service and sets every tax, as under the default rules.",

  -- The hierarchy: the generic mayor and department heads (core.rules'
  -- governance/generic.lua), which a ruleset gets when it names none.
  -- The challenges the state offers (issue #651, docs/RULESETS.md "Challenges"): the default's.
  challenges = "challenges/north-america.lua",

  -- Elections ------------------------------------------------------------
  -- One municipal assembly, elected every four years by D'Hondt; the head
  -- of the largest list becomes mayor.
  elections = {
    term_years = 4,
    window = { from = { month = 10, day = 1 }, to = { month = 10, day = 7 } },
    weekday = "sunday",
    mayor_from = "assembly",
    bodies = {
      { id = "assembly", name = "Municipal assembly", method = "dhondt", tie_break = "lot",
        -- Seats grow with the town.
        seats = {
          { up_to_electors = 5000,   seats = 9 },
          { up_to_electors = 20000,  seats = 15 },
          { up_to_electors = 100000, seats = 21 },
          { up_to_electors = 500000, seats = 31 },
          { seats = 41 },
        } },
    },
  },

  -- What needs a vote -------------------------------------------------------
  -- The budget, taxes, loans, land-use plan changes, expropriations and
  -- contested projects need the assembly; day-to-day running is the mayor's.
  approvals = {
    budget               = { by = "assembly" },
    tax_rate             = { by = "assembly" },
    fees                 = { by = "mayor" },
    loan                 = { { up_to = 1000000, by = "mayor" }, { by = "assembly" } },
    land_use_plan_change = { by = "assembly", consultation_days = 30 },
    expropriation        = { by = "assembly" },
    contested_project    = { by = "assembly", consultation_days = 30, referendum_allowed = true },
    works                = { { up_to = 5000000, by = "mayor" }, { by = "assembly" } },
    service_level        = { by = "mayor" },
    transit_line         = { by = "mayor" },
    sell_land            = { { up_to = 500000, by = "mayor" }, { by = "assembly" } },
    concession           = { by = "assembly" },
    annexation           = { by = "assembly", majority = "two_thirds", referendum_allowed = true },
    merger               = { by = "referendum" },
    heritage_demolition  = { by = "assembly", consultation_days = 30 },
    bankruptcy           = { by = "assembly" },
    policy               = { by = "assembly" },                       -- speed limits, permits, bans, low-traffic neighbourhoods (docs/POLITICS.md "Policies")
    -- Opening a quarry, clay pit, mine, oil and gas field or geothermal wells (issue #136).
    environmental_permit = { by = "assembly", consultation_days = 30 },
    -- Agreements with neighbouring municipalities and the region (issue #336),
    -- by what they are worth over their term.
    agreement            = { { up_to = 1000000, by = "mayor" }, { by = "assembly" } },
  },

  -- Contested projects (issue #315): building one of these goes through
  -- the contested_project approval above (consultation, the assembly or a
  -- local referendum, then perhaps a court) and is built once approved.
  -- "service:<service type>" or "utility:<facility type>"; a trailing *
  -- matches every name it starts ("utility:power.gas_*"). Leave it out for
  -- the game's list (this one); {} for none.
  contested_projects = {
    "service:garbage.landfill",
    "utility:power.coal",
    "utility:power.nuclear",
    "utility:power.waste_to_energy",
    "utility:sewage.treatment_large",
  },

  -- Taxes ------------------------------------------------------------------
  -- Every tax is local. The municipality picks the rate inside the range.
  taxes = {
    { id = "property_residential", name = "Property tax, homes", base = "assessed_value",
      default_rate = 0.004, min_rate = 0.001, max_rate = 0.02 },
    { id = "property_business", name = "Property tax, business", base = "assessed_value",
      default_rate = 0.006, min_rate = 0.001, max_rate = 0.025 },
    { id = "income", name = "Local income tax", base = "taxable_income",
      default_rate = 0.02, min_rate = 0, max_rate = 0.1 },
    { id = "business_profit", name = "Business profit tax", base = "taxable_profit",
      default_rate = 0.03, min_rate = 0, max_rate = 0.15 },
    { id = "sales", name = "Local sales tax", base = "sale_price", period = "transaction",
      default_rate = 0.01, min_rate = 0, max_rate = 0.05 },
    -- Paid by hotel guests on top of the room price each night (as Berlin's
    -- city tax or Amsterdam's toeristenbelasting).
    { id = "tourist", name = "Tourist tax", base = "room_price", period = "transaction",
      default_rate = 0.03, min_rate = 0, max_rate = 0.125 },
    { id = "property_transfer", name = "Property transfer tax", base = "sale_price", period = "transaction",
      default_rate = 0.02, min_rate = 0, max_rate = 0.08 },
  },

  -- Debt may reach twice the average yearly revenue of the last three years.
  debt = { revenue_multiple = 2.0, years = 3 },

  -- Zone types of the land-use plan: Euclidean zoning, as most American and
  -- Canadian towns write it, one use to a district with lots, heights, floor
  -- area ratios and setbacks of its own (after the Standard State Zoning
  -- Enabling Act of 1926 and the zoning upheld in Village of Euclid v. Ambler
  -- Realty Co., 1926). The figures are typical of a mid-sized city's code,
  -- not any one city's: single-family lots of 50 to 100 ft, townhouses and
  -- walk-ups, garden apartments set back in lawns, apartment districts,
  -- downtown towers, Main Street with shops below flats, highway commercial
  -- with parking in front (strip malls, big boxes, gas stations, drive-throughs),
  -- general commercial, and light and heavy industry. Parking minimums are
  -- the usual suburban ones: two spaces a house, about four a 100 m2 of shops.
  -- The fields are those of core.rules (docs/RULESETS.md "Land-use plan zones").
  land_use_classes = {
    { id = "na_single_family", name = "Single-family homes", group = "residential", icon = "house", colour = "#9be07a",
      other_use_share = 0.05, front_setback_m = 6, parking_per_100m2 = 1,  -- short summary for systems that read only these
      max_height_m = 11, max_floor_area_ratio = 0.5, max_site_coverage = 0.4,
      setbacks_m = { front = 6, side = 2, rear = 7 },
      plot_m = { min_frontage = 15, max_frontage = 30, min_depth = 30, max_depth = 45 },
      main_use = "housing",
      uses = { housing = { min = 0.85, max = 1 }, shops = 0.15, offices = 0.1 },
      parking = { per_home = 2, per_100m2_shops = 4, per_100m2_offices = 3 } },

    { id = "na_townhouse", name = "Townhouses and walk-ups", group = "residential", icon = "building", colour = "#5cbf4a",
      other_use_share = 0.1, front_setback_m = 3, parking_per_100m2 = 0.8,  -- short summary for systems that read only these
      max_height_m = 16, max_floor_area_ratio = 1.4, max_site_coverage = 0.65,
      setbacks_m = { front = 3, side = 0, rear = 5 },
      plot_m = { min_frontage = 7, max_frontage = 16, min_depth = 20, max_depth = 35 },
      main_use = "housing",
      uses = { housing = { min = 0.7, max = 1 }, shops = 0.3, offices = 0.15 },
      parking = { per_home = 1, per_100m2_shops = 3, per_100m2_offices = 2 } },

    { id = "na_garden_apartments", name = "Garden apartments", group = "residential", icon = "building", colour = "#46a83a",
      other_use_share = 0.05, front_setback_m = 6, parking_per_100m2 = 0.8,  -- short summary for systems that read only these
      max_height_m = 15, max_floor_area_ratio = 1.0, max_site_coverage = 0.4,
      setbacks_m = { front = 6, side = 4, rear = 6 },
      plot_m = { min_frontage = 30, max_frontage = 80, min_depth = 35, max_depth = 60 },
      main_use = "housing",
      uses = { housing = { min = 0.9, max = 1 }, shops = 0.1, offices = 0.05 },
      parking = { per_home = 1.5, per_100m2_shops = 3, per_100m2_offices = 2 } },

    { id = "na_apartments", name = "Apartment buildings", group = "residential", icon = "building-2", colour = "#2f8f2a",
      other_use_share = 0.15, front_setback_m = 3, parking_per_100m2 = 0.8,  -- short summary for systems that read only these
      max_height_m = 45, max_floor_area_ratio = 3.5, max_site_coverage = 0.6,
      setbacks_m = { front = 3, side = 3, rear = 6 },
      plot_m = { min_frontage = 25, max_frontage = 60, min_depth = 30, max_depth = 55 },
      main_use = "housing",
      uses = { housing = { min = 0.7, max = 1 }, shops = 0.3, offices = 0.2 },
      parking = { per_home = 1.2, per_100m2_shops = 3, per_100m2_offices = 2 } },

    -- Downtown residential towers, to about 200 m (60 storeys): the
    -- residential_tower of the default rules, with a deeper floor area ratio.
    -- Downtowns ask little parking (many have dropped their minimums): a
    -- 38-storey point tower could not dig enough for one space a flat.
    { id = "residential_tower", name = "Residential towers", group = "residential", icon = "building-2", colour = "#1f6e1c",
      other_use_share = 0.15, front_setback_m = 3, parking_per_100m2 = 0.4,  -- short summary for systems that read only these
      max_height_m = 200, max_floor_area_ratio = 12, max_site_coverage = 0.6,
      setbacks_m = { front = 3, side = 6, rear = 6 },
      plot_m = { min_frontage = 30, max_frontage = 60, min_depth = 35, max_depth = 60 },
      main_use = "housing",
      uses = { housing = { min = 0.7, max = 1 }, shops = 0.3, offices = 0.2 },
      parking = { per_home = 0.4, per_100m2_shops = 1, per_100m2_offices = 0.5 } },

    -- Main Street: two- to six-storey blocks to the sidewalk, shops below, flats or offices above.
    { id = "na_main_street", name = "Main Street", group = "mixed", icon = "blocks", colour = "#c878d2", plan = { "residential", "commercial" },
      other_use_share = 0.5, parking_per_100m2 = 0.3,  -- short summary for systems that read only these
      max_height_m = 25, max_floor_area_ratio = 3.0, max_site_coverage = 0.9,
      setbacks_m = { front = 0, side = 0, rear = 3 },
      plot_m = { min_frontage = 6, max_frontage = 25, min_depth = 20, max_depth = 40 },
      main_use = "housing",
      uses = { housing = 0.9, shops = 0.6, offices = 0.6 },
      parking = { per_home = 0.5, per_100m2_shops = 1, per_100m2_offices = 1 } },

    -- Highway commercial: deep lots along the arterials, the buildings set back
    -- behind their parking: strip malls, big boxes, gas stations, motels and drive-throughs.
    { id = "na_highway_commercial", name = "Highway commercial", group = "commercial", icon = "store", colour = "#7aa0ee",
      other_use_share = 0.1, front_setback_m = 12, parking_per_100m2 = 4,  -- short summary for systems that read only these
      max_height_m = 15, max_floor_area_ratio = 0.5, max_site_coverage = 0.5,
      setbacks_m = { front = 12, side = 3, rear = 6 },
      plot_m = { min_frontage = 30, max_frontage = 140, min_depth = 40, max_depth = 130 },
      main_use = "shops",
      uses = { shops = 1, offices = 0.5, housing = 0.1 },
      parking = { per_home = 1, per_100m2_shops = 4, per_100m2_offices = 3 } },

    { id = "na_general_commercial", name = "General commercial", group = "commercial", icon = "store", colour = "#5082e6",
      other_use_share = 0.2, front_setback_m = 3, parking_per_100m2 = 2,  -- short summary for systems that read only these
      max_height_m = 30, max_floor_area_ratio = 2.0, max_site_coverage = 0.6,
      setbacks_m = { front = 3, side = 0, rear = 3 },
      plot_m = { min_frontage = 15, max_frontage = 50, min_depth = 25, max_depth = 50 },
      main_use = "shops",
      uses = { shops = 1, offices = 1, housing = 0.2 },
      parking = { per_home = 1, per_100m2_shops = 3, per_100m2_offices = 2 } },

    -- The central business district: office and mixed towers to about 350 m, built to the sidewalk,
    -- most of its workers coming by train and bus, so little parking (a 52-storey tower: 120 spaces).
    { id = "business_district", name = "Business district", group = "commercial", icon = "building-2", colour = "#2f5fc8",
      other_use_share = 0.3, parking_per_100m2 = 0.2,  -- short summary for systems that read only these
      max_height_m = 350, max_floor_area_ratio = 15, max_site_coverage = 0.7,
      setbacks_m = { front = 0, side = 0, rear = 3 },
      plot_m = { min_frontage = 30, max_frontage = 70, min_depth = 30, max_depth = 70 },
      main_use = "offices",
      uses = { offices = 1, shops = 1, housing = 0.5 },
      parking = { per_home = 0.3, per_100m2_shops = 0.2, per_100m2_offices = 0.2 } },

    { id = "na_light_industry", name = "Light industry", group = "industrial", icon = "warehouse", colour = "#e6c83c",
      other_use_share = 0.1, front_setback_m = 10, parking_per_100m2 = 1,  -- short summary for systems that read only these
      max_height_m = 20, max_floor_area_ratio = 1.0, max_site_coverage = 0.6, max_pollution_class = 1,
      setbacks_m = { front = 10, side = 5, rear = 5 },
      plot_m = { min_frontage = 30, max_frontage = 150, min_depth = 40, max_depth = 120 },
      main_use = "industry",
      uses = { industry = { min = 0.6, max = 1 }, offices = 0.3, shops = 0.1 },
      parking = { per_100m2_industry = 0.5, per_100m2_offices = 2, per_100m2_shops = 3 } },

    { id = "na_heavy_industry", name = "Heavy industry", group = "industrial", icon = "factory", colour = "#c8742a",
      front_setback_m = 15, parking_per_100m2 = 0.5,  -- short summary for systems that read only these
      max_height_m = 50, max_floor_area_ratio = 0.8, max_site_coverage = 0.6, max_pollution_class = 3,
      setbacks_m = { front = 15, side = 10, rear = 10 },
      plot_m = { min_frontage = 50, max_frontage = 150, min_depth = 60, max_depth = 150 },
      main_use = "industry",
      uses = { industry = { min = 0.9, max = 1 }, offices = 0.1 },
      parking = { per_100m2_industry = 0.3, per_100m2_offices = 2 } },

    { id = "agricultural", name = "Farmland", group = "agricultural", icon = "tractor", colour = "#cdbe78",
      max_height_m = 10, max_floor_area_ratio = 0.05, max_site_coverage = 0.05, max_pollution_class = 1,  -- livestock farms (issue #432)
      setbacks_m = { front = 10, side = 10, rear = 10 },
      plot_m = { min_frontage = 40, max_frontage = 100, min_depth = 80, max_depth = 200 },
      main_use = "farming",
      uses = { farming = { min = 0.6, max = 1 }, housing = 0.4 },
      parking = { per_home = 2 } },

    { id = "natural",   name = "Natural area",   group = "natural",   icon = "trees" },
    { id = "protected", name = "Nature reserve", group = "protected", icon = "leaf" },
  },

  -- How long building takes: the building permit first (building_permits
  -- below), then site and foundations, each basement level, each floor, and
  -- the fit-out per 100 m2. A house takes about 7 months with its permit, a
  -- six-storey block a little over a year, a tower two to three years.
  -- Demolition likewise: set-up and strip-out, each storey taken down, each
  -- basement broken out, and carting away per 100 m2. A house takes two to
  -- three weeks, a six-storey block about two months, a tower half a year.
  construction = { base_days = 60, days_per_basement_level = 25, days_per_floor = 30, days_per_100m2 = 1,
                   demolition_base_days = 7, demolition_days_per_floor = 4,
                   demolition_days_per_basement_level = 6, demolition_days_per_100m2 = 0.3 },

  -- Building permits: a private site waits this long for its permit before
  -- work starts (bigger buildings take longer to examine), and the
  -- application pays the municipality a fee per m2 of floor, basements
  -- included (euros).
  building_permits = {
    days = { { up_to_m2 = 500, days = 45 }, { up_to_m2 = 5000, days = 75 }, { days = 120 } },
    fee_per_m2 = 4, min_fee = 100,
  },

  -- Who runs what ------------------------------------------------------------
  -- Every city service is the municipality's. Courts and prisons stay with
  -- the state: the player is never central government.
  -- A service category takes the owner of the entry with its id: the state's
  -- (and private ones) are built and run only in god mode (state.services);
  -- the rest need services.build and services.level (docs/GOVERNANCE.md).
  services = {
    police = "municipality", fire = "municipality", health = "municipality", hospitals = "municipality",
    ["education.primary"] = "municipality", ["education.secondary"] = "municipality",
    garbage = "municipality", parks = "municipality", deathcare = "municipality",
    post = "municipality", social_housing = "municipality", courts = "state", prisons = "state",
  },

  -- Networks: the very-high-voltage transmission grid is national (the
  -- state's); high, medium and low voltage and the other utilities are the
  -- municipality's. Motorways, national roads and heavy rail are the state's
  -- (the player lobbies).
  networks = {
    power = { transmission = "state", high = "municipality", medium = "municipality", low = "municipality" },
    water = { bulk = "municipality", distribution = "municipality" },
    sewage = { treatment = "municipality", collection = "municipality" },
    -- Gas arrives from the national grid at city gate stations; the mains in
    -- the streets, the fibre ducts and district heating are the municipality's.
    gas = { transmission = "state", distribution = "municipality" },
    -- Masts and transmitters are the operators' and broadcasters': the
    -- player asks for one where it is wanted, as for a grid connection.
    telecom = { backbone = "state", access = "municipality", radio = "private" },
    heating = { production = "municipality", distribution = "municipality" },
    rail = { heavy = "state", commuter = "state", high_speed = "state", metro = "municipality", light_rail = "municipality", tram = "municipality" },
    transit = { authority = "municipality", bus = "municipality" },
    parking = { off_street = "municipality", street = "municipality" },
  },

  -- Railways: gauges presets come in, and per kind (light_rail, metro,
  -- commuter, heavy, high_speed) the gauge it is built to and the power
  -- systems offered, the first being the kind's own. Every network differs,
  -- so each system is a preset. Left out: the game's European defaults
  -- (docs/RULESETS.md lists every field: speeds, spacing, grades, curves,
  -- clearances, costs).
  -- When each telecommunications technology comes into service and, with
  -- <key>_until, is switched off. These are the game's European defaults;
  -- a technology left out keeps its default.
  telecom = {
    telephone = 1880, dial_up = 1991, adsl = 1999, adsl2 = 2004, vdsl = 2008, fibre = 2007,
    analog_tv = 1936, analog_tv_until = 2012, dvb_t = 2009, iptv = 2006,
    gsm = 1991, gsm_until = 2030, umts = 2001, umts_until = 2025, lte = 2009, nr = 2019,   -- 2G and 3G switched off
    cable_tv = 1980, docsis = 1998,
    satellite_tv = 1989, satellite_broadband = 2011, leo_broadband = 2021,   -- Astra, KA-SAT, low-orbit constellations
  },

  rail = {
    -- Every gauge by name (#1151), for ids and the console: metre and cape gauge (Japan's 1067 mm) are narrow
    -- lines, the narrowest are named by their width; light rail also 900 mm (Lisbon's trams).
    gauges = {
      ["600mm"] = 600, ["610mm"] = 610, ["750mm"] = 750, ["760mm"] = 760, ["762mm"] = 762, ["891mm"] = 891, ["914mm"] = 914, ["950mm"] = 950,
      metre = 1000, cape = 1067, standard = 1435, russian = 1520, finnish = 1524, irish = 1600,
      iberian = 1668, ["iberian-old"] = 1672, indian = 1676,
    },
    -- What kinds with no other_gauges are offered everywhere; a region below adds its own. 600 and 762 mm for
    -- the narrow-gauge stock (#966): estate, forest and tourist lines.
    offered_gauges = { "600mm", "762mm", "metre", "cape", "standard", "iberian" },
    dual_gauge = { "iberian+standard" },   -- a third rail; costs 150 % more
    -- Gauges whose trains run on each other's track: Russia's and Finland's, Spain's new and old broad
    -- gauge, standard gauge and its small metro variations (Madrid's 1445 mm), Bosnian 760 mm and 2 ft 6 in
    -- (Austria's 760 mm stock runs on the Welshpool and Llanfair's 762 mm, #966). India's 1676 mm is its own.
    gauge_families = { "russian+finnish", "iberian+iberian-old", "standard+1432+1445", "760mm+762mm" },
    -- Wider and taller trains on Russian and Indian lines (metres): Russia's T profile (GOST 9238) and
    -- India's broad-gauge moving dimensions (12 ft by 14 ft). Standard-gauge stock that fits them is
    -- offered on their gauge too, with new bogies.
    loading_gauges = {
      russian = { width = 3.75, height = 5.3 },
      indian = { width = 3.66, height = 4.27 },
      irish = { width = 3.2, height = 4.3 },   -- an estimate: Irish Rail's coaches are 2.9 m wide, its freight about 3.2 m
      -- Spanish and Portuguese bodies are 3.0 to 3.1 m wide (#966). 'body_height' is the tallest train with its pantograph
      -- down, where 'height' counts a raised one (#1763): 4.7 m in Spain's GEC16 (Orden FOM/1630/2015) and Portugal's PTc.
      iberian = { width = 3.2, height = 5.2, body_height = 4.7 },
      -- Standard gauge has one loading gauge in each of these regions (#966): none elsewhere, where any body runs. Heights
      -- count a raised pantograph, as the models' do. Britain's is the smaller (W6 to W12 stock is 2.8 m wide), North
      -- America's the larger (AAR Plate H and above), and Japan's cape gauge narrower than its Shinkansen.
      ["standard@british"] = { width = 2.9, height = 4.7 },
      ["standard@north_american"] = { width = 3.4, height = 6.1 },
      ["standard@japanese"] = { width = 3.4, height = 4.5 },
      ["cape@japanese"] = { width = 3.0, height = 4.9, body_height = 4.3 },   -- Japan's rolling stock gauge, the pantograph down
      -- The narrow gauges offered everywhere (#966), estimates: 600 mm stock is about 2 m wide (the Ffestiniog's
      -- coaches, Decauville wagons), 762 mm stock up to 2.5 m (India's and Austria's 760 mm coaches).
      ["600mm"] = { width = 2.1, height = 2.9 },
      ["762mm"] = { width = 2.5, height = 3.3 },
    },
    -- Where the railways are built to another gauge (#1151): a game takes the region of its ruleset's
    -- country, else its map's, when it starts. Each kind named is built to that gauge there, still
    -- offered in the one it had and in the region's 'offered'; 'dual_gauge' adds the region's pairs.
    regions = {
      -- Russia and its neighbours, the Baltic states and Mongolia: main lines, metros and trams at 1520 mm
      -- (Moscow's and Saint Petersburg's trams at 1524 mm). Lithuania's Rail Baltica and the Polish border
      -- have dual 1435/1520 mm track.
      russian = {
        countries = { "RU", "UA", "BY", "MD", "KZ", "UZ", "KG", "TJ", "TM", "GE", "AM", "AZ", "EE", "LV", "LT", "MN" },
        light_rail = "russian", metro = "russian", commuter = "russian", heavy = "russian", high_speed = "russian",
        offered = { "finnish" }, dual_gauge = { "russian+standard" },
      },
      -- Poland's broad-gauge line (LHS) and border stations.
      poland = { countries = { "PL" }, offered = { "russian" }, dual_gauge = { "russian+standard" },
        commuter = "standard", heavy = "standard" },
      -- Finland: 1524 mm main lines and Helsinki's metro; Helsinki's trams are metre gauge.
      finnish = {
        countries = { "FI" },
        light_rail = "metre", metro = "finnish", commuter = "finnish", heavy = "finnish", high_speed = "finnish",
        offered = { "russian" },
      },
      -- Italy (#1277): standard-gauge main lines; its narrow lines (Sardinia, Etna's Circumetnea) are 950 mm, not 1000 mm.
      italian = { countries = { "IT" }, commuter = "standard", heavy = "standard", offered = { "950mm" } },
      -- Ireland: 1600 mm main lines; Dublin's Luas is standard gauge.
      irish = { countries = { "IE" }, commuter = "irish", heavy = "irish" },
      -- Brazil: 1600 mm and metre gauge, dual between them; São Paulo's and Rio's first metro lines are 1600 mm.
      brazil = {
        countries = { "BR" },
        metro = "irish", commuter = "irish", heavy = "irish",
        dual_gauge = { "irish+metre" },
      },
      -- Australia: standard gauge across, 1600 mm in Victoria and South Australia, 1067 mm in Queensland.
      australia = { countries = { "AU" }, commuter = "standard", heavy = "standard", offered = { "irish" },
        dual_gauge = { "irish+standard" } },
      -- South Asia and the southern cone: 1676 mm main lines; Kolkata's first metro line and Delhi's first
      -- lines are 1676 mm, the newer metros standard gauge.
      indian = {
        countries = { "IN", "PK", "BD", "LK", "AR", "CL" },
        commuter = "indian", heavy = "indian", metro = "standard",
        offered = { "indian" },
      },
      -- Regions that keep their gauges and have only a loading gauge of their own (#966), above in 'loading_gauges'.
      british = { countries = { "GB", "UK" } },
      north_american = { countries = { "US", "CA", "MX" } },
      japanese = { countries = { "JP" } },
      -- Spain: Iberian main lines, standard-gauge high speed, the older 1672 mm (Barcelona's metro line 1)
      -- and metre gauge in the north, with dual Iberian and metre-gauge track.
      spain = {
        countries = { "ES" },
        commuter = "iberian", heavy = "iberian", high_speed = "standard", metro = "standard",
        offered = { "iberian-old" }, dual_gauge = { "iberian+metre" },
      },
    },
    dual_gauge_premium = 1.5,
    third_rail_max_speed = 160,
    narrow_gauge_max_speed = 100, narrow_gauge_min_radius = 60,   -- metre gauge: slower, tighter curves
    -- Heaviest axle rolling stock may carry, tonnes, by the country or region
    -- its package is made for: North America's heavy-haul lines take 32.5 t
    -- (286 000 lb cars), Europe's main lines 25 t (line class E); elsewhere
    -- the default. A package names its place with country = "US" in its
    -- manifest.
    axle_loads = {
      default = 25,
      north_america = { tonnes = 32.5, countries = { "US", "CA", "MX" } },
      europe = { tonnes = 25, countries = {
        "AL", "AT", "BA", "BE", "BG", "CH", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GB", "GR", "HR", "HU",
        "IE", "IS", "IT", "LI", "LT", "LU", "LV", "ME", "MK", "MT", "NL", "NO", "PL", "PT", "RO", "RS", "SE", "SI", "SK",
      } },
    },
    -- Guided tram lines (Translohr, one central guide rail) that OpenStreetMap does not tag as such (#1282): the city
    -- import lays a tram way with a guide rail when it lies within 'radius' km of 'lat', 'lon' and its ref is one of
    -- 'lines', its name has one of 'lines' or 'names' as a word, or its operator is one of 'operators' (who run no
    -- other tram there). A way tagged with a gauge never is one. Padua and Venice-Mestre are tagged guide_rail=centre.
    guided_lines = {
      paris_t5 = { lat = 48.960, lon = 2.374, radius = 4, lines = { "T5" } },
      paris_t6 = { lat = 48.793, lon = 2.231, radius = 8, lines = { "T6" } },
      clermont_ferrand_a = { lat = 45.788, lon = 3.108, radius = 8, lines = { "A" }, operators = { "T2C" } },
      medellin_ayacucho = { lat = 6.243, lon = -75.556, radius = 4, lines = { "T-A" }, names = { "Ayacucho" } },
    },
    -- How freight yards load and unload each cargo kind (#919): seconds a wagon whatever it carries,
    -- and seconds a tonne in it, at a yard worked at the base rate (a slower yard scales both).
    -- Real times, used as they are on the movement clock, like a ship's crane moves and a lorry's
    -- time at a dock; one wagon worked at a time. Other kinds go as general.
    freight_handling = {
      -- Reach stacker or crane, by the box: 20 moves an hour (180 s a move), two 30 t boxes a 60 t wagon.
      -- Reach stackers do about 100 moves in an 8 h shift (CleanTechnica, 1 Oct 2026, battery-electric
      -- reach stackers in ports); terminal equipment 30 to 40 moves an hour with reshuffles (Rodrigue,
      -- The Geography of Transport Systems, intermodal terminals). 20 between them is an estimate.
      container = { wagon_s = 0, per_tonne_s = 6 },
      -- By gravity through a track hopper: 5 to 6 cars an hour, about 500 t an hour, at a single-hopper
      -- aggregate site (Superior Industries, "From Train to Truck"). A grab is slower: no rate found.
      bulk = { wagon_s = 0, per_tonne_s = 7.2 },
      -- By pump: rail tank pumps give 14.7 to 78 m3 an hour (a pump maker's catalogue); 78 m3 an hour
      -- of 0.85 t/m3 is 66 t an hour. Hoses on and off, 15 minutes: an estimate. A 60 t car takes about
      -- 70 minutes, as 18 cars taking over 25 hours (GATX TankTrain, Progressive Railroading, 19 Jul 2001).
      liquid = { wagon_s = 900, per_tonne_s = 54.3 },
      -- Covered goods by forklift: 26 pallets in 30 to 60 minutes (truck loading guides), about 104 s a
      -- pallet of 0.9 t. Doors and dock plate, 5 minutes: an estimate.
      general = { wagon_s = 300, per_tonne_s = 115 },
      -- Cars driven on and off, ramps placed, each wheel strapped down (Union Pacific on autoracks).
      -- No rate found: about 2 minutes a 1.5 t car and 15 minutes a wagon for the ramps are estimates.
      vehicles = { wagon_s = 900, per_tonne_s = 80 },
      -- Logs and sawn timber by grapple loader (#939). No rail rate found: a forestry crane's loading
      -- cycle takes 23.7 s (Silva Fennica, forwarder studies); at a railhead the swing is longer, so
      -- about a minute a grab of 2 t, and 10 minutes a wagon for the stanchions, straps and check,
      -- are estimates: a 63 t stanchion wagon in about 40 minutes.
      timber = { wagon_s = 600, per_tonne_s = 30 },
    },
    light_rail = { gauge = "standard", overhead = { "750V DC", "1.5kV DC", "600V DC" } },  -- 600 V: older tram networks (#932)
    metro = { gauge = "standard", other_gauges = { "iberian" }, third_rail = { "750V DC", "1.5kV DC" }, overhead = { "1.5kV DC", "750V DC" } },
    -- Main lines at 25 kV 60 Hz, the north-east corridor's older 12.5 kV 60 Hz and 12 kV 25 Hz too, hung
    -- from the corridor's portal bridges (#967, core.europe-catenary/us-bridge-*); diesel elsewhere.
    commuter = { gauge = "standard", overhead = { "25kV 60Hz", "12.5kV 60Hz", "12kV 25Hz" }, catenary = "us-bridge" },
    heavy = { gauge = "standard", overhead = { "25kV 60Hz", "12.5kV 60Hz", "12kV 25Hz" }, catenary = "us-bridge" },
    high_speed = { gauge = "standard", overhead = { "25kV 60Hz", "12.5kV 60Hz", "12kV 25Hz" }, catenary = "us-bridge" },
  },

  -- Tunnels (docs/TUNNELS.md): limits, safety equipment, fit-out prices in
  -- euros, power in kW, speeds in km/h. Defaults follow the EU road tunnel
  -- directive 2004/54/EC and the rail tunnel TSI; left out keeps the default.
  tunnels = {
    road_max_grade = 0.05, road_short_max_grade = 0.07, road_short_ramp_length = 300,   -- a short ramp, as of a city underpass, may be steeper (#1763)
    single_bore_two_way_max_length = 10000,   -- longer two-way roads need twin bores
    single_bore_max_lanes_each_way = 1,
    lighting_from = 100,
    mechanical_ventilation_from = 500, jet_fan_spacing = 120,
    ventilation_shaft_from = 4000, ventilation_shaft_spacing = 3000,
    emergency_exits_from = 500, emergency_exit_spacing = 500,
    emergency_station_spacing = 150,
    lay_by_from = 1500, lay_by_spacing = 1000,
    immersed_tube_cover = 1.5, subsea_rock_cover = 25,
    one_way_speed_limit = 100, two_way_speed_limit = 80,
  },

  -- Car parks, bus depots and stops: building and running costs in euros
  -- (running costs a year), and what a car pays an hour to park.
  transport_facilities = {
    surface_parking = { cost_per_space = 2500, upkeep_per_space = 100 },
    parking_garage = { cost_per_space = 20000, upkeep_per_space = 400 },
    underground_parking = { cost_per_space = 30000, deeper_level_premium = 0.15, upkeep_per_space = 600 },
    bus_depot = { cost_per_bay = 200000, upkeep_per_bay = 6000 },
    bus_garage = { cost_per_bay = 100000, upkeep_per_bay = 4000 },   -- a town's first bus lines: ten bays, no big workshop (#884)
    tram_depot = { cost_per_bay = 1500000, upkeep_per_bay = 25000 },   -- track, wires, substation and workshop share per tram
    tram_depot_small = { cost_per_bay = 400000, upkeep_per_bay = 12000 },   -- four trams: a short shed, one substation (#884)
    bus_stop = { cost = 2000, upkeep = 150 },
    bus_shelter = { cost = 12000, upkeep = 600 },
    bus_layby = { cost = 45000, upkeep = 900 },          -- a shelter, the kerb built out round a lay-by
    bus_interchange = { cost = 600000, upkeep = 15000 },  -- three off-street bays under one canopy
    parking_fee_per_hour = 1.00,
    street_parking_fee_per_hour = 0,
    charging_fee_per_kwh = 0.35,        -- municipal kerb chargers, AC (7.4 and 22 kW)
    fast_charging_fee_per_kwh = 0.55,   -- DC (50 and 150 kW)
    ev_share = 0.10,                    -- private cars that are electric
    home_charger_share = 0.60,       -- electric cars with a wallbox at home
    work_charger_share = 0.25,       -- ... and a charger at work
  },

  -- Station staff (#1519): 40 hours a week, less about four weeks of holidays, leave and sickness (estimates).
  station_staff = { fte_hours = 1850, regions = { canada = { countries = { "CA" }, fte_hours = 1800 } } },

  -- Roads: what building, keeping and removing them costs, in euros. Left
  -- out: the game's European defaults (docs/RULESETS.md lists every field).
  -- Who owns each kind of road is the owner of its class in traffic.road_classes:
  -- only the owner builds, changes or removes it, and pays.
  road_costs = {
    demolition = { refund_days = 1, refund = 1.0, later_refund = 0, cost = 0.05 },
    -- Natural woodland cleared with the state's permit: the replanting fee a hectare, in euros, and the most
    -- quality-of-life points a household loses to woods cleared next to it while they regrow.
    woodland = { replanting_per_ha = 3000, wellbeing = 4 },
  },

  -- Road code ---------------------------------------------------------------
  -- Follows Portugal (see core.rules-portugal), the game's reference country.
  traffic = {
    sides = { road = "right", heavy_rail = "left", light_rail = "right", tram = "right", metro = "right" },
    junction_priority = "right",
    roundabout_priority = "circulating",
    turn_on_red = "where_signed",
    pedestrian_priority_at_crossings = true,
    min_driving_age = 18,
    blood_alcohol_limit = 0.5,         -- grams per litre
    -- Share of drivers who ride a motorcycle or moped instead of a car (#926), by the ruleset's
    -- country, or for this ruleset (which has none) the map's. Estimates from the registered fleets,
    -- rounded and taken a little lower for trips (motorcycles ride shorter ones): Vietnam has about
    -- 13 motorcycles to each car and Indonesia about 6 (national registries, early 2020s); two-wheelers
    -- are about three quarters of India's vehicles (MoRTH) and half of Thailand's; Taiwan has about two
    -- scooters to each car; Italy, Spain and Greece one to every 4 to 7 cars; elsewhere about one in a hundred.
    motorcycle_share = {
      default = 0.01,
      south_east_asia = { share = 0.8, countries = { "VN", "KH", "LA", "ID" } },
      south_east_asia_mixed = { share = 0.5, countries = { "TH", "MY", "PH", "MM", "TL" } },
      south_asia = { share = 0.6, countries = { "IN", "PK", "BD", "NP", "LK", "BT" } },
      taiwan = { share = 0.6, countries = { "TW" } },
      southern_europe = { share = 0.05, countries = { "IT", "ES", "GR", "CY", "MT", "PT" } },
    },
    -- Motorcycles (#935): their own bays and car bays, no bus lanes, and no filtering between lanes, which
    -- most states and provinces forbid (California allows it; rules by state are not modelled).
    motorcycles_in_bus_lanes = false,
    motorcycle_parking = "car_bays",
    motorcycle_filtering = "none",
    novice_blood_alcohol_limit = 0.2,
    -- Share of a day's trips on the road in its busiest hour (#1949, #1783; see core.rules). No source read yet for either figure:
    -- cars, one in ten, are a round guess the game does not read yet; lorries, all of them until wear, noise and tolls count what a vehicle stands for.
    busy_hour_share = { cars = 0.1, lorries = 1.0 },
    -- Tram signal heads (#1259), by the ruleset's country, or for this ruleset (which has none) the
    -- map's: "bars" (white bars on black: horizontal stop, upright go, leaning left or right, a dot
    -- before a stop; Germany's BOStrab F signals, France's R17, most of Europe), "bars_north_america"
    -- (MUTCD 2009 Figure 8C-3: lunar white bars, the upright one flashing before a stop), "arrows"
    -- (Japan: yellow arrows under the car signal), "four_lights" (four white lights as a T, Russian
    -- traffic rules 6.8), "t_lights" (#1297: a letter T, red, yellow or white; Australian Road Rules 274
    -- to 278) or "car_heads" (no tram heads: trams obey the car signals).
    tram_signals = {
      default = "bars",
      north_america = { style = "bars_north_america", countries = { "US", "CA" } },
      japan = { style = "arrows", countries = { "JP" } },
      australasia = { style = "t_lights", countries = { "AU", "NZ" } },
      four_lights = {
        style = "four_lights",
        countries = { "RU", "BY", "UA", "MD", "KZ", "UZ", "KG", "TJ", "TM", "GE", "AM", "AZ", "LV", "LT", "EE" },
      },
    },
    -- Tightest curve per design speed (km/h = metres).
    min_curve_radius = { [30] = 25, [40] = 55, [50] = 85, [60] = 130, [70] = 180, [80] = 240, [90] = 320, [100] = 420, [120] = 700 },
    road_classes = {
      { id = "local",      name = "Local street",   owner = "municipality", urban = true, game_class = "local", speed_limit = 50,  design_speed = 40,  max_grade = 0.12 },
      { id = "avenue",     name = "Avenue",         owner = "municipality", urban = true, game_class = "arterial", speed_limit = 50,  design_speed = 60,  max_grade = 0.08 },
      { id = "municipal",  name = "Municipal road", owner = "municipality", game_class = "rural", speed_limit = 90,  heavy_speed_limit = 80, design_speed = 70,  max_grade = 0.08 },
      { id = "national",   name = "National road",  owner = "state",        game_class = "trunk", speed_limit = 90,  heavy_speed_limit = 80, design_speed = 90,  max_grade = 0.07,
        link_max_grade = 0.08, link_design_speed = 50 },   -- its slip roads (#1244)
      { id = "expressway", name = "Expressway",     owner = "state",        speed_limit = 100, heavy_speed_limit = 80, design_speed = 100, max_grade = 0.05 },
      { id = "motorway",   name = "Motorway",       owner = "state",        game_class = "motorway",        speed_limit = 120, heavy_speed_limit = 90, design_speed = 120, max_grade = 0.04, min_clearance = 5.0,
        link_max_grade = 0.07, link_design_speed = 60 },   -- its slip roads (#1244): steeper and slower than the road
    },
  },
  -- Aerodrome rules (issues #1415, #1445; docs/AVIATION.md "The rules"): ICAO's defaults hold where nothing is set. The region of the
  -- ruleset's country applies, or the map's when the ruleset has none. Values marked [E] are estimates.
  aerodrome_rules = {
    regions = {
      -- The United States: the FAA's AC 150/5300-13B (Change 1, 2024) unless another source is named. Parallel runways keep
      -- ICAO's spacing here too (decision AC11).
      us = {
        countries = { "US" },
        resa_preferred_m = 245,                 -- the runway safety area reaches 1 000 ft past the end (Tables G-9 to G-12): 305 m less the 60 m strip
        crosswind_long_kt = 16,                 -- C/D-III, the common airliners (Table G-9; 20 kt for group VI, Table G-12)
        taxiway_separation_limit_share = 0.7,   -- 400 ft (122 m) for groups III to V against ICAO's 158 to 172.5 m [E, the share]
        stand_slope_min_pct = 0.5,              -- drainage, 5.9.1
        max_gradient_pct = 1.5, gradient_limit_pct = 1.5, end_gradient_pct = 0.8,   -- groups C to E: 1.5 %, 0.8 % in the end quarters (3.16.1)
        taxiway_gradient_small_pct = 2,         -- 1.5 %, and 2 % where only planes up to 30 000 lb taxi (4.14.1)
        fire_limit_s = 180, fire_to_midpoint = true,   -- 14 CFR 139.319(h): 3 minutes to the middle of the farthest air-carrier runway
        fuel = { public_distance_m = 30.5 },    -- 100 ft from places of public assembly (a state's fuel-storage rule)
        heliport = { class1 = 1 },              -- no performance classes in US rules: the operator decides, so it only warns
        atc = { control_zone_m = 7800, control_zone_top_m = 762 },   -- Class D: about 4.2 NM, to 2 500 ft (FAA JO 7400.2, chapter 17 section 2)
      },
    },
    noise = {
      regions = {
        -- 14 CFR 150, Appendix A: DNL (nights from 22:00 to 07:00 weigh 10 dB, no evening); homes are compatible below 65 dB, so no warning.
        us = { countries = { "US" }, metric_dnl = true, evening_penalty_db = 0, evening_from_h = 22, night_from_h = 22, zone_warn_db = 0 },
      },
    },
    seaplane = {
      regions = {
        us = { countries = { "US" }, width_limit_m = 61 },   -- 200 ft (FAA AC 150/5395-1B)
      },
    },
  },

  -- Public holidays: the eleven of the United States' federal government (5 U.S.C. 6103), each kept on the
  -- nearest working day when it falls on a weekend. States and firms keep fewer or others.
  public_holidays = {
    { name = "New Year's Day", date = "01-01", substitute = "nearest_weekday" },
    { name = "Martin Luther King Jr. Day", month = 1, weekday = "monday", week = 3 },
    { name = "Presidents' Day", month = 2, weekday = "monday", week = 3 },
    { name = "Memorial Day", month = 5, weekday = "monday", week = -1 },
    { name = "Juneteenth", date = "06-19", substitute = "nearest_weekday" },
    { name = "Independence Day", date = "07-04", festival = true, substitute = "nearest_weekday" },
    { name = "Labour Day", month = 9, weekday = "monday", week = 1 },
    { name = "Columbus Day", month = 10, weekday = "monday", week = 2 },
    { name = "Veterans Day", date = "11-11", substitute = "nearest_weekday" },
    { name = "Thanksgiving", month = 11, weekday = "thursday", week = 4 },
    { name = "Christmas Day", date = "12-25", substitute = "nearest_weekday" },
  },
}
