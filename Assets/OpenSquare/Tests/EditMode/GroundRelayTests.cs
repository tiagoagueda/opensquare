using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>What relaying the roads and poles that go along with moved ground costs (issue #1808, <see cref="GroundRelay"/>).</summary>
    public class GroundRelayTests
    {
        static CrossSection Street()
        {
            var s = new CrossSection();
            s.Lanes.Add(new LaneSpec { Type = LaneType.Driving, Width = 3.5f, Direction = LaneDirection.Forward });
            s.Lanes.Add(new LaneSpec { Type = LaneType.Driving, Width = 3.5f, Direction = LaneDirection.Backward });
            return s;
        }

        [Test]
        public void ARoadCostsAShareOfBuildingItAndNotItsPipes()
        {
            CrossSection street = Street();
            double plain = GroundRelay.CentsPerMetre(street);
            Assert.That(plain, Is.EqualTo(RoadCosts.Build(street, 1000.0).Total / 1000.0 * GroundRelay.RoadShare).Within(0.01));
            Assert.That(plain, Is.GreaterThan(0.0));
            street.Modules.Add(new UndergroundModule { Kind = UtilityKind.Water, Rating = 150 });
            Assert.That(RoadCosts.Build(street, 1000.0).Total / 1000.0 * GroundRelay.RoadShare, Is.GreaterThan(plain + 1.0));
            Assert.That(GroundRelay.CentsPerMetre(street), Is.EqualTo(plain).Within(0.01), "they stay in the ground, and go along for nothing");
        }

        [Test]
        public void APoleCostsOneSpanOfItsLine()
        {
            Assert.That(GroundRelay.SupportCents(UtilityCatalog.Line("power.lv_overhead")), Is.EqualTo(1_000_00.0));
            Assert.That(GroundRelay.SupportCents(UtilityCatalog.Line("power.mv_overhead")), Is.EqualTo(3_600_00.0));
            Assert.That(GroundRelay.SupportCents(UtilityCatalog.Line("power.vhv_400_overhead")), Is.EqualTo(360_000_00.0));
            Assert.That(GroundRelay.SupportCents(UtilityCatalog.Line("power.mv_cable")), Is.Zero, "a cable goes along for nothing");
            Assert.That(GroundRelay.SupportsBetween(UtilityCatalog.Line("power.mv_overhead"), 240f), Is.EqualTo(2));
            Assert.That(GroundRelay.SupportsBetween(UtilityCatalog.Line("power.mv_overhead"), 50f), Is.Zero);
        }

        [Test]
        public void ItIsRelaidOnceInOnePieceOfWork()
        {
            var work = new RelayWork();
            double paid = 0.0;
            for (int k = 0; k < 40; k++) paid += work.Move(1, 0, 3, k % 2 == 0 ? 0.05f : -0.05f, 1000.0);
            Assert.That(paid, Is.EqualTo(1000.0).Within(0.01), "two metres up and down in all: once");
            Assert.That(work.Move(1, 1, 3, -0.1f, 1000.0), Is.EqualTo(200.0).Within(0.01), "the next stretch, a fifth of the way");
            Assert.That(work.Move(1, 2, 3, 6f, 1000.0), Is.EqualTo(1000.0).Within(0.01), "however far at once");
            Assert.That(work.Move(2, 0, 1, 0f, 1000.0), Is.Zero);
            Assert.That(work.PartsOf(1, 9), Is.EqualTo(3), "counted as at first");
        }

        /// <summary>The tool's steps, ten a second of real time, with the button held ten seconds: at the ticks each falls on.</summary>
        static int Strokes(int framesPerSecond, int speed, System.Func<int, int> number)
        {
            StrokeCount count = default;
            int strokes = 0, steps = 0;
            double at = 0.0, next = 0.0, ticks = 0.0;
            for (int frame = 0; frame < framesPerSecond * 10; frame++)
            {
                at += 1.0 / framesPerSecond;
                ticks += speed * 30.0 / framesPerSecond;
                if (at < next) continue;
                next = at + 0.1;
                if (!count.GoesOn(number(steps), (ulong)ticks)) strokes++;
                count = count.With(number(steps), (ulong)ticks);
                steps++;
            }

            return strokes;
        }

        [Test]
        public void AHeldButtonIsOneStrokeAtAnySpeedAndFrameRateAndWhilePaused()
        {
            foreach (int fps in new[] { 60, 45, 30, 20, 5 })
            foreach (int speed in new[] { 0, 1, 2, 4, 8, 16 }) Assert.That(Strokes(fps, speed, _ => 7), Is.EqualTo(1), $"{fps} frames a second at {speed}x (0: paused)");
        }

        [Test]
        public void EachPressIsAStrokeOfItsOwnAlsoWhilePaused()
        {
            Assert.That(Strokes(60, 0, step => 1 + step / 10), Is.GreaterThan(5));
            Assert.That(StrokeCount.After(0), Is.EqualTo(1));
            Assert.That(StrokeCount.After(41), Is.EqualTo(42));
            Assert.That(StrokeCount.After(int.MaxValue), Is.EqualTo(1));
            Assert.That(new StrokeCount().With(0, 5).GoesOn(0, 5), Is.False, "a step without a number stands alone");
        }

        [Test]
        public void ANumberThatNeverChangesDoesNotRelayForNothingForEver()
        {
            StrokeCount count = default;
            int begun = 0;
            for (int k = 0; k < 2 * StrokeCount.MostSteps + 1; k++)
            {
                if (!count.GoesOn(1, 50)) begun++;
                count = count.With(1, 50); // paused: the tick stands still
            }

            Assert.That(begun, Is.EqualTo(3), "by its steps");
            count = new StrokeCount().With(1, 50);
            Assert.That(count.GoesOn(1, 50 + StrokeCount.LongestTicks), Is.True);
            Assert.That(count.GoesOn(1, 51 + StrokeCount.LongestTicks), Is.False, "and by its age, however few they are");
            Assert.That(count.With(1, 51 + StrokeCount.LongestTicks).Steps, Is.EqualTo(1));
        }
    }
}
