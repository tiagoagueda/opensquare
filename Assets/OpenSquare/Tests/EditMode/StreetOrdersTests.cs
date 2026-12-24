using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Lorry routes painted (#736) and low-traffic neighbourhoods drawn (#735) on built roads: two collectors with a local street between them.</summary>
    public class StreetOrdersTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;
        static LorryBans Orders => MapSession.Current.LorryBans;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Street Orders Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(20f)), "Flat");
            Build(RoadPresets.Collector, new float3(-150, 0, -200), new float3(-150, 0, 200));
            Build(RoadPresets.Collector, new float3(150, 0, -200), new float3(150, 0, 200));
            Build(RoadPresets.LocalStreet, new float3(-150, 0, 0), new float3(150, 0, 0));
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
        }

        void Build(string preset, float3 from, float3 to) => RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(from, to), RoadPresets.Get(preset),
            RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);

        Entity At(float x, float z) => RoadNetworkEditor.FindSegment(Em, new float3(x, 0, z), 5f, out _);

        LorryBan OrderAt(float x, float z) => LaneNetworkSystem.LorryBanOf(Em, At(x, z), SegmentCrossSection.Read(Em, At(x, z)), LaneNetworkSystem.AnyLorryRoute(Em));

        [Test]
        public void TheFirstLorryRouteMakesTheOtherStreetsAccessOnly()
        {
            Assert.That(OrderAt(0, 0), Is.EqualTo(LorryBan.None));
            var paint = new SetLorryRoutesCommand(new float2(-150, 100), 20f, LorryBan.Route);
            paint.Apply(Em, 1);
            Assert.That(paint.RoadsChanged, Is.EqualTo(1), paint.Reason);
            Assert.That(OrderAt(-150, 100), Is.EqualTo(LorryBan.Route));
            Assert.That(OrderAt(0, 0), Is.EqualTo(LorryBan.ExceptAccess), "the local street");
            Assert.That(OrderAt(150, 100), Is.EqualTo(LorryBan.ExceptAccess), "the other collector");

            new SetLorryRoutesCommand(new float2(-150, 100), 20f, LorryBan.None).Apply(Em, 2);
            Assert.That(OrderAt(0, 0), Is.EqualTo(LorryBan.None), "with no route left, open again");
        }

        [Test]
        public void ASplitRoadKeepsItsLorryOrderOnBothPieces()
        {
            Orders.SetRoad(LaneNetworkSystem.SegmentKey(Em, At(0, 0)), LorryBan.All);
            Build(RoadPresets.LocalStreet, new float3(0, 0, 0), new float3(0, 0, 150));
            Assert.That(At(-75, 0), Is.Not.EqualTo(At(75, 0)));
            Assert.That(OrderAt(-75, 0), Is.EqualTo(LorryBan.All));
            Assert.That(OrderAt(75, 0), Is.EqualTo(LorryBan.All));
            Assert.That(OrderAt(0, 75), Is.EqualTo(LorryBan.None), "not the new street");
        }

        [Test]
        public void ANeighbourhoodStopsTheWayThroughAndTakesItsFiltersAwayAgain()
        {
            float2[] area = { new float2(-100, -50), new float2(100, -50), new float2(100, 50), new float2(-100, 50) };
            var place = new PlaceLowTrafficSchemeCommand(area, false);
            Assert.That(place.Validate(), Is.Null);
            place.Apply(Em, 1);
            Assert.That(place.SchemeId, Is.GreaterThan(0), place.Reason);
            Assert.That(ModalFilterEditor.All(Em).Count(), Is.EqualTo(1), "one filter cuts one street");
            Assert.That(ModalFilterEditor.All(Em).Single().Item1, Is.EqualTo(At(0, 0)));

            var again = new PlaceLowTrafficSchemeCommand(area, true);
            again.Apply(Em, 2);
            Assert.That(again.SchemeId, Is.EqualTo(0), "one neighbourhood to a street");
            Assert.That(again.Reason, Is.Not.Null);

            // A side street cuts the filtered one in two: the filter is still found.
            Build(RoadPresets.LocalStreet, new float3(0, 0, 0), new float3(0, 0, 150));
            var remove = new RemoveLowTrafficSchemeCommand(place.SchemeId);
            Assert.That(LandPlaces.Of(remove), Is.EqualTo(area), "a neighbouring municipality may not end it");
            remove.Apply(Em, 3);
            Assert.That(remove.Applied, Is.True);
            Assert.That(ModalFilterEditor.All(Em).Count(), Is.EqualTo(0));
            Assert.That(MapSession.Current.LowTrafficSchemes.All.Count, Is.EqualTo(0));
        }

        [Test]
        public void AFilterChangedSinceStaysWhenTheNeighbourhoodGoes()
        {
            float2[] area = { new float2(-100, -50), new float2(100, -50), new float2(100, 50), new float2(-100, 50) };
            var place = new PlaceLowTrafficSchemeCommand(area, false);
            place.Apply(Em, 1);
            (Entity segment, Entity node, VehicleMask _) = ModalFilterEditor.All(Em).Single();
            Assert.That(ModalFilterEditor.Set(Em, node, segment, ModalFilters.BusGate, out _), Is.True);
            new RemoveLowTrafficSchemeCommand(place.SchemeId).Apply(Em, 2);
            Assert.That(ModalFilterEditor.All(Em).Count(), Is.EqualTo(1), "the city's own now");
        }

        [Test]
        public void AnAreaWithNoLocalStreetMakesNothing()
        {
            var place = new PlaceLowTrafficSchemeCommand(new[] { new float2(-200, 60), new float2(-100, 60), new float2(-150, 180) }, false);
            place.Apply(Em, 1);
            Assert.That(place.SchemeId, Is.EqualTo(0));
            Assert.That(place.Reason, Is.Not.Null);
        }
    }
}
