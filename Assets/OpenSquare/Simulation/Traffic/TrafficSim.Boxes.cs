using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Queues over junctions, and the paint that stops them (issue #1406, docs/ROADS.md "Road markings").
    /// <para>Where the way out of a junction is full, a road vehicle drives into the junction all the same and stands
    /// there until there is room, in the way of whoever crosses: as drivers do. Over a junction with a painted box it
    /// waits before the junction instead, as it does at roundabouts, over tracks, and for a turn nothing else crosses.
    /// One vehicle at a time stands before a full lane.</para>
    /// <para>A stretch of lane kept clear holds nobody: a vehicle that would come to stand on it waits before it, behind
    /// others or for its turn (TrafficSim.StopLines.cs), and the lane takes that much less.</para>
    /// <para>The boxes and stretches come from the painted roads (<c>TrafficSystem.Paint.cs</c>) after each change and
    /// are not saved with the traffic. Who stands on a turn follows from the vehicles as saved.</para>
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>Whether queues may block junctions without a box. False: every junction is kept clear, as if each had one.</summary>
        public bool QueuesBlockJunctions { get; set; } = true;

        /// <summary>By intersection, whether a box is painted over it; null for none anywhere.</summary>
        bool[] m_Boxes;

        /// <summary>The stretches kept clear on each lane, metres along it, in order; null for none anywhere.</summary>
        Dictionary<int, List<float2>> m_ClearStretches;

        /// <summary>Vehicles moved by events that stand on a turn until the lane after it has room, by id. Worked out from the agents after a load or a road edit.</summary>
        SortedSet<int> m_OnTurns;

        readonly List<int> m_OnTurnsScratch = new();

        /// <summary>Which junctions have a painted box.</summary>
        public void SetBoxes(IEnumerable<int> intersections)
        {
            m_Boxes = null;
            foreach (int i in intersections)
            {
                if (i < 0 || i >= m_Network.Intersections.Count) continue;
                m_Boxes ??= new bool[m_Network.Intersections.Count];
                m_Boxes[i] = true;
            }
        }

        public bool HasBox(int intersection) => m_Boxes != null && intersection >= 0 && intersection < m_Boxes.Length && m_Boxes[intersection];

        /// <summary>The stretches kept clear, metres along each lane.</summary>
        public void SetClearStretches(IEnumerable<(int lane, float from, float to)> stretches)
        {
            m_ClearStretches = null;
            foreach ((int lane, float from, float to) in stretches)
            {
                if (lane < 0 || lane >= m_LaneCount) continue;
                float a = math.clamp(from, 0f, LengthOf(lane)), b = math.clamp(to, 0f, LengthOf(lane));
                if (b - a < 0.5f) continue;
                m_ClearStretches ??= new Dictionary<int, List<float2>>();
                if (!m_ClearStretches.TryGetValue(lane, out List<float2> there)) m_ClearStretches[lane] = there = new List<float2>();
                there.Add(new float2(a, b));
            }

            if (m_ClearStretches == null) return;
            foreach (List<float2> there in m_ClearStretches.Values)
            {
                there.Sort((x, y) => x.x != y.x ? x.x.CompareTo(y.x) : x.y.CompareTo(y.y));
                for (int i = there.Count - 1; i > 0; i--)
                {
                    if (there[i].x > there[i - 1].y) continue;
                    there[i - 1] = new float2(there[i - 1].x, math.max(there[i - 1].y, there[i].y)); // painted twice over
                    there.RemoveAt(i);
                }
            }
        }

        /// <summary>Whether a traversable is a lane with a stretch kept clear (-1 is none).</summary>
        bool HasClearStretch(int traversable) => m_ClearStretches != null && traversable >= 0 && m_ClearStretches.ContainsKey(traversable);

        /// <summary>The metres of a lane vehicles may stand on: up to its line (#1625), less the stretches kept clear before it.</summary>
        float RoomOf(int lane)
        {
            float line = m_Lines[lane], room = line;
            if (m_ClearStretches == null || !m_ClearStretches.TryGetValue(lane, out List<float2> clear)) return room;
            foreach (float2 s in clear) room -= math.max(0f, math.min(s.y, line) - s.x);
            return math.max(0f, room);
        }

        static bool IsRoadVehicle(TravelMode mode) => mode == TravelMode.Car || mode == TravelMode.Bus || mode == TravelMode.Bike;

        /// <summary>Whether a vehicle may go into the junction although the lane after its turn is full, and stand on the turn.</summary>
        bool MayStandOnTurn(TrafficAgent agent, Intersection node, Turn turn)
        {
            if (!QueuesBlockJunctions || !IsRoadVehicle(agent.Mode) || HasBox(node.Id) || node.Control == IntersectionControl.Roundabout || node.RingGivesWay ||
                node.TollCents > 0 || m_Reserved[turn.ToLane] > RoomOf(turn.ToLane) || LineTakesItsPlace(agent, turn.ToLane) || m_TurnUsers[turn.Id] > 0 || m_Queues[m_Network.TurnTraversable(turn.Id)].Count > 0)
            {
                return false;
            }

            // Only where it is in somebody's way: elsewhere waiting before the turn or on it is the same. Never on tracks.
            bool crossed = false;
            foreach (int other in turn.Conflicts)
            {
                Turn t = m_Network.Turns[other];
                if (t.IsWalking) continue;
                if (IsTrackLane(t.FromLane)) return false;
                crossed = true;
            }

            return crossed;
        }

        /// <summary>
        /// Whether the last place of a lane, clear of the junction behind it, went to the line at its other end (#1625): the
        /// vehicle would now stand there with its tail in the junction, so it waits before the junction. Else short streets
        /// between lights and roundabouts, which held it clear when the queue stood at the lane's end, block both.
        /// </summary>
        bool LineTakesItsPlace(TrafficAgent agent, int lane)
        {
            float back = m_Lengths[lane] - m_Lines[lane];
            if (back <= 0f) return false;
            float beyond = m_Reserved[lane] + agent.Profile.Length - RoomOf(lane);
            return beyond > 0f && beyond <= back;
        }

        bool IsTrackLane(int lane)
        {
            LaneKind kind = m_Network.Lanes[lane].Kind;
            return kind == LaneKind.Tram || kind == LaneKind.Rail;
        }

        /// <summary>
        /// Whether a vehicle standing on another turn from the same lane is still in the way at its start: turns from one
        /// lane do not count as crossing, as nobody stood on them before.
        /// </summary>
        bool StartOfTurnTaken(Turn turn)
        {
            if (!QueuesBlockJunctions) return false;
            foreach (int id in m_Network.Intersections[turn.Intersection].Turns)
            {
                if (id == turn.Id) continue;
                Turn other = m_Network.Turns[id];
                if (other.FromLane != turn.FromLane || other.IsWalking || m_TurnUsers[id] == 0) continue;
                List<int> queue = m_Queues[m_Network.TurnTraversable(id)];
                if (queue.Count == 0) continue;
                TrafficAgent last = m_Agents[queue[queue.Count - 1]];
                if (LeaderSpeed(last) < 0.1f && CurrentDistance(last) - last.Profile.Length < 1f) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ vehicles moved by events

        /// <summary>Whether a vehicle moved by events, at the end of its turn, must stand there: the lane after it is full without it.</summary>
        bool StandsOnTurn(TrafficAgent agent)
        {
            if (!agent.IsVehicle || !IsRoadVehicle(agent.Mode)) return false;
            int lane = m_Network.Turns[m_Network.TurnOf(agent.CurrentStep.Traversable)].ToLane;
            float footprint = agent.Profile.Footprint, others = m_Reserved[lane] - footprint;
            return others > 0.01f && RoomOf(lane) - others < footprint - 0.01f;
        }

        void StandOnTurn(TrafficAgent agent)
        {
            FindOnTurns();
            m_OnTurns.Add(agent.Id);
            agent.LastProgressTick = Tick;
        }

        /// <summary>The vehicles moved by events that stand on a turn: only those are queued on one.</summary>
        void FindOnTurns()
        {
            if (m_OnTurns != null) return;
            m_OnTurns = new SortedSet<int>();
            // One with an event to come only catches up with the car that went on (WakeFront): its event puts it here.
            var catchingUp = new HashSet<int>();
            foreach (var item in m_Events.Items)
            {
                if (m_Agents[item.value.agent].EventGeneration == item.value.generation) catchingUp.Add(item.value.agent);
            }

            foreach (int id in m_Active)
            {
                if (!catchingUp.Contains(id) && IsOnTurn(m_Agents[id])) m_OnTurns.Add(id);
            }
        }

        bool IsOnTurn(TrafficAgent agent) =>
            agent.Spawned && !agent.Finished && !agent.Ticked && agent.Queued && agent.IsVehicle && IsTurn(agent.CurrentStep.Traversable) &&
            m_Queues[agent.CurrentStep.Traversable][0] == agent.Id;

        /// <summary>Lets those standing on a turn go on once the lane after it has room, in the order of their numbers.</summary>
        void ClearTurns()
        {
            FindOnTurns();
            if (m_OnTurns.Count == 0) return;
            m_OnTurnsScratch.Clear();
            m_OnTurnsScratch.AddRange(m_OnTurns);
            foreach (int id in m_OnTurnsScratch)
            {
                TrafficAgent agent = m_Agents[id];
                if (IsOnTurn(agent))
                {
                    if (StandsOnTurn(agent)) continue;
                    m_OnTurns.Remove(id);
                    Advance(agent, 0f);
                }
                else
                {
                    m_OnTurns.Remove(id); // into a player's view, or taken off
                }
            }
        }

        // ------------------------------------------------------------------ gridlock

        /// <summary>
        /// The full lane a vehicle at the end of its lane waits for: that of its own turn, or, kept waiting by one
        /// standing in the junction, the lane that one cannot get into. One that gives way to a vehicle which has itself
        /// waited long, as either of those, waits for that vehicle's lane. -1 for none of these.
        /// </summary>
        int FullLaneBefore(TrafficAgent agent)
        {
            if (agent.Waiting == WaitReason.NoRoom) return agent.BlockedLane;
            if (agent.Waiting != WaitReason.Conflict && agent.Waiting != WaitReason.GiveWay || agent.RequestedTurn < 0) return -1;
            int found = -1, by = int.MaxValue;
            Turn turn = m_Network.Turns[agent.RequestedTurn];
            foreach (int id in turn.Conflicts) See(id);
            foreach (int id in m_Network.Intersections[turn.Intersection].Turns)
            {
                if (id != turn.Id && m_Network.Turns[id].FromLane == turn.FromLane) See(id);
            }

            if (found >= 0 || agent.Waiting != WaitReason.GiveWay) return found;
            foreach (int id in m_Waiting[turn.Intersection])
            {
                TrafficAgent other = m_Agents[id];
                if (id >= by || id == agent.Id || !other.IsVehicle || other.RequestedTurn < 0 || !turn.ConflictsWith(other.RequestedTurn)) continue;
                if (other.Waiting != WaitReason.NoRoom && other.Waiting != WaitReason.Conflict || Tick - other.RequestTick < (ulong)GridlockTicks) continue;
                by = id;
                found = other.CurrentStep.Traversable;
            }

            return found;

            void See(int id)
            {
                Turn other = m_Network.Turns[id];
                if (other.IsWalking || id >= by) return; // the lowest number, whatever order a set gives them in
                List<int> queue = m_Queues[m_Network.TurnTraversable(id)];
                if (queue.Count == 0)
                {
                    if (!TailOnTurn(id)) return; // one that stands on the lane after it may still have its tail on the turn
                    queue = m_Queues[other.ToLane];
                }

                if (queue.Count == 0 || LeaderSpeed(m_Agents[queue[queue.Count - 1]]) > 0.1f) return;
                by = id;
                found = other.ToLane;
            }
        }

        // ------------------------------------------------------------------ stretches kept clear

        /// <summary>How hard the vehicle ahead is taken to brake when it joins a queue, m/s².</summary>
        const float QueueBraking = 3f;

        /// <summary>
        /// Bumper gap to the start of a stretch kept clear the agent would come to stand on, as a stop line counts;
        /// infinity when there is none, or room beyond it.
        /// </summary>
        float ClearStretchGap(TrafficAgent agent, int trav)
        {
            if (!IsRoadVehicle(agent.Mode)) return float.PositiveInfinity;
            float ahead = -agent.Distance;
            for (int step = agent.Step; step < agent.Route.Steps.Count && step <= agent.Step + 2; step++)
            {
                int at = step == agent.Step ? trav : agent.Route.Steps[step].Traversable;
                if (!IsTurn(at) && m_ClearStretches.TryGetValue(at, out List<float2> clear))
                {
                    bool here = step == agent.Step, goes = here && agent.Granted;
                    float along = here ? agent.Distance : 0f, place = float.PositiveInfinity;
                    if (!goes && step + 1 < agent.Route.Steps.Count)
                    {
                        // The line it waits at once the ones ahead are gone (#1625).
                        float line = LineOf(agent, at), waits = ClearOf(agent, at, clear, along, line, forTurn: true);
                        if (waits < line) place = waits;
                    }

                    // The vehicle it would stand behind there: the one ahead of it, or the last of a lane it is coming to.
                    List<int> queue = m_Queues[at];
                    int index = here ? QueueIndexOf(agent, at) - 1 : queue.Count - 1;
                    if (index >= 0 && index < queue.Count)
                    {
                        TrafficAgent leader = m_Agents[queue[index]];
                        float speed = LeaderSpeed(leader), stops = speed * speed / (2f * QueueBraking);
                        float back = CurrentDistance(leader) + stops - leader.Profile.Length - agent.Profile.MinGap; // where its front would stand
                        float before = ClearOf(agent, at, clear, along, back, forTurn: false);
                        if (before < back) place = math.min(place, before);
                    }
                    else if (goes)
                    {
                        ahead += LengthOf(at); // first of its lane, with its turn: nothing here stops it; on to the next
                        continue;
                    }

                    return float.IsPositiveInfinity(place) ? place : IdmMath.Plus(ahead + place, agent.Profile.MinGap);
                }

                if (step > agent.Step && m_Queues[at].Count > 0) return float.PositiveInfinity; // stops behind that one first
                ahead += LengthOf(at);
            }

            return float.PositiveInfinity;
        }
    }
}
