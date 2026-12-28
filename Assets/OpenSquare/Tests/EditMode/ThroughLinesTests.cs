using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Lines with both ends beyond the map (#1414, <see cref="ThroughLines"/>): their round, who rides and what they pay, and what the estimates and the departure board make of the time away at both ends.</summary>
    public class ThroughLinesTests
    {
        const TransitMode Mode = TransitMode.HighSpeedRail;
        const int Places = 1_000, Noon = 12;

        static readonly long Near = CoachLinks.NearEdgeKey(7), Far = CoachLinks.EdgeKey(7);

        static List<long> Round(params long[] stops)
        {
            var line = new TransitLine { Id = 7, Mode = Mode, Shape = LineShape.Loop };
            line.Outbound.AddRange(stops);
            ThroughLines.RunThrough(line, Near, Far);
            ThroughLines.RunThrough(line, Near, Far);
            return line.RoundStops();
        }

        static ThroughLineOrder Order(string words) => ThroughLineOrder.Read(words.Split(' '), 2);

        [TestCase("bus through kind freight train loco wagon trains 4 km 80 300")]
        [TestCase("bus through train loco wagon trains 4 km 80 300 kind freight")]
        [TestCase("bus through km 80 300 train loco wagon KIND Freight trains 4")]
        public void TheConsoleTakesAGoodsLinesOptionsInAnyOrder(string words)
        {
            ThroughLineOrder order = Order(words);
            Assert.That(order.IsFreight, Is.True);
            Assert.That((order.Train, order.Wagons), Is.EqualTo(("loco", "wagon")));
            Assert.That((order.Trains, order.NearKm, order.FarKm), Is.EqualTo((4, 80, 300)));
            Assert.That(order.Stops, Is.Empty);
        }

        [Test]
        public void AConsolePassengerLineTakesOneTrainAndItsStops()
        {
            ThroughLineOrder order = Order("bus through #3 train tgv 4 kind high_speed");
            Assert.That((order.IsFreight, order.Kind), Is.EqualTo((false, "high_speed")));
            Assert.That((order.Train, order.Wagons), Is.EqualTo(("tgv", (string)null)));
            Assert.That(order.Stops, Is.EqualTo(new[] { "#3", "4" }), "the word after its train is a stop");

            ThroughLineOrder usual = Order("bus through");
            Assert.That((usual.Kind, usual.Train), Is.EqualTo(((string)null, (string)null)));
            Assert.That((usual.Trains, usual.NearKm, usual.FarKm), Is.EqualTo((2, 0, 0)));
        }

        [TestCase("bus through train loco kind freight")]
        [TestCase("bus through kind freight train loco")]
        [TestCase("bus through train")]
        [TestCase("bus through kind")]
        [TestCase("bus through trains many")]
        [TestCase("bus through km 80")]
        public void AConsoleLineWithAWordMissingIsNotOpened(string words) => Assert.That(Order(words), Is.Null);

        [Test]
        public void TheTwoEndsOfEveryLineHaveKeysOfTheirOwn()
        {
            var seen = new HashSet<long>();
            foreach (int number in new[] { 0, 1, 2, 500, RailFreight.LineNumberBase, (1 << 25) - 1 })
            {
                foreach (long key in new[] { CoachLinks.EdgeKey(number), CoachLinks.NearEdgeKey(number) })
                {
                    Assert.That(CoachLinks.IsEdgeKey(key), Is.True);
                    Assert.That(seen.Add(key), Is.True, $"line {number}");
                }
            }
        }

        [Test]
        public void TheRoundGoesFromEdgeToEdgeAndBack()
        {
            Assert.That(Round(), Is.EqualTo(new[] { Near, Far }), "no stop on the map");
            Assert.That(Round(5), Is.EqualTo(new[] { Near, 5, Far, 5 }));
            Assert.That(Round(5, 6), Is.EqualTo(new[] { Near, 5, 6, Far, 6, 5 }));
        }

        [Test]
        public void WithoutStopsEverybodyGoesThrough()
        {
            Assert.That(ThroughLines.Boarding(Mode, Places, Noon, 2, 1, 0), Is.EqualTo(new[] { (1, 400) }));
            Assert.That(ThroughLines.Boarding(Mode, Places, Noon, 2, 1, 1), Is.EqualTo(new[] { (0, 400) }));
            Assert.That(ThroughLines.RidersARound(Mode, Places, Noon, callsOnMap: false), Is.EqualTo(800));
        }

        [Test]
        public void WithStopsHalfThePlacesAreForThoseWhoGetOnOrOffThere()
        {
            List<(int alightAt, int count)> At(int index) => ThroughLines.Boarding(Mode, Places, Noon, 6, 3, index);
            Assert.That(At(0), Is.EqualTo(new[] { (3, 200), (1, 100), (2, 100) }), "in at the near edge");
            Assert.That(At(1), Is.EqualTo(new[] { (3, 100) }), "on to the far edge");
            Assert.That(At(2), Is.EqualTo(new[] { (3, 100) }));
            Assert.That(At(3), Is.EqualTo(new[] { (0, 200), (4, 100), (5, 100) }), "in at the far edge");
            Assert.That(At(4), Is.EqualTo(new[] { (0, 100) }), "back to the near edge");
            Assert.That(At(5), Is.EqualTo(new[] { (0, 100) }));
            int all = Enumerable.Range(0, 6).Sum(i => At(i).Sum(g => g.count));
            Assert.That(ThroughLines.RidersARound(Mode, Places, Noon, callsOnMap: true), Is.EqualTo(all), "the estimate counts the same people");

            // Never more aboard than places, at any hour.
            for (int hour = 0; hour < 24; hour++)
            {
                int aboard = 0;
                for (int i = 0; i < 6; i++)
                {
                    List<(int alightAt, int count)> on = ThroughLines.Boarding(Mode, Places, hour, 6, 3, i);
                    if (i == 0 || i == 3) aboard = 0;
                    aboard += on.Sum(g => g.count);
                    Assert.That(aboard, Is.LessThanOrEqualTo(Places), $"{hour}:00, place {i}");
                }
            }
        }

        [Test]
        public void PlacesOffTheRoundHaveNobody()
        {
            Assert.That(ThroughLines.Boarding(Mode, Places, Noon, 6, 3, 6), Is.Empty);
            Assert.That(ThroughLines.Boarding(Mode, Places, Noon, 6, 3, -1), Is.Empty);
            Assert.That(ThroughLines.Boarding(Mode, Places, Noon, 6, -1, 0), Is.Empty);
        }

        [Test]
        public void ATicketIsByTheKilometresBeyondTheEdgesItTouches()
        {
            long Fare(int from, int to) => ThroughLines.FareCents(Mode, from, to, 2, 100, 300);
            Assert.That(Fare(0, 2), Is.EqualTo(OutsideLinks.FareCents(Mode, 400)), "end to end");
            Assert.That(Fare(2, 0), Is.EqualTo(OutsideLinks.FareCents(Mode, 400)));
            Assert.That(Fare(0, 1), Is.EqualTo(OutsideLinks.FareCents(Mode, 100)), "from the near town");
            Assert.That(Fare(1, 2), Is.EqualTo(OutsideLinks.FareCents(Mode, 300)), "to the far town");
            Assert.That(ThroughLines.AverageFareCents(Mode, 100, 300, false), Is.EqualTo(Fare(0, 2)));
            Assert.That(ThroughLines.AverageFareCents(Mode, 100, 300, true), Is.InRange(Fare(0, 1), Fare(0, 2)));
        }

        [Test]
        public void TheRoundHasTheTimeAndTheWayBeyondBothEnds()
        {
            const int near = 100, far = 300;
            float nearSeconds = OutsideLinks.OutsideSeconds(Mode, near), farSeconds = OutsideLinks.OutsideSeconds(Mode, far);
            LineGeometry g = LineGeometry.FromLegs(Mode, new List<float> { 10_000f, 10_000f }, new List<float> { 200f + nearSeconds, 200f + farSeconds }, 0f, 2, 0, 1, far, near);
            Assert.That(g.NearKm, Is.EqualTo(near));
            Assert.That(g.CallsOnMap, Is.False);
            Assert.That(g.RoundKm, Is.EqualTo(20 + 2 * near + 2 * far).Within(0.01));
            Assert.That(g.OnMapKm, Is.EqualTo(20).Within(0.01));
            Assert.That(g.FarRestSeconds, Is.EqualTo(2 * OutsideLinks.FarLayoverSeconds(Mode)), "a rest at each town");
            Assert.That(g.DrivingSeconds + g.FarRestSeconds, Is.EqualTo(400 + nearSeconds + farSeconds).Within(0.5));

            LineGeometry planned = LineGeometry.FromStraightLine(Mode, 20_000, 2, 2, 50, detour: 1, outsideKm: far, nearKm: near);
            Assert.That(planned.RoundKm, Is.EqualTo(g.RoundKm).Within(0.01), "before it runs too");
            Assert.That(planned.DrivingSeconds, Is.EqualTo(g.DrivingSeconds).Within(1));
            Assert.That(planned.FarRestSeconds, Is.EqualTo(g.FarRestSeconds).Within(1));
        }

        [Test]
        public void ItsTrainsRestOnlyBeyondTheMap()
        {
            var plan = new ServicePlan(Mode, 5_000f, 2, 0, leavesMap: true, bothEnds: true);
            Assert.That(plan.Rests, Is.Zero);
            Assert.That(plan.CycleSeconds, Is.EqualTo(5_000f).Within(1f));
        }

        [Test]
        public void ABoardCountsTheTimeAwayAtBothEnds()
        {
            const float nearAway = 1_800f, farAway = 3_600f;
            var legs = new[] { 120f + nearAway, 120f, 120f + farAway, 120f }; // near edge, station, far edge, station
            List<float> Next(BoardVehicle v) => DepartureBoard.Estimate(7, legs, new[] { 0, 2 }, 60f, 300, _ => -1f,
                new List<BoardVehicle> { v }, new[] { 1 }, 1, 2, farAway, nearAway).ConvertAll(d => d.Seconds);

            Assert.That(Next(new BoardVehicle { At = 0, WaitSeconds = 600f }), Is.EqualTo(new[] { 600f + 120f }), "away beyond the near end");
            Assert.That(Next(new BoardVehicle { At = 0, OnLeg = true, LegElapsedSeconds = 30f }), Is.EqualTo(new[] { 90f }), "in again");
            Assert.That(Next(new BoardVehicle { At = 3, OnLeg = true, LegElapsedSeconds = 20f }), Is.EqualTo(new[] { 100f + nearAway + 120f }), "out at the near end, away, and in again");
        }

        [Test]
        public void TrainsStartFromEitherEndInTurn()
        {
            Assert.That(Enumerable.Range(0, 4).Select(i => ThroughLines.StartsAt(i, 3)), Is.EqualTo(new[] { 0, 3, 0, 3 }));
            Assert.That(ThroughLines.SameEnd(10f, 20f, 10.5f, 20f), Is.True);
            Assert.That(ThroughLines.SameEnd(-1_000f, 0f, 1_000f, 0f), Is.False);
        }
    }
}
