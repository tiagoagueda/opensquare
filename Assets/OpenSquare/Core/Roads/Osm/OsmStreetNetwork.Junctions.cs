using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Slip roads that meet a junction the import moved (issue #1108). Merging two carriageways into
    /// one street along their middle line moves their junctions a few metres sideways; a slip road that
    /// joined one of them there kept the rest of its line where OSM drew it, so its last metres swung
    /// round to the new place: a sharp bend (a motorway slip road with a 9 m curve) where it should
    /// slide in at a shallow angle.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>The least length of street that follows a moved junction, fading out along it, metres.</summary>
        public const float FollowReach = 2f * MinPiece;

        /// <summary>The length that follows is this many times how far the junction moved, up to <see cref="FollowMost"/>.</summary>
        public const float FollowPerMetre = 10f;

        /// <summary>The most length of street that follows a moved junction, metres.</summary>
        public const float FollowMost = 60f;

        /// <summary>Points of streets moved along with a junction the import moved (issue #1108).</summary>
        public int FollowedPoints;

        /// <summary>
        /// Moves the points of each slip road (<c>*_link</c>) near a junction the import moved (positions
        /// differ from <paramref name="before"/>) along with it: by the junction's move across the road,
        /// fading to nothing at <see cref="FollowPerMetre"/> times that move along it (between
        /// <see cref="FollowReach"/> and <see cref="FollowMost"/>), so the road bends gently over that
        /// length to meet the junction where it now stands. A move along the road only makes it shorter or
        /// longer, so it is not followed. A walk stops at the next junction and at a point that moved
        /// itself. Other streets keep their line: tried on them, the pass pulled streets beside each other
        /// closer at their ends (the Ponte maps of #1098 had more overlaps). Ways are taken in their
        /// order, so the result depends only on the data.
        /// </summary>
        void FollowMovedJunctions(List<Way> ways, Dictionary<long, Vector2> positions, Dictionary<long, Vector2> before)
        {
            var uses = new Dictionary<long, int>();
            foreach (Way way in ways)
            {
                for (int i = 0; i < way.Nodes.Count; i++)
                {
                    uses.TryGetValue(way.Nodes[i], out int n);
                    uses[way.Nodes[i]] = n + (i == 0 || i == way.Nodes.Count - 1 ? 2 : 1);
                }
            }

            bool Moved(long n, out Vector2 by)
            {
                by = Vector2.Zero;
                if (!before.TryGetValue(n, out Vector2 was) || !positions.TryGetValue(n, out Vector2 now)) return false;
                by = now - was;
                return by.LengthSquared() > 0.01f;
            }

            var shifts = new Dictionary<long, Vector2>();
            var order = new List<long>();
            foreach (Way way in ways)
            {
                if (!IsLink(way.Profile)) continue;
                for (int i = 0; i < way.Nodes.Count; i++)
                {
                    long n = way.Nodes[i];
                    if (uses[n] < 2 || !Moved(n, out Vector2 moved)) continue;
                    for (int dir = -1; dir <= 1; dir += 2)
                    {
                        // Only the move across the street: a junction moved along it shortens or lengthens it, no bend.
                        int next = i + dir;
                        if (next < 0 || next >= way.Nodes.Count || !before.TryGetValue(way.Nodes[next], out Vector2 ahead)) continue;
                        Vector2 run = ahead - before[n];
                        if (run.LengthSquared() < 1e-6f) continue;
                        run = Vector2.Normalize(run);
                        Vector2 by = moved - run * Vector2.Dot(moved, run);
                        if (by.LengthSquared() <= 0.01f) continue;
                        float reach = Math.Min(FollowMost, Math.Max(FollowReach, FollowPerMetre * by.Length()));
                        float along = 0f;
                        long previous = n;
                        for (int k = i + dir; k >= 0 && k < way.Nodes.Count; k += dir)
                        {
                            long m = way.Nodes[k];
                            if (m == previous || !before.TryGetValue(m, out Vector2 at) || uses[m] >= 2 || Moved(m, out _)) break;
                            along += Vector2.Distance(before[previous], at);
                            if (along >= reach) break;
                            if (!shifts.TryGetValue(m, out Vector2 had))
                            {
                                had = Vector2.Zero;
                                order.Add(m);
                            }

                            shifts[m] = had + by * (1f - along / reach);
                            previous = m;
                        }
                    }
                }
            }

            foreach (long m in order) positions[m] = before[m] + shifts[m];
            FollowedPoints += order.Count;
        }

        static bool IsLink(OsmStreetProfile p) =>
            p != null && p.Rail == null && p.Highway != null && p.Highway.EndsWith("_link", StringComparison.Ordinal);

        /// <summary>Where the nodes of the ways stand now, to tell later which the import moved.</summary>
        static Dictionary<long, Vector2> WayNodePositions(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            var result = new Dictionary<long, Vector2>();
            foreach (Way way in ways)
            {
                if (way?.Nodes == null) continue;
                foreach (long n in way.Nodes)
                {
                    if (positions.TryGetValue(n, out Vector2 p)) result[n] = p;
                }
            }

            return result;
        }
    }
}
