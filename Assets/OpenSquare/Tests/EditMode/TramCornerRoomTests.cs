using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The room tram corners take of their arms (#1290): the two cuts of a short street with a corner at each
    /// end never meet, and the other ways a junction's trims are worked out (a fork's drawing, straight
    /// arms) leave the trams' curves the same room. Free of Unity.
    /// </summary>
    public class TramCornerRoomTests
    {
        static CrossSection Street => RoadPresets.Get(RoadPresets.TramStreet);

        /// <summary>Streets along the points, in order, one segment between each two; then the junctions shaped.</summary>
        static NetworkInput Streets(CrossSection section, params float2[] points)
        {
            var input = new NetworkInput();
            foreach (float2 p in points) input.Nodes.Add(new NetworkInput.Node { Position = new float3(p.x, 0f, p.y) });
            for (int i = 0; i + 1 < points.Length; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1, Section = section,
                    Curve = Bezier3.Line(input.Nodes[i].Position, input.Nodes[i + 1].Position),
                });
            }

            input.ShapeJunctions();
            return input;
        }

        [Test]
        public void AShortStreetWithATramCornerAtBothEndsKeepsItsMiddle()
        {
            foreach (float length in new[] { 4f, 10f, 15.5f, 20f, 30f, 45f, 80f, 140f })
            {
                // Two right angles, an S and a U, and two skewed corners.
                foreach (float2 last in new[] { new float2(length, 100f), new float2(length, -100f), new float2(length + 50f, 90f) })
                {
                    NetworkInput input = Streets(Street, new float2(0f, -100f), new float2(0f, 0f), new float2(length, 0f), last);
                    NetworkInput.Segment middle = input.Segments[1];
                    Assert.That(middle.StartTrim + middle.EndTrim, Is.LessThan(length * IntersectionGeometry.MaxBothTrimShare), $"{length} m between the corners");
                    LaneNetwork lanes = LaneNetworkBuilder.Build(input);
                    Assert.That(lanes.Lanes.Where(l => l.Segment == 1).Min(l => l.Length), Is.GreaterThan(length * 0.04f), "every lane keeps some of its length");
                }
            }
        }

        [Test]
        public void AShortStreetRunningStraightOnAtItsFarEndMayGiveTheCornerMore()
        {
            // As the Lisbon corner's 15.5 m: a corner at one end, a joint in the same line at the other.
            NetworkInput input = Streets(Street, new float2(0f, -100f), new float2(0f, 0f), new float2(20f, 0f), new float2(120f, 0f));
            NetworkInput.Segment piece = input.Segments[1];
            Assert.That(piece.StartTrim, Is.GreaterThan(20f * IntersectionGeometry.MaxTrimShare), "more than other junctions may take");
            Assert.That(piece.StartTrim, Is.LessThanOrEqualTo(20f * IntersectionGeometry.MaxTramTrimShare + 1e-3f));
            Assert.That(piece.StartTrim + piece.EndTrim, Is.LessThanOrEqualTo(20f * IntersectionGeometry.MaxBothTrimShare + 1e-3f));
        }

        [Test]
        public void AJunctionOfStreetsAtTheFarEndKeepsItsCutToo()
        {
            // A tram corner at one end, a wide crossroads the tram runs straight over at the other.
            CrossSection wide = RoadPresets.Get(RoadPresets.TramAvenue).WithTramTracks(false);
            foreach (float length in new[] { 12f, 20f, 30f, 40f })
            {
                var input = new NetworkInput();
                float3[] at = { new float3(0, 0, -100), float3.zero, new float3(length, 0, 0), new float3(length + 100, 0, 0), new float3(length, 0, 100), new float3(length, 0, -100) };
                foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
                void Add(int a, int b, CrossSection section) => input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(input.Segments.Count + 1), Start = a, End = b, Section = section, Curve = Bezier3.Line(at[a], at[b]),
                });
                Add(0, 1, Street);
                Add(1, 2, Street);
                Add(2, 3, Street);
                Add(2, 4, wide);
                Add(2, 5, wide);
                input.ShapeJunctions();
                NetworkInput.Segment piece = input.Segments[1];
                Assert.That(piece.StartTrim, Is.GreaterThan(0f));
                Assert.That(piece.StartTrim + piece.EndTrim, Is.LessThanOrEqualTo(length * IntersectionGeometry.MaxBothTrimShare + 1e-3f), $"{length} m");
            }
        }

        [TestCase(60f, 0.5f)] // even the tightest curve comes nearer than the clearance here, but not onto the pavement
        [TestCase(90f, TramCurves.CornerClearance - 0.1f)]
        [TestCase(120f, TramCurves.CornerClearance - 0.1f)]
        public void ANarrowGaugeCornerKeepsClearOfThePavement(float degrees, float clearance)
        {
            // 900 mm track may turn on 10.5 m: round the tram street's corner it must stay on the carriageway, not cut across the pavement.
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet).Clone();
            street.TrackGaugeMm = 900;
            float a = math.radians(degrees);
            var away = new float2(math.cos(a), math.sin(a));
            LaneNetwork lanes = LaneNetworkBuilder.Build(Streets(street, new float2(120f, 0f), float2.zero, away * 120f));
            float kerb = street.CarriagewayEdges().y;
            float2 corner = math.normalize(new float2(1f, 0f) + away) * (kerb / math.sin(a * 0.5f));
            int tested = 0;
            foreach (NetTurn turn in lanes.Turns)
            {
                if (turn.Junction != 1 || turn.Type == TurnType.UTurn || lanes.Lanes[turn.From].Type != LaneType.LightRail || lanes.Lanes[turn.To].Type != LaneType.LightRail) continue;
                tested++;
                for (int i = 0; i <= 40; i++)
                {
                    float2 p = turn.Curve.Position(i / 40f).xz;
                    bool beyond = p.y > kerb && away.y * p.x - away.x * p.y > kerb; // over both streets' inner kerbs
                    Assert.That(beyond, Is.False, "past the kerb corner, on the pavement");
                    Assert.That(math.distance(p, corner), Is.GreaterThan(clearance), "clear of the kerb corner");
                }
            }

            Assert.That(tested, Is.EqualTo(2), "a track each way");
        }

        static IntersectionGeometry.Arm Arm(float degrees, CrossSection section, float length = 200f)
        {
            float a = math.radians(degrees);
            return IntersectionGeometry.WithTram(new IntersectionGeometry.Arm
            {
                Centre = new[] { float2.zero, new float2(math.cos(a), math.sin(a)) * length }, LeftHalfWidth = section.HalfWidth, RightHalfWidth = section.HalfWidth,
                TrackRadius = TrackJunctionRoom.RadiusOf(section),
            }, section);
        }

        [Test]
        public void ADrawnForkLeavesTheTramsTheRoomTheJunctionGivesThem()
        {
            // A tram street meeting two others, 20° apart: they fork in the drawing. The tram trims are what the junction as built raises.
            CrossSection plain = RoadPresets.Get(RoadPresets.LocalStreet);
            var arms = new List<IntersectionGeometry.Arm> { Arm(180f, Street), Arm(80f, Street), Arm(60f, plain) };
            float[] built = IntersectionGeometry.Compute(arms).Trims, tram = IntersectionGeometry.TramTrims(arms);
            Assert.That(tram[0], Is.GreaterThan(5f), "the tram's curve starts up its arm");
            Assert.That(tram[1], Is.GreaterThan(5f));
            Assert.That(tram[2], Is.Zero, "no tram on the third");
            for (int i = 0; i < arms.Count; i++) Assert.That(tram[i], Is.LessThanOrEqualTo(built[i] + 1e-4f), "never more than the junction as built");

            Assert.That(IntersectionGeometry.TramTrims(new[] { Arm(180f, plain), Arm(80f, plain), Arm(60f, plain) }), Is.All.Zero);
            Assert.That(IntersectionGeometry.TramTrims(new[] { Arm(180f, Street) }), Is.All.Zero);
        }

        [Test]
        public void StraightArmsGivenTheirSectionsAreTrimmedForTramsToo()
        {
            var nodes = new List<RoadGeometry.NodeArm>
            {
                new RoadGeometry.NodeArm { Direction = new float3(-1, 0, 0), SegmentLength = 200f, HalfWidth = Street.HalfWidth, Section = Street },
                new RoadGeometry.NodeArm { Direction = new float3(0, 0, 1), SegmentLength = 200f, HalfWidth = Street.HalfWidth, Section = Street },
            };
            var trims = new float[2];
            RoadGeometry.ComputeTrims(nodes, trims);
            float[] same = IntersectionGeometry.Compute(new[] { Arm(180f, Street), Arm(90f, Street) }).Trims;
            Assert.That(trims[0], Is.EqualTo(same[0]).Within(0.05f));
            Assert.That(trims[1], Is.EqualTo(same[1]).Within(0.05f));

            for (int i = 0; i < nodes.Count; i++)
            {
                RoadGeometry.NodeArm arm = nodes[i];
                arm.Section = null;
                nodes[i] = arm;
            }

            var without = new float[2];
            RoadGeometry.ComputeTrims(nodes, without);
            Assert.That(without[0], Is.LessThan(trims[0]), "a road with no section given is a plain road");
        }
    }
}
