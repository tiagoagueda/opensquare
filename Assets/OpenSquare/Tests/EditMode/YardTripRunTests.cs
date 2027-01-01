using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using static OpenSquare.Tests.FreightFixtures;
using SimConstants = OpenSquare.Core.SimConstants;

namespace OpenSquare.Tests
{
    /// <summary>Trains of single wagons on the track (#1364, BusService.Wagonload.cs): between a terminal and a sorting yard, each with tracks of its own at both, and on to the map's edge.</summary>
    public class YardTripRunTests
    {
        const long Pad = 900, Yard = 950;
        const int TripLine = 5_001, ThroughLine = 5_002;
        const float Metres = 200f, MapEdge = 2_000f;
        static readonly float2 PadAt = new float2(-150f, 10f), YardAt = new float2(900f, 10f), EdgeAt = new float2(MapEdge - 5f, 0f);
        static readonly long Night = GameCalendar.ToMilliseconds(2027, 4, 14, 3);

        ModPackage m_Germany;
        AssetCatalog m_CatalogBefore;
        WagonloadTrains m_Trains;
        TerminalModel m_Work;
        TerminalModel m_YardWork;
        List<StandTrack> m_YardTracks;
        TrafficSim m_Sim;
        BusService m_Service;
        RailFreightBook m_Book;
        ulong m_Tick;

        // A third loading track, 50 m from the others: none, laid without points, or joined to the line.
        bool? m_Siding;

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            SignallingCosts.Current = null;
            FreightTrains.Clear();
            FreightPlaceRules.Set(AllKinds());
            m_Germany = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            m_CatalogBefore = AssetCatalog.Current;
            AssetCatalog.Current = AssetCatalog.Build(new[] { m_Germany }, new List<string>()); // loaded trains are made up again from it
            m_Trains = WagonloadTrains.Of(AssetCatalog.Current, new YardTrack(RailRules.StandardGaugeMm, false, false), null);
            m_Tick = 0;
            m_Siding = null;
            m_Book = new RailFreightBook();
            m_Sim = new TrafficSim(Railway());
            m_Service = new BusService { FreightBook = m_Book };
            Build(true);
        }

        [TearDown]
        public void TearDown()
        {
            SignallingCosts.Current = null;
            ResetRules();
            FreightTrains.Clear();
            AssetCatalog.Current = m_CatalogBefore;
            m_Germany?.Dispose();
        }

        // Two dead-end loading tracks in the west, a line to the yard's two tracks side by side, and on to the map's edge in the east.
        TrafficNetwork Railway()
        {
            var input = new NetworkInput();
            string track = RailPresets.DefaultId(RailKind.Commuter, 1, Electrification.None, RailRules.Current);
            int Node(float x, float z)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, z) });
                return input.Nodes.Count - 1;
            }

            long Join(int a, int b)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(input.Segments.Count + 1), Start = a, End = b, Curve = Bezier3.Line(input.Nodes[a].Position, input.Nodes[b].Position), Section = RoadPresets.Get(track),
                });
                return input.Segments.Count;
            }

            m_Work = Terminal(Pad, new MapPoint(-150, 60), 300f, Place(LoadingPlaceKind.ContainerPad));
            m_Work.Connection = YardConnection.Signalled;
            m_Work.Tracks.Clear();
            int points = Node(200f, 0f), west = Node(500f, 0f), east = Node(1_300f, 0f);
            Join(points, west);
            Join(east, Node(MapEdge, 0f));
            var yard = new TerminalModel { Key = Yard, Number = 950, Sorts = true };
            foreach (float z in new[] { -10f, 10f })
            {
                int a = Node(0f, z), b = Node(-300f, z), c = Node(700f, z), d = Node(1_100f, z);
                Join(points, a);
                long load = Join(a, b);
                m_Work.Tracks.Add(new TerminalTrack { Segment = load, Track = load, Role = FreightTrackRole.Loading, Length = 300f, HasPlace = true, HasSpot = true, SpotX = -150f, SpotZ = z });
                Join(west, c);
                long sort = Join(c, d);
                yard.Tracks.Add(new TerminalTrack { Segment = sort, Track = sort, Role = z < 0f ? FreightTrackRole.Arrival : FreightTrackRole.Departure, Length = 400f });
                Join(d, east);
            }

            if (m_Siding is bool joined)
            {
                int a = Node(0f, 60f);
                long load = Join(a, Node(-300f, 60f));
                m_Work.Tracks.Add(new TerminalTrack { Segment = load, Track = load, Role = FreightTrackRole.Loading, Length = 300f, HasPlace = true, HasSpot = true, SpotX = -150f, SpotZ = 60f });
                if (joined) Join(points, a);
            }

            m_YardWork = yard;
            m_YardTracks = TerminalStands.YardTracks(yard, FreightTrackRules.Current);
            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        static BusLineInput Line(int number, WagonloadTrains trains, long from, float2 at, WagonloadLeg leg, List<StandTrack> stands, int count)
        {
            var line = new BusLineInput
            {
                Number = number, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(), VehicleType = trains.Usual(Metres).Id, Operator = "freight",
                Depot = (from, at), Buses = count, Leg = leg, Wagonload = trains, TrainMetres = Metres, Stands = stands,
            };
            line.Stops.Add((from, at));
            return line;
        }

        void Build(bool sorts)
        {
            m_Service.SetFreightYards(new Dictionary<long, FreightYard>
            {
                [Pad] = new FreightYard { TrainsHeld = 2, SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = 1, Cranes = 1, Gate = m_Work.Gate, Work = m_Work },
                [Yard] = new FreightYard { TrainsHeld = 2, SecondsPerWagon = RailFreight.SecondsPerWagon, Gate = new MapPoint(900, 10), Work = m_YardWork },
            });
            m_Service.SetSortingYards(sorts ? new[]
            {
                (new SortingYard { Key = Yard, Number = 950, At = new MapPoint(900, 10), Open = true, WagonsPerDay = 1_500, TrainsHeld = 2, WagonsHeld = 100, TrainWagons = m_Trains.UsualWagons(Metres) }, m_Trains),
            } : null);
            var lines = new List<BusLineInput>();
            if (sorts)
            {
                BusLineInput trip = Line(TripLine, m_Trains, Pad, PadAt, WagonloadLeg.Trip, TerminalStands.Tracks(m_Work, null), 1);
                trip.Stops.Add((Yard, YardAt));
                trip.FarStands = m_YardTracks;
                BusLineInput through = Line(ThroughLine, m_Trains, Yard, YardAt, WagonloadLeg.Through, m_YardTracks, 1);
                through.Outside = (CoachLinks.EdgeKey(ThroughLine), EdgeAt);
                through.OutsideKm = RailFreight.OutsideKm;
                lines.Add(trip);
                lines.Add(through);
            }

            m_Service.Rebuild(m_Sim, lines, m_Tick);
            Assert.That(m_Service.Lines.Count, Is.EqualTo(lines.Count), "the trains find their way");
        }

        BusService.Line Trip => m_Service.Lines.Single(l => l.Number == TripLine);
        BusService.Line Through => m_Service.Lines.Single(l => l.Number == ThroughLine);

        string State() => string.Join("; ", m_Service.Lines.SelectMany(l => l.Runs.Select(r =>
            $"{l.Number}/{r.At}/{r.Agent}/{r.InSiding}/{r.ShortLeg}/{r.Distance:0.0}/{l.TypeOf(r).Id}/{(r.Stand == null ? "-" : string.Join("+", r.Stand.Tracks.Select(t => t.Track.Id)))}/{string.Join(",", r.Blocks.OrderBy(b => b))}")));

        void StepUntil(Func<bool> done, int minutes, string what)
        {
            var seen = new List<string>();
            for (int i = 0; i < minutes * 60 * SimConstants.TicksPerSecond && !done(); i++)
            {
                m_Sim.Step(++m_Tick);
                m_Service.Update(m_Tick, Night);
                string now = string.Join("; ", m_Service.Lines.SelectMany(l => l.Runs.Select(r => $"{l.Number} at {r.At}, agent {r.Agent}, siding {r.InSiding}, short {r.ShortLeg}, stand {r.Stand != null}")));
                if (seen.Count == 0 || !seen[seen.Count - 1].EndsWith(now)) seen.Add($"{m_Tick} (ready {string.Join(",", m_Service.Lines.SelectMany(l => l.Runs.Select(r => r.ReadyTick)))}): {now}");
                if (i % 30 != 0) continue;
                List<long> stood = m_Service.Lines.SelectMany(l => l.Runs).Where(r => r.Stand != null && r.InSiding).SelectMany(r => r.Stand.Tracks.Select(t => t.Track.Id)).ToList();
                Assert.That(stood.Distinct().Count(), Is.EqualTo(stood.Count), "no two trains on one track");
            }

            Assert.That(done(), Is.True, what + "\n" + string.Join("\n", seen.Take(40)));
        }

        void Export(long kg)
        {
            Assert.That(m_Book.TryRoute(new MapPoint((int)EdgeAt.x, 0), Pad, out FreightRoute way), Is.True, "a way by the yard");
            m_Book.Consign(new Consignment
            {
                Shipment = 7, Line = way.Line, BoardKey = way.YardKey, AlightKey = way.EdgeKey, Yard = way.Yard, Stock = StockClass.Box, Cargo = CargoClass.General, MassKg = kg, ToFirm = -1,
                To = new MapPoint((int)EdgeAt.x, 0), ReadyTick = m_Tick,
            });
        }

        [Test]
        public void ATripHasTracksAtBothItsEnds()
        {
            Assert.That((Trip.Stands != null, Trip.FarStands != null, Trip.FarIndex, Trip.OutsideIndex > 0), Is.EqualTo((true, true, 1, false)));
            Assert.That((Through.Stands != null, Through.FarStands != null, Through.OutsideIndex > 0), Is.EqualTo((true, false, true)));
            bool AtYard() => Trip.Runs[0].At == 1 && Trip.Runs[0].InSiding;
            bool AtTerminal() => Trip.Runs[0].At == 0 && Trip.Runs[0].InSiding;
            StepUntil(AtYard, 120, "it reaches the yard");
            Assert.That(m_YardTracks.Select(t => t.Id), Does.Contain(Trip.Runs[0].Stand.Tracks.Single().Track.Id));
            Assert.That(m_Service.TrainsInSidings(Yard), Is.GreaterThanOrEqualTo(1));
            StepUntil(AtTerminal, 120, "and comes back");
            StepUntil(() => Through.Runs[0].At == 0 && Through.Runs[0].InSiding, 24 * 60, "the yard's own train stands there too");
            Assert.That(Trip.Runs[0].Stand.Tracks.Single().Track.Metres, Is.LessThanOrEqualTo(300f), "to a loading track");
        }

        [Test]
        public void GoodsLeaveTheMapByTheYard()
        {
            long kg = m_Trains.WagonKg(StockClass.Box) * 2;
            Export(kg);
            StepUntil(() => m_Book.AboardKg(TripLine, 0) == kg, 120, "on the train to the yard");
            StepUntil(() => m_Book.BlocksAt(Yard).Sum(b => b.Kg) == kg, 120, "sorted there");
            StepUntil(() => m_Book.AboardKg(ThroughLine, 0) == kg, 24 * 60, "on the yard's own train");
            StepUntil(() => m_Book.AboardKg(ThroughLine, 0) == 0, 120, "and off at the map's edge");
            Assert.That(m_Book.Waiting, Is.Empty);
        }

        [Test]
        public void StaffWhoComeLaterShortenWhatWaitsAtTheYard()
        {
            float staffing = 0f;
            m_Service.DutyOf = _ => new TerminalDuty { Staffing = staffing };
            long kg = m_Trains.WagonKg(StockClass.Box) * 2;
            Export(kg);
            StepUntil(() => m_Book.BlocksAt(Yard).Sum(b => b.Kg) == kg, 6 * 60, "at the yard");
            ulong ready = m_Book.Waiting.Single().ReadyTick;
            // The yard sorts 1,500 wagons a day, a quarter of that with nobody there.
            Assert.That(ready - m_Tick, Is.LessThan(1_800 * (ulong)SimConstants.TicksPerSecond));
            staffing = 1f;
            StepUntil(() => m_Book.Waiting.Single().ReadyTick < ready, 2, "the staff has come");
        }

        [Test]
        public void GoodsGoFromOneFirmsSidingToAnothersByTheYard()
        {
            // Each of the two loading tracks is a firm's own.
            const long Seller = 901, Buyer = 902;
            const int SellerLine = 5_003, BuyerLine = 5_004;
            var yards = new Dictionary<long, FreightYard> { [Yard] = new FreightYard { TrainsHeld = 2, SecondsPerWagon = RailFreight.SecondsPerWagon, Gate = new MapPoint(900, 10), Work = m_YardWork } };
            var lines = new List<BusLineInput>();
            for (int i = 0; i < 2; i++)
            {
                TerminalTrack track = m_Work.Tracks[i];
                long key = i == 0 ? Seller : Buyer;
                TerminalModel work = Terminal(key, new MapPoint(-150, (int)track.SpotZ), 300f, Place(LoadingPlaceKind.ContainerPad));
                work.Connection = YardConnection.Signalled;
                work.Firm = (int)key;
                work.FirmSite = i + 1;
                work.Tracks.Clear();
                work.Tracks.Add(track);
                yards[key] = new FreightYard { TrainsHeld = 1, SecondsPerWagon = RailFreight.SecondsPerWagon, Cranes = 1, Gate = work.Gate, Work = work };
                BusLineInput trip = Line(i == 0 ? SellerLine : BuyerLine, m_Trains, key, new float2(track.SpotX, track.SpotZ), WagonloadLeg.Trip, TerminalStands.Tracks(work, null), 1);
                trip.Stops.Add((Yard, YardAt));
                trip.FarStands = m_YardTracks;
                lines.Add(trip);
            }

            m_Service.SetFreightYards(yards);
            m_Service.Rebuild(m_Sim, lines, m_Tick);
            Assert.That(m_Service.Lines.Count, Is.EqualTo(2), "both trains find their way");

            long kg = m_Trains.WagonKg(StockClass.Box) * 2;
            var sale = new Shipment { Id = 7, FromFirm = 0, ToFirm = 1, LinkId = -1, MassKg = kg, Mode = TransportMode.Rail, Terminal = Seller, ToTerminal = Buyer, Stock = StockClass.Box };
            Assert.That(RailDispatch.TryBetween(m_Book, sale, null, CargoClass.General, m_Tick, out Consignment goods), Is.True, "a way by the yard");
            m_Book.Consign(goods);
            StepUntil(() => m_Book.AboardKg(SellerLine, 0) == kg, 120, "on the seller's train");
            StepUntil(() => m_Book.BlocksAt(Yard).Sum(b => b.Kg) == kg, 120, "sorted at the yard");
            StepUntil(() => m_Book.AboardKg(BuyerLine, 0) == kg, 6 * 60, "on the buyer's train");
            StepUntil(() => m_Book.AboardKg(BuyerLine, 0) == 0, 120, "and off at the buyer's siding");
            var off = new List<FreightUnloaded>();
            m_Book.TakeUnloaded(off, null);
            Assert.That(off.Select(u => (u.Goods.Shipment, u.Goods.MassKg, u.Released, u.Goods.AlightKey)), Is.EqualTo(new[] { (7L, kg, false, Buyer) }));
            Assert.That(m_Book.Waiting, Is.Empty);
        }

        [Test]
        public void ATrainAtTheYardIsSavedAsItStands()
        {
            Export(m_Trains.WagonKg(StockClass.Box) * 2);
            StepUntil(() => Trip.Runs[0].At == 1 && Trip.Runs[0].InSiding, 120, "it reaches the yard");
            string before = State();
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
            {
                m_Sim.WriteState(w);
                m_Service.WriteState(w);
            }

            ms.Position = 0;
            m_Service.FreightBook = null;
            m_Service = new BusService { FreightBook = m_Book };
            using (var r = new BinaryReader(ms))
            {
                m_Sim = TrafficSim.ReadState(r, Railway());
                m_Service.ReadState(r);
            }

            Build(true);
            Assert.That(State(), Is.EqualTo(before));
            StepUntil(() => Trip.Runs[0].At == 0 && Trip.Runs[0].InSiding, 120, "and goes home");
        }

        // Terminals with trains of their own to the map's edge, each on the given loading tracks.
        void Terminals(params (long key, int line, int[] tracks)[] terminals)
        {
            var yards = new Dictionary<long, FreightYard>();
            var trains = new Dictionary<long, TerminalTrains>();
            var lines = new List<BusLineInput>();
            foreach ((long key, int number, int[] tracks) in terminals)
            {
                TerminalModel work = Terminal(key, new MapPoint(-150, (int)m_Work.Tracks[tracks[0]].SpotZ), 300f, Place(LoadingPlaceKind.ContainerPad));
                work.Connection = YardConnection.Signalled;
                work.Tracks.Clear();
                foreach (int t in tracks) work.Tracks.Add(m_Work.Tracks[t]);
                trains[key] = TerminalTrains.Of(AssetCatalog.Current, new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
                work.Wagons = trains[key].Classes;
                yards[key] = new FreightYard { TrainsHeld = tracks.Length, SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = 1, Cranes = 1, Gate = work.Gate, Work = work };
                var at = new float2(work.Tracks[0].SpotX, work.Tracks[0].SpotZ);
                var line = new BusLineInput
                {
                    Number = number, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(), VehicleType = m_Trains.Usual(Metres).Id, Operator = "freight", Depot = (key, at), Buses = tracks.Length,
                    Outside = (CoachLinks.EdgeKey(number), EdgeAt), OutsideKm = RailFreight.OutsideKm, Stands = TerminalStands.Tracks(work, null),
                };
                line.Stops.Add((key, at));
                lines.Add(line);
            }

            m_Service.SetSortingYards(null);
            m_Service.SetFreightYards(yards);
            m_Service.SetTerminalTrains(trains);
            m_Service.Rebuild(m_Sim, lines, m_Tick);
            Assert.That(m_Service.Lines.Count, Is.EqualTo(lines.Count), "the trains find their way");
        }

        /// <summary>
        /// Points to an older terminal and then a part that makes it one with another, in one pause (#2123): the stop is the older
        /// one's, which the trains reach on the new track only. The traffic is put on it first, twice here, and they run on.
        /// </summary>
        [Test]
        public void TerminalsConnectedAndJoinedInAPauseKeepTheirTrains([Values] bool saved)
        {
            const long Older = 901, Younger = 902;
            const int OlderLine = 5_003, YoungerLine = 5_004;
            m_Siding = false;
            m_Book = new RailFreightBook();
            m_Sim = new TrafficSim(Railway());
            m_Service = new BusService { FreightBook = m_Book };
            Terminals((Younger, YoungerLine, new[] { 0, 1 }));
            BusService.Run Train() => m_Service.Lines.Single().Runs[0];
            StepUntil(() => Train().Agent >= 0 && m_Sim.Agents[Train().Agent].Spawned, 24 * 60, "it has left");
            int agent = Train().Agent;
            TrafficSim before = m_Sim;

            m_Siding = true;
            m_Sim = TrafficSim.Rebuild(m_Sim, Railway());
            TrafficSim between = m_Sim;
            m_Sim = TrafficSim.Rebuild(m_Sim, Railway());
            Assert.That((m_Sim.Follows(before), m_Sim.Follows(between), before.Follows(m_Sim)), Is.EqualTo((true, true, false)), "two edits without a step are one");
            Assert.That((m_Sim.Continues(before), m_Sim.Continues(m_Sim), before.Continues(null), m_Sim.Continues(null)), Is.EqualTo((true, true, true, false)), "after a load there is no last traffic: what was read is of this one");
            m_Book.Hand(Younger, Older, null, yard: true);
            m_Service.Hand(Younger, Older);
            (long, int, int[]) one = (Older, OlderLine, new[] { 2, 0, 1 });
            Terminals(one);
            Assert.That(m_Service.Lines.Single().CutLeg, Is.Null, "the stop is reached");
            Assert.That((Train().Agent, m_Sim.Agents[agent].Finished), Is.EqualTo((agent, false)), "the train runs on under the other's number");
            if (saved)
            {
                string now = State();
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
                {
                    m_Sim.WriteState(w);
                    m_Service.WriteState(w);
                }

                ms.Position = 0;
                m_Service.FreightBook = null;
                m_Book = new RailFreightBook();
                m_Service = new BusService { FreightBook = m_Book };
                using var r = new BinaryReader(ms);
                m_Sim = TrafficSim.ReadState(r, Railway());
                Terminals(one);
                m_Service.ReadState(r);
                Assert.That(State(), Is.EqualTo(now));
            }

            StepUntil(() => Train().At == 1, 24 * 60, "and comes to the map's edge");
            m_Sim = TrafficSim.Rebuild(m_Sim, Railway());
            Assert.That(m_Sim.Follows(before), Is.False, "another tick's edit");
        }

        /// <summary>
        /// Two terminals made one in a pause (#2123): the command builds the lines at once (FreightEditor.RunNow), so a game saved
        /// before the next tick, or joined then, has the train of the one that went and its goods, and goes on as the other does.
        /// </summary>
        [Test]
        public void TerminalsJoinedInAPauseKeepTheirTrainsInASave()
        {
            const long Older = 901, Younger = 902;
            const int OlderLine = 5_003, YoungerLine = 5_004;
            Terminals((Older, OlderLine, new[] { 0 }), (Younger, YoungerLine, new[] { 1 }));
            long kg = m_Trains.WagonKg(StockClass.Box) * 2;
            Assert.That(m_Book.TryRoute(new MapPoint((int)EdgeAt.x, 0), Younger, out FreightRoute way), Is.True);
            m_Book.Consign(new Consignment
            {
                Shipment = 7, Line = way.Line, BoardKey = way.YardKey, AlightKey = way.EdgeKey, Yard = way.Yard, Stock = StockClass.Box, Cargo = CargoClass.General, MassKg = kg, ToFirm = -1,
                To = new MapPoint((int)EdgeAt.x, 0), ReadyTick = m_Tick,
            });
            BusService.Run Train() => m_Service.Lines.Single(l => l.Number == YoungerLine).Runs[0];
            StepUntil(() => m_Book.AboardKg(YoungerLine, 0) == kg && Train().Agent >= 0 && m_Sim.Agents[Train().Agent].Spawned, 24 * 60, "it has left with its goods");
            int agent = Train().Agent;

            m_Book.Hand(Younger, Older, null, yard: true);
            m_Service.Hand(Younger, Older);
            Terminals((Older, OlderLine, new[] { 0, 1 }));
            List<BusService.Run> runs = m_Service.Lines.Single().Runs;
            Assert.That((runs.Count, runs[1].Agent, m_Book.AboardKg(OlderLine, 1)), Is.EqualTo((2, agent, kg)), "the train runs on under the other's number");

            byte[] Saved()
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
                {
                    m_Sim.WriteState(w);
                    m_Service.WriteState(w);
                    m_Book.Write(w, RailFreightBook.BookLayout);
                }

                return ms.ToArray();
            }

            (string, long) After()
            {
                for (int i = 0; i < 20 * 60 * SimConstants.TicksPerSecond; i++)
                {
                    m_Sim.Step(++m_Tick);
                    m_Service.Update(m_Tick, Night);
                }

                return (State(), m_Book.AboardKg(OlderLine, 1));
            }

            string now = State();
            byte[] save = Saved();
            ulong tick = m_Tick;
            (string, long) without = After();

            m_Service.FreightBook = null;
            m_Tick = tick;
            m_Book = new RailFreightBook();
            m_Service = new BusService { FreightBook = m_Book };
            using (var r = new BinaryReader(new MemoryStream(save)))
            {
                m_Sim = TrafficSim.ReadState(r, Railway());
                Terminals((Older, OlderLine, new[] { 0, 1 }));
                m_Service.ReadState(r);
                m_Book.Read(r, RailFreightBook.BookLayout);
            }

            Assert.That((State(), m_Book.AboardKg(OlderLine, 1)), Is.EqualTo((now, kg)));
            Assert.That(After(), Is.EqualTo(without));
        }

        [Test]
        public void WithTheYardSwitchedOffItsTrainsAreGone()
        {
            Export(20_000);
            Build(false);
            Assert.That(m_Service.TrySortingYard(Yard, out _), Is.False);
            Assert.That(m_Book.TryYard(Yard, out _), Is.False);
            Assert.That(m_Service.TrainsOfYard(Yard), Is.Null);
        }
    }
}
