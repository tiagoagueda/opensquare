using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>
        /// Two streets meeting end to end turn by no more than this at their node, degrees, for their ends to be
        /// laid in one direction (issue #1208); a sharper turn is a real corner, and keeps it.
        /// </summary>
        public const float JoinDegrees = 45f;

        /// <summary>Nodes where two streets met at a kink and were laid on in one direction (issue #1208).</summary>
        public int JoinsSmoothed;

        /// <summary>
        /// Lays the ends of two streets that meet end to end at a node, and nothing else there, in one direction
        /// (issue #1208). Each edge's curves take its own line's direction at their ends, so where OSM splits a
        /// road (its lanes change, a bridge starts, a way ends) the last stretch before the node and the first
        /// after it each pointed its own way, and the road was drawn with a kink, its edges notched and mitred,
        /// at every such node. Here both ends take the mean of the two directions, their handles as long as they
        /// were. Railways are left as they are (their switches are laid by <see cref="StraightenTurnouts"/>), and
        /// so is a turn sharper than <see cref="JoinDegrees"/>. Runs once the pieces are fitted.
        /// </summary>
        void SmoothJoins(List<Edge> edges)
        {
            // The first and last piece of each edge.
            var first = new Dictionary<int, int>();
            var last = new Dictionary<int, int>();
            for (int p = 0; p < Pieces.Count; p++)
            {
                OsmStreetPiece piece = Pieces[p];
                if (!first.TryGetValue(piece.Edge, out int f) || Pieces[f].Index > piece.Index) first[piece.Edge] = p;
                if (!last.TryGetValue(piece.Edge, out int l) || Pieces[l].Index < piece.Index) last[piece.Edge] = p;
            }

            // Every edge's ends at each node, railways included, so a node where a railway also ends is left alone.
            var ends = new Dictionary<long, List<(int piece, bool atStart, bool road)>>();
            var order = new List<long>();
            for (int e = 0; e < edges.Count; e++)
            {
                if (edges[e].Nodes.Count < 2 || !first.TryGetValue(e, out int pf) || !last.TryGetValue(e, out int pl)) continue;
                bool road = edges[e].ProfileOrWay?.Rail == null;
                AddEnd(ends, order, edges[e].Nodes[0], (pf, true, road));
                AddEnd(ends, order, edges[e].Nodes[edges[e].Nodes.Count - 1], (pl, false, road));
            }

            float least = (float)Math.Cos(JoinDegrees * Math.PI / 180.0);
            foreach (long node in order)
            {
                List<(int piece, bool atStart, bool road)> list = ends[node];
                if (list.Count != 2 || !list[0].road || !list[1].road || list[0].piece == list[1].piece) continue;
                if (!(JoinedOn(Away(Pieces[list[0].piece], list[0].atStart), Away(Pieces[list[1].piece], list[1].atStart), least) is Vector2 through)) continue;
                Aim(Pieces[list[0].piece], list[0].atStart, -through);
                Aim(Pieces[list[1].piece], list[1].atStart, through);
                JoinsSmoothed++;
            }
        }

        static void AddEnd(Dictionary<long, List<(int, bool, bool)>> ends, List<long> order, long node, (int, bool, bool) end)
        {
            if (!ends.TryGetValue(node, out List<(int, bool, bool)> list))
            {
                ends[node] = list = new List<(int, bool, bool)>();
                order.Add(node);
            }

            list.Add(end);
        }

        /// <summary>The way a piece's end leaves its node, from its handle; zero where the handle has no length.</summary>
        static Vector2 Away(OsmStreetPiece piece, bool atStart)
        {
            Vector2 d = atStart ? piece.B - piece.A : piece.C - piece.D;
            return d.LengthSquared() < 1e-6f ? Vector2.Zero : Vector2.Normalize(d);
        }

        /// <summary>
        /// The one direction two ends meeting at a node are laid in, from the first towards the second, given the
        /// unit directions each leaves the node in: the mean of the way through. Null where either is zero, where
        /// they already run on straight, or where the road turns there by more than the angle whose cosine is
        /// <paramref name="least"/> (a corner).
        /// </summary>
        public static Vector2? JoinedOn(Vector2 awayFirst, Vector2 awaySecond, float least)
        {
            if (awayFirst == Vector2.Zero || awaySecond == Vector2.Zero) return null;
            float straight = Vector2.Dot(-awayFirst, awaySecond);
            if (straight < least || straight > 0.99999f) return null;
            Vector2 through = awaySecond - awayFirst;
            return through.LengthSquared() < 1e-9f ? (Vector2?)null : Vector2.Normalize(through);
        }
    }
}
