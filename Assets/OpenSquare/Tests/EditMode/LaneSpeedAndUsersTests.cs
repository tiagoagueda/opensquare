using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Each lane's own speed limit and road users (issues #923, #926): the cross-section,
    /// the lane network and traffic built from it, routing, edits and saves.
    /// </summary>
    public class LaneSpeedAndUsersTests
    {
        const float Kmh = 1f / 3.6f;

        [TearDown]
        public void Reset()
        {
            RoadSpeedRules.Current = null;
            MotorcycleRules.Clear();
        }

        static CrossSection Avenue() => RoadPresets.Get(RoadPresets.Avenue).Clone();

        /// <summary>The strips of a section that are driving lanes one way, left to right.</summary>
        static List<int> DrivingLanes(CrossSection section, LaneDirection direction) =>
            Enumerable.Range(0, section.Lanes.Count).Where(i => section.Lanes[i].Type == LaneType.Driving && section.Lanes[i].Direction == direction).ToList();

        static NetworkInput Road(CrossSection section)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(300, 0, 0) });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(float3.zero, new float3(300, 0, 0)), Section = section });
            input.ShapeJunctions();
            return input;
        }

        [Test]
        public void ARoadWithNoLaneRulesBuildsTheSameNetwork()
        {
            RoadSpeedRules.Current = RoadSpeedRules.From(c => c == RoadClass.Arterial ? (50, 40) : null);
            CrossSection plain = Avenue();
            Assert.That(plain.HasLaneRules, Is.False);
            LaneNetwork lanes = LaneNetworkBuilder.Build(Road(plain));
            float heavy = RoadSpeedRules.Current.HeavyLimitFor(plain.Class, plain.SpeedLimit);
            foreach (NetLane lane in lanes.Lanes)
            {
                Assert.That(lane.SpeedLimit, Is.EqualTo(plain.SpeedLimit), "exactly the road's limit, as before");
                if (!lane.Type.IsTrack()) Assert.That(lane.HeavySpeedLimit, Is.EqualTo(heavy));
                if (lane.Type == LaneType.Driving) Assert.That(lane.Allowed, Is.EqualTo(LaneType.Driving.Allowed()));
            }
        }

        [Test]
        public void ALanesOwnLimitReachesTraffic()
        {
            CrossSection section = Avenue();
            List<int> forward = DrivingLanes(section, LaneDirection.Forward);
            Assert.That(forward.Count, Is.GreaterThanOrEqualTo(2));
            int slow = forward[forward.Count - 1];
            section = section.WithLaneSpeedLimit(slow, 30f * Kmh);
            Assert.That(section.LaneSpeedLimit(slow), Is.EqualTo(30f * Kmh).Within(1e-4f));
            Assert.That(section.LaneSpeedLimit(forward[0]), Is.EqualTo(section.SpeedLimit));

            LaneNetwork lanes = LaneNetworkBuilder.Build(Road(section));
            NetLane own = lanes.Lanes.Single(l => l.Index == slow && !l.Pocket);
            NetLane beside = lanes.Lanes.Single(l => l.Index == forward[0] && !l.Pocket);
            Assert.That(own.SpeedLimit, Is.EqualTo(30f * Kmh).Within(1e-4f));
            Assert.That(beside.SpeedLimit, Is.EqualTo(section.SpeedLimit));

            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
            int a = built.TrafficLane[System.Array.IndexOf(lanes.Lanes, own)];
            int b = built.TrafficLane[System.Array.IndexOf(lanes.Lanes, beside)];
            // A car that changes lanes drives at the new lane's limit: the simulation reads the limit of the lane it is on.
            Assert.That(built.Network.SpeedLimitOf(a), Is.LessThan(built.Network.SpeedLimitOf(b)));
            Assert.That(built.Network.SpeedLimitOf(a), Is.EqualTo(30f * Kmh * SurfaceInfo.Of(own.Surface).SpeedFactor).Within(1e-4f));
        }

        [Test]
        public void ABusOnlyLaneKeepsCarsAndLorriesOut()
        {
            CrossSection section = Avenue();
            List<int> forward = DrivingLanes(section, LaneDirection.Forward);
            int kerb = forward[forward.Count - 1];
            section = section.WithLaneVehicles(kerb, LaneVehicles.Bus);
            LaneNetwork lanes = LaneNetworkBuilder.Build(Road(section));
            NetLane bus = lanes.Lanes.Single(l => l.Index == kerb && !l.Pocket);
            Assert.That(bus.Allowed, Is.EqualTo(VehicleMask.Bus));

            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
            Lane traffic = built.Network.Lanes[built.TrafficLane[System.Array.IndexOf(lanes.Lanes, bus)]];
            Assert.That(traffic.ClosedTo & (VehicleClasses.Car | VehicleClasses.Lorry), Is.EqualTo(VehicleClasses.Car | VehicleClasses.Lorry));
            Assert.That(traffic.ClosedTo & VehicleClasses.Bus, Is.EqualTo(VehicleClasses.None));
            Assert.That(traffic.NoBikes, Is.True);
            Assert.That(TrafficNetwork.Allows(traffic, TravelMode.Car, VehicleClasses.None), Is.False);
            Assert.That(TrafficNetwork.Allows(traffic, TravelMode.Bus, VehicleClasses.None), Is.True);
        }

        [Test]
        public void AMotorcycleLaneLetsNoOtherRoadVehicleOn()
        {
            CrossSection section = Avenue();
            int lane = DrivingLanes(section, LaneDirection.Forward)[0];
            section = section.WithLaneVehicles(lane, LaneVehicles.Motorcycle);
            Assert.That(section.Validate(), Is.Empty);
            LaneNetwork lanes = LaneNetworkBuilder.Build(Road(section));
            NetLane built = lanes.Lanes.Single(l => l.Index == lane && !l.Pocket);
            // Motorcycles drive as cars in the lane graph; the traffic keeps the cars off.
            Assert.That(built.Allowed & (VehicleMask.Car | VehicleMask.Lorry | VehicleMask.Bus | VehicleMask.Bike), Is.EqualTo(VehicleMask.Car));
            Assert.That(built.Vehicles, Is.EqualTo(LaneVehicles.Motorcycle));

            TrafficNetworkAdapter.Result traffic = TrafficNetworkAdapter.Build(lanes);
            Lane own = traffic.Network.Lanes[traffic.TrafficLane[System.Array.IndexOf(lanes.Lanes, built)]];
            Assert.That(TrafficNetwork.Allows(own, TravelMode.Car, VehicleClasses.Motorcycle), Is.True, "motorcycles ride it");
            Assert.That(TrafficNetwork.Allows(own, TravelMode.Car, VehicleClasses.None), Is.False, "no cars");
            Assert.That(TrafficNetwork.Allows(own, TravelMode.Car, VehicleClasses.Lorry), Is.False, "no lorries");
            Assert.That(TrafficNetwork.Allows(own, TravelMode.Bus, VehicleClasses.None), Is.False, "no buses");
            Assert.That(own.NoBikes, Is.True, "no bicycles");

            NetLane beside = lanes.Lanes.Single(l => l.Index == DrivingLanes(section, LaneDirection.Forward)[1] && !l.Pocket);
            Lane other = traffic.Network.Lanes[traffic.TrafficLane[System.Array.IndexOf(lanes.Lanes, beside)]];
            Assert.That(TrafficNetwork.Allows(other, TravelMode.Car, VehicleClasses.Motorcycle), Is.True, "motorcycles ride the other lanes too");
            Assert.That(TrafficNetwork.Allows(other, TravelMode.Car, VehicleClasses.None), Is.True);
        }

        [Test]
        public void ACarOnlyLaneKeepsMotorcyclesOut()
        {
            CrossSection section = Avenue();
            int lane = DrivingLanes(section, LaneDirection.Forward)[0];
            section = section.WithLaneVehicles(lane, LaneVehicles.Car);
            LaneNetwork lanes = LaneNetworkBuilder.Build(Road(section));
            NetLane built = lanes.Lanes.Single(l => l.Index == lane && !l.Pocket);
            TrafficNetworkAdapter.Result traffic = TrafficNetworkAdapter.Build(lanes);
            Lane own = traffic.Network.Lanes[traffic.TrafficLane[System.Array.IndexOf(lanes.Lanes, built)]];
            Assert.That(TrafficNetwork.Allows(own, TravelMode.Car, VehicleClasses.None), Is.True);
            Assert.That(TrafficNetwork.Allows(own, TravelMode.Car, VehicleClasses.Motorcycle), Is.False);
        }

        [Test]
        public void AMotorcycleRoutesOverItsLaneAndACarCannot()
        {
            // Three roads in line, the middle one's lanes one way kept for motorcycles: a car finds no way through it, a motorcycle does.
            CrossSection plain = Avenue();
            CrossSection middle = plain;
            foreach (int i in DrivingLanes(plain, LaneDirection.Forward))
            {
                middle = middle.WithLaneVehicles(i, LaneVehicles.Motorcycle);
            }

            var input = new NetworkInput();
            for (int n = 0; n < 4; n++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(200 * n, 0, 0) });
            }

            for (int s = 0; s < 3; s++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(s + 1), Start = s, End = s + 1, Section = s == 1 ? middle : plain,
                    Curve = Bezier3.Line(new float3(200 * s, 0, 0), new float3(200 * (s + 1), 0, 0)),
                });
            }

            input.ShapeJunctions();
            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
            int LaneOf(int segment) => built.TrafficLane[System.Array.FindIndex(lanes.Lanes,
                l => l.Segment == segment && l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward && !l.Pocket)];
            int from = LaneOf(0), to = LaneOf(2);
            var sim = new TrafficSim(built.Network);
            Assert.That(sim.AddTrip(TravelMode.Car, from, 10f, to, 150f, 0), Is.LessThan(0), "no car through the motorcycle lanes");
            Assert.That(sim.AddTrip(TravelMode.Car, from, 10f, to, 150f, 0, AgentProfile.Motorcycle), Is.GreaterThanOrEqualTo(0), "a motorcycle rides through");
        }

        [Test]
        public void AMotorcycleRidesABusLaneOpenToIt()
        {
            // Three roads in line, the middle one's lanes one way all bus lanes: cars never, motorcycles only when signed or opened by the region (#935).
            CrossSection plain = Avenue();
            NetworkInput Roads(LaneVehicles users)
            {
                CrossSection middle = plain;
                foreach (int i in DrivingLanes(plain, LaneDirection.Forward))
                {
                    middle = middle.SetLaneType(i, LaneType.Bus).WithLaneVehicles(i, users);
                }

                var input = new NetworkInput();
                for (int n = 0; n < 4; n++) input.Nodes.Add(new NetworkInput.Node { Position = new float3(200 * n, 0, 0) });
                for (int s = 0; s < 3; s++)
                {
                    input.Segments.Add(new NetworkInput.Segment
                    {
                        Key = (ulong)(s + 1), Start = s, End = s + 1, Section = s == 1 ? middle : plain,
                        Curve = Bezier3.Line(new float3(200 * s, 0, 0), new float3(200 * (s + 1), 0, 0)),
                    });
                }

                input.ShapeJunctions();
                return input;
            }

            (bool car, bool motorcycle) Through(LaneVehicles users)
            {
                LaneNetwork lanes = LaneNetworkBuilder.Build(Roads(users));
                TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
                int LaneOf(int segment) => built.TrafficLane[System.Array.FindIndex(lanes.Lanes,
                    l => l.Segment == segment && l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward && !l.Pocket)];
                int from = LaneOf(0), to = LaneOf(2);
                var sim = new TrafficSim(built.Network);
                return (sim.AddTrip(TravelMode.Car, from, 10f, to, 150f, 0) >= 0, sim.AddTrip(TravelMode.Car, from, 10f, to, 150f, 0, AgentProfile.Motorcycle) >= 0);
            }

            Assert.That(Through(LaneVehicles.None), Is.EqualTo((false, false)), "closed to both as usual");
            Assert.That(Through(LaneVehicles.Bus | LaneVehicles.Taxi | LaneVehicles.Motorcycle), Is.EqualTo((false, true)), "signed for motorcycles");
            MotorcycleRules.SetTreatment(new CountryRule<bool>(true), null, null, null);
            Assert.That(Through(LaneVehicles.None), Is.EqualTo((false, true)), "opened by the region");
            Assert.That(Through(LaneVehicles.Bus | LaneVehicles.Taxi), Is.EqualTo((false, false)), "one signed without them");
        }

        [Test]
        public void MotorcyclesFollowTheCarsTurnBansAndClosures()
        {
            Assert.That(TrafficNetworkAdapter.ClassesOf(VehicleMask.Car), Is.EqualTo(VehicleClasses.Car | VehicleClasses.Motorcycle));
            Assert.That(TrafficNetworkAdapter.OwnClosedTo(LaneVehicles.None), Is.EqualTo(VehicleClasses.None));
            Assert.That(TrafficNetworkAdapter.OwnClosedTo(LaneVehicles.Motorcycle | LaneVehicles.Bike), Is.EqualTo(VehicleClasses.Car));
            Assert.That(TrafficNetworkAdapter.OwnClosedTo(LaneVehicles.Car | LaneVehicles.Lorry), Is.EqualTo(VehicleClasses.Motorcycle));
            Assert.That(TrafficNetworkAdapter.OwnClosedTo(LaneVehicles.Bus | LaneVehicles.Taxi), Is.EqualTo(VehicleClasses.None), "the lane graph already closes it to both");
        }

        [Test]
        public void ALimitForTheWholeRoadIsACeiling()
        {
            CrossSection section = Avenue();
            List<int> forward = DrivingLanes(section, LaneDirection.Forward);
            section = section.WithLaneSpeedLimit(forward[0], 30f * Kmh).WithLaneSpeedLimit(forward[1], 70f * Kmh);
            CrossSection lower = section.WithSpeedLimit(40f * Kmh);
            Assert.That(lower.Lanes[forward[0]].SpeedLimit, Is.EqualTo(30f * Kmh).Within(1e-4f), "a lane signed lower keeps its own");
            Assert.That(lower.Lanes[forward[1]].SpeedLimit, Is.EqualTo(0f), "a lane signed higher keeps to the road's");
            Assert.That(lower.LaneSpeedLimit(forward[1]), Is.EqualTo(40f * Kmh).Within(1e-4f));
        }

        [Test]
        public void EditsKeepLaneRulesSensible()
        {
            CrossSection section = Avenue();
            List<int> forward = DrivingLanes(section, LaneDirection.Forward);
            int at = forward[0];

            CrossSection same = section.WithLaneSpeedLimit(at, section.SpeedLimit);
            Assert.That(same.Lanes[at].SpeedLimit, Is.EqualTo(0f), "the road's own limit is no limit of its own");

            CrossSection noLorries = section.ToggleLaneVehicle(at, LaneVehicles.Lorry);
            Assert.That(noLorries.LaneVehiclesOf(at), Is.EqualTo(LaneVehicles.All & ~LaneVehicles.Lorry));
            Assert.That(noLorries.ToggleLaneVehicle(at, LaneVehicles.Lorry).Lanes[at].Vehicles, Is.EqualTo(LaneVehicles.None), "all again is none");

            CrossSection only = section.WithLaneVehicles(at, LaneVehicles.Bus);
            Assert.That(only.ToggleLaneVehicle(at, LaneVehicles.Bus).Lanes[at].Vehicles, Is.EqualTo(LaneVehicles.Bus), "the last user cannot be turned off");

            CrossSection bike = section.WithLaneVehicles(at, LaneVehicles.Car | LaneVehicles.Bike).WithLaneSpeedLimit(at, 30f * Kmh).SetLaneType(at, LaneType.Biking);
            Assert.That(bike.Lanes[at].Vehicles, Is.EqualTo(LaneVehicles.None), "a cycle lane carries its kind's");
            Assert.That(bike.Lanes[at].SpeedLimit, Is.EqualTo(30f * Kmh).Within(1e-4f));
            Assert.That(bike.SetLaneType(at, LaneType.Median).Lanes[at].SpeedLimit, Is.EqualTo(0f), "a median takes no limit");

            CrossSection both = section.WithDirectionSpeedLimit(LaneDirection.Forward, 70f * Kmh);
            foreach (int i in forward) Assert.That(both.LaneSpeedLimit(i), Is.EqualTo(70f * Kmh).Within(1e-4f));
            foreach (int i in DrivingLanes(section, LaneDirection.Backward)) Assert.That(both.Lanes[i].SpeedLimit, Is.EqualTo(0f));

            CrossSection mirrored = noLorries.Mirrored();
            Assert.That(mirrored.Lanes[mirrored.Lanes.Count - 1 - at].Vehicles, Is.EqualTo(noLorries.Lanes[at].Vehicles), "a lane keeps its rules when mirrored");
        }

        [Test]
        public void LaneSignsCostNothing()
        {
            CrossSection section = Avenue();
            int at = DrivingLanes(section, LaneDirection.Forward)[0];
            CrossSection signed = section.WithLaneSpeedLimit(at, 30f * Kmh).WithLaneVehicles(at, LaneVehicles.Bus);
            Assert.That(RoadCosts.Upgrade(section, signed, 100.0).Total, Is.EqualTo(RoadCosts.Upgrade(section, section.Clone(), 100.0).Total));
            Assert.That(LaneDraft.Same(section, signed), Is.False, "the lane editor still sees the change");
        }

        [Test]
        public void LaneRulesSurviveASave()
        {
            CrossSection section = Avenue();
            List<int> forward = DrivingLanes(section, LaneDirection.Forward);
            section = section.WithLaneSpeedLimit(forward[0], 30f * Kmh).WithLaneVehicles(forward[1], LaneVehicles.Motorcycle | LaneVehicles.Bike);

            using var world = new World("Lane rules save world");
            EntityManager em = world.EntityManager;
            Entity a = em.CreateEntity(), b = em.CreateEntity(), s = em.CreateEntity();
            em.AddComponentData(a, new RoadNode { Position = float3.zero });
            em.AddComponentData(b, new RoadNode { Position = new float3(100, 0, 0) });
            em.AddComponentData(s, new RoadSegment { Start = a, End = b, Curve = Bezier3.Line(float3.zero, new float3(100, 0, 0)), Length = 100f });
            em.AddBuffer<NodeSegment>(a).Add(new NodeSegment { Segment = s });
            em.AddBuffer<NodeSegment>(b).Add(new NodeSegment { Segment = s });
            SegmentCrossSection.Write(em, s, section);
            RoadNetworkEditor.GetOrCreateNetwork(em);

            var sections = new SaveSection[] { new RoadSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(em, sections, new List<string>());
            using var other = new World("Lane rules load world");
            WorldSaver.Restore(other.EntityManager, chunks, sections, new List<string>());

            using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> loaded = q.ToEntityArray(Allocator.Temp);
            Assert.That(loaded.Length, Is.EqualTo(1));
            CrossSection back = SegmentCrossSection.Read(other.EntityManager, loaded[0]);
            Assert.That(back.Lanes[forward[0]].SpeedLimit, Is.EqualTo(30f * Kmh));
            Assert.That(back.Lanes[forward[1]].Vehicles, Is.EqualTo(LaneVehicles.Motorcycle | LaneVehicles.Bike));
            Assert.That(LaneDraft.Same(back, section), Is.True);
        }

        [Test]
        public void AGauntletRoadSavedAsThePlayersOwnStaysOne()
        {
            // The player's own road, saved from the lane editor under another id.
            CrossSection street = RoadPresets.Get(RoadPresets.TramGauntletStreet);
            var problems = new List<string>();
            RoadPresetData data = RoadPresetExport.ToData(street, "My lane", OpenSquare.Core.Setup.TrafficSide.Right);
            CrossSection back = RoadPresetLoader.ToCrossSection(data, problems);
            Assert.That(problems, Is.Empty);
            Assert.That(back.TramForm(back.Lanes.FindIndex(l => l.Type == LaneType.LightRail)), Is.EqualTo(OpenSquare.Core.Rail.TramTrackForm.Gauntlet));
        }

        [Test]
        public void ImportedTramTrackStaysImportedInASave()
        {
            // #1319: version 11 of core.roads.
            CrossSection section = RoadPresets.Get(RoadPresets.TramStreet).WithMappedTracks(true);
            int first = section.Lanes.FindIndex(l => l.Mapped);
            LaneSpec players = section.Lanes[first];
            players.Mapped = false; // one of the two laid by a player
            section.Lanes[first] = players;

            using var world = new World("Mapped track save world");
            EntityManager em = world.EntityManager;
            Entity a = em.CreateEntity(), b = em.CreateEntity(), s = em.CreateEntity();
            em.AddComponentData(a, new RoadNode { Position = float3.zero });
            em.AddComponentData(b, new RoadNode { Position = new float3(100, 0, 0) });
            em.AddComponentData(s, new RoadSegment { Start = a, End = b, Curve = Bezier3.Line(float3.zero, new float3(100, 0, 0)), Length = 100f });
            em.AddBuffer<NodeSegment>(a).Add(new NodeSegment { Segment = s });
            em.AddBuffer<NodeSegment>(b).Add(new NodeSegment { Segment = s });
            SegmentCrossSection.Write(em, s, section);
            RoadNetworkEditor.GetOrCreateNetwork(em);

            var sections = new SaveSection[] { new RoadSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(em, sections, new List<string>());
            using var other = new World("Mapped track load world");
            WorldSaver.Restore(other.EntityManager, chunks, sections, new List<string>());
            using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> loaded = q.ToEntityArray(Allocator.Temp);
            CrossSection back = SegmentCrossSection.Read(other.EntityManager, loaded[0]);
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                Assert.That(back.Lanes[i].Mapped, Is.EqualTo(section.Lanes[i].Mapped), $"strip {i}");
            }
        }

        [Test]
        public void AGauntletMadeInTheLaneEditorSurvivesASaveAndTheWire()
        {
            // #1280: version 10 of core.roads.
            CrossSection single = RoadPresets.Get(RoadPresets.TramSingleTrack);
            int strip = single.Lanes.FindIndex(l => l.Type == LaneType.LightRail);
            CrossSection section = single.SetGauntlet(strip, true);

            using var world = new World("Gauntlet save world");
            EntityManager em = world.EntityManager;
            Entity a = em.CreateEntity(), b = em.CreateEntity(), s = em.CreateEntity();
            em.AddComponentData(a, new RoadNode { Position = float3.zero });
            em.AddComponentData(b, new RoadNode { Position = new float3(100, 0, 0) });
            em.AddComponentData(s, new RoadSegment { Start = a, End = b, Curve = Bezier3.Line(float3.zero, new float3(100, 0, 0)), Length = 100f });
            em.AddBuffer<NodeSegment>(a).Add(new NodeSegment { Segment = s });
            em.AddBuffer<NodeSegment>(b).Add(new NodeSegment { Segment = s });
            SegmentCrossSection.Write(em, s, section);
            RoadNetworkEditor.GetOrCreateNetwork(em);

            var sections = new SaveSection[] { new RoadSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(em, sections, new List<string>());
            using var other = new World("Gauntlet load world");
            WorldSaver.Restore(other.EntityManager, chunks, sections, new List<string>());
            using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> loaded = q.ToEntityArray(Allocator.Temp);
            Assert.That(SegmentCrossSection.Read(other.EntityManager, loaded[0]).TramForm(strip), Is.EqualTo(OpenSquare.Core.Rail.TramTrackForm.Gauntlet));

            var command = new OpenSquare.Commands.SetCrossSectionCommand(new float3(10, 0, 10), section, OpenSquare.Core.Terrain.TerraformContext.Game);
            var decoded = (OpenSquare.Commands.SetCrossSectionCommand)OpenSquare.Commands.Net.CommandCodec.Decode(OpenSquare.Commands.Net.CommandCodec.Encode(command));
            Assert.That(decoded.Section.TramForm(strip), Is.EqualTo(OpenSquare.Core.Rail.TramTrackForm.Gauntlet));
        }

        [Test]
        public void ASetCrossSectionCommandCarriesLaneRulesOverTheWire()
        {
            CrossSection section = Avenue();
            int at = DrivingLanes(section, LaneDirection.Forward)[0];
            section = section.WithLaneSpeedLimit(at, 30f * Kmh).WithLaneVehicles(at, LaneVehicles.Bus);
            var command = new OpenSquare.Commands.SetCrossSectionCommand(new float3(10, 0, 10), section, OpenSquare.Core.Terrain.TerraformContext.Game);
            byte[] bytes = OpenSquare.Commands.Net.CommandCodec.Encode(command);
            var decoded = (OpenSquare.Commands.SetCrossSectionCommand)OpenSquare.Commands.Net.CommandCodec.Decode(bytes);
            Assert.That(decoded.Section.Lanes[at].SpeedLimit, Is.EqualTo(30f * Kmh));
            Assert.That(decoded.Section.Lanes[at].Vehicles, Is.EqualTo(LaneVehicles.Bus));
        }
    }
}
