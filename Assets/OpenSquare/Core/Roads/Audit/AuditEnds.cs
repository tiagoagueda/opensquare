using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// Points on the map the network audit looks up by place (issue #1098, #1211): the ends of the OSM pieces the
    /// import was given, and the ends of the pieces it refused, each with what it is. Kept by the metre square, so
    /// a look-up reads the nine squares around a point: about a metre and a half each way.
    /// </summary>
    public sealed class AuditEnds<T>
    {
        readonly Dictionary<long, List<T>> m_Squares = new Dictionary<long, List<T>>();

        /// <summary>How many ends were added.</summary>
        public int Count { get; private set; }

        static long Square(long x, long z) => (z << 32) ^ (x & 0xffffffffL);

        public void Add(float x, float z, T what)
        {
            long key = Square((long)Math.Floor(x), (long)Math.Floor(z));
            if (!m_Squares.TryGetValue(key, out List<T> list)) m_Squares[key] = list = new List<T>(1);
            list.Add(what);
            Count++;
        }

        /// <summary>How many ends lie in the nine metre squares around (x, z).</summary>
        public int CountNear(float x, float z)
        {
            int sum = 0;
            long cx = (long)Math.Floor(x), cz = (long)Math.Floor(z);
            for (long i = -1; i <= 1; i++)
            {
                for (long j = -1; j <= 1; j++)
                {
                    if (m_Squares.TryGetValue(Square(cx + i, cz + j), out List<T> list)) sum += list.Count;
                }
            }

            return sum;
        }

        /// <summary>The first end found in the nine metre squares around (x, z), in a fixed order (west to east, south to north); false for none.</summary>
        public bool TryNear(float x, float z, out T what)
        {
            long cx = (long)Math.Floor(x), cz = (long)Math.Floor(z);
            for (long i = -1; i <= 1; i++)
            {
                for (long j = -1; j <= 1; j++)
                {
                    if (m_Squares.TryGetValue(Square(cx + i, cz + j), out List<T> list) && list.Count > 0)
                    {
                        what = list[0];
                        return true;
                    }
                }
            }

            what = default;
            return false;
        }
    }

    /// <summary>What the audit says of a dead end of the game's network where OSM has piece ends (issue #1211).</summary>
    public enum DeadEndKind
    {
        /// <summary>At the map's edge.</summary>
        MapEdge,

        /// <summary>OSM ends there too (or the OSM pieces are not known).</summary>
        Plain,

        /// <summary>OSM goes on there, but the import refused the piece beyond: the refusal is the cause, not the join.</summary>
        Refused,

        /// <summary>OSM joins two or more pieces there and the game built them, but not joined: the join was lost.</summary>
        LostJoin,
    }

    public static class AuditDeadEnds
    {
        /// <summary>
        /// What a dead end of one arm is, from how many OSM piece ends lie there (<paramref name="osmEnds"/>, -1 when
        /// not known) and how many of them are of pieces the import refused (<paramref name="refusedEnds"/>; issue #1211:
        /// 686 of the 722 joins the #1188 test counted as lost were pieces the import refused, with their own warnings).
        /// Where the pieces left after the refused ones are still two or more, a join was lost as well.
        /// </summary>
        public static DeadEndKind Classify(bool atMapEdge, int osmEnds, int refusedEnds)
        {
            if (atMapEdge) return DeadEndKind.MapEdge;
            if (osmEnds < 2) return DeadEndKind.Plain;
            return refusedEnds > 0 && osmEnds - refusedEnds <= 1 ? DeadEndKind.Refused : DeadEndKind.LostJoin;
        }

        /// <summary>
        /// What OSM has at a plain dead end, the start of its line: from how many OSM piece ends lie there
        /// (<paramref name="osmEnds"/>, -1 when not known) and the road classes the import kept
        /// (<paramref name="keptClasses"/>, the <c>-osrealmaphighways</c> list; null or empty for every class).
        /// The OSM pieces the audit knows are the ones the import was given, so with a class filter an end of them
        /// is not an end of OSM: a motorway's slip road that goes on as a roundabout or a town's avenue stops there
        /// in the game and in those pieces alike (#1238, the Buraca box of wave 8).
        /// </summary>
        public static string OsmNote(int osmEnds, IReadOnlyList<string> keptClasses)
        {
            if (osmEnds < 0) return "OSM not known; ";
            if (osmEnds != 1) return "no OSM end here; ";
            if (keptClasses == null || keptClasses.Count == 0) return "a dead end in OSM too; ";
            return "a dead end of the OSM classes the import kept (" + string.Join(",", keptClasses) + ") too: OSM may go on as a road of a class left out; ";
        }
    }
}
