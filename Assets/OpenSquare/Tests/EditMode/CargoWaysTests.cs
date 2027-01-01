using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using static OpenSquare.Tests.FreightFixtures;
using LaneKind = OpenSquare.Core.Traffic.LaneKind;
using Polyline = OpenSquare.Core.Traffic.Polyline;

namespace OpenSquare.Tests
{
    /// <summary>Goods along their train's track for the goods lens (#2130): a single track's two lanes are both on its road, whichever way it was drawn.</summary>
    public class CargoWaysTests
    {
        const long Yard = 2, Kg = 25_000;

        /// <summary>The track's nodes from the yard to the map's edge, metres east.</summary>
        static readonly float[] Nodes = { -300f, -100f, 100f, 300f };
        static readonly float2 YardAt = new float2(-285f, 0f), EdgeAt = new float2(295f, 0f);

        [SetUp]
        public void SetUp()
        {
            SignallingCosts.Current = null;
            FreightPlaceRules.Set(AllKinds());
        }

        [TearDown]
        public void TearDown() => ResetRules();

        /// <summary>A single track of three pieces, drawn from the yard to the edge or the other way.</summary>
        static (LaneNetwork lanes, TrafficNetworkAdapter.Result traffic) Track(bool drawnToYard)
        {
            var input = new NetworkInput();
            foreach (float x in Nodes) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            CrossSection single = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 1, Electrification.Overhead, RailRules.Current));
            for (int i = 0; i + 1 < Nodes.Length; i++)
            {
                int a = drawnToYard ? i + 1 : i, b = drawnToYard ? i : i + 1;
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = a, End = b, Curve = Bezier3.Line(input.Nodes[a].Position, input.Nodes[b].Position), Section = single });
            }

            input.ShapeJunctions();
            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            return (lanes, TrafficNetworkAdapter.Build(lanes));
        }

        /// <summary>The ways of the freight service between the yard and the map's edge.</summary>
        static List<Route> ServiceWay(OpenSquare.Core.Traffic.TrafficNetwork network)
        {
            var gate = new MapPoint((int)YardAt.x, 30);
            TerminalModel work = Terminal(1, gate, 210f, Place(LoadingPlaceKind.ContainerPad));
            work.Key = Yard;
            work.Connection = YardConnection.Signalled;
            TerminalTrains trains = TerminalTrains.Of(new AssetCatalog(), new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
            work.Wagons = trains.Classes;
            var yard = new FreightYard { TrainsHeld = 1, SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = 1, Cranes = 1, Gate = gate, Work = work };
            var services = new BusService { FreightBook = new RailFreightBook() };
            services.SetFreightYards(new Dictionary<long, FreightYard> { [Yard] = yard });
            services.SetTerminalTrains(new Dictionary<long, TerminalTrains> { [Yard] = trains });
            int number = FreightRouting.LineOf(work.Number, TerminalServiceKind.Goods);
            var line = new BusLineInput
            {
                Number = number, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(), VehicleType = trains.Default.Id, Operator = "freight",
                Depot = (Yard, YardAt), Buses = 1, Powered = true, Outside = (CoachLinks.EdgeKey(number), EdgeAt), OutsideKm = RailFreight.OutsideKm,
            };
            line.Stops.Add((Yard, YardAt));
            var sim = new TrafficSim(network);
            services.Rebuild(sim, new[] { line }, 0);
            var ways = new List<Route>();
            Pathfinder finder = null;
            Assert.That(services.TryFreightWay(CargoWays.Finder(sim, ref finder), number, ways), Is.True, "the track joins the yard and the edge");
            return ways;
        }

        [Test]
        public void BothLanesOfASingleTrackAreOnItsSegment([Values] bool drawnToYard)
        {
            (LaneNetwork lanes, TrafficNetworkAdapter.Result traffic) = Track(drawnToYard);
            int[] segments = traffic.Segments(lanes);
            Assert.That(segments.Length, Is.EqualTo(traffic.Network.Lanes.Count));
            var of = new List<int>();
            foreach (OpenSquare.Core.Traffic.Lane lane in traffic.Network.Lanes.Where(l => l.Kind == LaneKind.Rail))
            {
                float middle = lane.Path.PointAt(lane.Length * 0.5f).x;
                Assert.That(segments[lane.Id], Is.EqualTo(middle < -100f ? 0 : middle < 100f ? 1 : 2), $"lane {lane.Id} at x = {middle:0}");
                of.Add(segments[lane.Id]);
            }

            Assert.That(of, Is.EquivalentTo(new[] { 0, 0, 1, 1, 2, 2 }), "a lane each way on each piece");
        }

        [Test]
        public void ALaneThatCameWithNoRoadIsOnNone()
        {
            (LaneNetwork lanes, TrafficNetworkAdapter.Result traffic) = Track(false);
            traffic.RoadLane = traffic.RoadLane.Take(2).ToArray(); // a street lift's lanes come after the roads' and have no entry
            Assert.That(traffic.Segments(lanes).Skip(2), Is.All.EqualTo(-1));
        }

        [Test]
        public void AFreightTrainsGoodsAreOnEveryPieceOfItsTrack([Values] bool drawnToYard)
        {
            (LaneNetwork lanes, TrafficNetworkAdapter.Result traffic) = Track(drawnToYard);
            int[] segments = traffic.Segments(lanes);
            float Along(int lane, int way, float metres)
            {
                Polyline path = traffic.Network.PathOf(lane);
                return (path.PointAt(math.clamp(metres, 0f, path.Length)).x - Nodes[way]) / (Nodes[way + 1] - Nodes[way]);
            }

            var bands = new CargoBands();
            bool drawn = false;
            foreach (Route route in ServiceWay(traffic.Network)) drawn |= CargoWays.Add(bands, traffic.Network, route, TransportMode.Rail, Kg, l => segments[l], Along);
            Assert.That(drawn, Is.True);
            List<CargoStretch> stretches = bands.Stretches();
            Assert.That(stretches.Select(s => s.Way), Is.EqualTo(new[] { 0, 1, 2 }), "one band on each piece");
            Assert.That(stretches.Select(s => s.MassKg), Is.All.EqualTo(Kg), "with everything the train carries");
            Assert.That(stretches[0].From, Is.InRange(0.01f, 0.9f), "from where the front of the train at the yard stands (#1749)");
            Assert.That(stretches[1], Is.EqualTo(new CargoStretch(1, TransportMode.Rail, 0f, 1f, Kg)), "over the whole of the middle one");
            Assert.That(stretches[2].To, Is.GreaterThan(0.9f), "to the map's edge");
        }

        [Test]
        public void ARouteOnNoKnownRoadIsNotDrawnAndSaysSo()
        {
            TrafficNetworkAdapter.Result traffic = Track(false).traffic;
            var bands = new CargoBands();
            foreach (Route route in ServiceWay(traffic.Network))
            {
                Assert.That(CargoWays.Add(bands, traffic.Network, route, TransportMode.Rail, Kg, _ => -1, (lane, way, metres) => 0f), Is.False, "its goods get a dashed line");
            }

            Assert.That(bands.Stretches(), Is.Empty);
        }
    }
}
