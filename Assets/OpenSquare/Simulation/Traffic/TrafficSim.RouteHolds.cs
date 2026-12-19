using System.Collections.Generic;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Railway routes held at danger (#1148): a turn the train service has set to red
    /// (another train holds a route that crosses or merges with it). A train that comes to
    /// the end of its lane waits there for it, like at a barrier, and goes on when it is
    /// let go. Set by <c>BusService</c> every tick from the trains' routes, for the next
    /// traffic step; saved and kept over road edits (#1289, TrafficSim.HoldState.cs).
    /// </summary>
    public sealed partial class TrafficSim
    {
        readonly HashSet<int> m_HeldTurns = new();

        /// <summary>Holds a turn at danger, or lets it go. Those waiting at its junction ask again.</summary>
        public void SetTurnHeld(int turn, bool held)
        {
            if (turn < 0 || turn >= m_Network.Turns.Count) return;
            if (held ? m_HeldTurns.Add(turn) : m_HeldTurns.Remove(turn))
            {
                m_BusyJunctions.Add(m_Network.Turns[turn].Intersection);
            }
        }

        /// <summary>Whether a turn is held at danger.</summary>
        public bool IsTurnHeld(int turn) => m_HeldTurns.Contains(turn);
    }
}
