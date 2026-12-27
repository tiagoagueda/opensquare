using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Monorails in service (issue #199): their stations and sections in the
    /// journey planner's network (<see cref="IPeopleMover"/>, so trips choose
    /// them like any other line), a train every cycle over trains while the
    /// line is open, the fares of journeys that start on them, their riders
    /// month by month, the trains' power and crews every service hour and the
    /// beam's and stations' upkeep every month. Trains are not simulated one
    /// by one: where each is follows from the clock (<see cref="MonorailRun"/>).
    /// Everything follows the saved lines and the clock, so it replays the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TransportSystem))]
    public sealed partial class MonorailSystem : SystemBase, IPeopleMover
    {
        /// <summary>Budget line of the beam's and stations' upkeep.</summary>
        public const string UpkeepId = "transport.monorails";

        const long MsPerHour = 3_600_000;

        sealed class Running
        {
            public Entity Entity;
            public MonorailType Type;
            public double CycleSeconds;
            public int Headway;
            public float BeamMetres;

            /// <summary>The trains in service: those its depots have room for (#1145).</summary>
            public int Trains;

            /// <summary>The share of its riders who do not pay, basis points (#1554).</summary>
            public int EvasionBp;
        }

        uint m_Version = uint.MaxValue;
        (uint lines, uint transport, uint parts) m_EvasionVersions = (uint.MaxValue, 0u, 0u);
        int m_Minute = -1;
        TransitGraph m_Graph = new TransitGraph();
        readonly Dictionary<int, Running> m_Lines = new Dictionary<int, Running>();
        MunicipalBudget m_Budget;
        long m_Upkeep = -1;

        public PeopleMoverKind Kind => PeopleMoverKind.Monorail;

        public TransitGraph Graph
        {
            get
            {
                Keep();
                return m_Graph;
            }
        }

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            Keep();
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            BookHours(clock);
            RollMonth(clock.CalendarMs);
            KeepUpkeep();
        }

        /// <summary>Forget what was built from the lines (a game was loaded).</summary>
        public void Invalidate()
        {
            m_Version = uint.MaxValue;
            m_Minute = -1;
            m_Upkeep = -1;
        }

        // The graph follows the lines; the headways follow the time of day.
        void Keep()
        {
            EntityManager em = EntityManager;
            uint version = MonorailEditor.Version(em);
            if (version != m_Version)
            {
                m_Version = version;
                m_Minute = -1;
                m_Upkeep = -1;
                Rebuild();
                m_EvasionVersions = (uint.MaxValue, 0u, 0u); // new running lines, also after a load that kept every version (#1554)
            }

            // The gates and validators of its stations change with their parts (#1554).
            (uint, uint, uint) versions = (version, TransportEditor.Version(em), Stations.StationPartPlacer.Version);
            if (!versions.Equals(m_EvasionVersions))
            {
                m_EvasionVersions = versions;
                foreach (Running r in m_Lines.Values) r.EvasionBp = em.Exists(r.Entity) ? MoverFares.EvasionBp(em, r.Entity) : 0;
            }

            using EntityQuery query = em.CreateEntityQuery(typeof(SimClock));
            if (!query.TryGetSingleton(out SimClock clock))
            {
                return;
            }

            int minute = MinuteOfDay(clock.CalendarMs);
            if (minute == m_Minute)
            {
                return;
            }

            m_Minute = minute;
            foreach (TransitGraph.Line gl in m_Graph.Lines)
            {
                int number = PeopleMovers.NumberOf(gl.Id);
                gl.HeadwaySeconds = m_Lines.TryGetValue(number, out Running r) && r.Type.OpenAt(minute) ? r.Headway : 0;
            }
        }

        static int MinuteOfDay(long calendarMs)
        {
            long day = GameCalendar.DayNumber(calendarMs);
            return (int)((calendarMs - day * GameCalendar.MsPerDay) / GameCalendar.MsPerMinute);
        }

        void Rebuild()
        {
            EntityManager em = EntityManager;
            var g = new TransitGraph();
            m_Lines.Clear();

            // A line that starts at another's station (issue #1145) calls at the same stop: changing there is a walk along the platform.
            var stops = new Dictionary<(float, float), long>();
            foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(em))
            {
                MonorailType type = MonorailCatalog.Type(line.TypeId);
                if (type == null || line.Number <= 0 || line.Number >= PeopleMovers.LineIdsPerKind || m_Lines.ContainsKey(line.Number))
                {
                    continue;
                }

                MonorailLayout built = MonorailEditor.Built(em, e);
                var keys = new List<long>();
                int station = 0;
                for (int i = 0; i < built.Supports.Count; i++)
                {
                    MonorailSupport s = built.Supports[i];
                    if (!s.Station)
                    {
                        continue;
                    }

                    long key = PeopleMovers.StationKey(PeopleMoverKind.Monorail, line.Number, station++);
                    // A station shared with the line it starts or ends on is one stop (#1145).
                    bool sharedStop = (i == 0 && line.Shared > 0) || (i == built.Supports.Count - 1 && line.EndShared > 0);
                    if (sharedStop && stops.TryGetValue((s.X, s.Z), out long shared))
                    {
                        key = shared;
                    }
                    else
                    {
                        stops[(s.X, s.Z)] = key;
                    }

                    keys.Add(key);
                    g.AddStop(key, s.X, s.Z);
                    // Below ground (#1679): down the stairs or the lift first.
                    if (MonorailEditor.IsBelow(s))
                    {
                        float depth = Core.Terrain.MapSession.GroundHeight(s.X, s.Z) - s.Y;
                        g.SetEntrances(key, new[] { new TransitGraph.StopEntrance(s.X, s.Z, Core.Underground.UndergroundStations.InsideSeconds(type.StationLength * 0.25f, depth)) });
                    }
                }

                if (keys.Count < 2)
                {
                    continue;
                }

                double cycle = built.CycleSeconds(type);
                // Only the trains its depots have room for run (#1145); with none, the line does not run.
                int trains = MonorailDepotEditor.InService(em, line.Number);
                if (trains <= 0)
                {
                    continue;
                }

                m_Lines[line.Number] = new Running
                {
                    Entity = e,
                    Type = type,
                    CycleSeconds = cycle,
                    Headway = Monorails.HeadwaySeconds(cycle, trains),
                    BeamMetres = built.BeamMetres,
                    Trains = trains,
                };
                g.AddLine(Monorails.GraphLine(PeopleMovers.LineId(PeopleMoverKind.Monorail, line.Number), type, keys, built.SectionMetres, 0));
            }

            m_Graph = g;
        }

        public bool Runs(int lineId) =>
            PeopleMovers.KindOf(lineId) == PeopleMoverKind.Monorail && m_Lines.ContainsKey(PeopleMovers.NumberOf(lineId));

        /// <summary>The share of a line's riders who do not pay, basis points, as its fares are collected (#1554).</summary>
        public int EvasionBpOf(int number) => m_Lines.TryGetValue(number, out Running r) ? r.EvasionBp : 0;

        /// <summary>The city runs its monorails itself: the fares are its income.</summary>
        public void ChargeFare(int lineId, long cents)
        {
            if (cents <= 0 || !m_Lines.TryGetValue(PeopleMovers.NumberOf(lineId), out Running r) || !EntityManager.Exists(r.Entity))
            {
                return;
            }

            cents = FareChecks.Collected(cents, r.EvasionBp); // some ride without paying (#1554)
            MonorailLine line = EntityManager.GetComponentData<MonorailLine>(r.Entity);
            line.FaresThisMonthCents += cents;
            EntityManager.SetComponentData(r.Entity, line);
            EconomySession.Current?.Budget?.Receive(BusService.FareIncomeLine, cents);
        }

        public void CountRiders(int lineId, int riders)
        {
            if (riders <= 0 || !m_Lines.TryGetValue(PeopleMovers.NumberOf(lineId), out Running r) || !EntityManager.Exists(r.Entity))
            {
                return;
            }

            MonorailLine line = EntityManager.GetComponentData<MonorailLine>(r.Entity);
            line.RidersThisMonth += riders;
            EntityManager.SetComponentData(r.Entity, line);
        }

        // Each service hour that ended since the last tick: the trains' power and crews.
        void BookHours(in SimClock clock)
        {
            long from = GameCalendar.FloorDiv(clock.PreviousCalendarMs, MsPerHour);
            long to = GameCalendar.FloorDiv(clock.CalendarMs, MsPerHour);
            if (to <= from || m_Lines.Count == 0)
            {
                return;
            }

            // A jump of more than two days (a pace change, a loaded game) books only the last two.
            from = math.max(from, to - 48);
            EntityManager em = EntityManager;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            foreach ((Entity e, MonorailLine l) in MonorailEditor.Lines(em))
            {
                if (!m_Lines.TryGetValue(l.Number, out Running r) || r.Entity != e)
                {
                    continue;
                }

                MonorailLine line = l;
                int trains = r.Trains;
                long cost = 0;
                for (long h = from + 1; h <= to; h++)
                {
                    int finished = (int)(((h - 1) % 24 + 24) % 24);
                    if (r.Type.OpenAt(finished * 60 + 30))
                    {
                        cost += Monorails.HourCostCents(r.Type, r.BeamMetres, r.CycleSeconds, trains)
                            + Monorails.MaintenanceHourCents(r.Type, r.BeamMetres, r.CycleSeconds, trains);
                    }
                }

                if (cost <= 0)
                {
                    continue;
                }

                line.RunningThisMonthCents += cost;
                em.SetComponentData(e, line);
                budget?.Pay(BusService.OperatingCostLine, cost);
            }
        }

        // A new calendar month: this month's riders, fares and costs become last month's.
        void RollMonth(long calendarMs)
        {
            EntityManager em = EntityManager;
            using EntityQuery query = em.CreateEntityQuery(typeof(MonorailNetwork));
            if (!query.TryGetSingletonEntity<MonorailNetwork>(out Entity networkEntity))
            {
                return;
            }

            long month = GameCalendar.MonthNumber(calendarMs);
            MonorailNetwork network = em.GetComponentData<MonorailNetwork>(networkEntity);
            if (network.Month == month)
            {
                return;
            }

            bool first = network.Month == 0;
            network.Month = month;
            em.SetComponentData(networkEntity, network);
            if (first)
            {
                return;
            }

            foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(em))
            {
                MonorailLine l = line;
                l.RidersLastMonth = l.RidersThisMonth;
                l.FaresLastMonthCents = l.FaresThisMonthCents;
                l.RunningLastMonthCents = l.RunningThisMonthCents;
                l.RidersThisMonth = 0;
                l.FaresThisMonthCents = 0;
                l.RunningThisMonthCents = 0;
                em.SetComponentData(e, l);
            }
        }

        // The economy is replaced on every new game, so check the budget each tick (a reference compare).
        void KeepUpkeep()
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null)
            {
                m_Budget = null;
                return;
            }

            if (budget == m_Budget && m_Upkeep >= 0)
            {
                return;
            }

            m_Budget = budget;
            m_Upkeep = MonorailEditor.MonthlyUpkeepCents(EntityManager);
            // TRANSLATORS: A name or label in the monorail system. Short text: keep the translation short too
            budget.SetRecurring(UpkeepId, Translations.Mark("Monorails"), m_Upkeep);
        }

        /// <summary>The monorails of a world, or null when it has none.</summary>
        public static MonorailSystem Of(World world) => world?.GetExistingSystemManaged<MonorailSystem>();
    }
}
