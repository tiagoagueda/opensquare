-- Fiscal profiles for England (core.rules-uk): the money matters the rulesets
-- do not set themselves. Format: core.economy/economy/fiscal.lua. In the
-- game's euros, at £0.83 to the euro.
--
-- Only the National Living Wage was looked up (23 December 2026, issue #1414).
-- The government's grant, the project grants, the bank's terms and the help
-- after a disaster are game values, to be tuned after play.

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
    -- The game has the town pay half of what the county runs in it, so the
    -- grant is higher than a district gets in England.
    transfers = {
      { id = "settlement", name = "Local government finance settlement", per_resident_per_year = 150 },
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
    -- Lower than the district's: a unitary council keeps most of the council tax.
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
