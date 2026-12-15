-- Challenges the French state offers a commune (issue #651; the format is in
-- docs/RULESETS.md "Challenges" and core.rules/challenges/default.lua). Named after
-- the state's programmes: the Fonds vert, the water agencies, the Dotation de soutien
-- à l'investissement local (DSIL), Petites villes de demain and Action cœur de ville.
-- Amounts in euros, for a commune that starts with 10 million.

return {
  { id = "dsil_schools", name = "DSIL: every child within reach of a primary school", picture = "backpack",
    at_least = { served_primary_school = 0.95 },
    offer_when = "population >= 1500 and served_primary_school < 0.8",
    deadline_months = 48, reward = 1500000, cooldown_years = 3 },

  { id = "health_centres", name = "Medical deserts plan: a doctor within reach of every home", picture = "heart-pulse",
    at_least = { served_health = 0.9 },
    offer_when = "population >= 1000 and served_health < 0.7",
    deadline_months = 36, reward = 1200000, cooldown_years = 3 },

  { id = "water_agency_sewage", name = "Water agency: all sewage collected and treated", picture = "waves",
    at_least = { sewage_collected = 0.95, sewage_treated = 0.99 },
    offer_when = "population >= 2000 and sewage_treated < 0.9",
    deadline_months = 48, reward = 2200000, cooldown_years = 4 },

  { id = "water_agency_supply", name = "Water agency: drinking water for every home", picture = "droplet",
    at_least = { water_supplied = 0.99 },
    offer_when = "population >= 1000 and water_supplied < 0.95",
    deadline_months = 24, reward = 1000000, cooldown_years = 3 },

  { id = "everyday_mobility", name = "Everyday mobility: a first public transport line", picture = "bus",
    at_least = { transit_lines = 1 },
    offer_when = "population >= 2000 and transit_lines < 1",
    deadline_months = 24, reward = 900000, cooldown_years = 2 },

  { id = "fonds_vert_commutes", name = "Fonds vert: commutes under 25 minutes on average", picture = "clock",
    at_most = { commute_minutes = 25 },
    offer_when = "population >= 5000 and commute_minutes > 30",
    deadline_months = 48, reward = 2500000, cooldown_years = 4 },

  { id = "petites_villes_jobs", name = "Petites villes de demain: unemployment under 7 %", picture = "briefcase",
    at_most = { unemployment_rate = 0.07 },
    offer_when = "population >= 2000 and unemployment_rate > 0.1",
    deadline_months = 36, reward = 1500000, cooldown_years = 3 },

  { id = "coeur_de_ville", name = "Action cœur de ville: no more than 10 abandoned buildings", picture = "house",
    at_most = { abandoned_buildings = 10 },
    offer_when = "population >= 3000 and abandoned_buildings > 25",
    deadline_months = 48, reward = 2000000, cooldown_years = 4 },
}
