using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// Where traffic is drawn (#1250): where it is in the simulation, but on an imported motorway or trunk road on the painted
    /// lanes, which lie a little beside the built ones (<see cref="MotorwayRibbonDrawing"/>, <see cref="PaintedLanes"/>).
    /// Everything that shows, follows or picks a vehicle asks here, so they agree. Reads the simulation only; nothing here
    /// goes back into it.
    /// </summary>
    public static class PaintedTraffic
    {
        static PaintedLanes s_Painted;
        static TrafficNetwork s_Network;
        static int s_Version;

        /// <summary>The painted lanes of a network; null where every road is drawn as it was built.</summary>
        static PaintedLanes For(TrafficNetwork network)
        {
            MotorwayRibbonDrawing roads = MotorwayRibbonDrawing.Current;
            if (roads == null || !roads.Any || network == null) return null;
            if (s_Painted != null && s_Network == network && s_Version == MotorwayRibbonDrawing.Version) return s_Painted;
            s_Network = network;
            s_Version = MotorwayRibbonDrawing.Version;
            return s_Painted = new PaintedLanes(network, (int lane, out PaintedLanes.Strip strip) => StripOf(network, lane, out strip));
        }

        /// <summary>The strip of its road a lane of the running traffic is; false for a lane of any other road.</summary>
        static bool StripOf(TrafficNetwork network, int lane, out PaintedLanes.Strip strip)
        {
            strip = default;
            World world = World.DefaultGameObjectInjectionWorld;
            TrafficSystem traffic = world != null && world.IsCreated ? world.GetExistingSystemManaged<TrafficSystem>() : null;
            if (traffic == null || traffic.Sim?.Network != network || (uint)lane >= (uint)network.Lanes.Count) return false;
            Entity segment = traffic.SegmentOfLane(lane);
            MotorwayRibbonDrawing roads = MotorwayRibbonDrawing.Current;
            if (segment == Entity.Null || roads == null || !roads.TryPiece(segment, out MotorwayRibbons ribbons, out int piece)) return false;
            EntityManager em = world.EntityManager;
            if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return false;
            CrossSection section = ribbons.Pieces[piece].Section;
            ulong key = LaneNetworkSystem.SegmentKey(em, segment), own = (ulong)network.Lanes[lane].RoadId;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (LaneNetworkBuilder.LaneKey(key, i) != own) continue;
                // As the lanes are laid between the junctions (LaneNetworkBuilder).
                RoadSegment s = em.GetComponentData<RoadSegment>(segment);
                float start = s.StartT, end = math.max(start, s.EndT);
                bool back = section.Lanes[i].Direction == LaneDirection.Backward;
                strip = new PaintedLanes.Strip { Ribbons = ribbons, Piece = piece, Index = i, From = back ? end : start, To = back ? start : end };
                return true;
            }

            return false;
        }

        /// <summary>World position and heading an agent is drawn at (<see cref="TrafficSim.GetDrawPose"/>, on the painted lanes).</summary>
        public static void Pose(TrafficSim sim, TrafficAgent agent, out float3 position, out float3 direction)
        {
            PaintedLanes painted = For(sim.Network);
            if (painted == null || !On(painted, sim, agent, sim.DrawDistance(agent), out position, out direction)) sim.GetDrawPose(agent, out position, out direction);
        }

        static bool On(PaintedLanes painted, TrafficSim sim, TrafficAgent agent, float distance, out float3 position, out float3 direction)
        {
            TrafficNetwork network = sim.Network;
            RouteStep step = agent.CurrentStep;
            int on = step.Traversable, cameBy = step.Forward ? CameBy(network, agent, on) : -1;
            float length = network.LengthOf(on), d = step.Forward ? distance : length - distance;
            bool moved = painted.PoseAt(on, d, cameBy, out position, out direction);
            bool slides = sim.SlidesFrom(agent, out int from, out float share);
            if (!moved && !(slides && painted.Moves(from))) return false;
            if (!moved) Built(network, on, d, out position, out direction);
            if (slides)
            {
                float there = d * network.LengthOf(from) / math.max(length, 0.01f);
                if (!painted.PoseAt(from, there, CameBy(network, agent, from), out float3 old, out _)) Built(network, from, there, out old, out _);
                position = math.lerp(old, position, share);
            }

            if (!step.Forward) direction = -direction;
            return true;
        }

        static void Built(TrafficNetwork network, int traversable, float d, out float3 position, out float3 direction)
        {
            Polyline path = network.PathOf(traversable);
            position = path.PointAt(d);
            direction = path.DirectionAt(d);
        }

        /// <summary>The turn an agent came onto a lane by; -1 for none.</summary>
        static int CameBy(TrafficNetwork network, TrafficAgent agent, int lane)
        {
            if (network.IsTurnTraversable(lane) || agent.Route == null || agent.Step < 1 || agent.Step > agent.Route.Steps.Count) return -1;
            int before = agent.Route.Steps[agent.Step - 1].Traversable;
            return network.IsTurnTraversable(before) && network.Turns[before - network.Lanes.Count].ToLane == lane ? before : -1;
        }

        /// <summary>A place <paramref name="distance"/> metres along a lane or turn as it is painted, and the way it leads there.</summary>
        public static void At(TrafficNetwork network, int traversable, float distance, out float3 position, out float3 direction)
        {
            PaintedLanes painted = For(network);
            if (painted == null || !painted.PoseAt(traversable, distance, -1, out position, out direction)) Built(network, traversable, distance, out position, out direction);
        }

        /// <summary>The line of a lane or turn as it is painted, for a route or a flow drawn along it.</summary>
        public static Polyline LineOf(TrafficNetwork network, int traversable) => For(network)?.LineOf(traversable) ?? network.PathOf(traversable);
    }
}
