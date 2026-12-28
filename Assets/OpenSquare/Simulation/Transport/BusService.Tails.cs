using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The track under a standing train's tail (#1311): a train longer than the track it stops on, or a
    /// tram-train that stops in the street just past the railway, keeps the blocks its length still covers while
    /// it stands and, on its next leg, until it has run far enough for its tail to have left them
    /// (<see cref="Run.Tail"/>). Also where a moving vehicle's leg ends after the lines are built again (#1309).
    /// Saved at the end of the runs (<see cref="WriteStanding"/>).
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>
        /// How long a train waits at a signal for track only another standing train's tail is on before it is let
        /// through all the same: two trains longer than the loop they meet in would otherwise stand there for good.
        /// </summary>
        public const int TailWaitTicks = 5 * 60 * SimConstants.TicksPerSecond;

        static bool HoldsTrack(Line line) => line.Travel == TravelMode.Train || RunsOnRailway(line);

        static bool OnTail(Run run, long block)
        {
            foreach ((long b, float _) in run.Tail)
            {
                if (b == block) return true;
            }

            return false;
        }

        /// <summary>Whether <paramref name="run"/> has waited so long for a block that only the tail of the standing <paramref name="holder"/> is on that it goes (<see cref="TailWaitTicks"/>).</summary>
        bool PastTail(long block, Run run, Run holder) =>
            holder.Agent < 0 && run.WaitingSince != NotWaiting && m_Sim.Tick > run.WaitingSince + (ulong)TailWaitTicks &&
            OnTail(holder, block) && !holder.Onward.Contains(block) && (holder.Stand == null || !holder.Stand.Has(block)) && (holder.Lane < 0 || BlockOf(m_Sim.Network.Lanes[holder.Lane]) != block);

        /// <summary>Metres a vehicle's front has run on its leg, to <paramref name="along"/> metres on step <paramref name="step"/>.</summary>
        float RanMetres(Route route, int step, float along)
        {
            float metres = along - route.StartOffset;
            for (int i = 0; i < step && i < route.Steps.Count; i++) metres += m_Sim.Network.LengthOf(route.Steps[i].Traversable);
            return metres;
        }

        float RanMetres(TrafficAgent agent) => agent.Spawned ? RanMetres(agent.Route, agent.Step, m_Sim.CurrentDistance(agent)) : 0f;

        /// <summary>A vehicle's trip has ended at its stop (or at a passing place short of it): the metres it ran, the trip itself, and the track its tail is still on.</summary>
        void Arrived(Line line, Run run, int agentId)
        {
            TrafficAgent agent = agentId < m_Sim.Agents.Count ? m_Sim.Agents[agentId] : null;
            if (agent?.Route == null || agent.Route.Steps.Count == 0) return;
            line.MetresSoFar += RouteMetres(agent.Route);
            if (line.Travel == TravelMode.Tram || line.Travel == TravelMode.Train) run.CameBy = agentId;
            if (HoldsTrack(line)) NoteTail(run, agent, agent.Route.Steps.Count - 1, agent.Route.EndOffset);
        }

        /// <summary>
        /// Notes the blocks a vehicle holds that its length covers behind its front, <paramref name="front"/> metres
        /// along step <paramref name="step"/> of its route, and how far it must go on from there to clear each.
        /// Those noted before, from the leg before this one, are kept as far as it has not run clear of them.
        /// </summary>
        void NoteTail(Run run, TrafficAgent agent, int step, float front)
        {
            float ran = RanMetres(agent.Route, step, front);
            for (int i = run.Tail.Count - 1; i >= 0; i--)
            {
                (long block, float metres) = run.Tail[i];
                if (metres > ran) run.Tail[i] = (block, metres - ran);
                else run.Tail.RemoveAt(i);
            }

            TrafficNetwork network = m_Sim.Network;
            List<RouteStep> steps = agent.Route.Steps;
            long here = network.IsTurnTraversable(steps[step].Traversable) ? NoBlock : BlockOf(network.Lanes[steps[step].Traversable]);
            float back = front, length = agent.Profile.Length;
            for (int i = step - 1; i >= 0 && back < length; i--)
            {
                int t = steps[i].Traversable;
                if (!network.IsTurnTraversable(t))
                {
                    long block = BlockOf(network.Lanes[t]);
                    if (block != NoBlock && block != here && run.Blocks.Contains(block))
                    {
                        int known = run.Tail.FindIndex(x => x.block == block);
                        if (known < 0) run.Tail.Add((block, length - back));
                        else if (run.Tail[known].metres < length - back) run.Tail[known] = (block, length - back);
                    }
                }

                back += network.LengthOf(t);
            }
        }

        /// <summary>On the leg after: the tail's blocks it has not cleared go to <paramref name="keep"/>, the others are forgotten.</summary>
        void KeepTail(Run run, TrafficAgent agent, HashSet<long> keep)
        {
            if (run.Tail.Count == 0) return;
            float ran = RanMetres(agent);
            for (int i = run.Tail.Count - 1; i >= 0; i--)
            {
                if (run.Tail[i].metres > ran) keep.Add(run.Tail[i].block);
                else run.Tail.RemoveAt(i);
            }
        }

        /// <summary>Before the lines go over to a new traffic: the track under moving vehicles, from where each is now, for their routes lose what is behind them.</summary>
        void NoteTailsOfMoving()
        {
            if (m_Sim == null) return;
            foreach (KeyValuePair<int, (Line line, Run run)> moving in m_ByAgent)
            {
                if (!HoldsTrack(moving.Value.line) || moving.Key >= m_Sim.Agents.Count) continue;
                TrafficAgent agent = m_Sim.Agents[moving.Key];
                if (agent.Finished || !agent.Spawned || agent.Route == null) continue;
                NoteTail(moving.Value.run, agent, agent.Step, m_Sim.CurrentDistance(agent));
            }
        }

        /// <summary>After the lines are built again: a vehicle holds the track under its tail as before, where no other has taken it meanwhile.</summary>
        void HoldTail(Run run)
        {
            run.Tail.RemoveAll(x => BlockHeld(x.block, run));
            TrafficAgent agent = MovingAgent(run);
            float ran = agent != null ? RanMetres(agent) : 0f; // noted from where it was; its route on the new traffic may begin before that
            var blocks = new List<long>();
            for (int i = 0; i < run.Tail.Count; i++)
            {
                (long block, float metres) = run.Tail[i];
                run.Tail[i] = (block, metres + ran);
                blocks.Add(block);
            }

            Hold(run, blocks);
        }

        /// <summary>
        /// Metres of track a train has to wait on at the end of <paramref name="lane"/> of its route, short of a
        /// single track ahead: back to the single track it comes off, or no limit when there is none behind.
        /// </summary>
        float RoomToWait(Route route, int lane)
        {
            TrafficNetwork network = m_Sim.Network;
            int at = route.Steps.FindLastIndex(s => s.Traversable == lane);
            float room = -HoldShortMetres;
            for (int i = at; i > 0; i--)
            {
                int t = route.Steps[i].Traversable;
                if (!network.IsTurnTraversable(t) && m_Sections.Contains(BlockOf(network.Lanes[t]))) return room;
                room += network.LengthOf(t);
            }

            return at > 0 && m_Sections.Contains(BlockOf(network.Lanes[route.Steps[0].Traversable])) ? room : float.MaxValue;
        }

        /// <summary>Where the leg a vehicle is on ends (#1309), from its trip: lane numbers change with the roads, and its trip carries its end across.</summary>
        static void FindLegEnd(Run run, TrafficAgent agent)
        {
            run.NextLane = agent.EndLane;
            run.NextDistance = agent.EndDistance;
        }

        /// <summary>Writes each vehicle's rest, the trip that brought it and the track under its tail, the last of the runs' block.</summary>
        void WriteStanding(System.IO.BinaryWriter b)
        {
            foreach (Line line in m_Lines)
            {
                foreach (Run run in line.Runs)
                {
                    b.Write(run.RestedTick);
                    b.Write(run.CameBy);
                    b.Write(run.Tail.Count);
                    foreach ((long block, float metres) in run.Tail)
                    {
                        b.Write(block);
                        b.Write(metres);
                    }
                }
            }
        }

        /// <summary>Reads what <see cref="WriteStanding"/> wrote into the saved vehicles; without it, a vehicle's rest is over when it was due to leave.</summary>
        static void ReadStanding(System.IO.BinaryReader b, SavedRuns saved, bool written)
        {
            foreach (SavedLine line in saved.Lines)
            {
                foreach ((Run run, bool _, long _, long _) in line.Runs)
                {
                    run.RestedTick = run.ReadyTick;
                    if (!written) continue;
                    run.RestedTick = b.ReadUInt64();
                    run.CameBy = b.ReadInt32();
                    int count = BoundedRead.Count(b, 12, what: "the track under a train's tail");
                    for (int i = 0; i < count; i++)
                    {
                        long block = b.ReadInt64();
                        run.Tail.Add((block, b.ReadSingle()));
                    }
                }
            }
        }
    }
}
