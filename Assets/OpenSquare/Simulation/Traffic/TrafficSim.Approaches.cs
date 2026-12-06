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
    }
}
