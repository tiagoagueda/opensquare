using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The running traffic, for the blades of guided tram switches (#1284, <see cref="SwitchBlade.Follow"/>).
    /// The one place where the blades meet the tram points of the traffic (#1259).
    /// </summary>
    public sealed class TrafficBladeSource : IBladeSource
    {
        public TrafficSim Sim;

        /// <summary>
        /// How the traffic's points lie. Not known yet here: the blade then follows the trams let onto its
        /// turns (<see cref="TramTakes"/>). Join with <c>TrafficSim.TramPointsAt</c> when both are together:
        /// <c>PointsState p = Sim.TramPointsAt(lane); return new BladeLie(p.Known, p.Branch, p.FromBranch, p.Thrown);</c>
        /// </summary>
        public BladeLie PointsAt(int lane) => default;

        public bool TramTakes(int turn) => Sim != null && Sim.TrackTurnTaken(turn);
    }
}
