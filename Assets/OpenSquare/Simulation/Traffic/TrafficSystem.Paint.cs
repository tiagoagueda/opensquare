using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Surfaces;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Tells the traffic which junctions have a painted box and which stretches of lane are kept clear (issue #1406),
    /// whenever something was painted or the network was built again. Needs no new network.
    /// </summary>
    public sealed partial class TrafficSystem
    {
        TrafficSim m_PaintedSim;
        uint m_PaintVersion;
        int[] m_TrafficLane;

        void ApplyRoadPaint()
        {
            if (Sim == null || DemoActive) return;
            uint version = RoadPaintRules.Version(EntityManager);
            if (Sim == m_PaintedSim && version == m_PaintVersion) return;
            m_PaintedSim = Sim;
            m_PaintVersion = version;
            var boxes = new List<int>();
            var clear = new List<(int lane, float from, float to)>();
            SurfaceLayer layer = SurfaceLayerState.Find(EntityManager);
            LaneNetworkSingleton roads = LaneNetworkSystem.Get(EntityManager);
            if (layer != null && layer.Anchored > 0 && roads?.Network != null && roads.Network == m_Lanes)
            {
                Dictionary<Entity, int> nodes = null, segments = null;
                foreach (SurfaceItem item in layer.Items)
                {
                    if (item.Kind == SurfaceKind.BoxJunction && item.Anchor.Kind == SurfaceAnchorKind.Node)
                    {
                        nodes ??= IndexOf(roads.Nodes);
                        if (nodes.TryGetValue(SurfaceRoads.EntityOf(EntityManager, item.Anchor.Target), out int node)) boxes.Add(node); // an intersection is its node
                    }
                    else if (item.Kind == SurfaceKind.KeepClear && item.Anchor.Kind == SurfaceAnchorKind.Segment)
                    {
                        segments ??= IndexOf(roads.Segments);
                        if (segments.TryGetValue(SurfaceRoads.EntityOf(EntityManager, item.Anchor.Target), out int segment)) AddClear(roads, segment, item, clear);
                    }
                }
            }

            Sim.SetBoxes(boxes);
            Sim.SetClearStretches(clear);
        }

        static Dictionary<Entity, int> IndexOf(Entity[] entities)
        {
            var index = new Dictionary<Entity, int>(entities.Length);
            for (int i = 0; i < entities.Length; i++) index[entities[i]] = i;
            return index;
        }

        void AddClear(LaneNetworkSingleton roads, int segment, SurfaceItem item, List<(int lane, float from, float to)> into)
        {
            Entity entity = roads.Segments[segment];
            CrossSection section = SegmentCrossSection.Read(EntityManager, entity);
            if (section == null || !RoadPaint.Stretch(item, section, out int strip, out float from, out float to)) return;
            RoadSegment road = EntityManager.GetComponentData<RoadSegment>(entity);
            for (int l = roads.Network.SegmentLaneStart[segment]; l < roads.Network.SegmentLaneStart[segment + 1]; l++)
            {
                NetLane lane = roads.Network.Lanes[l];
                if (lane.Index != strip || lane.Pocket || m_TrafficLane == null || m_TrafficLane[l] < 0) continue;
                // A lane runs between the junctions, from where its traffic comes in.
                bool backward = lane.FromJunction == EndIndex(roads, road);
                float a = backward ? road.Length - road.EndTrim - to : from - road.StartTrim, b = backward ? road.Length - road.EndTrim - from : to - road.StartTrim;
                into.Add((m_TrafficLane[l], a, b));
            }
        }

        static int EndIndex(LaneNetworkSingleton roads, in RoadSegment road) => System.Array.IndexOf(roads.Nodes, road.End);
    }
}
