using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Another gauge for track already built, and other vehicles for a line on a gauge of its own, in the world (#1314, #1315).</summary>
    public class LineGaugeTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Line Gauge Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, 0L));
            TransportRules.Current = null;
            BusStopRules.Current = null;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
            TransportRules.Current = null;
        }

        [Test]
        public void ATramLineOn1450MillimetresTakesAnotherTramBuiltToIt()
        {
            new BuildRoadCommand(Bezier3.Line(new float3(-400f, 0f, 0f), new float3(400f, 0f, 0f)), RoadPresets.Get(RoadPresets.TramStreet).WithTrackGauge(1450)).Apply(Em, 0);
            RoadWorksSystem.FinishAll(Em);
            m_World.GetOrCreateSystemManaged<LaneNetworkSystem>().Update();
            m_World.GetOrCreateSystemManaged<TrafficSystem>().Update();
            var real = new RealLine { Source = "osm", Id = "1", Label = "1", Mode = TransitMode.Tram };
            foreach (float x in new[] { -250f, 0f, 250f }) real.Stops.Add(new RealStop { Id = "s" + real.Stops.Count, Position = new System.Numerics.Vector2(x, 0f) });
            var open = new ImportTransitLinesCommand(new List<RealLine> { real });
            open.Apply(Em, 0);
            Assert.That(open.Opened, Is.EqualTo(1), string.Join(" ", open.Reasons));

            Entity line = Entity.Null;
            using (EntityQuery lines = Em.CreateEntityQuery(ComponentType.ReadOnly<BusLine>())) line = lines.GetSingletonEntity();
            int number = Em.GetComponentData<BusLine>(line).Number;
            TransitVehicleType own = TransitVehicleCatalog.Type(Em.GetComponentData<BusLine>(line).VehicleTypeId);
            Assert.That(own.GaugeMm, Is.EqualTo(1450), "a new line gets the model built for its track");

            string other = own.Id.StartsWith("tram.heritage") ? "tram.lowfloor" : "tram.heritage";
            Assert.That(TransportEditor.SetLineService(Em, number, null, other, null, null, null), Is.Null);
            Assert.That(Em.GetComponentData<BusLine>(line).VehicleTypeId, Is.EqualTo(other + "@1450"));
            Assert.That(TransportEditor.SetLineService(Em, number, null, "tram.hill", null, null, null), Is.Not.Null, "a metre-gauge tram is not built to it");
            Assert.That(Em.GetComponentData<BusLine>(line).VehicleTypeId, Is.EqualTo(other + "@1450"), "refused, the line keeps its own");
        }

        [Test]
        public void TrackRebuiltToAnotherGaugeIsARunOfItsOwnAndItsUndoPutsTheGaugeBack()
        {
            CrossSection standard = RoadPresets.Get(RoadPresets.TramStreet), metre = standard.WithTrackGauge(1000);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400f, 0f, 0f), new float3(0f, 0f, 0f)), standard, TerraformContext.ScenarioEditor, out _);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, 0f, 0f)), standard, TerraformContext.ScenarioEditor, out _);
            var at = new float3(-200f, 0f, 0f);
            Entity west = RoadNetworkEditor.FindSegment(Em, at, RoadSpec.SnapRadius, out _);
            Assert.That(SegmentRuns.RunOf(Em, west).Count, Is.EqualTo(2));

            var rebuild = new SetCrossSectionCommand(at, metre, TerraformContext.ScenarioEditor);
            rebuild.Apply(Em, 0);
            Assert.That(rebuild.Applied, Is.True, rebuild.Reason);
            west = RoadNetworkEditor.FindSegment(Em, at, RoadSpec.SnapRadius, out _);
            CrossSection now = SegmentCrossSection.Read(Em, west);
            Assert.That(now.TrackGaugeMm, Is.EqualTo(1000));
            Assert.That(SegmentRuns.RunOf(Em, west).Count, Is.EqualTo(1), "the other stretch has another gauge");

            // An edit left as metre gauge, the road standard gauge again since: its undo leaves the road alone.
            UndoNetworkEditCommand Undo()
            {
                var undo = UndoNetworkEditCommand.ForSections(0, new[] { new SectionEdit(at, standard, now, 0, 0) }, TerraformContext.ScenarioEditor);
                UndoLedger.Keep(Em, undo.Issuer, 0, undo);
                undo.Apply(Em, 1);
                return undo;
            }

            UndoNetworkEditCommand back = Undo();
            Assert.That(back.Undone, Is.EqualTo(1), back.Reason);
            Assert.That(SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, at, RoadSpec.SnapRadius, out _)).TrackGaugeMm, Is.EqualTo(1435));
            Assert.That(Undo().Undone, Is.EqualTo(0), "changed since: it stays");
        }
    }
}
