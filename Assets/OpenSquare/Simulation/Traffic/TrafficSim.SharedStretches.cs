using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Lanes that run on one path past a tram stop (#1286, <see cref="SharedStretch"/>): a boarding cape's
    /// cars over the tram track beside it, or the cars of a lane an island takes over the next one. Each keeps
    /// its own lane and queue (so lane numbers, routes and saves stay as they are); on the shared stretch the
    /// vehicles of all its lanes go one behind the other:
    /// <list type="bullet">
    /// <item>On it, a vehicle follows the nearest one ahead in any of the lanes, until that one's tail is off it.</item>
    /// <item>Coming up to it, a vehicle lets in those that go first (<see cref="GoesFirst"/>): one that could
    /// hardly stop, then a tram about to arrive, then the nearer, so two streams zip together. It stops at the
    /// start of the stretch while one that goes first is beside it.</item>
    /// <item>Nobody changes lanes on it, nor sets off into one who is there. Only a bus coming off the tram track it called
    /// on (#1558) joins a lane of it with its tail still beside it, once its front is past and the stretch is clear there
    /// (<see cref="JoinsPast"/>); while it stands at the end of the track waiting to, those coming up to the stretch wait
    /// at its start (<see cref="BusComesOff"/>). Where the street runs on long enough after the stretch it changes there as anybody does.</item>
    /// </list>
    /// It binds car following and the hard limit under it (<see cref="KeepClear"/>), for vehicles moved every
    /// tick (detailed lanes), and only in the managed step, as stop holds do. Vehicles moved by events, away
    /// from every view, keep to their own lane's queue; they wait behind a standing tram all the same.
    /// Worked out from the vehicles as they are: nothing is saved.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>A tram this near in time to the stretch goes before the cars, seconds.</summary>
        const float TramFirstSeconds = 4f;

        /// <summary>One stopped this far short of the stretch is not coming, metres; one that has not moved for this long does not count, seconds.</summary>
        const float SharedLineReach = 3f, SharedPatienceSeconds = 5f;

        /// <summary>How far past a stretch a vehicle's tail is looked for (longer than any tram or lorry), metres.</summary>
        const float SharedTail = 80f;

        /// <summary>The stretches each lane takes part in, and its place in each; null without any.</summary>
        Dictionary<int, List<(SharedStretch stretch, int place)>> m_Shared;

        /// <summary>The same as a flag for each traversable, for the car table (TrafficSim.Cars.cs).</summary>
        bool[] m_IsShared;

        /// <summary>For a stretch with one, the tram track buses use beside one of its lanes (#1558), not itself part of it, and that lane's place in the stretch; null without any.</summary>
        Dictionary<SharedStretch, (int track, int place)> m_BusTrackBeside;

        void FindSharedStretches()
        {
            m_Shared = null;
            m_IsShared = null;
            m_BusTrackBeside = null;
            foreach (SharedStretch s in m_Network.SharedStretches)
            {
                m_Shared ??= new Dictionary<int, List<(SharedStretch, int)>>();
                m_IsShared ??= new bool[m_Queues.Length];
                for (int k = 0; k < s.Lanes.Length; k++)
                {
                    if (!m_Shared.TryGetValue(s.Lanes[k], out List<(SharedStretch stretch, int place)> list)) m_Shared[s.Lanes[k]] = list = new List<(SharedStretch, int)>();
                    list.Add((s, k));
                    m_IsShared[s.Lanes[k]] = true;
                    Lane lane = m_Network.Lanes[s.Lanes[k]];
                    foreach (int beside in new[] { lane.LeftLane, lane.RightLane })
                    {
                        if (beside < 0 || !m_Network.Lanes[beside].TakesBuses || System.Array.IndexOf(s.Lanes, beside) >= 0) continue;
                        m_BusTrackBeside ??= new Dictionary<SharedStretch, (int track, int place)>();
                        m_BusTrackBeside[s] = (beside, k);
                    }
                }
            }

            if (m_Shared == null) return;
            foreach (List<(SharedStretch stretch, int place)> list in m_Shared.Values)
            {
                list.Sort((a, b) => a.stretch.From[a.place].CompareTo(b.stretch.From[b.place]));
            }
        }

        /// <summary>Whether a lane shares a stretch of road with another past a tram stop.</summary>
        public bool OnSharedStretch(int lane) => IsShared(lane);

        bool IsShared(int trav) => m_IsShared != null && trav >= 0 && m_IsShared[trav];

        /// <summary>A place on one of a stretch's lanes as metres from the stretch's start, the same for all its lanes; below 0 before it.</summary>
        static float OnStretch(SharedStretch s, int place, float distance)
        {
            float from = s.From[place], to = s.To[place];
            if (distance <= from) return distance - from;
            float length = StretchLength(s);
            return distance >= to ? length + distance - to : (distance - from) * length / math.max(to - from, 0.01f);
        }

        static float StretchLength(SharedStretch s) => s.To[0] - s.From[0];

        /// <summary>
        /// Bumper gap, speed and whether it is a vehicle (else a line to stop at, its gap to the bumper) for the nearest
        /// thing ahead of a vehicle on a stretch its lanes share, on its lane or within two steps. Infinity when none binds it.
        /// </summary>
        (float gap, float speed, bool vehicle) SharedGap(TrafficAgent agent, int trav)
        {
            (float gap, float speed, bool vehicle) best = (float.PositiveInfinity, 0f, false);
            float ahead = -agent.Distance; // from the bumper to the start of the lane looked at
            for (int step = agent.Step; step < agent.Route.Steps.Count && step <= agent.Step + 2; step++)
            {
                int lane = step == agent.Step ? trav : agent.Route.Steps[step].Traversable;
                if (IsShared(lane))
                {
                    foreach ((SharedStretch s, int place) in m_Shared[lane])
                    {
                        if (-ahead >= s.To[place]) continue; // past it
                        if (step == agent.Route.Steps.Count - 1 && agent.Route.EndOffset < s.From[place]) break; // not going there
                        (float gap, float speed, bool vehicle) found = AheadOnStretch(agent, s, place, OnStretch(s, place, -ahead));
                        if (found.gap < best.gap) best = found;
                    }
                }

                ahead += LengthOf(lane);
            }

            return best;
        }

        /// <summary>As <see cref="SharedGap"/> for one stretch, the vehicle at <paramref name="x"/> metres from its start.</summary>
        (float gap, float speed, bool vehicle) AheadOnStretch(TrafficAgent agent, SharedStretch s, int place, float x)
        {
            if (x < 0f && !agent.Granted && BusComesOff(s) && SharedRank(agent, x) != 0)
            {
                return (-x, 0f, false); // it lets a bus off the tram track beside it first (#1558); one with its turn already goes on
            }

            float rear = float.PositiveInfinity, speed = 0f;
            bool wait = false;
            for (int k = 0; k < s.Lanes.Length; k++)
            {
                if (k == place) continue;
                int lane = s.Lanes[k];
                LastAhead(agent, s, k, x, ref rear, ref speed);
                if (x >= 0f || wait) continue;

                // Coming up to it: the foremost of the other lane that is not on it yet.
                foreach (int id in m_Queues[lane])
                {
                    TrafficAgent other = m_Agents[id];
                    float o = OnStretch(s, k, CurrentDistance(other));
                    if (o >= 0f) continue;
                    wait = IsComing(other, s, k, o) && GoesFirst(other, o, agent, x);
                    if (wait && rear >= StretchLength(s))
                    {
                        speed = LeaderSpeed(other);
                    }

                    break;
                }
            }

            float length = StretchLength(s);
            if (x >= 0f) return rear < float.PositiveInfinity ? (rear - x, speed, true) : (float.PositiveInfinity, 0f, false);
            if (rear > 0f && rear < length && !wait) return (rear - x, speed, true);
            if (rear <= 0f || wait)
            {
                // Beside it already, or letting it in: no further than the start of the stretch.
                return (-x, math.max(0f, speed), false);
            }

            return (float.PositiveInfinity, 0f, false);
        }

        /// <summary>The nearest tail on a stretch ahead of a vehicle at <paramref name="x"/>, of the vehicles of lane <paramref name="k"/> of it.</summary>
        void LastAhead(TrafficAgent agent, SharedStretch s, int k, float x, ref float rear, ref float speed)
        {
            int lane = s.Lanes[k];
            float length = StretchLength(s), end = LengthOf(lane);
            foreach (int id in m_Queues[lane]) Count(m_Agents[id], 0f, ref rear, ref speed);

            // Those whose front left the lane with their tail still on the stretch: on the turns after it, and the lanes after those.
            if (end - s.To[k] >= SharedTail) return;
            foreach (int turn in m_Network.Lanes[lane].TurnsAtEnd)
            {
                if (m_Network.Turns[turn].FromLane != lane) continue;
                int trav = m_Network.TurnTraversable(turn);
                foreach (int id in m_Queues[trav]) Count(m_Agents[id], end, ref rear, ref speed);
                float gone = end + LengthOf(trav);
                if (gone - s.To[k] >= SharedTail) continue;
                foreach (int id in m_Queues[m_Network.Turns[turn].ToLane])
                {
                    TrafficAgent other = m_Agents[id];
                    if (other.Step > 0 && other.Route.Steps[other.Step - 1].Traversable == trav) Count(other, gone, ref rear, ref speed);
                }
            }

            void Count(TrafficAgent other, float before, ref float nearest, ref float itsSpeed)
            {
                if (other == agent) return;
                float o = OnStretch(s, k, before + CurrentDistance(other));
                if (o < 0f || o < x || o == x && other.Id > agent.Id) return; // not on it, or behind
                float tail = o - other.Profile.Length;
                if (tail >= length || tail >= nearest) return; // off it
                nearest = tail;
                itsSpeed = LeaderSpeed(other);
            }
        }

        /// <summary>Whether a vehicle short of a stretch is on its way onto it: not one that ends its trip, is held, or stands before it.</summary>
        bool IsComing(TrafficAgent other, SharedStretch s, int place, float x)
        {
            if (other.Finished || other.Standing || IsStoppedByIncident(other)) return false;
            if (other.OnLastStep && other.Route.EndOffset < s.From[place]) return false;
            if (IsHeldBefore(other, s.Lanes[place], s.From[place])) return false;
            if (other.CurrentSpeed >= 0.1f) return true;
            return -x <= SharedLineReach && Tick - other.LastProgressTick < (ulong)(SharedPatienceSeconds * SimConstants.TicksPerSecond);
        }

        /// <summary>Whether a vehicle waits short of, or at, a place on its lane for a tram at its stop.</summary>
        bool IsHeldBefore(TrafficAgent other, int lane, float place)
        {
            if (m_StopHolds.Count == 0 || other.Mode != TravelMode.Car && other.Mode != TravelMode.Bus && other.Mode != TravelMode.Bike) return false;
            return m_StopHolds.TryGetValue(lane, out float held) && PlaceHeld(lane, held, CurrentDistance(other)) <= place;
        }

        /// <summary>Of two vehicles coming up to a stretch, whether <paramref name="a"/> goes first: one way round for any two, on every machine.</summary>
        static bool GoesFirst(TrafficAgent a, float xa, TrafficAgent b, float xb)
        {
            int ra = SharedRank(a, xa), rb = SharedRank(b, xb);
            if (ra != rb) return ra < rb;
            if (xa != xb) return xa > xb;
            return a.Id < b.Id;
        }

        /// <summary>0: it would have to brake hard to stop before the stretch; 1: a tram nearly there; 2: the rest.</summary>
        static int SharedRank(TrafficAgent agent, float x)
        {
            float v = agent.CurrentSpeed, left = -x;
            if (v > 0.5f && v * v >= 4f * agent.Profile.Decel * left) return 0;
            return agent.Mode == TravelMode.Tram && left <= TramFirstSeconds * math.max(v, 1f) ? 1 : 2;
        }

        /// <summary>
        /// Whether a vehicle may move across to lane <paramref name="to"/> where it is: not on a stretch, nor with its tail
        /// on one the new lane has no part in (nobody would see it there). A bus coming off a tram track may join a lane of
        /// one the track has no part in, where the street ends too soon after it for its tail to get clear
        /// (<see cref="JoinsPast"/>).
        /// </summary>
        bool MayChangeBeside(TrafficAgent agent, int to)
        {
            int from = agent.CurrentStep.Traversable;
            if (!IsShared(from) && !IsShared(to)) return true;
            float distance = CurrentDistance(agent);
            bool offTrack = LeavesBusTrack(agent, from, to);
            return Clear(from, distance, to) && Clear(to, distance * LengthOf(to) / math.max(LengthOf(from), 0.01f), from);

            bool Clear(int lane, float d, int other)
            {
                if (!IsShared(lane)) return true;
                foreach ((SharedStretch s, int place) in m_Shared[lane])
                {
                    if (d < s.From[place] - CollisionMargin || d - agent.Profile.Length >= s.To[place]) continue;
                    if (d < s.To[place]) return false;
                    if (System.Array.IndexOf(s.Lanes, other) < 0 && !(offTrack && lane == to && JoinsPast(agent, s, place, d))) return false;
                }

                return true;
            }
        }

        /// <summary>A bus with this much more than its length to go after a stretch drives on until its tail is off it, metres (it stops a little short of the line).</summary>
        const float JoinSpare = 2f;

        /// <summary>Whether the lane at <paramref name="place"/> ends too soon after a stretch for a bus beside it to get its tail clear of the stretch before the line.</summary>
        bool EndsTooSoon(TrafficAgent bus, SharedStretch s, int place) => LengthOf(s.Lanes[place]) - s.To[place] < bus.Profile.Length + JoinSpare;

        /// <summary>
        /// Whether a bus coming off a tram track with its front past a stretch, <paramref name="d"/> metres along its lane
        /// <paramref name="place"/>, may join that lane with its tail beside the stretch (#1558): only where the lane is too
        /// short after it for the whole bus, with nobody of the other lanes of the stretch beside it, and those behind it
        /// there able to stop. Those of the lane it joins are looked at as for any change (<see cref="Look"/>).
        /// </summary>
        bool JoinsPast(TrafficAgent bus, SharedStretch s, int place, float d)
        {
            if (!EndsTooSoon(bus, s, place)) return false;
            float tail = OnStretch(s, place, d) - bus.Profile.Length;
            for (int k = 0; k < s.Lanes.Length; k++)
            {
                if (k == place) continue;
                float rear = float.PositiveInfinity, speed = 0f;
                LastAhead(bus, s, k, tail - CollisionMargin, ref rear, ref speed);
                if (rear < float.PositiveInfinity) return false; // on the stretch beside it, its front maybe off it already

                foreach (int id in m_Queues[s.Lanes[k]])
                {
                    TrafficAgent other = m_Agents[id];
                    float o = OnStretch(s, k, CurrentDistance(other));
                    if (o >= tail - CollisionMargin) continue; // past the stretch
                    float gap = tail - o;
                    if (gap < LaneChangeRules.MinSideGap(other.Profile.MinGap, 1f) ||
                        Accel(other, s.Lanes[k], LeaderSpeed(other), gap, bus.CurrentSpeed) < -LaneChangeRules.UrgentDecel)
                    {
                        return false;
                    }

                    break; // the nearest behind; the rest follow it
                }
            }

            return true;
        }

        /// <summary>
        /// Whether a bus stands at the end of the tram track beside a stretch, waiting to come off it into one of its lanes
        /// (#1558) with its tail beside it (<see cref="JoinsPast"/>): nobody new then comes onto the stretch until it has.
        /// A stretch further back on the street has no part in its change, and holds nobody. From the vehicles as they are, so nothing is saved.
        /// </summary>
        bool BusComesOff(SharedStretch s)
        {
            if (m_BusTrackBeside == null || !m_BusTrackBeside.TryGetValue(s, out (int track, int place) beside)) return false;
            List<int> queue = m_Queues[beside.track];
            if (queue.Count == 0) return false;
            TrafficAgent bus = m_Agents[queue[0]];
            return bus.Mode == TravelMode.Bus && bus.StoppedSince != ulong.MaxValue && EndsTooSoon(bus, s, beside.place) && LaneChangeTarget(bus) >= 0;
        }

        /// <summary>Whether a vehicle may appear with its front <paramref name="d"/> metres along a lane: nobody of the other lanes of a stretch there, nor a tram standing at its stop.</summary>
        bool ClearOnStretch(TrafficAgent agent, int lane, float d)
        {
            if (!IsShared(lane)) return true;
            foreach ((SharedStretch s, int place) in m_Shared[lane])
            {
                float x = OnStretch(s, place, d), rear = x - agent.Profile.Length, length = StretchLength(s);
                if (x < 0f || rear >= length) continue;
                // (A bus setting off from the berth ahead of the tram is past it: BusService lets nobody behind go first, #1568.)
                if (agent.Mode != TravelMode.Tram && agent.Mode != TravelMode.Bus && m_StopHolds.TryGetValue(lane, out float held) && d > held) return false;
                for (int k = 0; k < s.Lanes.Length; k++)
                {
                    if (k == place) continue;
                    foreach (int id in m_Queues[s.Lanes[k]])
                    {
                        TrafficAgent other = m_Agents[id];
                        float o = OnStretch(s, k, CurrentDistance(other));
                        if (o >= 0f && o > rear - CollisionMargin && o - other.Profile.Length < math.min(x, length) + CollisionMargin) return false;
                    }
                }
            }

            return true;
        }

        /// <summary>For tests: how many metres the vehicles of two lanes of a stretch overlap on it at the worst; 0 for none.</summary>
        public float OverlapOnStretches()
        {
            float worst = 0f;
            foreach (SharedStretch s in m_Network.SharedStretches)
            {
                float length = StretchLength(s);
                var spans = new List<(int lane, float tail, float front)>();
                for (int k = 0; k < s.Lanes.Length; k++)
                {
                    foreach (int id in m_Queues[s.Lanes[k]])
                    {
                        float front = OnStretch(s, k, CurrentDistance(m_Agents[id]));
                        float tail = math.max(0f, front - m_Agents[id].Profile.Length);
                        front = math.min(front, length);
                        if (front <= tail) continue;
                        foreach ((int lane, float t, float f) in spans)
                        {
                            if (lane != k) worst = math.max(worst, math.min(front, f) - math.max(tail, t));
                        }

                        spans.Add((k, tail, front));
                    }
                }
            }

            return worst;
        }
    }
}
