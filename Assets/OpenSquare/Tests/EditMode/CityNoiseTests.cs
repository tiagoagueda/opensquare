using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    /// <summary>The city's noise from the real traffic (#791, #793) and a sound for every build action (#792).</summary>
    public class CityNoiseTests
    {
        // ------------------------------------------------------------------ crowds and traffic

        [Test]
        public void EmptyStreetsAreSilentAndAJamIsLoud()
        {
            var grid = new ActivityGrid();
            Assert.That(grid.People(10f, 10f), Is.EqualTo(0f));
            Assert.That(grid.Vehicles(10f, 10f), Is.EqualTo(0f));

            grid.AddVehicles(10f, 10f, 1f);
            float one = grid.Vehicles(10f, 10f);
            Assert.That(one, Is.GreaterThan(0f).And.LessThan(0.5f));
            Assert.That(grid.People(10f, 10f), Is.EqualTo(0f), "a car is no crowd");
            Assert.That(grid.Vehicles(10f + ActivityGrid.CellSize, 10f), Is.GreaterThan(0f).And.LessThan(one), "fainter next door");
            Assert.That(grid.Vehicles(10f + 3f * ActivityGrid.CellSize, 10f), Is.EqualTo(0f));

            for (int i = 0; i < 20; i++) grid.AddVehicles(10f, 10f, 1f);
            Assert.That(grid.Vehicles(10f, 10f), Is.EqualTo(1f));

            grid.AddPeople(-100f, -100f, ActivityGrid.FullPeople);
            Assert.That(grid.People(-100f, -100f), Is.EqualTo(1f), "west and south of the origin too");
            grid.Clear();
            Assert.That(grid.Vehicles(10f, 10f), Is.EqualTo(0f));
        }

        [Test]
        public void VehiclesCountByWhatTheyAreAndWhetherTheyDrive()
        {
            Assert.That(ActivityGrid.VehicleWeight(true, false, false, true), Is.EqualTo(0f), "bicycles are quiet");
            float car = ActivityGrid.VehicleWeight(false, false, false, true);
            Assert.That(ActivityGrid.VehicleWeight(false, false, false, false), Is.LessThan(car));
            Assert.That(ActivityGrid.VehicleWeight(false, false, true, true), Is.GreaterThan(car));
            Assert.That(ActivityGrid.VehicleWeight(false, true, true, true), Is.GreaterThan(ActivityGrid.VehicleWeight(false, false, true, true)));
        }

        [Test]
        public void ABigCrowdIsSampled()
        {
            Assert.That(ActivityGrid.Stride(0), Is.EqualTo(1));
            Assert.That(ActivityGrid.Stride(ActivityGrid.MostSampled), Is.EqualTo(1));
            Assert.That(ActivityGrid.Stride(ActivityGrid.MostSampled + 1), Is.EqualTo(2));
            Assert.That(ActivityGrid.Stride(ActivityGrid.MostSampled * 10), Is.EqualTo(10));
        }

        // ------------------------------------------------------------------ sirens, bells, horns

        [Test]
        public void AKindOfVehicleMayHaveItsOwnSiren()
        {
            var defined = new HashSet<string> { "alert.siren", "alert.siren.police" };
            Assert.That(AlertSoundRules.SirenId("police", defined.Contains), Is.EqualTo("alert.siren.police"));
            Assert.That(AlertSoundRules.SirenId("fire", defined.Contains), Is.EqualTo(AlertSoundRules.Siren));
            Assert.That(AlertSoundRules.SirenId(null, defined.Contains), Is.EqualTo(AlertSoundRules.Siren));
        }

        [Test]
        public void AlertsFadeWithDistance()
        {
            Assert.That(AlertSoundRules.Attenuation(1f, 30f, 600f), Is.GreaterThan(0.98f));
            Assert.That(AlertSoundRules.Attenuation(300f, 30f, 600f), Is.LessThan(AlertSoundRules.Attenuation(100f, 30f, 600f)));
            Assert.That(AlertSoundRules.Attenuation(600f, 30f, 600f), Is.EqualTo(0f));
        }

        [Test]
        public void StandingIsTimedUntilTheVehicleMovesOrLeaves()
        {
            var horns = new JamHorns();
            horns.BeginPass();
            Assert.That(horns.See(7, 0f, 100.0), Is.EqualTo(0.0));
            horns.EndPass();
            horns.BeginPass();
            Assert.That(horns.See(7, 0.2f, 140.0), Is.EqualTo(40.0));
            horns.EndPass();
            horns.BeginPass();
            Assert.That(horns.See(7, 5f, 141.0), Is.EqualTo(0.0), "it moved");
            Assert.That(horns.See(7, 0f, 142.0), Is.EqualTo(0.0));
            horns.EndPass();
            horns.BeginPass();
            horns.EndPass();
            Assert.That(horns.Watched, Is.EqualTo(0), "out of earshot, forgotten");

            horns.BeginPass();
            horns.See(7, 0f, 500.0);
            Assert.That(horns.See(7, 0f, 20.0), Is.EqualTo(0.0), "the clock went back: a loaded game");
        }

        [Test]
        public void OnlyDriversStuckInAQueueAreImpatient()
        {
            int queue = JamHorns.QueueOfAtLeast;
            Assert.That(JamHorns.Impatient(JamHorns.Patience + 1, queue, false, false), Is.True);
            Assert.That(JamHorns.Impatient(JamHorns.Patience - 1, queue, false, false), Is.False);
            Assert.That(JamHorns.Impatient(JamHorns.Patience + 1, queue - 1, false, false), Is.False, "no queue, no jam");
            Assert.That(JamHorns.Impatient(JamHorns.Patience + 1, queue, true, false), Is.False, "a red light is no jam");
            Assert.That(JamHorns.Impatient(JamHorns.PatienceAtRed + 1, queue, true, false), Is.True, "not through after a whole cycle is");
            Assert.That(JamHorns.Impatient(1000, 20, false, true), Is.False, "nobody honks at a level crossing's barriers");
        }

        [Test]
        public void HornsAreBounded()
        {
            var horns = new JamHorns();
            var crowd = Enumerable.Range(0, 100).ToList();
            Assert.That(horns.TryHonk(new List<int>(), 0.0, 1.0, 0.0, 0.0, out _), Is.False);
            Assert.That(horns.TryHonk(crowd, 10.0, 0.2, 0.99, 0.5, out _), Is.False, "by chance only");
            Assert.That(horns.TryHonk(crowd, 10.0, 0.2, 0.0, 0.5, out int first), Is.True);
            Assert.That(first, Is.EqualTo(50));
            Assert.That(horns.TryHonk(crowd, 10.0 + JamHorns.MinGap * 0.5, 0.2, 0.0, 0.5, out _), Is.False, "not on top of each other");
            Assert.That(horns.TryHonk(crowd, 10.0 + JamHorns.MinGap, 0.2, 0.0, 0.5, out int second), Is.True);
            Assert.That(second, Is.Not.EqualTo(first));
            var alone = new List<int> { first };
            Assert.That(horns.TryHonk(alone, 15.0, 5.0, 0.0, 0.0, out _), Is.False, "one driver does not keep honking");
            Assert.That(horns.TryHonk(alone, 10.0 + JamHorns.AgainAfter, 5.0, 0.0, 0.0, out _), Is.True);

            // However big the jam, no more than MostRate horns a second on average.
            Assert.That(new JamHorns().TryHonk(crowd, 0.0, 1.0, JamHorns.MostRate + 0.01, 0.0, out _), Is.False);
        }

        // ------------------------------------------------------------------ build actions

        /// <summary>First words of commands that are paperwork: none of them needs a name below.</summary>
        static readonly string[] SilentVerbs = { "Lobby", "Rename", "Appoint" };

        /// <summary>Commands that make no sound, on purpose (#1931): any other needs one in core.audio's [commands].</summary>
        static readonly string[] Silent =
        {
            // Settings, timetables, prices and rules: nothing is built.
            "SetAirportContractTowerCommand", "SetAirportHandlerColourCommand", "SetAirportOwnershipCommand", "SetAirportProcessorsCommand", "SetAirportYardCommand",
            "SetAreaSidesCommand", "SetAssetDateOverridesCommand", "SetBudgetSharesCommand", "SetBusLineBusesCommand", "SetBusLineMixCommand", "SetBusLineOutsideCommand",
            "SetBusLineServiceCommand", "SetBusLineTimetableCommand", "SetCableCarColourCommand", "SetCalendarPaceCommand", "SetCampaignSpendingCommand",
            "SetCityEventCommand", "SetCityEventHostCommand", "SetCityNameCommand", "SetConcessionRenewalCommand", "SetConcessionStanceCommand",
            "SetConcessionUpkeepCommand", "SetDamRulesCommand", "SetDamSafetyCommand", "SetDangerousGoodsCommand", "SetDistrictColourCommand",
            "SetDistrictDeliveryWindowCommand", "SetDistrictParkingCommand", "SetEpidemicResponseCommand", "SetFeeCommand", "SetFerryColourCommand",
            "SetFerryTimetableCommand", "SetFleetRenewalCommand", "SetFloodResponseCommand", "SetFreightYardTrackCommand", "SetFreightYardTrainCommand", "SetFunicularColourCommand",
            "SetHeliLineColourCommand", "SetHeritageListingCommand", "SetIncentiveCommand", "SetIntakeLevelCommand", "SetJunctionArmCommand", "SetJunctionCommand",
            "SetLampChoiceCommand", "SetLandIncentiveCommand", "SetLaneConnectionCommand", "SetLaneControlCommand", "SetLineContractCommand", "SetLineFareCheckCommand",
            "SetLineHeadwayHoldingCommand", "SetLineTopSpeedCommand", "SetLorryRoutesCommand", "SetMonorailColourCommand", "SetMonorailTrainsCommand",
            "SetMovableBridgeRulesCommand", "SetMoverFareCheckCommand", "SetPartyVoteCommand", "SetPathTunnelHoursCommand", "SetProjectBidCommand",
            "SetRegionGrantCommand", "SetReliefFundCommand", "SetRenovationGrantCommand", "SetRepairPriorityCommand", "SetRoadLorryBanCommand",
            "SetRooftopSolarSubsidyCommand", "SetRunwayUseCommand", "SetSeaplaneBaseCommand", "SetSeaplaneLineColourCommand", "SetServiceAreaCommand",
            "SetServiceBuildingOpenCommand", "SetServiceLevelCommand", "SetSignalStagesCommand", "SetSimulationDetailCommand", "SetSpeedZoneCommand",
            "SetStormReadinessCommand", "SetStreetStopValidatorsCommand", "SetTaxRateCommand", "SetTelecomPricesCommand", "SetTerminalTrainCommand",
            "SetTrackRestrictionCommand", "SetTrackRoleCommand", "SetTrafficDetailCommand", "SetTrafficViewCommand", "SetTrainingProgrammeCommand",
            "SetTransitFaresCommand", "SetTransitLineNameCommand", "SetTunnelDangerousGoodsCommand", "SetTurnBanCommand", "SetUtilityOperatorCommand",
            "SetVaccinationCampaignCommand", "SetWagonSortingCommand", "SetWaterRationingCommand", "SetWinterServiceCommand",
            // Decisions, contracts, politics, notes on the map and orders to people: paperwork.
            "AcceptChallengeCommand", "AddAirportHandlerCommand", "AddRestrictedAreaCommand", "AddViewpointCommand", "AnnexTerritoryCommand", "AnswerLobbyCommand",
            "AnswerRegionalFundingCommand", "ApplyForGrantCommand", "ApplyLampDefaultsCommand", "AskStateLineCommand", "BuyBackConcessionCommand",
            "CallReferendumCommand", "CedeTerritoryCommand", "ChangePartyCommand", "ChooseDamVillageCommand", "CommissionSurveyCommand", "ConcedeFacilityCommand",
            "DecideAsRegionCommand", "DecideAsStateCommand", "DecideProposalCommand", "DeclareBankruptcyCommand", "DeclineChallengeCommand", "DelegateCommand",
            "DismissCommand", "EnactPolicyCommand", "EndAgreementCommand", "EndCoalitionCommand", "EndTradeContractCommand", "EvacuateCoastCommand",
            "EvacuateWarningCommand", "GiveRegionOpinionCommand", "GiveStateOpinionCommand", "GovernNeighbourCommand", "GovernanceCommand", "JoinStreetsCommand",
            "LiftEvacuationCommand", "MakePromiseCommand", "MergeNeighbourCommand", "MitigateAirportRadarCommand", "MoveDiagramStationCommand",
            "NegotiateAgreementCommand", "NoConfidenceCommand", "ObjectToStateProjectCommand", "OfferChallengeCommand", "OfferRegionalFundingCommand",
            "OpenMovableBridgeCommand", "OrderEvacuationCommand", "PinLinePlatformCommand", "PlaceMapPinCommand", "PlanTunnelRenewalCommand", "PolicyCommand",
            "PoliticsCommand", "ProposeCoalitionCommand", "ReleaseSocialHousingCommand", "RemoveAirportHandlerCommand", "RemoveAssetDateOverridesCommand",
            "RemoveMapPinCommand", "RemoveRestrictedAreaCommand", "RepayLoanCommand", "RepealPolicyCommand", "RequestExtractionPermitCommand", "ResetDiagramCommand",
            "ResetJunctionCommand", "ResetLaneConnectionsCommand", "ResignCommand", "RevokeExtractionPermitCommand", "RunAgainstMayorCommand", "SellPropertyCommand",
            "SignAgreementCommand", "SignTradeContractCommand", "SpeakOutCommand", "SplitStreetCommand", "StartPetitionCommand", "TakeIntoSocialHousingCommand",
            "TakeLoanCommand", "TakeOfficeCommand", "TeamPoliticsCommand", "TransferNationalAssetCommand", "WithdrawLobbyCommand", "WithdrawProposalCommand",
            // Sent by the rules, a joining player or an import, not by a click on the map.
            "BeginRulesCommand", "CareerMilestoneCommand", "ChallengeResultCommand", "GoalResultCommand", "ImportOsmBuildingsCommand", "ImportStreetsCommand",
            "ImportTransitLinesCommand", "InMunicipalityCommand", "LeaveOutClashingLandmarksCommand", "ObjectiveResultCommand", "PlayOnAfterScenarioCommand",
            "PlayerDroppedCommand", "PlayerPresenceCommand", "PlayerReturnedCommand", "PostNotificationCommand", "RecordScoreCommand", "SetWorldRegionsCommand",
            "SettleCensusCommand", "SettleHouseholdsCommand", "SplitBusLineCommand", "StateAllowFellingCommand",
            // Cheats, demonstrations and disasters started by hand.
            "AddMoneyCommand", "AddRandomTripsCommand", "AddStubHomesAndJobsCommand", "AdvanceCalendarCommand", "AdvanceConstructionCommand", "BreakDamCommand",
            "ClearTrafficCommand", "DisruptAirportFuelCommand", "EconomyCommand", "EndDisasterCommand", "FillBuildingsCommand", "SeedContaminationCommand",
            "SeedOutbreakCommand", "SetClearRuinsCommand", "SetConstructionSpeedCommand", "SetDisasterKindCommand", "SetDisastersCommand",
            "SetSurgeClimateCommand", "SetWeatherCommand", "StartEconomyDemoCommand", "StartEpidemicCommand", "StartHighWaterCommand", "StartTrafficDemoCommand",
            "StartTunnelFireCommand", "SwitchEditorPricingCommand", "TriggerDisasterCommand", "UnlockFeatureCommand",
        };

        static string Root()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    if (Directory.Exists(Path.Combine(d, "Assets", "StreamingAssets", "Packages")) && Directory.Exists(Path.Combine(d, "Assets", "OpenSquare")))
                    {
                        return d;
                    }
                }
            }

            return null;
        }

        static Dictionary<string, object> Table(Dictionary<string, object> toml, string name) => (Dictionary<string, object>)toml[name];

        [Test]
        public void EveryCommandHasASoundOrIsSilentOnPurpose()
        {
            string root = Root();
            Assert.That(root, Is.Not.Null, "the repository");
            string package = Path.Combine(root, "Assets", "StreamingAssets", "Packages", "core.audio");
            Dictionary<string, object> toml = TomlLite.Parse(File.ReadAllText(Path.Combine(package, "audio.toml")));
            Dictionary<string, object> sounds = Table(toml, "sounds"), commands = Table(toml, "commands");
            string source = string.Join("\n", Directory.GetFiles(Path.Combine(root, "Assets", "OpenSquare", "Commands"), "*.cs").Select(File.ReadAllText));
            var classes = new HashSet<string>(Regex.Matches(source, @"\bclass (\w+Command)\b").Cast<Match>().Select(m => m.Groups[1].Value));

            foreach (KeyValuePair<string, object> pair in commands)
            {
                Assert.That(classes, Has.Member(pair.Key), "[commands] names a command that does not exist");
                Assert.That(sounds.ContainsKey((string)pair.Value), Is.True, $"{pair.Key} plays the unknown sound {pair.Value}");
            }

            string[] unheard = classes.Where(c => !commands.ContainsKey(c) && !Silent.Contains(c) && !SilentVerbs.Any(v => c.StartsWith(v, StringComparison.Ordinal)))
                .OrderBy(c => c, StringComparer.Ordinal).ToArray();
            Assert.That(unheard, Is.Empty, "give these a sound in core.audio's [commands], or list them as silent here: " + string.Join(", ", unheard));
            Assert.That(Silent.Where(c => !classes.Contains(c) || commands.ContainsKey(c)), Is.Empty, "listed as silent, but gone or heard");

            // Zoning, services, utilities, transit and demolition each sound their own way.
            Assert.That(new[] { "PaintZoneCommand", "PlaceServiceBuildingCommand", "BuildUtilityLineCommand", "AddBusLineCommand", "DemolishBuildingCommand" }
                .Select(c => (string)commands[c]).Distinct().Count(), Is.EqualTo(5));

            // Every undo sounds the same, those named for putting things back too (#1931); restoring a pit is a work of its own.
            string[] undos = classes.Where(c => c != "RestorePitCommand" && (c.StartsWith("Undo", StringComparison.Ordinal) || c.StartsWith("Restore", StringComparison.Ordinal))).ToArray();
            Assert.That(undos, Has.Member("RestoreAreaPropsCommand").And.Member("UndoBuildCommand"));
            Assert.That(undos.Where(c => !commands.TryGetValue(c, out object id) || (string)id != (string)commands["UndoBuildCommand"]), Is.Empty, "an undo with another sound or none");

            foreach (KeyValuePair<string, object> pair in sounds)
            {
                IEnumerable<string> files = pair.Value is string one ? new[] { one } : ((List<object>)pair.Value).Cast<string>();
                foreach (string file in files)
                {
                    Assert.That(File.Exists(Path.Combine(package, file)), Is.True, $"{pair.Key}: no file {file}");
                }
            }

            foreach (string id in new[] { AlertSoundRules.Siren, AlertSoundRules.CrossingBell, AlertSoundRules.Horn })
            {
                Assert.That(sounds.ContainsKey(id), Is.True, id);
            }
        }
    }
}
