using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Where vehicles wait for a junction (issue #1625): at the stop or give-way line painted across their lane
    /// (<see cref="Lane.StopBack"/>, from the function the paint is laid by), not at the lane's end. Everything that asks
    /// how far a vehicle has to go before it must wait asks here: the car following and its Burst job, the requests, the
    /// stop signs, the detectors, the lane changes and the vehicles moved by events.
    /// <para>Lanes without a line keep their end, to the bit. So do trams, trains and people on foot: they have stopping places of their own.</para>
    /// <para>A vehicle longer than a short lane has before its line goes on past the line until its tail is out of the
    /// junction behind it, and no further than the lane.</para>
    /// <para>A stretch kept clear that reaches the line, or lies less than a vehicle before it, is waited for as well:
    /// the first vehicle stands before the stretch, asks for its turn from there, and crosses stretch and line once it may go.</para>
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>By traversable, where its line lies: <see cref="m_Lengths"/> less the lane's <see cref="Lane.StopBack"/>, the very same number without one.</summary>
        readonly float[] m_Lines;

        /// <summary>By traversable, where the last stretch it shares past a tram stop is behind a vehicle's tail (#1286); null without any.</summary>
        float[] m_ClearOfShared;

        /// <summary>Lanes with a line beside a tram track buses change onto (#1558); null without any.</summary>
        bool[] m_BesideBusTrack;

        void FindBesideBusTracks()
        {
            m_BesideBusTrack = null;
            foreach (Lane lane in m_Network.Lanes)
            {
                if (lane.StopBack <= 0f || !Takes(lane.LeftLane) && !Takes(lane.RightLane)) continue;
                m_BesideBusTrack ??= new bool[m_Lengths.Length];
                m_BesideBusTrack[lane.Id] = true;
            }

            bool Takes(int beside) => beside >= 0 && m_Network.Lanes[beside].TakesBuses;
        }

        /// <summary>Whether a traversable is a lane from which a bus may have to go past the line to change onto a tram track.</summary>
        bool IsBesideBusTrack(int traversable) => m_BesideBusTrack != null && traversable >= 0 && m_BesideBusTrack[traversable];

        static void FlattenLines(TrafficNetwork network, float[] lengths, float[] lines)
        {
            for (int t = 0; t < lines.Length; t++)
            {
                float back = t < network.Lanes.Count ? network.Lanes[t].StopBack : 0f;
                lines[t] = back > 0f ? math.max(0f, lengths[t] - back) : lengths[t];
            }
        }

        /// <summary>A vehicle waiting at a line with its tail on a stretch two lanes share would keep the other lane from going: it waits clear of it (from <see cref="FindSharedStretches"/>).</summary>
        void FindClearOfShared()
        {
            m_ClearOfShared = null;
            foreach (SharedStretch s in m_Network.SharedStretches)
            {
                m_ClearOfShared ??= new float[m_Lengths.Length];
                for (int k = 0; k < s.Lanes.Length; k++)
                {
                    m_ClearOfShared[s.Lanes[k]] = math.max(m_ClearOfShared[s.Lanes[k]], s.To[k] + JoinSpare);
                }
            }
        }

        /// <summary>
        /// Where a vehicle waits at the end of a lane, metres along it: at the line, or past it with its tail just clear
        /// of what lies <paramref name="behind"/> on a lane too short for it. The Burst job works it out by this too.
        /// </summary>
        static float LineFor(float line, float length, float vehicle, float behind)
        {
            float needs = (float)(behind + vehicle);
            return line >= needs ? line : needs < length ? needs : length;
        }

        /// <summary>Where this agent waits at the end of a lane, stretches kept clear left aside.</summary>
        float LineOf(TrafficAgent agent, int lane)
        {
            float length = m_Lengths[lane], line = m_Lines[lane];
            if (line == length || !IsRoadVehicle(agent.Mode)) return length;
            return LineFor(line, length, agent.Profile.Length, m_ClearOfShared == null ? 0f : m_ClearOfShared[lane]);
        }

        /// <summary>
        /// Where an agent <paramref name="distance"/> metres along a lane waits until it may go on: its line, or before
        /// a stretch kept clear it would stand on there. It may be past that place already (an older save, a line
        /// moved back): then it stays where it is, and counts as waiting there.
        /// </summary>
        float WaitPlace(TrafficAgent agent, int lane, float distance)
        {
            float line = LineOf(agent, lane);
            if (IsBesideBusTrack(lane) && agent.Mode == TravelMode.Bus && ChangesLaneAfter(agent, lane, line))
            {
                return LengthOf(lane); // the track lets it on only past its boarding, in the lane's last metres (TrafficNetworkBuilder.SetBusTrack): at the line it would wait for ever
            }

            return m_ClearStretches != null && IsRoadVehicle(agent.Mode) && m_ClearStretches.TryGetValue(lane, out List<float2> clear)
                ? ClearOf(agent, lane, clear, distance, line, forTurn: true)
                : line;
        }

        /// <summary>Metres an agent on a lane has to go to where it waits, or to the lane's end once it has its turn; below 0 past it.</summary>
        float ToWaitPlace(TrafficAgent agent, int lane, float distance) =>
            (agent.Granted ? LengthOf(lane) : WaitPlace(agent, lane, distance)) - distance;

        /// <summary>
        /// Whether a vehicle follows one that has its turn and is driving on over the line, but must itself wait there: it then
        /// brakes for the line already. Else it would see the line only once the one ahead has left the lane, with a line
        /// far back too late to stop at it but dead. At a green light it follows on, unless it would come to the line before
        /// the one ahead is off the lane: only then can it ask for its own turn.
        /// </summary>
        bool BrakesForLineBehind(TrafficAgent agent, TrafficAgent leader, int lane)
        {
            if (!leader.Granted || agent.Granted || agent.OnLastStep || IsTurn(lane) || m_Lines[lane] == m_Lengths[lane] || !IsRoadVehicle(agent.Mode)) return false;
            Intersection node = m_Network.Intersections[m_Network.Lanes[lane].To];
            if (IsEmergencyNow(agent.Id)) return false;
            if (node.Control != IntersectionControl.Signal) return true;
            if (LengthOf(lane) - CurrentDistance(leader) > LineOf(agent, lane) - agent.Distance) return true; // at this gap it is at the line first
            (int stage, SignalPhase phase, _) = SignalState(node.Id);
            int turn = NextTurn(agent, lane);
            return phase != SignalPhase.Green || turn < 0 || !node.Signals.Allows(stage, turn, out _);
        }

        /// <summary>
        /// Whether a vehicle waiting before a stretch kept clear would come to the line only after its green and amber, and
        /// so drive on red: it waits for the next green. In the first half of a green it goes whatever the way, and after
        /// three cycles at any time, so nobody waits for ever. Detectors hold a green for one on its way
        /// (<see cref="Detect"/>), up to the longest the stage may last.
        /// </summary>
        bool ComesToTheLineOnRed(TrafficAgent agent, Turn turn, Intersection node, int stage, int ticksLeft)
        {
            SignalPlan plan = node.Signals;
            if (!HasClearStretch(turn.FromLane) || !IsRoadVehicle(agent.Mode) || IsEmergencyNow(agent.Id)) return false;
            float distance = CurrentDistance(agent), line = LineOf(agent, turn.FromLane);
            if (WaitPlace(agent, turn.FromLane, distance) >= line || Tick - agent.RequestTick > 3ul * (ulong)plan.CycleTicks) return false;

            // From its speed to its free speed, then on at that.
            float left = line - distance, v = agent.Ticked ? agent.Speed : 0f, v0 = math.max(FreeSpeed(agent, turn.FromLane), MinGapSpeed), a = agent.Profile.Accel;
            float rise = math.max(0f, (v0 * v0 - v * v) / (2f * a));
            float seconds = left >= rise ? math.max(0f, v0 - v) / a + (left - rise) / v0 : (math.sqrt(v * v + 2f * a * left) - v) / a;
            int needs = (int)(seconds / Dt) - plan.AmberTicks;
            SignalStage now = plan.Stages[stage];
            if (plan.Mode != SignalMode.Actuated) return ticksLeft < math.min(needs, (plan.Mode == SignalMode.FixedTime ? now.GreenTicks : now.MinGreen) / 2);
            return math.max(ticksLeft, m_SignalControl.GreenLeftAtMost(node.Id, Tick, now.MaxGreen)) < math.min(needs, now.MinGreen); // resting on green it has the shortest green left at least
        }

        /// <summary>
        /// The furthest a vehicle that would stand at <paramref name="place"/> may stand without being on a stretch kept clear.
        /// One it is on already does not count. Waiting for its turn (<paramref name="forTurn"/>), neither does one with
        /// no room for the vehicle before it (it would stand in the junction behind for a whole red), nor one before the
        /// place where it can change into the lane of its turn (it could never ask for it).
        /// </summary>
        float ClearOf(TrafficAgent agent, int lane, List<float2> clear, float distance, float place, bool forTurn)
        {
            float length = agent.Profile.Length;
            for (int i = clear.Count - 1; i >= 0; i--)
            {
                float2 s = clear[i];
                if (distance > s.x + 0.5f) break; // on it, or past it
                if (place <= s.x || place - length >= s.y) continue; // stands short of it, or clear beyond it
                if (forTurn && (s.x < length || ChangesLaneAfter(agent, lane, s.x))) continue;
                place = s.x;
            }

            return place;
        }

        /// <summary>
        /// Whether a vehicle entering a roundabout from its line would take the last room on the ring: then nobody on it
        /// could move up, and it would lock solid. So does one from a short link between two roundabouts, which has no line
        /// for its length only (<see cref="Lane.LeavesRingRoom"/>). Other entries that start from the edge of the ring need
        /// no such rule: the gap they wait for leaves room enough (where the ring gives way, <see cref="MayTakeRoomOnTheRing"/> sees to it).
        /// </summary>
        bool WouldFillTheRing(TrafficAgent agent, Intersection node, Turn turn)
        {
            if (node.Control != IntersectionControl.Roundabout || node.RingGivesWay ||
                m_Lines[turn.FromLane] == m_Lengths[turn.FromLane] && !m_Network.Lanes[turn.FromLane].LeavesRingRoom ||
                !IsRoadVehicle(agent.Mode) || !node.MustYield(turn.FromLane) || !IsOnRing(turn.ToLane))
            {
                return false;
            }

            float spare = AgentProfile.Car.Footprint;
            bool empty = true;
            List<int> ring = m_RingScratch;
            ring.Clear();
            ring.Add(turn.ToLane);
            for (int i = 0; i < ring.Count; i++)
            {
                int at = ring[i];
                float taken = m_Reserved[at];
                empty &= taken < 0.01f;
                if (at == turn.ToLane) taken += agent.Profile.Footprint;
                if (RoomOf(at) - taken >= spare || taken < 0.01f) return false; // an empty lane takes one, however short
                foreach (int id in m_Network.Intersections[m_Network.Lanes[at].To].Turns)
                {
                    Turn onward = m_Network.Turns[id];
                    if (onward.FromLane == at && !onward.IsWalking && !ring.Contains(onward.ToLane) && IsOnRing(onward.ToLane)) ring.Add(onward.ToLane);
                }
            }

            return !empty; // one with room for nobody else still takes the first
        }

        /// <summary>Whether a lane is part of a roundabout's ring: it reaches a node of one with priority.</summary>
        bool IsOnRing(int lane)
        {
            Intersection end = m_Network.Intersections[m_Network.Lanes[lane].To];
            return end.Control == IntersectionControl.Roundabout && !end.MustYield(lane);
        }

        /// <summary>Whether the agent has to change lanes on this lane and cannot yet, <paramref name="distance"/> metres along it (a turn pocket opens further on, #563).</summary>
        bool ChangesLaneAfter(TrafficAgent agent, int lane, float distance)
        {
            if (!agent.Spawned || agent.CurrentStep.Traversable != lane) return false;
            int target = LaneChangeTarget(agent);
            if (target < 0) return false;
            int next = m_Network.ChangeToward(lane, target, agent.Mode, agent.Profile.ClassFor(agent.Mode));
            return next >= 0 && !m_Network.ChangeOpenAt(lane, next, distance);
        }
    }
}
