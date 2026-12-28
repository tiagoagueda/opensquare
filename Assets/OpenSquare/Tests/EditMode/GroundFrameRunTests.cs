using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using static OpenSquare.Tests.FreightFixtures;
using SimConstants = OpenSquare.Core.SimConstants;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A drawn terminal's train on the running line (#1363, BusService.Freight.cs): a ground frame keeps the line for four
    /// minutes as it comes in and again as it leaves, over a save too, and an old yard's train runs on when the yard is made
    /// into a terminal.
    /// </summary>
    public class GroundFrameRunTests
    {
        const long Yard = 2;
        static readonly float2 YardAt = new float2(-150, 6), EdgeAt = new float2(295, 6);
        static readonly long Night = GameCalendar.ToMilliseconds(2027, 4, 14, 3);

        [SetUp]
        public void SetUp()
        {
            SignallingCosts.Current = null;
            FreightPlaceRules.Set(AllKinds());
        }

        [TearDown]
        public void TearDown()
        {
            SignallingCosts.Current = null;
            ResetRules();
        }

        /// <summary>A yard at x = -150 on a double-track railway that leaves the map at x = 300, with one train.</summary>
        sealed class Site
        {
            public readonly TrafficSim Sim = new TrafficSim(Railway());
            public readonly RailFreightBook Book = new RailFreightBook();
            public BusService Service;
            public ulong Tick;
            public long Clock = Night;
            YardConnection? m_Joined;

            /// <summary>The train of an old yard, as the player chose it: from the next time the line is built.</summary>
            public string OldYardsTrain = RailFreight.TypeId;

            public Site(YardConnection? joined)
            {
                Service = new BusService { FreightBook = Book };
                Build(joined);
            }

            static OpenSquare.Core.Traffic.TrafficNetwork Railway()
            {
                var input = new NetworkInput();
                float3[] at = { new float3(-300, 0, 0), float3.zero, new float3(300, 0, 0) };
                foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
                string track = RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);
                for (int i = 0; i < 2; i++)
                {
                    input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]), Section = RoadPresets.Get(track) });
                }

                input.ShapeJunctions();
                return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
            }

            /// <summary>Makes the line: of a terminal joined so, or of an old yard (null).</summary>
            public void Build(YardConnection? joined)
            {
                m_Joined = joined;
                var gate = new MapPoint(-150, 30);
                var yard = new FreightYard { TrainsHeld = 2, SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = 2, Cranes = 1, Gate = gate };
                var made = new Dictionary<long, TerminalTrains>();
                int number = RailFreight.LineNumberFor(77);
                string type = OldYardsTrain;
                if (joined.HasValue)
                {
                    TerminalModel work = Terminal(1, gate, 410f, Place(LoadingPlaceKind.ContainerPad));
                    work.Key = Yard;
                    work.Connection = joined.Value;
                    TerminalTrains trains = TerminalTrains.Of(new AssetCatalog(), new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
                    work.Wagons = trains.Classes;
                    made[Yard] = trains;
                    yard.Work = work;
                    number = FreightRouting.LineOf(work.Number, TerminalServiceKind.Goods);
                    type = trains.Default.Id;
                }

                Service.SetFreightYards(new Dictionary<long, FreightYard> { [Yard] = yard });
                Service.SetTerminalTrains(made);
                var line = new BusLineInput
                {
                    Number = number, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(), VehicleType = type, Operator = "freight",
                    Depot = (Yard, YardAt), Buses = 1, Powered = true, Outside = (CoachLinks.EdgeKey(number), EdgeAt), OutsideKm = RailFreight.OutsideKm,
                };
                line.Stops.Add((Yard, YardAt));
                Service.Rebuild(Sim, new[] { line }, Tick);
            }

            public BusService.Line Line => Service.Lines[0];
            public BusService.Run Train => Line.Runs[0];

            /// <summary>Goods for the edge that keep the train longer in the terminal than the points do.</summary>
            public void Consign() => Book.Consign(new Consignment
            {
                Shipment = 9, MassKg = 100_000, ToFirm = -1, Stock = StockClass.Box, Line = Line.Number, BoardKey = Yard, AlightKey = CoachLinks.EdgeKey(Line.Number),
            });

            public void StepUntil(System.Func<bool> done, int minutes, string what)
            {
                for (int i = 0; i < minutes * 60 * SimConstants.TicksPerSecond && !done(); i++)
                {
                    Sim.Step(++Tick);
                    Service.Update(Tick, Clock);
                }

                Assert.That(done(), Is.True, what);
            }

            /// <summary>Steps through a hold: each tick the train stands on the line and keeps its track from others.</summary>
            public void StepHeld(ulong until)
            {
                while (Tick + 1 < until)
                {
                    Sim.Step(++Tick);
                    Service.Update(Tick, Clock);
                    Assert.That((Train.Agent, Train.InSiding), Is.EqualTo((-1, false)), $"tick {Tick}: it stands on the running line");
                    Assert.That(Service.BlockHeld(BusService.BlockOf(Sim.Network.Lanes[Train.Lane])), Is.True, $"tick {Tick}: nobody else gets by");
                }
            }

            /// <summary>Saves the trains and goes on with a service that loaded them.</summary>
            public void SaveAndLoad()
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) Service.WriteState(w);
                ms.Position = 0;
                Service.FreightBook = null;
                Service.Rebuild(null, new BusLineInput[0], Tick); // the old one hears the traffic no more
                Service = new BusService { FreightBook = Book };
                using (var r = new BinaryReader(ms)) Service.ReadState(r);
                Build(m_Joined);
            }
        }

        [Test]
        public void AGroundFrameKeepsTheLineFourMinutesInAndFourOut([Values] bool saved)
        {
            const ulong hold = 240UL * SimConstants.TicksPerSecond;
            var site = new Site(YardConnection.GroundFrame);
            site.Consign();
            site.StepUntil(() => site.Train.At == 0 && site.Train.Agent < 0, 20, "the train pulls in");
            ulong arrived = site.Tick;
            Assert.That(site.Train.HeldUntil, Is.EqualTo(arrived + hold));
            Assert.That(site.Train.InSiding, Is.False);

            site.StepHeld(arrived + hold / 2);
            if (saved) site.SaveAndLoad();
            Assert.That(site.Train.HeldUntil, Is.EqualTo(arrived + hold));
            site.StepHeld(arrived + hold);
            site.StepUntil(() => site.Train.InSiding, 1, "then it goes into the terminal's tracks");
            Assert.That(site.Tick, Is.EqualTo(arrived + hold));
            Assert.That(site.Service.HeldBlocks, Is.Zero, "and the line is free");

            // Worked, it claims its way out and waits for the points again.
            site.StepUntil(() => !site.Train.InSiding, 120, "it leaves once it is loaded");
            ulong claimed = site.Tick;
            Assert.That((site.Train.Agent, site.Train.HeldUntil), Is.EqualTo((-1, claimed + hold)));
            site.StepHeld(claimed + hold / 2);
            if (saved) site.SaveAndLoad();
            Assert.That(site.Train.HeldUntil, Is.EqualTo(claimed + hold));
            site.StepHeld(claimed + hold);
            site.StepUntil(() => site.Train.Agent >= 0, 1, "and sets off");
            Assert.That(site.Tick, Is.EqualTo(claimed + hold));

            var off = new List<FreightUnloaded>();
            site.StepUntil(() =>
            {
                site.Book.TakeUnloaded(off, null);
                return off.Count > 0;
            }, 60, "the goods leave the map");
            Assert.That((off[0].Goods.Shipment, off[0].Goods.MassKg, off[0].Released), Is.EqualTo((9L, 100_000L, false)));
        }

        /// <summary>#1694: what a train stands for is saved with it (transport.runs 9); until something says otherwise it is itself.</summary>
        [Test]
        public void ASavedTrainStillStandsForAsManyRealOnes()
        {
            var site = new Site(YardConnection.Signalled);
            Assert.That(site.Train.RealTrains, Is.EqualTo(1));
            site.SaveAndLoad();
            Assert.That(site.Train.RealTrains, Is.EqualTo(1));
            site.Train.RealTrains = 7;
            site.SaveAndLoad();
            Assert.That(site.Train.RealTrains, Is.EqualTo(7));
        }

        /// <summary>#1694: at a month an hour one train takes what 720 would, at a terminal and at an old yard, and is drawn as one of them.</summary>
        [Test]
        public void ATrainTakesTheGoodsOfAsManyAsItStandsFor([Values] bool terminal)
        {
            const long goods = 5_000_000;
            var site = new Site(terminal ? YardConnection.Signalled : (YardConnection?)null);
            site.Service.FreightPace = 720;
            site.Book.Consign(new Consignment
            {
                Shipment = 9, MassKg = goods, ToFirm = -1, Stock = StockClass.Box, Line = site.Line.Number, BoardKey = Yard, AlightKey = CoachLinks.EdgeKey(site.Line.Number),
            });
            site.StepUntil(() => site.Service.FreightAboardKg(site.Line, site.Train) > 0, 20, "the train is loaded");
            Assert.That(site.Train.RealTrains, Is.EqualTo(720));
            Assert.That(site.Service.FreightAboardKg(site.Line, site.Train), Is.EqualTo(goods));
            long room = FreightTrains.CargoKg(site.Line.TypeOf(site.Train));
            Assert.That(site.Service.FreightDrawnKg(site.Line, site.Train), Is.InRange(room / 2, room));
            Assert.That(site.Train.DwellSeconds, Is.LessThan(3_600), "worked as fast as the calendar runs");
            var off = new List<FreightUnloaded>();
            site.StepUntil(() =>
            {
                site.Book.TakeUnloaded(off, null);
                return off.Count > 0;
            }, 120, "the goods leave the map");
            Assert.That(off[0].Goods.MassKg, Is.EqualTo(goods), "in one go");
        }

        /// <summary>#1694: another locomotive or wagon at an old yard makes its trains anew with what was aboard, which is still that of as many real trains.</summary>
        [Test]
        public void AChangedTrainStillStandsForAsManyRealOnes([Values] bool saved)
        {
            const long goods = 5_000_000;
            var site = new Site(null);
            site.Service.FreightPace = 720;
            site.Book.Consign(new Consignment
            {
                Shipment = 9, MassKg = goods, ToFirm = -1, Stock = StockClass.Box, Line = site.Line.Number, BoardKey = Yard, AlightKey = CoachLinks.EdgeKey(site.Line.Number),
            });
            site.StepUntil(() => site.Service.FreightAboardKg(site.Line, site.Train) > 0, 20, "the train is loaded");
            BusService.Run before = site.Train;
            site.OldYardsTrain = RailFreight.TrainOf(RailFreight.Wagons - 4).Id;
            if (saved) site.SaveAndLoad();
            else site.Build(null);
            site.Service.FreightPace = 720;
            Assert.That(site.Train, Is.Not.SameAs(before), "a new train");
            Assert.That(site.Line.TypeOf(site.Train).Id, Is.EqualTo(site.OldYardsTrain));
            Assert.That(site.Service.FreightAboardKg(site.Line, site.Train), Is.EqualTo(goods), "with the goods");
            site.Clock += GameCalendar.MsPerMinute; // a line made anew in a loaded game has its headway from the next minute
            var off = new List<FreightUnloaded>();
            site.StepUntil(() =>
            {
                site.Book.TakeUnloaded(off, null);
                return off.Count > 0;
            }, 180, "the goods leave the map");
            Assert.That(off[0].Goods.MassKg, Is.EqualTo(goods), "in one go");
            Assert.That((off[0].Tick - site.Tick) / (ulong)SimConstants.TicksPerSecond, Is.LessThan(3_600), "worked as fast as the calendar runs");
            Assert.That(site.Train.RealTrains, Is.EqualTo(720));
        }

        [Test]
        public void ASignalledTerminalKeepsTheLineForNobody()
        {
            var site = new Site(YardConnection.Signalled);
            site.Consign();
            site.StepUntil(() => site.Train.At == 0 && site.Train.Agent < 0, 20, "the train pulls in");
            Assert.That((site.Train.InSiding, site.Train.HeldUntil, site.Service.HeldBlocks), Is.EqualTo((true, 0UL, 0)));
            site.StepUntil(() => !site.Train.InSiding, 120, "it leaves once it is loaded");
            Assert.That(site.Train.Agent, Is.GreaterThanOrEqualTo(0), "at once");
        }

        [Test]
        public void ATrainRunsOnWhenItsYardIsMadeIntoATerminal()
        {
            var site = new Site(null);
            site.Consign();
            site.StepUntil(() => site.Train.Agent >= 0 && site.Book.AboardKg(site.Line.Number, 0) > 0, 120, "the old yard's train is on its way with goods");
            BusService.Run train = site.Train;
            int agent = train.Agent, before = site.Line.Number;
            site.Build(YardConnection.Signalled);
            Assert.That(site.Line.Number, Is.Not.EqualTo(before), "the terminal's own line now");
            Assert.That(site.Train, Is.SameAs(train));
            Assert.That(site.Train.Agent, Is.EqualTo(agent));
            Assert.That(site.Book.AboardKg(site.Line.Number, 0), Is.EqualTo(100_000));
            var off = new List<FreightUnloaded>();
            site.StepUntil(() =>
            {
                site.Book.TakeUnloaded(off, null);
                return off.Count > 0;
            }, 60, "the goods leave the map");
            Assert.That(off.Single().Released, Is.False);
        }
    }
}
