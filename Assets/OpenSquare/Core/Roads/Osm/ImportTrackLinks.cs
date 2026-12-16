using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// The track turns at a node an imported crossover may be laid from (issue #1116,
    /// <see cref="ImportCrossovers.Rules"/>), as the lane network would lay them.
    /// </summary>
    public static class ImportTrackLinks
    {
        /// <summary>
        /// A rule joining each railway track at a node to each on another arm (issue #1116), so the
        /// node's possible track turns (<see cref="At"/>) include those onto a track a train
        /// would then run against its way: between tracks that run opposite ways, a crossover takes
        /// trains onto the wrong line (<see cref="LaneNetworkBuilder.WrongLineTracks"/>), which only an
        /// exact rule opens. In segment and lane order.
        /// </summary>
        public static List<LaneRule> Every(NetworkInput input, int node)
        {
            var rules = new List<LaneRule>();
            for (int a = 0; a < input.Segments.Count; a++)
            {
                NetworkInput.Segment sa = input.Segments[a];
                if ((sa.Start != node && sa.End != node) || sa.Section == null) continue;
                for (int b = 0; b < input.Segments.Count; b++)
                {
                    NetworkInput.Segment sb = input.Segments[b];
                    if (b == a || (sb.Start != node && sb.End != node) || sb.Section == null) continue;
                    for (int i = 0; i < sa.Section.Lanes.Count; i++)
                    {
                        if (sa.Section.Lanes[i].Type != LaneType.Rail) continue;
                        for (int j = 0; j < sb.Section.Lanes.Count; j++)
                        {
                            if (sb.Section.Lanes[j].Type == LaneType.Rail) rules.Add(LaneRule.Connect(a, i, b, j));
                        }
                    }
                }
            }

            return rules;
        }

        /// <summary>
        /// The railway track turns the lane network would lay at a node with these lane rules (issue
        /// #1116), each with where its tracks lie across the line, metres right of the train's travel,
        /// and whether the train runs either track against its way, by <paramref name="input"/>'s segment indices.
        /// </summary>
        public static List<TrackLink> At(NetworkInput input, int node, IReadOnlyList<LaneRule> rules)
        {
            var links = new List<TrackLink>();
            NetworkInput local = LaneNetworkBuilder.JunctionOnly(input, node, rules, out int[] map);
            LaneNetwork network = LaneNetworkBuilder.Build(local);
            if (network.Junctions == null || network.Junctions.Length == 0) return links;
            NetJunction junction = network.Junctions[0];
            float3 centre = local.Nodes[0].Position;
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
            {
                NetTurn turn = network.Turns[t];
                NetLane from = network.Lanes[turn.From], to = network.Lanes[turn.To];
                if (from.Type != LaneType.Rail || to.Type != LaneType.Rail || from.Segment == to.Segment) continue;
                float2 d0 = math.normalizesafe(turn.Curve.Direction(0f).xz), d1 = math.normalizesafe(turn.Curve.Direction(1f).xz);
                links.Add(new TrackLink
                {
                    FromSegment = map[from.Segment],
                    FromLane = from.Index,
                    ToSegment = map[to.Segment],
                    ToLane = to.Index,
                    FromLateral = math.dot(turn.Curve.A.xz - centre.xz, new float2(d0.y, -d0.x)),
                    ToLateral = math.dot(turn.Curve.D.xz - centre.xz, new float2(d1.y, -d1.x)),
                    Travel = new System.Numerics.Vector2(d0.x, d0.y),
                    // Arriving at the lane's own start, or leaving by its end: against its way (wrong-line running).
                    FromAgainst = from.Direction != LaneDirection.Both && from.FromJunction == turn.Junction,
                    ToAgainst = to.Direction != LaneDirection.Both && to.ToJunction == turn.Junction,
                });
            }

            return links;
        }
    }
}
