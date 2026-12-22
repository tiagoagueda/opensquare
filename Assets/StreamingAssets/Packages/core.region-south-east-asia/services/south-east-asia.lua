-- Service types of South-East Asia (issue #970, wave 15): the pack's own schools, health post and hospital,
-- police post and fire station with the region's vehicles, wats, mosques, churches and the town hall.
-- Each type points at the pack's models; the game hides a type whose buildings are all out of the active
-- regions. Categories are declared again so this pack loads alone (the same id and name replace each other).
-- Amounts are euros (upkeep a month, build cost once), a little below the European ones.
local P = "core.region-south-east-asia/"

return {
  categories = {
    { id = "education.primary", name = "Primary schools", icon = "backpack" },
    { id = "education.secondary", name = "Secondary schools", icon = "graduation-cap" },
    { id = "health", name = "Healthcare", icon = "heart-pulse" },
    { id = "hospitals", name = "Hospitals", icon = "hospital" },
    { id = "police", name = "Police", icon = "shield" },
    { id = "fire", name = "Fire and rescue", icon = "flame" },
    { id = "civic", name = "Civic buildings", icon = "landmark" },
    { id = "worship", name = "Places of worship", icon = "users" },
  },
  services = {
    { id = "education.primary-sea", name = "Primary school", category = "education.primary",
      assets = { P .. "sea-primary-school" },
      demand = "primary_pupils", capacity = 400, staff = 22,
      upkeep = 36000, build_cost = 2400000,
      range = 1000,
      shelter = 300,
      effects = { school = 75, quality = 3 } },

    { id = "education.secondary-sea", name = "Secondary school", category = "education.secondary",
      assets = { P .. "sea-secondary-school" },
      demand = "secondary_pupils", capacity = 1100, staff = 70,
      upkeep = 120000, build_cost = 8000000,
      range = 2200,
      shelter = 500,
      effects = { school = 75, quality = 3 } },

    { id = "health.post-sea", name = "Community health post", category = "health",
      assets = { P .. "sea-health-post" },
      demand = "residents", capacity = 9000, staff = 24,
      upkeep = 70000, build_cost = 1500000,
      range = 2500, travel = "drive", minutes = 10,
      effects = { healthcare = 70, quality = 2 } },

    { id = "health.hospital-sea", name = "District hospital", category = "hospitals",
      assets = { P .. "sea-hospital" },
      demand = "residents", capacity = 120000, beds = 400, staff = 1300,
      upkeep = 3800000, build_cost = 60000000,
      range = 12000, travel = "drive", minutes = 20,
      effects = { healthcare = 30, quality = 2 },
      vehicles = { count = 6, kind = "ambulance", length = 5.6, speed = 120,
                   service_time = 180, asset = P .. "sea-ambulance" } },

    { id = "police.post-sea", name = "Police post", category = "police",
      assets = { P .. "sea-police-post" },
      demand = "residents", capacity = 6000, staff = 16,
      upkeep = 30000, build_cost = 700000,
      range = 1500, travel = "drive",
      effects = { safety = 55, quality = 1 },
      vehicles = { count = 3, kind = "police", length = 4.5, speed = 120,
                   service_time = 90, asset = P .. "sea-police-car" } },

    { id = "fire.station-sea", name = "Fire station", category = "fire",
      assets = { P .. "sea-fire-station" },
      demand = "residents", capacity = 50000, staff = 36,
      upkeep = 105000, build_cost = 2800000,
      range = 3500, travel = "drive",
      effects = { fire = 70, quality = 2 },
      vehicles = { count = 4, kind = "fire", length = 8.1, speed = 90,
                   service_time = 300, asset = P .. "sea-fire-engine" } },

    { id = "civic.town_hall-sea", name = "Town hall", category = "civic",
      assets = { P .. "sea-town-hall" },
      demand = "residents", capacity = 250000, staff = 100,
      upkeep = 320000, build_cost = 8000000,
      range = 20000, travel = "drive", minutes = 30,
      effects = { quality = 3 } },

    { id = "worship.wat-sea", name = "Buddhist temple", category = "worship",
      assets = { P .. "sea-wat" },
      demand = "residents", capacity = 7000, staff = 4,
      upkeep = 5000, build_cost = 1600000,
      range = 1800, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 3 } },

    { id = "worship.masjid-sea", name = "Mosque", category = "worship",
      assets = { P .. "sea-masjid" },
      demand = "residents", capacity = 6000, staff = 5,
      upkeep = 6000, build_cost = 1800000,
      range = 2000, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 2 } },

    { id = "worship.church-sea", name = "Church", category = "worship",
      assets = { P .. "sea-church" },
      demand = "residents", capacity = 5000, staff = 3,
      upkeep = 5000, build_cost = 1500000,
      range = 1500, travel = "walk", minutes = 15,
      effects = { worship = 70, quality = 2 } },
  },
}
