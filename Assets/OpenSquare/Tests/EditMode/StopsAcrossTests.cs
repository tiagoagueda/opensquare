using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The street stops of a street whose traffic is turned to the other side (#1729): each goes to the other kerb with its
    /// traffic, the same stop as before; and which vehicles may run a line with stops on both sides.
    /// </summary>
    public class StopsAcrossTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            PlatformRules.Current = null;
            m_World = new World("stops across");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
        }

        [TearDown]
        public void TearDown()
        {
            PlatformRules.Current = null;
            m_World.Dispose();
        }

        static TrafficSides Other
        {
            get
            {
                TrafficSide side = SegmentSides.OfMap.Road == TrafficSide.Right ? TrafficSide.Left : TrafficSide.Right;
                return new TrafficSides { Road = side, HeavyRail = side, LightRail = side, Tram = side, Metro = side };
            }
        }

        /// <summary>A street 300 m long from (0, z), its drawn stop on the south side, and an old pole on the north one.</summary>
        Entity Street(float z, out Entity drawn, out Entity pole)
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(300f, 0f, z)), Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreet),
                TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Entity segment = TransportEditor.StreetStopRoadAt(Em, new float3(100f, 0f, z), false, out float _, out float _);
            var request = new StreetStopRequest { Serves = StreetStopServes.Buses, From = 90f, To = 114f, Across = 4.75f, Shelter = true };
            StreetStopPlan plan = TransportEditor.PlanStreetStop(Em, segment, request, out Entity redraws);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            drawn = TransportEditor.BuildStreetStop(Em, segment, plan, true, redraws, 0);

            pole = Em.CreateEntity(typeof(TransportFacility));
            PersistentIdsOf(pole);
            Em.SetComponentData(pole, new TransportFacility
            {
                Type = "bus.stop", Position = new float3(200f, 0f, z + SegmentCrossSection.HalfWidth(Em, segment) + TransportEditor.StopSetback), Yaw = math.PI,
            });
            return segment;
        }

        void PersistentIdsOf(Entity e) => OpenSquare.Core.Saving.PersistentIds.Assign(Em, e);

        void Turn(Entity segment, TrafficSides sides)
        {
            var stops = new TransportEditor.StopsOfStreets(Em, new[] { segment });
            Lanes.CrossSection was = SegmentCrossSection.Read(Em, segment);
            SegmentCrossSection.Write(Em, segment, SegmentSides.Relaid(was, SegmentSides.Of(Em, segment), sides));
            SegmentSides.Set(Em, segment, sides);
            Assert.That(stops.MoveAcross(Em), Is.EqualTo(2));
        }

        [Test]
        public void StopsGoToTheOtherKerbAndBack()
        {
            Entity segment = Street(0f, out Entity drawn, out Entity pole);
            TransportFacility drawnWas = Em.GetComponentData<TransportFacility>(drawn), poleWas = Em.GetComponentData<TransportFacility>(pole);
            StreetStop was = Em.GetComponentData<StreetStop>(drawn);

            Turn(segment, Other);
            foreach ((Entity e, TransportFacility before) in new[] { (drawn, drawnWas), (pole, poleWas) })
            {
                TransportFacility now = Em.GetComponentData<TransportFacility>(e);
                Assert.That(now.Position.x, Is.EqualTo(before.Position.x).Within(0.01f));
                Assert.That(now.Position.z, Is.EqualTo(-before.Position.z).Within(0.01f), "across the street");
                Assert.That(math.cos(now.Yaw), Is.EqualTo(-math.cos(before.Yaw)).Within(0.01f), "facing it");
            }

            StreetStop turned = Em.GetComponentData<StreetStop>(drawn);
            Assert.That(turned.Side, Is.EqualTo(-was.Side));
            Assert.That(turned.Runs, Is.EqualTo(was.Runs), "its buses come by the way they did");
            Assert.That(TransportEditor.StopSectionRefusal(Em, segment, SegmentCrossSection.Read(Em, segment)), Is.Null);

            Turn(segment, SegmentSides.OfMap);
            Assert.That(math.distance(Em.GetComponentData<TransportFacility>(drawn).Position, drawnWas.Position), Is.LessThan(0.01f));
            Assert.That(math.distance(Em.GetComponentData<TransportFacility>(pole).Position, poleWas.Position), Is.LessThan(0.01f));
            Assert.That(Em.GetComponentData<StreetStop>(drawn).Strip, Is.EqualTo(was.Strip));
        }

        [Test]
        public void ALineWithStopsOnBothSidesNeedsDoorsOnBoth()
        {
            Entity first = Street(0f, out Entity a, out Entity b);
            Street(400f, out Entity c, out Entity _);
            var oneSide = new TransitVehicleType { Id = "one", Mode = TransitMode.Bus, Spec = new VehicleSpec { DoorSides = DoorSides.Right } };
            var both = new TransitVehicleType { Id = "both", Mode = TransitMode.Bus, Spec = new VehicleSpec { DoorSides = DoorSides.Both } };
            var line = new List<Entity> { a, b, c };
            Assert.That(TransportEditor.DoorsRefusal(Em, line, oneSide), Is.Null, "one side everywhere");
            Turn(first, Other);
            Assert.That(TransportEditor.DoorsRefusal(Em, line, oneSide), Is.EqualTo(TransportEditor.DoorsOnOneSide));
            Assert.That(TransportEditor.DoorsRefusal(Em, line, both), Is.Null);
            Assert.That(TransportEditor.DoorsRefusal(Em, new List<Entity> { a, b }, oneSide), Is.Null, "all in the turned street: built for that side");
        }
    }
}
