using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Rendering
{
    /// <summary>
    /// What <c>-osticklog</c> writes (issues #1031, #1013, #816): the real time each simulation tick and
    /// each frame took, collected while the switch is on and summed up as one log line per stretch, so a
    /// release player on the minimum machine gives figures for docs/PERFORMANCE.md. It only measures.
    /// Unity-free.
    /// </summary>
    public sealed class TickLog
    {
        /// <summary>The launch switch.</summary>
        public const string Flag = "-osticklog";

        /// <summary>The start of every line the log writes, for a script to find them.</summary>
        public const string Prefix = "OpenSquare tick log: ";

        /// <summary>Whether the arguments of a launch ask for the log.</summary>
        public static bool Asked(string[] args) => args != null && Array.IndexOf(args, Flag) >= 0;

        /// <summary>Ticks over this many milliseconds are counted as slow: past it a frame at 1x cannot keep 30 a second.</summary>
        public const double SlowTickMs = 33.0;

        readonly List<double> m_Ticks = new List<double>();
        readonly List<double> m_Frames = new List<double>();

        public int Ticks => m_Ticks.Count;

        public int Frames => m_Frames.Count;

        /// <summary>One tick's real time, seconds.</summary>
        public void RecordTick(double seconds)
        {
            if (seconds >= 0 && !double.IsNaN(seconds) && !double.IsInfinity(seconds)) m_Ticks.Add(seconds);
        }

        /// <summary>One frame's real time, seconds.</summary>
        public void RecordFrame(double seconds)
        {
            if (seconds > 0 && !double.IsNaN(seconds) && !double.IsInfinity(seconds)) m_Frames.Add(seconds);
        }

        /// <summary>
        /// The stretch as one line: the speed asked for and reached (0 or null: none), the ticks and the
        /// frames with their figures, how many ticks were slow. Empties the log.
        /// </summary>
        public string TakeLine(int speedAsked, double? speedReached)
        {
            int slow = 0;
            foreach (double t in m_Ticks)
            {
                if (t * 1000.0 > SlowTickMs) slow++;
            }

            FrameStats ticks = FrameStats.Of(m_Ticks);
            FrameStats frames = FrameStats.Of(m_Frames);
            string line = string.Format(CultureInfo.InvariantCulture,
                "{0}speed {1}x asked, {2} reached; ticks {3}: median {4:0.00} ms, 95th {5:0.00} ms, worst {6:0.00} ms, {7} over {8:0} ms; frames {9}: median {10:0.0} ms, 95th {11:0.0} ms, worst {12:0.0} ms, mean {13:0.0} fps",
                Prefix, speedAsked, speedReached.HasValue ? speedReached.Value.ToString("0.00", CultureInfo.InvariantCulture) + "x" : "unknown",
                ticks.Frames, ticks.MedianMs, ticks.P95Ms, ticks.WorstMs, slow, SlowTickMs,
                frames.Frames, frames.MedianMs, frames.P95Ms, frames.WorstMs, frames.MeanMs > 0 ? 1000.0 / frames.MeanMs : 0.0);
            m_Ticks.Clear();
            m_Frames.Clear();
            return line;
        }
    }
}
