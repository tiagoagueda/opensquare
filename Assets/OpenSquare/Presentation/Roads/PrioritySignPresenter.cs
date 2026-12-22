using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The give-way and stop signs (#1133): one at each approach the junction's rules tell to give way or stop
    /// (<see cref="JunctionMarkingRules.SignFor"/>), on the side the traffic keeps to, a little back from the
    /// junction, facing the drivers who come up to it. Read from the lane network, so a sign stands wherever the
    /// paint of the same rules is. Models from core.europe-signs; nothing is drawn without them. Placed again
    /// when the lane network, the models or the ground change. Reads the simulation only.
    /// </summary>
    public sealed class PrioritySignPresenter : MonoBehaviour
    {
        public const string GiveWayModel = "core.europe-signs/give-way", StopModel = "core.europe-signs/stop";

        /// <summary>How far back from the junction's mouth a sign stands, and how far outside the outermost approach lane's edge, metres.</summary>
        const float SignBack = 3f, SignAside = 0.8f;

        readonly ModelSet m_Models = new();
        LaneNetwork m_BuiltFor;
        Entity[] m_Segments;
        int m_BuiltRibbons;
        int m_BuiltCatalog = -1;
        readonly GroundWatch m_Ground = new();
        World m_World;

        /// <summary>Signs placed, for the debug overlay and tests.</summary>
        public int SignCount { get; private set; }

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.Furniture);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            if (world != m_World)
            {
                m_World = world;
                m_BuiltFor = null;
            }

            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            LaneNetwork net = lanes?.Network;
            TerrainMap map = MapSession.Current;
            // The ground, only where the signs read it (issue #1028).
            if (net != m_BuiltFor || MotorwayRibbonDrawing.Version != m_BuiltRibbons || AssetCatalog.Generation != m_BuiltCatalog || m_Ground.Moved(map))
            {
                m_BuiltFor = net;
                m_Segments = lanes?.Segments;
                m_BuiltRibbons = MotorwayRibbonDrawing.Version;
                m_BuiltCatalog = AssetCatalog.Generation;
                using (m_Ground.Watching(map)) Build(net);
            }

            m_Models.Draw();
        }

        static uint Key(string fullId) => AssetCatalog.Current?.Find(fullId)?.Key ?? 0;

        void Build(LaneNetwork net)
        {
            m_Models.Clear();
            SignCount = 0;
            if (net?.Junctions == null || net.Arms == null || net.SegmentLaneStart == null) return;
            // The region kit's signs where it names them (#962, [models] give_way, stop).
            uint giveWay = Key(Core.Regions.RegionKitCatalog.Model("give_way", GiveWayModel)), stop = Key(Core.Regions.RegionKitCatalog.Model("stop", StopModel));
            if (giveWay == 0 && stop == 0) return;
            bool leftHand = Core.Setup.GameSetup.Current?.TrafficSides.Road == Core.Setup.TrafficSide.Left;
            for (int j = 0; j < net.Junctions.Length; j++)
            {
                NetJunction junction = net.Junctions[j];
                MarkingControl control = junction.Control switch
                {
                    IntersectionControl.Priority => MarkingControl.Priority,
                    IntersectionControl.AllWayStop => MarkingControl.AllWayStop,
                    IntersectionControl.Roundabout => MarkingControl.Roundabout,
                    _ => MarkingControl.None,
                };
                if (control == MarkingControl.None) continue;
                for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount && a < net.Arms.Length; a++)
                {
                    NetArm arm = net.Arms[a];
                    if (arm.Class == RoadClass.Footway || arm.Segment < 0 || arm.Segment + 1 >= net.SegmentLaneStart.Length) continue;
                    MarkingApproach rule = arm.Rule == ApproachRule.Stop ? MarkingApproach.Stop
                        : arm.Rule == ApproachRule.Yield ? MarkingApproach.Yield : MarkingApproach.Major;
                    ApproachSign sign = JunctionMarkingRules.SignFor(control, rule);
                    uint key = sign == ApproachSign.Stop ? stop : sign == ApproachSign.GiveWay ? giveWay : 0;
                    if (key != 0) Place(net, j, arm, key, leftHand);
                }
            }
        }

        /// <summary>Stands one sign beside the outermost approach lane on the traffic's side, facing the drivers.</summary>
        void Place(LaneNetwork net, int junctionIndex, in NetArm arm, uint key, bool leftHand)
        {
            int outer = -1;
            float best = 0f;
            float3 origin = default, side = default;
            for (int i = net.SegmentLaneStart[arm.Segment]; i < net.SegmentLaneStart[arm.Segment + 1] && i < net.Lanes.Length; i++)
            {
                NetLane lane = net.Lanes[i];
                if (lane.ToJunction != junctionIndex || lane.FromJunction == junctionIndex || lane.Pocket || lane.Tunnel) continue;
                if (!JunctionMarkingRules.IsPaintedLane(lane.Type, lane.Surface)) continue;
                float3 end = lane.Curve.Position(1f);
                if (outer < 0)
                {
                    origin = end;
                    side = lane.Curve.Right(1f);
                }

                // How far right of the first approach lane this one ends; the outermost is the largest (smallest, keeping left).
                float across = math.dot(end - origin, side);
                if (outer < 0 || (leftHand ? across < best : across > best))
                {
                    outer = i;
                    best = across;
                }
            }

            if (outer < 0) return;
            NetLane edge = net.Lanes[outer];
            float length = edge.Length > 0f ? edge.Length : edge.Curve.Length();
            if (length < SignBack + 2f) return;
            float t = 1f - SignBack / length;
            float3 p = edge.Curve.Position(t);
            float3 along = edge.Curve.Direction(t);
            float3 right = edge.Curve.Right(t);
            p += right * ((leftHand ? -1f : 1f) * (edge.Width * 0.5f + SignAside));
            // Beside the road as it is drawn (#1250).
            if (m_Segments != null && arm.Segment < m_Segments.Length) p = MotorwayRibbonDrawing.Drawn(m_Segments[arm.Segment], p);
            float ground = MapSession.GroundHeight(p.x, p.z);
            float lift = p.y - ground;
            // Under the ground (a tunnel's mouth) nothing stands; on a viaduct the sign stands on the deck.
            if (lift < -0.5f) return;
            p.y = ground + (lift >= 1.5f ? lift : 0f);
            // A sign's face is its +Z: turned back at the drivers who come up to it.
            m_Models.Add(key, (Vector3)p, AssetModels.YawOf(math.normalizesafe(-along.xz, new float2(0f, 1f))));
            SignCount++;
        }
    }
}
