using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Where each ordinary street runs on past the two ends of its piece (issue #1319). The humps the roofs make in a
    /// street's heights are judged by the street before and after them (<see cref="ImportStreetGround"/>), and that
    /// often is another piece, in another batch of the import: so each piece carries the line on with it.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>How far past a piece's end its street's line is kept, metres.</summary>
        public const float OnwardReach = 120f;

        /// <summary>The most a street turns where it still counts as running on, as the cosine of the turn (45°).</summary>
        const float OnwardCos = 0.7071f;

        /// <summary>The node a piece's end is at: the ends of pieces that meet are the same point.</summary>
        internal static (int, int) NodeKey(Vector2 p) => ((int)Math.Round(p.X * 4f), (int)Math.Round(p.Y * 4f));

        /// <summary>Keeps on each ordinary street's piece the line its street takes before and after it.</summary>
        void MarkOnward()
        {
            var at = new Dictionary<(int, int), List<(int piece, bool start)>>();
            for (int q = 0; q < Pieces.Count; q++)
            {
                OsmStreetPiece p = Pieces[q];
                p.Before = p.After = null;
                if (!ImportStreetGround.Ordinary(p)) continue;
                for (int end = 0; end < 2; end++)
                {
                    (int, int) key = NodeKey(end == 0 ? p.A : p.D);
                    if (!at.TryGetValue(key, out List<(int, bool)> list)) at[key] = list = new List<(int, bool)>();
                    list.Add((q, end == 0));
                }
            }

            for (int q = 0; q < Pieces.Count; q++)
            {
                if (!ImportStreetGround.Ordinary(Pieces[q])) continue;
                Pieces[q].Before = Onward(at, q, atStart: true);
                Pieces[q].After = Onward(at, q, atStart: false);
            }
        }

        /// <summary>The street's line from an end of a piece on, the end itself first; null where the street ends or turns off there.</summary>
        Vector2[] Onward(Dictionary<(int, int), List<(int piece, bool start)>> at, int piece, bool atStart)
        {
            List<Vector2> line = null;
            float length = 0f;
            var been = new HashSet<int> { piece };
            while (length < OnwardReach)
            {
                Vector2[] points = LineOf(Pieces[piece]);
                Vector2 node = atStart ? points[0] : points[points.Length - 1];
                Vector2 heading = Vector2.Normalize(node - (atStart ? points[1] : points[points.Length - 2]));
                int next = -1;
                bool nextStart = false;
                float best = OnwardCos;
                foreach ((int q, bool start) in at[NodeKey(node)])
                {
                    if (been.Contains(q)) continue;
                    Vector2[] other = LineOf(Pieces[q]);
                    Vector2 off = start ? other[1] - other[0] : other[other.Length - 2] - other[other.Length - 1];
                    float cos = Vector2.Dot(heading, Vector2.Normalize(off));
                    if (!(cos > best)) continue;
                    best = cos;
                    next = q;
                    nextStart = start;
                }

                if (next < 0) break;
                been.Add(next);
                Vector2[] onto = LineOf(Pieces[next]);
                line ??= new List<Vector2> { node };
                for (int i = 1; i < onto.Length && length < OnwardReach; i++)
                {
                    Vector2 from = line[line.Count - 1], to = nextStart ? onto[i] : onto[onto.Length - 1 - i];
                    float step = Vector2.Distance(from, to);
                    if (length + step > OnwardReach) to = from + (to - from) * ((OnwardReach - length) / step);
                    line.Add(to);
                    length += step;
                }

                piece = next;
                atStart = !nextStart;
            }

            return line?.ToArray();
        }
    }
}
