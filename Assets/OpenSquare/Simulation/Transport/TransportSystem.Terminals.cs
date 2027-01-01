using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The drawn freight terminals in the freight network (#1363): where their trains stop, the track there, the trains they
    /// send and how those are worked (<see cref="FreightYard.Work"/>).
    /// </summary>
    public sealed partial class TransportSystem
    {
        int m_TerminalsVersion = int.MinValue;
        int m_TerminalsYear;

        /// <summary><see cref="FreightQueries.Version"/> when the facilities' upkeep was booked: a yard made into a terminal pays by its parts from then on.</summary>
        int m_UpkeepTerminals = int.MinValue;

        /// <summary>
        /// Whether the freight lines must be made again for the terminals: one was edited, or a new year brought other rolling
        /// stock. The stock on sale is that of the start of the year, so a loaded game has the same trains.
        /// </summary>
        bool TerminalsChanged()
        {
            Buses.DutyOf ??= DutyNow;
            Buses.ClosedAgo ??= ClosedAgo;
            int version = FreightQueries.Version;
            int year = CalendarMsOf(EntityManager) is long now ? GameCalendar.YearOf(now) : 0;
            bool changed = version != m_TerminalsVersion || (year != m_TerminalsYear && FreightQueries.Any(EntityManager));
            m_TerminalsVersion = version;
            m_TerminalsYear = year;
            return changed;
        }

        // The staff there and the hours, as a train calls.
        TerminalDuty DutyNow(TerminalModel terminal)
        {
            using EntityQuery q = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out SimClock clock) ? FreightTerminalStaff.DutyOf(terminal, EconomySession.Current, clock.CalendarMs, clock.CalendarMsPerTick) : new TerminalDuty { Staffing = 1f };
        }

        // How long a terminal was still closed so many ticks ago, at the calendar's pace now (#2126).
        int ClosedAgo(TerminalModel terminal, ulong ticks)
        {
            using EntityQuery q = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out SimClock clock) ? TerminalBudget.SecondsUntilOpen(terminal.Hours, clock.CalendarMs - (long)ticks * clock.CalendarMsPerTick, clock.CalendarMsPerTick) : 0;
        }

        /// <summary>
        /// The drawn terminals by key: each is added to <paramref name="yards"/> where its trains stop, to
        /// <paramref name="info"/> and, with its usual train, to <paramref name="trains"/>. <paramref name="made"/>: the trains
        /// each sends. A terminal made from an old yard has the yard's key. <paramref name="sorting"/>: those where wagons are sorted
        /// (#1364, TransportSystem.Sorting.cs), sorting yards and goods terminals alike.
        /// </summary>
        static Dictionary<long, TerminalModel> Terminals(EntityManager em, TrafficSim sim, Dictionary<Entity, long> keys, List<(long key, float2 at)> yards, Dictionary<long, FreightYard> info,
            Dictionary<long, string> trains, out Dictionary<long, TerminalTrains> made, out SortingWork sorting)
        {
            var terminals = new Dictionary<long, TerminalModel>();
            made = new Dictionary<long, TerminalTrains>();
            sorting = new SortingWork();
            if (!FreightQueries.Any(em)) return terminals;
            var models = new List<TerminalModel>();
            FreightQueries.Models(em, models);
            FreightTerminalStaff.Describe(em, models);
            var facilities = new Dictionary<long, Entity>();
            foreach (KeyValuePair<Entity, long> kv in keys) facilities[kv.Value] = kv.Key;
            Dictionary<int, string> choices = Choices(em);
            sorting.Chosen.UnionWith(choices.Keys);
            long? year = TerminalTrains.YearStart(CalendarMsOf(em));
            FreightTrackRules rules = FreightTrackRules.Current;
            foreach (TerminalModel t in models)
            {
                if (t.Sorts) sorting.Yards.Add(t);
                if (t.IsYard) continue;   // no goods change to the road at a sorting yard, so none is a freight yard (#1364)
                Entity old = facilities.TryGetValue(t.Key, out Entity e) && em.HasComponent<TransportFacility>(e) ? e : Entity.Null;
                // Until tracks of its own reach the line, a converted yard's trains come in where the yard's did.
                bool asBefore = old != Entity.Null && t.LegacyAccess && !t.Connected;
                float2 at = t.HasStop ? new float2(t.StopX, t.StopZ) : new float2(t.Gate.X, t.Gate.Z);
                // The gauge and power the player set for the yard, else those of the track the trains stop on.
                YardTrack track = asBefore && em.HasComponent<FreightYardTrack>(old) ? em.GetComponentData<FreightYardTrack>(old).Track
                    : sim?.Network == null ? YardTrack.Unwired(Core.Rail.RailRules.Current) : TrackNear(sim.Network, at);
                choices.TryGetValue(t.Number, out string choice);
                TerminalTrains sent = TerminalTrains.Of(AssetCatalog.Current, track, t, choice, rules, year);
                t.Wagons = sent.Classes;
                float train = sent.Default.LengthMetres;
                terminals[t.Key] = t;
                made[t.Key] = sent;
                BarWaiting(em, sim, t, at, sent.Default.Id, TerminalServiceKind.Goods);
                yards.Add((t.Key, at));
                trains[t.Key] = sent.Default.Id;
                // A parcel train stands at its platform, on the running line, and never in sidings.
                info[t.Key] = new FreightYard { TrainsHeld = t.Parcels ? 0 : t.Holds(rules, train), Cuts = t.CutsOf(rules, train), SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = t.LorryDocks, Gate = t.Gate, Work = t };
            }

            return terminals;
        }

        /// <summary>
        /// A freight train's line between a yard and a railway end, as <see cref="AddFreightServices"/>, <see cref="BarWaiting"/> and
        /// <see cref="SortingWork"/> ask for it; without an end, one that stays on the map (#1364), whose other stop is still to be added.
        /// </summary>
        static BusLineInput FreightInput(int number, long yard, float2 at, string train, float2? edge, int count, int headway)
        {
            var input = new BusLineInput
            {
                Number = number,
                Shape = LineShape.TwoWay,
                Timetable = RailFreight.Timetable(headway),
                VehicleType = train,
                Operator = "freight",
                Depot = (yard, at),
                Buses = count,
            };
            if (edge is float2 end)
            {
                input.Outside = (CoachLinks.EdgeKey(number), end);
                input.OutsideKm = RailFreight.OutsideKm;
            }

            input.Stops.Add((yard, at));
            return input;
        }

        /// <summary>
        /// Notes on which tracks of a terminal no train of a service would wait (<see cref="BusService.WaitBars(TrafficSim, BusLineInput)"/>),
        /// by the nearest railway end its trains come from: they are no room for one.
        /// </summary>
        static void BarWaiting(EntityManager em, TrafficSim sim, TerminalModel t, float2 at, string train, TerminalServiceKind service)
        {
            if (sim?.Network == null) return;
            List<StandTrack> stands = TerminalStands.Tracks(t, FreightTrackRules.Current);
            if (!stands.Exists(s => s.Waits)) return;
            var ends = new List<(long id, MapPoint at)>();
            var edges = new List<float2>();
            foreach ((long id, float x, float z) in TransportEditor.MapEdgeEnds(em, Core.Roads.Lanes.TrackNetwork.Rail))
            {
                ends.Add((id, new MapPoint((int)math.round(x), (int)math.round(z))));
                edges.Add(new float2(x, z));
            }

            List<int> nearest = RailFreight.NearestFirst(ends, t.Gate);
            for (int i = 0; i < nearest.Count && i < FreightRouting.EndsTried; i++)
            {
                int end = nearest[i];
                BusLineInput input = FreightInput(RailFreight.LineNumberFor(ends[end].id), t.Key, at, train, edges[end], 1, RailFreight.HeadwaySeconds);
                input.Service = service;
                input.Stands = stands;
                Dictionary<long, WaitBar> bars = BusService.WaitBars(sim, input);
                if (bars == null) continue;
                t.SetBars(service == TerminalServiceKind.RollingRoad, bars);
                return;
            }
        }

        /// <summary>
        /// Why no train would wait on some of these tracks if they had a role, by the track; empty where trains would, or the
        /// role is not for waiting. For the role tool: asked of the trains that run to the terminal now.
        /// </summary>
        public static Dictionary<Entity, WaitBar> BarsWith(EntityManager em, IReadOnlyList<Entity> tracks, FreightTrackRole role)
        {
            var barred = new Dictionary<Entity, WaitBar>();
            BusService buses = Of(em.World)?.Buses;
            if (buses == null || tracks.Count == 0 || !FreightTrackRoles.ForWaiting(role) || !FreightQueries.Any(em)) return barred;
            var given = new Dictionary<Entity, FreightTrackRole>();
            var ids = new Dictionary<long, Entity>();
            foreach (Entity e in tracks)
            {
                given[e] = role;
                ids[(long)Core.Saving.PersistentIds.Of(em, e)] = e;
            }

            var models = new List<TerminalModel>();
            FreightQueries.Models(em, models, given);
            foreach (TerminalModel t in models)
            {
                if (!t.Tracks.Exists(k => ids.ContainsKey(k.Segment))) continue;
                List<StandTrack> stands = TerminalStands.Tracks(t, FreightTrackRules.Current);
                t.SetBars(false, buses.WaitBars(t.Key, false, stands));
                t.SetBars(true, buses.WaitBars(t.Key, true, stands));
                foreach (TerminalTrack k in t.Tracks)
                {
                    if (ids.TryGetValue(k.Segment, out Entity e) && TerminalModel.BarOf(k) is WaitBar bar && bar > WaitBar.None) barred[e] = bar;
                }
            }

            return barred;
        }

        /// <summary>The trains the player chose, by the terminal's number.</summary>
        static Dictionary<int, string> Choices(EntityManager em)
        {
            var choices = new Dictionary<int, string>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminal>(), ComponentType.ReadOnly<FreightTerminalTrain>());
            using NativeArray<FreightTerminal> terminals = q.ToComponentDataArray<FreightTerminal>(Allocator.Temp);
            using NativeArray<FreightTerminalTrain> trains = q.ToComponentDataArray<FreightTerminalTrain>(Allocator.Temp);
            for (int i = 0; i < terminals.Length; i++)
            {
                if (trains[i].Automatic == 0) choices[terminals[i].Number] = trains[i].Train.ToString();
            }

            return choices;
        }
    }
}
