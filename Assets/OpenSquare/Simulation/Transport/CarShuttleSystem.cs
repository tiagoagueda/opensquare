using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Car shuttles in service (#1197, docs/TRANSIT.md "Car shuttles"): every two-way rail line
    /// whose trains have vehicle carriers (wagons with <c>carries_vehicles</c>,
    /// <see cref="ShuttleTrain"/>) is a car shuttle between the terminals at its two ends
    /// (<see cref="TransportFacilityType.IsShuttleTerminal"/>; an end at an ordinary station takes
    /// nobody), or between one and the world beyond the map edge. Car trips, lorries' loads and
    /// coach lines book onto it when it beats the road; they drive to the terminal through
    /// traffic (<see cref="CarShuttleJourneys"/>), check in and queue, and while one of the line's
    /// trains stands there those bound here drive off and the queue drives on until boarding
    /// closes (<see cref="CarShuttles.Work"/>), so its carriers' load parts show the vehicles really
    /// aboard; off the train, they drive on. Runs after the trains have moved, every half second,
    /// from the lines and the clock alone, so every machine does the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TransportSystem))]
    public sealed partial class CarShuttleSystem : SystemBase
    {
        /// <summary>Ticks between two looks at the shuttles' trains (half a second).</summary>
        public const int StepTicks = SimConstants.TicksPerSecond / 2;

        /// <summary>Ticks between two looks at the terminals placed (ten seconds).</summary>
        const int TerminalTicks = 10 * SimConstants.TicksPerSecond;

        /// <summary>A drive this short needs no road (from the terminal's gate to its check-in), metres.</summary>
        const float NoRoadNeededMetres = 50f;

        /// <summary>How near a trip's end must be to a terminal's road gate to be a trip into or out of the map by its shuttle, metres.</summary>
        const float GateMetres = 30f;

        /// <summary>The queues, the vehicles aboard and the totals (saved, <see cref="CarShuttleSaveSection"/>).</summary>
        public CarShuttles Shuttles { get; } = new CarShuttles();

        /// <summary>The journeys with the shuttles: driving to and from the terminals, booked (saved with them).</summary>
        public CarShuttleJourneys Journeys { get; } = new CarShuttleJourneys();

        // Each train type's carriers, by type id (looked up, never walked through); null for a type with none.
        readonly Dictionary<string, ShuttleTrain> m_Trains = new Dictionary<string, ShuttleTrain>();
        int m_CatalogGeneration = -1;
        bool m_Loaded;

        // The car-shuttle terminals placed, by stop key: their building and road gate.
        readonly Dictionary<long, (TransportFacilityType type, float2 gate)> m_Terminals = new Dictionary<long, (TransportFacilityType, float2)>();
        ulong m_TerminalsTick = ulong.MaxValue;

        // Each shuttle line's ends as it runs now: where road vehicles drive on and off (a terminal's gate, or the line's stop), and the stop keys.
        readonly Dictionary<int, (float2 gate0, float2 gate1, long key0, long key1)> m_Ends = new Dictionary<int, (float2, float2, long, long)>();

        readonly List<TripOutcome> m_Outcomes = new List<TripOutcome>();
        readonly List<ShuttleFreightArrival> m_Freight = new List<ShuttleFreightArrival>();
        readonly List<(int line, int run, int end, bool lost)> m_Coaches = new List<(int, int, int, bool)>();

        // Which shuttle a coach of a line is booked on, for its gate when it is released (saved).
        readonly Dictionary<(int line, int run), int> m_CoachOn = new Dictionary<(int, int), int>();

        public static CarShuttleSystem Of(World world) => world == null || !world.IsCreated ? null : world.GetExistingSystemManaged<CarShuttleSystem>();

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            Journeys.Records = Records; // #1414
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            ulong now = clock.Tick;
            if (m_Loaded)
            {
                // Kept while the lines are built again after a load.
                Shuttles.SeeAll(now);
                m_TerminalsTick = ulong.MaxValue;
                m_PeakDay = int.MinValue;
                m_CrossingDay = int.MinValue;
                m_Loaded = false;
            }

            Shuttles.Rules = TransitRules.Current.CarShuttles ?? ShuttleRules.Default;
            KeepSeason((int)GameCalendar.DayNumber(clock.CalendarMs));
            TrafficSystem traffic = World.GetExistingSystemManaged<TrafficSystem>();
            Journeys.Follow(TrafficOf(World), now);
            BusService buses = TransportSystem.Of(World)?.Buses;
            if (buses != null) buses.CoachShuttles = this;
            BusService.CoachBridge = CoachBridges;
            KeepDepartures(clock, buses); // #1414
            if (now % (ulong)StepTicks != 0)
            {
                return;
            }

            if (buses != null)
            {
                if (m_TerminalsTick == ulong.MaxValue || now >= m_TerminalsTick + TerminalTicks)
                {
                    FindTerminals();
                    m_TerminalsTick = now;
                }

                Step(buses, now);
                KeepWaits(now); // #1414
            }

            Journeys.Step(Shuttles, now, GateOf);
            KeepCrossings(clock, buses); // the through traffic (#1414)
            Journeys.TakeOutcomes(m_Outcomes);
            m_Freight.Clear();
            Journeys.TakeFreight(m_Freight);
            if (m_Freight.Count > 0) traffic?.Freight?.ShuttleArrivals(m_Freight);
            m_Coaches.Clear();
            Journeys.TakeCoaches(m_Coaches);
            foreach ((int line, int run, int end, bool lost) in m_Coaches)
            {
                int shuttle = m_CoachOn.TryGetValue((line, run), out int s) ? s : 0;
                m_CoachOn.Remove((line, run));
                buses?.CoachOffShuttle(line, run, lost ? null : GateOf(shuttle, end), now);
            }
        }

        // The day the season was last looked up for.
        int m_PeakDay = int.MinValue;

        // Whether the lines' peak fares are charged today (#1414), by the season of leisure travel here.
        void KeepSeason(int day)
        {
            if (day == m_PeakDay) return;
            m_PeakDay = day;
            Shuttles.Peak = ShuttleFares.IsPeak(day, Core.Sky.SkySession.Climate, TourismSeason.Southern(Core.Sky.SkySession.Latitude),
                SchoolCalendar.Current.IsSchoolHoliday(day));
        }

        /// <summary>
        /// Sets the fares of car-shuttle line <paramref name="number"/> (issue #1414), or gives it back the ruleset's (null).
        /// They hold for vehicles that set off from then on. Why nothing changed (English, marked for translation), or null.
        /// </summary>
        public static string SetFares(World world, int number, ShuttleFares? fares)
        {
            ShuttleLine line = Of(world)?.Shuttles.Find(number);
            // TRANSLATORS: why the fares of a rail line were not set: it is no car shuttle (its trains carry no road vehicles).
            if (line == null) return Translations.Mark("That line is no car shuttle.");
            line.Fares = fares;
            return null;
        }

        /// <summary>The traffic on the player's roads, or null (none yet, or a demo grid runs).</summary>
        internal static TrafficSim TrafficOf(World world)
        {
            TrafficSystem traffic = world?.GetExistingSystemManaged<TrafficSystem>();
            return traffic != null && !traffic.DemoActive ? traffic.Sim : null;
        }

        /// <summary>A game was loaded: the lines read are kept until the trains run again.</summary>
        public void Loaded() => m_Loaded = true;

        /// <summary>The carriers of a train type, or null when it has none.</summary>
        public ShuttleTrain TrainOf(TransitVehicleType type)
        {
            if (type?.Id == null) return null;
            if (AssetCatalog.Generation != m_CatalogGeneration)
            {
                m_Trains.Clear();
                m_CatalogGeneration = AssetCatalog.Generation;
            }

            if (!m_Trains.TryGetValue(type.Id, out ShuttleTrain train))
            {
                // A rolling road's (#1363): its wagons, whatever its locomotive's formation is.
                train = type.Mode == TransitMode.Freight ? Core.Freight.RollingRoadLines.Places(AssetCatalog.Current, type) : ShuttleTrain.Of(AssetCatalog.Current, type);
                m_Trains[type.Id] = train;
            }

            return train;
        }

        void FindTerminals()
        {
            m_Terminals.Clear();
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(EntityManager))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || !type.IsShuttleTerminal) continue;
                m_Terminals[(long)PersistentIds.Of(EntityManager, e)] = (type, f.LorryGate(type));
            }
        }

        /// <summary>Where road vehicles drive on and off at an end of a shuttle line (its terminal's road gate), or null when that end is beyond the map or unknown.</summary>
        public float2? GateOf(int line, int end)
        {
            if (!m_Ends.TryGetValue(line, out var e)) return null;
            ShuttleLine s = Shuttles.Find(line);
            if (s != null && s.Beyond == end) return null;
            return end == 0 ? e.gate0 : e.gate1;
        }

        // The shuttle lines among the lines, and the work at their terminals.
        internal void Step(BusService buses, ulong now)
        {
            int tps = SimConstants.TicksPerSecond;
            foreach (BusService.Line line in buses.Lines)
            {
                if (line.Travel != Core.Traffic.TravelMode.Train || (line.Freight && line.Service != Core.Freight.TerminalServiceKind.RollingRoad) || line.Def == null || line.Def.Shape != LineShape.TwoWay
                    || line.Termini == null || line.Termini.Count < 2 || line.Round.Count < 2)
                {
                    continue;
                }

                ShuttleTrain train = TrainOf(line.Type);
                if (train == null)
                {
                    continue;
                }

                int first = line.Termini[0], far = line.Termini[1];
                if (first < 0 || far <= first || far >= line.Round.Count)
                {
                    continue;
                }

                float total = 0f, outward = 0f;
                for (int i = 0; i < line.LegSeconds.Count; i++)
                {
                    total += line.LegSeconds[i];
                    if (i >= first && i < far) outward += line.LegSeconds[i];
                }

                long key0 = line.Round[first].Key, key1 = line.Round[far].Key;
                float2 p0 = line.Round[first].Position, p1 = line.Round[far].Position;
                // An end beyond the map edge (#1197): the line leaves the map there; its terminal is the rules'.
                int beyond = line.OutsideIndex == far ? 1 : line.OutsideIndex == first ? 0 : -1;
                bool t0 = m_Terminals.TryGetValue(key0, out var term0), t1 = m_Terminals.TryGetValue(key1, out var term1);
                float2 gate0 = t0 ? term0.gate : p0, gate1 = t1 ? term1.gate : p1;
                (int, int, int) at0 = Figures(t0, term0.type);
                if (line.Freight && !RollingRoadEnd(buses, line, out gate0, out at0)) continue; // #1363: CarShuttleSystem.RollingRoad.cs
                // The time its legs take has the train's long stand in it, and the trip beyond the map all in the way back.
                if (line.Freight) total = 2f * (outward = Core.Freight.RollingRoadLines.RideSeconds(math.distance(p0, p1), line.OutsideSeconds));
                m_Ends[line.Number] = (gate0, gate1, key0, key1);
                // Its ends for the quotes: where vehicles drive on and off.
                ShuttleLine shuttle = Shuttles.Keep(line.Number, train, gate0.x, gate0.y, gate1.x, gate1.y, outward, total - outward, line.Suspended ? 0 : line.HeadwayNow, now);
                Shuttles.SetEnds(shuttle, at0, Figures(t1, term1.type), beyond, now);
                Shuttles.TrimRuns(shuttle, line.Runs.Count, now);
                for (int i = 0; i < line.Runs.Count; i++)
                {
                    BusService.Run run = line.Runs[i];
                    // A mixed fleet's train is of its own type, with its own carriers.
                    ShuttleTrain own = TrainOf(line.TypeOf(run));
                    if (own == null)
                    {
                        continue;
                    }

                    if (beyond >= 0 && line.IsAway(run))
                    {
                        // Away beyond the map: what it carries there has left the map; what waits there comes in on it.
                        shuttle.Train = own;
                        Shuttles.CarryBeyond(shuttle, i, now);
                        shuttle.Train = train;
                        continue;
                    }

                    // Standing at a platform with its doors open: not on the way, short of its stop, waiting for a bay or away beyond the map.
                    if (run.Agent >= 0 || run.At < 0 || run.At >= line.Round.Count || run.ShortLeg || run.WaitingForBay || line.IsAway(run))
                    {
                        continue;
                    }

                    long key = line.Round[run.At].Key;
                    int end = key == key0 ? 0 : key == key1 ? 1 : -1;
                    if (end < 0)
                    {
                        continue;
                    }

                    shuttle.Train = own;
                    Shuttles.Work(shuttle, i, end, now, tps, line.Freight && RollingRoadClosed(line.Number) ? 0 : DepartsAt(line, run, now)); // closed: off, but nobody on
                    shuttle.Train = train;
                }
            }

            Shuttles.CloseGone(now, tps);
        }

        static (int, int, int) Figures(bool found, TransportFacilityType type) =>
            found && type != null ? (type.ShuttleBooths, type.ShuttleLaneMetres, type.ShuttleLoadingLanes) : (0, 0, 0);

        // When a train standing at a stop leaves: its own time, and at a terminus not before the line's next departure from there (the headway).
        static ulong DepartsAt(BusService.Line line, BusService.Run run, ulong now)
        {
            if (!line.IsTerminus(run.At)) return run.ReadyTick;
            if (line.HeadwayNow <= 0) return ulong.MaxValue;
            ulong due = TerminusQueue.Due(line.LastDeparture.TryGetValue(run.At, out ulong last) ? last : (ulong?)null, line.HeadwayNow, SimConstants.TicksPerSecond, now);
            return math.max(run.ReadyTick, due);
        }

        // ---------------------------------------------------------------- quotes

        static Func<float, float, float, float, float> DriveTimes(TrafficTravelTimes driving) => (ax, az, bx, bz) =>
        {
            float dx = bx - ax, dz = bz - az;
            if (dx * dx + dz * dz <= NoRoadNeededMetres * NoRoadNeededMetres)
            {
                return 0f;
            }

            int s = driving.DriveSeconds(new MapPoint((int)math.round(ax), (int)math.round(az)), new MapPoint((int)math.round(bx), (int)math.round(bz)));
            return s > 0 ? s : -1f;
        };

        /// <summary>
        /// The best trip with a car shuttle from one point to another for <paramref name="count"/>
        /// vehicles of <paramref name="kind"/> leaving now, on the roads as traffic sees them: among
        /// the shuttles running whose terminals are on the way and have room in their lanes. Not Ok
        /// when there is none.
        /// </summary>
        public ShuttleQuote Quote(float3 from, float3 to, ShuttleVehicle kind, int count, TrafficTravelTimes driving, long valueOfTimeCentsPerHour, ulong nowTick)
        {
            if (Shuttles.Lines.Count == 0 || driving == null)
            {
                return new ShuttleQuote { From = -1 };
            }

            return Shuttles.BestTrip(from.x, from.z, to.x, to.z, kind, count, DriveTimes(driving), valueOfTimeCentsPerHour, nowTick, SimConstants.TicksPerSecond, onTheWay: true);
        }

        /// <summary>The best car trip with a car shuttle (see <see cref="Quote"/>).</summary>
        public ShuttleQuote QuoteCar(float3 from, float3 to, int count, TrafficTravelTimes driving, long valueOfTimeCentsPerHour, ulong nowTick) =>
            Quote(from, to, ShuttleVehicle.Car, count, driving, valueOfTimeCentsPerHour, nowTick);

        /// <summary>
        /// A car trip that takes a quoted shuttle: it drives to the terminal, rides and drives on
        /// (<see cref="CarShuttleJourneys"/>); its outcome comes back through <see cref="TakeOutcomes"/>.
        /// False when the shuttle no longer has the line.
        /// </summary>
        public bool TakeCar(in ShuttleQuote quote, in TripRequest trip, ulong nowTick)
        {
            if (!quote.Ok || !(GateOf(quote.Line, quote.From) is float2 gate)) return false;
            float3 from = trip.From.Position, to = trip.To.Position;
            Journeys.StartTrip(Shuttles, trip, quote.Line, quote.From, from.xz, gate, to.xz, false, false, quote.DriveThereSeconds, nowTick,
                PlacesFor(quote.Line, quote.From, ShuttleVehicle.Car, math.max(1, (int)trip.Weight)));
            return true;
        }

        /// <summary>How many real vehicles a place on a train stands for now (#1581): as many as the train itself does in the line's costs (<see cref="BusService.TimeScale"/>).</summary>
        public int TimeScale => math.max(1, TransportSystem.Of(World)?.Buses?.TimeScale ?? 1);

        // The places that real vehicles coming to an end of a line take (#1581); 0 while they do not make one up.
        int PlacesFor(int number, int end, ShuttleVehicle kind, int vehicles)
        {
            ShuttleLine line = Shuttles.Find(number);
            return line == null ? 0 : CarriedVehicles.Places(ref line.PartOf(end, kind), vehicles, TimeScale);
        }

        /// <summary>
        /// A trip into or out of the map by a shuttle whose far end is beyond the map edge (#1197): one
        /// end of it is that shuttle's road gate on the map (people from outside come in by road and
        /// leave there, <see cref="BeyondGates"/>). It is booked at the end beyond (coming in) or drives
        /// to the gate (going out), and pays the fare to the line. False when neither end is such a
        /// gate, or the shuttle takes no cars now (the trip then goes as a car trip from or to the gate).
        /// </summary>
        public bool TakeBeyond(in TripRequest trip, ulong nowTick)
        {
            float2 from = trip.From.Position.xz, to = trip.To.Position.xz;
            foreach (ShuttleLine line in Shuttles.Lines)
            {
                // Only one that takes cars: nobody drives his own onto a rolling road (#1363).
                if (line.Beyond < 0 || !line.Running || line.Train.PlacesFor(ShuttleVehicle.Car) <= 0 || !(GateOf(line.Number, 1 - line.Beyond) is float2 gate)) continue;
                bool comingIn = math.distancesq(from, gate) <= GateMetres * GateMetres;
                bool goingOut = !comingIn && math.distancesq(to, gate) <= GateMetres * GateMetres;
                if (!comingIn && !goingOut) continue;
                int boardAt = comingIn ? line.Beyond : 1 - line.Beyond;
                int count = math.max(1, (int)trip.Weight);
                ShuttleQuote q = Shuttles.Quote(line, boardAt, ShuttleVehicle.Car, count, nowTick, SimConstants.TicksPerSecond);
                if (!q.Ok) return false;
                Journeys.StartTrip(Shuttles, trip, line.Number, boardAt, from, gate, to, comingIn, goingOut, 0f, nowTick);
                TransportSystem.Of(World)?.Buses?.ChargeFare(line.Number, q.FareCents * count);
                return true;
            }

            return false;
        }

        /// <summary>
        /// The road gates of shuttles whose far end is beyond the map edge (#1197), in line order: people
        /// from outside come in by car there and leave there (<c>OutsideVisitorSystem</c>), on the trains.
        /// </summary>
        public List<(int line, MapPoint gate)> BeyondGates()
        {
            var list = new List<(int, MapPoint)>();
            foreach (ShuttleLine line in Shuttles.Lines)
            {
                if (line.Beyond < 0 || !line.Running || line.Train.PlacesFor(ShuttleVehicle.Car) <= 0 || !line.Ends[1 - line.Beyond].IsTerminal || !(GateOf(line.Number, 1 - line.Beyond) is float2 gate)) continue;
                list.Add((line.Number, new MapPoint((int)math.round(gate.x), (int)math.round(gate.y))));
            }

            return list;
        }

        /// <summary>Reports the car trips by shuttle that ended to the people model.</summary>
        public void TakeOutcomes(DynamicBuffer<TripOutcome> inbox)
        {
            foreach (TripOutcome o in m_Outcomes) inbox.Add(o);
            m_Outcomes.Clear();
        }

        // ---------------------------------------------------------------- lorries

        /// <summary>
        /// A lorry's load (#1197): when a shuttle that takes lorries beats the road for it (or there is
        /// no road), it drives to the terminal, rides and drives on to where it is unloaded, and its
        /// part of the shipment is delivered then (<see cref="TrafficFreightCarrier.ShuttleArrivals"/>),
        /// its fare paid to the line. Where the calendar is fast it may share the place of one booked before
        /// (<see cref="CarShuttleJourneys.PlaceToShare"/>). Not taken: it goes by road as before. Vans and couriers' motorcycles never do.
        /// </summary>
        public TrainForLorry TakeLorry(in LorryForTrain lorry, TrafficTravelTimes driving, ulong nowTick)
        {
            DeliveryVehicle vehicle = lorry.Load.Vehicle;
            if (vehicle == DeliveryVehicle.Van || vehicle == DeliveryVehicle.Motorcycle || Shuttles.Lines.Count == 0 || driving == null) return default;
            MapPoint from = lorry.Shipment.From, to = lorry.Shipment.To;
            long vot = TransitRules.Current.ModeChoice.ValueOfTimeCentsPerHour;
            ShuttleQuote q = Shuttles.BestTrip(from.X, from.Z, to.X, to.Z, ShuttleVehicle.Lorry, 1, DriveTimes(driving), vot, nowTick, SimConstants.TicksPerSecond, onTheWay: true,
                join: Journeys.PlaceToShare(Shuttles, lorry, nowTick));
            if (!q.Ok) return default;
            int road = driving.DriveSeconds(from, to);
            if (!CarShuttles.BeatsRoad(q, road > 0 ? road : 0f, 0, vot) || !(GateOf(q.Line, q.From) is float2 gate)) return default;
            TrainForLorry train = Journeys.TakeLorry(Shuttles, lorry, q, gate, nowTick);
            if (train.Taken) TransportSystem.Of(World)?.Buses?.ChargeFare(q.Line, q.FareCents); // each real lorry pays its own
            return train;
        }

        // ---------------------------------------------------------------- lorries on a rolling road (#1363)

        /// <summary>The rolling roads running now, by line: where lorries drive on and what the terminal's lanes and ramp can do. Set by TransportSystem whenever the lines are built.</summary>
        public IReadOnlyList<(Core.Freight.RollingRoadSite site, Core.Freight.RollingRoadFigures figures)> RollingRoadSites { get; private set; } =
            Array.Empty<(Core.Freight.RollingRoadSite, Core.Freight.RollingRoadFigures)>();

        public void SetRollingRoads(IReadOnlyList<(Core.Freight.RollingRoadSite site, Core.Freight.RollingRoadFigures figures)> sites) =>
            RollingRoadSites = sites ?? Array.Empty<(Core.Freight.RollingRoadSite, Core.Freight.RollingRoadFigures)>();

        // ---------------------------------------------------------------- coaches

        /// <summary>
        /// A coach of a line going from one stop to the next (#1197): the shuttle to take and the road
        /// gate of the terminal to drive to, when a shuttle that takes coaches beats the road (or there
        /// is no road). Null otherwise.
        /// </summary>
        public (int line, int end, float2 gate)? CoachRoute(float2 from, float2 to, bool noRoad, ulong nowTick)
        {
            TrafficTravelTimes driving = World.GetExistingSystemManaged<TrafficSystem>()?.TravelTimes;
            if (Shuttles.Lines.Count == 0 || driving == null) return null;
            var a = new float3(from.x, 0f, from.y);
            var b = new float3(to.x, 0f, to.y);
            long vot = TransitRules.Current.ModeChoice.ValueOfTimeCentsPerHour;
            ShuttleQuote q = Quote(a, b, ShuttleVehicle.Coach, 1, driving, vot, nowTick);
            if (!q.Ok) return null;
            if (!noRoad)
            {
                int road = driving.DriveSeconds(new MapPoint((int)math.round(from.x), (int)math.round(from.y)), new MapPoint((int)math.round(to.x), (int)math.round(to.y)));
                if (!CarShuttles.BeatsRoad(q, road > 0 ? road : 0f, 0, vot)) return null;
            }

            if (!(GateOf(q.Line, q.From) is float2 gate)) return null;
            return (q.Line, q.From, gate);
        }

        /// <summary>Whether two points are joined by a shuttle that takes coaches, both ends at terminals on the map (a coach line's leg with no road between, #1197).</summary>
        public bool CoachBridges(float2 from, float2 to)
        {
            foreach (ShuttleLine line in Shuttles.Lines)
            {
                if (line.Beyond >= 0 || line.Train == null || line.Train.PlacesFor(ShuttleVehicle.Coach) <= 0) continue;
                if (!line.Ends[0].IsTerminal || !line.Ends[1].IsTerminal) continue;
                float d0 = math.distance(from, new float2(line.X0, line.Z0)) + math.distance(new float2(line.X1, line.Z1), to);
                float d1 = math.distance(from, new float2(line.X1, line.Z1)) + math.distance(new float2(line.X0, line.Z0), to);
                if (math.min(d0, d1) <= 2f * math.distance(from, to) + 3000f) return true;
            }

            return false;
        }

        /// <summary>A coach that reached the terminal's gate checks in for the shuttle and pays its fare; false when the shuttle has no room after all.</summary>
        public bool BookCoach(int shuttle, int end, int coachLine, int coachRun, ulong nowTick)
        {
            long ticket = Journeys.BookCoach(Shuttles, shuttle, end, coachLine, coachRun, nowTick);
            if (ticket == 0) return false;
            m_CoachOn[(coachLine, coachRun)] = shuttle;
            Records.Carry(ShuttleVehicle.Coach, TimeScale); // #1414
            // A coach's run stands for as many as the train's does (#1581).
            TransportSystem.Of(World)?.Buses?.ChargeFare(shuttle, CarriedVehicles.FareCents(Shuttles.FareOf(Shuttles.Find(shuttle), ShuttleVehicle.Coach), 1, TimeScale));
            return true;
        }

        /// <summary>A coach's booking is no longer wanted (its line was rebuilt or its run is gone).</summary>
        public void ForgetCoach(int coachLine, int coachRun)
        {
            Journeys.ForgetCoach(coachLine, coachRun);
            m_CoachOn.Remove((coachLine, coachRun));
        }

        /// <summary>Which shuttle each booked coach is on, for saves.</summary>
        internal IReadOnlyDictionary<(int line, int run), int> CoachesOn => m_CoachOn;

        internal void RestoreCoaches(List<((int line, int run) coach, int shuttle)> coaches)
        {
            m_CoachOn.Clear();
            foreach (((int line, int run) coach, int shuttle) in coaches) m_CoachOn[coach] = shuttle;
        }

        // ---------------------------------------------------------------- the view

        // Reused for the view's loads (main thread only).
        float[] m_Fill = Array.Empty<float>();

        /// <summary>
        /// For the view: how full each carrier of a line's run is, front to back of its formation,
        /// from the vehicles really aboard (<see cref="ShuttleRun.Fill"/>; all empty for a run that has
        /// carried nothing yet); null when the line is no car shuttle. The array is reused: read it at once.
        /// </summary>
        public float[] CarrierFill(int lineNumber, int run, TransitVehicleType type, out int carriers)
        {
            carriers = 0;
            ShuttleLine line = Shuttles.Find(lineNumber);
            ShuttleTrain train = line == null ? null : TrainOf(type);
            if (train == null) return null;
            if (m_Fill.Length < train.Carriers) m_Fill = new float[train.Carriers];
            ShuttleRun r = line.FindRun(run);
            if (r == null)
            {
                for (int c = 0; c < train.Carriers; c++) m_Fill[c] = 0f;
                carriers = train.Carriers;
                return m_Fill;
            }

            carriers = r.Fill(train, m_Fill);
            return m_Fill;
        }

        /// <summary>The shuttle line whose terminal is this stop (a placed station's key), and its end there; false when none.</summary>
        public bool TerminalOf(long stopKey, out ShuttleLine line, out int end)
        {
            foreach (ShuttleLine l in Shuttles.Lines)
            {
                if (!m_Ends.TryGetValue(l.Number, out var e)) continue;
                if (e.key0 == stopKey || e.key1 == stopKey)
                {
                    line = l;
                    end = e.key0 == stopKey ? 0 : 1;
                    return true;
                }
            }

            line = null;
            end = -1;
            return false;
        }

        /// <summary>Forgets everything (a new game, or a save without car shuttles).</summary>
        public void Clear()
        {
            Shuttles.Clear();
            Journeys.Clear();
            m_CoachOn.Clear();
            m_Outcomes.Clear();
        }
    }
}
