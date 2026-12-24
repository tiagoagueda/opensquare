using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Plazas, painted ground, stairs and freehand paths through their commands (issues #701 and #702), on a slope.</summary>
    public class SurfaceCommandTests
    {
        /// <summary>Flat at 20 m to x = 0, then up at 45 %.</summary>
        sealed class Slope : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    float x = map.Min.x + gi * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + math.max(0f, x) * 0.45f;
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        GameSetup m_Setup;
        MunicipalBudget m_Budget;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Surface Commands Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Slope()), "Slope");
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            m_Budget.Receive("grants:test", 100_000_000_00);
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            MapSession.Close();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        static float2[] Square(float x, float z, float side) => new[] { new float2(x, z), new float2(x + side, z), new float2(x + side, z + side), new float2(x, z + side) };

        [Test]
        public void APlazaIsPaidForListedAndUndoneWhole()
        {
            long before = m_Budget.BalanceCents;
            var plaza = new PaintSurfaceCommand(SurfaceKind.Plaza, SurfaceMaterials.Setts, Square(-300, 0, 30), 0f, 0f, 1f, false);
            Assert.That(plaza.Validate(), Is.Null);
            plaza.Apply(Em, 1);
            Assert.That(plaza.Reason, Is.Null);
            Assert.That(plaza.CostCents, Is.GreaterThan(0));
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(before - plaza.CostCents));
            Assert.That(SurfaceLayerState.Find(Em).Walkable().Count, Is.EqualTo(1));

            var over = new PaintSurfaceCommand(SurfaceKind.Plaza, SurfaceMaterials.Setts, Square(-280, 10, 30), 0f, 0f, 1f, false);
            over.Apply(Em, 1);
            Assert.That(over.Reason, Is.Not.Null, "one plaza lies in another's way");

            Assert.That(BuildUndo.EntryFor(over, 0, 1, 0.0), Is.Null);
            var refusedCopy = (PaintSurfaceCommand)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PaintSurfaceCommand));
            Assert.That(BuildUndo.EntryFor(refusedCopy, 0, 1, 0.0), Is.Null, "a session's copy, which no constructor made, refused");

            SurfaceItem item = SurfaceLayerState.Find(Em).Get(plaza.Laid[0]);
            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(plaza, item.BuiltMs, 1, 0.0);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.SurfacePaint));
            entry.Inverse.Apply(Em, 2);
            Assert.That(entry.Inverse.Undone, Is.EqualTo(1));
            Assert.That(SurfaceLayerState.Find(Em).Count, Is.Zero);
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(before));
        }

        [Test]
        public void AStripAlongAStreetLiesOnItAndPaintMayCrossAnything()
        {
            var road = new BuildRoadCommand(Bezier3.Line(new float3(-400, 20, 200), new float3(-200, 20, 200)), TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));
            road.Apply(Em, 1);
            Assert.That(road.SegmentsCreated, Is.EqualTo(1), road.Reason);
            var strip = new PaintSurfaceCommand(SurfaceKind.Strip, SurfaceMaterials.Pavers, new[] { new float2(-350, 200), new float2(-250, 200) }, 2f, 0f, 1f, false);
            strip.Apply(Em, 1);
            Assert.That(strip.Laid, Has.Length.EqualTo(1), strip.Reason);
            Assert.That(SurfaceLayerState.Find(Em).Get(strip.Laid[0]).Anchor.Kind, Is.EqualTo(SurfaceAnchorKind.Segment));

            var plaza = new PaintSurfaceCommand(SurfaceKind.Plaza, SurfaceMaterials.Setts, Square(-310, 185, 30), 0f, 0f, 1f, false);
            plaza.Apply(Em, 1);
            Assert.That(plaza.Reason, Is.Not.Null, "no plaza over a carriageway");

            new RemoveSurfaceCommand(strip.Laid[0]).Apply(Em, 2);
            Assert.That(SurfaceLayerState.Find(Em).Count, Is.Zero);
        }

        [Test]
        public void StairsClimbWhereAFootpathCannot()
        {
            Bezier3 up = Bezier3.Line(new float3(50, 42.5f, 0), new float3(110, 69.5f, 0)); // 45 %
            RoadPlan stairs = RoadNetworkEditor.Plan(Em, up, RoadPresets.Get(RoadPresets.Stairs), RoadVerticalMode.FollowTerrain, TerraformContext.Game);
            RoadPlan path = RoadNetworkEditor.Plan(Em, up, RoadPresets.Get(RoadPresets.Footpath), RoadVerticalMode.FollowTerrain, TerraformContext.Game);
            Assert.That(stairs.Valid, Is.True, stairs.Issue.ToString());
            Assert.That(stairs.MaxGrade, Is.EqualTo(StairRules.MaxGrade));
            Assert.That(path.MaxGrade, Is.LessThan(stairs.MaxGrade));

            var build = new BuildRoadCommand(up, TerraformContext.Game, RoadPresets.Get(RoadPresets.Stairs));
            build.Apply(Em, 1);
            Assert.That(build.SegmentsCreated, Is.EqualTo(1), build.Reason);
            Entity segment = RoadNetworkEditor.FindSegment(Em, new float3(80, 0, 0), 5f, out _);
            Assert.That(SegmentCrossSection.Read(Em, segment).IsStairs, Is.True, "read back from its preset");
        }

        [Test]
        public void AFreehandPathIsBuiltPaidAndUndoneAsOne()
        {
            var trail = new System.Collections.Generic.List<float2>();
            for (int i = 0; i <= 100; i++) FreePaths.Extend(trail, new float2(-500 + 2 * i, -300 + 20 * math.sin(i * 0.08f)));
            Bezier3[] pieces = FreePaths.Fit(trail).ToArray();
            long before = m_Budget.BalanceCents;
            var path = new BuildFreePathCommand(pieces, null, TerraformContext.Game);
            Assert.That(path.Validate(), Is.Null);
            path.Apply(Em, 1);
            Assert.That(path.PiecesRefused, Is.Zero, path.Reason);
            Assert.That(path.SegmentsCreated, Is.EqualTo(pieces.Length));
            Assert.That(m_Budget.BalanceCents, Is.LessThan(before));
            using (EntityQuery nodes = Em.CreateEntityQuery(typeof(RoadNode)))
            {
                Assert.That(nodes.CalculateEntityCount(), Is.EqualTo(pieces.Length + 1), "the pieces join end to end");
            }

            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(path, 0, 1, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Count, Is.EqualTo(pieces.Length));
        }

        [Test]
        public void OnlyPathsAreDrawnFreehand()
        {
            var piece = new[] { Bezier3.Line(new float3(-500, 0, 0), new float3(-460, 0, 0)) };
            Assert.That(new BuildFreePathCommand(piece, RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.Game).Validate(), Is.Not.Null);
            Assert.That(new BuildFreePathCommand(new Bezier3[0], null, TerraformContext.Game).Validate(), Is.Not.Null);
            Assert.That(new BuildFreePathCommand(Enumerable.Repeat(piece[0], FreePaths.MaxPieces + 1).ToArray(), null, TerraformContext.Game).Validate(), Is.Not.Null);
            Assert.That(new BuildFreePathCommand(piece, RoadPresets.Get(RoadPresets.Stairs), TerraformContext.Game).Validate(), Is.Null);
        }

        [Test]
        public void TheToolsAskForTheirOffices()
        {
            Assert.That(ToolPermissions.For("surface.plaza"), Is.EqualTo(Permissions.RoadsBuild));
            Assert.That(ToolPermissions.For("surface.area"), Is.EqualTo(Permissions.PropsPlace));
            Assert.That(ToolPermissions.For("road.freepath"), Is.EqualTo(Permissions.RoadsBuild));
        }
    }
}
