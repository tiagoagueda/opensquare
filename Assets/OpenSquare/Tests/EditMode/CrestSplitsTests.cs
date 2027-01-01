using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A long road over several hills is cut in pieces whose curves keep near the ground (#1345).</summary>
    public class CrestSplitsTests
    {
        const float Any = float.PositiveInfinity;

        /// <summary>The ground every 4 m along a curve, as roads are graded, and the one curve fitted to it.</summary>
        static Bezier3 Road(Bezier3 flat, Func<float, float> ground, out float3[] profile)
        {
            int n = (int)math.ceil(flat.Length() / 4f) + 1;
            profile = new float3[n];
            for (int k = 0; k < n; k++)
            {
                profile[k] = flat.Position(k / (float)(n - 1));
                profile[k].y = ground(profile[k].x);
            }

            flat.A.y = profile[0].y;
            flat.D.y = profile[n - 1].y;
            return SurfaceFit.Heights(flat, profile);
        }

        static Bezier3 Straight(float length) => Bezier3.Line(float3.zero, new float3(length, 0f, 0f));

        static Func<float, float> Hills(float height, float apart) => x => 20f + height * 0.5f * (1f - math.cos(x / apart * 2f * math.PI));

        static float Gap(Bezier3 c, float3[] profile, int from, int to)
        {
            float worst = 0f;
            for (int k = from; k <= to; k++) worst = math.max(worst, math.abs(c.Position((k - from) / (float)(to - from)).y - profile[k].y));
            return worst;
        }

        static float Grade(float3 d) => d.y / math.length(d.xz);

        static void AssertFollows(Bezier3 road, float3[] profile, List<Bezier3> pieces, List<float> cuts, float steepest)
        {
            int last = profile.Length - 1, from = 0;
            Assert.That(cuts.Count, Is.EqualTo(pieces.Count - 1));
            for (int i = 0; i < pieces.Count; i++)
            {
                int to = i < cuts.Count ? (int)math.round(cuts[i] * last) : last;
                Assert.That(Gap(pieces[i], profile, from, to), Is.LessThanOrEqualTo(CrestSplits.Tolerance + 0.01f), $"piece {i} is near the ground");
                Assert.That(pieces[i].Length(), Is.GreaterThanOrEqualTo(CrestSplits.ShortestPiece - 0.1f), $"piece {i} is long enough");
                for (int s = 0; s <= 50; s++)
                {
                    Assert.That(math.abs(Grade(pieces[i].Derivative(s / 50f))), Is.LessThanOrEqualTo(steepest + 0.002f), $"piece {i} is no steeper than the ground");
                }

                if (i > 0)
                {
                    Assert.That(math.distance(pieces[i - 1].D, pieces[i].A), Is.LessThan(0.01f), $"joint {i} meets");
                    Assert.That(Grade(pieces[i].Derivative(0f)), Is.EqualTo(Grade(pieces[i - 1].Derivative(1f))).Within(1e-3f), $"one slope over joint {i}");
                }

                from = to;
            }

            Assert.That(math.distance(pieces[0].A, road.A) + math.distance(pieces[pieces.Count - 1].D, road.D), Is.LessThan(0.01f), "its ends stay");
        }

        [Test]
        public void ARoadOverThreeHillsIsCutToFollowThem()
        {
            Bezier3 road = Road(Straight(1200f), Hills(12f, 400f), out float3[] profile);
            Assert.That(Gap(road, profile, 0, profile.Length - 1), Is.GreaterThan(4f), "one curve is metres off the ground");
            List<Bezier3> pieces = CrestSplits.Pieces(road, profile, Any, out List<float> cuts);
            Assert.That(pieces, Is.Not.Null);
            Assert.That(pieces.Count, Is.InRange(3, 6), "no more pieces than hills and dips");
            AssertFollows(road, profile, pieces, cuts, 12f * math.PI / 400f);
        }

        [Test]
        public void ABentRoadKeepsItsLineOnTheMap()
        {
            Bezier3 road = Road(Bezier3.FromQuadratic(float3.zero, new float3(500f, 0f, 0f), new float3(900f, 0f, 500f)), Hills(14f, 300f), out float3[] profile);
            List<Bezier3> pieces = CrestSplits.Pieces(road, profile, Any, out List<float> cuts);
            Assert.That(pieces, Is.Not.Null);
            AssertFollows(road, profile, pieces, cuts, 14f * math.PI / 300f);
            foreach (Bezier3 piece in pieces)
            {
                for (int i = 0; i <= 4; i++) Assert.That(road.DistanceXZ(piece.Position(i / 4f)), Is.LessThan(0.1f));
            }
        }

        [TestCase(200f, 0f, 500f)]    // flat
        [TestCase(3000f, 2f, 500f)]   // long, hardly any hills
        [TestCase(110f, 9f, 110f)]    // too short for two pieces
        [TestCase(300f, 5f, 600f)]    // one gentle slope
        public void ShortAndGentleRoadsStayWhole(float length, float height, float apart)
        {
            Bezier3 road = Road(Straight(length), Hills(height, apart), out float3[] profile);
            Assert.That(CrestSplits.Pieces(road, profile, Any, out List<float> cuts), Is.Null);
            Assert.That(cuts, Is.Null);
        }

        [Test]
        public void AnEvenSlopeOrNoGroundStaysWhole()
        {
            Bezier3 road = Road(Straight(3000f), x => 20f + x * 0.06f, out float3[] profile);
            Assert.That(CrestSplits.Pieces(road, profile, Any, out _), Is.Null);
            Assert.That(CrestSplits.Pieces(road, null, Any, out _), Is.Null);
        }

        [Test]
        public void TrackIsNeverCutIntoPiecesSteeperThanItMayBe()
        {
            Bezier3 track = Road(Straight(2400f), Hills(8f, 800f), out float3[] profile);   // 3.1 % at the steepest
            List<Bezier3> pieces = CrestSplits.Pieces(track, profile, 0.035f, out List<float> cuts);
            Assert.That(pieces, Is.Not.Null);
            AssertFollows(track, profile, pieces, cuts, 8f * math.PI / 800f);
            pieces = CrestSplits.Pieces(track, profile, 0.02f, out _);   // on ground steeper than it may be, near as it can
            for (int i = 0; i < (pieces?.Count ?? 0); i++)
            {
                for (int s = 0; s <= 50; s++) Assert.That(math.abs(Grade(pieces[i].Derivative(s / 50f))), Is.LessThanOrEqualTo(0.022f));
            }
        }

        [Test]
        public void OnSteepGroundItComesAsNearAsItCan()
        {
            // Hills cut to an even 10 % up and down with sharp tops: a curve so steep has no room to round them within the tolerance.
            Bezier3 road = Road(Straight(1200f), x => 20f + 20f - math.abs(x % 400f - 200f) * 0.1f, out float3[] profile);
            float before = Gap(road, profile, 0, profile.Length - 1);
            List<Bezier3> pieces = CrestSplits.Pieces(road, profile, Any, out List<float> cuts);
            Assert.That(pieces, Is.Not.Null);
            int from = 0;
            for (int i = 0; i < pieces.Count; i++)
            {
                int to = i < cuts.Count ? (int)math.round(cuts[i] * (profile.Length - 1)) : profile.Length - 1;
                Assert.That(Gap(pieces[i], profile, from, to), Is.LessThan(before * 0.5f), $"piece {i}");
                from = to;
            }
        }

        [Test]
        public void TheSameRoadIsCutTheSameEveryTime()
        {
            Bezier3 road = Road(Straight(5000f), x => 20f + 5f * math.sin(x / 70f) + 14f * math.sin(x / 190f), out float3[] profile);
            List<Bezier3> once = CrestSplits.Pieces(road, profile, Any, out List<float> cuts);
            List<Bezier3> again = CrestSplits.Pieces(road, profile, Any, out List<float> cutsAgain);
            Assert.That(once, Is.Not.Null);
            Assert.That(cutsAgain, Is.EqualTo(cuts));
            for (int i = 0; i < once.Count; i++)
            {
                Assert.That(again[i].B.y, Is.EqualTo(once[i].B.y));
                Assert.That(again[i].C.y, Is.EqualTo(once[i].C.y));
            }
        }
    }
}
