using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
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

        /// <summary>How the traffic's points at the end of a tram lane lie (#1295); not known until a tram has asked for them, when the blade follows the trams let onto its turns (<see cref="TramTakes"/>).</summary>
        public BladeLie PointsAt(int lane)
        {
            if (Sim == null) return default;
            PointsState p = Sim.TramPointsAt(lane);
            return new BladeLie(p.Known, p.Branch, p.FromBranch, p.Thrown);
        }

        public bool TramTakes(int turn) => Sim != null && Sim.TrackTurnTaken(turn);
    }
}
