# Government hierarchy and playable roles

Who governs at each tier, which offices exist, who fills them, who answers
to whom, and what each office lets its holder do in the game. A ruleset
names a hierarchy; the game enforces it on every command and greys out
the toolbar tools that are not the player's to use. Design and decisions:
[design/POLITICS.md](design/POLITICS.md) (co-op, roles). Elections, votes
and taxes stay in the ruleset ([RULESETS.md](RULESETS.md)).

The game ships six hierarchies:

| Id | What it is |
| --- | --- |
| `core.rules/generic` | The default: a mayor elected through the municipal assembly, who appoints a deputy, a treasurer and heads of planning, public works, transport, utilities and services (the co-op roles); councillors; a regional president a player may hold ([Above the town](#above-the-town)); a state run by the game (its head of government and ministers played in god mode) |
| `core.rules-portugal/portugal` | Presidente da Câmara, vice-presidente and vereadores with pelouros, vereadores and deputados municipais, presidentes de junta (who sit ex officio in the assembleia), CIM or área metropolitana, CCDR (its presidente playable), Governo |
| `core.rules-france/france` | Maire elected by the conseil municipal, adjoints (elected by the council, removed by its vote) and conseillers délégués with délégations, conseillers municipaux, intercommunalité, département with its préfet, région (its président playable), État |
| `core.rules-uk/district` | English district council under a county council: leader of the council elected by the councillors, deputy leader and cabinet members with portfolios, councillors, chairs of parish councils, leader of the county council (playable, in the region's place), UK Government |
| `core.rules-uk/unitary` | English unitary authority: the same council team with no county, under a combined authority whose mayor is playable |
| `core.rules-uk/mayor` | English council whose mayor the residents elect; the mayor appoints the cabinet; otherwise as the unitary authority |

## How it plays

- **Single player.** The player holds the head office (the mayor). Offices
  nobody holds are run by their appointer, so the mayor has every tool of
  the town until they appoint someone. Appointing a player to an office
  hands that office's tools over.
- **Co-op.** Several players share a municipality, each in an office. Empty
  offices are run by the AI (which acts in them: [The game in its offices](#the-game-in-its-offices)), so each player has only their office's tools;
  everything else is visible but greyed ("not your office's"). The mayor
  appoints, reshuffles and dismisses the team. Who starts in which office
  is set in the lobby ([MULTIPLAYER.md](MULTIPLAYER.md#lobby)); the mayor
  may be a player or the AI. Each player sees their own role's panels first
  and hears the advisors of what they can fix: "Co-op roles" in
  [MULTIPLAYER.md](MULTIPLAYER.md#co-op-roles).
- **Elections.** Winning gives the head office. Losing gives the AI the head
  office, ends the term of everyone the head appointed, and seats the
  player in the opposition office (a councillor, a vereador): politics, not
  the town's tools. In multiplayer "the player" is the head the lobby
  seated, the same person on every machine (an AI head: elections move no
  person; [MULTIPLAYER.md](MULTIPLAYER.md#lobby)).
- **God mode.** The player also holds the state's head office, with its
  `state.*` permissions. The state's sector ministers (transport, telecoms,
  energy; issue #1413) are played only in god mode too: in god-mode co-op
  other players can take a ministry and share the state ([God-mode
  ministers](#god-mode-ministers)).
- **Delegation.** Some offices (a vereador with a pelouro, an adjoint, a
  deputy mayor) have no fixed area: the appointer hands them part of what
  they may do themselves, and can change or take it back at any time.
- **Votes.** An office marked `appointment_vote` or `dismissal_vote` sends
  the change to politics as a proposal of kind `office_appointment` or
  `office_dismissal`; the ruleset's `approvals` say who votes (France: the
  conseil municipal). Without an approval entry the mayor decides alone.
- **The rules are never refused.** Ruleset and scenario scripts, and
  decisions politics approved, act as `GovernanceActors.Rules`.
- **Plugins are not the rules.** A Lua plugin's commands are issued by the
  game's host (or by the player who used its tool or panel), go through the
  same check and through politics, and may only need permissions the plugin
  declared ([PLUGINS.md](PLUGINS.md), "Commands and governance").

## A governance file

A package lists its hierarchies in `manifest.toml`:

```toml
governance = ["governance/portugal.lua"]
```

A ruleset picks one: `governance = "portugal"` (in its own package),
`governance = "core.rules/generic"` (in another), or an inline table.
Without the key a ruleset uses `core.rules/generic`. A ruleset that names
one is checked against its elections: every body with `elections` must be
one of its `elections.bodies`.

The file returns one table. It holds only data (no functions).

```lua
return {
  id = "portugal",
  name = "Portugal",
  country = "PT",
  description = "...",

  levels = {                                   -- from the top; kinds: state, region, province,
    { id = "estado", name = "Estado", kind = "state" },   -- intermunicipal, municipality, sub_municipal
    { id = "municipio", name = "Município", kind = "municipality", parent = "estado" },
    { id = "freguesia", name = "Freguesia", kind = "sub_municipal", parent = "municipio" },
  },
  player_level = "municipio",                  -- default: the level of kind municipality

  bodies = {                                   -- bodies of several members
    { id = "camara", name = "Câmara Municipal", level = "municipio", elections = "camara" },
  },

  offices = {
    { id = "presidente_camara", name = "Presidente da Câmara", icon = "crown", level = "municipio",
      body = "camara", filled_by = "election", elected_by = "camara", head = true, playable = true,
      permissions = { "politics.*", "team.*", "finance.*", "roads.*" } },
    { id = "vereador_pelouro", name = "Vereador com pelouro", icon = "briefcase", level = "municipio",
      appointed_by = "presidente_camara", chosen_from = "camara", playable = true, max_holders = 16,
      permissions = { "politics.vote" }, delegable = { "finance.*", "roads.*" } },
  },

  opposition_office = "vereador",              -- optional
  state_office = "primeiro_ministro",          -- optional; default: the head office of the state level
  head_office = "presidente_camara",           -- optional; default: the head office of player_level

  permissions = { { id = "harbour.build_quay" } },   -- a mod's own permissions, optional

  organisations = {                            -- companies beside the government, optional
    { id = "operador", name = "Operador concessionado", kind = "company", owns = { "transit_operator:concession" },
      offices = {
        { id = "ceo", name = "Presidente executivo", playable = true, permissions = { "transport.lines", "team.*" } },
        { id = "operacoes", name = "Diretor de operações", appointed_by = "ceo", playable = true, permissions = { "transport.lines" } },
      } },
  },
}
```

### Office keys

| Key | Meaning |
| --- | --- |
| `id`, `name`, `icon` | Names; `icon` is a glyph name for the pictogram UI. Names are not translated (they are a country's proper names) |
| `level` | The level the office belongs to |
| `body` | The body it sits on or presides, optional |
| `filled_by` | `election`, `appointment` or `ex_officio`. Default: `appointment` with `appointed_by`, `ex_officio` with `holder_of`, else `election` |
| `elected_by` | For an elected office: the body whose vote fills it; leave out for a direct election |
| `appointed_by` | For an appointed office: the office whose holder appoints |
| `holder_of` | For an ex officio office: whoever holds that office holds this one too |
| `chosen_from` | The body appointees come from (recorded only: appointments do not check it yet, issue #1796) |
| `reports_to` | The office above in the chain of command. Default: `appointed_by` |
| `dismissed_by` | Offices whose holder may remove this one's. Default: the appointer for appointed offices, nobody for elected ones. Anyone above an appointed office in the chain of command may also remove its holder |
| `appointment_vote`, `dismissal_vote` | The change goes to politics first (kinds `office_appointment`, `office_dismissal`) |
| `head` | The head of government of its level. The player's level needs one, elected and playable |
| `playable` | `true`, `false` (run by the game) or `"god_mode"` |
| `max_holders` | How many hold it at once (default 1); for a territorial office, in each district |
| `territorial` | Each holder serves one district and acts on the map only there (below). Default: `true` for an office of a `sub_municipal` level, else `false` |
| `permissions` | What every holder may do (below) |
| `delegable` | What the appointer may hand to each holder, within what the appointer may do |

A wrong file fails when the game loads it, with a message naming the
place (`offices[3] ('treasurer'): 'appointed_by' names no office: 'mayr'`):
unknown keys, missing references, circles in `reports_to` or in
appointments, malformed or unknown permissions, delegation on an elected
office, a head office with several holders.

## Permissions

A grant is a permission id, an area (`finance.*`) or everything (`*`).

| Permission | Lets the holder | Commands and tools |
| --- | --- | --- |
| `roads.build` | Build roads and change their cross-section; close a road tunnel for works (issue #235); name, join and split streets (issues #566, #627) (the municipality's roads) | `BuildRoadCommand`, `BuildRoadGridCommand`, `BuildFreePathCommand` and a plaza's `PaintSurfaceCommand` (issue #701), `SetCrossSectionCommand`, `RebuildStreetCommand` (a whole street at once, issue #1823), `SetTrackElectrificationCommand` (a railway electrified or its power taken off, a piece or a run, issue #435, asking what `SetCrossSectionCommand` asks), `SetPieceFeatureCommand` (street lamps turned off or on, noise walls added or taken away, issue #435; a line laid under a road this way asks what `LayRoadUtilityCommand` asks), `RenameStreetCommand`, `JoinStreetsCommand`, `SplitStreetCommand`, `BuildRoundaboutCommand`, `CloseTunnelForWorksCommand`, `PlanTunnelRenewalCommand`, `SetTunnelEntranceCommand`, `FitTunnelCommand`, `SetTunnelSidewalksCommand` (#1744), `SetTunnelLineCommand` (a utility line laid through a standing tunnel or taken out, #1745; a line of a layer the state owns, asked of the state, asks `state.grid` instead, as `LayRoadUtilityCommand` does), `BuildTunnelPlatformsCommand`, `BuildTunnelCrossoverCommand` and the undos `UndoTunnelPlatformsCommand`, `UndoTunnelCrossoverCommand`, `UndoRoundaboutBelowCommand` (issue #1679; a state road or railway asks `state.roads` or `state.rail`), `UpgradeAssetDeckCommand` (what a placed structure's deck carries, from its card, issue #823; the state's road or railway asks `state.roads` or `state.rail`); road tools and presets, `tunnel close` |
| `roads.traffic` | Set junctions: lights, signs, priority, crossings, tolls, modal filters (bollards, bus gates; issue #168), lorry bans on single roads (issue #167; a district's is the `lorry_ban` policy), road tunnels' dangerous-goods categories (issue #235), a district's kerb parking rules: charge, time limit, residents' permits, where motorcycles park and whether they pay (issues #183, #935; the parking policies in force there override them), movable bridges' opening rules and openings (issue #39), reversible lanes and roads taken in turns (issue #926) (the municipality's roads); speed zones painted over streets (issue #734); lorry routes and bans painted over roads (issue #736); low-traffic neighbourhoods drawn on the map (issue #735); speed restrictions on railway track (issue #1002), one stretch from the track inspector or many with the tracks menu's speed restriction brush (`track.restriction`) | `SetSpeedZoneCommand`, `SetTrackRestrictionCommand`, `SetJunctionCommand`, `SetJunctionArmCommand`, `ResetJunctionCommand`, `SetJunctionRoundaboutCommand`, `SetModalFilterCommand`, `SetRoadLorryBanCommand`, `SetLorryRoutesCommand`, `PlaceLowTrafficSchemeCommand`, `RemoveLowTrafficSchemeCommand`, `SetTunnelDangerousGoodsCommand`, `SetPathTunnelHoursCommand` (issue #1679), `SetDistrictParkingCommand`, `SetMovableBridgeRulesCommand`, `OpenMovableBridgeCommand`, `SetLaneControlCommand`; `bridge` console command; junction tool (each road's lorry button), district panel's parking row, `parking zone` |
| `roads.demolish` | Bulldoze the municipality's roads | `BulldozeRoadCommand`; bulldoze |
| `terrain.shape` | Raise, lower, flatten, smooth, restore the ground; clean up contaminated ground; commission resource surveys; restore worked-out quarries and clay pits; build and remove retaining walls (issue #38) | `TerraformCommand`, `TerraformSlopeCommand` (an even slope between two points), `CleanUpContaminationCommand`, `CommissionSurveyCommand`, `RestorePitCommand`, `BuildWallCommand` and `RemoveWallCommand` for a retaining wall; terrain tools |
| `planning.zone` | Paint and remove zoning | `PaintZoneCommand`, `ZoneAreaCommand` (rectangle, strip along a road, block fill; issue #687); zoning tools |
| `planning.land_use_plan` | Propose land-use plan changes; propose expropriating a private building (issue #324; pulling it down besides also needs `buildings.demolish`); ask for and revoke environmental permits for quarries, mines and fields (issue #136); grant oil pipeline routes and take pipelines out (issue #255: the oil companies build and pay for them); propose listing a building as heritage or lifting its listing (issue #277); declare and lift protected views, which set height limits (issue #119) | `ChangeLandUsePlanCommand`, `RestoreLandUsePlanCommand`, `SetHeritageListingCommand`, `ProtectViewCommand`, `RemoveProtectedViewCommand`, `ExpropriateBuildingCommand`, `RequestExtractionPermitCommand`, `RevokeExtractionPermitCommand`, `BuildOilPipelineCommand`, `RemoveOilPipelineCommand`, `SellPropertyCommand` (selling municipal property, `sell_land`, issue #579); land-use plan tool (and its undo); `expropriate`, `permit`, `pipeline`, `heritage list\|delist` and `heightlimit view` console commands |
| `planning.districts` | Add, rename, recolour, paint and delete districts; mark and remove viewpoints (issue #790) | `CreateDistrictCommand`, `RenameDistrictCommand`, `SetDistrictColourCommand`, `PaintDistrictCommand`, `DeleteDistrictCommand`, `AddViewpointCommand`, `RemoveViewpointCommand`; district tool and panel, viewpoints panel |
| `buildings.place`, `buildings.demolish` | Start and demolish buildings (a private one in use is paid for, issue #1792; a protected historic one through politics, `heritage_demolition`, issue #324); build and fill in underground malls | `PlaceBuildingCommand`, `DemolishBuildingCommand`, `PlaceUndergroundMallCommand`, `RemoveUndergroundMallCommand`; `SetClearRuinsCommand` (`buildings.demolish`: ruins pulled down on their own, issue #690) |
| `props.place` | Place, move and remove props and trees; paint ground, strips and stamps (issue #702: `PaintSurfaceCommand`, `RemoveSurfaceCommand`) | `PlaceAssetsCommand`, `RemovePlacedAssetsCommand`, `MovePlacedAssetCommand` and its undo, `UndoMoveAssetCommand` (#1688), `ClearPlacedAssetsCommand`; props tool; `ReplacePlacedAssetsCommand` and its undo, `UndoReplacedAssetsCommand` ("Replace in an area", issue #692; its roads, `ReplaceRoadsCommand`, need each road's own permission and the new type's) |
| `utilities.build`, `utilities.remove` | Build and remove utility facilities and lines | `DigCanalTunnelCommand`, `RemoveCanalTunnelCommand` (issue #1679), `PlaceUtilityFacilityCommand`, `BuildSolarPlantCommand`, `BuildDamCommand` (weirs and small dams; a large dam the ruleset leaves to the state needs `state.grid`, as do power lines and substations on a layer the ruleset gives the state, such as the 150 to 400 kV grid, and gas pipelines, mains and stations where it gives the state or a private operator that gas layer, drawn, placed or laid under roads, when asked of the state with `AsState`), `RemoveDamCommand` (a dam the state keeps asks `state.grid` instead, whoever asks, issue #827; not in the scenario editor), `ChooseDamVillageCommand` (a dam's resettlement village, issue #583), `BuildUtilityLineCommand`, `ChangeUtilityLineTypeCommand` and `ChangeUtilityLinesCommand` (drawn lines, one or a run, changed to another type or voltage where they lie, issue #435; `state.grid` with `AsState` on another level's line), `UndoNetworkEditCommand` (the undo of these and of the road and track edits above, asking what the edit asked), `LayRoadUtilityCommand`, `RemoveUtilityCommand` (a facility under a project concession is bought back first, its price paid, M13 wave 2; another level's lines and facilities are not the municipality's to take out, issue #818: done with `AsState`, it asks `state.grid` instead when anything of the state's would go; the same flag makes `SetCrossSectionCommand`, `BulldozeRoadCommand`, `BuildRoundaboutCommand`, `SetJunctionRoundaboutCommand`, `RemovePlacedAssetsCommand`, `MovePlacedAssetCommand` and `ClearPlacedAssetsCommand` ask `state.grid` besides their own permission when a buried line of the state's would change or go; without it a rebuilt road keeps the line and the others are refused); flood walls, levees, quays and canals (issue #38: `BuildWallCommand`, `FloodGateCommand`, `RepairWallCommand`, `RemoveWallCommand`, `DigCanalCommand`, `ReprofileCanalCommand` (a canal's width and depth along its line, issue #571), `RemoveCanalCommand`; the river flood response, whether flood gates close on a warning, issue #344: `SetFloodResponseCommand`; `state.grid` instead where the ruleset gives the state storm drainage, for flood walls and levees, or water sources, for quays and canals); a utility company's upkeep of a network it runs, its say on another term and its bids for facilities (`SetConcessionUpkeepCommand`, `SetConcessionStanceCommand`, `SetProjectBidCommand`, issue #1412); utility tools |
| `utilities.operator` | Choose who runs a municipal utility; hand one project to a concessionaire on the bid the mayor picks (with `utilities.build`), buy a concession back, renew one or let it lapse (M13 decision 6); buy and sell power and water with neighbours; keep the grid ready for storms (trees trimmed back from the lines, line crews on standby) | `SetUtilityOperatorCommand`, `ConcedeFacilityCommand`, `BuyBackConcessionCommand`, `SetConcessionRenewalCommand`, `SignTradeContractCommand`, `EndTradeContractCommand`, `SetStormReadinessCommand` |
| `services.build` | Build and pull down public service buildings (schools, clinics, stations...) the municipality runs | `PlaceServiceBuildingCommand`, `RemoveServiceBuildingCommand`; service placement tool (`services.*` tools) |
| `services.level` | Run them: open and close service buildings, set a service's level (the share of its staff the city pays for), the winter service, a flu vaccination campaign, the epidemic response (advice, schools shut, lockdown), evacuating the low coast before a storm surge (issue #345), ordering and lifting an evacuation (issue #358), including a warning's own zone (#615), choosing what is repaired first after a disaster (#767), and which city events are held and where (#761) | `SetCityEventCommand`, `SetCityEventHostCommand`, `EvacuateWarningCommand`, `SetRepairPriorityCommand`, `SetServiceBuildingOpenCommand`, `SetServiceLevelCommand`, `SetWinterServiceCommand` (ploughs and gritters), `SetVaccinationCampaignCommand` and `SetEpidemicResponseCommand` (as the clinics' owner: `state.services` where the state runs them), `EvacuateCoastCommand`, `OrderEvacuationCommand`, `LiftEvacuationCommand`; `winter`, `disease campaign`, `disease response`, `surge evacuate` and `evacuate` console commands |
| `transport.facilities`, `transport.remove` | Build and remove car parks, depots and stops, cable cars, monorails (issue #199), balloon fields and airship masts (issue #222), airports (issue #219) | `PlaceTransportFacilityCommand`, `RemoveTransportFacilityCommand`, `ClearPlatformsCommand` (#1580: `transport.remove`, and what bulldozing each piece of its track needs), its undo `RestorePlatformsCommand` (`transport.facilities`), `SetStreetStopValidatorsCommand` (a drawn street stop's ticket validators, #1557), `AddCableCarLineCommand`, `RemoveCableCarLineCommand`, `AddSkiRunCommand`, `RemoveSkiRunCommand` (ski runs, #426), `AddMonorailLineCommand`, `RemoveMonorailLineCommand`, `AddAirTourSiteCommand`, `RemoveAirTourSiteCommand`, `PlaceAirportCommand`, `RemoveAirportCommand`, `SetAirportCargoRoomCommand` and `SetAirportCargoCommand` (a cargo shed's rooms and grade, #1421); freight terminals (#1363): `LayYardCommand`, `SetTrackRoleCommand`, `DrawLoadingPlaceCommand`, `ResizeLoadingPlaceCommand`, `PlaceFreightStorageCommand`, `PlaceTerminalPartCommand`, `SetTerminalConnectionCommand`, `SetDangerousGoodsCommand`, `SetWagonSortingCommand`, `SetTerminalTrainCommand`, `RenameTerminalCommand`, `ConvertYardCommand`, `PlaceTerminalPresetCommand`, `RemoveLoadingPlaceCommand`, `RemoveFreightStorageCommand`, `RemoveTerminalPartCommand`, `RestoreAreaFreightCommand` (the undo of an area bulldoze's, `transport.facilities`); a loading place that is or becomes a firm's own siding, also one that an undo brings back, asks as well for the corners and the middle of the firm's lot (`LandPlaces`), so an office builds one only on lots in its own area; the distance dangerous goods keep (docs/TRANSIT.md, "Dangerous goods") is no matter of office: it holds for everyone, the scenario editor too; `monorail`, `airtour` and `airport` console commands |
| `transport.lines` | Open, change and close transit lines; set fares and fare zones | `AddBusLineCommand` (with new stops from the line wizard it needs `transport.facilities` too, issue #715), `AddThroughLineCommand` (a railway line with both ends beyond the map, issue #1414), `SetBusLineBusesCommand`, `RemoveBusLineCommand`, `SetBusLineServiceCommand` (a train line's units coupled too, issue #933), a train line's top speed (`SetLineTopSpeedCommand`, issue #1002), headway holding on or off (`SetLineHeadwayHoldingCommand`, issue #718), where its fares are checked (`SetLineFareCheckCommand`, issue #1549; `SetMoverFareCheckCommand` for monorails, ferries, cable cars and funiculars, issue #1554), a line's name (`SetTransitLineNameCommand`, issue #721), a funicular's and a helicopter shuttle's colour (`SetFunicularColourCommand`, `SetHeliLineColourCommand`; a cable car's is `SetCableCarColourCommand`, issue #828), `SetTransitFaresCommand`, a car shuttle's own (`SetShuttleFaresCommand`, issue #1414); what replaces worn vehicles (`SetFleetRenewalCommand`, issue #719); the contract of a line a played concessionaire runs (`SetLineContractCommand`, issue #1412); the train a freight yard sends out and the gauge and power of its track (`SetFreightYardTrainCommand`, `SetFreightYardTrackCommand`, issue #919); ferry lines with their piers (issue #215): `AddFerryLineCommand`, `RemoveFerryLineCommand`, `SetFerryColourCommand`, `SetFerryTimetableCommand`; a monorail's trains and colour (issue #199): `SetMonorailTrainsCommand`, `SetMonorailColourCommand`; helicopter shuttle lines (issue #425): `AddHeliLineCommand`, `RemoveHeliLineCommand`, and the flight corridors the player draws: `AddHeliCorridorCommand`, `RemoveHeliCorridorCommand`; a robotaxi service's service area (issue #423): `SetServiceAreaCommand`; bus line tool, robotaxi area tools, ferry tool, lines panel and the `heli` console command |
| `finance.taxes`, `finance.fees`, `finance.loans`, `finance.grants`, `finance.incentives` | Money | `SetTaxRateCommand` (a municipal tax; `state.taxes` for the state's), `SetFeeCommand`, `TakeLoanCommand`, `RepayLoanCommand`, `ApplyForGrantCommand`, `SetIncentiveCommand`, `SetLandIncentiveCommand`, `SetTrainingProgrammeCommand`, `SetRenovationGrantCommand`, `SetRooftopSolarSubsidyCommand` |
| `finance.budget` | Share out the budget between departments | `SetBudgetSharesCommand` |
| `politics.vote`, `politics.propose`, `politics.decide`, `politics.referendum`, `politics.petition`, `politics.coalition`, `politics.campaign`, `politics.motion`, `politics.lobby` | Politics (`politics.lobby`: ask the state for works and co-funding, issue #325) | `SetPartyVoteCommand`, `WithdrawProposalCommand`, `EnactPolicyCommand`, `RepealPolicyCommand` (`politics.propose`, then through politics), `DecideProposalCommand`, `SetCityNameCommand` (`politics.decide`: renaming the city, issue #626), `CallReferendumCommand`, `StartPetitionCommand`, `ProposeCoalitionCommand`, `EndCoalitionCommand`, `MakePromiseCommand`, `SetCampaignSpendingCommand`, `NoConfidenceCommand`; `LobbyForWorksCommand`, `LobbyForFundingCommand`, `LobbyForServiceCommand`, `LobbyForGridCommand`, `LobbyForGridFacilityCommand`, `LobbyForStreetGridCommand`, `LobbyForRoundaboutCommand`, `LobbyForRebuildCommand`, `LobbyForFellingCommand`, `LobbyForRoadLineCommand` (issues #828 and #829), `LobbyForLandmarkCommand` (a real landmark of the state's, issue #1665), `LobbyForWoodlandCommand` (a permit to clear natural woodland, M13 wave 2; the city pays a replanting fee a hectare, the ruleset's), `LobbyForWoodlandSwapCommand` (the same permit to swap its trees between broadleaf and conifer, issue #692), `ObjectToStateProjectCommand`, `LobbyMeetingCommand`, `WithdrawLobbyCommand` (`politics.lobby`; a state-run service the state then builds, `StateServiceCommand`, needs `state.services`, a line of its grid, `StateGridCommand`, or a station of it, `StateFacilityCommand`, `state.grid`; the works the state then builds, `StateWorksCommand`, come from the rules and name `state.roads` or `state.rail`; so do the street grid, roundabout and rebuild it grants, `StateStreetGridCommand`, `StateRoundaboutCommand` (`state.roads`) and `StateRebuildCommand` (the road's own, or `state.grid` for a town's road whose state lines change), and a line under a road, `StateRoadLineCommand` (`state.grid`); the landmark it grants, `StateLandmarkCommand`, names `state.roads`, or `state.rail` for one that carries its railways, as proposing such a landmark does (`PlaceBlueprintCommand`, which is `props.place` for the city's own; issue #1665); the woodland it grants, `StateClearWoodlandCommand`, is the state's say, `state.oversight`, as is `ClearWoodlandCommand`, the area bulldoze's clearing of natural woodland for whoever holds it, and `StateSwapWoodlandCommand`, `SwapWoodlandCommand` and its undo, `UndoWoodlandSwapCommand`, which swap its trees, issue #692) |
| `politics.territory` | Propose growing the municipality: annexing a neighbour's land, merging with a neighbour (issue #337; decided by the ruleset's `annexation` and `merger` approvals). Covered by the mayors' `politics.*` | `AnnexTerritoryCommand`, `MergeNeighbourCommand`; the Planning group's "Annex land" tool (issue #576); `territory annex` and `territory merge` console commands |
| `politics.agreements` | Negotiate, sign and end agreements with neighbouring municipalities and the region (issue #336; signing is decided by the ruleset's `agreement` approvals). Covered by the mayors' `politics.*` | `NegotiateAgreementCommand`, `SignAgreementCommand`, `EndAgreementCommand`; the `agreements` console command |
| `team.appoint`, `team.dismiss`, `team.delegate` | The team | `AppointCommand`, `DismissCommand`, `DelegateCommand` (also checked against the hierarchy) |
| `region.funding`, `region.networks`, `region.opinion` | The region's (issue #1408; held by the regional president, [Above the town](#above-the-town)). `region.funding`: answer the town's requests for regional co-funding and offer co-funding of the region's own accord. `region.networks`: build and run what the ruleset gives the intermunicipal level (`TransportOwner.Regional`, `UtilityOwner.Regional`), instead of `transport.*` or `utilities.*`, while a player holds it. `region.opinion`: decide proposals the ruleset leaves to the region (`by = "region"`) and give the region's opinion where an approval asks for it (`region_opinion`) | `AnswerRegionalFundingCommand`, `OfferRegionalFundingCommand`, the politics panel's region cards, the `agreements answer` and `agreements offer` console commands (`region.funding`); `PlaceTransportFacilityCommand`, `RemoveTransportFacilityCommand`, the bus line commands and `SetTransitFaresCommand` on the region's depots, lines and buses, `PlaceUtilityFacilityCommand`, `BuildUtilityLineCommand` and `SetUtilityOperatorCommand` on a regional layer (`region.networks`, `IRegionalNetworkCommand`); `DecideAsRegionCommand`, `GiveRegionOpinionCommand`, the politics panel's region buttons (`region.opinion`) |
| `state.roads`, `state.rail`, `state.grid`, `state.telecom`, `state.services`, `state.taxes`, `state.oversight` | The central government's (issue #329: each is checked on the commands it covers). `state.roads`: build, rebuild and remove state roads (trunk roads, motorways by default; the ruleset's road class owners), instead of `roads.build` and `roads.demolish`. `state.rail`: the same for the state's railways (main, commuter and high-speed lines by default; the ruleset's `networks.rail` owners), and for the junction commands at a level crossing of one. `state.grid`: the dams, power lines and substations the ruleset gives the state. `state.telecom` (issue #1413): the telecom backbone the ruleset gives the state (`networks.telecom.backbone = "state"`, or a private operator's): a fibre or telephone exchange or a cable headend placed as the state (`PlaceUtilityFacilityCommand` with `AsState`) is the state's work, at no cost to the city; asked by the municipality it stays the town's request to the operator, under `utilities.build`. `state.services`: build and run the services the ruleset gives the state or a private concession (below), instead of `services.build` and `services.level`. `state.taxes`: set a tax the state sets (`set_by = "state"`: VAT, IMT, the state's income tax), instead of `finance.taxes`; no municipal vote. `state.oversight`: the state's say on local decisions, deciding proposals the ruleset leaves to the state (`by = "state"`) and giving the state's opinion where an approval asks for it (`state_opinion`) | God mode; `BuildRoadCommand`, `SetCrossSectionCommand`, `BulldozeRoadCommand`, `BuildRoundaboutCommand`, `BuildRoadGridCommand` (either of its two roads), `AddStructureDeckCommand` and the junction and lane commands on state roads and railways, their presets (`state.roads`, `state.rail`); `BuildDamCommand`, `RemoveDamCommand`, `SetDamRulesCommand`, `ChooseDamVillageCommand`, `BreakDamCommand`, `PlaceUtilityFacilityCommand`, `BuildUtilityLineCommand` asked of the state, and the removals and road works that would take out the state's lines, with `AsState` (issue #818; see the `utilities.build` row) (`state.grid`); the service commands (`state.services`); `SetTaxRateCommand` on a state tax (`state.taxes`); `DecideAsStateCommand`, `GiveStateOpinionCommand`, the politics panel's state buttons (`state.oversight`); `TransferNationalAssetCommand` (buying and selling national assets, issue #330: the asset's own, `state.roads`, `state.rail`, `state.grid`, `state.telecom` for a telecom network such as `utilities.telecom.backbone`, or `state.services`; see "National assets" in [POLITICS.md](POLITICS.md)) |
| `company.tunnels` | A private railway company's own (issue #1414): order works in the tunnels the company owns, which it pays (`TunnelOwner`, "Works in a company's tunnel" in [TUNNELS.md](TUNNELS.md)). Only an organisation's office is given it, and it counts only there; no office of the town, the region or the state has it, in god mode neither | `PlanTunnelRenewalCommand`, `SetTunnelEntranceCommand`, `FitTunnelCommand`, `SetTunnelOverheadCommand`, `SetTunnelSidewalksCommand`, `SetTunnelLineCommand`, `BuildTunnelCrossoverCommand`, `BuildTunnelPlatformsCommand` (rescue platforms), the undo of the last two, `SetTrackRestrictionCommand` (one stretch), each in a company's tunnel; the tunnel's card, the rescue platforms tool |
| `game.pace`, `game.weather`, `game.roles` | The game itself: always the host's | `SetCalendarPaceCommand`, `SetConstructionSpeedCommand` (construction speed), `SetGameSpeedCommand` (multiplayer pace), `SetWeatherCommand`, `TakeOfficeCommand`, `SetDisastersCommand`, `SetDisasterKindCommand` (`game.pace`: which disasters happen and how often, issue #765) |

**Services by who runs them.** A public service's permission follows the
ruleset's `services` table (`ServiceOwnership`, from `Rules.Activate`): a
service category takes the owner of the entry with its id (`police`,
`fire`, `health`...; a category the ruleset does not name is the
municipality's). The municipality's, shared and intermunicipal services
need `services.build` and `services.level`; the state's and private ones
(Portugal and France: health and hospitals, higher education, courts, prisons, the
post; the police is the state's too, but its `municipal_option` lets the
city build its own; an English district: also the county's schools, fire
stations and care homes; generic: courts and prisons) need
`state.services`, which only god mode's offices hold (the head of
government, `playable = "god_mode"`). The commands also refuse a state-run
service outside god mode themselves ("The state runs this service."), so a
game without governance keeps the rule. Who runs a service also decides
who pays: the city's budget takes only its share of the upkeep and build
cost (`municipal_cost_share`; nothing for the state's and private
services, even when god mode builds them). The offices grant them as follows:

| Ruleset | `services.build` and `services.level` | `services.level` only |
| --- | --- | --- |
| Generic (`core.rules`) | Mayor, head of services (`services.*`); deputy mayor by delegation | District manager |
| Portugal | Presidente da Câmara; vice-presidente and vereadores com pelouro by delegation | Presidente da Junta de Freguesia |
| France | Maire; adjoints and conseillers délégués by delegation | Maire délégué |
| England | Leader of the council or elected mayor; deputy and cabinet members by delegation | Chair of the parish council |

The table lives in `Commands/CommandPermissions.cs` (commands) and
`ToolPermissions` (toolbar tools, by tool id). A mod's command implements
`IGovernedCommand` to name its permission, `IMultiGovernedCommand` when it
needs several at once (the parallel tool, `BuildParallelCommand`, needs
`roads.build`, `utilities.build` and `props.place` for the strands it lays),
or `IWorldGovernedCommand` when it
depends on what the command acts on (the road commands: a state road needs
`state.roads`). A HUD option can name its own permission (`HudMenuOption.Permission`). Commands not listed (demos,
cheats, the map editor, the rules' own bookkeeping) need none and are named in
`CommandPermissions.Ungoverned`; a test fails when a new command is in
neither. God mode's disasters (`TriggerDisasterCommand`,
`EndDisasterCommand`, issue #343) are among them: the
`GodModeDisasters` cheat chosen at the start is their permission. So is a
tunnel fire set off from the console or a scenario (`StartTunnelFireCommand`,
issue #235), an event like a flood, and an airport's fuel supply taken down
(`DisruptAirportFuelCommand`, issue #1440). So are a player dropping out of a live
game and returning (`PlayerDroppedCommand`, `PlayerReturnedCommand`,
issue #376, "AI cover" below): the rules' only, and a copy a player issues is
refused by the command itself. Looking is never restricted.

**Cheats, demos and the scenario's events** (issue #501). Some of the
`Ungoverned` commands change the game rather than play it. They are listed in
`CommandPermissions.ChangesRules`:

- the console's demos: random trips, stub homes and jobs, settled
  households, the traffic and economy demos;
- the console's traffic detail (`traffic detail`), which changes trip
  times for everyone (issue #1044);
- the calendar jumping ahead, and construction finished at once;
- the scenario's own bookkeeping: `BeginRulesCommand`, `UnlockFeatureCommand`,
  `ObjectiveResultCommand`, `PlayOnAfterScenarioCommand`,
  `SetFerryStoppedCommand`, `LoseScenarioCommand`, scripted
  notifications and asset date overrides;
- the scenario editor's brushes: geology, territory, protected areas,
  contamination, census and building imports;
- events: outbreaks, epidemics, high water, tunnel fires, strikes and
  breaks of an airport's fuel supply, the surge climate
  and god mode's disasters;
- governing a neighbour;
- the side of the road and track, painted or asked for by an area
  (issue #1729): `PaintDrivingSideCommand`, its undo and
  `SetAreaSidesCommand`;
- filling buildings with households and workers at once (issue #879,
  `FillBuildingsCommand`).

A player gives one of these only in the scenario editor, when its cheat is
on, or holding `game.roles`, which only the host holds (all of `game.*` is
the host's). The cheats are `InstantConstruction` for finishing
construction, `GodModeDisasters` for the events and disasters,
`GodModeGovernment` for governing a neighbour and for the side of the road,
and `FillBuildings` for filling buildings. The commands for the last two also refuse
without their cheat, whoever gives them (the side of the road's not in the
scenario editor). A game with no government
and no multiplayer session (a single player's own console) allows them
too. The rules and the game's AI always may. Anything else is refused,
with a "Not your office's to do" note on the issuer's machine. The rest of
`Ungoverned` is bookkeeping any player may do: offices, a member's own
politics, presence, the traffic view, and playing on after losing with one's
company (`PlayOnAfterLosingCommand`, for oneself only).

**Politics acts for the issuer's party** (issue #546). Votes, petitions,
promises, campaign spending, referendums, coalitions and the mayor's
decisions are the player's party's. A player who changed party
(`GovernanceState.PartyOf`) is refused them. A motion of no confidence
and withdrawing a proposal act for the issuer's own party. A refusal is
shown on the issuer's machine only.

**A coalition partner's department** (issue #1790,
`Core/Politics/Governance/GovernanceOffices.cs`). A partner may ask to run
the town's money or its services. That is one of the offices above: the first
appointed one of the town with `finance.taxes` or `services.build` of its own
(a treasurer), else one they can be delegated to (a deputy's pelouro). The
mayor appoints the party's colleague, the game, to it, with the powers it
needs delegated; when the partner leaves the government the colleague is
dismissed, or only those powers taken back when it holds others. See
"Coalition partners" in [POLITICS.md](POLITICS.md).

Every command that can go to politics as a proposal knows its issuer
(`IIssuedCommand`), and its proposal is sponsored by the issuer's own party
(`CommandSponsor.Of`). Those commands are:

- taxes, fees, loans, budget shares and fares;
- bus, tram and train lines;
- public service buildings and utility facilities (public works and
  contested projects);
- dams, extraction permits and heritage listing;
- expropriation and pulling down a protected building;
- policies, land-use plan changes and their undo;
- annexation, mergers and agreements with neighbours.

A player still in the player's party sponsors as before. One who changed
party sponsors for their new party, which is not the mayor's side, so even
small works go to a vote. The rules and the game's AI sponsor as the
player's party, unchanged. `Issuer` is never sent: `ApplyCommandsSystem`
sets it from the turn's sender. The approved copy a proposal carries keeps
it (`AsApproved`), also in saved games, so the player who asked hears it
when the approved order cannot be carried out after all.

The console's `time +N` and `time hh:mm` say before trying when they are
not allowed. Moving the calendar forward is one of the commands above that
change the rules: in a game with a government only the host may, or the
scenario editor.

## God-mode ministers

The player is local government; the state is the game's
([design/POLITICS.md](design/POLITICS.md), "never central government").
God mode is the exception, and since issue #1413 the state it opens is
split into offices that several players can share:

| Ruleset | Transport (`state.roads`, `state.rail`) | Telecoms (`state.telecom`) | Energy (`state.grid`) |
| --- | --- | --- | --- |
| Generic | Minister of transport | Minister of telecommunications | Minister of energy |
| Portugal | Ministro das Infraestruturas | Secretário de Estado das Comunicações | Ministro do Ambiente e Energia |
| France | Ministre des Transports | Ministre délégué chargé du Numérique | Ministre de l'Énergie |

- Each is `playable = "god_mode"`, on the state level, appointed by the
  head of government. Outside god mode nobody plays them ("This office is
  run by the game") and they do nothing.
- **The head of government keeps all of `state.*`**, the three split areas
  too, as a presidente da Câmara keeps the areas a pelouro holds. So
  single-player god mode is unchanged: the player holds the head of
  government and with it every state power. In co-op a minister shares
  their sector with the head of government, and has nothing else: no
  town tools, not `state.services`, `state.taxes` or `state.oversight`.
- **Who may play them.** In a god-mode game (`GovernanceState.GodMode`)
  any person may hold an office marked `"god_mode"`, not only the player
  who holds the head of government (`GodModePlayer`). The head of
  government still goes to the municipality's head (or the coordinator,
  [MULTIPLAYER.md](MULTIPLAYER.md#lobby)); in single player an empty
  ministry is run by its appointer as every office is.
- **Acting as the state is per player.** A person acts as the state when
  they hold a god-mode office in a god-mode game
  (`GovernanceState.ActsAsState`); before, one world-wide flag made "the
  player" the state. Politics asks through `PoliticsWorld.StateRoles`:
  deciding a proposal the ruleset leaves to the state and giving the
  state's opinion need the issuer to act as the state (and
  `state.oversight`, as before); a proposal of the town's own side that the
  state approves is enacted at once only when the municipality's head acts
  as the state too, otherwise it waits for a state player's decision (or
  the game's national government at the end of its days). While anyone
  acts as the state, the game's own state builds no services of its own,
  as god mode did.
- **Ministers answer the town's requests.** While anyone acts as the
  state, a request the town makes to it (lobbying, [POLITICS.md](POLITICS.md))
  goes to the person answering for its sector: the minister whose office
  grants the request's state permission (`PoliticsWorld.StatePermissionOf`:
  `state.roads` for roads, `state.rail` for railways, big transport and
  the state's lines, `state.telecom` for its telecom lines and stations,
  `state.grid` for the rest of its grid), else the head of government
  (services and co-funding are theirs: `state.services`, `state.taxes`),
  the lowest-numbered person when several hold the office
  (`GovernanceState.AnswererFor`). When that person is the town's own head
  (single player, or a mayor who heads the government with the ministry
  empty) the request is granted at once, as before; when nobody plays the
  state it goes to the state's review as outside god mode. The person
  answering sees it at the top of the politics panel's state tab (a
  picture of the sector, its title, what it costs on mouse-over) and
  grants or turns it down with `AnswerLobbyCommand`, which needs the
  sector's permission and is refused to anyone else; it is final, with no
  undo, like the state's review. The town hears the answer as from the
  review ("Granted by the state: ...", the mayor's credit, "Turned down
  by the state: ..."). A request whose minister leaves passes to whoever answers
  its sector then (`PoliticsWorld.AnswererOf`), back to the review when
  that is nobody; the quarterly review leaves the others to their person
  and only shelves those left unanswered for two years. Only the home
  town's requests go to people; a neighbour's are granted at once as
  before. Who answers a waiting request is saved (politics version 15).
- **Saves and multiplayer.** Who holds which ministry is in the government
  every machine holds alike and saves (layout 5 adds `GodMode`; an older
  save is in god mode when it had a god-mode player). Nothing per player
  is kept in politics: the world-wide flag's slot in the politics save is
  written as false and ignored when read.
- **The lobby** offers the ministers as roles of the governed
  municipality only when the game is in god mode
  ([MULTIPLAYER.md](MULTIPLAYER.md#lobby)).

## Territory

A sub-municipal office (a presidente de junta, a maire délégué, the generic
district manager) governs one part of the town, not all of it (issue #327).
Its territories are the map's districts (drawn with the district tool,
`planning.districts`; they lie inside the municipality): each holder
of a territorial office serves one district (`OfficeHolder.Territory`, its
number), and `max_holders` counts in each district (one presidente per
freguesia).

- **Where it acts.** A territorial office's grants that are about places
  (everything but `politics.*`, `team.*` and `game.*`: `Permissions.IsPlaceBound`)
  apply only at places inside its district. Its holder votes and campaigns
  like anyone, but places props, opens a school or builds only in their
  district, and never acts on the whole town at once (a service level, a
  tax, clearing every prop): those are city-wide. The rest of their offices
  (an ex officio seat in the assembly) are not territorial.
- **Commands at a place.** A command that acts somewhere implements
  `IPlacedCommand` (`PlacesIn`: the map positions); `ApplyCommandsSystem`
  checks every permission it needs at the district of each place
  (`GovernanceSession.AllowsAt`, `GovernanceState.PermissionsAt`). A
  command that is not placed is checked city-wide (`GovernedPlace.CityWide`).
  Placed so far: `PlaceAssetsCommand` (every copy), `MovePlacedAssetCommand` and its undo, `UndoMoveAssetCommand` (where the asset stands and where it goes), `RemovePlacedAssetsCommand`
  (the brush's centre and every asset it would remove, issue #549: the centre
  and rim alone could miss a sliver of another district), `PlaceServiceBuildingCommand`,
  `RemoveServiceBuildingCommand`, `SetServiceBuildingOpenCommand` (the
  building), `TerraformCommand` (the brush's centre and eight points on its
  rim, `CommandPermissions.Circle`, issue #547), `TerraformSlopeCommand` (both
  ends' circles and the strip's middle and edges every 32 m, issue #699). Refused outside the district: "Only in the district your office
  serves".
  `GovernanceState` keeps each (player, place) permission set it works out
  (issue #558: the toolbar asks for every tool each frame) and drops them all
  as soon as a fingerprint of what they are made from changes: the holder
  lists, each holder's player, territory and delegation, the players who
  dropped out, the host and the vacancy policy. `PermissionsAt` returns a copy
  the caller may change.
- **The toolbar** asks whether the player may act somewhere
  (`GovernedPlace.Anywhere`), so a parish president keeps the props tool
  and is refused only where it is not theirs.
- **Filling one.** `Appoint` takes the district (`AppointCommand.Territory`;
  refused without one: "Choose the district this office serves"), and so do
  `SetElected` and `Seat` (the rules, for elections) and `TakeOffice` (the
  console's `gov role <office> <district>`). A person holds one seat of an
  office; the AI (party colleagues) may serve several districts, and
  `DismissCommand.Territory` removes just one of them. The team panel lists
  the seats with their district and offers appointments district by district
  (`TeamOffice.FreeTerritories`, from the districts the panel passes to
  `GovernanceTeam.Offices`).
- **Saves.** The `governance` section keeps each holder's district from
  version 2; holders in older saves serve none (they act nowhere on the map
  until appointed again). A deleted district leaves its holders with nowhere
  to act.

Shipped: the generic `district_manager` (appointed by the mayor, playable,
one per district: `services.level`, `props.place`), Portugal's
`presidente_junta` and France's `maire_delegue` (elected; the game does not
hold parish elections yet, so only the rules or the console seat them).

## Above the town

The region above the town can be played (issue #1408): its head, the
generic `regional_president`, Portugal's `presidente_ccdr`, France's
`president_region`. Since issue #1409 it is one government over every
town of the game, with offices, a budget and elections of its own
([One region over the towns](#one-region-over-the-towns)); the towns'
governments keep copies of its offices, which nobody holds.

- **Seating.** The lobby lists it under "Above the town"
  ([MULTIPLAYER.md](MULTIPLAYER.md#lobby)), in the main municipality only.
  Above the town only the head of a level is played (`LobbyRoles.AboveTown`;
  `LobbyState.SeatProblem` refuses another office there: "Above the town,
  only the head of a level can be played."), and an office on another
  branch of the hierarchy (a county the town is not under) never is. The
  seat is in the region's own government, above the town
  (`GovernanceSession.TakeRegionOffice`), until the region's voters say
  otherwise (`elections.region`; without it the seat lasts the game).
- **Nobody holds it.** The game runs it, as before: co-funding is answered
  at once by the region's formula, the intermunicipal networks are not the
  town's to build, and the region's opinions and decisions come at their
  deadline. The same while its holder has dropped out
  (`RegionalOffice.Played` is false).
- **Co-funding** (`region.funding`). The town asks the region (partner 0)
  as before; while a player holds the office the request waits for them
  (`NegotiationOutcome.Asked`, `AgreementBook.RegionAsks`). They grant it,
  refuse it or offer other terms (at most 60 % of a kind of construction,
  no more than the region's funds left for the town); an offer stands six
  months, and the town signs it by proposing the same terms, through its
  own `agreement` approval. A request not answered in two months is
  answered by the formula. The holder's advisor says when requests wait
  (`politics.region_funding` check).
- **Regional networks** (`region.networks`). What the ruleset gives the
  intermunicipal level (a metropolitan transport authority's facilities and
  lines, a bulk-water or power layer whose owner is `regional`) is the
  holder's: the commands on it need `region.networks` instead of the
  town's `transport.*` or `utilities.*` (`RegionalNetworks.Route`), and the
  town's own transport and utility offices may no longer act on it. The
  holder picks up the transport and utility tools for it; every command is
  still checked. The region's own budget pays (issue #1409), and an undo of
  a regional facility or line is the holder's too (`region.networks`),
  refunded to it.
- **The region's say** (`region.opinion`). An approval may ask the
  region's opinion (`region_opinion = true`), given before the state's when
  both are asked, or leave the decision to the region (`by = "region"`;
  [RULESETS.md](RULESETS.md)). The holder gives or decides it in the
  politics panel; otherwise the game does at the deadline (30 days for an
  opinion, 60 for a decision), going with the town's voters. Portugal asks
  the CCDR's opinion on a land-use plan change.
- **Saves.** The region's requests and offers are saved with the
  agreements (layout 2), its say on proposals with politics (version 14);
  older saves have none.

## Organisations

Companies are organisations beside the government's levels (issue #1410):
the town's own transport company, a transit operator, a water or power
concessionaire. Each has offices of
its own (a CEO, a head of operations) whose permissions count only on what
the company owns, as a district manager's count only in their district.
A company's CEO runs its lines, its fleet and the networks it holds in
concession; they cannot zone, build streets or set taxes, and deal with the
town and the state through what already exists (concessions, track access,
asking the state).

```lua
organisations = {
  { id = "transit_concessionaire", name = "Transit concessionaire", kind = "company", icon = "bus",
    owns = { "transit_operator:concession" },
    offices = {
      { id = "transit_ceo", name = "Chief executive", playable = true,
        permissions = { "transport.lines", "team.appoint", "team.dismiss" } },
      { id = "transit_operations", name = "Head of operations", appointed_by = "transit_ceo", playable = true,
        permissions = { "transport.lines" } },
    } },
  { id = "utility_concessionaire", name = "Utility concessionaire", kind = "company",
    owns = { "utility_concession:*" },
    offices = { { id = "utility_ceo", name = "Chief executive", playable = true, permissions = { "utilities.build", "utilities.remove" } } } },
},
```

| Key | Meaning |
| --- | --- |
| `id`, `name`, `icon` | Names (not translated: a company's name is a proper name). `name` defaults to the id |
| `kind` | `company` (default), `public_company` or `cooperative` |
| `capital` | What its owners start its books with, whole money units (issue #1411; default 2 000 000) |
| `debt_limit` | How deep a private company's overdraft may go, whole money units (issue #1411; default its `capital`): owing more at a month's end, it is insolvent at once |
| `owns` | Owner keys (below); `kind:*` for every id of a kind. No key may belong to two organisations |
| `offices` | At least one. The office keys above, without `level`, `body`, `elected_by`, `holder_of`, `chosen_from`, `head`, `territorial` and the votes. An office without `appointed_by` is chosen by the company's owners (`election`); `appointed_by`, `reports_to` and `dismissed_by` name offices of the same organisation or of the government (a municipal company's head appointed by the mayor), never another organisation's. Office ids are unique across the whole file |

**Owner keys** (`Owners`) say who a thing belongs to:

| Key | What it covers |
| --- | --- |
| `transit_operator:<id>` | The lines, the fleet and the own terminals and railway tunnels (issue #1414, `InfrastructureOwner`) of a transit operator (`TransitOperator.Id`: `municipal`, `concession`, `national`, or a ruleset's own) |
| `utility_concession:<layer>` | What is built on a utility layer (`water_distribution`, `power_low_voltage`: the layer's name in snake_case) while a concessionaire runs it (`UtilityOperator.Concession`) |
| `telecom_operator:<id>` | The phone masts and fibre cables a private telecom operator built (issue #1412; `TelecomOwned` marks each of them). The shipped files use the id `private` |
| `power_link:<id>` | The converter stations and direct-current cables a private company built or was given (issue #1756; `PowerLinkOwned` marks each of them). No shipped file has one |

- **Where it acts.** A command that touches something owned implements
  `IOwnedCommand` (`OwnersIn`: owner keys). `ApplyCommandsSystem` checks each
  permission it needs with `GovernanceState.AllowsOn` (and, with neighbours'
  governments, `MunicipalChecks.Check` with the owners): an organisation's
  office allows it only when the organisation owns every owner named. Its
  grants do not count city-wide or in a district, only at
  `GovernedPlace.Anywhere`, so the toolbar keeps the company's tools.
  Refused on anything else: "Only on what your company owns"
  (`MunicipalRefusal.OutsideOrganisation`).
  Owned so far: the line commands (`SetBusLineBusesCommand`,
  `SetBusLineServiceCommand`, `SetBusLineTimetableCommand`,
  `SetBusLineMixCommand`, `SetBusLineStopsCommand`, `SplitBusLineCommand`, `SetBusLineOutsideCommand`,
  `SetLineHeadwayHoldingCommand`, `SetLineTopSpeedCommand`,
  `SetShuttleFaresCommand`,
  `RemoveBusLineCommand`: the line's operator; but a concession's stops,
  shape, way out of the map and closing name no owner and are the town's,
  part of what it contracted for, issue #1412), the fleet
  (`BuyTransitVehiclesCommand`: the operator it stocks;
  `SellTransitVehiclesCommand`: the vehicles' operators;
  `SetFleetRenewalCommand`: the operator whose fleet the rule renews, the municipal company's by default) and
  utility works (`PlaceUtilityFacilityCommand`, `BuildUtilityLineCommand`,
  `RemoveUtilityCommand`: the layer's concessionaire while one runs it; a
  project concession's facility names no owner, as the town buys it back
  first). A utility company's own decisions (`SetConcessionUpkeepCommand`,
  `SetConcessionStanceCommand`, `SetProjectBidCommand`, issue #1412) name
  whoever may hold the layer's concession, and are refused while nobody
  plays it. A telecom operator's masts, cables and prices
  (`PlaceTelecomFacilityCommand`, `BuildTelecomLineCommand`,
  `SetTelecomPricesCommand`) name that operator, and `RemoveUtilityCommand`
  names the operator whose mast or cable it is.
  A company's own terminal and railway tunnel (issue #1414) name its operator
  in `RemoveTransportFacilityCommand`, `SetTrackRestrictionCommand` and every
  command for works in a tunnel (`company.tunnels`: the town and the state are
  refused there even while nobody plays the company); handing
  one over or back (`SetInfrastructureOwnerCommand`) is the town's or the
  state's, and is refused while someone plays the company that has it.
  A company's direct-current links (`PlacePowerLinkStationCommand`,
  `BuildPowerLinkCableCommand`, issue #1756) name that company likewise. The
  link's cable in a tunnel is works in the tunnel: in a company's own, its
  office with `company.tunnels` orders it.
  Handing a line to another operator (`SetBusLineServiceCommand.Operator`) is
  the town's tender and names no owner. So is a concession's contract
  (`SetLineContractCommand`, issue #1412), within which its company runs the
  line ([TRANSIT.md](TRANSIT.md#money)). Fares are the town's, but for
  a car shuttle's, which its operator sets (issue #1414).
- **While someone plays it.** While a person holds (or runs as appointer) a
  company's office, what the company owns is its own: the town's offices
  are refused there with the permissions the company's played offices give
  (`MunicipalRefusal.OwnedByOrganisation`: "This is Transit concessionaire's
  own, and its team runs it"). What those offices do not give stays the
  town's.
- **On the region's networks.** The region's switch picks the permission
  first ("Regional networks" in [Above the town](#above-the-town)); company
  scope applies on top of it. While a player holds the region, a line or
  layer the rules give the region needs `region.networks`, which no
  company's office gives: the region's holder runs it, even when a company
  operates the line. While nobody plays the region, the permission stays the
  town's and the company's offices run what the company owns as above.
- **AI cover.** While nobody plays a company (a vacancy, or a player who
  dropped out), it runs as before roles: the town's offices act on its lines
  and facilities as on their own. A vacant company office counts as played
  only when the one running it as appointer is of the company (the CEO
  running a vacant head of operations); a mayor running the vacant head of
  the municipal company is the town running it, and gains nothing through
  the company.
- **A company the town owns.** Its head may be appointed by a town office
  (`appointed_by = "mayor"`): the appointer appoints from the team panel
  (which lists each organisation's offices after the levels, under the
  company's name) and dismisses as usual (`dismissed_by` adds others;
  `reports_to` alone does not). While the head's seat is played,
  the company's lines and fleet are its own; the town keeps fares, new
  lines and handing lines to another operator. A new head of the town ends
  the term of the town's appointees but not of any company's offices: the
  company's head and team stay, and the new head may dismiss them as
  appointer. Within a company a new head still ends their own team's term.
- **Seats.** The lobby lists the companies' playable offices in a section
  of their own, after the town's offices and districts
  (`LobbyRoles.Companies`; "Chief executive, Transit concessionaire"); the
  console's `gov role <office>` seats one too. Holders are saved and sent as
  any office's (`OfficeDefinition.Organisation` names the company); nothing
  else is new state.
- **Reading.** `GovernanceDefinition.Organisations`, `Organisation(id)`,
  `OwnerOf(ownerKey)`, `OfficesOf(organisationId)`; `GovernanceState.PermissionsOn`,
  `PlayedPermissionsOf`, `IsPlayed`, `OrganisationsOf`.

Shipped: each of the hierarchies has the town's transport company
(`public_company`, owns `transit_operator:municipal`; a head appointed by the
mayor, answering in the generic file to the public transport manager: the
generic "Municipal transport company", Portugal's empresa municipal with its
presidente do conselho de administração, France's régie with its directeur;
and a head of operations they appoint), a transit concessionaire (owns
`transit_operator:concession`; a CEO and a head of operations), a
utility concessionaire (owns `utility_concession:*`; a CEO) and a private
telecom operator (issue #1412; owns `telecom_operator:private`; a CEO, who
also sets its prices, and a head of network; `capital` 5 000 000). The
national operator is not an organisation: the state runs it.

Companies keep their own accounts (issue #1411): cash from `capital`
(an organisation key, whole money units; 2 000 000 by default), monthly
books, insolvency for any private company three months overdrawn or past
its `debt_limit`, and their
own advisors; see [ECONOMY.md](ECONOMY.md#company-accounts).

Not built yet: goals for a company's head beyond its advisors (#1412);
project concessions of one facility (`ConcedeFacilityCommand`) as owners;
depots and ordinary stations as an operator's.

## The team panel

Players see and change the team in the **team panel**: the Team button
(pictogram: a network) in the toolbar's Politics group, or a click on the
role beside the city's name on the top bar. It shares the politics panel's
place, so one is open at a time. Pictograms first, words in tooltips:

- At the top, what the local player may do: one pictogram per area
  (roads, finance, politics...), every permission in the tooltip.
- Then each level of the hierarchy, from the state down, one card per
  office: the office's own pictogram (`icon`) and name, how it is filled and
  removed in the tooltip, and the areas it may act on. The player's own
  offices are marked.
- Under each office its holders (a person, or a robot for a party colleague
  the game plays), or a dashed circle when it is vacant, with whoever runs it
  meanwhile (or a robot when the game does).
- Actions, shown only where the rules allow them to the local player:
  appoint (a person with a plus: pick a party colleague, yourself or another
  player who may hold it), dismiss (a person with a cross), resign (leave,
  only your own appointed office) and delegation (a key, then one toggle per
  permission the appointer may hand: lit when given). An office marked
  `appointment_vote` or `dismissal_vote` says "goes to a vote" in the
  button's tooltip.

Every action is a governance command (`AppointCommand`, `DismissCommand`,
`ResignCommand`, `DelegateCommand`), so the rules are checked again when it
applies, a refusal is posted to the timeline, and a change that needs a vote
becomes a proposal. The panel lists the players it knows (the local player
and anyone holding an office) until a co-op lobby gives it the roster
(`GovernanceTeam.Offices(state, viewer, players)`).

The panel also carries a member's own politics (next section): a megaphone
on your own seat in the team (speak out), and beside what you may do, a
ballot (run against the head) and a flag (change party: one button per
other party). The head sees none of them. A party colleague's tooltip
gives their loyalty.

## The team's politics

Team members disagree, in public, and the fired stay in the game
(issue #328; design: [design/POLITICS.md](design/POLITICS.md), "Disagreement is
politics"). The team is the appointed offices of the player's level. What
anyone says in public is a `TeamStatement`, published as politics news of
kind `team`, so it moves opinion like any story: against the governing
party, and for the party a defector joined (a quiet copy for that party,
not shown in the feed or the timeline: `NewsItem.Importance` -1).

- **Party colleagues the game plays** have a loyalty to the head, 0 to
  10 000 (start 7 000). Once a month it moves a quarter of the way towards
  1 000 + ¾ of the head's approval; firing a colleague shakes the rest
  (-1 500 each), taking responsibilities back from one costs them 2 000,
  handing them more gives 500. Below 4 000 they criticise the head in
  public (at most every 90 days); below 1 500 they resign in protest.
  All of this only while a person is the head.
- **Former members.** Someone fired, or a colleague who quit in protest,
  is kept (`GovernanceState.FormerMembers`, at most 20). A month later a
  colleague the game plays decides: fired, they run against the head at the
  next election (to win the job back or replace them); quit, they join the
  rival party nearest the governing party's line. During the campaign they
  campaign every month. After the election their story is over.
- **People decide for themselves** (any person but the head): speak out
  (`SpeakOutCommand`, a team member, at most every 30 days), change party
  (`ChangePartyCommand`; the party players start in brings them home) and
  run against the head (`RunAgainstMayorCommand`, for the party they
  changed to, if any). A defector or a candidate leaves the team. These
  commands need no office's permission (they are in
  `CommandPermissions.Ungoverned`): `GovernanceState` checks the issuer.
  Console: `gov speak`, `gov party <id>`, `gov run`, `gov team`.

What a candidacy does at the polls is through opinion only: votes still go
to parties, and seating a person who wins against the head waits for the
co-op lobby (how it assigns elected offices is open).

## The game in its offices

An office the game runs acts (issue #328): one of the player's level that
no person holds or runs (a vacancy in co-op, `VacancyPolicy.Ai`; an office
the head gave a party colleague the game plays; the AI's own team after the
player lost an election). It has the office's own powers
(`GovernanceState.Allows(GovernanceActors.Ai, ...)`), and once a month
(`GovernanceState.StepTeam` returns true) `GovernanceSystem` asks
`OfficeAi.Plan` what to do and queues it as commands of
`GovernanceActors.Ai`, checked and gated by politics like a player's. The
head office is the AI mayor's (politics' agenda), not this.

Duties so far, for the first such office holding `finance.loans` (its own,
or delegated to a colleague the game plays): when the city is overdrawn,
borrow the overdraft and a month's spending (rounded up to 10 000, within
the debt limit, half the longest term; not under the state's oversight nor
while a loan waits for a vote); with three months' spending and the whole
loan to spare, repay the smallest loan (never the restructuring loan).
Other offices (services, transport, planning) do nothing yet.

**Saves.** The `governance` section keeps the team's politics from version
3 (loyalties, former members, changed parties, candidacies); older saves
start with a loyal team and nobody fired.

## AI cover

When a player drops out of a live game (issue #376,
[MULTIPLAYER.md](MULTIPLAYER.md#ai-cover)), the game runs their offices
until they return, as if those offices were vacant under
`VacancyPolicy.Ai`, while the player keeps them (`GovernanceState.Drop`,
`Return`, `IsDropped`, `HeadCovered`, `CoveredOffices`;
`Core/Politics/Governance/GovernanceCover.cs`):

- **Who acts.** A dropped player has no permissions and acts as no office.
  `GovernanceActors.Ai` gets their seats' powers (own grants and what was
  delegated to them, a territorial seat's only in its district), so
  `RunByAi` is true there and `OfficeAi` does the monthly duties. Vacant
  offices they ran as appointer go to the game too. The AI does not appoint,
  dismiss or delegate in their name (`ActsAs` stays false for it).
- **A dropped head.** `AiMayorSystem` governs: it builds by the governing
  party's own line and open build promises (`AiCover.Agenda`), and decides
  proposals awaiting the mayor's decision on the day before their deadline
  (`AiCover.Approves`), rather than let them lapse as refused. Politics' own
  AI mayor (`PoliticsWorld`'s monthly agenda, and in January tax changes
  towards the party's economic line, tabled as the mayor's proposals) runs
  too while `HeadCovered`, as it does when the player is in opposition.
- **What was in flight.** Their proposals stay open and go through politics
  as usual (votes, consultations, the state). Commands they had queued that
  apply after the drop are refused by `ApplyCommandsSystem` and never
  applied.
- **Return.** They act again in every office they still hold; one lost
  meanwhile by the rules (an election, the head's term ending, a dismissal)
  stays lost. What the game did while covering stays.
- **News.** Each covered office records a `CoveredByAi` event ("Player 2
  dropped out: the game runs Treasurer until they return"), each office
  taken back a `Returned` one; `GovernanceSystem` posts them to the timeline.
- **Saves.** The `governance` section keeps who has dropped out from
  version 4; older saves read with nobody dropped. In single player nobody
  ever drops, so nothing changes.

**Where drops come from.** Only the rules issue the two commands, and
nobody sends them over the network: each machine enqueues them with
`CommandQueue.EnqueueFromRules` when the lockstep session's turn for a tick
carries its own `PlayerDropped(P)` or `PlayerReturned(P)` entry, so every
machine applies them at the same tick. A copy with a player as issuer
(every command decoded from a peer carries its sender) is refused.

Not covered yet: a dropped player with no government running (no ruleset)
has nothing to cover and their commands are not refused.

## One region over the towns

One region government sits above every town of the game (issue #1409,
`RegionGovernment`, `GovernanceSession.Region`): the main municipality and
every neighbour with a government of its own are its members
(`GovernanceSession.RegionMembers`), and they share it. A neighbour of
another country is not one ([Institutions per town](#institutions-per-town)).

- **Its offices.** The region's head is the playable head office of a level
  above the player's level (not the state) that grants a `region.*`
  permission (`RegionGovernment.HeadOf`); the region's offices are every
  office of that level. They are held in the region's own `GovernanceState`
  (`Region.State`, run by the game while nobody holds them), not in the
  towns' copies. A hierarchy with no such office has no region government,
  and everything is as before.
- **Seated above the town.** The lobby's "Above the town" seat, and the
  console's `role` for a region office, seat the player in the region
  (`GovernanceSession.TakeRegionOffice`): they leave any town office they
  held, `MunicipalityOf` is `GovernanceSession.AboveTown` (255, not a value
  of the territory layer), `GovernmentOf` is the region's government, and
  the team panel and the toolbar's greying follow it. Being seated in a
  town again (`SeatIn`, or `role` for a town office) leaves the region's
  offices.
- **What they may do.** In every member town, on its land or city-wide,
  only the region's own permissions: `region.*` and the woodland oversight
  the region keeps (`state.oversight`), as the region's government gives
  them (`RegionGovernment.Allows`), and `game.*` as the game's host.
  Anything else is refused: "The region acts in its towns only with its own
  powers: co-funding, regional networks and its say on proposals."
  (`MunicipalRefusal.NotTheRegions`). The towns' players never have the
  region's permissions. While someone is seated above the town, commands
  are checked as with neighbour governments
  (`GovernanceSession.ChecksPerMunicipality`, `MunicipalChecks.Check`).
- **Its say in each town.** `GiveRegionOpinionCommand` and
  `DecideAsRegionCommand` name the member town whose proposal it is
  (`Town`, 0 for the main municipality) and act on that town's politics;
  the politics panel gives them for the main municipality.
- **Its budget** (`Region.Budget`, a `MunicipalBudget` under the region's
  fiscal rules). No taxes or fees: its income is the state's transfer of
  €50 a year for each resident of its member towns (the co-funding
  envelope, `Agreements.RegionalCentsPerResident`), and it starts with a
  year of it. It pays the co-funding the main municipality's agreements
  with the region receive (`agreement:regional`, paid out as
  `cofunding:town_1`), its standing grants, and what its president builds
  of the regional networks (their commands apply with its budget,
  `EnterMunicipality(AboveTown)`). The economy's debt rules and banks
  apply; the top bar shows its balance to the region's players.
- **Its agreement with each town** (`RegionTown`). The president grants a
  member town a sum a month for a number of months
  (`SetRegionGrantCommand`, `region.funding`; up to ten million a month,
  ten years), paid at each month's end from the region's budget while its
  funds last, and received by the town on `transfer:region`. The team panel
  lists the towns with the region's standing there and its grant; the
  president raises or lowers a grant there, a year at a time.
- **Its standing and elections.** Each member town's voters judge the
  region (`RegionTown.StandingBp`, 0 to 100 %, even at 50 %): a request
  granted +4 %, refused −4 %, left to the formula −2.5 %, an offer made
  +1.5 %, each month of a grant paid +0.6 %, each month the region is
  overdrawn −1 % everywhere, and every month a twenty-fourth of the way
  back to even. On the ruleset's regional election day (`elections.region`,
  [RULESETS.md](RULESETS.md#regional-elections)) the standings are summed
  over the members, by their residents or one voice a town (`counted_by`);
  at 50 % or better the person the region's elections are about (the head
  the lobby seated, `RegionGovernment.ElectionPlayer`) keeps or wins back
  the head office, else the game takes it
  (`GovernanceState.SyncElection(player, wins, head, opposition)`). They
  stay seated above the town, with no powers until they win again. The
  result goes to the timeline. Without `elections.region` the seat lasts
  the game.
- **Saves.** The `governance` section's layout 7 follows the neighbours'
  block with the region (a flag, its layout, its government, the person its
  elections are about, the next election day, the last election, each
  town's standing and grant, its budget length-prefixed) and the players
  seated above the town; bounded on reading (a bad layout, actor, share,
  standing, grant or seat is refused). A layout 6 save makes the region on
  load and moves the people who held its offices in the main
  municipality's copy into it (one who held nothing else there is seated
  above the town).
- **Simplifications.** Only the main municipality deals with the region
  through the agreements book (co-funding requests and offers); the
  neighbours' agreements with it are the standing grants. The upkeep of the
  regional networks is still the main municipality's, as for everything
  built.

## One government per municipality

In multiplayer a player may run a neighbouring municipality next to
another player's (issue #442; the lobby seats them:
[MULTIPLAYER.md](MULTIPLAYER.md#lobby), "Neighbours governed by players").
Each neighbour with players seated in it has a `GovernanceState` of its own
under the game's hierarchy: its offices, holders, delegations, team
politics, AI cover and permissions, apart from the governed municipality's
(`GovernanceSession.Current`, number 1 on the territory layer).

- **Who belongs where.** `GovernanceSession.MunicipalityOf(player)` is the
  neighbour the lobby seated them in, else the governed municipality (the
  AI, the rules and anyone watching too). `GovernmentOf(player)` is that
  municipality's government, `For(number)` a municipality's, `Local` the
  local player's. `Allows`, `AllowsAt` and `LocalMay` ask the actor's own
  government; with no neighbour governments (single player, one-municipality
  multiplayer) every one of them is `Current`, so nothing changes there.
- **Commands carry the municipality they act on.** A placed command
  (`IPlacedCommand`) and the commands that build on the land (roads, their
  cross-sections and roundabouts, the road grid, zoning, buildings and their
  demolition, district painting: `Commands/LandPlaces.cs`) act on the
  municipalities their places lie in (the territory layer,
  `CommandPermissions.MunicipalPlacesOf`); any other acts on its issuer's
  municipality, and a command done for a neighbour by the game
  (`InMunicipalityCommand`: what its politics enacted, the game's duties in
  its offices) on that neighbour. Once a neighbour has a government,
  `ApplyCommandsSystem` checks each permission against the government of the
  municipality acted on (`MunicipalChecks.Check`), at the district of each
  place: a neighbour's player acts only on their own land, and the governed
  municipality's players act on a player-run neighbour's land only through
  its government (so not at all unless they hold an office there). Land of a
  neighbour nobody governs as a player is checked as the governed
  municipality's, as before. Refused: "That is another municipality's land,
  and its own government's to decide." The land commands stay city-wide for
  a territorial office's district check, so single player is unchanged. The
  game's own permissions (`game.*`) follow the host wherever they play
  (`GovernanceSession.FollowHost`: every government has the same host).
- **City-wide commands in a neighbour.** Those that act only on the
  municipality's own budget and politics (`NeighbourCommands.CityWide`: a
  tax rate, a fee, a loan and its repayment, a party vote, deciding and
  withdrawing proposals, promises, campaign spending, a motion of no
  confidence, a new district) are a neighbour's player's to give in their
  own municipality. Everything else city-wide (a service level, a policy,
  the utilities' operator, the budget shares, renaming or deleting a
  district) acts on the governed municipality's town and is refused there:
  "This acts on the main municipality's whole town; in yours, act on your own
  land, your budget and your assembly."
- **Its own budget, politics and census** (`GovernanceSession.Worlds.cs`).
  Every neighbour government has a `MunicipalBudget` of its own (the
  economy's fiscal rules, its own starting cash, rates, fees and loans), a
  `PoliticsWorld` of its own (the governed municipality's political rules;
  its electorate is the households whose home lies on its land,
  `TerritoryVoters`; its city readings its budget and census,
  `NeighbourCity`) and a census (`MunicipalCensus`). They are made at a tick
  boundary (`EnsureNeighbourWorlds`, from the government system, on every
  machine), never when something only looks. While one of its players'
  commands applies, `GovernanceSession.EnterMunicipality` makes them the
  economy's budget (`EconomyWorld.Budget`, through `BudgetScope`; the
  governed municipality's is `HomeBudget`) and the running politics
  (`PoliticsSession.Current`, through `PoliticsSession.Scoped`; the governed
  municipality's is `PoliticsSession.Home`): what they build is paid from
  their budget, their tax and fee changes and loans go to their assembly
  under the ruleset's approvals, and what their politics enacts is carried
  out for them (`InMunicipalityCommand`, from the rules).
- **Its month.** On the first tick of a month the government system counts
  the households on each neighbour's land (`MunicipalCensusCount`: residents,
  adults, workers, job seekers, income, and what they owe under the
  neighbour's own rates), then closes its budget's month
  (`CloseNeighbourMonths`: those taxes and fees as `tax:residents`, the
  state's transfers by its residents, its upkeep and loans).
- **Its politics and elections.** Its politics steps a day at a time with
  the game (`StepNeighbourPolitics`): its assembly, proposals, votes,
  referendums and elections. Its elections are about its head as the lobby
  seated it (`ElectionPlayerOf`): winning keeps them the head office, losing
  gives it to the AI and seats them in the opposition, as in the governed
  municipality.
- **The team.** Appointments, dismissals, delegations, resignations, a
  member's own politics, `TakeOfficeCommand` and the AI cover's
  `PlayerDroppedCommand`/`PlayerReturnedCommand` act on the issuer's (or
  the player's) own government; an office that needs a vote goes to the
  neighbour's own assembly. Once a month the team's politics steps with its
  own politics' climate, and the game does its duties in the offices the
  neighbour leaves to it (`OfficeAi`, with its own treasury: borrowing when
  overdrawn, repaying when flush), as commands done for it.
- **Districts and territorial offices.** Districts are painted on a
  neighbour's governed land like the main municipality's (the district
  layer already takes governed neighbours' land); painting is a land
  command, so on a neighbour's land it is checked against its government at
  the district painted, and a neighbour's territorial offices (filled with
  the district, as anywhere) act only in their district there.
- **What the player sees.** The toolbar's greying, the team panel, the role
  on the top bar, the panels' co-op notes, the budget panel, the politics
  panel and the advisors (their budget and politics readings, through
  `EnterMunicipality`) follow `GovernanceSession.Local`. The top bar shows the
  neighbour's name, its residents from its census (`LocalMunicipality`; the
  neighbours' record until the first month is counted) and its own balance.
- **Saves.** The `governance` section (`GovernanceSession.SaveVersion` 6; 7 adds the region, [One region over the towns](#one-region-over-the-towns); 8 the ruleset each neighbour names, before their governments, [Institutions per town](#institutions-per-town))
  follows the governed municipality's government with the neighbours'
  (number, then the same state, then, from layout 6, the person its
  elections are about, its budget, with its fiscal standing and the rates its
  month is charged at since the neighbours' layout 3, its politics with their
  layout, and its census) and who sits in them (player, neighbour), all bounded on reading
  (at most 253 governments and 1 024 seats, 64 MB a block; a bad number, a
  seat in a neighbour with no government, an unknown layout, a negative
  count are refused). A loaded budget and politics wait as saved until the
  next tick makes them (so a save from a machine that has not made them yet
  is the same). Layout 5 saves have no neighbour budgets or politics: they
  are made fresh at the next tick. Older saves have no neighbour governments.

**Its people.** When a neighbour comes to be governed, its record's
residents move into the homes standing on its land as households
(`TerritorySettlement`, issue #576; see [PEOPLE.md](PEOPLE.md), "Governed
neighbours"). They vote in the neighbour's own elections, not the main
municipality's (`IMunicipalVoters`: the people model's directory gives each
municipality its own households). Their taxes go to their own budget: the
economy is one, so they pay the main municipality's taxes and fees with the
rest, and once a month, when the neighbour's census is counted, each is
refunded those and charged its own municipality's instead, and the main
municipality hands what it took from them to the neighbour
(`transfer:neighbours_residents`); the neighbour receives what they owe
under its own rates (`tax:residents`). No money is made or lost: the
census goes by the rates, the fees and the districts' property tax changes
of the month just closed (`LocalTaxBill`, `closedMonth`), so a rate set in
the middle of a month changes nothing before both sides charge it. The
government system therefore runs after the economy, which closes the month.

**Its landlords** (issue #1781, `NeighbourLandlords`). The owners of homes let
or empty on its land paid the main municipality's property tax the same way:
they get it back, are charged the neighbour's own rate instead, and what the
main municipality took is handed over (`transfer:neighbours_homes`,
`tax:let_homes`).

**Its firms** (issue #576). When a neighbour comes to be governed, its
record's jobs become firms on the free sites of its land, through the
economy's own founding (`NeighbourFirms.Found`: each industry of the
catalogue in turn, each firm sized to the jobs left, within its industry's
workers and its site's floor). The business taxes the firms on a
player-run neighbour's land paid the main municipality last month, at the
main municipality's share, are handed to the neighbour each month
(`transfer:neighbours_firms`, `tax:firms`): zero-sum.

### Institutions per town

A game has one ruleset for its economy and its simulation. What may differ
from town to town is its institutions (issue #1414): offices, elections and
approvals, taxes, and the region above it. A neighbour town may name the
ruleset its institutions come from (`GovernanceSession.NeighbourRulesets`, a
full id such as `core.rules-uk/district`), so a French town and an English
one can be played on one map. A neighbour that names none works as described
above.

- **Naming it.** `GovernanceSession.NextNeighbourRulesets` (neighbour number
  to ruleset id) is taken up when the next new game's government starts,
  before the lobby seats anyone; `SetNeighbourRuleset` does the same for one
  neighbour until it has a government. A scenario's `neighbours` sets it
  ([RULESETS.md](RULESETS.md) "A scenario's own rules, towns and events"), over
  its starting city too (`NextRulesetsOverLoad`); no menu does.
- **What it changes.** The neighbour's government is made under that
  ruleset's hierarchy, its politics under its elected bodies, elections and
  approvals, and its budget under its taxes, fees, state transfers, starting
  cash and debt limit (its fiscal profile). `Scripting/NeighbourRules.cs`
  reads the ruleset from the game's packages when it is first asked for and
  keeps it until the game ends. Its calendar hooks never run, and its roads,
  rail, prices, currency, services and approvals of the state's own works
  are not used: those stay the game's ruleset's.
- **Its homes and firms pay its taxes.** At the month's close each home and
  firm on its land is charged its own property and business taxes, at its
  own rates, and its share goes straight to its budget
  (`EconomyWorld.CloseMonth`, `BudgetScope.TaxedBy`,
  `GovernanceSession.LandBudget`); the rest goes to its state, as anywhere.
  The main municipality's incentives and district tax policies do not apply
  to them. Fees and local income tax move with the census, as for any
  neighbour. Taxes on sales, hotel rooms and property sales stay the main
  ruleset's.
- **The region ends at the border.** The region is the main municipality's
  country's. A neighbour is a member when it has no institutions of its own,
  the same ruleset, or a ruleset of the same `country`
  (`GovernanceSession.SharesRegion`). In any other town the regional
  president has no power: not on its land, played or not
  (`MunicipalRefusal.OutsideRegion`), no grant, no say on its proposals, and
  its residents neither vote for the region nor bring it money. Where such a
  town's own rules ask a region or county for its opinion, the game gives it
  at the deadline.
- **A missing package.** When the ruleset is not installed or cannot be read,
  a notification says so once and the town follows the main municipality's
  rules, region included. The name is kept and saved, so its institutions
  are back when the package is. Offices are matched by id: those the other
  hierarchy does not have are left, the person its elections are about gets
  the head office or the opposition seat again, and a body it did not have is
  seated by the parties' last votes.
- **Limits.** There is one region in a game, so nobody plays a foreign town's
  county or region. God mode's state acts for every town, whatever its
  country. The lobby still lists a neighbour's roles from the main
  municipality's hierarchy: its head can be seated, other roles only when the
  two hierarchies share the office's id.

**Simplifications, by design for now.** A neighbour's firms pay the main
municipality's business tax rates (its own rates are its residents'), unless
it has institutions of its own (above). The advisors' readings of
the map (traffic, services, pollution) are the whole simulation's; only
their budget and politics readings follow the neighbour. A district lying
across two municipalities' land is checked where each stroke falls.

## Where it lives

| Where | What |
| --- | --- |
| `Core/Politics/Governance` | The model, plain C#: `GovernanceDefinition`, `GovernanceReader` (with `DataTable`), `GovernanceState` (who holds what, appoint, dismiss, delegate, elections, saves), `Permissions`, `ToolPermissions`, `GovernanceSession`, `GovernanceText`. Linked into the pure .NET build |
| `Scripting/LuaData.cs`, `GovernanceCatalog.cs` | Lua tables to data; the hierarchies the packages declare |
| `Scripting/GovernanceSystem.cs` | Starts the government with the ruleset's hierarchy, follows elections and god mode, posts changes to the timeline |
| `Scripting/GovernanceSaveSection.cs` | Saved games (section `governance`) |
| `Commands/CommandQueue.cs`, `ApplyCommandsSystem.cs` | Every command carries its issuer; a command the issuer may not do is refused and posted to the timeline |
| `Core/Politics/Governance/GovernanceSession.Municipalities.cs`, `GovernanceSession.Worlds.cs`, `NeighbourWorlds.cs`, `MunicipalChecks.cs`, `LocalMunicipality.cs`; `Core/Economy/BudgetScope.cs`; `Commands/MunicipalCommands.cs`, `LandPlaces.cs`; `Simulation/People/MunicipalCensusCount.cs` | One government per governed municipality (issue #442): the neighbours' own governments, budgets, politics and census, who belongs where, the check against the government of the municipality acted on, commands done for a neighbour, the top bar's figures |
| `Core/Politics/Governance/GovernanceSession.Institutions.cs`; `Scripting/NeighbourRules.cs` | Institutions per town (issue #1414): the ruleset a neighbour names, its offices, politics and taxes, and whether it shares the region |
| `Core/Politics/Governance/RegionGovernment.cs`, `GovernanceSession.Region.cs`; `Commands/RegionalPresidentCommands.cs`; `UI/Politics/TeamHud.Region.cs` | One region over the towns (issue #1409): its government, budget, grants, standing and elections; players seated above the town; the team panel's region |
| `Core/Politics/Governance/Organisations.cs`, `GovernanceOrganisations.cs`; `Commands/CommandOwners.cs` | Organisations and owner keys, the owner check (`AllowsOn`), and what owned commands name ("Organisations") |
| `Core/Politics/Governance/GovernanceCover.cs`, `Commands/MultiplayerCommands.cs` | AI cover for players who drop out of a live game ("AI cover"): `PlayerDroppedCommand`, `PlayerReturnedCommand` |
| `Commands/GovernanceCommands.cs` | `AppointCommand`, `DismissCommand`, `ResignCommand`, `DelegateCommand`, `TakeOfficeCommand`; a member's own politics: `SpeakOutCommand`, `ChangePartyCommand`, `RunAgainstMayorCommand` |
| `Core/Politics/Governance/GovernanceTeamPolitics.cs`, `OfficeAi.cs` | The team's politics (loyalty, speaking out, former members) and the game's duties in the offices it runs (below) |
| `UI/Hud/Hud.Submenus.cs` | Tools outside the local player's offices are greyed |
| `Core/Politics/Governance/GovernanceTeam.cs` | The team panel's model: every office level by level, its holders, who runs it while vacant, and what the viewer may do (appoint whom, dismiss, resign, delegate), from `GovernanceState.CanAppoint`, `CanDismiss`, `CanDelegate`, `IsPlayableBy` |
| `UI/Politics/TeamHud.cs` | The team panel (below) |
| `UI/Console/GovernanceConsole.cs` | The `gov` console command, kept for developers |
| `Tests/EditMode/GovernanceModelTests.cs`, `GovernanceTeamPoliticsTests.cs`, `GovernanceScriptTests.cs` | Run in Unity and with `dotnet test DotNet/OpenSquare.Pure.sln` (the script tests load the shipped files with the real interpreter; `git lfs pull` first so `Lua.dll` is there) |

For other systems:

| You want | Call |
| --- | --- |
| Whether the local player may do something | `GovernanceSession.LocalMay(Permissions.TransportLines)` |
| Whether a player may | `GovernanceSession.Allows(player, permission)` |
| Who holds an office | `GovernanceSession.Current.HoldersOf("treasurer")` |
| A command that is the rules' doing | `CommandQueue.EnqueueFromRules(command)` |
| The next game in co-op | `LobbyStart.Arm(LobbyStart.Plan(lobby, localPlayer))`: sets `GovernanceSession.LocalPlayer` and `NextVacancies` (`VacancyPolicy.Ai` when the municipality is shared) and seats the lobby's head and roles when the government starts ([MULTIPLAYER.md](MULTIPLAYER.md#lobby)) |
| The government a player is checked against | `GovernanceSession.GovernmentOf(player)` (a neighbour's own, issue #442; `Current` in single player); the local player's: `GovernanceSession.Local` |
| A player dropped out of or returned to a live game | `CommandQueue.EnqueueFromRules(new PlayerDroppedCommand(player))`, `PlayerReturnedCommand`, from the session's turn entries on every machine ("AI cover") |

The municipality's own territory exists (the governed municipality and its
neighbours, [MAPS.md](MAPS.md#municipality-boundary-and-territory)): outside
the scenario editor, zoning, the land-use plan and districts change only
inside it.

Not built yet: parish elections (assigning
elected sub-municipal offices to players; the model takes the district,
[Territory](#territory)), more placed commands (zoning, buildings, roads and
terrain are still checked city-wide, so a territorial office cannot be given
them usefully); the game's duties in offices it runs beyond the treasury
([The game in its offices](#the-game-in-its-offices)).
