-- The island (#652): fifteen hundred people on an island, the road to the
-- outside on the mainland's headland across the strait, and no bridge. The
-- town lives by the ferry. Bridges open only when the island has grown to
-- eight thousand people.
--
-- The map and the starting city are made by the scripted builder
-- (-osscenariotown the-island). The format is in docs/RULESETS.md.

return {
  id = "the-island",
  name = "The island",
  description = "An island town of fifteen hundred, with the mainland across the strait and no bridge. Grow to four thousand with water for everyone within four years.",
  region = "Azores",
  picture = "pictures/the-island.png",

  ruleset = "core.rules-portugal/portugal",
  map = "maps/the-island",
  city = "cities/the-island.ossave",
  start = { year = 2026, month = 1, day = 1 },
  pace = "quarter",
  construction_speed = "brisk",

  unlocks = {
    -- No bridge over the strait until the island is a real town (docs/RULESETS.md "Features").
    { feature = "tool.bridge", at_least = { population = 8000 },
      message = "The island has 8 000 people: bridges over the water are now allowed." },
  },

  objectives = {
    { id = "town", text = "4 000 residents, nearly all with water, by 2030",
      at_least = { population = 4000, water_supplied = 0.98 },
      by = { year = 2030, month = 1, day = 1 } },
    { id = "ferry", text = "A ferry line", at_least = { ferry_lines = 1 }, optional = true },
    { id = "bridge", text = "8 000 residents: bridges over the strait are allowed",
      at_least = { population = 8000 }, optional = true },
  },
}
