using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Underground;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Trains slow down for tunnel entrances without a long enough hood (#1679, docs/TUNNELS.md): the stretches of
    /// lower speed on their tracks (<see cref="Lane.Curves"/>), braked for and held until the last car is in,
    /// together with slower track behind (<see cref="FindTrainTail"/>). Only looked for in a city that has
    /// such an entrance. Worked out from the route and the network, so nothing is saved.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>A railway track in the city has an entrance trains slow down for.</summary>
        bool m_HasMouths;

        void FindMouths()
        {
            m_HasMouths = false;
            for (int i = 0; i < m_Network.Lanes.Count && !m_HasMouths; i++)
            {
                m_HasMouths = m_Network.Lanes[i].Kind == LaneKind.Rail && m_Network.Lanes[i].Curves is { Count: > 0 };
            }
        }

        /// <summary>
        /// Adds to <see cref="m_TrainTail"/> the entrances slower than <paramref name="free"/> on the step a train is on, on
        /// those its tail is still on behind, and on those ahead it may have to brake for before its front is
        /// at <paramref name="to"/>, metres from the start of its step.
        /// </summary>
        void AddMouths(TrafficAgent agent, float to, float free)
        {
            AgentProfile p = agent.Profile;
            List<RouteStep> steps = agent.Route.Steps;
            AddMouth(steps[agent.Step].Traversable, 0f, free);

            float start = 0f;
            for (int s = agent.Step - 1; s >= 0 && start > -p.Length; s--)
            {
                int behind = steps[s].Traversable;
                if (IsTurn(behind) && m_Network.Turns[m_Network.TurnOf(behind)].Kind == TurnKind.UTurn) break; // it reversed there
                start -= LengthOf(behind);
                AddMouth(behind, start, free);
            }

            // A hood stands before the lane its entrance is on, so as far on again as the longest.
            float ahead = LengthOf(steps[agent.Step].Traversable), reach = to + RailBraking.Reach(math.min(free, p.MaxSpeed), p.Decel) + PressureWave.MaxHood;
            for (int s = agent.Step + 1; s < steps.Count && ahead < reach; s++)
            {
                int next = steps[s].Traversable;
                if (IsTurn(next) && m_Network.Turns[m_Network.TurnOf(next)].Kind == TurnKind.UTurn) break;
                AddMouth(next, ahead, free);
                ahead += LengthOf(next);
            }
        }

        void AddMouth(int trav, float at, float free)
        {
            if (IsTurn(trav)) return;
            IReadOnlyList<SpeedStretch> mouths = m_Network.Lanes[trav].Curves;
            for (int i = 0; mouths != null && i < mouths.Count; i++)
            {
                if (mouths[i].Speed < free) m_TrainTail.Add(mouths[i].Moved(at));
            }
        }
    }
}
