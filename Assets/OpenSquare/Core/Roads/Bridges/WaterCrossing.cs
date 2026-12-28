using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// The water a whole crossing runs over, from bank to bank, for the design of any piece of it (#1765). A river bridged
    /// in several pieces, or by one road with a crest, keeps the shipping channel and headroom of the river's whole width,
    /// in one place, whatever part of it each piece spans.
    /// </summary>
    public sealed class WaterCrossing
    {
        readonly IReadOnlyList<(float x, float z)> m_Points;
        readonly IReadOnlyList<BridgeStation> m_Stations;

        /// <summary>The water and its channels, in metres along the whole crossing.</summary>
        public readonly List<BridgeObstacle> Water = new List<BridgeObstacle>();

        /// <summary><paramref name="stations"/>[i] is the crossing's station at <paramref name="points"/>[i] on the map.</summary>
        public WaterCrossing(IReadOnlyList<(float x, float z)> points, IReadOnlyList<BridgeStation> stations, BridgeRules rules)
        {
            m_Points = points;
            m_Stations = stations;
            BridgeDesigner.AddWater(stations, rules, Water);
        }

        /// <summary>Metres along the crossing nearest to a point on the map.</summary>
        public float AlongAt(float x, float z)
        {
            float best = float.MaxValue, along = 0f;
            for (int i = 1; i < m_Points.Count; i++)
            {
                (float ax, float az) = m_Points[i - 1];
                float dx = m_Points[i].x - ax, dz = m_Points[i].z - az, square = dx * dx + dz * dz;
                float t = square > 0f ? Math.Max(0f, Math.Min(1f, ((x - ax) * dx + (z - az) * dz) / square)) : 0f;
                float ox = ax + dx * t - x, oz = az + dz * t - z, d = ox * ox + oz * oz;
                if (d >= best) continue;
                best = d;
                along = m_Stations[i - 1].Along + (m_Stations[i].Along - m_Stations[i - 1].Along) * t;
            }

            return along;
        }

        /// <summary>
        /// The water under a piece of the crossing from one point on the map to another, in metres along that piece,
        /// <paramref name="length"/> long. Water that goes on past its ends keeps its whole extent, so that a pier at the
        /// piece's end is seen to stand in the channel; what lies further off than <paramref name="margin"/> is left out.
        /// </summary>
        public List<BridgeObstacle> On(float x0, float z0, float x1, float z1, float length, float margin)
        {
            var on = new List<BridgeObstacle>();
            float a = AlongAt(x0, z0), b = AlongAt(x1, z1);
            if (Math.Abs(b - a) < 0.5f) return on;
            foreach (BridgeObstacle o in Water)
            {
                float from = (o.From - a) / (b - a) * length, to = (o.To - a) / (b - a) * length;
                if (from > to) (from, to) = (to, from);
                if (to > -margin && from < length + margin) on.Add(new BridgeObstacle(o.Kind, from, to, o.Top, o.NoPiers));
            }

            return on;
        }
    }
}
