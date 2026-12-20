using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>The inside of tram corners rounded off (#1325): the kerb, the back of the pavement, the beds, and the junction's outline. Free of Unity.</summary>
    public class TramKerbsTests
    {
        static readonly Vector2 East = new Vector2(1f, 0f), North = new Vector2(0f, 1f);

        static CrossSection Section(string id, int gauge = TrackGauges.Unset)
        {
            CrossSection s = RoadPresets.Get(id).Clone();
            if (gauge != TrackGauges.Unset) s.TrackGaugeMm = gauge;
            return s;
        }

        /// <summary>Two or more arms of 150 m from the origin, at these angles.</summary>
        static NetworkInput Meeting(CrossSection section, params float[] degrees)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            foreach (float d in degrees)
            {
                float a = math.radians(d);
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(math.cos(a), 0f, math.sin(a)) * 150f });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)input.Nodes.Count, Start = 0, End = input.Nodes.Count - 1, Section = section, Curve = Bezier3.Line(input.Nodes[0].Position, input.Nodes[input.Nodes.Count - 1].Position),
                });
            }

            input.ShapeJunctions();
            return input;
        }

        static List<Vector2> TurnPoints(LaneNetwork lanes, NetTurn turn) =>
            Enumerable.Range(0, 81).Select(i => turn.Curve.Position(i / 80f).xz).Select(p => new Vector2(p.x, p.y)).ToList();

        static List<NetTurn> TramTurns(LaneNetwork lanes) => lanes.Turns
            .Where(t => t.Junction == 0 && t.Type != TurnType.UTurn && lanes.Lanes[t.From].Type == LaneType.LightRail && lanes.Lanes[t.To].Type == LaneType.LightRail).ToList();

        static float Distance(Vector2 p, List<Vector2> line)
        {
            float best = float.MaxValue;
            for (int i = 1; i < line.Count; i++)
            {
                Vector2 d = line[i] - line[i - 1];
                float t = d.LengthSquared() < 1e-8f ? 0f : Math.Clamp(Vector2.Dot(p - line[i - 1], d) / d.LengthSquared(), 0f, 1f);
                best = Math.Min(best, Vector2.Distance(p, line[i - 1] + d * t));
            }

            return best;
        }

        [Test]
        public void AKerbBesideTheTrackTakesTheTracksCurve()
        {
            // Track 18 m round a right angle, the kerbs 1.6 m inside it: the kerb's curve is 16.4 m, the back of a 3 m pavement 13.4 m.
            var track = new List<Vector2>();
            Assert.That(TramKerbs.Track(East * 18f, East, North * 18f, North, track, out float radius), Is.True);
            Assert.That(radius, Is.EqualTo(18f).Within(0.01f));
            var corner = new Vector2(1.6f, 1.6f);
            float kerb = TramKerbs.Radius(corner, East, 16.4f, North, 16.4f, new[] { track }, TramCurves.CornerClearance);
            Assert.That(kerb, Is.EqualTo(16.4f).Within(0.2f));
            Assert.That(TramKerbs.BackRadius(kerb, 3f, 3f), Is.EqualTo(13.4f).Within(0.2f));
        }

        [Test]
        public void AKerbFurtherFromTheTrackIsRoundedOnlyAsFarAsTheTramNeeds()
        {
            var track = new List<Vector2>();
            TramKerbs.Track(East * 18f, East, North * 18f, North, track, out _);
            var corner = new Vector2(4.85f, 4.85f); // a traffic lane between
            float kerb = TramKerbs.Radius(corner, East, 13f, North, 13f, new[] { track }, 1.6f);
            float root = (float)Math.Sqrt(2.0);
            // Along the diagonal: the track at 18(√2 - 1) from its own corner, 1.6 m to the kerb.
            float expected = (18f * (root - 1f) + 1.6f - 4.85f * root) / (root - 1f);
            Assert.That(kerb, Is.EqualTo(expected).Within(0.25f));
            Assert.That(kerb, Is.LessThan(8f));
            Assert.That(TramKerbs.Radius(new Vector2(9f, 9f), East, 9f, North, 9f, new[] { track }, 1.6f), Is.Zero, "clear as it is");
        }

        [Test]
        public void ARoundedPavementKeepsItsWidth()
        {
            var track = new List<Vector2>();
            TramKerbs.Track(East * 18f, East, North * 18f, North, track, out _);
            var kerb = new List<Vector2> { new Vector2(18f, 1.6f), new Vector2(1.6f, 1.6f), new Vector2(1.6f, 18f) };
            var back = new List<Vector2> { new Vector2(18f, 4.6f), new Vector2(4.6f, 4.6f), new Vector2(4.6f, 18f) };
            Assert.That(TramKerbs.Round(kerb, back, East, North, new[] { track }, 1.6f), Is.True);
            Assert.That(kerb, Has.Count.EqualTo(back.Count));
            for (int i = 1; i + 1 < kerb.Count; i++) Assert.That(Vector2.Distance(kerb[i], back[i]), Is.EqualTo(3f).Within(0.05f));
            foreach (Vector2 p in track) Assert.That(Distance(p, kerb), Is.GreaterThan(1.5f));
        }

        static IEnumerable<TestCaseData> Corners()
        {
            foreach (string kind in new[] { RoadPresets.TramStreet, RoadPresets.TramAvenue, "core.tram-track" })
            {
                foreach (int gauge in new[] { TrackGauges.Unset, 900, 0 })
                {
                    foreach (float degrees in new[] { 60f, 75f, 90f, 120f, 145f, -90f }) yield return new TestCaseData(kind, gauge, degrees);
                }
            }
        }

        [TestCaseSource(nameof(Corners))]
        public void ABendIsDrawnClearOfItsTramsAndItsBedFollowsTheRails(string kind, int gauge, float degrees)
        {
            CrossSection section = Section(kind, gauge);
            NetworkInput input = Meeting(section, 0f, degrees);
            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            List<NetTurn> turns = TramTurns(lanes);
            Assert.That(turns, Has.Count.EqualTo(2), "a track each way");

            // In along the second arm, out along the first; each arm's section is seen from the node.
            float a = math.radians(degrees);
            var away = new Vector2(math.cos(a), math.sin(a));
            IntersectionGeometry.Arm tram = IntersectionGeometry.WithTram(default, section);
            float2 t = tram.TramTracks, c = section.CarriagewayEdges();
            var into = new TramKerbs.End { Point = away * input.Segments[1].StartTrim, Along = -away, Tracks = new Vector2(-t.y, -t.x), Kerbs = new Vector2(-c.y, -c.x) };
            var outOf = new TramKerbs.End { Point = East * input.Segments[0].StartTrim, Along = East, Tracks = new Vector2(t.x, t.y), Kerbs = new Vector2(c.x, c.y) };
            int n = section.Lanes.Count;
            var edgesIn = new List<float>();
            var edgesOut = new List<float>();
            for (int k = 0; k <= n; k++)
            {
                edgesIn.Add(k < n ? -section.LaneEdges(n - 1 - k).y : -section.LaneEdges(0).x);
                edgesOut.Add(k < n ? section.LaneEdges(k).x : section.LaneEdges(n - 1).y);
            }

            bool own = section.Network != TrackNetwork.Road;
            var lines = new List<List<Vector2>>();
            Assert.That(TramKerbs.Bend(into, outOf, edgesIn, edgesOut, own, tram.TramBedDrivable, TramCurves.CornerClearance, lines), Is.True);

            // The strips keep their order: no edge crosses the one beside it.
            for (int k = 0; k < n; k++)
            {
                for (int j = 1; j < lines[k].Count; j++)
                {
                    Vector2 along = lines[k][j] - lines[k][j - 1];
                    if (along.Length() < 0.01f) continue;
                    Vector2 right = Vector2.Normalize(new Vector2(along.Y, -along.X));
                    Assert.That(Vector2.Dot(lines[k + 1][j] - lines[k][j], right), Is.GreaterThan(-0.05f), $"strip {k} at {j}");
                }
            }

            foreach (NetTurn turn in turns)
            {
                List<Vector2> rail = TurnPoints(lanes, turn);
                for (int k = 0; k < n; k++)
                {
                    LaneSpec strip = section.Lanes[k];
                    if (strip.Type == LaneType.Sidewalk)
                    {
                        List<Vector2> kerb = k == 0 ? lines[1] : lines[n - 1];
                        foreach (Vector2 p in rail) Assert.That(Distance(p, kerb), Is.GreaterThan(1.45f), "the tram clear of the kerb");
                    }
                }

                // The bed: the edges of the strip the rails lie in stay half a strip away all along.
                int bed = Enumerable.Range(0, n).Where(k => section.Lanes[k].Type == LaneType.LightRail).OrderBy(k => Distance(rail[0], lines[k]) + Distance(rail[0], lines[k + 1])).First();
                float half = (edgesOut[bed + 1] - edgesOut[bed]) * 0.5f;
                foreach (Vector2 p in rail.Skip(2).Take(77))
                {
                    Assert.That(Distance(p, lines[bed]), Is.EqualTo(half).Within(0.25f), "the bed's left edge");
                    Assert.That(Distance(p, lines[bed + 1]), Is.EqualTo(half).Within(0.25f), "the bed's right edge");
                }
            }
        }

        [TestCase(TrackGauges.Unset, 90f)]
        [TestCase(TrackGauges.Unset, 60f)]
        [TestCase(900, 60f)]
        [TestCase(900, 90f)]
        public void TheOutlineIsRoundedSoTheCardWarnsOfNoKerb(int gauge, float degrees)
        {
            LaneNetwork lanes = LaneNetworkBuilder.Build(Meeting(Section(RoadPresets.TramStreet, gauge), 0f, degrees));
            List<TramJunctionTurn> turns = TramJunctionTurns.At(lanes, 0);
            Assert.That(turns, Is.Not.Empty);
            foreach (TramJunctionTurn turn in turns) Assert.That(turn.SweptPathClear, Is.True, $"{turn.Clearance:0.00} m");
        }

        [Test]
        public void AStreetWithNoTramKeepsItsCorner()
        {
            CrossSection plain = RoadPresets.Get(RoadPresets.LocalStreet);
            NetworkInput input = Meeting(plain, 0f, 90f);
            Assert.That(input.Nodes[0].Outline.Count, Is.LessThan(10));
        }

        [Test]
        public void ASharpForkOfThreeTramStreetsIsRoundedInItsPlateToo()
        {
            foreach (int gauge in new[] { TrackGauges.Unset, 900 })
            {
                CrossSection section = Section(RoadPresets.TramStreet, gauge);
                foreach (float sharp in new[] { 60f, 70f, 90f })
                {
                    NetworkInput input = Meeting(section, 0f, sharp, 220f);
                    LaneNetwork lanes = LaneNetworkBuilder.Build(input);
                    var degrees = new[] { 0f, sharp, 220f };
                    float2 c = section.CarriagewayEdges();
                    var arms = new List<JunctionPlate.Arm>();
                    var tramArms = new List<IntersectionGeometry.Arm>();
                    var trims = new List<float>();
                    for (int i = 0; i < 3; i++)
                    {
                        var d = new Vector2((float)Math.Cos(degrees[i] * Math.PI / 180.0), (float)Math.Sin(degrees[i] * Math.PI / 180.0));
                        float trim = input.Segments[i].StartTrim;
                        arms.Add(new JunctionPlate.Arm { Path = new[] { Vector2.Zero, d * trim }, Direction = d, Carriageway = new Vector2(c.x, c.y), Outer = new Vector2(-section.HalfWidth, section.HalfWidth) });
                        tramArms.Add(IntersectionGeometry.WithTram(new IntersectionGeometry.Arm { Centre = new[] { float2.zero, new float2(d.X, d.Y) * trim } }, section));
                        trims.Add(trim);
                    }

                    var shape = new JunctionPlate.Shape();
                    JunctionPlate.Build(Vector2.Zero, arms, shape, IntersectionGeometry.TramCurvesThrough(tramArms, trims), TramCurves.CornerClearance);
                    foreach (NetTurn turn in TramTurns(lanes))
                    {
                        for (int corner = 0; corner < 3; corner++)
                        {
                            if (!shape.CornerKerbed[corner]) continue;
                            List<Vector2> kerb = shape.Kerbs.GetRange(shape.CornerFirst[corner], shape.CornerCount[corner]);
                            float least = TurnPoints(lanes, turn).Min(p => Distance(p, kerb));
                            Assert.That(least, Is.GreaterThan(1.4f), $"gauge {gauge}, {sharp}°, corner {corner}");
                        }
                    }
                }
            }
        }
    }
}
