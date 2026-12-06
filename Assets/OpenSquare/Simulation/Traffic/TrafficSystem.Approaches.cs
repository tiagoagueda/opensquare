using Unity.Entities;

namespace OpenSquare.Simulation.Traffic
{
    public partial class TrafficSystem
    {
        /// <summary>
        /// The road segment a lane of the running traffic belongs to (#411: the junction card
        /// sorts the lanes coming in by road); Entity.Null for none, a demo, or no traffic yet.
        /// </summary>
        public Entity SegmentOfLane(int lane) =>
            !DemoActive && m_LaneSegment != null && (uint)lane < (uint)m_LaneSegment.Length ? m_LaneSegment[lane] : Entity.Null;
    }
}
