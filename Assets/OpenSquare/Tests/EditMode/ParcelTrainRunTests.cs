using System.Collections.Generic;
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
    /// Parcel trains on the running line (#1363, BusService.Freight.cs): they stand at their platform only while they are
    /// worked, for passenger trains use its track, and wait for their turn beyond the map.
    /// </summary>
    public class ParcelTrainRunTests
    {
        const long Platform = 2;
        const int Headway = 1_800;

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static TrafficSim Railway()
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
            return new TrafficSim(TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network);
        }

        [Test]
        public void ParcelTrainsWaitForTheirTurnBeyondTheMapNotAtThePlatform()
        {
            TrafficSim sim = Railway();
            var gate = new MapPoint(-150, 30);
            TerminalModel work = Terminal(1, gate, 120f, Place(LoadingPlaceKind.ParcelPlatform, 4));
            work.Key = Platform;
            work.Parcels = true;
            TerminalTrains trains = TerminalTrains.Of(new AssetCatalog(), new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
            int number = FreightRouting.LineOf(work.Number, TerminalServiceKind.Parcels);
            var service = new BusService { FreightBook = new RailFreightBook() };
            service.SetFreightYards(new Dictionary<long, FreightYard> { [Platform] = new FreightYard { TrainsHeld = 0, LorryGates = 1, Gate = gate, Work = work } });
            service.SetTerminalTrains(new Dictionary<long, TerminalTrains> { [Platform] = trains });
            var line = new BusLineInput
            {
                Number = number, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(Headway), VehicleType = trains.Default.Id, Operator = "freight", Service = TerminalServiceKind.Parcels,
                Depot = (Platform, new float2(-150, 6)), Buses = 2, Powered = true, Outside = (CoachLinks.EdgeKey(number), new float2(295, 6)), OutsideKm = RailFreight.OutsideKm,
            };
            line.Stops.Add((Platform, new float2(-150, 6)));
            service.Rebuild(sim, new[] { line }, 0);

            const ulong second = (ulong)SimConstants.TicksPerSecond;
            long night = GameCalendar.ToMilliseconds(2027, 4, 14, 3);
            BusService.Line run = service.Lines[0];
            var since = new ulong[2];
            var left = new List<ulong>();
            var before = new int[] { -1, -1 };
            for (ulong tick = 1; tick < 4 * 3_600 * second && left.Count < 2; tick++)
            {
                sim.Step(tick);
                service.Update(tick, night);
                for (int i = 0; i < 2; i++)
                {
                    BusService.Run train = run.Runs[i];
                    int stands = train.Agent < 0 ? train.At : -1;
                    if (stands != before[i])
                    {
                        if (before[i] == run.OutsideIndex) left.Add(tick);
                        since[i] = tick;
                    }

                    before[i] = stands;
                    if (stands == 0) Assert.That(tick - since[i], Is.LessThan(10 * 60 * second), $"train {i} keeps the platform's track, tick {tick}");
                }
            }

            Assert.That(left.Count, Is.EqualTo(2), "both came back into town");
            Assert.That(left[1] - left[0], Is.GreaterThanOrEqualTo(Headway * second - second), "a headway apart");
        }
    }
}
