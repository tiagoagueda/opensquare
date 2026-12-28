-- After the flood (#652): a valley town of four thousand whose low streets
-- the river flooded the week before. Repair it, bring the people back, and
-- keep the river out next time: the river authority expects another flood in
-- the spring of the second year, and only levees keep it out. It begins in
-- May, after France's municipal elections of March 2026 (#1793).
--
-- The map and the starting city are made by the scripted builder
-- (-osscenariotown after-the-flood). The format is in docs/RULESETS.md.

return {
  id = "after-the-flood",
  name = "After the flood",
  description = "The river came into the low town last week. Repair every building and bring the town back to four thousand people within three years, before the river rises again.",
  region = "France",
  picture = "pictures/after-the-flood.png",

  ruleset = "core.rules-france/france",
  map = "maps/after-the-flood",
  city = "cities/after-the-flood.ossave",
  start = { year = 2026, month = 5, day = 1 },
  pace = "quarter",
  construction_speed = "brisk",

  objectives = {
    { id = "rebuilt", text = "No damaged building and 4 000 residents again, by May 2029",
      at_most = { damaged_buildings = 0 }, at_least = { population = 4000 },
      by = { year = 2029, month = 5, day = 1 } },
    { id = "solvent", text = "No debt when the town is whole again",
      at_most = { damaged_buildings = 0, debt = 0 }, at_least = { population = 4000 }, optional = true },
  },

  -- The second flood: warned of at the new year, it comes in March of 2027.
  -- Levees on the low bank keep it out; the flood itself decides what it reaches.
  on_new_year = function(date)
    if date.year == 2027 then
      game.command("post_notification", {
        importance = "warning", area = "environment", source = "scenario",
        title = "Spring flood expected",
        body = "The river authority expects the river to rise again in March. Levees along the low town would keep it out.",
      })
    end
  end,
  on_new_month = function(date)
    if date.year == 2027 and date.month == 3 then
      game.command("trigger_disaster", { kind = "flood.river", severity = 0.6 })
    end
  end,
}
