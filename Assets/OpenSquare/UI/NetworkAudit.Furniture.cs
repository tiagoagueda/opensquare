using System.Collections.Generic;
using System.Diagnostics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>The audit's check of street furniture (issues #1132, #1152): no pole stands in a lane.</summary>
    public sealed partial class NetworkAudit
    {
        readonly List<SitingStrip> m_FurnitureStrips = new List<SitingStrip>();

        /// <summary>
        /// For every road that has street lamps, where its poles stand across it (the rule the lamps are placed by,
        /// <see cref="FurnitureSiting"/>): a pole in a strip vehicles, bicycles or parked cars use is
        /// <c>furniture-in-lane</c>, an error. Reads the cross-sections, not the drawn lamps.
        /// </summary>
        void CheckFurniture()
        {
            var watch = Stopwatch.StartNew();
            int roads = 0, bad = 0;
            for (int s = 0; s < m_SegmentCount; s++)
            {
                CrossSection section = SegmentCrossSection.Read(m_Em, m_SegEntity[s]);
                if (section == null || !section.Lit) continue;
                roads++;
                m_FurnitureStrips.Clear();
                foreach (LaneSpec lane in section.Lanes) m_FurnitureStrips.Add(new SitingStrip(lane.Type, lane.Width));
                bool single = FurnitureSiting.SingleRow(m_FurnitureStrips);
                for (int side = 0; side < (single ? 1 : 2); side++)
                {
                    bool right = single ? FurnitureSiting.RowOnRight(m_FurnitureStrips) : side == 0;
                    float offset = FurnitureSiting.PoleOffset(m_FurnitureStrips, right);
                    float signed = right ? offset : -offset;
                    if (!FurnitureSiting.InTrafficStrip(m_FurnitureStrips, signed)) continue;
                    bad++;
                    float3 mid = m_Seg[s].Curve.Position(0.5f);
                    Report("furniture-in-lane", AuditSeverity.Error, m_SegEntity[s].Index, mid.x, mid.y, mid.z,
                        Describe(s) + ": street lamp poles on its " + (right ? "right" : "left") + " stand " + F(offset) + " m from the centre line, in a lane");
                }
            }

            Line("Street furniture: {0} lit roads checked, {1} with poles in a lane", roads, bad);
            Timed("street furniture", watch);
        }
    }
}
