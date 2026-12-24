using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Festivities;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Services
{
    /// <summary>Singleton holding the world's <see cref="CityEventLog"/> (issue #761).</summary>
    public sealed class CityEventState : IComponentData
    {
        public CityEventLog Log = new CityEventLog();
    }

    /// <summary>
    /// The city's own events (issue #761, docs/PEOPLE.md "City events"): the
    /// festivals, markets, concerts and runs of the region's calendar
    /// (<see cref="RegionCalendars.Events"/>). Each new day, after the sports
    /// events (<see cref="SportsEventSystem"/>, whose crowds these are drawn
    /// with) and before people from outside plan theirs
    /// (<see cref="OutsideVisitorSystem"/>):
    /// <list type="number">
    /// <item>each event due today, that the player has not switched off, takes
    /// a town square or park (<see cref="CityEvents.ChooseHost"/>);</item>
    /// <item>residents in its reach who are free go there and back as leisure
    /// trips of the day's schedule; visitors come from outside;</item>
    /// <item>its cost goes out and its income comes in on the budget line
    /// <c>events:city</c>.</item>
    /// </list>
    /// Every second the streets it closes shut before it opens and open again
    /// after it ends, through <see cref="RoadWorksSystem.Closures"/>: vehicles
    /// keep out, people walk through, and routes and bus lines go round as they
    /// do for roadworks. Deterministic as the sports events are; saved in
    /// <c>events.city</c>.
    /// </summary>
    [UpdateInGroup(typeof(PeopleSystemGroup))]
    [UpdateAfter(typeof(SportsEventSystem))]
    [UpdateBefore(typeof(OutsideVisitorSystem))]
    [UpdateBefore(typeof(TripDispatchSystem))]
    public partial class CityEventSystem : SystemBase
    {
        /// <summary>The budget line of their costs and income.</summary>
        public const string BudgetLine = "events:city";

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RequireForUpdate<PeopleSingleton>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay && clock.Tick % SimConstants.TicksPerSecond != 0) return;
            CompleteDependency();
            if (clock.StartedNewDay) RunDay(EntityManager, clock);
            UpdateStreets(EntityManager, clock.CalendarMs);
        }

        /// <summary>The world's event log.</summary>
        public static CityEventLog Log(EntityManager em)
        {
            CityEventLog log = LogOrNull(em);
            if (log != null) return log;
            Entity e = em.CreateEntity();
            em.SetName(e, "CityEvents"); // i18n-ignore: entity name for the debugger
            var state = new CityEventState();
            em.AddComponentData(e, state);
            return state.Log;
        }

        /// <summary>The log, or null in a world that has none yet: for readers that may not add an entity.</summary>
        public static CityEventLog LogOrNull(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(CityEventState));
            return q.IsEmpty ? null : em.GetComponentData<CityEventState>(q.GetSingletonEntity()).Log;
        }

        internal static void Replace(EntityManager em, CityEventLog log)
        {
            Log(em);
            using EntityQuery q = em.CreateEntityQuery(typeof(CityEventState));
            em.GetComponentData<CityEventState>(q.GetSingletonEntity()).Log = log ?? new CityEventLog();
        }

        /// <summary>The city is south of the equator: its seasons are turned round.</summary>
        public static bool Southern => Core.Sky.SkySession.Latitude < 0;

        /// <summary>People living in the city.</summary>
        public static long Population(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PopulationStats));
            return q.IsEmpty ? 0 : em.GetComponentData<PopulationStats>(q.GetSingletonEntity()).Residents;
        }

        /// <summary>The city's squares and parks that may hold events, by id.</summary>
        public static List<EventHost> Hosts(EntityManager em)
        {
            var hosts = new List<EventHost>();
            foreach (ServiceBuilding b in ServiceBuildings.All(em))
            {
                if (!b.Open) continue;
                ServiceType type = ServiceRegistry.Current.Find(b.TypeKey);
                if (type == null || string.IsNullOrEmpty(type.Holds)) continue;
                hosts.Add(new EventHost { Id = b.Id, Place = type.Holds, Capacity = type.Capacity });
            }

            return hosts;
        }

        /// <summary>Holds the day's events: public so tests can run a day. Returns the events held.</summary>
        public static List<CityEventRecord> RunDay(EntityManager em, in SimClock clock)
        {
            var held = new List<CityEventRecord>();
            CityEventLog log = Log(em);
            int day = (int)clock.DayNumber;
            if (log.LastDay >= day) return held;
            log.LastDay = day;

            bool southern = Southern;
            long population = Population(em);
            var due = new List<CityEventSpec>();
            foreach (CityEventSpec spec in RegionCalendars.Events)
            {
                if (log.IsOn(spec.Id) && CityEvents.IsDue(spec, day, southern, PublicHolidayCalendar.Current, population)) due.Add(spec);
            }

            if (due.Count == 0) return held;
            List<EventHost> hosts = Hosts(em);
            if (hosts.Count == 0) return held;

            using EntityQuery pq = em.CreateEntityQuery(typeof(PeopleSingleton));
            if (!pq.TryGetSingletonEntity<PeopleSingleton>(out Entity people)) return held;
            int sampleEvery = math.max(1, em.GetComponentData<TripExchange>(people).SampleEvery);
            long dayStart = (long)day * GameCalendar.MsPerDay;
            Dictionary<ulong, List<(long from, long to)>> away = SportsEventSystem.Away(em, people);
            List<SportsEventSystem.Fan> fans = SportsEventSystem.Fans(em, day);

            int weatherPercent = 100;
            if (Core.Sky.WeatherOutlook.TryForDay(em, day, clock.WorldSeed, out Core.Sky.WeatherState outlook))
                weatherPercent = Core.Sky.WeatherEffects.LeisureTripPercent(outlook);

            var going = new HashSet<ulong>();
            var busy = new HashSet<int>();
            var added = new List<TripRequest>();
            MunicipalBudget budget = EconomySession.Current?.Budget;
            foreach (CityEventSpec spec in due)
            {
                int hostId = CityEvents.ChooseHost(spec, hosts, log.HostOf(spec.Id), busy);
                if (hostId == 0 || !ServiceBuildings.TryFind(em, hostId, out _, out ServiceBuilding host)) continue;
                busy.Add(hostId);

                var at = new float3(host.Position.x, 0f, host.Position.y);
                long windowFrom = dayStart + (spec.StartMinute - 90) * (long)GameCalendar.MsPerMinute;
                long windowTo = dayStart + (spec.StartMinute + spec.DurationMinutes + 30) * (long)GameCalendar.MsPerMinute;
                bool allDay = spec.StayMinutes < spec.DurationMinutes;
                int salt = CityEvents.Salt(spec.Id);
                int interested = 0;
                var free = new List<ulong>();
                var byId = new Dictionary<ulong, SportsEventSystem.Fan>();
                foreach (SportsEventSystem.Fan f in fans)
                {
                    if (spec.CatchmentMetres > 0 && math.distance(f.Home.HomePosition.xz, host.Position) > spec.CatchmentMetres) continue;
                    interested++;
                    if (going.Contains(f.PersonId)) continue;

                    // An event that lasts all day is visited while one is free; the rest take all of one's time.
                    if (allDay)
                    {
                        ulong when = SportsEvents.Draw(clock.WorldSeed, hostId, day, salt, f.PersonId);
                        windowFrom = dayStart + (CityEvents.ArriveMinute(spec, when) - 60) * (long)GameCalendar.MsPerMinute;
                        windowTo = dayStart + (CityEvents.BackMinute(spec, when) + 30) * (long)GameCalendar.MsPerMinute;
                    }

                    if (SportsEventSystem.Busy(away, f.PersonId, windowFrom, windowTo)) continue;
                    free.Add(f.PersonId);
                    byId[f.PersonId] = f;
                }

                bool covered = Covered(em, spec, host.Position);
                (int residents, int visitors) = CityEvents.Attendance(spec, interested, weatherPercent, covered);
                List<ulong> chosen = SportsEvents.Choose(free, residents, clock.WorldSeed, hostId, day, salt);
                int trips = 0;
                foreach (ulong id in chosen)
                {
                    going.Add(id);
                    ulong draw = SportsEvents.Draw(clock.WorldSeed, hostId, day, salt, id);
                    if (!SportsEvents.Sampled(draw, sampleEvery)) continue;
                    SportsEventSystem.Fan f = byId[id];
                    bool car = f.Home.Cars > 0;
                    var home = new PlaceRef(PlaceKind.Home, f.Home.HomeId, f.Home.HomePosition);
                    var place = new PlaceRef(PlaceKind.Leisure, hostId, at);
                    int travel = DayPlanner.EstimateTravelSeconds(math.distance(f.Home.HomePosition, at), car);
                    int back = math.min(CityEvents.BackMinute(spec, draw), DayPlanner.LatestReturnMinute);
                    added.Add(SportsEventSystem.Trip(f, id, home, place, TripPurpose.Leisure, dayStart + CityEvents.LeaveMinute(spec, travel, draw) * (long)GameCalendar.MsPerMinute, car, sampleEvery));
                    added.Add(SportsEventSystem.Trip(f, id, place, home, TripPurpose.Home, dayStart + back * (long)GameCalendar.MsPerMinute, car, sampleEvery));
                    trips++;
                }

                var record = new CityEventRecord
                {
                    Day = day,
                    EventId = spec.Id,
                    Name = spec.Name,
                    Kind = spec.Kind,
                    HostId = hostId,
                    StartMinute = spec.StartMinute,
                    DurationMinutes = spec.DurationMinutes,
                    StayMinutes = spec.StayMinutes,
                    Residents = chosen.Count,
                    Visitors = visitors,
                    Trips = trips,
                    CostCents = spec.CostCents + (chosen.Count + (long)visitors) * spec.CostCentsPerHead,
                    IncomeCents = (chosen.Count + (long)visitors) * spec.IncomeCentsPerHead,
                    Covered = covered,
                };
                var roads = new List<ulong>();
                if (spec.ClosesMetres > 0) CityEventStreets.Near(em, host.Position, spec.ClosesMetres, roads);
                if (spec.RouteMetres > 0) record.RouteMetres = CityEventStreets.Race(em, host.Position, spec.RouteMetres, roads);
                if (roads.Count > CityEventRecord.MaxRoads) roads.RemoveRange(CityEventRecord.MaxRoads, roads.Count - CityEventRecord.MaxRoads);
                record.Roads = roads.ToArray();

                if (record.IncomeCents > 0) budget?.Receive(BudgetLine, record.IncomeCents);
                if (record.CostCents > 0) budget?.Pay(BudgetLine, record.CostCents);
                bool first = log.Find(spec.Id, day - 1) == null;
                log.Add(record);
                held.Add(record);
                if (first && !spec.Regular) Announce(clock.CalendarMs, record, at);
            }

            if (added.Count > 0) SportsEventSystem.Merge(em, people, added, day);
            return held;
        }

        /// <summary>Whether the services an event needs are near its place; one no package has is not missed.</summary>
        public static bool Covered(EntityManager em, CityEventSpec spec, float2 at)
        {
            ServiceCoverageMap map = null;
            foreach (string need in spec.Needs)
            {
                if (ServiceRegistry.Current.FindCategory(need) == null) continue;
                map ??= ServiceBuildings.Coverage(em);
                if (map.ServedBy(at.x, at.y, need) == 0) return false;
            }

            return true;
        }

        static void Announce(long nowMs, CityEventRecord r, float3 at)
        {
            // TRANSLATORS: The text of a notice about a city event such as a festival or a market. {0}: how many people are expected
            string body = Translations.T("About {0} people are expected.", r.Attendance.ToString("N0"));
            if (r.Roads.Length > 0)
            {
                // TRANSLATORS: Part of a notice about a city event: when the streets around it are closed to vehicles. {0} and {1}: times, such as 09:00
                body += " " + Translations.T("The streets there are closed to vehicles from {0} to {1}.",
                    Clock(r.StartMinute - CityEventRecord.CloseBeforeMinutes), Clock(r.StartMinute + r.DurationMinutes + CityEventRecord.CloseAfterMinutes));
            }

            // TRANSLATORS: Part of a notice about a city event: why it draws fewer people than it could
            if (!r.Covered) body += " " + Translations.T("Half of the crowd stays away: there is no police or health service near.");

            NotificationFeed.Post(nowMs, NotificationArea.Citizens, r.Covered ? Importance.Info : Importance.Notable,
                new LocalText(r.Name), body, at);
        }

        static string Clock(int minute)
        {
            minute = (minute % 1440 + 1440) % 1440;
            return $"{minute / 60:00}:{minute % 60:00}";
        }

        /// <summary>Shuts and opens the events' streets for the moment. True when any changed: the lanes are built again.</summary>
        public static bool UpdateStreets(EntityManager em, long calendarMs)
        {
            CityEventLog log = LogOrNull(em);
            if (log == null) return false;
            List<ulong> before = Shut(log);
            if (!log.Update(calendarMs)) return false;
            List<ulong> after = Shut(log);
            List<Entity> roads = Find(em, before.Count > 0 ? before : after);
            if (roads.Count == 0) roads = Find(em, after);
            if (roads.Count == 0) return false; // they have been demolished since
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(roads[0]).Start);
            return true;
        }

        /// <summary>The road segments closed for events now, in persistent-id order.</summary>
        public static List<Entity> ClosedRoads(EntityManager em)
        {
            CityEventLog log = LogOrNull(em);
            return log == null ? new List<Entity>() : Find(em, Shut(log));
        }

        static List<ulong> Shut(CityEventLog log)
        {
            var ids = new List<ulong>();
            foreach (CityEventRecord r in log.Recent)
            {
                if (r.Shut) ids.AddRange(r.Roads);
            }

            return ids;
        }

        static List<Entity> Find(EntityManager em, List<ulong> ids)
        {
            var found = new List<Entity>();
            if (ids.Count == 0) return found;
            var wanted = new HashSet<ulong>(ids);
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> all = q.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (wanted.Contains(all[i].Value)) found.Add(entities[i]);
            }

            found.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            return found;
        }
    }

    /// <summary>
    /// Which streets a city event closes (issue #761): those round its place,
    /// or a run's route. Only ordinary streets: no motorways or trunk roads, no
    /// tunnels, and none with tram or railway track, which would stop the trams.
    /// </summary>
    public static class CityEventStreets
    {
        /// <summary>The strips that shut: where cars and buses drive. Pavements, cycle tracks and parking stay.</summary>
        public static bool[] ClosedStrips(CrossSection section)
        {
            var closed = new bool[section.Lanes.Count];
            for (int i = 0; i < closed.Length; i++) closed[i] = Closes(section.Lanes[i].Type);
            return closed;
        }

        static bool Closes(LaneType type) => type == LaneType.Driving || type == LaneType.Bus || type == LaneType.SharedLeftTurn;

        /// <summary>Whether a street may be shut for an event.</summary>
        public static bool Closable(EntityManager em, Entity segment, in RoadSegment data, bool arterials)
        {
            if (data.Vertical.Tunnels()) return false;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (section.Class != RoadClass.Local && section.Class != RoadClass.Collector && !(arterials && section.Class == RoadClass.Arterial)) return false;
            bool closes = false;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type.IsTrack()) return false;
                closes |= Closes(section.Lanes[i].Type);
            }

            return closes;
        }

        /// <summary>
        /// Adds the streets round a place: those with a third or more of their
        /// length within <paramref name="metres"/>, or where there is none the
        /// one that comes nearest.
        /// </summary>
        public static void Near(EntityManager em, float2 at, float metres, List<ulong> into)
        {
            const int Samples = 12;
            List<(ulong id, Entity segment, RoadSegment data)> streets = Streets(em, at, metres);
            ulong nearest = 0;
            float nearestDistance = float.MaxValue;
            int before = into.Count;
            foreach ((ulong id, Entity segment, RoadSegment data) in streets)
            {
                int inside = 0;
                float distance = float.MaxValue;
                for (int i = 0; i <= Samples; i++)
                {
                    float d = math.distance(data.Curve.Position(i / (float)Samples).xz, at);
                    distance = math.min(distance, d);
                    if (d <= metres) inside++;
                }

                if (distance > metres || !Closable(em, segment, data, arterials: false)) continue;
                if (inside * 3 >= Samples + 1) into.Add(id);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = id;
                }
            }

            if (into.Count == before && nearest != 0) into.Add(nearest);
        }

        /// <summary>Adds the streets of a run of about <paramref name="metres"/> that starts at the corner nearest a place. Returns its length, 0 for none.</summary>
        public static int Race(EntityManager em, float2 at, int metres, List<ulong> into)
        {
            var corners = new Dictionary<Entity, int>();
            var positions = new List<float2>();
            var streets = new List<RaceRoute.Street>();
            foreach ((ulong id, Entity segment, RoadSegment data) in Streets(em, at, metres * 0.6f))
            {
                if (!Closable(em, segment, data, arterials: true)) continue;
                streets.Add(new RaceRoute.Street(Corner(data.Start, data.Curve.Position(0f).xz), Corner(data.End, data.Curve.Position(1f).xz), (int)math.round(data.Length), id));
            }

            int start = -1;
            for (int c = 0; c < positions.Count; c++)
            {
                if (start < 0 || math.distancesq(positions[c], at) < math.distancesq(positions[start], at)) start = c;
            }

            RaceRoute route = start < 0 ? null : RaceRoute.Find(positions.Count, streets, start, metres);
            if (route == null) return 0;
            foreach (ulong id in route.Streets)
            {
                if (!into.Contains(id)) into.Add(id);
            }

            return route.Metres;

            int Corner(Entity node, float2 position)
            {
                if (corners.TryGetValue(node, out int c)) return c;
                corners[node] = positions.Count;
                positions.Add(position);
                return positions.Count - 1;
            }
        }

        /// <summary>The road segments whose curve may come within a distance of a point, in persistent-id order.</summary>
        static List<(ulong id, Entity segment, RoadSegment data)> Streets(EntityManager em, float2 at, float metres)
        {
            var list = new List<(ulong id, Entity segment, RoadSegment data)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            using NativeArray<PersistentId> ids = q.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (math.distance(segments[i].Curve.Position(0.5f).xz, at) > metres + segments[i].Length) continue;
                list.Add((ids[i].Value, entities[i], segments[i]));
            }

            list.Sort((a, b) => a.id.CompareTo(b.id));
            return list;
        }
    }

    /// <summary>
    /// Saves the city's events (<see cref="CityEventLog.Write"/>): kinds switched
    /// off, places picked, the latest with the streets they close, and totals.
    /// The day's trips are saved with the people's schedule. A save without it
    /// had no events: they start on its next day.
    /// </summary>
    [SaveSection]
    public sealed class CityEventSaveSection : SaveSection
    {
        public override string Id => "events.city";
        public override int Version => 1;

        /// <summary>After the sports events (432).</summary>
        public override int Order => 433;

        public override void Write(SaveWriter w) => CityEventSystem.Log(w.EntityManager).Write(w.Out);

        public override void Read(SaveReader r)
        {
            BinaryReader i = r.In;
            CityEventSystem.Replace(r.EntityManager, CityEventLog.Read(i));
        }

        public override void ReadMissing(SaveReader r) => CityEventSystem.Replace(r.EntityManager, new CityEventLog());
    }
}
