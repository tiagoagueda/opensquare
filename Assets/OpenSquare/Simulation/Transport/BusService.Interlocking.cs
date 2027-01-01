using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Routes through railway junctions set and locked as trains come to them (#1148). A block is
    /// the track between two junctions; the junction itself is held as routes. A moving train asks
    /// for the turn of the next junction ahead once it is within its braking distance at line speed
    /// plus one block of it, and lets it go as its tail clears. Requests are served nearest first
    /// (a train too close to stop first of all), and one that crosses or merges with a route
    /// already given waits: its turn is held at danger in the traffic (<see cref="TrafficSim.SetTurnHeld"/>)
    /// and it stops at the end of its lane, at the home signal. A train sets off from a stop only
    /// if the first junction on its way, when within that distance of the stop, is clear. All of it is
    /// worked out again from the trains' routes each tick, in the same order everywhere: nothing is saved.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>Braking taken for finding how far ahead of a junction a train asks for its route, m/s².</summary>
        public const float RouteBrakingDecel = 0.9f;

        /// <summary>The farthest ahead, metres, a train's way is searched for its next junction.</summary>
        const float RouteScanMetres = 6000f;

        struct RouteRequest
        {
            public int Agent, Turn;
            public float Distance;
            public bool Committed;

            /// <summary>The train is on the junction (its front in it or its tail not yet clear): it has the route whatever came after.</summary>
            public bool Forced;
        }

        readonly Core.Rail.RouteClaims m_RouteClaims = new Core.Rail.RouteClaims();
        readonly List<RouteRequest> m_RouteRequests = new List<RouteRequest>();
        readonly SortedSet<int> m_HeldNext = new SortedSet<int>();
        readonly List<int> m_HeldTurns = new List<int>();

        /// <summary>How far before a junction's first turn a train asks for it: its braking distance at the lane's speed plus a block of that kind of line.</summary>
        float AskDistance(Turn turn, out float braking)
        {
            Lane lane = m_Sim.Network.Lanes[turn.FromLane];
            braking = Core.Rail.MovingBlock.BrakingDistance(lane.SpeedLimit, RouteBrakingDecel);
            return braking + (float)Core.Rail.TrackEnds.BlockLength(lane.RailKind);
        }

        bool IsRailTurn(int traversable, out Turn turn)
        {
            TrafficNetwork network = m_Sim.Network;
            turn = null;
            if (!network.IsTurnTraversable(traversable)) return false;
            turn = network.Turns[network.TurnOf(traversable)];
            return IsRailRoute(turn);
        }

        /// <summary>Whether a turn is a route of the railway's: off railway track, or a tram-train's from the street onto the main line (#1278), which crosses and merges with the trains'.</summary>
        bool IsRailRoute(Turn turn) => m_Sim.Network.Lanes[turn.FromLane].Kind == LaneKind.Rail || OntoMainLine(turn);

        /// <summary>Works out every train's requests, serves them nearest first and holds at danger the turns that conflict with a route given. Called each tick, and after a load.</summary>
        void KeepRoutes()
        {
            if (m_Sim == null)
            {
                m_RouteClaims.Clear();
                return;
            }

            m_RouteClaims.Clear();
            m_RouteRequests.Clear();
            foreach (Line line in m_Lines)
            {
                bool tram = RunsOnRailway(line);
                if (line.Travel != TravelMode.Train && !tram) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.Agent < 0 || run.Agent >= m_Sim.Agents.Count) continue;
                    TrafficAgent agent = m_Sim.Agents[run.Agent];
                    if (agent.Finished || agent.Route == null) continue;
                    RequestsOf(run.Agent, agent, tram ? run : null);
                }
            }

            m_RouteRequests.Sort((a, b) =>
            {
                if (a.Committed != b.Committed) return a.Committed ? -1 : 1;
                int c = a.Distance.CompareTo(b.Distance);
                if (c != 0) return c;
                c = a.Agent.CompareTo(b.Agent);
                return c != 0 ? c : a.Turn.CompareTo(b.Turn);
            });
            TrafficNetwork network = m_Sim.Network;
            foreach (RouteRequest r in m_RouteRequests)
            {
                // A train on the junction already has it, whatever came after.
                if (!r.Forced && !m_RouteClaims.CanClaim(r.Turn, r.Agent, RailFouls)) continue;
                m_RouteClaims.Add(r.Turn, r.Agent, network.Turns[r.Turn].FromLane);
            }

            // Held at danger: the turns crossing or merging with a route given, that no train has been given.
            m_HeldNext.Clear();
            foreach (RouteRequest r in m_RouteRequests)
            {
                if (!m_RouteClaims.ClaimedByOther(r.Turn, -1)) continue;
                foreach (int other in RailFouls(r.Turn))
                {
                    if (!m_RouteClaims.ClaimedByOther(other, -1)) m_HeldNext.Add(other);
                }
            }

            // Against what the traffic holds now: a loaded or rebuilt traffic holds what it held before (#1289).
            m_Sim.HeldTurns(m_HeldTurns);
            foreach (int turn in m_HeldTurns)
            {
                if (!m_HeldNext.Contains(turn)) m_Sim.SetTurnHeld(turn, false);
            }

            foreach (int turn in m_HeldNext)
            {
                m_Sim.SetTurnHeld(turn, true); // (held already: nothing changes)
            }
        }

        /// <summary>The routes a moving train has now: the junction it is in, those its tail has not cleared, and the next one ahead when it is near enough. A tram-train (<paramref name="tram"/>, #1278) asks for the main line's only, and for the one onto it from the street only once it has the blocks beyond.</summary>
        void RequestsOf(int agentId, TrafficAgent agent, Run tram = null)
        {
            TrafficNetwork network = m_Sim.Network;
            List<RouteStep> steps = agent.Route.Steps;
            int step = agent.Step;
            if (step < 0 || step >= steps.Count) return;
            float along = m_Sim.CurrentDistance(agent);

            // Behind: junctions its tail is still in.
            float behind = along;
            for (int p = step - 1; p >= 0 && behind < agent.Profile.Length; p--)
            {
                int t = steps[p].Traversable;
                if (IsRailTurn(t, out Turn passed) && (tram == null || AlongMainLine(passed) || OntoMainLine(passed))) m_RouteRequests.Add(new RouteRequest { Agent = agentId, Turn = passed.Id, Distance = 0f, Committed = true, Forced = true });
                behind += network.LengthOf(t);
            }

            // Ahead: the junction it is in, or the next one.
            float ahead = -along;
            for (int i = step; i < steps.Count && ahead <= RouteScanMetres; i++)
            {
                int t = steps[i].Traversable;
                if (IsRailTurn(t, out Turn turn) && (tram == null || AlongMainLine(turn) || OntoMainLine(turn)))
                {
                    if (tram != null && i > step && OntoMainLine(turn) && !tram.Blocks.Contains(BlockOf(network.Lanes[turn.ToLane])))
                    {
                        return; // still waiting for the railway: trains go meanwhile
                    }

                    if (i > step && m_Sim.WaitsForTramBlock(agentId, turn))
                    {
                        return; // still waiting for single light-rail track a tram is on (#1313): the tram comes out meanwhile
                    }

                    if (i == step)
                    {
                        m_RouteRequests.Add(new RouteRequest { Agent = agentId, Turn = turn.Id, Distance = 0f, Committed = true, Forced = true });
                    }
                    else if (ahead <= AskDistance(turn, out float braking))
                    {
                        m_RouteRequests.Add(new RouteRequest { Agent = agentId, Turn = turn.Id, Distance = ahead, Committed = ahead <= braking });
                    }

                    return; // one junction at a time
                }

                ahead += network.LengthOf(t);
            }
        }

        /// <summary>The railway turns conflicting with <paramref name="turn"/> (crossing or merging routes), railway turns only.</summary>
        IEnumerable<int> RailConflicts(int turn)
        {
            TrafficNetwork network = m_Sim.Network;
            foreach (int other in network.Turns[turn].Conflicts)
            {
                if (IsRailRoute(network.Turns[other])) yield return other;
            }
        }

        /// <summary>The railway turns a route may not be set with (flank protection): those that cross or merge with it, and the other roads of its switch, whose points are locked while another train holds them.</summary>
        IEnumerable<int> RailFouls(int turn)
        {
            foreach (int other in RailConflicts(turn)) yield return other;
            TrafficNetwork network = m_Sim.Network;
            int from = network.Turns[turn].FromLane;
            foreach (int other in network.Lanes[from].TurnsAtEnd)
            {
                if (other != turn && network.Lanes[network.Turns[other].ToLane].Kind == LaneKind.Rail) yield return other;
            }
        }

        /// <summary>
        /// The railway turns a train needs as it sets off on a route: those it stands across where it starts further on
        /// (BusService.StartAhead.cs), then the first one before it, when that lies within asking distance.
        /// </summary>
        IEnumerable<int> JunctionsAtStart(Route route, float startAhead)
        {
            TrafficNetwork network = m_Sim.Network;
            float ahead = -route.StartOffset - startAhead;
            foreach (RouteStep step in route.Steps)
            {
                if (ahead > RouteScanMetres) yield break;
                if (IsRailTurn(step.Traversable, out Turn turn))
                {
                    if (ahead < 0f || ahead <= AskDistance(turn, out _)) yield return turn.Id;
                    if (ahead >= 0f) yield break;
                }

                ahead += network.LengthOf(step.Traversable);
            }
        }

        /// <summary>
        /// Whether the junctions a train stands across as it sets off on a route, and the first one before it if it is near,
        /// are clear for it now. The later ones are asked for on the way.
        /// </summary>
        bool RouteClear(Route route, Run run)
        {
            if (route == null || m_Sim == null) return true;
            foreach (int turn in JunctionsAtStart(route, run.StartAhead))
            {
                if (!m_RouteClaims.CanClaim(turn, run.Agent, RailFouls)) return false;
            }

            return run.StartAhead <= 0f || !m_Sim.TakenWithin(route, run.StartAhead, run.CameBy);
        }

        /// <summary>A train just set off takes those junctions' routes at once, for the trains asking after it this tick.</summary>
        void ClaimFirstJunction(Route route, int agent, float startAhead)
        {
            if (m_Sim == null) return;
            foreach (int turn in JunctionsAtStart(route, startAhead)) m_RouteClaims.Add(turn, agent, m_Sim.Network.Turns[turn].FromLane);
        }

        /// <summary>The turn a train has been given from the end of a railway lane (its route there is locked until its tail has cleared it), -1 for none: what a home signal shows.</summary>
        public int RouteSetFrom(int lane) => m_RouteClaims.SetFrom(lane);

        /// <summary>
        /// Whether a railway turn cannot be cleared for a train now: a train holds a route that
        /// crosses or merges with it, or holds the lane it leads into (the overlap past the signal).
        /// </summary>
        public bool RouteBlocked(int turn)
        {
            if (m_Sim == null || turn < 0 || turn >= m_Sim.Network.Turns.Count) return false;
            TrafficNetwork network = m_Sim.Network;
            if (!m_RouteClaims.CanClaim(turn, -1, RailFouls)) return true;
            return BlockHeld(BlockOf(network.Lanes[network.Turns[turn].ToLane]));
        }
    }
}
