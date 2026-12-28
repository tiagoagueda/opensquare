using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Networks.Parallel;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Issue #886: the grid, roundabout, rebuild and parallel commands check the whole bill (the road with
    /// its earthworks, bridges, tunnels and walls) before they build, as the road command does since #619;
    /// a narrowed walled road brings its walls in (#571); and the roundabout search through the spatial
    /// index finds what the scan finds (#566). On a 40 m hill, so every road over it has earthworks.
    /// </summary>
    public class RoadWholeBillTests
    {
        /// <summary>Flat ground at 20 m with a 40 m hill centred on the origin (as in RoadGradingTests).</summary>
        sealed class Hill : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + 40f * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        GameSetup m_Setup;

        EntityManager Em => m_World.EntityManager;

        static TerrainMap Map => MapSession.Current;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Whole Bill Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Hill()), "Hill");
            WaterworksSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            WaterworksSession.Reset();
            MapSession.Close();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        /// <summary>A game's budget left with exactly <paramref name="cents"/>.</summary>
        static MunicipalBudget BudgetOf(long cents)
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            long over = budget.BalanceCents - cents;
            if (over > 0) budget.Pay("construction:roads", over);
            else if (over < 0) budget.Receive("grants:test", -over);
            Assert.That(budget.BalanceCents, Is.EqualTo(cents));
            return budget;
        }

        /// <summary>Whether the ground at a point is as nature left it (nothing graded there).</summary>
        static bool Untouched(float x, float z) => math.abs(Map.HeightAt(new float2(x, z)) - Map.BaseHeightAt(new float2(x, z))) < 0.01f;

        [Test]
        [Category(TestCategories.Slow)]
        public void TheCityMustAffordAGridsEarthworksBeforeItIsBuilt()
        {
            // Two by two blocks of 100 m over the hilltop: its middle streets cross it.
            var grid = new StreetGrid(0f, 0f, 0f, 2, 2, 100f, 100f);
            CrossSection street = RoadNetworkEditor.DefaultCrossSection();
            long bare = 0, whole = 0;
            foreach (StreetGrid.Street s in grid.Streets())
            {
                Bezier3 curve = BuildRoadGridCommand.CurveOf(s);
                RoadPlan plan = RoadNetworkEditor.Plan(Em, curve, street, RoadVerticalMode.FollowTerrain, TerraformContext.Game);
                Assert.That(plan.Valid, Is.True);
                long road = UtilityEditor.RoadBuildCost(street, curve, curve.Length()).Total;
                bare += road;
                whole += math.max(road, (long)math.round(plan.TotalCost * 100.0));
            }

            Assert.That(whole, Is.GreaterThan(bare + 200_00), "the earthworks are part of the bill");
            MunicipalBudget budget = BudgetOf(whole - 100_00); // more than the bare streets, less than the whole
            long before = budget.BalanceCents;

            var refused = new BuildRoadGridCommand(grid, null, null, TerraformContext.Game);
            refused.Apply(Em, 1);
            Assert.That(refused.Reason, Is.Not.Null);
            Assert.That(refused.SegmentsCreated, Is.EqualTo(0));
            Assert.That(budget.BalanceCents, Is.EqualTo(before), "nothing paid");
            Assert.That(Untouched(0f, 0f), Is.True, "the hill untouched");

            budget.Receive("grants:test", 200_00);
            var paid = new BuildRoadGridCommand(grid, null, null, TerraformContext.Game);
            paid.Apply(Em, 2);
            Assert.That(paid.SegmentsCreated, Is.GreaterThan(0));
        }

        [Test]
        public void TheCityMustAffordARoundaboutsEarthworksBeforeItIsBuilt()
        {
            // On the hill's side, where the ground falls about 10 m across the ring.
            var at = new float3(90f, 0f, 0f);
            RoundaboutPlan plan = RoadNetworkEditor.PlanRoundabout(Em, at, RoundaboutSize.SingleLane);
            Assert.That(plan.Valid, Is.True);
            TerraformResult earth = RoadNetworkEditor.EstimateRoundaboutEarthworks(plan, TerraformContext.Game);
            Assert.That(earth.Cost, Is.GreaterThan(200.0), "the ring is graded");
            Assert.That(Untouched(90f, plan.Spec.CentreRadius), Is.True, "an estimate grades nothing");
            long bare = plan.Construction.Total;
            long whole = bare + (long)math.round(earth.Cost * 100.0);
            Assert.That(plan.TotalCost * 100.0, Is.EqualTo(whole).Within(1.0));

            MunicipalBudget budget = BudgetOf(whole - 100_00);
            Assert.That(budget.BalanceCents, Is.GreaterThan(bare), "the ring alone is affordable");
            long before = budget.BalanceCents;

            var refused = new BuildRoundaboutCommand(at, RoundaboutSize.SingleLane, TerraformContext.Game);
            refused.Apply(Em, 1);
            Assert.That(refused.Reason, Is.Not.Null);
            Assert.That(refused.Built, Is.False);
            Assert.That(budget.BalanceCents, Is.EqualTo(before), "nothing paid");
            Assert.That(RoadNetworkEditor.FindSegment(Em, at, 30f, out _), Is.EqualTo(Entity.Null), "nothing built");

            budget.Receive("grants:test", 200_00);
            var paid = new BuildRoundaboutCommand(at, RoundaboutSize.SingleLane, TerraformContext.Game);
            paid.Apply(Em, 2);
            Assert.That(paid.Reason, Is.Null);
            Assert.That(paid.Built, Is.True);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheCityMustAffordARebuildsEarthworksBeforeItIsRebuilt()
        {
            // A street through the hilltop, built free; then widened to an avenue in a game.
            Bezier3 line = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));
            var built = new BuildRoadCommand(line, TerraformContext.ScenarioEditor, RoadPresets.Get(RoadPresets.LocalStreet)) { KeepWhole = true };   // in one piece over the hill (#1345)
            built.Apply(Em, 1);
            Assert.That(built.SegmentsCreated, Is.EqualTo(1));
            Entity segment = RoadNetworkEditor.FindSegment(Em, float3.zero, 5f, out _);
            CrossSection old = SegmentCrossSection.Read(Em, segment);
            CrossSection avenue = RoadPresets.Get(RoadPresets.Avenue);
            Assert.That(avenue.HalfWidth, Is.GreaterThan(old.HalfWidth + 1f));

            long bare = RoadCosts.Upgrade(old, avenue, Em.GetComponentData<RoadSegment>(segment).Length).Total;
            Assert.That(RoadNetworkEditor.PlanCrossSection(Em, segment, avenue, TerraformContext.Game, out TerraformResult earth, out RoadGrading.StructureResult works), Is.True);
            long traffic = RoadBills.TrafficManagementCents(Em, old, avenue, bare, TerraformContext.Game, false); // a lane stays open (#730)
            long whole = bare + traffic + (long)math.round((earth.Cost + works.Cost) * 100.0);
            Assert.That(whole, Is.GreaterThan(bare + 200_00), "the wider cutting is part of the bill");
            float edge = Map.HeightAt(new float2(0f, avenue.HalfWidth - 0.5f));

            MunicipalBudget budget = BudgetOf(whole - 100_00);
            long before = budget.BalanceCents;
            var refused = new SetCrossSectionCommand(float3.zero, avenue, TerraformContext.Game);
            refused.Apply(Em, 1);
            Assert.That(refused.Reason, Is.Not.Null);
            Assert.That(refused.Applied, Is.False);
            Assert.That(budget.BalanceCents, Is.EqualTo(before), "nothing paid");
            Assert.That(SegmentCrossSection.HalfWidth(Em, segment), Is.EqualTo(old.HalfWidth).Within(1e-3f), "the road as it was");
            Assert.That(Map.HeightAt(new float2(0f, avenue.HalfWidth - 0.5f)), Is.EqualTo(edge).Within(1e-3f), "the cutting as it was");

            budget.Receive("grants:test", 200_00);
            var paid = new SetCrossSectionCommand(float3.zero, avenue, TerraformContext.Game);
            paid.Apply(Em, 2);
            Assert.That(paid.Reason, Is.Null);
            Assert.That(paid.Applied, Is.True);
        }

        [Test]
        public void TheCityMustAffordAParallelRoadsEarthworksBeforeItIsBuilt()
        {
            Bezier3 line = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));
            var guide = new List<PlanarCubic> { BuildParallelCommand.ToPlanar(line) };
            var template = new ParallelTemplate("t", "t", new[] { ParallelStrand.Road(RoadPresets.LocalStreet, 0) });
            CrossSection street = ParallelStrandCatalog.Road(RoadPresets.LocalStreet);
            RoadPlan plan = RoadNetworkEditor.Plan(Em, line, street, RoadVerticalMode.FollowTerrain, TerraformContext.Game);
            long bare = UtilityEditor.RoadBuildCost(street, line, line.Length()).Total;
            long whole = (long)math.round(plan.TotalCost * 100.0);
            Assert.That(whole, Is.GreaterThan(bare + 400_00), "the earthworks are part of the bill");

            MunicipalBudget budget = BudgetOf(bare + (whole - bare) / 2);
            long before = budget.BalanceCents;
            var refused = new BuildParallelCommand(guide, template, RoadVerticalMode.FollowTerrain, TerraformContext.Game, false, false);
            refused.Apply(Em, 1);
            Assert.That(refused.Reason, Is.Not.Null);
            Assert.That(refused.RoadSegments, Is.EqualTo(0));
            Assert.That(budget.BalanceCents, Is.EqualTo(before), "nothing paid");
            Assert.That(Untouched(0f, 0f), Is.True, "the hill untouched");

            budget.Receive("grants:test", whole);
            var paid = new BuildParallelCommand(guide, template, RoadVerticalMode.FollowTerrain, TerraformContext.Game, false, false);
            paid.Apply(Em, 2);
            Assert.That(paid.Reason, Is.Null);
            Assert.That(paid.RoadSegments, Is.GreaterThan(0));
        }

        /// <summary>#571: an avenue built with walls through the hilltop, narrowed to a street: its walls come in to the new kerbs.</summary>
        [Test]
        public void ANarrowedWalledRoadBringsItsWallsIn()
        {
            Bezier3 line = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));
            CrossSection avenue = RoadPresets.Get(RoadPresets.Avenue), street = RoadPresets.Get(RoadPresets.LocalStreet);
            var build = new BuildRoadCommand(line, TerraformContext.ScenarioEditor, avenue, shape: new RoadShape { Walls = true });
            build.Apply(Em, 1);
            Assert.That(build.SegmentsCreated, Is.EqualTo(1));
            Entity segment = RoadNetworkEditor.FindSegment(Em, float3.zero, 5f, out _);
            ulong id = Em.GetComponentData<OpenSquare.Core.Saving.PersistentId>(segment).Value;
            Waterworks works = WaterworksSession.Current;
            Assert.That(works.RoadWallsOf(id), Is.Not.Empty, "the cutting is walled");
            float road = Map.HeightAt(float2.zero);

            // Where an old wall stands: the ground it holds, and the strip inside it at the road's level.
            WaterWall old = works.RoadWallsOf(id)[0];
            int mid = old.Xs.Length / 2;
            float wx = old.Xs[mid], side = math.sign(old.Zs[mid]);
            float level = Map.HeightAt(new float2(wx, 0f));
            float between = (street.HalfWidth + avenue.HalfWidth) * 0.5f + Waterworks.RoadWallOffsetM;
            float held = Map.HeightAt(new float2(wx, side * (avenue.HalfWidth + Waterworks.RoadWallOffsetM + 1f)));
            Assert.That(Map.HeightAt(new float2(wx, side * between)), Is.EqualTo(level).Within(0.05f), "the avenue's bed");
            Assert.That(math.abs(held - level), Is.GreaterThan(0.2f), "a step the wall holds");

            var narrow = new SetCrossSectionCommand(float3.zero, street, TerraformContext.ScenarioEditor);
            narrow.Apply(Em, 2);
            Assert.That(narrow.Applied, Is.True);
            Assert.That(works.IsWalledRoad(id), Is.True);
            List<WaterWall> walls = works.RoadWallsOf(id);
            Assert.That(walls, Is.Not.Empty, "walls at the new kerbs");
            float wallAt = street.HalfWidth + Waterworks.RoadWallOffsetM;
            foreach (WaterWall w in walls)
            {
                for (int k = 0; k < w.Zs.Length; k++)
                {
                    Assert.That(math.abs(w.Zs[k]), Is.EqualTo(wallAt).Within(0.5f), "at the street's kerb, not the avenue's");
                }
            }

            // Between the new walls and where the old ones stood, the ground is back at what the old wall held.
            Assert.That(Map.HeightAt(new float2(wx, side * between)), Is.EqualTo(held).Within(0.05f));
            Assert.That(Map.HeightAt(float2.zero), Is.EqualTo(road).Within(0.01f), "the road bed stays");
        }

        /// <summary>#566: under the spatial index the roundabout search looks only near the ring, and finds what the scan finds.</summary>
        [Test]
        public void TheRoundaboutSearchThroughTheIndexFindsWhatTheScanFinds()
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-300, 0, 600), new float3(300, 0, 600)));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, 300), new float3(0, 0, 900)));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-300, 0, -600), new float3(300, 0, -600)));
            foreach (float3 at in new[] { new float3(0, 0, 600), new float3(100, 0, 600), new float3(0, 0, -600), new float3(500, 0, 0) })
            {
                RoundaboutPlan scan = RoadNetworkEditor.PlanRoundabout(Em, at, RoundaboutSize.SingleLane);
                RoundaboutPlan indexed = RoadNetworkEditor.WithSpatialIndex(Em, () => RoadNetworkEditor.PlanRoundabout(Em, at, RoundaboutSize.SingleLane));
                Assert.That(indexed.Issue, Is.EqualTo(scan.Issue), $"at {at}");
                Assert.That(indexed.RoadsTaken, Is.EqualTo(scan.RoadsTaken), $"at {at}");
                Assert.That(indexed.ArmAngles, Is.EqualTo(scan.ArmAngles), $"at {at}");
            }
        }
    }
}
