using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The traffic network gives a railway merge what a home signal and the route claims read (#1148).</summary>
    public class RailJunctionRoutesTests
    {
        /// <summary>Two tracks from the west merging at the origin into one running east.</summary>
        static TrafficNetwork Merge()
        {
            string preset = RailPresets.DefaultId(RailKind.Heavy, 1, Electrification.None, RailRules.Current);
            var input = new NetworkInput();
            float3[] at = { new float3(-500, 0, -40), new float3(-500, 0, 40), float3.zero, new float3(500, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            int[,] ends = { { 0, 2 }, { 1, 2 }, { 2, 3 } };
            for (int i = 0; i < 3; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = ends[i, 0], End = ends[i, 1], Curve = Bezier3.Line(at[ends[i, 0]], at[ends[i, 1]]), Section = RoadPresets.Get(preset),
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        [Test]
        public void MergingRoutesConflictSoOnlyOneTrainIsClearedAtATime()
        {
            TrafficNetwork network = Merge();
            int conflicting = 0;
            foreach (Turn turn in network.Turns)
            {
                if (network.Lanes[turn.FromLane].Kind != LaneKind.Rail) continue;
                foreach (int other in turn.Conflicts)
                {
                    if (network.Lanes[network.Turns[other].FromLane].Kind == LaneKind.Rail && network.Turns[other].FromLane != turn.FromLane) conflicting++;
                }
            }

            Assert.Greater(conflicting, 0, "the two approach routes merge into one lane");
        }

        [Test]
        public void NoRouteIsSetBeforeAnyTrainRuns()
        {
            var trains = new BusService();
            Assert.AreEqual(-1, trains.RouteSetFrom(0));
            Assert.IsFalse(trains.RouteBlocked(0));
        }
    }
}
