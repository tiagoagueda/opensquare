using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Streets OSM draws on top of each other (issues #1114, #1115): two ways between the same two
    /// junctions along the same line, and a junction a metre off a street that passes it with no
    /// shared node. Built as they are, the road editor finds the second street already there and
    /// builds nothing ("refused with no reason"), or the two surfaces lie over each other.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>The most two streets between the same junctions may stray from each other's line to be one street, metres.</summary>
        public const float TwinReach = 3f;

        /// <summary>How close a junction must be to a street passing it with no shared node to be put on it, metres.</summary>
        public const float SnapReach = 2.5f;

        /// <summary>Streets between the same two junctions along the same line, merged into one (issue #1114).</summary>
        public int MergedTwins;

        /// <summary>Junctions put on a street that passed them a metre or so away with no shared node (issue #1115).</summary>
        public int SnappedJunctions;

        // ---------------------------------------------------------------- twins

        /// <summary>
        /// Merges streets that run between the same two junctions along the same line (issue #1114): each
        /// point of one within <see cref="TwinReach"/> of the other. Two one-way streets running opposite
        /// ways become one two-way street with both their lanes; otherwise the one with traffic both ways is
        /// kept, then the one with more lanes, then the more important, then the lower way id. Railways,
        /// bridges and tunnels are left alone. Edges are taken in order, so the result depends only on the data.
        /// </summary>
        void MergeOverlappingTwins(List<Edge> edges)
        {
            var byEnds = new Dictionary<(long, long), List<int>>();
            for (int e = 0; e < edges.Count; e++)
            {
                Edge edge = edges[e];
                if (!Twinnable(edge)) continue;
                long a = edge.Nodes[0], b = edge.Nodes[edge.Nodes.Count - 1];
                if (a == b) continue;
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (!byEnds.TryGetValue(key, out List<int> list)) byEnds[key] = list = new List<int>();
                list.Add(e);
            }

            var dropped = new HashSet<Edge>();
            for (int e = 0; e < edges.Count; e++)
            {
                Edge keep = edges[e];
                if (dropped.Contains(keep) || !Twinnable(keep)) continue;
                long a = keep.Nodes[0], b = keep.Nodes[keep.Nodes.Count - 1];
                if (a == b || !byEnds.TryGetValue((Math.Min(a, b), Math.Max(a, b)), out List<int> list)) continue;
                foreach (int o in list)
                {
                    Edge other = edges[o];
                    if (o <= e || dropped.Contains(other)) continue;
                    OsmStreetProfile p = keep.ProfileOrWay, q = other.ProfileOrWay;
                    if (p.Level != q.Level || p.Bridge != q.Bridge || p.Tunnel != q.Tunnel) continue;
                    if (!OnEachOther(keep.Line, other.Line)) continue;
                    bool reversed = other.Nodes[0] != a;
                    Edge winner = Twin(keep, other, reversed, out OsmStreetProfile profile);
                    Edge loser = winner == keep ? other : keep;
                    winner.Profile = profile;
                    winner.StartControl |= reversed ? loser.EndControl : loser.StartControl;
                    winner.EndControl |= reversed ? loser.StartControl : loser.EndControl;
                    dropped.Add(loser);
                    MergedTwins++;
                    if (loser == keep) break;
                    keep = winner;
                }
            }

            if (dropped.Count > 0) edges.RemoveAll(dropped.Contains);
        }

        static bool Twinnable(Edge edge)
        {
            OsmStreetProfile p = edge.ProfileOrWay;
            return p != null && p.Rail == null && edge.Line != null && edge.Line.Length >= 2;
        }

        /// <summary>Whether every point of each line lies within <see cref="TwinReach"/> of the other.</summary>
        static bool OnEachOther(Vector2[] x, Vector2[] y)
        {
            foreach (Vector2 p in Samples(x))
            {
                if (DistanceToPolyline(p, y, 0, y.Length - 1) > TwinReach) return false;
            }

            foreach (Vector2 p in Samples(y))
            {
                if (DistanceToPolyline(p, x, 0, x.Length - 1) > TwinReach) return false;
            }

            return true;
        }

        /// <summary>Which of two twin streets is built, and with what profile (<paramref name="reversed"/>: drawn opposite ways).</summary>
        static Edge Twin(Edge x, Edge y, bool reversed, out OsmStreetProfile profile)
        {
            OsmStreetProfile p = x.ProfileOrWay, q = y.ProfileOrWay;
            (int forward, int backward) dp = Driving(p), dq = Driving(q);

            // Two one-way streets, opposite ways along the line: one street both ways.
            if (dp.forward > 0 && dp.backward == 0 && dq.forward > 0 && dq.backward == 0 && reversed)
            {
                profile = BothWays(p, q);
                return x;
            }

            static int BothWaysOf((int f, int b) d) => d.f > 0 && d.b > 0 ? 1 : 0;
            int c = BothWaysOf(dq).CompareTo(BothWaysOf(dp));
            if (c == 0) c = (dq.forward + dq.backward).CompareTo(dp.forward + dp.backward);
            if (c == 0) c = MergeRank(p).CompareTo(MergeRank(q));
            if (c == 0) c = x.Way.Id.CompareTo(y.Way.Id) > 0 ? 1 : 0;
            Edge winner = c > 0 ? y : x;
            profile = winner.ProfileOrWay;
            return winner;
        }

        static (int forward, int backward) Driving(OsmStreetProfile p)
        {
            int forward = 0, backward = 0;
            foreach (OsmLane lane in p.Lanes)
            {
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                if (lane.Direction == LaneDirection.Forward) forward++;
                else if (lane.Direction == LaneDirection.Backward) backward++;
                else
                {
                    forward++;
                    backward++;
                }
            }

            return (forward, backward);
        }

        /// <summary>
        /// One two-way street from two one-way streets drawn opposite ways over each other: <paramref name="p"/>'s
        /// lanes as they are, <paramref name="q"/>'s turned round on the side oncoming traffic keeps to, with no
        /// footway or parking left between the two.
        /// </summary>
        static OsmStreetProfile BothWays(OsmStreetProfile p, OsmStreetProfile q)
        {
            OsmStreetProfile both = Copy(p);
            both.Lanes.Clear();
            var turned = new List<OsmLane>();
            for (int k = q.Lanes.Count - 1; k >= 0; k--)
            {
                OsmLane l = q.Lanes[k];
                l.Direction = l.Direction == LaneDirection.Forward ? LaneDirection.Backward : l.Direction == LaneDirection.Backward ? LaneDirection.Forward : l.Direction;
                turned.Add(l);
            }

            var mine = new List<OsmLane>(p.Lanes);
            // Lanes run left to right looking along p: oncoming traffic on the left where traffic keeps right.
            List<OsmLane> left = p.LeftHandTraffic ? mine : turned, right = p.LeftHandTraffic ? turned : mine;
            while (left.Count > 1 && IsKerbside(left[left.Count - 1].Type)) left.RemoveAt(left.Count - 1);
            while (right.Count > 1 && IsKerbside(right[0].Type)) right.RemoveAt(0);
            both.Lanes.AddRange(left);
            both.Lanes.AddRange(right);
            both.SpeedLimit = Math.Max(p.SpeedLimit, q.SpeedLimit);
            both.Tram = p.Tram || q.Tram;
            both.TramGaugeMm = p.Tram ? p.TramGaugeMm : q.TramGaugeMm;   // #1260
            both.TramCentralRail = p.TramCentralRail || q.TramCentralRail; // #1261
            both.PlacementOffset = 0f;
            return both;
        }

        static bool IsKerbside(LaneType type) => type == LaneType.Sidewalk || type == LaneType.Parking || type == LaneType.Shoulder;

        // ---------------------------------------------------------------- junctions beside a street

        /// <summary>
        /// Puts a junction on a street that passes it within <see cref="SnapReach"/> with no shared node
        /// (issue #1115): OSM's lines a metre apart where a street meets another, which the import built as two
        /// arms leaving the next junction together and lying over each other. The node is added to the passing
        /// street's way where it passes, so the two meet there. Only ends of ways and nodes ways share; only
        /// streets on the same level, not bridges, tunnels, railways or paths. Ways and nodes in order.
        /// </summary>
        void SnapNearJunctions(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            var uses = new Dictionary<long, int>();
            foreach (Way w in ways)
            {
                for (int i = 0; i < w.Nodes.Count; i++)
                {
                    uses.TryGetValue(w.Nodes[i], out int n);
                    uses[w.Nodes[i]] = n + (i == 0 || i == w.Nodes.Count - 1 ? 2 : 1);
                }
            }

            var streets = new List<Way>();
            var grid = new RoadSpatialGrid(SearchCell);
            foreach (Way w in ways)
            {
                if (!Snappable(w) || !AllPlaced(w, positions)) continue;
                Box(Points(w, positions), out Vector2 min, out Vector2 max);
                grid.Add(streets.Count, min.X - SnapReach, min.Y - SnapReach, max.X + SnapReach, max.Y + SnapReach);
                streets.Add(w);
            }

            // The junctions of the snappable streets, in id order.
            var junctions = new SortedDictionary<long, Way>();
            foreach (Way w in streets)
            {
                foreach (long n in w.Nodes)
                {
                    if (uses[n] >= 2 && !junctions.ContainsKey(n)) junctions[n] = w;
                }
            }

            var nearby = new List<int>();
            foreach (KeyValuePair<long, Way> j in junctions)
            {
                long node = j.Key;
                Vector2 p = positions[node];
                grid.Query(p.X, p.Y, p.X, p.Y, nearby);
                nearby.Sort();
                foreach (int index in nearby)
                {
                    Way w = streets[index];
                    if (w.Nodes.Contains(node) || w.Profile.Level != j.Value.Profile.Level) continue;
                    int at = -1;
                    float best = SnapReach;
                    for (int k = 1; k < w.Nodes.Count; k++)
                    {
                        Vector2 a = positions[w.Nodes[k - 1]], b = positions[w.Nodes[k]];
                        float d = DistanceToSegment(p, a, b);
                        // Not at one of its nodes: a junction that close is merged with it anyway.
                        if (d > best || Vector2.Distance(p, a) < MinPiece * 0.5f || Vector2.Distance(p, b) < MinPiece * 0.5f) continue;
                        best = d;
                        at = k;
                    }

                    if (at < 0 || !MeetsLevelOf(node, w, streets, grid, positions)) continue;
                    w.Nodes.Insert(at, node);
                    SnappedJunctions++;
                }
            }
        }

        static bool Snappable(Way w)
        {
            OsmStreetProfile p = w.Profile;
            return p != null && p.Rail == null && p.Class != RoadClass.Footway && !p.Bridge && !p.Tunnel && w.Nodes.Count >= 2;
        }

        /// <summary>Whether every street through a node stands on <paramref name="w"/>'s level, so joining them is no crossing of two levels.</summary>
        static bool MeetsLevelOf(long node, Way w, List<Way> streets, RoadSpatialGrid grid, Dictionary<long, Vector2> positions)
        {
            Vector2 p = positions[node];
            var near = new List<int>();
            grid.Query(p.X, p.Y, p.X, p.Y, near);
            foreach (int index in near)
            {
                Way s = streets[index];
                if (s.Nodes.Contains(node) && s.Profile.Level != w.Profile.Level) return false;
            }

            return true;
        }
    }
}
