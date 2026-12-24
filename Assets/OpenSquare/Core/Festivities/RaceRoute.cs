using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Festivities
{
    /// <summary>
    /// The route of a run round the streets (issue #761): a loop from a corner of
    /// the road graph of about a wanted length. It goes out to a corner by the
    /// shortest way and back by the shortest way that uses none of the same streets,
    /// trying corners about two fifths of the length away and keeping the loop
    /// nearest the wanted length; in a town with no loop it runs out and back.
    /// Whole numbers, ties by the streets' order, so every machine finds the same. Pure.
    /// </summary>
    public sealed class RaceRoute
    {
        public const int MaxMetres = 45_000;

        /// <summary>Most corners tried.</summary>
        const int Tries = 24;

        /// <summary>A street between two corners.</summary>
        public readonly struct Street
        {
            public readonly int A;
            public readonly int B;
            public readonly int Metres;
            public readonly ulong Id;

            public Street(int a, int b, int metres, ulong id)
            {
                A = a;
                B = b;
                Metres = Math.Max(1, metres);
                Id = id;
            }
        }

        /// <summary>The streets run, in order; one of an out-and-back route once.</summary>
        public ulong[] Streets { get; private set; }

        /// <summary>The distance run, metres.</summary>
        public int Metres { get; private set; }

        /// <summary>It runs back the way it came.</summary>
        public bool OutAndBack { get; private set; }

        /// <summary>The route from corner <paramref name="start"/>, or null when nothing near half the length can be run.</summary>
        public static RaceRoute Find(int corners, IReadOnlyList<Street> streets, int start, int metres)
        {
            if (streets == null || start < 0 || start >= corners || metres <= 0) return null;
            var arms = new List<int>[corners];
            for (int i = 0; i < streets.Count; i++)
            {
                Street s = streets[i];
                if (s.A < 0 || s.B < 0 || s.A >= corners || s.B >= corners || s.A == s.B) continue;
                (arms[s.A] ??= new List<int>()).Add(i);
                (arms[s.B] ??= new List<int>()).Add(i);
            }

            long want = metres;
            var outward = new Search(corners, streets, arms);
            outward.Run(start, null, want * 6 / 10);

            // The corners a fifth to three fifths of the way, the nearest to two fifths first.
            var turns = new List<int>();
            for (int c = 0; c < corners; c++)
            {
                if (c != start && outward.Distance[c] <= want * 6 / 10 && outward.Distance[c] >= want / 5) turns.Add(c);
            }

            turns.Sort((a, b) =>
            {
                int near = Math.Abs(outward.Distance[a] * 5 - want * 2).CompareTo(Math.Abs(outward.Distance[b] * 5 - want * 2));
                return near != 0 ? near : a.CompareTo(b);
            });

            RaceRoute best = null;
            long bestOff = long.MaxValue;
            int every = Math.Max(1, turns.Count / Tries);
            var homeward = new Search(corners, streets, arms);
            for (int t = 0; t < turns.Count; t += every)
            {
                List<int> go = outward.PathTo(turns[t]);
                homeward.Run(turns[t], new HashSet<int>(go), want * 3 / 2);
                if (homeward.Distance[start] == long.MaxValue) continue;
                long total = outward.Distance[turns[t]] + homeward.Distance[start];
                long off = Math.Abs(total - want);
                if (off >= bestOff || total * 2 < want || total * 2 > want * 3) continue;
                bestOff = off;
                List<int> back = homeward.PathTo(start);
                best = Of(streets, go, back, total);
            }

            if (best != null) return best;

            // No loop: out to the farthest corner within half the length, and back.
            int far = -1;
            for (int c = 0; c < corners; c++)
            {
                if (c == start || outward.Distance[c] > want / 2) continue;
                if (far < 0 || outward.Distance[c] > outward.Distance[far]) far = c;
            }

            if (far < 0 || outward.Distance[far] * 4 < want) return null;
            RaceRoute there = Of(streets, outward.PathTo(far), null, outward.Distance[far] * 2);
            there.OutAndBack = true;
            return there;
        }

        static RaceRoute Of(IReadOnlyList<Street> streets, List<int> go, List<int> back, long metres)
        {
            var ids = new List<ulong>();
            foreach (int s in go) ids.Add(streets[s].Id);
            if (back != null)
            {
                foreach (int s in back) ids.Add(streets[s].Id);
            }

            return new RaceRoute { Streets = ids.ToArray(), Metres = (int)Math.Min(int.MaxValue, metres) };
        }

        /// <summary>Shortest ways from one corner.</summary>
        sealed class Search
        {
            readonly IReadOnlyList<Street> m_Streets;
            readonly List<int>[] m_Arms;
            readonly int[] m_By;
            readonly SortedSet<(long metres, int corner)> m_Open = new SortedSet<(long, int)>();
            int m_From;

            /// <summary>Metres from the start corner; long.MaxValue when not reached.</summary>
            public readonly long[] Distance;

            public Search(int corners, IReadOnlyList<Street> streets, List<int>[] arms)
            {
                m_Streets = streets;
                m_Arms = arms;
                m_By = new int[corners];
                Distance = new long[corners];
            }

            public void Run(int from, HashSet<int> closed, long limit)
            {
                for (int i = 0; i < Distance.Length; i++)
                {
                    Distance[i] = long.MaxValue;
                    m_By[i] = -1;
                }

                m_From = from;
                m_Open.Clear();
                Distance[from] = 0;
                m_Open.Add((0, from));
                while (m_Open.Count > 0)
                {
                    (long metres, int corner) = m_Open.Min;
                    m_Open.Remove((metres, corner));
                    if (m_Arms[corner] == null) continue;
                    foreach (int s in m_Arms[corner])
                    {
                        if (closed != null && closed.Contains(s)) continue;
                        Street street = m_Streets[s];
                        int next = street.A == corner ? street.B : street.A;
                        long there = metres + street.Metres;
                        if (there > limit || there >= Distance[next]) continue;
                        if (Distance[next] != long.MaxValue) m_Open.Remove((Distance[next], next));
                        Distance[next] = there;
                        m_By[next] = s;
                        m_Open.Add((there, next));
                    }
                }
            }

            /// <summary>The streets from the start corner to a corner reached, in order.</summary>
            public List<int> PathTo(int corner)
            {
                var path = new List<int>();
                while (corner != m_From)
                {
                    int s = m_By[corner];
                    path.Add(s);
                    corner = m_Streets[s].A == corner ? m_Streets[s].B : m_Streets[s].A;
                }

                path.Reverse();
                return path;
            }
        }
    }
}
