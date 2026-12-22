using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The trams' way back where two one-way tracks leave the map (issue #1323).</summary>
    public class TramEdgeLinksTests
    {
        static readonly float2 HalfMap = new float2(500f, 500f);

        static CrossSection Track(LaneDirection direction)
        {
            CrossSection section = RoadPresets.Get(RoadPresets.TramSingleTrack);
            return section.SetDirection(section.Lanes.FindIndex(l => l.Type == LaneType.LightRail), direction);
        }

        /// <summary>A track out to x = <paramref name="end"/> and one back in beside it, each 100 m long, both drawn eastwards.</summary>
        static TrafficNetwork Build(float end, float apart = 4f, LaneDirection second = LaneDirection.Backward, bool joined = false)
        {
            var input = new NetworkInput();
            void Add(float z, LaneDirection direction)
            {
                int n = input.Nodes.Count;
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(end - 100f, 2f, z) });
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(end, 3f, z) });
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(n + 1), Start = n, End = n + 1, Curve = Bezier3.Line(input.Nodes[n].Position, input.Nodes[n + 1].Position), Section = Track(direction) });
            }

            Add(0f, LaneDirection.Forward);
            Add(apart, second);
            if (joined)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = 9, Start = 1, End = 3, Curve = Bezier3.Line(input.Nodes[1].Position, input.Nodes[3].Position), Section = Track(LaneDirection.Both) });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input), halfMap: HalfMap).Network;
        }

        static List<Lane> Loops(TrafficNetwork network) => network.Lanes.Where(l => l.EdgeLoop).ToList();

        [Test]
        public void TramsComeBackFromBeyondTheEdge()
        {
            TrafficNetwork network = Build(495f);
            Lane loop = Loops(network).Single();
            Assert.That(loop.Kind, Is.EqualTo(LaneKind.Tram));
            Assert.That(loop.Wired, Is.True);
            List<Turn> turns = network.Turns.Where(t => t.FromLane == loop.Id || t.ToLane == loop.Id).ToList();
            Assert.That(turns.Count, Is.EqualTo(2));
            Lane before = network.Lanes[turns.Single(t => t.ToLane == loop.Id).FromLane], after = network.Lanes[turns.Single(t => t.FromLane == loop.Id).ToLane];
            Assert.That(before.Path.End.x, Is.EqualTo(495f).Within(3f));
            Assert.That(after.Path.Start.x, Is.EqualTo(495f).Within(3f));
            Assert.That(before.Id, Is.Not.EqualTo(after.Id));

            // A loop trams can run, beyond the edge, its ends where the tracks are.
            Assert.That(math.distance(loop.Path.Start, before.Path.End), Is.LessThan(1f));
            Assert.That(math.distance(loop.Path.End, after.Path.Start), Is.LessThan(1f));
            float furthest = 0f;
            for (float d = 0f; d <= loop.Path.Length; d += 2f) furthest = math.max(furthest, loop.Path.PointAt(d).x);
            Assert.That(furthest, Is.InRange(520f, 600f));
            Assert.That(loop.Path.Length, Is.InRange(100f, 250f));
        }

        [Test]
        public void ItsKeyStaysWhenTheNetworkIsMadeAgain()
        {
            Assert.That(Loops(Build(495f)).Single().RoadId, Is.EqualTo(Loops(Build(495f)).Single().RoadId));
            Assert.That(Build(495f).Lanes.Select(l => l.RoadId).Distinct().Count(), Is.EqualTo(Build(495f).Lanes.Count));
        }

        [Test]
        public void NowhereElse()
        {
            Assert.That(Loops(Build(300f)), Is.Empty, "ends inside the map");
            Assert.That(Loops(Build(495f, apart: 200f)), Is.Empty, "another line's track");
            Assert.That(Loops(Build(495f, second: LaneDirection.Forward)), Is.Empty, "both lead out");
            Assert.That(Loops(Build(495f, second: LaneDirection.Both)), Is.Empty, "single track, worked both ways");
            Assert.That(Loops(Build(495f, joined: true)), Is.Empty, "the tracks are joined on the map");
        }
    }
}
