using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The arms a junction's shape is worked out from, and the room a short tram street keeps for the
    /// junction at its other end (#1290, <see cref="IntersectionGeometry.FarRoom"/>).
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>The arms at a node as its shape takes them, and their segments, in the node's order.</summary>
        static void ArmsAt(EntityManager em, Entity node, List<IntersectionGeometry.Arm> arms, List<Entity> segments)
        {
            arms.Clear();
            segments.Clear();
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node);
            bool ownSides = false; // #1729
            for (int i = 0; i < buffer.Length; i++) ownSides |= em.HasComponent<SegmentSides>(buffer[i].Segment);
            for (int i = 0; i < buffer.Length; i++)
            {
                Entity s = buffer[i].Segment;
                RoadSegment data = em.GetComponentData<RoadSegment>(s);
                float half = SegmentCrossSection.HalfWidth(em, s);
                segments.Add(s);
                CrossSection tramSection = SegmentCrossSection.Read(em, s);
                CrossSection away = data.Start == node ? tramSection : tramSection?.Reversed();
                IntersectionGeometry.Arm arm = IntersectionGeometry.WithTram(new IntersectionGeometry.Arm
                {
                    Centre = IntersectionGeometry.Sample(data.Curve, fromEnd: data.Start != node),
                    LeftHalfWidth = half,
                    RightHalfWidth = half,
                    TrackRadius = TrackJunctionRoom.RadiusOf(em, s), // room for railway curves (#1154)
                    SwitchRadius = TrackJunctionRoom.SwitchRadiusOf(em, s), // and for a branch's switch (#1147)
                    CrossoverRoom = CrossoverRoomAt(em, node, s), // and for a crossover's diagonal (#1116)
                }, away); // and for tram corners, sized by radius (#1258)
                if (ownSides)
                {
                    TrafficSides sides = SegmentSides.Of(em, s);
                    arm = IntersectionGeometry.WithRunning(arm, away, sides.Tram != sides.Road); // and for tracks that change sides (#1729)
                }

                arms.Add(arm);
            }

            AddSides(em, node, arms, segments); // and for a road that changes side (#1729)
        }

        /// <summary>Notes on the arms the sides their roads keep to (<see cref="IntersectionGeometry.WithSide"/>, #1729), when one has sides of its own.</summary>
        static void AddSides(EntityManager em, Entity node, List<IntersectionGeometry.Arm> arms, List<Entity> segments)
        {
            if (!segments.Exists(s => em.HasComponent<SegmentSides>(s))) return;
            for (int i = 0; i < arms.Count; i++)
            {
                CrossSection section = SegmentCrossSection.Read(em, segments[i]);
                bool starts = em.GetComponentData<RoadSegment>(segments[i]).Start == node;
                arms[i] = IntersectionGeometry.WithSide(arms[i], starts ? section : section?.Reversed(), SegmentSides.Of(em, segments[i]).Road);
            }
        }

        /// <summary>Whether an arm is a tram street (or light rail) short enough that a corner at each end could cut it back past the other.</summary>
        static bool IsShortTramArm(in IntersectionGeometry.Arm arm) => arm.TramRadius > 0f && arm.Length <= IntersectionGeometry.FarRoomBelow;

        /// <summary>Sets <see cref="IntersectionGeometry.Arm.FarRoom"/> of a node's short tram arms from the junctions at their other ends.</summary>
        static void KeepFarRoom(EntityManager em, Entity node, List<IntersectionGeometry.Arm> arms, List<Entity> segments)
        {
            List<IntersectionGeometry.Arm> farArms = null;
            List<Entity> farSegments = null;
            for (int i = 0; i < arms.Count; i++)
            {
                IntersectionGeometry.Arm arm = arms[i];
                if (!IsShortTramArm(arm)) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(segments[i]);
                Entity far = data.Start == node ? data.End : data.Start;
                if (far == node || !em.Exists(far) || !em.HasBuffer<NodeSegment>(far)) continue;
                farArms ??= new List<IntersectionGeometry.Arm>();
                farSegments ??= new List<Entity>();
                ArmsAt(em, far, farArms, farSegments);
                int index = farSegments.IndexOf(segments[i]);
                if (index < 0) continue;
                arm.FarRoom = IntersectionGeometry.FarRoom(farArms, index);
                arms[i] = arm;
            }
        }

        /// <summary>Adds the nodes at the other end of the touched nodes' short tram arms: what those may be cut back there depends on what meets here.</summary>
        static void AddShortTramNeighbours(EntityManager em, HashSet<Entity> touched)
        {
            var near = new List<Entity>();
            foreach (Entity node in touched)
            {
                if (!em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) continue;
                DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node);
                for (int i = 0; i < buffer.Length; i++)
                {
                    Entity s = buffer[i].Segment;
                    RoadSegment data = em.GetComponentData<RoadSegment>(s);
                    if (data.Length > IntersectionGeometry.FarRoomBelow || !HasTram(SegmentCrossSection.Read(em, s))) continue;
                    near.Add(data.Start == node ? data.End : data.Start);
                }
            }

            foreach (Entity node in near)
            {
                if (em.Exists(node) && em.HasBuffer<NodeSegment>(node)) touched.Add(node);
            }
        }

        /// <summary>Whether a section has track trams turn corners on (<see cref="IntersectionGeometry.WithTram"/>).</summary>
        static bool HasTram(CrossSection section) => IntersectionGeometry.WithTram(default, section).TramRadius > 0f;
    }
}
