using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using Polyline = OpenSquare.Core.Traffic.Polyline;
using SimConstants = OpenSquare.Core.SimConstants;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Trains of a line over drawn platforms on a double track, each track run one way and no crossover (#1764,
    /// BusService.OtherTracks.cs): the line runs whichever track the platforms are beside, and its trains stand at the
    /// platforms' own tracks wherever there is a way.
    /// </summary>
    public class OtherTrackServiceTests
    {
        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);
        static readonly float[] Stops = { -600f, 100f, 700f };

        /// <summary>Two tracks along x from -1500 to +1500, with the middle 200 m missing or not.</summary>
        static TrafficNetwork Railway(bool cut = false)
        {
            var input = new NetworkInput();
            string track = RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);
            (float a, float b)[] pieces = cut ? new[] { (-1500f, -300f), (-100f, 1500f) } : new[] { (-1500f, 1500f) };
            foreach ((float a, float b) in pieces)
            {
                int first = input.Nodes.Count;
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(a, 0f, 0f) });
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(b, 0f, 0f) });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(input.Segments.Count + 1), Start = first, End = first + 1,
                    Curve = Bezier3.Line(input.Nodes[first].Position, input.Nodes[first + 1].Position), Section = RoadPresets.Get(track),
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        static bool RunsEast(TrafficNetwork network, int lane) => network.Lanes[lane].Path.End.x > network.Lanes[lane].Path.Start.x;

        /// <summary>A platform of 150 m beside the eastbound or the westbound track.</summary>
        static PlatformStop Beside(TrafficNetwork network, float x, bool east)
        {
            foreach ((int lane, float along, float _) in new LaneLocator(network).Nearby(new float2(x, 0f), TravelMode.Train, 10f))
            {
                Polyline path = network.Lanes[lane].Path;
                if (RunsEast(network, lane) == east) return new PlatformStop { Track = path.PointAt(along), Length = 150f };
            }

            Assert.Fail($"no track that way at {x}");
            return default;
        }

        /// <summary>One train from a depot in the west over three stops, 2, 3 and 4, whose platforms are beside the tracks <paramref name="sides"/> names: e(ast) or w(est)bound.</summary>
        static BusLineInput Line(TrafficNetwork network, string sides, LineShape shape)
        {
            var line = new BusLineInput
            {
                Number = 1, Shape = shape, Timetable = Timetable.Every(180), VehicleType = "commuter.emu4", Depot = (1, new float2(-1300f, 6f)), Buses = 1, Powered = true,
            };
            for (int i = 0; i < Stops.Length; i++)
            {
                line.Stops.Add((i + 2, new float2(Stops[i], 0f)));
                line.Platforms[i + 2] = (Beside(network, Stops[i], sides[i] == 'e'), null);
            }

            return line;
        }

        /// <summary>Runs the line for some minutes; gives, for each place of its round, whether its trains stood on the eastbound track there.</summary>
        static Dictionary<int, HashSet<bool>> Run(TrafficSim sim, BusLineInput input, int minutes, string what)
        {
            Assert.That(BusService.Reachable(sim, input, out long from, out long to), Is.True, $"{what}: cut from {from} to {to}");
            var trains = new BusService();
            trains.Rebuild(sim, new[] { input }, 0);
            BusService.Line line = trains.Lines[0];
            Assert.That(line.Suspended, Is.False, what);
            var stood = new Dictionary<int, HashSet<bool>>();
            for (int i = 0; i < minutes * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                trains.Update(sim.Tick, Noon);
                BusService.Run run = line.Runs[0];
                if (run.Agent >= 0 || run.At < 0 || run.Lane < 0 || sim.Tick > run.ArrivedTick + 1) continue;
                bool east = RunsEast(sim.Network, run.Lane);
                if (!stood.TryGetValue(run.At, out HashSet<bool> ways)) stood[run.At] = ways = new HashSet<bool>();
                ways.Add(east);
                float front = sim.Network.Lanes[run.Lane].Path.PointAt(run.Distance).x, middle = front - (east ? 0.5f : -0.5f) * line.ProfileFor(run).Length;
                float platform = Stops[line.Round[run.At].Key - 2];
                Assert.That(middle, Is.EqualTo(platform).Within(3f), $"{what}: at place {run.At} the train is centred on the platform, on either track");
            }

            string seen = $"{what}: calls {trains.Stats.StopCalls}, places {string.Join(" ", stood.Keys)}";
            Assert.That(stood.Count, Is.EqualTo(line.Round.Count), seen + ": it calls at every place");
            Assert.That((trains.Stats.NoRoute, trains.Stats.Lost), Is.EqualTo((0, 0)), seen + ": no way, lost");
            Assert.That(trains.Stats.StopCalls, Is.GreaterThan(line.Round.Count), seen + ": it goes on round");
            return stood;
        }

        [Test]
        public void TheLineRunsWhicheverTrackThePlatformsAreBeside([Values("www", "eee", "wew", "ewe")] string sides, [Values] LineShape shape)
        {
            var sim = new TrafficSim(Railway());
            Run(sim, Line(sim.Network, sides, shape), 40, $"{sides} {shape}");
        }

        [Test]
        public void TrainsStandAtThePlatformsOwnTrackWhereThereIsAWay()
        {
            var sim = new TrafficSim(Railway());
            BusLineInput input = Line(sim.Network, "eew", LineShape.TwoWay);
            input.Platforms[3] = (Beside(sim.Network, Stops[1], true), Beside(sim.Network, Stops[1], false));
            Dictionary<int, HashSet<bool>> stood = Run(sim, input, 40, "a platform each way in the middle");
            Assert.That(stood[1], Is.EquivalentTo(new[] { true }), "going east at the eastbound track's platform");
            Assert.That(stood[3], Is.EquivalentTo(new[] { false }), "coming back at the westbound track's");
        }

        [Test]
        public void ALineOverACutInTheTrackIsStillCut([Values("www", "eee")] string sides)
        {
            var sim = new TrafficSim(Railway(cut: true));
            Assert.That(BusService.Reachable(sim, Line(sim.Network, sides, LineShape.TwoWay), out long from, out long to), Is.False);
            Assert.That((from, to), Is.EqualTo((2L, 3L)), "between the stops where the track is missing");
        }
    }
}
