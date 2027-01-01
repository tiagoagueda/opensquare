-- Default ruleset: a generic municipality that runs every city service and
-- sets every tax itself, within wide limits. Good for sandbox games; the
-- Portugal ruleset (package core.rules-portugal) is the realistic option.
--
-- Units: rates are fractions (0.004 = 0.4 %), money in euros, lengths in
-- metres, speeds in km/h, grades as fractions (0.08 = 8 %). The game turns
-- every number into fixed point once, when the ruleset loads.
-- The full format is in docs/RULESETS.md.

return {
  id = "default",
  name = "Default rules",
  description = "The municipality runs every service and sets every tax. Motorways, heavy rail and the very-high-voltage grid belong to the state.",

  -- The hierarchy: a mayor and a team of department heads (the co-op
  -- roles). See governance/generic.lua in this package.
  governance = "generic",
  -- The challenges the state offers (issue #651, docs/RULESETS.md "Challenges").
  challenges = "challenges/default.lua",

  -- Elections ------------------------------------------------------------
  -- One municipal assembly, elected every four years by D'Hondt; the head
  -- of the largest list becomes mayor.
  elections = {
    term_years = 4,
    window = { from = { month = 10, day = 1 }, to = { month = 10, day = 7 } },
    weekday = "sunday",
    mayor_from = "assembly",
    -- The region's head (governance: regional_president) is elected by the
    -- voters of every town of the game, by their residents (issue #1409,
    -- docs/RULESETS.md "Regional elections"). Leave it out and a seat above
    -- the town lasts the game.
    region = { term_years = 5, month = 5, day = 1, counted_by = "residents" },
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

  -- A proposal that was turned down (by a vote, the mayor, the state or a
  -- court) cannot be put forward again for this many months; after a
  -- referendum said no, longer (issue #1789). 0: at once.
  proposals = { retry_months = 6, referendum_retry_months = 12 },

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

  -- The state's yearly transfers rise and fall with the national
  -- government's economic line, 9 % either way at most, from January after
  -- it takes office. Leave it out where a law fixes them by a formula.
  government_sets_transfers = true,

  -- The share of the electors who must vote for a local referendum's yes to
  -- count, such as 0.5. Left out: no minimum.
  -- referendum_min_turnout = 0.5,

  -- Taxes ------------------------------------------------------------------
  -- Every tax is local. The municipality picks the rate inside the range.
  -- The owner of a rented home bears its property tax, unless a tax says
  -- rented_home_payer = "shared" (half each) or "resident".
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

  -- Zone types of the land-use plan. Groups: residential, commercial,
  -- industrial, mixed, agricultural, natural, protected.
  --
  -- Each zone carries real planning rules (in the spirit of a French PLU):
  --   plan               land-use plan classes it may be painted on (default: its group's)
  --   max_height_m       ground to the top of the roof
  --   max_floor_area_ratio  floor area above ground per plot area
  --   max_site_coverage  share of the plot the building may cover
  --   setbacks_m         gaps to the street (front), the neighbours (side) and the back
  --   plot_m             sizes of generated plots along the street
  --   uses               shares of floor area per use: housing, shops, offices,
  --                      industry, farming. A number is a maximum; { min, max } both.
  --                      Zones are not exclusive: homes may have shops below.
  --   main_use           the use the zone is for (default: the one with the largest maximum)
  --   icon, colour       Lucide pictogram name and map colour for the zoning tool
  --   parking            spaces required per home and per 100 m2 of each use
  -- Short forms other rulesets use: front_setback_m, other_use_share (share
  -- the other uses may take) and parking_per_100m2 (spaces per 100 m2 of any use).
  land_use_classes = {
    { id = "residential_low", name = "Houses", group = "residential", icon = "house", colour = "#9be07a",
      other_use_share = 0.05, front_setback_m = 5, parking_per_100m2 = 1,  -- short summary for systems that read only these
      max_height_m = 10, max_floor_area_ratio = 0.6, max_site_coverage = 0.4,
      setbacks_m = { front = 5, side = 3, rear = 6 },
      plot_m = { min_frontage = 12, max_frontage = 20, min_depth = 25, max_depth = 40 },
      main_use = "housing",
      uses = { housing = { min = 0.85, max = 1 }, shops = 0.15, offices = 0.1 },
      parking = { per_home = 1.5, per_100m2_shops = 2, per_100m2_offices = 1.5 } },

    { id = "residential_medium", name = "Terraces and low flats", group = "residential", icon = "building", colour = "#5cbf4a",
      other_use_share = 0.1, front_setback_m = 3, parking_per_100m2 = 0.8,  -- short summary for systems that read only these
      max_height_m = 20, max_floor_area_ratio = 1.5, max_site_coverage = 0.6,
      setbacks_m = { front = 3, side = 0, rear = 5 },
      plot_m = { min_frontage = 8, max_frontage = 16, min_depth = 20, max_depth = 35 },
      main_use = "housing",
      uses = { housing = { min = 0.7, max = 1 }, shops = 0.3, offices = 0.15 },
      parking = { per_home = 1, per_100m2_shops = 2, per_100m2_offices = 1.5 } },

    { id = "residential_high", name = "Apartment blocks", group = "residential", icon = "building-2", colour = "#2f8f2a",
      other_use_share = 0.15, front_setback_m = 3, parking_per_100m2 = 0.8,  -- short summary for systems that read only these
      max_height_m = 60, max_floor_area_ratio = 3.0, max_site_coverage = 0.5,
      setbacks_m = { front = 3, side = 5, rear = 8 },
      plot_m = { min_frontage = 25, max_frontage = 50, min_depth = 30, max_depth = 50 },
      main_use = "housing",
      uses = { housing = { min = 0.7, max = 1 }, shops = 0.3, offices = 0.2 },
      parking = { per_home = 1.2, per_100m2_shops = 2, per_100m2_offices = 1.5 } },

    { id = "mixed_centre", name = "Town centre", group = "mixed", icon = "blocks", colour = "#c878d2", plan = { "residential", "commercial" },
      other_use_share = 0.5, parking_per_100m2 = 0.3,  -- short summary for systems that read only these
      max_height_m = 35, max_floor_area_ratio = 3.0, max_site_coverage = 0.8,
      setbacks_m = { front = 0, side = 0, rear = 4 },
      plot_m = { min_frontage = 8, max_frontage = 20, min_depth = 15, max_depth = 35 },
      main_use = "housing",
      uses = { housing = 0.9, shops = 0.6, offices = 0.6 },
      parking = { per_home = 0.5, per_100m2_shops = 1, per_100m2_offices = 1 } },

    { id = "commercial", name = "Shops and offices", group = "commercial", icon = "store", colour = "#5082e6",
      other_use_share = 0.2, front_setback_m = 3, parking_per_100m2 = 2,  -- short summary for systems that read only these
      max_height_m = 25, max_floor_area_ratio = 2.0, max_site_coverage = 0.7,
      setbacks_m = { front = 3, side = 0, rear = 3 },
      plot_m = { min_frontage = 15, max_frontage = 40, min_depth = 25, max_depth = 50 },
      main_use = "shops",
      uses = { shops = 1, offices = 1, housing = 0.2 },
      parking = { per_home = 1, per_100m2_shops = 3, per_100m2_offices = 2 } },

    { id = "industrial_light", name = "Light industry", group = "industrial", icon = "warehouse", colour = "#e6c83c",
      other_use_share = 0.1, front_setback_m = 10, parking_per_100m2 = 1,  -- short summary for systems that read only these
      max_height_m = 20, max_floor_area_ratio = 1.0, max_site_coverage = 0.6, max_pollution_class = 1,
      setbacks_m = { front = 10, side = 5, rear = 5 },
      plot_m = { min_frontage = 30, max_frontage = 60, min_depth = 40, max_depth = 80 },
      main_use = "industry",
      uses = { industry = { min = 0.6, max = 1 }, offices = 0.3, shops = 0.1 },
      parking = { per_100m2_industry = 0.5, per_100m2_offices = 1.5, per_100m2_shops = 2 } },

    { id = "industrial_heavy", name = "Heavy industry", group = "industrial", icon = "factory", colour = "#c8742a",
      front_setback_m = 15, parking_per_100m2 = 0.5,  -- short summary for systems that read only these
      max_height_m = 45, max_floor_area_ratio = 0.8, max_site_coverage = 0.6, max_pollution_class = 3,
      setbacks_m = { front = 15, side = 10, rear = 10 },
      plot_m = { min_frontage = 50, max_frontage = 120, min_depth = 60, max_depth = 150 },
      main_use = "industry",
      uses = { industry = { min = 0.9, max = 1 }, offices = 0.1 },
      parking = { per_100m2_industry = 0.3, per_100m2_offices = 1.5 } },

    { id = "agricultural", name = "Farmland", group = "agricultural", icon = "tractor", colour = "#cdbe78",
      max_height_m = 10, max_floor_area_ratio = 0.05, max_site_coverage = 0.05, max_pollution_class = 1,  -- livestock farms (issue #432)
      setbacks_m = { front = 10, side = 10, rear = 10 },
      plot_m = { min_frontage = 40, max_frontage = 100, min_depth = 80, max_depth = 200 },
      main_use = "farming",
      uses = { farming = { min = 0.6, max = 1 }, housing = 0.4 },
      parking = { per_home = 2 } },

    { id = "natural",   name = "Natural area",   group = "natural",   icon = "trees" },
    { id = "protected", name = "Nature reserve", group = "protected", icon = "leaf" },

    -- High-rise zones (#962, wave 15), after the others so saved zoning keeps its numbers:
    -- residential towers up to 200 m (about 60 storeys) and a business district of office,
    -- hotel and mixed towers up to 350 m, on big plots, with little parking per floor.
    { id = "residential_tower", name = "Residential towers", group = "residential", icon = "building-2", colour = "#1d6b1a",
      other_use_share = 0.2, front_setback_m = 6, parking_per_100m2 = 0.5,  -- short summary for systems that read only these
      max_height_m = 200, max_floor_area_ratio = 10.0, max_site_coverage = 0.5,
      setbacks_m = { front = 6, side = 8, rear = 10 },
      plot_m = { min_frontage = 40, max_frontage = 80, min_depth = 40, max_depth = 80 },
      main_use = "housing",
      uses = { housing = { min = 0.7, max = 1 }, shops = 0.3, offices = 0.2 },
      parking = { per_home = 0.8, per_100m2_shops = 1.5, per_100m2_offices = 1 } },

    { id = "business_district", name = "Business district", group = "commercial", icon = "briefcase", colour = "#2c4fb0",
      other_use_share = 0.5, front_setback_m = 5, parking_per_100m2 = 0.5,  -- short summary for systems that read only these
      max_height_m = 350, max_floor_area_ratio = 15.0, max_site_coverage = 0.7,
      setbacks_m = { front = 5, side = 5, rear = 8 },
      plot_m = { min_frontage = 40, max_frontage = 90, min_depth = 40, max_depth = 90 },
      main_use = "offices",
      uses = { offices = 1, shops = 1, housing = 0.5 },
      parking = { per_home = 0.5, per_100m2_shops = 1, per_100m2_offices = 0.5 } },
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

  -- A private telecom operator (the governance file's telecom_operator:private,
  -- docs/RULESETS.md): what customers are used to paying a month and how many
  -- subscribe at that price, and what each subscriber costs it a month.
  telecom_operator = {
    fibre_price = 30, mobile_price = 12, max_price = 3,        -- it may charge up to three times as much
    fibre_take_up = 0.6, mobile_take_up = 0.9, price_sensitivity = 0.8,
    phones_per_home = 2, mobile_speed = 0.1, slow_take_up = 0.4,
    backbone_per_line = 4, backbone_per_mobile = 1, staff_per_subscriber = 3,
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
      iberian = { width = 3.2, height = 5.2 },   -- Spanish and Portuguese bodies are 3.0 to 3.1 m wide (#966)
      -- Standard gauge has one loading gauge in each of these regions (#966): none elsewhere, where any body runs. Heights
      -- count a raised pantograph, as the models' do. Britain's is the smaller (W6 to W12 stock is 2.8 m wide), North
      -- America's the larger (AAR Plate H and above), and Japan's cape gauge narrower than its Shinkansen.
      ["standard@british"] = { width = 2.9, height = 4.7 },
      ["standard@north_american"] = { width = 3.4, height = 6.1 },
      ["standard@japanese"] = { width = 3.4, height = 4.5 },
      ["cape@japanese"] = { width = 3.0, height = 4.9 },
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
      australia = { countries = { "AU" }, commuter = "standard", heavy = "standard", offered = { "irish", "cape" },
        dual_gauge = { "irish+standard" } },
      -- Oceania (#974): New Zealand's main lines and suburban lines are 1067 mm; Fiji's cane lines are narrower and the Pacific has little rail.
      new_zealand = { countries = { "NZ" }, commuter = "cape", heavy = "cape", offered = { "standard" } },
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
      -- East Asia (#969): Japan's JR and private commuter and main lines are cape gauge (1067 mm), its
      -- Shinkansen, most metros and some private lines standard gauge; Taiwan's main lines are cape gauge,
      -- its high-speed line and metros standard gauge. China, Korea and Hong Kong build standard gauge.
      japanese = { countries = { "JP" }, commuter = "cape", heavy = "cape" },
      taiwan = { countries = { "TW" }, commuter = "cape", heavy = "cape", high_speed = "standard" },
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
    commuter = { gauge = "standard", overhead = { "25kV 50Hz", "15kV 16.7Hz", "3kV DC", "1.5kV DC" } },
    heavy = { gauge = "standard", overhead = { "25kV 50Hz", "15kV 16.7Hz", "3kV DC", "1.5kV DC" } },
    high_speed = { gauge = "standard", other_gauges = { "iberian" }, overhead = { "25kV 50Hz", "15kV 16.7Hz" } },
  },

  -- Tunnels (docs/TUNNELS.md): limits, safety equipment, fit-out prices in
  -- euros, power in kW, speeds in km/h. Defaults follow the EU road tunnel
  -- directive 2004/54/EC and the rail tunnel TSI; left out keeps the default.
  tunnels = {
    road_max_grade = 0.05,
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

  -- Roads: what building, keeping and removing them costs, in euros. Left
  -- out: the game's European defaults (docs/RULESETS.md lists every field).
  -- Who owns each kind of road is the owner of its class in traffic.road_classes:
  -- only the owner builds, changes or removes it, and pays.
  road_costs = {
    demolition = { refund_days = 1, refund = 1.0, later_refund = 0, cost = 0.05 },
    -- What operators pay for energy (#1373), in euros: one traction electricity price a kWh for every vehicle,
    -- station and depot on batteries, wires or a third rail, and diesel a litre for rail (excise-exempt) and for road.
    -- European fleet prices of 2024 without VAT (Bundesnetzagentur, CER, Eurostat; docs/RULESETS.md).
    energy = { electricity = 0.14, rail_diesel = 1.10, road_diesel = 1.40 },
    -- Natural woodland cleared with the state's permit: the replanting fee a hectare, in euros, and the most
    -- quality-of-life points a household loses to woods cleared next to it while they regrow.
    woodland = { replanting_per_ha = 3000, wellbeing = 4 },
  },

  -- Platforms (#1346, #1384; docs/RULESETS.md "Platforms") ---------------------
  -- Limits of drawn platforms per kind: the preferred value warns, the limit refuses. Radii and widths
  -- in metres, grades as fractions (0.01 = 10 per mille), cant and heights in millimetres, speeds in
  -- km/h, times in seconds. These are the general values (the #1346 research and decisions); a region
  -- below changes single fields for its countries, and may inherit another region. The game takes the
  -- region of its railway country. Regional rules are new-build rules: existing, imported and old
  -- platforms keep what they have. Fields left out keep the game's own values.
  platforms = {
    -- Width of main-line, commuter and high-speed platforms: danger zone + walkway (EU formula, A9);
    -- where no rule sets the danger zone it is 0.6 m. Other kinds use their own widths.
    danger_zone = 0.6,
    danger_zone_mixed = 0.6,
    walkway = 1.6, end_walkway = 0.9,
    merge_distance = 50,                 -- a platform drawn this close to another joins its station (A2)
    -- A platform drawn on tunnel track brings a cut-and-cover box (#1390): box_depth is its height from the
    -- base slab to the roof (platform level, a concourse, the slabs), box_extra_width what it adds across
    -- beside the platform (the track, the gap, the walls); the box runs 15 m past each platform end.
    -- Estimates; kinds that set none take 12 m and 7 m.
    bus = { straight = "preferred", min_radius = 60, preferred_max_grade = 0.03, max_grade = 0.08,
            min_width_side = 2.0, preferred_width_side = 3.0, min_width_island = 2.0, preferred_width_island = 3.0,
            heights = { 180, 160, 220, 125 }, boarding = "ramp", ramp_min_kerb = 100 },
    articulated_bus = { straight = "preferred", min_radius = 80, preferred_max_grade = 0.03, max_grade = 0.08 },
    coach = { straight = "preferred", min_radius = 60, heights = { 150 }, boarding = "lift" },
    brt = { preferred_min_radius = 120, min_radius = 80, preferred_max_grade = 0.02, max_grade = 0.06, parking_max_grade = 0.005,
            min_width_island = 3.0, preferred_width_island = 5.0, heights = { 350, 900 } },
    tram = { straight = "preferred", min_radius = 80, preferred_max_grade = 0.03, max_grade = 0.08, parking_max_grade = 0.003, max_cant = 50,
             min_width_side = 2.0, preferred_width_side = 3.0, min_width_island = 3.0, preferred_width_island = 4.8,
             heights = { 300, 250, 350, 200 }, box_depth = 11, box_extra_width = 6 },
    guided_tram = { straight = "preferred", min_radius = 80, preferred_max_grade = 0.03, max_grade = 0.08, heights = { 300, 250, 350, 200 } },
    light_rail = { preferred_min_radius = 600, min_radius = 100, preferred_max_grade = 0.02, max_grade = 0.06, parking_max_grade = 0.003, max_cant = 50,
                   min_width_side = 3.0, preferred_width_side = 4.3, min_width_island = 5.0, preferred_width_island = 5.5,
                   heights = { 300, 350, 900 }, box_depth = 11, box_extra_width = 6 },
    metro = { preferred_min_radius = 600, min_radius = 130, preferred_max_grade = 0.002, max_grade = 0.04, parking_max_grade = 0.003, max_cant = 110,
              min_width_side = 2.0, preferred_width_side = 3.0, min_width_island = 3.0, preferred_width_island = 6.0,
              psd_radius = 1000, heights = { 1100, 1050, 1080, 960, 1135 }, foot_crossings = false, box_depth = 12, box_extra_width = 6 },
    commuter = { preferred_min_radius = 500, min_radius = 160, preferred_max_grade = 0.01, max_grade = 0.04, parking_max_grade = 0.0025, max_cant = 110,
                 eu_formula = true, preferred_width_side = 3.0, preferred_width_island = 6.0, heights = { 760, 550, 1100, 920, 960 },
                 box_depth = 14, box_extra_width = 7.5 },
    heavy = { preferred_min_radius = 500, min_radius = 160, preferred_max_grade = 0.01, max_grade = 0.04, parking_max_grade = 0.0025, max_cant = 110,
              eu_formula = true, preferred_width_side = 3.0, preferred_width_island = 6.0, heights = { 760, 550, 915, 1100, 1250 },
              box_depth = 14, box_extra_width = 7.5 },
    high_speed = { preferred_min_radius = 1000, min_radius = 300, preferred_max_grade = 0.003, max_grade = 0.01, parking_max_grade = 0.0025, max_cant = 110,
                   eu_formula = true, preferred_width_side = 5.0, preferred_width_island = 9.0, heights = { 760, 550, 1250 }, foot_crossings = false,
                   box_depth = 15, box_extra_width = 8 },
    narrow_gauge = { preferred_min_radius = 300, min_radius = 100, max_cant = 100, heights = { 350, 550, 200 } },
    rack = { preferred_min_radius = 300, min_radius = 80, follow_line_grade = true, heights = { 350, 550 } },
    funicular = { follow_line_radius = true, follow_line_grade = true, heights = "vehicle" },
    monorail = { preferred_min_radius = 400, min_radius = 300, preferred_max_grade = 0.005, max_grade = 0.01, heights = "vehicle", foot_crossings = false },
    -- One set for every maglev, the stricter values: level, and 3.4 degrees of cant (about 89 mm).
    maglev = { preferred_min_radius = 1000, min_radius = 400, preferred_max_grade = 0, max_grade = 0, max_cant = 89, heights = "vehicle", foot_crossings = false,
               box_depth = 14, box_extra_width = 8 },
    -- No rule anywhere: estimates copied from high-speed maglev.
    vacuum_tube = { preferred_min_radius = 1000, min_radius = 400, preferred_max_grade = 0.003, max_grade = 0.005, max_cant = 89, heights = "vehicle", foot_crossings = false,
                    box_depth = 14, box_extra_width = 8 },
    -- Level boarding: the step up or down and the gap across that still count (EU values for every region
    -- that sets none); the train's crew put out a ramp at stations without staff, in every region (X9),
    -- and each assisted boarding adds a minute at its door (X14).
    step_free = { vertical = 50, horizontal = 75, level_min_radius = 1000, onboard_assist = true, assist_seconds = 60, share = 0.05,
                  luggage_share = 0.08, luggage_stairs = 2 }, -- riders with luggage or prams: stairs take twice as long, escalators are stood on (#1520, estimates)
    -- People's level crossings: refused above 160 km/h; at least 20 s of warning (25 s with gates), never
    -- less than the walk across at 1.0 m/s (0.8 m/s at a step-free station) plus 2 s.
    foot_crossing = { max_speed = 160, warning_min = 20, preferred_warning = 20, warning_min_gates = 25, walk_speed = 1.0, walk_speed_step_free = 0.8, margin = 2 },
    ramp = { max_grade = 1 / 12, preferred_max_grade = 0.05, end_max_grade = 0.125, landing_every = 10, landing_length = 1.5 },
    -- Stairs from their rise (150 mm steps, 300 mm goings, 16 to a flight), 2.5 m free at each end.
    stairs = { step_rise = 0.15, step_going = 0.30, steps_per_flight = 16, landing_length = 1.6, end_clear = 2.5,
               deck_depth = 0.9, underpass_headroom = 2.5, underpass_slab = 1.3 },
    -- Waiting space (Network Rail): 0.93 m2 a person no effect, 0.45 slower, 0.28 full; 35 % of the people
    -- on the busiest 25 % of the platform.
    crowding = { comfortable = 0.93, slow = 0.45, full = 0.28, busy_share = 0.35, busy_length = 0.25 },
    -- What carries a platform (#1398, A12): on tunnel track a cut-and-cover box while the rails lie no deeper than
    -- cavern_below metres, a mined cavern deeper; in a cutting the slope is cut back for it, refused past max_cut
    -- metres of ground above the rails. Estimates.
    structures = { cavern_below = 30, max_cut = 20 },
    street_stops = { junction_crossing_distance = 30, pedestrian_max_wait = 60, clearance_walk_speed = 1.2, pedestrian_min_green = 7, zebras = false,
                     zebra_max_speed = 30, clear_footway = 1.5, median_min_width = 2.0, berth_gap = 3,
                     -- #1403: a stop keeps 15 m from a junction's stop line (C7); a kerbside ramp 1.5 m wide, the clear footway beside it (C9).
                     -- Regions set their own where a source gives one (#1563; docs/RULESETS.md lists them); these two are estimates.
                     stop_line_distance = 15, ramp_width = 1.5,
                     -- #1562: km/h over the road raised to a kerbside tram stop's platform, as over a speed table (estimate).
                     raised_road_speed = 30 },
    -- Where each mode's fares are checked on a new line (#1549): "gates" (closed: ticket gates at the station,
    -- staffed), "validators" (open: validators at every stop, inspections), "on_board_front" (on board, past the
    -- driver) or "on_board_all" (on board, a validator at every door). The player changes it per line. Evasion: the
    -- share of riders who do not pay under each (estimates from Paris and German proof-of-payment figures); gates
    -- left open at an unstaffed station add 15 % (#1512), a stop without the part its line needs counts unchecked.
    fares = { bus = "on_board_front", trolleybus = "on_board_front", coach = "on_board_front", tram = "on_board_all",
              light_rail = "validators", metro = "gates", commuter = "gates", main_line = "gates", high_speed = "gates",
              rack = "validators", maglev = "gates", vacuum_tube = "gates",
              monorail = "gates", ferry = "gates", cable_car = "gates", funicular = "gates", -- at their stations and piers (#1554)
              evasion_gates = 0.02, evasion_validators = 0.06, evasion_on_board_front = 0.03, evasion_on_board_all = 0.10,
              evasion_unchecked = 0.30, gate_seconds = 4 }, -- seconds at shut gates on the way in (#1520, estimate)

    regions = {
      -- The EU (and the EEA): TSI INF and TSI PRM. The danger zone by passing speed, for passenger-only
      -- lines and lines with freight, from Spain's Orden TMA/135/2023 (the EU rule leaves it to each
      -- country); clear widths are measured from it (TSI PRM 4.2.1.12).
      eu = {
        countries = { "BE", "BG", "HR", "CY", "CZ", "EE", "GR", "HU", "IT", "LV", "LT", "LU", "MT", "RO", "SK", "SI", "NO", "IS", "LI" },
        danger_zone = { [120] = 0.6, [140] = 0.8, [160] = 1.1, [250] = 1.4 },
        danger_zone_mixed = { [90] = 0.6, [100] = 0.8, [140] = 1.0, [160] = 1.1, [250] = 1.4 },
        commuter = { min_radius = 300, clear_large = 1.2, clear_small = 0.8, clear_from_danger_zone = true, heights = { 760, 550 } },
        heavy = { min_radius = 300, clear_large = 1.2, clear_small = 0.8, clear_from_danger_zone = true, heights = { 760, 550 } },
        high_speed = { clear_large = 1.2, clear_small = 0.8, clear_from_danger_zone = true, heights = { 760, 550 } },
        metro = { heights = { 1100 } },
        -- Most of continental Europe's railways are open: validators on the platforms, inspectors on board (#1549).
        fares = { commuter = "validators", main_line = "validators", high_speed = "validators" },
      },
      spain = { countries = { "ES" }, inherits = "eu",
        commuter = { heights = { 680, 760, 550 } }, heavy = { heights = { 760, 550 } }, high_speed = { heights = { 760 } },
        street_stops = { ramp_width = 1.8 },               -- Orden TMA/851/2021 (#1563)
        fares = { commuter = "gates" } },                  -- Cercanias stations have gates
      portugal = { countries = { "PT" }, inherits = "eu",
        commuter = { heights = { 900, 685, 1100 } }, heavy = { heights = { 685, 900, 760 } }, high_speed = { heights = { 760 } },
        street_stops = { ramp_width = 1.2 },               -- Decreto-Lei 163/2006 (#1563)
        fares = { commuter = "gates" } },                  -- Lisbon's suburban lines have gates; Metro do Porto is light rail
      france = { countries = { "FR" }, inherits = "eu",
        commuter = { heights = { 920, 550 } }, heavy = { heights = { 550 } }, high_speed = { heights = { 550 } },
        street_stops = { ramp_width = 1.4 },               -- the clear path of the arrete of 15 January 2007 (#1563)
        fares = { commuter = "gates" } },                  -- RER and Transilien; Paris buses and trams validate on board
      -- EBO and DB Ril 813: 2.75 m side platforms, 2.5 per mille where trains stand; Karlsruhe's 6 % for bus stops.
      germany = { countries = { "DE" }, inherits = "eu",
        commuter = { preferred_max_grade = 0.0025, preferred_width_side = 2.75, heights = { 960, 760, 550 } },
        heavy = { preferred_max_grade = 0.0025, preferred_width_side = 2.75, heights = { 760, 550 } },
        high_speed = { heights = { 760 } }, metro = { heights = { 960 } }, light_rail = { heights = { 300, 900 } },
        bus = { max_grade = 0.06, heights = { 180, 160, 220 } }, articulated_bus = { max_grade = 0.06 },
        street_stops = { ramp_width = 1.2 },               -- DIN 18040 (#1563)
        fares = { metro = "validators" } },                -- U-Bahn and S-Bahn are open systems
      netherlands = { countries = { "NL" }, inherits = "eu",
        commuter = { heights = { 760 }, legacy_heights = { 840 } }, heavy = { heights = { 760 }, legacy_heights = { 840 } }, high_speed = { heights = { 760 } },
        fares = { commuter = "gates", main_line = "gates" } },   -- OV-chipkaart gates at most stations
      austria = { countries = { "AT" }, inherits = "eu",
        commuter = { heights = { 550 }, legacy_heights = { 380 } }, heavy = { heights = { 550, 760 }, legacy_heights = { 380 } }, high_speed = { heights = { 550 } },
        fares = { metro = "validators", bus = "on_board_all" } },   -- Vienna: no gates, every door
      sweden = { countries = { "SE" }, inherits = "eu",
        commuter = { heights = { 760, 550 }, legacy_heights = { 350, 580, 730 } }, heavy = { heights = { 550, 760 }, legacy_heights = { 350, 580, 730 } },
        high_speed = { heights = { 550, 760 } }, metro = { heights = { 1125 } } },
      denmark = { countries = { "DK" }, inherits = "eu",
        commuter = { heights = { 920, 550 } }, heavy = { heights = { 550, 760 } } },
      finland = { countries = { "FI" }, inherits = "eu",
        commuter = { heights = { 550 }, legacy_heights = { 265 } }, heavy = { heights = { 550 }, legacy_heights = { 265 } }, high_speed = { heights = { 550 } } },
      poland = { countries = { "PL" }, inherits = "eu",
        commuter = { heights = { 960, 760 } }, heavy = { heights = { 760, 550 } }, high_speed = { heights = { 760 } } },
      ireland = { countries = { "IE" }, inherits = "eu",
        commuter = { straight = "preferred", preferred_max_grade = 0.002, heights = { 915 } },
        heavy = { straight = "preferred", preferred_max_grade = 0.002, heights = { 915 } },
        tram = { follow_line_grade = true, parking_max_grade = 0.002, heights = { 280 } } },
      -- EBV and the Geneva tram directive: 2 per mille where trains stand; trams 3 % preferred, 6 % at most.
      switzerland = { countries = { "CH" }, inherits = "eu",
        commuter = { parking_max_grade = 0.002, heights = { 550, 350 } }, heavy = { parking_max_grade = 0.002, heights = { 550, 350 } },
        high_speed = { heights = { 550 } }, narrow_gauge = { heights = { 350 } }, rack = { heights = { 350 } },
        tram = { preferred_max_grade = 0.03, max_grade = 0.06 },
        fares = { metro = "validators", tram = "validators", bus = "validators", trolleybus = "validators" } },   -- tickets from machines at every stop
      -- RSPG 2B and LU S1371: its own widths (2.5 m side, 4 m island; 3 m and 6 m on the Underground), every
      -- obstacle 2 m from the edge, foot crossings up to 165 km/h.
      uk = { countries = { "GB" }, inherits = "eu",
        commuter = { straight = "preferred", min_radius = 160, preferred_max_grade = 0.002, eu_formula = false, min_width_side = 2.5, min_width_island = 4.0,
                     clear_large = 2.0, clear_small = 2.0, clear_from_danger_zone = false, heights = { 915, 1100 } },
        heavy = { straight = "preferred", min_radius = 160, preferred_max_grade = 0.002, eu_formula = false, min_width_side = 2.5, min_width_island = 4.0,
                  clear_large = 2.0, clear_small = 2.0, clear_from_danger_zone = false, heights = { 915 } },
        high_speed = { eu_formula = false, min_width_side = 3.0, min_width_island = 6.0, clear_large = 2.0, clear_small = 2.0, clear_from_danger_zone = false,
                       heights = { 1115, 760 } },
        metro = { preferred_min_radius = 1000, min_width_side = 3.0, min_width_island = 6.0, clear_small = 2.0 },
        bus = { heights = { 140, 125 } },
        foot_crossing = { max_speed = 165 },
        street_stops = { stop_line_distance = 20, ramp_width = 2.0 },   -- 20 m clear before traffic signals (TfL); Inclusive Mobility (#1563)
        fares = { commuter = "gates", main_line = "gates", high_speed = "gates", tram = "validators" },   -- gate lines; tram stops have readers
      },
      -- The Railway Bureau's interpretation standards: 400 m (300 m with cars under 18 m), 5 per mille
      -- preferred and 10 at most; Shinkansen 1,000 m and 3 per mille; its own widths; alarms of 30 s.
      japan = { countries = { "JP" },
        metro = { min_radius = 400, short_car_length = 18, short_car_min_radius = 300, preferred_max_grade = 0.005, max_grade = 0.01, parking_max_grade = 0.005,
                  clear_large = 1.5, heights = { 1100 } },
        commuter = { min_radius = 400, short_car_length = 18, short_car_min_radius = 300, preferred_max_grade = 0.005, max_grade = 0.01, parking_max_grade = 0.005,
                     eu_formula = false, min_width_side = 2.0, min_width_island = 3.0, clear_large = 1.5, heights = { 1100, 920, 760 } },
        heavy = { min_radius = 400, short_car_length = 18, short_car_min_radius = 300, preferred_max_grade = 0.005, max_grade = 0.01, parking_max_grade = 0.005,
                  eu_formula = false, min_width_side = 2.0, min_width_island = 3.0, clear_large = 1.5, heights = { 1100, 920, 760 } },
        high_speed = { min_radius = 1000, max_grade = 0.003, eu_formula = false, min_width_side = 5.0, min_width_island = 9.0, heights = { 1250, 1100 } },
        monorail = { min_radius = 400, short_car_length = 18, short_car_min_radius = 300, parking_max_grade = 0.005, clear_large = 1.5 },
        narrow_gauge = { clear_large = 1.5 },
        maglev = { min_radius = 1000 },
        bus = { heights = { 150 } },
        step_free = { vertical = 30, horizontal = 70 },
        foot_crossing = { preferred_warning = 30 },
        street_stops = { clearance_walk_speed = 1.0, stop_line_distance = 5 },   -- MLIT's bus stop safety review: 5 m off a junction or crossing (#1563)
        fares = { tram = "on_board_front" },              -- trams and buses: pay by the driver
      },
      -- GB 50157 (metro) and TB 10621 (high speed).
      china = { countries = { "CN" },
        metro = { preferred_min_radius = 800, min_radius = 600, max_cant = 15, min_width_side = 2.5, min_width_island = 8.0, clear_large = 2.5,
                  heights = { 1080, 1050 } },
        high_speed = { straight = "preferred", min_radius = 600, max_grade = 0.001, heights = { 1250 } },
        commuter = { heights = { 1250, 760 } }, heavy = { heights = { 760, 1250, 550, 380 } },
        street_stops = { stop_line_distance = 30 } },      -- estimate: DB11/T 715-2010 (Beijing) prefers 50 m, too far for short blocks (#1563)
      india = { countries = { "IN" },
        metro = { min_radius = 1000, preferred_max_grade = 0.0025, heights = { 1100 } },
        commuter = { preferred_max_grade = 0.0008, max_grade = 0.0025, heights = { 900 } },
        heavy = { preferred_max_grade = 0.0008, max_grade = 0.0025, heights = { 800, 455 } },
        high_speed = { heights = { 760 } },
        street_stops = { ramp_width = 1.2 } },             -- Harmonised Guidelines 2021 (#1563)
      korea = { countries = { "KR" },
        commuter = { heights = { 1135, 550 } }, heavy = { heights = { 550 } }, high_speed = { heights = { 550 } }, metro = { heights = { 1135 } },
        street_stops = { ramp_width = 1.2 } },             -- the accessibility act's rules, annex 1 (#1563)
      taiwan = { countries = { "TW" },
        commuter = { heights = { 1150 } }, heavy = { heights = { 1150 } }, high_speed = { heights = { 1250 } } },
      cis = { countries = { "RU", "BY", "KZ", "UZ", "KG", "TJ", "TM", "AM", "AZ" },
        commuter = { heights = { 1100, 550 } }, heavy = { heights = { 200, 550 } }, high_speed = { heights = { 550 } } },
      -- ADA: 1:48 where people walk and board, 16 mm and 76 mm for level boarding (38 mm more at old
      -- platforms, V5); light rail in streets takes the street's grade.
      us = { countries = { "US" },
        metro = { max_grade = 0.0208 },
        commuter = { max_grade = 0.0208, heights = { 1219, 203, 1308 } },
        heavy = { max_grade = 0.0208, heights = { 1219, 203 } },
        high_speed = { max_grade = 0.0208, heights = { 1219 } },
        light_rail = { straight = "preferred", min_radius = 610, max_grade = 0.0208, follow_street = true,
                       min_width_side = 3.81, preferred_width_side = 4.27, min_width_island = 4.98, preferred_width_island = 5.49, heights = { 356, 890 } },
        tram = { max_grade = 0.0208, follow_street = true, heights = { 356 } },
        bus = { follow_street = true, heights = { 152 } },
        step_free = { vertical = 16, horizontal = 76, legacy_extra = 38 },
        street_stops = { clearance_walk_speed = 1.07, stop_line_distance = 3, ramp_width = 0.915 },   -- NACTO: 10 ft clear; ADA 405.5: 36 in (#1563)
        fares = { commuter = "validators", main_line = "validators" },   -- conductors and proof of payment
      },
      -- Metrolinx and Winnipeg; heights and level boarding as the US.
      canada = { countries = { "CA" }, inherits = "us",
        light_rail = { min_radius = 100, max_grade = 0.06, follow_street = false, min_width_side = 3.0, preferred_width_side = 4.3,
                       min_width_island = 5.0, preferred_width_island = 5.5, heights = { 329, 890 } },
        tram = { max_grade = 0.08, follow_street = false },
        brt = { max_grade = 0.02, min_width_island = 3.0, preferred_width_island = 5.0 },
        commuter = { heights = { 1219, 610 } }, metro = { heights = { 1105 } },
        street_stops = { ramp_width = 1.5 } },             -- CAN-ASC-2.3 (#1563)
      -- Yarra Trams and Queensland: tram stops level, 2.5 % at most unless the street is steeper.
      australia = { countries = { "AU" },
        tram = { preferred_max_grade = 0, max_grade = 0.025, follow_street = true, min_width_side = 3.1, min_width_island = 4.8 },
        bus = { preferred_max_grade = 0.025 }, articulated_bus = { preferred_max_grade = 0.025 },
        commuter = { heights = { 1080 } }, heavy = { heights = { 1080 } },
        street_stops = { stop_line_distance = 20, ramp_width = 1.2 } },   -- Queensland's PTIM, at signals; councils' drawings (#1563)
      latin_america = { countries = { "MX", "GT", "HN", "SV", "NI", "CR", "PA", "CO", "VE", "EC", "PE", "BO", "CL", "AR", "UY", "PY", "BR" },
        commuter = { heights = { 1100 } }, heavy = { heights = { 200, 1100 } }, brt = { heights = { 900, 350 } },
        street_stops = { stop_line_distance = 5, ramp_width = 1.2 } },   -- Sao Paulo's CET manual; NBR 9050 (#1563)
    },
  },

  -- Prices of station parts, street stops and signalling (#1385, #1378) are euros at the 2024 Western
  -- European level. A region multiplies civil works by one factor and equipment (lifts, escalators,
  -- gates, screen doors) by another; signalling follows the civil factor, vehicle maintenance the mean
  -- of both, staff the region's wages, energy its own prices (X7). Estimates from the #1346 research.
  price_factors = {
    civil = 1.0, equipment = 1.0,
    regions = {
      portugal = { countries = { "PT" }, civil = 0.85 },          -- construction about 15 % under the EU average (Eurostat)
      uk = { countries = { "GB" }, civil = 1.35, equipment = 1.1 },
      us = { countries = { "US" }, civil = 1.6, equipment = 1.2 },
      japan = { countries = { "JP" }, civil = 1.1, equipment = 1.0 },
      china = { countries = { "CN" }, civil = 0.45, equipment = 0.7 },
      india = { countries = { "IN" }, civil = 0.3, equipment = 0.6 },
      latin_america = { countries = { "MX", "GT", "HN", "SV", "NI", "CR", "PA", "CO", "VE", "EC", "PE", "BO", "CL", "AR", "UY", "PY", "BR" },
                        civil = 0.55, equipment = 0.9 },
      australia = { countries = { "AU" }, civil = 1.3, equipment = 1.1 },
    },
  },

  -- Station parts (#1362): cost (each), per_m, per_m2, per_m_rise, per_m3; equipment: the share that is
  -- equipment; upkeep: share of the price a year, upkeep_year: euros a year (no staff share: posts are
  -- paid wages on top); posts: people on duty while open; noise: sound power dB(A), duty: share of the
  -- time it sounds or runs; power_kw; length and width on the platform; obstacle: none, small or large.
  station_part_costs = {
    platform = { per_m = 2500, per_m2 = 1000, upkeep = 0.01, noise = 95, duty = 0.1 },   -- edge, coping, tactile strip, lights; deck; announcements
    height_factors = { [300] = 0.6, [550] = 1.0, [760] = 1.15, [920] = 1.25, [1100] = 1.30 },   -- on the platform's price, by its height in mm
    end_ramp = { cost = 40000, upkeep = 0.01 }, end_barrier = { cost = 3000, upkeep = 0.02, obstacle = "small" },
    mini_high = { cost = 60000, upkeep = 0.01, length = 10, width = 2, obstacle = "large" },
    canopy = { per_m2 = 800, upkeep = 0.015, obstacle = "small" },
    bench = { cost = 1500, upkeep = 0.05, length = 2, width = 0.6, obstacle = "small" },
    footbridge = { cost = 500000, per_m2 = 6000, upkeep = 0.008 },
    underpass = { cost = 300000, per_m = 35000, upkeep = 0.008 },
    stairs = { per_m_rise = 6400, upkeep = 0.01, width = 1.9, obstacle = "large" },
    escalator = { cost = 250000, per_m_rise = 40000, equipment = 0.8, upkeep_year = 30000, power_kw = 7, width = 1.6, obstacle = "large" },
    lift = { cost = 350000, per_m_rise = 60000, equipment = 0.6, upkeep_year = 15000, power_kw = 10, duty = 0.08, length = 2.8, width = 1.8, obstacle = "large" },
    ramp = { per_m2 = 1200, upkeep = 0.01, obstacle = "large" },
    foot_crossing = { cost = 250000, equipment = 0.6, upkeep = 0.05, noise = 100, duty = 0.1 },   -- lights and sound, interlocked
    concourse = { per_m2 = 4000, upkeep = 0.015 }, concourse_over_tracks = { per_m2 = 6500, upkeep = 0.015 },
    building = { per_m2 = 3000, upkeep = 0.015 },
    street_entrance_stairs = { cost = 400000, upkeep = 0.01 },
    street_entrance = { cost = 1500000, equipment = 0.4, upkeep = 0.01 },                      -- stairs, escalators and a lift
    ticket_gate = { cost = 40000, equipment = 1, upkeep = 0.08, posts = 0.1, width = 0.9 },     -- a gate line needs a post per 10 gates
    validator = { cost = 4000, equipment = 1, upkeep = 0.08, length = 0.3, width = 0.3, obstacle = "small" },
    ticket_machine = { cost = 25000, equipment = 1, upkeep_year = 4000, power_kw = 0.3, length = 0.6, width = 0.8, obstacle = "small" },
    staff_point = { cost = 50000, upkeep_year = 3000, posts = 1, obstacle = "large" },          -- ticket office or help desk: the station is staffed
    control_room = { cost = 250000, equipment = 0.5, upkeep_year = 10000, posts = 1 },
    screen_doors_half = { per_m = 15000, equipment = 0.8, upkeep = 0.05 },
    screen_doors_full = { per_m = 30000, equipment = 0.8, upkeep = 0.05 },
    airlock = { cost = 10000000, equipment = 0.6, upkeep = 0.02 }, vacuum_plant = { cost = 20000000, equipment = 0.8, upkeep = 0.02 },
    station_box = { per_m3 = 600, upkeep = 0.008 }, cavern = { per_m3 = 900, upkeep = 0.008 },
    station_systems = { per_m = 45000, equipment = 0.7, upkeep = 0.015 },                       -- underground ventilation, fire, information: no signalling (X6)
    viaduct_widening = { per_m2 = 3750, upkeep = 0.008 },
    cutting = { per_m3 = 400, upkeep = 0.002 },                                                 -- ground a platform cuts from a slope (#1398): the game's earthworks price
    spread_track_relay = 1.2,                                                                   -- track moved apart for an island, on the kind's track price
  },

  -- Street stops (phase 4 of #1346): new or redrawn stops cost their parts; old stops stay free.
  street_stop_costs = {
    pole = { cost = 2000, upkeep_year = 150, obstacle = "small" }, shelter = { cost = 12000, upkeep_year = 600, length = 4, width = 1.5, obstacle = "large" },
    bench = { cost = 1500, upkeep = 0.05, length = 2, width = 0.6, obstacle = "small" },
    boarding_kerb = { per_m = 600, upkeep = 0.02 }, tram_platform = { per_m = 1500, per_m2 = 400, upkeep = 0.02 }, island_extra = { per_m = 800, upkeep = 0.02 },
    signalled_crossing = { cost = 120000, equipment = 0.6, upkeep = 0.05, noise = 90, duty = 0.1 }, zebra = { cost = 5000, upkeep = 0.05 },
    ramp = { cost = 15000, upkeep = 0.02 }, dropped_kerb = { cost = 3000, upkeep = 0.02 }, raised_road = { per_m2 = 250, upkeep = 0.02 },
    tram_stop_signal = { cost = 40000, equipment = 0.6, upkeep = 0.03 },                        -- holds the traffic lanes while doors are open (T1)
    bus_bay = { cost = 150000, upkeep = 0.02 }, bay_paving = { per_m2 = 150, upkeep = 0.02 }, canopy = { per_m2 = 800, upkeep = 0.015, obstacle = "small" },
    markings = { per_m = 20, upkeep = 0.1 },
    validator = { cost = 4000, equipment = 1, upkeep = 0.08, length = 0.3, width = 0.3, obstacle = "small" }, -- one a berth, as a station's (#1557)
  },

  -- Signalling and line connections (#1378), on station and yard track only; estimates (about 50 % either
  -- way), tuned in play. Turnouts are track hardware at 2.5 times their track's price, the point end carries
  -- the motor, heater and detection; 20 % design always, 30 % more on a line with timetabled service.
  signalling_costs = {
    interlocking = { cost = 1500000, upkeep = 0.03 }, relay_interlocking = 1.3,
    main_signal = { cost = 200000, upkeep = 0.03 }, distant_signal = { cost = 120000, upkeep = 0.03 }, shunting_signal = { cost = 60000, upkeep = 0.03 },
    point_end = { cost = 250000, upkeep = 0.04 }, section = { cost = 40000, upkeep = 0.03 }, trap_point = { cost = 60000, upkeep = 0.04 },
    ground_frame = { cost = 150000, upkeep = 0.03 }, yard_point_motor = { cost = 60000, upkeep = 0.04 },
    level_crossing_half = { cost = 350000, upkeep_year = 3000, noise = 100, duty = 0.1 },   -- road crossings up to 160 km/h
    level_crossing_full = { cost = 900000, upkeep_year = 3000, noise = 100, duty = 0.1 },
    ohle_over_turnout = { cost = 40000, upkeep = 0.03 },
    etcs_l1 = { per_m = 65, upkeep = 0.03 }, etcs_l2 = { per_m = 110, upkeep = 0.03 }, etcs_interlocking = { cost = 500000, upkeep = 0.03 },
    cbtc = { per_m = 750, upkeep = 0.03 },                                                  -- metro moving block, per metre of track (S4)
    turnout_track_factor = 2.5, turnout_upkeep = 0.03, design_markup = 0.2, live_line_markup = 0.3,
    half_barrier_max_speed = 160, ground_frame_hold = 240, interlocking_reach = 500,
  },

  -- Station staff and running (#1377): parts give posts on duty (station_part_costs.posts); jobs = posts x hours open a
  -- year / fte_hours. A station is open from open_before_first minutes before its first call to its last. Wages
  -- come from the labour market on top of upkeep (no staff share); cleaners and guards are city jobs unless
  -- cleaning = "contract". Old stations hire their type's flat jobs (legacy_underground_jobs where it sets none).
  station_staff = {
    fte_hours = 1650, open_before_first = 30, cleaning = "city",
    skills = { basic = 450, skilled = 400, professional = 120, expert = 30 },
    cleaning_m2_open = 6000, cleaning_m2_enclosed = 2000, manager_from_posts = 4,
    passengers_per_counter = 20000, passengers_per_guard = 30000, legacy_underground_jobs = 10,
    kwh_m2_open = 20, kwh_m2_enclosed = 100, kwh_m2_underground = 200, cooling = 1.0,
    -- A full-time job's hours a year by country (#1519): the usual contract hours less holidays, leave and sickness,
    -- rounded to 50 (estimates). A country not listed keeps fte_hours.
    regions = {
      uk = { countries = { "GB" }, fte_hours = 1700 },
      germany = { countries = { "DE" }, fte_hours = 1600 },
      france = { countries = { "FR" }, fte_hours = 1550 },          -- 35 hours a week: 1,607 h a year by law, before sickness
      iberia = { countries = { "ES", "PT" }, fte_hours = 1700 },
      switzerland = { countries = { "CH" }, fte_hours = 1850 },     -- 41 to 42 hours a week
      japan = { countries = { "JP" }, fte_hours = 1900 },
      korea = { countries = { "KR" }, fte_hours = 1900 },
      china = { countries = { "CN" }, fte_hours = 2100 },
      india = { countries = { "IN" }, fte_hours = 2300 },           -- 48 hours a week
      us = { countries = { "US" }, fte_hours = 1850 },
      canada = { countries = { "CA" }, fte_hours = 1800 },
      australia = { countries = { "AU" }, fte_hours = 1700 },       -- 38 hours a week, four weeks' leave
      latin_america = { countries = { "MX", "GT", "HN", "SV", "NI", "CR", "PA", "CO", "VE", "EC", "PE", "BO", "CL", "AR", "UY", "PY", "BR" },
                        fte_hours = 2050 },                          -- 44 to 48 hours a week
    },
  },

  -- Freight terminals (#1363) ------------------------------------------------
  -- Track in freight yards, per rail kind: a preferred_ value warns, the plain one refuses; train_length and the
  -- fields without a preferred_ twin never refuse. Metres; grades as fractions. Left out: parking_max_grade is the
  -- kind's in platforms, min_radius the kind's station and yard curve. Regions change single fields.
  freight_track = {
    heavy = {
      train_length = 740,                                          -- the EU's standard train (TEN-T)
      preferred_parking_max_grade = 0,
      preferred_loop_max_grade = 0, loop_max_grade = 0.005,
      preferred_bowl_max_grade = 0.001, bowl_max_grade = 0.004,
      preferred_hump_descent = 0.04, hump_descent = 0.055,
      preferred_min_radius = 190, min_radius = 100,
      preferred_loop_min_radius = 233, loop_min_radius = 200,
      preferred_hump_min_radius = 190, hump_min_radius = 100,
      preferred_track_spacing = 4.5, track_spacing = 4.0,
      preferred_ladder_spacing = 6.1, ladder_spacing = 4.5,        -- people walk between the trains there
      buffer_clearance = 10, respot_minutes = 10,                  -- each cut of a train longer than its loading track
      sorted_flat_per_track = 50, sorted_flat_most = 1500, sorted_hump_per_track = 75, sorted_hump_most = 3000,   -- wagons a day
      wagonload_direct_share = 0.5, sorting_wait_hours = 24,       -- a direct train from half a train of one class on, or when the yard is a day behind
    },
    commuter = { inherits = "heavy" },
    regions = {
      us = { countries = { "US", "CA" }, heavy = { train_length = 2400, min_radius = 146, preferred_track_spacing = 4.3, loop_max_grade = 0.002 } },
      cis = { countries = { "RU", "BY", "KZ", "UZ", "KG", "TJ", "TM", "AM", "AZ" }, heavy = { train_length = 1050, preferred_parking_max_grade = 0.0015 } },
      china = { countries = { "CN" }, heavy = { train_length = 850 } },
      india = { countries = { "IN" }, heavy = { train_length = 650 } },
      australia = { countries = { "AU" }, heavy = { train_length = 1800 } },
      japan = { countries = { "JP" }, heavy = { train_length = 520 } },
    },
  },

  -- Loading places and stores (#1363). Places: tonnes an hour each position loads and unloads (m3_per_hour for hoses),
  -- metres of track a position takes (0: one, however long), the shortest and the widths it may be drawn.
  freight_places = {
    preferred_dangerous_zone = 15, dangerous_zone = 7.6,           -- metres kept clear around dangerous goods
    siding_handling = 2.50,                                        -- a tonne on a firm's own siding
    trailer_drop_minutes = 10, parcel_t_per_m2 = 0.15, shunt_minutes = 5, parcel_shunt_minutes = 2,
    -- Whole lorries with their drivers by train; the fare and the lorry's own costs weigh in its choice, nobody is paid.
    -- A lorry's hour and kilometre: Panteia for KiM, "Cost figures for freight transport" (2023), table 4.4, tractor and
    -- trailer with mixed goods, 2021: driver 29.25 and vehicle 6.81 an hour, fuel and wear 0.68 a km; the rest of the 1.20 is
    -- toll, a little under Austria's for the heaviest lorries. Queueing and aboard the driver does not work: the vehicle alone.
    rolling_road = {
      train_length = 500, stand_minutes = 45, lane_buffer_m = 200,
      fare = 40, lorry_per_km = 1.20, lorry_per_hour = 36, lorry_waiting_per_hour = 6.80,
      beyond_km = 40, beyond_kmh = 80,                             -- how far its trains run beyond the map, and the road's speed there
    },
    places = {
      container_gantry = { load_tph = 600, unload_tph = 600, metres_per_position = 250, min_length = 250, preferred_width = 30, min_width = 22, max_width = 46 },   -- 25 boxes of 24 t an hour
      container_pad = { load_tph = 480, unload_tph = 480, metres_per_position = 100, min_length = 100, preferred_width = 20, min_width = 15, max_width = 60 },
      container_platform = { load_tph = 480, unload_tph = 480, metres_per_position = 80, min_length = 80, preferred_width = 12, min_width = 9, max_width = 30 },
      trailer_transfer = { load_tph = 50, unload_tph = 50, metres_per_position = 17, min_length = 17, preferred_width = 16, min_width = 14, max_width = 30, straight = true },
      rolling_road_ramp = { metres_per_position = 0, min_length = 30, preferred_width = 10, min_width = 4, max_width = 20, straight = true },
      goods_dock_rail = { load_tph = 31, unload_tph = 31, metres_per_position = 20, min_length = 20, preferred_width = 20, min_width = 15, max_width = 30 },
      goods_dock_road = { load_tph = 90, unload_tph = 90, metres_per_position = 4, min_length = 4, preferred_width = 45, min_width = 35, max_width = 80,
                          preferred_max_grade = 0.02, max_grade = 0.05 },   -- the doors and the lorries' apron
      vehicle_ramp = { load_tph = 42, unload_tph = 42, metres_per_position = 0, min_length = 10, preferred_width = 10, min_width = 4, max_width = 20 },
      bulk_loader = { load_tph = 2000, unload_tph = 0, metres_per_position = 0, min_length = 20, preferred_width = 25, min_width = 15, max_width = 60 },
      bulk_pit = { load_tph = 0, unload_tph = 500, metres_per_position = 25, min_length = 25, preferred_width = 10, min_width = 8, max_width = 30 },
      rotary_dumper = { load_tph = 0, unload_tph = 2500, metres_per_position = 0, min_length = 40, preferred_width = 30, min_width = 30, max_width = 60 },
      bulk_grab = { load_tph = 250, unload_tph = 250, metres_per_position = 50, min_length = 50, preferred_width = 15, min_width = 12, max_width = 40 },
      tank_rack = { m3_per_hour = 78, metres_per_position = 18.5, min_length = 18.5, preferred_width = 10, min_width = 8, max_width = 20 },
      gas_rack = { m3_per_hour = 90, metres_per_position = 18.5, min_length = 18.5, preferred_width = 10, min_width = 8, max_width = 20 },
      timber_yard = { load_tph = 120, unload_tph = 120, metres_per_position = 100, min_length = 100, preferred_width = 20, min_width = 15, max_width = 60 },
      steel_hall = { load_tph = 150, unload_tph = 150, metres_per_position = 40, min_length = 40, preferred_width = 30, min_width = 22, max_width = 40 },
      livestock_ramp = { load_tph = 80, unload_tph = 80, metres_per_position = 0, min_length = 10, preferred_width = 6, min_width = 6, max_width = 20 },
      parcel_platform = { load_tph = 26, unload_tph = 26, metres_per_position = 10, min_length = 20, preferred_width = 6, min_width = 4, max_width = 60 },   -- the platform's width
    },
    -- What stores hold: kilograms a square metre of ground; silos in tonnes and tanks in cubic metres, built in steps.
    storage = {
      container_stack = { kg_per_m2 = 1200, kg_per_m2_pad = 600 },   -- 1,000 boxes of 20 feet a hectare under a gantry, 500 behind reach stackers, 12 t each
      stockpile = { kg_per_m2 = 7500 }, silo = { steps = { 500, 1000, 2500, 5000 } },
      tank = { steps = { 1000, 5000, 10000, 20000 }, fill = 0.9 }, gas_tank = { steps = { 1000, 5000, 10000, 20000 }, fill = 0.9 },
      shed = { kg_per_m2 = 1000 }, car_park = { kg_per_m2 = 21 }, log_deck = { kg_per_m2 = 1500 }, pen = { kg_per_m2 = 375 },
      trailer_park = { kg_per_m2 = 200 }, lorry_park = { m2_per_bay = 125 },
    },
  },

  -- Freight parts (#1363), the keys of station_part_costs: euros at the 2024 Western European level, estimates from the
  -- #1363 research. A silo is per tonne it holds and a tank per cubic metre (per_m3). Posts are people on duty while open.
  freight_part_costs = {
    small_gate_posts = 0.25,                                                                    -- a gate lane without containers, trailers or lorry trains
    yard_track = { per_m = 1000, equipment = 0.1, upkeep = 0.015 }, flat_yard = { posts = 0.05, noise = 105 },
    hump_crest = { cost = 5000000, equipment = 1, upkeep = 0.015, posts = 12, noise = 120 },     -- on duty day and night
    bowl_track = { cost = 280000, equipment = 1, upkeep = 0.015 },
    container_gantry_rmg = { cost = 5200000, equipment = 1, upkeep = 0.035, posts = 1, noise = 97 },
    container_gantry_rtg = { cost = 2000000, equipment = 1, upkeep = 0.04, posts = 1, noise = 100 },
    reach_stacker = { cost = 550000, equipment = 1, upkeep = 0.09, posts = 1, noise = 107 }, container_pad = { per_m2 = 200, equipment = 0.1, upkeep = 0.01 },
    goods_shed = { per_m2 = 700, equipment = 0.1, upkeep = 0.015 }, dock_door = { cost = 25000, equipment = 0.1, upkeep = 0.015, posts = 0.5, noise = 95 },
    vehicle_ramp = { cost = 150000, equipment = 0.1, upkeep = 0.01, posts = 0.5 },
    trailer_transfer = { cost = 300000, equipment = 1, upkeep = 0.03, posts = 0.1, noise = 100 },
    rolling_road_ramp = { cost = 300000, equipment = 0.1, upkeep = 0.015, posts = 2, noise = 100 },
    trailer_park = { per_m2 = 100, equipment = 0.1, upkeep = 0.01, noise = 95 }, lorry_park = { per_m2 = 100, equipment = 0.1, upkeep = 0.01, noise = 95 },
    parcel_platform = { cost = 30000, equipment = 1, upkeep = 0.03, posts = 0.25, noise = 90 },
    silo = { per_m3 = 150, equipment = 0.1, upkeep = 0.015 },
    flood_loader = { cost = 5000000, equipment = 1, upkeep = 0.035, posts = 1, noise = 100 }, track_hopper = { cost = 1500000, equipment = 1, upkeep = 0.035, posts = 0.5, noise = 100 },
    rotary_dumper = { cost = 10000000, equipment = 1, upkeep = 0.035, posts = 1, noise = 110 }, grab_crane = { cost = 2000000, equipment = 1, upkeep = 0.04, posts = 1, noise = 105 },
    tank_rack = { cost = 400000, equipment = 1, upkeep = 0.012, posts = 0.125, noise = 90 }, gas_rack = { cost = 800000, equipment = 1, upkeep = 0.012, posts = 0.125, noise = 90 },
    tank_steel = { per_m3 = 200, equipment = 0.1, upkeep = 0.012 }, tank_stainless = { per_m3 = 860, equipment = 0.1, upkeep = 0.012 },
    tank_cryogenic = { per_m3 = 6000, equipment = 0.1, upkeep = 0.012 }, stockpile = { per_m2 = 50, equipment = 0.1, upkeep = 0.01 },
    timber_yard = { per_m2 = 60, equipment = 0.1, upkeep = 0.01, posts = 1, noise = 105 }, steel_hall = { per_m2 = 1100, equipment = 0.1, upkeep = 0.015, posts = 1, noise = 108 },
    livestock_ramp = { cost = 60000, equipment = 0.1, upkeep = 0.01, posts = 0.5, noise = 95 }, pen = { per_m2 = 250, equipment = 0.1, upkeep = 0.01 },
    car_park = { per_m2 = 60, equipment = 0.1, upkeep = 0.01 }, gate_lane = { cost = 25000, equipment = 0.1, upkeep = 0.015, posts = 1 },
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
    -- Motorcycles (#935). Each rule is one value, or a default and regions of countries.
    -- Bus lanes are open to them in Britain, where most cities' lanes are signed so; elsewhere it is
    -- decided lane by lane (the lane editor's road users).
    motorcycles_in_bus_lanes = {
      default = false,
      britain = { rule = true, countries = { "GB" } },
    },
    -- Where they park unless a district says otherwise: "bays_only" (bays marked for them), "car_bays"
    -- (also car bays, several to one) or "pavements" (also pavements at least 3 m wide).
    motorcycle_parking = {
      default = "car_bays",
      south_east_asia = { rule = "pavements", countries = { "VN", "KH", "LA", "ID", "TH", "MY", "PH", "MM", "TL" } },
      south_asia = { rule = "pavements", countries = { "IN", "PK", "BD", "NP", "LK", "BT" } },
    },
    -- Filtering between two lanes the same way: "none", "stopped" (past stopped traffic only), or past
    -- traffic up to a speed, at most so much faster than it (km/h). Belgium: up to 50 km/h and 20 km/h
    -- faster; France's experiment up to 50 km/h (décret 2025-33); the Netherlands' code of practice 10 km/h
    -- faster; Australia: up to 30 km/h; Britain and Ireland: slow traffic, by the highway codes; Germany: none.
    motorcycle_filtering = {
      default = "stopped",
      not_allowed = { rule = "none", countries = { "DE", "US", "CA" } },
      britain_ireland = { rule = { up_to = 30, difference = 20 }, countries = { "GB", "IE" } },
      australia = { rule = { up_to = 30, difference = 20 }, countries = { "AU" } },
      belgium = { rule = { up_to = 50, difference = 20 }, countries = { "BE" } },
      france = { rule = { up_to = 50, difference = 20 }, countries = { "FR" } },
      netherlands = { rule = { up_to = 50, difference = 10 }, countries = { "NL" } },
      south_east_asia = { rule = { up_to = 130, difference = 20 }, countries = { "VN", "KH", "LA", "ID", "TH", "MY", "PH", "MM", "TL" } },
      south_asia = { rule = { up_to = 130, difference = 20 }, countries = { "IN", "PK", "BD", "NP", "LK", "BT" } },
    },
    novice_blood_alcohol_limit = 0.2,
    -- Share of a day's trips that is on the road in its busiest hour (#1949, #1783): an hour of play drives that share, and each
    -- vehicle drawn stands for the others. NO SOURCE HAS BEEN READ FOR THESE FIGURES YET, for any region:
    -- cars, one in ten: a round guess; not read by the game yet.
    -- lorries, all of them (1.0): the same guess, one in ten, will hold once wear, noise and tolls count what a vehicle stands for.
    -- Each is a number, or { default = 0.1, some_region = { rule = 0.08, countries = { "XX" } } }.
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
    -- Air cargo (#1421; docs/AVIATION.md "Air cargo"). Sizes and rates after IATA and ACRP cargo planning; prices, jobs and days [E].
    cargo = {
      -- Tonnes a year: a m2 of shed by its grade and of a high-bay store, a truck dock at a standard shed and at a sort hub.
      shed_manual_t_m2_year = 5, shed_standard_t_m2_year = 10, shed_automated_t_m2_year = 17, high_bay_t_m2_year = 20,
      t_per_truck_dock_year = 1400, t_per_hub_dock_year = 5000,
      m2_per_truck_dock = 140, lorry_bays_per_dock = 1.2, lorry_bays_per_dock_min = 1,   -- advice: fewer warns
      use_warn = 0.9, use_full = 1,                                   -- shares of the capacity
      uld_per_hour_per_5m = 1, uld_t = 2.5, airside_hours = 16,       -- the front on the apron
      freighter_turn_min_narrow = 75, freighter_turn_min_wide = 150, freighter_t_narrow = 22, freighter_t_wide = 100,
      belly_t_narrow = 2.5, belly_t_wide = 20,                        -- a passenger plane's hold besides the bags
      stand_to_shed_max_m = 60,                                       -- a contact freighter stand
      sort_hub_parcels_hour_small = 20000, sort_hub_parcels_hour_medium = 60000, sort_hub_parcels_hour_large = 150000,
      sort_hours_day = 5, kg_per_parcel = 4, movements_share_night = 0.5, integrator_leave_days = 90,
      needs_bonded = true, domestic_share = 0.25,                     -- without a bonded zone only this share of the trade flies: the country's own
      rail_fuel_rack_m = 500,
      -- Euros: a m2, or each.
      shed_manual_eur_m2 = 1500, shed_standard_eur_m2 = 1500, shed_automated_eur_m2 = 3200, high_bay_premium_pct = 30,
      cold_room_eur_m2 = 2500, dangerous_room_eur_m2 = 2500, animal_centre_eur_m2 = 2000, vault_eur_m2 = 4000, bonded_zone_eur_m2 = 500,
      sort_hub_eur_m2 = 3000, mail_centre_eur_m2 = 2500, lorry_yard_eur_m2 = 150, truck_dock_eur = 25000, freighter_stand_eur = 1500000,
      rent_eur_m2_year = 60, fee_eur_t = 25, freighter_landing_eur_t = 25, freighter_handling_eur_t = 20,
      jobs_manual_per_1000_m2 = 7, jobs_standard_per_1000_m2 = 10, jobs_automated_per_1000_m2 = 9, jobs_room = 3, jobs_vault = 6, jobs_mail_centre = 20,
      jobs_truck_dock = 1, jobs_lorry_yard = 2, jobs_sort_hub_small = 200, jobs_sort_hub_medium = 600, jobs_sort_hub_large = 1500,
      days_shed = 180, days_shed_per_100_m2 = 1, days_shed_max = 600, days_high_bay = 120, days_room = 60, days_vault = 90, days_bonded_zone = 14,
      days_sort_hub = 365, days_mail_centre = 180, days_truck_docks = 30, days_lorry_yard = 45,
    },
    regions = {
      -- The EU, the EEA and Switzerland: EASA's CS-ADR-DSN (Issue 7, 2025).
      eu = {
        countries = {
          "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GR", "HR", "HU", "IE", "IT", "LT", "LU",
          "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "IS", "LI", "NO", "CH",
        },
        resa_preferred_m = 240, resa_limit_m = 90,                       -- CS ADR-DSN.C.215
        visual_strip_code3_m = 75, visual_code3_taxiway_extra_m = 20,    -- CS ADR-DSN.B.160(c), Table D-1 (ICAO: 55, 0)
        fuel_with_passengers = true,                                     -- AMC1 CAT.OP.MPA.195, with its precautions
        -- Ground handling (#1417): Directive 96/67/EC wants at least two handlers above 2 million passengers a year; the review warns below that.
        handling = { min_handlers = 2, min_handlers_passengers = 2000000 },
        heliport = { class1 = 2 },                                       -- Air Ops CAT.POL.H: performance class 1 over a dense town
        atc = { control_zone_m = 9300 },                                 -- at least 5 NM (the EU's ATM/ANS rules, after ICAO Annex 11)
      },
      -- The United Kingdom: the EU's aerodrome and air operations rules kept in UK law (UK Reg (EU) 139/2014 and 965/2012), so the
      -- same values [E: that the UK text keeps each number was not checked, nor CAP 168's for the aerodromes it licenses].
      -- No least number of handlers.
      uk = {
        countries = { "GB" },
        resa_preferred_m = 240, resa_limit_m = 90,
        visual_strip_code3_m = 75, visual_code3_taxiway_extra_m = 20,
        fuel_with_passengers = true,
        handling = { min_handlers = 0 },
        heliport = { class1 = 2 },
        atc = { control_zone_m = 9300 },
      },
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

  -- Weekly rest days (issue #773), by the map's country (this ruleset has none of its own). The main one
  -- runs the Sunday timetables and shuts the shops. Two countries have a half day besides
  -- (the United Arab Emirates' Friday since 2022, Iran's Thursday), which the game does not model.
  rest_days = {
    default = { "saturday", "sunday" },
    friday_saturday = {
      days = { "friday", "saturday" }, main = "friday",
      countries = { "SA", "EG", "KW", "QA", "BH", "OM", "JO", "IQ", "SY", "PS", "YE", "DZ", "LY", "SD", "BD", "MV" },
    },
    israel = { days = { "friday", "saturday" }, main = "saturday", countries = { "IL" } },
    friday = { days = { "friday" }, countries = { "IR" } },
    thursday_friday = { days = { "thursday", "friday" }, main = "friday", countries = { "AF" } },
    saturday = { days = { "saturday" }, countries = { "NP" } },
    brunei = { days = { "friday", "sunday" }, main = "friday", countries = { "BN" } },
  },

  -- Public holidays by country (issue #773): the map's, as this ruleset has none of its own; a place of no known
  -- country keeps New Year's Day only. The main nationwide days of each, written from general knowledge rather
  -- than checked against each country's law, and not every one: regional and municipal days are left
  -- out, as are those by calendars the game does not have
  -- (Orthodox Easter, Hebrew, Buddhist and most Hindu dates). Islamic dates are the tabular calendar's.
  -- festival = true makes a day one of celebrations, for which the city holds a festival (docs/PEOPLE.md "City
  -- events"); the days a region's calendar has a fair of its own for (Eid, the Lunar New Year, Diwali) go without.
  public_holidays = {
    { name = "New Year's Day", date = "01-01", not_in = { "AF", "BD", "BT", "EG", "ET", "IL", "IN", "IR", "LK", "NP", "OM", "PK", "QA", "SA", "YE" } },
    { name = "Epiphany", date = "01-06", countries = { "AT", "CY", "ES", "FI", "GR", "HR", "IT", "PL", "SE", "SK" } },
    { name = "Good Friday", easter = -2, countries = {
      "AR", "AU", "BR", "CA", "CH", "CL", "CO", "CR", "CZ", "DE", "DK", "EE", "ES", "FI", "GB", "GH", "HK", "HU",
      "ID", "IN", "IS", "KE", "LT", "LV", "NG", "NO", "NZ", "PE", "PH", "PT", "SE", "SG", "SK", "TZ", "UG", "ZA"
    } },
    { name = "Easter Monday", easter = 1, countries = {
      "AT", "AU", "BE", "CH", "CI", "CZ", "DE", "DK", "FI", "FR", "GB", "GH", "HK", "HR", "HU", "IE", "IS", "IT",
      "KE", "LT", "LU", "LV", "NG", "NL", "NO", "NZ", "PL", "SE", "SI", "SK", "SN", "TZ", "UG", "ZA"
    } },
    { name = "Labour Day", date = "05-01", countries = {
      "AR", "AT", "BD", "BE", "BG", "BO", "BR", "CI", "CL", "CM", "CN", "CO", "CR", "CU", "CY", "CZ", "DE", "DZ",
      "EC", "EE", "EG", "ES", "FI", "FR", "GH", "GR", "HK", "HR", "HU", "ID", "IQ", "IS", "IT", "JO", "KE", "KH",
      "KR", "LA", "LB", "LK", "LT", "LU", "LV", "MA", "MM", "MT", "MV", "MX", "MY", "NG", "NO", "NP", "PE", "PH",
      "PK", "PL", "PT", "PY", "RO", "RS", "SE", "SG", "SI", "SK", "SN", "SY", "TH", "TN", "TR", "TW", "TZ", "UA",
      "UG", "UY", "VE", "VN", "ZA"
    } },
    { name = "Ascension Day", easter = 39, countries = { "AT", "BE", "CH", "DE", "DK", "FI", "FR", "ID", "IS", "LU", "NL", "NO", "SE", "SN" } },
    { name = "Whit Monday", easter = 50, countries = { "AT", "BE", "CH", "DE", "DK", "FR", "HU", "IS", "LU", "NL", "NO", "SN" } },
    { name = "Assumption Day", date = "08-15", countries = {
      "AT", "BE", "CI", "CL", "CO", "CY", "ES", "FR", "GR", "HR", "IT", "LT", "LU", "MT", "PL", "PT", "RO", "SI",
      "SN"
    } },
    { name = "All Saints' Day", date = "11-01", countries = { "AT", "BE", "CI", "CL", "CO", "ES", "FR", "HR", "HU", "IT", "LT", "LU", "PE", "PL", "PT", "SI", "SK", "SN" } },
    { name = "Immaculate Conception Day", date = "12-08", countries = { "AR", "AT", "CL", "CO", "ES", "IT", "MT", "PE", "PT" } },
    { name = "Christmas Day", date = "12-25", countries = {
      "AR", "AT", "AU", "BE", "BG", "BN", "BO", "BR", "CA", "CH", "CI", "CL", "CM", "CO", "CR", "CU", "CY", "CZ",
      "DE", "DK", "EC", "EE", "ES", "FI", "FR", "GB", "GH", "GR", "HK", "HR", "HU", "ID", "IE", "IN", "IS", "IT",
      "JO", "KE", "KR", "LB", "LK", "LT", "LU", "LV", "MM", "MT", "MX", "MY", "NG", "NL", "NO", "NZ", "PE", "PH",
      "PL", "PT", "PY", "RO", "SE", "SG", "SI", "SK", "SN", "SY", "TZ", "UA", "UG", "US", "UY", "VE", "ZA"
    } },
    { name = "Saint Stephen's Day", date = "12-26", countries = {
      "AT", "CH", "CZ", "DE", "DK", "FI", "GR", "HR", "HU", "IE", "IS", "IT", "LT", "LU", "NL", "NO", "PL", "RO",
      "SE", "SK"
    } },
    { name = "Boxing Day", date = "12-26", countries = { "AU", "GB", "GH", "HK", "KE", "NG", "NZ", "TZ", "UG" } },
    -- The Islamic year.
    { name = "Islamic New Year", islamic = "01-01", countries = { "AE", "BH", "BN", "DZ", "EG", "ID", "IQ", "JO", "KW", "LY", "MA", "MY", "OM", "SD", "SY", "TN", "YE" } },
    { name = "Ashura", islamic = "01-10", countries = { "AF", "BH", "IQ", "IR", "LB", "PK" } },
    { name = "The Prophet's Birthday", islamic = "03-12", countries = {
      "AE", "BD", "BH", "BN", "DZ", "EG", "ID", "IN", "IQ", "JO", "KW", "LB", "LY", "MA", "MV", "MY", "NG", "OM",
      "PK", "SD", "SN", "SY", "TN", "YE"
    } },
    { name = "Eid al-Fitr", islamic = "10-01", countries = {
      "AE", "AF", "AZ", "BD", "BH", "BN", "DJ", "DZ", "EG", "ET", "GH", "GM", "GN", "ID", "IN", "IQ", "IR", "JO",
      "KE", "KG", "KM", "KW", "LB", "LK", "LY", "MA", "ML", "MR", "MV", "MY", "NE", "NG", "OM", "PH", "PK", "PS",
      "QA", "SA", "SD", "SG", "SN", "SO", "SY", "TJ", "TM", "TN", "TR", "TZ", "UG", "UZ", "YE"
    } },
    { name = "Eid al-Fitr", islamic = "10-02", countries = {
      "AE", "AF", "AZ", "BD", "BH", "BN", "DJ", "DZ", "EG", "GM", "GN", "ID", "IQ", "IR", "JO", "KG", "KM", "KW",
      "LB", "LY", "MA", "ML", "MR", "MV", "MY", "NE", "NG", "OM", "PK", "PS", "QA", "SA", "SD", "SN", "SO", "SY",
      "TJ", "TM", "TN", "TR", "TZ", "UG", "UZ", "YE"
    } },
    { name = "Eid al-Adha", islamic = "12-10", countries = {
      "AE", "AF", "AZ", "BD", "BH", "BN", "DJ", "DZ", "EG", "ET", "GH", "GM", "GN", "ID", "IN", "IQ", "IR", "JO",
      "KG", "KM", "KW", "KZ", "LB", "LK", "LY", "MA", "ML", "MR", "MV", "MY", "NE", "NG", "OM", "PH", "PK", "PS",
      "QA", "SA", "SD", "SG", "SN", "SO", "SY", "TJ", "TM", "TN", "TR", "TZ", "UG", "UZ", "YE"
    } },
    { name = "Eid al-Adha", islamic = "12-11", countries = {
      "AE", "AF", "BD", "BH", "BN", "DZ", "EG", "IQ", "JO", "KW", "LB", "LY", "MA", "MV", "OM", "PK", "PS", "QA",
      "SA", "SD", "SY", "TN", "TR", "YE"
    } },
    { name = "Nowruz", date = "03-21", countries = { "AZ", "IR", "KG", "KZ", "TJ", "TM", "UZ" } },
    -- East, South-East and South Asia.
    { name = "Lunar New Year's Eve", chinese_new_year = -1, countries = { "CN", "KR", "TW", "VN" } },
    { name = "Lunar New Year", chinese_new_year = 0, countries = { "BN", "CN", "HK", "ID", "KR", "MY", "PH", "SG", "TW", "VN" } },
    { name = "Lunar New Year", chinese_new_year = 1, countries = { "CN", "HK", "KR", "MY", "SG", "TW", "VN" } },
    { name = "Lunar New Year", chinese_new_year = 2, countries = { "CN", "HK", "TW", "VN" } },
    { name = "Diwali", diwali = 0, countries = { "IN", "LK", "MY", "SG" } },
    { name = "New Year festival", date = "04-13", countries = { "TH" } },
    { name = "New Year festival", date = "04-14", countries = { "KH", "LA", "TH" } },
    { name = "New Year festival", date = "04-15", countries = { "KH", "LA", "TH" } },
    { name = "New Year festival", date = "04-16", countries = { "KH", "LA" } },
    { name = "Coming of Age Day", month = 1, weekday = "monday", week = 2, countries = { "JP" } },
    { name = "National Foundation Day", date = "02-11", substitute = "next_monday", countries = { "JP" } },
    { name = "The Emperor's Birthday", date = "02-23", substitute = "next_monday", countries = { "JP" } },
    { name = "Vernal Equinox Day", date = "03-20", substitute = "next_monday", countries = { "JP" } },
    { name = "Showa Day", date = "04-29", substitute = "next_monday", countries = { "JP" } },
    { name = "Constitution Day", date = "05-03", countries = { "JP" } },
    { name = "Greenery Day", date = "05-04", substitute = "next_monday", countries = { "JP" } },
    { name = "Children's Day", date = "05-05", substitute = "next_monday", countries = { "JP" } },
    { name = "Marine Day", month = 7, weekday = "monday", week = 3, countries = { "JP" } },
    { name = "Mountain Day", date = "08-11", substitute = "next_monday", countries = { "JP" } },
    { name = "Respect for the Aged Day", month = 9, weekday = "monday", week = 3, countries = { "JP" } },
    { name = "Autumnal Equinox Day", date = "09-23", substitute = "next_monday", countries = { "JP" } },
    { name = "Sports Day", month = 10, weekday = "monday", week = 2, countries = { "JP" } },
    { name = "Culture Day", date = "11-03", substitute = "next_monday", countries = { "JP" } },
    { name = "Labour Thanksgiving Day", date = "11-23", substitute = "next_monday", countries = { "JP" } },
    { name = "Independence Movement Day", date = "03-01", countries = { "KR" } },
    { name = "Children's Day", date = "05-05", countries = { "KR" } },
    { name = "Korean Memorial Day", date = "06-06", countries = { "KR" } },
    { name = "Korean National Foundation Day", date = "10-03", countries = { "KR" } },
    { name = "Hangul Day", date = "10-09", countries = { "KR" } },
    -- The United Kingdom, Ireland, the United States, Canada and Australia.
    { name = "Early May bank holiday", month = 5, weekday = "monday", week = 1, countries = { "GB", "IE" } },
    { name = "Spring bank holiday", month = 5, weekday = "monday", week = -1, countries = { "GB" } },
    { name = "Summer bank holiday", month = 8, weekday = "monday", week = -1, countries = { "GB" } },
    { name = "August holiday", month = 8, weekday = "monday", week = 1, countries = { "IE", "IS" } },
    { name = "October holiday", month = 10, weekday = "monday", week = -1, countries = { "IE" } },
    { name = "Memorial Day", month = 5, weekday = "monday", week = -1, countries = { "US" } },
    { name = "Labour Day", month = 9, weekday = "monday", week = 1, countries = { "CA", "US" } },
    { name = "Thanksgiving", month = 11, weekday = "thursday", week = 4, countries = { "US" } },
    { name = "Thanksgiving", month = 10, weekday = "monday", week = 2, countries = { "CA" } },
    { name = "Anzac Day", date = "04-25", countries = { "AU", "NZ" } },
    -- Each country's own day, one of celebrations.
    { name = "National Day", festival = true, dates = {
      AE = "12-02", AT = "10-26", AU = "01-26", BE = "07-21", BG = "03-03", BH = "12-16", BN = "02-23",
      CA = "07-01", CH = "08-01", CM = "05-20", CN = "10-01", CZ = "10-28", DE = "10-03", EG = "07-23",
      ES = "10-12", FR = "07-14", GR = "03-25", HK = "10-01", HR = "05-30", HU = "08-20", IE = "03-17",
      IR = "02-11", IS = "06-17", IT = "06-02", KR = "08-15", KW = "02-25", LA = "12-02", LU = "06-23",
      MY = "08-31", NL = "04-27", NO = "05-17", NZ = "02-06", OM = "11-18", PT = "06-10", QA = "12-18",
      RO = "12-01", RS = "02-15", SA = "09-23", SE = "06-06", SG = "08-09", SI = "06-25", SK = "09-01",
      TH = "12-05", TR = "10-29", TW = "10-10", VN = "09-02", ZA = "04-27"
    } },
    { name = "Independence Day", festival = true, dates = {
      AR = "07-09", BD = "03-26", BO = "08-06", BR = "09-07", CI = "08-07", CL = "09-18", CO = "07-20",
      CR = "09-15", CY = "10-01", DZ = "07-05", EC = "08-10", EE = "02-24", FI = "12-06", GH = "03-06",
      ID = "08-17", IN = "08-15", JO = "05-25", KE = "12-12", KH = "11-09", LB = "11-22", LK = "02-04",
      LT = "02-16", LV = "11-18", MA = "11-18", MM = "01-04", MT = "09-21", MV = "07-26", MX = "09-16",
      NG = "10-01", PE = "07-28", PH = "06-12", PK = "08-14", PL = "11-11", PY = "05-15", SN = "04-04",
      TN = "03-20", TZ = "12-09", UA = "08-24", UG = "10-09", US = "07-04", UY = "08-25", VE = "07-05"
    } },
    { name = "Republic Day", dates = { IN = "01-26", KZ = "10-25", TN = "07-25" } },
  },
}
