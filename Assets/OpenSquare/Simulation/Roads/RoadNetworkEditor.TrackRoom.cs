using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// Whether a railway drawn as <paramref name="curve"/> would join track at one of its ends in a bend
        /// or branch that has no room for its curve (#1154). The arms are those that stand at the node the
        /// end joins (or the two halves of the segment it joins in the middle), and the new one.
        /// </summary>
        static bool TrackBendHasNoRoom(EntityManager em, Entity startNode, Entity endNode, in Bezier3 curve, CrossSection section, RoadPlan plan)
        {
            float radius = TrackJunctionRoom.RadiusOf(section);
            if (radius <= 0f)
            {
                return false;
            }

            return TrackBendHasNoRoomAt(em, startNode, curve.A, curve, true, section, radius, plan)
                || TrackBendHasNoRoomAt(em, endNode, curve.D, curve, false, section, radius, plan);
        }

        static bool TrackBendHasNoRoomAt(EntityManager em, Entity node, float3 at, in Bezier3 curve, bool atStart, CrossSection section, float radius, RoadPlan plan)
        {
            var arms = new List<IntersectionGeometry.Arm>();
            if (node != Entity.Null)
            {
                if (!em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return false;
                using NativeArray<NodeSegment> at2 = em.GetBuffer<NodeSegment>(node, isReadOnly: true).ToNativeArray(Allocator.Temp);
                foreach (NodeSegment s in at2)
                {
                    RoadSegment data = em.GetComponentData<RoadSegment>(s.Segment);
                    float half = SegmentCrossSection.HalfWidth(em, s.Segment);
                    arms.Add(new IntersectionGeometry.Arm
                    {
                        Centre = IntersectionGeometry.Sample(data.Curve, fromEnd: data.Start != node),
                        LeftHalfWidth = half,
                        RightHalfWidth = half,
                        TrackRadius = TrackJunctionRoom.RadiusOf(em, s.Segment),
                    });
                }
            }
            else
            {
                Entity under = FindSegment(em, at, s_EndpointSnap, out float t);
                if (under == Entity.Null) return false;
                RoadSegment data = em.GetComponentData<RoadSegment>(under);
                float half = SegmentCrossSection.HalfWidth(em, under), trackRadius = TrackJunctionRoom.RadiusOf(em, under);
                if (trackRadius <= 0f) return false;
                foreach (var (piece, fromEnd) in new[] { (data.Curve.Sub(0f, t), true), (data.Curve.Sub(t, 1f), false) })
                {
                    arms.Add(new IntersectionGeometry.Arm
                    {
                        Centre = IntersectionGeometry.Sample(piece, fromEnd),
                        LeftHalfWidth = half,
                        RightHalfWidth = half,
                        TrackRadius = trackRadius,
                    });
                }
            }

            float drawnHalf = section.HalfWidth;
            arms.Add(new IntersectionGeometry.Arm
            {
                Centre = IntersectionGeometry.Sample(curve, fromEnd: !atStart),
                LeftHalfWidth = drawnHalf,
                RightHalfWidth = drawnHalf,
                TrackRadius = radius,
            });

            if (!TrackJunctionRoom.NoRoom(arms, arms.Count - 1, out float turn, out float need, out float have))
            {
                return false;
            }

            plan.BendTurn = turn;
            plan.BendNeed = need;
            plan.BendHave = have;
            return true;
        }
    }
}
