using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Traffic;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Motorcycles in traffic (issue #926): their class and profile, the ruleset's share, and saves.</summary>
    public class MotorcycleTests
    {
        [TearDown]
        public void TearDown() => Rules.Clear();

        static SimClock Clock() => SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6));

        static void Activate(string traffic) =>
            Rules.Activate(Ruleset.FromSource("test", $"return {{ id = 'x', traffic = {{ {traffic} }} }}", "x.lua", Clock()), false);

        [Test]
        public void TheRulesetsShareReachesTheRules()
        {
            Activate("motorcycle_share = 0.65");
            Assert.That(MotorcycleRules.SharePermille, Is.EqualTo(650));
            Activate(string.Empty);
            Assert.That(MotorcycleRules.SharePermille, Is.EqualTo(0), "none unless the ruleset says");
            Activate("motorcycle_share = 0.3");
            Rules.Clear();
            Assert.That(MotorcycleRules.SharePermille, Is.EqualTo(0));
        }

        [Test]
        public void AMotorcycleIsItsOwnClassAndLight()
        {
            AgentProfile m = AgentProfile.Motorcycle;
            Assert.That(m.ClassFor(TravelMode.Car), Is.EqualTo(VehicleClasses.Motorcycle));
            Assert.That(m.IsHeavy(TravelMode.Car), Is.False);
            Assert.That(m.Length, Is.LessThan(AgentProfile.Car.Length));
            Assert.That(m.Accel, Is.GreaterThan(AgentProfile.Car.Accel));
            Assert.That(TrafficSim.IsBuiltInProfile(m), Is.True);
            Assert.That((int)VehicleClasses.Motorcycle, Is.GreaterThan(byte.MaxValue), "past the byte the class had");
        }

        static TrafficNetwork Road(out int lane)
        {
            var b = new TrafficNetworkBuilder();
            int a = b.AddIntersection(new float3(0, 0, 0));
            int j = b.AddIntersection(new float3(300, 0, 0));
            lane = b.AddLane(LaneKind.Driving, a, j, new Polyline(new float3(0, 0, -1.75f), new float3(300, 0, -1.75f)), 14f, 1);
            return b.Build();
        }

        [Test]
        public void AMotorcyclesClassIsSavedPastTheByte()
        {
            TrafficNetwork network = Road(out int lane);
            var sim = new TrafficSim(network);
            int shared = sim.AddTrip(TravelMode.Car, lane, 10f, lane, 250f, 50, AgentProfile.Motorcycle);
            AgentProfile own = AgentProfile.Motorcycle.Clone();
            own.Length = 1.9f; // a moped: saved by its values
            int moped = sim.AddTrip(TravelMode.Car, lane, 20f, lane, 260f, 60, own);
            Assert.That(shared, Is.GreaterThanOrEqualTo(0));
            Assert.That(moped, Is.GreaterThanOrEqualTo(0));

            byte[] now = Bytes(sim, TrafficSim.StateVersion);
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(now)))
            {
                TrafficSim back = TrafficSim.ReadState(r, network);
                Assert.That(back.Agents[shared].Profile, Is.SameAs(AgentProfile.Motorcycle));
                Assert.That(back.Agents[moped].Profile.Class, Is.EqualTo(VehicleClasses.Motorcycle));
                Assert.That(back.Agents[moped].Profile.Length, Is.EqualTo(1.9f));
                Assert.That(Bytes(back, TrafficSim.StateVersion), Is.EqualTo(now), "read back, it writes the same bytes");
            }
        }

        [Test]
        public void ALorryFromAVersion12SaveStillLoads()
        {
            TrafficNetwork network = Road(out int lane);
            var sim = new TrafficSim(network);
            var lorry = new AgentProfile { Length = 6f, MaxSpeed = 20f, Accel = 1f, Decel = 2f, MinGap = 2f, Headway = 1.5f, Class = VehicleClasses.Lorry | VehicleClasses.DangerousC };
            int id = sim.AddTrip(TravelMode.Car, lane, 10f, lane, 250f, 50, lorry);
            using var r = new System.IO.BinaryReader(new System.IO.MemoryStream(Bytes(sim, 12)));
            TrafficSim old = TrafficSim.ReadState(r, network, 12);
            Assert.That(old.Agents[id].Profile.Class, Is.EqualTo(VehicleClasses.Lorry | VehicleClasses.DangerousC), "a byte then");
        }

        static byte[] Bytes(TrafficSim sim, int layout)
        {
            using var stream = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(stream))
            {
                sim.WriteState(w, layout);
            }

            return stream.ToArray();
        }
    }
}
