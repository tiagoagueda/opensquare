using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Trips that appear some way along their route (#1749): a train that changes ends at a dead end stands from the buffer
    /// stop out, so its front is a train's length along the way it leaves by, maybe past the points. It keeps its route from
    /// the start, so its tail is known to hold the track, the points and the level crossings under it. Until it appears its
    /// step and distance say where that will be; everybody else who waits to appear is on step 0, at the route's start.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>A trip that starts ahead keeps at least this much of its route to run, metres.</summary>
        const float LeastRun = 1f;

        /// <summary>Metres along the step it is on where a trip not under way yet appears.</summary>
        public static float PendingAt(TrafficAgent agent) => agent.Step > 0 ? agent.Distance : agent.Route.StartOffset;

        /// <summary>Moves the start of a new trip along its route: never into a junction (past it instead), nor quite to its end.</summary>
        void StartAhead(TrafficAgent agent, float metres)
        {
            Route route = agent.Route;
            int last = route.Steps.Count - 1, step = 0;
            float at = route.StartOffset + metres;
            for (; step < last; step++)
            {
                float length = LengthOf(route.Steps[step].Traversable);
                if (at <= length) break;
                at -= length;
            }

            if (IsTurn(route.Steps[step].Traversable))
            {
                step++; // a turn always leads on to a lane
                at = 0f;
            }

            if (step == last) at = math.min(at, math.max(step == 0 ? route.StartOffset : 0f, route.EndOffset - LeastRun));
            if (step == 0)
            {
                route.StartOffset = at;
                return;
            }

            agent.Step = step;
            agent.Distance = at;
            KeepTramBlocksBehind(agent);
        }

        /// <summary>The single light-rail track (#1313) it will stand in is its own from now on: nobody is let in while it waits to appear.</summary>
        void KeepTramBlocksBehind(TrafficAgent agent)
        {
            if (!KeepsTramBlocks(agent.Mode) || SingleTrackSections.Count == 0) return;
            DefineTramBlocks();
            for (int s = 0; s < agent.Step; s++)
            {
                int trav = agent.Route.Steps[s].Traversable;
                if (!IsTurn(trav)) continue;
                Turn turn = m_Network.Turns[m_Network.TurnOf(trav)];
                int section = TramSectionEntered(turn.Id);
                if (section >= 0) m_TramBlocks.Occupy(section, agent.Id, math.max(0, m_TramBlocks.EndAt(section, turn.Intersection)));
            }
        }

        /// <summary>
        /// Whether a vehicle about to appear past the first steps of its route would stand on others there: a tram on its
        /// track, cars on a level crossing, a train on a track that crosses. It waits until they are gone.
        /// </summary>
        bool InUseBehind(TrafficAgent agent)
        {
            for (int s = agent.Step - 1; s >= 0; s--)
            {
                int trav = agent.Route.Steps[s].Traversable;
                if (m_Queues[trav].Count > 0) return true;
                if (!IsTurn(trav)) continue;
                foreach (int other in m_Network.Turns[m_Network.TurnOf(trav)].Conflicts)
                {
                    if (m_TurnUsers[other] > 0 || TailOnTurn(other)) return true;
                }
            }

            return false;
        }

        /// <summary>A trip that waited to appear further on along its route waits there again after an edit of the roads.</summary>
        void StartAheadAgain(TrafficAgent agent, TrafficSim old, TrafficAgent previous)
        {
            if (previous.Step == 0) return;
            float metres = previous.Distance - previous.Route.StartOffset;
            for (int s = 0; s < previous.Step; s++) metres += old.LengthOf(previous.Route.Steps[s].Traversable);
            StartAhead(agent, metres);
        }

        /// <summary>
        /// Whether a train that starts <paramref name="metres"/> ahead on <paramref name="route"/> would appear over a vehicle
        /// on the way before that place, or in single light-rail track (#1313) that others are in and trip
        /// <paramref name="cameBy"/>, which brought it, does not hold for it. Trams keep no railway blocks: only here are they seen.
        /// </summary>
        public bool TakenWithin(Route route, float metres, int cameBy)
        {
            float ahead = -route.StartOffset - metres;
            foreach (RouteStep step in route.Steps)
            {
                if (ahead >= 0f) return false;
                float length = LengthOf(step.Traversable);
                if (ahead + length < 0f && m_Queues[step.Traversable].Count > 0) return true;
                if (SingleTrackSections.Count > 0 && IsTurn(step.Traversable))
                {
                    int section = TramSectionEntered(m_Network.TurnOf(step.Traversable));
                    if (section >= 0 && m_TramBlocks.Has(section) && m_TramBlocks.Occupants(section) > 0 && !m_TramBlocks.Holds(section, cameBy)) return true;
                }

                ahead += length;
            }

            return false;
        }
    }
}
