using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.People;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using static OpenSquare.Tests.FreightFixtures;
using SimConstants = OpenSquare.Core.SimConstants;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Lorries on a rolling road (#1363, 2.18) through the traffic, the train and the freight carrier together: out of the map
    /// and in, over a save, when the line goes or the terminal closes, each shipment delivered once.
    /// </summary>
    public class RollingRoadTrafficTests
    {
        const long Yard = 2;
        const int Second = SimConstants.TicksPerSecond;
        static readonly float2 YardAt = new float2(-150, 6), EdgeAt = new float2(295, 6);
        static readonly MapPoint Gate = new MapPoint(-150, 50), Firm = new MapPoint(-250, 50), Gateway = new MapPoint(250, 50);
        static readonly long Night = GameCalendar.ToMilliseconds(2027, 4, 14, 3);

        readonly List<ModPackage> m_Packages = new List<ModPackage>();
        readonly List<World> m_Worlds = new List<World>();

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            FreightPlaceRules rules = FreightPlaceRules.Default();
            // The map is small: driving must be dear for the train to be worth it, and the stand short for the test's sake.
            rules.RollingRoad.FareCents = 0;
            rules.RollingRoad.LorryCentsPerKm = 100_000;
            rules.RollingRoad.StandSeconds = 600;
            FreightPlaceRules.Set(rules);
            foreach (string id in new[] { "core.vehicles-germany", "core.freight-parts" }) m_Packages.Add(ModPackage.Open(Path.Combine(Packages, id)));
            var errors = new List<string>();
            AssetCatalog.Use(AssetCatalog.Build(m_Packages.ToArray(), errors));
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (World w in m_Worlds) w.Dispose();
            m_Worlds.Clear();
            AssetCatalog.Use(null);
            foreach (ModPackage p in m_Packages) p.Dispose();
            m_Packages.Clear();
            FreightTrains.Clear();
            ResetRules();
        }

        /// <summary>A terminal with a lorry ramp at x = -150 on a railway that leaves the map at x = 300, and a ring of streets south of it with a firm, the gate and the way out by road.</summary>
        sealed class Site
        {
            readonly List<World> m_Worlds;
            readonly TransitVehicleType m_Train;
            readonly RollingRoadFigures m_Figures;
            readonly TerminalModel m_Work;
            public readonly TrafficSim Sim = new TrafficSim(Network());
            public readonly TrafficFreightCarrier Carrier;
            public readonly List<long> Delivered = new List<long>();
            public BusService Service = new BusService { FreightBook = new RailFreightBook() };
            public CarShuttleSystem Shuttles;
            public ulong Tick;
            public bool Closed;

            /// <summary>The share of its staff that is there.</summary>
            public float Staffing = 1f;

            /// <summary>How many times as fast as the traffic the calendar runs (#1694): a day an hour.</summary>
            public int Pace = 24;

            /// <param name="flags">Those of its ramp, and of its lorry park unless <paramref name="parkFlags"/> says otherwise.</param>
            public Site(List<World> worlds, PlaceFlags flags = PlaceFlags.None, PlaceFlags? parkFlags = null)
            {
                m_Worlds = worlds;
                m_Work = Terminal(1, Gate, 210f, Place(LoadingPlaceKind.RollingRoadRamp, 1, flags));
                m_Work.Key = Yard;
                TerminalTrack track = m_Work.Tracks[0];
                track.HasPlace = false;
                track.HasRamp = true;
                m_Work.Tracks[0] = track;
                m_Work.Stores.Add(new TerminalStore { Kind = FreightStorageKind.LorryPark, Bays = 8, Flags = parkFlags ?? flags });
                m_Train = RollingRoadLines.Train(AssetCatalog.Current, new YardTrack(RailRules.StandardGaugeMm, false, false), m_Work, FreightTrackRules.Current, null);
                Assert.That(m_Train, Is.Not.Null, "a train for lorries");
                m_Figures = RollingRoadLines.Figures(AssetCatalog.Current, m_Work, m_Train, ShuttleRules.Default);
                Carrier = new TrafficFreightCarrier(() => Sim, () => Tick) { Calendar = () => (Tick, (long)Tick * Pace * 1_000 / Second, Pace * 1_000 / Second) };
                var driving = new TrafficTravelTimes(() => Sim);
                // As TrafficSystem asks it, with the good given here, and a minute to load and unload where by hand it takes hours.
                Carrier.RollingRoad = (lorry, now) =>
                {
                    lorry.Good = Load;
                    lorry.LoadSeconds = lorry.UnloadSeconds = 30f;
                    return Shuttles.TakeRollingRoad(lorry, driving, now);
                };
                Shuttles = NewWorld();
                Build(true);
                // The shuttles know the line once they have seen it.
                Run(2);
            }

            public GoodDef Load = Made("cloth", CargoClass.General);

            public ShuttleLine Line => Shuttles.Shuttles.Find(FreightRouting.LineOf(1, TerminalServiceKind.RollingRoad));

            CarShuttleSystem NewWorld()
            {
                var world = new World("Rolling road " + m_Worlds.Count);
                m_Worlds.Add(world);
                CarShuttleSystem shuttles = world.GetOrCreateSystemManaged<CarShuttleSystem>();
                shuttles.Journeys.GoodOf = _ => Load; // the economy's answer in the game
                return shuttles;
            }

            static OpenSquare.Core.Traffic.TrafficNetwork Network()
            {
                var input = new NetworkInput();
                void Way(string section, params float3[] at)
                {
                    int first = input.Nodes.Count;
                    foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
                    for (int i = 0; i + 1 < at.Length; i++) Join(section, first + i, first + i + 1);
                }

                void Join(string section, int a, int b) => input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(input.Segments.Count + 1), Start = a, End = b, Curve = Bezier3.Line(input.Nodes[a].Position, input.Nodes[b].Position), Section = RoadPresets.Get(section),
                });

                Way(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current), new float3(-300, 0, 0), float3.zero, new float3(300, 0, 0));
                int ring = input.Nodes.Count;
                Way(RoadPresets.LocalStreet, new float3(-300, 0, 60), new float3(300, 0, 60), new float3(300, 0, 200), new float3(-300, 0, 200));
                Join(RoadPresets.LocalStreet, ring + 3, ring);
                input.ShapeJunctions();
                return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
            }

            /// <summary>The city's lines as they are built after every edit: with the rolling road, or without.</summary>
            public void Build(bool withLine)
            {
                Service.DutyOf = _ => new TerminalDuty { Staffing = Staffing, ClosedSeconds = Closed ? 3_600 : 0 };
                var yard = new FreightYard { TrainsHeld = 1, SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = 1, Cranes = 1, Gate = Gate, Work = m_Work };
                Service.SetFreightYards(new Dictionary<long, FreightYard> { [Yard] = yard });
                int number = FreightRouting.LineOf(1, TerminalServiceKind.RollingRoad);
                var line = new BusLineInput
                {
                    Number = number, Service = TerminalServiceKind.RollingRoad, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(), VehicleType = m_Train.Id, Operator = "freight",
                    Depot = (Yard, YardAt), Buses = 1, Powered = true, Outside = (CoachLinks.EdgeKey(number), EdgeAt), OutsideKm = RailFreight.OutsideKm,
                };
                line.Stops.Add((Yard, YardAt));
                Service.Rebuild(Sim, withLine ? new[] { line } : new BusLineInput[0], Tick);
                if (withLine) Assert.That(Service.Lines.Count, Is.EqualTo(1), "the train finds its way");
                Shuttles.SetRollingRoads(!withLine ? null : new[]
                {
                    (new RollingRoadSite { Line = number, Gate = Gate, RailwayEnd = new MapPoint((int)EdgeAt.x, (int)EdgeAt.y), DangerousGoods = m_Work.RollingRoadTakesDangerous }, m_Figures),
                });
            }

            /// <summary>The switch on the terminal's card (#1695): the mark for dangerous goods goes off its ramp and its lorry park.</summary>
            public void MarkOff()
            {
                TerminalPlace ramp = m_Work.Places[0];
                ramp.Flags &= ~PlaceFlags.DangerousGoods;
                m_Work.Places[0] = ramp;
                TerminalStore park = m_Work.Stores[0];
                park.Flags &= ~PlaceFlags.DangerousGoods;
                m_Work.Stores[0] = park;
                Build(true);
            }

            public Shipment Send(long id, bool import, long kg = 50_000, int link = 5)
            {
                var s = new Shipment
                {
                    Id = id, Good = -1, MassKg = kg, From = import ? Gateway : Firm, To = import ? Firm : Gateway, FromFirm = import ? -1 : 3, ToFirm = import ? 3 : -1, LinkId = link, Mode = TransportMode.Road,
                };
                Carrier.Dispatch(s);
                return s;
            }

            void OneTick()
            {
                Sim.Step(++Tick);
                Service.Update(Tick, Night);
                Shuttles.Journeys.Follow(Sim, Tick);
                if (Tick % Second != 0) return;
                Shuttles.Step(Service, Tick);
                Shuttles.Journeys.Step(Shuttles.Shuttles, Tick, Shuttles.GateOf);
                var crossed = new List<ShuttleFreightArrival>();
                Shuttles.Journeys.TakeFreight(crossed);
                Carrier.ShuttleArrivals(crossed);
                Carrier.CollectDelivered(Night, Delivered);
            }

            public void Run(int seconds)
            {
                for (int i = 0; i < seconds * Second; i++) OneTick();
            }

            public void RunUntil(System.Func<bool> done, int minutes, string what)
            {
                for (int i = 0; i < minutes * 60 * Second && !done(); i++) OneTick();
                Assert.That(done(), Is.True, what);
            }

            /// <summary>Saves the train and the lorries and goes on in another world that read them.</summary>
            public void SaveAndLoad()
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) Service.WriteState(w);
                ms.Position = 0;
                RailFreightBook book = Service.FreightBook;
                Service.FreightBook = null;
                Service.Rebuild(null, new BusLineInput[0], Tick);
                Service = new BusService { FreightBook = book };
                using (var r = new BinaryReader(ms)) Service.ReadState(r);

                var section = new CarShuttleSaveSection();
                var warnings = new List<string>();
                using var lorries = new MemoryStream();
                section.Write(new SaveWriter(Shuttles.World.EntityManager, lorries, warnings));
                lorries.Position = 0;
                Shuttles = NewWorld();
                section.Read(new SaveReader(Shuttles.World.EntityManager, lorries, section.Version, new Dictionary<ulong, Entity>(), warnings));
                Assert.That(warnings, Is.Empty);
                Shuttles.Shuttles.SeeAll(Tick);
                Build(true);
            }
        }

        [Test]
        public void LorriesRideOutAndInAndEachShipmentIsDeliveredOnce([Values] bool import)
        {
            var site = new Site(m_Worlds);
            site.Send(1, import);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(2), "50 t: two lorries, both by train");
            Assert.That(site.Delivered, Is.Empty);
            site.RunUntil(() => site.Delivered.Count > 0, 480, "it is delivered");
            Assert.That((site.Line.Boarded, site.Line.DrivenOff, site.Line.Stranded), Is.EqualTo((2L, 2L, 0L)));
            site.Run(600);
            Assert.That(site.Delivered, Is.EqualTo(new[] { 1L }), "once");
            Assert.That(site.Carrier.Stats.Delivered, Is.EqualTo(1));
            Assert.That(site.Shuttles.Journeys.Journeys, Is.Empty);
            Assert.That(site.Service.FreightBook.Routes, Is.Empty, "no goods are ever booked on it");
        }

        [Test]
        public void AtAMonthAnHourSeveralShipmentsShareAPlaceAndEachIsDeliveredOnce([Values] bool import, [Values] bool saved)
        {
            var site = new Site(m_Worlds) { Pace = 720 };
            for (long id = 1; id <= 10; id++) site.Send(id, import);
            Assert.That(site.Shuttles.Journeys.Journeys.Values.Select(j => j.Loads.Count), Is.EqualTo(new[] { 20 }), "twenty lorries, one drawn");
            Assert.That(site.Shuttles.Journeys.Journeys.Values.Single().LoadKg, Is.EqualTo(500_000L));
            if (saved)
            {
                site.SaveAndLoad();
                site.Run(2);
                site.Send(11, import);
                Assert.That(site.Shuttles.Journeys.Journeys.Values.Select(j => j.Loads.Count), Is.EqualTo(new[] { 22 }), "after the load too");
            }

            site.RunUntil(() => site.Line.Runs.Sum(r => r.Aboard) == 1, 480, "it is aboard");
            site.Send(12, import);
            Assert.That(site.Shuttles.Journeys.Journeys.Count, Is.EqualTo(2), "nobody joins one aboard");
            site.RunUntil(() => site.Delivered.Contains(12L), 960, "all are delivered");
            site.Run(600);
            Assert.That(site.Delivered, Is.EquivalentTo(Enumerable.Range(1, saved ? 11 : 10).Select(i => (long)i).Append(12L)), "each once");
            Assert.That(site.Shuttles.Journeys.Journeys, Is.Empty);
            Assert.That(site.Line.Stranded, Is.Zero);
        }

        [Test]
        public void ASaveHalfWayLosesAndDoublesNothing([Values] bool import)
        {
            var site = new Site(m_Worlds);
            site.Send(1, import);
            site.RunUntil(() => site.Line.Runs.Sum(r => r.Aboard) == 2, 480, "both are aboard");
            site.SaveAndLoad();
            Assert.That(site.Line.Runs.Sum(r => r.Aboard), Is.EqualTo(2));
            site.RunUntil(() => site.Delivered.Count > 0, 480, "it is delivered after the load");
            site.Run(600);
            Assert.That(site.Delivered, Is.EqualTo(new[] { 1L }));
            Assert.That(site.Line.Stranded, Is.Zero);
        }

        [Test]
        public void WhenTheLineGoesItsLorriesAreStillDelivered()
        {
            var site = new Site(m_Worlds);
            site.Send(1, false);
            site.RunUntil(() => site.Line.Ends[0].Vehicles + site.Line.Runs.Sum(r => r.Aboard) == 2, 60, "both have come to the gate");
            site.Build(false);
            site.RunUntil(() => site.Delivered.Count > 0, 60, "their goods go the long way");
            site.Run(600);
            Assert.That(site.Delivered, Is.EqualTo(new[] { 1L }));
            site.Send(2, false);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.Zero, "the next one drives");
        }

        [Test]
        public void AClosedTerminalSendsNobodyAwayAndTakesNobodyNew()
        {
            var site = new Site(m_Worlds);
            site.RunUntil(() => site.Service.Lines[0].IsAway(site.Service.Lines[0].Runs[0]), 240, "the train is beyond the map");
            site.Send(1, false);
            site.RunUntil(() => site.Line.Ends[0].Vehicles == 2, 60, "both queue");
            site.Closed = true;
            site.Run(60);
            Assert.That((site.Line.Ends[0].Vehicles, site.Line.Stranded), Is.EqualTo((2, 0L)), "they wait for the morning");
            Assert.That(site.Shuttles.RollingRoadClosed(site.Line.Number), Is.True);
            site.Send(2, false);
            site.Send(3, true);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(2), "the next ones drive");
            site.Closed = false;
            site.Run(2);
            site.Send(4, false);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(4), "open again");
            site.RunUntil(() => site.Delivered.Contains(1L), 480, "those who waited rode");
            Assert.That(site.Line.Stranded, Is.Zero);
        }

        [Test]
        public void ATrainThatStandsForWantOfStaffLeavesWhenTheyHaveCome()
        {
            var site = new Site(m_Worlds) { Staffing = 0f };
            BusService.Run train = site.Service.Lines[0].Runs[0];
            site.RunUntil(() => site.Service.Lines[0].IsAway(train), 480, "the train is beyond the map");
            site.RunUntil(() => train.Agent < 0 && train.At == 0, 480, "it is back");
            ulong with = train.RestedTick - train.ArrivedTick;
            Assert.That(with, Is.GreaterThan((ulong)(2_000 * Second)), "four times the ten minutes");
            site.Staffing = 1f;
            site.Run(2);
            Assert.That(train.RestedTick - train.ArrivedTick, Is.LessThan(with / 2), "they have come");
            ulong all = train.RestedTick;
            site.Staffing = 0f;
            site.Run(2);
            Assert.That(train.RestedTick, Is.EqualTo(all), "gone again: no longer");
        }

        [Test]
        public void ATrainAtAClosedTerminalWaitsForItToOpenAndThenForItsLorries()
        {
            var site = new Site(m_Worlds);
            BusService.Run train = site.Service.Lines[0].Runs[0];
            site.RunUntil(() => site.Service.Lines[0].IsAway(train), 480, "the train is beyond the map");
            site.Closed = true;
            site.RunUntil(() => train.Agent < 0 && train.At == 0, 480, "it is back");
            ulong ends = train.RestedTick;
            Assert.That(ends - train.ArrivedTick, Is.GreaterThanOrEqualTo((ulong)(3_600 * Second)), "until the morning");
            // Long enough that its stand alone would be over, were it not for the night.
            site.Run(700);
            Assert.That(train.RestedTick, Is.EqualTo(ends), "closed still");
            site.Closed = false;
            site.Run(2);
            Assert.That(train.RestedTick, Is.LessThan(ends), "open sooner than was reckoned");
            Assert.That(train.RestedTick, Is.GreaterThan(site.Tick + (ulong)(ShuttleRules.Default.BoardingClosesSeconds * Second)), "its lorries still get off and on");
        }

        [Test]
        public void TheLinesAreBuiltBeforeTheEconomysHour()
        {
            // On a loaded game's first tick the railway ends' services are not known before.
            Assert.That(typeof(EconomySystem).GetCustomAttributes(typeof(UpdateAfterAttribute), false).Cast<UpdateAfterAttribute>().Select(a => a.SystemType),
                Has.Member(typeof(TransportSystem)));
        }

        [Test]
        public void TheLineKnowsWhoAskedAndWhyTheLastDrove()
        {
            var site = new Site(m_Worlds);
            Assert.That(site.Line.Asked, Is.Zero);
            site.Send(1, false);
            Assert.That((site.Line.Asked, site.Line.Taken, site.Line.WentByRoad), Is.EqualTo((2L, 2L, (string)null)));
            site.Load = Made("acid", CargoClass.Liquid, UnClass.C8);
            site.Send(2, false);
            Assert.That((site.Line.Asked, site.Line.Taken, site.Line.WentByRoad), Is.EqualTo((4L, 2L, RollingRoads.TooDangerous)));
            site.Load = Made("cloth", CargoClass.General);
            FreightPlaceRules.Current.RollingRoad.LorryCentsPerKm = 0;
            FreightPlaceRules.Current.RollingRoad.FareCents = 100_000;
            site.Send(3, false);
            Assert.That(site.Line.WentByRoad, Is.EqualTo(RollingRoads.NoneBetter));
        }

        [Test]
        public void VisitorsCarsNeverComeToItsGate()
        {
            var site = new Site(m_Worlds);
            Assert.That(site.Line.Running && site.Line.Beyond == 1, Is.True);
            Assert.That(site.Shuttles.BeyondGates(), Is.Empty);
            var gate = new PlaceRef { Position = new float3(Gate.X, 0f, Gate.Z) };
            var town = new PlaceRef { Position = new float3(Firm.X, 0f, Firm.Z) };
            Assert.That(site.Shuttles.TakeBeyond(new TripRequest { From = gate, To = town, Weight = 1 }, site.Tick), Is.False);
            Assert.That(site.Shuttles.TakeBeyond(new TripRequest { From = town, To = gate, Weight = 1 }, site.Tick), Is.False);
        }

        [Test]
        public void VansDangerousGoodsAndPortLorriesDrive()
        {
            var site = new Site(m_Worlds);
            site.Send(1, false, kg: 500);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.Zero, "a van");
            site.Load = Made("acid", CargoClass.Liquid, UnClass.C8);
            site.Send(2, false);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.Zero, "dangerous goods");
            site.Load = Made("cloth", CargoClass.General);
            site.Send(3, true, link: RoadExternalConnections.RailIdBase * 2 + 1);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.Zero, "from the port, not from beyond the map");
            site.Send(4, true);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(2));
        }

        /// <summary>The profiles of the lorries driving to or from the train now.</summary>
        static List<AgentProfile> Driving(Site site) => site.Shuttles.Journeys.Journeys.Values.Where(j => j.Agent >= 0).Select(j => site.Sim.Agents[j.Agent].Profile).ToList();

        [Test]
        public void TankLorriesRideWhereRampAndLorryParkTakeDangerousGoods([Values] bool import, [Values] bool saved)
        {
            var site = new Site(m_Worlds, PlaceFlags.DangerousGoods) { Load = Good("fuel") };
            site.Send(1, import);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(2));
            if (!import) Assert.That(Driving(site).All(p => (p.Class & OpenSquare.Core.Traffic.DangerousGoodsClasses.Of(Good("fuel").Adr)) != 0), Is.True, "they keep out of tunnels on the way");
            site.RunUntil(() => site.Line.Runs.Sum(r => r.Aboard) == 2, 480, "both are aboard");
            if (saved) site.SaveAndLoad();
            if (import)
            {
                site.RunUntil(() => Driving(site).Count > 0, 480, "they drive off");
                Assert.That(Driving(site).All(p => (p.Class & OpenSquare.Core.Traffic.DangerousGoodsClasses.Of(Good("fuel").Adr)) != 0), Is.True, "and on the way from the train, after a load too");
            }

            site.RunUntil(() => site.Delivered.Count > 0, 480, "it is delivered");
            site.Run(600);
            Assert.That(site.Delivered, Is.EqualTo(new[] { 1L }), "once");
            Assert.That(site.Line.Stranded, Is.Zero);
        }

        [Test]
        public void LorriesWithDangerousGoodsOnTheirWayStillRideWhenTheMarkGoesOff([Values] bool import)
        {
            var site = new Site(m_Worlds, PlaceFlags.DangerousGoods) { Load = Good("fuel") };
            site.Send(1, import);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(2));
            site.MarkOff();
            site.Send(2, import);
            Assert.That(site.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(2), "the next ones drive");
            site.RunUntil(() => site.Delivered.Contains(1L), 480, "those on the way rode");
            Assert.That((site.Line.Boarded, site.Line.DrivenOff, site.Line.Stranded), Is.EqualTo((2L, 2L, 0L)));
            site.Run(600);
            Assert.That(site.Delivered.Count(d => d == 1L), Is.EqualTo(1), "once");
        }

        [Test]
        public void DangerousGoodsDriveWhereOneFlagIsMissingAndExplosivesAlways([Values] bool import)
        {
            var ramp = new Site(m_Worlds, PlaceFlags.DangerousGoods, PlaceFlags.None) { Load = Good("fuel") };
            ramp.Send(1, import);
            Assert.That(ramp.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.Zero, "only the ramp takes them");
            var park = new Site(m_Worlds, PlaceFlags.None, PlaceFlags.DangerousGoods) { Load = Good("fuel") };
            park.Send(1, import);
            Assert.That(park.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.Zero, "only the lorry park does");
            var both = new Site(m_Worlds, PlaceFlags.DangerousGoods) { Load = Made("bombs", CargoClass.General, UnClass.C11) };
            both.Send(1, import);
            Assert.That(both.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.Zero, "explosives never ride");
            both.Load = Made("cloth", CargoClass.General);
            both.Send(2, import);
            Assert.That(both.Shuttles.Journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(2), "other goods as ever");
        }
    }
}
