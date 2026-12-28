using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>New roads and their bridges against monorails, funiculars and cable cars (<see cref="OtherLines"/>, #1765). A city import is built as mapped.</summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>The road segments near a box on the map, <paramref name="pad"/> metres round it and as wide as roads come, in the city's order.</summary>
        internal static List<(Entity entity, RoadSegment data)> RoadsNear(EntityManager em, float4 box, float pad) => SegmentsNear(em, Padded(box, pad + WidestHalf));

        /// <summary>The lines a deck passes over: it keeps clear of what runs on them, and no pier stands in them.</summary>
        static void AddOtherLines(EntityManager em, BridgePath path, bool[] inTunnel, float4 bounds, float reach, List<BridgeObstacle> obstacles)
        {
            if (ImportsAsMapped) return;
            foreach (OtherLinePart part in OtherLines.Near(em, Padded(bounds, reach)))
            {
                float length = math.distance(part.A.xz, part.B.xz);
                var strip = new Rect2((part.A.xz + part.B.xz) * 0.5f, math.normalizesafe(part.B.xz - part.A.xz, new float2(0f, 1f)), new float2(part.Half, length * 0.5f));
                float level = math.max(part.A.y, part.B.y) + (part.Kind == OtherLineKind.Funicular ? RoadEngineering.JoinTolerance : 0f);
                if (Above(path, strip, reach, level)) AddUnder(path, inTunnel, bounds, reach, strip, part.Top, obstacles, ObstacleKind.Line);
            }

            // Their stations, depots and towers, as buildings; it may pass under a station raised off the ground.
            foreach (OtherLineSolid solid in OtherLines.SolidsNear(em, Padded(bounds, reach + BridgeRules.Current.PortalClear)))
            {
                if (Above(path, solid.Foot, reach, solid.Bottom)) AddUnder(path, inTunnel, bounds, reach, solid.Foot, solid.Top, obstacles, ObstacleKind.Line);
                else s_Footprints?.Add(solid.Foot);
            }
        }

        /// <summary>A new road against the lines it passes under, or on the ground meets.</summary>
        static void CheckOtherLines(EntityManager em, RoadPlan plan, CrossSection section, RoadVerticalMode mode)
        {
            if (ImportsAsMapped || plan.Profile.Count < 2) return;
            float4 box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (float3 p in plan.Profile) box = new float4(math.min(box.x, p.x), math.min(box.y, p.z), math.max(box.z, p.x), math.max(box.w, p.z));
            float half = section.HalfWidth, needs = SectionClearance.Over(section);
            List<OtherLinePart> parts = OtherLines.Near(em, Padded(box, half));
            List<OtherLineSolid> solids = OtherLines.SolidsNear(em, Padded(box, half));
            if (parts.Count == 0 && solids.Count == 0) return;
            foreach ((float3 p, float3 _) in PlanPoints(plan))
            {
                if (p.y == float.MinValue) continue;
                string reason = OtherLines.RoadMeets(solids, p, half, needs, Bridged(mode)) is OtherLineKind solid ? OtherLines.RoadMeetsSolid(solid)
                    : OtherLines.RoadMeets(parts, p, half, needs, Bridged(mode)) is OtherLineKind kind ? OtherLines.RoadMeets(kind) : null;
                if (reason == null) continue;
                plan.Issue = RoadPlan.Problem.Platform; // the refusal that brings its own sentence
                plan.PlatformReason = reason;
                return;
            }
        }
    }
}
