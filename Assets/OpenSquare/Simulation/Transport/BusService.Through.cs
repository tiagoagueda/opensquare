using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    public sealed partial class BusService
    {
        /// <summary>Each line's lanes and turns, as <see cref="WayOf"/> last found them, and what they were found for.</summary>
        readonly Dictionary<Line, (TrafficNetwork network, long stamp, HashSet<int> way)> m_Ways = new Dictionary<Line, (TrafficNetwork, long, HashSet<int>)>();

        /// <summary>
        /// The lanes and turns (traversables of the traffic network) a line's vehicles take round
        /// it, stop to stop, as <see cref="RoutePath"/> plans them (#411: the lines using a road or a
        /// junction). Kept until the roads or the line's stops change; empty before traffic exists.
        /// Not for the simulation.
        /// </summary>
        public IReadOnlyCollection<int> WayOf(Line line)
        {
            if (line == null || m_Sim == null) return System.Array.Empty<int>();
            TrafficNetwork network = m_Sim.Network;
            long stamp = StampOf(line);
            if (m_Ways.TryGetValue(line, out (TrafficNetwork network, long stamp, HashSet<int> way) kept) && kept.network == network && kept.stamp == stamp)
            {
                return kept.way;
            }

            var way = new HashSet<int>();
            int n = line.Round.Count;
            for (int i = 0; n > 1 && i < n; i++)
            {
                Route route = LegRoute(line, line.Round[i], line.Round[(i + 1) % n]);
                if (route == null) continue;
                foreach (RouteStep step in route.Steps) way.Add(step.Traversable);
            }

            // Lines gone since are forgotten.
            if (m_Ways.Count > m_Lines.Count)
            {
                var gone = new List<Line>();
                foreach (Line old in m_Ways.Keys)
                {
                    if (!m_Lines.Contains(old)) gone.Add(old);
                }

                foreach (Line l in gone) m_Ways.Remove(l);
            }

            m_Ways[line] = (network, stamp, way);
            return way;
        }

        /// <summary>
        /// The numbers of the lines that take any of <paramref name="traversables"/> (a road's lanes,
        /// a junction's turns), in number order.
        /// </summary>
        public List<int> LinesThrough(ICollection<int> traversables)
        {
            var numbers = new List<int>();
            if (traversables == null || traversables.Count == 0) return numbers;
            foreach (Line line in m_Lines)
            {
                foreach (int t in WayOf(line))
                {
                    if (!traversables.Contains(t)) continue;
                    numbers.Add(line.Number);
                    break;
                }
            }

            numbers.Sort();
            return numbers;
        }

        /// <summary>What a line's way depends on besides the roads: its stops, in order, and the lanes they are by.</summary>
        static long StampOf(Line line)
        {
            unchecked
            {
                long stamp = 17;
                foreach (Point p in line.Round)
                {
                    stamp = stamp * 31 + p.Key;
                    stamp = stamp * 31 + p.Lane;
                    stamp = stamp * 31 + (p.Candidates?.Count ?? 0);
                }

                return stamp;
            }
        }
    }
}
