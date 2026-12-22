using System.Collections.Generic;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Route searches after a road edit, spread over the ticks after it (issue #1012). An edit makes at
    /// most <see cref="EditSearchesAtOnce"/> searches in its own tick (<see cref="Rebuild"/>); a car,
    /// cyclist or walker past those that is on its way carries on along what is left of its old route,
    /// up to the last lane before the first piece the edit took away, and waits in a queue. Each tick
    /// searches <see cref="WaitingSearchesPerTick"/> of the queue, in its order, from where each is; one
    /// that reaches the end of what is left of its way before its turn is searched there and then.
    /// Buses, trams and trains are always searched at once: their services and the signals read their
    /// routes. The queue holds agent ids only, in an order that depends only on the edits and the ticks,
    /// and is saved with the traffic, so every machine and a loaded game search the same agents in the
    /// same ticks.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>The most route searches a road edit makes in its own tick; the rest wait (#1012).</summary>
        public const int EditSearchesAtOnce = 32;

        /// <summary>Searches for waiting agents each tick, besides those that cannot wait any longer.</summary>
        public const int WaitingSearchesPerTick = 16;

        /// <summary>Agents waiting for a route since a road edit, in the order they are searched.</summary>
        readonly List<int> m_RouteQueue = new();

        /// <summary>The ids of the agents waiting for a route after a road edit, first to be searched first.</summary>
        public IReadOnlyList<int> WaitingForRoute => m_RouteQueue;

        /// <summary>Whether an agent of this mode may wait for its search after a road edit (not public transport: its services and signals read its route).</summary>
        static bool WaitsForSearch(TravelMode mode) => mode == TravelMode.Car || mode == TravelMode.Bike || mode == TravelMode.Walk;

        /// <summary>
        /// At the start of a step: searches the waiting agents whose turn it is, and any that has come
        /// to the end of what is left of its way. Only agents moving tick by tick on a lane and not
        /// waiting at a junction are searched here; the others when their turn next comes, or at the
        /// end of their way (<see cref="TakeWaitingRoute"/>).
        /// </summary>
        void SearchWaitingRoutes()
        {
            int budget = WaitingSearchesPerTick;
            for (int i = 0; i < m_RouteQueue.Count;)
            {
                TrafficAgent agent = m_Agents[m_RouteQueue[i]];
                if (agent.Finished || !agent.Spawned)
                {
                    m_RouteQueue.RemoveAt(i);
                    continue;
                }

                bool due = budget > 0 || agent.OnLastStep;
                if (!due || !agent.Ticked || agent.RequestedTurn >= 0 || IsTurn(agent.CurrentStep.Traversable))
                {
                    i++;
                    continue;
                }

                if (budget > 0)
                {
                    budget--;
                }

                m_RouteQueue.RemoveAt(i);
                RouteFromHere(agent);
            }
        }

        /// <summary>
        /// For an agent at the end of its way: if it was waiting for a route, it gets one from here, or is
        /// taken off when there is none. Returns whether it was waiting (it then has a new route or is gone).
        /// </summary>
        bool TakeWaitingRoute(TrafficAgent agent)
        {
            int i = m_RouteQueue.Count > 0 ? m_RouteQueue.IndexOf(agent.Id) : -1;
            if (i < 0)
            {
                return false;
            }

            m_RouteQueue.RemoveAt(i);
            RouteFromHere(agent);
            return true;
        }

        /// <summary>A new route from the agent's place on its lane to its destination, as a search after an edit makes it; with none, it is taken off.</summary>
        void RouteFromHere(TrafficAgent agent)
        {
            int lane = agent.CurrentStep.Traversable;
            float distance = CurrentDistance(agent);
            float along = agent.CurrentStep.Forward ? distance : LengthOf(lane) - distance;
            Route route = m_Pathfinder.Find(agent.Mode, agent.Profile.MaxSpeed, lane, along, agent.EndLane, agent.EndDistance, agent.Profile.BannedTurns, agent.Profile.LaneFilter,
                agent.Profile.ClassFor(agent.Mode), agent.Profile.RoadClassCost);
            WaitingSearches++;
            if (route == null || route.Steps[0].Traversable != lane || route.Steps[0].Forward != agent.CurrentStep.Forward)
            {
                Remove(agent);
                Stats.EditRemovals++;
                return;
            }

            agent.Route = route;
            agent.Step = 0;
            agent.Distance = distance;
        }

        /// <summary>Searches made for agents that waited after a road edit, since this traffic was made (for tests and benchmarks).</summary>
        public int WaitingSearches { get; private set; }
    }
}
