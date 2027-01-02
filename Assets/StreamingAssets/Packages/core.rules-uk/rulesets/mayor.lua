-- England, a council with a directly elected mayor in place of a leader. The
-- residents elect the mayor, who chooses two or more councillors, at most nine,
-- for the cabinet (Local Government Act 2000, s. 9C).
--
-- A few councils have one: Watford, a district, elected its mayor on 7 May
-- 2026 (Institute for Government, not an official source). This file has the
-- powers of a unitary authority. The English Devolution and Community
-- Empowerment Act 2026 (c. 23, Schedule 29, legislation.gov.uk) allows no new
-- ones; a council that has a mayor may keep it or change to a leader.
--
-- Checked 23 December 2026 (issue #1414). "Unconfirmed" marks what no official
-- page read that day says; "game value" marks a figure chosen for play. The
-- sources are those of rulesets/district.lua in this package.
--
-- The council needs two thirds to change a mayor's budget (unconfirmed). The
-- game asks it for a simple majority to pass it.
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
  id = "mayor",
  name = "England: council with an elected mayor",
  description = "An English unitary council whose mayor the residents elect directly. The mayor chooses the cabinet; the council votes the budget and the council tax.",
  governance = "mayor",
  country = "GB",
  -- The pound, before the amount. The game's prices are in euros (docs/RULESETS.md "Currency").
  currency = { code = "GBP", symbol = "£", format = "{symbol}{amount}", price_scale = 0.83 },

  -- Elections -----------------------------------------------------------------
  -- Council and mayor on the same day, every four years (Local Government
  -- Act 2000, s. 9H: a mayor's term is four years). The game has no separate
  -- ballot for the mayor: the head of the list with the most votes wins, which
  -- is what most votes for the mayor would give. The cycle year is Medway's;
  -- councils with a mayor vote in different years.
  -- Councillors are elected ward by ward, most votes first. The game counts
  -- one list per party for the whole town, so the first list's bonus (a game
  -- value) stands in for the way wards favour it.
  elections = {
    term_years = 4,
    cycle_year = 2023,
    window = { from = { month = 5, day = 1 }, to = { month = 5, day = 7 } },
    weekday = "thursday",
    mayor_from = "council",
    -- Mayors of combined authorities serve four years. The years differ: 2024
    -- and 2028 in the East Midlands, 2025 and 2029 in Greater Lincolnshire
    -- (gov.uk, English devolution area factsheets).
    region = { term_years = 4, cycle_year = 2024, month = 5, day = 2, counted_by = "residents" },
    bodies = {
      -- Game value: these councils have about 40 to 60 councillors.
      { id = "council", name = "Council", method = "dhondt", tie_break = "lot",
        majority_bonus = 0.15, seats = 46 },
    },
  },

  -- What needs a vote ---------------------------------------------------------
  -- "mayor" is the ruleset word for the head office: here the elected mayor.
  approvals = {
    -- Only the full council can set the council tax (Local Government
    -- Finance Act 1992, s. 67) and it sets the budget that goes with it.
    budget               = { by = "council" },
    tax_rate             = { by = "council" },
    fees                 = { by = "mayor" },
    -- The council decides what it can afford to borrow (Local Government Act 2003, s. 3).
    loan                 = { by = "council" },
    -- A local plan: six weeks of consultation, an examination by the
    -- government's inspector, then the council adopts it. Unconfirmed.
    land_use_plan_change = { by = "council", consultation_days = 42, state_opinion = true },
    expropriation        = { by = "state" },                                       -- compulsory purchase orders are confirmed by the Secretary of State; unconfirmed
    contested_project    = { by = "council", consultation_days = 21 },    -- the planning committee, after 21 days' notice; unconfirmed
    works                = { by = "mayor" },
    service_level        = { by = "mayor" },
    transit_line         = { by = "mayor" },
    sell_land            = { by = "mayor" },
    concession           = { by = "mayor" },
    annexation           = { by = "state" },                                       -- boundaries and mergers are changed by order of the Secretary of State
    merger               = { by = "state" },
    heritage_demolition  = { by = "council", consultation_days = 21, state_opinion = true },   -- listed building consent; unconfirmed
    bankruptcy           = { by = "state" },                                       -- a council cannot go bankrupt: it stops new spending and the government sends commissioners; unconfirmed
    policy               = { by = "mayor" },
    environmental_permit = { by = "council", consultation_days = 21 },             -- quarries and mines: the council is also the minerals planning authority
    agreement            = { by = "mayor" },
  },

  -- Taxes ---------------------------------------------------------------------
  -- Council tax: the council's part covers what a district and a county set
  -- between them. The rates are Folkestone & Hythe's 2026-27 sums (district
  -- £313.92 and county £1,758.60; police £285.15 and fire £99.81) over its
  -- average house price (£311,000 in October 2026, Office for National
  -- Statistics); no unitary council's own bill was looked up. The eight bands
  -- of April 1991 values are not modelled.
  taxes = {
    -- Who lives in the home pays council tax, a tenant too (Local Government
    -- Finance Act 1992, s. 6): rented_home_payer.
    -- A rise of 5 % or more, 2 % of it for adult social care, needs a local
    -- referendum (2026-27). The game has no yearly limit, so the range is a
    -- game value.
    { id = "council_tax_homes", name = "Council tax", base = "assessed_value",
      default_rate = 0.0067, min_rate = 0.0050, max_rate = 0.0090, rented_home_payer = "resident" },
    { id = "council_tax_precepts_homes", name = "Council tax, police and fire", base = "assessed_value",
      set_by = "state", default_rate = 0.0012, rented_home_payer = "resident" },
    -- Business rates: the government sets the multiplier (43.2p or 48p in the
    -- pound of yearly rent for most premises in 2026-27). At a rent of about
    -- 5 % of the value (a game value) that is about 2 % of the value. The
    -- council keeps 49 %: the district's 40 % and the county's 9 %
    -- (unconfirmed as a unitary's own figure).
    { id = "business_rates", name = "Business rates", base = "assessed_value",
      set_by = "state", default_rate = 0.02, municipal_share = 0.49 },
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
  -- One council does what a district and a county do. "intermunicipal" is the
  -- combined authority, which runs transport.
  services = {
    police = "state",                          -- the police and crime commissioner, or the combined authority's mayor
    fire = "intermunicipal",                   -- a fire authority over several councils
    health = "state",                          -- the NHS
    hospitals = "state",
    ["education.primary"] = "municipality",
    ["education.secondary"] = "municipality",
    ["education.higher"] = "state",
    social_care = "municipality",
    garbage = "municipality",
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
    parking = { off_street = "municipality", street = "municipality" },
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
