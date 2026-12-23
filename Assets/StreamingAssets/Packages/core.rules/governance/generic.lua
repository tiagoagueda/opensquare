-- Generic government: the hierarchy every ruleset uses unless it names
-- another. A state, a region, the municipality the player governs and its
-- districts. The mayor leads a team of department heads (the co-op roles);
-- in a single-player game the mayor runs every department nobody holds.
--
-- Rulesets pick a hierarchy with `governance = "core.rules/generic"` (the
-- default). The full format is in docs/GOVERNANCE.md; permission ids are
-- listed there too. Icons are Lucide names.

return {
  id = "generic",
  name = "Generic local government",
  description = "A mayor elected through the municipal assembly, who appoints a treasurer and heads of planning, works, transport, utilities and services.",

  -- Tiers, from the top. The player governs the municipality.
  levels = {
    { id = "state",        name = "National government", kind = "state" },
    { id = "region",       name = "Region",              kind = "region",         parent = "state" },
    { id = "municipality", name = "Municipality",        kind = "municipality",   parent = "region" },
    { id = "district",     name = "District",            kind = "sub_municipal",  parent = "municipality" },
  },
  player_level = "municipality",

  -- Bodies of several members. `elections` links a body to the ruleset's
  -- elected body of that id (elections.bodies).
  bodies = {
    { id = "parliament", name = "Parliament",         level = "state" },
    { id = "assembly",   name = "Municipal assembly", level = "municipality", elections = "assembly" },
  },

  offices = {
    -- The central government: played only in god mode.
    { id = "head_of_government", name = "Head of government", icon = "landmark", level = "state",
      filled_by = "election", elected_by = "parliament", head = true, playable = "god_mode",
      permissions = { "state.*", "politics.*" } },
    -- Sector ministers (issue #1413), also played only in god mode: in
    -- god-mode co-op each player can take a share of the state. The head of
    -- government keeps every state.* power and runs a ministry nobody holds.
    { id = "minister_transport", name = "Minister of transport", icon = "train-front", level = "state",
      appointed_by = "head_of_government", playable = "god_mode",
      permissions = { "state.roads", "state.rail" } },
    { id = "minister_telecom", name = "Minister of telecommunications", icon = "radio-tower", level = "state",
      appointed_by = "head_of_government", playable = "god_mode",
      permissions = { "state.telecom" } },
    { id = "minister_energy", name = "Minister of energy", icon = "zap", level = "state",
      appointed_by = "head_of_government", playable = "god_mode",
      permissions = { "state.grid" } },

    -- The region: it co-funds what the town builds, builds and runs the
    -- intermunicipal networks, and gives its opinion where the approvals ask
    -- for it (docs/GOVERNANCE.md, "Above the town"). One region over every
    -- town of the game, with its own budget (issue #1409). A player may hold
    -- it from the lobby; the game runs it while nobody does. Its elections are
    -- the ruleset's elections.region.
    { id = "regional_president", name = "Regional president", icon = "map", level = "region",
      filled_by = "election", head = true, playable = true,
      permissions = { "state.oversight", "region.funding", "region.networks", "region.opinion" } },

    -- The mayor: head of the list that wins the assembly. Leads the team,
    -- decides what is the mayor's to decide, deals with the other parties.
    { id = "mayor", name = "Mayor", icon = "crown", level = "municipality", body = "assembly",
      filled_by = "election", elected_by = "assembly", head = true, playable = true,
      permissions = { "politics.*", "team.*", "services.*", "finance.budget" } },

    -- The team. Each answers to the mayor, who appoints and can dismiss them.
    { id = "deputy_mayor", name = "Deputy mayor", icon = "user-check", level = "municipality",
      appointed_by = "mayor", playable = true,
      permissions = { "politics.vote", "politics.propose", "politics.campaign" },
      -- The mayor hands over any of their areas.
      delegable = { "finance.*", "planning.*", "buildings.*", "roads.*", "terrain.*", "transport.*", "utilities.*", "services.*", "props.*" } },
    { id = "treasurer", name = "Treasurer", icon = "piggy-bank", level = "municipality",
      appointed_by = "mayor", playable = true,
      permissions = { "finance.*", "politics.vote", "politics.campaign" } },
    { id = "planning", name = "Head of planning", icon = "map-pinned", level = "municipality",
      appointed_by = "mayor", playable = true,
      permissions = { "planning.*", "buildings.*", "props.place", "politics.vote", "politics.campaign" } },
    { id = "public_works", name = "Head of public works", icon = "construction", level = "municipality",
      appointed_by = "mayor", playable = true,
      permissions = { "roads.*", "terrain.shape", "props.place", "politics.vote", "politics.campaign" } },
    { id = "transport", name = "Public transport manager", icon = "bus", level = "municipality",
      appointed_by = "mayor", playable = true,
      permissions = { "transport.*", "politics.vote", "politics.campaign" } },
    { id = "utilities", name = "Head of utilities", icon = "zap", level = "municipality",
      appointed_by = "mayor", playable = true,
      permissions = { "utilities.*", "politics.vote", "politics.campaign" } },
    { id = "services", name = "Head of services", icon = "hospital", level = "municipality",
      appointed_by = "mayor", playable = true,
      permissions = { "services.*", "politics.vote", "politics.campaign" } },

    -- Elected members of the assembly outside the government: the seat a
    -- player holds in opposition.
    { id = "councillor", name = "Councillor", icon = "vote", level = "municipality", body = "assembly",
      filled_by = "election", elected_by = "assembly", playable = true, max_holders = 41,
      permissions = { "politics.vote", "politics.propose", "politics.petition", "politics.motion", "politics.campaign" } },

    -- District heads: chosen by the mayor, one for each of the map's
    -- districts; each acts only in their own (a sub_municipal office is
    -- territorial, docs/GOVERNANCE.md "Territory").
    { id = "district_manager", name = "District manager", icon = "house", level = "district",
      appointed_by = "mayor", playable = true, max_holders = 1,
      permissions = { "services.level", "props.place" } },
  },

  opposition_office = "councillor",

  -- Companies beside the government (issue #1410, docs/GOVERNANCE.md
  -- "Organisations"). Each owns what `owns` lists (transit_operator:<id>,
  -- the lines and fleet of a transit operator; utility_concession:<layer>,
  -- what is built on a utility layer while a concessionaire runs it;
  -- telecom_operator:<id>, the masts and fibre cables it built), and
  -- its offices act only on that. While nobody plays a company the town
  -- runs what it owns, as before; while someone does, it is the company's.
  -- The national operator is not one: the state runs it.
  organisations = {
    -- The town's own transport company: the mayor appoints its chief
    -- executive, who answers to the public transport manager (either may
    -- remove them). While nobody plays it the town runs its lines as before.
    { id = "municipal_transport", name = "Municipal transport company", kind = "public_company", icon = "bus",
      owns = { "transit_operator:municipal" },
      offices = {
        { id = "municipal_transport_ceo", name = "Chief executive", icon = "briefcase", appointed_by = "mayor",
          reports_to = "transport", playable = true,
          permissions = { "transport.lines", "team.appoint", "team.dismiss" } },
        { id = "municipal_transport_operations", name = "Head of operations", icon = "route", appointed_by = "municipal_transport_ceo", playable = true,
          permissions = { "transport.lines" } },
      } },
    { id = "transit_concessionaire", name = "Transit concessionaire", kind = "company", icon = "bus",
      owns = { "transit_operator:concession" },
      offices = {
        { id = "transit_ceo", name = "Chief executive", icon = "briefcase", playable = true,
          permissions = { "transport.lines", "team.appoint", "team.dismiss" } },
        { id = "transit_operations", name = "Head of operations", icon = "route", appointed_by = "transit_ceo", playable = true,
          permissions = { "transport.lines" } },
      } },
    { id = "utility_concessionaire", name = "Utility concessionaire", kind = "company", icon = "zap",
      owns = { "utility_concession:*" },
      offices = {
        { id = "utility_ceo", name = "Chief executive", icon = "briefcase", playable = true,
          permissions = { "utilities.build", "utilities.remove" } },
      } },
    -- A private telecom operator: it owns the masts and fibre cables it
    -- builds with its own money, and sets its prices. The backbone is not
    -- its own. Networks cost more than buses to start, so more capital.
    { id = "telecom_operator", name = "Telecom operator", kind = "company", icon = "radio-tower", capital = 5000000,
      owns = { "telecom_operator:private" },
      offices = {
        { id = "telecom_ceo", name = "Chief executive", icon = "briefcase", playable = true,
          permissions = { "utilities.build", "utilities.remove", "utilities.operator", "team.appoint", "team.dismiss" } },
        { id = "telecom_network", name = "Head of network", icon = "radio-tower", appointed_by = "telecom_ceo", playable = true,
          permissions = { "utilities.build", "utilities.remove" } },
      } },
  },
}
