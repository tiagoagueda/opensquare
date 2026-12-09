using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Traffic;
using OpenSquare.Scripting;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;
using PeopleMode = OpenSquare.Core.People.TravelMode;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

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

        const string Shares = "motorcycle_share = { default = 0.01, "
            + "south_east_asia = { share = 0.8, countries = { 'VN', 'ID' } }, southern_europe = { share = 0.05, countries = { 'IT', 'ES' } } }";

        static void ActivateIn(string country, string traffic) =>
            Rules.Activate(Ruleset.FromSource("test", $"return {{ id = 'x', {country} traffic = {{ {traffic} }} }}", "x.lua", Clock()), false);

        [Test]
        public void TheSharesGoByTheRulesetsCountryOrElseTheMaps()
        {
            ActivateIn("country = 'VN',", Shares);
            Assert.That(MotorcycleRules.ShareFor(string.Empty), Is.EqualTo(800), "the ruleset's own country");
            Assert.That(MotorcycleRules.ShareFor("DE"), Is.EqualTo(800), "the ruleset's country before the map's");
            ActivateIn(string.Empty, Shares);
            Assert.That(MotorcycleRules.ShareFor("vn"), Is.EqualTo(800), "a ruleset with no country goes by the map's");
            Assert.That(MotorcycleRules.ShareFor("IT"), Is.EqualTo(50));
            Assert.That(MotorcycleRules.ShareFor("DE"), Is.EqualTo(10), "elsewhere the default");
            Assert.That(MotorcycleRules.ShareFor(string.Empty), Is.EqualTo(10));
            Assert.Throws<ScriptException>(() => ActivateIn(string.Empty,
                "motorcycle_share = { a = { share = 0.5, countries = { 'VN' } }, b = { share = 0.2, countries = { 'VN' } } }"), "a country in two regions");
            Assert.Throws<ScriptException>(() => ActivateIn(string.Empty, "motorcycle_share = { a = { share = 0.5 } }"), "a region needs its countries");
        }

        [Test]
        public void TheShippedRulesetsGiveSouthEastAsiaMostAndEuropeFew()
        {
            Assert.That(MotorcycleRules.ShareFor("VN"), Is.EqualTo(0), "no ruleset, no motorcycles");
            using var package = Core.Modding.ModPackage.Open(System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath, "Packages", "core.rules"));
            Rules.Activate(Ruleset.Load(package, package.Manifest.Rulesets[0], Clock()), false);
            Assert.That(MotorcycleRules.ShareFor("VN"), Is.GreaterThanOrEqualTo(700));
            Assert.That(MotorcycleRules.ShareFor("IN"), Is.GreaterThanOrEqualTo(400));
            Assert.That(MotorcycleRules.ShareFor("IT"), Is.InRange(20, 100), "a few in a hundred");
            Assert.That(MotorcycleRules.ShareFor("DE"), Is.LessThan(30), "low elsewhere");
        }

        /// <summary>A crossroads at the origin, arms 200 m long, with sidewalks and parking (as in HouseholdTrafficTests).</summary>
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

        /// <summary>Hands over a car trip from each of <paramref name="households"/> households; the motorcycles and cars among the agents.</summary>
        static (int motorcycles, int cars) Drive(int households)
        {
            var sim = new TrafficSim(Street());
            var trips = new HouseholdTraffic();
            trips.Follow(sim, 0);
            for (int i = 0; i < households; i++)
            {
                var trip = new TripRequest
                {
                    TripId = (ulong)(i + 1), Household = Entity.Null, HouseholdId = (uint)(100 + i), PersonId = (ulong)(i + 1) * 10,
                    From = new PlaceRef(PlaceKind.Home, 1, new float3(150, 0, 12)), To = new PlaceRef(PlaceKind.Work, 2, new float3(-12, 0, -150)),
                    Purpose = TripPurpose.Work, CarAvailable = 1, Mode = PeopleMode.Car, Weight = 1,
                };
                Assert.That(trips.TryHandOver(ref trip, 1, 0), Is.True);
            }

            TrafficAgent[] agents = sim.Agents.Where(a => a != null && a.Mode == TravelMode.Car).ToArray();
            return (agents.Count(a => a.Profile == AgentProfile.Motorcycle), agents.Count(a => a.Profile != AgentProfile.Motorcycle));
        }

        [Test]
        public void ARegionWithAShareSendsMotorcyclesAndOneWithoutNone()
        {
            ActivateIn("country = 'VN',", Shares);
            (int riders, int drivers) = Drive(20);
            Assert.That(riders + drivers, Is.EqualTo(20));
            Assert.That(riders, Is.GreaterThanOrEqualTo(10), "most of Hanoi rides");
            Assert.That(drivers, Is.GreaterThan(0), "and some drive");

            ActivateIn("country = 'DE',", "motorcycle_share = { default = 0, south_east_asia = { share = 0.8, countries = { 'VN' } } }");
            (riders, drivers) = Drive(20);
            Assert.That(riders, Is.EqualTo(0), "a region without a share sends none");
            Assert.That(drivers, Is.EqualTo(20));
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
