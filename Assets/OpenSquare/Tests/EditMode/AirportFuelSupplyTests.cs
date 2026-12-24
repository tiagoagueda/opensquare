using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;

namespace OpenSquare.Tests
{
    /// <summary>The airports' fuel in a running game: disruptions and notices (issue #1440), sources on the map, driven road tankers and what stands round a farm (issue #1442).</summary>
    public class AirportFuelSupplyTests
    {
        const uint Seed = 20_261_223;

        /// <summary>A day of 3 600 ticks: two minutes of movement, as at the default pace.</summary>
        const long MsPerTick = 24_000;

        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AerodromeRules Rules(params (string key, string value)[] fields) =>
            AerodromeRules.Read(fields.Select(f => new KeyValuePair<string, string>("fuel." + f.key, f.value)).ToArray(), null);

        /// <summary>Rules under which nothing happens by chance.</summary>
        static AerodromeRules Calm => Rules(("strikes_per_year", "0"), ("pipeline_breaks_per_year", "0"));

        /// <summary>An airport with one fuel farm and no supply, in a book.</summary>
        static (AirportBook book, Airport airport, AirportPart farm) Farm(int m3 = 3_000, AirportBook into = null)
        {
            AirportPreset preset = AirportPresets.Find("regional");
            var runway = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(preset, 0), 45f, 20f, 20f);
            var a = new Airport { TypeId = preset.TypeId, Runway = runway, Side = 1, Plan = AirportPresets.Build(preset, runway, 1) };
            foreach (AirportPart p in a.Plan.Parts.Where(p => p.Kind == AirportPartKind.FuelFarm || p.Kind == AirportPartKind.FuelRack || p.Kind == AirportPartKind.FuelPipeline).ToList()) a.Plan.Remove(p.Id);
            AirportPart building = AirportTerminals.MainBuilding(a.Plan);
            var farm = new AirportPart { Kind = AirportPartKind.FuelFarm, Value = m3, Count = 3, HeadingDeg = building.HeadingDeg };
            farm.Set(AirportPart.Bunded, true);
            farm.Points.Add((building.At.x - 600f, building.At.z));
            farm = a.Plan.Add(farm);
            AirportBook book = into ?? new AirportBook();
            book.Add(a);
            return (book, a, farm);
        }

        static AirportPart Rack(Airport a, AirportPart farm, int tankers = 4, int bays = 1)
        {
            var rack = new AirportPart { Kind = AirportPartKind.FuelRack, Value = tankers, Count = bays, HeadingDeg = farm.HeadingDeg };
            rack.Points.Add(farm.At);
            return a.Plan.Add(rack);
        }

        static AirportPart Pipe(Airport a, AirportPart farm)
        {
            var pipe = new AirportPart { Kind = AirportPartKind.FuelPipeline };
            pipe.Points.Add(farm.At);
            pipe.Points.Add((farm.At.x - 3_000f, farm.At.z));
            return a.Plan.Add(pipe);
        }

        static MapPoint End(AirportPart pipe, int dx = 0, int dz = 0) => new MapPoint((int)System.Math.Round(pipe.Points[1].x) + dx, (int)System.Math.Round(pipe.Points[1].z) + dz);

        static FuelLink LinkOf(FuelMap map, Airport a, AirportPart pipe, long day = 10, AerodromeRules rules = null)
        {
            map.Link(a.Plan, day, rules ?? Calm);
            return a.Plan.Fuel.Links[pipe.Id];
        }

        // ---------------------------------------------------------------- the rules

        [Test]
        public void ARegionSetsItsOwnStrikesAndBreaks()
        {
            var regions = new[] { new AerodromeRegion("calm", new[] { "JP" }).Set("fuel.strikes_per_year", "0").Set("fuel.pipeline_break_days_max", "4") };
            AerodromeRules rules = AerodromeRules.Read(new[] { new KeyValuePair<string, string>("fuel.strikes_per_year", "2") }, regions);
            AerodromeRules.Set(rules, "jp");
            Assert.AreEqual(0, AerodromeRules.Current.FuelStrikesPerYear);
            Assert.AreEqual(4, AerodromeRules.Current.FuelPipelineBreakDaysMax);
            AerodromeRules.Set(rules, "pt");
            Assert.AreEqual(2, AerodromeRules.Current.FuelStrikesPerYear);
            foreach (string key in new[] { "assumed_supplier_pct", "rack_unload_min", "road_distance_m", "strike_days_min", "strike_days_max", "pipeline_breaks_per_year", "pipeline_break_days_min" })
            {
                CollectionAssert.Contains(AerodromeRules.FuelKeys, key);
                Assert.DoesNotThrow(() => Rules((key, "5")), key);
            }

            Assert.Throws<System.FormatException>(() => Rules(("assumed_supplier_pct", "101")));
        }

        // ---------------------------------------------------------------- disruptions

        [Test]
        public void TheDrawsAreTheSameEveryTimeAndKeepToTheirRateAndLength()
        {
            AerodromeRules r = Rules(("strikes_per_year", "4"), ("strike_days_min", "2"), ("strike_days_max", "5"), ("pipeline_breaks_per_year", "4"));
            const int years = 500;
            int strikes = 0, breaks = 0, same = 0, otherSeed = 0;
            var lengths = new HashSet<int>();
            for (long d = 0; d < years * 365L; d++)
            {
                int days = FuelDisruptions.StrikeDays(Seed, d, r);
                Assert.AreEqual(days, FuelDisruptions.StrikeDays(Seed, d, r));
                if (days > 0)
                {
                    strikes++;
                    lengths.Add(days);
                    if (FuelDisruptions.StrikeDays(Seed + 1, d, r) > 0) otherSeed++;
                }

                if (FuelDisruptions.BreakDays(Seed, d, 1, r) <= 0) continue;
                breaks++;
                if (FuelDisruptions.BreakDays(Seed, d, 2, r) > 0) same++;
            }

            Assert.AreEqual(4.0, strikes / (double)years, 0.4);
            Assert.AreEqual(4.0, breaks / (double)years, 0.4);
            CollectionAssert.AreEquivalent(new[] { 2, 3, 4, 5 }, lengths);
            Assert.Less(same, breaks / 10, "each airport's pipeline breaks on its own days");
            Assert.Less(otherSeed, strikes / 10, "another world has other strikes");
            Assert.AreEqual(0, FuelDisruptions.StrikeDays(Seed, 5, Calm));
        }

        [Test]
        public void AStrikeStopsTheRoadTankersOfEveryAirportAndIsTold()
        {
            AerodromeRules r = Rules(("strikes_per_year", "365"), ("strike_days_min", "3"), ("strike_days_max", "3"), ("pipeline_breaks_per_year", "0"));
            (AirportBook book, Airport a, AirportPart fa) = Farm();
            (_, Airport b, AirportPart fb) = Farm(into: book);
            (_, Airport none, _) = Farm(into: book);
            Rack(a, fa);
            Rack(b, fb);
            var supply = new AirportFuelSupply();
            foreach (Airport x in new[] { a, b, none })
            {
                supply.StepTo(x, 10, Seed, new FuelMap(), 0, MsPerTick, r);
                supply.StepTo(x, 11, Seed, new FuelMap(), 0, MsPerTick, r);
            }

            Assert.AreEqual(13, a.Plan.Fuel.RoadDownUntil, "three days, the first is day 11");
            Assert.AreEqual(13, b.Plan.Fuel.RoadDownUntil);
            Assert.IsFalse(AirportFuel.IsDown(none.Plan, FuelReceiptMode.Road, 11), "no rack, no strike");
            Assert.AreEqual(0, supply.Tankers.Trips.Count);
            List<FuelNotice> told = supply.TakeNotices();
            CollectionAssert.AreEqual(new[] { a.Number, b.Number }, told.Select(n => n.Airport));
            Assert.IsTrue(told.All(n => n.Kind == FuelNoticeKind.Strike && n.Days == 3));
            Assert.AreEqual(0, supply.TakeNotices().Count, "told once");
        }

        [Test]
        public void ADisruptionSetOffByHandEndsByItselfOrByHandAndBothAreTold()
        {
            (_, Airport a, AirportPart farm) = Farm();
            Pipe(a, farm);
            var supply = new AirportFuelSupply();
            supply.StepTo(a, 10, Seed, null, 0, MsPerTick, Calm);
            supply.Disrupt(a, FuelReceiptMode.Pipeline, 10, 2);
            Assert.IsTrue(AirportFuel.IsDown(a.Plan, FuelReceiptMode.Pipeline, 11));
            Assert.AreEqual(FuelNoticeKind.PipelineBreak, supply.TakeNotices().Single().Kind);
            long stock = a.Plan.Fuel.StockL;
            supply.StepTo(a, 11, Seed, null, 0, MsPerTick, Calm);
            Assert.AreEqual(stock, a.Plan.Fuel.StockL);
            Assert.AreEqual(0, supply.TakeNotices().Count);
            supply.StepTo(a, 12, Seed, null, 0, MsPerTick, Calm);
            Assert.AreEqual(stock, a.Plan.Fuel.StockL, "day 10's fuel had come before it broke: two more days are missed");
            Assert.AreEqual(0, supply.TakeNotices().Count);
            supply.StepTo(a, 13, Seed, null, 0, MsPerTick, Calm);
            Assert.Greater(a.Plan.Fuel.StockL, stock);
            Assert.AreEqual(FuelNoticeKind.PipelineBack, supply.TakeNotices().Single().Kind);

            supply.Disrupt(a, FuelReceiptMode.Pipeline, 13, 1);
            a.Plan.Fuel.StockL = 0;
            supply.StepTo(a, 14, Seed, null, 0, MsPerTick, Calm);
            Assert.AreEqual(0, a.Plan.Fuel.StockL, "a break of one day is felt");
            supply.StepTo(a, 15, Seed, null, 0, MsPerTick, Calm);
            Assert.Greater(a.Plan.Fuel.StockL, 0);
            supply.TakeNotices();

            supply.Disrupt(a, FuelReceiptMode.Pipeline, 15, 30);
            supply.Disrupt(a, FuelReceiptMode.Pipeline, 15, 0);
            Assert.IsFalse(AirportFuel.IsDown(a.Plan, FuelReceiptMode.Pipeline, 16));
            CollectionAssert.AreEqual(new[] { FuelNoticeKind.PipelineBreak, FuelNoticeKind.PipelineBack }, supply.TakeNotices().Select(n => n.Kind));
            supply.Disrupt(a, FuelReceiptMode.Pipeline, 15, 0);
            Assert.AreEqual(0, supply.TakeNotices().Count, "nothing to end");
        }

        [Test]
        public void AnAirportStillBeingBuiltHasNoStrikesAndNoTankers()
        {
            AerodromeRules r = Rules(("strikes_per_year", "365"), ("pipeline_breaks_per_year", "0"));
            (_, Airport a, AirportPart farm) = Farm();
            Rack(a, farm);
            a.OpensDay = 20;
            var supply = new AirportFuelSupply();
            supply.StepTo(a, 10, Seed, null, 0, MsPerTick, r);
            a.Plan.Fuel.StockL = 0;
            supply.StepTo(a, 19, Seed, null, 0, MsPerTick, r);
            Assert.AreEqual(0, supply.TakeNotices().Count);
            Assert.AreEqual(0, supply.Tankers.Trips.Count);
            supply.StepTo(a, 20, Seed, null, 0, MsPerTick, r);
            Assert.AreEqual(FuelNoticeKind.Strike, supply.TakeNotices().Single().Kind);
        }

        // ---------------------------------------------------------------- the low-stock notice

        [Test]
        public void EachLevelOfLowCoverIsToldOnceUntilThereIsPlentyAgain()
        {
            (AirportBook book, Airport a, _) = Farm();
            book.Advance(10);
            var supply = new AirportFuelSupply();
            a.Plan.Fuel.DemandAvgL = 100_000;
            void At(long litres, params FuelNoticeKind[] kinds)
            {
                a.Plan.Fuel.StockL = litres;
                supply.Watch(book, Calm);
                supply.Watch(book, Calm);
                CollectionAssert.AreEqual(kinds, supply.TakeNotices().Select(n => n.Kind), litres + " L");
            }

            At(1_000_000);
            At(150_000, FuelNoticeKind.Low);
            At(210_000);
            At(150_000);   // hovering round the limit: not told again
            At(50_000, FuelNoticeKind.OwnFuel);
            At(0, FuelNoticeKind.Empty);
            At(50_000);
            At(300_000);
            At(150_000, FuelNoticeKind.Low);
        }

        // ---------------------------------------------------------------- the pipeline's source

        [Test]
        public void APipelineToNowhereBringsNothingUnlessTheRulesAssumeASupplier()
        {
            (_, Airport a, AirportPart farm) = Farm();
            AirportPart pipe = Pipe(a, farm);
            Assert.IsNull(AirportFuel.OpenEnd(a.Plan, pipe), "the map was not looked at yet");
            FuelLink link = LinkOf(new FuelMap(), a, pipe);
            Assert.AreEqual(FuelSourceKind.Assumed, link.Kind);
            Assert.AreEqual(0, link.LitresPerDay);
            Assert.AreEqual(0, AirportFuel.ReceiptLitresPerDay(a.Plan, FuelReceiptMode.Pipeline, 10));
            StringAssert.Contains("no fuel", AirportFuel.OpenEnd(a.Plan, pipe));
            Assert.IsTrue(AirportReview.Check(a.Layout).Any(f => f.PartId == pipe.Id && f.Level == FindingLevel.Warn));
            AerodromeRules quarter = Rules(("assumed_supplier_pct", "25"));
            Assert.AreEqual(1_500_000, LinkOf(new FuelMap(), a, pipe, rules: quarter).LitresPerDay, "a quarter of 250 m³ an hour");
            StringAssert.Contains("sends little", AirportFuel.OpenEnd(a.Plan, pipe, quarter));
        }

        [Test]
        public void APipelineConnectsToADepotARefineryOrTheMapsEdge()
        {
            (_, Airport a, AirportPart farm) = Farm();
            AirportPart pipe = Pipe(a, farm);
            var map = new FuelMap();
            map.Sources.Add(new FuelSource { Kind = FuelSourceKind.Refinery, At = End(pipe, 100), LitresPerDay = 2_000_000 });
            FuelLink link = LinkOf(map, a, pipe);
            Assert.AreEqual((FuelSourceKind.Refinery, 2_000_000L, 0), (link.Kind, link.LitresPerDay, link.Source));
            Assert.IsNull(AirportFuel.OpenEnd(a.Plan, pipe));

            map.Sources.Add(new FuelSource { Kind = FuelSourceKind.Depot, At = End(pipe, -100) });
            link = LinkOf(map, a, pipe);
            Assert.AreEqual((FuelSourceKind.Depot, 6_000_000L), (link.Kind, link.LitresPerDay), "the one that gives most");

            var far = new FuelMap();
            far.Sources.Add(new FuelSource { Kind = FuelSourceKind.Depot, At = End(pipe, 0, OilPipelines.ReachM + 10) });
            Assert.AreEqual(FuelSourceKind.Assumed, LinkOf(far, a, pipe).Kind, "out of reach");

            var edge = new FuelMap { Pipes = new OilPipelines() };
            MapPoint end = End(pipe);
            edge.Pipes.SetBounds(new MapPoint(end.X - 20, end.Z - 9_000), new MapPoint(end.X + 20_000, end.Z + 9_000));
            link = LinkOf(edge, a, pipe);
            Assert.AreEqual((FuelSourceKind.MapEdge, 6_000_000L), (link.Kind, link.LitresPerDay));
        }

        [Test]
        public void ThePipeNetworkBringsWhatIsOnItAndCarriesIt()
        {
            (_, Airport a, AirportPart farm) = Farm(m3: 30_000);
            AirportPart pipe = Pipe(a, farm);
            var map = new FuelMap { Pipes = new OilPipelines() };
            Assert.IsNotNull(map.Pipes.Build("oil.products_250", End(pipe, 50), End(pipe, 50, 5_000), 1, out string reason), reason);
            Assert.AreEqual(FuelSourceKind.DryNetwork, LinkOf(map, a, pipe).Kind);
            Assert.IsNotNull(AirportFuel.OpenEnd(a.Plan, pipe));

            var refinery = new FuelSource { Kind = FuelSourceKind.Refinery, At = End(pipe, 50, 5_100), LitresPerDay = 3_000_000 };
            map.Sources.Add(refinery);
            FuelLink link = LinkOf(map, a, pipe);
            Assert.AreEqual((FuelSourceKind.PipeNetwork, 3_000_000L), (link.Kind, link.LitresPerDay));

            var supply = new AirportFuelSupply();
            supply.StepTo(a, 9, Seed, map, 0, MsPerTick, Calm);
            a.Plan.Fuel.StockL = 0;
            supply.StepTo(a, 10, Seed, map, 0, MsPerTick, Calm);
            Assert.AreEqual(3_000_000, a.Plan.Fuel.DeliveredPipelineL);
            Assert.AreEqual(2_400_000, map.Pipes.UsedKg(link.Network, 10), "0.8 kg a litre, on the city's network");
            Assert.AreEqual(0, refinery.LeftL(10));
            Assert.AreEqual(3_000_000, refinery.LeftL(11));

            // What others moved through the network today leaves less room.
            map.Sources.Add(new FuelSource { Kind = FuelSourceKind.Depot, At = End(pipe, 50, 5_100) });
            map.Pipes.Carry(link.Network, 3_000_000, 11);
            Assert.AreEqual(2_500_000, LinkOf(map, a, pipe, 11).LitresPerDay, "2 000 t left of 5 000 t");
        }

        [Test]
        public void TwoPipelinesShareARefinery()
        {
            (AirportBook book, Airport a, AirportPart farm) = Farm(m3: 30_000);
            AirportPart one = Pipe(a, farm), two = Pipe(a, farm);
            (_, Airport b, AirportPart fb) = Farm(m3: 30_000, into: book);
            AirportPart third = Pipe(b, fb);
            var map = new FuelMap();
            map.Sources.Add(new FuelSource { Kind = FuelSourceKind.Refinery, At = End(one), LitresPerDay = 8_000_000 });
            AerodromeRules r = Rules(("assumed_supplier_pct", "0"), ("pipeline_breaks_per_year", "0"));
            map.Link(a.Plan, 10, r);
            Assert.AreEqual(6_000_000, a.Plan.Fuel.Links[one.Id].LitresPerDay);
            Assert.AreEqual(2_000_000, a.Plan.Fuel.Links[two.Id].LitresPerDay);
            map.Carry(a.Plan, 7_000_000, 10);
            Assert.AreEqual(1_000_000, LinkOf(map, b, third, 10, r).LitresPerDay, "the other airport gets the rest of the day's fuel");
        }

        [Test]
        public void ARefineryReachedStraightAndOverTheNetworkGivesItsFuelOnce()
        {
            (_, Airport a, AirportPart farm) = Farm(m3: 30_000);
            AirportPart straight = Pipe(a, farm), over = Pipe(a, farm);
            over.Points[1] = (over.Points[1].x, over.Points[1].z + 5_000f);
            var map = new FuelMap { Pipes = new OilPipelines() };
            Assert.IsNotNull(map.Pipes.Build("oil.products_250", End(straight, -200), End(over, 50), 1, out string reason), reason);
            // At the straight one's end, and within reach of the network, whose room is 6 250 m³ a day.
            var refinery = new FuelSource { Kind = FuelSourceKind.Refinery, At = End(straight), LitresPerDay = 3_000_000 };
            map.Sources.Add(refinery);
            AerodromeRules r = Rules(("assumed_supplier_pct", "0"), ("pipeline_breaks_per_year", "0"));
            map.Link(a.Plan, 10, r);
            Assert.AreEqual(FuelSourceKind.PipeNetwork, a.Plan.Fuel.Links[over.Id].Kind);
            Assert.AreEqual(3_000_000, a.Plan.Fuel.Links[straight.Id].LitresPerDay);
            Assert.AreEqual(0, a.Plan.Fuel.Links[over.Id].LitresPerDay, "it has given all it makes to the first");
        }

        [Test]
        public void APipelineAtNoFarmTakesNothingFromTheOthersSource()
        {
            (_, Airport a, AirportPart farm) = Farm(m3: 30_000);
            var stray = new AirportPart { Kind = AirportPartKind.FuelPipeline };
            stray.Points.Add((farm.At.x - 3_000f, farm.At.z - 2_000f));
            stray.Points.Add((farm.At.x - 3_000f, farm.At.z));
            stray = a.Plan.Add(stray);
            AirportPart pipe = Pipe(a, farm);
            var map = new FuelMap();
            var refinery = new FuelSource { Kind = FuelSourceKind.Refinery, At = End(pipe), LitresPerDay = 3_000_000 };
            map.Sources.Add(refinery);
            AerodromeRules r = Rules(("assumed_supplier_pct", "0"), ("pipeline_breaks_per_year", "0"));
            var supply = new AirportFuelSupply();
            supply.StepTo(a, 9, Seed, map, 0, MsPerTick, r);
            a.Plan.Fuel.StockL = 0;
            supply.StepTo(a, 10, Seed, map, 0, MsPerTick, r);
            Assert.AreEqual(3_000_000, a.Plan.Fuel.DeliveredPipelineL);
            Assert.AreEqual(0, refinery.LeftL(10));
        }

        // ---------------------------------------------------------------- road tankers

        sealed class Roads : IFuelRoads
        {
            public readonly List<(float x, float z)> To = new List<(float x, float z)>();
            public bool Any = true;

            public int Drive(float fromX, float fromZ, float toX, float toZ, ulong tick)
            {
                if (!Any) return -1;
                To.Add((toX, toZ));
                return To.Count - 1;
            }
        }

        /// <summary>An airport with a rack whose tankers were sent on day 11 at tick 0, the tanks empty, a depot at 2 km.</summary>
        static (AirportBook book, Airport airport, AirportPart rack, AirportFuelSupply supply, FuelMap map) Sent()
        {
            (AirportBook book, Airport a, AirportPart farm) = Farm();
            AirportPart rack = Rack(a, farm);
            var map = new FuelMap();
            map.RoadsIn.Add(new MapPoint(0, 0));
            map.Sources.Add(new FuelSource { Kind = FuelSourceKind.Depot, At = new MapPoint((int)rack.At.x, (int)rack.At.z + 2_000) });
            var supply = new AirportFuelSupply();
            book.FuelDay = (x, day) => supply.StepTo(x, day, Seed, map, 0, MsPerTick, Calm);
            book.Advance(10);
            a.Plan.Fuel.StockL = 0;
            book.Advance(11);
            return (book, a, rack, supply, map);
        }

        [Test]
        public void RoadTankersDriveToTheRackAndTheFuelComesWhenTheyUnload()
        {
            (AirportBook book, Airport a, AirportPart rack, AirportFuelSupply supply, FuelMap map) = Sent();
            Assert.AreEqual(576_000, supply.Tankers.OnTheWayL(a.Number), "four tankers, four trips, 36 m³ each");
            Assert.AreEqual(0, a.Plan.Fuel.StockL, "nothing comes before they do");
            Assert.IsTrue(supply.Tankers.Trips.All(t => t.FromZ == map.Sources[0].At.Z && t.ToX == rack.At.x));
            var roads = new Roads();
            ulong tick = 0;
            for (; tick < 3_600; tick++) supply.Tankers.Update(tick, MsPerTick, book, roads, Calm);
            Assert.AreEqual(0, a.Plan.Fuel.StockL, "all stuck in a jam");
            Assert.Greater(roads.To.Count, 0);
            Assert.LessOrEqual(roads.To.Count, 8, "at most twice the fleet on the roads at once");
            int driving = roads.To.Count;
            for (int i = 0; i < driving; i++) supply.Tankers.DriveEnded(i, tick);
            for (ulong end = tick + 10_000; tick < end; tick++) supply.Tankers.Update(tick, MsPerTick, book, roads, Calm);
            Assert.AreEqual(576_000, a.Plan.Fuel.StockL);
            Assert.AreEqual(576_000, a.Plan.Fuel.DeliveredRoadL);
            Assert.AreEqual(0, supply.Tankers.Trips.Count);
            Assert.AreEqual(driving, roads.To.Count(t => t.z == map.Sources[0].At.Z), "they drive back empty");
        }

        [Test]
        public void WithoutARoadOrWhenTheTrafficLosesThemTheFuelStillComes()
        {
            (AirportBook book, Airport a, _, AirportFuelSupply supply, _) = Sent();
            for (ulong t = 0; t < 20_000; t++) supply.Tankers.Update(t, MsPerTick, book, new Roads { Any = false }, Calm);
            Assert.AreEqual(576_000, a.Plan.Fuel.StockL);

            (book, a, _, supply, _) = Sent();
            var roads = new Roads();
            supply.Tankers.Update(0, MsPerTick, book, roads, Calm);
            Assert.IsTrue(supply.Tankers.Drives(0));
            supply.Tankers.LoseAgents(null, 1);
            Assert.IsFalse(supply.Tankers.Drives(0));
            for (ulong t = 1; t < 20_000; t++) supply.Tankers.Update(t, MsPerTick, book, null, Calm);
            Assert.AreEqual(576_000, a.Plan.Fuel.StockL);
        }

        [Test]
        public void TankersSendNoMoreThanTheTanksHold()
        {
            (AirportBook book, Airport a, _, AirportFuelSupply supply, _) = Sent();
            // 2 000 m³ usable: sent day after day, never more under way than there is room for.
            for (long d = 12; d < 30; d++) book.Advance(d);
            Assert.LessOrEqual(supply.Tankers.OnTheWayL(a.Number), AirportFuel.CapacityL(a.Plan, 29, Calm));
            Assert.Greater(supply.Tankers.OnTheWayL(a.Number), AirportFuel.CapacityL(a.Plan, 29, Calm) - 36_000);
        }

        [Test]
        public void ASmallFarmFarFromItsSourceIsKeptSupplied()
        {
            // 333 m³ usable, 100 m³ a day, and a drive of 8 km takes six days of the fast calendar.
            (AirportBook book, Airport a, AirportPart farm) = Farm(m3: 500);
            AirportPart rack = Rack(a, farm, tankers: 8, bays: 2);
            var map = new FuelMap();
            map.Sources.Add(new FuelSource { Kind = FuelSourceKind.Depot, At = new MapPoint((int)rack.At.x, (int)rack.At.z + 8_000) });
            var supply = new AirportFuelSupply();
            const ulong day = 3_600;
            book.FuelDay = (x, d) => supply.StepTo(x, d, Seed, map, (ulong)d * day, MsPerTick, Calm);
            long ownFuel = 0;
            for (long d = 0; d < 150; d++)
            {
                if (d == 50) ownFuel = a.Plan.Fuel.OwnFuelLandings;
                book.Advance(d);
                for (ulong t = 0; t < day; t += 30)
                {
                    if (t % 360 == 0) AirportFuel.Draw(a.Plan, d, 10_000, Calm);
                    supply.Tankers.Update((ulong)d * day + t, MsPerTick, book, null, Calm);
                }
            }

            Assert.AreEqual(ownFuel, a.Plan.Fuel.OwnFuelLandings, "no plane went without once the tankers had caught up");
            Assert.Greater(a.Plan.Fuel.StockL, 0);
        }

        [Test]
        public void ATankerAtFullTanksWaitsWithItsFuel()
        {
            (AirportBook book, Airport a, _, AirportFuelSupply supply, _) = Sent();
            long capacity = AirportFuel.CapacityL(a.Plan, 11, Calm);
            a.Plan.Fuel.StockL = capacity - 10_000;
            for (ulong t = 0; t < 20_000; t++) supply.Tankers.Update(t, MsPerTick, book, null, Calm);
            Assert.AreEqual(capacity, a.Plan.Fuel.StockL);
            Assert.AreEqual(566_000, supply.Tankers.OnTheWayL(a.Number), "nothing is lost");
            a.Plan.Fuel.StockL = 0;
            for (ulong t = 20_000; t < 21_000; t++) supply.Tankers.Update(t, MsPerTick, book, null, Calm);
            Assert.AreEqual(566_000, a.Plan.Fuel.StockL);
            Assert.AreEqual(0, supply.Tankers.Trips.Count);
        }

        [Test]
        public void AStrikeKeepsTheTankersThatHaveNotLeftAtHome()
        {
            (AirportBook book, Airport a, _, AirportFuelSupply supply, _) = Sent();
            var roads = new Roads();
            supply.Tankers.Update(0, MsPerTick, book, roads, Calm);
            Assert.AreEqual(1, roads.To.Count);
            supply.Disrupt(a, FuelReceiptMode.Road, 11, 3);
            Assert.AreEqual(FuelTripPhase.Driving, supply.Tankers.Trips.Single().Phase, "the one on the road still comes");
            book.Advance(12);
            Assert.AreEqual(1, supply.Tankers.Trips.Count);
        }

        [Test]
        public void ARemovedAirportsTankersBringNothingAndDoNoHarm()
        {
            (_, _, _, AirportFuelSupply supply, _) = Sent();
            var empty = new AirportBook();
            for (ulong t = 0; t < 20_000; t++) supply.Tankers.Update(t, MsPerTick, empty, null, Calm);
            Assert.AreEqual(0, supply.Tankers.Trips.Count);
        }

        // ---------------------------------------------------------------- saved games

        [Test]
        public void ALoadedGameGoesOnAsTheOneThatWasNotSaved()
        {
            AerodromeRules r = Rules(("strikes_per_year", "40"), ("pipeline_breaks_per_year", "40"));
            (AirportBook book, Airport a, AirportPart farm) = Farm();
            Rack(a, farm);
            Pipe(a, farm);
            var map = new FuelMap();
            map.RoadsIn.Add(new MapPoint(0, 0));
            var supply = new AirportFuelSupply();
            const ulong day = 3_600;
            string Run(AirportFuelSupply s, Airport x, AirportBook b, long from, long to)
            {
                var log = new System.Text.StringBuilder();
                b.FuelDay = (y, d) => s.StepTo(y, d, Seed, map, (ulong)d * day, MsPerTick, r);
                for (long d = from; d < to; d++)
                {
                    b.Advance(d);
                    AirportFuel.Draw(x.Plan, d, 700_000, r);
                    for (ulong t = 0; t < day; t += 30) s.Tankers.Update((ulong)d * day + t, MsPerTick, b, null, r);
                    s.Watch(b, r);
                    log.Append(d).Append(' ').Append(x.Plan.Fuel.StockL).Append(' ').Append(s.Tankers.OnTheWayL(x.Number)).Append(' ')
                        .Append(string.Join(",", s.TakeNotices().Select(n => n.Kind + ":" + n.Days))).Append('\n');
                }

                return log.ToString();
            }

            Run(supply, a, book, 0, 40);
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
            {
                book.Write(w);
                supply.Write(w);
            }

            ms.Position = 0;
            var reader = new BinaryReader(ms);
            var book2 = new AirportBook();
            book2.Read(reader, AirportBook.SaveVersion);
            var supply2 = new AirportFuelSupply();
            supply2.Read(reader, AirportFuelSupply.SaveVersion);
            Assert.AreEqual(ms.Length, ms.Position);
            string on = Run(supply, a, book, 40, 160);
            StringAssert.Contains("Strike", on);
            StringAssert.Contains("PipelineBreak", on);
            Assert.AreEqual(on, Run(supply2, book2.Find(a.Number), book2, 40, 160));
            Assert.Throws<InvalidDataException>(() => new AirportFuelSupply().Read(new BinaryReader(new MemoryStream()), AirportFuelSupply.SaveVersion + 1));
        }

        [Test]
        public void ATankersTripIsSavedWhole()
        {
            (AirportBook book, _, _, AirportFuelSupply supply, _) = Sent();
            supply.Tankers.Update(0, MsPerTick, book, new Roads(), Calm);
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) supply.Write(w);
            ms.Position = 0;
            var back = new AirportFuelSupply();
            back.Read(new BinaryReader(ms), 1);
            Assert.AreEqual(supply.Tankers.Trips.Count, back.Tankers.Trips.Count);
            for (int i = 0; i < back.Tankers.Trips.Count; i++)
            {
                FuelTrip x = supply.Tankers.Trips[i], y = back.Tankers.Trips[i];
                Assert.AreEqual((x.Airport, x.Rack, x.Litres, x.Loads, x.Phase, x.Agent, x.At), (y.Airport, y.Rack, y.Litres, y.Loads, y.Phase, y.Agent, y.At));
                Assert.AreEqual((x.Drove, x.FromX, x.FromZ, x.ToX, x.ToZ), (y.Drove, y.FromX, y.FromZ, y.ToX, y.ToZ));
            }

            Assert.IsTrue(back.Tankers.Drives(0), "it is still the traffic's agent 0");
        }

        // ---------------------------------------------------------------- what stands round a farm

        static FuelNeighbour Box(FuelNeighbourKind kind, float x, float z, float half)
        {
            var n = new FuelNeighbour(kind);
            n.Points.AddRange(new[] { (x - half, z - half), (x + half, z - half), (x + half, z + half), (x - half, z + half) });
            return n;
        }

        [Test]
        public void HomesPublicPlacesAndRoadsNearAFarmWarnWithTheNearestOfEach()
        {
            (_, Airport a, AirportPart farm) = Farm();
            farm.HeadingDeg = 90f;
            List<(float x, float z)> corners = AirportFuelSurroundings.Corners(farm);
            float right = corners.Max(c => c.x), top = corners.Max(c => c.z);
            var near = new List<FuelNeighbour>
            {
                Box(FuelNeighbourKind.Homes, right + 90f, farm.At.z, 10f),
                Box(FuelNeighbourKind.Homes, right + 50f, farm.At.z, 10f),
                Box(FuelNeighbourKind.Public, right + 200f, farm.At.z, 10f),
            };
            var road = new FuelNeighbour(FuelNeighbourKind.Road, 5f);
            road.Points.Add((farm.At.x - 1_000f, top + 25f));
            road.Points.Add((farm.At.x + 1_000f, top + 25f));
            near.Add(road);
            Assert.AreEqual(40, AirportFuelSurroundings.Gap(farm, near[1]), 0.5);
            Assert.AreEqual(20, AirportFuelSurroundings.Gap(farm, road), 0.5);
            List<AirportFinding> found = AirportFuelSurroundings.Check(a.Plan, near, Calm);
            Assert.AreEqual(2, found.Count, "the shop is far enough");
            Assert.IsTrue(found.All(f => f.Level == FindingLevel.Warn && f.PartId == farm.Id && f.Args.Length == 2));
            StringAssert.StartsWith("Homes", found[0].English);
            StringAssert.Contains("40", found[0].English);
            Assert.AreEqual(0, AirportFuelSurroundings.Check(a.Plan, near, Rules(("public_distance_m", "30"), ("road_distance_m", "10"))).Count);
            Assert.AreEqual(1, AirportFuelSurroundings.Check(a.Plan, new[] { Box(FuelNeighbourKind.Public, farm.At.x, farm.At.z, 2f) }, Calm).Count, "inside it");
        }
    }
}
