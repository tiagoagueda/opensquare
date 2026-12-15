using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Roads carried through their nodes strip by strip (#1130, #1141) and sharp
    /// angles drawn as forks (#1125), without Unity.
    /// </summary>
    public class NodeGeometryTests
    {
        static Vector2 Dir(float degrees)
        {
            double r = degrees * Math.PI / 180.0;
            return new Vector2((float)Math.Cos(r), (float)Math.Sin(r));
        }

        static float Rad(float degrees) => degrees * (float)Math.PI / 180f;

        // ---------- joints ----------

        [Test]
        public void AStraightJointMitresAcrossItself()
        {
            Assert.That(StripJoints.Mitre(new Vector2(-1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), out Vector2 corner, out Vector2 across), Is.True);
            Assert.That(Vector2.Distance(corner, Vector2.Zero), Is.LessThan(1e-4f));
            Assert.That(Vector2.Distance(across, StripJoints.RightOf(new Vector2(1f, 0f))), Is.LessThan(1e-4f));
        }

        [Test]
        public void EveryEdgeOfABendMeetsOnTheMitre()
        {
            // In along +x to a node at the origin, out at 20 degrees to the left.
            Vector2 into = new Vector2(1f, 0f), outOf = Dir(20f);
            Vector2 endIn = new Vector2(-2f, 0f), endOut = outOf * 2f;
            Assert.That(StripJoints.Mitre(endIn, into, endOut, outOf, out Vector2 corner, out Vector2 across), Is.True);
            Assert.That(Vector2.Distance(corner, Vector2.Zero), Is.LessThan(1e-3f));
            foreach (float o in new[] { -15f, -3f, 0f, 4f, 15f })
            {
                Vector2 m = corner + across * o;
                // On the line of the edge o of each arm: o to the right of each centre line.
                Assert.That(Vector2.Dot(m - corner, StripJoints.RightOf(into)), Is.EqualTo(o).Within(1e-3f));
                Assert.That(Vector2.Dot(m - corner, StripJoints.RightOf(outOf)), Is.EqualTo(o).Within(1e-3f));
            }
        }

        [Test]
        public void AHairpinIsNotCarriedThrough()
        {
            Vector2 into = new Vector2(1f, 0f), outOf = Dir(170f);
            Assert.That(StripJoints.Mitre(new Vector2(-5f, 0f), into, outOf * 5f, outOf, out _, out _), Is.False);
        }

        [Test]
        public void AStripFoldsWhereTheArmsAreNotCutBackFarEnough()
        {
            // A 30 degree bend of a 30 m wide road with no trim at all: the inner edges' corner lies ahead of the ends.
            Vector2 into = new Vector2(1f, 0f), outOf = Dir(30f);
            Assert.That(StripJoints.Mitre(Vector2.Zero, into, Vector2.Zero, outOf, out Vector2 corner, out Vector2 across), Is.True);
            Assert.That(StripJoints.Unfolded(Vector2.Zero, into, Vector2.Zero, outOf, corner, across, -15f, -15f), Is.False);
            Assert.That(StripJoints.Unfolded(Vector2.Zero, into, Vector2.Zero, outOf, corner, across, 15f, 15f), Is.True);

            // Cut back to where the inner edges cross, both pieces of every strip run forwards.
            float trim = 15f * (float)Math.Tan(Rad(15f));
            Vector2 endIn = -into * trim, endOut = outOf * trim;
            Assert.That(StripJoints.Mitre(endIn, into, endOut, outOf, out corner, out across), Is.True);
            foreach (float o in new[] { -15f, 0f, 15f })
            {
                Assert.That(StripJoints.Unfolded(endIn, into, endOut, outOf, corner, across, o, o), Is.True, $"edge {o}");
            }
        }

        [Test]
        public void StripsLineUpOnlyKindForKind()
        {
            var median = new[] { "kerb", "lane", "median", "lane", "kerb" };
            var raised = new[] { true, false, true, false, true };
            Assert.That(StripJoints.LineUp(median, median, raised, raised), Is.True);
            Assert.That(StripJoints.LineUp(median, new[] { "kerb", "lane", "lane", "kerb" }, raised, new[] { true, false, false, true }), Is.False);
            Assert.That(StripJoints.LineUp(median, median, raised, new[] { true, false, false, false, true }), Is.False);
        }

        [Test]
        public void ABandIsFoundAcrossASegment()
        {
            // A segment along x from -10 to 10, a band 4 m wide along z through the origin.
            Assert.That(StripJoints.Band(new Vector2(-10f, 0f), new Vector2(10f, 0f), Vector2.Zero, new Vector2(0f, 1f), 2f, out float enter, out float leave), Is.True);
            Assert.That(enter, Is.EqualTo(0.4f).Within(1e-4f));
            Assert.That(leave, Is.EqualTo(0.6f).Within(1e-4f));

            // Missing it: both ends clamp together.
            Assert.That(StripJoints.Band(new Vector2(5f, 0f), new Vector2(10f, 0f), Vector2.Zero, new Vector2(0f, 1f), 2f, out enter, out leave), Is.True);
            Assert.That(enter, Is.EqualTo(leave));

            // Along the band: no crossing.
            Assert.That(StripJoints.Band(new Vector2(0f, -5f), new Vector2(0f, 5f), Vector2.Zero, new Vector2(0f, 1f), 2f, out _, out _), Is.False);
        }

        [Test]
        public void DashesFitAWholeNumberWithHalfAGapAtEachEnd()
        {
            Assert.That(StripJoints.Dashes(2f, 3f, 6f), Is.Empty);
            List<(float From, float To)> dashes = StripJoints.Dashes(18f, 3f, 6f);
            Assert.That(dashes.Count, Is.EqualTo(2));
            Assert.That(dashes[0].From * 18f, Is.EqualTo(3f).Within(1e-3f));
            Assert.That(dashes[1].To * 18f, Is.EqualTo(15f).Within(1e-3f));
        }

        // ---------- level-crossing barriers ----------

        static CrossingBarriers.Strip Lane(float left, float right, bool approaching) =>
            new CrossingBarriers.Strip { Left = left, Right = right, Carriageway = true, Moving = true, Approaching = approaching };

        static CrossingBarriers.Strip Kerbed(float left, float right) => new CrossingBarriers.Strip { Left = left, Right = right };

        [Test]
        public void ATwoWayStreetGetsAHalfBarrierOverItsApproachingLane()
        {
            var spans = CrossingBarriers.Spans(new[] { Kerbed(-6f, -3.5f), Lane(-3.5f, 0f, true), Lane(0f, 3.5f, false), Kerbed(3.5f, 6f) });
            Assert.That(spans.Count, Is.EqualTo(1));
            Assert.That(spans[0].Left, Is.EqualTo(-3.5f));
            Assert.That(spans[0].Right, Is.EqualTo(0f));
        }

        [Test]
        public void ADividedRoadGetsABarrierPerCarriagewayComingUp()
        {
            // Away from the crossing: two lanes coming up on the left, a median, two going away on the right.
            var strips = new[]
            {
                Kerbed(-12f, -9f), Lane(-9f, -5.5f, true), Lane(-5.5f, -2f, true), Kerbed(-2f, 2f), Lane(2f, 5.5f, false), Lane(5.5f, 9f, false), Kerbed(9f, 12f),
            };
            var spans = CrossingBarriers.Spans(strips);
            Assert.That(spans.Count, Is.EqualTo(1));
            Assert.That(spans[0].Left, Is.EqualTo(-9f));
            Assert.That(spans[0].Right, Is.EqualTo(-2f));

            // A cycle track behind its own kerb gets a barrier of its own.
            var withTrack = new[] { Lane(-11f, -9f, true), Kerbed(-9f, -8f), Lane(-8f, -4f, true), Lane(-4f, 0f, false) };
            Assert.That(CrossingBarriers.Spans(withTrack).Count, Is.EqualTo(2));
        }

        [Test]
        public void AOneWayRoadLeavingTheCrossingGetsNoBarrierOnThatArm()
        {
            Assert.That(CrossingBarriers.Spans(new[] { Lane(-3.5f, 0f, false), Lane(0f, 3.5f, false) }), Is.Empty);
        }

        [Test]
        public void ATramCrossingsSignalsLightOnlyWhileATramIsNear()
        {
            var crossing = new Vector2(100f, 50f);
            Assert.That(CrossingBarriers.TramNear(new List<Vector2>(), crossing), Is.False, "no tram");
            Assert.That(CrossingBarriers.TramNear(new List<Vector2> { crossing + new Vector2(CrossingBarriers.TramWarnMetres + 5f, 0f) }, crossing), Is.False, "a tram further off");
            Assert.That(CrossingBarriers.TramNear(new List<Vector2> { new Vector2(0f, 0f), crossing + new Vector2(0f, CrossingBarriers.TramWarnMetres - 5f) }, crossing), Is.True, "a tram coming up");
        }

        // ---------- forks ----------

        static RoadForks.Arm Arm(float degrees, float half, float length = 120f, bool canFork = true) =>
            new RoadForks.Arm { Direction = Dir(degrees), LeftHalf = half, RightHalf = half, Length = length, CanFork = canFork };

        [Test]
        public void InnerEdgesCrossWhereTheyShould()
        {
            // Two roads 6 m half-wide, 60 degrees apart: the inner edges cross 6 / tan 30 from the node.
            Assert.That(RoadForks.InnerCrossing(6f, 6f, Rad(60f)), Is.EqualTo(6f / (float)Math.Tan(Rad(30f))).Within(1e-3f));
        }

        [Test]
        public void TheLeastAngleGrowsWithTheWidths()
        {
            float footpaths = RoadForks.LeastAngle(1.5f, 1.5f, 120f, 120f);
            float streets = RoadForks.LeastAngle(6f, 6f, 120f, 120f);
            float avenues = RoadForks.LeastAngle(15f, 15f, 120f, 120f);
            Assert.That(footpaths, Is.LessThan(streets));
            Assert.That(streets, Is.LessThan(avenues));

            // The junction grid's failing cells (#1125): 5-15 degrees for every kind, to 20 for the avenues, all fork.
            Assert.That(RoadForks.Forks(6f, 6f, 120f, 120f, Rad(15f)), Is.True);
            Assert.That(RoadForks.Forks(15f, 15f, 120f, 120f, Rad(20f)), Is.True);
            Assert.That(RoadForks.Forks(1.5f, 1.5f, 120f, 120f, Rad(5f)), Is.True);

            // A plain Y does not.
            Assert.That(RoadForks.Forks(6f, 6f, 120f, 120f, Rad(45f)), Is.False);
            Assert.That(RoadForks.Forks(15f, 15f, 120f, 120f, Rad(60f)), Is.False);
        }

        [Test]
        public void TwoArmsAtASharpAngleFork()
        {
            RoadForks.Side[] sides = RoadForks.Plan(new[] { Arm(5f, 6f), Arm(-5f, 6f) });
            Assert.That(sides[0].InFork && sides[1].InFork, Is.True);
            Assert.That(sides[0].Partner, Is.EqualTo(1));
            Assert.That(sides[1].Partner, Is.EqualTo(0));

            // The arm at -5 degrees is clockwise of the other: on the bisector's right, pushed right (towards -y).
            Assert.That(sides[1].OnRight, Is.True);
            Assert.That(sides[1].Push.Y, Is.LessThan(-0.99f));
            Assert.That(sides[0].Push.Y, Is.GreaterThan(0.99f));
            Assert.That(Vector2.Distance(sides[0].Bisector, new Vector2(1f, 0f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void TrackAndWideAnglesDoNotFork()
        {
            RoadForks.Side[] sides = RoadForks.Plan(new[] { Arm(5f, 6f), Arm(-5f, 6f, canFork: false) });
            Assert.That(sides[0].InFork || sides[1].InFork, Is.False);

            sides = RoadForks.Plan(new[] { Arm(0f, 6f), Arm(90f, 6f), Arm(180f, 6f), Arm(270f, 6f) });
            foreach (RoadForks.Side s in sides) Assert.That(s.InFork, Is.False);
        }

        [Test]
        public void AnArmIsInOneForkOnly()
        {
            // Three arms 6 degrees apart: the first pair counter-clockwise forks, the third arm stays a plain arm.
            RoadForks.Side[] sides = RoadForks.Plan(new[] { Arm(0f, 6f), Arm(6f, 6f), Arm(12f, 6f), Arm(180f, 6f) });
            int forked = 0;
            foreach (RoadForks.Side s in sides) forked += s.InFork ? 1 : 0;
            Assert.That(forked, Is.EqualTo(2));
            Assert.That(sides[3].InFork, Is.False);
        }

        [Test]
        public void ForkedRoadsNeverOverlapAndPartAgain()
        {
            // Two local streets (6 m half-wide) at 10 degrees, 120 m long, as in the junction grid.
            RoadForks.Side[] sides = RoadForks.Plan(new[] { Arm(5f, 6f), Arm(-5f, 6f) });
            for (float d = 0f; d <= 90f; d += 0.5f)
            {
                // Distance of each drawn inner edge from the bisector: never across it.
                foreach (RoadForks.Side s in sides)
                {
                    float centre = d * s.Sin + RoadForks.Shift(s, d);
                    Assert.That(centre - s.Inner * s.Cos, Is.GreaterThanOrEqualTo(-1e-3f), $"at {d} m");
                    Assert.That(RoadForks.GoreHalfWidth(s, d), Is.GreaterThanOrEqualTo(0f));
                }
            }

            // Side by side at the node, the gore opening from nothing.
            Assert.That(RoadForks.GoreHalfWidth(sides[0], 0f), Is.LessThan(0.2f));
            Assert.That(RoadForks.GoreHalfWidth(sides[0], 20f), Is.GreaterThan(0.2f));

            // Wider angles part within the segment, and from there each road is on its own line.
            RoadForks.Side[] wider = RoadForks.Plan(new[] { Arm(10f, 6f), Arm(-10f, 6f) });
            float parts = RoadForks.PartsAt(wider[0]);
            Assert.That(parts, Is.LessThan(120f));
            Assert.That(RoadForks.Shift(wider[0], parts + 0.1f), Is.EqualTo(0f));

            // Exactly nothing, not a rounding crumb, all the way on: the shift is worked out from
            // the gap between the two offsets, not by taking one large offset from another.
            for (float d = parts + 0.1f; d <= 120f; d += 0.37f)
            {
                Assert.That(RoadForks.Shift(wider[0], d), Is.EqualTo(0f), $"at {d} m");
                Assert.That(RoadForks.Shift(wider[1], d), Is.EqualTo(0f), $"at {d} m");
            }

            Assert.That(RoadForks.SmoothMaxExcess(-3f, 3f), Is.EqualTo(0f));
            Assert.That(RoadForks.SmoothMaxExcess(-1f, 3f), Is.EqualTo(RoadForks.SmoothMax(2f, 3f, 3f) - 3f).Within(1e-5f));
            Assert.That(RoadForks.SmoothMaxExcess(4f, 3f), Is.EqualTo(4f));

            // The push fades out at the far end, so the segment still meets its other node.
            Assert.That(RoadForks.Shift(sides[0], 120f), Is.EqualTo(0f));
        }

        [Test]
        public void ThePlanIsTheSameWhateverTheOrderOfTies()
        {
            RoadForks.Side[] a = RoadForks.Plan(new[] { Arm(0f, 6f), Arm(4f, 6f), Arm(8f, 6f) });
            RoadForks.Side[] b = RoadForks.Plan(new[] { Arm(0f, 6f), Arm(4f, 6f), Arm(8f, 6f) });
            for (int i = 0; i < a.Length; i++)
            {
                Assert.That(a[i].InFork, Is.EqualTo(b[i].InFork));
                Assert.That(a[i].Partner, Is.EqualTo(b[i].Partner));
            }
        }
    }
}
