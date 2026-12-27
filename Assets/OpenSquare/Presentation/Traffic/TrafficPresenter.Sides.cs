using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Presentation.Traffic
{
    // The sides traffic keeps to where a lane runs (#1729): its segment's own, else the map's.
    public sealed partial class TrafficPresenter
    {
        /// <summary>The road side of each bus's line, by agent, while any street has sides of its own: its doors are on that kerb's side.</summary>
        readonly Dictionary<int, TrafficSide> m_SideOfAgent = new Dictionary<int, TrafficSide>();
        bool m_AnyOwnSides;

        /// <summary>The road side of the vehicle being drawn; null for the map's.</summary>
        TrafficSide? m_LineSide;

        /// <summary>The side a road line's vehicles are built for: that of the street of its first stop; null for the map's.</summary>
        TrafficSide? SideOfLine(BusService.Line line)
        {
            if (!m_AnyOwnSides || line.Travel == TravelMode.Train || line.Round.Count == 0) return null;
            return line.Round[0].Reachable ? SidesOfLane(line.Round[0].Lane).Road : (TrafficSide?)null;
        }

        void MapSides(BusService.Line line)
        {
            if (!(SideOfLine(line) is TrafficSide side)) return;
            foreach (BusService.Run run in line.Runs)
            {
                if (run.Agent >= 0) m_SideOfAgent[run.Agent] = side;
            }
        }

        /// <summary>The sides traffic keeps to on the road or track of a lane of the running traffic.</summary>
        internal static TrafficSides SidesOfLane(int lane)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return SegmentSides.OfMap;
            Entity segment = world.GetExistingSystemManaged<TrafficSystem>()?.SegmentOfLane(lane) ?? Entity.Null;
            return segment != Entity.Null && world.EntityManager.Exists(segment) ? SegmentSides.Of(world.EntityManager, segment) : SegmentSides.OfMap;
        }

        /// <summary>Whether a lane's kerb is on its left; <paramref name="driveOnLeft"/> is the map's side, for a lane of no road.</summary>
        static bool KerbOnLeft(int lane, bool driveOnLeft)
        {
            TrafficSides sides = SidesOfLane(lane);
            return sides.Equals(SegmentSides.OfMap) ? driveOnLeft : sides.Road == TrafficSide.Left;
        }
    }
}
