-- Challenges the state offers a town under the North American rules (issues #651,
-- #965; docs/RULESETS.md "Challenges"): the default rules' own list. A few times a
-- year one whose offer_when holds is offered on the goal card; accepted, it is paid in
-- full (reward, in euros) when its goal holds by the deadline, counted from the day it
-- is accepted, and costs nothing when missed. Declined, missed or left unanswered, it
-- may come back after cooldown_years; once met it is not offered again.
--
-- Goals use the statistics of docs/RULESETS.md "Statistics", in the units scripts
-- see: shares as fractions, money in euros, commutes in minutes. A "served_" share
-- means within reach of a building of that service with a place free.

return {
  { id = "primary_schools", name = "Every child within reach of a primary school", picture = "backpack",
    at_least = { served_primary_school = 0.95 },
    offer_when = "population >= 1500 and served_primary_school < 0.8",
    deadline_months = 48, reward = 1500000, cooldown_years = 3 },

  { id = "health_for_all", name = "A doctor within reach of every home", picture = "heart-pulse",
    at_least = { served_health = 0.9 },
    offer_when = "population >= 1000 and served_health < 0.7",
    deadline_months = 36, reward = 1200000, cooldown_years = 3 },

  { id = "fire_cover", name = "Every home within reach of a fire station", picture = "flame",
    at_least = { served_fire = 0.95 },
    offer_when = "population >= 800 and served_fire < 0.7",
    deadline_months = 36, reward = 800000, cooldown_years = 3 },

  { id = "sewage_treated", name = "All sewage collected and treated", picture = "waves",
    at_least = { sewage_collected = 0.95, sewage_treated = 0.99 },
    offer_when = "population >= 2000 and sewage_treated < 0.9",
    deadline_months = 48, reward = 2000000, cooldown_years = 4 },

  { id = "clean_water", name = "Drinking water for every home", picture = "droplet",
    at_least = { water_supplied = 0.99 },
    offer_when = "population >= 1000 and water_supplied < 0.95",
    deadline_months = 24, reward = 1000000, cooldown_years = 3 },

  { id = "reliable_power", name = "Electricity for every home", picture = "zap",
    at_least = { power_supplied = 0.99 },
    offer_when = "population >= 1000 and power_supplied < 0.95",
    deadline_months = 24, reward = 1000000, cooldown_years = 3 },

  { id = "short_commutes", name = "Commutes under 25 minutes on average", picture = "clock",
    at_most = { commute_minutes = 25 },
    offer_when = "population >= 5000 and commute_minutes > 30",
    deadline_months = 48, reward = 2500000, cooldown_years = 4 },

  { id = "first_transit_line", name = "A first public transport line", picture = "bus",
    at_least = { transit_lines = 1 },
    offer_when = "population >= 2000 and transit_lines < 1",
    deadline_months = 24, reward = 800000, cooldown_years = 2 },

  { id = "jobs_for_all", name = "Unemployment under 6 %", picture = "briefcase",
    at_most = { unemployment_rate = 0.06 },
    offer_when = "population >= 2000 and unemployment_rate > 0.1",
    deadline_months = 36, reward = 1500000, cooldown_years = 3 },
}
