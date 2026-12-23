-- Public services in North American buildings (issues #779 and #965;
-- docs/design/SERVICES.md). Each type points at a model in this package, so
-- a map in the United States or Canada builds a brick elementary school, a
-- consolidated high school or a steepled church, not a European one. The
-- categories are the European ones, declared again with the same names and
-- icons so this file reads on its own; the game keeps one of each.
--
-- Figures follow the European services in core.europe-services and are
-- scaled to North American practice: schools are larger (an elementary
-- school of about 500 pupils, a high school of about 1500), towns spread
-- further, so ranges are longer and people drive. Amounts are in the game's
-- base money, as in the European files; a ruleset's currency scales them.
--
-- The farmers' market and the city hall are civic buildings: there is no
-- market service in the European files, so the market adds leisure and
-- quality of life as a library does.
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
    -- Kindergarten to grade 5 or 6, one storey of brick with a gym and a playground.
    { id = "education.primary-na", name = "Elementary school", category = "education.primary",
      assets = { "core.region-north-america/na-elementary-school" },
      demand = "primary_pupils", capacity = 500, staff = 45,
      upkeep = 110000, build_cost = 7000000,
      range = 1600, travel = "drive",
      shelter = 250,                     -- opened as an emergency shelter (issue #358)
      effects = { school = 75, quality = 3 } },

    -- Grades 9 to 12, with a gym, an auditorium and playing fields.
    { id = "education.secondary-na", name = "High school", category = "education.secondary",
      assets = { "core.region-north-america/na-high-school" },
      demand = "secondary_pupils", capacity = 1500, staff = 120,
      upkeep = 320000, build_cost = 26000000,
      range = 4000, travel = "drive",
      shelter = 600,                     -- its gym and classrooms opened as an emergency shelter (issue #358)
      effects = { school = 75, quality = 3 } },

    { id = "health.clinic-na", name = "Medical clinic", category = "health",
      assets = { "core.region-north-america/na-medical-clinic" },
      demand = "residents", capacity = 8000, staff = 45,
      upkeep = 200000, build_cost = 4800000,
      range = 4000, travel = "drive", minutes = 12,
      effects = { healthcare = 80, quality = 2 } },

    { id = "health.hospital-na", name = "Community hospital", category = "hospitals",
      assets = { "core.region-north-america/na-hospital" },
      demand = "residents", capacity = 100000, beds = 300, staff = 1400,
      upkeep = 5000000, build_cost = 85000000,
      range = 16000, travel = "drive", minutes = 25,
      effects = { healthcare = 30, quality = 2 },
      vehicles = { count = 6, kind = "ambulance", length = 7.0, speed = 110,
                   service_time = 180, asset = "core.region-north-america/na-ambulance" } },

    { id = "police.station-na", name = "Police station", category = "police",
      assets = { "core.region-north-america/na-police-station" },
      demand = "residents", capacity = 20000, staff = 70,
      upkeep = 220000, build_cost = 4800000,
      range = 3500, travel = "drive",
      effects = { safety = 70, quality = 2 },
      vehicles = { count = 6, kind = "police", length = 5.1, speed = 130,
                   service_time = 90, asset = "core.region-north-america/na-police-sedan" } },

    { id = "fire.station-na", name = "Fire station", category = "fire",
      assets = { "core.region-north-america/na-fire-station" },
      demand = "residents", capacity = 50000, staff = 40,
      upkeep = 160000, build_cost = 4500000,
      range = 4500, travel = "drive",
      effects = { fire = 70, quality = 2 },
      vehicles = { count = 4, kind = "fire", length = 10.4, speed = 90,
                   service_time = 300, asset = "core.region-north-america/na-fire-pumper" } },

    -- The white clapboard or brick church with a steeple on the town green.
    { id = "worship.steeple-church-na", name = "Steeple church", category = "worship",
      assets = { "core.region-north-america/na-steeple-church" },
      demand = "residents", capacity = 5000, staff = 3,
      upkeep = 6000, build_cost = 1800000,
      range = 2000, travel = "drive", minutes = 12,
      effects = { worship = 70, quality = 2 } },

    -- A low church with a large car park, as on a suburban arterial road.
    { id = "worship.suburban-church-na", name = "Suburban church", category = "worship",
      assets = { "core.region-north-america/na-suburban-church" },
      demand = "residents", capacity = 8000, staff = 6,
      upkeep = 9000, build_cost = 2600000,
      range = 4000, travel = "drive", minutes = 15,
      effects = { worship = 70, quality = 2 } },

    { id = "civic.farmers-market-na", name = "Farmers' market", category = "civic",
      assets = { "core.region-north-america/na-farmers-market" },
      demand = "residents", capacity = 15000, staff = 8,
      upkeep = 30000, build_cost = 1200000,
      range = 3000, travel = "drive", minutes = 15,
      effects = { leisure = 25, quality = 3 } },

    { id = "civic.city-hall-na", name = "City hall", category = "civic",
      assets = { "core.region-north-america/na-city-hall" },
      demand = "residents", capacity = 250000, staff = 120,
      upkeep = 450000, build_cost = 13000000,
      range = 25000, travel = "drive", minutes = 30,
      effects = { quality = 3 } },
  },
}
