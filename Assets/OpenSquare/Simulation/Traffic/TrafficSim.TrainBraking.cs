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
    /// one speed that keeps the braking at its end in its running time. Other
    /// vehicles are not changed.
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
            return exit >= free ? free : math.min(free, RailBraking.ApproachSpeed(exit, left, decel));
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
            float left = math.max(0f, Target(agent) - distance);
            float exit = SpeedAtStepEnd(agent, free, 0f); // the whole step is run at one speed: what it must be down to by its end
            return exit >= free ? free : math.max(0.5f, RailBraking.MeanSpeed(left, free, exit, agent.Profile.Decel));
        }
    }
}
