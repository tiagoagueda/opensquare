using System.Collections.Generic;

namespace OpenSquare.Core.Calendar
{
    /// <summary>
    /// A figure sampled once a game day, for the status bar's trend arrows
    /// (issue #471): how it changed over the last <see cref="Window"/> days.
    /// Not saved: after a load it starts again and shows nothing until
    /// <see cref="MinDays"/> days have passed. Unity-free.
    /// </summary>
    public sealed class FigureTrend
    {
        /// <summary>Days a trend looks back.</summary>
        public const int Window = 30;

        /// <summary>Fewest days a trend needs before it is shown.</summary>
        public const int MinDays = 3;

        readonly List<KeyValuePair<long, long>> m_Samples = new List<KeyValuePair<long, long>>();

        /// <summary>Notes the figure on <paramref name="day"/>; the same day again replaces it. A day before the last (a load, the console's time) starts over.</summary>
        public void Note(long day, long value)
        {
            int n = m_Samples.Count;
            if (n > 0 && day < m_Samples[n - 1].Key) m_Samples.Clear();
            n = m_Samples.Count;
            if (n > 0 && m_Samples[n - 1].Key == day)
            {
                m_Samples[n - 1] = new KeyValuePair<long, long>(day, value);
                return;
            }

            m_Samples.Add(new KeyValuePair<long, long>(day, value));
            while (m_Samples.Count > Window + 1) m_Samples.RemoveAt(0);
        }

        /// <summary>The change from the oldest day in the window to the latest, and the days between; false while there are too few days.</summary>
        public bool TryGetChange(out long change, out int days)
        {
            change = 0;
            days = 0;
            if (m_Samples.Count < 2) return false;
            KeyValuePair<long, long> first = m_Samples[0];
            KeyValuePair<long, long> last = m_Samples[m_Samples.Count - 1];
            days = (int)(last.Key - first.Key);
            if (days < MinDays) return false;
            change = last.Value - first.Value;
            return true;
        }

        public void Clear() => m_Samples.Clear();
    }
}
