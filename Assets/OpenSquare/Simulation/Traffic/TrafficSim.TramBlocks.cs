using System.Collections.Generic;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Trams held apart on single and gauntlet track (#1259 with #1263; docs/TRANSIT.md "Tram signals"):
    /// the network's single-track sections (<see cref="TrafficNetwork.TramBlocks"/>) are blocks of
    /// <see cref="SingleTrackBlocks"/>. A tram whose next lane is in a section it is not in asks its block
    /// at the junction every tick it waits there, and is not let through the junction (it waits at its
    /// stop line, as at a railway route held at danger, <see cref="WaitReason.Barrier"/>) until the block
    /// lets it in. On the section's track it has passed the signal; once its tail is off the section it
    /// leaves it. A tram whose trip ends at a stop inside a section keeps it: the same tram's next trip
    /// sets off from there and takes the hold over (<see cref="SingleTrackBlocks.Hand"/>), and a tram
    /// found on a section it does not hold (set off there, the track rebuilt round it, an older save)
    /// takes one too (<see cref="SingleTrackBlocks.Occupy"/>), so every tram on a section always holds it.
    /// <para>Light-rail trains hold the same blocks (#1313): trams run on light-rail railway track too (#1111), and
    /// one rule says who is on a single stretch of it, whichever kind asks. Among themselves trains keep to the
    /// railway's blocks as well (<c>BusService.TrainLeg</c>), which they claim before they set off.</para>
    /// <para>Holding works through junction admission, which every machine runs alike: the held tram is a
    /// vehicle waiting at its stop line (car following stops it there, in Burst or not), so no lane
    /// needs leaving to the managed step. Trams in id order, blocks in id order: deterministic. Saved
    /// by <see cref="TramBlocksSaveSection"/>.</para>
    /// </summary>
    public sealed partial class TrafficSim
    {
        readonly SingleTrackBlocks m_TramBlocks = new SingleTrackBlocks();
        readonly List<int> m_TramBlockScratch = new();
        readonly List<(int block, int tram)> m_TramHoldings = new();
        readonly List<int> m_TailSections = new();
        readonly List<float> m_TailLengths = new();
        bool m_TramBlocksDefined;

        /// <summary>The single-track blocks: who holds each and who waits at its signals.</summary>
        public SingleTrackBlocks TramBlocks
        {
            get
            {
                DefineTramBlocks();
                return m_TramBlocks;
            }
        }

        /// <summary>The single-track sections of this traffic's tram track, by lane.</summary>
        public TramBlockMap SingleTrackSections => m_Network.TramBlocks ?? TramBlockMap.None;

        /// <summary>The blocks for this network's sections, once (a new traffic after an edit or a load defines them again).</summary>
        void DefineTramBlocks()
        {
            if (m_TramBlocksDefined) return;
            m_TramBlocksDefined = true;
            SingleTrackSections.DefineIn(m_TramBlocks);
        }

        /// <summary>After a save's blocks are read: those of sections no longer there go, trams inside new ones are found next tick.</summary>
        public void CheckTramBlocks()
        {
            m_TramBlocksDefined = false;
            DefineTramBlocks();
        }

        /// <summary>
        /// After a road edit (<see cref="Rebuild"/>): trams whose trip ended standing on single track (at a stop
        /// there, before their next trip) hold the section their lane is in now, found by its road key. Trams
        /// running are found on their sections at the first tick; those waiting at signals ask again.
        /// </summary>
        void CarryParkedTramsFrom(TrafficSim old, Dictionary<long, int> byKey)
        {
            if (old.m_TramBlocks.Count == 0 || SingleTrackSections.Count == 0) return;
            DefineTramBlocks();
            old.m_TramBlocks.HoldingsInto(m_TramHoldings);
            foreach (var (_, tram) in m_TramHoldings)
            {
                TrafficAgent parked = old.m_Agents.KeptOrNull(tram);
                if (parked == null || !parked.Finished || !parked.Arrived) continue;
                int lane = old.LastLaneOf(parked);
                if (lane < 0 || !byKey.TryGetValue(old.m_Network.Lanes[lane].RoadId, out int now)) continue;
                int section = SingleTrackSections.SectionOfLane(now);
                if (section >= 0 && m_TramBlocks.Has(section))
                {
                    m_TramBlocks.Occupy(section, tram, System.Math.Max(0, m_TramBlocks.EndAt(section, m_Network.Lanes[now].From)));
                }
            }
        }

        List<(int lane, int section, int node)> m_TramBlockSignals;

        /// <summary>
        /// Where the single-track signals stand, worked out once for this network: at the end of every tram
        /// lane with a turn into a section it is not in, that section, and the junction there (one of its ends).
        /// </summary>
        public IReadOnlyList<(int lane, int section, int node)> TramBlockSignals
        {
            get
            {
                if (m_TramBlockSignals != null) return m_TramBlockSignals;
                m_TramBlockSignals = new List<(int lane, int section, int node)>();
                TramBlockMap map = SingleTrackSections;
                if (map.Count == 0) return m_TramBlockSignals;
                foreach (Lane lane in m_Network.Lanes)
                {
                    if (lane.Kind != LaneKind.Tram && lane.Kind != LaneKind.Rail) continue; // trams run on light-rail railway track too (#1111)
                    int from = map.SectionOfLane(lane.Id);
                    int last = -1;
                    foreach (int t in lane.TurnsAtEnd)
                    {
                        Turn turn = m_Network.Turns[t];
                        if (turn.IsWalking) continue;
                        int into = TramBlockRules.Entering(from, map.SectionOfLane(turn.ToLane));
                        if (into < 0 || into == last) continue;
                        last = into;
                        m_TramBlockSignals.Add((lane.Id, into, turn.Intersection));
                    }
                }

                return m_TramBlockSignals;
            }
        }

        /// <summary>The section a step of a route is on: a lane's, or for a turn the section of the lane it goes into.</summary>
        int TramSectionOf(int traversable)
        {
            TramBlockMap map = SingleTrackSections;
            if (traversable < 0) return -1;
            return IsTurn(traversable) ? map.SectionOfLane(m_Network.Turns[m_Network.TurnOf(traversable)].ToLane) : map.SectionOfLane(traversable);
        }

        /// <summary>The section a tram asks to go into at <paramref name="turn"/>, -1 for none.</summary>
        int TramSectionEntered(int turn)
        {
            if (turn < 0) return -1;
            Turn t = m_Network.Turns[turn];
            return TramBlockRules.Entering(SingleTrackSections.SectionOfLane(t.FromLane), SingleTrackSections.SectionOfLane(t.ToLane));
        }

        /// <summary>Whether a tram waits at its junction for the single track beyond (asked in <see cref="CanGo"/>).</summary>
        bool HeldAtTramBlock(TrafficAgent agent, Turn turn)
        {
            if (!KeepsTramBlocks(agent.Mode) || SingleTrackSections.Count == 0) return false;
            int section = TramSectionEntered(turn.Id);
            return section >= 0 && m_TramBlocks.Has(section) && !m_TramBlocks.Holds(section, agent.Id);
        }

        /// <summary>Whether vehicles of a mode hold the single-track blocks: trams, and trains where they share their track (#1313). Only tram and light-rail track has any.</summary>
        static bool KeepsTramBlocks(TravelMode mode) => mode == TravelMode.Tram || mode == TravelMode.Train;

        /// <summary>Whether vehicle <paramref name="id"/> has still to be let into the single-track section <paramref name="turn"/> leads into (#1313).</summary>
        public bool WaitsForTramBlock(int id, Turn turn) => id >= 0 && id < m_Agents.Count && HeldAtTramBlock(m_Agents[id], turn);

        /// <summary>
        /// The same tram sets off again: the single track that trip <paramref name="from"/> kept for it as it stood
        /// goes to trip <paramref name="to"/>, whichever track it leaves on. One that changes ends at a terminus just
        /// past single track leaves on the other track, and would otherwise wait for itself (#1332).
        /// </summary>
        public void HandTramBlocks(int from, int to)
        {
            if (from < 0 || to < 0 || from == to || m_TramBlocks.Count == 0) return;
            m_TramBlocks.BlocksOf(from, m_TramBlockScratch);
            foreach (int block in m_TramBlockScratch)
            {
                if (!m_TramBlocks.Hand(block, from, to)) m_TramBlocks.Leave(block, from);
            }
        }

        /// <summary>
        /// Every tick, before junctions admit: trams on single track keep, pass or leave their blocks; trams
        /// found on a section take a hold of it; trams waiting to go into one ask its block; holds of trams
        /// whose trips ended long ago, or that are forgotten, go.
        /// </summary>
        void FollowTramBlocks()
        {
            if (SingleTrackSections.Count == 0) return;
            DefineTramBlocks();
            if (m_TramBlocks.Count == 0) return;

            foreach (int id in m_Active)
            {
                TrafficAgent agent = m_Agents[id];
                if (!KeepsTramBlocks(agent.Mode) || !agent.Spawned || agent.Finished) continue;
                FollowTram(agent);
            }

            // Holds of trams no longer running: parked too long at a stop inside, or gone.
            m_TramBlocks.HoldingsInto(m_TramHoldings);
            foreach ((int block, int tram) in m_TramHoldings)
            {
                TrafficAgent agent = m_Agents.KeptOrNull(tram);
                if (agent == null || (agent.Finished && TramBlockRules.ParkedTooLong(agent.FinishTick, Tick)))
                {
                    m_TramBlocks.Leave(block, tram);
                }
            }
        }

        /// <summary>One running tram's holds, and its call at a signal.</summary>
        void FollowTram(TrafficAgent agent)
        {
            int id = agent.Id;
            int trav = agent.CurrentStep.Traversable;
            int here = TramSectionOf(trav);
            float along = CurrentDistance(agent);
            int goingInto = agent.RequestedTurn >= 0 ? TramSectionEntered(agent.RequestedTurn) : -1;

            // Its holds: past the signal, or off the section.
            m_TramBlocks.BlocksOf(id, m_TramBlockScratch);
            if (m_TramBlockScratch.Count > 0)
            {
                TailSteps(agent, along);
                foreach (int block in m_TramBlockScratch)
                {
                    bool tail = TramBlockRules.TailWithin(block, here, along, agent.Profile.Length, m_TailSections, m_TailLengths);
                    switch (TramBlockRules.Follow(m_TramBlocks.HasPassed(block, id), here == block, tail, goingInto == block))
                    {
                        case TramBlockRules.Hold.Passed:
                            m_TramBlocks.Passed(block, id);
                            break;
                        case TramBlockRules.Hold.Leave:
                            m_TramBlocks.Leave(block, id);
                            break;
                    }
                }
            }

            // The same tram setting off again from a stop on or by single track takes over its hold; one found on a section without a hold takes one.
            int lane = IsTurn(trav) ? m_Network.Turns[m_Network.TurnOf(trav)].ToLane : trav;
            if (agent.Step == 0 || (here >= 0 && !m_TramBlocks.Holds(here, id)))
            {
                TakeParkedHolds(id, here, lane, agent.Step == 0);
            }

            if (here >= 0 && m_TramBlocks.Has(here) && !m_TramBlocks.Holds(here, id))
            {
                m_TramBlocks.Occupy(here, id, System.Math.Max(0, m_TramBlocks.EndAt(here, m_Network.Lanes[lane].From)));
            }

            if (goingInto < 0 || !m_TramBlocks.Has(goingInto) || m_TramBlocks.Holds(goingInto, id))
            {
                return;
            }

            int junction = m_Network.Turns[agent.RequestedTurn].Intersection;
            if (agent.Granted)
            {
                // Let through the junction without a hold (a save from before the blocks): it is going in.
                m_TramBlocks.Occupy(goingInto, id, System.Math.Max(0, m_TramBlocks.EndAt(goingInto, junction)), passed: false);
                return;
            }

            if (VehicleHeldAt(id) == agent.RequestedTurn)
            {
                return; // it waits here for the railway beyond (#1278): the section stays free for trams coming off it
            }

            m_TramBlocks.RequestAt(goingInto, id, junction, Tick); // at its signal: true lets it in, and junction admission lets it go
        }

        /// <summary>
        /// Holds of trams whose trips ended standing on or by single track, taken over by <paramref name="tram"/>
        /// (the same tram's next trip, from there): one in <paramref name="here"/>, the section it is on, and, on
        /// the first step of its trip, any whose trip ended on <paramref name="lane"/>, where it sets off.
        /// </summary>
        void TakeParkedHolds(int tram, int here, int lane, bool setOff)
        {
            m_TramBlocks.HoldingsInto(m_TramHoldings);
            foreach ((int block, int holder) in m_TramHoldings)
            {
                if (holder == tram || m_TramBlocks.Holds(block, tram)) continue;
                TrafficAgent parked = m_Agents.KeptOrNull(holder);
                if (parked != null && !parked.Finished) continue;
                bool same = block == here || (setOff && parked != null && LastLaneOf(parked) == lane);
                if (same) m_TramBlocks.Hand(block, holder, tram);
            }
        }

        /// <summary>The lane a trip ended on (for a turn, the lane it went into); -1 when it has no route.</summary>
        int LastLaneOf(TrafficAgent agent)
        {
            if (agent.Route == null || agent.Route.Steps.Count == 0) return -1;
            int trav = agent.Route.Steps[System.Math.Clamp(agent.Step, 0, agent.Route.Steps.Count - 1)].Traversable;
            return IsTurn(trav) ? m_Network.Turns[m_Network.TurnOf(trav)].ToLane : trav;
        }

        /// <summary>The sections and lengths of the steps behind an agent <paramref name="along"/> metres into its step, nearest first, as far back as its length reaches.</summary>
        void TailSteps(TrafficAgent agent, float along)
        {
            m_TailSections.Clear();
            m_TailLengths.Clear();
            float covered = along;
            for (int s = System.Math.Min(agent.Step, agent.Route.Steps.Count) - 1; s >= 0 && covered < agent.Profile.Length; s--)
            {
                int t = agent.Route.Steps[s].Traversable;
                float length = LengthOf(t);
                m_TailSections.Add(TramSectionOf(t));
                m_TailLengths.Add(length);
                covered += length;
            }
        }

        /// <summary>
        /// A tram's trip ended (from <see cref="Finish"/>): taken off the line, it gives up every block; arrived
        /// at a stop, it keeps the section it stands in, for its next trip from there, and leaves the others.
        /// </summary>
        void TramTripEnded(TrafficAgent agent)
        {
            if (!KeepsTramBlocks(agent.Mode) || m_TramBlocks.Count == 0) return;
            if (!agent.Arrived || agent.Route == null || agent.Route.Steps.Count == 0)
            {
                m_TramBlocks.Forget(agent.Id);
                return;
            }

            m_TramBlocks.BlocksOf(agent.Id, m_TramBlockScratch);
            if (m_TramBlockScratch.Count == 0) return;
            int step = System.Math.Clamp(agent.Step, 0, agent.Route.Steps.Count - 1);
            int here = TramSectionOf(agent.Route.Steps[step].Traversable);
            TailSteps(agent, agent.Distance);
            foreach (int block in m_TramBlockScratch)
            {
                if (!TramBlockRules.TailWithin(block, here, agent.Distance, agent.Profile.Length, m_TailSections, m_TailLengths))
                {
                    m_TramBlocks.Leave(block, agent.Id);
                }
                else
                {
                    m_TramBlocks.Passed(block, agent.Id); // standing inside: its signal is behind it
                }
            }
        }
    }
}
