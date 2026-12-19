using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;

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

        /// <summary>Vehicles held before a turn of their way (#1278): the turn, by agent.</summary>
        readonly Dictionary<int, int> m_HeldVehicles = new();

        /// <summary>
        /// Holds one vehicle before <paramref name="turn"/> of its way, whoever else may take it, or lets it go
        /// (-1): a tram-train waiting in the street for the railway's blocks (#1278). Derived state, as the held
        /// turns: the train service sets it as it sets the tram off, and again after a load or an edit.
        /// </summary>
        public void SetVehicleHeld(int agent, int turn)
        {
            if (turn >= 0 && turn < m_Network.Turns.Count)
            {
                m_HeldVehicles[agent] = turn;
            }
            else if (m_HeldVehicles.Remove(agent, out int was))
            {
                m_BusyJunctions.Add(m_Network.Turns[was].Intersection); // it asks again
            }
        }

        /// <summary>Lets every held vehicle go: the lines are being built again, and hold theirs afresh.</summary>
        public void LetHeldVehiclesGo()
        {
            foreach (int turn in m_HeldVehicles.Values) m_BusyJunctions.Add(m_Network.Turns[turn].Intersection);
            m_HeldVehicles.Clear();
        }

        /// <summary>The turn a vehicle is held before (<see cref="SetVehicleHeld"/>), -1 for none.</summary>
        public int VehicleHeldAt(int agent) => m_HeldVehicles.TryGetValue(agent, out int turn) ? turn : -1;

        /// <summary>
        /// Whether a lane is commuter or main-line track, where of the trams only tram-trains run
        /// (<see cref="TramTrains.MainLine"/>) and they hold its blocks as trains do (#1278).
        /// </summary>
        public static bool IsMainLine(Lane lane) =>
            lane.Kind == LaneKind.Rail && lane.RailKind > 0 && TramTrains.MainLine((RailKind)(lane.RailKind - 1));

        /// <summary>Whether a turn runs onto, along or off such track: a tram taking it is under the railway's signals, not behind a level crossing's barriers.</summary>
        bool OnMainLine(Turn turn) => IsMainLine(m_Network.Lanes[turn.FromLane]) || IsMainLine(m_Network.Lanes[turn.ToLane]);
    }
}
