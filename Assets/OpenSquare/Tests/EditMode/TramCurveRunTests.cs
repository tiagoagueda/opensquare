using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Trams slow for the curves of their street (#1308), run on the traffic: down to the curve's speed
    /// where it starts, at it until the whole tram is off it, moved tick by tick or by events. The rule
    /// and the stretches are tested without Unity in <see cref="TramCurveSpeedTests"/>.
    /// </summary>
    public class TramCurveRunTests
    {
        /// <summary>Straight street before and after the bend, and the bend's radius, metres (0: a straight street all the way).</summary>
        const float Straight = 300f, Radius = 30f;

        static TrafficNetwork Street(bool bend)
        {
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet);
            float h = Radius * 4f / 3f * math.tan(math.PI / 8f), arc = Radius * math.PI / 2f;
            var curve = bend
                ? new Bezier3(new float3(0, 0, 0), new float3(h, 0, 0), new float3(Radius, 0, Radius - h), new float3(Radius, 0, Radius))
                : Bezier3.Line(new float3(0, 0, 0), new float3(arc, 0, 0));
            var input = new NetworkInput();
            float3[] at = { new float3(-Straight, 0, 0), curve.A, curve.D, curve.D + curve.Direction(1f) * Straight };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 3; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = i == 1 ? curve : Bezier3.Line(at[i], at[i + 1]), Section = street,
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>One tram from one end to the other: its most speed on the straight before, while any of it is on the bend, and after; and the seconds it took.</summary>
        static (float before, float on, float after, float seconds) Run(bool bend, DetailMode detail)
        {
            TrafficNetwork network = Street(bend);
            Lane start = network.Lanes.First(l => l.Kind == LaneKind.Tram && l.From == 0 && l.To == 1);
            Lane end = network.Lanes.First(l => l.Kind == LaneKind.Tram && l.From == 2 && l.To == 3);
            var sim = new TrafficSim(network);
            sim.SetDetail(detail, default);
            AgentProfile tram = AgentProfile.Tram.Clone();
            int id = sim.AddTrip(TravelMode.Tram, start.Id, 35f, end.Id, end.Length - 20f, 0, tram);
            Assert.That(id, Is.GreaterThanOrEqualTo(0), "a route along the street");

            float before = 0f, on = 0f, after = 0f;
            ulong begun = 0, done = 0;
            for (ulong tick = 1; tick < 300 * (ulong)SimConstants.TicksPerSecond && done == 0; tick++)
            {
                sim.Step(tick);
                TrafficAgent agent = sim.Agents[id];
                if (agent.Finished) done = tick;
                if (!agent.Spawned || agent.Finished) continue;
                if (begun == 0) begun = tick;
                int trav = agent.CurrentStep.Traversable;
                float speed = agent.Ticked ? agent.Speed : agent.CurrentSpeed, distance = sim.CurrentDistance(agent);
                if (trav == start.Id) before = math.max(before, speed);
                else if (trav != end.Id || distance < tram.Length - 5f) on = math.max(on, speed);
                else if (distance > tram.Length + 5f) after = math.max(after, speed);
            }

            Assert.That(done, Is.GreaterThan(0ul), "the tram reached the end of its way");
            return (before, on, after, (done - begun) / (float)SimConstants.TicksPerSecond);
        }

        [Test]
        public void ATramRoundsABendAtItsCurvesSpeedAndRunsFastBeforeAndAfter()
        {
            float line = RoadPresets.Get(RoadPresets.TramStreet).SpeedLimit;
            float curve = TramCurves.CurveSpeed(Radius + 3.5f, RailRules.StandardGaugeMm, line); // the outer track's, the wider
            (float before, float on, float after, float _) = Run(true, DetailMode.Everything);
            Assert.That(before, Is.GreaterThan(line * 0.8f), "fast on the straight");
            Assert.That(on, Is.LessThanOrEqualTo(curve + 0.5f), "at the curve's speed from its start until the tail is off it");
            Assert.That(after, Is.GreaterThan(line * 0.8f), "and fast again");

            (float _, float straight, float _, float _) = Run(false, DetailMode.Everything);
            Assert.That(straight, Is.GreaterThan(line * 0.8f), "a straight street is run through");
        }

        [Test]
        public void ATramMovedByEventsTakesTheBendsTimeToo()
        {
            (float _, float _, float _, float bent) = Run(true, DetailMode.Nothing);
            (float _, float _, float _, float straight) = Run(false, DetailMode.Nothing);
            Assert.That(bent, Is.GreaterThan(straight + 5f), "the bend costs it time");
        }
    }
}
