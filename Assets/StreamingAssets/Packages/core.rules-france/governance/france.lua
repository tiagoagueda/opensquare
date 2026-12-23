-- France: the hierarchy of French government as it bears on a commune,
-- simplified only where the game does not model the thing yet. The laws
-- behind it (Code général des collectivités territoriales, CGCT):
--
--   CGCT L2122-4 to L2122-7   the conseil municipal elects the maire and the adjoints
--   CGCT L2122-2              at most 30 % of the council are adjoints
--   CGCT L2122-18             the maire delegates functions to adjoints and
--                             conseillers; when the maire withdraws an adjoint's
--                             délégation, the council votes whether the adjoint
--                             keeps the office
--   CGCT L2131-6              the préfet's contrôle de légalité (can refer a
--                             decision to the administrative court)
--   CGCT L5211-1 and after    intercommunalités (EPCI): conseil communautaire
--
-- Mapping to the game: the player governs the commune as maire. Adjoints and
-- conseillers délégués are the co-op roles: the maire picks them, the council
-- confirms adjoints, and what each may do is what the maire delegates.
-- Département and the EPCI are run by the game; the région's président may
-- be a player's; the État is playable in god mode, and its préfet oversees
-- the commune.
--
-- Format: docs/GOVERNANCE.md. Icons are Lucide names. Office names are
-- French proper names and are not translated.

-- Everything the maire can delegate.
local DELEGATIONS = {
  "finance.*", "planning.*", "buildings.*", "roads.*", "terrain.*",
  "transport.*", "utilities.*", "services.*", "props.*",
}

local CONSEILLER = { "politics.vote", "politics.propose", "politics.petition", "politics.motion", "politics.campaign" }

return {
  id = "france",
  name = "France",
  country = "FR",
  description = "Maire elected by the conseil municipal, adjoints and conseillers délégués with délégations, intercommunalité, département, région, and the préfet for the État.",

  levels = {
    { id = "etat",           name = "État",                     kind = "state" },
    { id = "region",         name = "Région",                   kind = "region",         parent = "etat" },
    { id = "departement",    name = "Département",              kind = "province",       parent = "region" },
    { id = "epci",           name = "Intercommunalité",         kind = "intermunicipal", parent = "departement" },
    { id = "commune",        name = "Commune",                  kind = "municipality",   parent = "epci" },
    { id = "commune_deleguee", name = "Commune déléguée",       kind = "sub_municipal",  parent = "commune" },
  },
  player_level = "commune",

  bodies = {
    { id = "parlement",             name = "Parlement",               level = "etat" },
    { id = "conseil_regional",      name = "Conseil régional",        level = "region" },
    { id = "conseil_departemental", name = "Conseil départemental",   level = "departement" },
    { id = "conseil_communautaire", name = "Conseil communautaire",   level = "epci" },
    { id = "conseil_municipal",     name = "Conseil municipal",       level = "commune", elections = "conseil_municipal" },
    { id = "conseil_delegue",       name = "Conseil de la commune déléguée", level = "commune_deleguee" },
  },

  offices = {
    -- État ------------------------------------------------------------------
    { id = "premier_ministre", name = "Premier ministre", icon = "landmark", level = "etat",
      filled_by = "election", elected_by = "parlement", head = true, playable = "god_mode",
      permissions = { "state.*", "politics.*", "team.*" } },
    -- Ministres (issue #1413), played only in god mode: in god-mode co-op
    -- each player can take a ministry. The premier ministre keeps every
    -- state.* power and runs a ministry nobody holds.
    { id = "ministre_transports", name = "Ministre des Transports", icon = "train-front", level = "etat",
      appointed_by = "premier_ministre", playable = "god_mode",
      permissions = { "state.roads", "state.rail" } },
    { id = "ministre_numerique", name = "Ministre délégué chargé du Numérique", icon = "radio-tower", level = "etat",
      appointed_by = "premier_ministre", playable = "god_mode",
      permissions = { "state.telecom" } },
    { id = "ministre_energie", name = "Ministre de l'Énergie", icon = "zap", level = "etat",
      appointed_by = "premier_ministre", playable = "god_mode",
      permissions = { "state.grid" } },
    -- The préfet represents the État in the département: appointed by the
    -- government, oversees the legality of the commune's decisions.
    { id = "prefet", name = "Préfet", icon = "shield", level = "departement",
      appointed_by = "premier_ministre", playable = "god_mode",
      permissions = { "state.oversight" } },

    -- Région: co-funds, runs the regional transport (TER, interurban
    -- coaches) and gives opinions; playable from the lobby (docs/GOVERNANCE.md,
    -- "Above the town"). Département and EPCI: run by the game.
    { id = "president_region", name = "Président du conseil régional", icon = "map", level = "region",
      filled_by = "election", elected_by = "conseil_regional", head = true, playable = true,
      permissions = { "region.funding", "region.networks", "region.opinion" } },
    { id = "president_departement", name = "Président du conseil départemental", icon = "map-pin", level = "departement",
      filled_by = "election", elected_by = "conseil_departemental", head = true, playable = false,
      permissions = {} },
    { id = "president_epci", name = "Président de l'intercommunalité", icon = "network", level = "epci",
      filled_by = "election", elected_by = "conseil_communautaire", head = true, playable = false,
      permissions = {} },
    -- The maire sits on the conseil communautaire (as do other conseillers, by population).
    { id = "conseiller_communautaire", name = "Conseiller communautaire", icon = "users", level = "epci",
      body = "conseil_communautaire", holder_of = "maire",
      permissions = { "politics.vote" } },

    -- Commune ---------------------------------------------------------------
    -- Elected by the new conseil municipal from its members: in practice
    -- the head of the list that won. The commune's executive: every power
    -- the maire delegates is the maire's own first (CGCT L2122-18).
    { id = "maire", name = "Maire", icon = "crown", level = "commune", body = "conseil_municipal",
      filled_by = "election", elected_by = "conseil_municipal", head = true, playable = true,
      permissions = { "politics.*", "team.*", "finance.*", "planning.*", "buildings.*", "roads.*", "terrain.*",
                      "transport.*", "utilities.*", "services.*", "props.*" } },

    -- Adjoints: proposed by the maire, elected by the council (so the
    -- appointment is put to a vote), act on what the maire delegates. The
    -- maire withdraws a délégation at will; removing the adjoint from office
    -- needs the council's vote.
    { id = "premier_adjoint", name = "Premier adjoint", icon = "user-check", level = "commune", body = "conseil_municipal",
      appointed_by = "maire", chosen_from = "conseil_municipal", playable = true,
      appointment_vote = true, dismissal_vote = true,
      permissions = CONSEILLER, delegable = DELEGATIONS },
    { id = "adjoint", name = "Adjoint au maire", icon = "briefcase", level = "commune", body = "conseil_municipal",
      appointed_by = "maire", chosen_from = "conseil_municipal", playable = true, max_holders = 20,
      appointment_vote = true, dismissal_vote = true,
      permissions = CONSEILLER, delegable = DELEGATIONS },
    -- Conseillers délégués: a délégation without the adjoint's title; no vote.
    { id = "conseiller_delegue", name = "Conseiller municipal délégué", icon = "badge-check", level = "commune", body = "conseil_municipal",
      appointed_by = "maire", chosen_from = "conseil_municipal", playable = true, max_holders = 30,
      permissions = CONSEILLER, delegable = DELEGATIONS },

    -- Every elected member: the seat a player holds in opposition.
    { id = "conseiller_municipal", name = "Conseiller municipal", icon = "vote", level = "commune", body = "conseil_municipal",
      filled_by = "election", elected_by = "conseil_municipal", playable = true, max_holders = 69,
      permissions = CONSEILLER },

    -- Commune déléguée (in a commune nouvelle): its maire délégué is elected
    -- by the conseil municipal and looks after local services.
    { id = "maire_delegue", name = "Maire délégué", icon = "house", level = "commune_deleguee", body = "conseil_delegue",
      filled_by = "election", elected_by = "conseil_municipal", playable = true, max_holders = 1,
      permissions = { "services.level", "props.place", "politics.vote", "politics.campaign" } },
  },

  opposition_office = "conseiller_municipal",

  -- Companies beside the government (issue #1410, docs/GOVERNANCE.md
  -- "Organisations"): the délégataire a commune hands its bus lines to
  -- (délégation de service public), and the délégataire of a water or power
  -- network. Their offices act only on what the company owns; while nobody
  -- plays one, the commune runs it as before.
  organisations = {
    -- The commune's régie des transports (or its SPL): its director is
    -- appointed by the maire. While nobody plays it the commune runs it.
    { id = "regie_transports", name = "Régie des transports", kind = "public_company", icon = "bus",
      owns = { "transit_operator:municipal" },
      offices = {
        { id = "directeur_regie", name = "Directeur de la régie", icon = "briefcase", appointed_by = "maire", playable = true,
          permissions = { "transport.lines", "team.appoint", "team.dismiss" } },
        { id = "responsable_exploitation_regie", name = "Responsable d'exploitation", icon = "route", appointed_by = "directeur_regie", playable = true,
          permissions = { "transport.lines" } },
      } },
    { id = "delegataire_transport", name = "Délégataire de transport", kind = "company", icon = "bus",
      owns = { "transit_operator:concession" },
      offices = {
        { id = "directeur_general_transport", name = "Directeur général", icon = "briefcase", playable = true,
          permissions = { "transport.lines", "team.appoint", "team.dismiss" } },
        { id = "directeur_exploitation", name = "Directeur d'exploitation", icon = "route", appointed_by = "directeur_general_transport", playable = true,
          permissions = { "transport.lines" } },
      } },
    { id = "delegataire_reseaux", name = "Délégataire des réseaux", kind = "company", icon = "zap",
      owns = { "utility_concession:*" },
      offices = {
        { id = "directeur_general_reseaux", name = "Directeur général des réseaux", icon = "briefcase", playable = true,
          permissions = { "utilities.build", "utilities.remove" } },
      } },
    -- A private telecom operator: it owns the masts and fibre cables it
    -- builds with its own money, and sets its prices. The backbone is not
    -- its own. Networks cost more than buses to start, so more capital.
    { id = "operateur_telecoms", name = "Opérateur de télécommunications", kind = "company", icon = "radio-tower", capital = 5000000,
      owns = { "telecom_operator:private" },
      offices = {
        { id = "directeur_general_telecoms", name = "Directeur général de l'opérateur", icon = "briefcase", playable = true,
          permissions = { "utilities.build", "utilities.remove", "utilities.operator", "team.appoint", "team.dismiss" } },
        { id = "directeur_reseau", name = "Directeur du réseau", icon = "radio-tower", appointed_by = "directeur_general_telecoms", playable = true,
          permissions = { "utilities.build", "utilities.remove" } },
      } },
  },
}
