using System.Collections.Generic;

namespace OpenSquare.Simulation.Traffic
{
    // For the drawing of guided tram switches (#1284): which turns a tram takes now. Reads only.
    public sealed partial class TrafficSim
    {
        /// <summary>Whether a vehicle is on this track turn, or the first one waiting at it has been let onto it.</summary>
        public bool TrackTurnTaken(int turn)
        {
            if (turn < 0 || turn >= m_Network.Turns.Count) return false;
            if (m_Queues[m_Network.TurnTraversable(turn)].Count > 0) return true;
            List<int> lane = m_Queues[m_Network.Turns[turn].FromLane];
            if (lane.Count == 0) return false;
            TrafficAgent first = m_Agents[lane[0]];
            return first.Granted && first.RequestedTurn == turn;
        }
    }
}
