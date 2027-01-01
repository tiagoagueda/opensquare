using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using static OpenSquare.Tests.FreightFixtures;
using SimConstants = OpenSquare.Core.SimConstants;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Trains that load at the very end of a track (#1749, BusService.StartAhead.cs, TrafficSim.StartAhead.cs) set off with
    /// their whole length on it, and no wild tree is drawn on a terminal's ground (FreightQueries.Clearing.cs).
    /// </summary>
    public class TrackEndTrainTests
    {
        const long Yard = 2;
        const float BufferStop = -300f, MapEdge = 300f;
        static readonly float2 YardAt = new float2(BufferStop + 15f, 0f), EdgeAt = new float2(MapEdge - 5f, 0f);
        static readonly long Night = GameCalendar.ToMilliseconds(2027, 4, 14, 3);

        /// <summary>What the track is like near its end.</summary>
        public enum End
        {
            /// <summary>One long piece: the train is within it.</summary>
            Plain,

            /// <summary>The last 50 m are a piece of their own, shorter than the train.</summary>
            ShortPiece,

            /// <summary>The same with points where it ends, which the train stands across.</summary>
            Points,
        }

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

        /// <summary>A single track from a buffer stop, with a terminal 15 m from it, to the map's edge, and one train.</summary>
        sealed class Site
        {
            readonly End m_End;
            readonly float2 m_Stop;
            readonly bool m_DrawnToEnd;
            public readonly RailFreightBook Book = new RailFreightBook();
            public TrafficSim Sim;
            public BusService Service;
            public ulong Tick;

            /// <param name="drawnToEnd">The track was drawn towards the buffer stop, not from it: its lanes come in the other order.</param>
            public Site(End end, float2? stop = null, bool drawnToEnd = false)
            {
                m_End = end;
                m_DrawnToEnd = drawnToEnd;
                m_Stop = stop ?? YardAt;
                Sim = new TrafficSim(Railway());
                Service = new BusService { FreightBook = Book };
                Build();
            }

            OpenSquare.Core.Traffic.TrafficNetwork Railway()
            {
                var input = new NetworkInput();
                string track = RailPresets.DefaultId(RailKind.Commuter, 1, Electrification.Overhead, RailRules.Current);
                int Node(float x, float z)
                {
                    input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, z) });
                    return input.Nodes.Count - 1;
                }

                void Join(int a, int b)
                {
                    if (m_DrawnToEnd) (a, b) = (b, a);
                    input.Segments.Add(new NetworkInput.Segment
                    {
                        Key = (ulong)(input.Segments.Count + 1), Start = a, End = b, Curve = Bezier3.Line(input.Nodes[a].Position, input.Nodes[b].Position), Section = RoadPresets.Get(track),
                    });
                }

                int last = Node(BufferStop, 0f);
                if (m_End != End.Plain)
                {
                    int joint = Node(BufferStop + 50f, 0f);
                    Join(last, joint);
                    if (m_End == End.Points) Join(joint, Node(BufferStop + 250f, 50f));
                    last = joint;
                }

                Join(last, Node(MapEdge, 0f));
                input.ShapeJunctions();
                return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
            }

            void Build()
            {
                var gate = new MapPoint((int)m_Stop.x, 30);
                TerminalModel work = Terminal(1, gate, 210f, Place(LoadingPlaceKind.ContainerPad));
                work.Key = Yard;
                work.Connection = YardConnection.Signalled;
                TerminalTrains trains = TerminalTrains.Of(new AssetCatalog(), new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
                work.Wagons = trains.Classes;
                var yard = new FreightYard { TrainsHeld = 1, SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = 1, Cranes = 1, Gate = gate, Work = work };
                Service.SetFreightYards(new Dictionary<long, FreightYard> { [Yard] = yard });
                Service.SetTerminalTrains(new Dictionary<long, TerminalTrains> { [Yard] = trains });
                int number = FreightRouting.LineOf(work.Number, TerminalServiceKind.Goods);
                var line = new BusLineInput
                {
                    Number = number, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(), VehicleType = trains.Default.Id, Operator = "freight",
                    Depot = (Yard, m_Stop), Buses = 1, Powered = true, Outside = (CoachLinks.EdgeKey(number), EdgeAt), OutsideKm = RailFreight.OutsideKm,
                };
                line.Stops.Add((Yard, m_Stop));
                Service.Rebuild(Sim, new[] { line }, Tick);
                Assert.That(Service.Lines.Count, Is.EqualTo(1), "the train finds its way");
            }

            BusService.Line Line => Service.Lines[0];
            public BusService.Run Train => Line.Runs[0];
            public float Length => Line.ProfileFor(Train).Length;
            public TrafficAgent Agent => Sim.Agents[Train.Agent];

            public void StepUntil(System.Func<bool> done, int minutes, string what)
            {
                for (int i = 0; i < minutes * 60 * SimConstants.TicksPerSecond && !done(); i++)
                {
                    Sim.Step(++Tick);
                    Service.Update(Tick, Night);
                }

                Assert.That(done(), Is.True, what);
            }

            /// <summary>Steps until the train has a new trip, not drawn yet, that leaves the terminal, or the map's edge.</summary>
            public void UntilItSetsOff(bool fromEdge, string what)
            {
                int before = Train.Agent;
                StepUntil(() => Train.Agent >= 0 && Train.Agent != before && !Train.FromDepot && !Agent.Spawned && LaneOf(Agent).Path.DirectionAt(0f).x < 0f == fromEdge, 180, what);
            }

            Lane LaneOf(TrafficAgent agent) => Sim.Network.Lanes[agent.CurrentStep.Traversable];

            /// <summary>Where the train's front is, or will be when it appears.</summary>
            public float FrontX
            {
                get
                {
                    TrafficAgent agent = Agent;
                    Assert.That(Sim.Network.IsTurnTraversable(agent.CurrentStep.Traversable), Is.False, "never on the points");
                    return LaneOf(agent).Path.PointAt(agent.Spawned ? Sim.CurrentDistance(agent) : TrafficSim.PendingAt(agent)).x;
                }
            }

            public void ExpectWholeTrainOnTheTrack(string when) =>
                Assert.That(FrontX - Length, Is.GreaterThanOrEqualTo(BufferStop - 0.5f), $"{when}: the last wagon is not past the buffer stop");

            public void Appears() => StepUntil(() => Agent.Spawned, 1, "it appears");

            /// <summary>The roads are edited: the traffic goes on on a network built anew.</summary>
            public void EditRoads()
            {
                Sim = TrafficSim.Rebuild(Sim, Railway());
                Build();
            }

            /// <summary>Saves the traffic and the trains and goes on with what was loaded.</summary>
            public void SaveAndLoad()
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
                {
                    Sim.WriteState(w);
                    Service.WriteState(w);
                }

                ms.Position = 0;
                Service.FreightBook = null;
                Service.Rebuild(null, new BusLineInput[0], Tick); // the old one hears the traffic no more
                Service = new BusService { FreightBook = Book };
                using (var r = new BinaryReader(ms))
                {
                    Sim = TrafficSim.ReadState(r, Railway());
                    Service.ReadState(r);
                }

                Build();
            }
        }

        [Test]
        public void ATrainSetsOffWithItsWholeLengthOnTheTrack([Values] End end, [Values] bool drawnToEnd)
        {
            var site = new Site(end, null, drawnToEnd);
            Assert.That(site.Length, Is.GreaterThan(60f), "longer than the last piece of track");
            for (int round = 1; round <= 2; round++)
            {
                site.UntilItSetsOff(false, $"departure {round}");
                site.ExpectWholeTrainOnTheTrack($"departure {round}, before it appears");
                Assert.That(site.Agent.Step > 0, Is.EqualTo(end != End.Plain), "past the joint where the last piece is too short");
                Assert.That(site.Sim.Network.Lanes[site.Agent.Route.Steps[0].Traversable].Path.PointAt(0f).x, Is.EqualTo(BufferStop).Within(1f), "its route holds the track under its tail");
                site.Appears();
                site.ExpectWholeTrainOnTheTrack($"departure {round}, as it appears");
            }
        }

        [Test]
        public void ANewTrainStandsWithItsWholeLengthOnTheTrack([Values] End end, [Values] bool drawnToEnd)
        {
            var site = new Site(end, null, drawnToEnd);
            site.StepUntil(() => site.Train.At == 0 && site.Train.Agent < 0, 20, "it is at the terminal");
            Lane lane = site.Sim.Network.Lanes[site.Train.Lane];
            float front = lane.Path.PointAt(site.Train.Distance).x, back = front - lane.Path.DirectionAt(0f).x * site.Length;
            Assert.That(math.min(front, back), Is.GreaterThanOrEqualTo(BufferStop - 0.5f), "as it loads for the first time");
        }

        [Test]
        public void ATrainAcrossThePointsSetsOffTheSameAfterASaveOrAnEdit([Values] bool edit)
        {
            var site = new Site(End.Points);
            site.UntilItSetsOff(false, "it sets off");
            float front = site.FrontX;
            int step = site.Agent.Step;
            Assert.That(step, Is.GreaterThan(0));
            if (edit) site.EditRoads();
            else site.SaveAndLoad();
            Assert.That(site.Agent.Spawned, Is.False);
            Assert.That(site.Agent.Step, Is.EqualTo(step));
            Assert.That(site.FrontX, Is.EqualTo(front).Within(0.01f));
            Lane end = site.Sim.Network.Lanes[site.Agent.Route.Steps[0].Traversable];
            Assert.That(site.Service.BlockHeld(BusService.BlockOf(end)), Is.True, "the track its tail will stand on stays its own");
            site.Appears();
            site.ExpectWholeTrainOnTheTrack(edit ? "after the edit" : "after the save");
        }

        [Test]
        public void ATrainFromBeyondTheMapStillComesInOverItsEdge()
        {
            var site = new Site(End.Plain);
            site.UntilItSetsOff(true, "it comes back from beyond the map");
            Assert.That(MapEdge - site.FrontX, Is.LessThan(site.Length - 1f), "its last wagons are still outside");
        }

        [Test]
        public void ATrainWithTrackBehindItStartsAtItsStop()
        {
            var site = new Site(End.Plain, float2.zero);
            site.UntilItSetsOff(false, "it sets off");
            Assert.That(site.Train.StartAhead, Is.Zero);
            Assert.That(site.FrontX, Is.EqualTo(site.Length * 0.5f).Within(2f), "half its length past the middle of its stop");
        }

        [Test]
        public void NoWildTreesAreDrawnOnATerminal()
        {
            using var world = new World("terminal clearing");
            EntityManager em = world.EntityManager;
            var clearing = new GroundClearing();
            FreightQueries.Clear(em, clearing, 2f);
            Assert.That(clearing.Count, Is.Zero, "no terminal");

            CrossSection rail = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            rail.SpeedLimit = 40f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(em, Bezier3.Line(float3.zero, new float3(600f, 0f, 0f)), rail, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Entity track = RoadNetworkEditor.FindSegment(em, new float3(300f, 0f, 0f), RoadSpec.SnapRadius, out _);
            var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.ContainerPad, Host = LoadingHost.Track, From = 300f, To = 450f, Side = -1, Width = 20f };
            LoadingPlacePlan plan = FreightQueries.Check(em, track, request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            int version = FreightQueries.Version;
            Entity pad = FreightEditor.AddPlace(em, track, plan, 1_000_01, 1_100_01);
            Assert.That(FreightQueries.Version, Is.Not.EqualTo(version), "who draws the trees hears of it");

            var ground = new List<Rect2>();
            FreightQueries.Footprint(em, pad, ground);
            Assert.That(ground, Is.Not.Empty);
            FreightQueries.Clear(em, clearing, 2f);
            foreach (Rect2 r in ground)
            {
                float2 along = new float2(r.Forward.x, r.Forward.y), across = new float2(-along.y, along.x), centre = new float2(r.Centre.x, r.Centre.y);
                foreach (float u in new[] { -1f, 0f, 1f })
                {
                    foreach (float v in new[] { -1f, 0f, 1f })
                    {
                        float2 inside = centre + across * (u * (r.HalfSize.x + 1.5f)) + along * (v * (r.HalfSize.y + 1.5f));
                        Assert.That(clearing.Covers(inside.x, inside.y), Is.True, $"clear at {inside}");
                    }
                }
            }

            Assert.That(clearing.Covers(375f, 60f), Is.False, "trees may stand beside it");
            Assert.That(clearing.Covers(375f, -60f), Is.False, "on either side");
        }
    }
}
