using OpenSquare.Core.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Why a city import's piece built nothing when its plan was valid (issue #1114): <c>BuildRoad</c>
    /// found both its ends on one junction, or every part of it on a road already built between the
    /// same junctions. The import's record said "None then None"; the network audit now says which.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// Why <c>BuildRoad</c> built nothing for <paramref name="curve"/> with no problem in its plan, read
        /// after it ran (its ends are nodes by then): <see cref="RoadPlan.Problem.TooShort"/> when both ends
        /// are one junction, else <see cref="RoadPlan.Problem.Duplicate"/>. <paramref name="detail"/> in plain
        /// developer English, for the audit.
        /// </summary>
        public static RoadPlan.Problem WhyNothingBuilt(EntityManager em, in Bezier3 curve, out string detail)
        {
            Entity start = PeekEndpoint(em, new float3(curve.A.x, 0f, curve.A.z), out _, out _, 0f, curve.A.y);
            Entity end = PeekEndpoint(em, new float3(curve.D.x, 0f, curve.D.z), out _, out _, 0f, curve.D.y);
            if (start != Entity.Null && start == end)
            {
                detail = "both ends on one junction";
                return RoadPlan.Problem.TooShort;
            }

            detail = start != Entity.Null && end != Entity.Null && JoinedDirectly(em, start, end)
                ? "a road is already built between its junctions"
                : "every part of it lies on roads already built";
            return RoadPlan.Problem.Duplicate;
        }

        static bool JoinedDirectly(EntityManager em, Entity a, Entity b)
        {
            if (!em.HasBuffer<NodeSegment>(a)) return false;
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(a, isReadOnly: true))
            {
                if (!em.Exists(s.Segment)) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(s.Segment);
                if (data.Start == b || data.End == b) return true;
            }

            return false;
        }
    }
}
