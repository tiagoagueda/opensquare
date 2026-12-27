using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;
using Turn = OpenSquare.Core.Traffic.Turn;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Double track whose running side changes at a node (#1729): each track goes over to its place on the other side on a
    /// curve its trains can take, the two cross at grade, and trains wait for each other there. Free of Unity's engine.
    /// </summary>
    public partial class TrackChangeOverTests
    {
        static CrossSection Railway(RailKind kind, int tracks) => RoadPresets.Get(RailPresets.DefaultId(kind, tracks, Electrification.Overhead, RailRules.Current));

        static TrafficSides All(TrafficSide side) => new TrafficSides { Road = side, HeavyRail = side, LightRail = side, Tram = side, Metro = side };

        /// <summary>A line along x in pieces of <paramref name="length"/> metres, as many each side of 0, those beyond it mirrored when it <paramref name="changes"/> sides.</summary>
        static NetworkInput Line(CrossSection section, bool changes, float length = 600f, int eachSide = 1)
        {
            var input = new NetworkInput();
            for (int i = -eachSide; i <= eachSide; i++) input.Nodes.Add(new NetworkInput.Node { Position = new float3(i * length, 0f, 0f) });
            for (int i = 0; i < 2 * eachSide; i++)
            {
                bool beyond = changes && i >= eachSide;
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(input.Nodes[i].Position, input.Nodes[i + 1].Position),
                    Section = beyond ? section.Mirrored() : section,
                    Sides = beyond ? All(TrafficSide.Left) : (TrafficSides?)null,
                });
            }

            input.ShapeJunctions();
            return input;
        }

        static List<NetTurn> Across(LaneNetwork n, int node = 1) =>
            n.Turns.Where(t => t.Junction == node && t.Type != TurnType.UTurn && n.Lanes[t.From].Type.IsTrack() && n.Lanes[t.To].Type.IsTrack()).ToList();

        static IEnumerable<TestCaseData> Lines()
        {
            yield return new TestCaseData(Railway(RailKind.Commuter, 2), 150f).SetName("a railway");
            yield return new TestCaseData(Railway(RailKind.LightRail, 2), 24f).SetName("light rail");
            yield return new TestCaseData(RoadPresets.Get(RoadPresets.TramTrack), 24f).SetName("tram track");
            yield return new TestCaseData(RoadPresets.Get(RoadPresets.TramStreet), 24f).SetName("trams in a street");
        }

        [TestCaseSource(nameof(Lines))]
        public void EachTrackCrossesToTheOtherSideOnACurveItsTrainsCanTake(CrossSection section, float radius)
        {
            NetworkInput input = Line(section, changes: true);
            Assert.That(input.Segments[0].EndTrim, Is.GreaterThan(5f), "room for the crossing");
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            List<NetTurn> turns = Across(n);
            Assert.That(turns.Count, Is.EqualTo(2), "each track to its own beyond, no other way");
            Assert.That(turns.Select(t => t.From).Distinct().Count(), Is.EqualTo(2));
            Assert.That(turns.Select(t => t.To).Distinct().Count(), Is.EqualTo(2));
            foreach (NetTurn t in turns)
            {
                Assert.That(t.ChangesOver, Is.True);
                float before = n.Lanes[t.From].Curve.D.z, after = n.Lanes[t.To].Curve.A.z;
                Assert.That(before * after, Is.LessThan(0f), "over the middle of the line");
                Assert.That(RailSections.MinRadius(t.Curve, 16), Is.GreaterThan(radius));
                Assert.That(t.SpeedLimit, Is.GreaterThan(4f));
            }

            TrafficNetwork network = TrafficNetworkAdapter.Build(n).Network;
            Turn first = Traffic(network, n, turns[0]), second = Traffic(network, n, turns[1]);
            Assert.That(first.Conflicts, Does.Contain(second.Id), "one train at a time over the crossing");
        }

        static Turn Traffic(TrafficNetwork network, LaneNetwork n, NetTurn turn) => network.Turns.Single(t =>
            math.distance(t.Path.PointAt(0f).xz, turn.Curve.A.xz) < 0.05f &&
            math.distance(t.Path.PointAt(t.Path.Length).xz, turn.Curve.D.xz) < 0.05f);

        [TestCaseSource(nameof(Lines))]
        public void ALineThatKeepsItsSideIsLeftAsItWas(CrossSection section, float radius)
        {
            NetworkInput plain = Line(section, changes: false), painted = Line(section, changes: false);
            foreach (NetworkInput.Segment s in painted.Segments) s.Sides = All(TrafficSide.Right);
            painted.ShapeJunctions();
            for (int i = 0; i < 2; i++)
            {
                Assert.That(painted.Segments[i].StartTrim, Is.EqualTo(plain.Segments[i].StartTrim));
                Assert.That(painted.Segments[i].EndTrim, Is.EqualTo(plain.Segments[i].EndTrim));
            }

            List<NetTurn> was = Across(LaneNetworkBuilder.Build(plain)), now = Across(LaneNetworkBuilder.Build(painted));
            Assert.That(now.Select(t => (t.From, t.To, t.SpeedLimit, t.Length)), Is.EqualTo(was.Select(t => (t.From, t.To, t.SpeedLimit, t.Length))));
            Assert.That(now.Any(t => t.ChangesOver), Is.False);
        }

        [Test]
        public void SingleTrackRunsStraightOn()
        {
            NetworkInput input = Line(Railway(RailKind.Commuter, 1), changes: true);
            Assert.That(input.Segments[0].EndTrim, Is.LessThan(0.01f));
            foreach (NetTurn t in Across(LaneNetworkBuilder.Build(input)))
            {
                Assert.That(t.ChangesOver, Is.False);
                Assert.That(math.abs(t.Curve.A.z - t.Curve.D.z), Is.LessThan(0.01f));
            }
        }

        [Test]
        public void APieceTooShortForTheCurveStillCarriesTheLineSlowly()
        {
            LaneNetwork n = LaneNetworkBuilder.Build(Line(Railway(RailKind.Commuter, 2), changes: true, length: 30f));
            TrafficNetwork network = TrafficNetworkAdapter.Build(n).Network;
            foreach (NetTurn t in Across(n))
            {
                Assert.That(RailSections.MinRadius(t.Curve, 16), Is.LessThan(150f), "less room than the curve wants");
                Assert.That(Traffic(network, n, t).TrackRadius, Is.GreaterThanOrEqualTo(150f), "no train is kept off its own line");
                Assert.That(t.SpeedLimit, Is.GreaterThan(4f).And.LessThan(15f));
            }
        }
    }
}
