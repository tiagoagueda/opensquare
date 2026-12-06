using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// How long road users waited at the end of each lane before a junction let them through
    /// (#411): the junction card adds up the lanes of each road coming in, so it shows the wait
    /// and the vehicles through on each approach. Counted beside <see cref="JunctionDelays"/>;
    /// statistics only: the traffic never reads them, and they start again with the traffic (a
    /// road edit, a load).
    /// </summary>
    public sealed class ApproachWaits
    {
        readonly long[] m_Ticks;
        readonly int[] m_Count;

        public ApproachWaits(int lanes)
        {
            m_Ticks = new long[Math.Max(0, lanes)];
            m_Count = new int[m_Ticks.Length];
        }

        /// <summary>Lanes counted.</summary>
        public int Lanes => m_Ticks.Length;

        /// <summary>Notes one road user let through from the end of <paramref name="lane"/> after waiting <paramref name="ticks"/>.</summary>
        public void Record(int lane, long ticks)
        {
            if ((uint)lane >= (uint)m_Ticks.Length) return;
            m_Ticks[lane] += Math.Max(0, ticks);
            m_Count[lane]++;
        }

        /// <summary>How many were let through from the end of a lane, and their mean wait in seconds (0 when none).</summary>
        public (int count, float meanSeconds) At(int lane)
        {
            if ((uint)lane >= (uint)m_Ticks.Length) return (0, 0f);
            return (m_Count[lane], m_Count[lane] == 0 ? 0f : m_Ticks[lane] / (float)m_Count[lane] / SimConstants.TicksPerSecond);
        }

        /// <summary>The same over several lanes (an approach's), each counted once.</summary>
        public (int count, float meanSeconds) Sum(IEnumerable<int> lanes)
        {
            long ticks = 0;
            int count = 0;
            var seen = new HashSet<int>();
            foreach (int lane in lanes)
            {
                if ((uint)lane >= (uint)m_Ticks.Length || !seen.Add(lane)) continue;
                ticks += m_Ticks[lane];
                count += m_Count[lane];
            }

            return (count, count == 0 ? 0f : ticks / (float)count / SimConstants.TicksPerSecond);
        }
    }

    /// <summary>The incidents remembered near a place (#411): how many, and how bad.</summary>
    public struct AccidentsNear
    {
        public int Count, Crashes, WithInjuries, Fatal;

        /// <summary>
        /// The incidents of <paramref name="records"/> within <paramref name="radius"/> metres of any
        /// of <paramref name="points"/> (world X/Z): a junction's centre, or points along a road.
        /// </summary>
        public static AccidentsNear Of(IEnumerable<AccidentRecord> records, IReadOnlyList<(float x, float z)> points, float radius)
        {
            var near = new AccidentsNear();
            if (records == null || points == null || points.Count == 0) return near;
            float r2 = radius * radius;
            foreach (AccidentRecord r in records)
            {
                bool close = false;
                for (int i = 0; i < points.Count && !close; i++)
                {
                    float dx = points[i].x - r.X, dz = points[i].z - r.Z;
                    close = dx * dx + dz * dz <= r2;
                }

                if (!close) continue;
                near.Count++;
                if (r.Kind != RoadIncidentKind.Crash) continue;
                near.Crashes++;
                if (r.Severity >= RoadIncidentSeverity.Injury) near.WithInjuries++;
                if (r.Severity == RoadIncidentSeverity.Fatal) near.Fatal++;
            }

            return near;
        }
    }
}
