using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The airports' fuel in a running game (issues #1440 and #1442,
    /// docs/AVIATION.md "Fuel"): gives <see cref="AirportFuelSupply"/> the map's
    /// refineries, tank farms, oil products pipelines and roads as each airport's
    /// day is stepped (<see cref="AirportBook.FuelDay"/>), drives its road tankers
    /// on the traffic, watches the stocks and posts what there is to tell on the
    /// timeline (plugins hear it as <c>notification</c>, source <c>airport_fuel</c>).
    /// Runs after the traffic. Saved by <see cref="AirportFuelSaveSection"/>.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TrafficSystem))]
    public sealed partial class AirportFuelSystem : SystemBase
    {
        /// <summary><see cref="Notification.Source"/> of its notices.</summary>
        public const string NoticeSource = "airport_fuel";

        /// <summary>The stocks are looked at every this many ticks (10 s of movement).</summary>
        const ulong WatchTicks = 10 * SimConstants.TicksPerSecond;

        FuelMap m_Map;
        ulong m_MapTick = ulong.MaxValue;
        bool m_Linked;
        uint m_LinkedBook;
        int m_LinkedPipes, m_LinkedPorts, m_LinkedFreight;

        public AirportFuelSupply Supply { get; } = new AirportFuelSupply();

        /// <summary>The road tankers on the traffic.</summary>
        public FuelTankerRoads Roads { get; private set; }

        public static AirportFuelSystem Of(World world) => world == null || !world.IsCreated ? null : world.GetExistingSystemManaged<AirportFuelSystem>();

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            Roads = new FuelTankerRoads(Supply.Tankers);
            // Before any tick: whichever system moves the airports to a new day, their fuel goes through here.
            World.GetOrCreateSystemManaged<AirportSystem>().Book.FuelDay = StepFuel;
        }

        void StepFuel(Airport airport, long day)
        {
            if (!SystemAPI.TryGetSingleton(out SimClock clock)) return;
            Supply.StepTo(airport, day, clock.WorldSeed, MapAt(clock.Tick), clock.Tick, clock.CalendarMsPerTick);
        }

        /// <summary>The map's sources as of a tick: gathered once a tick, so the airports of a day share what each gives.</summary>
        FuelMap MapAt(ulong tick)
        {
            if (m_Map == null || m_MapTick != tick)
            {
                m_Map = Gather();
                AddRail(EntityManager, m_Map, Plans(AirportSystem.Of(World)?.Book));
                m_MapTick = tick;
            }

            return m_Map;
        }

        static IEnumerable<AirportPlan> Plans(AirportBook book)
        {
            if (book == null) yield break;
            foreach (Airport a in book.All) yield return a.Plan;
        }

        static FuelMap Gather()
        {
            var map = new FuelMap { Pipes = OilPipelineSession.Current };
            EconomyWorld economy = EconomySession.Current;
            if (economy != null)
            {
                foreach (Firm f in economy.Firms)
                {
                    if (f == null || f.State != FirmState.Active || f.Industry == null) continue;
                    long kg = 0;
                    foreach (GoodRate r in f.Industry.Outputs)
                    {
                        GoodDef good = economy.Catalog.Goods[r.Good];
                        if (good.Pipeline == TankFarmPipelines.FuelOil.Pipeline) kg += r.MuPerWorkerDay * f.Workers / 1000 * good.MassKgPerUnit;
                    }

                    if (kg > 0) map.Sources.Add(new FuelSource { Kind = FuelSourceKind.Refinery, At = f.Position, LitresPerDay = FuelMap.Litres(kg) });
                }

                foreach (ExternalLink l in economy.Links)
                {
                    // Below 0 commuters: a one-way road out, no way in.
                    if (l.View.Mode == TransportMode.Road && l.View.CommutersPerDay >= 0) map.RoadsIn.Add(l.View.Position);
                }
            }

            foreach (MapPoint gate in TankerSession.LiquidGates()) map.Sources.Add(new FuelSource { Kind = FuelSourceKind.Depot, At = gate });
            return map;
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            AirportBook book = AirportSystem.Of(World)?.Book;
            if (book == null) return;
            book.Advance(clock.DayNumber);
            Roads.Follow(ServiceDispatchSystem.TrafficOf(World), clock.Tick);
            Roads.Flush(clock.Tick);
            Supply.Tankers.Update(clock.Tick, clock.CalendarMsPerTick, book, Roads);
            LinkForTheReports(book, clock.Tick);
            if (clock.Tick % WatchTicks == 0) Supply.Watch(book);
            foreach (FuelNotice n in Supply.TakeNotices()) Post(n, book, clock.CalendarMs);
        }

        /// <summary>
        /// What each pipeline comes out at and what comes by rail, again when an airport, an oil pipeline,
        /// a jetty or a freight terminal changed and after a load: for the reports and the checks only
        /// (each day's step looks it up for itself), as of tomorrow, nothing taken yet.
        /// </summary>
        void LinkForTheReports(AirportBook book, ulong tick)
        {
            int pipes = OilPipelineSession.Current.Version, ports = PortSession.Sites?.Version ?? 0, freight = Freight.FreightQueries.Version;
            if (m_Linked && m_LinkedFreight == freight && m_LinkedBook == book.Revision && m_LinkedPipes == pipes && m_LinkedPorts == ports) return;
            m_Linked = true;
            m_LinkedBook = book.Revision;
            m_LinkedPipes = pipes;
            m_LinkedPorts = ports;
            m_LinkedFreight = freight;
            foreach (Airport a in book.All)
            {
                if (a.Plan != null && (AirportFuelSupply.HasOpen(a.Plan, AirportPartKind.FuelPipeline, long.MaxValue) || AirportFuel.HasFarm(a.Plan, long.MaxValue))) MapAt(tick).Link(a.Plan, book.Day + 1);
            }
        }

        /// <summary>Looks up what a plan's pipelines come out at, as the map stands now: for a tool's preview, so it leaves the simulation's own map alone (it must be the same on every machine).</summary>
        internal static void Preview(AirportPlan plan, long day) => Gather().Link(plan, day);

        void Post(in FuelNotice n, AirportBook book, long calendarMs)
        {
            Airport a = book.Find(n.Airport);
            AirportPart farm = a?.Plan?.First(AirportPartKind.FuelFarm);
            if (a == null) return;
            (float x, float z) = farm != null ? farm.At : (a.Runway.CentreX, a.Runway.CentreZ);
            var at = new float3(x, MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f, z);
            (Importance importance, LocalText text) = TextOf(n);
            NotificationFeed.Post(calendarMs, NotificationArea.Transport, importance, text, location: at, source: NoticeSource);
        }

        /// <summary>A notice's importance and its text.</summary>
        static (Importance, LocalText) TextOf(in FuelNotice n)
        {
            switch (n.Kind)
            {
                case FuelNoticeKind.Strike:
                    // TRANSLATORS: A notice: road tankers bring the airport's jet fuel and their drivers stopped work. {0} is the airport's number; {1} is a number of days.
                    return (Importance.Warning, new LocalText("Tanker drivers are on strike: no fuel comes to airport {0} by road for {1} days.", n.Airport, n.Days));
                case FuelNoticeKind.PipelineBreak:
                    // TRANSLATORS: A notice: the pipeline that brings the airport's jet fuel broke. {0} is the airport's number; {1} is a number of days.
                    return (Importance.Warning, new LocalText("The fuel pipeline of airport {0} broke: the repair takes {1} days.", n.Airport, n.Days));
                case FuelNoticeKind.RoadBack:
                    // TRANSLATORS: A notice: the strike of the drivers who bring jet fuel is over. {0} is the airport's number.
                    return (Importance.Info, new LocalText("Road tankers bring fuel to airport {0} again.", n.Airport));
                case FuelNoticeKind.PipelineBack:
                    // TRANSLATORS: A notice: the airport's fuel pipeline is repaired. {0} is the airport's number.
                    return (Importance.Info, new LocalText("The fuel pipeline of airport {0} works again.", n.Airport));
                case FuelNoticeKind.Low:
                    // TRANSLATORS: A notice: the jet fuel in the airport's tanks lasts only a few days more. {0} is the airport's number.
                    return (Importance.Warning, new LocalText("Airport {0} is running low on fuel.", n.Airport));
                case FuelNoticeKind.OwnFuel:
                    // TRANSLATORS: A notice: the airport's jet fuel lasts less than a day, so airlines fill up elsewhere and buy none here. {0} is the airport's number.
                    return (Importance.Warning, new LocalText("Airport {0} is nearly out of fuel: airlines bring their own and buy none.", n.Airport));
                default:
                    // TRANSLATORS: A notice: the airport's jet fuel tanks are empty. {0} is the airport's number.
                    return (Importance.Critical, new LocalText("Airport {0} has no fuel left: long-haul flights are cancelled.", n.Airport));
            }
        }

        /// <summary>
        /// Takes an airport's supply by road or pipeline down for some days from
        /// today, or ends the disruption (0 days). Null when done, else why not (untranslated).
        /// </summary>
        public static string Disrupt(EntityManager em, int number, FuelReceiptMode mode, int days)
        {
            if (DisruptRefusal(em, number, mode) is string refusal) return refusal;
            AirportBook book = AirportEditor.Book(em);
            Of(em.World).Supply.Disrupt(book.Find(number), mode, book.Day, days);
            return null;
        }

        /// <summary>Why an airport's supply by road or pipeline cannot be taken down (untranslated), or null: also what the console says before it sends the command.</summary>
        public static string DisruptRefusal(EntityManager em, int number, FuelReceiptMode mode)
        {
            AirportBook book = AirportEditor.Book(em);
            Airport a = book.Find(number);
            if (Of(em.World) == null || a == null) return Core.Localization.Translations.Mark("There is no such airport.");
            if (a.Plan == null) return Core.Localization.Translations.Mark("Convert the airport to parts first.");
            AirportPartKind kind = mode == FuelReceiptMode.Road ? AirportPartKind.FuelRack : AirportPartKind.FuelPipeline;
            if (!AirportFuelSupply.HasOpen(a.Plan, kind, book.Day))
            {
                return mode == FuelReceiptMode.Road
                    // TRANSLATORS: Refusal of the command that sets off a tanker drivers' strike: no fuel comes to this airport by road.
                    ? Core.Localization.Translations.Mark("This airport has no tanker rack open.")
                    // TRANSLATORS: Refusal of the command that breaks an airport's fuel pipeline: it has none.
                    : Core.Localization.Translations.Mark("This airport has no fuel pipeline open.");
            }

            return null;
        }

        /// <summary>Looks everything up again next update (a loaded game).</summary>
        internal void Resync()
        {
            m_Linked = false;
            m_Map = null;
        }
    }

    /// <summary>
    /// The airports' road tankers as traffic agents (issue #1442): tank lorries
    /// with dangerous goods, so tunnels closed to those send them another way. As
    /// the service vehicles (<see cref="ServiceTrafficRoads"/>): agents a road edit
    /// kept drive on, the others have arrived; trips that end are handed over in
    /// the system's update, never from inside the traffic step.
    /// </summary>
    public sealed class FuelTankerRoads : IFuelRoads
    {
        /// <summary>Furthest a rack or a source may be from the road its tankers use, metres.</summary>
        public const float MaxAccessMetres = 500f;

        /// <summary>Lanes a little further than the nearest are tried too (the nearest may lead nowhere).</summary>
        const float LaneSpread = 15f;
        const int MaxLaneTries = 4;

        readonly AirportTankers m_Tankers;
        readonly List<int> m_Ended = new List<int>();
        TrafficSim m_Bound;
        LaneLocator m_Locator;

        public FuelTankerRoads(AirportTankers tankers)
        {
            m_Tankers = tankers;
        }

        /// <summary>The traffic the tankers drive on now, or null.</summary>
        public TrafficSim Bound => m_Bound;

        public void Follow(TrafficSim sim, ulong tick)
        {
            if (sim == m_Bound) return;
            bool followed = sim != null && m_Bound != null && sim.Predecessor == m_Bound;
            Flush(tick);
            Bind(sim, tick, followed);
        }

        /// <summary>After a loaded game: drives on <paramref name="sim"/> (null for none), keeping the agents it still has when <paramref name="sameTraffic"/>.</summary>
        public void Adopt(TrafficSim sim, ulong tick, bool sameTraffic)
        {
            m_Ended.Clear();
            Bind(sim, tick, sim != null && sameTraffic);
        }

        void Bind(TrafficSim sim, ulong tick, bool keep)
        {
            if (m_Bound != null) m_Bound.TripEnded -= OnTripEnded;
            Predicate<int> kept = null;
            if (keep) kept = a => a >= 0 && a < sim.Agents.Count && !sim.Agents[a].Finished;
            m_Tankers.LoseAgents(kept, tick);
            m_Bound = sim;
            m_Locator = sim == null ? null : new LaneLocator(sim.Network);
            if (sim != null) sim.TripEnded += OnTripEnded;
        }

        void OnTripEnded(TrafficAgent agent)
        {
            if (m_Tankers.Drives(agent.Id)) m_Ended.Add(agent.Id);
        }

        /// <summary>Hands over the trips that ended since the last call, in the order they ended.</summary>
        public void Flush(ulong tick)
        {
            foreach (int agent in m_Ended) m_Tankers.DriveEnded(agent, tick);
            m_Ended.Clear();
        }

        public int Drive(float fromX, float fromZ, float toX, float toZ, ulong tick)
        {
            // The no-traffic cheat (#894) drives no lorries: they arrive by the estimate.
            if (m_Bound == null || m_Locator == null || (Core.Setup.GameSetup.Current?.Has(Core.Setup.Cheats.NoTraffic) ?? false)) return -1;
            var from = new float2(fromX, fromZ);
            var to = new float2(toX, toZ);
            if (math.distancesq(from, to) < 1f
                || !m_Locator.TryNearest(from, TravelMode.Car, MaxAccessMetres, out _, out _, out float nearFrom)
                || !m_Locator.TryNearest(to, TravelMode.Car, MaxAccessMetres, out _, out _, out float nearTo))
            {
                return -1;
            }

            AgentProfile profile = TrafficFreightCarrier.ProfileOf(DeliveryVehicle.RigidLorry, AdrTunnelCode.D, CargoClass.Liquid);
            List<(int lane, float along, float away)> starts = m_Locator.Nearby(from, TravelMode.Car, nearFrom + LaneSpread);
            List<(int lane, float along, float away)> ends = m_Locator.Nearby(to, TravelMode.Car, nearTo + LaneSpread);
            for (int a = 0; a < starts.Count && a < MaxLaneTries; a++)
            {
                for (int b = 0; b < ends.Count && b < MaxLaneTries; b++)
                {
                    int agent = m_Bound.AddTrip(TravelMode.Car, starts[a].lane, starts[a].along, ends[b].lane, ends[b].along, tick, profile);
                    if (agent >= 0) return agent;
                }
            }

            return -1;
        }
    }

    public static partial class AirportEditor
    {
        /// <summary>Half the widest road there is, with room to spare, metres.</summary>
        const float WidestRoad = 60f;

        /// <summary>
        /// The warnings a fuel part would bring, for the tool that places it (issue
        /// #1442): what stands round a farm, or that a pipeline's far end reaches no
        /// source on the map. Empty for the other parts.
        /// </summary>
        public static List<AirportFinding> FuelWarnings(EntityManager em, Airport a, AirportPart part)
        {
            var found = new List<AirportFinding>();
            if (a?.Plan == null || part == null) return found;
            if (part.Kind == AirportPartKind.FuelFarm)
            {
                var alone = new AirportPlan();
                alone.Add(part.Clone());
                return CheckFuelSurroundings(em, alone);
            }

            if (part.Kind != AirportPartKind.FuelPipeline) return found;
            AirportPlan trial = a.Plan.Clone();
            AirportPart added = trial.Add(part.Clone());
            AirportFuelSystem.Preview(trial, Book(em).Day + 1);
            if (AirportFuel.OpenEnd(trial, added) is string open) found.Add(new AirportFinding(FindingLevel.Warn, open, added.Id));
            return found;
        }

        /// <summary>The warnings <see cref="FuelWarnings"/> gives, for all the fuel parts of an airport not built yet: a ready-made one's.</summary>
        public static List<AirportFinding> PresetFuelWarnings(EntityManager em, AirportPlan plan)
        {
            List<AirportFinding> found = CheckFuelSurroundings(em, plan);
            if (plan?.First(AirportPartKind.FuelPipeline) == null) return found;
            AirportPlan trial = plan.Clone();
            AirportFuelSystem.Preview(trial, Book(em).Day + 1);
            foreach (AirportPart p in trial.Of(AirportPartKind.FuelPipeline))
            {
                if (AirportFuel.OpenEnd(trial, p) is string open) found.Add(new AirportFinding(FindingLevel.Warn, open, p.Id));
            }

            return found;
        }

        /// <summary>
        /// The warnings of an airport's fuel farms for the homes, public places and
        /// roads round them (issue #1442, <see cref="AirportFuelSurroundings"/>), as
        /// the city stands now. Empty without a farm.
        /// </summary>
        public static List<AirportFinding> CheckFuelSurroundings(EntityManager em, AirportPlan plan)
        {
            var none = new List<AirportFinding>();
            if (plan?.First(AirportPartKind.FuelFarm) == null) return none;
            float reach = (float)AirportFuelSurroundings.ReachM();
            var min = new float2(float.MaxValue);
            var max = new float2(float.MinValue);
            foreach (AirportPart farm in plan.Of(AirportPartKind.FuelFarm))
            {
                foreach ((float x, float z) in AirportFuelSurroundings.Corners(farm))
                {
                    min = math.min(min, new float2(x, z) - reach);
                    max = math.max(max, new float2(x, z) + reach);
                }
            }

            var bounds = new float4(min, max);
            var near = new List<FuelNeighbour>();
            void Add(FuelNeighbourKind kind, in Rect2 r)
            {
                float4 b = r.Bounds();
                if (b.x > bounds.z || b.z < bounds.x || b.y > bounds.w || b.w < bounds.y) return;
                var n = new FuelNeighbour(kind);
                Span<float2> corners = stackalloc float2[4];
                r.Corners(corners);
                foreach (float2 c in corners) n.Points.Add((c.x, c.y));
                near.Add(n);
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> buildings = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                foreach (Building b in buildings)
                {
                    if (b.Homes > 0) Add(FuelNeighbourKind.Homes, b.Footprint);
                    else if (b.ShopsArea > 0f) Add(FuelNeighbourKind.Public, b.Footprint);
                }
            }

            AssetCatalog catalog = AssetCatalog.Current;
            foreach (ServiceBuilding b in ServiceBuildings.All(em))
            {
                AssetDefinition d = catalog?.Find(b.AssetKey)?.Definition;
                float2 half = d != null && d.WidthMetres > 0 && d.DepthMetres > 0 ? new float2((float)d.WidthMetres, (float)d.DepthMetres) * 0.5f : new float2(5f);
                float yaw = math.radians(b.Yaw);
                Add(FuelNeighbourKind.Public, new Rect2(b.Position, new float2(math.sin(yaw), math.cos(yaw)), half));
            }

            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type != null && (type.Kind == TransportFacilityKind.RailStation || type.Kind == TransportFacilityKind.CoachTerminal)) Add(FuelNeighbourKind.Public, f.Footprint(type));
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> roads = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in roads)
                {
                    if (em.HasComponent<RoadTunnel>(e)) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    float4 b = s.Curve.BoundsXZ();
                    if (b.x - WidestRoad > bounds.z || b.z + WidestRoad < bounds.x || b.y - WidestRoad > bounds.w || b.w + WidestRoad < bounds.y) continue;
                    float half = SegmentCrossSection.HalfWidth(em, e);
                    var n = new FuelNeighbour(FuelNeighbourKind.Road, half);
                    int samples = math.max(1, (int)math.ceil(s.Length / 5f));
                    for (int i = 0; i <= samples; i++)
                    {
                        float2 p = s.Curve.Position(i / (float)samples).xz;
                        n.Points.Add((p.x, p.y));
                    }

                    near.Add(n);
                }
            }

            return AirportFuelSurroundings.Check(plan, near);
        }
    }

    /// <summary>
    /// The airports' fuel supply in saved games (issues #1440 and #1442,
    /// <see cref="AirportFuelSupply.Write"/>): the levels the player was told of,
    /// and the road tankers under way with the traffic agents that drive them.
    /// The stock and the days a supply is down are the airport's
    /// (<see cref="AirportSaveSection"/>). Read after the traffic (520). A save
    /// without it had no tankers out.
    /// </summary>
    [SaveSection]
    public sealed class AirportFuelSaveSection : SaveSection
    {
        public override string Id => "transport.airport-fuel";
        public override int Version => AirportFuelSupply.SaveVersion;
        public override int Order => 587;

        public override void Write(SaveWriter w)
        {
            World world = w.EntityManager.World;
            AirportFuelSystem system = AirportFuelSystem.Of(world);
            w.Out.Write(system != null);
            if (system == null) return;
            TrafficSim current = ServiceDispatchSystem.TrafficOf(world);
            // Bound one road edit behind (saved before the next tick): its tankers go over to the traffic saved, as they do in the game that goes on.
            TrafficSim bound = system.Roads.Bound;
            w.Out.Write(current != null && bound != null && (bound == current || current.Predecessor == bound));
            system.Supply.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            World world = r.EntityManager.World;
            AirportFuelSystem system = AirportFuelSystem.Of(world);
            if (!r.In.ReadBoolean())
            {
                Reset(world, system);
                return;
            }

            bool onTraffic = r.In.ReadBoolean();
            (system?.Supply ?? new AirportFuelSupply()).Read(r.In, r.Version);
            if (system == null) return;
            system.Resync();
            system.Roads.Adopt(ServiceDispatchSystem.TrafficOf(world), world.GetExistingSystemManaged<TrafficSystem>()?.Tick ?? 0, onTraffic);
        }

        public override void ReadMissing(SaveReader r) => Reset(r.EntityManager.World, AirportFuelSystem.Of(r.EntityManager.World));

        static void Reset(World world, AirportFuelSystem system)
        {
            if (system == null) return;
            system.Supply.Clear();
            system.Resync();
            system.Roads.Adopt(ServiceDispatchSystem.TrafficOf(world), world.GetExistingSystemManaged<TrafficSystem>()?.Tick ?? 0, false);
        }
    }
}
