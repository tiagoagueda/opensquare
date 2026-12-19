using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>Junctions moved off OSM's node so the roads' driving lanes, or their <c>placement</c>, sit on OSM's lines (issue #1252).</summary>
        public int JunctionsPlaced;

        /// <summary>
        /// Lays each edge's line (issue #1252, <see cref="ImportPlacement"/>): its points
        /// <see cref="OsmStreetProfile.PlacementOffset"/> to its right, its ends where its junctions move. Every edge
        /// ending at a junction takes the same point, so they still meet. <paramref name="lines"/> holds each edge's
        /// line on OSM's nodes, in the order of <paramref name="edges"/>.
        /// </summary>
        void PlaceLines(List<Edge> edges, List<Vector2[]> lines)
        {
            // Every edge's ends at each junction, in the order of the edges, so the result does not depend on a hash order.
            var arms = new SortedDictionary<long, List<ImportPlacement.Arm>>();
            for (int e = 0; e < edges.Count; e++)
            {
                Vector2[] line = lines[e];
                if (line == null || line.Length < 2) continue;
                OsmStreetProfile profile = edges[e].Way.Profile;
                float offset = profile.PlacementOffset;
                bool road = profile.Rail == null;
                bool oneWay = road && ImportPlacement.IsOneWay(profile.Lanes);
                Vector2 first = UnitOf(line[1] - line[0]), last = UnitOf(line[line.Length - 1] - line[line.Length - 2]);
                AddArm(arms, edges[e].Nodes[0], new ImportPlacement.Arm
                {
                    Away = first, Wants = ImportPlacement.Right(first) * offset, Road = road, OneWay = oneWay, Link = profile.Link,
                });
                AddArm(arms, edges[e].Nodes[edges[e].Nodes.Count - 1], new ImportPlacement.Arm
                {
                    Away = -last, Wants = ImportPlacement.Right(last) * offset, Road = road, OneWay = oneWay, Link = profile.Link,
                });
            }

            var wanted = new SortedDictionary<long, Vector2>();
            var fixedNodes = new HashSet<long>();
            foreach (KeyValuePair<long, List<ImportPlacement.Arm>> junction in arms)
            {
                wanted[junction.Key] = ImportPlacement.JunctionShift(junction.Value);
                foreach (ImportPlacement.Arm arm in junction.Value)
                {
                    if (!arm.Road) fixedNodes.Add(junction.Key);
                }
            }

            // Junctions joined by a short road move together, by the mean of what they want, so the road keeps its
            // length: moved apart, a piece a little over the shortest built would fall under it and be dropped.
            var parent = new Dictionary<long, long>();
            long Root(long n)
            {
                while (parent.TryGetValue(n, out long p) && p != n) n = p;
                return n;
            }

            for (int e = 0; e < edges.Count; e++)
            {
                Vector2[] line = lines[e];
                if (line == null || line.Length < 2 || Length(line) >= ImportPlacement.ShortRoad) continue;
                long a = Root(edges[e].Nodes[0]), b = Root(edges[e].Nodes[edges[e].Nodes.Count - 1]);
                if (a == b) continue;
                parent[System.Math.Max(a, b)] = System.Math.Min(a, b);
            }

            var groups = new SortedDictionary<long, List<long>>();
            foreach (long node in wanted.Keys)
            {
                long root = Root(node);
                if (!groups.TryGetValue(root, out List<long> members)) groups[root] = members = new List<long>();
                members.Add(node);
            }

            var shifts = new Dictionary<long, Vector2>();
            foreach (List<long> members in groups.Values)
            {
                Vector2 sum = Vector2.Zero;
                bool held = false;
                foreach (long node in members)
                {
                    sum += wanted[node];
                    held |= fixedNodes.Contains(node);
                }

                Vector2 shift = held ? Vector2.Zero : sum / members.Count;
                if (shift.LengthSquared() < ImportPlacement.Least * ImportPlacement.Least) continue;
                foreach (long node in members)
                {
                    shifts[node] = shift;
                    JunctionsPlaced++;
                }
            }

            for (int e = 0; e < edges.Count; e++)
            {
                Edge edge = edges[e];
                shifts.TryGetValue(edge.Nodes[0], out Vector2 start);
                shifts.TryGetValue(edge.Nodes[edge.Nodes.Count - 1], out Vector2 end);
                edge.Line = ImportPlacement.Lay(lines[e], edge.Way.Profile.PlacementOffset, start, end, MinPiece);
            }
        }

        static void AddArm(SortedDictionary<long, List<ImportPlacement.Arm>> arms, long node, ImportPlacement.Arm arm)
        {
            if (!arms.TryGetValue(node, out List<ImportPlacement.Arm> list)) arms[node] = list = new List<ImportPlacement.Arm>();
            list.Add(arm);
        }

        static Vector2 UnitOf(Vector2 d) => d.LengthSquared() < 1e-9f ? Vector2.UnitX : Vector2.Normalize(d);
    }
}
