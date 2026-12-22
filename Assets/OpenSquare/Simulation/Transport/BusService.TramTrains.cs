using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Tram-trains under the railway's signals (#1278; docs/TRANSIT.md "Tram-trains and railway blocks"): on
    /// commuter and main-line track a tram-train holds the blocks it runs on as a train does, so trains and
    /// tram-trains on the same track are kept apart. Setting off from a stop on the railway it goes through
    /// <see cref="TrainLeg"/>, for the railway up to the street or its stop. Coming from the street it asks
    /// for them within <see cref="TramSignals.DetectorMetres"/> of the signal before the railway
    /// (<see cref="TramTrainWay.WaitBefore"/>) and is held there (<see cref="TrafficSim.SetVehicleHeld"/>)
    /// until it has them all, in the order of everyone waiting (<see cref="Yields"/>). It lets each block go
    /// as its tail clears it, the last one in the street. On light-rail track trams run on sight, as before.
    /// The blocks and the wait are saved with the runs; who is held is found again from them.
    /// </summary>
    public sealed partial class BusService
    {
        readonly TramTrainWay m_TramWay = new TramTrainWay();

        /// <summary>Whether a line's trams run on commuter and main-line track: a line of tram-trains.</summary>
        static bool RunsOnRailway(Line line) => line.Travel == TravelMode.Tram && line.Type?.Spec != null && line.Type.Spec.TramTrain;

        /// <summary>A turn off main-line track.</summary>
        bool AlongMainLine(Turn turn) => TrafficSim.IsMainLine(m_Sim.Network.Lanes[turn.FromLane]);

        /// <summary>A turn from the street (or light-rail track) onto the main line.</summary>
        bool OntoMainLine(Turn turn) => !AlongMainLine(turn) && TrafficSim.IsMainLine(m_Sim.Network.Lanes[turn.ToLane]);

        /// <summary>Whether a vehicle of this line setting off from <paramref name="lane"/> needs the railway's blocks: every train, a tram-train on the main line.</summary>
        bool NeedsBlocks(Line line, int lane) =>
            line.Travel == TravelMode.Train || (RunsOnRailway(line) && lane >= 0 && TrafficSim.IsMainLine(m_Sim.Network.Lanes[lane]));

        /// <summary>Lays a tram-train's route out by blocks in <see cref="m_TramWay"/>: its steps have the route's numbers.</summary>
        void LayOutWay(Route route)
        {
            TrafficNetwork network = m_Sim.Network;
            m_TramWay.Clear();
            foreach (RouteStep step in route.Steps)
            {
                if (network.IsTurnTraversable(step.Traversable))
                {
                    m_TramWay.Add(TramTrainWay.Turn);
                    continue;
                }

                Lane lane = network.Lanes[step.Traversable];
                if (TrafficSim.IsMainLine(lane)) m_TramWay.Add(BlockOf(lane));
                else m_TramWay.Add(TramTrainWay.Street, m_Sim.SingleTrackSections.SectionOfLane(lane.Id));
            }
        }

        /// <summary>
        /// The blocks a leg of <paramref name="line"/> claims as it sets off: a train's all along its route, a
        /// tram-train's of the railway it stands on up to the street (<paramref name="leaves"/>: it gets there
        /// within the leg).
        /// </summary>
        List<long> BlocksOn(Line line, Route route, out bool leaves)
        {
            leaves = false;
            if (line.Travel == TravelMode.Train) return BlocksOn(route);
            LayOutWay(route);
            if (!m_TramWay.OnRailway(0) || !m_TramWay.NextStretch(0, out int first, out int last))
            {
                leaves = true;
                return new List<long>();
            }

            leaves = m_TramWay.Leaves(last);
            return m_TramWay.Blocks(first, last);
        }

        /// <summary>Whether a stop at <paramref name="endLane"/> is on the last block of a tram-train's stretch of railway, not in the street beyond.</summary>
        bool StopsOn(List<long> way, int endLane)
        {
            if (way.Count == 0 || endLane < 0) return false;
            Lane lane = m_Sim.Network.Lanes[endLane];
            return TrafficSim.IsMainLine(lane) && BlockOf(lane) == way[way.Count - 1];
        }

        /// <summary>
        /// After the lines are built again, before any train claims more: a tram-train standing on the railway holds
        /// its platform, one running the track under its length, and both what they had claimed beyond. The rest
        /// of its way is seen to by <see cref="KeepTramTrains"/>.
        /// </summary>
        void HoldAfresh(Run run)
        {
            TrafficNetwork network = m_Sim.Network;
            var under = new List<long>();
            bool onRailway;
            TrafficAgent agent = MovingAgent(run);
            if (agent == null)
            {
                onRailway = run.Agent < 0 && run.Lane >= 0 && TrafficSim.IsMainLine(network.Lanes[run.Lane]);
                if (onRailway) under.Add(BlockOf(network.Lanes[run.Lane]));
            }
            else
            {
                int step = agent.Spawned ? agent.Step : 0;
                LayOutWay(agent.Route);
                onRailway = m_TramWay.OnRailway(step) || (network.IsTurnTraversable(agent.Route.Steps[step].Traversable) && m_TramWay.OnRailway(step + 1));
                float behind = agent.Profile.Length - (agent.Spawned ? m_Sim.CurrentDistance(agent) : agent.Route.StartOffset);
                for (int i = step - 1; i >= 0 && behind > 0f; i--)
                {
                    int t = agent.Route.Steps[i].Traversable;
                    if (m_TramWay.OnRailway(i)) under.Add(BlockOf(network.Lanes[t]));
                    behind -= network.LengthOf(t);
                }
            }

            Hold(run, under);
            HoldTail(run);
            if (!onRailway && !InTramSection(run, agent))
            {
                run.Onward.Clear(); // in the street: it asks for the railway again
                return;
            }

            run.Onward.RemoveAll(b => BlockHeld(b, run));
            Hold(run, run.Onward);
        }

        /// <summary>
        /// Every tram-train, in line then run order. Without <paramref name="ask"/> (after a load or an edit) those
        /// without their blocks are held, and nothing new is asked for, so a loaded game goes on as the saved one.
        /// </summary>
        void KeepTramTrains(ulong tick, bool ask)
        {
            if (m_Sim == null) return;
            foreach (Line line in m_Lines)
            {
                if (!RunsOnRailway(line)) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.Agent >= 0)
                    {
                        KeepTramTrain(line, run, tick, ask);
                    }
                    else if (!ask && run.Lane >= 0 && TrafficSim.IsMainLine(m_Sim.Network.Lanes[run.Lane]))
                    {
                        Hold(run, new List<long> { BlockOf(m_Sim.Network.Lanes[run.Lane]) }); // at its platform, from a save from before tram-trains held blocks
                    }
                }
            }
        }

        /// <summary>One tram-train on its way: holds what it runs on, and asks for the next stretch of railway or is held before it.</summary>
        void KeepTramTrain(Line line, Run run, ulong tick, bool ask)
        {
            TrafficAgent agent = MovingAgent(run);
            if (agent == null) return;
            TrafficNetwork network = m_Sim.Network;
            LayOutWay(agent.Route);
            int step = agent.Spawned ? agent.Step : 0;
            int from = step;

            // On the railway, on the turn onto it, or let through to it: that stretch is its own. It has the blocks
            // already, but for a save from before tram-trains held any, or track rebuilt round it.
            bool onTurn = network.IsTurnTraversable(agent.Route.Steps[step].Traversable);
            if (m_TramWay.OnRailway(step) || (onTurn && m_TramWay.OnRailway(step + 1)) || (!onTurn && agent.Spawned && agent.Granted && m_TramWay.OnRailway(step + 2)))
            {
                m_TramWay.NextStretch(step, out int now, out int until);
                List<long> mine = m_TramWay.Blocks(now, until);
                if (!mine.TrueForAll(run.Blocks.Contains)) Hold(run, mine);
                run.Onward.RemoveAll(mine.Contains); // claimed before its last stop in the street (#1310): now its leg's
                from = until + 1;
            }

            if (!m_TramWay.NextStretch(from, out int first, out int last))
            {
                if (!HeldForRailwayPastStop(line, run, agent, step, tick, ask)) m_Sim.SetVehicleHeld(run.Agent, -1);
                return;
            }

            List<long> way = m_TramWay.Blocks(first, last);
            int wait = m_TramWay.WaitBefore(first, step);
            if (wait < 0 || way.TrueForAll(run.Blocks.Contains))
            {
                m_Sim.SetVehicleHeld(run.Agent, -1);
                return;
            }

            m_Sim.SetVehicleHeld(run.Agent, network.TurnOf(agent.Route.Steps[wait].Traversable));
            if (!ask || tick < run.ReadyTick || MetresTo(agent, step, wait) > TramSignals.DetectorMetres) return;

            int toIndex = run.FromDepot || run.At < 0 ? 0 : (run.At + 1) % line.Round.Count;
            int endLane = m_TramWay.Leaves(last) ? -1 : agent.Route.Steps[last].Traversable;
            List<long> claim = ClaimFor(line, way, endLane, agent.Route.EndOffset, toIndex, line.Profile, out List<long> onward, out _);
            ClaimRailway(line, run, claim, onward, tick);
        }

        /// <summary>A tram-train at a signal in the street takes the railway it asks for and goes, or waits its turn and asks again shortly. Whether it goes.</summary>
        bool ClaimRailway(Line line, Run run, List<long> claim, List<long> onward, ulong tick)
        {
            if (Free(claim, run) && !Yields(line, run, claim, tick))
            {
                Hold(run, claim);
                run.Onward.Clear();
                run.Onward.AddRange(onward);
                run.WaitingSince = NotWaiting;
                run.Wants.Clear();
                m_Sim.SetVehicleHeld(run.Agent, -1);
                return true;
            }

            if (run.WaitingSince == NotWaiting) run.WaitingSince = tick;
            run.Wants.Clear();
            run.Wants.AddRange(claim);
            run.ReadyTick = tick + (ulong)BlockWaitTicks;
            return false;
        }

        /// <summary>Whether a tram-train stands or runs in a single-track tram section of the street.</summary>
        bool InTramSection(Run run, TrafficAgent agent)
        {
            int lane = run.Agent < 0 ? run.Lane : -1;
            if (agent != null && agent.Spawned)
            {
                int t = agent.CurrentStep.Traversable;
                lane = m_Sim.Network.IsTurnTraversable(t) ? m_Sim.Network.Turns[m_Sim.Network.TurnOf(t)].ToLane : t;
            }

            return m_Sim.SingleTrackSections.SectionOfLane(lane) >= 0;
        }

        /// <summary>Trams whose stop in a single-track section leads to no railway before others can pass: their trip and its end lane. Worked out from the tracks, so not saved.</summary>
        readonly Dictionary<int, int> m_NoRailwayPast = new Dictionary<int, int>();

        /// <summary>
        /// A tram-train whose leg ends at a stop inside a single-track section that leads on to the railway
        /// (#1310): it is let into the section only with the railway beyond it claimed too, as a train that stops
        /// in single track is (<see cref="ClaimFor"/>). Otherwise it would stand there waiting for the railway
        /// while the tram on it waits for the section. Whether it is held before the section.
        /// </summary>
        bool HeldForRailwayPastStop(Line line, Run run, TrafficAgent agent, int step, ulong tick, bool ask)
        {
            int wait = m_TramWay.WaitBeforeEndSection(step);
            if (wait < 0 || run.Onward.Count > 0 || (agent.Spawned && agent.Granted && wait == step + 1)) return false;
            if (MetresTo(agent, step, wait) > TramSignals.DetectorMetres) return false; // not at the signal yet
            int turn = m_Sim.Network.TurnOf(agent.Route.Steps[wait].Traversable);
            if (ask && tick < run.ReadyTick && m_Sim.VehicleHeldAt(run.Agent) == turn) return true; // asked a moment ago
            if (m_NoRailwayPast.TryGetValue(run.Agent, out int end) && end == agent.EndLane) return false;
            List<long> claim = RailwayPastStop(line, run, agent);
            if (claim == null)
            {
                m_NoRailwayPast[run.Agent] = agent.EndLane;
                return false;
            }

            m_Sim.SetVehicleHeld(run.Agent, turn);
            return !ask || tick < run.ReadyTick || !ClaimRailway(line, run, claim, claim, tick);
        }

        /// <summary>
        /// The railway a tram-train needs after the stop it is going to, when the line's way on from there comes to
        /// it on single track all the way, past any other stops in it: the blocks it would claim there
        /// (<see cref="ClaimFor"/>). Null when trams can pass before it, or it does not go to the railway.
        /// </summary>
        List<long> RailwayPastStop(Line line, Run run, TrafficAgent agent)
        {
            int at = run.FromDepot || run.At < 0 ? 0 : (run.At + 1) % line.Round.Count;
            int lane = agent.EndLane;
            float along = agent.EndDistance;
            for (int legs = 0; legs < line.Round.Count; legs++)
            {
                int next = (at + 1) % line.Round.Count;
                Point to = line.Round[next];
                if (!to.Reachable) return null;
                if (ReverseHere(line, at)) CrossOver(line, line.Round[at], to, ref lane, ref along);
                Route route = Best(line.Travel, line.Profile, lane, along, to, out int endLane, out float endAlong);
                if (route == null) return null;
                LayOutWay(route);
                bool railway = m_TramWay.NextStretch(0, out int first, out int last);
                for (int i = 0; i < (railway ? first : route.Steps.Count); i++)
                {
                    if (!m_Sim.Network.IsTurnTraversable(route.Steps[i].Traversable) && m_TramWay.SectionOf(i) < 0) return null;
                }

                if (railway)
                {
                    int stopsOn = m_TramWay.Leaves(last) ? -1 : route.Steps[last].Traversable;
                    return ClaimFor(line, m_TramWay.Blocks(first, last), stopsOn, route.EndOffset, next, line.Profile, out _, out _);
                }

                lane = endLane;
                along = endAlong;
                at = next;
            }

            return null;
        }

        /// <summary>Metres from a vehicle's front to the start of step <paramref name="to"/> of its route.</summary>
        float MetresTo(TrafficAgent agent, int step, int to)
        {
            float metres = -(agent.Spawned ? m_Sim.CurrentDistance(agent) : agent.Route.StartOffset);
            for (int i = step; i < to; i++) metres += m_Sim.Network.LengthOf(agent.Route.Steps[i].Traversable);
            return metres;
        }
    }
}
