using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Trams slow for the curves on their way (#1308, docs/TRANSIT.md, "Tram speed in
    /// curves"): a bend of their street (<see cref="Lane.Curves"/>) and a turn through a
    /// junction alike, each at the speed of its radius. A tram brakes before a curve, so it
    /// is down to its speed where the curve starts, keeps to it while any of its length is on
    /// it, and speeds up once its tail is off (<see cref="SpeedStretches"/>). It brakes ahead
    /// of a slower street in the same way. A tram moved by events over a lane runs it at the
    /// one speed that takes as long. Everything here is worked out from the route and the
    /// network, so nothing is saved.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>The lower speeds round the tram being worked out, metres from the start of its step (reused).</summary>
        readonly List<SpeedStretch> m_TramStretches = new();

        /// <summary>
        /// What a vehicle could go where it is now of <paramref name="free"/>, its free speed on the step: a tram's
        /// slowed for the curves under it and ahead, so one braking for a curve is no slow traffic (#1316).
        /// </summary>
        public float FreeInCurves(TrafficAgent agent, int trav, float free) =>
            agent.Mode == TravelMode.Tram ? TramFreeSpeed(agent, trav, free) : free;

        /// <summary>A tram's free speed where it is now: <paramref name="free"/> but for the curves under it and ahead.</summary>
        float TramFreeSpeed(TrafficAgent agent, int trav, float free)
        {
            if (!FindTramStretches(agent, trav, agent.Distance, agent.Distance, free)) return free;
            AgentProfile p = agent.Profile;
            return math.max(0.5f, SpeedStretches.Allowed(m_TramStretches, agent.Distance, p.Length, p.Decel, free));
        }

        /// <summary>What a tram moved by events runs the rest of its step at, from <paramref name="distance"/> along it, its curves counted in.</summary>
        float TramRunSpeed(TrafficAgent agent, int trav, float distance, float free)
        {
            float target = Target(agent);
            if (!FindTramStretches(agent, trav, distance, target, free)) return free;
            AgentProfile p = agent.Profile;
            return math.max(0.5f, SpeedStretches.MeanSpeed(m_TramStretches, distance, target, p.Length, p.Decel, free));
        }

        /// <summary>
        /// The stretches slower than <paramref name="free"/> that bind a tram whose front goes from
        /// <paramref name="from"/> to <paramref name="to"/> along its step: those on its step, those its tail
        /// is still on behind, and those ahead it may have to brake for. False when there are none.
        /// </summary>
        bool FindTramStretches(TrafficAgent agent, int trav, float from, float to, float free)
        {
            m_TramStretches.Clear();
            if (agent.Route == null || agent.Step >= agent.Route.Steps.Count || agent.CurrentStep.Traversable != trav) return false;
            AgentProfile p = agent.Profile;
            bool heavy = p.IsHeavy(agent.Mode);
            List<RouteStep> steps = agent.Route.Steps;
            AddTramCurves(trav, 0f, free);

            // Behind: the junction turns and bends its tail has not left. Not a U-turn: that stands for the loop or crossover at the end of the track.
            float start = 0f, tail = from - p.Length;
            for (int s = agent.Step - 1; s >= 0 && start > tail; s--)
            {
                int behind = steps[s].Traversable;
                float end = start;
                start -= LengthOf(behind);
                if (!IsTurn(behind))
                {
                    AddTramCurves(behind, start, free);
                    continue;
                }

                if (m_Network.Turns[m_Network.TurnOf(behind)].Kind == TurnKind.UTurn) break;
                float limit = SpeedLimitFor(behind, agent.Mode, heavy);
                if (limit < free) m_TramStretches.Add(new SpeedStretch(start, end, limit));
            }

            // Ahead, as far as it would take to stop.
            float ahead = LengthOf(trav), reach = to + RailBraking.Reach(free, p.Decel);
            for (int s = agent.Step + 1; s < steps.Count && ahead < reach; s++)
            {
                int next = steps[s].Traversable;
                float length = LengthOf(next);
                float limit = math.max(0.5f, math.min(p.MaxSpeed, SpeedLimitFor(next, agent.Mode, heavy)) // as FreeSpeedHere (TrafficSim.cs)
                    * m_Network.SnowSpeedOf(next, agent.Mode) * m_Network.WearSpeedOf(next, agent.Mode));
                if (limit < free) m_TramStretches.Add(new SpeedStretch(ahead, ahead + length, limit));
                AddTramCurves(next, ahead, free);
                ahead += length;
            }

            return m_TramStretches.Count > 0;
        }

        /// <summary>Adds a lane's curves slower than <paramref name="free"/>, the lane starting <paramref name="at"/> metres from the tram's step's start.</summary>
        void AddTramCurves(int trav, float at, float free)
        {
            if (IsTurn(trav)) return;
            IReadOnlyList<SpeedStretch> curves = m_Network.Lanes[trav].Curves;
            for (int i = 0; curves != null && i < curves.Count; i++)
            {
                if (curves[i].Speed < free) m_TramStretches.Add(curves[i].Moved(at));
            }
        }
    }
}
