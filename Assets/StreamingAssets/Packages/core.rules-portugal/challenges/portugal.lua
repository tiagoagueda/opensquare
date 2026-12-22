-- Challenges the Portuguese state offers a município (issue #651; the format is in
-- docs/RULESETS.md "Challenges" and core.rules/challenges/default.lua). Named after
-- the state's programmes: the Plano de Recuperação e Resiliência (PRR), Portugal 2030
-- and the Fundo Ambiental. Amounts in euros, for a município that starts with
-- 10 million.

return {
  { id = "prr_schools", name = "Recovery plan: every child within reach of a primary school", picture = "backpack",
    at_least = { served_primary_school = 0.95 },
    offer_when = "population >= 1500 and served_primary_school < 0.8",
    deadline_months = 48, reward = 1300000, cooldown_years = 3 },

  { id = "prr_health", name = "Recovery plan: a health centre within reach of every home", picture = "heart-pulse",
    at_least = { served_health = 0.9 },
    offer_when = "population >= 1000 and served_health < 0.7",
    deadline_months = 36, reward = 1000000, cooldown_years = 3 },

  { id = "pt2030_sewage", name = "Portugal 2030: all sewage collected and treated", picture = "waves",
    at_least = { sewage_collected = 0.95, sewage_treated = 0.99 },
    offer_when = "population >= 2000 and sewage_treated < 0.9",
    deadline_months = 48, reward = 1800000, cooldown_years = 4 },

  { id = "pt2030_water", name = "Portugal 2030: drinking water for every home", picture = "droplet",
    at_least = { water_supplied = 0.99 },
    offer_when = "population >= 1000 and water_supplied < 0.95",
    deadline_months = 24, reward = 900000, cooldown_years = 3 },

  { id = "fundo_ambiental_transit", name = "Environmental fund: a first public transport line", picture = "bus",
    at_least = { transit_lines = 1 },
    offer_when = "population >= 2000 and transit_lines < 1",
    deadline_months = 24, reward = 700000, cooldown_years = 2 },

  { id = "pt2030_commutes", name = "Portugal 2030: commutes under 25 minutes on average", picture = "clock",
    at_most = { commute_minutes = 25 },
    offer_when = "population >= 5000 and commute_minutes > 30",
    deadline_months = 48, reward = 2000000, cooldown_years = 4 },

  { id = "pt2030_jobs", name = "Portugal 2030: unemployment under 7 %", picture = "briefcase",
    at_most = { unemployment_rate = 0.07 },
    offer_when = "population >= 2000 and unemployment_rate > 0.1",
    deadline_months = 36, reward = 1300000, cooldown_years = 3 },

  { id = "civil_protection_fire", name = "Civil protection: every home within reach of a fire station", picture = "flame",
    at_least = { served_fire = 0.95 },
    offer_when = "population >= 800 and served_fire < 0.7",
    deadline_months = 36, reward = 700000, cooldown_years = 3 },
}
