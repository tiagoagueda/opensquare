using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>Single wagons by a sorting yard (#1364): blocks, the yard's queue, the lines and the choice between a direct train and the yard.</summary>
    public class WagonloadTests
    {
        const long West = 11, East = 12, Yard = 50, Other = 60;
        static readonly (long id, MapPoint at)[] OneEnd = { (West, new MapPoint(0, 0)) };
        static readonly (long id, MapPoint at)[] TwoEnds = { (West, new MapPoint(0, 0)), (East, new MapPoint(10_000, 0)) };

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        // ---- blocks ------------------------------------------------------------------

        static long Payload(StockClass s) => s switch { StockClass.Oil => 65_000, StockClass.General => 60_000, StockClass.Gas => 0, _ => 50_000 };

        static int Millimetres(StockClass s) => s == StockClass.Oil ? 16_000 : 20_000;

        static WagonLot Lot(long kg, StockClass stock, long next, ulong ready = 0) => new WagonLot { Kg = kg, Stock = stock, Next = next, ReadyTick = ready };

        [TestCase(0, 60_000, 0)]
        [TestCase(1, 60_000, 1)]
        [TestCase(60_000, 60_000, 1)]
        [TestCase(60_001, 60_000, 2)]
        [TestCase(7_000, 0, 0)]
        public void ASendersGoodsFillWholeWagons(long kg, long payload, int wagons) => Assert.That(WagonBlocks.WagonsOf(kg, payload), Is.EqualTo(wagons));

        [Test]
        public void ABlockIsOneClassForOneNextStopAndSendersShareNoWagon()
        {
            var lots = new[] { Lot(7_000, StockClass.General, 2, 90), Lot(70_000, StockClass.Oil, 1, 5), Lot(7_000, StockClass.General, 2, 40), Lot(1_000, StockClass.General, 1), Lot(9_000, StockClass.Gas, 1) };
            List<WagonBlock> blocks = WagonBlocks.Of(lots, Payload);
            Assert.That(blocks.Select(b => (b.Next, b.Stock, b.Kg, b.Wagons, b.Lots, b.Oldest)), Is.EqualTo(new[]
            {
                (1L, StockClass.General, 1_000L, 1, 1, 0UL), (1L, StockClass.Oil, 70_000L, 2, 1, 5UL), (2L, StockClass.General, 14_000L, 2, 2, 40UL),
            }), "gas has no wagon here, so it is in no block");
            Assert.That(WagonBlocks.Of(null, Payload), Is.Empty);
        }

        [Test]
        public void ATrainTakesTheOldestFirstAndStandsByClass()
        {
            var lots = new[] { Lot(130_000, StockClass.Oil, 1, 30), Lot(7_000, StockClass.General, 1, 10), Lot(7_000, StockClass.General, 2, 0), Lot(8_000, StockClass.General, 1, 20), Lot(1_000, StockClass.General, 1, 900) };
            WagonTrain train = WagonBlocks.MakeUp(lots, 1, 100, Payload, Millimetres, 30, 700_000);
            Assert.That(train.Taken, Is.EqualTo(new[] { (1, 7_000L), (3, 8_000L), (0, 130_000L) }), "not those for elsewhere, nor those not ready");
            Assert.That(train.Groups, Is.EqualTo(new[] { (StockClass.General, 2), (StockClass.Oil, 2) }));
            Assert.That((train.Wagons, train.Millimetres), Is.EqualTo((4, 72_000)));
        }

        [Test]
        public void ATrainIsNeverTooLongAndGoodsArePartedBetweenWagons()
        {
            var lots = new[] { Lot(290_000, StockClass.General, 1), Lot(60_000, StockClass.Oil, 1) };
            WagonTrain byWagons = WagonBlocks.MakeUp(lots, 1, 0, Payload, Millimetres, 3, 700_000);
            Assert.That(byWagons.Taken, Is.EqualTo(new[] { (0, 180_000L) }), "three full wagons, the rest waits");
            WagonTrain byMetres = WagonBlocks.MakeUp(lots, 1, 0, Payload, Millimetres, 30, 58_000);
            Assert.That(byMetres.Groups, Is.EqualTo(new[] { (StockClass.General, 2), (StockClass.Oil, 1) }), "the shorter wagon still fits behind");
            Assert.That(byMetres.Millimetres, Is.LessThanOrEqualTo(58_000));
            Assert.That(WagonBlocks.MakeUp(lots, 1, 0, Payload, Millimetres, 0, 700_000).Groups, Is.Empty);
        }

        // ---- the yard's queue ----------------------------------------------------------

        [Test]
        public void WagonsAreSortedOneAfterAnother()
        {
            const ulong second = SimConstants.TicksPerSecond;
            var queue = new SortingQueue();
            // Two flat tracks sort 100 wagons a day: 864 seconds each.
            int rate = FreightTrackRules.Default().WagonsSorted(2, 0, false);
            Assert.That(queue.Sort(Yard, 10, rate, 0), Is.EqualTo(8_640 * second));
            Assert.That(queue.Sort(Yard, 5, rate, 100 * second), Is.EqualTo((8_640 + 4_320) * second), "behind those before them");
            Assert.That(queue.Sort(Other, 1, rate, 100 * second), Is.EqualTo(964 * second), "another yard has its own queue");
            Assert.That(queue.WaitSeconds(Yard, 960 * second), Is.EqualTo(12_000));
            Assert.That(queue.WaitSeconds(Yard, 99_999 * second), Is.Zero);
            Assert.That(queue.Sort(Yard, 1, rate, 99_999 * second), Is.EqualTo((99_999 + 864) * second), "an idle yard starts at once");
            Assert.That((queue.Sorted(Yard), queue.Sorted(Other)), Is.EqualTo((16L, 1L)));
            queue.Forget(Yard);
            Assert.That((queue.Sorted(Yard), queue.WaitSeconds(Yard, 0)), Is.EqualTo((0L, 0L)));
        }

        [Test]
        public void ShortOfStaffAYardSortsLess()
        {
            Assert.That(SortingQueue.RateOf(100, 1f), Is.EqualTo(100));
            Assert.That(SortingQueue.RateOf(100, 0.25f), Is.EqualTo(25));
            Assert.That(SortingQueue.RateOf(100, 0f), Is.EqualTo(25), "never below a quarter, as at any terminal");
            Assert.That(SortingQueue.RateOf(3, 0.1f), Is.EqualTo(1), "slowly, but it does");
            Assert.That(SortingQueue.RateOf(0, 1f), Is.Zero);
            Assert.That(SortingQueue.TicksOf(1, 7) * 7, Is.GreaterThanOrEqualTo((ulong)(86_400 * SimConstants.TicksPerSecond)), "never faster than its rate");
        }

        // ---- the lines -------------------------------------------------------------------

        static TerminalModel Pad(long key, int x, float holding = 0f)
        {
            TerminalModel t = Terminal(key, new MapPoint(x, 0), 760f, Place(LoadingPlaceKind.ContainerPad));
            // One train on a track (#1760): tracks of 900 m.
            for (; holding > 0f; holding -= 900f) t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Holding, Length = 900f });
            return t;
        }

        static FreightPlace At(TerminalModel t) => new FreightPlace { Key = t.Key, At = t.Gate, Work = t };

        static SortingYard Sorting(long key, int x, bool open = true, int held = 3) =>
            new SortingYard { Key = key, Number = (int)key, At = new MapPoint(x, 0), Open = open, WagonsPerDay = 100, TrainsHeld = held, WagonsHeld = 90 };

        static List<FreightLinePlan> Lines(FreightPlace[] places, (long, MapPoint)[] ends, SortingYard[] sorting, System.Func<long, long, bool> trips = null, System.Func<TerminalModel, bool> direct = null,
            System.Func<long, long, bool> reaches = null, System.Func<long, float, uint> tooLong = null) =>
            WagonloadPlan.Lines(places, new[] { new FreightPlace { Key = 90, At = new MapPoint(50, 0) } }, ends, new HashSet<int>(), reaches ?? ((y, e) => true), null, sorting, trips ?? ((t, y) => true), direct, tooLong);

        // A town with an old yard, terminals of several sizes, a siding, parcels, a rolling road and one that is not open.
        static FreightPlace[] Town()
        {
            TerminalModel siding = Pad(3, 6_000), parcels = Pad(4, 700), closed = Pad(5, 800), lorries = Pad(6, 3_000, 2_000f);
            siding.Firm = 77;
            parcels.Parcels = true;
            closed.GateLanes = 0;
            lorries.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 700f, HasRamp = true });
            lorries.Places.Add(Place(LoadingPlaceKind.RollingRoadRamp));
            return new[] { new FreightPlace { Key = 8, At = new MapPoint(9_000, 0) }, At(Pad(1, 100)), At(Pad(2, 5_000, 9_000f)), At(siding), At(parcels), At(closed), At(lorries) };
        }

        [Test]
        public void WithoutAYardSwitchedOnTheLinesAreExactlyTheUsualOnes([Values] bool twoEnds, [Values(0, 1, 2)] int yards)
        {
            (long, MapPoint)[] ends = twoEnds ? TwoEnds : OneEnd;
            // None at all, one switched off, one that has nothing to sort with.
            SortingYard idle = Sorting(Other, 200);
            idle.WagonsPerDay = 0;
            SortingYard[] sorting = yards == 0 ? null : yards == 1 ? new[] { Sorting(Yard, 100, false) } : new[] { Sorting(Yard, 100, false), idle };
            FreightPlace[] town = Town();
            var stations = new[] { new FreightPlace { Key = 90, At = new MapPoint(50, 0) } };
            var asked = new List<(long, long)>();
            var askedNow = new List<(long, long)>();
            HashSet<int> used = new HashSet<int> { RailFreight.LineNumberFor(West) }, usedNow = new HashSet<int>(used);
            List<FreightLinePlan> before = FreightServicePlan.Lines(town, stations, ends, used, (y, e) => { asked.Add((y, e)); return (y + e) % 5 != 0; });
            List<FreightLinePlan> now = WagonloadPlan.Lines(town, stations, ends, usedNow, (y, e) => { askedNow.Add((y, e)); return (y + e) % 5 != 0; }, null, sorting,
                (t, y) => throw new AssertionException("nobody asks for a way to a yard that sorts nothing"));
            Assert.That(before, Is.Not.Empty);
            Assert.That(now, Is.EqualTo(before));
            Assert.That(askedNow, Is.EqualTo(asked), "the same ways are looked for, in the same order");
            Assert.That(usedNow, Is.EquivalentTo(used));
            Assert.That(now.Select(l => l.Leg), Is.All.EqualTo(WagonloadLeg.Direct));
        }

        [Test]
        public void ATerminalKeepsOneDirectTrainAndTheOthersRunToTheYard()
        {
            TerminalModel t = Pad(1, 100, 9_000f);
            Assert.That(Lines(new[] { At(t) }, OneEnd, null).Single().Trains, Is.EqualTo(6));
            List<FreightLinePlan> lines = Lines(new[] { At(t) }, OneEnd, new[] { Sorting(Yard, 3_000) });
            Assert.That(lines.Select(l => (l.Number, l.Yard, l.End, l.Trains, l.HeadwaySeconds, l.Leg)), Is.EqualTo(new[]
            {
                (FreightRouting.LineOf(1, TerminalServiceKind.Goods), 1L, West, 1, 3_600, WagonloadLeg.Direct),
                (WagonloadPlan.ThroughLineOf(50), Yard, West, 4, 900, WagonloadLeg.Through),
                (WagonloadPlan.TripLineOf(1), 1L, Yard, 5, 720, WagonloadLeg.Trip),
            }));
            Assert.That(WagonloadPlan.TryYardOf(lines, 1, out long yard), Is.True);
            Assert.That(yard, Is.EqualTo(Yard));
            Assert.That(WagonloadPlan.TryYardOf(lines, 2, out _), Is.False);
        }

        [Test]
        public void ASidingsTrainRunsToTheYardUnderItsNumber()
        {
            TerminalModel siding = Pad(3, 6_000);
            siding.Firm = 77;
            FreightLinePlan line = Lines(new[] { At(siding) }, OneEnd, new[] { Sorting(Yard, 3_000) }).Single(l => l.Yard == 3);
            Assert.That((line.Number, line.End, line.Trains, line.HeadwaySeconds, line.Leg), Is.EqualTo((FreightRouting.LineOf(3, TerminalServiceKind.Goods), Yard, 1, 3_600, WagonloadLeg.Trip)));
        }

        // Trains of 400 m for containers, of 100 m for anything else: the wagons of a made-up country.
        static uint Needs400(long yard, float metres) => (metres < 400f ? 1u << (int)StockClass.Box : 0) | (metres < 100f ? ~0u : 0);

        [Test]
        public void ASidingOfShortTracksKeepsItsDirectTrain()
        {
            // Two tracks of 300 m: a direct train of 400 m stands divided on both (#1760), a trip only on one.
            TerminalModel siding = Terminal(3, new MapPoint(6_000, 0), 300f, Place(LoadingPlaceKind.ContainerPad));
            siding.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 300f, HasPlace = true });
            siding.Firm = 77;
            var yards = new[] { Sorting(Yard, 3_000) };
            FreightLinePlan Its(System.Func<long, float, uint> tooLong) => Lines(new[] { At(siding) }, OneEnd, yards, tooLong: tooLong).Single(l => l.Yard == 3);
            FreightLinePlan usual = Lines(new[] { At(siding) }, OneEnd, null).Single(l => l.Yard == 3);
            Assert.That(Its(null).Leg, Is.EqualTo(WagonloadLeg.Trip));
            Assert.That(Its(Needs400), Is.EqualTo(usual), "as if there were no yard");
            siding.Wagons &= ~(1u << (int)StockClass.Box);
            Assert.That(Its(Needs400).Leg, Is.EqualTo(WagonloadLeg.Trip), "no wagon carries them in any train: nothing is lost");
            siding.Wagons = uint.MaxValue;
            siding.Places[0] = Place(LoadingPlaceKind.BulkPit);
            Assert.That(Its(Needs400).Leg, Is.EqualTo(WagonloadLeg.Trip), "nor is what its places do not work");
            siding.Places[0] = Place(LoadingPlaceKind.ContainerPad);
            Assert.That(Its((y, m) => 1u << (int)StockClass.Timber).Leg, Is.EqualTo(WagonloadLeg.Trip));

            // A yard further off whose trains may be longer still serves it.
            yards = new[] { Sorting(Yard, 3_000), Sorting(Other, 20_000) };
            Assert.That(Its((y, m) => y == Yard ? Needs400(y, m) : 0).End, Is.EqualTo(Other));
        }

        [Test]
        public void ATerminalWithTripsAloneHasFewerWhereMoreWouldBeTooShort()
        {
            // Loading tracks of 700 m and three of 390 m, for two divided trains, and no railway end reaches it: two trips
            // would both be of less than 390 m.
            TerminalModel t = Pad(1, 100);
            t.Tracks[0] = new TerminalTrack { Role = FreightTrackRole.Loading, Length = 700f, HasPlace = true };
            for (int i = 0; i < 3; i++) t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 390f, HasPlace = true });
            FreightLinePlan Its(System.Func<long, float, uint> tooLong) => Lines(new[] { At(t) }, OneEnd, new[] { Sorting(Yard, 3_000) }, reaches: (y, e) => y != 1, tooLong: tooLong).Single(l => l.Yard == 1);
            FreightLinePlan many = Its(null), one = Its(Needs400);
            Assert.That(many.Trains, Is.GreaterThan(1));
            Assert.That(many.TrainMetres, Is.LessThan(400f));
            Assert.That((one.Leg, one.Trains), Is.EqualTo((WagonloadLeg.Trip, 1)));
            Assert.That(one.TrainMetres, Is.GreaterThanOrEqualTo(400f));
            // Where not even one is long enough it still has them, for its other goods.
            Assert.That(Its((y, m) => 1u << (int)StockClass.Box), Is.EqualTo(many));
        }

        [Test]
        public void TheNearestYardThatIsReachedServesATerminal()
        {
            var sorting = new[] { Sorting(Other, 4_000), Sorting(Yard, 200) };
            FreightPlace[] places = { At(Pad(1, 100)) };
            long YardOf(System.Func<long, long, bool> trips = null, System.Func<long, long, bool> reaches = null) => WagonloadPlan.TryYardOf(Lines(places, OneEnd, sorting, trips, reaches: reaches), 1, out long y) ? y : 0;
            Assert.That(YardOf(), Is.EqualTo(Yard));
            Assert.That(YardOf(trips: (t, y) => y == Other), Is.EqualTo(Other));
            Assert.That(YardOf(reaches: (y, e) => y != Yard), Is.EqualTo(Other), "a yard no railway end reaches is of no use");
            Assert.That(YardOf(trips: (t, y) => false), Is.Zero);
            sorting[0].At = sorting[1].At;
            Assert.That(YardOf(), Is.EqualTo(Yard), "as near: the lower key");
        }

        [Test]
        public void SomeTerminalsStayAsTheyAre()
        {
            FreightPlace[] town = Town();
            List<FreightLinePlan> usual = Lines(town, OneEnd, null), lines = Lines(town, OneEnd, new[] { Sorting(Yard, 3_000) }, direct: t => t.Key == 2);
            FreightLinePlan[] Of(List<FreightLinePlan> all, long key) => all.Where(l => l.Yard == key).ToArray();
            Assert.That(Of(lines, 2), Is.EqualTo(Of(usual, 2)), "the player chose its train");
            Assert.That(Of(lines, 4), Is.EqualTo(Of(usual, 4)), "parcels");
            Assert.That(Of(lines, 5), Is.Empty, "not open");
            Assert.That(Of(lines, 6).Where(l => l.Service == TerminalServiceKind.RollingRoad), Is.EqualTo(Of(usual, 6).Where(l => l.Service == TerminalServiceKind.RollingRoad)));
            Assert.That(lines.Where(l => l.Leg == WagonloadLeg.Trip).Select(l => l.Yard), Is.EquivalentTo(new[] { 1L, 3L, 6L }));
            Assert.That(lines.Select(l => l.Number), Is.Unique);
            Assert.That(lines.Select(l => l.Number), Is.All.Matches<int>(RailFreight.IsFreightLine));
        }

        [Test]
        public void AYardServesEveryRailwayItReachesAndNeedsNoTripToItself()
        {
            TerminalModel own = Pad(Yard, 3_000);
            List<FreightLinePlan> lines = Lines(new[] { At(own) }, TwoEnds, new[] { Sorting(Yard, 3_000, held: 4) });
            FreightLinePlan[] through = lines.Where(l => l.Leg == WagonloadLeg.Through).ToArray();
            Assert.That(through.Select(l => (l.End, l.Trains)), Is.EqualTo(new[] { (West, 3), (East, 2) }));
            Assert.That(lines.Any(l => l.Leg == WagonloadLeg.Trip), Is.False);
            Assert.That(lines.Select(l => l.Number), Is.Unique);
        }

        [Test]
        public void ATerminalNoRailwayReachesStillHasItsTrips()
        {
            List<FreightLinePlan> lines = Lines(new[] { At(Pad(1, 100)) }, OneEnd, new[] { Sorting(Yard, 3_000) }, reaches: (y, e) => y != 1);
            Assert.That(lines.Single(l => l.Yard == 1).Leg, Is.EqualTo(WagonloadLeg.Trip));
        }

        [Test]
        public void TheOrderOfTheYardsAndTerminalsChangesNothing()
        {
            FreightPlace[] town = Town();
            var sorting = new[] { Sorting(Yard, 3_000), Sorting(Other, 8_000) };
            List<FreightLinePlan> lines = Lines(town, TwoEnds, sorting);
            Assert.That(Lines(town.Reverse().ToArray(), TwoEnds, sorting.Reverse().ToArray()), Is.EquivalentTo(lines));
        }

        [Test]
        public void TripAndThroughLinesHaveNumbersOfTheirOwn()
        {
            int trip = WagonloadPlan.TripLineOf(1), through = WagonloadPlan.ThroughLineOf(1);
            Assert.That(RailFreight.IsFreightLine(trip) && RailFreight.IsFreightLine(through), Is.True);
            Assert.That(trip, Is.GreaterThan(FreightRouting.LineOf(1_000_000, TerminalServiceKind.Goods)).And.LessThan(FreightRouting.LineOf(1, TerminalServiceKind.RollingRoad)));
            Assert.That(through, Is.GreaterThan(FreightRouting.LineOf(1_000_000, TerminalServiceKind.RollingRoad)));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => WagonloadPlan.TripLineOf(0));
        }

        // ---- direct or by the yard -----------------------------------------------------------

        static WagonloadCase Case(long waiting = 100_000) => new WagonloadCase { Stock = StockClass.General, WaitingKg = waiting, DirectTrainKg = 960_000, HasTrip = true, YardHasRoom = true };

        [Test]
        public void WholeLoadsGoDirectAndSingleWagonsByTheYard()
        {
            Assert.That(WagonloadChoice.ByYard(Case()), Is.True);
            Assert.That(WagonloadChoice.ByYard(Case(479_999)), Is.True);
            Assert.That(WagonloadChoice.ByYard(Case(480_000)), Is.False, "half a train");
            Assert.That(WagonloadChoice.ByYard(default), Is.False, "no yard: as ever");
        }

        [Test]
        public void OneOrderNeedsOnlyOneRealTrain([Values(0, 1, 24, 168, 720)] int real)
        {
            int trains = System.Math.Max(1, real);
            WagonloadCase many = Case(480_000L * trains - 1), one = Case(480_000);
            many.RealTrains = one.RealTrains = real;
            many.OrderKg = 479_999;
            Assert.That(WagonloadChoice.ByYard(many), Is.True, "just less than half of each");
            many.WaitingKg++;
            Assert.That((WagonloadChoice.ByYard(many), WagonloadChoice.WholeTrain(many), WagonloadChoice.WholeOrder(many)), Is.EqualTo((false, true, false)));
            one.OrderKg = 480_000;
            Assert.That((WagonloadChoice.ByYard(one), WagonloadChoice.WholeOrder(one)), Is.EqualTo((false, true)), "one order of half a train");
        }

        [Test]
        public void AFullOrBusyYardGetsNoMoreWhereADirectTrainRuns()
        {
            WagonloadCase c = Case();
            c.QueueSeconds = 86_400;
            Assert.That(WagonloadChoice.ByYard(c), Is.True);
            c.QueueSeconds++;
            Assert.That(WagonloadChoice.ByYard(c), Is.False);
            c.DirectTrainKg = 0;
            Assert.That(WagonloadChoice.ByYard(c), Is.True, "a siding's only line: it waits");
            c = Case();
            c.YardHasRoom = false;
            Assert.That(WagonloadChoice.ByYard(c), Is.False);
            SortingYard yard = Sorting(Yard, 0);
            Assert.That((yard.HasRoom(80, 10), yard.HasRoom(80, 11)), Is.EqualTo((true, false)));
        }

        [Test]
        public void ExplosivesParcelsAndAChosenTrainNeverGoByTheYard([Values(0L, 960_000L)] long direct)
        {
            WagonloadCase explosives = Case(), parcels = Case(), chosen = Case();
            explosives.UnClasses = UnClassSet.Of(UnClass.C14);
            parcels.Stock = StockClass.Parcels;
            chosen.OwnTrain = true;
            foreach (WagonloadCase of in new[] { explosives, parcels, chosen })
            {
                WagonloadCase c = of;
                c.DirectTrainKg = direct;
                Assert.That(WagonloadChoice.ByYard(c), Is.False);
            }
        }

        [Test]
        public void TheShareAndTheWaitAreTheRulesets()
        {
            FreightTrackRules rules = FreightRulesReader.ReadTrack(LuaText("{ heavy = { wagonload_direct_share = 0.1, sorting_wait_hours = 1 } }"));
            Assert.That(WagonloadChoice.ByYard(Case(95_000), rules), Is.True);
            Assert.That(WagonloadChoice.ByYard(Case(96_000), rules), Is.False);
            WagonloadCase c = Case(1);
            c.QueueSeconds = 3_601;
            Assert.That(WagonloadChoice.ByYard(c, rules), Is.False);
        }
    }
}
