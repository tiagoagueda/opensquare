using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>Airport fuel: stock, days of cover, supply by pipeline and road tanker, running out and siting (issue #1420 follow-up).</summary>
    public class AirportFuelTests
    {
        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AircraftDesign Atr => AircraftDesign.Derive(27.05, 27.17, 70, 0, 105, 1_300, 0, null);
        static AircraftDesign A320 => AircraftDesign.Derive(35.8, 37.57, 180, 0, 138, 2_100, 0, null);
        static AircraftDesign Wide => AircraftDesign.Derive(64.75, 66.8, 325, 20, 140, 2_800, 0, null);

        static AirportRunway Runway() => new AirportRunway(0f, 0f, 90f, 1_800, 45f, 20f, 20f);

        static Airport PresetAirport(string id)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            AirportRunway rw = Runway();
            rw = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
            return new Airport { TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
        }

        /// <summary>A plan with a runway and one fuel farm (500 m³) far from everything, bunded.</summary>
        static (Airport airport, AirportPart farm) Farm(int m3 = 600, int tanks = 3, bool bund = true)
        {
            Airport a = PresetAirport("regional");
            foreach (AirportPart p in a.Plan.Parts.Where(p => p.Kind == AirportPartKind.FuelFarm || p.Kind == AirportPartKind.FuelRack || p.Kind == AirportPartKind.FuelPipeline).ToList()) a.Plan.Remove(p.Id);
            AirportPart old = AirportTerminals.MainBuilding(a.Plan);
            var farm = new AirportPart { Kind = AirportPartKind.FuelFarm, Value = m3, Count = tanks, HeadingDeg = old.HeadingDeg };
            farm.Set(AirportPart.Bunded, bund);
            farm.Points.Add((old.At.x - 600f, old.At.z));
            a.Plan.Add(farm);
            return (a, farm);
        }

        static AirportPart Rack(Airport a, AirportPart farm, int tankers, int racks = 1)
        {
            var rack = new AirportPart { Kind = AirportPartKind.FuelRack, Value = tankers, Count = racks, HeadingDeg = farm.HeadingDeg };
            rack.Points.Add(farm.At);
            return a.Plan.Add(rack);
        }

        static AirportPart Pipe(Airport a, AirportPart farm, int m3PerHour = 0)
        {
            var pipe = new AirportPart { Kind = AirportPartKind.FuelPipeline, Value = m3PerHour };
            pipe.Points.Add(farm.At);
            pipe.Points.Add((farm.At.x - 3_000f, farm.At.z));
            return a.Plan.Add(pipe);
        }

        static List<AirportFinding> Findings(Airport a) => AirportReview.Check(a.Layout);

        // ---------------------------------------------------------------- the rules

        [Test]
        public void FuelRulesComeFromTheFuelSubTableAndRegionsOverrideThem()
        {
            var fields = new[] { new KeyValuePair<string, string>("fuel.days_preferred", "5"), new KeyValuePair<string, string>("fuel.tanker_m3", "30") };
            var regions = new[] { new AerodromeRegion("hot", new[] { "AE" }).Set("fuel.days_preferred", "10").Set("fuel.public_distance_m", "30.5") };
            AerodromeRules rules = AerodromeRules.Read(fields, regions);
            Assert.AreEqual(5, rules.FuelDaysPreferred);
            Assert.AreEqual(3, AerodromeRules.Default.FuelDaysPreferred);
            AerodromeRules.Set(rules, "ae");
            Assert.AreEqual(10, AerodromeRules.Current.FuelDaysPreferred);
            Assert.AreEqual(30.5, AerodromeRules.Current.FuelPublicDistanceM, 0.001);
            Assert.AreEqual(30, AerodromeRules.Current.FuelTankerM3);
            Assert.Throws<System.FormatException>(() => AerodromeRules.Read(new[] { new KeyValuePair<string, string>("fuel.nope", "1") }, null));
            Assert.Throws<System.FormatException>(() => AerodromeRules.Read(new[] { new KeyValuePair<string, string>("fuel.bund_share", "0.5") }, null));
        }

        // ---------------------------------------------------------------- siting

        [Test]
        public void AFarmWithoutABundIsRefusedAndOneWithFewTanksWarns()
        {
            (Airport a, AirportPart farm) = Farm(bund: false, tanks: 2);
            Rack(a, farm, 4);
            List<AirportFinding> found = Findings(a);
            Assert.That(found.Any(f => f.Level == FindingLevel.Refuse && f.PartId == farm.Id && f.English.Contains("bund")), found.ToString());
            Assert.That(found.Any(f => f.Level == FindingLevel.Warn && f.PartId == farm.Id && f.English.Contains("at least 3 tanks")));
            farm.Set(AirportPart.Bunded, true);
            farm.Count = 3;
            a.Invalidate();
            found = Findings(a);
            Assert.IsFalse(found.Any(f => f.PartId == farm.Id && (f.English.Contains("bund") || f.English.Contains("tanks"))));
            Assert.IsFalse(found.Any(f => f.Level == FindingLevel.Refuse && f.PartId == farm.Id));
        }

        [Test]
        public void AFarmByTheTerminalWarnsAndTheRulesDistanceDecidesIt()
        {
            (Airport a, AirportPart farm) = Farm();
            Rack(a, farm, 4);
            AirportPart t = AirportTerminals.MainBuilding(a.Plan);
            (float tw, float _) = AirportPartCatalog.Size(t);
            farm.Points[0] = (t.At.x - (tw * 0.5f + 47.5f + 60f), t.At.z);   // 60 m between the farm's edge and the terminal's
            a.Invalidate();
            Assert.IsTrue(Findings(a).Any(f => f.PartId == farm.Id && f.English.Contains("clear of the terminal")));
            var us = new AerodromeRules { FuelPublicDistanceM = 5 };
            Assert.IsFalse(AirportReview.Check(a.Layout, null, us).Any(f => f.PartId == farm.Id && f.English.Contains("clear of the terminal")));
        }

        [Test]
        public void AFarmOnTheStripIsRefusedAndOneBesideTheRunwayRisesThroughTheSurface()
        {
            (Airport a, AirportPart farm) = Farm();
            Rack(a, farm, 4);
            AirportRunway rw = a.Runway;
            rw.ToWorld(0f, 100f, out float x, out float z);   // 100 m off the runway's centre line: across the strip, 15 m tall
            farm.Points[0] = (x, z);
            a.Invalidate();
            Assert.IsTrue(AirportReview.Check(a.Layout).Any(f => f.Level == FindingLevel.Refuse && f.PartId == farm.Id));
        }

        [Test]
        public void SupplyThatReachesNoFarmWarns()
        {
            (Airport a, AirportPart farm) = Farm();
            Assert.IsTrue(Findings(a).Any(f => f.English.Contains("run dry")), "no supply at all");
            AirportPart pipe = Pipe(a, farm);
            Assert.IsFalse(Findings(a).Any(f => f.English.Contains("run dry")));
            pipe.Points[0] = (farm.At.x + 2_000f, farm.At.z);
            pipe.Points[1] = (farm.At.x + 5_000f, farm.At.z);
            a.Invalidate();
            Assert.IsTrue(Findings(a).Any(f => f.PartId == pipe.Id && f.English.Contains("does not reach")));
            AirportPart rack = Rack(a, farm, 0);
            Assert.IsTrue(Findings(a).Any(f => f.PartId == rack.Id && f.English.Contains("no road tankers")));
        }

        [Test]
        public void EveryPresetKeepsItsFuelFarmClearOfRefusalsAndSuppliesIt()
        {
            foreach (AirportPreset p in AirportPresets.All.Where(p => p.FuelFarmM3 > 0))
            {
                Airport a = PresetAirport(p.Id);
                List<AirportFinding> found = AirportReview.Check(a.Layout);
                Assert.IsFalse(found.Any(f => f.Level == FindingLevel.Refuse), p.Id + ": " + string.Join("; ", found));
                Assert.IsFalse(found.Any(f => f.English.Contains("run dry") || f.English.Contains("clear of the terminal") || f.English.Contains("bund") || f.English.Contains("tanks")), p.Id + ": " + string.Join("; ", found));
                Assert.Greater(AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Road, long.MinValue) + AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Pipeline, long.MinValue), 0, p.Id);
            }
        }

        // ---------------------------------------------------------------- stock and supply

        [Test]
        public void AFarmStartsPartFullAndTheTankHeldForSettlingIsNotUsable()
        {
            (Airport a, AirportPart farm) = Farm(m3: 600, tanks: 3);
            Assert.AreEqual(400_000, AirportFuel.CapacityL(a.Plan, long.MinValue), "two of three tanks");
            Assert.AreEqual(240_000, AirportFuel.StockL(a.Plan, long.MinValue), "60 % at the start");
            Assert.AreEqual(double.PositiveInfinity, AirportFuel.CoverDays(a.Plan, long.MinValue));
        }

        [Test]
        public void ARoadRackBringsTheFewerOfWhatItsRacksUnloadAndItsTankersCarry()
        {
            (Airport a, AirportPart farm) = Farm();
            Rack(a, farm, 2);
            Assert.AreEqual(2 * 4 * 36 * 1_000, AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Road, long.MinValue), "two tankers, four trips each");
            Rack(a, farm, 100);
            Assert.AreEqual((2 * 4 + 20) * 36 * 1_000, AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Road, long.MinValue), "the second rack is limited by its 20 unloads");
            Assert.AreEqual(0, AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Rail, long.MinValue), "no railway near the farm (AirportFuelRailTests)");
            a.Plan.Fuel.RailLitresPerDay = 70_000;   // as FuelMap.Link finds it (issue #1421)
            Assert.AreEqual(70_000, AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Rail, long.MinValue));
            Assert.AreEqual(0, AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Barge, long.MinValue));
        }

        [Test]
        public void ThePipelineFillsTheTanksNoFurtherThanTheyHoldAndABreakStopsIt()
        {
            (Airport a, AirportPart farm) = Farm(m3: 600, tanks: 3);
            Pipe(a, farm);   // 250 m³ an hour: 6 000 m³ a day, far over the 160 m³ of room
            AirportFuel.Step(a.Plan, 100);
            Assert.AreEqual(240_000, a.Plan.Fuel.StockL);
            AirportFuel.Step(a.Plan, 101);
            Assert.AreEqual(400_000, a.Plan.Fuel.StockL, "full");
            AirportFuel.Disrupt(a.Plan, FuelReceiptMode.Pipeline, 104);
            a.Plan.Fuel.StockL = 100_000;
            AirportFuel.Step(a.Plan, 103);
            Assert.AreEqual(100_000, a.Plan.Fuel.StockL, "the pipeline is down until day 104");
            AirportFuel.Step(a.Plan, 105);
            Assert.AreEqual(400_000, a.Plan.Fuel.StockL);
            Assert.Greater(a.Plan.Fuel.DeliveredPipelineL, 0);
        }

        [Test]
        public void RoadSupplyAloneKeepsUpWhenItCoversTheDemand()
        {
            (Airport a, AirportPart farm) = Farm(m3: 3_000, tanks: 3);
            Rack(a, farm, 4);   // 576 m³ a day
            AirportFuel.Step(a.Plan, 10);
            long before = a.Plan.Fuel.StockL;
            AirportFuel.Draw(a.Plan, 10, 500_000);
            AirportFuel.Step(a.Plan, 11);
            Assert.AreEqual(before - 500_000 + 576_000, a.Plan.Fuel.StockL);
            Assert.AreEqual(500_000, a.Plan.Fuel.DemandAvgL, "the first day is the average");
        }

        // ---------------------------------------------------------------- days of cover and running out

        [Test]
        public void CoverIsStockOverTheAveragesDemandAndLowCoverWarnsThenTheAirlinesBringTheirOwn()
        {
            (Airport a, AirportPart farm) = Farm(m3: 3_000, tanks: 3);   // 2 000 m³ usable
            Rack(a, farm, 4);
            AirportFuel.Step(a.Plan, 10);
            a.Plan.Fuel.StockL = 1_000_000;
            a.Plan.Fuel.DemandAvgL = 400_000;
            Assert.AreEqual(2.5, AirportFuel.CoverDays(a.Plan, 10), 1e-9);
            Assert.AreEqual(FuelLevel.Plenty, AirportFuel.LevelOf(a.Plan, 10));
            Assert.IsFalse(Findings(a).Any(f => f.English.Contains("days of fuel")), "above two days");
            a.Plan.Fuel.StockL = 600_000;
            Assert.AreEqual(FuelLevel.Low, AirportFuel.LevelOf(a.Plan, 10));
            Assert.IsTrue(Findings(a).Any(f => f.English.Contains("Less than 2 days")));
            a.Plan.Fuel.StockL = 300_000;
            Assert.AreEqual(FuelLevel.OwnFuel, AirportFuel.LevelOf(a.Plan, 10));
            Assert.AreEqual(0, AirportFuel.Draw(a.Plan, 10, 7_000), "the airlines bring their own");
            Assert.AreEqual(300_000, a.Plan.Fuel.StockL);
            Assert.AreEqual(1, a.Plan.Fuel.OwnFuelLandings);
        }

        [Test]
        public void WithTheTanksEmptyLongHaulFlightsGoFirstThenMediumHaul()
        {
            (Airport a, AirportPart farm) = Farm();
            Assert.IsTrue(AirportFuel.Admits(a.Plan, Wide, long.MinValue), "stock in the tanks");
            AirportFuel.Step(a.Plan, 10);
            a.Plan.Fuel.StockL = 0;
            Assert.AreEqual(FuelLevel.Empty, AirportFuel.LevelOf(a.Plan, 10));
            Assert.IsFalse(AirportFuel.Admits(a.Plan, Wide, 10), "long-haul");
            Assert.IsTrue(AirportFuel.Admits(a.Plan, A320, 10));
            Assert.IsTrue(AirportFuel.Admits(a.Plan, Atr, 10));
            for (long d = 11; d <= 13; d++) AirportFuel.Step(a.Plan, d);
            Assert.AreEqual(3, a.Plan.Fuel.DryDays);
            Assert.IsFalse(AirportFuel.Admits(a.Plan, A320, 13), "medium-haul after three dry days");
            Assert.IsTrue(AirportFuel.Admits(a.Plan, Atr, 13), "turboprops fly round trip");
            Rack(a, farm, 4);
            AirportFuel.Step(a.Plan, 14);
            Assert.AreEqual(0, a.Plan.Fuel.DryDays);
            Assert.IsTrue(AirportFuel.Admits(a.Plan, Wide, 14));
        }

        [Test]
        public void NoFarmMeansNoLimit()
        {
            Airport a = PresetAirport("ga-airfield");
            Assert.IsFalse(AirportFuel.HasFarm(a.Plan, long.MinValue));
            Assert.IsTrue(AirportFuel.Admits(a.Plan, Wide, long.MinValue));
            Assert.AreEqual(5_000, AirportFuel.Draw(a.Plan, long.MinValue, 5_000));
            Assert.AreEqual(FuelLevel.Plenty, AirportFuel.LevelOf(a.Plan, long.MinValue));
        }

        [Test]
        public void ALandingDrawsTheStockAndOnlyWhatTheFarmGaveIsSold()
        {
            Airport a = PresetAirport("regional");
            var book = new AirportBook();
            book.Add(a);
            AircraftType t = new AircraftType { FullId = "narrow", Wingspan = 35.8, Length = 37.6, Seats = 180 };
            long start = AirportFuel.StockL(a.Plan, long.MinValue);
            (long bought, long sold) = AirportCharges.BookFuel(a, null, t, AirportCharges.OneFlight);
            Assert.Greater(bought, 0);
            Assert.AreEqual(start - AirportFuel.StockL(a.Plan, long.MinValue), System.Math.Round(Turnaround.FuelUplift(t.Design, AerodromeRules.Current)), 1);
            a.Plan.Fuel.StockL = 0;
            Assert.AreEqual((0L, 0L), AirportCharges.BookFuel(a, null, t, AirportCharges.OneFlight), "an empty farm sells nothing");
        }

        [Test]
        public void TheBookStepsEachAirportsFuelWhenTheDayChanges()
        {
            Airport a = PresetAirport("regional");
            var book = new AirportBook();
            book.Add(a);
            book.Advance(200);
            Assert.AreEqual(200, a.Plan.Fuel.Day);
            AirportFuel.Draw(a.Plan, 200, 90_000);
            book.Advance(201);
            Assert.AreEqual(90_000, a.Plan.Fuel.DemandAvgL);
        }

        // ---------------------------------------------------------------- the save

        [Test]
        public void TheFuelStateIsSavedWithThePlan()
        {
            (Airport a, AirportPart farm) = Farm();
            Rack(a, farm, 3);
            AirportFuel.Step(a.Plan, 50);
            AirportFuel.Draw(a.Plan, 50, 12_345);
            AirportFuel.Disrupt(a.Plan, FuelReceiptMode.Road, 60);
            a.Plan.Fuel.DryDays = 2;
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) a.Plan.Write(w);
            ms.Position = 0;
            AirportPlan back = AirportPlan.Read(new BinaryReader(ms));
            Assert.AreEqual(a.Plan.Fuel.StockL, back.Fuel.StockL);
            Assert.AreEqual(12_345, back.Fuel.DemandTodayL);
            Assert.AreEqual(60, back.Fuel.RoadDownUntil);
            Assert.AreEqual(2, back.Fuel.DryDays);
            Assert.AreEqual(50, back.Fuel.Day);
            Assert.AreEqual(a.Plan.Parts.Count, back.Parts.Count);
            Assert.AreEqual(AirportPartKind.FuelRack, back.Parts.Last().Kind);
        }

        [Test]
        public void AnOlderPlanWithoutFuelLoadsAndItsFarmsCountAsBunded()
        {
            (Airport a, AirportPart farm) = Farm(bund: false);
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) a.Plan.Write(w);
            var state = new MemoryStream();
            using (var w = new BinaryWriter(state, System.Text.Encoding.UTF8, true)) new AirportFuelState().Write(w);
            // Format 1 had neither the fuel state nor (formats 3, #1417, and 4, #1421) the ground handling and cargo blocks after it.
            byte[] v1 = ms.ToArray().Take((int)(ms.Length - state.Length - a.Plan.HandlingBlockBytes() - a.Plan.CargoBlockBytes())).ToArray();
            v1[0] = 1;   // format 1: the int at the start
            AirportPlan old = AirportPlan.Read(new BinaryReader(new MemoryStream(v1)));
            Assert.AreEqual(-1, old.Fuel.StockL);
            Assert.IsTrue(old.Find(farm.Id).Has(AirportPart.Bunded));
            Assert.AreEqual(a.Plan.Parts.Count, old.Parts.Count);
        }

        [Test]
        public void AFarmsTanksBeyondThreeGrowItsSiteAndAreDrawnAsTankPieces()
        {
            (Airport a, AirportPart farm) = Farm(m3: 21_000, tanks: 7);
            Assert.AreEqual((95f, 100f), AirportPartCatalog.Size(farm));
            Rack(a, farm, 4);
            int tanks = a.WholeLayout.Pieces.Count(p => p.Kind == AirportPieceKind.FuelTank && p.PartId == farm.Id);
            Assert.AreEqual(4, tanks);
            Assert.AreEqual(1, a.WholeLayout.Pieces.Count(p => p.Kind == AirportPieceKind.FuelFarm && p.PartId == farm.Id));
        }
    }
}
