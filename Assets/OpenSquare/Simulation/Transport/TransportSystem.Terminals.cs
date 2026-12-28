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
                yards.Add((t.Key, at));
                trains[t.Key] = sent.Default.Id;
                // A parcel train stands at its platform, on the running line, and never in sidings.
                info[t.Key] = new FreightYard { TrainsHeld = t.Parcels ? 0 : t.Holds(rules, train), Cuts = t.CutsOf(rules, train), SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = t.LorryDocks, Gate = t.Gate, Work = t };
            }

            return terminals;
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
