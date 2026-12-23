using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// Lanes that are not drawn (#1238): an imported motorway's or trunk road's piece whose surface is cut away where no other
    /// road's lies (<see cref="MotorwayRibbons.BareStretches"/>), read from the ribbons the roads are drawn with. The ground shows
    /// through the road there, which no route, lane or height check sees: at Sacavém a slip road ran over grass for 24 m.
    /// </summary>
    public sealed partial class NetworkAudit
    {
        void CheckSurfaces()
        {
            MotorwayRibbonDrawing drawing = MotorwayRibbonDrawing.Current;
            if (drawing == null || !drawing.Any) return;
            // Each segment's piece among the roads it was laid with; those laid together are looked at once.
            var laid = new List<MotorwayRibbons>();
            var segmentOf = new Dictionary<MotorwayRibbons, Dictionary<int, int>>();
            for (int s = 0; s < m_SegmentCount; s++)
            {
                if (!drawing.TryPiece(m_SegEntity[s], out MotorwayRibbons ribbons, out int piece)) continue;
                if (!segmentOf.TryGetValue(ribbons, out Dictionary<int, int> pieces))
                {
                    segmentOf[ribbons] = pieces = new Dictionary<int, int>();
                    laid.Add(ribbons);
                }

                pieces[piece] = s;
            }

            int found = 0;
            foreach (MotorwayRibbons ribbons in laid)
            {
                foreach (MotorwayRibbons.BareStretch bare in ribbons.BareStretches())
                {
                    // A piece read only for what the others near it lead to is another layout's.
                    if (!segmentOf[ribbons].TryGetValue(bare.Piece, out int s)) continue;
                    float y = m_Map != null ? m_Map.HeightAt(bare.At) : m_Seg[s].Curve.Position(0.5f).y;
                    Report("surface-cut-away", AuditSeverity.Warning, m_SegEntity[s].Index, bare.At.x, y, bare.At.y,
                        $"{F(bare.Width)} m of its lanes are not drawn for {F(bare.Length)} m: cut away with no other road's surface there; {Describe(s)}");
                    found++;
                }
            }

            Line("Road surfaces: {0} stretches of lanes cut away and not drawn (surface-cut-away), of {1} layouts of imported motorways and trunk roads", found, laid.Count);
        }
    }
}
