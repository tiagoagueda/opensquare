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
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Trams and tram-trains in service (#1332): every tram of a line takes its turn at the terminus however
    /// fast the calendar goes; and where one stands, what its tail is on, and what it asks for next (#1309 to
    /// #1313). The lines are short hand-built ones, run on the traffic.
    /// </summary>
    public class TramRunningTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        static string Railway(RailKind kind) => kind == RailKind.LightRail
            ? RailPresets.DefaultId(kind, 1, Electrification.Overhead, RailRules.Current)
            : RailPresets.IdOf(kind, 1, Electrification.Overhead, PowerSystem.Ac15kV16Hz7, "standard");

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

        static TrafficNetwork Build(float3[] at, params (int a, int b, string preset)[] segments)
        {
            var input = new NetworkInput();
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < segments.Length; i++)
            {
                CrossSection section = RoadPresets.Get(segments[i].preset);
                Assert.That(section, Is.Not.Null, segments[i].preset);
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = segments[i].a, End = segments[i].b,
                    Curve = Bezier3.Line(at[segments[i].a], at[segments[i].b]), Section = section,
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>One line along x, each piece from the end of the one before.</summary>
        static TrafficNetwork Along(float from, params (float to, string preset)[] pieces)
        {
            var at = new List<float3> { new float3(from, 0, 0) };
            at.AddRange(pieces.Select(p => new float3(p.to, 0, 0)));
            return Build(at.ToArray(), pieces.Select((p, i) => (i, i + 1, p.preset)).ToArray());
        }

        /// <summary>Double tram track from x = -400 to 0, where it ends at a single-track railway from (-400, -70) that goes on to x = 600.</summary>
        static TrafficNetwork SharedLine() => Build(
            new[] { new float3(0, 0, 0), new float3(-400, 0, 0), new float3(-400, 0, -70), new float3(600, 0, 0) },
            (1, 0, RoadPresets.TramTrack), (2, 0, Railway(RailKind.Commuter)), (0, 3, Railway(RailKind.Commuter)));

        static BusLineInput Line(int number, string vehicle, int vehicles, int every, float2 depot, params float2[] stops)
        {
            var line = new BusLineInput
            {
                Number = number, Shape = LineShape.TwoWay, Timetable = Timetable.Every(every), VehicleType = vehicle,
                Depot = (number * 100, depot), Buses = vehicles, Powered = true,
            };
            for (int i = 0; i < stops.Length; i++) line.Stops.Add((number * 100 + 1 + i, stops[i]));
            return line;
        }

        static BusLineInput Train() => Line(1, "commuter.emu4", 1, 120, new float2(-370, -60), new float2(-250, -38), new float2(400, 6));

        static BusService Started(TrafficSim sim, params BusLineInput[] lines)
        {
            foreach (BusLineInput line in lines)
            {
                Assert.That(BusService.Reachable(sim, line, out long from, out long to), Is.True, $"line {line.Number} is cut from {from} to {to}");
            }

            var service = new BusService();
            service.Rebuild(sim, lines, sim.Tick);
            return service;
        }

        static void Step(TrafficSim sim, BusService service)
        {
            sim.Step(sim.Tick + 1);
            service.Update(sim.Tick, Noon);
        }

        static void RunUntil(TrafficSim sim, BusService service, int seconds, System.Func<bool> done, string what)
        {
            for (int i = 0; i < seconds * SimConstants.TicksPerSecond; i++)
            {
                if (done()) return;
                Step(sim, service);
            }

            Assert.Fail($"not within {seconds} s: {what}");
        }

        /// <summary>The same game saved and opened again.</summary>
        static (TrafficSim sim, BusService service) Reload(TrafficSim sim, BusService service, TrafficNetwork network, params BusLineInput[] lines)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                sim.WriteState(w);
                service.WriteState(w);
            }

            stream.Position = 0;
            using var r = new BinaryReader(stream);
            TrafficSim loaded = TrafficSim.ReadState(r, network);
            var loadedService = new BusService();
            loadedService.Rebuild(loaded, lines, loaded.Tick);
            loadedService.ReadState(r);
            return (loaded, loadedService);
        }

        /// <summary>The railway block under <paramref name="x"/> on the way east.</summary>
        static long BlockAt(TrafficNetwork network, float x) => network.Lanes
            .Where(l => l.Kind == LaneKind.Rail && l.Path.Start.x <= x && l.Path.End.x >= x)
            .Select(BusService.BlockOf).First();

        // ---------------------------------------------------------------- departures (#1332)

        /// <summary>
        /// The line the fault was seen on: double and single track by turns, three trams, the timetable a new line
        /// gets, at a new game's pace, where a day passes in two minutes. Two of the three never left their first
        /// terminus: the headway of the hour they asked in, a night's or a Sunday's, held them for days, and the
        /// tram that came back took their turn.
        /// </summary>
        [TestCase(24000, 2400)]
        [TestCase(800, 5400)]
        public void EveryTramOfALineTakesItsTurnHoweverFastTheCalendar(int msPerTick, int seconds)
        {
            var sim = new TrafficSim(Along(350f, (850f, RoadPresets.TramAvenue), (1010f, RoadPresets.TramSingleTrack), (1150f, RoadPresets.TramTrack),
                (1310f, RoadPresets.TramSingleTrack), (1390f, RoadPresets.TramTrack)));
            BusLineInput line = Line(1, "tram.lowfloor", 3, 600, new float2(430, -14),
                new float2(510, 0), new float2(590, 0), new float2(670, -4), new float2(750, -5), new float2(1080, -5), new float2(1360, -5));
            line.Timetable = Timetable.UrbanDefault();
            BusService service = Started(sim, line);
            BusService.Line trams = service.Lines[0];
            int far = line.Stops.Count - 1;
            var reachedFar = new int[3];
            var order = new List<int>(); // who left the first terminus, in turn
            var at = new[] { -1, -1, -1 };
            var moving = new bool[3];
            long start = GameCalendar.ToMilliseconds(2026, 1, 1, 8);
            for (int i = 0; i < seconds * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                service.Update(sim.Tick, start + (long)sim.Tick * msPerTick);
                for (int r = 0; r < 3; r++)
                {
                    BusService.Run run = trams.Runs[r];
                    if (run.Agent < 0 && run.At == far && at[r] != far) reachedFar[r]++;
                    if (run.Agent >= 0 && !moving[r] && run.At == 0 && !run.FromDepot) order.Add(r);
                    at[r] = run.At;
                    moving[r] = run.Agent >= 0;
                }
            }

            Assert.That(service.Stats.NoRoute, Is.Zero);
            Assert.That(service.Stats.Lost, Is.Zero);
            string runs = $"left in the order {string.Join(" ", order)}, reached the far end {string.Join(" ", reachedFar)} times";
            Assert.That(order.Take(3), Is.EqualTo(new[] { 0, 1, 2 }), "first come, first to leave: " + runs);
            Assert.That(reachedFar, Has.None.EqualTo(0), runs);
            Assert.That(trams.CallsSoFar, Is.EqualTo(service.Stats.StopCalls), "counted on past midnight");
        }

        [Test]
        public void ATramOnItsWayDoesNotWaitAtEveryStopForThoseStandingAtTheTerminus()
        {
            var sim = new TrafficSim(Along(0f, (900f, RoadPresets.TramTrack)));
            BusService service = Started(sim, Line(1, "tram.lowfloor", 3, 600, new float2(30, -8), new float2(100, -5), new float2(350, -5), new float2(600, -5), new float2(850, -5)));
            float longest = 0f;
            for (int i = 0; i < 40 * 60 * SimConstants.TicksPerSecond; i++)
            {
                Step(sim, service);
                foreach (BusService.Run run in service.Lines[0].Runs)
                {
                    if (run.Agent >= 0 || run.At < 0 || service.Lines[0].IsTerminus(run.At)) continue;
                    longest = math.max(longest, ((float)run.ReadyTick - run.ArrivedTick) / SimConstants.TicksPerSecond);
                }
            }

            Assert.That(longest, Is.GreaterThan(0f), "trams called on the way");
            Assert.That(longest, Is.LessThan(20f), "and stood only for their passengers");
        }

        /// <summary>A terminus just past single track: a tram that has stopped there keeps the single track for its tail, and leaves again on the other track. It must not wait for itself.</summary>
        [Test]
        public void ATramThatTurnsBackJustPastSingleTrackDoesNotWaitForItself()
        {
            TrafficNetwork network = Along(-500f, (0f, RoadPresets.TramTrack), (200f, RoadPresets.TramSingleTrack), (223f, RoadPresets.TramTrack));
            var sim = new TrafficSim(network);
            // The stop is at the end of the track, so the 30 m tram cannot go on to stand centred on it (#1322): its tail is on the single track.
            BusService service = Started(sim, Line(1, "tram.lowfloor", 1, 60, new float2(-480, -8), new float2(-400, -5), new float2(221.4f, -8)));
            BusService.Run run = service.Lines[0].Runs[0];
            bool kept = false;
            int longest = 0, waited = 0;
            for (int i = 0; i < 25 * 60 * SimConstants.TicksPerSecond; i++)
            {
                Step(sim, service);
                kept |= run.Agent < 0 && run.At == 1 && run.CameBy >= 0 && sim.TramBlocks.Holds(0, run.CameBy);
                bool held = run.Agent >= 0 && sim.Agents[run.Agent].Waiting == WaitReason.Barrier;
                waited = held ? waited + 1 : 0;
                longest = math.max(longest, waited);
            }

            Assert.That(kept, Is.True, "standing there, it keeps the single track");
            Assert.That(longest, Is.LessThan(10 * SimConstants.TicksPerSecond), "nothing else is on the line to wait for");
            Assert.That(service.Stats.StopCalls, Is.GreaterThanOrEqualTo(6));
        }

        /// <summary>A train due at its terminus with the line ahead taken: it goes as soon as the line is free, and its departure counts once (#1312).</summary>
        [Test]
        public void ATrainHeldAtItsTerminusLeavesWhenTheLineIsFreeAndCountsOnce()
        {
            var sim = new TrafficSim(SharedLine());
            // Two tram-trains keep the single track busy, so the train finds it taken whatever its running times: with one,
            // whether they meet hung on a few seconds (the train's tail keeping to the junction's speed, #1002, put them apart).
            BusService service = Started(sim, Train(), Line(2, "tram-train", 2, 60, new float2(-340, 4), new float2(-280, 4), new float2(300, 6)));
            BusService.Line line = service.Lines[0];
            BusService.Run train = line.Runs[0];
            int left = 0, held = 0;
            bool moving = false;
            for (int i = 0; i < 90 * 60 * SimConstants.TicksPerSecond; i++)
            {
                Step(sim, service);
                bool now = train.Agent >= 0;
                if (now && !moving && !train.FromDepot && line.IsTerminus(train.At)) left++;
                moving = now;
                if (now || train.At < 0 || train.WaitingSince == BusService.NotWaiting) continue;
                held++;
                Assert.That(train.ReadyTick, Is.LessThanOrEqualTo(sim.Tick + (ulong)BusService.BlockWaitTicks), "it asks again shortly, not a headway later");
            }

            Assert.That(held, Is.GreaterThan(0), "the train was held at its terminus for the tram-train");
            Assert.That(left, Is.GreaterThanOrEqualTo(4));
            Assert.That(service.Book.Line(1).Departures.Sum(), Is.EqualTo(left), "one departure for each time it left");
        }

        // ---------------------------------------------------------------- road edits under way (#1309)

        [Test]
        public void ATrainBetweenStopsKeepsItsPlatformWhenTheRoadsChange()
        {
            var sim = new TrafficSim(SharedLine());
            BusService service = Started(sim, Train());
            RunUntil(sim, service, 1200, () =>
            {
                BusService.Run r = service.Lines[0].Runs[0];
                return r.At == 0 && r.Agent >= 0 && sim.Agents[r.Agent].Spawned && sim.CurrentDistance(sim.Agents[r.Agent]) > 10f;
            }, "the train on its way to the far station");

            TrafficSim edited = TrafficSim.Rebuild(sim, SharedLine());
            service.Rebuild(edited, new[] { Train() }, edited.Tick);
            BusService.Run run = service.Lines[0].Runs[0];
            Assert.That(run.Agent, Is.GreaterThanOrEqualTo(0), "still on its way");
            TrafficAgent agent = edited.Agents[run.Agent];
            Assert.That(run.NextLane, Is.EqualTo(agent.EndLane), "it knows where it is going");
            Assert.That(run.NextDistance, Is.EqualTo(agent.EndDistance));
            long platform = BusService.BlockOf(edited.Network.Lanes[run.NextLane]);
            for (int i = 0; i < 600 * SimConstants.TicksPerSecond && run.Agent >= 0; i++)
            {
                Assert.That(run.Blocks, Has.Member(platform), "its platform stays its own");
                Step(edited, service);
            }

            Assert.That(run.At, Is.EqualTo(1), "and it pulls in there");
            Assert.That(service.Stats.Lost, Is.Zero);
        }

        [Test]
        public void AGameSavedWithTheEndOfALegForgottenFindsItAgain()
        {
            var sim = new TrafficSim(SharedLine());
            BusService service = Started(sim, Train());
            RunUntil(sim, service, 1200, () => service.Lines[0].Runs[0].At == 0 && service.Lines[0].Runs[0].Agent >= 0, "the train on its way");
            service.Lines[0].Runs[0].NextLane = -1; // as a road edit left it before #1309
            (TrafficSim loaded, BusService trains) = Reload(sim, service, SharedLine(), Train());
            BusService.Run run = trains.Lines[0].Runs[0];
            Assert.That(run.NextLane, Is.EqualTo(loaded.Agents[run.Agent].EndLane));
        }

        // ---------------------------------------------------------------- a stop in single track (#1310)

        /// <summary>
        /// Double tram track, then single tram track with a stop in it, then a single-track railway whose far end has
        /// one platform. Three tram-trains meet there: the one that goes out may stop in the single track only with the
        /// railway beyond it, or two stand for good.
        /// </summary>
        [Test]
        [Category(TestCategories.Slow)]
        public void TramTrainsPassAStopInSingleTrackBeforeASingleTrackRailway()
        {
            var sim = new TrafficSim(Along(-700f, (-300f, RoadPresets.TramTrack), (0f, RoadPresets.TramSingleTrack), (600f, Railway(RailKind.Commuter))));
            BusService service = Started(sim, Line(1, "tram-train", 3, 120, new float2(-680, -8), new float2(-550, -5), new float2(-120, -4), new float2(450, -6)));
            var reached = new int[3];
            var at = new[] { -1, -1, -1 };
            for (int i = 0; i < 90 * 60 * SimConstants.TicksPerSecond; i++)
            {
                Step(sim, service);
                for (int r = 0; r < 3; r++)
                {
                    BusService.Run run = service.Lines[0].Runs[r];
                    if (run.Agent < 0 && run.At == 2 && at[r] != 2) reached[r]++;
                    at[r] = run.At;
                }
            }

            Assert.That(service.Stats.NoRoute, Is.Zero);
            Assert.That(service.Stats.Lost, Is.Zero);
            Assert.That(reached.Min(), Is.GreaterThanOrEqualTo(2), $"all keep reaching the far end: {string.Join(" ", reached)} times");
        }

        // ---------------------------------------------------------------- a stop beside two kinds of track (#1345)

        /// <summary>A tram-train line with a street stop at (-250, -12) and one at (250, -12): 8 m from a railway along z = -20.</summary>
        static BusLineInput BesideARailway(float2 depot)
        {
            BusLineInput line = Line(1, "tram-train", 1, 120, depot, new float2(-250, -12), new float2(250, -12));
            foreach ((long key, float2 _) in line.Stops) line.Levels[key] = (0f, false);
            return line;
        }

        static readonly float3[] StreetAndRailway =
        {
            new float3(-400, 0, 0), new float3(400, 0, 0), new float3(-400, 0, -20), new float3(400, 0, -20), new float3(150, 0, 0), new float3(350, 0, 0),
        };

        [Test]
        public void AStreetStopIsServedOnItsTramTrackNotOnTheRailwayBesideIt()
        {
            var sim = new TrafficSim(Build(StreetAndRailway.Take(4).ToArray(), (0, 1, RoadPresets.TramTrack), (2, 3, Railway(RailKind.Commuter))));
            BusService service = Started(sim, BesideARailway(new float2(-370, 4)));
            foreach (var stop in service.Lines[0].Round)
            {
                Assert.That(stop.Candidates, Is.Not.Empty);
                foreach ((int lane, float _) in stop.Candidates) Assert.That(sim.Network.Lanes[lane].Kind, Is.EqualTo(LaneKind.Tram), "beside the stop's own track, though the railway is nearer");
            }
        }

        [Test]
        public void ALineThatCountsOnTheRailwayBesideAStreetStopKeepsRunning()
        {
            // The tram track at the far stop leads nowhere: a line of an older game got there on the railway.
            var sim = new TrafficSim(Build(StreetAndRailway, (2, 3, Railway(RailKind.Commuter)), (4, 5, RoadPresets.TramTrack)));
            BusLineInput line = BesideARailway(new float2(-370, -24));
            Assert.That(BusService.Reachable(sim, line, out _, out _), Is.False, "a new line is not laid out so");
            var service = new BusService();
            service.Rebuild(sim, new[] { line }, sim.Tick);
            Assert.That(service.Lines[0].CutLeg, Is.Null, "the line there is runs on");
            Assert.That(service.Lines[0].Round[1].Candidates.Exists(c => sim.Network.Lanes[c.lane].Kind == LaneKind.Rail), Is.True);
        }

        // ---------------------------------------------------------------- the track under the tail (#1311)

        /// <summary>A stop in the street just past the railway: the tram-train's tail is still on the railway as it stands.</summary>
        [Test]
        public void ATramTrainThatStopsJustPastTheRailwayKeepsTheTrackUnderItsTail()
        {
            TrafficNetwork Track() => Along(-400f, (-150f, RoadPresets.TramTrack), (-30f, RoadPresets.TramSingleTrack), (0f, RoadPresets.TramSingleTrack), (600f, Railway(RailKind.Commuter)));
            // The street is in two pieces that meet at the stop, so the tram-train does not go on to stand centred on it (#1322).
            // Just out of a stop's reach of the railway (30 m), or it would stop on that; the last half metre of the 30 m tram is on it.
            BusLineInput Home() => Line(2, "tram-train", 1, 120, new float2(-380, -8), new float2(-29.5f, 6), new float2(300, 6));
            var sim = new TrafficSim(Track());
            BusService service = Started(sim, Home());
            BusService.Run Tram() => service.Lines[0].Runs[0];
            RunUntil(sim, service, 1800, () => Tram().At == 1 && Tram().Agent < 0, "the tram-train at the far end");
            RunUntil(sim, service, 1800, () => Tram().At == 0 && Tram().Agent < 0, "the tram-train back in the street");

            long railway = BlockAt(sim.Network, 300f);
            Assert.That(Tram().Blocks, Has.Member(railway), "its tail stands on the railway");

            (TrafficSim _, BusService loaded) = Reload(sim, service, Track(), Home());
            Assert.That(loaded.Lines[0].Runs[0].Blocks, Has.Member(railway), "also in a saved game");
            Assert.That(loaded.Lines[0].Runs[0].Tail, Is.EqualTo(Tram().Tail));
            Assert.That(Tram().Tail.Select(x => x.block), Has.Member(railway));

            TrafficSim edited = TrafficSim.Rebuild(sim, Track());
            service.Rebuild(edited, new[] { Home() }, edited.Tick);
            Assert.That(Tram().Blocks, Has.Member(railway), "and after a road edit");
        }

        /// <summary>A platform track shorter than the train: the line behind it stays its own until its tail has left it on the next leg.</summary>
        [Test]
        public void ALongTrainAtAShortPlatformTrackKeepsTheLineBehindIt()
        {
            string track = RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current); // two tracks, so nothing but its tail keeps the one behind
            var sim = new TrafficSim(Along(0f, (400f, track), (440f, track), (1000f, track)));
            BusService service = Started(sim, Line(1, "commuter.emu4", 1, 120, new float2(30, -6), new float2(150, -6), new float2(430, -6), new float2(900, -6)));
            BusService.Run train = service.Lines[0].Runs[0];
            float length = service.Lines[0].Profile.Length;
            Assert.That(length, Is.GreaterThan(45f), "longer than the platform track");
            RunUntil(sim, service, 1800, () => train.At == 1 && train.Agent < 0, "the train at the short platform track");
            long behind = BlockAt(sim.Network, 200f);
            Assert.That(train.Blocks, Has.Member(BlockAt(sim.Network, 420f)), "its platform");
            Assert.That(train.Blocks, Has.Member(behind), "its tail is on the line behind");

            RunUntil(sim, service, 600, () => train.Agent >= 0 && sim.Agents[train.Agent].Spawned, "it sets off");
            Assert.That(train.Blocks, Has.Member(behind), "still there as it sets off");
            TrafficAgent agent = sim.Agents[train.Agent];
            float ran = 0f;
            for (int i = 0; i < 600 * SimConstants.TicksPerSecond && train.Blocks.Contains(behind); i++)
            {
                Step(sim, service);
                ran = sim.CurrentDistance(agent) - agent.Route.StartOffset;
                for (int s = 0; s < agent.Step; s++) ran += sim.Network.LengthOf(agent.Route.Steps[s].Traversable);
            }

            Assert.That(ran, Is.GreaterThan(length - 40f).And.LessThan(length), "given up once its tail has left it");
        }

        // ---------------------------------------------------------------- trams and light rail on one track (#1313)

        /// <summary>Double, single and double light-rail railway, a tram from one end and a light-rail train from the other: one of them waits.</summary>
        [Test]
        public void ATramAndALightRailTrainNeverMeetOnSingleTrack([Values(true, false)] bool tramFirst)
        {
            string twin = RailPresets.DefaultId(RailKind.LightRail, 2, Electrification.Overhead, RailRules.Current);
            TrafficNetwork network = Along(0f, (400f, twin), (800f, Railway(RailKind.LightRail)), (1200f, twin));
            Assert.That(network.TramBlocks.Count, Is.EqualTo(1), "one single-track section");
            Lane Track(float x, bool east) => network.Lanes.First(l => l.Kind == LaneKind.Rail && math.min(l.Path.Start.x, l.Path.End.x) < x &&
                math.max(l.Path.Start.x, l.Path.End.x) > x && l.Path.End.x > l.Path.Start.x == east);

            var sim = new TrafficSim(network);
            Lane inEast = Track(200, true), outEast = Track(1000, true), inWest = Track(1000, false), outWest = Track(200, false);
            float early = inEast.Length - 60f, late = 20f; // a long train asks from far off
            int tram = sim.AddTrip(TravelMode.Tram, inEast.Id, tramFirst ? early : late, outEast.Id, outEast.Length - 20f, 0);
            int train = sim.AddTrip(TravelMode.Train, inWest.Id, tramFirst ? late : early, outWest.Id, outWest.Length - 20f, 0);
            Assert.That(tram, Is.GreaterThanOrEqualTo(0), "the tram has a way");
            Assert.That(train, Is.GreaterThanOrEqualTo(0), "the train has a way");

            bool On(int id)
            {
                TrafficAgent a = sim.Agents[id];
                return a.Spawned && !a.Finished && !network.IsTurnTraversable(a.CurrentStep.Traversable) && network.TramBlocks.SectionOfLane(a.CurrentStep.Traversable) == 0;
            }

            bool tramOn = false, trainOn = false, held = false;
            for (int i = 0; i < 600 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                Assert.That(On(tram) && On(train), Is.False, $"tick {sim.Tick}: never both on the single track");
                if (On(train)) Assert.That(sim.TramBlocks.Holds(0, train), Is.True, "the train holds it too");
                tramOn |= On(tram);
                trainOn |= On(train);
                held |= sim.Agents[tramFirst ? train : tram].Waiting == WaitReason.Barrier;
            }

            Assert.That(tramOn && trainOn, Is.True, "both ran over it");
            Assert.That(held, Is.True, "and the second one waited");
            Assert.That(sim.Agents[tram].Arrived && sim.Agents[train].Arrived, Is.True);
        }

        // ---------------------------------------------------------------- curves in the route (#1316)

        /// <summary>300 m of tram street, a quarter bend of 30 m (or as much straight street), and 300 m more.</summary>
        static TrafficNetwork Street(bool bend)
        {
            const float r = 30f;
            float h = r * 4f / 3f * math.tan(math.PI / 8f);
            Bezier3 middle = bend
                ? new Bezier3(new float3(0, 0, 0), new float3(h, 0, 0), new float3(r, 0, r - h), new float3(r, 0, r))
                : Bezier3.Line(new float3(0, 0, 0), new float3(r * math.PI / 2f, 0, 0));
            float3[] at = { new float3(-300, 0, 0), middle.A, middle.D, middle.D + middle.Direction(1f) * 300f };
            var input = new NetworkInput();
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 3; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = i == 1 ? middle : Bezier3.Line(at[i], at[i + 1]), Section = RoadPresets.Get(RoadPresets.TramStreet),
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        static Route Way(TrafficNetwork network)
        {
            Lane start = network.Lanes.First(l => l.Kind == LaneKind.Tram && l.From == 0 && l.To == 1);
            Lane end = network.Lanes.First(l => l.Kind == LaneKind.Tram && l.From == 2 && l.To == 3);
            var finder = new Pathfinder(network);
            Route route = finder.Find(TravelMode.Tram, 20f, start.Id, 35f, end.Id, end.Length - 20f);
            Assert.That(route, Is.Not.Null);
            LaneReach reach = finder.ReachTo(TravelMode.Tram, 20f, end.Id, end.Length - 20f, 1000f);
            Assert.That(reach.SecondsFrom(start.Id, 35f), Is.EqualTo(route.Seconds).Within(0.5f), "both searches count alike");
            return route;
        }

        [Test]
        public void ABendCostsATramsWayItsTime() =>
            Assert.That(Way(Street(true)).Seconds, Is.GreaterThan(Way(Street(false)).Seconds + 3f));

        [Test]
        public void ATramAtABendsSpeedIsNoSlowTraffic()
        {
            TrafficNetwork network = Street(true);
            Route way = Way(network);
            int bend = way.Steps.Select(s => s.Traversable).First(t => !network.IsTurnTraversable(t) && network.Lanes[t].From == 1);
            var sim = new TrafficSim(network);
            TrafficAgent tram = sim.Agents[sim.AddTrip(TravelMode.Tram, way.Steps[0].Traversable, 35f, way.Steps[way.Steps.Count - 1].Traversable, 200f, 0)];
            float limit = network.Lanes[bend].SpeedLimit, most = 0f, least = float.MaxValue;
            for (int i = 0; i < 200 * SimConstants.TicksPerSecond && !tram.Finished; i++)
            {
                sim.Step(sim.Tick + 1);
                if (!tram.Spawned || tram.Finished || tram.CurrentStep.Traversable != bend) continue;
                float free = sim.FreeInCurves(tram, bend, limit);
                most = math.max(most, free);
                least = math.min(least, (tram.Ticked ? tram.Speed : tram.CurrentSpeed) / free);
            }

            Assert.That(most, Is.GreaterThan(0f).And.LessThan(limit * 0.6f), "what it could go there is the curve's speed, not the street's");
            Assert.That(least, Is.GreaterThan(0.7f), "and it goes about that fast");
        }
    }
}
