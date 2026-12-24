using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>Each lane's own speed limit and road users (issues #923, #926): the Unity-free parts.</summary>
    public class LaneRulesTests
    {
        const float Kmh = 1f / 3.6f;

        // ---------------------------------------------------------------- road users

        [Test]
        public void ALaneWithNoUsersOfItsOwnCarriesAllItsKindDoes()
        {
            Assert.That(LaneRules.VehiclesOf(LaneType.Driving, LaneVehicles.None), Is.EqualTo(LaneVehicles.All));
            Assert.That(LaneRules.VehiclesOf(LaneType.Bus, LaneVehicles.None), Is.EqualTo(LaneVehicles.Bus | LaneVehicles.Taxi));
            Assert.That(LaneRules.VehiclesOf(LaneType.Sidewalk, LaneVehicles.None), Is.EqualTo(LaneVehicles.None));
        }

        [Test]
        public void OwnUsersStayWithinTheKindAndAllOfThemIsNone()
        {
            Assert.That(LaneRules.Normalised(LaneType.Driving, LaneVehicles.Motorcycle), Is.EqualTo(LaneVehicles.Motorcycle));
            Assert.That(LaneRules.Normalised(LaneType.Driving, LaneVehicles.All), Is.EqualTo(LaneVehicles.None), "all of them is the kind's own");
            Assert.That(LaneRules.Normalised(LaneType.Bus, LaneVehicles.Bus | LaneVehicles.Car), Is.EqualTo(LaneVehicles.Bus), "a bus lane never takes cars");
            Assert.That(LaneRules.Normalised(LaneType.Median, LaneVehicles.Car), Is.EqualTo(LaneVehicles.None));
            Assert.That(LaneRules.HasOwnVehicles(LaneType.Driving, LaneVehicles.All & ~LaneVehicles.Lorry), Is.True);
            Assert.That(LaneRules.HasOwnVehicles(LaneType.Driving, LaneVehicles.All), Is.False);
        }

        [TearDown]
        public void Reset() => OpenSquare.Core.Traffic.MotorcycleRules.Clear();

        static void OpenBusLanes(bool open) =>
            OpenSquare.Core.Traffic.MotorcycleRules.SetTreatment(new OpenSquare.Core.Traffic.CountryRule<bool>(open), null, null, null);

        [Test]
        public void ABusLaneTakesMotorcyclesWhereItsSignedOrTheRegionOpensThem()
        {
            const LaneVehicles Usual = LaneVehicles.Bus | LaneVehicles.Taxi, Open = Usual | LaneVehicles.Motorcycle;
            Assert.That(LaneRules.Normalised(LaneType.Bus, Open), Is.EqualTo(Open), "signed for them where the region keeps them out");
            Assert.That(LaneRules.HasOwnVehicles(LaneType.Bus, Open), Is.True);
            Assert.That(LaneRules.Normalised(LaneType.Bus, Usual), Is.EqualTo(LaneVehicles.None));
            Assert.That(LaneRules.CanSign(LaneType.Bus, LaneVehicles.Bus | LaneVehicles.Motorcycle), Is.True);
            Assert.That(LaneRules.CanSign(LaneType.Bus, LaneVehicles.Motorcycle), Is.False, "a bus lane keeps its buses or taxis");
            Assert.That(LaneRules.CanSign(LaneType.Driving, LaneVehicles.Motorcycle), Is.True);

            OpenBusLanes(true);
            Assert.That(LaneRules.VehiclesOf(LaneType.Bus, LaneVehicles.None), Is.EqualTo(Open), "the region opens them");
            Assert.That(LaneRules.Normalised(LaneType.Bus, Usual), Is.EqualTo(Usual), "one lane signed without them stays so");
            Assert.That(LaneRules.VehiclesOf(LaneType.Bus, Usual), Is.EqualTo(Usual));
            Assert.That(LaneRules.Normalised(LaneType.Bus, Open), Is.EqualTo(LaneVehicles.None));
        }

        [Test]
        public void AMappedBusLaneOpensToMotorcyclesOnlyWhereTheLaneSaysSo()
        {
            LaneVehicles BusLane(params string[] extra)
            {
                var tags = new List<string> { "highway", "primary", "oneway", "yes", "lanes", "2", "bus:lanes", "|designated" };
                tags.AddRange(extra);
                OsmLane lane = Driving(Street(tags.ToArray()), LaneDirection.Forward).Single(l => l.Type == LaneType.Bus);
                return LaneRules.VehiclesOf(lane.Type, lane.Vehicles);
            }

            const LaneVehicles Usual = LaneVehicles.Bus | LaneVehicles.Taxi;
            Assert.That(BusLane(), Is.EqualTo(Usual));
            Assert.That(BusLane("motorcycle", "yes"), Is.EqualTo(Usual), "for the way, not the bus lane");
            Assert.That(BusLane("motorcycle:lanes", "yes|yes"), Is.EqualTo(Usual | LaneVehicles.Motorcycle));
            OpenBusLanes(true);
            Assert.That(BusLane(), Is.EqualTo(Usual | LaneVehicles.Motorcycle));
            Assert.That(BusLane("motorcycle:lanes", "yes|no"), Is.EqualTo(Usual));
        }

        [Test]
        public void TheLaneNetworkLetsOnOnlyTheLanesUsers()
        {
            VehicleMask road = LaneType.Driving.Allowed();
            Assert.That(LaneRules.Narrow(road, LaneVehicles.None), Is.EqualTo(road), "no users of its own: as before");
            Assert.That(LaneRules.Narrow(road, LaneVehicles.Bus), Is.EqualTo(VehicleMask.Bus), "buses only");
            Assert.That(LaneRules.Narrow(road, LaneVehicles.Motorcycle), Is.EqualTo(VehicleMask.Car),
                "motorcycles only: they drive as cars in the lane graph (the traffic keeps cars off), no lorry, bus or bicycle");
            Assert.That(LaneRules.Narrow(road, LaneVehicles.All & ~LaneVehicles.Lorry) & VehicleMask.Lorry, Is.EqualTo(VehicleMask.None), "no lorries");
            Assert.That(LaneRules.Narrow(VehicleMask.Pedestrian | VehicleMask.Bike, LaneVehicles.Bike), Is.EqualTo(VehicleMask.Pedestrian | VehicleMask.Bike),
                "people on foot are never narrowed");
        }

        [Test]
        public void ProblemsAreFoundBeforeTheRoadIsBuilt()
        {
            Assert.That(LaneRules.Problem(LaneType.Driving, 60f * Kmh, LaneVehicles.Bus, 0), Is.Null);
            Assert.That(LaneRules.Problem(LaneType.Driving, -1f, LaneVehicles.None, 0), Is.Not.Null);
            Assert.That(LaneRules.Problem(LaneType.Driving, float.NaN, LaneVehicles.None, 0), Is.Not.Null);
            Assert.That(LaneRules.Problem(LaneType.Driving, 400f * Kmh, LaneVehicles.None, 0), Is.Not.Null);
            Assert.That(LaneRules.Problem(LaneType.Sidewalk, 30f * Kmh, LaneVehicles.None, 0), Is.Not.Null, "a sidewalk takes no limit");
            Assert.That(LaneRules.Problem(LaneType.Bus, 0f, LaneVehicles.Motorcycle, 0), Is.Not.Null, "a bus lane cannot be for motorcycles only");
        }

        [Test]
        public void AnOwnLimitEqualToTheKindsIsNone()
        {
            Assert.That(LaneRules.NormalisedLimit(LaneType.Driving, 50f * Kmh, 50f * Kmh), Is.EqualTo(0f));
            Assert.That(LaneRules.NormalisedLimit(LaneType.LightRail, 60f * Kmh, 50f * Kmh), Is.EqualTo(60f * Kmh));
            Assert.That(LaneRules.NormalisedLimit(LaneType.Parking, 30f * Kmh, 50f * Kmh), Is.EqualTo(0f));
            Assert.That(LaneRules.NormalisedLimit(LaneType.Driving, 500f * Kmh, 50f * Kmh), Is.EqualTo(LaneRules.MaxSpeedLimit));
        }

        // ---------------------------------------------------------------- the ruleset's kinds of lane

        [Test]
        public void LanesKeepTheRoadsLimitUnlessTheRulesetSignsTheirKind()
        {
            RoadSpeedRules plain = RoadSpeedRules.From(c => c == RoadClass.Arterial ? (50, 50) : null);
            Assert.That(plain.LaneLimitFor(RoadClass.Arterial, LaneType.LightRail, 50f * Kmh), Is.EqualTo(50f * Kmh), "the very same value: nothing changes");

            RoadSpeedRules signed = RoadSpeedRules.From(c => c == RoadClass.Arterial ? (50, 50) : null)
                .WithLaneKinds(c => c == RoadClass.Arterial ? (40, 60) : null);
            Assert.That(signed.LaneLimitFor(RoadClass.Arterial, LaneType.LightRail, 50f * Kmh), Is.EqualTo(60f * Kmh).Within(1e-4f), "trams at 60 on a 50 avenue");
            Assert.That(signed.LaneLimitFor(RoadClass.Arterial, LaneType.Bus, 50f * Kmh), Is.EqualTo(40f * Kmh).Within(1e-4f));
            Assert.That(signed.LaneLimitFor(RoadClass.Arterial, LaneType.Driving, 50f * Kmh), Is.EqualTo(50f * Kmh));
            Assert.That(signed.LaneLimitFor(RoadClass.Arterial, LaneType.LightRail, 30f * Kmh), Is.EqualTo(30f * Kmh), "a road signed lower holds its trams too");
            Assert.That(signed.LaneLimitFor(RoadClass.Local, LaneType.Bus, 50f * Kmh), Is.EqualTo(50f * Kmh), "no class names the local street");
        }

        // ---------------------------------------------------------------- preset files

        [Test]
        public void APresetLaneReadsAndWritesItsLimitAndUsers()
        {
            PresetLane lane = RoadPresetFile.ReadLane("driving forward 3.25 turns=left speed=60 users=motorcycle+bike");
            Assert.That(lane.SpeedLimitKmh, Is.EqualTo(60));
            Assert.That(lane.Vehicles, Is.EqualTo(LaneVehicles.Motorcycle | LaneVehicles.Bike));
            Assert.That(lane.Turns, Is.EqualTo(TurnMask.Left));
            Assert.That(RoadPresetFile.WriteLane(lane), Is.EqualTo("driving forward 3.25 turns=left speed=60 users=motorcycle+bike"));

            PresetLane plain = RoadPresetFile.ReadLane("light-rail forward 3.2 speed=60");
            Assert.That(plain.SpeedLimitKmh, Is.EqualTo(60));
            Assert.That(RoadPresetFile.WriteLane(RoadPresetFile.ReadLane("driving forward 3.5")), Is.EqualTo("driving forward 3.5"), "nothing added to a plain lane");
        }

        [Test]
        public void BadLaneLimitsAndUsersAreRefused()
        {
            Assert.Throws<System.FormatException>(() => RoadPresetFile.ReadLane("sidewalk both 3 speed=30"));
            Assert.Throws<System.FormatException>(() => RoadPresetFile.ReadLane("driving forward 3.5 speed=fast"));
            Assert.Throws<System.FormatException>(() => RoadPresetFile.ReadLane("driving forward 3.5 users=horse"));
            Assert.Throws<System.FormatException>(() => RoadPresetFile.ReadLane("driving forward 3.5 users=bus+bus"));
            Assert.Throws<System.FormatException>(() => RoadPresetFile.ReadLane("bus forward 3.5 users=motorcycle"));
            Assert.That(RoadPresetFile.ReadLane("bus forward 3.5 users=bus+taxi+motorcycle").Vehicles, Is.EqualTo(LaneVehicles.Bus | LaneVehicles.Taxi | LaneVehicles.Motorcycle));
            Assert.Throws<System.FormatException>(() => RoadPresetFile.ReadLane("driving forward 3.5 speed=60 asphalt"), "the surface comes first");
        }

        // ---------------------------------------------------------------- map imports

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        static List<OsmLane> Driving(OsmStreetProfile p, LaneDirection direction) =>
            p.Lanes.Where(l => (l.Type == LaneType.Driving || l.Type == LaneType.Bus) && l.Direction == direction).ToList();

        [Test]
        public void MaxspeedLanesSignsEachLane()
        {
            OsmStreetProfile p = Street("highway", "primary", "oneway", "yes", "lanes", "3", "maxspeed", "80", "maxspeed:lanes", "80|80|60");
            List<OsmLane> lanes = Driving(p, LaneDirection.Forward);
            Assert.That(lanes.Count, Is.EqualTo(3));
            Assert.That(lanes.Count(l => l.SpeedLimit == 0f), Is.EqualTo(2), "lanes at the street's limit keep none of their own");
            Assert.That(lanes.Single(l => l.SpeedLimit > 0f).SpeedLimit, Is.EqualTo(60f * Kmh).Within(1e-3f));
        }

        [Test]
        public void EachWayHasItsOwnLimit()
        {
            OsmStreetProfile p = Street("highway", "secondary", "maxspeed:forward", "70", "maxspeed:backward", "50");
            Assert.That(p.SpeedLimit, Is.EqualTo(70f * Kmh).Within(1e-3f), "the street is signed at the higher");
            Assert.That(Driving(p, LaneDirection.Forward).All(l => l.SpeedLimit == 0f), Is.True);
            Assert.That(Driving(p, LaneDirection.Backward).All(l => System.Math.Abs(l.SpeedLimit - 50f * Kmh) < 1e-3f), Is.True);
        }

        [Test]
        public void AccessKeysSignLanesForTheirUsers()
        {
            OsmStreetProfile noLorries = Street("highway", "secondary", "hgv", "no");
            Assert.That(Driving(noLorries, LaneDirection.Forward).All(l => (l.Vehicles & LaneVehicles.Lorry) == 0 && l.Vehicles != LaneVehicles.None), Is.True);

            OsmStreetProfile motorcycles = Street("highway", "secondary", "motor_vehicle", "no", "motorcycle", "designated", "bicycle", "no");
            Assert.That(Driving(motorcycles, LaneDirection.Forward).All(l => l.Vehicles == LaneVehicles.Motorcycle), Is.True, "Long Bien's motorcycle roads");

            OsmStreetProfile signedOnly = Street("highway", "secondary", "motorcycle", "designated");
            Assert.That(Driving(signedOnly, LaneDirection.Forward).All(l => l.Vehicles == LaneVehicles.None), Is.True, "designated alone keeps the others on");

            OsmStreetProfile lane = Street("highway", "primary", "oneway", "yes", "lanes", "2", "motorcycle:lanes", "|designated");
            List<OsmLane> lanes = Driving(lane, LaneDirection.Forward);
            Assert.That(lanes.Count(l => l.Vehicles == LaneVehicles.Motorcycle), Is.EqualTo(1), "a motorcycle lane");
            Assert.That(lanes.Count(l => l.Vehicles == LaneVehicles.None), Is.EqualTo(1));

            OsmStreetProfile plain = Street("highway", "residential");
            Assert.That(plain.Lanes.All(l => l.Vehicles == LaneVehicles.None && l.SpeedLimit == 0f), Is.True, "a street with none of these keeps none");
        }

        // ---------------------------------------------------------------- signs

        [Test]
        public void OnlyLanesSignedApartFromTheirRoadGetALaneSign()
        {
            Assert.That(SpeedZones.LaneSigns(50f * Kmh, new[] { 50f * Kmh, 50f * Kmh }), Is.Empty);
            Assert.That(SpeedZones.LaneSigns(50f * Kmh, new[] { 50f * Kmh, 30f * Kmh }), Is.EqualTo(new[] { 1 }));
        }
    }
}
