-- Sub-Saharan African service types (issue #973; docs/design/SERVICES.md): the region's own schools, clinics,
-- hospital, police, fire, worship and market buildings, offered next to the shared ones where the region is in force.
-- Written by hand, not by Tools/assets/region_africa.py. Amounts are euros (upkeep a month, build cost once).
-- The categories are the shared ones: a home is covered by one building of a category, whichever pack it is from.
local P = "core.region-africa/"
return {
  services = {
    { id = "education.primary.africa", name = "Primary school", category = "education.primary",
      assets = { P .. "af-primary-school" },
      demand = "primary_pupils", capacity = 400, staff = 12,
      upkeep = 14000, build_cost = 600000,
      range = 1500,
      shelter = 200,
      effects = { school = 70, quality = 3 } },

    { id = "education.secondary.africa", name = "Secondary school", category = "education.secondary",
      assets = { P .. "af-secondary-school" },
      demand = "secondary_pupils", capacity = 900, staff = 40,
      upkeep = 60000, build_cost = 3500000,
      range = 3000,
      shelter = 300,
      effects = { school = 72, quality = 3 } },

    { id = "health.clinic.africa", name = "Health clinic", category = "health",
      assets = { P .. "af-clinic" },
      demand = "residents", capacity = 10000, staff = 14,
      upkeep = 30000, build_cost = 900000,
      range = 3000, travel = "drive", minutes = 15,
      effects = { healthcare = 65, quality = 2 } },

    { id = "health.hospital.africa", name = "District hospital", category = "hospitals",
      assets = { P .. "af-district-hospital" },
      demand = "residents", capacity = 150000, beds = 250, staff = 600,
      upkeep = 1500000, build_cost = 30000000,
      range = 15000, travel = "drive", minutes = 25,
      effects = { healthcare = 28, quality = 2 },
      vehicles = { count = 4, kind = "ambulance", length = 5.4, speed = 100,
                   service_time = 180, asset = "core.region-africa/af-ambulance" } },

    { id = "police.station.africa", name = "Police station", category = "police",
      assets = { P .. "af-police-station" },
      demand = "residents", capacity = 25000, staff = 45,
      upkeep = 90000, build_cost = 1800000,
      range = 3000, travel = "drive",
      effects = { safety = 62, quality = 1 },
      vehicles = { count = 4, kind = "police", length = 5.3, speed = 120,
                   service_time = 90, asset = "core.region-africa/af-police-car" } },

    { id = "fire.station.africa", name = "Fire station", category = "fire",
      assets = { P .. "af-fire-station" },
      demand = "residents", capacity = 40000, staff = 28,
      upkeep = 70000, build_cost = 2200000,
      range = 4000, travel = "drive",
      effects = { fire = 60, quality = 1 },
      vehicles = { count = 2, kind = "fire", length = 8.5, speed = 90,
                   service_time = 300, asset = "core.region-africa/af-fire-engine" } },

    { id = "worship.church.africa", name = "Hall church", category = "worship",
      assets = { P .. "af-church" },
      demand = "residents", capacity = 6000, staff = 3,
      upkeep = 3000, build_cost = 700000,
      range = 1500, travel = "walk", minutes = 15,
      effects = { worship = 70, quality = 2 } },

    { id = "worship.mosque.africa", name = "Mud-brick mosque", category = "worship",
      assets = { P .. "af-mosque" },
      demand = "residents", capacity = 5000, staff = 5,
      upkeep = 3500, build_cost = 800000,
      range = 2500, travel = "walk", minutes = 20,
      effects = { worship = 70, quality = 2 } },

    { id = "civic.town_hall.africa", name = "Town hall", category = "civic",
      assets = { P .. "af-town-hall" },
      demand = "residents", capacity = 200000, staff = 90,
      upkeep = 220000, build_cost = 6500000,
      range = 20000, travel = "drive", minutes = 30,
      effects = { quality = 3 } },
  },
}
