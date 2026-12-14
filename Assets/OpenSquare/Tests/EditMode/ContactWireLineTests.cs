using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Where contact wires hang (#1135, #1136, #1143, #1149): along the
    /// track or lane through a bend instead of across its corner, within the
    /// pantograph's sweep everywhere, and zigzagging to alternate sides at
    /// every support of a whole line.
    /// </summary>
    public class ContactWireLineTests
    {
        /// <summary>A straight piece from a to b, sampled every metre.</summary>
        static Vector3[] Straight(Vector3 a, Vector3 b)
        {
            int steps = Math.Max(1, (int)Math.Ceiling((b - a).Length()));
            var points = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++) points[i] = Vector3.Lerp(a, b, i / (float)steps);
            return points;
        }

        /// <summary>Heading <paramref name="degrees"/> clockwise from north, seen from above (z north, x east).</summary>
        static Vector3 Heading(float degrees)
        {
            double r = degrees * Math.PI / 180.0;
            return new Vector3((float)Math.Sin(r), 0f, (float)Math.Cos(r));
        }

        /// <summary>
        /// Two arms of a bend: one coming north to a junction at the origin, the
        /// other leaving it turned <paramref name="deflection"/> degrees, both
        /// trimmed <paramref name="trim"/> metres back from the node.
        /// </summary>
        static ContactWireLine Bend(float deflection, float trim, float reach = 60f)
        {
            Vector3 north = Heading(0f), on = Heading(deflection);
            return new ContactWireLine(new[]
            {
                Straight(-north * reach, -north * trim),
                Straight(on * trim, on * reach),
            }, false);
        }

        static readonly (string kind, ContactWireLine.Wire[] wires, float spacing, float tolerance)[] Kinds =
        {
            ("tram street", new[] { new ContactWireLine.Wire(-1.6f, 0.2f), new ContactWireLine.Wire(1.6f, 0.2f) }, 30f, ContactWireLine.TramSweep),
            ("avenue with tram tracks", new[] { new ContactWireLine.Wire(-4.5f, 0.2f), new ContactWireLine.Wire(4.5f, 0.2f) }, 30f, ContactWireLine.TramSweep),
            ("trolleybus avenue", new[]
            {
                new ContactWireLine.Wire(-5.55f, 0f), new ContactWireLine.Wire(-4.95f, 0f),
                new ContactWireLine.Wire(4.95f, 0f), new ContactWireLine.Wire(5.55f, 0f),
            }, 30f, ContactWireLine.TrolleySweep),
        };

        [Test]
        public void AtEveryBendEveryWireStaysOverItsOwnPath()
        {
            foreach ((string kind, ContactWireLine.Wire[] wires, float spacing, float tolerance) in Kinds)
            {
                for (float deflection = 15f; deflection <= 135f; deflection += 15f)
                {
                    foreach (float sign in new[] { -1f, 1f })
                    {
                        // Sharper bends meet at junctions trimmed further back, as wide arms at a narrow angle are.
                        ContactWireLine line = Bend(sign * deflection, 12f + deflection / 10f);
                        List<float> stations = line.PullOffs(line.Stations(spacing, 6f, 0), wires, tolerance);
                        float worst = line.LargestDeviation(stations, wires);
                        Assert.That(worst, Is.LessThanOrEqualTo(tolerance + 1e-3f), $"{kind}, turned {sign * deflection}°");
                    }
                }
            }
        }

        [Test]
        public void WithoutPullOffsTheWireWouldCutTheCorner()
        {
            // The old way: supports only where the arms end, the wire straight across the junction between them.
            ContactWireLine line = Bend(90f, 12f, reach: 12f + 30f);
            var wires = new[] { new ContactWireLine.Wire(-1.6f, 0.2f), new ContactWireLine.Wire(1.6f, 0.2f) };
            var ends = new List<float> { 0f, 30f, line.Length - 30f, line.Length };
            Assert.That(line.LargestDeviation(ends, wires), Is.GreaterThan(2f), "a chord across a 90° corner strays metres off the track");
            List<float> stations = line.PullOffs(ends, wires, ContactWireLine.TramSweep);
            Assert.That(stations.Count, Is.GreaterThan(ends.Count), "pull-offs in the bend");
            Assert.That(stations.Exists(line.InJunction), "supports inside the junction");
            Assert.That(line.LargestDeviation(stations, wires), Is.LessThanOrEqualTo(ContactWireLine.TramSweep + 1e-3f));
        }

        [Test]
        public void TheWireThroughABendFollowsTheTurnNotTheChord()
        {
            ContactWireLine line = Bend(90f, 12f);
            float middle = 60f - 12f + (line.Length - 2f * (60f - 12f)) * 0.5f;
            Assert.That(line.InJunction(middle), Is.True);
            Vector2 p = ContactWireLine.Plan(line.PositionAt(middle));
            // The chord from (0, -12) to (12, 0) passes (6, -6); the track bulges out from it towards the corner at the origin.
            Assert.That(p.X - p.Y, Is.LessThan(12f - 1f), "bulges out from the chord");
            Vector2 outside = line.OutsideAt(middle);
            Assert.That(Vector2.Dot(outside, Vector2.Normalize(new Vector2(-1f, 1f))), Is.GreaterThan(0.9f), "the outside of a right turn faces the corner");
        }

        [Test]
        public void ATurnThroughAJunctionGetsPullOffsWithinTheSweep()
        {
            // A tram's 90° turn of about 10 m radius, as the lanes turn: one piece, supported only at its ends to start with.
            Vector3[] turn = ContactWireLine.Turn(new Vector3(0f, 0f, -10f), new Vector2(0f, 1f), new Vector3(10f, 0f, 0f), new Vector2(1f, 0f));
            var line = new ContactWireLine(new[] { turn }, false);
            var wire = new[] { new ContactWireLine.Wire(0f, 0.2f) };
            List<float> stations = line.PullOffs(new List<float> { 0f, line.Length }, wire, ContactWireLine.TramSweep);
            Assert.That(stations.Count, Is.GreaterThan(2));
            Assert.That(line.LargestDeviation(stations, wire), Is.LessThanOrEqualTo(ContactWireLine.TramSweep + 1e-3f));
        }

        [Test]
        public void RailwayWiresStayWithinTheSweepThroughGentleBends()
        {
            var wires = new[] { new ContactWireLine.Wire(-2.25f, 0.3f), new ContactWireLine.Wire(2.25f, 0.3f) };
            for (float deflection = 5f; deflection <= 30f; deflection += 5f)
            {
                ContactWireLine line = Bend(deflection, 20f, reach: 300f);
                List<float> stations = line.PullOffs(line.Stations(55f, 5.5f, 0), wires, ContactWireLine.RailSweep);
                Assert.That(line.LargestDeviation(stations, wires), Is.LessThanOrEqualTo(ContactWireLine.RailSweep + 1e-3f), $"{deflection}°");
            }
        }

        /// <summary>Signed distance of a support's wire point from its own path, along the path's right.</summary>
        static float SideOf(ContactWireLine line, List<float> stations, int k, ContactWireLine.Wire wire, float scale = 1f)
        {
            Vector3 at = line.Registered(stations, k, wire, scale);
            Vector3 path = line.WireAt(stations[k], wire.Offset);
            return Vector2.Dot(ContactWireLine.Plan(at - path), line.RightAt(stations[k]));
        }

        [Test]
        public void TheZigzagAlternatesAtEverySupportAlongAWholeLine()
        {
            // Several segments in a row, a joint where they simply meet, a bend through a junction and a tension length's worth of track.
            Vector3 north = Heading(0f), east = Heading(60f);
            var line = new ContactWireLine(new[]
            {
                Straight(new Vector3(0f, 0f, -900f), new Vector3(0f, 0f, -400f)),
                Straight(new Vector3(0f, 0f, -400f), -north * 15f),
                Straight(east * 15f, east * 1200f),
            }, false);
            var wire = new ContactWireLine.Wire(0f, 0.3f);
            List<float> stations = line.PullOffs(line.Stations(55f, 5.5f, 0), new[] { wire }, ContactWireLine.RailSweep);
            Assert.That(stations.Count, Is.GreaterThan(30));
            Assert.That(SideOf(line, stations, 0, wire), Is.EqualTo(0f).Within(1e-3f), "held over the track at the line's end");
            Assert.That(SideOf(line, stations, stations.Count - 1, wire), Is.EqualTo(0f).Within(1e-3f));
            for (int k = 1; k + 1 < stations.Count; k++)
            {
                float side = SideOf(line, stations, k, wire);
                Assert.That(Math.Abs(side), Is.EqualTo(0.3f).Within(1e-3f), $"support {k}");
                if (k > 1) Assert.That(Math.Sign(side), Is.EqualTo(-Math.Sign(SideOf(line, stations, k - 1, wire))), $"support {k} on the other side from {k - 1}");
            }
        }

        [Test]
        public void ALoopHasAnEvenNumberOfSupportsSoItsZigzagCloses()
        {
            // A square loop, 100 m a side, its corners turned through.
            var corners = new[] { new Vector3(0f, 0f, 0f), new Vector3(100f, 0f, 0f), new Vector3(100f, 0f, 100f), new Vector3(0f, 0f, 100f) };
            var pieces = new List<Vector3[]>();
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = corners[i], b = corners[(i + 1) % 4], d = Vector3.Normalize(b - a);
                pieces.Add(Straight(a + d * 10f, b - d * 10f));
            }

            var line = new ContactWireLine(pieces, true);
            var wire = new ContactWireLine.Wire(0f, 0.2f);
            foreach (float spacing in new[] { 30f, 33f, 37f })
            {
                List<float> stations = line.PullOffs(line.Stations(spacing, 6f, 0), new[] { wire }, ContactWireLine.TramSweep);
                Assert.That(stations.Count % 2, Is.EqualTo(0), $"spacing {spacing}");
                for (int k = 0; k < stations.Count; k++)
                {
                    int next = (k + 1) % stations.Count;
                    Assert.That(Math.Sign(SideOf(line, stations, next, wire)), Is.EqualTo(-Math.Sign(SideOf(line, stations, k, wire))), $"spacing {spacing}, support {k}");
                }
            }
        }

        [Test]
        public void TheZigzagIsDrawnLargerThanLifeButMeasuredTrue()
        {
            ContactWireLine line = Bend(0f, 0f, reach: 100f);
            var wire = new ContactWireLine.Wire(0f, 0.2f);
            List<float> stations = line.Stations(30f, 6f, 0);
            Assert.That(Math.Abs(SideOf(line, stations, 1, wire)), Is.EqualTo(0.2f).Within(1e-3f));
            Assert.That(Math.Abs(SideOf(line, stations, 1, wire, ContactWireLine.DrawnStagger)), Is.EqualTo(0.2f * ContactWireLine.DrawnStagger).Within(1e-3f));
            Assert.That(0.2f * ContactWireLine.DrawnStagger, Is.GreaterThanOrEqualTo(0.4f), "readable at game scale");
        }

        [Test]
        public void TurnoutsAndCrossingsAreFound()
        {
            Vector3[] straight = Straight(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 40f));
            Vector3[] branch = ContactWireLine.Turn(new Vector3(0f, 0f, 0f), new Vector2(0f, 1f), new Vector3(8f, 0f, 40f), Vector2.Normalize(new Vector2(0.3f, 1f)));
            Assert.That(ContactWireLine.Parting(branch, straight, 0.4f, false, out Vector3 frog), Is.True);
            Assert.That(frog.Z, Is.GreaterThan(1f).And.LessThan(30f), "where the tracks part, not at the mouth");

            Vector3[] across = Straight(new Vector3(-10f, 0f, 20f), new Vector3(10f, 0f, 20f));
            Assert.That(ContactWireLine.Crossing(straight, across, out Vector3 crossing), Is.True);
            Assert.That(crossing.X, Is.EqualTo(0f).Within(0.01f));
            Assert.That(crossing.Z, Is.EqualTo(20f).Within(0.01f));
            Assert.That(ContactWireLine.Crossing(straight, Straight(new Vector3(5f, 0f, 0f), new Vector3(5f, 0f, 40f)), out _), Is.False, "parallel tracks never cross");
        }

        [Test]
        public void ALevelCrossingIsANodeWhereWiredRailMeetsAStreet()
        {
            // Nodes 1..6: rail runs 1-2 and 2-3 (wired), a street 4-2 and 2-5, and an unwired siding 3-6; 0 is no node.
            var segments = new List<(int start, int end, bool wiredRailway, bool street)>
            {
                (1, 2, true, false), (2, 3, true, false), (4, 2, false, true), (2, 5, false, true), (3, 6, false, false), (0, 7, false, true),
            };
            HashSet<int> crossings = ContactWireLine.LevelCrossingNodes(segments);
            Assert.That(crossings, Is.EquivalentTo(new[] { 2 }), "only node 2 has both; node 3 has rail alone");

            // A street meeting a railway that has no wires is no concern of the wires.
            Assert.That(ContactWireLine.LevelCrossingNodes(new List<(int, int, bool, bool)> { (1, 2, false, false), (2, 3, false, true) }), Is.Empty);
        }
    }
}
