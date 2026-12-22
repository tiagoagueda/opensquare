-- The services of Europe's east and north (wave 15, issue #1453; docs/design/SERVICES.md): an
-- Orthodox church and a timber church for worship, a panel school, a polyclinic, an ice rink and a
-- house of culture. Each category is declared again here so this pack loads alone; the same id and
-- name replace each other (as in civic.lua). Amounts are euros (upkeep a month, build cost once).
return {
  categories = {
    { id = "civic", name = "Civic buildings", icon = "landmark" },
    { id = "sports", name = "Sports", icon = "trophy" },
    { id = "worship", name = "Places of worship", icon = "users" },
    { id = "education.primary", name = "Primary schools", icon = "backpack" },
    { id = "health", name = "Healthcare", icon = "heart-pulse" },
  },
  services = {
    { id = "worship.orthodox_church", name = "Church with onion domes", category = "worship",
      assets = { "core.region-europe-extra/onion-dome-church" },
      demand = "residents", capacity = 7000, staff = 4,
      upkeep = 9000, build_cost = 2600000,
      range = 1800, travel = "walk", minutes = 18,
      effects = { worship = 75, quality = 3 } },

    { id = "worship.timber_church", name = "Timber church", category = "worship",
      assets = { "core.region-europe-extra/timber-church" },
      demand = "residents", capacity = 1500, staff = 1,
      upkeep = 2500, build_cost = 600000,
      range = 1200, travel = "walk", minutes = 14,
      effects = { worship = 65, quality = 2 } },

    -- The standard school of a neighbourhood: a big three-storey building, so more pupils than the
    -- European primary school and a shelter for more people.
    { id = "education.panel_school", name = "Panel school", category = "education.primary",
      assets = { "core.region-europe-extra/panel-school" },
      demand = "primary_pupils", capacity = 600, staff = 55,
      upkeep = 140000, build_cost = 8500000,
      range = 1000,
      shelter = 300,
      effects = { school = 70, quality = 3 } },

    { id = "health.polyclinic", name = "Polyclinic", category = "health",
      assets = { "core.region-europe-extra/polyclinic" },
      demand = "residents", capacity = 25000, staff = 110,
      upkeep = 420000, build_cost = 9000000,
      range = 3000, travel = "drive", minutes = 12,
      effects = { healthcare = 85, quality = 2 } },

    { id = "sports.ice_rink", name = "Ice rink", category = "sports",
      assets = { "core.region-europe-extra/ice-rink-arena" },
      demand = "residents", capacity = 6000, staff = 20,
      upkeep = 180000, build_cost = 12000000,
      range = 3000, travel = "drive", minutes = 15,
      effects = { leisure = 45, quality = 4 } },

    { id = "civic.house_of_culture", name = "House of culture", category = "civic",
      assets = { "core.region-europe-extra/house-of-culture" },
      demand = "residents", capacity = 30000, staff = 35,
      upkeep = 200000, build_cost = 9500000,
      range = 3000, travel = "drive", minutes = 15,
      effects = { leisure = 40, quality = 3 } },
  },
}
