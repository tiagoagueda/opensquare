using System;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The terraform brush works around plots and leaves no sheer edge beside them (issue #1808, <see cref="SparedGround"/>).</summary>
    public class SparedGroundTests
    {
        const float Step = 4f, Radius = 100f;
        const string House = "A house.", Levee = "A levee.";

        /// <summary>Ground on samples 4 m apart, from -200 to 200 both ways.</summary>
        sealed class Field
        {
            const int N = 101;
            readonly float[] m_Y = new float[N * N];

            public Field(Func<float, float, float> ground)
            {
                for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++) m_Y[j * N + i] = ground(i * Step - 200f, j * Step - 200f);
            }

            public float At(float x, float z)
            {
                float fx = Math.Max(0f, Math.Min(N - 1.001f, (x + 200f) / Step)), fz = Math.Max(0f, Math.Min(N - 1.001f, (z + 200f) / Step));
                int i = (int)fx, j = (int)fz;
                float tx = fx - i, tz = fz - j;
                return (m_Y[j * N + i] * (1f - tx) + m_Y[j * N + i + 1] * tx) * (1f - tz) + (m_Y[(j + 1) * N + i] * (1f - tx) + m_Y[(j + 1) * N + i + 1] * tx) * tz;
            }

            public void Move(MovedGround moved)
            {
                for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++) m_Y[j * N + i] += moved.At(i * Step - 200f, j * Step - 200f);
            }
        }

        static MovedGround Brush(float metres, SparedGround spared, float x = 0f, float z = 0f, float radius = Radius) =>
            MovedGround.Shaped(-200f, -200f, 200f, 200f, Step, (px, pz) =>
            {
                float d = (float)Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)) / radius;
                float change = d >= 1f ? 0f : metres * Math.Min(1f, 2f * (1f - d));
                return spared?.Limit(px, pz, change, SparedGround.ReachOf(Step)) ?? change;
            });

        static float[] Box(float a, float b, bool across) => across ? new[] { a, b, b, a } : new[] { a, a, b, b };

        static GroundStanding WithHouse(float x = 0f, float z = 0f)
        {
            var s = new GroundStanding();
            s.AddSite(House, Box(x - 5f, x + 5f, true), Box(z - 5f, z + 5f, false), Box(x - 10f, x + 10f, true), Box(z - 10f, z + 10f, false));
            return s;
        }

        [TestCase(0.5f)]
        [TestCase(-0.5f)]
        public void ALongStrokeLeavesThePlotAndAnEmbankmentBesideIt(float metres)
        {
            var field = new Field((x, z) => 100f);
            GroundStanding standing = WithHouse();
            for (int k = 0; k < 60; k++) field.Move(Brush(metres, standing.Spare(field.At, 80f)));
            for (float z = -10f; z <= 10f; z += 1f)
            for (float x = -10f; x <= 10f; x += 1f) Assert.That(field.At(x, z), Is.EqualTo(100f), "nothing of the plot moves, not between two samples either");
            float before = 0f;
            for (float x = 10f; x <= 50f; x += 1f)
            {
                float rise = Math.Abs(field.At(x, 0f) - 100f);
                Assert.That(rise - before, Is.LessThanOrEqualTo(SparedGround.Slope + 1e-3f), $"no edge at {x}");
                before = rise;
            }

            Assert.That(before, Is.GreaterThan(20f), "and the rest moves");
        }

        [Test]
        public void GroundThatIsSteeperAlreadyMayOnlyComeNearer()
        {
            var field = new Field((x, z) => x > 20f ? 130f : 100f);
            SparedGround spared = WithHouse().Spare(field.At, 80f);
            Assert.That(spared.Limit(24f, 0f, 1f, 2f), Is.EqualTo(0f));
            Assert.That(spared.Limit(24f, 0f, -1f, 2f), Is.EqualTo(-1f));
            Assert.That(spared.Limit(24f, 0f, 1f, 2f, -29f), Is.EqualTo(1f).Within(1e-3f), "moved down already by the same works");
        }

        [Test]
        public void ABrushOnPlotsAloneMovesNothingAndSaysWhy()
        {
            GroundStanding standing = WithHouse();
            var field = new Field((x, z) => 100f);
            Assert.That(Brush(1f, standing.Spare(field.At, 80f), radius: 9f).None, Is.True);
            Assert.That(standing.AllSpared(Brush(1f, null, radius: 9f)).Reason, Is.EqualTo(House));
            Assert.That(standing.AllSpared(Brush(1f, null, 16f, 0f, 5f)).Reason, Is.EqualTo(GroundStanding.NoSteeper), "beside it");
        }

        [Test]
        public void AWallOrCanalStillRefusesTheBrush()
        {
            GroundStanding standing = WithHouse();
            standing.AddLine(Levee, new[] { 40f, 40f }, new[] { -50f, 50f }, 4f, refuses: true);
            var field = new Field((x, z) => 100f);
            Assert.That(standing.Judge(Brush(1f, standing.Spare(field.At, 80f)), field.At).Reason, Is.EqualTo(Levee));
        }

        static RoadOnGround Road(float x0, float x1, float z, bool evenGrade = false)
        {
            int n = (int)((x1 - x0) / 4f) + 1;
            var r = new RoadOnGround { Xs = new float[n], Zs = new float[n], Ys = new float[n], Ts = new float[n], Beds = new RoadOnGround.Bed[n], HalfWidth = 4f, MaxGrade = 0.1f, EvenGrade = evenGrade };
            for (int k = 0; k < n; k++) (r.Xs[k], r.Zs[k], r.Ys[k], r.Ts[k]) = (x0 + 4f * k, z, 100f, k / (n - 1f));
            return r;
        }

        [Test]
        public void AStreetStaysWithItsHousesAndSoDoesTheRoadItLeadsTo()
        {
            GroundStanding standing = WithHouse(-40f);
            RoadOnGround street = Road(-80f, 0f, 15f), next = Road(0f, 80f, 15f), apart = Road(-80f, 80f, -80f);
            foreach (RoadOnGround r in new[] { street, next, apart }) standing.AddRoad(r);
            var field = new Field((x, z) => 100f);
            SparedGround spared = standing.Spare(field.At, 80f);
            MovedGround whole = Brush(1f, null), moved = Brush(1f, spared);
            int rounds = 0;
            while (standing.SpareRoads(spared, whole, moved, field.At) && rounds++ < 12) moved = Brush(1f, spared);
            Assert.That(spared.Holds(street), Is.True);
            Assert.That(spared.Holds(next), Is.True, "it would drop too steeply to the street");
            Assert.That(spared.Holds(apart), Is.False);
            Assert.That(standing.Judge(moved, field.At).Reason, Is.Null);
            Assert.That(moved.At(-20f, 15f), Is.EqualTo(0f));
            Assert.That(moved.At(0f, -30f), Is.EqualTo(1f).Within(0.01f));
        }

        /// <summary>It remembers its answers (issue #1808): asked again, and after a road is added, they are those of one asked for the first time.</summary>
        [Test]
        public void AnAnswerItRemembersIsTheOneItWouldGiveAnew()
        {
            var field = new Field((x, z) => 100f + 0.12f * x + 2f * (float)Math.Sin(z / 17f));
            RoadOnGround[] roads = { Road(-80f, 0f, 15f), Road(0f, 80f, 40f), Road(-60f, 90f, -25f) };
            SparedGround With(int count)
            {
                GroundStanding standing = WithHouse(-40f, -60f);
                standing.AddSite(House, Box(30f, 50f, true), Box(70f, 90f, false));
                SparedGround spared = standing.Spare(field.At, 80f);
                for (int k = 0; k < count; k++) spared.AddRoad(roads[k]);
                return spared;
            }

            SparedGround kept = With(0);
            int held = 0;
            for (int count = 0; count <= roads.Length; count++)
            {
                if (count > 0) kept.AddRoad(roads[count - 1]);
                for (int twice = 0; twice < 2; twice++)
                {
                    SparedGround anew = With(count);
                    for (float z = -120f; z <= 120f; z += 8f)
                    for (float x = -120f; x <= 120f; x += 8f)
                    foreach (float change in new[] { 3f, -3f, 0.2f })
                    foreach (bool plotsOnly in new[] { false, true })
                    {
                        float some = kept.Limit(x, z, change, 5.7f, 0.1f, plotsOnly);
                        Assert.That(some, Is.EqualTo(anew.Limit(x, z, change, 5.7f, 0.1f, plotsOnly)), $"{count} roads, {change} m at {x}, {z}"); // to the bit
                        if (some != change) held++;
                    }
                }
            }

            Assert.That(held, Is.GreaterThan(1000));
        }

        [Test]
        public void ARoadTheBrushItselfMakesTooSteepIsStillRefused()
        {
            GroundStanding standing = WithHouse(-150f);
            standing.AddRoad(Road(-60f, 60f, 0f));
            var field = new Field((x, z) => 100f);
            SparedGround spared = standing.Spare(field.At, 80f);
            MovedGround whole = Brush(-5f, null, radius: 30f), moved = Brush(-5f, spared, radius: 30f);
            Assert.That(standing.SpareRoads(spared, whole, moved, field.At), Is.False);
            Assert.That(standing.Judge(moved, field.At).Reason, Is.EqualTo(GroundStanding.TooSteep));
        }

        [Test]
        public void ARoadOfEvenGradeDoesNotRiseAboveTheHouseBesideIt()
        {
            GroundStanding standing = WithHouse(0f, 16f); // two metres from the kerb, its plot 6 to 26
            RoadOnGround road = Road(-160f, 160f, 0f, evenGrade: true);
            standing.AddRoad(road);
            var field = new Field((x, z) => 100f);
            SparedGround spared = standing.Spare(field.At, 80f);
            MovedGround small = Brush(1f, spared, -160f, 0f, 40f), high = Brush(5f, spared, -160f, 0f, 40f);
            Assert.That(standing.SpareRoads(spared, small, small, field.At), Is.False, "half a metre up at the house");
            Assert.That(standing.SpareRoads(spared, high, high, field.At), Is.True, "two and a half");
        }
    }
}
