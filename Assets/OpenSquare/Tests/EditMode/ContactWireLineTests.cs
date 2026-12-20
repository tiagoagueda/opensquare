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

        [Test]
        public void APieceItsJunctionsTrimAwayCarriesNoWires()
        {
            // #1119: two junctions at a narrow angle trim a short piece back further than it is long; its track is not drawn.
            Assert.That(ContactWireLine.Strung(100f, 12f, 12f), Is.True);
            Assert.That(ContactWireLine.Strung(20f, 12f, 12f), Is.False, "trims overlap");
            Assert.That(ContactWireLine.Strung(20f, 10f, 9.7f), Is.False, "less than half a metre of track drawn");
            Assert.That(ContactWireLine.Strung(0f, 0f, 0f), Is.False);
            Assert.That(ContactWireLine.Strung(float.NaN, 0f, 0f), Is.False);
        }

        [Test]
        public void ARefusedPieceInAWiredLineLeavesNoMastsOrWiresOverItsGap()
        {
            // #1119: track built from z = -700 to -400 and from -300 to 0; the piece between was refused, so no segment
            // stands there, and the wires run as two lines, one over each stretch of track.
            var before = new ContactWireLine(new[] { Straight(new Vector3(0f, 0f, -700f), new Vector3(0f, 0f, -400f)) }, false);
            var after = new ContactWireLine(new[] { Straight(new Vector3(0f, 0f, -300f), new Vector3(0f, 0f, 0f)) }, false);
            var wire = new ContactWireLine.Wire(0f, 0.3f);
            foreach (ContactWireLine line in new[] { before, after })
            {
                List<float> stations = line.PullOffs(line.Stations(55f, 5.5f, 0), new[] { wire }, ContactWireLine.RailSweep);
                for (int k = 0; k < stations.Count; k++)
                {
                    float z = line.Registered(stations, k, wire).Z;
                    Assert.That(z <= -400f + 1e-3f || z >= -300f - 1e-3f, Is.True, $"support {k} at z {z} stands over the gap");
                }
            }
        }

        /// <summary>A railway coming north and ending <paramref name="trim"/> metres short of a level crossing at the origin.</summary>
        static ContactWireLine ToCrossing(float trim) => new ContactWireLine(new[] { Straight(new Vector3(0f, 0f, -600f), new Vector3(0f, 0f, -trim)) }, false);

        /// <summary>A road through the origin at <paramref name="angle"/> degrees to the railway, <paramref name="halfWidth"/> metres either side of its centre.</summary>
        static ContactWireLine.Road RoadAt(float angle, float halfWidth)
        {
            Vector3 d = Heading(angle) * 300f;
            return new ContactWireLine.Road(Straight(-d, d), halfWidth);
        }

        [Test]
        public void MastsAtALevelCrossingStandClearOfTheRoadAndItsPavements()
        {
            // Double track, masts 3 m beyond each track: feet 5.25 m either side of the centre.
            var feet = new[] { -5.25f, 5.25f };
            var wire = new[] { new ContactWireLine.Wire(-2.25f, 0.3f), new ContactWireLine.Wire(2.25f, 0.3f) };
            foreach ((float angle, float halfWidth) in new[] { (90f, 6.5f), (45f, 7f), (30f, 25f), (15f, 12f) })
            {
                ContactWireLine line = ToCrossing(8f);
                Assert.That(line.ClearAt(line.Length, feet, roads: new[] { RoadAt(angle, halfWidth) }), angle == 90f ? Is.True : Is.False,
                    $"{angle}°: whether the masts at the line's end would stand on the road");
                var roads = new[] { RoadAt(angle, halfWidth) };
                List<float> stations = line.PullOffs(line.Stations(55f, 5.5f, 0), wire, ContactWireLine.RailSweep);
                List<float> moved = line.ClearOfRoads(stations, false, feet, roads);
                Assert.That(moved[moved.Count - 1], Is.EqualTo(line.Length).Within(1e-3f), $"{angle}°: the line still ends at the crossing");
                for (int k = 0; k + 1 < moved.Count; k++)
                {
                    Assert.That(line.ClearAt(moved[k], feet, roads), Is.True, $"{angle}°, {halfWidth} m: support {k} at {moved[k]} m stands on the road");
                }

                // Where the line's end stands on the road, the last mast before it stands just clear of it, not a whole span back.
                if (!line.ClearAt(line.Length, feet, roads))
                {
                    Assert.That(line.ClearAt(moved[moved.Count - 2] + 1.5f, feet, roads), Is.False, $"{angle}°: the last mast stands at the road's edge");
                }

                for (int k = 1; k < moved.Count; k++) Assert.That(moved[k], Is.GreaterThan(moved[k - 1]), $"{angle}°: in order");
            }
        }

        [Test]
        public void ALineStartingAtALevelCrossingMovesItsFirstMastsOffTheRoad()
        {
            var line = new ContactWireLine(new[] { Straight(new Vector3(0f, 0f, 10f), new Vector3(0f, 0f, 600f)) }, false);
            var feet = new[] { -5.25f, 5.25f };
            var roads = new[] { RoadAt(20f, 20f) };
            List<float> stations = line.Stations(55f, 5.5f, 0);
            Assert.That(line.ClearAt(stations[1], feet, roads), Is.False, "the first mast a span on would stand on this skew avenue");
            List<float> moved = line.ClearOfRoads(stations, true, feet, roads);
            Assert.That(moved[0], Is.EqualTo(0f));
            for (int k = 1; k < moved.Count; k++) Assert.That(line.ClearAt(moved[k], feet, roads), Is.True, $"support {k}");
            Assert.That(line.ClearAt(moved[1] - 1f, feet, roads), Is.False, "the first mast stands where the feet first clear the road");

            // A path that runs on beside the track is not crossed: its masts stay where they are.
            List<float> beside = line.ClearOfRoads(stations, true, feet, new[] { RoadAt(0f, 4f) });
            Assert.That(beside, Is.EqualTo(stations));
        }

        [Test]
        public void SlowSwitchesAreWiredCrossedAndFastOnesTangential()
        {
            Assert.That(ContactWireLine.Wiring(0f), Is.EqualTo(ContactWireLine.TurnoutWiring.Crossed), "a switch of unknown speed");
            Assert.That(ContactWireLine.Wiring(40f / 3.6f), Is.EqualTo(ContactWireLine.TurnoutWiring.Crossed));
            Assert.That(ContactWireLine.Wiring(80f / 3.6f), Is.EqualTo(ContactWireLine.TurnoutWiring.Crossed));
            Assert.That(ContactWireLine.Wiring(100f / 3.6f), Is.EqualTo(ContactWireLine.TurnoutWiring.Tangential));
            Assert.That(ContactWireLine.Wiring(160f / 3.6f), Is.EqualTo(ContactWireLine.TurnoutWiring.Tangential));
        }

        [Test]
        public void ACrossedBranchWireCrossesTheMainWireAndATangentialOneNever()
        {
            foreach (bool trailing in new[] { false, true })
            {
                // A branch parting to the east of a main line running north; trailing, the same seen the other way (two tracks merging).
                Vector3[] main = Straight(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 60f));
                Vector3[] branch = ContactWireLine.Turn(new Vector3(0f, 0f, 0f), new Vector2(0f, 1f), new Vector3(6f, 0f, 60f), Vector2.Normalize(new Vector2(0.2f, 1f)));
                if (trailing)
                {
                    Array.Reverse(main);
                    Array.Reverse(branch);
                }

                Vector2 side = ContactWireLine.BranchSide(main, branch, trailing);
                Assert.That(side.X, Is.EqualTo(1f).Within(1e-3f), $"trailing {trailing}: the branch lies east");
                Vector3 toe = trailing ? main[main.Length - 1] : main[0], far = trailing ? branch[0] : branch[branch.Length - 1];

                Vector3 crossed = toe + ContactWireLine.BranchAtToe(main, branch, trailing, ContactWireLine.TurnoutWiring.Crossed, 0.75f);
                Assert.That(crossed.Y, Is.EqualTo(0f), "a crossed branch wire is at contact height");
                Assert.That(ContactWireLine.Crossing(new[] { crossed, far }, main, out Vector3 clamp), Is.True, $"trailing {trailing}: crosses the main wire");
                Assert.That(Math.Abs(clamp.Z - toe.Z), Is.GreaterThan(1f), "beyond the toe, as the tracks part");

                Vector3 tangential = toe + ContactWireLine.BranchAtToe(main, branch, trailing, ContactWireLine.TurnoutWiring.Tangential, 0.75f);
                Assert.That(tangential.Y, Is.EqualTo(ContactWireLine.TangentialLift), "held clear above the main wire");
                Assert.That(ContactWireLine.Crossing(new[] { tangential, far }, main, out _), Is.False, $"trailing {trailing}: never crosses it");
            }
        }

        [Test]
        public void ABranchFedApartHasItsSectionInsulatorBeyondTheSwitch()
        {
            Vector3[] main = Straight(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 60f));
            Vector3[] branch = ContactWireLine.Turn(new Vector3(0f, 0f, 0f), new Vector2(0f, 1f), new Vector3(6f, 0f, 60f), Vector2.Normalize(new Vector2(0.2f, 1f)));
            Assert.That(ContactWireLine.Parting(branch, main, 0.5f, false, out Vector3 frog), Is.True);
            Assert.That(ContactWireLine.Parting(branch, main, ContactWireLine.InsulatorApart, false, out Vector3 insulator), Is.True);
            Assert.That(insulator.Z, Is.GreaterThan(frog.Z + 5f), "where the tracks lie well apart, past the frog");
            Assert.That(insulator.Z, Is.LessThan(60f));
        }

        // --------------------------------------------------------- round a platform (#1322)

        [Test]
        public void WiresFollowTracksThatSpreadRoundAPlatform([Values(34f, 84f)] float clear, [Values(false, true)] bool twoPieces)
        {
            const float Middle = 150f, Taper = 23f, Shift = 1.5f;
            float from = Middle - clear * 0.5f, to = Middle + clear * 0.5f;
            Vector3 a = Vector3.Zero, b = new Vector3(0f, 0f, 120f), c = new Vector3(0f, 0f, 300f);
            var path = new ContactWireLine(twoPieces ? new[] { Straight(a, b), Straight(b, c) } : new[] { Straight(a, c) }, false);
            float Ramp(float x) => x <= 0f ? 0f : x >= 1f ? 1f : x * x * (3f - 2f * x);
            path.Aside = (along, offset) => Math.Sign(offset) * Shift * Math.Min(Ramp((along - from + Taper) / Taper), Ramp((to + Taper - along) / Taper));
            var wires = new[] { new ContactWireLine.Wire(-1.6f, 0.2f), new ContactWireLine.Wire(1.6f, 0.2f) };
            List<float> stations = path.PullOffs(path.AroundStops(path.Stations(30f, 5.5f, 16), new[] { (from - Taper, from, to, to + Taper) }, 30f), wires, ContactWireLine.TramSweep);

            Assert.That(stations[0], Is.EqualTo(0f).Within(1e-3f));
            Assert.That(stations[stations.Count - 1], Is.EqualTo(300f).Within(1e-3f));
            foreach (float at in new[] { from - Taper, from, to, to + Taper }) Assert.That(stations.Exists(s => Math.Abs(s - at) < 5.01f), Is.True, "a support by " + at);
            Assert.That(stations.Exists(s => Math.Abs(s - Middle) < 5f), Is.False, "none through the shelter");
            if (clear < 40f) Assert.That(stations.Exists(s => s > from + 1f && s < to - 1f), Is.False, "none on a short platform");
            for (int i = 0; i + 1 < stations.Count; i++) Assert.That(stations[i + 1] - stations[i], Is.InRange(1f, 46f));
            Assert.That(path.WireAt(Middle, 1.6f).X - path.WireAt(Middle, -1.6f).X, Is.EqualTo(2f * (1.6f + Shift)).Within(0.01f).Or.EqualTo(-2f * (1.6f + Shift)).Within(0.01f));
            Assert.That(path.LargestDeviation(stations, wires), Is.LessThanOrEqualTo(ContactWireLine.TramSweep + 1e-3f), "over the tracks all the way");
        }
    }
}
