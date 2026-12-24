using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>One freight terminal's staff and running cost, worked out (#1363).</summary>
    public sealed class FreightStaffEntry
    {
        public Entity Terminal;
        public int Number;
        public int PostId;
        public MapPoint Position;
        public OpeningHours Hours;

        /// <summary>People on duty at once, counted over its hours (<see cref="TerminalBudget.PostsAt"/>), and on the payroll.</summary>
        public float Posts;
        public int Jobs;

        /// <summary>Those hired so far; -1 without an economy.</summary>
        public int Workers;

        /// <summary>For a firm's own siding, the building it belongs to; and the premises there whose firm pays for all of it, -1 when the city does (<see cref="FirmSidingCosts"/>).</summary>
        public Entity Building;
        public int PayingSite = -1;

        /// <summary>Its places, stores, gate and sorting a year, cents, without its staff's wages.</summary>
        public long UpkeepCentsPerYear;

        /// <summary>The share of its staff that is there: it works slower below 1.</summary>
        public float Staffing => Workers < 0 ? 1f : TerminalBudget.Staffing(Workers, Jobs);
    }

    /// <summary>
    /// The jobs of the freight terminals (#1363, <see cref="TerminalBudget"/>), as the stations' are in their staff book.
    /// A firm's own siding is in it too, with who pays: its firm hires there, and without one nobody does.
    /// </summary>
    public static class FreightTerminalStaff
    {
        static readonly List<FreightStaffEntry> s_Entries = new List<FreightStaffEntry>();

        // What the book was worked out from: only an edit of the terminals or other rules change more than who is hired.
        static (ulong world, int version, int terminals, FreightPartCosts costs, FreightPlaceRules places, StationStaffRules staff) s_From;
        static bool s_Known;

        /// <summary>Changes whenever the posts do, so the economy sets them again.</summary>
        public static uint Revision { get; private set; }

        /// <summary>The terminals as last worked out, by persistent id.</summary>
        public static IReadOnlyList<FreightStaffEntry> Entries => s_Entries;

        /// <summary>The entry of a terminal; null when none.</summary>
        public static FreightStaffEntry Of(Entity terminal) => s_Entries.Find(e => e.Terminal == terminal);

        /// <summary>
        /// Adds every terminal's posts, where it stands. Worked out here and not taken from the book: just after a load the book
        /// is still the last game's or empty, and a terminal without posts would lose the staff the save has.
        /// </summary>
        public static void AddPosts(EntityManager em, List<PublicPost> into)
        {
            foreach (FreightStaffEntry e in Collect(em, null))
            {
                if (TerminalBudget.TryPost((ulong)(e.PostId - TerminalBudget.PostIdBase), e.Position, e.Posts, TerminalBudget.HoursPerYear(e.Hours), e.Hours, StationStaffRules.Current, out PublicPost post)) into.Add(post);
            }
        }

        /// <summary>
        /// Brings the book up to date: who is hired each time, the terminals themselves only after an edit
        /// (<see cref="FreightQueries.Version"/>) or with other rules, since that walks all their parts and tracks.
        /// </summary>
        public static void Refresh(EntityManager em, EconomyWorld economy)
        {
            var from = (em.World.SequenceNumber, FreightQueries.Version, Count(em), FreightPartCosts.Current, FreightPlaceRules.Current, StationStaffRules.Current);
            if (s_Known && from.Equals(s_From) && s_Entries.TrueForAll(e => em.Exists(e.Terminal) && e.PayingSite == FirmSidingCosts.PayingSite(em, e.Building)))
            {
                foreach (FreightStaffEntry e in s_Entries) e.Workers = Hired(economy, e.PostId);
                return;
            }

            s_From = from;
            s_Known = true;
            List<FreightStaffEntry> entries = Collect(em, economy);
            bool changed = entries.Count != s_Entries.Count;
            for (int i = 0; !changed && i < entries.Count; i++)
            {
                FreightStaffEntry a = entries[i], b = s_Entries[i];
                changed = a.PostId != b.PostId || a.Jobs != b.Jobs || !a.Position.Equals(b.Position) || !a.Hours.Equals(b.Hours);
            }

            s_Entries.Clear();
            s_Entries.AddRange(entries);
            if (changed) Revision++;
        }

        /// <summary>Forgets everything (a new game, tests).</summary>
        public static void Clear()
        {
            s_Entries.Clear();
            s_Known = false;
            s_From = default;
            Revision++;
        }

        static int Hired(EconomyWorld economy, int postId) => economy == null ? -1 : economy.PublicStaff.Workers(postId);

        static int Count(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminal>());
            return q.CalculateEntityCount();
        }

        /// <summary>
        /// Gives models what the city adds to a terminal's parts: the hours it keeps and its staff's id.
        /// </summary>
        public static void Describe(EntityManager em, List<TerminalModel> models)
        {
            Dictionary<int, Entity> terminals = Numbered(em);
            foreach (TerminalModel m in models)
            {
                if (!terminals.TryGetValue(m.Number, out Entity e)) continue;
                FreightTerminal t = em.GetComponentData<FreightTerminal>(e);
                m.Hours = HoursOf(t);
                m.PostId = TerminalBudget.PostId(PersistentIds.Of(em, e));
            }
        }

        static OpeningHours HoursOf(in FreightTerminal t) => TerminalBudget.HoursOf(t.OpenMinute, t.CloseMinute, t.Days);

        static Dictionary<int, Entity> Numbered(EntityManager em)
        {
            var byNumber = new Dictionary<int, Entity>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminal>());
            using NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in found) byNumber[em.GetComponentData<FreightTerminal>(e).Number] = e;
            return byNumber;
        }

        /// <summary>
        /// What a terminal can do now, asked as a train calls. From the staff the economy has hired and the calendar, both
        /// saved, never from this book, which is worked out only now and then: so a loaded game works its trains as fast.
        /// </summary>
        public static TerminalDuty DutyOf(TerminalModel terminal, EconomyWorld economy, long calendarMs, int calendarMsPerTick) => new TerminalDuty
        {
            Staffing = economy == null || terminal.PostId == 0 ? 1f : TerminalBudget.Staffing(economy.PublicStaff.Workers(terminal.PostId), TerminalBudget.JobsOf(terminal)),
            ClosedSeconds = TerminalBudget.SecondsUntilOpen(terminal.Hours, calendarMs, calendarMsPerTick),
        };

        internal static List<FreightStaffEntry> Collect(EntityManager em, EconomyWorld economy)
        {
            var result = new List<FreightStaffEntry>();
            if (!FreightQueries.Any(em)) return result;
            var models = new List<TerminalModel>();
            FreightQueries.Models(em, models);
            Describe(em, models);
            Dictionary<int, Entity> terminals = Numbered(em);
            Dictionary<Entity, long> parts = PartsUpkeep(em);
            FreightPartCosts costs = FreightPartCosts.Current;
            Dictionary<long, Entity> buildings = FirmSidingCosts.Buildings(em, models);
            foreach (TerminalModel m in models)
            {
                if (m.PostId == 0 || !terminals.TryGetValue(m.Number, out Entity e)) continue;
                parts.TryGetValue(e, out long upkeep);
                Entity building = m.Firm != 0 && buildings.TryGetValue(m.Firm, out Entity b) ? b : Entity.Null;
                int payingSite = FirmSidingCosts.PayingSite(em, building);
                bool worked = m.Firm == 0 || payingSite >= 0; // nobody works at a siding whose firm has left
                int jobs = worked ? TerminalBudget.JobsOf(m, costs) : 0;
                result.Add(new FreightStaffEntry
                {
                    Terminal = e, Number = m.Number, PostId = m.PostId, Position = m.Gate, Hours = m.Hours, Posts = worked ? TerminalBudget.PostsAt(m, costs, TerminalBudget.HoursPerYear(m.Hours)) : 0f, Jobs = jobs,
                    Workers = Hired(economy, m.PostId), UpkeepCentsPerYear = upkeep + TerminalBudget.SortingUpkeepCents(m, costs), Building = building, PayingSite = payingSite,
                });
            }

            result.Sort((a, b) => a.PostId.CompareTo(b.PostId));
            return result;
        }

        // The upkeep a year of the places, stores and gates of each terminal, by what they are worth.
        static Dictionary<Entity, long> PartsUpkeep(EntityManager em)
        {
            var cents = new Dictionary<Entity, long>();
            void Add(Entity terminal, long upkeep) => cents[terminal] = (cents.TryGetValue(terminal, out long had) ? had : 0) + upkeep;
            FreightPlaceRules rules = FreightPlaceRules.Current;
            foreach (LoadingPlace p in Every<LoadingPlace>(em))
            {
                bool ground = p.Host == LoadingHost.Ground;
                float length = ground ? p.Size.x : p.To - p.From, width = ground ? p.Size.y : p.Width;
                Add(p.Terminal, TerminalBudget.PlaceUpkeepCents(p.Kind, length, width, p.Positions > 0 ? p.Positions : rules.Of(p.Kind)?.Positions(length) ?? 1, p.ValueCents));
            }

            foreach (FreightStorage s in Every<FreightStorage>(em)) Add(s.Terminal, TerminalBudget.StorageUpkeepCents(s.Kind, s.Size.x * s.Size.y, s.Step, s.Product, s.ValueCents));
            foreach (TerminalPart p in Every<TerminalPart>(em))
            {
                if (p.Kind == TerminalPartKind.Gate) Add(p.Terminal, TerminalBudget.GateUpkeepCents(p.ValueCents));
            }

            return cents;
        }

        static T[] Every<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            using NativeArray<T> found = q.ToComponentDataArray<T>(Allocator.Temp);
            return found.ToArray();
        }

        /// <summary>The flat monthly upkeep of the old yards made into terminals, cents: their parts are charged instead, so it comes off the transport facilities' bill.</summary>
        public static long ReplacedMonthlyCents(EntityManager em)
        {
            if (!FreightQueries.Any(em)) return 0;
            long cents = 0;
            foreach (FreightTerminal t in Every<FreightTerminal>(em))
            {
                if (t.Facility == Entity.Null || !em.Exists(t.Facility) || !em.HasComponent<TransportFacility>(t.Facility)) continue;
                TransportFacility f = em.GetComponentData<TransportFacility>(t.Facility);
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type != null) cents += TransportRules.Current.MonthlyUpkeepCents(type, f.Levels);
            }

            return cents;
        }
    }

    /// <summary>
    /// Keeps the freight terminals' staff book and their line on the budget (#1363): the upkeep of their parts and the wages
    /// of the staff hired. Runs a few times a second of game time, as the stations' (<see cref="Stations.StationStaffSystem"/>);
    /// a city without terminals pays one empty query.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TransportSystem))]
    public sealed partial class FreightTerminalStaffSystem : SystemBase
    {
        /// <summary>Ticks between two workings-out.</summary>
        public const int Interval = 120;

        int m_Ticks = Interval;
        bool m_Booked;

        protected override void OnCreate() => FreightTerminalStaff.Clear();

        protected override void OnUpdate()
        {
            if (++m_Ticks < Interval) return;
            m_Ticks = 0;
            bool any = FreightQueries.Any(EntityManager);
            if (!any && FreightTerminalStaff.Entries.Count == 0 && !m_Booked) return;
            CompleteDependency();
            EconomyWorld economy = EconomySession.Current;
            FreightTerminalStaff.Refresh(EntityManager, economy);
            Book(economy);
            m_Booked = any;
        }

        static void Book(EconomyWorld economy)
        {
            if (economy?.Budget != null) FirmSidingBook.BookCity(economy, FirmSidingCosts.Bills(FreightTerminalStaff.Entries));
        }
    }
}
