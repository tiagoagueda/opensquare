using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    // Canal bridges (#1765) among the lines that are no road: a road or railway meets one as it meets a monorail, and the
    // monorails, funiculars and cable cars are held against them here, whichever of the two is new.
    public static partial class OtherLines
    {
        // TRANSLATORS: why a road or railway cannot be built; shown by the cursor in the road tool. A canal bridge carries a canal and its boats
        public static readonly string RoadMeetsCanalBridge = Translations.Mark("Runs into a canal bridge: pass under its trough, or over its boats.");

        // TRANSLATORS: why a road or railway cannot be built; shown by the cursor in the road tool
        public static readonly string RoadMeetsCanalBridgePier = Translations.Mark("A canal bridge's pier is in the way.");

        // TRANSLATORS: why a monorail, funicular or cable car cannot be built
        public static readonly string LineMeetsCanalBridge = Translations.Mark("A canal bridge is in the way: pass clear under its trough, or over its boats.");

        // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built.
        public static readonly string CanalBridgeMeetsLine = Translations.Mark("A monorail, a funicular, a cable car or another canal bridge is in the way.");

        static void AddCanalBridges(EntityManager em, float4 box, List<OtherLinePart> parts)
        {
            foreach (CanalBridgeShape s in CanalBridgeLines.Near(em, box)) parts.AddRange(s.Parts());
        }

        static void AddCanalBridgePiers(EntityManager em, float4 box, List<OtherLineSolid> solids)
        {
            foreach (CanalBridgeShape s in CanalBridgeLines.Near(em, box))
            {
                foreach (OtherLineSolid solid in s.Solids()) Add(solid, box, solids);
            }
        }

        /// <summary>Why a new line, or its stations, cannot go where a canal bridge is, or null. A new canal bridge asks <see cref="LineRefusal"/> instead.</summary>
        static string CanalBridgeRefusal(EntityManager em, List<OtherLinePart> parts, List<OtherLineSolid> solids)
        {
            if ((parts?.Count > 0 && parts[0].Kind == OtherLineKind.CanalBridge) || (solids?.Count > 0 && solids[0].Kind == OtherLineKind.CanalBridge)) return null;
            foreach (CanalBridgeShape s in CanalBridgeLines.Shapes(em))
            {
                if (InTheWay(parts, solids, s.Parts(), s.Solids())) return LineMeetsCanalBridge;
            }

            return null;
        }

        /// <summary>Why a new canal bridge cannot go where the monorails, funiculars, cable cars and other canal bridges are, or null.</summary>
        public static string LineRefusal(EntityManager em, CanalBridgeShape shape)
        {
            float3 a = shape.Path.PositionAt(shape.From), b = shape.Path.PositionAt(shape.To);
            float reach = shape.HalfWidth + Longest;
            var box = new float4(math.min(a.xz, b.xz) - reach, math.max(a.xz, b.xz) + reach);
            return InTheWay(shape.Parts(), shape.Solids(), Near(em, box), SolidsNear(em, box)) ? CanalBridgeMeetsLine : null;
        }

        /// <summary>Whether two lines, each with its parts, piers and stations, are in one place at one height.</summary>
        static bool InTheWay(List<OtherLinePart> parts, List<OtherLineSolid> solids, List<OtherLinePart> others, List<OtherLineSolid> otherSolids)
        {
            List<OtherLineSolid> one = WithPiers(parts, solids), two = WithPiers(others, otherSolids);
            if (parts != null)
            {
                foreach (OtherLinePart p in parts)
                {
                    foreach (OtherLinePart o in others)
                    {
                        if (p.Low < o.Top - OverheadClearance.Tolerance && o.Low < p.Top - OverheadClearance.Tolerance &&
                            MonorailEditor.SegmentsMeet(p.A.xz, p.B.xz, o.A.xz, o.B.xz, p.Half + o.Half)) return true;
                    }

                    if (Meets(p, two)) return true;
                }
            }

            foreach (OtherLinePart o in others)
            {
                if (Meets(o, one)) return true;
            }

            foreach (OtherLineSolid s in one)
            {
                foreach (OtherLineSolid o in two)
                {
                    if (s.Bottom < o.Top && o.Bottom < s.Top && PlanBox.Overlap(OverheadStructures.Box(s.Foot), OverheadStructures.Box(o.Foot))) return true;
                }
            }

            return false;
        }

        static bool Meets(in OtherLinePart part, List<OtherLineSolid> solids)
        {
            foreach (OtherLineSolid s in solids)
            {
                if (part.Low < s.Top - OverheadClearance.Tolerance && s.Bottom < part.Top - OverheadClearance.Tolerance && Meets(part, OverheadStructures.Box(s.Foot))) return true;
            }

            return false;
        }

        /// <summary>The solids, and the piers the parts stand on, from the ground up.</summary>
        static List<OtherLineSolid> WithPiers(List<OtherLinePart> parts, List<OtherLineSolid> solids)
        {
            var all = solids != null ? new List<OtherLineSolid>(solids) : new List<OtherLineSolid>();
            if (parts == null) return all;
            foreach (OtherLinePart p in parts)
            {
                if (!p.PierAtA) continue;
                all.Add(new OtherLineSolid { Kind = p.Kind, Bottom = float.MinValue, Top = p.A.y, Foot = new Rect2(p.A.xz, new float2(0f, 1f), new float2(MonorailEditor.PierFootprint * 0.5f)) });
            }

            return all;
        }
    }
}
