using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Routes through railway junctions set and locked for trains (#1148). A block is the track
    /// between two junctions; the junction itself is held as routes: a train sets off only when
    /// every railway turn on its way is clear of the routes other trains hold that cross or merge
    /// with it (<see cref="Core.Rail.RouteClaims"/>), and holds its own until it has passed them. The home
    /// signal at the junction shows exactly this state (<see cref="RouteSetFrom"/>,
    /// <see cref="RouteBlocked"/>). Derived from the trains' routes each tick, so nothing is saved.
    /// </summary>
    public sealed partial class BusService
    {
        readonly Core.Rail.RouteClaims m_Core.Rail.RouteClaims = new Core.Rail.RouteClaims();
        ulong m_ClaimsTick = ulong.MaxValue;
        TrafficNetwork m_ClaimsNetwork;

        /// <summary>The claims of every train on its way, from the step it is on to the end of its route; found again each tick.</summary>
        Core.Rail.RouteClaims Claims()
        {
            if (m_Sim == null) return m_Core.Rail.RouteClaims;
            if (m_ClaimsTick == m_Sim.Tick && m_ClaimsNetwork == m_Sim.Network) return m_Core.Rail.RouteClaims;
            m_ClaimsTick = m_Sim.Tick;
            m_ClaimsNetwork = m_Sim.Network;
            m_Core.Rail.RouteClaims.Clear();
            foreach (Line line in m_Lines)
            {
                if (line.Travel != TravelMode.Train) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.Agent < 0 || run.Agent >= m_Sim.Agents.Count) continue;
                    TrafficAgent agent = m_Sim.Agents[run.Agent];
                    if (agent.Finished || agent.Route == null) continue;
                    ClaimRoute(agent.Route, agent.Step, run.Agent);
                }
            }

            return m_Core.Rail.RouteClaims;
        }

        /// <summary>Claims the railway turns of a route from step <paramref name="from"/> on for a train (an agent number).</summary>
        void ClaimRoute(Route route, int from, int holder)
        {
            TrafficNetwork network = m_Sim.Network;
            for (int i = from < 0 ? 0 : from; i < route.Steps.Count; i++)
            {
                int t = route.Steps[i].Traversable;
                if (!network.IsTurnTraversable(t)) continue;
                Turn turn = network.Turns[network.TurnOf(t)];
                if (network.Lanes[turn.FromLane].Kind != LaneKind.Rail) continue;
                m_Core.Rail.RouteClaims.Add(turn.Id, holder, turn.FromLane);
            }
        }

        /// <summary>The railway turns conflicting with <paramref name="turn"/> (crossing or merging routes), railway turns only.</summary>
        IEnumerable<int> RailConflicts(int turn)
        {
            TrafficNetwork network = m_Sim.Network;
            foreach (int other in network.Turns[turn].Conflicts)
            {
                if (network.Lanes[network.Turns[other].FromLane].Kind == LaneKind.Rail) yield return other;
            }
        }

        /// <summary>Whether every railway turn on a route can be claimed by <paramref name="run"/>'s train: no other train holds a route that crosses or merges with it.</summary>
        bool RouteClear(Route route, Run run)
        {
            if (route == null || m_Sim == null) return true;
            Core.Rail.RouteClaims claims = Claims();
            TrafficNetwork network = m_Sim.Network;
            foreach (RouteStep step in route.Steps)
            {
                if (!network.IsTurnTraversable(step.Traversable)) continue;
                Turn turn = network.Turns[network.TurnOf(step.Traversable)];
                if (network.Lanes[turn.FromLane].Kind != LaneKind.Rail) continue;
                if (!claims.CanClaim(turn.Id, run.Agent, RailConflicts)) return false;
            }

            return true;
        }

        /// <summary>The turn a train has set from the end of a railway lane (its route there is locked until it has passed), -1 for none: what a home signal shows.</summary>
        public int RouteSetFrom(int lane) => Claims().SetFrom(lane);

        /// <summary>
        /// Whether a railway turn cannot be cleared for a train now: a train holds a route that
        /// crosses or merges with it, or holds the lane it leads into (the overlap past the signal).
        /// </summary>
        public bool RouteBlocked(int turn)
        {
            if (m_Sim == null) return false;
            TrafficNetwork network = m_Sim.Network;
            if (!Claims().CanClaim(turn, -1, RailConflicts)) return true;
            return BlockHeld(BlockOf(network.Lanes[network.Turns[turn].ToLane]));
        }
    }
}
