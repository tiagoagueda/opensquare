using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Trains brake ahead of a lower speed on their way (#1002, docs/TRANSIT.md,
    /// "Speed restrictions and line top speeds"): a restriction signed on the
    /// track, a switch, slower track. A train's free speed is also never above
    /// the speed from which its braking (<see cref="AgentProfile.Decel"/>)
    /// brings it down to each lower speed ahead by where that starts
    /// (<see cref="RailBraking"/>), looking along its route only as far as it
    /// would take to stop. A train moved by events over a lane runs it at the
    /// one speed that keeps the braking at its end in its running time. Its
    /// last car keeps to a lower speed until it has left it, as its front does
    /// from where it starts (<see cref="FindTrainTail"/>). Other vehicles are
    /// not changed.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>
        /// <paramref name="free"/>, the free speed of <paramref name="agent"/> on
        /// <paramref name="trav"/>, kept to its braking ahead where it is a train
        /// and <paramref name="trav"/> is the step it is on; as given otherwise.
        /// </summary>
        float BrakeAhead(TrafficAgent agent, int trav, float free)
        {
            if (agent.Mode == TravelMode.Tram) return TramFreeSpeed(agent, trav, free); // #1308, TrafficSim.TramCurves.cs
            if (m_IsTapered != null && SlowsInTapers(agent.Mode)) return TaperFreeSpeed(agent, trav, free); // #1322, TrafficSim.Tapers.cs
            if (agent.Mode != TravelMode.Train || agent.Route == null || agent.Step >= agent.Route.Steps.Count || agent.CurrentStep.Traversable != trav)
            {
                return free;
            }

            float decel = agent.Profile.Decel;
            float left = math.max(0f, Target(agent) - agent.Distance);
            float exit = SpeedAtStepEnd(agent, free, left);
            float v = exit >= free ? free : math.min(free, RailBraking.ApproachSpeed(exit, left, decel));

            // Its last car keeps to a lower speed it has not yet left (#1002): a restriction, a switch or slower track behind its front.
            FindTrainTail(agent, agent.Distance, v);
            if (m_HasMouths) AddMouths(agent, agent.Distance, v); // tunnel entrances ahead and under it (#1679)
            if (m_TrainTail.Count > 0) v = math.min(v, SpeedStretches.Allowed(m_TrainTail, agent.Distance, agent.Profile.Length, decel, v));
            return v;
        }

        /// <summary>The lower speeds behind a train's front that its tail is still on, metres from the start of its step (reused).</summary>
        readonly List<SpeedStretch> m_TrainTail = new();

        /// <summary>
        /// The steps behind the one <paramref name="agent"/> is on that its tail is still on with its front at
        /// <paramref name="front"/> along its step, each slower than <paramref name="free"/>, into
        /// <see cref="m_TrainTail"/> (#1002): a train keeps to a restriction, a switch or slower track until its
        /// last car has left it. Not past a U-turn, which stands for reversing. False when there are none.
        /// </summary>
        bool FindTrainTail(TrafficAgent agent, float front, float free)
        {
            m_TrainTail.Clear();
            AgentProfile p = agent.Profile;
            float tail = front - p.Length;
            if (tail >= 0f || agent.Step <= 0) return false;
            bool heavy = p.IsHeavy(agent.Mode);
            var steps = agent.Route.Steps;
            float start = 0f;
            for (int s = agent.Step - 1; s >= 0 && start > tail; s--)
            {
                int behind = steps[s].Traversable;
                if (IsTurn(behind) && m_Network.Turns[m_Network.TurnOf(behind)].Kind == TurnKind.UTurn) break;
                float end = start;
                start -= LengthOf(behind);
                float limit = math.max(0.5f, math.min(p.MaxSpeed, SpeedLimitFor(behind, agent.Mode, heavy)) // as ahead (SpeedAtStepEnd)
                    * m_Network.SnowSpeedOf(behind, agent.Mode) * m_Network.WearSpeedOf(behind, agent.Mode));
                if (limit < free) m_TrainTail.Add(new SpeedStretch(start, end, limit));
            }

            return m_TrainTail.Count > 0;
        }

        /// <summary>
        /// The most <paramref name="agent"/> may run at as it leaves the step it is
        /// on, to brake for every lower speed further along its route: each
        /// step's free speed, √(v² + 2·b·d) back to the end of this one. Steps
        /// are looked at until they are further than the train would take to
        /// stop from <paramref name="free"/>, counting <paramref name="left"/>
        /// metres before the end of this one (where it is now, for its speed
        /// there; 0 for the speed at the end whatever the distance);
        /// <see cref="float.MaxValue"/> where nothing ahead is lower.
        /// </summary>
        float SpeedAtStepEnd(TrafficAgent agent, float free, float left)
        {
            AgentProfile p = agent.Profile;
            float reach = RailBraking.Reach(math.min(free, p.MaxSpeed), p.Decel) - left; // nothing further on brakes it
            float least = float.MaxValue;
            float ahead = 0f; // from the end of the step it is on to the start of step s
            bool heavy = p.IsHeavy(agent.Mode);
            var steps = agent.Route.Steps;
            for (int s = agent.Step + 1; s < steps.Count && ahead < reach; s++)
            {
                int next = steps[s].Traversable;
                float limit = math.min(p.MaxSpeed, SpeedLimitFor(next, agent.Mode, heavy)) // TrafficSim.Flat.cs
                    * m_Network.SnowSpeedOf(next, agent.Mode) * m_Network.WearSpeedOf(next, agent.Mode);
                limit = math.max(0.5f, limit);
                if (limit < least) least = math.min(least, RailBraking.ApproachSpeed(limit, ahead, p.Decel));
                ahead += LengthOf(next);
            }

            return least;
        }

        /// <summary>
        /// What a train moved by events runs at over the rest of its step, from
        /// <paramref name="distance"/> along it (<see cref="StartFreeRun"/>): its
        /// free speed there (<paramref name="free"/>, before braking) brought down
        /// to the mean of running and braking for what comes next
        /// (<see cref="RailBraking.MeanSpeed"/>); <paramref name="free"/> for
        /// anything else.
        /// </summary>
        float FreeRunSpeed(TrafficAgent agent, int trav, float distance, float free)
        {
            if (agent.Mode == TravelMode.Tram) return TramRunSpeed(agent, trav, distance, free); // #1308, TrafficSim.TramCurves.cs
            if (m_IsTapered != null && SlowsInTapers(agent.Mode)) return TaperRunSpeed(agent, trav, distance, free); // #1322, TrafficSim.Tapers.cs
            if (agent.Mode != TravelMode.Train || agent.Route == null || agent.CurrentStep.Traversable != trav) return free;
            float target = Target(agent);
            float left = math.max(0f, target - distance);
            float exit = SpeedAtStepEnd(agent, free, 0f); // the whole step is run at one speed: what it must be down to by its end
            FindTrainTail(agent, distance, free);
            if (m_HasMouths) AddMouths(agent, target, free); // tunnel entrances ahead and under it (#1679)
            if (m_TrainTail.Count > 0)
            {
                // Its tail still on slower track behind (#1002): the one speed that takes as long, its braking for the step's end counted in.
                if (exit < free) m_TrainTail.Add(new SpeedStretch(target, float.MaxValue, math.max(0.5f, exit)));
                return math.max(0.5f, SpeedStretches.MeanSpeed(m_TrainTail, distance, target, agent.Profile.Length, agent.Profile.Decel, free));
            }

            return exit >= free ? free : math.max(0.5f, RailBraking.MeanSpeed(left, free, exit, agent.Profile.Decel));
        }
    }
}
