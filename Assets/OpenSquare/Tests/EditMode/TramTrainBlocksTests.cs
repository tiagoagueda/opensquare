using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using Lane = OpenSquare.Core.Traffic.Lane;
using LaneKind = OpenSquare.Core.Traffic.LaneKind;
using SimConstants = OpenSquare.Core.SimConstants;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;

namespace OpenSquare.Tests
{
    /// <summary>A train and a tram-train on one line (#1278): the tram-train holds the railway's blocks as a train does, and gives them up in the street.</summary>
    public class TramTrainBlocksTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        [SetUp]
        public void SetUp()
        {
            using ModPackage package = ModPackage.Open(PackFolder("core.vehicles-trams"));
            TransitVehicleCatalog.Refresh(AssetCatalog.Build(new[] { package }));
        }

        [TearDown]
        public void TearDown() => TransitVehicleCatalog.Refresh(null);

        static string PackFolder(string pack)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", pack);
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail($"{pack} not found");
            return null;
        }

        /// <summary>
        /// Double tram track from x = -400 to 0, where it ends at a single-track commuter railway that comes from
        /// (-400, -70) and goes on to x = 600.
        /// </summary>
        static TrafficNetwork SharedLine()
        {
            CrossSection railway = RoadPresets.Get(RailPresets.IdOf(RailKind.Commuter, 1, Electrification.Overhead, PowerSystem.Ac15kV16Hz7, "standard"));
            Assert.That(railway, Is.Not.Null, "a 15 kV commuter track");
            CrossSection tram = RoadPresets.Get(RoadPresets.TramTrack);
            float3[] at = { new float3(0, 0, 0), new float3(-400, 0, 0), new float3(-400, 0, -70), new float3(600, 0, 0) };
            (int a, int b, CrossSection section)[] segments = { (1, 0, tram), (2, 0, railway), (0, 3, railway) };
            var input = new NetworkInput();
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < segments.Length; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = segments[i].a, End = segments[i].b,
                    Curve = Bezier3.Line(at[segments[i].a], at[segments[i].b]), Section = segments[i].section,
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        static BusLineInput Line(int number, string vehicle, float2 depot, float2 home, float2 shared)
        {
            var line = new BusLineInput
            {
                Number = number, Shape = LineShape.TwoWay, Timetable = Timetable.Every(120), VehicleType = vehicle,
                Depot = (number * 10, depot), Buses = 1, Powered = true,
            };
            line.Stops.Add((number * 10 + 1, home));
            line.Stops.Add((number * 10 + 2, shared));
            return line;
        }

        static BusLineInput Train() => Line(1, "commuter.emu4", new float2(-370, -60), new float2(-250, -38), new float2(400, 6));

        static BusLineInput TramTrain() => Line(2, "tram-train", new float2(-340, 4), new float2(-280, 4), new float2(300, 6));

        /// <summary>The main-line lanes under a run's vehicle: the lane its front is on and those its length still covers.</summary>
        static List<int> RailUnder(TrafficSim sim, BusService.Run run)
        {
            var lanes = new List<int>();
            TrafficNetwork network = sim.Network;
            TrafficAgent agent = run.Agent >= 0 ? sim.Agents[run.Agent] : null;
            if (agent == null || agent.Finished)
            {
                if (run.Lane >= 0) lanes.Add(run.Lane);
            }
            else if (agent.Spawned)
            {
                float along = sim.CurrentDistance(agent);
                lanes.Add(agent.CurrentStep.Traversable);
                for (int i = agent.Step - 1; i >= 0 && along < agent.Profile.Length; i--)
                {
                    lanes.Add(agent.Route.Steps[i].Traversable);
                    along += network.LengthOf(agent.Route.Steps[i].Traversable);
                }
            }

            return lanes.Where(l => !network.IsTurnTraversable(l) && TrafficSim.IsMainLine(network.Lanes[l])).ToList();
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ATrainAndATramTrainTakeTurnsOnOneTrack()
        {
            TrafficNetwork network = SharedLine();
            Assert.That(network.Turns.Any(t => network.Lanes[t.FromLane].Kind == LaneKind.Tram && TrafficSim.IsMainLine(network.Lanes[t.ToLane])), Is.True, "the street track runs on into the railway");
            var sim = new TrafficSim(network);
            BusLineInput[] lines = { Train(), TramTrain() };
            foreach (BusLineInput line in lines)
            {
                Assert.That(BusService.Reachable(sim, line, out long from, out long to), Is.True, $"line {line.Number} is cut from {from} to {to}");
            }

            var service = new BusService();
            service.Rebuild(sim, lines, 0);
            BusService.Run train = service.Lines[0].Runs[0], tram = service.Lines[1].Runs[0];
            bool tramOnRailway = false, tramHeld = false, freeInTheStreet = false;
            int trainCalls = 0, tramCalls = 0, trainAt = -1, tramAt = -1;
            ulong tick = 0;
            for (int i = 0; i < 90 * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
                service.Update(tick, Noon);

                List<int> underTram = RailUnder(sim, tram), underTrain = RailUnder(sim, train);
                foreach (int lane in underTram)
                {
                    long block = BusService.BlockOf(network.Lanes[lane]);
                    Assert.That(tram.Blocks, Has.Member(block), $"tick {tick}: the tram-train holds the track it is on");
                    Assert.That(service.BlockHeld(block, tram), Is.False, $"tick {tick}: and nobody else does");
                }

                var shared = underTrain.Select(l => BusService.BlockOf(network.Lanes[l])).Intersect(underTram.Select(l => BusService.BlockOf(network.Lanes[l])));
                Assert.That(shared, Is.Empty, $"tick {tick}: never both on one stretch of track");

                bool been = tramOnRailway;
                tramOnRailway |= underTram.Count > 0;
                tramHeld |= tram.Agent >= 0 && sim.VehicleHeldAt(tram.Agent) >= 0 && tram.WaitingSince != BusService.NotWaiting;
                freeInTheStreet |= been && tram.Agent < 0 && tram.At == 0 && tram.Blocks.Count == 0;
                if (train.Agent < 0 && train.At != trainAt) { trainAt = train.At; trainCalls++; }
                if (tram.Agent < 0 && tram.At != tramAt) { tramAt = tram.At; tramCalls++; }
            }

            Assert.That(service.Stats.NoRoute, Is.Zero);
            Assert.That(service.Stats.Lost, Is.Zero);
            Assert.That(tramOnRailway, Is.True, "the tram-train ran on the railway");
            Assert.That(tramHeld, Is.True, "and waited in the street for the train at least once");
            Assert.That(freeInTheStreet, Is.True, "back in the street it holds no track");
            Assert.That(trainCalls, Is.GreaterThanOrEqualTo(4), "the train keeps running");
            Assert.That(tramCalls, Is.GreaterThanOrEqualTo(5), "so does the tram-train");
        }

        [Test]
        public void ATramTrainOnTheRailwayKeepsItsTrackWhenTheLinesAreBuiltAgain()
        {
            TrafficNetwork network = SharedLine();
            var sim = new TrafficSim(network);
            BusLineInput[] lines = { TramTrain() };
            var service = new BusService();
            service.Rebuild(sim, lines, 0);
            ulong tick = 0;
            bool rebuiltRunning = false, rebuiltWaiting = false;
            for (int i = 0; i < 20 * 60 * SimConstants.TicksPerSecond && !(rebuiltRunning && rebuiltWaiting); i++)
            {
                sim.Step(++tick);
                service.Update(tick, Noon);
                BusService.Run tram = service.Lines[0].Runs[0];
                bool running = tram.Agent >= 0 && RailUnder(sim, tram).Count > 0;
                bool coming = tram.Agent >= 0 && sim.VehicleHeldAt(tram.Agent) >= 0;
                if (!(running && !rebuiltRunning) && !(coming && !rebuiltWaiting)) continue;

                int agent = tram.Agent, heldAt = sim.VehicleHeldAt(agent);
                service.Rebuild(sim, new[] { TramTrain() }, tick);
                tram = service.Lines[0].Runs[0];
                Assert.That(tram.Agent, Is.EqualTo(agent), "the same tram goes on");
                Assert.That(sim.VehicleHeldAt(agent), Is.EqualTo(heldAt), "held where it was, or not");
                foreach (int lane in RailUnder(sim, tram))
                {
                    Assert.That(tram.Blocks, Has.Member(BusService.BlockOf(network.Lanes[lane])), "the track under it is its own");
                }

                rebuiltRunning |= running;
                rebuiltWaiting |= coming;
            }

            Assert.That(rebuiltRunning && rebuiltWaiting, Is.True, "built again with the tram in the street before the railway, and on it");
        }
    }
}
