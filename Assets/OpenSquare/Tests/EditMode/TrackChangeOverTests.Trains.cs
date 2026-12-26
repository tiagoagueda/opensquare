using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using SimConstants = OpenSquare.Core.SimConstants;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;

namespace OpenSquare.Tests
{
    /// <summary>Trains run over a change of side (#1729).</summary>
    public partial class TrackChangeOverTests
    {
        [Test]
        public void TrainsBothWaysTakeTurnsOverTheCrossing()
        {
            LaneNetwork lanes = LaneNetworkBuilder.Build(Line(Railway(RailKind.Commuter, 2), changes: true, length: 900f));
            TrafficNetwork network = TrafficNetworkAdapter.Build(lanes).Network;
            int[] crossing = Across(lanes).Select(t => Traffic(network, lanes, t).Id).ToArray();
            var sim = new TrafficSim(network);
            var line = new BusLineInput
            {
                Number = 1, Shape = LineShape.TwoWay, Timetable = Timetable.Every(180), VehicleType = "commuter.emu4",
                Depot = (1, new float2(-880f, 8f)), Buses = 4, Powered = true,
            };
            line.Stops.Add((2, new float2(-600f, 8f)));
            line.Stops.Add((3, new float2(600f, 8f)));
            Assert.That(BusService.Reachable(sim, line, out long from, out long to), Is.True, $"cut from {from} to {to}");

            var trains = new BusService();
            trains.Rebuild(sim, new[] { line }, 0);
            var used = new int[2];
            int calls = 0;
            const int Minutes = 60;
            for (int i = 0; i < Minutes * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(sim.Tick + 1);
                trains.Update(sim.Tick, GameCalendar.ToMilliseconds(2027, 4, 14, 12));
                bool[] on = new bool[2];
                foreach (var run in trains.Lines[0].Runs)
                {
                    if (run.Agent < 0 || sim.Agents[run.Agent].Finished) continue;
                    int at = sim.Agents[run.Agent].CurrentStep.Traversable - network.Lanes.Count;
                    for (int k = 0; k < 2; k++) on[k] |= at == crossing[k];
                }

                Assert.That(on[0] && on[1], Is.False, $"two trains on the crossing at {i / SimConstants.TicksPerSecond} s");
                for (int k = 0; k < 2; k++) used[k] += on[k] ? 1 : 0;
                if (i == Minutes * 45 * SimConstants.TicksPerSecond) calls = trains.Stats.StopCalls;
            }

            Assert.That(used, Is.All.GreaterThan(0), "both tracks across are run");
            Assert.That(trains.Stats.Lost + trains.Stats.NoRoute, Is.Zero);
            Assert.That(trains.Stats.StopCalls, Is.GreaterThan(calls + 4), "and the trains keep going round");
        }
    }
}
