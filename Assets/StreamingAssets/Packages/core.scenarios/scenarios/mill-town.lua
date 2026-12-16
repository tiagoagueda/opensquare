-- Mill town (#652): eight thousand people whose big works closed last
-- month. Jobs are gone and houses start to empty. Heavy industry is not
-- coming back; offices, shops and visitors can. Towns like it are in the
-- Rust Belt, the Ruhr, the north of England and Brazil's ABC.
--
-- The map and the starting city are made by the scripted builder
-- (-osscenariotown mill-town). The format is in docs/RULESETS.md.

return {
  id = "mill-town",
  name = "Mill town",
  description = "The works closed last month and eight thousand people need a future. Bring unemployment under 8 % and keep empty buildings few, within five years.",
  region = "Old industrial towns",
  picture = "pictures/mill-town.png",

  ruleset = "core.rules/default",
  map = "maps/mill-town",
  city = "cities/mill-town.ossave",
  start = { year = 2026, month = 1, day = 1 },
  pace = "quarter",
  construction_speed = "brisk",

  unlocks = {
    -- Heavy industry stays closed for good: nothing in this scenario opens it.
    { feature = "zone.industrial_heavy", when = function() return false end },
  },

  objectives = {
    { id = "recovered", text = "Unemployment under 8 % and no more than 40 empty buildings, by 2031",
      at_most = { unemployment_rate = 0.08, abandoned_buildings = 40 },
      by = { year = 2031, month = 1, day = 1 } },
  },
}
