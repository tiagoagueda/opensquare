using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Services;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Service vehicles on real traffic (issue #1867): taken off the road they go on from where they were, and no road means no vehicle.</summary>
    public class ServiceTrafficRoadsTests
    {
        const ulong Second = SimConstants.TicksPerSecond;

        /// <summary>A crossroads at the origin, arms 200 m long (as in <see cref="HouseholdTrafficTests"/>).</summary>
        static TrafficNetwork Street()
        {
            var input = new Lanes.NetworkInput();
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = float3.zero });
            float3[] ends = { new float3(200, 0, 0), new float3(0, 0, 200), new float3(-200, 0, 0), new float3(0, 0, -200) };
            for (int i = 0; i < ends.Length; i++)
            {
                input.Nodes.Add(new Lanes.NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new Lanes.NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]), Section = Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreetParking),
                });
            }

            input.ShapeJunctions();
            return Lanes.TrafficNetworkAdapter.Build(Lanes.LaneNetworkBuilder.Build(input)).Network;
        }

        static ServiceDispatcher Depot()
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("waste", "Waste"));
            r.Register(new ServiceType
            {
                Id = "waste.depot", CategoryId = "waste", Capacity = 1000, RangeMetres = 2000,
                Vehicles = new ServiceVehicles { Count = 1, Kind = "van", SpeedKmh = 36f, ServiceSeconds = 60 },
            });
            var d = new ServiceDispatcher();
            d.SetBuildings(new[] { new ServicePoint { Id = 1, TypeKey = r.Find("waste.depot").Key, X = 180, Z = 12, StaffingBp = 10_000, Open = true } }, r);
            return d;
        }

        static ServiceCall Call(float x, float z) => new ServiceCall { Category = "waste", X = x, Z = z };

        [Test]
        public void AVehicleTakenOffTheRoadGoesOnFromWhereItWas()
        {
            var sim = new TrafficSim(Street());
            ServiceDispatcher d = Depot();
            var roads = new ServiceTrafficRoads(d);
            roads.Follow(sim, 0);
            long job = d.Call(Call(-12, -150), 0);
            d.Update(0, roads);
            ServiceVehicle v = d.Vehicle(1);
            Assert.That(v.Agent, Is.GreaterThanOrEqualTo(0));
            TrafficAgent agent = sim.Agents[v.Agent];

            // Part of the way down the first street, out of sight (moved by events, not every tick).
            ulong tick = 0;
            float3 at = default;
            while (tick < 60 * Second)
            {
                sim.Step(++tick);
                if (!agent.Spawned) continue;
                sim.GetPose(agent, out at, out _);
                if (at.x < 120f) break;
            }

            Assert.That(at.x, Is.InRange(20f, 120f));
            sim.Remove(agent);
            roads.Flush(tick);
            Assert.That(v.Lost, Is.True);
            Assert.That(math.distance(new float2(v.FromX, v.FromZ), at.xz), Is.LessThan(1f));
            d.Update(tick, roads);
            Assert.That(d.Job(job).Status, Is.EqualTo(ServiceJobStatus.EnRoute), "not there yet");
            Assert.That(v.Agent, Is.GreaterThanOrEqualTo(0).And.Not.EqualTo(agent.Id));

            ulong last = tick + 300 * Second;
            while (d.Job(job).Status == ServiceJobStatus.EnRoute && tick < last)
            {
                sim.Step(++tick);
                roads.Flush(tick);
                d.Update(tick, roads);
            }

            Assert.That(d.Job(job).Status, Is.EqualTo(ServiceJobStatus.OnSite));
            Assert.That(d.Stats.Estimated, Is.Zero);
        }

        [Test]
        public void NoRoadNearACallIsNoVehicleForItAndNoTrafficIsAnEstimate()
        {
            ServiceDispatcher d = Depot();
            var roads = new ServiceTrafficRoads(d);
            roads.Follow(new TrafficSim(Street()), 0);
            Assert.That(roads.TravelTime(new ServiceVehicles(), 180, 12, -12, -150, out float seconds), Is.True);
            Assert.That(seconds, Is.GreaterThan(0f));
            Assert.That(roads.TravelTime(new ServiceVehicles(), 180, 12, 3000, 3000, out _), Is.False);
            long job = d.Call(Call(3000, 3000), 0);
            d.Update(0, roads);
            Assert.That(d.Job(job).Status, Is.EqualTo(ServiceJobStatus.Waiting));
            Assert.That(d.VehiclesOut, Is.Zero);

            // A map without traffic: timed by an estimate.
            roads.Follow(null, 1);
            d.Cancel(job, 1);
            job = d.Call(Call(3000, 3000), 1);
            d.Update(1, roads);
            Assert.That(d.Job(job).Status, Is.EqualTo(ServiceJobStatus.EnRoute));
            Assert.That(d.Stats.Estimated, Is.EqualTo(1));
        }
    }
}
