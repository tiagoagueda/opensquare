using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>One station's staffing, worked out (#1377, #1394): its plan, hours, state and what it costs a year.</summary>
    public sealed class StationStaffEntry
    {
        /// <summary>The drawn station, or the old transport facility.</summary>
        public Entity Entity;

        /// <summary>An old prebuilt station, hiring its type's flat jobs (X10).</summary>
        public bool Legacy;

        public int PostId;
        public MapPoint Position;
        public StationStaffPlan Plan;
        public int Jobs;
        public StationOpening Opening;
        public StationStaffState State;
        public bool Underground;

        /// <summary>A line with nobody aboard calls here, with remote supervision (D3).</summary>
        public bool DriverlessService;

        /// <summary>A line with a guard or conductor calls here (X9: the train's crew can assist).</summary>
        public bool CrewedService;

        /// <summary>Parts' and platforms' upkeep a year (no staff share, X11); an old station's stays with the transport facilities' (0 here).</summary>
        public long UpkeepCentsPerYear;

        /// <summary>Energy a year, kWh.</summary>
        public double EnergyKwh;

        /// <summary>What contract cleaners cost a year, where the ruleset has them (<c>cleaning = "contract"</c>, D4, #1519).</summary>
        public long ContractCentsPerYear;

        /// <summary>People getting on and off a day, smoothed over a week (<see cref="TransitStatsBook.StopRidersPerDay"/>, #1519).</summary>
        public long RidersPerDay;

        /// <summary>What the station costs a month, cents, as the budget books it: upkeep, contract cleaning, energy and the wages of the staff hired.</summary>
        public long MonthlyCents(EconomyWorld economy) =>
            StationBudget.MonthlyCents(UpkeepCentsPerYear + ContractCentsPerYear, StationBudget.EnergyCents(EnergyKwh), new[] { PostId },
                economy == null ? (Func<int, long>)null : economy.PublicStaff.MonthlyWagesCents);
    }

    /// <summary>The stations' staffing as last worked out, for the economy's posts and the budget (#1377).</summary>
    public static class StationStaffBook
    {
        static readonly List<StationStaffEntry> s_Entries = new List<StationStaffEntry>();
        static readonly Dictionary<Entity, StationStaffEntry> s_ByEntity = new Dictionary<Entity, StationStaffEntry>();

        /// <summary>Changes whenever the posts do (a station's jobs, hours or place), so the economy sets them again.</summary>
        public static uint Revision { get; private set; }

        public static IReadOnlyList<StationStaffEntry> Entries => s_Entries;

        /// <summary>The entry of a drawn station or an old facility; null when none.</summary>
        public static StationStaffEntry Of(Entity entity) => s_ByEntity.TryGetValue(entity, out StationStaffEntry e) ? e : null;

        /// <summary>A station's state: <see cref="StationStaffState.None"/> when unknown.</summary>
        public static StationStaffState StateOf(Entity entity) => Of(entity)?.State ?? StationStaffState.None;

        /// <summary>Every station's posts, where it stands; none for one without jobs.</summary>
        public static void AddPosts(List<PublicPost> into)
        {
            StationStaffRules rules = StationStaffRules.Current;
            foreach (StationStaffEntry e in s_Entries)
            {
                if (e.Jobs <= 0) continue;
                OpeningHours hours = e.Legacy ? StationStaffing.DefaultHours : e.Opening.StaffHours();
                if (StationBudget.TryPost((ulong)(e.PostId - StationBudget.PostIdBase), e.Position, e.Jobs, hours, rules, out PublicPost post)) into.Add(post);
            }
        }

        /// <summary>Replaces the book; bumps <see cref="Revision"/> when the posts differ.</summary>
        internal static void Set(List<StationStaffEntry> entries)
        {
            bool changed = entries.Count != s_Entries.Count;
            if (!changed)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    StationStaffEntry a = entries[i], b = s_Entries[i];
                    if (a.PostId != b.PostId || a.Jobs != b.Jobs || !a.Position.Equals(b.Position) || !a.Opening.StaffHours().Equals(b.Opening.StaffHours()))
                    {
                        changed = true;
                        break;
                    }
                }
            }

            s_Entries.Clear();
            s_Entries.AddRange(entries);
            s_ByEntity.Clear();
            foreach (StationStaffEntry e in entries) s_ByEntity[e.Entity] = e;
            if (changed) Revision++;
        }

        /// <summary>Forgets everything (a new game, tests).</summary>
        public static void Clear()
        {
            s_Entries.Clear();
            s_ByEntity.Clear();
            Revision++;
        }
    }

    /// <summary>
    /// Works out every station's staff and running cost (#1377, #1394; docs/TRANSIT.md "Station staff"): the posts of its
    /// parts and the hours its lines call, the jobs they make, whether it is staffed, unstaffed or closed, and the
    /// station budget line. Old prebuilt stations hire their flat jobs (X10). Runs a few times a second of game time,
    /// not every tick: stations change slowly.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TransportSystem))]
    public sealed partial class StationStaffSystem : SystemBase
    {
        /// <summary>Ticks between two workings-out.</summary>
        public const int Interval = 120;

        int m_Ticks = Interval;
        MunicipalBudget m_Budget;
        uint m_BookedRevision = uint.MaxValue;
        int m_BookedStaff = -1;
        long m_BookedEnergyPrice = -1;

        protected override void OnCreate()
        {
            StationStaffBook.Clear();
        }

        protected override void OnUpdate()
        {
            if (++m_Ticks < Interval) return;
            m_Ticks = 0;
            CompleteDependency();
            EconomyWorld economy = EconomySession.Current;
            Refresh(EntityManager, economy);
            Book(economy);
        }

        /// <summary>Works every station out again, keeps the book, and writes each drawn station's state onto it.</summary>
        public static void Refresh(EntityManager em, EconomyWorld economy)
        {
            List<StationStaffEntry> entries = Collect(em, economy);
            // A station opening, closing or gaining or losing its staff changes who boards where and how (D3, X9):
            // the lines and the journey planner are built again (TransportSystem reads the book).
            bool changed = false;
            foreach (StationStaffEntry e in entries) changed |= StationStaffBook.StateOf(e.Entity) != e.State;
            foreach (StationStaffEntry e in StationStaffBook.Entries) changed |= e.State != StationStaffState.None && !Contains(entries, e.Entity);
            StationStaffBook.Set(entries);
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<Station>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Station s = em.GetComponentData<Station>(e);
                StationStaffEntry entry = StationStaffBook.Of(s.Facility != Entity.Null && !LegacyStations.IsConverted(em, e) ? s.Facility : e);
                byte state = (byte)(entry?.State ?? StationStaffState.None);
                if (s.Staffing == state) continue;
                s.Staffing = state;
                em.SetComponentData(e, s);
                changed = true; // the lines read the state on the station (LineFares.Equipment), whatever the book had (#1555)
            }

            if (changed) TransportEditor.Touch(em);
        }

        static bool Contains(List<StationStaffEntry> entries, Entity entity)
        {
            foreach (StationStaffEntry e in entries)
            {
                if (e.Entity == entity) return true;
            }

            return false;
        }

        /// <summary>Every drawn station's and every old station's staffing, in persistent-id order.</summary>
        public static List<StationStaffEntry> Collect(EntityManager em, EconomyWorld economy)
        {
            StationStaffRules rules = StationStaffRules.Current;
            StationPartCosts costs = StationPartCosts.Current;
            var result = new List<StationStaffEntry>();
            TransitStatsBook riders = TransportSystem.Of(em.World)?.Buses?.Book;   // riders a day at each stop (#1519)
            long cleanerWage = economy?.Labour[(int)SkillLevel.Basic].WageCents ?? 0;

            // The lines, each with the stops it calls at and its crew.
            var lines = new List<(Entity entity, Timetable timetable, bool driverless, bool crewed, List<Entity> stops, HashSet<Entity> stations)>();
            foreach ((Entity e, BusLine line) in TransportEditor.Lines(em))
            {
                var stops = new List<Entity>();
                if (em.HasBuffer<BusLineStop>(e))
                {
                    foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true)) stops.Add(s.Stop);
                }

                // The drawn stations it calls at: its stops that are stations, and the stations of the platforms its calls stand at (#1392).
                var stations = new HashSet<Entity>();
                foreach (Entity stop in stops)
                {
                    if (em.Exists(stop) && em.HasComponent<Station>(stop)) stations.Add(stop);
                }

                if (em.HasBuffer<LineCall>(e))
                {
                    foreach (LineCall c in em.GetBuffer<LineCall>(e, true))
                    {
                        AddStationOf(em, c.Platform, stations);
                        AddStationOf(em, c.PlatformBack, stations);
                    }
                }

                TransitVehicleType type = line.VehicleType.Length == 0 ? null : TransitVehicleCatalog.Type(line.VehicleType.ToString());
                bool driverless = type?.Spec != null && type.Spec.Crew == 0;
                lines.Add((e, TransportEditor.TimetableOf(em, e, line), driverless, !driverless, stops, stations));
            }

            // Old stations: the placed rail-station facilities (X10).
            HashSet<Entity> converted = LegacyStations.ConvertedFacilities(em);
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.Kind != TransportFacilityKind.RailStation || converted.Contains(e)) continue; // a converted old station is counted by its parts (#1396)
                ulong id = PersistentIds.Of(em, e);
                var timetables = new List<Timetable>();
                bool driverless = false, crewed = false;
                foreach (var l in lines)
                {
                    if (!l.stops.Contains(e)) continue;
                    timetables.Add(l.timetable);
                    driverless |= l.driverless;
                    crewed |= l.crewed;
                }

                int jobs = StationStaffing.LegacyJobs(type.Jobs, type.IsUndergroundStation, rules);
                int postId = StationBudget.PostId(id);
                int workers = economy == null || jobs <= 0 ? -1 : economy.PublicStaff.Workers(postId);
                bool service = timetables.Count > 0;
                result.Add(new StationStaffEntry
                {
                    Entity = e,
                    Legacy = true,
                    PostId = postId,
                    Position = new MapPoint((int)Math.Round(f.Position.x, MidpointRounding.AwayFromZero), (int)Math.Round(f.Position.z, MidpointRounding.AwayFromZero)),
                    Jobs = jobs,
                    Opening = StationStaffing.Opening(timetables, rules),
                    Underground = type.IsUndergroundStation,
                    DriverlessService = driverless,
                    CrewedService = crewed,
                    RidersPerDay = riders?.StopRidersPerDay((long)id) ?? 0,
                    State = StationStaffing.LegacyState(jobs, workers, type.IsUndergroundStation, driverless, service),
                });
            }

            // Drawn stations: by their parts.
            var platformsOf = new Dictionary<Entity, List<Platform>>();
            var firstPlatform = new Dictionary<Entity, Entity>();
            foreach (Entity p in StationQueries.Platforms(em))
            {
                Platform data = em.GetComponentData<Platform>(p);
                if (data.Station == Entity.Null) continue;
                if (!firstPlatform.ContainsKey(data.Station)) firstPlatform[data.Station] = p;
                if (!platformsOf.TryGetValue(data.Station, out List<Platform> list)) platformsOf[data.Station] = list = new List<Platform>();
                list.Add(data);
            }

            var partsOf = new Dictionary<Entity, List<StationPart>>();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>()))
            using (NativeArray<StationPart> parts = q.ToComponentDataArray<StationPart>(Allocator.Temp))
            {
                foreach (StationPart part in parts)
                {
                    if (part.Station == Entity.Null) continue;
                    if (!partsOf.TryGetValue(part.Station, out List<StationPart> list)) partsOf[part.Station] = list = new List<StationPart>();
                    list.Add(part);
                }
            }

            foreach (Entity station in StationQueries.Stations(em))
            {
                Station s = em.GetComponentData<Station>(station);
                if (s.Facility != Entity.Null && !converted.Contains(s.Facility)) continue;   // an old station's legacy platforms: the facility is its staff
                var input = new StationStaffInput();
                long upkeep = 0;
                if (platformsOf.TryGetValue(station, out List<Platform> platforms))
                {
                    foreach (Platform p in platforms)
                    {
                        input.OpenAreaM2 += Math.Max(0f, p.Length) * Math.Max(0f, p.Width);
                        if (p.CostCents > 0 && costs.Has(StationPartKeys.Platform)) upkeep += StationPricing.PartUpkeepCentsPerYear(StationPartKeys.Platform, p.CostCents);
                    }
                }

                if (partsOf.TryGetValue(station, out List<StationPart> parts))
                {
                    foreach (StationPart part in parts)
                    {
                        string key = StationPartKinds.CostKey(part.Kind);
                        if (key != null && costs.Has(key))
                        {
                            input.Add(key);
                            if (part.CostCents > 0) upkeep += StationPricing.PartUpkeepCentsPerYear(key, part.CostCents);
                        }

                        if (part.Kind == StationPartKind.Building || part.Kind == StationPartKind.Concourse || part.Kind == StationPartKind.ConcourseOverTracks)
                        {
                            input.EnclosedAreaM2 += Math.Max(0f, part.Length) * Math.Max(0f, part.Width);
                        }

                        if (part.Kind == StationPartKind.StationBox || part.Kind == StationPartKind.Cavern || part.Level < 0) input.Underground = true;
                    }
                }

                // The lines calling: those whose stops or platforms are the station's (#1392), and those given a fare mode here.
                var timetables = new List<Timetable>();
                bool driverless = false, crewed = false;
                var fared = new HashSet<Entity>();
                if (em.HasBuffer<StationLineFare>(station))
                {
                    foreach (StationLineFare fare in em.GetBuffer<StationLineFare>(station, true)) fared.Add(fare.Line);
                }

                foreach (var l in lines)
                {
                    if (!l.stations.Contains(station) && !fared.Contains(l.entity)) continue;
                    timetables.Add(l.timetable);
                    driverless |= l.driverless;
                    crewed |= l.crewed;
                }

                StationOpening opening = StationStaffing.Opening(timetables, rules);
                long perDay = StationWalks.StopKeyOf(em, station) is long stopKey ? riders?.StopRidersPerDay(stopKey) ?? 0 : 0;
                input.PassengersPerDay = (int)Math.Min(int.MaxValue, perDay);
                StationStaffPlan plan = StationStaffing.Plan(input, opening, rules, costs);
                int postId = StationBudget.PostId(PersistentIds.Of(em, station));
                int workers = economy == null || plan.Jobs <= 0 ? -1 : economy.PublicStaff.Workers(postId);
                result.Add(new StationStaffEntry
                {
                    Entity = station,
                    PostId = postId,
                    Position = Anchor(em, firstPlatform.TryGetValue(station, out Entity first) ? first : Entity.Null),
                    Plan = plan,
                    Jobs = plan.Jobs,
                    Opening = opening,
                    Underground = input.Underground,
                    DriverlessService = driverless,
                    CrewedService = crewed,
                    UpkeepCentsPerYear = upkeep,
                    ContractCentsPerYear = StationStaffing.ContractCleaningCents(plan, StationStaffing.CleaningPostCentsPerYear(opening, cleanerWage, rules)),
                    RidersPerDay = perDay,
                    EnergyKwh = StationStaffing.EnergyKwhPerYear(input, opening, rules, costs),
                    State = StationStaffing.State(plan, workers, input.Underground, driverless, timetables.Count > 0),
                });
            }

            return result;
        }

        static void AddStationOf(EntityManager em, Entity platform, HashSet<Entity> into)
        {
            if (platform == Entity.Null || !em.Exists(platform) || !em.HasComponent<Platform>(platform)) return;
            Entity station = em.GetComponentData<Platform>(platform).Station;
            if (station != Entity.Null) into.Add(station);
        }

        /// <summary>Where a drawn station's staff are posted: the middle of its first platform (0, 0 when it has none).</summary>
        static MapPoint Anchor(EntityManager em, Entity platform)
        {
            if (platform == Entity.Null || !em.Exists(platform)) return default;
            Platform data = em.GetComponentData<Platform>(platform);
            if (data.Segment == Entity.Null || !em.Exists(data.Segment)) return default;
            Unity.Mathematics.float3 at = StationQueries.Extent(em, platform).Middle;
            return new MapPoint((int)Math.Round(at.x, MidpointRounding.AwayFromZero), (int)Math.Round(at.z, MidpointRounding.AwayFromZero));
        }

        /// <summary>The stations' upkeep, energy and staff on the budget (<see cref="StationBudget"/>), again when they change.</summary>
        void Book(EconomyWorld economy)
        {
            MunicipalBudget budget = economy?.Budget;
            if (budget == null)
            {
                m_Budget = null;
                return;
            }

            uint revision = StationStaffBook.Revision;
            int staff = economy.PublicStaff.Version;
            long price = EnergyPrices.ElectricityCentsPerKwh;
            if (budget == m_Budget && revision == m_BookedRevision && staff == m_BookedStaff && price == m_BookedEnergyPrice && !Dirty()) return;
            m_Budget = budget;
            m_BookedRevision = revision;
            m_BookedStaff = staff;
            m_BookedEnergyPrice = price;
            long upkeep = 0;
            double kwh = 0;
            var ids = new List<int>();
            foreach (StationStaffEntry e in StationStaffBook.Entries)
            {
                upkeep += e.UpkeepCentsPerYear + e.ContractCentsPerYear;
                kwh += e.EnergyKwh;
                if (e.Jobs > 0) ids.Add(e.PostId);
            }

            budget.SetRecurring(StationBudget.UpkeepId, Translations.Mark("Stations: upkeep, staff and energy"),
                StationBudget.MonthlyCents(upkeep, StationBudget.EnergyCents(kwh), ids, economy.PublicStaff.MonthlyWagesCents));
        }

        long m_BookedUpkeep = -1;

        /// <summary>The parts' upkeep or energy changed without the posts doing so (a part bought).</summary>
        bool Dirty()
        {
            long total = 0;
            foreach (StationStaffEntry e in StationStaffBook.Entries) total += e.UpkeepCentsPerYear + e.ContractCentsPerYear + (long)e.EnergyKwh;
            if (total == m_BookedUpkeep) return false;
            m_BookedUpkeep = total;
            return true;
        }
    }
}
