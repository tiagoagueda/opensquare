using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// The side a switch's diverging road leaves to, as OSM tags it (<c>railway:turnout_side</c>,
    /// issue #1147): looking from the blade tips (the toe) towards the frog.
    /// </summary>
    public enum TurnoutSide : sbyte
    {
        Right = -1,
        Unknown = 0,
        Left = 1,
    }

    /// <summary>
    /// Which way through a switch is the straight road (issue #1147). OSM draws a switch as three ways
    /// meeting at its node, often with a kink a few degrees either way, so which of the two branches
    /// runs straight on cannot always be told from the drawing, and the lane network would slow the
    /// main line as though it were the branch. Where OSM says which side the diverging road leaves to
    /// (<c>railway:turnout_side</c>), the other branch is the straight one, and the import lays it
    /// straight on from the toe. Unity-free.
    /// </summary>
    public static class ImportTurnouts
    {
        /// <summary>Each branch is within this of straight on from the toe, degrees, or the node is not taken for a plain switch.</summary>
        public const float BranchDegrees = 60f;

        /// <summary>The straight branch is laid straight on only when it strays from the toe's line by no more than this, degrees: a curved switch keeps its curve.</summary>
        public const float StraightenDegrees = 12f;

        /// <summary>The side a switch node's tags give, or <see cref="TurnoutSide.Unknown"/>.</summary>
        public static TurnoutSide SideOf(IReadOnlyDictionary<string, string> tags)
        {
            if (tags == null || !tags.TryGetValue("railway", out string railway) || railway != "switch") return TurnoutSide.Unknown;
            if (!tags.TryGetValue("railway:turnout_side", out string side)) return TurnoutSide.Unknown;
            return side == "left" ? TurnoutSide.Left : side == "right" ? TurnoutSide.Right : TurnoutSide.Unknown;
        }

        /// <summary>
        /// The toe and the straight branch among the three ends that meet at a switch, each given as the
        /// direction it leaves the node in (map metres, x east and y north): the toe is the end the other two
        /// both lie opposite; of those two, the diverging one is further to <paramref name="side"/> and the
        /// other is straight. False where the three do not make a switch so (a branch more than
        /// <see cref="BranchDegrees"/> off the toe's line, or no side given).
        /// </summary>
        public static bool Straight(IReadOnlyList<Vector2> away, TurnoutSide side, out int toe, out int straight)
        {
            toe = straight = -1;
            if (away == null || away.Count != 3 || side == TurnoutSide.Unknown) return false;
            float best = float.PositiveInfinity;
            for (int i = 0; i < 3; i++)
            {
                float worst = float.NegativeInfinity;
                for (int j = 0; j < 3; j++)
                {
                    if (j != i) worst = Math.Max(worst, Vector2.Dot(away[i], away[j]));
                }

                if (worst < best)
                {
                    best = worst;
                    toe = i;
                }
            }

            if (best > -(float)Math.Cos(BranchDegrees * Math.PI / 180.0))
            {
                toe = -1;
                return false;
            }

            Vector2 ahead = -away[toe];
            int a = (toe + 1) % 3, b = (toe + 2) % 3;
            // Further to the turnout's side: the larger cross product, signed so left counts positive (x east, y north).
            float sa = (int)side * Cross(ahead, away[a]), sb = (int)side * Cross(ahead, away[b]);
            straight = sa >= sb ? b : a;
            return true;
        }

        /// <summary>
        /// The one direction the toe and the straight branch take at the node, from the toe towards the
        /// frog: halfway between the two, so neither moves far. Null where the straight branch strays more
        /// than <see cref="StraightenDegrees"/> from the toe's line, a curved switch.
        /// </summary>
        public static Vector2? Through(Vector2 toeAway, Vector2 straightAway)
        {
            Vector2 ahead = -toeAway;
            float cos = Vector2.Dot(ahead, straightAway);
            if (cos < (float)Math.Cos(StraightenDegrees * Math.PI / 180.0)) return null;
            Vector2 sum = ahead + straightAway;
            return sum.LengthSquared() > 1e-12f ? Vector2.Normalize(sum) : (Vector2?)null;
        }

        static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
    }

    public sealed partial class OsmStreetNetwork
    {
        /// <summary>The side OSM gives each switch's diverging road (<c>railway:turnout_side</c>), by node (issue #1147).</summary>
        readonly Dictionary<long, TurnoutSide> m_TurnoutSides = new Dictionary<long, TurnoutSide>();

        /// <summary>Switches whose straight road was laid straight on from the toe, as OSM's turnout side tells it (issue #1147).</summary>
        public int TurnoutsStraightened;

        /// <summary>Notes the side of a switch's diverging road, where its node is tagged with one (issue #1147).</summary>
        void NoteTurnoutSide(long node, IReadOnlyDictionary<string, string> tags)
        {
            TurnoutSide side = ImportTurnouts.SideOf(tags);
            if (side != TurnoutSide.Unknown) m_TurnoutSides[node] = side;
        }

        /// <summary>
        /// Lays the straight road of every switch OSM gives a side for straight on from its toe (issue #1147):
        /// at the node, the toe's piece and the straight branch's take one direction, so a train going straight
        /// through keeps the line's speed and only the diverging road is slowed. <paramref name="root"/> maps a
        /// node to the one it was merged into. Runs once the pieces are fitted.
        /// </summary>
        void StraightenTurnouts(List<Edge> edges, Func<long, long> root)
        {
            if (m_TurnoutSides.Count == 0) return;
            var sides = new Dictionary<long, TurnoutSide>();
            foreach (KeyValuePair<long, TurnoutSide> pair in m_TurnoutSides) sides[root(pair.Key)] = pair.Value;

            // The first and last piece of each edge.
            var first = new Dictionary<int, int>();
            var last = new Dictionary<int, int>();
            for (int p = 0; p < Pieces.Count; p++)
            {
                OsmStreetPiece piece = Pieces[p];
                if (!first.TryGetValue(piece.Edge, out int f) || Pieces[f].Index > piece.Index) first[piece.Edge] = p;
                if (!last.TryGetValue(piece.Edge, out int l) || Pieces[l].Index < piece.Index) last[piece.Edge] = p;
            }

            // The railway ends at each switch node: which piece, which end, and the way it leaves the node.
            var ends = new Dictionary<long, List<(int piece, bool atStart)>>();
            for (int e = 0; e < edges.Count; e++)
            {
                if (edges[e].ProfileOrWay?.Rail == null || edges[e].Nodes.Count < 2) continue;
                long a = edges[e].Nodes[0], b = edges[e].Nodes[edges[e].Nodes.Count - 1];
                if (sides.ContainsKey(a) && first.TryGetValue(e, out int pf)) Add(ends, a, (pf, true));
                if (sides.ContainsKey(b) && last.TryGetValue(e, out int pl)) Add(ends, b, (pl, false));
            }

            var away = new Vector2[3];
            foreach (KeyValuePair<long, List<(int piece, bool atStart)>> node in ends)
            {
                List<(int piece, bool atStart)> list = node.Value;
                if (list.Count != 3) continue;
                bool ok = true;
                for (int k = 0; k < 3; k++)
                {
                    OsmStreetPiece piece = Pieces[list[k].piece];
                    Vector2 d = list[k].atStart ? piece.B - piece.A : piece.C - piece.D;
                    if (d.LengthSquared() < 1e-6f) ok = false;
                    else away[k] = Vector2.Normalize(d);
                }

                if (!ok || !ImportTurnouts.Straight(away, sides[node.Key], out int toe, out int straight)) continue;
                if (!(ImportTurnouts.Through(away[toe], away[straight]) is Vector2 through)) continue;
                Aim(Pieces[list[toe].piece], list[toe].atStart, -through);
                Aim(Pieces[list[straight].piece], list[straight].atStart, through);
                TurnoutsStraightened++;
            }
        }

        static void Add(Dictionary<long, List<(int, bool)>> ends, long node, (int, bool) end)
        {
            if (!ends.TryGetValue(node, out List<(int, bool)> list)) ends[node] = list = new List<(int, bool)>();
            list.Add(end);
        }

        /// <summary>Turns a piece's end at the node to leave it along <paramref name="away"/>, its handle as long as it was.</summary>
        static void Aim(OsmStreetPiece piece, bool atStart, Vector2 away)
        {
            if (atStart) piece.B = piece.A + away * Vector2.Distance(piece.A, piece.B);
            else piece.C = piece.D + away * Vector2.Distance(piece.D, piece.C);
        }
    }
}
