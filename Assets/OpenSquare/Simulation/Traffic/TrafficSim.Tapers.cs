using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Cars and buses slow for the bends of their lane off its line and back round a tram stop
    /// (#1322, docs/TRANSIT.md): the lane's own <see cref="Lane.Curves"/>, as trams do (#1308,
    /// TrafficSim.TramCurves.cs). A vehicle looks along its own lane and the two steps after it. Worked out
    /// from the route and the network, so nothing is saved.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>Road lanes with a taper of lower speed; null where the city has none.</summary>
        bool[] m_IsTapered;

        void FindTapers()
        {
            m_IsTapered = null;
            for (int i = 0; i < m_Network.Lanes.Count; i++)
            {
                Lane lane = m_Network.Lanes[i];
                if ((lane.Kind != LaneKind.Driving && lane.Kind != LaneKind.Bus) || lane.Curves == null || lane.Curves.Count == 0) continue;
                m_IsTapered ??= new bool[m_Network.Lanes.Count];
                m_IsTapered[i] = true;
            }
        }

        bool IsTapered(int trav) => m_IsTapered != null && trav >= 0 && trav < m_IsTapered.Length && m_IsTapered[trav];

        static bool SlowsInTapers(TravelMode mode) => mode == TravelMode.Car || mode == TravelMode.Bus;

        float TaperFreeSpeed(TrafficAgent agent, int trav, float free)
        {
            if (!FindTaperStretches(agent, trav, free)) return free;
            AgentProfile p = agent.Profile;
            return math.max(0.5f, SpeedStretches.Allowed(m_TramStretches, agent.Distance, p.Length, p.Decel, free));
        }

        float TaperRunSpeed(TrafficAgent agent, int trav, float distance, float free)
        {
            if (!FindTaperStretches(agent, trav, free)) return free;
            AgentProfile p = agent.Profile;
            return math.max(0.5f, SpeedStretches.MeanSpeed(m_TramStretches, distance, Target(agent), p.Length, p.Decel, free));
        }

        /// <summary>The tapers slower than <paramref name="free"/> on a vehicle's lane and the two steps after, metres from its step's start; false for none.</summary>
        bool FindTaperStretches(TrafficAgent agent, int trav, float free)
        {
            List<RouteStep> steps = agent.Route?.Steps;
            bool onStep = steps != null && agent.Step < steps.Count && agent.CurrentStep.Traversable == trav;
            int next1 = onStep && agent.Step + 1 < steps.Count ? steps[agent.Step + 1].Traversable : -1;
            int next2 = onStep && agent.Step + 2 < steps.Count ? steps[agent.Step + 2].Traversable : -1;
            if (!IsTapered(trav) && !IsTapered(next1) && !IsTapered(next2)) return false;

            m_TramStretches.Clear();
            if (IsTapered(trav)) AddTramCurves(trav, 0f, free);
            float at = LengthOf(trav);
            if (IsTapered(next1)) AddTramCurves(next1, at, free);
            if (IsTapered(next2)) AddTramCurves(next2, at + LengthOf(next1), free);
            return m_TramStretches.Count > 0;
        }
    }
}
