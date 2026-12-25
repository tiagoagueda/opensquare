using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Headway balancing (#718), the waits and changes on a stop's card (#722), what a line
    /// needs to pay its way (#725) and the cargo flow lens (#723): the Unity-free parts.
    /// </summary>
    public class TransitLinesLaneTests
    {
        // ------------------------------------------------------------ headway balancing (#718)

        static readonly float[] Legs = { 100f, 100f, 100f, 100f, 100f, 100f }; // a round of 600 s

        [Test]
        public void APlaceOnTheRoundCountsSecondsOfLegsBeforeItPlusTheTimeOnItsLeg()
        {
            Assert.That(HeadwayBalancing.PhaseSeconds(Legs, 0, 0f), Is.EqualTo(0.0));
            Assert.That(HeadwayBalancing.PhaseSeconds(Legs, 3, 40f), Is.EqualTo(340.0));
            Assert.That(HeadwayBalancing.PhaseSeconds(Legs, 3, 900f), Is.EqualTo(400.0), "never past the end of its leg (it is waiting to enter the next)");
            Assert.That(HeadwayBalancing.PhaseSeconds(Legs, -1, 0f), Is.EqualTo(-1.0), "none off the round");
            Assert.That(HeadwayBalancing.PhaseSeconds(Legs, 6, 0f), Is.EqualTo(-1.0));
            Assert.That(HeadwayBalancing.CycleSeconds(Legs), Is.EqualTo(600.0));
        }

        [Test]
        public void AVehicleRightBehindAnotherIsHeldAndOneHalfwayRoundIsNot()
        {
            // Two vehicles 30 s apart on a round of 600 s: the follower waits, up to a quarter of the even headway (300 s) or 60 s.
            float hold = HeadwayBalancing.HoldSeconds(100.0, new List<double> { 130.0 }, 600.0);
            Assert.That(hold, Is.GreaterThan(HeadwayBalancing.MinHoldSeconds));
            Assert.That(hold, Is.LessThanOrEqualTo(HeadwayBalancing.MaxHoldSeconds));
            Assert.That(HeadwayBalancing.HoldSeconds(130.0, new List<double> { 100.0 }, 600.0), Is.EqualTo(0f), "the leader of the pair goes on");
            Assert.That(HeadwayBalancing.HoldSeconds(100.0, new List<double> { 400.0 }, 600.0), Is.EqualTo(0f), "evenly spread: nothing to do");
        }

        [Test]
        public void AHoldNeverExceedsAQuarterOfTheEvenHeadway()
        {
            // Four vehicles on 600 s: an even headway of 150 s, so at most 37.5 s.
            float hold = HeadwayBalancing.HoldSeconds(100.0, new List<double> { 105.0, 300.0, 450.0 }, 600.0);
            Assert.That(hold, Is.LessThanOrEqualTo(150f * HeadwayBalancing.MaxHoldShare + 1e-3f));
        }

        [Test]
        public void SmallImbalancesAreLeftAlone()
        {
            Assert.That(HeadwayBalancing.HoldSeconds(100.0, new List<double> { 397.0 }, 600.0), Is.EqualTo(0f), "6 s off even is under the minimum hold");
            Assert.That(HeadwayBalancing.HoldSeconds(100.0, new List<double>(), 600.0), Is.EqualTo(0f), "a vehicle alone on the line");
            Assert.That(HeadwayBalancing.HoldSeconds(100.0, new List<double> { 130.0 }, 0.0), Is.EqualTo(0f), "no round");
        }

        [Test]
        public void OnlyOneOfTwoVehiclesOnTheSameSpotIsHeld()
        {
            // Both ask the same question of each other: the answer is the same for both, so each holds; the pair then
            // separates on the next stop. The hold is finite and within bounds either way.
            float hold = HeadwayBalancing.HoldSeconds(200.0, new List<double> { 200.0 }, 600.0);
            Assert.That(hold, Is.LessThanOrEqualTo(HeadwayBalancing.MaxHoldSeconds));
        }

        [Test]
        public void HoldingTheFollowerAtEachStopSpreadsABunchedPairOverTime()
        {
            // Two vehicles 20 s apart on a 600 s round. Each stop, the one behind waits its hold; the gap grows to about even.
            double leader = 120.0, follower = 100.0;
            for (int stop = 0; stop < 40; stop++)
            {
                // Waiting a hold seconds lets the leader get that much further on.
                leader += HeadwayBalancing.HoldSeconds(follower, new List<double> { leader }, 600.0);
                follower += 10.0;
                leader += 10.0;
            }

            double gap = leader - follower;
            Assert.That(gap, Is.GreaterThan(200.0), "from 20 s to well on the way to 300 s");
            Assert.That(gap, Is.LessThanOrEqualTo(300.0 + 1e-6), "never overshoots an even spread");
        }

        [Test]
        public void BalancingAppliesToStreetTramAndScheduledTrainModes()
        {
            Assert.That(HeadwayBalancing.Applies(TransitMode.Bus), Is.True);
            Assert.That(HeadwayBalancing.Applies(TransitMode.Tram), Is.True);
            Assert.That(HeadwayBalancing.Applies(TransitMode.HighSpeedRail), Is.False, "high-speed trains run to their own slots");
            Assert.That(HeadwayBalancing.Applies(TransitMode.Ferry), Is.False);
        }

        // ------------------------------------------------------------ waits and changes (#722)

        static NearbyStop Stop(float x, float z, params (int line, int headway)[] lines) =>
            new NearbyStop { X = x, Z = z, Lines = lines.Select(l => new StopLine { Line = l.line, HeadwaySeconds = l.headway }).ToList() };

        [Test]
        public void TheWaitForALineHereIsHalfItsHeadway()
        {
            var here = new List<StopLine> { new StopLine { Line = 4, HeadwaySeconds = 600 }, new StopLine { Line = 2, HeadwaySeconds = 300 } };
            List<TransferOption> o = StopTransfers.Options(0f, 0f, here, null);
            Assert.That(o.Select(x => x.Line), Is.EqualTo(new[] { 2, 4 }), "the shorter wait first");
            Assert.That(o[0].WaitSeconds, Is.EqualTo(150f));
            Assert.That(o[0].WalkSeconds, Is.EqualTo(0f));
            Assert.That(o[1].TotalSeconds, Is.EqualTo(300f));
        }

        [Test]
        public void ALineAtANearbyStopCostsTheWalkAndTheWait()
        {
            List<TransferOption> o = StopTransfers.Options(0f, 0f, new List<StopLine>(), new List<NearbyStop> { Stop(130f, 0f, (7, 600)) });
            Assert.That(o, Has.Count.EqualTo(1));
            Assert.That(o[0].WalkMetres, Is.EqualTo(130f).Within(0.01f));
            Assert.That(o[0].WalkSeconds, Is.EqualTo(JourneyPlanner.WalkSeconds(130f)).Within(0.01f), "the pace the journey planner uses");
            Assert.That(o[0].TotalSeconds, Is.EqualTo(o[0].WalkSeconds + 300f).Within(0.01f));
        }

        [Test]
        public void StopsBeyondTheChangeWalkAreIgnoredAndTheNearestStopOfALineWins()
        {
            var near = new List<NearbyStop>
            {
                Stop(300f, 0f, (7, 600)),
                Stop(200f, 0f, (8, 600), (7, 600)),
                Stop(100f, 0f, (7, 600)),
            };
            List<TransferOption> o = StopTransfers.Options(0f, 0f, null, near);
            Assert.That(o.Select(x => x.Line), Is.EquivalentTo(new[] { 7, 8 }));
            Assert.That(o.Single(x => x.Line == 7).WalkMetres, Is.EqualTo(100f).Within(0.01f));
        }

        [Test]
        public void ALineCallingHereIsNotOfferedAsAWalk()
        {
            var here = new List<StopLine> { new StopLine { Line = 7, HeadwaySeconds = 600 } };
            List<TransferOption> o = StopTransfers.Options(0f, 0f, here, new List<NearbyStop> { Stop(100f, 0f, (7, 600)) });
            Assert.That(o, Has.Count.EqualTo(1));
            Assert.That(o[0].WalkSeconds, Is.EqualTo(0f));
        }

        [Test]
        public void ALineNotRunningIsLastAndHasNoTime()
        {
            var here = new List<StopLine> { new StopLine { Line = 1, HeadwaySeconds = 0 }, new StopLine { Line = 9, HeadwaySeconds = 3600 } };
            List<TransferOption> o = StopTransfers.Options(0f, 0f, here, null);
            Assert.That(o.Select(x => x.Line), Is.EqualTo(new[] { 9, 1 }));
            Assert.That(o[1].TotalSeconds, Is.EqualTo(-1f));
        }

        [Test]
        public void PlatformsBelowGroundAddTheirStairs()
        {
            var near = new List<NearbyStop> { new NearbyStop { X = 100f, Z = 0f, InsideSeconds = 40f, Lines = new List<StopLine> { new StopLine { Line = 3, HeadwaySeconds = 240 } } } };
            TransferOption o = StopTransfers.Options(0f, 0f, null, near, insideSeconds: 20f).Single();
            Assert.That(o.WalkSeconds, Is.EqualTo(JourneyPlanner.WalkSeconds(100f) + 60f).Within(0.01f));
            Assert.That(o.StairSeconds, Is.EqualTo(60f).Within(0.01f), "the stairs part is kept apart for the card (#722)");
        }

        [Test]
        public void AboveGroundStopsHaveNoStairTime()
        {
            TransferOption o = StopTransfers.Options(0f, 0f, null, new List<NearbyStop> { Stop(100f, 0f, (3, 240)) }).Single();
            Assert.That(o.StairSeconds, Is.EqualTo(0f));
        }

        [Test]
        public void TrainsAndTerminiAreBalancedToo()
        {
            Assert.That(HeadwayBalancing.Applies(TransitMode.Metro), Is.True);
            Assert.That(HeadwayBalancing.Applies(TransitMode.CommuterRail), Is.True);
            Assert.That(HeadwayBalancing.Applies(TransitMode.HeavyRail), Is.True);
            Assert.That(HeadwayBalancing.Applies(TransitMode.Ferry), Is.False);
            Assert.That(HeadwayBalancing.Applies(TransitMode.Freight), Is.False);
            Assert.That(HeadwayBalancing.Applies(TransitMode.Maglev), Is.False);
            // At a terminus (phase 0) a train 30 s behind another (phase 30 is ahead of it) is held as anywhere else.
            Assert.That(HeadwayBalancing.HoldSeconds(0.0, new List<double> { 30.0 }, 600.0), Is.GreaterThan(HeadwayBalancing.MinHoldSeconds));
        }

        // ------------------------------------------------------------ when a line pays off (#725)

        [Test]
        public void ADayThatBroughtHalfItsCostsNeedsTwiceTheRiders()
        {
            var r = new LineDayReport { Boardings = 400, FaresCents = 50_000, CostCents = 100_000 };
            Assert.That(r.BreakEvenBoardings(), Is.EqualTo(800));
        }

        [Test]
        public void ALineThatAlreadyPaysNeedsFewerRidersThanItHad()
        {
            var r = new LineDayReport { Boardings = 400, FaresCents = 100_000, CostCents = 50_000 };
            Assert.That(r.BreakEvenBoardings(), Is.EqualTo(200));
        }

        [Test]
        public void ALineWithNoRidersUsesTheFareInForceAndFreeTravelHasNoAnswer()
        {
            var quiet = new LineDayReport { CostCents = 10_000 };
            Assert.That(quiet.BreakEvenBoardings(200), Is.EqualTo(50));
            Assert.That(quiet.BreakEvenBoardings(0), Is.EqualTo(-1));
            var free = new LineDayReport { Boardings = 100, FaresCents = 0, CostCents = 10_000 };
            Assert.That(free.BreakEvenBoardings(), Is.EqualTo(-1), "nobody pays: no number of riders covers it");
            Assert.That(new LineDayReport().BreakEvenBoardings(180), Is.EqualTo(0), "nothing to cover");
        }

        [Test]
        public void APlanNeedsAWeekdayShareOfTheYearsCostsOverTheFare()
        {
            var e = new FleetEstimate { YearlyRunningCents = 300_000_000, YearlyFixedCents = 65_000_000 };
            long days = FleetEstimate.DaysPerYear.Sum();
            long expected = ((e.YearlyCents + days - 1) / days + 199) / 200;
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(e, 200), Is.EqualTo(expected));
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(e, 0), Is.EqualTo(-1));
            Assert.That(LineDayReport.BreakEvenRidersPerWeekday(null, 200), Is.EqualTo(-1));
        }

        // The trips a simulated rider stands for: by the hour, and at a day, a week and a month an hour (#1627).
        static readonly int[] Paces = { 1, 24, 168, 720 };

        [Test]
        public void AQuietDayNeedsTheSameRidersAtEveryPace([ValueSource(nameof(Paces))] int tripsPerRider)
        {
            // Costs over the price of a ticket are real riders already: the pace has no part in it.
            var quiet = LineDayReport.Of(new LineDayStats(), null, 0, tripsPerRider);
            quiet.CostCents = 10_000;
            Assert.That(quiet.HasAverageFare, Is.False);
            Assert.That(quiet.BreakEvenBoardings(200), Is.EqualTo(50));
        }

        [Test]
        public void ADayWithFaresNeedsTheSameRealRidersAtEveryPace([ValueSource(nameof(Paces))] int tripsPerRider)
        {
            // 5 040 real riders whose fares brought half the costs, counted as 5 040, 210, 30 or 7 simulated ones.
            var day = new LineDayStats { FaresCents = 500_000 };
            day.Boardings[8] = 5_040 / tripsPerRider;
            day.Denied[8] = 1;
            LineDayReport r = LineDayReport.Of(day, null, 0, tripsPerRider);
            r.CostCents = 1_000_000;
            Assert.That(r.HasAverageFare, Is.True);
            Assert.That(r.Riders, Is.EqualTo(5_040));
            Assert.That(r.RidersLeftBehind, Is.EqualTo(tripsPerRider));
            Assert.That(r.BreakEvenBoardings(200), Is.EqualTo(10_080));
            Assert.That(r.ShortOfBreakEven(200), Is.True);
        }

        [Test]
        public void TheMarkForTooFewRidersComparesRealRidersWithRealRiders()
        {
            // No fares yet: 40 000 cents at 200 a ticket take 200 real riders. Ten simulated ones are 240, five are 120.
            Assert.That(new LineDayReport { Boardings = 10, TripsPerRider = 24, CostCents = 40_000 }.ShortOfBreakEven(200), Is.False);
            Assert.That(new LineDayReport { Boardings = 5, TripsPerRider = 24, CostCents = 40_000 }.ShortOfBreakEven(200), Is.True);
            // With fares: short exactly while they are below the costs.
            Assert.That(new LineDayReport { Boardings = 10, TripsPerRider = 24, FaresCents = 40_000, CostCents = 40_000 }.ShortOfBreakEven(200), Is.False);
            Assert.That(new LineDayReport { Boardings = 10, TripsPerRider = 24, FaresCents = 39_999, CostCents = 40_000 }.ShortOfBreakEven(200), Is.True);
            Assert.That(new LineDayReport { Boardings = 10, TripsPerRider = 24, CostCents = 40_000 }.ShortOfBreakEven(0), Is.False, "free travel: no number of riders to fall short of");
            // Fares paid by trips not picked to ride, or by cars on a shuttle, count before the first rider does.
            Assert.That(new LineDayReport { TripsPerRider = 24, FaresCents = 40_000, CostCents = 40_000 }.ShortOfBreakEven(200), Is.False);
            Assert.That(new LineDayReport { TripsPerRider = 24, FaresCents = 39_999, CostCents = 40_000 }.ShortOfBreakEven(200), Is.True);
        }

        // ------------------------------------------------------------ cargo flow lens (#723)

        static Shipment Load(long id, int fromX, int fromZ, int toX, int toZ, long kg, TransportMode mode = TransportMode.Road, int fromFirm = 1, int toFirm = 2) =>
            new Shipment { Id = id, From = new MapPoint(fromX, fromZ), To = new MapPoint(toX, toZ), MassKg = kg, Mode = mode, FromFirm = fromFirm, ToFirm = toFirm };

        [Test]
        public void ShipmentsBetweenTheSameSquaresByTheSameCarrierAreAddedUp()
        {
            var shipments = new[]
            {
                Load(1, 10, 10, 1200, 30, 4_000),
                Load(2, 400, 450, 1400, 480, 6_000),
                Load(3, 10, 10, 1200, 30, 1_000, TransportMode.Rail),
            };
            List<CargoFlow> flows = CargoFlows.Aggregate(shipments, 500);
            Assert.That(flows, Has.Count.EqualTo(2));
            Assert.That(flows[0].MassKg, Is.EqualTo(10_000));
            Assert.That(flows[0].Shipments, Is.EqualTo(2));
            Assert.That(flows[0].Mode, Is.EqualTo(TransportMode.Road));
            Assert.That(flows[0].FromCellX, Is.EqualTo(0));
            Assert.That(flows[0].ToCellX, Is.EqualTo(2));
            Assert.That(flows[1].Mode, Is.EqualTo(TransportMode.Rail));
        }

        [Test]
        public void TheOrderOfShipmentsDoesNotChangeTheFlows()
        {
            var list = new List<Shipment>();
            for (int i = 0; i < 30; i++)
            {
                list.Add(Load(i, i * 130 % 1900, i * 70 % 1700, (i * 310) % 1500, i * 90 % 1100, 1000 + (i % 3) * 500, (TransportMode)(i % 3)));
            }

            string a = string.Join(";", CargoFlows.Aggregate(list, 500).Select(f => $"{f.FromCellX},{f.FromCellZ},{f.ToCellX},{f.ToCellZ},{f.Mode},{f.MassKg},{f.Shipments}"));
            list.Reverse();
            string b = string.Join(";", CargoFlows.Aggregate(list, 500).Select(f => $"{f.FromCellX},{f.FromCellZ},{f.ToCellX},{f.ToCellZ},{f.Mode},{f.MassKg},{f.Shipments}"));
            Assert.That(b, Is.EqualTo(a));
        }

        [Test]
        public void GoodsFromOrToBeyondTheMapAreFlaggedAndTheTopFlowsAreKept()
        {
            var shipments = new[]
            {
                Load(1, 0, 0, 900, 900, 9_000, TransportMode.Rail, fromFirm: -1),
                Load(2, 100, 100, 200, 200, 3_000, toFirm: -1),
                Load(3, 600, 600, 700, 700, 1_000),
            };
            List<CargoFlow> top = CargoFlows.Aggregate(shipments, 500, top: 2);
            Assert.That(top, Has.Count.EqualTo(2));
            Assert.That(top[0].FromOutside, Is.True);
            Assert.That(top[1].ToOutside, Is.True);
            Assert.That(CargoFlows.MassByMode(CargoFlows.Aggregate(shipments, 500))[(int)TransportMode.Rail], Is.EqualTo(9_000));
        }

        [Test]
        public void SquaresBelowZeroRoundDown()
        {
            Assert.That(CargoFlows.Cell(-1, 500), Is.EqualTo(-1));
            Assert.That(CargoFlows.Cell(-500, 500), Is.EqualTo(-1));
            Assert.That(CargoFlows.Cell(-501, 500), Is.EqualTo(-2));
            Assert.That(CargoFlows.Cell(499, 500), Is.EqualTo(0));
            Assert.That(CargoFlows.Aggregate(null, 500), Is.Empty);
        }
    }
}
