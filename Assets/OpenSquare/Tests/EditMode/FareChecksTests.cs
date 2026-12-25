using System;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Fare checks per line (#1549) and fare evasion (#1512), free of Unity: defaults by mode and region, how a line is
    /// checked at a stop (a gated station checks everyone, gates stand open while unstaffed, a missing part leaves riders
    /// unchecked), boarding in the dwell model, evasion and what on-board validators cost.
    /// </summary>
    public class FareChecksTests
    {
        const float Tolerance = 1e-3f;
        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            PlatformRules.Current = null;
            PriceFactors.Current = null;
            StationPartCosts.Current = null;
        }

        static TransitVehicleType Make(TransitMode mode, int doors, bool rail, int crew = 1)
        {
            var spec = new VehicleSpec { Seats = 30, Standing = 60, Doors = doors, DoorWidthMm = 1300, BoardingSeconds = 3.0, StepFree = true, Crew = crew };
            return TransitVehicleCatalog.FromSpec("t", "t", mode, "city-bus", spec);
        }

        // ---- the setting ----------------------------------------------------------------------------------

        [Test]
        public void ACheckKeepsABoardingOnlyOnBoard()
        {
            Assert.That(new LineFareCheck(StationFare.Gates, FareBoarding.FrontDoor).Boarding, Is.EqualTo(FareBoarding.Unset));
            Assert.That(new LineFareCheck(StationFare.OnBoard).Boarding, Is.EqualTo(FareBoarding.AllDoors), "on board with no boarding: every door");
            Assert.That(LineFareCheck.Legacy.IsSet, Is.False);
            Assert.That(LineFareCheck.FromBytes((byte)StationFare.OnBoard, (byte)FareBoarding.FrontDoor), Is.EqualTo(LineFareCheck.FrontDoor));
            Assert.That(LineFareCheck.FromBytes(9, 0), Is.EqualTo(LineFareCheck.Legacy), "a newer build's mode reads as an old line's");
            Assert.That(LineFareCheck.FromBytes(1, 9), Is.EqualTo(LineFareCheck.Legacy));
        }

        [Test]
        public void EachModeHasItsDefault()
        {
            var rules = new FareCheckRules();
            Assert.That(rules.Default(TransitMode.Bus), Is.EqualTo(LineFareCheck.FrontDoor));
            Assert.That(rules.Default(TransitMode.Coach), Is.EqualTo(LineFareCheck.FrontDoor));
            Assert.That(rules.Default(TransitMode.Tram), Is.EqualTo(LineFareCheck.AllDoors));
            Assert.That(rules.Default(TransitMode.LightRail), Is.EqualTo(LineFareCheck.Validators));
            Assert.That(rules.Default(TransitMode.Metro), Is.EqualTo(LineFareCheck.Gates));
            Assert.That(rules.Default(TransitMode.HeavyRail), Is.EqualTo(LineFareCheck.Gates));
            foreach (TransitMode own in new[] { TransitMode.Monorail, TransitMode.Ferry, TransitMode.CableCar, TransitMode.Funicular })
            {
                Assert.That(rules.Default(own), Is.EqualTo(LineFareCheck.Gates), "at its stations or piers (#1554)");
            }

            rules.Set(TransitMode.Ferry, LineFareCheck.Legacy);
            Assert.That(rules.Default(TransitMode.Ferry), Is.EqualTo(LineFareCheck.AllDoors), "a mode without a default: on board");
            foreach (string word in FareCheckRules.Words) Assert.That(FareCheckRules.WordOf(FareCheckRules.CheckOfWord(word)), Is.EqualTo(word));
        }

        [Test]
        public void ARegionChangesAModesDefault()
        {
            PlatformRules rules = PlatformRules.Default();
            rules.SetRegions(new[]
            {
                new PlatformRegion
                {
                    Key = "open", Countries = new[] { "XO" },
                    Edits =
                    {
                        new RuleEdit(null, PlatformRules.SectionField("fares", "metro"), RuleValue.Of("validators")),
                        new RuleEdit(null, PlatformRules.SectionField("fares", "evasion_validators"), RuleValue.Of(0.04)),
                    },
                },
            });
            PlatformRules.Current = rules;
            Assert.That(FareChecks.Default(TransitMode.Metro), Is.EqualTo(LineFareCheck.Gates), "no country: the general value");
            GameSetup.Current.RailCountry = "XO";
            Assert.That(FareChecks.Default(TransitMode.Metro), Is.EqualTo(LineFareCheck.Validators));
            Assert.That(PlatformRules.Current.Fares.EvasionValidatorsBp, Is.EqualTo(400));
            Assert.That(rules.Fares.Default(TransitMode.Metro), Is.EqualTo(LineFareCheck.Gates), "a region never changes the rules it came from");
            Assert.Throws<ArgumentException>(() => new RuleEdit(null, PlatformRules.SectionField("fares", "bus"), RuleValue.Of("turnstiles")));
            Assert.Throws<ArgumentException>(() => new RuleEdit(null, PlatformRules.SectionField("fares", "evasion_gates"), RuleValue.Of(1.5)));
        }

        // ---- at a stop ------------------------------------------------------------------------------------

        [Test]
        public void AnOldSavesLineIsCheckedAsBefore()
        {
            Assert.That(FareChecks.At(LineFareCheck.Legacy, new StopFareEquipment(true, false)), Is.EqualTo(FareCheckAt.Legacy));
            Assert.That(FareChecks.EvasionBp(FareCheckAt.Legacy), Is.Zero);
        }

        [Test]
        public void AStationWithGatesChecksEveryLineAtThem()
        {
            var gated = new StopFareEquipment(true, false);
            Assert.That(FareChecks.At(LineFareCheck.Gates, gated), Is.EqualTo(FareCheckAt.Gates));
            Assert.That(FareChecks.At(LineFareCheck.Validators, gated), Is.EqualTo(FareCheckAt.Gates), "a validator line calling inside the gates");
            Assert.That(FareChecks.At(LineFareCheck.AllDoors, gated), Is.EqualTo(FareCheckAt.Gates), "a tram calling inside the gates");
            Assert.That(FareChecks.At(LineFareCheck.Gates, new StopFareEquipment(true, false, gatesChecked: false)), Is.EqualTo(FareCheckAt.GatesOpen), "unstaffed (D5)");
            Assert.That(FareChecks.At(LineFareCheck.FrontDoor, StopFareEquipment.Unknown, stopOffBoard: true), Is.EqualTo(FareCheckAt.Gates), "a bus rapid transit station's own gates");
        }

        [Test]
        public void ALineCheckingAtTheStopNeedsItsPart()
        {
            var bare = new StopFareEquipment(false, false);
            var validators = new StopFareEquipment(false, true);
            Assert.That(FareChecks.At(LineFareCheck.Gates, bare), Is.EqualTo(FareCheckAt.Unchecked));
            Assert.That(FareChecks.At(LineFareCheck.Gates, validators), Is.EqualTo(FareCheckAt.Unchecked), "validators are not gates");
            Assert.That(FareChecks.At(LineFareCheck.Validators, bare), Is.EqualTo(FareCheckAt.Unchecked));
            Assert.That(FareChecks.At(LineFareCheck.Validators, validators), Is.EqualTo(FareCheckAt.Validators));
            Assert.That(FareChecks.Judge(LineFareCheck.Gates, bare).IsRefused, Is.True);
            Assert.That(FareChecks.Judge(LineFareCheck.FrontDoor, bare).IsOk, Is.True, "on board needs no station part");
            Assert.That(FareChecks.At(LineFareCheck.FrontDoor, bare), Is.EqualTo(FareCheckAt.OnBoardFront));
            Assert.That(FareChecks.At(LineFareCheck.AllDoors, bare), Is.EqualTo(FareCheckAt.OnBoardAll));
            // An old station or a street stop: no parts known, taken as fitted (as before).
            Assert.That(FareChecks.At(LineFareCheck.Gates, StopFareEquipment.Unknown), Is.EqualTo(FareCheckAt.Gates));
            Assert.That(FareChecks.At(LineFareCheck.Validators, StopFareEquipment.Unknown), Is.EqualTo(FareCheckAt.Validators));
        }

        /// <summary>#1557: a drawn street stop checks at its validators, and only there.</summary>
        [Test]
        public void ADrawnStreetStopChecksAtItsValidators()
        {
            foreach (LineFareCheck line in new[] { LineFareCheck.Validators, LineFareCheck.Gates })
            {
                Assert.That(FareChecks.At(line, StopFareEquipment.AtStreetStop(line, true)), Is.EqualTo(FareCheckAt.Validators));
                Assert.That(FareChecks.At(line, StopFareEquipment.AtStreetStop(line, false)), Is.EqualTo(FareCheckAt.Unchecked));
                Assert.That(FareChecks.ModeAt(line, StopFareEquipment.AtStreetStop(line, false)), Is.EqualTo(StationFare.Validators), "a street stop never needs gates");
            }

            Assert.That(FareChecks.At(LineFareCheck.FrontDoor, StopFareEquipment.AtStreetStop(LineFareCheck.FrontDoor, false)), Is.EqualTo(FareCheckAt.OnBoardFront), "checked on board: nothing missing");
            Assert.That(FareChecks.At(LineFareCheck.Legacy, StopFareEquipment.AtStreetStop(LineFareCheck.Legacy, false)), Is.EqualTo(FareCheckAt.Legacy));
        }

        [Test]
        public void AStationsOwnSettingForALineWins()
        {
            StopFareEquipment here = new StopFareEquipment(false, true).WithOverride(StationFare.Validators);
            Assert.That(FareChecks.At(LineFareCheck.Gates, here), Is.EqualTo(FareCheckAt.Validators));
            Assert.That(FareChecks.At(LineFareCheck.Gates, StopFareEquipment.Unknown.WithOverride(StationFare.OnBoard)), Is.EqualTo(FareCheckAt.OnBoardAll));
            Assert.That(StopFareEquipment.Unknown.WithOverride(StationFare.Gates).Known, Is.False, "still unknown");
        }

        [Test]
        public void AStationNeedsThePartsOfEveryLineCheckingThere()
        {
            Assert.That(FareChecks.Needs(new[] { StationFare.Gates, StationFare.OnBoard }), Is.EqualTo((true, false)));
            Assert.That(FareChecks.Needs(new[] { StationFare.Validators, StationFare.Gates }), Is.EqualTo((true, true)));
            Assert.That(FareChecks.Needs(new[] { StationFare.OnBoard }), Is.EqualTo((false, false)));
        }

        // ---- evasion (#1512) ------------------------------------------------------------------------------

        [Test]
        public void GatesEvadeLeastAndOpenGatesAddTheBonus()
        {
            var r = new FareCheckRules();
            Assert.That(FareChecks.EvasionBp(FareCheckAt.Gates, r), Is.LessThan(FareChecks.EvasionBp(FareCheckAt.Validators, r)));
            Assert.That(FareChecks.EvasionBp(FareCheckAt.OnBoardFront, r), Is.LessThan(FareChecks.EvasionBp(FareCheckAt.OnBoardAll, r)));
            Assert.That(FareChecks.EvasionBp(FareCheckAt.GatesOpen, r), Is.EqualTo(r.EvasionGatesBp + StationStaffing.EvasionBonusBp));
            Assert.That(FareChecks.EvasionBp(FareCheckAt.Unchecked, r), Is.GreaterThan(FareChecks.EvasionBp(FareCheckAt.OnBoardAll, r)));
            Assert.That(FareChecks.LineEvasionBp(new[] { FareCheckAt.Gates, FareCheckAt.GatesOpen }, r), Is.EqualTo(r.EvasionGatesBp + StationStaffing.EvasionBonusBp / 2));
            Assert.That(FareChecks.LineEvasionBp(Array.Empty<FareCheckAt>(), r), Is.Zero);
            Assert.That(FareChecks.Collected(1_000, 1_000), Is.EqualTo(900));
            Assert.That(FareChecks.Collected(1_000, 0), Is.EqualTo(1_000));
            Assert.That(FareChecks.Collected(1_000, 10_000), Is.Zero);
        }

        // ---- boarding ---------------------------------------------------------------------------------------

        [Test]
        public void ABusPastTheDriverBoardsAsBeforeAndEveryDoorIsQuicker()
        {
            TransitVehicleType bus = Make(TransitMode.Bus, 2, false);
            Assert.That(bus.AllDoorBoarding, Is.False);
            float before = DwellModel.Seconds(bus, 4, 20, 0, default);
            float front = DwellModel.Seconds(bus, 4, 20, 0, new StopBoarding(false, false, fareCheck: FareCheckAt.OnBoardFront));
            float all = DwellModel.Seconds(bus, 4, 20, 0, new StopBoarding(false, false, fareCheck: FareCheckAt.OnBoardAll));
            float off = DwellModel.Seconds(bus, 4, 20, 0, new StopBoarding(false, false, fareCheck: FareCheckAt.Validators));
            Assert.That(front, Is.EqualTo(before).Within(Tolerance), "today's buses pay at the driver");
            Assert.That(all, Is.LessThan(front));
            Assert.That(off, Is.LessThan(all), "no validation at the door at all");
            Assert.That(off, Is.EqualTo(DwellModel.Seconds(bus, 4, 20, 0, new StopBoarding(false, true))).Within(Tolerance), "as a stop with its fares off board (#421)");
        }

        [Test]
        public void ATrainOffBoardBoardsAsBeforeAndOnBoardIsSlower()
        {
            TransitVehicleType tram = Make(TransitMode.Tram, 4, true);
            Assert.That(tram.AllDoorBoarding, Is.True);
            float before = DwellModel.Seconds(tram, 10, 30, 0, default);
            Assert.That(DwellModel.Seconds(tram, 10, 30, 0, new StopBoarding(false, false, fareCheck: FareCheckAt.Gates)), Is.EqualTo(before).Within(Tolerance));
            float all = DwellModel.Seconds(tram, 10, 30, 0, new StopBoarding(false, false, fareCheck: FareCheckAt.OnBoardAll));
            float front = DwellModel.Seconds(tram, 10, 30, 0, new StopBoarding(false, false, fareCheck: FareCheckAt.OnBoardFront));
            Assert.That(all, Is.GreaterThan(before), "a tap at the door's validator");
            Assert.That(front, Is.GreaterThan(all), "one queue at the front door");
            (float factor, bool everyDoor)? b = FareChecks.Boarding(FareCheckAt.OnBoardAll, true);
            Assert.That(b.Value.factor, Is.EqualTo(DwellModel.OnBoardAllDoorFactor / DwellModel.OffBoardFareFactor).Within(1e-5));
            Assert.That(FareChecks.Boarding(FareCheckAt.Legacy, true), Is.Null);
        }

        // ---- validators on board ----------------------------------------------------------------------------

        [Test]
        public void ValidatorsOnBoardArePricedPerDoorOrOneByTheDriver()
        {
            Assert.That(FareChecks.ValidatorsPerVehicle(LineFareCheck.FrontDoor, 3), Is.EqualTo(1));
            Assert.That(FareChecks.ValidatorsPerVehicle(LineFareCheck.AllDoors, 3), Is.EqualTo(3));
            Assert.That(FareChecks.ValidatorsPerVehicle(LineFareCheck.Gates, 3), Is.Zero);
            long one = StationPricing.PartCents(StationPartKeys.Validator, PartMeasure.One);
            Assert.That(one, Is.GreaterThan(0));
            Assert.That(FareChecks.ValidatorCents(LineFareCheck.AllDoors, 3), Is.EqualTo(3 * one));
            long yearly = FareChecks.ValidatorYearlyCents(LineFareCheck.AllDoors, 3);
            Assert.That(yearly, Is.EqualTo(3 * one / FareChecks.ValidatorLifeYears + StationPricing.PartUpkeepCentsPerYear(StationPartKeys.Validator, 3 * one)));
            Assert.That(FareChecks.ValidatorYearlyCents(LineFareCheck.Validators, 3), Is.Zero, "validators at the stop are the station's parts");
        }

        [Test]
        public void DriverlessVehiclesCannotBoardPastTheDriver()
        {
            TransitVehicleType robot = Make(TransitMode.Bus, 2, false, crew: 0);
            Assert.That(robot.Autonomous, Is.True);
            Assert.That(FareChecks.Refusal(LineFareCheck.FrontDoor, robot), Is.EqualTo(FareChecks.NoDriver));
            Assert.That(FareChecks.Refusal(LineFareCheck.AllDoors, robot), Is.Null);
            Assert.That(FareChecks.Refusal(LineFareCheck.Legacy, robot), Is.EqualTo(FareChecks.NotAMode));
            Assert.That(FareChecks.Refusal(LineFareCheck.Gates, Make(TransitMode.Freight, 1, true)), Is.EqualTo(FareChecks.NoRiders));
        }

        // ---- mixed fleets (#1577) ---------------------------------------------------------------------------

        [Test]
        public void ADriverlessVehicleOfAMixChecksAtEveryDoorAndADrivenOnePastTheDriver()
        {
            TransitVehicleType robot = Make(TransitMode.Bus, 2, false, crew: 0), bus = Make(TransitMode.Bus, 2, false);
            Assert.That(FareChecks.ForVehicle(LineFareCheck.FrontDoor, robot), Is.EqualTo(LineFareCheck.AllDoors));
            Assert.That(FareChecks.ForVehicle(LineFareCheck.FrontDoor, bus), Is.EqualTo(LineFareCheck.FrontDoor));
            Assert.That(FareChecks.ForVehicle(LineFareCheck.Gates, robot), Is.EqualTo(LineFareCheck.Gates), "only past the driver needs one");

            var front = new StopBoarding(false, false, fareCheck: FareCheckAt.OnBoardFront);
            var all = new StopBoarding(false, false, fareCheck: FareCheckAt.OnBoardAll);
            Assert.That(DwellModel.Seconds(robot, 4, 20, 0, front), Is.EqualTo(DwellModel.Seconds(robot, 4, 20, 0, all)).Within(Tolerance));
            Assert.That(DwellModel.Seconds(bus, 4, 20, 0, front), Is.GreaterThan(DwellModel.Seconds(bus, 4, 20, 0, all)));

            var rules = new FareCheckRules();
            var calls = new[] { FareCheckAt.OnBoardFront, FareCheckAt.OnBoardFront };
            Assert.That(FareChecks.LineEvasionBp(calls, new[] { bus, bus }, rules), Is.EqualTo(rules.EvasionFrontDoorBp));
            Assert.That(FareChecks.LineEvasionBp(calls, new[] { robot }, rules), Is.EqualTo(rules.EvasionAllDoorsBp));
            Assert.That(FareChecks.LineEvasionBp(calls, new[] { bus, robot }, rules), Is.EqualTo((rules.EvasionFrontDoorBp + rules.EvasionAllDoorsBp + 1) / 2));
            Assert.That(FareChecks.LineEvasionBp(new[] { FareCheckAt.Gates }, new[] { bus, robot }, rules), Is.EqualTo(rules.EvasionGatesBp));

            long one = FareChecks.ValidatorYearlyCents(LineFareCheck.FrontDoor, 2), two = FareChecks.ValidatorYearlyCents(LineFareCheck.AllDoors, 2);
            Assert.That(FareChecks.FleetValidatorYearlyCents(LineFareCheck.FrontDoor, new[] { bus, robot }), Is.EqualTo(one + two), "one by the driver, one at each door");
            Assert.That(FareChecks.FleetValidatorYearlyCents(LineFareCheck.Gates, new[] { bus, robot }), Is.Zero);
        }

        // ---- the planned stop (#1556) -----------------------------------------------------------------------

        [Test]
        public void TheTimetablesPlannedStopFollowsTheLinesCheck()
        {
            TransitVehicleType bus = Make(TransitMode.Bus, 2, false);
            var line = new LineGeometry { Mode = TransitMode.Bus, RoundKm = 10, DrivingSeconds = 1_800, Calls = 20, Termini = 2 };
            Timetable t = Timetable.UrbanDefault();
            double before = FleetEstimate.For(bus, line, t).CycleSeconds;
            line.Fare = LineFareCheck.FrontDoor;
            double front = FleetEstimate.For(bus, line, t).CycleSeconds;
            line.Fare = LineFareCheck.Validators;
            double off = FleetEstimate.For(bus, line, t).CycleSeconds;
            Assert.That(front, Is.EqualTo(before).Within(1e-3), "a bus's own figure is past the driver");
            Assert.That(off, Is.LessThan(front), "fares off board: shorter planned stops");
        }
    }
}
