using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>Who asks how to make a trip (<see cref="TransitDemandSystem.QuoteTrip"/>, issue #717): what mode choice reads of a resident.</summary>
    public struct Traveller
    {
        public bool HasCar;
        public bool HasBike;
        public int Age;
        public bool Student;
        public TripPurpose Purpose;
        public PlaceKind FromKind;
        public PlaceKind ToKind;

        /// <summary>An adult on the way from home to work.</summary>
        public static Traveller Commuter(bool hasCar, bool hasBike) => new Traveller
        {
            HasCar = hasCar,
            HasBike = hasBike,
            Age = 35,
            Purpose = TripPurpose.Work,
            FromKind = PlaceKind.Home,
            ToKind = PlaceKind.Work,
        };
    }

    /// <summary>A stretch of a way of making the trip, to draw on the map.</summary>
    public sealed class DrawnWay
    {
        public WayKind Kind;

        /// <summary>The line ridden (its number, or a people mover's id from <see cref="PeopleMovers.LineId"/>); -1 for the others.</summary>
        public int Line = -1;
        public readonly List<float3> Points = new List<float3>();
    }

    /// <summary>How a trip could be made now, as the residents weigh it (<see cref="TransitDemandSystem.QuoteTrip"/>).</summary>
    public sealed class QuotedTrip
    {
        public TripOptions Options;

        /// <summary>The probability of each mode; its <see cref="ModeChoiceResult.Mode"/> is only one draw among them.</summary>
        public ModeChoiceResult Choice;

        /// <summary>The best public transport trip found, leg by leg; null when none rides a line.</summary>
        public RouteResult Transit;

        /// <summary>The park-and-ride and bike-and-ride trips; not Ok when there are none.</summary>
        public ParkAndRideOption ParkAndRide;
        public ParkAndRideOption BikeAndRide;

        /// <summary>A row per mode, for the journey planner.</summary>
        public List<JourneyRow> Rows;

        /// <summary>The way each available mode takes; null unless asked for.</summary>
        public Dictionary<TripMode, List<DrawnWay>> Ways;
    }

    /// <summary>
    /// What a trip's traveller is offered (issue #717; docs/design/ROUTING.md,
    /// "One quote for residents and the journey planner"): the trip loop quotes
    /// each resident's trip with <see cref="Quote"/>, and
    /// <see cref="QuoteTrip"/> asks the same for the journey planner and the
    /// line suggestions, so the planner and the residents cannot disagree.
    /// A quote reserves nothing and draws nothing.
    /// </summary>
    public sealed partial class TransitDemandSystem
    {
        /// <summary>What all quotes of a moment share: the rules, the weather, the network.</summary>
        struct QuoteTick
        {
            public TransitRules Rules;
            public FareRules Fares;
            public TransitGraph Graph;
            public RouteNetwork Routes;
            public RouteCosts Costs;
            public TrafficTravelTimes Driving;
            public TaxiSystem Taxis;
            public BikeShareFleet Sharing;
            public FerrySystem Ferries;
            public OnDemandSystem OnDemand;
            public Core.Roads.StreetLightMap DarkStreets;
            public float WalkWeather, BikeWeather, LampsOn;
            public bool NoTraffic;
            public long CalendarMs;
            public ulong Tick;

            /// <summary>Keep the ways, to draw them.</summary>
            public bool KeepPaths;
        }

        /// <summary>One trip's options and what each was quoted from, for booking the one chosen.</summary>
        struct TripQuote
        {
            public TripOptions Options;
            public RouteResult Transit;
            public RouteResult Cycled;
            public FerryCarQuote FerryCar;
            public ShuttleQuote ShuttleCar;
            public BikeShareQuote Shared;
            public RideQuote Ride;
            public CarShareQuote CarShare;
            public OnDemandPolicy OnDemandAt;
        }

        QuoteTick QuotesNow(TransitRules rules, in SimClock clock, bool hasWeather, in Core.Sky.WeatherNow weatherNow, BusService buses, TransitGraph graph)
        {
            var now = new QuoteTick
            {
                Rules = rules,
                Graph = graph,
                WalkWeather = 1f,
                BikeWeather = 1f,
                Taxis = TaxiSystem.Of(World),
                Sharing = BikeShareSystem.Of(World)?.Fleet,
                Ferries = FerrySystem.Of(World),
                OnDemand = OnDemandSystem.Of(World),
                Driving = World.GetExistingSystemManaged<TrafficSystem>()?.TravelTimes,
                // The no-traffic cheat (issue #894): nobody drives, rides a taxi or hails a ride, so the trip is made on foot, by bike or by transit.
                NoTraffic = Core.Setup.GameSetup.Current?.Has(Core.Setup.Cheats.NoTraffic) ?? false,
                CalendarMs = clock.CalendarMs,
                Tick = clock.Tick,
            };

            // Rain, snow, ice, heat and wind put people off walking and cycling (issue #339): the simulated weather, saved, so choices replay.
            if (hasWeather)
            {
                now.WalkWeather = Core.Sky.WeatherEffects.WalkWeatherFactor(weatherNow.State);
                now.BikeWeather = Core.Sky.WeatherEffects.BikeWeatherFactor(weatherNow.State);
                // Street lamps on (#435): at night a walk through streets whose lamps are off feels longer.
                now.LampsOn = Core.Sky.NightLights.StreetLights(Core.Sky.SkySession.SkyAt(clock.CalendarMs).Sun.ElevationDegrees, weatherNow.State);
            }

            now.DarkStreets = now.LampsOn > 0f ? Roads.StreetLighting.Map(EntityManager) : null;
            now.Fares = FaresInForce(rules);
            // One route graph for the whole trip (issue #181): the walk through the streets, the waits, rides and changes.
            now.Routes = RoutesFor(graph);
            now.Costs = RouteCosts.From(rules.ModeChoice);
            // Comfort (issue #178): crowding aboard, the weather on walks and at open stops, hills on foot.
            now.Costs.TravelComfort = ComfortFor(buses, rules.ModeChoice, now.WalkWeather, now.BikeWeather);
            return now;
        }

        /// <summary>
        /// Everything one trip is offered. <see cref="BeginCarCharges"/> and
        /// <see cref="BeginParkAndRide"/> must have run for this moment. The
        /// park-and-ride options also go to <see cref="GoParkAndRide"/>'s fields.
        /// </summary>
        TripQuote Quote(in TripRequest t, int age, bool student, bool ownBike, int electricPermille, in QuoteTick now)
        {
            ModeChoiceParams p = now.Rules.ModeChoice;
            float3 from = t.From.Position, to = t.To.Position;
            float metres = math.distance(from.xz, to.xz);
            var quote = new TripQuote();
            quote.Transit = now.Routes?.Find(new RouteQuery(from.x, from.z, to.x, to.z, RouteModes.Walk | RouteModes.Transit)
                { FromHeight = DeckHeight(from), ToHeight = DeckHeight(to), KeepPath = now.KeepPaths }, now.Costs);
            Journey journey = quote.Transit?.ToJourney();
            bool commute = t.Purpose == TripPurpose.Work || t.Purpose == TripPurpose.School
                || (t.Purpose == TripPurpose.Home && (t.From.Kind == PlaceKind.Work || t.From.Kind == PlaceKind.School));
            long fare = journey == null ? 0 : now.Fares.FareFor(journey, now.Fares.GroupOf(age, student), commute, now.Graph);

            // A taxi: the nearest waiting one, if any is free and within reach.
            float taxiWait = 0f;
            bool taxi = now.Taxis != null && now.Taxis.Fleet.Quote(from.x, from.z, out taxiWait);

            float carSeconds = 0f;
            if ((t.CarAvailable != 0 || taxi || now.OnDemand != null) && now.Driving != null)
            {
                int s = now.Driving.DriveSeconds(PointOf(from), PointOf(to));
                carSeconds = s > 0 ? s : 0f;
            }

            // A car ferry (issue #215): drive to a pier, cross, drive on, when that beats the road or there is no road.
            FerryCarQuote ferryCar = default;
            if (t.CarAvailable != 0 && now.Ferries != null && now.Driving != null)
            {
                FerryCarQuote q = now.Ferries.QuoteCar(from, to, now.Driving, p.ValueOfTimeCentsPerHour, now.CalendarMs);
                if (FerryService.BeatsRoad(q, carSeconds, 0, p.ValueOfTimeCentsPerHour))
                {
                    ferryCar = q;
                }
            }

            // A car shuttle (issue #1197): onto a train at a road-rail terminal, off at the other end, when that beats the road and the ferry.
            ShuttleQuote shuttleCar = ShuttleFor(t, from, to, carSeconds, ferryCar, now.Driving, p.ValueOfTimeCentsPerHour, now.Tick);
            if (shuttleCar.Ok)
            {
                ferryCar = default;
            }

            quote.FerryCar = ferryCar;
            quote.ShuttleCar = shuttleCar;
            var options = new TripOptions
            {
                Metres = metres,
                CarAvailable = t.CarAvailable != 0 && !now.NoTraffic,
                CarElectricPermille = electricPermille,
                CarSeconds = shuttleCar.Ok ? shuttleCar.Seconds : ferryCar.Ok ? ferryCar.Seconds : carSeconds,
                CarChargesCents = CarChargesFor(t, from, to) + (ferryCar.Ok ? ferryCar.FareCents : 0) + (shuttleCar.Ok ? shuttleCar.FareCents : 0),
                Transit = journey,
                FareCents = fare,
                WalkWeatherFactor = now.DarkStreets == null ? now.WalkWeather
                    : now.WalkWeather * Core.Roads.StreetLightMap.NightWalkFactor(now.DarkStreets.Darkness(from.x, from.z), now.DarkStreets.Darkness(to.x, to.z), now.LampsOn),
                BikeWeatherFactor = now.BikeWeather,
                TaxiAvailable = taxi && !now.NoTraffic,
                TaxiWaitSeconds = taxiWait,
                TaxiFareCents = taxi ? now.Rules.Taxis.FareCents(metres * TaxiFleet.DetourFactor, carSeconds > 0f ? carSeconds : ModeChoice.EstimateCarSeconds(metres)) : 0,
                NoOwnBike = !ownBike,
            };
            quote.Cycled = CycleOverStreets(ref options, from, to, p, now.KeepPaths);
            options.ClimbMetres = ClimbOf(from, to);
            AddParkAndRideOptions(ref options, t, from, to, now.Costs, now.Fares, now.Graph, age, student, commute);
            // A shared bike or scooter: one at a station in reach, a station with room near the door.
            if (now.Sharing != null && now.Sharing.StationCount > 1 && metres <= p.MaxBikeMetres && BikeOwnership.CyclingAge(age, p))
            {
                quote.Shared = now.Sharing.QuoteBest(from.x, from.z, to.x, to.z, p.ValueOfTimeCentsPerHour);
                options.SharedAvailable = quote.Shared.Ok;
                options.SharedWalkMetres = quote.Shared.WalkMetres;
                options.SharedRideSeconds = quote.Shared.RideSeconds;
                options.SharedFareCents = quote.Shared.FareCents;
            }

            // A ride booked by app or a shared car, under the rules where the trip starts (#422 to #424).
            if (!now.NoTraffic)
            {
                AddOnDemandOptions(ref options, now.OnDemand, from, to, age, now.CalendarMs, p.ValueOfTimeCentsPerHour,
                    out quote.Ride, out quote.CarShare, out quote.OnDemandAt);
            }

            quote.Options = options;
            return quote;
        }

        static MapPoint PointOf(float3 at) => new MapPoint((int)math.round(at.x), (int)math.round(at.z));

        // ---------------- Questions between ticks (#717, #716) ----------------

        TransitGraph m_ExtraBase, m_ExtraLines, m_WithExtra;
        readonly RouteNetwork m_ExtraRoutes = new RouteNetwork();

        /// <summary>
        /// The lines running now, of every kind, with the stops of a hub marked
        /// (<see cref="TransitGraph.Stop.Hub"/>): a new object whenever lines or
        /// stops change; null without any. To read, not to change.
        /// </summary>
        public TransitGraph LinesNow()
        {
            TransitGraph graph = GraphWithMovers(TransportSystem.Of(World)?.Buses, PeopleMoversOf());
            TransitHubSystem.Of(World)?.Hubs.ApplyTo(graph);
            return graph;
        }

        /// <summary>
        /// The route network public transport trips are searched on now, for many
        /// <c>Walk | Transit</c> searches of one's own (line suggestions, #716);
        /// null without lines. Main thread, between ticks; ask again each time.
        /// </summary>
        public RouteNetwork TransitRoutesNow() => RoutesFor(LinesNow());

        /// <summary>
        /// How <paramref name="who"/> could go from one point to another now: the
        /// options a resident would be given, and how many would choose each
        /// (issue #717). Main thread, between ticks; it books nothing and changes
        /// nothing the next tick reads.
        /// </summary>
        /// <param name="extraLines">Lines to add to today's for public transport trips, as a proposal would (#716); their ids and stop keys must be their own or today's stops'. Reuse the object while it stays the same. Park-and-ride keeps to today's lines.</param>
        /// <param name="ways">Also work out the way each mode takes (<see cref="QuotedTrip.Ways"/>), for drawing.</param>
        /// <returns>Null before the game's clock runs.</returns>
        public QuotedTrip QuoteTrip(float3 from, float3 to, in Traveller who, TransitGraph extraLines = null, bool ways = false)
        {
            EntityManager em = EntityManager;
            using EntityQuery clocks = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (!clocks.TryGetSingleton(out SimClock clock))
            {
                return null;
            }

            using EntityQuery weathers = em.CreateEntityQuery(ComponentType.ReadOnly<Core.Sky.WeatherNow>());
            bool hasWeather = weathers.TryGetSingleton(out Core.Sky.WeatherNow weather);
            TransitRules rules = TransitRules.Current;
            ModeChoiceParams p = rules.ModeChoice;
            BusService buses = TransportSystem.Of(World)?.Buses;
            TransitGraph graph = LinesNow();
            QuoteTick now = QuotesNow(rules, clock, hasWeather, weather, buses, graph);
            now.KeepPaths = ways;
            BeginCarCharges(rules);
            BeginParkAndRide(graph, GameCalendar.DayNumber(clock.CalendarMs), expire: false);
            if (extraLines != null && extraLines.Lines.Count > 0)
            {
                if (m_WithExtra == null || m_ExtraBase != graph || m_ExtraLines != extraLines)
                {
                    m_ExtraBase = graph;
                    m_ExtraLines = extraLines;
                    m_WithExtra = PeopleMovers.Merge(graph, new[] { extraLines });
                }

                TransitHubSystem.Of(World)?.Hubs.ApplyTo(m_WithExtra);
                RefreshRouteStreets();
                m_ExtraRoutes.Update(m_RouteWalk, null, null, m_WithExtra);
                now.Graph = m_WithExtra;
                now.Routes = m_ExtraRoutes;
            }

            // Nobody's trip: a person no resident is, so no vehicle of theirs is at a park-and-ride site.
            var trip = new TripRequest
            {
                PersonId = ulong.MaxValue,
                From = new PlaceRef(who.FromKind, 0, from),
                To = new PlaceRef(who.ToKind, 0, to),
                Purpose = who.Purpose,
                CarAvailable = (byte)(who.HasCar ? 1 : 0),
                Weight = 1,
            };

            m_PrPlanner.KeepPaths = ways;
            TripQuote q = Quote(trip, who.Age, who.Student, who.HasBike && BikeOwnership.CyclingAge(who.Age, p), 0, now);
            m_PrPlanner.KeepPaths = false;
            var answer = new QuotedTrip
            {
                Options = q.Options,
                Choice = ModeChoice.Choose(q.Options, p, 0.5),
                Transit = q.Options.Transit == null ? null : q.Transit,
                ParkAndRide = m_PrCarOption,
                BikeAndRide = m_PrBikeOption,
            };

            // What each pays in all: the fuel or nothing, the site's fee or the ticket, the fare.
            long parkRide = m_PrCarOption.Ok ? (long)math.round(m_PrCarOption.Route.Cents) - m_PrCarOption.FeeCents + m_PrCarTicket.ChoiceFeeCents + m_PrCarTicket.ChoiceFareCents : 0L;
            long bikeRide = m_PrBikeOption.Ok ? (long)math.round(m_PrBikeOption.Route.Cents) + m_PrBikeFare : 0L;
            answer.Rows = JourneyRows.Of(q.Options, p, answer.Choice, m_PrCarOption.Seconds, parkRide, m_PrBikeOption.Seconds, bikeRide);
            if (ways)
            {
                answer.Ways = WaysOf(answer, q, now, from, to, buses);
            }

            return answer;
        }

        Dictionary<TripMode, List<DrawnWay>> WaysOf(QuotedTrip answer, in TripQuote q, in QuoteTick now, float3 from, float3 to, BusService buses)
        {
            var ways = new Dictionary<TripMode, List<DrawnWay>>();
            List<DrawnWay> road = null;
            foreach (JourneyRow row in answer.Rows)
            {
                if (!row.Available) continue;
                List<DrawnWay> way;
                switch (row.Mode)
                {
                    case TripMode.Walk:
                        way = StreetWay(from, to, false);
                        break;
                    case TripMode.Bike:
                        way = q.Cycled != null ? Drawn(RouteWays.Of(m_BikeRoutes.Graph, q.Cycled, from.x, from.z, to.x, to.z), buses) : StreetWay(from, to, true);
                        break;
                    case TripMode.SharedBike:
                        way = SharedWay(q.Shared, now.Sharing, from, to);
                        break;
                    case TripMode.PublicTransport:
                        way = Drawn(RouteWays.Of(now.Routes.Graph, q.Transit, from.x, from.z, to.x, to.z), buses);
                        break;
                    case TripMode.ParkAndRide:
                        way = Drawn(RouteWays.Of(m_PrRoutes.Graph, answer.ParkAndRide.Route, from.x, from.z, to.x, to.z), buses);
                        break;
                    case TripMode.BikeAndRide:
                        way = Drawn(RouteWays.Of(m_PrRoutes.Graph, answer.BikeAndRide.Route, from.x, from.z, to.x, to.z), buses);
                        break;
                    case TripMode.Car when q.ShuttleCar.Ok || q.FerryCar.Ok:
                        way = CarriedWay(q, now, from, to);
                        break;
                    default:
                        way = road ??= DriveWay(now.Driving, from, to);
                        break;
                }

                ways[row.Mode] = way;
            }

            return ways;
        }

        /// <summary>The way on foot (or by bike) over the streets; straight where they have none.</summary>
        List<DrawnWay> StreetWay(float3 from, float3 to, bool bike)
        {
            RefreshBikeStreets();
            if (m_BikeWalk != null)
            {
                m_BikeRoutes.Update(m_BikeWalk, m_BikeLayer, null, null);
                RouteModes modes = bike ? RouteModes.Walk | RouteModes.Bike : RouteModes.Walk;
                RouteResult r = m_BikeRoutes.Find(new RouteQuery(from.x, from.z, to.x, to.z, modes) { KeepPath = true, FromHeight = DeckHeight(from), ToHeight = DeckHeight(to) },
                    bike && m_BikeCosts != null ? m_BikeCosts : RouteCosts.From(TransitRules.Current.ModeChoice));
                if (r != null && (!bike || r.UsesBike))
                {
                    return Drawn(RouteWays.Of(m_BikeRoutes.Graph, r, from.x, from.z, to.x, to.z), null);
                }
            }

            return Drawn(RouteWays.Straight(bike ? WayKind.Bike : WayKind.Walk, from.x, from.z, to.x, to.z), null);
        }

        List<DrawnWay> SharedWay(in BikeShareQuote shared, BikeShareFleet fleet, float3 from, float3 to)
        {
            BikeShareStation a = fleet?.Station(shared.FromStation), b = fleet?.Station(shared.ToStation);
            if (a == null || b == null) return StreetWay(from, to, true);
            var take = new float3((float)a.X, 0f, (float)a.Z);
            var leave = new float3((float)b.X, 0f, (float)b.Z);
            List<DrawnWay> way = StreetWay(from, OnGround(take), false);
            way.AddRange(StreetWay(OnGround(take), OnGround(leave), true));
            way.AddRange(StreetWay(OnGround(leave), to, false));
            return way;
        }

        static List<DrawnWay> DriveWay(TrafficTravelTimes driving, float3 from, float3 to)
        {
            var drive = new DrawnWay { Kind = WayKind.Drive };
            drive.Points.Add(from);
            List<float3> lanes = driving?.DrivePath(PointOf(from), PointOf(to));
            if (lanes != null) drive.Points.AddRange(lanes);
            drive.Points.Add(to);
            return new List<DrawnWay> { drive };
        }

        /// <summary>A drive that crosses on a car shuttle or a car ferry: to it, across, and on.</summary>
        List<DrawnWay> CarriedWay(in TripQuote q, in QuoteTick now, float3 from, float3 to)
        {
            float2? on = null, off = null;
            if (q.ShuttleCar.Ok)
            {
                CarShuttleSystem shuttles = CarShuttleSystem.Of(World);
                on = shuttles?.GateOf(q.ShuttleCar.Line, q.ShuttleCar.From);
                off = shuttles?.GateOf(q.ShuttleCar.Line, 1 - q.ShuttleCar.From);
            }
            else
            {
                // The line's crossing least out of the way: a quote does not say which of its piers.
                float best = float.PositiveInfinity;
                foreach (FerryCarCrossing c in now.Ferries.CarCrossings)
                {
                    if (c.Line != q.FerryCar.Line) continue;
                    var pierOn = new float2(c.FromX, c.FromZ);
                    var pierOff = new float2(c.ToX, c.ToZ);
                    float d = math.distance(from.xz, pierOn) + math.distance(pierOff, to.xz);
                    if (d >= best) continue;
                    best = d;
                    on = pierOn;
                    off = pierOff;
                }
            }

            if (!on.HasValue || !off.HasValue) return DriveWay(now.Driving, from, to);
            float3 a = OnGround(new float3(on.Value.x, 0f, on.Value.y)), b = OnGround(new float3(off.Value.x, 0f, off.Value.y));
            List<DrawnWay> way = DriveWay(now.Driving, from, a);
            var across = new DrawnWay { Kind = WayKind.Drive };
            across.Points.Add(a);
            across.Points.Add(b);
            way.Add(across);
            way.AddRange(DriveWay(now.Driving, b, to));
            return way;
        }

        static float3 OnGround(float3 at) => new float3(at.x, MapSession.HasMap ? MapSession.GroundHeight(at.x, at.z) : 0f, at.z);

        /// <summary>Route pieces on the ground, the rides of bus, tram and rail lines along their streets and track.</summary>
        static List<DrawnWay> Drawn(List<WayPiece> pieces, BusService buses)
        {
            var ways = new List<DrawnWay>(pieces.Count);
            foreach (WayPiece piece in pieces)
            {
                var way = new DrawnWay { Kind = piece.Kind, Line = piece.Line };
                if (piece.Kind != WayKind.Ride || !AlongTheLine(way.Points, buses, piece))
                {
                    foreach ((float x, float z) in piece.Points) way.Points.Add(OnGround(new float3(x, 0f, z)));
                }

                ways.Add(way);
            }

            return ways;
        }

        /// <summary>The stretch of a line's round between the places boarded and left, as its vehicles go; false when it is not a running bus, tram or rail line.</summary>
        static bool AlongTheLine(List<float3> into, BusService buses, WayPiece ride)
        {
            BusService.Line line = ride.Line < PeopleMovers.LineIdBase ? buses?.LineByNumber(ride.Line) : null;
            if (line == null || ride.BoardAt < 0 || ride.AlightAt < 0) return false;
            var starts = new List<int>();
            List<float3> path = buses.RoutePath(line, starts);
            int n = starts.Count;
            if (n < 2 || n != line.Round.Count) return false;
            int leg = ride.BoardAt % n, last = ride.AlightAt % n;
            for (int steps = 0; steps < n; steps++)
            {
                int end = leg + 1 < n ? starts[leg + 1] : path.Count;
                for (int k = starts[leg]; k < end; k++) into.Add(path[k]);
                leg = (leg + 1) % n;
                if (leg == last) break;
            }

            return into.Count > 1;
        }
    }
}
