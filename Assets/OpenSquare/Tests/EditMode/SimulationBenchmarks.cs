using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Benchmarks of the Unity-side hot paths (issue #378): a traffic tick,
    /// pathfinding, a day plan of every household, and saving and loading
    /// traffic through the save file. Fixed seeded scenarios at the M1 and M2
    /// targets of docs/PERFORMANCE.md; the budgets are that page's. They fail
    /// only far over budget unless OPENSQUARE_BENCH_STRICT=1.
    /// </summary>
    [Category(Benchmark.Category)]
    public class SimulationBenchmarks
    {
        // ------------------------------------------------------------ traffic

        /// <summary>A grid of <paramref name="side"/> by <paramref name="side"/> signalled junctions, 100 m apart.</summary>
        static TrafficNetwork Grid(int side) =>
            GridNetwork.Build(new GridNetwork.Options { Columns = side, Rows = side, FourWayControl = IntersectionControl.Signal });

        static List<int> DrivingLanes(TrafficNetwork network)
        {
            var lanes = new List<int>();
            foreach (Lane lane in network.Lanes)
            {
                if (lane.Kind == LaneKind.Driving && lane.Length > 30f)
                {
                    lanes.Add(lane.Id);
                }
            }

            return lanes;
        }

        /// <summary>
        /// The M1 scene: a 12 by 12 grid (1.1 km a side) and 2 000 car trips
        /// between seeded lanes, leaving over the first minute, run for a minute
        /// so the streets are full.
        /// </summary>
        static TrafficSim BusyGrid(out ulong tick)
        {
            var sim = new TrafficSim(Grid(12));
            List<int> lanes = DrivingLanes(sim.Network);
            var random = new Benchmark.Seeded(378);
            int added = 0;
            for (int i = 0; i < 2000; i++)
            {
                int from = lanes[random.Range(lanes.Count)];
                int to = lanes[random.Range(lanes.Count)];
                ulong depart = (ulong)random.Range(1, 60 * SimConstants.TicksPerSecond);
                if (sim.AddTrip(TravelMode.Car, from, sim.Network.Lanes[from].Length * 0.5f, to, sim.Network.Lanes[to].Length * 0.5f, depart) >= 0)
                {
                    added++;
                }
            }

            Assert.That(added, Is.GreaterThan(1900), "nearly every trip has a route");
            tick = 0;
            for (int i = 0; i < 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
            }

            return sim;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TrafficTickOfABusyGrid()
        {
            TrafficSim sim = BusyGrid(out ulong tick);
            int active = sim.ActiveCount;
            Assert.That(active, Is.GreaterThan(300), "the streets are busy when the timing starts");
            Benchmark.Measure($"traffic step, 12 x 12 grid, {active} cars moving", 2.0, 0, 30 * SimConstants.TicksPerSecond, () => sim.Step(++tick));
        }

        [Test]
        public void PathfindingAcrossATown()
        {
            TrafficNetwork network = Grid(20);
            var finder = new Pathfinder(network);
            List<int> lanes = DrivingLanes(network);
            var random = new Benchmark.Seeded(378);
            var pairs = new (int From, int To)[300];
            for (int i = 0; i < pairs.Length; i++)
            {
                int from = lanes[random.Range(lanes.Count)];
                int to = lanes[random.Range(lanes.Count)];
                while (to == from)
                {
                    to = lanes[random.Range(lanes.Count)];
                }

                pairs[i] = (from, to);
            }

            int next = 0, found = 0;
            Benchmark.Measure("pathfinding, car, 20 x 20 grid", 0.5, 20, pairs.Length - 20, () =>
            {
                (int from, int to) = pairs[next++];
                if (finder.Find(TravelMode.Car, 13.9f, from, network.Lanes[from].Length * 0.5f, to, network.Lanes[to].Length * 0.5f) != null)
                {
                    found++;
                }
            });
            // The warm-up runs search too, so every pair has been tried once.
            Assert.That(found, Is.EqualTo(pairs.Length), "every pair of driving lanes on a grid is connected");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TrafficSavesAndLoadsThroughTheSaveFile()
        {
            TrafficSim sim = BusyGrid(out _);
            byte[] file = null;
            Benchmark.Measure($"save, traffic of {sim.ActiveCount} cars into a save file", 30.0, 1, 5, () =>
            {
                using var chunk = new MemoryStream();
                using (var w = new BinaryWriter(chunk, System.Text.Encoding.UTF8, true)) sim.WriteState(w);
                var save = new SaveFile();
                save.Set(new SaveChunk("traffic", TrafficSim.StateVersion, chunk.ToArray()));
                using var stream = new MemoryStream();
                save.Write(stream);
                file = stream.ToArray();
            });

            TrafficSim loaded = null;
            Benchmark.Measure($"load, traffic of {sim.ActiveCount} cars from a save file", 30.0, 1, 5, () =>
            {
                SaveFile save = SaveFile.Read(new MemoryStream(file));
                using var r = new BinaryReader(new MemoryStream(save.Find("traffic").Data));
                loaded = TrafficSim.ReadState(r, sim.Network);
            });
            Assert.That(loaded.LoadedExactly, Is.True);
            Assert.That(loaded.ActiveCount, Is.EqualTo(sim.ActiveCount));
        }

        // ------------------------------------------------------------ road edits (#1012)

        /// <summary>
        /// A grid of <paramref name="side"/> by <paramref name="side"/> junctions of avenues 100 m apart, built
        /// by the road code (lanes keyed as the game keys them); with <paramref name="edited"/>, one more segment
        /// goes east from the middle of the east edge to a new dead end.
        /// </summary>
        static Core.Roads.Lanes.NetworkInput AvenueGrid(int side, bool edited)
        {
            var input = new Core.Roads.Lanes.NetworkInput();
            for (int x = 0; x < side; x++)
            {
                for (int z = 0; z < side; z++)
                {
                    input.Nodes.Add(new Core.Roads.Lanes.NetworkInput.Node { Position = new float3(x * 100f, 0f, z * 100f) });
                }
            }

            ulong key = 1;
            void Road(int a, int b) => input.Segments.Add(new Core.Roads.Lanes.NetworkInput.Segment
            {
                Key = key++,
                Start = a,
                End = b,
                Curve = Core.Roads.Bezier3.Line(input.Nodes[a].Position, input.Nodes[b].Position),
                Section = Core.Roads.Lanes.RoadPresets.Get(Core.Roads.Lanes.RoadPresets.Avenue),
            });

            for (int x = 0; x < side; x++)
            {
                for (int z = 0; z < side; z++)
                {
                    if (x + 1 < side) Road(x * side + z, (x + 1) * side + z);
                    if (z + 1 < side) Road(x * side + z, x * side + z + 1);
                }
            }

            if (edited)
            {
                int from = (side - 1) * side + side / 2;
                input.Nodes.Add(new Core.Roads.Lanes.NetworkInput.Node { Position = input.Nodes[from].Position + new float3(100f, 0f, 0f) });
                key = 1_000_000;
                Road(from, input.Nodes.Count - 1);
            }

            input.ShapeJunctions();
            return input;
        }

        static TrafficNetwork AvenueTraffic(int side, bool edited) =>
            Core.Roads.Lanes.TrafficNetworkAdapter.Build(Core.Roads.Lanes.LaneNetworkBuilder.Build(AvenueGrid(side, edited))).Network;

        /// <summary>
        /// The lanes built again after a road edit (issues #1012, #1081), as <c>LaneNetworkSystem</c> and the
        /// traffic system do on every edit: a 4 by 4 grid of avenues with one segment added at the edge, then
        /// taken away again, each run one edit, the lanes built with the junctions of the build before kept
        /// (<see cref="Core.Roads.Lanes.JunctionCache"/>) and made into a traffic network. Then, for
        /// comparison, the whole network built from nothing, as every edit did before #1081.
        /// </summary>
        [Test]
        public void RoadEditLanesOfAGridOfAvenues()
        {
            const int side = 4;
            Core.Roads.Lanes.NetworkInput before = AvenueGrid(side, false), after = AvenueGrid(side, true);
            var junctions = new Core.Roads.Lanes.JunctionCache();
            Core.Roads.Lanes.LaneNetworkBuilder.Build(before, junctions);
            bool edited = false;
            Benchmark.Measure($"road edit, lanes of a {side} x {side} grid of avenues built again, untouched junctions kept", 100.0, 1, 5, () =>
            {
                edited = !edited;
                Core.Roads.Lanes.TrafficNetworkAdapter.Build(Core.Roads.Lanes.LaneNetworkBuilder.Build(edited ? after : before, junctions));
            });
            TestContext.Out.WriteLine($"[benchmark] road edit: {junctions.Reused} junctions kept, {junctions.Built} built");
            Assert.That(junctions.Built, Is.LessThan(side * side / 2), "an edit at the edge builds only the junctions near it");

            Benchmark.Result result = Benchmark.Measure($"road edit, lanes of a {side} x {side} grid of avenues built from nothing (before #1081)", 500.0, 0, 3,
                () => AvenueTraffic(side, true));
            TestContext.Out.WriteLine($"[benchmark] road edit: {result.MedianMs / (side * side + 1):0.0} ms a junction built from nothing");
        }

        /// <summary>
        /// The traffic following a road edit with 2 000 cars on the roads (issue #1012): the busy grid
        /// of <see cref="TrafficTickOfABusyGrid"/>, its roads rebuilt, so every route is checked and kept
        /// (the most checking an edit can cost); then, for comparison, every route searched again, as
        /// before #1012. Which routes an edit keeps is <c>TrafficOnRoadsTests</c>'s.
        /// </summary>
        [Test]
        [Category(TestCategories.Slow)]
        public void RoadEditWithTwoThousandCarsOnTheRoads()
        {
            TrafficSim sim = BusyGrid(out _);
            int live = sim.ActiveCount + sim.PendingCount;
            Assert.That(live, Is.GreaterThan(1000), "the streets are busy when the edit comes");
            TrafficNetwork roads = Grid(12);

            TrafficSim rebuilt = null;
            Benchmark.Measure($"road edit, {live} cars follow it, routes kept", 50.0, 1, 5, () => rebuilt = TrafficSim.Rebuild(sim, roads));
            TestContext.Out.WriteLine($"[benchmark] road edit: {rebuilt.EditRoutesKept} routes kept, {rebuilt.EditRouteSearches} searched again");
            Assert.That(rebuilt.EditRouteSearches, Is.LessThan(live / 20), "on the same roads nearly every route is kept");

            sim.KeepRoutesOnEdit = false;
            Benchmark.Measure($"road edit, {live} cars follow it, every route searched again (before #1012)", 2000.0, 0, 1,
                () => rebuilt = TrafficSim.Rebuild(sim, roads));
            Assert.That(rebuilt.EditRoutesKept, Is.EqualTo(0));
        }

        // ------------------------------------------------------------ people

        /// <summary>
        /// The M2 town's households: 8 000 generated households on a 3 km disc,
        /// every adult who can work given a job somewhere in town, every pupil
        /// and student a school, a car for most.
        /// </summary>
        static List<(Household Home, Person[] Members)> Town(int today)
        {
            var town = new List<(Household, Person[])>();
            var people = new List<Person>();
            var places = new Benchmark.Seeded(378);
            float3 Somewhere() => new float3(places.Range(-3000, 3000), 0, places.Range(-3000, 3000));
            for (uint id = 1; id <= 8000; id++)
            {
                Random random = SimRandom.ForKey(378u, HouseholdGenerator.StreamId, 0, id);
                HouseholdGenerator.Generate(id, today, false, PeopleSettings.Default, ref random, people);
                Person[] members = people.ToArray();
                for (int i = 0; i < members.Length; i++)
                {
                    if (members[i].Activity == Activity.Working || members[i].Activity == Activity.JobSeeking)
                    {
                        members[i].Activity = Activity.Working;
                        members[i].JobId = (int)id * 8 + i;
                        members[i].Work = new PlaceRef(PlaceKind.Work, members[i].JobId, Somewhere());
                        members[i].ShiftStartMinute = (short)(7 * 60 + places.Range(180));
                    }
                    else if (members[i].Activity == Activity.Pupil || members[i].Activity == Activity.Student)
                    {
                        members[i].School = new PlaceRef(PlaceKind.School, places.Range(40), Somewhere());
                    }
                }

                var home = new Household
                {
                    Id = id,
                    HomeId = (int)id,
                    HomePosition = Somewhere(),
                    Cars = (byte)places.Range(3),
                    Shops = new PlaceRef(PlaceKind.Shops, places.Range(100), Somewhere()),
                    Leisure = new PlaceRef(PlaceKind.Leisure, places.Range(60), Somewhere()),
                };
                town.Add((home, members));
            }

            return town;
        }

        [Test]
        public void DayPlanOfATown()
        {
            int monday = (int)GameCalendar.DaysFromCivil(2026, 2, 16);
            List<(Household Home, Person[] Members)> town = Town(monday);
            var arrays = new List<NativeArray<Person>>(town.Count);
            foreach ((Household _, Person[] members) in town)
            {
                arrays.Add(new NativeArray<Person>(members, Allocator.Persistent));
            }

            var trips = new List<TripRequest>();
            try
            {
                // One thread, the same work the parallel job shares out, then the sort the system does.
                Benchmark.Measure("people day plan, 8 000 households, one thread", 20.0, 1, 10, () =>
                {
                    var queue = new NativeQueue<TripRequest>(Allocator.TempJob);
                    NativeQueue<TripRequest>.ParallelWriter writer = queue.AsParallelWriter();
                    for (int i = 0; i < town.Count; i++)
                    {
                        DayPlanner.Plan(Entity.Null, town[i].Home, arrays[i], monday, 378u, 1, writer);
                    }

                    trips.Clear();
                    while (queue.TryDequeue(out TripRequest t)) trips.Add(t);
                    trips.Sort(new DayPlanner.DepartureOrder());
                    queue.Dispose();
                });
            }
            finally
            {
                foreach (NativeArray<Person> a in arrays) a.Dispose();
            }

            Assert.That(trips.Count, Is.GreaterThan(town.Count), "a weekday in town makes more trips than there are households");
        }
    }
}
