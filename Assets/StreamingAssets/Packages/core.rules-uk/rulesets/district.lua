-- England, a district council under a county council: the two-tier case, with
-- Folkestone & Hythe in Kent as the model. The district runs planning,
-- housing, waste collection and the council tax bill; the county runs
-- schools, roads, transport, social care, libraries, fire and waste disposal.
--
-- Checked 23 December 2026 (issue #1414). "Unconfirmed" marks what no official
-- page read that day says; "game value" marks a figure chosen for play.
--
--   gov.uk/understand-how-your-council-works        who does what
--   Local Government Act 1972, s. 7                 councillors serve four years; whole-council elections
--   Representation of the People Act 1983, s. 37    elections on the first Thursday in May
--   gov.uk, Election timetable in England           whole council in 2027, 2031 and every fourth year
--   Local Government Act 2000, s. 9C                leader and cabinet
--   Local Government Finance Act 1992, s. 67        the full council sets the council tax
--   folkestone-hythe.gov.uk, council tax financial information 2026-2027
--   HC 1605 (9 February 2026), Annex A              how far council tax may rise without a referendum
--   gov.uk, NNDR1 guidance notes; Business Rates Information Letter 5/2025
--
-- Changes on their way, not in this file. The government chose four unitary
-- councils for Kent in July 2026, then withdrew the decision in October 2026
-- and is reviewing it, so Kent still has two tiers (dates not checked against
-- the government's own text). The English Devolution and Community
-- Empowerment Act 2026 (c. 23, s. 61 and Schedule 29, legislation.gov.uk) moves
-- councils run by committees to a leader and cabinet, which is how Folkestone &
-- Hythe already works.
--
-- Units: rates are fractions, money in euros. Format: docs/RULESETS.md.

-- Pounds for one of the game's euros: about 0.83 in December 2026 (HMRC's
-- monthly rate for customs and VAT, 0.8331).
local POUNDS_PER_EURO = 0.83

-- Upper end of each stamp duty bracket in pounds, and its rate.
local SDLT_BANDS = {
  { 125000, 0 }, { 250000, 0.02 }, { 925000, 0.05 }, { 1500000, 0.10 }, { 1e12, 0.12 },
}

return {
  id = "district",
  name = "England: district and county",
  country = "GB",
  -- The pound, before the amount. The game's prices are in euros (docs/RULESETS.md "Currency").
  currency = { code = "GBP", symbol = "£", format = "{symbol}{amount}", price_scale = 0.83 },
  description = "An English district council, led by a leader the councillors choose, under a county council that runs schools, roads and transport. The district keeps a small part of the council tax.",

  -- Leader, cabinet and councillors, the county council, the government
  -- (governance/district.lua in this package).
  governance = "district",

  -- Elections -----------------------------------------------------------------
  -- The whole council every four years: 4 May 2023, then May 2027 (the
  -- council's and the government's own pages); the first Thursday is the 6th.
  -- Councillors are elected ward by ward, most votes first. The game counts
  -- one list per party for the whole town, so the first list's bonus (a game
  -- value) stands in for the way wards favour it.
  elections = {
    term_years = 4,
    cycle_year = 2023,
    window = { from = { month = 5, day = 1 }, to = { month = 5, day = 7 } },
    weekday = "thursday",
    -- The councillors elect the leader: the head of the list that won.
    mayor_from = "district_council",
    -- Kent County Council: elected 1 May 2025, every four years, next on
    -- 3 May 2029 (its page was only seen in a search result). The game takes
    -- one fixed day.
    region = { term_years = 4, cycle_year = 2025, month = 5, day = 3, counted_by = "residents" },
    bodies = {
      -- Folkestone & Hythe has 30 councillors.
      { id = "district_council", name = "District council", method = "dhondt", tie_break = "lot",
        majority_bonus = 0.15, seats = 30 },
    },
  },

  -- What needs a vote ---------------------------------------------------------
  -- "mayor" is the ruleset word for the head office: here the leader of the council.
  approvals = {
    -- Only the full council can set the council tax (Local Government
    -- Finance Act 1992, s. 67) and it sets the budget that goes with it.
    budget               = { by = "district_council" },
    tax_rate             = { by = "district_council" },
    fees                 = { by = "mayor" },
    -- The council decides what it can afford to borrow (Local Government Act 2003, s. 3).
    loan                 = { by = "district_council" },
    -- A local plan: six weeks of consultation, an examination by the
    -- government's inspector, then the council adopts it. Unconfirmed.
    land_use_plan_change = { by = "district_council", consultation_days = 42, state_opinion = true },
    expropriation        = { by = "state" },                                       -- compulsory purchase orders are confirmed by the Secretary of State; unconfirmed
    -- What contested_projects lists is the county's to decide, as the waste
    -- and minerals planning authority, after 21 days' notice (unconfirmed).
    contested_project    = { by = "region", consultation_days = 21 },
    works                = { by = "mayor" },
    service_level        = { by = "mayor" },
    transit_line         = { by = "mayor" },
    sell_land            = { by = "mayor" },
    concession           = { by = "mayor" },
    annexation           = { by = "state" },                                       -- boundaries and mergers are changed by order of the Secretary of State
    merger               = { by = "state" },
    heritage_demolition  = { by = "district_council", consultation_days = 21, state_opinion = true },   -- listed building consent; unconfirmed
    bankruptcy           = { by = "state" },                                       -- a council cannot go bankrupt: it stops new spending and the government sends commissioners; unconfirmed
    policy               = { by = "mayor" },
    environmental_permit = { by = "region", consultation_days = 21 },              -- quarries and mines: the county is the minerals planning authority
    agreement            = { by = "mayor" },
  },

  -- The default list, and the incinerator, which is also a waste plant.
  contested_projects = {
    "service:garbage.landfill",
    "service:garbage.incinerator",
    "utility:power.coal",
    "utility:power.nuclear",
    "utility:power.waste_to_energy",
    "utility:sewage.treatment_large",
  },

  -- Taxes ---------------------------------------------------------------------
  -- Council tax: one bill, several councils. For band D in Folkestone & Hythe
  -- in 2026-27: district £313.92, county £1,758.60, police £285.15, fire
  -- £99.81, in all £2,457.48 before the parish. The law bases it on eight
  -- bands of April 1991 values; the game charges a share of today's value, so
  -- the rates here are those sums over the district's average house price
  -- (£311,000 in October 2026, Office for National Statistics) and the bands
  -- are not modelled.
  taxes = {
    -- Who lives in the home pays council tax, a tenant too (Local Government
    -- Finance Act 1992, s. 6): rented_home_payer.
    -- The district's own part. A rise of 3 % or more that is also over £5
    -- needs a local referendum (2026-27). The game has no yearly limit, so the
    -- range is a game value.
    { id = "council_tax_homes", name = "Council tax, district", base = "assessed_value",
      default_rate = 0.0010, min_rate = 0.0007, max_rate = 0.0015, rented_home_payer = "resident" },
    -- What the district collects for others: county, police and fire. It
    -- cannot change it and keeps none of it.
    { id = "council_tax_precepts_homes", name = "Council tax, county, police and fire", base = "assessed_value",
      set_by = "state", default_rate = 0.0069, rented_home_payer = "resident" },
    -- Business rates: the government sets the multiplier (43.2p or 48p in the
    -- pound of yearly rent for most premises in 2026-27). At a rent of about
    -- 5 % of the value (a game value) that is about 2 % of the value. The
    -- district keeps 40 %, the county gets 9 %, fire 1 %, the government half.
    -- The tariffs, top-ups and levies that follow are not modelled.
    { id = "business_rates", name = "Business rates", base = "assessed_value",
      set_by = "state", default_rate = 0.02, municipal_share = 0.4 },
    { id = "corporation_tax", name = "Corporation tax", base = "taxable_profit",
      set_by = "state", default_rate = 0.25 },   -- main rate (gov.uk/corporation-tax-rates)
    { id = "vat", name = "VAT", base = "sale_price", period = "transaction",
      set_by = "state", default_rate = 0.20 },   -- standard rate (gov.uk/vat-rates)
    -- The buyer's tax on a home, by the brackets in tax_due below. The rate
    -- here is the middle bracket's; the state gets all of it.
    { id = "sdlt_transfer", name = "Stamp duty land tax", base = "sale_price", period = "transaction",
      set_by = "state", default_rate = 0.05 },
  },

  -- Stamp duty land tax on homes (gov.uk/stamp-duty-land-tax/residential-property-rates):
  -- nothing up to £125,000, 2 % to £250,000, 5 % to £925,000, 10 % to
  -- £1.5 million, 12 % above, and 5 % more on a home that is not the
  -- buyer's only one. The relief for first-time buyers is not modelled: the
  -- game does not know who they are. Thresholds are in pounds, turned into
  -- the game's euros. When god mode's state changes the rate, all move with it.
  tax_due = function(tax_id, base, rate, details)
    if tax_id ~= "sdlt_transfer" then return base * rate end
    local due, from = 0, 0
    for _, band in ipairs(SDLT_BANDS) do
      local to = band[1] / POUNDS_PER_EURO
      if base > from then due = due + (math.min(base, to) - from) * band[2] end
      from = to
    end
    if not (details and details.own_home) then due = due + base * 0.05 end
    return due * rate / 0.05
  end,

  -- Debt ----------------------------------------------------------------------
  -- No ceiling in law: each council works out how much it can afford to
  -- borrow and keeps it under review (Local Government Act 2003, s. 3). The
  -- game needs a figure to warn at: the default ruleset's, not an English one.
  debt = { revenue_multiple = 2.0, years = 3 },

  -- Services and networks -----------------------------------------------------
  -- The county pays for all of what it runs, from its own council tax. Those
  -- services are "state" here, the game's word for a level above that builds,
  -- runs and pays: the district cannot build, enlarge or close them, it asks
  -- for one and is answered (docs/POLITICS.md, "Lobbying the state"). With
  -- "intermunicipal" and no share to pay, the town would order them for free.
  -- The names are the service categories' own ids.
  services = {
    police = "state",                          -- the police and crime commissioner
    fire = "state",                            -- the county's fire authority
    ["education.primary"] = "state",           -- the county
    ["education.secondary"] = "state",         -- the county
    social_care = "state",                     -- the county
    ["education.higher"] = "state",
    health = "state",                          -- the NHS
    hospitals = "state",
    garbage = "shared",                        -- the district pays for collection, the county for disposal: half each, a game value
    parks = "municipality",
    deathcare = "municipality",
    social_housing = "municipality",
    post = "private",
    courts = "state",
    prisons = "state",
  },
  -- Water, sewers, electricity and gas belong to regulated companies in
  -- England. Here the town runs the local networks, as in the default rules,
  -- so that it can be played.
  networks = {
    power = { transmission = "state" },
    gas = { transmission = "state" },
    telecom = { backbone = "private", radio = "private" },
    rail = { heavy = "state", commuter = "state", high_speed = "state", metro = "intermunicipal", light_rail = "intermunicipal", tram = "intermunicipal" },
    transit = { authority = "intermunicipal", integrated_fares = "intermunicipal", bus = "intermunicipal" },
    parking = { off_street = "municipality", street = "intermunicipal" },
  },

  -- Zones ---------------------------------------------------------------------
  -- England does not zone land: the local plan allocates sites and each
  -- building needs planning permission. The game needs zones, so these are
  -- the default ruleset's kinds and figures, not English ones.
  land_use_classes = {
    { id = "residential_low",    name = "Houses",                 group = "residential",  icon = "house",       colour = "#9be07a", max_height_m = 10, max_floor_area_ratio = 0.6, max_site_coverage = 0.4, other_use_share = 0.05, front_setback_m = 5, parking_per_100m2 = 1 },
    { id = "residential_medium", name = "Terraces and low flats", group = "residential",  icon = "building",    colour = "#5cbf4a", max_height_m = 20, max_floor_area_ratio = 1.5, max_site_coverage = 0.6, other_use_share = 0.1, front_setback_m = 3, parking_per_100m2 = 0.8 },
    { id = "residential_high",   name = "Apartment blocks",       group = "residential",  icon = "building-2",  colour = "#2f8f2a", max_height_m = 60, max_floor_area_ratio = 3.0, max_site_coverage = 0.5, other_use_share = 0.15, front_setback_m = 3, parking_per_100m2 = 0.8 },
    { id = "mixed_centre",       name = "Town centre",            group = "mixed",        icon = "blocks",      colour = "#c878d2", plan = { "residential", "commercial" }, max_height_m = 35, max_floor_area_ratio = 3.0, max_site_coverage = 0.8, other_use_share = 0.5, parking_per_100m2 = 0.3 },
    { id = "commercial",         name = "Shops and offices",      group = "commercial",   icon = "store",       colour = "#5082e6", max_height_m = 25, max_floor_area_ratio = 2.0, max_site_coverage = 0.7, other_use_share = 0.2, front_setback_m = 3, parking_per_100m2 = 2 },
    { id = "industrial_light",   name = "Light industry",         group = "industrial",   icon = "warehouse",   colour = "#e6c83c", max_height_m = 20, max_floor_area_ratio = 1.0, max_site_coverage = 0.6, max_pollution_class = 1, other_use_share = 0.1, front_setback_m = 10, parking_per_100m2 = 1 },
    { id = "industrial_heavy",   name = "Heavy industry",         group = "industrial",   icon = "factory",     colour = "#c8742a", max_height_m = 45, max_floor_area_ratio = 0.8, max_site_coverage = 0.6, max_pollution_class = 3, front_setback_m = 15, parking_per_100m2 = 0.5 },
    { id = "agricultural",       name = "Farmland",               group = "agricultural", icon = "tractor",     colour = "#cdbe78", max_height_m = 10, max_floor_area_ratio = 0.05, max_pollution_class = 1 },
    { id = "natural",            name = "Natural area",           group = "natural",      icon = "trees" },
    { id = "protected",          name = "Nature reserve",         group = "protected",    icon = "leaf" },
  },

  -- Not set here, so the game's defaults apply: building times and permits,
  -- road and tunnel costs, railways, holidays, school terms and the road
  -- code, the side of the road included. Institutions and taxes came first
  -- (issue #1414).
}
