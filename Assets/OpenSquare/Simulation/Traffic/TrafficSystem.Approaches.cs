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

        /// <summary>
        /// The road node junction <paramref name="junction"/> of the running traffic stands on
        /// (#411: the waits are kept by junction and road); Entity.Null for none, a demo, or no
        /// traffic yet.
        /// </summary>
        public Entity NodeOfJunction(int junction) =>
            !DemoActive && m_IntersectionNode != null && (uint)junction < (uint)m_IntersectionNode.Length ? m_IntersectionNode[junction] : Entity.Null;
    }
}
