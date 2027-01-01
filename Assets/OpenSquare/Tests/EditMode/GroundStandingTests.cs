using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>What stands on and under the ground stops what would move it (issue #1808, <see cref="GroundStanding"/>).</summary>
    public class GroundStandingTests
    {
        const string House = "A house.", Metro = "A metro.";

        static float Flat(float x, float z) => 100f;

        static GroundStanding WithHouse(float x0 = 0f, float z0 = 0f, float x1 = 12f, float z1 = 10f)
        {
            var s = new GroundStanding();
            s.AddSite(House, new[] { x0, x1, x1, x0 }, new[] { z0, z0, z1, z1 });
            return s;
        }

        /// <summary>A brush: so many metres in the middle, none at the rim.</summary>
        static MovedGround Brush(float x, float z, float radius, float metres, float step = 4f) =>
            MovedGround.Shaped(x - radius, z - radius, x + radius, z + radius, step, (px, pz) =>
            {
                float d = (float)Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)) / radius;
                return d >= 1f ? 0f : metres * (1f - d);
            });

        [Test]
        public void NoGroundMovesUnderABuildingHoweverLittle()
        {
            GroundStanding s = WithHouse();
            Assert.That(s.Judge(Brush(6f, 5f, 40f, -5f), Flat).Reason, Is.EqualTo(House));
            Assert.That(s.Judge(Brush(6f, 5f, 40f, 0.01f), Flat).Reason, Is.EqualTo(House), "raising it a little buries it by the hundredth step");
            Assert.That(s.Judge(Brush(50f, 5f, 42f, -5f), Flat).Allowed, Is.False, "a corner is enough");
            Assert.That(s.Judge(Brush(80f, 5f, 40f, -5f), Flat).Allowed, Is.True, "beside it anything goes");
            Assert.That(s.Judge(new MovedGround(0f, 0f, 8f), Flat).Allowed, Is.True, "nothing moved");
        }

        [Test]
        public void ASmallBuildingBetweenTwoSamplesIsFoundAndMarked()
        {
            GroundStanding s = WithHouse(3f, 3f, 5f, 5f);
            var moved = new MovedGround(0f, 0f, 16f);
            moved.Set(0, 0, -1f);
            GroundVerdict v = s.Judge(moved, Flat);
            Assert.That(v.Things.Single().X, Is.EqualTo(4f));
            Assert.That(v.Things.Single().RadiusM, Is.GreaterThanOrEqualTo(1.4f));
        }

        [Test]
        public void ATunnelKeepsItsCoverAndMayBeFilledOver()
        {
            var s = new GroundStanding();
            // A tube whose roof is 5 m down.
            s.AddBelow(new UndergroundVolume(new UndergroundOwner(UndergroundKind.Tunnel, 1), new Vector3(-100f, 92f, 0f), new Vector3(100f, 92f, 0f), 3f, 3f), Metro);
            Assert.That(s.Judge(Brush(0f, 0f, 30f, -2f), Flat).Allowed, Is.True, "3 m left");
            Assert.That(s.Judge(Brush(0f, 0f, 30f, -4f), Flat).Reason, Is.EqualTo(Metro));
            Assert.That(s.Judge(Brush(0f, 0f, 30f, 20f), Flat).Allowed, Is.True, "a hill over it does no harm");
            Assert.That(s.Judge(Brush(0f, 60f, 30f, -20f), Flat).Allowed, Is.True, "a pit beside it");
        }

        [Test]
        public void WhatReachesTheSurfaceHoldsTheGroundOverIt()
        {
            var s = new GroundStanding();
            s.AddBelow(UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Station, 1), 0f, 0f, Vector2.UnitY, 60f, 20f, 99.8f, 85f), "A station.");
            Assert.That(s.Judge(Brush(0f, 0f, 20f, 1f), Flat).Reason, Is.EqualTo("A station."), "its entrance would be buried");
        }

        static RoadOnGround Road(float maxGrade, float z = 0f, bool curve = false, bool isFixed = false, Func<float, float> bed = null)
        {
            const int n = 51;
            var r = new RoadOnGround
            {
                Xs = new float[n], Zs = new float[n], Ys = new float[n], Ts = new float[n], Beds = new RoadOnGround.Bed[n], HalfWidth = 4f, MaxGrade = maxGrade, Fixed = isFixed,
            };
            for (int k = 0; k < n; k++)
            {
                r.Xs[k] = -100f + 4f * k;
                r.Zs[k] = z;
                r.Ys[k] = 100f + (bed?.Invoke(r.Xs[k]) ?? 0f);
                r.Ts[k] = k / (n - 1f);
            }

            r.EvenGrade = curve;
            return r;
        }

        static GroundStanding With(RoadOnGround road)
        {
            var s = new GroundStanding();
            s.AddRoad(road);
            return s;
        }

        [Test]
        public void ARoadMayMoveWithItsGroundUpToTheSteepestSlopeOfItsType()
        {
            // 2 m over 40 m is five in a hundred; 6 m is fifteen.
            Assert.That(With(Road(0.08f)).Judge(Brush(0f, 0f, 40f, 2f), Flat).Allowed, Is.True);
            Assert.That(With(Road(0.08f)).Judge(Brush(0f, 0f, 40f, 6f), Flat).Reason, Is.EqualTo(GroundStanding.TooSteep));
            Assert.That(With(Road(0.025f)).Judge(Brush(0f, 0f, 40f, 2f), Flat).Reason, Is.EqualTo(GroundStanding.TooSteep), "a railway takes less");
            Assert.That(With(Road(0.08f)).Judge(Brush(0f, 0f, 400f, 20f, 8f), Flat).Allowed, Is.True, "no fixed height: a long even rise is fine");
            Assert.That(With(Road(0.08f)).Judge(Brush(0f, 60f, 40f, 6f), Flat).Allowed, Is.True, "beside it");
        }

        [Test]
        public void ManySmallStepsStopAtTheSameSlope()
        {
            RoadOnGround road = Road(0.08f);
            GroundStanding s = With(road);
            MovedGround step = Brush(0f, 0f, 40f, 0.5f);
            int steps = 0;
            while (steps < 100 && s.Judge(step, Flat).Allowed)
            {
                for (int k = 0; k < road.Ys.Length; k++) road.Ys[k] += GroundStanding.RoadMove(road, k, step);
                steps++;
            }

            Assert.That(steps, Is.EqualTo(6), "3.2 m over 40 m is the most");
            Assert.That(s.Judge(Brush(0f, 0f, 40f, -0.5f), Flat).Allowed, Is.True, "and it may be taken down again");
        }

        [Test]
        public void ATooSteepRoadMayBeEased()
        {
            GroundStanding s = With(Road(0.08f, bed: x => Math.Max(0f, 6f * (1f - Math.Abs(x) / 40f))));
            Assert.That(s.Judge(Brush(0f, 0f, 40f, 0.5f), Flat).Allowed, Is.False);
            Assert.That(s.Judge(Brush(0f, 0f, 40f, -0.5f), Flat).Allowed, Is.True);
        }

        [Test]
        public void ARoadOnToABridgeOrBesideAPlatformStays()
        {
            Assert.That(With(Road(0.08f, isFixed: true)).Judge(Brush(0f, 0f, 40f, 0.1f), Flat).Reason, Is.EqualTo(GroundStanding.RoadFixed));
            RoadOnGround bridge = Road(0.08f, isFixed: true, bed: x => 6f);
            for (int k = 0; k < bridge.Beds.Length; k++) bridge.Beds[k] = RoadOnGround.Bed.Deck;
            Assert.That(With(bridge).Judge(Brush(0f, 0f, 40f, -3f), Flat).Allowed, Is.True, "a cutting under a bridge");
            Assert.That(With(bridge).Judge(Brush(0f, 0f, 40f, 5f), Flat).Reason, Is.EqualTo(GroundStanding.BuriesBridge));
        }

        [Test]
        public void ARoadTiltedSidewaysTooMuchIsRefused()
        {
            // The rim of a deep brush falls across the road, which itself hardly climbs.
            var moved = MovedGround.Shaped(-100f, -8f, 100f, 8f, 4f, (x, z) => z * 0.2f);
            Assert.That(With(Road(0.08f)).Judge(moved, Flat).Reason, Is.EqualTo(GroundStanding.TooSteep));
        }

        [Test]
        public void ARoadOfEvenGradeFollowsItsEnds()
        {
            RoadOnGround road = Road(0.08f, curve: true);
            var all = MovedGround.Shaped(-120f, -20f, 120f, 20f, 4f, (x, z) => 2f);
            Assert.That(GroundStanding.RoadMove(road, 25, all), Is.EqualTo(2f).Within(1e-4f));
            MovedGround middle = Brush(0f, 0f, 20f, 2f);
            Assert.That(GroundStanding.RoadMove(road, 25, middle), Is.EqualTo(0f), "its ends stay, and the ground between them is graded back to it");
            MovedGround end = Brush(-100f, 0f, 40f, 2f);
            Assert.That(GroundStanding.RoadMove(road, 25, end), Is.EqualTo(1f).Within(1e-4f), "half way between an end that rises and one that stays");
        }

        /// <summary>A levee across x = 0: a crest three metres wide and sides of 1 in 3.</summary>
        static MovedGround Levee(float high) =>
            MovedGround.By(-60f, -60f, 60f, 60f, 1f, (x, z) => Math.Max(0f, high - Math.Max(0f, Math.Abs(x) - 1.5f) / 3f));

        [Test]
        public void ALeveeOverARoadIsHeldToTheRoadsSteepestSlope()
        {
            Assert.That(With(Road(0.08f)).Judge(Levee(5f), Flat, true).Reason, Is.EqualTo(GroundStanding.TooSteep), "1 in 3");
            Assert.That(With(Road(0.4f)).Judge(Levee(5f), Flat, true).Allowed, Is.True, "a stair climbs it");
            Assert.That(With(Road(0.08f, isFixed: true)).Judge(Levee(5f), Flat, true).Reason, Is.EqualTo(GroundStanding.RoadFixed));
            Assert.That(With(Road(0.08f, curve: true)).Judge(Levee(5f), Flat, true).Reason, Is.EqualTo(GroundStanding.AlongRoad), "a road of even grade does not go over it");
            Assert.That(With(Road(0.08f, z: 80f)).Judge(Levee(5f), Flat, true).Allowed, Is.True, "beside its end");
            RoadOnGround bridge = Road(0.08f, isFixed: true, bed: x => 4f);
            for (int k = 0; k < bridge.Beds.Length; k++) bridge.Beds[k] = RoadOnGround.Bed.Deck;
            Assert.That(With(bridge).Judge(Levee(5f), Flat, true).Reason, Is.EqualTo(GroundStanding.BuriesBridge));
            Assert.That(WithHouse(10f, 0f, 22f, 10f).Judge(Levee(5f), Flat, true).Reason, Is.EqualTo(House), "its foot reaches the house");
        }

        [Test]
        public void TheGroundThatFollowsAnEvenRoadKeepsTheCoverOfWhatLiesBelow()
        {
            // The road's middle, a hundred metres from the brush, goes half as far as its end.
            GroundStanding Over(float roof)
            {
                GroundStanding s = With(Road(0.08f, curve: true));
                s.AddBelow(new UndergroundVolume(new UndergroundOwner(UndergroundKind.Tunnel, 1), new Vector3(0f, 97f - roof, -50f), new Vector3(0f, 97f - roof, 50f), 3f, 3f), Metro);
                return s;
            }

            MovedGround end = Brush(-100f, 0f, 60f, -3f);
            Assert.That(Over(2.5f).Judge(end, Flat).Reason, Is.EqualTo(Metro), "2.5 m of cover, and 1.5 m of it would go");
            Assert.That(Over(6f).Judge(end, Flat).Allowed, Is.True, "4.5 m left");
            Assert.That(Over(2.5f).Judge(Brush(-100f, 0f, 60f, 3f), Flat).Allowed, Is.True, "raised, it is better covered");
            Assert.That(Over(2.5f).FollowingArea(end, out float minX, out _, out float maxX, out _), Is.True);
            Assert.That(minX, Is.LessThanOrEqualTo(-100f));
            Assert.That(maxX, Is.GreaterThan(90f), "what stands all along the road is asked about");
        }

        [Test]
        public void TheGroundThatFollowsAnEvenRoadMayNotRiseIntoABridge()
        {
            GroundStanding Under(float deck)
            {
                GroundStanding s = With(Road(0.08f, curve: true));
                RoadOnGround bridge = Road(0.08f, isFixed: true);
                for (int k = 0; k < bridge.Xs.Length; k++)
                {
                    (bridge.Xs[k], bridge.Zs[k]) = (0f, -100f + 4f * k);
                    bridge.Ys[k] = 100f + deck;
                    bridge.Beds[k] = RoadOnGround.Bed.Deck;
                }

                s.AddRoad(bridge);
                return s;
            }

            MovedGround end = Brush(-100f, 0f, 60f, 4f);
            Assert.That(Under(3f).Judge(end, Flat).Reason, Is.EqualTo(GroundStanding.BuriesBridge));
            Assert.That(Under(8f).Judge(end, Flat).Allowed, Is.True);
        }

        /// <summary>The bridge of a canal, a funicular or a monorail keeps its room as a road's does (#1765).</summary>
        [TestCase(0f)]
        [TestCase(0.3f)]
        public void TheGroundMayNotRiseIntoTheBridgeOfAnotherLine(float climb)
        {
            static GroundStanding Under(float underside, float climb)
            {
                var s = new GroundStanding();
                s.AddDeck(new Vector3(-40f, 100f + underside - 40f * climb, 0f), new Vector3(40f, 100f + underside + 40f * climb, 0f), 4f);
                return s;
            }

            GroundStanding high = Under(20f, climb);
            Assert.That(high.Judge(Brush(0f, 0f, 20f, 10f), Flat).Allowed, Is.True, "room is left");
            GroundVerdict into = high.Judge(Brush(0f, 0f, 20f, 25f), Flat);
            Assert.That(into.Reason, Is.EqualTo(GroundStanding.BuriesBridge));
            Assert.That(into.Things.Count, Is.EqualTo(1), "told once");
            Assert.That(high.Judge(Brush(0f, 60f, 40f, 25f), Flat).Allowed, Is.True, "a hill beside it");
            Assert.That(high.Judge(Brush(0f, 0f, 20f, -25f), Flat).Allowed, Is.True, "a pit under it");
            Assert.That(high.JudgeStrip(new[] { 0f, 0f }, new[] { -60f, 60f }, 6f, 3f, false, Flat).Allowed, Is.True, "a canal under it");
            if (climb > 0f)
            {
                Assert.That(high.Judge(Brush(-36f, 0f, 20f, 12f), Flat).Allowed, Is.False, "at its low end");
                Assert.That(high.Judge(Brush(36f, 0f, 20f, 12f), Flat).Allowed, Is.True, "at its high end");
            }
        }

        [Test]
        public void TheGroundThatFollowsAnEvenRoadMayNotRiseIntoTheBridgeOfAnotherLine()
        {
            GroundStanding Under(float underside)
            {
                GroundStanding s = With(Road(0.08f, curve: true));
                s.AddDeck(new Vector3(0f, 100f + underside, -100f), new Vector3(0f, 100f + underside, 100f), 4f);
                return s;
            }

            MovedGround end = Brush(-100f, 0f, 60f, 4f);
            Assert.That(Under(1.5f).Judge(end, Flat).Reason, Is.EqualTo(GroundStanding.BuriesBridge));
            Assert.That(Under(6.5f).Judge(end, Flat).Allowed, Is.True);
        }

        [Test]
        public void TheGroundBesideARoadIsGradedOnlyAsFarAsItMust()
        {
            RoadOnGround road = Road(0.08f, curve: true);
            var ys = new float[road.Xs.Length];
            for (int k = 0; k < ys.Length; k++) ys[k] = 96.5f;
            var moved = MovedGround.Shaped(-120f, -20f, 120f, 20f, 4f, (x, z) => -3.5f);
            RoadBed.Piece piece = RoadBed.Pieces(road, moved, 16f).First();
            Assert.That(RoadBed.Height(road, ys, piece, -90f, 2f, 100f, 16f), Is.EqualTo(96.5f), "the bed");
            Assert.That(RoadBed.Height(road, ys, piece, -90f, 8f, 100f, 16f), Is.EqualTo(96.5f + 4f / 1.5f).Within(1e-3f), "four metres from the kerb: a slope of 1 in 1.5");
            Assert.That(RoadBed.Height(road, ys, piece, -90f, 10f, 100f, 16f), Is.EqualTo(100f), "and beyond it stays");
            GroundStanding house = WithHouse(-95f, 6f, -85f, 16f);
            Assert.That(house.StandsNear(-90f, 4.5f, 2f), Is.True, "a sample there moves some of the house's ground");
            Assert.That(house.StandsNear(-90f, 3.5f, 2f), Is.False);
        }

        [Test]
        public void ACanalAsksForABridgeAndABridgeLetsItPass()
        {
            float[] xs = { 0f, 0f }, zs = { -80f, 80f };
            RoadOnGround road = Road(0.08f);
            Assert.That(With(road).JudgeStrip(xs, zs, 6f, 3f, false, Flat).Reason, Is.EqualTo(GroundStanding.BridgeFirst));
            for (int k = 0; k < road.Beds.Length; k++) road.Beds[k] = RoadOnGround.Bed.Deck;
            Assert.That(With(road).JudgeStrip(xs, zs, 6f, 3f, false, Flat).Allowed, Is.True);
            Assert.That(WithHouse().JudgeStrip(xs, zs, 6f, 3f, false, Flat).Reason, Is.EqualTo(House));
            Assert.That(WithHouse(40f, 0f, 52f, 10f).JudgeStrip(xs, zs, 6f, 3f, false, Flat).Allowed, Is.True);
        }

        [Test]
        public void AFloodWallMayCrossARoadButNotRunAlongIt()
        {
            GroundStanding s = With(Road(0.08f));
            Assert.That(s.JudgeStrip(new[] { 0f, 0f }, new[] { -80f, 80f }, 0.5f, 3f, true, Flat).Allowed, Is.True, "a gate goes there");
            Assert.That(s.JudgeStrip(new[] { -90f, 90f }, new[] { 1f, 1f }, 0.5f, 3f, true, Flat).Reason, Is.EqualTo(GroundStanding.AlongRoad));
        }

        [Test]
        public void AThinWallThroughABuildingOrATunnelIsRefused()
        {
            Assert.That(WithHouse().JudgeStrip(new[] { 6f, 6f }, new[] { -80f, 80f }, 0.3f, 1f, true, Flat).Reason, Is.EqualTo(House));
            var s = new GroundStanding();
            s.AddBelow(new UndergroundVolume(new UndergroundOwner(UndergroundKind.Tunnel, 1), new Vector3(-100f, 92f, 0f), new Vector3(100f, 92f, 0f), 3f, 3f), Metro);
            Assert.That(s.JudgeStrip(new[] { 0f, 0f }, new[] { -80f, 80f }, 0.3f, 2f, true, Flat).Allowed, Is.True, "a shallow foundation over it");
            Assert.That(s.JudgeStrip(new[] { 0f, 0f }, new[] { -80f, 80f }, 0.3f, 8f, true, Flat).Reason, Is.EqualTo(Metro), "sheet piles into it");
        }

        [Test]
        public void APitAsksPointByPoint()
        {
            GroundStanding s = WithHouse();
            s.AddRoad(Road(0.08f, z: 50f));
            s.AddBelow(new UndergroundVolume(new UndergroundOwner(UndergroundKind.Tunnel, 1), new Vector3(-100f, 80f, 100f), new Vector3(100f, 80f, 100f), 3f, 3f), Metro);
            Assert.That(s.WhyNotDig(5f, 5f, 1f, 100f), Is.EqualTo(House));
            Assert.That(s.WhyNotDig(5f, 25f, 50f, 100f), Is.Null);
            Assert.That(s.WhyNotDig(5f, 52f, 1f, 100f), Is.EqualTo(GroundStanding.AlongRoad));
            Assert.That(s.WhyNotDig(5f, 101f, 10f, 100f), Is.Null);
            Assert.That(s.WhyNotDig(5f, 101f, 16f, 100f), Is.EqualTo(Metro));
        }

        [Test]
        public void MovedGroundReadsAPlansNewDeltasAgainstTheGroundAsItIs()
        {
            var moved = new MovedGround(0f, 0f, 8f);
            moved.Set(3, 4, -2f);
            Assert.That(moved.At(24f, 32f), Is.EqualTo(-2f));
            Assert.That(moved.At(28f, 32f), Is.EqualTo(-1f).Within(1e-5f), "half way to a sample that stays");
            Assert.That(moved.At(100f, 32f), Is.EqualTo(0f));
            Assert.That(moved.MinX, Is.EqualTo(16f));
            Assert.That(moved.MaxZ, Is.EqualTo(40f));
        }

        [Test]
        public void DiggingPointByPointAnswersTheSameHoweverMuchThereIs()
        {
            // Every answer against a check that looks at one thing at a time, in the order they were added.
            var random = new Random(11);
            float Next(float most) => (float)random.NextDouble() * most;
            var all = new GroundStanding();
            var single = new System.Collections.Generic.List<GroundStanding>();
            void Add(Action<GroundStanding> thing)
            {
                var one = new GroundStanding();
                thing(one);
                thing(all);
                single.Add(one);
            }

            for (int k = 0; k < 60; k++)
            {
                float x = Next(600f), z = Next(600f), w = 4f + Next(40f), d = 4f + Next(40f);
                string why = "House " + k;
                Add(s => s.AddSite(why, new[] { x, x + w, x + w + 3f, x }, new[] { z, z, z + d, z + d }));
            }

            for (int k = 0; k < 12; k++)
            {
                var a = new Vector3(Next(600f), 85f + Next(15f), Next(600f));
                var b = new Vector3(Next(600f), 85f + Next(15f), Next(600f));
                string why = "Tunnel " + k;
                Add(s => s.AddBelow(new UndergroundVolume(new UndergroundOwner(UndergroundKind.Tunnel, k + 1), a, b, 4f, 3f), why));
            }

            for (int k = 0; k < 20; k++)
            {
                float x = Next(600f), z = Next(600f), angle = Next(6.28f);
                var road = new RoadOnGround { Xs = new float[80], Zs = new float[80], Ys = new float[80], Ts = new float[80], Beds = new RoadOnGround.Bed[80], HalfWidth = 3f + Next(8f) };
                for (int n = 0; n < 80; n++)
                {
                    road.Xs[n] = x + 4f * n * (float)Math.Cos(angle);
                    road.Zs[n] = z + 4f * n * (float)Math.Sin(angle);
                    road.Beds[n] = n > 60 ? RoadOnGround.Bed.Deck : RoadOnGround.Bed.Ground;
                }

                Add(s => s.AddRoad(road));
            }

            int stopped = 0;
            for (int n = 0; n < 20_000; n++)
            {
                float x = Next(640f) - 20f, z = Next(640f) - 20f;
                string expected = single.Select(s => s.WhyNotDig(x, z, 5f, 100f)).FirstOrDefault(why => why != null);
                if (expected != null) stopped++;
                Assert.That(all.WhyNotDig(x, z, 5f, 100f), Is.EqualTo(expected), $"at {x}, {z}");
            }

            Assert.That(stopped, Is.InRange(2_000, 18_000));
        }

        [Test]
        public void AskingAboutEveryPointOfAPitInATownIsQuick()
        {
            var s = new GroundStanding();
            for (int k = 0; k < 3_000; k++)
            {
                float x = k % 60 * 30f, z = k / 60 * 30f;
                s.AddSite(House, new[] { x, x + 10f, x + 10f, x }, new[] { z, z, z + 10f, z + 10f });
            }

            for (int k = 0; k < 60; k++)
            {
                var road = new RoadOnGround { Xs = new float[450], Zs = new float[450], Ys = new float[450], Ts = new float[450], Beds = new RoadOnGround.Bed[450], HalfWidth = 5f };
                for (int n = 0; n < 450; n++) (road.Xs[n], road.Zs[n]) = (4f * n, 20f + 30f * k);
                s.AddRoad(road);
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            int stopped = 0;
            for (float z = 0f; z < 1_800f; z += 4f)
            for (float x = 0f; x < 1_800f; x += 4f)
                if (s.WhyNotDig(x, z, 80f, 100f) != null) stopped++;
            TestContext.WriteLine($"{450 * 450} points, {stopped} taken, {clock.ElapsedMilliseconds} ms");
            Assert.That(stopped, Is.GreaterThan(0));
            Assert.That(clock.ElapsedMilliseconds, Is.LessThan(5_000), "looking at every road point each time takes minutes");
        }
    }
}
