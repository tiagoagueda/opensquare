-- Fiscal profiles for England (core.rules-uk): the money matters the rulesets
-- do not set themselves. Format: core.economy/economy/fiscal.lua. In the
-- game's euros, at £0.83 to the euro.
--
-- The National Living Wage and the district's grant were looked up (23 December
-- 2026, issue #1414). The unitary councils' grant, the project grants, the
-- bank's terms and the help after a disaster are game values, to be tuned
-- after play.

-- £12.71 an hour from 1 April 2026 for people of 21 and over (gov.uk), at 37.5
-- hours a week: £2,065 a month.
local LIVING_WAGE_MONTH = 2488

-- Councils borrow from the Public Works Loan Board, whose rate follows the
-- government's own (0.8 points above gilts: Debt Management Office technical
-- note, 2026). The level here is a game value.
local BANK = { base_interest = 0.055, risk_premium = 0.015, max_years = 50, overdraft_interest = 0.065 }

-- The Bellwin scheme refunds councils' emergency costs above a threshold.
-- Shares and sums are game values.
local RECOVERY = { id = "bellwin", name = "Bellwin scheme", min_loss = 500000,
                   public_share = 0.5, private_aid = 0.0, delay_days = 90 }

return {
  {
    ruleset = "core.rules-uk/district",
    -- Folkestone & Hythe's revenue support grant for 2026-27 is £6.667 million
    -- (its cabinet report C/25/81 of 11 February 2026, on the provisional
    -- settlement; read in a copy on another site) for a little over 100,000
    -- people: about £62, or €75, each. It pays nothing for the county's
    -- services.
    transfers = {
      { id = "settlement", name = "Local government finance settlement", per_resident_per_year = 75 },
    },
    grants = {
      { id = "local_transport", name = "Local transport grant", amount = 1500000, co_funding = 0.3,
        deadline_months = 36, requires = "transit" },
      { id = "affordable_homes", name = "Affordable homes grant", amount = 1200000, co_funding = 0.6,
        deadline_months = 36, requires = "social_housing" },
    },
    bank = BANK,
    minimum_wage_month = LIVING_WAGE_MONTH,
    starting_cash = 10000000, -- a first neighbourhood before taxes come in (#882)
    state_income_tax = 0,     -- councils get no share of the income tax
    recovery = RECOVERY,
  },
  {
    ruleset = "core.rules-uk/unitary",
    -- Game value: a unitary council pays for much more than a district, but
    -- keeps most of the council tax.
    transfers = {
      { id = "settlement", name = "Local government finance settlement", per_resident_per_year = 80 },
    },
    grants = {
      { id = "school_places", name = "School places grant", amount = 1500000, co_funding = 0.2,
        deadline_months = 30, requires = "school" },
      { id = "local_transport", name = "Local transport grant", amount = 1500000, co_funding = 0.3,
        deadline_months = 36, requires = "transit" },
      { id = "affordable_homes", name = "Affordable homes grant", amount = 1200000, co_funding = 0.6,
        deadline_months = 36, requires = "social_housing" },
    },
    bank = BANK,
    minimum_wage_month = LIVING_WAGE_MONTH,
    starting_cash = 10000000, -- a first neighbourhood before taxes come in (#882)
    state_income_tax = 0,     -- councils get no share of the income tax
    recovery = RECOVERY,
  },
  {
    ruleset = "core.rules-uk/mayor",
    -- As the unitary authority's.
    transfers = {
      { id = "settlement", name = "Local government finance settlement", per_resident_per_year = 80 },
    },
    grants = {
      { id = "school_places", name = "School places grant", amount = 1500000, co_funding = 0.2,
        deadline_months = 30, requires = "school" },
      { id = "local_transport", name = "Local transport grant", amount = 1500000, co_funding = 0.3,
        deadline_months = 36, requires = "transit" },
      { id = "affordable_homes", name = "Affordable homes grant", amount = 1200000, co_funding = 0.6,
        deadline_months = 36, requires = "social_housing" },
    },
    bank = BANK,
    minimum_wage_month = LIVING_WAGE_MONTH,
    starting_cash = 10000000, -- a first neighbourhood before taxes come in (#882)
    state_income_tax = 0,     -- councils get no share of the income tax
    recovery = RECOVERY,
  },
}
