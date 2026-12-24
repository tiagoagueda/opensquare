using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Road markings through their commands, and the lines' choices kept by the roads (issue #1406).</summary>
    public class RoadPaintCommandTests
    {
        sealed class Flat : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights) => System.Array.Fill(heights, 20f);

            public void Dispose()
            {
            }
        }

        World m_World;
        GameSetup m_Setup;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Road Paint Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Flat()), "Flat");
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget.Receive("grants:test", 100_000_000_00);
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            MapSession.Close();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        void Road(float3 a, float3 b, string preset = RoadPresets.LocalStreet)
        {
            var road = new BuildRoadCommand(Bezier3.Line(a, b), TerraformContext.Game, RoadPresets.Get(preset));
            road.Apply(Em, 1);
            Assert.That(road.SegmentsCreated, Is.GreaterThan(0), road.Reason);
        }

        /// <summary>A crossroads at (0, 0).</summary>
        Entity Crossroads()
        {
            Road(new float3(-200, 20, 0), new float3(200, 20, 0));
            Road(new float3(0, 20, -200), new float3(0, 20, 200));
            Entity node = RoadPaintSiting.JunctionAt(Em, float2.zero);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            return node;
        }

        static PaintSurfaceCommand Paint(SurfaceKind kind, string material, float2[] points, float width = 0f, string text = "") =>
            new PaintSurfaceCommand(kind, material, points, text, width, 0f, 1f);

        [Test]
        public void AJunctionGetsOneBoxOverIt()
        {
            Entity node = Crossroads();
            float2[] outline = RoadPaintSiting.BoxOutline(Em, node);
            Assert.That(outline, Is.Not.Null);
            Assert.That(SurfaceGeometry.Contains(outline, float2.zero), Is.True);

            PaintSurfaceCommand box = Paint(SurfaceKind.BoxJunction, RoadPaints.Yellow, outline);
            Assert.That(box.Validate(), Is.Null);
            Assert.That(box.Permission, Is.EqualTo(Permissions.RoadsBuild));
            box.Apply(Em, 1);
            Assert.That(box.Laid, Has.Length.EqualTo(1), box.Reason);
            Assert.That(RoadPaintSiting.BoxAt(Em, PersistentIds.Of(Em, node))?.Id, Is.EqualTo(box.Laid[0]));

            PaintSurfaceCommand again = Paint(SurfaceKind.BoxJunction, RoadPaints.Yellow, outline);
            again.Apply(Em, 1);
            Assert.That(again.Reason, Is.Not.Null, "one is enough");
            PaintSurfaceCommand away = Paint(SurfaceKind.BoxJunction, RoadPaints.Yellow, outline.Select(p => p * 0.1f + new float2(-100, 0)).ToArray());
            away.Apply(Em, 1);
            Assert.That(away.Reason, Is.Not.Null, "not along a road");
        }

        [Test]
        public void HatchingLiesBesideTheLanesOrClosesTurns()
        {
            Entity node = Crossroads();
            PaintSurfaceCommand road = Paint(SurfaceKind.Hatching, RoadPaints.White, new[] { new float2(-120, -2), new float2(-100, -2), new float2(-100, 2), new float2(-120, 2) });
            road.Apply(Em, 1);
            Assert.That(road.Reason, Is.Not.Null, "over the lanes of a road");

            LaneNetwork before = LaneNetworkSystem.Rebuild(Em).Network;
            // The corner between south and east: only the turns round it cross it.
            PaintSurfaceCommand corner = Paint(SurfaceKind.Hatching, RoadPaints.White, new[] { new float2(0.6f, -4.5f), new float2(4.5f, -4.5f), new float2(4.5f, -0.6f) });
            corner.Apply(Em, 2);
            Assert.That(corner.Reason, Is.Null);
            Assert.That(SurfaceLayerState.Find(Em).Get(corner.Laid[0]).Anchor.Kind, Is.EqualTo(SurfaceAnchorKind.Node));
            Assert.That(RoadPaintRules.SameHatching(Em, LaneNetworkSystem.Get(Em)), Is.False);
            LaneNetwork after = LaneNetworkSystem.Rebuild(Em).Network;
            Assert.That(after.Turns.Length, Is.LessThan(before.Turns.Length));
            Assert.That(RoadPaintRules.SameHatching(Em, LaneNetworkSystem.Get(Em)), Is.True);
            Assert.That(RoadPaintSiting.BoxOutline(Em, node), Is.Not.Null);
        }

        [Test]
        public void PaintGoesOnTheLaneItIsFor()
        {
            Crossroads();
            Assert.That(RoadPaintSiting.LaneAt(Em, new float2(-100, -1.5f), out RoadPaintSiting.LanePlace lane), Is.True);
            Assert.That(lane.Section.Lanes[lane.Strip].Type, Is.EqualTo(LaneType.Driving));
            PaintSurfaceCommand tint = Paint(SurfaceKind.LaneTint, RoadPaints.Red, RoadPaintSiting.LineOf(Em, lane), lane.Width);
            tint.Apply(Em, 1);
            Assert.That(tint.Reason, Is.Not.Null, "a car lane has no colour");

            PaintSurfaceCommand clear = Paint(SurfaceKind.KeepClear, RoadPaints.Yellow, new[] { lane.At, lane.At + new float2(12, 0) }, lane.Width);
            clear.Apply(Em, 1);
            Assert.That(clear.Laid, Has.Length.EqualTo(1), clear.Reason);

            PaintSurfaceCommand word = Paint(SurfaceKind.RoadText, RoadPaints.White, new[] { lane.At }, lane.Width, "SLOW");
            Assert.That(word.Permission, Is.EqualTo(Permissions.PropsPlace));
            word.Apply(Em, 1);
            Assert.That(SurfaceLayerState.Find(Em).Get(word.Laid[0]).Text, Is.EqualTo("SLOW"));
            PaintSurfaceCommand off = Paint(SurfaceKind.RoadText, RoadPaints.White, new[] { new float2(300, 300) }, 3f, "SLOW");
            off.Apply(Em, 1);
            Assert.That(off.Reason, Is.Not.Null, "only on roads");
            Assert.That(Paint(SurfaceKind.RoadText, RoadPaints.White, new[] { lane.At }, 3f, new string('A', 200)).Validate(), Is.Not.Null);
        }

        [Test]
        public void EdgeLinesAreRepaintedWithoutBuildingTheLanesAgain()
        {
            Road(new float3(-200, 20, 0), new float3(200, 20, 0), RoadPresets.LocalStreet);
            Entity segment = RoadNetworkEditor.FindSegment(Em, new float3(-100, 0, 0), 5f, out _);
            uint version = RoadNetworkEditor.GetVersion(Em), drawn = RoadNetworkEditor.GetDrawnVersion(Em);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, segment, SegmentCrossSection.Read(Em, segment).WithEdgeLine(EdgeLineChoice.Dashed),
                TerraformContext.Game, out TerraformResult _), Is.True);
            Assert.That(SegmentCrossSection.Read(Em, segment).EdgeLine, Is.EqualTo(EdgeLineChoice.Dashed));
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.EqualTo(version), "the lanes stay");
            Assert.That(RoadNetworkEditor.GetDrawnVersion(Em), Is.Not.EqualTo(drawn), "it is drawn again");
        }

        [Test]
        public void ARoadCrossedByAnotherKeepsItsEdgeLinesOnBothPieces()
        {
            Road(new float3(-200, 20, 0), new float3(200, 20, 0));
            Entity segment = RoadNetworkEditor.FindSegment(Em, new float3(-100, 0, 0), 5f, out _);
            RoadNetworkEditor.SetCrossSection(Em, segment, SegmentCrossSection.Read(Em, segment).WithEdgeLine(EdgeLineChoice.Dashed), TerraformContext.Game, out TerraformResult _);
            Road(new float3(0, 20, -200), new float3(0, 20, 200));
            foreach (float x in new[] { -100f, 100f })
            {
                Entity piece = RoadNetworkEditor.FindSegment(Em, new float3(x, 0, 0), 5f, out _);
                Assert.That(SegmentCrossSection.Read(Em, piece).EdgeLine, Is.EqualTo(EdgeLineChoice.Dashed), $"at {x} m");
            }
        }

        [Test]
        public void HatchingMovesWithItsRoadBeforeTheLanesAreBuilt()
        {
            Crossroads();
            PaintSurfaceCommand corner = Paint(SurfaceKind.Hatching, RoadPaints.White, new[] { new float2(0.6f, -4.5f), new float2(4.5f, -4.5f), new float2(4.5f, -0.6f) });
            corner.Apply(Em, 1);
            Assert.That(corner.Reason, Is.Null);
            var layer = m_World.CreateSystemManaged<SurfaceLayerSystem>();
            var lanes = m_World.CreateSystemManaged<LaneNetworkSystem>();
            Em.CreateSingleton(new SimClock());
            lanes.Update();
            Road(new float3(-100, 20, 0), new float3(-100, 20, 150));
            lanes.Update();
            LaneNetwork built = LaneNetworkSystem.Get(Em).Network;
            layer.Update();
            lanes.Update();
            Assert.That(LaneNetworkSystem.Get(Em).Network, Is.SameAs(built), "built once for one edit");
        }

        [Test]
        public void EdgeLinesAndStopLinesAreSaved()
        {
            Entity node = Crossroads();
            Entity segment = RoadNetworkEditor.FindSegment(Em, new float3(-100, 0, 0), 5f, out _);
            RoadNetworkEditor.SetCrossSection(Em, segment, SegmentCrossSection.Read(Em, segment).WithEdgeLine(EdgeLineChoice.Solid), TerraformContext.Game, out TerraformResult _);
            JunctionEditor.SetArm(Em, node, segment, new ArmSettings { StopBack = 200, Crossing = CrossingRule.None });
            Assert.That(JunctionEditor.GetArm(Em, node, segment).StopBack, Is.EqualTo(ArmSettings.MaxStopBack), "held to its range");
            var sections = new SaveSection[] { new RoadSaveSection(), new JunctionSaveSection(), new RoadPaintSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, new List<string>());
            using var loaded = new World("Road Paint Loaded World");
            EntityManager em = loaded.EntityManager;
            var warnings = new List<string>();
            WorldSaver.Restore(em, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
            Entity road = RoadNetworkEditor.FindSegment(em, new float3(-100, 0, 0), 5f, out _);
            Assert.That(SegmentCrossSection.Read(em, road).EdgeLine, Is.EqualTo(EdgeLineChoice.Solid));
            ArmSettings arm = JunctionEditor.GetArm(em, RoadNetworkEditor.FindNode(em, float3.zero, 5f), road);
            Assert.That(arm.StopBack, Is.EqualTo(ArmSettings.MaxStopBack));
            Assert.That(arm.Crossing, Is.EqualTo(CrossingRule.None), "with what the junctions' own section keeps");
        }

        [Test]
        public void TheToolsAskForTheirOffices()
        {
            Assert.That(ToolPermissions.For("paint.box"), Is.EqualTo(Permissions.RoadsBuild));
            Assert.That(ToolPermissions.For("paint.text"), Is.EqualTo(Permissions.PropsPlace));
        }
    }
}
