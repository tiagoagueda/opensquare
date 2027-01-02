using System;
using System.Collections.Generic;
using OpenSquare.Core.Politics;

namespace OpenSquare.Commands
{
    /// <summary>A command that names the permission it needs itself (mods' commands do this).</summary>
    public interface IGovernedCommand
    {
        /// <summary>The permission the issuer needs (<see cref="Permissions"/>), or null for none.</summary>
        string Permission { get; }
    }

    /// <summary>
    /// A command whose permission depends on what it acts on (changing or
    /// removing a state road needs the state's permission, a municipal one the
    /// municipality's). Asked just before it applies.
    /// </summary>
    public interface IWorldGovernedCommand
    {
        string PermissionIn(Unity.Entities.EntityManager em);
    }

    /// <summary>
    /// A command that needs several permissions at once, all of them (the
    /// parallel tool lays roads, utility lines and props in one go).
    /// </summary>
    public interface IMultiGovernedCommand
    {
        IEnumerable<string> PermissionsIn(Unity.Entities.EntityManager em);
    }

    /// <summary>
    /// A command that acts at places on the map (a prop, a service building,
    /// a brush stroke). Its permissions are checked at each place, so a
    /// territorial office (a parish president, issue #327) may do it only
    /// inside the district it serves. A command that is not placed acts on the
    /// whole municipality (<see cref="GovernedPlace.CityWide"/>).
    /// </summary>
    public interface IPlacedCommand
    {
        /// <summary>The map positions (x, z) it acts at; empty when it acts nowhere in particular.</summary>
        IEnumerable<Unity.Mathematics.float2> PlacesIn(Unity.Entities.EntityManager em);
    }

    /// <summary>
    /// A command that touches a line, vehicle or facility someone owns (issue
    /// #1410): it names the owners (owner keys, <see cref="Owners"/>:
    /// <c>transit_operator:concession</c>), so a company's offices may do it
    /// on what the company owns and nowhere else, as a district manager may
    /// only in their district (<see cref="GovernanceState.AllowsOn(int, string, int, IReadOnlyList{string}, out OrganisationDefinition)"/>).
    /// </summary>
    public interface IOwnedCommand
    {
        /// <summary>Owner keys of what it touches in the world as it is now; empty when nothing owned.</summary>
        IReadOnlyList<string> OwnersIn(Unity.Entities.EntityManager em);
    }

    /// <summary>A command that needs to know who issued it (appointments, dismissals).</summary>
    public interface IIssuedCommand : Core.Politics.IIssuedPayload
    {
    }

    /// <summary>
    /// The permission each of the game's commands needs, checked against the
    /// issuer's offices before it applies (<see cref="ApplyCommandsSystem"/>).
    /// Commands not listed (scripts' bookkeeping, demos, cheats, the map
    /// editor) need none. The table is the single place to look up which
    /// office may do what; docs/GOVERNANCE.md lists it for players.
    /// </summary>
    public static class CommandPermissions
    {
        static readonly Dictionary<Type, string> s_ByType = new Dictionary<Type, string>
        {
            // Roads and the ground.
            { typeof(BuildRoadCommand), Permissions.RoadsBuild },
            { typeof(BuildRoadGridCommand), Permissions.RoadsBuild },
            { typeof(BuildFreePathCommand), Permissions.RoadsBuild }, // issue #701
            { typeof(SetCrossSectionCommand), Permissions.RoadsBuild },
            { typeof(RenameStreetCommand), Permissions.RoadsBuild }, // issue #566
            { typeof(JoinStreetsCommand), Permissions.RoadsBuild }, // issue #627
            { typeof(SplitStreetCommand), Permissions.RoadsBuild }, // issue #627
            { typeof(BuildRoundaboutCommand), Permissions.RoadsBuild },
            { typeof(BuildTunnelCrossoverCommand), Permissions.RoadsBuild }, // issue #1679
            { typeof(BuildTunnelPlatformsCommand), Permissions.RoadsBuild }, // issue #1679
            { typeof(AddStructureDeckCommand), Permissions.RoadsBuild },
            { typeof(BulldozeRoadCommand), Permissions.RoadsDemolish },
            { typeof(TerraformCommand), Permissions.TerrainShape },
            { typeof(TerraformSlopeCommand), Permissions.TerrainShape },
            { typeof(CleanUpContaminationCommand), Permissions.TerrainShape },
            { typeof(CommissionSurveyCommand), Permissions.TerrainShape },
            { typeof(RestorePitCommand), Permissions.TerrainShape }, // issue #135

            // Planning and buildings.
            { typeof(PaintZoneCommand), Permissions.PlanningZone },
            { typeof(ZoneAreaCommand), Permissions.PlanningZone }, // issue #687
            { typeof(SetSpeedZoneCommand), Permissions.RoadsTraffic }, // issue #734
            { typeof(SetTrackRestrictionCommand), Permissions.RoadsTraffic }, // issue #1002
            { typeof(SetLorryRoutesCommand), Permissions.RoadsTraffic }, // issue #736
            { typeof(PlaceLowTrafficSchemeCommand), Permissions.RoadsTraffic }, // issue #735
            { typeof(RemoveLowTrafficSchemeCommand), Permissions.RoadsTraffic },
            { typeof(ChangeLandUsePlanCommand), Permissions.PlanningLandUsePlan },
            { typeof(RestoreLandUsePlanCommand), Permissions.PlanningLandUsePlan },
            { typeof(RequestExtractionPermitCommand), Permissions.PlanningLandUsePlan }, // environmental permits, issue #136
            { typeof(RevokeExtractionPermitCommand), Permissions.PlanningLandUsePlan },
            { typeof(BuildOilPipelineCommand), Permissions.PlanningLandUsePlan }, // issue #255: the oil companies build, the city grants the route
            { typeof(RemoveOilPipelineCommand), Permissions.PlanningLandUsePlan },
            { typeof(SetHeritageListingCommand), Permissions.PlanningLandUsePlan }, // issue #277: listing is part of the urban plan
            { typeof(ProtectViewCommand), Permissions.PlanningLandUsePlan }, // issue #119: protected views are part of the plan
            { typeof(RemoveProtectedViewCommand), Permissions.PlanningLandUsePlan },
            { typeof(CreateDistrictCommand), Permissions.PlanningDistricts },
            { typeof(RenameDistrictCommand), Permissions.PlanningDistricts },
            { typeof(SetDistrictColourCommand), Permissions.PlanningDistricts },
            { typeof(DeleteDistrictCommand), Permissions.PlanningDistricts },
            { typeof(PaintDistrictCommand), Permissions.PlanningDistricts },
            { typeof(SetDistrictDeliveryWindowCommand), Permissions.PlanningDistricts }, // issue #182
            { typeof(AddViewpointCommand), Permissions.PlanningDistricts }, // issue #790: the city's places on the plan
            { typeof(RemoveViewpointCommand), Permissions.PlanningDistricts },
            { typeof(SetDistrictParkingCommand), Permissions.RoadsTraffic }, // issue #183: kerb charges, time limits, residents' permits
            { typeof(SetMovableBridgeRulesCommand), Permissions.RoadsTraffic }, // issue #39: when a movable bridge opens
            { typeof(OpenMovableBridgeCommand), Permissions.RoadsTraffic },
            { typeof(SetLaneControlCommand), Permissions.RoadsTraffic }, // issue #926: reversible lanes, roads taken in turns
            { typeof(PlaceBuildingCommand), Permissions.BuildingsPlace },
            { typeof(DemolishBuildingCommand), Permissions.BuildingsDemolish },
            { typeof(SetClearRuinsCommand), Permissions.BuildingsDemolish }, // issue #690: ruins pulled down on their own
            // Expropriation (issue #324): a public-utility declaration, part of planning; pulling it down besides needs no more.
            { typeof(ExpropriateBuildingCommand), Permissions.PlanningLandUsePlan },
            { typeof(PlaceUndergroundMallCommand), Permissions.BuildingsPlace },
            { typeof(RemoveUndergroundMallCommand), Permissions.BuildingsDemolish },
            // Social housing is a public service (issue #267): taking a building into the stock or giving it back.
            // Cable cars (issue #196): built and removed as transport facilities, coloured like lines.
            { typeof(AddCableCarLineCommand), Permissions.TransportFacilities },
            { typeof(RemoveCableCarLineCommand), Permissions.TransportRemove },
            { typeof(AddSkiRunCommand), Permissions.TransportFacilities },
            { typeof(RemoveSkiRunCommand), Permissions.TransportRemove },
            // Ferry lines (issue #215): opened, run and closed as transit lines (their piers come with them).
            { typeof(AddFerryLineCommand), Permissions.TransportLines },
            { typeof(RemoveFerryLineCommand), Permissions.TransportLines },
            { typeof(SetFerryColourCommand), Permissions.TransportLines },
            { typeof(SetFerryTimetableCommand), Permissions.TransportLines },
            { typeof(SetCableCarColourCommand), Permissions.TransportLines },
            { typeof(SetFunicularColourCommand), Permissions.TransportLines }, // issue #828
            { typeof(SetHeliLineColourCommand), Permissions.TransportLines }, // issue #828
            // Monorails (issue #199): built and removed as transport facilities; their trains and colour as lines.
            { typeof(AddMonorailLineCommand), Permissions.TransportFacilities },
            { typeof(RemoveMonorailLineCommand), Permissions.TransportRemove },
            { typeof(SetMonorailTrainsCommand), Permissions.TransportLines },
            { typeof(SetMonorailColourCommand), Permissions.TransportLines },
            { typeof(AddMonorailDepotCommand), Permissions.TransportFacilities },   // #1145
            { typeof(RemoveMonorailDepotCommand), Permissions.TransportRemove },
            // Balloon fields and airship masts (issue #222): transport facilities too.
            { typeof(AddAirTourSiteCommand), Permissions.TransportFacilities },
            { typeof(RemoveAirTourSiteCommand), Permissions.TransportRemove },
            { typeof(AddHeliLineCommand), Permissions.TransportLines },
            { typeof(RemoveHeliLineCommand), Permissions.TransportLines },
            { typeof(AddHeliCorridorCommand), Permissions.TransportLines }, // flight corridors the player draws (#425)
            { typeof(RemoveHeliCorridorCommand), Permissions.TransportLines },
            { typeof(RenameHeliCorridorCommand), Permissions.TransportLines }, // a corridor's name (#592)
            { typeof(AddSeaplaneLineCommand), Permissions.TransportLines }, // seaplane lines, the twin of the helicopter lines (#1424)
            { typeof(RemoveSeaplaneLineCommand), Permissions.TransportLines },
            { typeof(SetSeaplaneLineColourCommand), Permissions.TransportLines },
            // A robotaxi service's service area (issue #423): where the operator may pick up and drop off.
            { typeof(SetServiceAreaCommand), Permissions.TransportLines },
            { typeof(TakeIntoSocialHousingCommand), Permissions.ServicesBuild },
            { typeof(ReleaseSocialHousingCommand), Permissions.ServicesBuild },
            // Public service buildings name their own (services.build, services.level or
            // state.services, by who runs the service): ServiceCommands.cs.
            { typeof(PlaceAssetsCommand), Permissions.PropsPlace },
            { typeof(RemovePlacedAssetsCommand), Permissions.PropsPlace },
            { typeof(MovePlacedAssetCommand), Permissions.PropsPlace }, // issue #591
            { typeof(UndoMoveAssetCommand), Permissions.PropsPlace }, // #1688
            { typeof(ClearPlacedAssetsCommand), Permissions.PropsPlace },
            { typeof(ThinPlacedTreesCommand), Permissions.PropsPlace }, // the forest brush (#698)
            // A landmark put down or removed as one blueprint (#1623): the same office as its pieces, until the keeper of section 9.
            { typeof(PlaceBlueprintCommand), Permissions.PropsPlace },
            { typeof(RemoveBlueprintCommand), Permissions.PropsPlace },
            { typeof(UpgradeAssetDeckCommand), Permissions.RoadsBuild }, // #823: the state's road or railway needs the state's (PermissionIn)

            // Utilities.
            { typeof(PlaceUtilityFacilityCommand), Permissions.UtilitiesBuild },
            { typeof(BuildSolarPlantCommand), Permissions.UtilitiesBuild },
            { typeof(BuildUtilityLineCommand), Permissions.UtilitiesBuild },
            { typeof(LayRoadUtilityCommand), Permissions.UtilitiesBuild },
            { typeof(FillAreaMainsCommand), Permissions.UtilitiesBuild }, // #739
            { typeof(ConnectToNetworkCommand), Permissions.UtilitiesBuild }, // #697
            { typeof(RemoveUtilityCommand), Permissions.UtilitiesRemove },
            { typeof(SetUtilityOperatorCommand), Permissions.UtilitiesOperator },
            { typeof(PlaceTelecomFacilityCommand), Permissions.UtilitiesBuild }, // a private telecom operator's (#1412)
            { typeof(BuildTelecomLineCommand), Permissions.UtilitiesBuild },
            { typeof(PlacePowerLinkStationCommand), Permissions.UtilitiesBuild }, // a private company's direct-current link (#1756)
            { typeof(BuildPowerLinkCableCommand), Permissions.UtilitiesBuild },
            { typeof(SetPowerLinkOwnerCommand), Permissions.StateGrid },
            { typeof(SetTelecomPricesCommand), Permissions.UtilitiesOperator },
            // Concessions of one project, buying one back, renewing one (M13 decision 6); a project is built too (ConcedeFacilityCommand.PermissionsIn).
            { typeof(ConcedeFacilityCommand), Permissions.UtilitiesOperator },
            { typeof(BuyBackConcessionCommand), Permissions.UtilitiesOperator },
            { typeof(SetConcessionRenewalCommand), Permissions.UtilitiesOperator },
            { typeof(BuildUtilityGalleryCommand), Permissions.UtilitiesBuild },
            { typeof(RemoveUtilityGalleryCommand), Permissions.UtilitiesRemove },
            // Buying and selling power and water with neighbours (issue #245): the network's operator.
            { typeof(SignTradeContractCommand), Permissions.UtilitiesOperator },
            { typeof(EndTradeContractCommand), Permissions.UtilitiesOperator },
            // Storm readiness (issue #348): trimming trees back from the lines, line crews on standby; the grid's operator.
            { typeof(SetStormReadinessCommand), Permissions.UtilitiesOperator },
            // Evacuating the low coast before a storm surge (issue #345): civil protection, a municipal service.
            { typeof(EvacuateCoastCommand), Permissions.ServicesLevel },
            // Ordering and lifting an evacuation (issue #358): the mayor as head of the municipal civil protection.
            { typeof(OrderEvacuationCommand), Permissions.ServicesLevel },
            { typeof(LiftEvacuationCommand), Permissions.ServicesLevel },
            { typeof(EvacuateWarningCommand), Permissions.ServicesLevel }, // a warning's own zone (#615)
            { typeof(SetRepairPriorityCommand), Permissions.ServicesLevel }, // what is repaired first after a disaster (#767)

            // Transport.
            { typeof(PlaceTransportFacilityCommand), Permissions.TransportFacilities },
            { typeof(RemoveTransportFacilityCommand), Permissions.TransportRemove },
            { typeof(DrawPlatformCommand), Permissions.TransportFacilities }, // drawn platforms (#1388)
            { typeof(DrawStreetStopCommand), Permissions.TransportFacilities }, // drawn street stops (#1401)
            { typeof(SetStreetStopValidatorsCommand), Permissions.TransportFacilities }, // their ticket validators (#1557)
            { typeof(DrawIslandCommand), Permissions.TransportFacilities }, // island platforms, tracks moved apart (#1397)
            { typeof(ResizeIslandCommand), Permissions.TransportFacilities }, // island platforms resized, tracks moved again (#1397)
            { typeof(RemovePlatformCommand), Permissions.TransportRemove },
            { typeof(ResizePlatformCommand), Permissions.TransportFacilities }, // the station tool's handles (#1389)
            { typeof(ConvertStationCommand), Permissions.TransportFacilities }, // an old station rebuilt as a preset (#1396)
            { typeof(PlacePartCommand), Permissions.TransportFacilities }, // station parts (#1390)
            { typeof(RemovePartCommand), Permissions.TransportRemove },
            { typeof(AddBusLineCommand), Permissions.TransportLines },
            { typeof(AddThroughLineCommand), Permissions.TransportLines }, // both ends beyond the map (#1414)
            { typeof(SetBusLineBusesCommand), Permissions.TransportLines },
            { typeof(RemoveBusLineCommand), Permissions.TransportLines },
            { typeof(SetBusLineServiceCommand), Permissions.TransportLines },
            { typeof(SetLineTopSpeedCommand), Permissions.TransportLines }, // issue #1002
            { typeof(PinLinePlatformCommand), Permissions.TransportLines }, // drawn platforms (#1392)
            { typeof(SetLineHeadwayHoldingCommand), Permissions.TransportLines }, // issue #718
            { typeof(SetLineFareCheckCommand), Permissions.TransportLines }, // issue #1549
            { typeof(SetMoverFareCheckCommand), Permissions.TransportLines }, // monorails, ferries, cable cars and funiculars (#1554)
            { typeof(SetTransitLineNameCommand), Permissions.TransportLines }, // issue #721
            { typeof(SetBusLineTimetableCommand), Permissions.TransportLines },
            { typeof(SetBusLineMixCommand), Permissions.TransportLines },
            // A utility company's own decisions on the networks it holds (issue #1412); the owner is the layer's concessionaire.
            { typeof(SetConcessionUpkeepCommand), Permissions.UtilitiesBuild },
            { typeof(SetConcessionStanceCommand), Permissions.UtilitiesBuild },
            { typeof(SetProjectBidCommand), Permissions.UtilitiesBuild },
            { typeof(SetLineContractCommand), Permissions.TransportLines }, // issue #1412: what the town contracts a concessionaire for
            { typeof(SetBusLineStopsCommand), Permissions.TransportLines },
            { typeof(SplitBusLineCommand), Permissions.TransportLines }, // issue #1816
            { typeof(SetBusLineOutsideCommand), Permissions.TransportLines },
            { typeof(SetTransitFaresCommand), Permissions.TransportLines },
            { typeof(SetShuttleFaresCommand), Permissions.TransportLines }, // a car shuttle's own (#1414)
            { typeof(BuyTransitVehiclesCommand), Permissions.TransportLines },
            { typeof(SellTransitVehiclesCommand), Permissions.TransportLines },
            { typeof(SetFleetRenewalCommand), Permissions.TransportLines },
            { typeof(SetFreightYardTrainCommand), Permissions.TransportLines },
            { typeof(SetFreightYardTrackCommand), Permissions.TransportLines }, // the train a freight yard sends out (#919)

            // Freight terminals (#1363).
            { typeof(LayYardCommand), Permissions.TransportFacilities },
            { typeof(SetTrackRoleCommand), Permissions.TransportFacilities },
            { typeof(DrawLoadingPlaceCommand), Permissions.TransportFacilities },
            { typeof(ResizeLoadingPlaceCommand), Permissions.TransportFacilities },
            { typeof(PlaceFreightStorageCommand), Permissions.TransportFacilities },
            { typeof(PlaceTerminalPartCommand), Permissions.TransportFacilities },
            { typeof(SetTerminalConnectionCommand), Permissions.TransportFacilities },
            { typeof(SetDangerousGoodsCommand), Permissions.TransportFacilities },
            { typeof(SetWagonSortingCommand), Permissions.TransportFacilities }, // #1364
            { typeof(SetTerminalTrainCommand), Permissions.TransportFacilities },
            { typeof(RenameTerminalCommand), Permissions.TransportFacilities },
            { typeof(ConvertYardCommand), Permissions.TransportFacilities },
            { typeof(PlaceTerminalPresetCommand), Permissions.TransportFacilities },
            { typeof(RemoveLoadingPlaceCommand), Permissions.TransportRemove },
            { typeof(RemoveFreightStorageCommand), Permissions.TransportRemove },
            { typeof(RemoveTerminalPartCommand), Permissions.TransportRemove },

            // Money.
            // SetTaxRateCommand names its own: finance.taxes, or state.taxes for a tax the state sets (issue #329).
            { typeof(SetFeeCommand), Permissions.FinanceFees },
            { typeof(TakeLoanCommand), Permissions.FinanceLoans },
            { typeof(RepayLoanCommand), Permissions.FinanceLoans },
            { typeof(ApplyForGrantCommand), Permissions.FinanceGrants },
            { typeof(AcceptChallengeCommand), Permissions.FinanceGrants }, // issue #651: the state's challenges, like a grant
            { typeof(DeclineChallengeCommand), Permissions.FinanceGrants },
            { typeof(SetReliefFundCommand), Permissions.FinanceBudget }, // the disaster relief fund's share (issue #768)
            { typeof(SetIncentiveCommand), Permissions.FinanceIncentives },
            { typeof(SetLandIncentiveCommand), Permissions.FinanceIncentives },
            { typeof(SetTrainingProgrammeCommand), Permissions.FinanceIncentives },
            { typeof(SetRenovationGrantCommand), Permissions.FinanceIncentives },
            { typeof(SetRooftopSolarSubsidyCommand), Permissions.FinanceIncentives }, // issue #36
            { typeof(SetBudgetSharesCommand), Permissions.FinanceBudget },
            { typeof(DeclareBankruptcyCommand), Permissions.FinanceBudget }, // accepting bankruptcy (issue #306); politics' copy comes from the rules

            // Politics.
            { typeof(SetPartyVoteCommand), Permissions.PoliticsVote },
            { typeof(CallReferendumCommand), Permissions.PoliticsReferendum },
            { typeof(StartPetitionCommand), Permissions.PoliticsPetition },
            { typeof(WithdrawProposalCommand), Permissions.PoliticsPropose },
            { typeof(EnactPolicyCommand), Permissions.PoliticsPropose }, // issues #318, #319: then through politics
            { typeof(RepealPolicyCommand), Permissions.PoliticsPropose },
            { typeof(DecideProposalCommand), Permissions.PoliticsDecide },
            { typeof(SetCityNameCommand), Permissions.PoliticsDecide }, // issue #626: the head names the city
            { typeof(ProposeCoalitionCommand), Permissions.PoliticsCoalition },
            { typeof(EndCoalitionCommand), Permissions.PoliticsCoalition },
            { typeof(MakePromiseCommand), Permissions.PoliticsCampaign },
            { typeof(SetCampaignSpendingCommand), Permissions.PoliticsCampaign },
            { typeof(NoConfidenceCommand), Permissions.PoliticsMotion },
            // Growing the municipality (issue #337): proposed by the mayor's side, decided by the ruleset's approvals.
            { typeof(AnnexTerritoryCommand), Permissions.PoliticsTerritory },
            { typeof(MergeNeighbourCommand), Permissions.PoliticsTerritory },
            // Lobbying the state (issue #325): the mayor's office asks; the state builds what it grants
            // (StateWorksCommand names its own, state.roads or state.rail, and comes from the rules).
            { typeof(LobbyForWorksCommand), Permissions.PoliticsLobby },
            { typeof(LobbyForFundingCommand), Permissions.PoliticsLobby },
            { typeof(LobbyMeetingCommand), Permissions.PoliticsLobby },
            { typeof(WithdrawLobbyCommand), Permissions.PoliticsLobby },
            { typeof(LobbyForServiceCommand), Permissions.PoliticsLobby }, // issue #579: a service the state runs
            { typeof(LobbyForGridCommand), Permissions.PoliticsLobby }, // issue #579: a line of the state's grid
            { typeof(LobbyForGridFacilityCommand), Permissions.PoliticsLobby }, // issue #608: a station of it (StateFacilityCommand names its own)
            { typeof(LobbyForTransportCommand), Permissions.PoliticsLobby }, // issue #887: big transport (StateTransportCommand names its own)
            { typeof(LobbyForMonorailCommand), Permissions.PoliticsLobby }, // issue #887
            { typeof(LobbyForAirportCommand), Permissions.PoliticsLobby }, // issue #887
            { typeof(AskStateLineCommand), Permissions.PoliticsLobby }, // issue #893: a line the state runs (StateLineCommand names its own)
            { typeof(ObjectToStateProjectCommand), Permissions.PoliticsLobby }, // issue #579: the city's say on the state's projects
            { typeof(StateWorksCommand), Permissions.StateRoads },
            // M13 w1 A: road works asked of the state (issues #828, #829); the State* works name their own.
            { typeof(LobbyForStreetGridCommand), Permissions.PoliticsLobby },
            { typeof(LobbyForRoundaboutCommand), Permissions.PoliticsLobby },
            { typeof(LobbyForRebuildCommand), Permissions.PoliticsLobby },
            { typeof(LobbyForRoadLineCommand), Permissions.PoliticsLobby },
            { typeof(LobbyForWoodlandCommand), Permissions.PoliticsLobby }, // M13 w2 H2: a woodland permit asked of the state
            { typeof(LobbyForFellingCommand), Permissions.PoliticsLobby }, // issue #1823: a permit to fell the wood a road takes (StateAllowFellingCommand names its own)
            { typeof(LobbyForWoodlandSwapCommand), Permissions.PoliticsLobby }, // issue #692: a permit to swap woodland's trees (StateSwapWoodlandCommand names its own)
            { typeof(StateStreetGridCommand), Permissions.StateRoads },
            { typeof(StateRoundaboutCommand), Permissions.StateRoads },
            { typeof(StateRebuildCommand), Permissions.StateRoads },
            { typeof(StateRoadLineCommand), Permissions.StateGrid },
            // #1665: a real landmark of the state's asked of the state; StateLandmarkCommand names its own (its railways' for a rail bridge).
            { typeof(LobbyForLandmarkCommand), Permissions.PoliticsLobby },
            { typeof(StateLandmarkCommand), Permissions.StateRoads },
            // Agreements with neighbours and the region (issue #336): the mayor's office negotiates;
            // signing agreed terms is what an approved agreement proposal carries out.
            { typeof(NegotiateAgreementCommand), Permissions.PoliticsAgreements },
            { typeof(SignAgreementCommand), Permissions.PoliticsAgreements },
            { typeof(EndAgreementCommand), Permissions.PoliticsAgreements },
            // God mode: the state's say on local decisions (issue #329).
            { typeof(DecideAsStateCommand), Permissions.StateOversight },
            { typeof(GiveStateOpinionCommand), Permissions.StateOversight },
            // The region above the town (issue #1408): its president's say and its co-funding.
            { typeof(DecideAsRegionCommand), Permissions.RegionOpinion },
            { typeof(GiveRegionOpinionCommand), Permissions.RegionOpinion },
            { typeof(AnswerRegionalFundingCommand), Permissions.RegionFunding },
            { typeof(OfferRegionalFundingCommand), Permissions.RegionFunding },
            { typeof(SetRegionGrantCommand), Permissions.RegionFunding },   // the region's agreement with a town (issue #1409)
            // God mode buying and selling national assets (issue #330) names its own (state.roads,
            // state.rail, state.grid or state.services, by the asset): TransferNationalAssetCommand.

            // The game itself: the host's.
            { typeof(SetCalendarPaceCommand), Permissions.GamePace },
            { typeof(SetConstructionSpeedCommand), Permissions.GamePace }, // how long building takes (#714)
            { typeof(SetSimulationDetailCommand), Permissions.GamePace }, // how many trips are agents (#816)
            { typeof(SetGameSpeedCommand), Permissions.GamePace }, // a multiplayer game's shared pace (#371)
            { typeof(SetWeatherCommand), Permissions.GameWeather },
            { typeof(SetDisastersCommand), Permissions.GamePace }, // which disasters happen and how often (#765)
            { typeof(SetDisasterKindCommand), Permissions.GamePace },
            { typeof(SetWorldRegionsCommand), Permissions.GamePace }, // which world regions' content shows (#962)
        };

        /// <summary>
        /// Every permission <paramref name="command"/> needs in the world as it
        /// is now (empty for none). The issuer needs all of them.
        /// </summary>
        public static IEnumerable<string> AllFor(ISimCommand command, Unity.Entities.EntityManager em)
        {
            if (command is IMultiGovernedCommand multi)
            {
                foreach (string p in multi.PermissionsIn(em))
                {
                    if (p != null) yield return p;
                }

                yield break;
            }

            string one = For(command, em);
            if (one != null) yield return one;
        }

        /// <summary>
        /// Where <paramref name="command"/> acts, for territorial offices: the
        /// districts (<see cref="GovernedPlace.NoDistrict"/> outside every one)
        /// of its places, sorted, or <see cref="GovernedPlace.CityWide"/> alone
        /// for a command that is not placed (or no map is loaded).
        /// </summary>
        public static IReadOnlyList<int> PlacesOf(ISimCommand command, Unity.Entities.EntityManager em)
        {
            if (!(command is IPlacedCommand placed) || !Core.Terrain.MapSession.HasMap)
            {
                return s_CityWide;
            }

            var districts = new SortedSet<int>();
            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.Current;
            foreach (Unity.Mathematics.float2 xz in placed.PlacesIn(em))
            {
                districts.Add(Core.Terrain.Layers.DistrictLayer.At(map, xz));
            }

            return districts.Count == 0 ? s_CityWide : new List<int>(districts);
        }

        /// <summary>
        /// Where <paramref name="command"/> acts, by municipality (the territory
        /// layer's value) and district, for the check once neighbours have
        /// governments of their own (issue #442, <see cref="MunicipalChecks"/>):
        /// distinct pairs, sorted; null for a command that is not placed (or no map is loaded).
        /// </summary>
        public static IReadOnlyList<MunicipalPlace> MunicipalPlacesOf(ISimCommand command, Unity.Entities.EntityManager em)
        {
            // Placed commands, and the land commands (roads, zoning, buildings: LandPlaces), which stay city-wide for districts.
            IEnumerable<Unity.Mathematics.float2> where = command is IPlacedCommand placed ? placed.PlacesIn(em) : LandPlaces.Of(command, em);
            if (where == null || !Core.Terrain.MapSession.HasMap)
            {
                return null;
            }

            var seen = new SortedSet<(byte, int)>();
            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.Current;
            foreach (Unity.Mathematics.float2 xz in where)
            {
                seen.Add((Core.Terrain.Layers.TerritoryLayer.At(map, xz), Core.Terrain.Layers.DistrictLayer.At(map, xz)));
            }

            var result = new List<MunicipalPlace>(seen.Count);
            foreach ((byte municipality, int district) in seen) result.Add(new MunicipalPlace(municipality, district));
            return result.Count == 0 ? null : result;
        }

        static readonly int[] s_CityWide = { GovernedPlace.CityWide };

        /// <summary>The owners of what <paramref name="command"/> touches (<see cref="IOwnedCommand"/>), or null for a command that touches nothing owned.</summary>
        public static IReadOnlyList<string> OwnersOf(ISimCommand command, Unity.Entities.EntityManager em) =>
            command is IOwnedCommand owned ? owned.OwnersIn(em) : null;

        /// <summary>The places a brush of <paramref name="radius"/> at <paramref name="centre"/> acts at, for <see cref="IPlacedCommand"/>: its centre and eight points on its rim.</summary>
        public static IEnumerable<Unity.Mathematics.float2> Circle(Unity.Mathematics.float2 centre, float radius)
        {
            yield return centre;
            for (int k = 0; k < 8; k++)
            {
                float a = k * (Unity.Mathematics.math.PI / 4f);
                yield return centre + radius * new Unity.Mathematics.float2(Unity.Mathematics.math.cos(a), Unity.Mathematics.math.sin(a));
            }
        }

        /// <summary>
        /// The permission <paramref name="command"/> needs in the world as it is now, or null for none.
        /// On a regional network while a player plays the region (issue #1408, <see cref="RegionalNetworks"/>): <c>region.networks</c>.
        /// </summary>
        public static string For(ISimCommand command, Unity.Entities.EntityManager em)
        {
            string permission = command is IWorldGovernedCommand world ? world.PermissionIn(em) : For(command);
            return command is IRegionalNetworkCommand regional ? RegionalNetworks.Route(permission, () => regional.OnRegionalNetwork(em)) : permission;
        }

        /// <summary>The permission <paramref name="command"/> needs, or null for none.</summary>
        public static string For(ISimCommand command)
        {
            if (command is IGovernedCommand governed)
            {
                return governed.Permission;
            }

            return command != null && s_ByType.TryGetValue(command.GetType(), out string permission) ? permission : null;
        }

        /// <summary>
        /// Commands that need no office on purpose: the console's cheats and
        /// demos, scenario bookkeeping, the scenario editor's own tools and the
        /// governance commands, which check the appointer themselves. A test
        /// fails when a new command is neither governed nor listed here.
        /// </summary>
        public static readonly IReadOnlyCollection<string> Ungoverned = new HashSet<string>
        {
            "AddRandomTripsCommand", "AddStubHomesAndJobsCommand", "AdvanceCalendarCommand", "AdvanceConstructionCommand",
            "BeginRulesCommand", "ClearTrafficCommand", "CreateMarkerCommand", "ObjectiveResultCommand", "PaintGeologyCommand", "PaintGeologyOverrideCommand", "RestoreGeologyCommand", "SeedContaminationCommand", "SeedOutbreakCommand", "PaintTerritoryCommand", "PaintProtectedAreaCommand",
            "PostNotificationCommand", "SetTrafficDetailCommand", "SetTrafficViewCommand", "SettleHouseholdsCommand", "SettleCensusCommand", "FillBuildingsCommand", "ImportOsmBuildingsCommand", "StartEconomyDemoCommand",
            "StartTrafficDemoCommand", "UnlockFeatureCommand", "PlayOnAfterScenarioCommand", "CareerMilestoneCommand",
            // A one-off sum into the budget (issue #894): the HUD's money grant and the console's; a cheat of the host.
            "AddMoneyCommand",
            // The developer's switch between editor and game pricing (issue #1809): the host's, and it gives the city a small mark of its own.
            "SwitchEditorPricingCommand",
            // Asset date overrides come from policies once enacted (their proposal is what is governed) or the scenario.
            "SetAssetDateOverridesCommand", "RemoveAssetDateOverridesCommand",
            "AppointCommand", "DismissCommand", "DelegateCommand", "ResignCommand",
            // A member's own politics (issue #328): any person but the head, checked by GovernanceState.
            "SpeakOutCommand", "ChangePartyCommand", "RunAgainstMayorCommand",
            // Governing a neighbour as a municipality of its own (issue #305): the scenario editor's and the console's, and later
            // multiplayer's. In a game the governed way to take land over is annexation or merger (issue #337, politics.territory).
            "GovernNeighbourCommand",
            // The sides of the road and track (issue #1729): the scenario editor's and god mode's, checked by the commands themselves.
            "PaintDrivingSideCommand", "UndoDrivingSidesCommand", "SetAreaSidesCommand",
            // Done for a neighbour governed by players (issue #442): checked as the command it carries, against that neighbour's government.
            "InMunicipalityCommand",
            // A neighbour's request for the city's land, once politics approved it (issue #576): the rules' only.
            "CedeTerritoryCommand",
            // A storm surge or river flood (issue #38) is the scenario's or the console's event, like an outbreak.
            "StartHighWaterCommand",
            // A fire in a tunnel, a tube's leak or a breakdown (issues #235, #1679): the scenario's or the console's event too.
            "StartTunnelFireCommand",
            // A strike of the tanker drivers or a broken pipeline at an airport (issue #1440): their event as well.
            "DisruptAirportFuelCommand",
            // How big storm surges get on the map's sea (issue #345): the scenario's or the console's setting.
            "SetSurgeClimateCommand",
            // An epidemic of a chosen type (issue #353): the console's and the scenario's, like an outbreak.
            "StartEpidemicCommand",
            // God mode's disasters (issues #342, #343): the GodModeDisasters cheat is the permission (or a scenario's script).
            "TriggerDisasterCommand", "EndDisasterCommand",
            // A player dropping out of a live game and returning (issue #376): the rules' only (each machine enqueues them
            // from the session's own turn entries, never from the network); a player's copy is refused by the command itself.
            "PlayerDroppedCommand", "PlayerReturnedCommand",
            // Real public transport lines (issue #1070): the city import's and the console's, placed as the editor places, free.
            "ImportTransitLinesCommand",
            // Real landmarks a new game's import finds something mapped under (issue #1688): the city import's own.
            "LeaveOutClashingLandmarksCommand",
            // Map pins (issue #806): a player's own notes, which any player may place and only their owner remove.
            "PlaceMapPinCommand", "RemoveMapPinCommand",
            // Where the network diagram draws a station (issue #675): the drawing only, any player's.
            "MoveDiagramStationCommand", "ResetDiagramCommand",
            // The state's challenges (issue #651): offered and settled by the rules only.
            "OfferChallengeCommand", "ChallengeResultCommand",
            // A scenario's ferry strikes and storms, its power links, and its loss when its company fails (issue #1414): the rules' only.
            "SetFerryStoppedCommand", "OpenPowerLinkCommand", "LoseScenarioCommand",
            // A player who lost with their company keeps playing (issue #1414): each answers for themselves.
            "PlayOnAfterLosingCommand",
            // The city's score and the plugins' goals (issues #658, #811): booked by the rules only.
            "RecordScoreCommand", "GoalResultCommand",
        };

        /// <summary>
        /// The <see cref="Ungoverned"/> commands that change the game rather
        /// than play it (issue #501): the console's cheats and demos, the
        /// scenario's events and bookkeeping, the scenario editor's brushes.
        /// The rest of <see cref="Ungoverned"/> is bookkeeping any player may
        /// do (offices, a member's own politics, presence). A human issuer
        /// gives these only when <see cref="MayChangeRules"/>; the value is
        /// the cheat that also lets any player give it, or None.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, Core.Setup.Cheats> ChangesRules = new Dictionary<string, Core.Setup.Cheats>
        {
            { "AddRandomTripsCommand", Core.Setup.Cheats.None }, { "AddStubHomesAndJobsCommand", Core.Setup.Cheats.FillBuildings },
            { "AddMoneyCommand", Core.Setup.Cheats.None }, { "SwitchEditorPricingCommand", Core.Setup.Cheats.None },
            { "AdvanceCalendarCommand", Core.Setup.Cheats.None }, { "AdvanceConstructionCommand", Core.Setup.Cheats.InstantConstruction },
            { "BeginRulesCommand", Core.Setup.Cheats.None }, { "ClearTrafficCommand", Core.Setup.Cheats.None },
            // The whole city's traffic detail, a console setting that changes trip times for everyone (issue #1044).
            { "SetTrafficDetailCommand", Core.Setup.Cheats.None },
            { "ObjectiveResultCommand", Core.Setup.Cheats.None }, { "PlayOnAfterScenarioCommand", Core.Setup.Cheats.None },
            { "UnlockFeatureCommand", Core.Setup.Cheats.None }, { "PostNotificationCommand", Core.Setup.Cheats.None }, { "CareerMilestoneCommand", Core.Setup.Cheats.None },
            { "PaintGeologyCommand", Core.Setup.Cheats.None }, { "PaintGeologyOverrideCommand", Core.Setup.Cheats.None },
            { "RestoreGeologyCommand", Core.Setup.Cheats.None }, { "SeedContaminationCommand", Core.Setup.Cheats.None },
            { "PaintTerritoryCommand", Core.Setup.Cheats.None }, { "PaintProtectedAreaCommand", Core.Setup.Cheats.None },
            { "SettleHouseholdsCommand", Core.Setup.Cheats.FillBuildings }, { "SettleCensusCommand", Core.Setup.Cheats.None },
            { "FillBuildingsCommand", Core.Setup.Cheats.FillBuildings },
            { "ImportOsmBuildingsCommand", Core.Setup.Cheats.None }, { "StartEconomyDemoCommand", Core.Setup.Cheats.None },
            { "StartTrafficDemoCommand", Core.Setup.Cheats.None },
            { "SetAssetDateOverridesCommand", Core.Setup.Cheats.None }, { "RemoveAssetDateOverridesCommand", Core.Setup.Cheats.None },
            { "GovernNeighbourCommand", Core.Setup.Cheats.GodModeGovernment },
            // Refused by the commands themselves too without the cheat, to the host as well (issue #1729).
            { "PaintDrivingSideCommand", Core.Setup.Cheats.GodModeGovernment }, { "UndoDrivingSidesCommand", Core.Setup.Cheats.GodModeGovernment },
            { "SetAreaSidesCommand", Core.Setup.Cheats.GodModeGovernment },
            { "SeedOutbreakCommand", Core.Setup.Cheats.GodModeDisasters }, { "StartEpidemicCommand", Core.Setup.Cheats.GodModeDisasters },
            { "StartHighWaterCommand", Core.Setup.Cheats.GodModeDisasters }, { "StartTunnelFireCommand", Core.Setup.Cheats.GodModeDisasters },
            { "DisruptAirportFuelCommand", Core.Setup.Cheats.GodModeDisasters },
            { "SetSurgeClimateCommand", Core.Setup.Cheats.GodModeDisasters },
            { "TriggerDisasterCommand", Core.Setup.Cheats.GodModeDisasters }, { "EndDisasterCommand", Core.Setup.Cheats.GodModeDisasters },
            // Real lines placed free with the editor's powers (issue #1070): never a player's to send in a game.
            { "ImportTransitLinesCommand", Core.Setup.Cheats.None }, { "LeaveOutClashingLandmarksCommand", Core.Setup.Cheats.None },
            // The state's challenges (issue #651): the rules offer and settle them, never a player.
            { "OfferChallengeCommand", Core.Setup.Cheats.None }, { "ChallengeResultCommand", Core.Setup.Cheats.None },
            // A scenario's events (issue #1414), the same.
            { "SetFerryStoppedCommand", Core.Setup.Cheats.None }, { "OpenPowerLinkCommand", Core.Setup.Cheats.None }, { "LoseScenarioCommand", Core.Setup.Cheats.None },
            { "RecordScoreCommand", Core.Setup.Cheats.None }, { "GoalResultCommand", Core.Setup.Cheats.None },
        };

        /// <summary>
        /// What in <see cref="ChangesRules"/> is not a console tool that changes the game (issue #894): the
        /// scenario's own bookkeeping and the city import, which a player's normal play may send.
        /// </summary>
        static readonly HashSet<string> NotConsoleTools = new HashSet<string>
        {
            "PlayOnAfterScenarioCommand", "ObjectiveResultCommand", "CareerMilestoneCommand", "PostNotificationCommand", "BeginRulesCommand",
            "OfferChallengeCommand", "ChallengeResultCommand", "SetAssetDateOverridesCommand", "RemoveAssetDateOverridesCommand",
            "RecordScoreCommand", "GoalResultCommand",
            "SwitchEditorPricingCommand", // a mark of its own: the score still counts (issue #1809)
            "SettleCensusCommand", "ImportOsmBuildingsCommand", "ImportTransitLinesCommand", "LeaveOutClashingLandmarksCommand", "UnlockFeatureCommand",
            "SetFerryStoppedCommand", "OpenPowerLinkCommand", "LoseScenarioCommand",
        };

        /// <summary>
        /// Whether giving <paramref name="command"/> marks the game as cheated (issue #894): a console tool that changes
        /// the game (skip time, settle people, stub homes, clear traffic, a money grant, forced weather...) given by a
        /// player outside the scenario editor. The game then stays marked, turning off achievements.
        /// </summary>
        public static bool UsesConsoleTool(ISimCommand command, int issuer)
        {
            if (command == null || !GovernanceActors.IsHuman(issuer) || Core.GameSession.IsScenarioEditor)
            {
                return false;
            }

            string name = command.GetType().Name;
            return name == "SetWeatherCommand" || ChangesRules.ContainsKey(name) && !NotConsoleTools.Contains(name);
        }

        /// <summary>
        /// Whether <paramref name="issuer"/> may give <paramref name="command"/>
        /// (true for every command not in <see cref="ChangesRules"/>). The
        /// rules and the game's AI always may; a player may in the scenario
        /// editor, in a game with no government and no multiplayer session (a
        /// single player's own console), when the command's cheat is on, or
        /// holding <c>game.roles</c>, which only the host holds of right
        /// (the game's own permissions, <c>game.*</c>). Deterministic: it reads
        /// the game's setup and the government, the same on every machine.
        /// </summary>
        public static bool MayChangeRules(ISimCommand command, int issuer)
        {
            if (command == null || !GovernanceActors.IsHuman(issuer) || !ChangesRules.TryGetValue(command.GetType().Name, out Core.Setup.Cheats cheat))
            {
                return true;
            }

            if (Core.GameSession.IsScenarioEditor)
            {
                return true;
            }

            if (cheat != Core.Setup.Cheats.None && (Core.Setup.GameSetup.Current?.Has(cheat) ?? false))
            {
                return true;
            }

            if (GovernanceSession.Current == null)
            {
                return !Multiplayer.MultiplayerRuntime.InSession;
            }

            return GovernanceSession.Allows(issuer, Permissions.GameRoles);
        }

        /// <summary>
        /// Whether <paramref name="issuer"/> may give a command that needs an
        /// office while no government runs (#1069 F58): always with a government,
        /// in single player and for the rules and the AI; never for a player of a
        /// multiplayer game, where a government always runs once the game has
        /// (the command layer starts a loaded one before checking any command).
        /// </summary>
        public static bool MayActUngoverned(int issuer) =>
            GovernanceSession.Current != null || !GovernanceActors.IsHuman(issuer) || !Multiplayer.MultiplayerRuntime.InSession;

        /// <summary>Every command type the table governs, with its permission, for docs and tests.</summary>
        public static IEnumerable<KeyValuePair<Type, string>> Table => s_ByType;
    }
}
