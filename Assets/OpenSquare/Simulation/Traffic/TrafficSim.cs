using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

// Queue-based lanes, turn requests, "don't block the box" reservations and the
// event-driven movement mode follow the mechanics of A/B Street
// (https://github.com/a-b-street/abstreet, Apache-2.0). No code was ported;
// see docs/design/TRAFFIC.md.

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>Where agents are moved every tick; everywhere else they move by events.</summary>
    public enum DetailMode : byte
    {
        Everything,
        Nothing,
        Area,

        /// <summary>What the players look at: inside any of their views (<see cref="TrafficSim.Views"/>), sent by their cameras as commands.</summary>
        Views,
    }

    /// <summary>Running totals, for overlays and tests.</summary>
    public sealed class TrafficStats
    {
        public int TripsAdded;
        public int NoRoute;
        public int Spawned;
        public int Arrived;
        public int Reroutes;

        /// <summary>Trips given up after a gridlock: taken off with no retries left, or with no way on from where they were.</summary>
        public int GridlockRemovals;

        /// <summary>Times a trip was taken off in a gridlock and queued to go again later (<see cref="GridlockLog"/>).</summary>
        public int GridlockRetries;
        public int StuckRemovals;

        /// <summary>Lane changes made, and times a vehicle gave up waiting for a gap it needed and took another way (TrafficSim.LaneChanges.cs).</summary>
        public int LaneChanges;
        public int LaneChangeReroutes;

        /// <summary>Agents that found a flooded street ahead and took another way.</summary>
        public int FloodReroutes;

        /// <summary>Trips given up because flooded streets left no way through.</summary>
        public int FloodRemovals;

        /// <summary>Trips dropped because a road edit removed their lane or their only way.</summary>
        public int EditRemovals;
        public int GridlocksFound;
        public double TripSeconds;

        /// <summary>Vehicles that went through a toll barrier or gantry, and what they paid in cents.</summary>
        public int TollsPaid;
        public long TollCents;

        /// <summary>
        /// Trips handed to the summed flows beyond the governed municipality, taken back as
        /// agents at its boundary, and ended out there (TrafficSim.Outside.cs). Arrivals beyond
        /// count in <see cref="Arrived"/> too.
        /// </summary>
        public int HandedOut;
        public int HandedIn;
        public int ArrivedBeyond;

        /// <summary>
        /// Cyclists (issue #174): rides that arrived, and the metres ridden on cycle lanes and
        /// tracks and among cars, counted as each lane is left (<see cref="BikeRules.CycleLaneShare"/>).
        /// </summary>
        public int BikesArrived;
        public double BikeLaneMetres;
        public double BikeMixedMetres;

        /// <summary>
        /// Speed against the limit (#590): at every congestion measure, each road vehicle on a lane
        /// adds its speed over its lane's limit (for it: heavy vehicles at theirs) to the sum and one
        /// to the samples, so the mean is <c>SpeedShareSum / SpeedSamples</c>. Statistics only.
        /// </summary>
        public double SpeedShareSum;
        public long SpeedSamples;
    }

    /// <summary>
    /// Moves vehicles and pedestrians along lanes and through intersections.
    ///
    /// <para><b>One model, two speeds of bookkeeping.</b> Every lane and turn holds an
    /// ordered queue of the vehicles on it, every vehicle reserves room on the lane
    /// it is heading into before it enters a junction, and junctions let agents
    /// through by request. On top of that, each lane or turn is either
    /// <i>detailed</i>, where agents move every tick with car-following
    /// (the Intelligent Driver Model), or <i>coarse</i>, where an agent is only
    /// touched when it reaches the end of its free run (an event), as in A/B
    /// Street. Agents switch mode when they cross into a lane of the other kind,
    /// or when the detail area moves. Both modes share queues, reservations and
    /// junction rules, so trips take about as long either way.</para>
    ///
    /// <para><b>Determinism.</b> The detail area is simulation state, changed only by
    /// a command, never by where the camera happens to be (cameras send their views
    /// as commands, <see cref="SetView"/>); every loop runs in id
    /// order; no clock but the movement tick.</para>
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>A front vehicle asks for its turn within this distance of the line (or its braking distance, if longer).</summary>
        const float RequestDistance = 20f;

        /// <summary>Stop signs: stopped this long at the line before going.</summary>
        static readonly int StopTicks = SimConstants.TicksPerSecond;

        /// <summary>Uncontrolled junctions: after this long, a waiting vehicle stops giving way (breaks four-way stand-offs).</summary>
        static readonly int GiveWayPatienceTicks = 4 * SimConstants.TicksPerSecond;

        /// <summary>
        /// Roundabouts: a vehicle giving way waits while one with priority would reach
        /// the node within this many seconds (critical headway; HCM 2010 gives 4.1 to 5.1 s
        /// for single-lane roundabouts, measured from the vehicle before; this is the time
        /// still to go).
        /// </summary>
        public const float RoundaboutCriticalGap = 3.5f;

        /// <summary>A vehicle moving slower than this counts as moving at it when judging a gap.</summary>
        const float MinGapSpeed = 2f;

        /// <summary>
        /// Crossings where pedestrians have no priority (no markings, or a ruleset without
        /// pedestrian priority): after this long they step out and drivers let them across,
        /// or a steady stream of cars would hold them for ever.
        /// </summary>
        public static readonly int PedestrianPatienceTicks = 60 * SimConstants.TicksPerSecond;

        /// <summary>Roundabouts where entering traffic goes first: an entry waiting this much longer than another gets the next room on the ring.</summary>
        static readonly int EntryTurnTicks = 60 * SimConstants.TicksPerSecond;

        /// <summary>A cycle of full lanes, each front vehicle waiting this long for room, is a gridlock.</summary>
        public static readonly int GridlockTicks = 20 * SimConstants.TicksPerSecond;

        /// <summary>An agent that hasn't moved for this long is removed, whatever the reason.</summary>
        public static readonly int StuckTicks = 10 * 60 * SimConstants.TicksPerSecond;

        static readonly float Dt = SimConstants.TickSeconds;

        readonly TrafficNetwork m_Network;
        readonly Pathfinder m_Pathfinder;
        readonly AgentTable m_Agents = new(); // TrafficSim.Agents.cs
        readonly List<int> m_Active = new();
        readonly List<int> m_Pending = new();
        readonly List<int>[] m_Queues;
        readonly float[] m_Reserved;
        readonly bool[] m_Detailed;
        readonly int[] m_TurnUsers;
        readonly List<int>[] m_Waiting;
        readonly SortedSet<int> m_BusyJunctions = new();

        /// <summary>Level crossings whose barriers are down: road users wait, trains pass (set by the trains' service each step).</summary>
        readonly HashSet<int> m_ClosedCrossings = new();

        /// <summary>Lowers or raises a level crossing's barriers. While down, nobody but trains may go into the junction.</summary>
        public void SetCrossingClosed(int junction, bool closed)
        {
            m_CarriedCrossings?.Remove(junction); // set on this traffic: no longer only carried over a road edit
            if (closed ? m_ClosedCrossings.Add(junction) : m_ClosedCrossings.Remove(junction))
            {
                // Those waiting at it ask again.
                m_BusyJunctions.Add(junction);
            }
        }

        /// <summary>Whether a level crossing's barriers are down.</summary>
        public bool IsCrossingClosed(int junction) => m_ClosedCrossings.Contains(junction);

        /// <summary>Lanes behind a movable bridge's barriers (#39): nobody may turn into them, trains and people on foot included.</summary>
        readonly HashSet<int> m_BarredLanes = new();

        /// <summary>
        /// Lowers or raises a movable bridge's barriers across one lane (set by
        /// <c>MovableBridgeSystem</c> each second). Those already on the lane
        /// drive on and off the span; nobody new may turn into it while barred.
        /// </summary>
        public void SetLaneBarred(int lane, bool barred)
        {
            if (lane < 0 || lane >= m_Network.Lanes.Count) return;
            m_CarriedBarredLanes?.Remove(lane); // set on this traffic: no longer only carried over a road edit
            if (barred ? m_BarredLanes.Add(lane) : m_BarredLanes.Remove(lane))
            {
                // Those waiting at either end ask again (people on foot may walk a lane either way).
                Lane l = m_Network.Lanes[lane];
                m_BusyJunctions.Add(l.From);
                m_BusyJunctions.Add(l.To);
            }
        }

        /// <summary>Whether a lane is behind a movable bridge's barriers.</summary>
        public bool IsLaneBarred(int lane) => m_BarredLanes.Contains(lane);

        /// <summary>Barriers carried over from the traffic this one replaced (<see cref="Rebuild"/>), until they are set again; null when none.</summary>
        List<int> m_CarriedCrossings, m_CarriedBarredLanes;

        /// <summary>
        /// After a road edit (#540): the level crossings whose barriers were down and the lanes barred at
        /// movable bridges in the old traffic, matched by their lanes' road keys, so nobody drives
        /// into a crossing or onto a raised span in the first step, before the trains' service and the
        /// bridges set them on this traffic. They hold for that one step only, unless set again: a
        /// crossing or bridge the edit took away does not keep its barriers.
        /// </summary>
        void CarryBarriersFrom(TrafficSim old, Dictionary<long, int> byKey)
        {
            TrafficNetwork before = old.m_Network;
            if (old.m_ClosedCrossings.Count > 0)
            {
                var junctions = new List<int>(old.m_ClosedCrossings);
                junctions.Sort();
                foreach (int junction in junctions)
                {
                    // The junction is where one of its lanes, still there, begins or ends.
                    foreach (Lane lane in before.Lanes)
                    {
                        bool ends = lane.To == junction;
                        if (!ends && lane.From != junction || lane.RoadId < 0 || !byKey.TryGetValue(lane.RoadId, out int now))
                        {
                            continue;
                        }

                        int moved = ends ? m_Network.Lanes[now].To : m_Network.Lanes[now].From;
                        if (moved >= 0 && moved < m_Network.Intersections.Count && m_ClosedCrossings.Add(moved))
                        {
                            (m_CarriedCrossings ??= new List<int>()).Add(moved);
                        }

                        break;
                    }
                }
            }

            if (old.m_BarredLanes.Count > 0)
            {
                var lanes = new List<int>(old.m_BarredLanes);
                lanes.Sort();
                foreach (int lane in lanes)
                {
                    if (lane < before.Lanes.Count && before.Lanes[lane].RoadId >= 0 && byKey.TryGetValue(before.Lanes[lane].RoadId, out int now) &&
                        m_BarredLanes.Add(now))
                    {
                        (m_CarriedBarredLanes ??= new List<int>()).Add(now);
                    }
                }
            }
        }

        /// <summary>At the end of the first step after a road edit: the barriers carried over and not set again since are lifted.</summary>
        void DropCarriedBarriers()
        {
            List<int> crossings = m_CarriedCrossings, lanes = m_CarriedBarredLanes;
            m_CarriedCrossings = m_CarriedBarredLanes = null;
            if (crossings != null)
            {
                foreach (int junction in crossings) SetCrossingClosed(junction, false);
            }

            if (lanes != null)
            {
                foreach (int lane in lanes) SetLaneBarred(lane, false);
            }
        }

        /// <summary>Whether nobody is on a lane now (a movable bridge waits for its span to clear before it opens).</summary>
        public bool IsLaneEmpty(int lane) =>
            lane < 0 || lane >= m_Network.Lanes.Count || m_Queues[m_Network.LaneTraversable(lane)].Count == 0;

        /// <summary>
        /// Road users waiting to turn into a lane now (at a movable bridge's
        /// barriers), and whether a train or an emergency vehicle is among them
        /// or on the lane itself (a movable bridge holds an opening back for them).
        /// </summary>
        public int WaitingToEnter(int lane, out bool train, out bool emergency)
        {
            train = emergency = false;
            if (lane < 0 || lane >= m_Network.Lanes.Count) return 0;
            Lane l = m_Network.Lanes[lane];
            foreach (int id in m_Queues[m_Network.LaneTraversable(lane)])
            {
                train |= m_Agents[id].Mode == TravelMode.Train;
                emergency |= IsEmergencyNow(id);
            }

            int count = 0;
            for (int end = 0; end < 2; end++)
            {
                int junction = end == 0 ? l.From : l.To;
                if (end == 1 && junction == l.From) break;
                foreach (int id in m_Waiting[junction])
                {
                    TrafficAgent a = m_Agents[id];
                    if (a.RequestedTurn < 0 || m_Network.Turns[a.RequestedTurn].ToLane != lane) continue;
                    count++;
                    train |= a.Mode == TravelMode.Train;
                    emergency |= IsEmergencyNow(id);
                }
            }

            return count;
        }
        /// <summary>A train or emergency vehicle this many seconds away (at the limits of its way) is due at a movable bridge (#564).</summary>
        public const float DueSeconds = 45f;

        /// <summary>
        /// Whether a train, or an emergency vehicle (<see cref="IsEmergency"/>), will reach a lane within
        /// <see cref="DueSeconds"/> along its route, at the speed limits of the way there (#564): a movable
        /// bridge holds its opening back for them as for those already at its barriers. Looks only at
        /// trains and emergency vehicles, in id order; from positions alone, so a loaded game agrees.
        /// </summary>
        public void DueAt(int lane, out bool train, out bool emergency)
        {
            train = emergency = false;
            if (lane < 0 || lane >= m_Network.Lanes.Count)
            {
                return;
            }

            Predicate<int> isEmergency = IsEmergency;
            foreach (int id in m_Active)
            {
                TrafficAgent agent = m_Agents[id];
                bool isTrain = agent.Mode == TravelMode.Train;
                if (agent.Finished || !agent.Spawned || agent.Route == null || isTrain && train || !isTrain && (emergency || !agent.IsVehicle))
                {
                    continue;
                }

                if (!isTrain && (isEmergency == null || !isEmergency(id)))
                {
                    continue;
                }

                // Along its route from where it is, until the lane or the time runs out.
                float seconds = 0f;
                for (int s = agent.Step; s < agent.Route.Steps.Count && seconds <= DueSeconds; s++)
                {
                    int trav = agent.Route.Steps[s].Traversable;
                    if (trav == lane && s > agent.Step)
                    {
                        if (isTrain) train = true;
                        else emergency = true;
                        break;
                    }

                    float metres = LengthOf(trav) - (s == agent.Step ? CurrentDistance(agent) : 0f);
                    seconds += math.max(0f, metres) / math.max(1f, math.min(agent.Profile.MaxSpeed, m_Network.SpeedLimitOf(trav)));
                }

                if (train && emergency)
                {
                    return;
                }
            }
        }

        readonly MinHeap<ulong, (int agent, int generation)> m_Events = new();
        long m_EventSequence;
        float[] m_Accel = Array.Empty<float>();

        public TrafficSim(TrafficNetwork network)
        {
            m_Network = network ?? throw new ArgumentNullException(nameof(network));
            m_Pathfinder = new Pathfinder(network) { Congestion = new LaneCongestion(network.Lanes.Count) };
            int traversables = network.TraversableCount;
            m_Queues = new List<int>[traversables];
            for (int i = 0; i < traversables; i++)
            {
                m_Queues[i] = new List<int>();
            }

            // Lengths, limits and time gaps in flat arrays, read many times an agent each tick (#565, round 4: TrafficSim.Flat.cs).
            m_LaneCount = network.Lanes.Count;
            m_Lengths = new float[traversables];
            m_Lines = new float[traversables];
            m_SpeedLimits = new float[traversables];
            m_HeavyLimits = new float[m_LaneCount];
            m_HeadwayFactors = new float[m_LaneCount];
            Flatten(network, m_Lengths, m_SpeedLimits, m_HeavyLimits, m_HeadwayFactors);
            FlattenLines(network, m_Lengths, m_Lines); // where they wait at a lane's end (#1625): TrafficSim.StopLines.cs

            m_Reserved = new float[network.Lanes.Count];
            m_Detailed = new bool[traversables];
            m_TurnUsers = new int[network.Turns.Count];
            m_Waiting = new List<int>[network.Intersections.Count];
            for (int i = 0; i < m_Waiting.Length; i++)
            {
                m_Waiting[i] = new List<int>();
            }

            FindSharedStretches(); FindClearOfShared(); FindBesideBusTracks(); // lanes on one path past a tram stop (#1286): TrafficSim.SharedStretches.cs
            FindMouths(); // tunnel entrances trains slow down for (#1679): TrafficSim.TunnelMouths.cs
            FindTapers(); // lanes that bend round a tram stop (#1322): TrafficSim.Tapers.cs
            FindFiltering(); // motorcycles between the queues (#935): TrafficSim.Filtering.cs
            SetDetail(DetailMode.Everything, default);
            KeepCarTable(); // with car following in Burst: TrafficSim.Burst.cs
        }

        public TrafficNetwork Network => m_Network;
        public Pathfinder Pathfinder => m_Pathfinder;
        public TrafficStats Stats { get; private set; } = new();

        /// <summary>Where vehicles were taken off to break gridlocks lately (the traffic map mode marks them, the timeline reports them).</summary>
        public GridlockLog Gridlocks { get; private set; } = new();

        /// <summary>
        /// The traffic this one replaced after a road edit (<see cref="Rebuild"/>), so
        /// freight can follow its trucks across; null otherwise. Only one step back is kept.
        /// </summary>
        public TrafficSim Predecessor { get; private set; }

        // The edits between two steps are one: what this was built after, and what came after it.
        object m_Edit, m_NextEdit;
        bool m_Stepped;

        /// <summary>
        /// Whether this is <paramref name="other"/> after a road edit, or after several with no step between (#2123: a command that
        /// makes terminals one rebuilds the traffic in a pause, and more edits may follow before the next tick). Agents have the same ids in both.
        /// </summary>
        public bool Follows(TrafficSim other) => other != null && m_Edit != null && other.m_NextEdit == m_Edit;

        /// <summary>
        /// Whether the agents known from <paramref name="last"/> are the same in this traffic: it is that one, or follows it. After a
        /// load there is no last one (null), and what was read from the save is of this traffic.
        /// </summary>
        public bool Continues(TrafficSim last) => last == null ? Predecessor == null : this == last || Follows(last);

        public ulong Tick { get; private set; }
        public DetailMode Detail { get; private set; }

        /// <summary>The detail area (min X, min Z, max X, max Z) for <see cref="DetailMode.Area"/>.</summary>
        public float4 DetailArea { get; private set; }

        /// <summary>Every player's views, for <see cref="DetailMode.Views"/> (kept, and saved, in any mode).</summary>
        public DetailViews Views { get; } = new();

        /// <summary>
        /// Raised when a trip ends: the agent arrived (<see cref="TrafficAgent.Arrived"/>)
        /// or was taken off the network for good. Freight uses it to deliver. A trip taken
        /// off in a gridlock and queued to go again has not ended: it is raised once, later.
        /// </summary>
        public event Action<TrafficAgent> TripEnded;

        /// <summary>
        /// Asked once when a vehicle reaches its destination (issue #182): the tick until which it
        /// stands there in its lane, a standing obstacle, or 0 (or a tick not after now) to end its
        /// trip at once. Freight answers for vans and lorries loading at the kerb where there is no
        /// loading bay (or it is taken). Not saved: the freight carrier sets it again when it binds;
        /// what a standing vehicle waits for is saved with it (<see cref="TrafficAgent.StandingUntil"/>).
        /// </summary>
        public Func<TrafficAgent, ulong> StandAtEnd { get; set; }

        /// <summary>
        /// Every agent by id (<see cref="Count"/> is the number of ids handed out). Finished agents
        /// are forgotten <see cref="FinishedKeptTicks"/> after their trip ended; a forgotten id reads
        /// as a bare finished agent (TrafficSim.Agents.cs).
        /// </summary>
        public IReadOnlyList<TrafficAgent> Agents => m_Agents;
        public int ActiveCount => m_Active.Count;
        public int PendingCount => m_Pending.Count;

        /// <summary>Agent ids on the network, in id order.</summary>
        public IReadOnlyList<int> Active => m_Active;

        /// <summary>Vehicles on a lane or turn, front first.</summary>
        public IReadOnlyList<int> QueueOf(int traversable) => m_Queues[traversable];

        /// <summary>Metres of a lane taken or promised to vehicles heading into it.</summary>
        public float ReservedOn(int lane) => m_Reserved[lane];

        /// <summary>Agents inside or cleared into a turn right now.</summary>
        public int UsersOf(int turn) => m_TurnUsers[turn];

        public bool IsDetailed(int traversable) => m_Detailed[traversable];

        /// <summary>
        /// Share of their free speed road users keep in this weather (1 on dry roads;
        /// <c>WeatherEffects.TrafficSpeedFactor</c>). Set by the traffic system from the
        /// simulated weather before each step, so it is the same on every machine.
        /// </summary>
        public float WeatherSpeedFactor { get; private set; } = 1f;

        /// <summary>Time gap drivers leave in this weather against dry roads (1; <c>WeatherEffects.TrafficHeadwayFactor</c>).</summary>
        public float WeatherHeadwayFactor { get; private set; } = 1f;

        /// <summary>
        /// Sets the weather's effect on road users: free speeds times <paramref name="speedFactor"/>
        /// (clamped to 0.3-1), drivers' time gap times <paramref name="headwayFactor"/> (1-3).
        /// Takes effect from the next step; vehicles already on a free run keep its timing.
        /// </summary>
        public void SetWeather(float speedFactor, float headwayFactor)
        {
            WeatherSpeedFactor = math.clamp(speedFactor, 0.3f, 1f);
            WeatherHeadwayFactor = math.clamp(headwayFactor, 1f, 3f);
            m_Pathfinder.WeatherSpeedFactor = WeatherSpeedFactor; // route estimates in today's weather (#563)
        }

        /// <summary>
        /// Adds a trip from <paramref name="startDist"/> metres along <paramref name="startLane"/>
        /// to <paramref name="endDist"/> metres along <paramref name="endLane"/>, leaving at
        /// <paramref name="departTick"/>. Returns the agent id, or -1 if there is no route.
        /// </summary>
        /// <param name="ahead">Metres further along its route it appears, still on that route from its start: a train that stands across the points as it sets off (TrafficSim.StartAhead.cs).</param>
        /// <param name="standsFor">How many real vehicles make the trip for this one (<see cref="TrafficAgent.StandsFor"/>).</param>
        public int AddTrip(TravelMode mode, int startLane, float startDist, int endLane, float endDist, ulong departTick,
            AgentProfile profile = null, float ahead = 0f, int standsFor = 1)
        {
            Stats.TripsAdded++;
            profile ??= AgentProfile.For(mode);
            Route route = m_Pathfinder.Find(mode, profile.MaxSpeed, startLane, startDist, endLane, endDist, profile.BannedTurns, profile.LaneFilter,
                profile.ClassFor(mode), profile.RoadClassCost);
            if (route == null)
            {
                Stats.NoRoute++;
                return -1;
            }

            var agent = new TrafficAgent
            {
                Mode = mode,
                Profile = profile,
                Route = route,
                EndLane = endLane,
                EndDistance = endDist,
                DepartTick = departTick,
                StandsFor = math.max(1, standsFor),
            };
            m_Agents.Add(agent); // gives it the next id
            if (ahead > 0f) StartAhead(agent, ahead);
            m_Pending.Add(agent.Id);
            return agent.Id;
        }

        /// <summary>
        /// Seconds a trip as <see cref="AddTrip"/> takes would drive, for one that is not drawn: on the same route, with the same
        /// bans, speeds and weather, without tolls and the like (<see cref="Pathfinder.DrivingSeconds"/>). -1 if there is no route.
        /// </summary>
        public float RouteSeconds(TravelMode mode, int startLane, float startDist, int endLane, float endDist, AgentProfile profile = null)
        {
            profile ??= AgentProfile.For(mode);
            Route route = m_Pathfinder.Find(mode, profile.MaxSpeed, startLane, startDist, endLane, endDist, profile.BannedTurns, profile.LaneFilter,
                profile.ClassFor(mode), profile.RoadClassCost);
            return route == null ? -1f : m_Pathfinder.DrivingSeconds(mode, route, profile.ClassFor(mode));
        }

        /// <summary>The seconds an agent's own route takes to drive (<see cref="RouteSeconds"/>).</summary>
        public float DrivingSeconds(int agent)
        {
            TrafficAgent a = m_Agents[agent];
            return m_Pathfinder.DrivingSeconds(a.Mode, a.Route, a.Profile.ClassFor(a.Mode));
        }

        /// <summary>
        /// Chooses where agents are moved every tick. Call it only from a command, so
        /// every run of the same game makes the same choice at the same tick.
        /// </summary>
        public void SetDetail(DetailMode mode, float4 area)
        {
            Detail = mode;
            DetailArea = area;
            m_DrawGeneration++;
            var next = new bool[m_Detailed.Length];
            for (int t = 0; t < next.Length; t++)
            {
                next[t] = mode switch
                {
                    DetailMode.Everything => true,
                    DetailMode.Nothing => false,
                    DetailMode.Views => InViews(m_Network.PathOf(t)),
                    _ => InArea(m_Network.PathOf(t), area),
                };
            }

            // Work out where every agent is under the old mode before switching any.
            var distances = new Dictionary<int, float>();
            foreach (int id in m_Active)
            {
                TrafficAgent agent = m_Agents[id];
                if (agent.Spawned && next[agent.CurrentStep.Traversable] != agent.Ticked) // not one just handed over beyond the municipality
                {
                    distances[id] = CurrentDistance(agent);
                }
            }

            Array.Copy(next, m_Detailed, next.Length);
            foreach (int id in m_Active)
            {
                if (distances.TryGetValue(id, out float distance))
                {
                    SwitchMode(m_Agents[id], distance);
                }
            }
        }

        /// <summary>
        /// Replaces one player's views (none removes them); in <see cref="DetailMode.Views"/>
        /// the detailed lanes follow at once. Call it only from a command, like
        /// <see cref="SetDetail"/>.
        /// </summary>
        public void SetView(int viewer, IReadOnlyList<DetailRect> rects)
        {
            if (Views.Set(viewer, rects) && Detail == DetailMode.Views)
            {
                SetDetail(Detail, DetailArea);
            }
        }

        /// <summary>Runs one movement-clock tick.</summary>
        public void Step(ulong tick)
        {
            Tick = tick;
            m_Stepped = true;
            StartParts(); // timing each part, for the benchmarks (off unless asked): TrafficSim.Parts.cs
            m_DrawGeneration++; // where vehicles are drawn is worked out again (TrafficSim.Queues.cs)
            StepSignals(); // actuated and adaptive signals: TrafficSim.Signals.cs
            FindEmergencies(); // signal pre-emption: TrafficSim.Emergency.cs
            FindFiltering(); // motorcycles between the queues (#935): TrafficSim.Filtering.cs
            FindTransitCalls(); // transit signal priority, after the emergencies: TrafficSim.TransitPriority.cs
            EndPart(TrafficStepPart.Signals);
            m_JamSearchesLeft = JamSearchesPerTick;
            m_OutsideFlows.Advance(tick); // the summed flows beyond the municipality forget what is an hour old
            SpawnPending();
            if (m_RouteQueue.Count > 0)
            {
                SearchWaitingRoutes(); // routes put off after a road edit (#1012): TrafficSim.RouteQueue.cs
            }

            EndPart(TrafficStepPart.Spawning);
            RunEvents();
            ClearTurns(); // those standing in a junction go on when they can (#1406): TrafficSim.Boxes.cs
            EndPart(TrafficStepPart.Events);
            StepIncidents(); // crashes and stalls in flood water, once a second: TrafficSim.Incidents.cs (#580)
            EndPart(TrafficStepPart.Incidents);
            MoveTicked(); // ends the car-following and moving parts
            OrderRiders(); // motorcycles beside others take their places (#935): TrafficSim.Filtering.cs
            ChangeLanes(); // TrafficSim.LaneChanges.cs
            EndPart(TrafficStepPart.LaneChanges);
            foreach (int id in m_Active)
            {
                TrafficAgent agent = m_Agents[id];
                if (!agent.Finished && agent.RequestedTurn < 0 && !IsStoppedByIncident(agent))
                {
                    MaybeRequest(agent);
                }
            }

            FollowTramBlocks(); // trams held apart on single track (#1259, #1263): TrafficSim.TramBlocks.cs
            EndPart(TrafficStepPart.Requests);
            AdmitAll();
            EndPart(TrafficStepPart.Admission);
            if (tick % (ulong)SimConstants.TicksPerSecond == 0)
            {
                ResolveGridlock();
            }

            EndPart(TrafficStepPart.Gridlock);

            // Finished, and handed over beyond the municipality during the step (TrafficSim.Outside.cs).
            m_Active.RemoveAll(m_LeftTheNetwork ??= LeftTheNetwork); // made once (#557)
            ForgetFinished(); // TrafficSim.Agents.cs
            if (LaneCongestion.IsDue(tick))
            {
                MeasureCongestion();
            }

            // Searches round jams happen only inside a step, so a save between steps loads the same.
            m_JamSearchesLeft = 0;
            m_DrawGeneration++;
            if (m_CarriedCrossings != null || m_CarriedBarredLanes != null)
            {
                DropCarriedBarriers(); // the first step after a road edit is over: the services set their own (#540)
            }

            EndPart(TrafficStepPart.Rest);
        }

        /// <summary>Metres along the agent's current step, for either mode.</summary>
        public float CurrentDistance(TrafficAgent agent)
        {
            if (agent.Ticked || !agent.Spawned)
            {
                return agent.Distance;
            }

            if (!agent.IsVehicle)
            {
                return FreeDistance(agent);
            }

            // Walk the queue from the front: nobody overlaps the vehicle ahead.
            float limit = float.PositiveInfinity;
            foreach (int id in m_Queues[agent.CurrentStep.Traversable])
            {
                TrafficAgent q = m_Agents[id];
                float d = q.Ticked ? q.Distance : math.max(q.EnterDistance, math.min(FreeDistance(q), limit));
                if (id == agent.Id)
                {
                    return d;
                }

                limit = d - q.Profile.Footprint;
            }

            return agent.Distance;
        }

        /// <summary>World position and heading of an agent on the network.</summary>
        public void GetPose(TrafficAgent agent, out float3 position, out float3 direction) =>
            PoseAt(agent, CurrentDistance(agent), out position, out direction);

        /// <summary>World position and heading of an agent <paramref name="d"/> metres along its current step.</summary>
        void PoseAt(TrafficAgent agent, float d, out float3 position, out float3 direction)
        {
            RouteStep step = agent.CurrentStep;
            Polyline path = m_Network.PathOf(step.Traversable);
            if (step.Forward)
            {
                position = path.PointAt(d);
                direction = path.DirectionAt(d);
            }
            else
            {
                position = path.PointAt(path.Length - d);
                direction = -path.DirectionAt(path.Length - d);
            }

            SlideAcross(agent, d, ref position); // just changed lanes: TrafficSim.LaneChanges.cs
        }

        /// <summary>
        /// Where a point <paramref name="back"/> metres behind an agent's front
        /// is, back along the way it came (the cars of a train): through the
        /// steps of its route already driven, stopping at the start of the first.
        /// </summary>
        public void GetPoseBehind(TrafficAgent agent, float back, out float3 position, out float3 direction) =>
            PoseBehind(agent, CurrentDistance(agent), back, out position, out direction);

        /// <summary>As <see cref="GetPoseBehind(TrafficAgent, float, out float3, out float3)"/>, with the lane or turn it is on (#1329: whether that lies on the ground).</summary>
        public void GetPoseBehind(TrafficAgent agent, float back, out float3 position, out float3 direction, out int traversable) =>
            PoseBehind(agent, CurrentDistance(agent), back, out position, out direction, out traversable);

        /// <summary><see cref="GetPoseBehind"/> from a front <paramref name="front"/> metres along the current step.</summary>
        void PoseBehind(TrafficAgent agent, float front, float back, out float3 position, out float3 direction) =>
            PoseBehind(agent, front, back, out position, out direction, out _);

        void PoseBehind(TrafficAgent agent, float front, float back, out float3 position, out float3 direction, out int traversable)
        {
            int step = agent.Step;
            float d = front - back;
            while (d < 0f && step > 0)
            {
                step--;
                d += m_Network.PathOf(agent.Route.Steps[step].Traversable).Length;
            }

            RouteStep s = agent.Route.Steps[step];
            traversable = s.Traversable;
            Polyline path = m_Network.PathOf(s.Traversable);
            d = math.clamp(d, 0f, path.Length);
            if (s.Forward)
            {
                position = path.PointAt(d);
                direction = path.DirectionAt(d);
            }
            else
            {
                position = path.PointAt(path.Length - d);
                direction = -path.DirectionAt(path.Length - d);
            }
        }

        // ---------------------------------------------------------------- road edits

        /// <summary>
        /// Traffic on a rebuilt network after the roads changed. Lanes are matched by
        /// <see cref="Lane.RoadId"/> (the road lane's stable key); every agent keeps its
        /// id, its place (scaled to the new lane length; agents inside a junction move
        /// to the start of the lane they were turning into) and its destination. It keeps
        /// the rest of its route when every lane and turn of it is still there and open to
        /// it (#1012: <see cref="KeptRoute"/>), so an edit costs path searches only for the
        /// agents whose way it touched; the others get a new route. Agents whose lane or
        /// destination is gone, or that have no way left, are dropped
        /// (<see cref="TrafficStats.EditRemovals"/>). Junction requests start over.
        /// </summary>
        public static TrafficSim Rebuild(TrafficSim old, TrafficNetwork network)
        {
            var sim = new TrafficSim(network) { Tick = old.Tick, Stats = old.Stats, Gridlocks = old.Gridlocks, KeepRoutesOnEdit = old.KeepRoutesOnEdit, QueuesBlockJunctions = old.QueuesBlockJunctions };
            sim.SetWeather(old.WeatherSpeedFactor, old.WeatherHeadwayFactor);
            sim.CarryEmergencyFrom(old); // TrafficSim.Emergency.cs
            sim.Views.CopyFrom(old.Views);
            sim.SetDetail(old.Detail, old.DetailArea);
            old.Predecessor = null;
            sim.Predecessor = old;
            sim.m_Edit = old.m_NextEdit = old.m_Stepped || old.m_Edit == null ? new object() : old.m_Edit;

            var byKey = new Dictionary<long, int>();
            foreach (Lane lane in network.Lanes)
            {
                byKey.TryAdd(lane.RoadId, lane.Id);
            }

            // Keys more than one lane has, before or after (lanes not built from roads): they cannot say which lane is which, so routes on them are searched again.
            HashSet<long> sharedKeys = SharedKeys(old.m_Network);
            sharedKeys.UnionWith(SharedKeys(network));

            // Level crossings with their barriers down and movable bridges barred stay so (#540): the
            // trains' service and the bridges set them again only after this traffic's first step.
            sim.CarryBarriersFrom(old, byKey);
            sim.CarryHoldsFrom(old, byKey, sharedKeys); // and so do traffic behind a tram at its stop and turns at danger (#1289): TrafficSim.HoldState.cs

            // Lanes that are still there keep their measured speeds, before anyone looks for a new route.
            sim.Congestion.CarryFrom(old.Congestion, l => byKey.TryGetValue(old.m_Network.Lanes[l].RoadId, out int n) ? n : -1);
            sim.CommuteCongestion.CarryFrom(old.CommuteCongestion, l => byKey.TryGetValue(old.m_Network.Lanes[l].RoadId, out int n) ? n : -1); // issue #179
            if (old.m_DailyCommute != null)
            {
                // The day's copy commute times route on (issue #550), on the new lanes.
                sim.m_DailyCommute = new LaneCongestion(sim.m_Network.Lanes.Count);
                sim.m_DailyCommute.CarryFrom(old.m_DailyCommute, l => byKey.TryGetValue(old.m_Network.Lanes[l].RoadId, out int n) ? n : -1);
            }

            // The same territory on the new lanes, and their summed flows beyond the municipality (TrafficSim.Outside.cs).
            sim.SetTerritory(old.m_TerritoryAt);
            sim.m_OutsideFlows.CarryFrom(old.m_OutsideFlows, l => byKey.TryGetValue(old.m_Network.Lanes[l].RoadId, out int n) ? n : -1);

            bool Map(int oldLane, float oldDistance, out int newLane, out float newDistance)
            {
                Lane before = old.m_Network.Lanes[oldLane];
                newDistance = 0f;
                if (!byKey.TryGetValue(before.RoadId, out newLane))
                {
                    return false;
                }

                float length = network.Lanes[newLane].Length;
                newDistance = before.Length > 0f ? math.clamp(oldDistance / before.Length * length, 0f, length) : 0f;
                return true;
            }

            // Agents waiting for a route since an edit before (#1012): those still waiting keep their place in the queue.
            HashSet<int> oldQueue = old.m_RouteQueue.Count > 0 ? new HashSet<int>(old.m_RouteQueue) : null;
            var stillWaiting = new HashSet<int>();
            var newlyWaiting = new List<int>();

            // Kept agents only, in id order; forgotten ones stay forgotten (TrafficSim.Agents.cs).
            foreach (TrafficAgent previous in old.m_Agents.KeptAgents())
            {
                var agent = new TrafficAgent
                {
                    Id = previous.Id,
                    Mode = previous.Mode,
                    Profile = previous.Profile,
                    DepartTick = previous.DepartTick,
                    SpawnTick = previous.SpawnTick,
                    GridlockRetries = previous.GridlockRetries,
                    Beyond = previous.Beyond,
                    HandOvers = previous.HandOvers,
                    StandsFor = previous.StandsFor,
                    Finished = true,
                    Arrived = previous.Arrived,
                    FinishTick = previous.Finished ? previous.FinishTick : old.Tick,
                    StandingUntil = previous.StandingUntil, // still loading at the kerb: it stands again once put back
                };
                sim.m_Agents.Put(agent);
                if (previous.Finished)
                {
                    continue;
                }

                // Where it is now, in lane coordinates (from the lane's start), and the step of its route it is on.
                RouteStep at = previous.Spawned ? previous.CurrentStep : previous.Route.Steps[0];
                int laneId;
                float along;
                int fromStep = previous.Spawned ? previous.Step : 0;
                if (old.m_Network.IsTurnTraversable(at.Traversable))
                {
                    fromStep = previous.Step + 1;
                    RouteStep next = previous.Route.Steps[fromStep];
                    laneId = next.Traversable;
                    along = next.Forward ? 0f : old.m_Network.Lanes[laneId].Length;
                }
                else
                {
                    laneId = at.Traversable;
                    float travelled = previous.Spawned ? old.CurrentDistance(previous) : previous.Route.StartOffset;
                    along = at.Forward ? travelled : old.m_Network.Lanes[laneId].Length - travelled;
                }

                Route route = null;
                if (Map(laneId, along, out int startLane, out float startDist) && Map(previous.EndLane, previous.EndDistance, out int endLane, out float endDist))
                {
                    // The rest of its route, if every lane and turn of it is still there and open to it (#1012); a new search only if not.
                    // One still waiting for its search after an edit before has only the start of its way: it waits on.
                    bool waiting = old.m_RouteQueue.Count > 0 && oldQueue.Contains(previous.Id);
                    route = old.KeepRoutesOnEdit && !waiting
                        ? sim.KeptRoute(old, previous, fromStep, startLane, startDist, endLane, endDist, byKey, sharedKeys)
                        : null;
                    // Past the searches an edit makes at once, one on its way carries on along what is left of its
                    // route and waits its turn for a search in the ticks after (#1012, TrafficSim.RouteQueue.cs).
                    Route start = route == null && old.KeepRoutesOnEdit && previous.Spawned && WaitsForSearch(previous.Mode) &&
                                  sim.m_EditSearched.Count >= EditSearchesAtOnce
                        ? sim.KeptRoute(old, previous, fromStep, startLane, startDist, endLane, endDist, byKey, sharedKeys, prefix: true)
                        : null;
                    if (route != null)
                    {
                        sim.EditRoutesKept++;
                    }
                    else if (start != null)
                    {
                        route = start;
                        if (waiting) stillWaiting.Add(previous.Id);
                        else newlyWaiting.Add(previous.Id);
                    }
                    else
                    {
                        route = sim.m_Pathfinder.Find(previous.Mode, previous.Profile.MaxSpeed, startLane, startDist, endLane, endDist, previous.Profile.BannedTurns, previous.Profile.LaneFilter,
                            previous.Profile.ClassFor(previous.Mode), previous.Profile.RoadClassCost);
                        sim.m_EditSearched.Add(previous.Id);
                    }

                    agent.EndLane = endLane;
                    agent.EndDistance = endDist;
                }

                if (route == null)
                {
                    sim.Stats.EditRemovals++;
                    continue;
                }

                agent.Finished = false;
                agent.Route = route;
                if (previous.Spawned)
                {
                    sim.Place(agent, previous.Speed);
                }
                else
                {
                    sim.StartAheadAgain(agent, old, previous);
                    sim.m_Pending.Add(agent.Id);
                }
            }

            // The queue: those that waited before, in their order, then the new ones, in id order.
            foreach (int id in old.m_RouteQueue)
            {
                if (stillWaiting.Contains(id))
                {
                    sim.m_RouteQueue.Add(id);
                }
            }

            sim.m_RouteQueue.AddRange(newlyWaiting);
            sim.m_Agents.SetCount(old.m_Agents.Count);
            sim.QueueFinishedKept();
            sim.m_Active.RemoveAll(id => !sim.m_Agents[id].Spawned); // put back on a lane beyond the municipality: handed over
            sim.CarryIncidentsFrom(old); // vehicles stopped by incidents stay stopped (TrafficSim.Incidents.cs, #580)
            sim.CarryParkedTramsFrom(old, byKey); // trams standing at stops on single track keep it (TrafficSim.TramBlocks.cs, #1259)
            sim.CarryTramPointsFrom(old, byKey); // tram points lie as they did (TrafficSim.TramSignals.cs, #1295)
            return sim;
        }

        /// <summary>
        /// Whether a road edit keeps the routes it did not touch (#1012, the game's way). False gives
        /// every agent a new search, as before, for the benchmarks to compare. Carried to the traffic
        /// <see cref="Rebuild"/> makes; the same on every machine, since nothing but a test sets it.
        /// </summary>
        public bool KeepRoutesOnEdit { get; set; } = true;

        /// <summary>When made by <see cref="Rebuild"/>: the agents that kept the rest of their route, and those that needed a new search.</summary>
        public int EditRoutesKept { get; private set; }

        /// <inheritdoc cref="EditRoutesKept"/>
        public int EditRouteSearches => m_EditSearched.Count;

        /// <summary>When made by <see cref="Rebuild"/>: the ids of the agents that needed a new search, in id order (for tests).</summary>
        public IReadOnlyList<int> EditSearched => m_EditSearched;

        readonly List<int> m_EditSearched = new();

        /// <summary>A kept route whose end is this little behind the agent on its own lane ends where the agent is (#1012).</summary>
        const float EndSlackMetres = 0.5f;

        /// <summary>Road keys (<see cref="Lane.RoadId"/>) more than one lane of the network has.</summary>
        static HashSet<long> SharedKeys(TrafficNetwork network)
        {
            var seen = new HashSet<long>();
            var shared = new HashSet<long>();
            foreach (Lane lane in network.Lanes)
            {
                if (!seen.Add(lane.RoadId))
                {
                    shared.Add(lane.RoadId);
                }
            }

            return shared;
        }

        /// <summary>The lane of this traffic with the old lane's key and kind, or -1 (gone, or its key is not one lane's).</summary>
        int SameLane(TrafficNetwork before, int oldLane, Dictionary<long, int> byKey, HashSet<long> sharedKeys)
        {
            Lane was = before.Lanes[oldLane];
            return !sharedKeys.Contains(was.RoadId) && byKey.TryGetValue(was.RoadId, out int lane) && m_Network.Lanes[lane].Kind == was.Kind ? lane : -1;
        }

        /// <summary>The turn of this traffic between the same lanes, at the same ends and of the same kind as an old one, or -1.</summary>
        int SameTurn(TrafficNetwork before, Turn was, Dictionary<long, int> byKey, HashSet<long> sharedKeys)
        {
            int from = SameLane(before, was.FromLane, byKey, sharedKeys);
            int to = SameLane(before, was.ToLane, byKey, sharedKeys);
            if (from < 0 || to < 0)
            {
                return -1;
            }

            Lane lane = m_Network.Lanes[from];
            IReadOnlyList<int> turns = was.FromLaneEnd ? lane.TurnsAtEnd : lane.TurnsAtStart;
            for (int i = 0; i < turns.Count; i++)
            {
                Turn turn = m_Network.Turns[turns[i]];
                if (turn.FromLane == from && turn.ToLane == to && turn.FromLaneEnd == was.FromLaneEnd && turn.ToLaneStart == was.ToLaneStart &&
                    turn.Kind == was.Kind)
                {
                    return turn.Id;
                }
            }

            return -1;
        }

        /// <summary>
        /// After a road edit (#1012): the rest of an agent's old route, from step <paramref name="from"/>
        /// (a lane), on this traffic's lanes and turns, or null when any of them is gone or no longer
        /// open to it, so it needs a new search. Each lane is matched by its key and kind, each turn
        /// by its lanes, ends and kind; the lanes and turns must take the agent's mode and vehicle
        /// class, its lane filter and the water on them as a search would, and lead one into the next
        /// (vehicles by changing lanes where the route did, unless they could not already: one that
        /// overtook onto a lane beside its way stays as it was). It keeps the way it had, even where the
        /// edit opened a quicker one: the reroutes round jams find those. Reads only the two networks
        /// and the agent, so every machine keeps the same routes.
        /// <para>With <paramref name="prefix"/> (#1012, a search put off to a later tick): as much of it as is
        /// still there, up to the end of the last lane before the first step gone, as long as that is at
        /// least the next junction and the lane beyond; null otherwise.</para>
        /// </summary>
        Route KeptRoute(TrafficSim old, TrafficAgent agent, int from, int startLane, float startDist, int endLane, float endDist,
            Dictionary<long, int> byKey, HashSet<long> sharedKeys, bool prefix = false)
        {
            TrafficNetwork before = old.m_Network;
            List<RouteStep> steps = agent.Route?.Steps;
            if (steps == null || from < 0 || from >= steps.Count || before.IsTurnTraversable(steps[from].Traversable))
            {
                return null;
            }

            TravelMode mode = agent.Mode;
            VehicleClasses vehicle = agent.Profile.ClassFor(mode);
            Func<Lane, bool> laneOk = agent.Profile.LaneFilter;
            bool wet = m_Network.IsWet;
            var kept = new Route();
            int lastLane = -1; // the lane step before, on this traffic
            int oldLastLane = -1; // and on the old one
            int intoLane = -1; // the lane the turn just before leads onto, or -1 after a lane
            for (int s = from; s < steps.Count; s++)
            {
                RouteStep step = steps[s];
                if (before.IsTurnTraversable(step.Traversable))
                {
                    Turn was = before.Turns[before.TurnOf(step.Traversable)];
                    int turnId = SameTurn(before, was, byKey, sharedKeys);
                    if (turnId < 0 || lastLane < 0 || intoLane >= 0 || !m_Network.Allows(m_Network.Turns[turnId], mode, vehicle))
                    {
                        if (prefix) break;
                        return null;
                    }

                    Turn turn = m_Network.Turns[turnId];
                    int trav = m_Network.TurnTraversable(turnId);
                    int leaves = step.Forward ? turn.FromLane : turn.ToLane;
                    if (wet && m_Network.IsFloodedFor(trav, mode))
                    {
                        if (prefix) break;
                        return null;
                    }

                    // A vehicle may be on a lane beside the one its next turn leaves from (it overtook, or changed
                    // lanes and means to change back): the edit must not take away a way across it had.
                    if (leaves != lastLane && m_Network.ChangeToward(lastLane, leaves, mode, vehicle) < 0)
                    {
                        int oldLeaves = step.Forward ? was.FromLane : was.ToLane;
                        if (before.ChangeToward(oldLastLane, oldLeaves, mode, vehicle) >= 0)
                        {
                            if (prefix) break;
                            return null;
                        }
                    }

                    kept.Steps.Add(new RouteStep(trav, step.Forward));
                    intoLane = step.Forward ? turn.ToLane : turn.FromLane;
                    continue;
                }

                int laneId = SameLane(before, step.Traversable, byKey, sharedKeys);
                if (laneId < 0 || laneId != (s == from ? startLane : intoLane))
                {
                    if (prefix && s != from) break;
                    return null;
                }

                // The lane it is on needs only to take its mode (one may drive off a lane closed to it); the others as a search has them.
                Lane lane = m_Network.Lanes[laneId];
                bool open = s == from
                    ? TrafficNetwork.Takes(lane, mode, vehicle)
                    : TrafficNetwork.Allows(lane, mode, vehicle) && !(wet && m_Network.IsFloodedFor(laneId, mode));
                if (!open || laneOk != null && !laneOk(lane))
                {
                    if (prefix && s != from) break;
                    return null;
                }

                kept.Steps.Add(new RouteStep(m_Network.LaneTraversable(laneId), step.Forward));
                lastLane = laneId;
                oldLastLane = step.Traversable;
                intoLane = -1;
            }

            if (prefix)
            {
                if (intoLane >= 0)
                {
                    kept.Steps.RemoveAt(kept.Steps.Count - 1); // a turn with its lane gone: up to the junction
                }

                if (kept.Steps.Count < 3)
                {
                    return null;
                }

                kept.StartOffset = kept.Steps[0].Forward ? startDist : m_Network.Lanes[startLane].Length - startDist;
                kept.EndOffset = m_Network.Lanes[lastLane].Length;
                kept.Seconds = m_Pathfinder.SecondsAhead(mode, agent.Profile.MaxSpeed, kept, 0, kept.StartOffset, vehicle);
                return kept;
            }

            if (intoLane >= 0)
            {
                return null;
            }

            RouteStep first = kept.Steps[0];
            RouteStep last = kept.Steps[kept.Steps.Count - 1];
            kept.StartOffset = first.Forward ? startDist : m_Network.Lanes[startLane].Length - startDist;
            if (lastLane == endLane)
            {
                kept.EndOffset = last.Forward ? endDist : m_Network.Lanes[endLane].Length - endDist;
            }
            else
            {
                // A vehicle that changed onto a lane beside its destination's ends its trip there: the same share along it.
                float oldLength = before.Lanes[oldLastLane].Length;
                float length = m_Network.Lanes[lastLane].Length;
                kept.EndOffset = oldLength > 0f ? math.clamp(agent.Route.EndOffset / oldLength * length, 0f, length) : 0f;
            }

            if (kept.Steps.Count == 1 && kept.EndOffset < kept.StartOffset)
            {
                // Its end is behind it on its own lane. By a hair, from scaling (one at its end, about to arrive): it is there.
                if (kept.StartOffset - kept.EndOffset > EndSlackMetres)
                {
                    return null;
                }

                kept.StartOffset = kept.EndOffset;
            }

            kept.Seconds = m_Pathfinder.SecondsAhead(mode, agent.Profile.MaxSpeed, kept, 0, kept.StartOffset, vehicle);
            return kept;
        }

        /// <summary>Puts an agent on its route's first step without checking for room (after a road edit).</summary>
        void Place(TrafficAgent agent, float speed)
        {
            int trav = agent.Route.Steps[0].Traversable;
            float d = agent.Route.StartOffset;
            int insertAt = 0;
            if (agent.IsVehicle)
            {
                insertAt = PlaceInQueue(trav, d, agent.Profile.Length); // TrafficSim.Filtering.cs
                m_Reserved[trav] += agent.Profile.Footprint;
            }

            agent.Spawned = true;
            agent.LastProgressTick = Tick;
            int slot = m_Active.BinarySearch(agent.Id);
            m_Active.Insert(slot < 0 ? ~slot : slot, agent.Id);
            Enter(agent, 0, d, speed, insertAt);
        }

        // ---------------------------------------------------------------- spawning

        void SpawnPending()
        {
            for (int i = 0; i < m_Pending.Count; i++)
            {
                TrafficAgent agent = m_Agents[m_Pending[i]];
                if (agent.DepartTick <= Tick && agent.Beyond && !ComeBack(agent))
                {
                    // Its trip ended beyond the municipality (TrafficSim.Outside.cs).
                    m_Pending.RemoveAt(i);
                    i--;
                    continue;
                }

                if (agent.DepartTick <= Tick && TrySpawn(agent))
                {
                    m_Pending.RemoveAt(i);
                    i--;
                }
            }
        }

        bool TrySpawn(TrafficAgent agent)
        {
            int step = agent.Step; // 0 but for one that starts ahead on its route (TrafficSim.StartAhead.cs)
            int trav = agent.Route.Steps[step].Traversable;
            float d = PendingAt(agent);
            if (step > 0 && InUseBehind(agent)) return false;
            int insertAt = 0;
            if (agent.IsVehicle && GoesBeyond(agent, trav))
            {
                // Setting off beyond the municipality needs no room there: Enter hands it over at once,
                // giving this back (TrafficSim.Outside.cs).
                m_Reserved[trav] += agent.Profile.Footprint;
            }
            else if (agent.IsVehicle)
            {
                float footprint = agent.Profile.Footprint;
                // A bus going on from a cape is on the lane already, ahead of those waiting behind it (#1611): it needs no
                // more room than it stands on, and goes before one of them that has asked for its turn.
                bool fromCape = SetsOffFromCape(agent, trav, d);
                float behind = fromCape ? agent.Profile.Length : footprint;
                if (!fromCape && m_Reserved[trav] > 0f && RoomOf(trav) - m_Reserved[trav] < footprint)
                {
                    return false;
                }

                List<int> queue = m_Queues[trav];
                insertAt = PlaceInQueue(trav, d, agent.Profile.Length); // TrafficSim.Filtering.cs
                if (!ClearInQueue(trav, d, d - behind))
                {
                    return false; // beside a motorcycle there is a car (#935)
                }

                if (insertAt > 0)
                {
                    TrafficAgent leader = m_Agents[queue[insertAt - 1]];
                    if (CurrentDistance(leader) - leader.Profile.Footprint < d)
                    {
                        return false;
                    }
                }
                else if (!fromCape && queue.Count > 0 && m_Agents[queue[0]].RequestedTurn >= 0)
                {
                    return false; // never jump ahead of a vehicle already at the junction
                }

                if (insertAt < queue.Count)
                {
                    TrafficAgent follower = m_Agents[queue[insertAt]];
                    if (d - behind < CurrentDistance(follower))
                    {
                        return false;
                    }
                }
                else if (!ClearOfTurnsInto(trav, d - agent.Profile.Length))
                {
                    return false; // would appear on top of a vehicle coming off the junction (TrafficSim.Collisions.cs)
                }

                if (!ClearOnStretch(agent, trav, d))
                {
                    return false; // a vehicle of a lane on the same path past a tram stop is there (#1286)
                }

                if (fromCape && insertAt == 0 && queue.Count > 0)
                {
                    CancelRequest(m_Agents[queue[0]]); // it asks again from behind the bus (#1611)
                }

                m_Reserved[trav] += footprint;
            }

            agent.Spawned = true;
            agent.LastProgressTick = Tick;
            int slot = m_Active.BinarySearch(agent.Id);
            if (slot < 0)
            {
                // (A trip back from beyond the municipality may still be listed, if it was handed over since the last step ended.)
                m_Active.Insert(~slot, agent.Id);
            }

            if (agent.GridlockRetries == 0 && agent.HandOvers == 0)
            {
                // A retry after a gridlock, or a trip back from beyond the municipality, is the same trip going on: it keeps its start.
                agent.SpawnTick = Tick;
                Stats.Spawned++;
            }

            Enter(agent, step, d, agent.Profile.MaxSpeed * 0.5f, insertAt);
            return true;
        }

        // ---------------------------------------------------------------- entering and leaving

        void Enter(TrafficAgent agent, int step, float distance, float speed, int queueIndex = -1)
        {
            agent.Step = step;
            agent.Distance = distance;
            int trav = agent.CurrentStep.Traversable;
            agent.Speed = math.min(speed, FreeSpeed(agent, trav));
            agent.Granted = false;
            agent.RequestedTurn = -1;
            agent.Waiting = WaitReason.None;
            agent.StoppedSince = ulong.MaxValue;
            agent.Queued = false;
            if (GoesBeyond(agent, trav))
            {
                HandOver(agent); // a lane beyond the municipality: summed flows from here (TrafficSim.Outside.cs)
                return;
            }

            if (agent.IsVehicle)
            {
                QueueInsert(trav, queueIndex < 0 ? m_Queues[trav].Count : queueIndex, agent.Id); // TrafficSim.Queues.cs
            }

            agent.Ticked = m_Detailed[trav];
            if (!agent.Ticked)
            {
                StartFreeRun(agent, distance);
            }
        }

        void StartFreeRun(TrafficAgent agent, float distance)
        {
            int trav = agent.CurrentStep.Traversable;
            agent.EnterTick = Tick;
            agent.EnterDistance = distance;
            agent.Speed = FreeRunSpeed(agent, trav, distance, FreeSpeedHere(agent, trav)); // braking for what comes next: TrafficSim.TrainBraking.cs
            float target = RunTarget(agent); // short of a tram at its stop (#1287): TrafficSim.StopHolds.cs
            int ticks = (int)math.ceil(math.max(0f, target - distance) / agent.Speed / Dt);
            agent.FreeExitTick = Tick + (ulong)math.max(ticks, 1);
            agent.Queued = false;
            Schedule(agent, agent.FreeExitTick);
        }

        void Schedule(TrafficAgent agent, ulong tick)
        {
            agent.EventGeneration++;
            m_Events.Push(tick, m_EventSequence++, (agent.Id, agent.EventGeneration));
        }

        /// <summary>Moves the agent from its current step onto the next one.</summary>
        void Advance(TrafficAgent agent, float overflow)
        {
            float speed = agent.Speed;
            CountRide(agent, -1f);
            Leave(agent);
            Enter(agent, agent.Step + 1, overflow, speed);
            agent.LastProgressTick = Tick;
        }

        void Leave(TrafficAgent agent)
        {
            RouteStep step = agent.CurrentStep;
            int trav = step.Traversable;
            bool onTurn = IsTurn(trav);
            if (agent.IsVehicle)
            {
                List<int> queue = m_Queues[trav];
                int index = QueueIndexOf(agent, trav);
                QueueRemoveAt(trav, index);
                if (!onTurn)
                {
                    m_Reserved[trav] = math.max(0f, m_Reserved[trav] - agent.Profile.Footprint);
                }

                if (index == 0 && queue.Count > 0)
                {
                    WakeFront(m_Agents[queue[0]]);
                }
            }

            if (onTurn)
            {
                int turn = m_Network.TurnOf(trav);
                m_TurnUsers[turn]--;
                m_BusyJunctions.Add(m_Network.Turns[turn].Intersection);
            }
        }

        // A queued event-mode vehicle that just became the front catches up to the line.
        void WakeFront(TrafficAgent front)
        {
            if (front.Ticked || !front.Queued)
            {
                return;
            }

            float catchUp = front.Profile.Footprint / FreeSpeed(front, front.CurrentStep.Traversable);
            Schedule(front, Tick + (ulong)math.max(1, (int)math.ceil(catchUp / Dt)));
        }

        /// <summary>
        /// A vehicle at its destination: it ends its trip, or (issue #182) stands in its lane while it
        /// loads at the kerb, until <see cref="TrafficAgent.StandingUntil"/>. Standing, it keeps its
        /// place in the lane's queue, so those behind queue at it or change lanes round it.
        /// </summary>
        void ArriveOrStand(TrafficAgent agent)
        {
            if (agent.StandingUntil == 0 && agent.IsVehicle && StandAtEnd != null)
            {
                ulong until = StandAtEnd(agent);
                if (until > Tick)
                {
                    agent.StandingUntil = until;
                }
            }

            if (agent.StandingUntil == 0 || Tick >= agent.StandingUntil)
            {
                Arrive(agent);
                return;
            }

            agent.Speed = 0f;
            agent.LastProgressTick = Tick;
            if (agent.StoppedSince == ulong.MaxValue)
            {
                agent.StoppedSince = Tick;
            }

            if (!agent.Ticked)
            {
                agent.Queued = true;
                Schedule(agent, agent.StandingUntil);
            }
        }

        void Arrive(TrafficAgent agent)
        {
            if (agent.Mode == TravelMode.Bike)
            {
                CountRide(agent, agent.Route.EndOffset);
                Stats.BikesArrived++;
            }

            Leave(agent);
            agent.Arrived = true;
            Finish(agent);
            Stats.Arrived++;
            Stats.TripSeconds += (Tick - agent.SpawnTick) * (double)Dt;
        }

        /// <summary>
        /// Adds what a cyclist rode on its current step, when that is a lane, to the cycling totals:
        /// to <paramref name="upTo"/> metres along it, or the lane's end when negative, from where it
        /// came onto it (the route's start offset on the first step).
        /// </summary>
        void CountRide(TrafficAgent agent, float upTo)
        {
            if (agent.Mode != TravelMode.Bike || agent.Route == null)
            {
                return;
            }

            int trav = agent.CurrentStep.Traversable;
            if (IsTurn(trav))
            {
                return;
            }

            Lane lane = m_Network.Lanes[trav];
            float from = agent.Step == 0 ? agent.Route.StartOffset : 0f;
            float metres = math.max(0f, (upTo < 0f ? lane.Length : upTo) - from);
            if (lane.Kind == LaneKind.Bike)
            {
                Stats.BikeLaneMetres += metres;
            }
            else
            {
                Stats.BikeMixedMetres += metres;
            }
        }

        void Finish(TrafficAgent agent)
        {
            agent.Finished = true;
            agent.EventGeneration++;
            TramTripEnded(agent); // its single-track holds (#1259): TrafficSim.TramBlocks.cs
            NoteFinished(agent); // forgotten an hour on: TrafficSim.Agents.cs
            TripEnded?.Invoke(agent);
        }

        /// <summary>Takes an agent off the network wherever it is (gridlock, stuck, or the player bulldozed its road).</summary>
        public void Remove(TrafficAgent agent)
        {
            if (agent.Finished)
            {
                return;
            }

            if (!agent.Spawned)
            {
                m_Pending.Remove(agent.Id);
                Finish(agent);
                return;
            }

            CancelRequest(agent);
            Leave(agent);
            Finish(agent);
        }

        void CancelRequest(TrafficAgent agent)
        {
            if (agent.RequestedTurn < 0)
            {
                return;
            }

            Turn turn = m_Network.Turns[agent.RequestedTurn];
            if (agent.Granted)
            {
                m_TurnUsers[turn.Id]--;
                if (agent.IsVehicle)
                {
                    m_Reserved[turn.ToLane] = math.max(0f, m_Reserved[turn.ToLane] - agent.Profile.Footprint);
                }
            }
            else
            {
                m_Waiting[turn.Intersection].Remove(agent.Id);
            }

            m_BusyJunctions.Add(turn.Intersection);
            agent.RequestedTurn = -1;
            agent.Granted = false;
            agent.Waiting = WaitReason.None;
        }

        // ---------------------------------------------------------------- event mode

        void RunEvents()
        {
            while (m_Events.Count > 0 && m_Events.PeekKey() <= Tick)
            {
                (int id, int generation) = m_Events.Pop(out _);
                TrafficAgent agent = m_Agents[id];
                if (agent.Finished || agent.Ticked || agent.EventGeneration != generation)
                {
                    continue;
                }

                OnFreeRunEnd(agent);
            }
        }

        void OnFreeRunEnd(TrafficAgent agent)
        {
            agent.Queued = true;
            agent.LastProgressTick = Tick;
            if (IsRunHeld(agent, out _))
            {
                agent.Speed = 0f;
                return; // behind a tram at its stop, or behind others there; it runs on when the lane is let go (#1287)
            }

            // At the end of what is left of its way after a road edit: its route from here (#1012), or it is gone.
            if (agent.OnLastStep && TakeWaitingRoute(agent) && agent.Finished)
            {
                return;
            }

            if (agent.OnLastStep)
            {
                // Vehicles park at their destination even if others are queued ahead of it.
                agent.Distance = Target(agent);
                ArriveOrStand(agent);
                return;
            }

            int laneTarget = LaneChangeTarget(agent);
            if (laneTarget >= 0)
            {
                ChangeLanesAtRunEnd(agent, laneTarget); // not yet in the lane of its turn: TrafficSim.LaneChanges.cs
                return;
            }

            int trav = agent.CurrentStep.Traversable;
            RideUpTheQueue(agent, trav); // a motorcycle, past those standing ahead of it (#935): TrafficSim.Filtering.cs
            if (agent.IsVehicle && m_Queues[trav][0] != agent.Id)
            {
                return; // waits behind its leader; woken when the leader leaves
            }

            agent.Distance = Target(agent);
            agent.Speed = 0f;
            if (IsTurn(trav))
            {
                if (StandsOnTurn(agent))
                {
                    StandOnTurn(agent); // the lane after it is full (#1406): TrafficSim.Boxes.cs
                    return;
                }

                Advance(agent, 0f); // off the turn
                return;
            }

            if (agent.StoppedSince == ulong.MaxValue)
            {
                agent.StoppedSince = Tick;
            }

            if (agent.Granted)
            {
                Advance(agent, 0f);
            }
            else if (agent.RequestedTurn < 0)
            {
                Request(agent);
            }
        }

        float FreeDistance(TrafficAgent agent)
        {
            float target = RunTarget(agent);
            if (agent.Queued || Tick >= agent.FreeExitTick)
            {
                return target;
            }

            float t = (Tick - agent.EnterTick) / (float)math.max(1ul, agent.FreeExitTick - agent.EnterTick);
            return math.lerp(agent.EnterDistance, target, t);
        }

        // Where the step ends for it: its destination, the line it waits at (#1625: TrafficSim.StopLines.cs), or, with its turn, the end of the lane or turn.
        float Target(TrafficAgent agent)
        {
            if (agent.OnLastStep) return agent.Route.EndOffset;
            int trav = agent.CurrentStep.Traversable;
            if (IsTurn(trav) || agent.Granted || !agent.IsVehicle) return LengthOf(trav);
            float place = WaitPlace(agent, trav, agent.Distance);
            return place < agent.Distance ? math.min(agent.Distance, LengthOf(trav)) : place; // one past its line stays where it is
        }

        // A train keeps to its braking for lower speeds ahead (#1002): TrafficSim.TrainBraking.cs.
        float FreeSpeed(TrafficAgent agent, int trav) => BrakeAhead(agent, trav, FreeSpeedHere(agent, trav));

        // The city-wide weather, then the snow on this lane (RoadSnow, ploughed or not), then its road's wear (RoadWear).
        float FreeSpeedHere(TrafficAgent agent, int trav) => EmergencySpeedCap(agent, trav, // through red with care: TrafficSim.Emergency.cs
            math.max(0.5f, math.min(agent.Profile.MaxSpeed, SpeedLimitFor(trav, agent.Mode, agent.Profile.IsHeavy(agent.Mode))) // TrafficSim.Flat.cs
                * WeatherSpeedOf(agent.Mode) * m_Network.SnowSpeedOf(trav, agent.Mode) * m_Network.WearSpeedOf(trav, agent.Mode)));

        /// <summary>
        /// How much of its free speed the weather leaves a mode: all of the loss for
        /// cars, buses and bikes, half for people on foot (they slow on snow and ice,
        /// not much in the rain), none for trams and trains (signalled, on rails).
        /// </summary>
        float WeatherSpeedOf(TravelMode mode) => mode switch
        {
            TravelMode.Car or TravelMode.Bus or TravelMode.Bike => WeatherSpeedFactor,
            TravelMode.Walk => 1f - 0.5f * (1f - WeatherSpeedFactor),
            _ => 1f,
        };

        /// <summary>The weather's time-gap factor for a vehicle: road vehicles only, as for speed.</summary>
        float WeatherHeadwayOf(TravelMode mode) => mode is TravelMode.Car or TravelMode.Bus or TravelMode.Bike ? WeatherHeadwayFactor : 1f;

        /// <summary>
        /// The time-gap factor for a vehicle on a traversable: the weather's, times the
        /// lane's own (longer in road tunnels, <see cref="Lane.HeadwayFactor"/>); road vehicles only.
        /// </summary>
        float HeadwayOf(TravelMode mode, int trav) =>
            WeatherHeadwayOf(mode) * (mode is TravelMode.Car or TravelMode.Bus or TravelMode.Bike ? HeadwayFactorOf(trav) : 1f); // TrafficSim.Flat.cs

        void SwitchMode(TrafficAgent agent, float distance)
        {
            int trav = agent.CurrentStep.Traversable;
            agent.Distance = distance;
            if (m_Detailed[trav])
            {
                agent.Ticked = true;
                agent.EventGeneration++;
                agent.Speed = agent.Queued ? 0f : FreeSpeed(agent, trav);
                agent.Queued = false;
                return;
            }

            agent.Ticked = false;
            agent.EnterDistance = distance;
            bool atLine = distance >= RunTarget(agent) - 0.5f;
            if (atLine && agent.Speed < 0.5f)
            {
                agent.EnterTick = Tick;
                agent.EnterDistance = distance;
                agent.FreeExitTick = Tick;
                OnFreeRunEnd(agent);
            }
            else
            {
                StartFreeRun(agent, distance);
            }
        }

        // ---------------------------------------------------------------- tick mode

        void MoveTicked()
        {
            // Accelerations by place in the active list (ids keep growing; the list does not).
            int count = m_Active.Count;
            if (m_Accel.Length < count)
            {
                m_Accel = new float[math.max(count, m_Accel.Length * 2)];
            }

            GrowFreeSpeeds(m_Accel.Length); // TrafficSim.Flat.cs

            // Accelerations from everyone's positions at the start of the tick...
            if (BurstMovement && m_Cars != null)
            {
                CarAccelerations(count); // the same, from the car table in Burst (#565 round 5, off by default): TrafficSim.Cars.cs
            }
            else if (BurstMovement)
            {
                AccelerationsInBurst(count); // round 4's gather, kept to compare: TrafficSim.Burst.cs
            }

            for (int i = 0; i < count && !BurstMovement; i++)
            {
                m_FreeTrav[i] = -1; // no free speed kept for this place (yet)
                TrafficAgent agent = m_Agents[m_Active[i]];
                if (agent.Ticked && !agent.Finished)
                {
                    m_Accel[i] = agent.IsVehicle ? math.min(VehicleAccel(agent, i), LetInAccel(agent)) : 0f; // LetInAccel: TrafficSim.LaneChanges.cs
                }
            }

            EndPart(TrafficStepPart.CarFollowing);

            // ...then everyone moves (moving never adds to or takes from the active list).
            for (int i = 0; i < count; i++)
            {
                TrafficAgent agent = m_Agents[m_Active[i]];
                if (agent.Ticked && !agent.Finished)
                {
                    MoveOne(agent, m_Accel[i], ReuseWithinTick ? m_FreeTrav[i] : -1, m_FreeSpeed[i]);
                }
            }

            EndPart(TrafficStepPart.Moving);
        }

        /// <param name="knownTrav">The traversable whose free speed the first half kept for this agent (-1: none).</param>
        /// <param name="knownFreeSpeed">That free speed: the same number <see cref="FreeSpeed"/> gives, worked out once a tick (TrafficSim.Flat.cs).</param>
        void MoveOne(TrafficAgent agent, float accel, int knownTrav, float knownFreeSpeed)
        {
            if (m_Incidents.Count > 0 && HoldIfStopped(agent))
            {
                return; // stopped in its lane by a crash or flood water (TrafficSim.Incidents.cs, #580)
            }

            int trav = agent.CurrentStep.Traversable;
            float v0 = trav == knownTrav ? knownFreeSpeed : FreeSpeed(agent, trav);
            float stop = StopLimit(agent);
            float dx;
            if (agent.IsVehicle)
            {
                float v = math.clamp(agent.Speed + accel * Dt, 0f, v0);
                dx = (agent.Speed + v) * 0.5f * Dt;
                agent.Speed = v;
                dx = KeepClear(agent, dx); // never into the vehicle ahead (TrafficSim.Collisions.cs)
            }
            else
            {
                agent.Speed = v0;
                dx = v0 * Dt;
            }

            float room = stop - agent.Distance;
            if (dx >= room)
            {
                dx = math.max(0f, room);
                if (agent.IsVehicle && room < 0.05f)
                {
                    agent.Speed = 0f;
                }
            }

            agent.Distance += dx;
            if (dx > 0.001f)
            {
                agent.LastProgressTick = Tick;
            }

            // Where it waits: the line, or before a stretch kept clear (StopLimit); with its turn, or its destination on this lane, the lane's end.
            float length = agent.OnLastStep || float.IsPositiveInfinity(stop) ? LengthOf(trav) : stop;
            bool atLine = length - agent.Distance < 1.5f;
            if (agent.Speed < 0.1f && atLine)
            {
                if (agent.StoppedSince == ulong.MaxValue)
                {
                    agent.StoppedSince = Tick;
                }
            }
            else
            {
                agent.StoppedSince = ulong.MaxValue;
            }

            // Cross onto the following steps while there is distance left over.
            while (!agent.Finished)
            {
                if (agent.OnLastStep)
                {
                    if (agent.Distance >= agent.Route.EndOffset - 0.01f)
                    {
                        if (TakeWaitingRoute(agent))
                        {
                            continue; // the end of what was left of its way after a road edit: on by its new route, or gone (#1012)
                        }

                        ArriveOrStand(agent);
                    }

                    return;
                }

                length = LengthOf(agent.CurrentStep.Traversable);
                if (agent.Distance < length)
                {
                    return;
                }

                bool onTurn = IsTurn(agent.CurrentStep.Traversable);
                if (!onTurn && !agent.Granted)
                {
                    agent.Distance = length;
                    return;
                }

                Advance(agent, agent.Distance - length);
                if (!agent.Ticked)
                {
                    return;
                }
            }
        }

        /// <summary>Furthest the agent may go this tick on its current step: a stop line, or its destination.</summary>
        float StopLimit(TrafficAgent agent)
        {
            int trav = agent.CurrentStep.Traversable;
            if (agent.OnLastStep)
            {
                return agent.Route.EndOffset;
            }

            if (!IsTurn(trav) && !agent.Granted)
            {
                return agent.IsVehicle ? WaitPlace(agent, trav, agent.Distance) : LengthOf(trav); // TrafficSim.StopLines.cs
            }

            return float.PositiveInfinity;
        }

        /// <summary>Intelligent Driver Model acceleration towards the free speed, behind the vehicle or line ahead.</summary>
        // The inputs (TrafficSim.Flat.cs) and the formula (Core/Traffic/IdmMath.cs) are shared with the Burst job, so both give the same floats.
        // A metro train on moving blocks keeps its braking distance and a margin behind the train ahead (#205).
        // Keeps the free speed it works out for the agent's place in the active list (MoveOne uses it again).
        float VehicleAccel(TrafficAgent agent, int place) => IdmMath.Accel(IdmInputAt(agent, place));

        /// <summary>Bumper gap to the next obstacle (vehicle or stop line) within two steps, its speed, and whether it is a vehicle.</summary>
        // A place held behind a tram at its stop counts too, when it is nearer (#1262, TrafficSim.StopHolds.cs).
        (float gap, float speed, bool vehicle) GapAhead(TrafficAgent agent, int trav)
        {
            (float gap, float speed, bool vehicle) found = GapAheadOf(agent, trav);
            if (m_StopHolds.Count > 0)
            {
                float held = StopHoldGap(agent, trav);
                if (held < found.gap)
                {
                    found = (held, 0f, false);
                }
            }

            if (m_ClearStretches != null)
            {
                // Not onto a stretch kept clear with no room beyond it (#1406): TrafficSim.Boxes.cs.
                float clear = ClearStretchGap(agent, trav);
                if (clear < found.gap) found = (clear, 0f, false);
            }

            if (m_IsShared != null)
            {
                // The others on lanes that share the road past a tram stop (#1286): TrafficSim.SharedStretches.cs.
                (float gap, float speed, bool vehicle) beside = SharedGap(agent, trav);
                if (!beside.vehicle) beside.gap = IdmMath.Plus(beside.gap, agent.Profile.MinGap); // a line, as a stop line counts
                if (beside.gap < found.gap) found = beside;
            }

            return found;
        }

        /// <summary><see cref="GapAhead"/> without the stop holds: vehicles and stop lines.</summary>
        (float gap, float speed, bool vehicle) GapAheadOf(TrafficAgent agent, int trav)
        {
            List<int> queue = m_Queues[trav];
            int index = QueueIndexOf(agent, trav);
            if (index > 0 && m_Filter.Allowed)
            {
                index = FilterAhead(agent, trav, index) + 1; // motorcycles between the queues (#935): TrafficSim.Filtering.cs
            }

            if (index > 0)
            {
                TrafficAgent leader = m_Agents[queue[index - 1]];
                float behind = IdmMath.GapBehind(CurrentDistance(leader), leader.Profile.Length, agent.Distance), speed = LeaderSpeed(leader);
                if (BrakesForLineBehind(agent, leader, trav)) // #1625: TrafficSim.StopLines.cs
                {
                    float line = IdmMath.Plus(IdmMath.Minus(WaitPlace(agent, trav, agent.Distance), agent.Distance), agent.Profile.MinGap);
                    if (Accel(agent, trav, agent.Speed, line, 0f) < Accel(agent, trav, agent.Speed, behind, speed)) return (line, 0f, false);
                }

                return (behind, speed, true);
            }

            // Each sum rounded to a float, as the Burst job does it (IdmMath.Plus and Minus; #565 round 5).
            float ahead = IdmMath.Minus(LengthOf(trav), agent.Distance);
            if (agent.OnLastStep)
            {
                return (float.PositiveInfinity, 0f, false);
            }

            // A stop line counts as a stopped vehicle at the line, less the stopping gap.
            if (!IsTurn(trav) && !agent.Granted)
            {
                ahead = IdmMath.Minus(WaitPlace(agent, trav, agent.Distance), agent.Distance); // its line, not the lane's end (#1625)
                return (IdmMath.Plus(ahead, agent.Profile.MinGap), 0f, false);
            }

            for (int step = agent.Step + 1; step < agent.Route.Steps.Count && step <= agent.Step + 2; step++)
            {
                int next = agent.Route.Steps[step].Traversable;
                List<int> nextQueue = m_Queues[next];
                if (nextQueue.Count > 0)
                {
                    TrafficAgent last = m_Agents[nextQueue[nextQueue.Count - 1]];
                    return (IdmMath.Minus(IdmMath.Plus(ahead, CurrentDistance(last)), last.Profile.Length), LeaderSpeed(last), true);
                }

                bool isLane = !IsTurn(next), waits = isLane && step + 1 < agent.Route.Steps.Count;
                ahead = IdmMath.Plus(ahead, waits ? WaitPlace(agent, next, 0f) : LengthOf(next));
                if (waits)
                {
                    return (IdmMath.Plus(ahead, agent.Profile.MinGap), 0f, false); // next junction's line; we haven't asked for it yet
                }
            }

            return (float.PositiveInfinity, 0f, false);
        }

        float LeaderSpeed(TrafficAgent leader) => leader.Ticked ? leader.Speed : leader.Queued ? 0f : leader.Speed;

        // ---------------------------------------------------------------- junctions

        void MaybeRequest(TrafficAgent agent)
        {
            if (!agent.Spawned || !agent.Ticked || agent.OnLastStep)
            {
                return;
            }

            int trav = agent.CurrentStep.Traversable;
            if (IsTurn(trav))
            {
                return;
            }

            float remaining = (agent.IsVehicle ? WaitPlace(agent, trav, agent.Distance) : LengthOf(trav)) - agent.Distance; // to its line (#1625)
            if (agent.IsVehicle)
            {
                if (m_Queues[trav][0] != agent.Id)
                {
                    return;
                }

                float braking = agent.Speed * agent.Speed / (2f * agent.Profile.Decel);
                if (remaining > math.max(RequestDistance, braking + 5f))
                {
                    return;
                }
            }
            else if (remaining > 0.01f)
            {
                return;
            }

            Request(agent);
        }

        void Request(TrafficAgent agent)
        {
            if (HoldForLaneChange(agent))
            {
                return;
            }

            if (m_Network.IsWet && !AvoidWater(agent))
            {
                return;
            }

            if (!AvoidJams(agent))
            {
                return;
            }

            if (HoldForLaneChange(agent))
            {
                return; // a new way round that starts with a lane change
            }

            RouteStep next = agent.Route.Steps[agent.Step + 1];
            int turn = m_Network.TurnOf(next.Traversable);
            agent.RequestedTurn = turn;
            agent.Granted = false;
            agent.RequestTick = Tick;
            int junction = m_Network.Turns[turn].Intersection;
            m_Waiting[junction].Add(agent.Id);
            m_BusyJunctions.Add(junction);
        }

        /// <summary>
        /// At the end of a lane, before asking for the next turn: if a street
        /// still ahead on the route is now under too much water for the agent,
        /// it looks for another way from here. With none, the trip is given up
        /// (<see cref="TrafficStats.FloodRemovals"/>). Returns whether the agent
        /// should go on to ask for its (possibly new) next turn.
        /// </summary>
        bool AvoidWater(TrafficAgent agent)
        {
            List<RouteStep> steps = agent.Route.Steps;
            bool blocked = false;
            for (int i = agent.Step + 1; i < steps.Count && !blocked; i++)
            {
                int trav = steps[i].Traversable;
                blocked = m_Network.IsFloodedFor(trav, agent.Mode);   // a street, or a turn through a flooded junction
            }

            if (!blocked)
            {
                return true;
            }

            int lane = agent.CurrentStep.Traversable;
            float distance = CurrentDistance(agent);
            float along = agent.CurrentStep.Forward ? distance : LengthOf(lane) - distance;
            Route route = m_Pathfinder.Find(agent.Mode, agent.Profile.MaxSpeed, lane, along, agent.EndLane, agent.EndDistance, null, null,
                agent.Profile.ClassFor(agent.Mode), agent.Profile.RoadClassCost);
            if (route == null || route.Steps[0].Traversable != lane || route.Steps[0].Forward != agent.CurrentStep.Forward)
            {
                Remove(agent);
                Stats.FloodRemovals++;
                return false;
            }

            agent.Route = route;
            agent.Step = 0;
            agent.Distance = distance;
            agent.LastProgressTick = Tick;
            Stats.FloodReroutes++;
            if (agent.OnLastStep)
            {
                // The destination is just ahead on this lane after all (a van or lorry may stand there to load, #542).
                agent.Distance = math.max(distance, Target(agent));
                ArriveOrStand(agent);
                return false;
            }

            return true;
        }

        void AdmitAll()
        {
            if (m_BusyJunctions.Count == 0)
            {
                return;
            }

            // Signals change on their own, so junctions with anyone waiting stay busy.
            List<int> junctions = m_AdmitJunctions; // a scratch list, in junction order (#557)
            junctions.Clear();
            m_AdmitPass++; // tails on turns are kept within this pass only (TrafficSim.Flat.cs)
            TurnTailsForAdmission(); // with Burst admission, every turn's tail at once: TrafficSim.AdmissionBurst.cs
            junctions.AddRange(m_BusyJunctions);
            m_BusyJunctions.Clear();
            foreach (int junction in junctions)
            {
                Admit(junction);
                if (m_Waiting[junction].Count > 0)
                {
                    m_BusyJunctions.Add(junction);
                }
            }
        }

        void Admit(int junction)
        {
            List<int> waiting = m_Waiting[junction];
            if (waiting.Count == 0)
            {
                return;
            }

            m_AdmitOrder ??= new AdmitOrder(this); // one comparer for every junction and tick (#557)
            m_AdmitOrder.Node = m_Network.Intersections[junction];
            waiting.Sort(m_AdmitOrder);

            for (int i = 0; i < waiting.Count; i++)
            {
                TrafficAgent agent = m_Agents[waiting[i]];
                WaitReason reason = CanGo(agent, junction, waiting);
                agent.Waiting = reason;
                if (reason != WaitReason.None)
                {
                    continue;
                }

                waiting.RemoveAt(i);
                i--;
                Grant(agent);
            }
        }

        // Scratch kept from tick to tick so that junctions are admitted without allocating (#557).
        readonly List<int> m_AdmitJunctions = new();
        readonly List<int> m_RingScratch = new();
        readonly Dictionary<int, TrafficAgent> m_GridWaitsFor = new();
        readonly List<int> m_GridLanes = new();
        readonly HashSet<int> m_GridVisited = new();
        readonly List<int> m_GridPath = new();
        readonly Dictionary<int, int> m_GridOnPath = new();
        readonly List<TrafficAgent> m_GridCycle = new();
        AdmitOrder m_AdmitOrder;
        Predicate<int> m_LeftTheNetwork;

        /// <summary>Whether an agent is off the network: finished, or handed over beyond the municipality (one lookup of it).</summary>
        bool LeftTheNetwork(int id)
        {
            TrafficAgent agent = m_Agents[id];
            return agent.Finished || !agent.Spawned;
        }

        /// <summary>
        /// The order a junction's requests are looked at: emergency vehicles first
        /// (TrafficSim.Emergency.cs), then trams where transit has priority
        /// (TrafficSim.TransitPriority.cs), then by when they asked, then by id.
        /// </summary>
        sealed class AdmitOrder : IComparer<int>
        {
            readonly TrafficSim m_Sim;

            /// <summary>The junction being admitted.</summary>
            public Intersection Node;

            public AdmitOrder(TrafficSim sim) => m_Sim = sim;

            public int Compare(int a, int b)
            {
                bool ea = m_Sim.IsEmergencyNow(a), eb = m_Sim.IsEmergencyNow(b);
                if (ea != eb)
                {
                    return ea ? -1 : 1;
                }

                TrafficAgent x = m_Sim.m_Agents[a], y = m_Sim.m_Agents[b];
                int levels = m_Sim.TransitLevelAtJunction(y, Node).CompareTo(m_Sim.TransitLevelAtJunction(x, Node));
                if (levels != 0)
                {
                    return levels;
                }

                int c = x.RequestTick.CompareTo(y.RequestTick);
                return c != 0 ? c : a.CompareTo(b);
            }
        }

        // Of Stats.TollCents, the municipality's since they were last taken. Taken every tick, so never saved.
        long m_CityTollCents;

        /// <summary>The tolls paid on the municipality's own roads since the last call, cents, for its budget; the state's roads keep theirs (issue #1788).</summary>
        public long TakeCityTolls()
        {
            long cents = m_CityTollCents;
            m_CityTollCents = 0;
            return cents;
        }

        void Grant(TrafficAgent agent)
        {
            Turn turn = m_Network.Turns[agent.RequestedTurn];
            bool standsAtLine = !agent.Ticked && agent.Queued && agent.IsVehicle && m_Queues[turn.FromLane][0] == agent.Id;
            float from = standsAtLine ? CurrentDistance(agent) : 0f; // before it has its turn: after that it runs to the lane's end
            agent.Granted = true;
            agent.Waiting = WaitReason.None;
            agent.BlockedLane = -1;
            m_TurnUsers[turn.Id]++;
            CountServed(turn); // adaptive signals measure flows: TrafficSim.Signals.cs
            CountDelay(agent, turn); // how long it waited, for the panels: TrafficSim.TransitPriority.cs
            if (agent.IsVehicle)
            {
                Intersection booth = m_Network.Intersections[turn.Intersection];
                int toll = booth.TollCents;
                if (toll > 0)
                {
                    if (booth.TollIsTheCitys) m_CityTollCents += toll;
                    Stats.TollCents += toll;
                    Stats.TollsPaid++;
                }

                m_Reserved[turn.ToLane] += agent.Profile.Footprint;
            }

            if (standsAtLine && LengthOf(turn.FromLane) - from > 0.01f)
            {
                agent.Distance = from;
                StartFreeRun(agent, from); // from its line to the end of the lane first (#1625), then onto the turn (OnFreeRunEnd)
            }
            else if (!agent.Ticked && agent.Queued)
            {
                Advance(agent, 0f);
            }
        }

        WaitReason CanGo(TrafficAgent agent, int junction, List<int> waiting)
        {
            Intersection node = m_Network.Intersections[junction];
            Turn turn = m_Network.Turns[agent.RequestedTurn];
            bool walking = !agent.IsVehicle;

            // A movable bridge open (or about to open) for boats: everyone waits at its barriers, trains and people on foot too (#39).
            if (m_BarredLanes.Count > 0 && m_BarredLanes.Contains(turn.ToLane))
            {
                return WaitReason.Barrier;
            }

            // A railway route held at danger by the train service (#1148, TrafficSim.RouteHolds.cs).
            if (m_HeldTurns.Count > 0 && m_HeldTurns.Contains(turn.Id))
            {
                return WaitReason.Barrier;
            }

            // A tram-train in the street before railway blocks it does not have yet (#1278, TrafficSim.RouteHolds.cs).
            if (m_HeldVehicles.Count > 0 && VehicleHeldAt(agent.Id) == turn.Id)
            {
                return WaitReason.Barrier;
            }

            // A tram at the signal before single track another tram holds (#1259, #1263; TrafficSim.TramBlocks.cs).
            if (HeldAtTramBlock(agent, turn))
            {
                return WaitReason.Barrier;
            }

            // A tram before facing points that do not lie its way yet, or are still moving (#1295; TrafficSim.TramSignals.cs).
            if (HeldAtPoints(agent, turn))
            {
                return WaitReason.Barrier;
            }

            if (turn.Kind == TurnKind.SidewalkCorner)
            {
                return WaitReason.None;
            }

            // Barriers down: road users and people on foot wait for the train; a tram-train on the railway goes by its signals (#1278).
            if (agent.Mode != TravelMode.Train && m_ClosedCrossings.Contains(junction) && !(agent.Mode == TravelMode.Tram && OnMainLine(turn)))
            {
                return WaitReason.Barrier;
            }

            // Everyone else gives way to a waiting emergency vehicle; it gives way to none (TrafficSim.Emergency.cs).
            if (GivesWayToEmergency(agent, turn, waiting))
            {
                return WaitReason.GiveWay;
            }

            bool emergency = IsEmergencyNow(agent.Id);

            // Away from lights, where trams have right of way: road users give way to them, and they to trams only (TrafficSim.TransitPriority.cs).
            if (GivesWayToTram(agent, node, turn, waiting))
            {
                return WaitReason.GiveWay;
            }

            bool tramFirst = TramHasRightOfWay(agent, node);

            // Away from lights: without priority, people cross only in a gap.
            if (walking && node.Control != IntersectionControl.Signal && !PedestrianGoesFirst(agent, turn) &&
                VehicleAboutToGo(turn, waiting))
            {
                return WaitReason.GiveWay;
            }

            switch (node.Control)
            {
                case IntersectionControl.Signal:
                {
                    (int stage, SignalPhase phase, int ticksLeft) = SignalState(junction); // the plan, or a pre-emption
                    if (phase != SignalPhase.Green || !node.Signals.Allows(stage, turn.Id, out bool isProtected))
                    {
                        WaitReason onRed = emergency ? EmergencyOnRed(agent, junction, turn) : TurnOnRed(agent, node, turn, waiting, stage, phase == SignalPhase.Green);
                        if (onRed != WaitReason.None)
                        {
                            return onRed;
                        }

                        break; // turning on red, as any other movement, still waits for a clear junction and room
                    }

                    if (walking && ticksLeft < turn.Length / agent.Profile.MaxSpeed / Dt)
                    {
                        return WaitReason.Signal; // don't start crossing on a flashing man
                    }

                    if (!walking && ComesToTheLineOnRed(agent, turn, node, stage, ticksLeft)) // from before a stretch kept clear (#1625): TrafficSim.StopLines.cs
                    {
                        return WaitReason.Signal;
                    }

                    if (!isProtected && YieldsTo(agent, turn, waiting, Precedence.ProtectedGreen, node, stage))
                    {
                        return WaitReason.GiveWay;
                    }

                    break;
                }

                case IntersectionControl.StopSign:
                {
                    bool mustStop = !walking && !emergency && !tramFirst && node.MustStop(turn.FromLane);
                    int stopTicks = node.StopTicks > 0 ? node.StopTicks : StopTicks;
                    if (mustStop && (agent.StoppedSince == ulong.MaxValue || Tick - agent.StoppedSince < (ulong)stopTicks))
                    {
                        return WaitReason.StopSign;
                    }

                    // Priority over other traffic is none over a zebra: the major road gives way there too.
                    if (!walking && !emergency && PedestrianWaiting(turn, waiting))
                    {
                        return WaitReason.GiveWay;
                    }

                    bool givesWay = mustStop || !walking && !emergency && node.MustYield(turn.FromLane);
                    if (givesWay && YieldsTo(agent, turn, waiting, Precedence.MajorRoad, node, 0))
                    {
                        return WaitReason.GiveWay;
                    }

                    break;
                }

                case IntersectionControl.Roundabout:
                {
                    if (walking || emergency) // an emergency vehicle goes once its way is clear; the others give way to it
                    {
                        break;
                    }

                    if (PedestrianWaiting(turn, waiting))
                    {
                        return WaitReason.GiveWay;
                    }

                    // Entries give way to the ring (or, where entering traffic goes first, the ring to entries):
                    // to traffic waiting at the node, or about to reach it. A ring that gives way doesn't wait
                    // for an entry that has no room to go, nor for any for longer than a while.
                    bool patienceOver = node.RingGivesWay && Tick - agent.RequestTick > (ulong)GiveWayPatienceTicks;
                    if (node.MustYield(turn.FromLane) && !patienceOver &&
                        (YieldsTo(agent, turn, waiting, Precedence.Ring, node, 0) ||
                         !tramFirst && PriorityTrafficComing(node, turn)))
                    {
                        return WaitReason.GiveWay;
                    }

                    break;
                }

                default:
                {
                    if (!walking && !emergency && (tramFirst ? PedestrianWaiting(turn, waiting) : GivesWayUncontrolled(agent, turn, waiting)))
                    {
                        return WaitReason.GiveWay;
                    }

                    break;
                }
            }

            if (!walking && StartOfTurnTaken(turn)) // one standing on another turn from this lane (#1406): TrafficSim.Boxes.cs
            {
                return WaitReason.Conflict;
            }

            if (ConflictInUse(turn)) // a crossing turn in use, or a long vehicle's tail still on it: TrafficSim.AdmissionBurst.cs
            {
                return WaitReason.Conflict;
            }

            if (!walking)
            {
                float footprint = agent.Profile.Footprint;
                float length = RoomOf(turn.ToLane); // up to its line, less what is kept clear: TrafficSim.Boxes.cs
                float reserved = m_Reserved[turn.ToLane];
                if (reserved > 0f && length - reserved < footprint && !MayStandOnTurn(agent, node, turn)) // #1406: TrafficSim.Boxes.cs
                {
                    agent.BlockedLane = turn.ToLane;
                    return WaitReason.NoRoom;
                }

                if (node.RingGivesWay && !node.MustYield(turn.FromLane) && IsRingThatGivesWay(turn.ToLane) &&
                    !MayTakeRoomOnTheRing(agent, turn.ToLane))
                {
                    agent.BlockedLane = -1; // waiting for the ring, not part of a cycle of full lanes
                    return WaitReason.NoRoom;
                }

                if (WouldFillTheRing(agent, node, turn)) // from behind a line it comes on too slowly to leave that to its gap (#1625): TrafficSim.StopLines.cs
                {
                    agent.BlockedLane = -1;
                    return WaitReason.NoRoom;
                }
            }

            agent.BlockedLane = -1;
            return WaitReason.None;
        }

        /// <summary>Whether a lane is part of a roundabout's ring that gives way to entering traffic.</summary>
        bool IsRingThatGivesWay(int lane)
        {
            Intersection end = m_Network.Intersections[m_Network.Lanes[lane].To];
            return end.RingGivesWay && end.MustYield(lane);
        }

        /// <summary>
        /// Where entering traffic goes first, a ring would fill to the last place and lock
        /// solid: nobody on it could move up. An entry therefore leaves room for one car
        /// somewhere on the ring ("bubble" flow control), counting itself on
        /// <paramref name="lane"/>, the ring lane it enters. And it leaves the room to an
        /// entry that has waited <see cref="EntryTurnTicks"/> longer, or the entry just
        /// after a busy exit would take every place and starve the others.
        /// </summary>
        bool MayTakeRoomOnTheRing(TrafficAgent agent, int lane)
        {
            float spare = AgentProfile.Car.Footprint;
            bool roomLeft = false;
            List<int> ring = m_RingScratch; // kept from call to call (#557)
            ring.Clear();
            ring.Add(lane);
            for (int i = 0; i < ring.Count; i++)
            {
                int at = ring[i];
                float taken = m_Reserved[at] + (at == lane ? agent.Profile.Footprint : 0f);
                roomLeft |= RoomOf(at) - taken >= spare || taken < 0.01f && LengthOf(at) >= spare; // an empty one has room for one whatever lies before its line (#1625)

                int end = m_Network.Lanes[at].To;
                foreach (int id in m_Waiting[end])
                {
                    TrafficAgent other = m_Agents[id];
                    if (other.Waiting == WaitReason.NoRoom && other.IsVehicle && other.RequestTick + (ulong)EntryTurnTicks < agent.RequestTick)
                    {
                        Turn wanted = m_Network.Turns[other.RequestedTurn];
                        if (!m_Network.Intersections[end].MustYield(wanted.FromLane) && IsRingThatGivesWay(wanted.ToLane))
                        {
                            return false;
                        }
                    }
                }

                foreach (int id in m_Network.Intersections[m_Network.Lanes[at].To].Turns)
                {
                    Turn onward = m_Network.Turns[id];
                    if (onward.FromLane == at && !ring.Contains(onward.ToLane) && IsRingThatGivesWay(onward.ToLane))
                    {
                        ring.Add(onward.ToLane);
                    }
                }
            }

            return roomLeft;
        }

        /// <summary>
        /// Turning on red (the ruleset's <c>turn_on_red</c>, or a sign at the junction): a road
        /// vehicle facing red may turn to the near side once it has stopped at the line for
        /// <see cref="StopTicks"/>, and then gives way to everyone the signal lets go, people
        /// crossing included: those waiting at the junction and vehicles about to reach it.
        /// <see cref="WaitReason.None"/> when it may go (the usual conflict and room checks
        /// still apply), else why it waits.
        /// </summary>
        WaitReason TurnOnRed(TrafficAgent agent, Intersection node, Turn turn, List<int> waiting, int stage, bool green)
        {
            if (agent.Mode == TravelMode.Tram || agent.Mode == TravelMode.Train || !m_Network.MayTurnOnRed(node, turn))
            {
                return WaitReason.Signal;
            }

            if (agent.StoppedSince == ulong.MaxValue || Tick - agent.StoppedSince < (ulong)StopTicks)
            {
                return WaitReason.Signal;
            }

            // In amber and all-red nobody is let go, so only those already in the junction (the conflict check) matter.
            if (green && (YieldsTo(agent, turn, waiting, Precedence.Green, node, stage) ||
                          GreenTrafficComing(node, turn, stage)))
            {
                return WaitReason.GiveWay;
            }

            return WaitReason.None;
        }

        /// <summary>
        /// Whether a vehicle on a lane the signal shows green to will reach the node within
        /// <see cref="RoundaboutCriticalGap"/> and take a turn that conflicts with ours.
        /// </summary>
        bool GreenTrafficComing(Intersection node, Turn turn, int stage)
        {
            foreach (int id in node.Turns)
            {
                Turn other = m_Network.Turns[id];
                if (other.IsWalking || !turn.ConflictsWith(id) || !node.Signals.Allows(stage, id, out _))
                {
                    continue;
                }

                int lane = other.FromLane;
                if (ApproachingWithin(m_Network.LaneTraversable(lane), m_Network.Lanes[lane].Length, 0f, id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a lane is on the major road of a priority junction (neither stop nor yield sign).</summary>
        static bool HasPriority(Intersection node, int lane) => !node.MustStop(lane) && !node.MustYield(lane);

        /// <summary>Who goes before a waiting agent at a junction, for <see cref="YieldsTo"/> (a rule, not a delegate: nothing allocated per agent, #557).</summary>
        enum Precedence : byte
        {
            /// <summary>At signals: those the stage shows a protected green.</summary>
            ProtectedGreen,

            /// <summary>Turning on red: everyone the stage lets go.</summary>
            Green,

            /// <summary>At stop and give-way signs: vehicles on the major road.</summary>
            MajorRoad,

            /// <summary>At roundabouts: vehicles on lanes that do not give way (not an entry with no room, where the ring gives way).</summary>
            Ring,
        }

        /// <summary>Whether <paramref name="other"/>, waiting at <paramref name="node"/>, goes first under <paramref name="rule"/>.</summary>
        bool GoesFirst(Precedence rule, Intersection node, int stage, TrafficAgent other)
        {
            switch (rule)
            {
                case Precedence.ProtectedGreen:
                    return node.Signals.Allows(stage, other.RequestedTurn, out bool isProtected) && isProtected;
                case Precedence.Green:
                    return node.Signals.Allows(stage, other.RequestedTurn, out _);
                case Precedence.MajorRoad:
                    return other.IsVehicle && HasPriority(node, m_Network.Turns[other.RequestedTurn].FromLane);
                default:
                    return other.IsVehicle && !(node.RingGivesWay && other.Waiting == WaitReason.NoRoom) &&
                           !node.MustYield(m_Network.Turns[other.RequestedTurn].FromLane);
            }
        }

        /// <summary>Whether another waiting agent with a conflicting turn goes first under <paramref name="rule"/>.</summary>
        bool YieldsTo(TrafficAgent agent, Turn turn, List<int> waiting, Precedence rule, Intersection node, int stage)
        {
            if (IsEmergencyNow(agent.Id))
            {
                return false; // an emergency vehicle gives way to none waiting; they give way to it (TrafficSim.Emergency.cs)
            }

            bool tramFirst = TramHasRightOfWay(agent, node); // a tram gives way to other trams only (TrafficSim.TransitPriority.cs)
            foreach (int id in waiting)
            {
                if (id == agent.Id)
                {
                    continue;
                }

                TrafficAgent other = m_Agents[id];
                if (tramFirst && other.Mode != TravelMode.Tram)
                {
                    continue;
                }

                if (turn.ConflictsWith(other.RequestedTurn) && GoesFirst(rule, node, stage, other))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a pedestrian who goes first waits at a crossing this turn passes over.</summary>
        bool PedestrianWaiting(Turn turn, List<int> waiting)
        {
            foreach (int id in waiting)
            {
                TrafficAgent other = m_Agents[id];
                if (!other.IsVehicle && turn.ConflictsWith(other.RequestedTurn) &&
                    PedestrianGoesFirst(other, m_Network.Turns[other.RequestedTurn]))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether a waiting pedestrian goes before vehicles: at a zebra where the ruleset
        /// says so, and anywhere once they have waited <see cref="PedestrianPatienceTicks"/>.
        /// </summary>
        bool PedestrianGoesFirst(TrafficAgent pedestrian, Turn crossing) =>
            crossing.Marked && m_Network.PedestriansFirstAtCrossings || Tick - pedestrian.RequestTick > (ulong)PedestrianPatienceTicks;

        /// <summary>
        /// Whether a vehicle near enough to have asked for its turn would go over this
        /// crossing now. One held by something else (no room, a sign, giving way) leaves
        /// a gap to cross in.
        /// </summary>
        bool VehicleAboutToGo(Turn crossing, List<int> waiting)
        {
            foreach (int id in waiting)
            {
                TrafficAgent other = m_Agents[id];
                if (other.IsVehicle && (other.Waiting == WaitReason.None || other.Waiting == WaitReason.Conflict) &&
                    crossing.ConflictsWith(other.RequestedTurn))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gap acceptance at a roundabout: whether a vehicle with priority (on a lane
        /// into this node that does not give way, or on the turn just before it) will reach
        /// the node within <see cref="RoundaboutCriticalGap"/> and then takes a turn that
        /// conflicts with ours. Vehicles already waiting at the line are handled by the
        /// request queue.
        /// </summary>
        bool PriorityTrafficComing(Intersection node, Turn turn)
        {
            foreach (int id in node.Turns)
            {
                Turn ringTurn = m_Network.Turns[id];
                if (node.MustYield(ringTurn.FromLane) || !turn.ConflictsWith(ringTurn.Id))
                {
                    continue;
                }

                int lane = ringTurn.FromLane;
                float laneLength = m_Network.Lanes[lane].Length;
                List<int> queue = m_Queues[m_Network.LaneTraversable(lane)];
                if (node.RingGivesWay && queue.Count > 0 && m_Agents[queue[0]].Waiting == WaitReason.NoRoom)
                {
                    continue; // an entry with no room can't go, nor can anyone behind it
                }

                if (ApproachingWithin(m_Network.LaneTraversable(lane), laneLength, 0f, ringTurn.Id))
                {
                    return true;
                }

                // Short lanes: also look at the turns feeding the lane at the node upstream.
                Intersection upstream = m_Network.Intersections[m_Network.Lanes[lane].From];
                foreach (int up in upstream.Turns)
                {
                    Turn feed = m_Network.Turns[up];
                    if (feed.ToLane == lane && ApproachingWithin(m_Network.TurnTraversable(up), feed.Length, laneLength, ringTurn.Id))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Whether a vehicle on the traversable, <paramref name="beyond"/> metres more from
        /// its end to the node, reaches the node within the critical gap and goes on
        /// through <paramref name="turn"/> there; <paramref name="tramsOnly"/>: only a tram counts.
        /// </summary>
        bool ApproachingWithin(int traversable, float length, float beyond, int turn, bool tramsOnly = false)
        {
            foreach (int id in m_Queues[traversable])
            {
                TrafficAgent q = m_Agents[id];
                if (!q.IsVehicle || q.Finished)
                {
                    continue;
                }

                float remaining = length - CurrentDistance(q) + beyond;
                float speed = q.Ticked ? math.max(q.Speed, MinGapSpeed) : m_Network.SpeedLimitOf(traversable);
                if (remaining / speed > RoundaboutCriticalGap)
                {
                    break; // the ones behind are further away
                }

                if (tramsOnly && q.Mode != TravelMode.Tram) continue;
                if (q.Granted && q.RequestedTurn == turn || NextTurn(q, traversable) == turn)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The turn an agent takes at the end of its lane (or, on a turn, at the end of the lane after it), or -1.</summary>
        int NextTurn(TrafficAgent agent, int traversable)
        {
            for (int s = agent.Step; s < agent.Route.Steps.Count; s++)
            {
                int trav = agent.Route.Steps[s].Traversable;
                if (trav == traversable)
                {
                    // Skip ahead past the step we are on, to the next turn.
                    for (int n = s + 1; n < agent.Route.Steps.Count; n++)
                    {
                        int next = agent.Route.Steps[n].Traversable;
                        if (IsTurn(next))
                        {
                            return m_Network.TurnOf(next);
                        }
                    }

                    return -1;
                }
            }

            return -1;
        }

        bool GivesWayUncontrolled(TrafficAgent agent, Turn turn, List<int> waiting)
        {
            // Pedestrians who go first (zebra crossings, where the ruleset says so) come before any rule between vehicles.
            if (PedestrianWaiting(turn, waiting))
            {
                return true;
            }

            PriorityRule rule = m_Network.Priority;
            if (rule == PriorityRule.FirstCome || Tick - agent.RequestTick > (ulong)GiveWayPatienceTicks)
            {
                return false;
            }

            float2 heading = m_Network.Lanes[turn.FromLane].Path.EndHeading;
            foreach (int id in waiting)
            {
                if (id == agent.Id)
                {
                    continue;
                }

                TrafficAgent other = m_Agents[id];
                if (!other.IsVehicle)
                {
                    continue;
                }

                Turn otherTurn = m_Network.Turns[other.RequestedTurn];
                if (!turn.ConflictsWith(otherTurn.Id))
                {
                    continue;
                }

                float2 otherHeading = m_Network.Lanes[otherTurn.FromLane].Path.EndHeading;
                float cross = heading.x * otherHeading.y - heading.y * otherHeading.x;

                // A vehicle coming from our right travels to our left (anticlockwise of our heading).
                if (rule == PriorityRule.YieldToRight && cross > 0.5f || rule == PriorityRule.YieldToLeft && cross < -0.5f)
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- gridlock

        /// <summary>
        /// Finds cycles of full lanes (each front vehicle waiting for room on the next
        /// lane of the cycle) and breaks each by rerouting one vehicle away from its
        /// blocked turn, or, when there's no other way, taking it off the network.
        /// Also removes agents that haven't moved for <see cref="StuckTicks"/>.
        /// </summary>
        void ResolveGridlock()
        {
            Gridlocks.Forget(Tick);
            Dictionary<int, TrafficAgent> waitsFor = m_GridWaitsFor; // scratch kept from second to second (#557)
            waitsFor.Clear();
            foreach (List<int> list in m_Waiting)
            {
                foreach (int id in list)
                {
                    TrafficAgent agent = m_Agents[id];
                    if (agent.IsVehicle && Tick - agent.RequestTick >= (ulong)GridlockTicks && FullLaneBefore(agent) >= 0) // TrafficSim.Boxes.cs
                    {
                        waitsFor[agent.CurrentStep.Traversable] = agent;
                    }
                }
            }

            if (waitsFor.Count > 0)
            {
                List<int> lanes = m_GridLanes;
                lanes.Clear();
                lanes.AddRange(waitsFor.Keys);
                lanes.Sort();
                HashSet<int> visited = m_GridVisited;
                visited.Clear();
                List<int> path = m_GridPath;
                Dictionary<int, int> onPath = m_GridOnPath;
                foreach (int startLane in lanes)
                {
                    if (visited.Contains(startLane))
                    {
                        continue;
                    }

                    path.Clear();
                    onPath.Clear();
                    int lane = startLane;
                    while (waitsFor.TryGetValue(lane, out TrafficAgent agent) && !visited.Contains(lane))
                    {
                        visited.Add(lane);
                        onPath[lane] = path.Count;
                        path.Add(lane);
                        lane = FullLaneBefore(agent);
                    }

                    if (!onPath.TryGetValue(lane, out int cycleStart))
                    {
                        continue;
                    }

                    Stats.GridlocksFound++;
                    List<TrafficAgent> cycle = m_GridCycle;
                    cycle.Clear();
                    for (int i = cycleStart; i < path.Count; i++)
                    {
                        cycle.Add(waitsFor[path[i]]);
                    }

                    cycle.Sort((a, b) => a.Id.CompareTo(b.Id));
                    BreakGridlock(cycle);
                }
            }

            foreach (int id in m_Active)
            {
                TrafficAgent agent = m_Agents[id];
                bool still = agent.Ticked || agent.Queued; // an event-mode agent on its free run is moving
                if (!agent.Finished && still && !agent.Standing && Tick - agent.LastProgressTick > (ulong)StuckTicks) // loading at the kerb is not stuck
                {
                    Remove(agent);
                    Stats.StuckRemovals++;
                }
            }
        }

        /// <summary>The first vehicle of the cycle (by id) with another way round reroutes; if none has one, the first is taken off (<see cref="TakeOffInGridlock"/>).</summary>
        void BreakGridlock(List<TrafficAgent> cycle)
        {
            foreach (TrafficAgent agent in cycle)
            {
                int lane = agent.CurrentStep.Traversable;
                float distance = CurrentDistance(agent);
                Route route = m_Pathfinder.Find(agent.Mode, agent.Profile.MaxSpeed, lane, distance, agent.EndLane, agent.EndDistance,
                    new[] { agent.RequestedTurn }, agent.Profile.LaneFilter, agent.Profile.ClassFor(agent.Mode), agent.Profile.RoadClassCost);
                if (route == null || route.Steps.Count < 2)
                {
                    continue;
                }

                CancelRequest(agent);
                agent.Route = route;
                agent.Step = 0;
                agent.Distance = distance;
                agent.LastProgressTick = Tick;
                if (!agent.Ticked)
                {
                    OnFreeRunEnd(agent);
                }

                Stats.Reroutes++;
                return;
            }

            TakeOffInGridlock(cycle[0]);
        }

        /// <summary>
        /// Takes a gridlocked vehicle off the road. It goes again from where it was after
        /// <see cref="GridlockLog.RetryDelay"/>, up to <see cref="GridlockLog.MaxRetries"/> times;
        /// after that, or when there is no way on from there, its trip is given up. Either way
        /// the removal is recorded at the junction it was waiting at (<see cref="Gridlocks"/>).
        /// A queued trip stays pending, not finished, so whoever sent it hears of it once, when it really ends.
        /// </summary>
        void TakeOffInGridlock(TrafficAgent agent)
        {
            float3 at;
            if (agent.RequestedTurn >= 0)
            {
                at = m_Network.Intersections[m_Network.Turns[agent.RequestedTurn].Intersection].Position;
            }
            else
            {
                GetPose(agent, out at, out _);
            }

            Route route = null;
            if (GridlockLog.MayRetry(agent.GridlockRetries))
            {
                OnLane(agent, out int lane, out float along);
                route = m_Pathfinder.Find(agent.Mode, agent.Profile.MaxSpeed, lane, along, agent.EndLane, agent.EndDistance, agent.Profile.BannedTurns, agent.Profile.LaneFilter,
                    agent.Profile.ClassFor(agent.Mode), agent.Profile.RoadClassCost);
            }

            Gridlocks.Record(at.x, at.y, at.z, route == null, Tick);
            if (route == null)
            {
                Remove(agent);
                Stats.GridlockRemovals++;
                return;
            }

            CancelRequest(agent);
            Leave(agent);
            int slot = m_Active.BinarySearch(agent.Id);
            if (slot >= 0)
            {
                m_Active.RemoveAt(slot);
            }

            agent.GridlockRetries++;
            agent.EventGeneration++; // any event of its free run no longer counts
            agent.Spawned = false;
            agent.Ticked = false;
            agent.Queued = false;
            agent.Route = route;
            agent.Step = 0;
            agent.Distance = route.StartOffset;
            agent.Speed = 0f;
            agent.DepartTick = Tick + GridlockLog.RetryDelay(agent.GridlockRetries);
            m_Pending.Add(agent.Id);
            Stats.GridlockRetries++;
        }

        static bool InArea(Polyline path, float4 area)
        {
            float3 mid = path.PointAt(path.Length * 0.5f);
            return mid.x >= area.x && mid.z >= area.y && mid.x <= area.z && mid.z <= area.w;
        }

        bool InViews(Polyline path)
        {
            float3 mid = path.PointAt(path.Length * 0.5f);
            return Views.Contains(mid.x, mid.z);
        }
    }
}
