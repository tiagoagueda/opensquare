using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The planning of one drive over the blocks of the apron roads (issue
    /// #1455): each block's taken times, and the earliest drive through the times
    /// that are free.
    /// </summary>
    public sealed partial class GroundTraffic
    {
        const double Eps = 1e-6;

        // ---------------------------------------------------------------- who is in a block when

        /// <summary>The times each block is taken, apart and in order.</summary>
        readonly Dictionary<long, List<(double from, double to)>> m_Taken = new Dictionary<long, List<(double from, double to)>>();

        /// <summary>The first time taken that ends after <paramref name="t"/>, or the list's end.</summary>
        static int After(List<(double from, double to)> list, double t)
        {
            int lo = 0, hi = list.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (list[mid].to > t + Eps) hi = mid;
                else lo = mid + 1;
            }

            return lo;
        }

        /// <summary>The block's next time taken that ends after <paramref name="t"/>; for ever away when there is none.</summary>
        (double from, double to) Next(long key, double t)
        {
            if (!m_Taken.TryGetValue(key, out List<(double from, double to)> list)) return (double.PositiveInfinity, double.PositiveInfinity);
            int i = After(list, t);
            return i < list.Count ? list[i] : (double.PositiveInfinity, double.PositiveInfinity);
        }

        void Take(long key, double from, double to)
        {
            if (!m_Taken.TryGetValue(key, out List<(double from, double to)> list)) m_Taken[key] = list = new List<(double from, double to)>();
            int i = list.Count;
            while (i > 0 && list[i - 1].from > from) i--;
            list.Insert(i, (from, to));
        }

        /// <summary>Takes the blocks of a planned drive for the times it is in them.</summary>
        void Take(Drive d, float front, float rear)
        {
            foreach (Entry e in d.Way.Entries) Take(e.Key, d.LeavesAt(e.Start - front), d.ComesTo(e.End + rear));
        }

        /// <summary>Forgets the times that are over.</summary>
        void Prune(double now)
        {
            foreach (List<(double from, double to)> list in m_Taken.Values)
            {
                int gone = 0;
                while (gone < list.Count && list[gone].to < now - 1) gone++;
                if (gone > 0) list.RemoveRange(0, gone);
            }
        }

        // ---------------------------------------------------------------- a drive

        /// <summary>A planned drive: where its vehicle's middle is when.</summary>
        sealed class Drive
        {
            public Way Way;

            /// <summary>Its times and places along the way, at one speed (or standing) between them.</summary>
            public readonly List<(double t, float s)> Keys = new List<(double t, float s)>();

            /// <summary>The seconds it waits on the road.</summary>
            public double WaitedS;

            public double Start => Keys[0].t;
            public double End => Keys[Keys.Count - 1].t;

            public float At(double t)
            {
                int i = 1;
                while (i < Keys.Count - 1 && Keys[i].t < t) i++;
                (double t0, float s0) = Keys[i - 1];
                (double t1, float s1) = Keys[i];
                double k = t1 - t0 > 1e-9 ? Math.Max(0, Math.Min(1, (t - t0) / (t1 - t0))) : 1;
                return (float)(s0 + (s1 - s0) * k);
            }

            /// <summary>When it first comes to a place along its way.</summary>
            public double ComesTo(float s)
            {
                int i = 0;
                while (i < Keys.Count - 1 && Keys[i].s < s - 1e-3f) i++;
                return i == 0 ? Start : Between(Keys[i - 1], Keys[i], s);
            }

            /// <summary>When it drives on from a place along its way (after its wait there, if it waits there).</summary>
            public double LeavesAt(float s)
            {
                int i = Keys.Count - 1;
                while (i > 0 && Keys[i].s > s + 1e-3f) i--;
                return i == Keys.Count - 1 ? End : i == 0 && Keys[0].s >= s ? Start : Between(Keys[i], Keys[i + 1], s);
            }

            static double Between((double t, float s) a, (double t, float s) b, float s) =>
                b.s - a.s > 1e-4f ? a.t + (b.t - a.t) * Math.Max(0, Math.Min(1, (s - a.s) / (double)(b.s - a.s))) : b.t;
        }

        /// <summary>Seconds to drive from the start of a way to a place on it, never stopping.</summary>
        double Time(Way w, float s)
        {
            s = Math.Max(0f, Math.Min(w.Length, s));
            float slow = Math.Min(s, w.SlowTo) + Math.Max(0f, s - Math.Max(w.SlowTo, w.SlowFrom));
            return slow / m_StandMs + (s - slow) / m_RoadMs;
        }

        /// <summary>A place it may wait at: when it comes there, until when the block is free, and when it left which of the holds at the place before.</summary>
        struct Hold
        {
            public double At, Until, Left;
            public int From;
        }

        /// <summary>
        /// The drive along a way that arrives first, setting off at
        /// <paramref name="depart"/> or after, through blocks nobody has taken: for each place
        /// it may wait (the end of a block its whole length fits in) and each time that
        /// block is free, the earliest it can be there. Its origin and its goal are off
        /// the road and always free, so there is one.
        /// </summary>
        Drive Plan(Way w, float front, float rear, double depart)
        {
            List<Entry> es = w.Entries;
            int n = es.Count;
            var enter = new double[n];
            var clear = new double[n];
            var stops = new List<int>();
            for (int i = 0; i < n; i++)
            {
                enter[i] = Time(w, es[i].Start - front);
                clear[i] = Time(w, es[i].End + rear);
                if (MayWait(es, i, front + rear)) stops.Add(i);
            }

            double total = Time(w, w.Length);
            var holds = new List<List<Hold>> { new List<Hold> { new Hold { At = depart, Until = double.PositiveInfinity, From = -1 } } };
            int prev = -1;
            double prevAt = 0;
            for (int j = 0; j <= stops.Count; j++)
            {
                bool goal = j == stops.Count;
                int next = goal ? n : stops[j], last = goal ? n - 1 : next;
                double nextAt = goal ? total : Time(w, es[next].End - front);
                double out_ = prev >= 0 ? Math.Max(0, clear[prev] - prevAt) : 0;
                var there = new List<Hold>();
                List<Hold> here = holds[j];
                for (int h = 0; h < here.Count; h++)
                {
                    double t = here[h].At;
                    while (t + out_ <= here[h].Until + Eps)
                    {
                        bool busy = false;
                        for (int i = prev + 1; i <= last && !busy; i++)
                        {
                            double from = t + enter[i] - prevAt, to = Math.Max(from + 1e-3, t + (i == next ? nextAt : clear[i]) - prevAt);
                            (double takenFrom, double takenTo) = Next(es[i].Key, from);
                            if (takenFrom >= to - Eps) continue;
                            busy = true;
                            t += Math.Max(1e-3, takenTo - from);
                        }

                        if (busy) continue;
                        if (goal)
                        {
                            Keep(there, new Hold { At = t + total - prevAt, Until = double.PositiveInfinity, Left = t, From = h });
                            break;
                        }

                        (double taken, double free) = Next(es[next].Key, t + enter[next] - prevAt);
                        Keep(there, new Hold { At = t + nextAt - prevAt, Until = taken, Left = t, From = h });
                        if (double.IsInfinity(taken)) break;
                        t = Math.Max(t + 1e-3, free - (enter[next] - prevAt));
                    }
                }

                holds.Add(there);
                prev = next;
                prevAt = nextAt;
            }

            // Back from the goal: when it leaves each place it may wait at.
            var left = new double[stops.Count + 1];
            int hold = 0;
            for (int j = stops.Count; j >= 0; j--)
            {
                Hold h = holds[j + 1][hold];
                left[j] = h.Left;
                hold = h.From;
            }

            var d = new Drive { Way = w };
            float s0 = 0f;
            d.Keys.Add((left[0], 0f));
            for (int j = 0; j <= stops.Count; j++)
            {
                if (left[j] > d.End + 1e-3)
                {
                    d.WaitedS += left[j] - d.End;
                    d.Keys.Add((left[j], s0));
                }

                float s1 = j == stops.Count ? w.Length : es[stops[j]].End - front;
                double base_ = left[j] - Time(w, s0);
                if (w.SlowTo > s0 + 1e-3f && w.SlowTo < s1 - 1e-3f) d.Keys.Add((base_ + Time(w, w.SlowTo), w.SlowTo));
                if (w.SlowFrom > w.SlowTo && w.SlowFrom > s0 + 1e-3f && w.SlowFrom < s1 - 1e-3f) d.Keys.Add((base_ + Time(w, w.SlowFrom), w.SlowFrom));
                d.Keys.Add((base_ + Time(w, s1), s1));
                s0 = s1;
            }

            return d;
        }

        /// <summary>Whether a vehicle so long may wait at a block's end: it fits in the block with a gap, and is through with every other block it has come into.</summary>
        static bool MayWait(List<Entry> es, int at, float length)
        {
            if (!es[at].Waits || es[at].End - es[at].Start < length + 1f) return false;
            float end = es[at].End;
            for (int i = 0; i < es.Count; i++)
            {
                if (i != at && es[i].Start < end - 0.01f && es[i].End + length > end + 0.01f) return false;
            }

            return true;
        }

        /// <summary>Keeps the earliest arrival for each time a place is free.</summary>
        static void Keep(List<Hold> list, in Hold h)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Until != h.Until) continue;
                if (h.At < list[i].At - Eps) list[i] = h;
                return;
            }

            list.Add(h);
        }
    }
}
