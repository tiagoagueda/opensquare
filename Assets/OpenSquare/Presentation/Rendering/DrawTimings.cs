using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Unity.Profiling;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// How long each presenter takes in its frame (issue #1124), on the main thread: a
    /// profiler marker ("OpenSquare.Draw.Lamps" and so on, for the Unity profiler in a
    /// development player) and a running total read by the network audit, which works in
    /// any player. The total counts what the presenter itself does, placing and building
    /// included; the graphics card's own time is not in it.
    /// </summary>
    public static class DrawTimings
    {
        public const int Roads = 0, Lamps = 1, Wires = 2, ThirdRail = 3, Furniture = 4, LevelCrossings = 5, Tunnels = 6,
            RailSignals = 7, Terrain = 8, NoiseWalls = 9, Models = 10, Traffic = 11,
            Signals = 12, Buildings = 13, Props = 14, Utilities = 15, StreetNames = 16;

        static readonly string[] s_Names =
        {
            "Roads", "Lamps", "Wires", "ThirdRail", "Furniture", "LevelCrossings", "Tunnels",
            "RailSignals", "Terrain", "NoiseWalls", "Models", "Traffic",
            "Traffic.Signals", "Buildings", "Props", "Utilities", "StreetNames",
        };

        /// <summary>Timings taken inside another's (the traffic signals inside the traffic's): left out of <see cref="TotalMilliseconds"/>.</summary>
        static bool Within(int which) => which == Signals;

        static readonly ProfilerMarker[] s_Markers = MakeMarkers();
        static readonly long[] s_Ticks = new long[s_Names.Length];
        static readonly long[] s_Worst = new long[s_Names.Length];
        static readonly long[] s_Calls = new long[s_Names.Length];

        static ProfilerMarker[] MakeMarkers()
        {
            var markers = new ProfilerMarker[s_Names.Length];
            for (int i = 0; i < markers.Length; i++) markers[i] = new ProfilerMarker("OpenSquare.Draw." + s_Names[i]);
            return markers;
        }

        /// <summary>How many presenters are timed.</summary>
        public static int Count => s_Names.Length;

        /// <summary>A presenter's name in the timings, for logs.</summary>
        public static string Name(int which) => s_Names[which];

        /// <summary>Times the code up to the end of the <c>using</c> block for <paramref name="which"/>.</summary>
        public static Scope Measure(int which) => new Scope(which);

        /// <summary>The milliseconds <paramref name="which"/> took in all since the last <see cref="Reset"/>.</summary>
        public static double Milliseconds(int which) => s_Ticks[which] * 1000.0 / Stopwatch.Frequency;

        /// <summary>The longest single call of <paramref name="which"/> since the last <see cref="Reset"/>, milliseconds.</summary>
        public static double WorstMilliseconds(int which) => s_Worst[which] * 1000.0 / Stopwatch.Frequency;

        /// <summary>The milliseconds all timed presenters took since the last <see cref="Reset"/>, each counted once.</summary>
        public static double TotalMilliseconds()
        {
            double total = 0;
            for (int i = 0; i < s_Names.Length; i++)
            {
                if (!Within(i)) total += Milliseconds(i);
            }

            return total;
        }

        /// <summary>Starts the totals again.</summary>
        public static void Reset()
        {
            Array.Clear(s_Ticks, 0, s_Ticks.Length);
            Array.Clear(s_Worst, 0, s_Worst.Length);
            Array.Clear(s_Calls, 0, s_Calls.Length);
        }

        /// <summary>One line per timed presenter: its mean a frame over <paramref name="frames"/> frames and its worst call, the slowest first.</summary>
        public static string Report(int frames)
        {
            frames = Math.Max(1, frames);
            var order = new int[s_Names.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => s_Ticks[b] != s_Ticks[a] ? s_Ticks[b].CompareTo(s_Ticks[a]) : a.CompareTo(b));
            var text = new StringBuilder();
            foreach (int i in order)
            {
                if (s_Calls[i] == 0) continue;
                text.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,-16} {1,9:0.00} ms a frame, worst {2,9:0.0} ms",
                    s_Names[i], Milliseconds(i) / frames, WorstMilliseconds(i)));
            }

            return text.ToString();
        }

        public readonly struct Scope : IDisposable
        {
            readonly int m_Which;
            readonly long m_Start;

            public Scope(int which)
            {
                m_Which = which;
                s_Markers[which].Begin();
                m_Start = Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                long ticks = Stopwatch.GetTimestamp() - m_Start;
                s_Markers[m_Which].End();
                s_Ticks[m_Which] += ticks;
                s_Calls[m_Which]++;
                if (ticks > s_Worst[m_Which]) s_Worst[m_Which] = ticks;
            }
        }
    }
}
