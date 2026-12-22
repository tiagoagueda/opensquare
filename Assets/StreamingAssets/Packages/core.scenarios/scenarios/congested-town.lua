-- Congested town (#652): six thousand people on a grid of streets on both
-- banks of a river, joined by one bridge, and nothing but cars. Bus and
-- tram lines are open from the start; parking rules come after a year.
--
-- The map and the starting city are made by the scripted builder
-- (-osscenariotown congested-town; docs/RULESETS.md "The shipped scenarios'
-- towns"). The format is in docs/RULESETS.md ("A scenario").

return {
  id = "congested-town",
  name = "Congested town",
  description = "Six thousand people, one bridge and nothing but cars. Get the town moving: shorter commutes and a mayor people approve of, within four years.",
  region = "Anywhere",
  picture = "pictures/congested-town.png",

  ruleset = "core.rules/default",
  map = "maps/congested-town",
  city = "cities/congested-town.ossave",
  start = { year = 2026, month = 1, day = 1 },
  pace = "quarter",
  construction_speed = "brisk",

  unlocks = {
    { feature = "policy.parking_charges", date = { year = 2027, month = 1, day = 1 },
      message = "Parking charges can now be set, district by district." },
    { feature = "policy.parking_time_limit", date = { year = 2027, month = 1, day = 1 } },
    { feature = "policy.residents_parking", date = { year = 2027, month = 1, day = 1 } },
  },

  objectives = {
    { id = "moving", text = "Commutes of 22 minutes or less on average, with half the town approving, by 2030",
      at_most = { commute_minutes = 22 }, at_least = { approval = 0.5 },
      by = { year = 2030, month = 1, day = 1 } },
    { id = "transit", text = "A tram line or three bus lines", condition = "tram_lines >= 1 or bus_lines >= 3",
      optional = true },
  },
}
