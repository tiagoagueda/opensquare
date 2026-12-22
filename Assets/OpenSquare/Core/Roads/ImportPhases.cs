using System.Collections.Generic;
using System.Diagnostics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Where a city import's time goes (issue #1100): the road editor, the grading and the import itself add up the
    /// time of their steps here while <see cref="On"/> (the import benchmark turns it on), so the benchmark can say how
    /// much of each street is planning, grading, junctions and so on. Off, each step costs one test of a flag. It only
    /// measures; nothing it holds decides anything.
    /// </summary>
    public static class ImportPhases
    {
        /// <summary>Whether steps are timed.</summary>
        public static bool On;

        /// <summary>
        /// The kind of piece being built, or null: while set (to "rail" for a railway or tram piece), each
        /// step is also added up under "rail: ..." apart, so the benchmark tells where a railway piece's
        /// time goes against a street's (issue #1100: railways imported about four times slower).
        /// </summary>
        public static string Kind;

        /// <summary>One step's time so far, seconds, and how many times it ran.</summary>
        public struct Total
        {
            public string Phase;
            public double Seconds;
            public long Count;
        }

        static readonly Dictionary<string, int> s_Index = new Dictionary<string, int>();
        static readonly List<Total> s_Totals = new List<Total>();

        /// <summary>The time a step starts, for <see cref="Stop"/>; 0 when not timing.</summary>
        public static long Start() => On ? Stopwatch.GetTimestamp() : 0L;

        /// <summary>Adds the time since <paramref name="started"/> (from <see cref="Start"/>) to a step.</summary>
        public static void Stop(string phase, long started)
        {
            if (!On || started == 0L) return;
            Add(phase, (Stopwatch.GetTimestamp() - started) / (double)Stopwatch.Frequency);
        }

        /// <summary>Adds a time, seconds, to a step (while <see cref="On"/>).</summary>
        public static void Add(string phase, double seconds)
        {
            if (!On) return;
            AddTo(phase, seconds);
            if (Kind != null) AddTo(Kind + ": " + phase, seconds);
        }

        static void AddTo(string phase, double seconds)
        {
            if (!s_Index.TryGetValue(phase, out int i))
            {
                i = s_Totals.Count;
                s_Index.Add(phase, i);
                s_Totals.Add(new Total { Phase = phase });
            }

            Total t = s_Totals[i];
            t.Seconds += seconds;
            t.Count++;
            s_Totals[i] = t;
        }

        /// <summary>Every step timed so far, in the order each was first seen.</summary>
        public static List<Total> Snapshot() => new List<Total>(s_Totals);

        /// <summary>What each step took since <paramref name="before"/> (an earlier <see cref="Snapshot"/>), most first.</summary>
        public static List<Total> Since(List<Total> before)
        {
            var was = new Dictionary<string, Total>();
            if (before != null) foreach (Total t in before) was[t.Phase] = t;
            var result = new List<Total>();
            foreach (Total t in s_Totals)
            {
                Total d = t;
                if (was.TryGetValue(t.Phase, out Total old))
                {
                    d.Seconds -= old.Seconds;
                    d.Count -= old.Count;
                }

                if (d.Count > 0) result.Add(d);
            }

            result.Sort((a, b) => b.Seconds.CompareTo(a.Seconds));
            return result;
        }

        /// <summary>Forgets every step's time.</summary>
        public static void Reset()
        {
            Kind = null;
            s_Index.Clear();
            s_Totals.Clear();
        }
    }
}
