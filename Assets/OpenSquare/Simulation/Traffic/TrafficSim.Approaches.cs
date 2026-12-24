using OpenSquare.Core.Traffic;

namespace OpenSquare.Simulation.Traffic
{
    public sealed partial class TrafficSim
    {
        ApproachWaits m_Approaches;

        /// <summary>
        /// How long vehicles waited at the end of each lane before a junction let them through
        /// (#411), since this traffic was made or loaded: the junction card's waits and vehicles
        /// per approach. Counted with <see cref="Delays"/>; the traffic never reads it, and it is
        /// not saved.
        /// </summary>
        public ApproachWaits Approaches => m_Approaches ??= new ApproachWaits(m_Network.Lanes.Count);

        TurnCounts m_TurnCounts;

        /// <summary>
        /// How many vehicles junctions let through on each turn (#728), since this traffic was made
        /// or loaded: which way the traffic goes, for the junction card's advice. The traffic never
        /// reads it, and it is not saved.
        /// </summary>
        public TurnCounts TurnsTaken => m_TurnCounts ??= new TurnCounts(m_Network.Turns.Count);
    }
}
