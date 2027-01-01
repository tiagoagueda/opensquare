using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// An airport's grounds (issue #1728): its outline (<see cref="AirportLayout.Area"/>) and the footprints of what stands
    /// outside it, by the city's roads (car parks, hotels, truck docks) or far out (radars). Nothing new grows on zoned
    /// land there, from the day the airport is ordered.
    /// </summary>
    public sealed partial class Airport
    {
        AirportLayout m_GroundsOf;
        readonly List<AirportArea> m_Outlying = new List<AirportArea>();
        float m_GroundsMinX, m_GroundsMinZ, m_GroundsMaxX, m_GroundsMaxZ;

        /// <summary>Whether its grounds hold any of <paramref name="area"/>, by more than a hand's breadth: what lies along them is beside them.</summary>
        public bool GroundsMeet(in AirportArea area)
        {
            AirportLayout whole = WholeLayout;
            if (whole == null) return false;
            if (m_GroundsOf != whole) FindGrounds(whole);
            float x = Math.Abs(area.RightX) * area.HalfWidth + Math.Abs(area.ForwardX) * area.HalfLength;
            float z = Math.Abs(area.RightZ) * area.HalfWidth + Math.Abs(area.ForwardZ) * area.HalfLength;
            if (area.CentreX + x < m_GroundsMinX || area.CentreX - x > m_GroundsMaxX || area.CentreZ + z < m_GroundsMinZ || area.CentreZ - z > m_GroundsMaxZ) return false;
            const float beside = 0.1f;
            var inner = new AirportArea(area.CentreX, area.CentreZ, area.ForwardX, area.ForwardZ, area.HalfWidth - beside, area.HalfLength - beside);
            if (whole.Area.Overlaps(inner)) return true;
            foreach (AirportArea o in m_Outlying)
            {
                if (o.Overlaps(inner)) return true;
            }

            return false;
        }

        void FindGrounds(AirportLayout whole)
        {
            m_Outlying.Clear();
            m_GroundsMinX = m_GroundsMinZ = float.MaxValue;
            m_GroundsMaxX = m_GroundsMaxZ = float.MinValue;
            Bound(whole.Area.Corners());
            foreach (TakenGround g in Taken)
            {
                if (g.Use != GroundUse.Building || g.Points.Count != 4) continue;
                bool inside = true;
                foreach ((float x, float z) in g.Points) inside &= whole.Area.Contains(x, z);
                if (inside) continue;
                // Its corners go back left, back right, front right, front left.
                (float x, float z) a = g.Points[0], b = g.Points[1], c = g.Points[2];
                float wide = (float)Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));
                float deep = (float)Math.Sqrt((c.x - b.x) * (c.x - b.x) + (c.z - b.z) * (c.z - b.z));
                m_Outlying.Add(new AirportArea((a.x + c.x) * 0.5f, (a.z + c.z) * 0.5f, c.x - b.x, c.z - b.z, wide * 0.5f, deep * 0.5f));
                Bound(g.Points);
            }

            m_GroundsOf = whole;
        }

        void Bound(IReadOnlyList<(float x, float z)> points)
        {
            foreach ((float x, float z) in points)
            {
                m_GroundsMinX = Math.Min(m_GroundsMinX, x);
                m_GroundsMinZ = Math.Min(m_GroundsMinZ, z);
                m_GroundsMaxX = Math.Max(m_GroundsMaxX, x);
                m_GroundsMaxZ = Math.Max(m_GroundsMaxZ, z);
            }
        }
    }
}
