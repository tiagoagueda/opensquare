-- England, a council with a directly elected mayor. Checked 23 December 2026
-- (issue #1414). The mayor appoints two or more councillors to the cabinet, at
-- most ten with the mayor (Local Government Act 2000, s. 9C), and serves four
-- years (s. 9H). The other sources are those of governance/district.lua in
-- this package.
--
-- Mapping to the game: the player governs the council as its mayor. A combined
-- authority with a mayor of its own takes the region's place; not every
-- council has one above it. The government is played only in god mode.
--
-- Format: docs/GOVERNANCE.md. Icons are Lucide names.

-- What the head of the council can hand to a cabinet member.
local PORTFOLIOS = {
  "finance.*", "planning.*", "buildings.*", "roads.*", "terrain.*",
  "transport.*", "utilities.*", "services.*", "props.*",
}

local COUNCILLOR = { "politics.vote", "politics.propose", "politics.petition", "politics.motion", "politics.campaign" }

return {
  id = "mayor",
  name = "England: council with an elected mayor",
  country = "GB",
  description = "A mayor the residents elect, a cabinet the mayor appoints from the councillors, parish councils, a combined authority with its own mayor, and the government.",

  levels = {
    { id = "government", name = "UK Government",      kind = "state" },
    { id = "combined",   name = "Combined authority", kind = "region",        parent = "government" },
    { id = "unitary",    name = "Unitary authority",  kind = "municipality",  parent = "combined" },
    { id = "parish",     name = "Parish",             kind = "sub_municipal", parent = "unitary" },
  },
  player_level = "unitary",

  bodies = {
    { id = "parliament",     name = "Parliament",     level = "government" },
    { id = "council",        name = "Council",        level = "unitary", elections = "council" },
    { id = "parish_council", name = "Parish council", level = "parish" },
  },

  offices = {
    -- The government ----------------------------------------------------------
    { id = "prime_minister", name = "Prime Minister", icon = "landmark", level = "government",
      filled_by = "election", elected_by = "parliament", head = true, playable = "god_mode",
      permissions = { "state.*", "politics.*", "team.*" } },
    -- Ministers (issue #1413), played only in god mode. The Prime Minister
    -- keeps every state.* power and runs a ministry nobody holds.
    { id = "secretary_transport", name = "Secretary of State for Transport", icon = "train-front", level = "government",
      appointed_by = "prime_minister", playable = "god_mode",
      permissions = { "state.roads", "state.rail" } },
    { id = "secretary_technology", name = "Secretary of State for Science, Innovation and Technology", icon = "radio-tower", level = "government",
      appointed_by = "prime_minister", playable = "god_mode",
      permissions = { "state.telecom" } },
    { id = "secretary_energy", name = "Secretary of State for Energy Security and Net Zero", icon = "zap", level = "government",
      appointed_by = "prime_minister", playable = "god_mode",
      permissions = { "state.grid" } },
    -- No official sits over an English council as a préfet does: the minister
    -- can call in a planning application or send commissioners.
    { id = "secretary_communities", name = "Secretary of State for Housing, Communities and Local Government", icon = "shield", level = "government",
      appointed_by = "prime_minister", playable = "god_mode",
      permissions = { "state.oversight" } },

    -- The combined authority: several councils together, with a mayor the
    -- residents elect. It runs transport and hands out investment money.
    { id = "combined_mayor", name = "Mayor of the combined authority", icon = "map", level = "combined",
      filled_by = "election", head = true, playable = true,
      permissions = { "region.funding", "region.networks", "region.opinion" } },

    -- The council -------------------------------------------------------------
    -- Elected by the residents, not by the council.
    { id = "elected_mayor", name = "Mayor", icon = "crown", level = "unitary", body = "council",
      filled_by = "election", head = true, playable = true,
      permissions = { "politics.*", "team.*", "finance.*", "planning.*", "buildings.*", "roads.*", "terrain.*",
                      "transport.*", "utilities.*", "services.*", "props.*" } },

    -- The cabinet: a deputy mayor and up to eight more councillors. Each acts on
    -- the portfolio they are given, which can change or end at any time without
    -- a vote.
    { id = "deputy_elected_mayor", name = "Deputy mayor", icon = "user-check", level = "unitary", body = "council",
      appointed_by = "elected_mayor", chosen_from = "council", playable = true,
      permissions = COUNCILLOR, delegable = PORTFOLIOS },
    { id = "cabinet_member", name = "Cabinet member", icon = "briefcase", level = "unitary", body = "council",
      appointed_by = "elected_mayor", chosen_from = "council", playable = true, max_holders = 8,
      permissions = COUNCILLOR, delegable = PORTFOLIOS },

    -- Every councillor: the seat a player holds in opposition.
    { id = "councillor", name = "Councillor", icon = "vote", level = "unitary", body = "council",
      filled_by = "election", elected_by = "council", playable = true, max_holders = 100,
      permissions = COUNCILLOR },

    -- Parish and town councils look after small things: allotments, play
    -- areas, bus shelters, community centres.
    { id = "parish_chair", name = "Chair of the parish council", icon = "house", level = "parish", body = "parish_council",
      filled_by = "election", elected_by = "parish_council", playable = true, max_holders = 1,
      permissions = { "services.level", "props.place", "politics.campaign" } },
  },

  opposition_office = "councillor",

  -- Companies beside the council (issue #1410, docs/GOVERNANCE.md
  -- "Organisations"), as in the default hierarchy. While nobody plays one, the
  -- council runs what it owns.
  organisations = {
    { id = "council_buses", name = "Council bus company", kind = "public_company", icon = "bus",
      owns = { "transit_operator:municipal" },
      offices = {
        { id = "council_buses_director", name = "Managing director", icon = "briefcase", appointed_by = "elected_mayor", playable = true,
          permissions = { "transport.lines", "team.appoint", "team.dismiss" } },
        { id = "council_buses_operations", name = "Head of operations", icon = "route", appointed_by = "council_buses_director", playable = true,
          permissions = { "transport.lines" } },
      } },
    { id = "bus_operator", name = "Bus operator", kind = "company", icon = "bus",
      owns = { "transit_operator:concession" },
      offices = {
        { id = "bus_operator_director", name = "Managing director", icon = "briefcase", playable = true,
          permissions = { "transport.lines", "team.appoint", "team.dismiss" } },
        { id = "bus_operator_operations", name = "Head of operations", icon = "route", appointed_by = "bus_operator_director", playable = true,
          permissions = { "transport.lines" } },
      } },
    { id = "utility_company", name = "Utility company", kind = "company", icon = "zap",
      owns = { "utility_concession:*" },
      offices = {
        { id = "utility_company_director", name = "Chief executive", icon = "briefcase", playable = true,
          permissions = { "utilities.build", "utilities.remove" } },
      } },
    -- A private telecom operator: it owns the masts and fibre cables it
    -- builds with its own money, and sets its prices. The backbone is not
    -- its own. Networks cost more than buses to start, so more capital.
    { id = "telecom_operator", name = "Telecom operator", kind = "company", icon = "radio-tower", capital = 5000000,
      owns = { "telecom_operator:private" },
      offices = {
        { id = "telecom_director", name = "Chief executive", icon = "briefcase", playable = true,
          permissions = { "utilities.build", "utilities.remove", "utilities.operator", "team.appoint", "team.dismiss" } },
        { id = "telecom_network", name = "Head of network", icon = "radio-tower", appointed_by = "telecom_director", playable = true,
          permissions = { "utilities.build", "utilities.remove" } },
      } },
  },
}
