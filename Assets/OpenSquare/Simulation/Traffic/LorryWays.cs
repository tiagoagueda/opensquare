using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The ways of the vans and lorries that are not drawn, for the goods lens (#2131): each is looked for once and kept, and only so
    /// long a frame is spent on it. The lens reads its lorries in passes: one whose way the frame has no time left for is passed over
    /// (<see cref="Left"/>) and has it in a later pass, so the rest of the map is never kept waiting. Views only.
    /// </summary>
    public sealed class LorryWays
    {
        readonly Func<(MapPoint from, MapPoint to, AgentProfile profile), Route> m_Find;
        readonly Func<double> m_Milliseconds;
        readonly double m_FrameMs;
        readonly int m_Kept;

        /// <summary>A way, null where no road joins its ends, and the last pass it was on.</summary>
        sealed class Way
        {
            public Route Route;
            public int Pass;
        }

        readonly Dictionary<(MapPoint from, MapPoint to, AgentProfile profile), Way> m_Ways = new Dictionary<(MapPoint, MapPoint, AgentProfile), Way>();
        readonly List<(MapPoint, MapPoint, AgentProfile)> m_Unused = new List<(MapPoint, MapPoint, AgentProfile)>();
        int m_Pass;
        double m_Until = -1;

        /// <param name="find">The path search.</param>
        /// <param name="milliseconds">A running clock.</param>
        /// <param name="frameMs">Milliseconds a frame for searches; one is always made.</param>
        /// <param name="kept">Ways kept before those the last pass did not use are dropped.</param>
        public LorryWays(Func<(MapPoint from, MapPoint to, AgentProfile profile), Route> find, Func<double> milliseconds, double frameMs, int kept)
        {
            m_Find = find;
            m_Milliseconds = milliseconds;
            m_FrameMs = frameMs;
            m_Kept = kept;
        }

        /// <summary>Whether this pass passed over a lorry whose way is still to be found: another pass is due.</summary>
        public bool Left { get; private set; }

        public int Count => m_Ways.Count;

        /// <summary>The roads changed, or the lens is down.</summary>
        public void Clear()
        {
            m_Ways.Clear();
            Left = false;
        }

        /// <summary>A pass over the lorries begins.</summary>
        public void BeginPass()
        {
            if (m_Ways.Count > m_Kept)
            {
                m_Unused.Clear();
                foreach (KeyValuePair<(MapPoint, MapPoint, AgentProfile), Way> way in m_Ways)
                {
                    if (way.Value.Pass != m_Pass) m_Unused.Add(way.Key);
                }

                foreach ((MapPoint, MapPoint, AgentProfile) key in m_Unused) m_Ways.Remove(key);
            }

            m_Pass++;
            Left = false;
        }

        /// <summary>A frame's reading begins: its time for searches runs from the first one.</summary>
        public void BeginFrame() => m_Until = -1;

        /// <summary>The way between two places, null when no road joins them. False when it is still to be found and this frame's time is up.</summary>
        public bool TryGet(MapPoint from, MapPoint to, AgentProfile profile, out Route route)
        {
            (MapPoint, MapPoint, AgentProfile) key = (from, to, profile);
            if (!m_Ways.TryGetValue(key, out Way way))
            {
                double now = m_Milliseconds();
                if (m_Until < 0)
                {
                    m_Until = now + m_FrameMs;
                }
                else if (now > m_Until)
                {
                    Left = true;
                    route = null;
                    return false;
                }

                way = new Way { Route = m_Find(key) };
                m_Ways.Add(key, way);
            }

            way.Pass = m_Pass;
            route = way.Route;
            return true;
        }
    }
}
