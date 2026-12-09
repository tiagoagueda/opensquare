using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What a lane signal shows drivers coming up to it (issue #926).</summary>
    public enum LaneSignalLight : byte
    {
        /// <summary>Green: in you go.</summary>
        Go,

        /// <summary>Red (a red cross over a reversible lane): not this way.</summary>
        Stop,

        /// <summary>Amber, flashing: the lane is clearing before it changes its way.</summary>
        Clearing,
    }

    /// <summary>A lane signal to draw: where it is, which way the traffic it faces comes, what it shows, and whether it hangs over the lane.</summary>
    public struct LaneSignal
    {
        public float3 At;
        public float3 Facing;
        public LaneSignalLight Light;

        /// <summary>Over the lane on a gantry (a reversible lane); otherwise on a post beside it (a road taken in turns).</summary>
        public bool Overhead;

        /// <summary>The lane's width, metres (the gantry's span over it).</summary>
        public float Width;
    }

    /// <summary>
    /// Runs reversible lanes and roads taken in turns (issue #926, <see cref="LaneControlRules"/>,
    /// set with <see cref="LaneControlEditor"/>). Every tick, after the lanes are built and before
    /// the traffic moves, while the traffic is on the city's own lanes:
    /// <list type="bullet">
    /// <item><b>Reversible lanes.</b> When a lane's hours turn, it is barred to newcomers both ways
    /// (<see cref="TrafficSim.SetLaneBarred"/>: those on it drive off, nobody changes into it),
    /// and once it is empty and has been closed <see cref="LaneControlRules.MinClearSeconds"/> it
    /// changes its way: its <see cref="LaneControlEntry.Applied"/> flips, the lanes are built again
    /// that way (<see cref="LaneControlEditor.WithAppliedDirections"/>, so routes and turns follow
    /// it) and it opens.</item>
    /// <item><b>Roads taken in turns.</b> Segments taken in turns and joined end to end with nothing
    /// else at their nodes are one road, with signals at its two ends. Green one way for the
    /// player's green that way (<see cref="LaneControlRules.GreenSeconds"/> until set), red both ways
    /// while the road clears, then the other way: the entry lanes at each end are barred while their signal is red, and a green
    /// waits until nobody going the other way is still on the road. Routes count the expected wait
    /// at the signals to enter it (<see cref="ApplyWaits"/>, <see cref="TrafficNetwork.EntryWaitOf"/>).</item>
    /// </list>
    /// Deterministic: by the simulation clock and the traffic on the lanes, in lane order; the only
    /// state, each reversible lane's way and clearing start, is on its segment and saved. A city
    /// with no lane controls is untouched.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(LaneNetworkSystem))]
    [UpdateAfter(typeof(MovableBridgeSystem))]
    [UpdateBefore(typeof(TrafficSystem))]
    public partial class LaneControlSystem : SystemBase
    {
        /// <summary>A road taken in turns: its segments end to end, its lanes each way, and its signal timing.</summary>
        public sealed class AlternatingSite
        {
            /// <summary>The key of its first segment, for the stagger of its cycle.</summary>
            public ulong Key;

            /// <summary>Lane-network lanes going along it (from its first segment's start), and the other way; the entry lanes at each end.</summary>
            public readonly List<int> Along = new List<int>(), Against = new List<int>();
            public readonly List<int> AlongEntry = new List<int>(), AgainstEntry = new List<int>();

            public float Length;
            public float SpeedLimit;

            /// <summary>The green going along and against it (the player's, from its first segment), and the all-red between, seconds.</summary>
            public int GreenAlong, GreenAgainst, Clearance;

            public int Cycle => LaneControlRules.CycleSeconds(GreenAlong, GreenAgainst, Clearance);

            /// <summary>The mean wait to enter it going along it, and going against it.</summary>
            public float ExpectedWaitAlong => LaneControlRules.ExpectedWaitSeconds(GreenAlong, GreenAgainst, Clearance);
            public float ExpectedWaitAgainst => LaneControlRules.ExpectedWaitSeconds(GreenAgainst, GreenAlong, Clearance);
        }

        /// <summary>A reversible lane as the lanes are built now: its segment, strip and lane-network lane (-1 when it has none).</summary>
        struct ReversibleLane
        {
            public Entity Segment;
            public int Strip;
            public int RoadLane;
        }

        EntityQuery m_Controlled;
        LaneNetwork m_SitesFor;
        TrafficNetwork m_LanesFor;
        TrafficSim m_BarredOn;
        readonly List<AlternatingSite> m_Sites = new List<AlternatingSite>();
        readonly List<ReversibleLane> m_Reversible = new List<ReversibleLane>();
        readonly Dictionary<long, int> m_TrafficLane = new Dictionary<long, int>();
        readonly HashSet<int> m_Barred = new HashSet<int>();
        readonly HashSet<int> m_WantBarred = new HashSet<int>();
        readonly List<int> m_Unbar = new List<int>();

        /// <summary>The lane signals to draw this tick (the views read them).</summary>
        public readonly List<LaneSignal> Signals = new List<LaneSignal>();

        /// <summary>The moveable barriers to draw: each a line on the road between the two directions.</summary>
        public readonly List<Bezier3> Barriers = new List<Bezier3>();

        /// <summary>Changes whenever <see cref="Barriers"/> do, so a view builds them again.</summary>
        public uint BarrierRevision { get; private set; }

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            m_Controlled = GetEntityQuery(ComponentType.ReadOnly<LaneControlEntry>());
        }

        protected override void OnUpdate()
        {
            TrafficSystem traffic = World.GetExistingSystemManaged<TrafficSystem>();
            TrafficSim sim = traffic?.Sim;
            if (m_Controlled.IsEmpty)
            {
                Forget(sim);
                return;
            }

            LaneNetworkSingleton singleton = LaneNetworkSystem.Get(EntityManager);
            if (singleton?.Network == null || sim == null || !traffic.FollowsRoads)
            {
                return; // the traffic is not on these lanes yet: it keeps the barriers it has
            }

            if (sim != m_BarredOn)
            {
                m_Barred.Clear(); // a rebuilt traffic carries the old barriers for its first step only
                m_BarredOn = sim;
            }

            if (singleton.Network != m_SitesFor || sim.Network != m_LanesFor)
            {
                FindSites(singleton, sim.Network);
            }

            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            long second = (long)(clock.Tick / (ulong)SimConstants.TicksPerSecond);
            int minute = (int)((clock.CalendarMs - GameCalendar.DayNumber(clock.CalendarMs) * GameCalendar.MsPerDay) / 60_000L);
            m_WantBarred.Clear();
            Signals.Clear();
            StepReversible(singleton.Network, sim, second, minute);
            StepAlternating(singleton.Network, sim, second);

            // Barriers this system put up and no longer wants come down; the rest go up (each set only when it changes).
            m_Unbar.Clear();
            foreach (int lane in m_Barred)
            {
                if (!m_WantBarred.Contains(lane)) m_Unbar.Add(lane);
            }

            m_Unbar.Sort();
            foreach (int lane in m_Unbar)
            {
                sim.SetLaneBarred(lane, false);
                m_Barred.Remove(lane);
            }

            var up = new List<int>(m_WantBarred);
            up.Sort();
            foreach (int lane in up)
            {
                if (!sim.IsLaneBarred(lane)) sim.SetLaneBarred(lane, true);
                m_Barred.Add(lane);
            }
        }

        /// <summary>No lane controls left: the barriers this system put up come down.</summary>
        void Forget(TrafficSim sim)
        {
            if (sim != null && sim == m_BarredOn)
            {
                var lanes = new List<int>(m_Barred);
                lanes.Sort();
                foreach (int lane in lanes) sim.SetLaneBarred(lane, false);
            }

            m_Barred.Clear();
            m_Sites.Clear();
            m_Reversible.Clear();
            Signals.Clear();
            if (Barriers.Count > 0)
            {
                Barriers.Clear();
                BarrierRevision++;
            }

            m_SitesFor = null;
            m_LanesFor = null;
        }

        // ------------------------------------------------------------------ reversible lanes

        void StepReversible(LaneNetwork network, TrafficSim sim, long second, int minute)
        {
            EntityManager em = EntityManager;
            foreach (ReversibleLane r in m_Reversible)
            {
                if (!em.Exists(r.Segment) || !em.HasBuffer<LaneControlEntry>(r.Segment)) continue;
                CrossSection section = SegmentCrossSection.Read(em, r.Segment);
                if (section == null || r.Strip >= section.Lanes.Count) continue;
                LaneSpec drawn = section.Lanes[r.Strip];
                DynamicBuffer<LaneControlEntry> buffer = em.GetBuffer<LaneControlEntry>(r.Segment);
                int at = -1;
                for (int i = 0; i < buffer.Length; i++)
                {
                    if (buffer[i].Kind == LaneControlKind.Reversible && buffer[i].Strip == r.Strip) at = i;
                }

                if (at < 0 || !LaneControlRules.CanReverse(drawn.Type, drawn.Direction)) continue;
                LaneControlEntry entry = buffer[at];
                int lane = r.RoadLane >= 0 && m_TrafficLane.TryGetValue((long)network.Lanes[r.RoadLane].Key, out int t) ? t : -1;
                bool empty = lane < 0 || sim.IsLaneEmpty(lane);
                LaneControlRules.ReversibleState state = LaneControlRules.Step(drawn.Direction, entry.DrawnWindow, entry.Window, minute, entry.Applied,
                    entry.ClearingSince, second, empty);
                if (state.Applied != entry.Applied || state.ClearingSince != entry.ClearingSince)
                {
                    entry.Applied = state.Applied;
                    entry.ClearingSince = state.ClearingSince;
                    buffer = em.GetBuffer<LaneControlEntry>(r.Segment);
                    buffer[at] = entry; // a change of way changes the stamp: the lanes are built again next tick
                }

                // Built the old way still (it changed this tick): closed until the lanes follow.
                bool built = r.RoadLane >= 0 && network.Lanes[r.RoadLane].Direction == entry.Applied;
                bool barred = state.Barred || !built;
                if (lane >= 0 && barred) m_WantBarred.Add(lane);

                if (r.RoadLane >= 0 && entry.Gear == ReversibleGear.Signals)
                {
                    NetLane l = network.Lanes[r.RoadLane];
                    // At the end it is entered by: open or clearing; at the far end, against the oncoming: a red cross.
                    // Outside its hours both ways it is closed: a red cross at both ends.
                    bool closed = LaneControlRules.Serving(drawn.Direction, entry.DrawnWindow, entry.Window, minute) == LaneDirection.Both;
                    LaneSignalLight entering = closed ? LaneSignalLight.Stop : barred ? LaneSignalLight.Clearing : LaneSignalLight.Go;
                    LaneSignalLight oncoming = closed ? LaneSignalLight.Stop : barred ? LaneSignalLight.Clearing : LaneSignalLight.Stop;
                    AddSignal(l.Curve.Position(0f), l.Curve.Direction(0f), entering, true, l.Width);
                    AddSignal(l.Curve.Position(1f), -l.Curve.Direction(1f), oncoming, true, l.Width);
                }
            }
        }

        // ------------------------------------------------------------------ roads taken in turns

        void StepAlternating(LaneNetwork network, TrafficSim sim, long second)
        {
            foreach (AlternatingSite site in m_Sites)
            {
                AlternatingPhase phase = LaneControlRules.PhaseAt(second, LaneControlRules.OffsetOf(site.Key, site.Cycle),
                    site.GreenAlong, site.GreenAgainst, site.Clearance);
                bool alongClear = Empty(network, sim, site.Along), againstClear = Empty(network, sim, site.Against);
                bool along = LaneControlRules.Releases(phase, true, againstClear);
                bool against = LaneControlRules.Releases(phase, false, alongClear);
                Bar(network, site.AlongEntry, !along);
                Bar(network, site.AgainstEntry, !against);
                foreach (int lane in site.AlongEntry) AddPost(network.Lanes[lane], along);
                foreach (int lane in site.AgainstEntry) AddPost(network.Lanes[lane], against);
            }
        }

        bool Empty(LaneNetwork network, TrafficSim sim, List<int> roadLanes)
        {
            foreach (int roadLane in roadLanes)
            {
                if (m_TrafficLane.TryGetValue((long)network.Lanes[roadLane].Key, out int lane) && !sim.IsLaneEmpty(lane)) return false;
            }

            return true;
        }

        void Bar(LaneNetwork network, List<int> roadLanes, bool barred)
        {
            if (!barred) return;
            foreach (int roadLane in roadLanes)
            {
                if (m_TrafficLane.TryGetValue((long)network.Lanes[roadLane].Key, out int lane)) m_WantBarred.Add(lane);
            }
        }

        void AddPost(in NetLane lane, bool go)
        {
            float3 along = lane.Curve.Direction(0f);
            float3 side = Bezier3.RightOf(math.normalizesafe(new float3(along.x, 0f, along.z)));
            AddSignal(lane.Curve.Position(0f) + side * (lane.Width * 0.5f + 0.6f), along, go ? LaneSignalLight.Go : LaneSignalLight.Stop, false, lane.Width);
        }

        void AddSignal(float3 at, float3 facing, LaneSignalLight light, bool overhead, float width)
        {
            Signals.Add(new LaneSignal { At = at, Facing = math.normalizesafe(new float3(facing.x, 0f, facing.z)), Light = light, Overhead = overhead, Width = width });
        }

        // ------------------------------------------------------------------ sites

        void FindSites(LaneNetworkSingleton singleton, TrafficNetwork lanes)
        {
            EntityManager em = EntityManager;
            m_SitesFor = singleton.Network;
            m_LanesFor = lanes;
            m_Sites.Clear();
            m_Sites.AddRange(Alternating(em, singleton));
            m_Reversible.Clear();
            Barriers.Clear();
            BarrierRevision++;

            var index = SegmentIndex(singleton);
            foreach (Entity segment in LaneControlEditor.Segments(em))
            {
                if (!index.TryGetValue(segment, out int s)) continue;
                bool barrier = false;
                foreach (LaneControlEntry e in LaneControlEditor.Get(em, segment))
                {
                    if (e.Kind != LaneControlKind.Reversible) continue;
                    m_Reversible.Add(new ReversibleLane { Segment = segment, Strip = e.Strip, RoadLane = RoadLaneOf(singleton.Network, s, e.Strip) });
                    barrier |= e.Gear == ReversibleGear.Barrier;
                }

                if (barrier) AddBarriers(em, segment);
            }

            // Only the lanes of controlled roads are looked up by key.
            var keys = new HashSet<long>();
            foreach (AlternatingSite site in m_Sites)
            {
                foreach (int l in site.Along) keys.Add((long)singleton.Network.Lanes[l].Key);
                foreach (int l in site.Against) keys.Add((long)singleton.Network.Lanes[l].Key);
            }

            foreach (ReversibleLane r in m_Reversible)
            {
                if (r.RoadLane >= 0) keys.Add((long)singleton.Network.Lanes[r.RoadLane].Key);
            }

            m_TrafficLane.Clear();
            foreach (Lane lane in lanes.Lanes)
            {
                if (keys.Contains(lane.RoadId)) m_TrafficLane.TryAdd(lane.RoadId, lane.Id);
            }
        }

        /// <summary>The moveable barrier of a segment: between its driving lanes that run opposite ways now, along its trimmed line.</summary>
        void AddBarriers(EntityManager em, Entity segment)
        {
            CrossSection section = LaneControlEditor.WithAppliedDirections(em, segment, SegmentCrossSection.Read(em, segment));
            if (section == null) return;
            var types = new List<LaneType>(section.Lanes.Count);
            var ways = new List<LaneDirection>(section.Lanes.Count);
            foreach (LaneSpec lane in section.Lanes)
            {
                types.Add(lane.Type);
                ways.Add(lane.Direction);
            }

            Bezier3 line = em.GetComponentData<RoadSegment>(segment).TrimmedCurve;
            foreach (int i in LaneControlRules.BarrierBoundaries(types, ways))
            {
                float offset = (section.LaneOffset(i) + section.LaneOffset(i + 1)) * 0.5f;
                Barriers.Add(line.Offset(offset));
            }
        }

        static Dictionary<Entity, int> SegmentIndex(LaneNetworkSingleton singleton)
        {
            var index = new Dictionary<Entity, int>();
            if (singleton?.Segments == null) return index;
            for (int i = 0; i < singleton.Segments.Length; i++) index[singleton.Segments[i]] = i;
            return index;
        }

        /// <summary>The lane-network lane of strip <paramref name="strip"/> of segment <paramref name="s"/> (not a turn pocket), or -1.</summary>
        static int RoadLaneOf(LaneNetwork network, int s, int strip)
        {
            if (network.SegmentLaneStart == null || s + 1 >= network.SegmentLaneStart.Length) return -1;
            for (int l = network.SegmentLaneStart[s]; l < network.SegmentLaneStart[s + 1]; l++)
            {
                if (network.Lanes[l].Index == strip && !network.Lanes[l].Pocket) return l;
            }

            return -1;
        }

        /// <summary>
        /// The roads taken in turns on a lane network: each run of segments taken in turns joined end to
        /// end at nodes nothing else meets, in the order of their first segment, with its lanes and timing.
        /// </summary>
        public static List<AlternatingSite> Alternating(EntityManager em, LaneNetworkSingleton singleton)
        {
            var sites = new List<AlternatingSite>();
            LaneNetwork network = singleton?.Network;
            if (network?.SegmentLaneStart == null || singleton.Segments == null) return sites;
            int count = singleton.Segments.Length;
            var alternating = new bool[count];
            bool any = false;
            Dictionary<Entity, int> index = SegmentIndex(singleton);
            foreach (Entity segment in LaneControlEditor.Segments(em))
            {
                if (index.TryGetValue(segment, out int s) && LaneControlEditor.IsAlternating(em, segment))
                {
                    alternating[s] = true;
                    any = true;
                }
            }

            if (!any) return sites;

            // Each segment's start and end node, from the junctions' arms.
            var start = new int[count];
            var end = new int[count];
            for (int s = 0; s < count; s++) start[s] = end[s] = -1;
            for (int j = 0; j < network.Junctions.Length; j++)
            {
                NetJunction junction = network.Junctions[j];
                for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount; a++)
                {
                    NetArm arm = network.Arms[a];
                    if (arm.Segment < 0 || arm.Segment >= count) continue;
                    if (arm.AtStart) start[arm.Segment] = j;
                    else end[arm.Segment] = j;
                }
            }

            // The other segment taken in turns at a node where exactly two meet, both taken in turns; -1 otherwise.
            int Other(int node, int segment)
            {
                if (node < 0) return -1;
                NetJunction junction = network.Junctions[node];
                if (junction.ArmCount != 2) return -1;
                int a = network.Arms[junction.ArmStart].Segment, b = network.Arms[junction.ArmStart + 1].Segment;
                int other = a == segment ? b : b == segment ? a : -1;
                return other >= 0 && other != segment && alternating[other] ? other : -1;
            }

            var seen = new bool[count];
            for (int first = 0; first < count; first++)
            {
                if (!alternating[first] || seen[first] || start[first] == end[first]) continue;
                var run = new List<(int Segment, bool Aligned)> { (first, true) };
                seen[first] = true;

                // On from its end, then back from its start.
                for (int pass = 0; pass < 2; pass++)
                {
                    (int s, bool aligned) = pass == 0 ? run[run.Count - 1] : run[0];
                    int node = pass == 0 ? (aligned ? end[s] : start[s]) : (aligned ? start[s] : end[s]);
                    while (true)
                    {
                        int next = Other(node, s);
                        if (next < 0 || seen[next] || start[next] == end[next]) break;
                        seen[next] = true;
                        // Going on from its end the next is aligned when entered at its start; going back, when left by its end.
                        bool nextAligned = pass == 0 ? start[next] == node : end[next] == node;
                        if (pass == 0) run.Add((next, nextAligned));
                        else run.Insert(0, (next, nextAligned));
                        node = pass == 0 ? (nextAligned ? end[next] : start[next]) : (nextAligned ? start[next] : end[next]);
                        s = next;
                    }
                }

                var site = new AlternatingSite { Key = LaneNetworkSystem.SegmentKey(em, singleton.Segments[run[0].Segment]), SpeedLimit = float.MaxValue };
                for (int k = 0; k < run.Count; k++)
                {
                    (int s, bool aligned) = run[k];
                    float longest = 0f;
                    for (int l = network.SegmentLaneStart[s]; l < network.SegmentLaneStart[s + 1]; l++)
                    {
                        NetLane lane = network.Lanes[l];
                        if (lane.Pocket || !LaneControlRules.IsRoadLane(lane.Type, lane.Direction)) continue;
                        bool goesAlong = (lane.Direction == LaneDirection.Forward) == aligned;
                        (goesAlong ? site.Along : site.Against).Add(l);
                        if (goesAlong && k == 0) site.AlongEntry.Add(l);
                        if (!goesAlong && k == run.Count - 1) site.AgainstEntry.Add(l);
                        longest = math.max(longest, lane.Length);
                        if (lane.SpeedLimit > 0f) site.SpeedLimit = math.min(site.SpeedLimit, lane.SpeedLimit);
                    }

                    site.Length += longest;
                }

                if (site.AlongEntry.Count == 0 || site.AgainstEntry.Count == 0) continue;
                if (site.SpeedLimit == float.MaxValue) site.SpeedLimit = 50f / 3.6f;
                // The player's greens, from its first segment (which it runs along).
                site.GreenAlong = site.GreenAgainst = LaneControlRules.GreenSeconds;
                foreach (LaneControlEntry e in LaneControlEditor.Get(em, singleton.Segments[run[0].Segment]))
                {
                    if (e.Kind != LaneControlKind.Alternating) continue;
                    site.GreenAlong = e.GreenForwardSeconds;
                    site.GreenAgainst = e.GreenBackwardSeconds;
                }

                site.Clearance = LaneControlRules.ClearanceSeconds(site.Length, site.SpeedLimit);
                sites.Add(site);
            }

            return sites;
        }

        /// <summary>
        /// The expected wait at the signals of each road taken in turns, on the traffic network built from
        /// <paramref name="singleton"/>: routes count it to enter the road at either end
        /// (<see cref="TrafficNetwork.SetEntryWait"/>). Called as the traffic network is built, so every
        /// route on it counts it; nothing is set where no road is taken in turns.
        /// </summary>
        public static void ApplyWaits(EntityManager em, LaneNetworkSingleton singleton, TrafficNetworkAdapter.Result built)
        {
            if (singleton == null || built?.Network == null || built.TrafficLane == null) return;
            foreach (AlternatingSite site in Alternating(em, singleton))
            {
                foreach ((List<int> entries, float wait) in new[] { (site.AlongEntry, site.ExpectedWaitAlong), (site.AgainstEntry, site.ExpectedWaitAgainst) })
                {
                    foreach (int roadLane in entries)
                    {
                        int lane = roadLane < built.TrafficLane.Length ? built.TrafficLane[roadLane] : -1;
                        if (lane >= 0) built.Network.SetEntryWait(lane, wait);
                    }
                }
            }
        }
    }
}
