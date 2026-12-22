-- Rail town (#652): a halt on a main line across a flat plain, and three
-- hundred people round it. The roads to the outside are poor, one rural
-- road; the railway is the way in. Railway towns like it grew all over
-- India, Japan and the American West.
--
-- The map and the starting city are made by the scripted builder
-- (-osscenariotown rail-town). The format is in docs/RULESETS.md.

return {
  id = "rail-town",
  name = "Rail town",
  description = "A halt on the main line and three hundred people. Grow a town of five thousand around the railway, with a commuter line of its own, within five years.",
  region = "Railway towns",
  picture = "pictures/rail-town.png",

  ruleset = "core.rules/default",
  map = "maps/rail-town",
  city = "cities/rail-town.ossave",
  start = { year = 2026, month = 1, day = 1 },
  pace = "quarter",
  construction_speed = "brisk",

  objectives = {
    { id = "town", text = "5 000 residents and a commuter rail line, by 2031",
      at_least = { population = 5000, rail_lines = 1 },
      by = { year = 2031, month = 1, day = 1 } },
    { id = "commute", text = "Commutes of 30 minutes or less on average at 5 000 residents",
      at_least = { population = 5000 }, at_most = { commute_minutes = 30 }, optional = true },
  },
}
