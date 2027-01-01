using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The price card shows the whole price of a roundabout and of a rebuild (M13 wave 2, after #886):
    /// <see cref="RoadBills"/> gives what the card shows, and the command builds with exactly that
    /// much money and refuses with a cent less. On a 40 m hill, so the work has earthworks.
    /// </summary>
    public class RoadBillsTests
    {
        /// <summary>Flat ground at 20 m with a 40 m hill centred on the origin (as in RoadWholeBillTests).</summary>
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

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Road Bills Test World");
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

        [Test]
        public void TheCardShowsTheRoundaboutsWholePrice()
        {
            var at = new float3(90f, 0f, 0f);
            RoundaboutPlan plan = RoadNetworkEditor.PlanRoundabout(Em, at, RoundaboutSize.SingleLane);
            Assert.That(plan.Valid, Is.True);
            long bill = RoadBills.RoundaboutCents(plan, TerraformContext.Game);
            Assert.That(bill, Is.GreaterThan(plan.Construction.Total + 200_00), "the earthworks are on the card");
            Assert.That(RoadBills.RoundaboutCents(plan, TerraformContext.ScenarioEditor), Is.Zero, "the editor builds for nothing");

            MunicipalBudget budget = BudgetOf(bill - 1);
            var refused = new BuildRoundaboutCommand(at, RoundaboutSize.SingleLane, TerraformContext.Game);
            refused.Apply(Em, 1);
            Assert.That(refused.Built, Is.False, "a cent short of the card's price");

            budget.Receive("grants:test", 1);
            var built = new BuildRoundaboutCommand(at, RoundaboutSize.SingleLane, TerraformContext.Game);
            built.Apply(Em, 2);
            Assert.That(built.Reason, Is.Null);
            Assert.That(built.Built, Is.True, "the card's price is enough");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheCardShowsTheRebuildsWholePrice()
        {
            Bezier3 line = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));
            var road = new BuildRoadCommand(line, TerraformContext.ScenarioEditor, RoadPresets.Get(RoadPresets.LocalStreet)) { KeepWhole = true };   // in one piece over the hill (#1345)
            road.Apply(Em, 1);
            Entity segment = RoadNetworkEditor.FindSegment(Em, float3.zero, 5f, out _);
            CrossSection old = SegmentCrossSection.Read(Em, segment);
            CrossSection avenue = RoadPresets.Get(RoadPresets.Avenue);
            long bare = RoadCosts.Upgrade(old, avenue, Em.GetComponentData<RoadSegment>(segment).Length).Total;
            long bill = RoadBills.RebuildCents(Em, segment, avenue, TerraformContext.Game, false);
            Assert.That(bill, Is.GreaterThan(bare + 200_00), "the wider cutting is on the card");

            MunicipalBudget budget = BudgetOf(bill - 1);
            var refused = new SetCrossSectionCommand(float3.zero, avenue, TerraformContext.Game);
            refused.Apply(Em, 2);
            Assert.That(refused.Applied, Is.False, "a cent short of the card's price");

            budget.Receive("grants:test", 1);
            var rebuilt = new SetCrossSectionCommand(float3.zero, avenue, TerraformContext.Game);
            rebuilt.Apply(Em, 3);
            Assert.That(rebuilt.Reason, Is.Null);
            Assert.That(rebuilt.Applied, Is.True, "the card's price is enough");
        }

        [Test]
        public void TheCardShowsAStreetsWholePrice()
        {
            // A street over the hill: its earthworks are paid after it is built, and are on the card.
            Bezier3 line = Bezier3.Line(new float3(-150, 0, 0), new float3(150, 0, 0));
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            long bill = RoadBills.RoadCents(Em, line, street, RoadVerticalMode.FollowTerrain, TerraformContext.Game);
            Assert.That(bill, Is.GreaterThan(0));
            Assert.That(RoadBills.RoadCents(Em, line, street, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor), Is.Zero);

            MunicipalBudget budget = BudgetOf(bill - 1);
            var refused = new BuildRoadCommand(line, TerraformContext.Game, street);
            refused.Apply(Em, 1);
            Assert.That(refused.SegmentsCreated, Is.Zero, "a cent short of the card's price");

            budget.Receive("grants:test", 1);
            var built = new BuildRoadCommand(line, TerraformContext.Game, street);
            built.Apply(Em, 2);
            Assert.That(built.Reason, Is.Null);
            Assert.That(built.SegmentsCreated, Is.GreaterThan(0), "the card's price is enough");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheCardShowsAGridsWholePrice()
        {
            var grid = new StreetGrid(0f, 0f, 0f, 2, 2, 100f, 100f);
            long bill = RoadBills.GridCents(Em, grid, null, null, TerraformContext.Game);
            Assert.That(bill, Is.GreaterThan(0));
            Assert.That(RoadBills.GridCents(Em, grid, null, null, TerraformContext.ScenarioEditor), Is.Zero);

            MunicipalBudget budget = BudgetOf(bill - 1);
            var refused = new BuildRoadGridCommand(grid, null, null, TerraformContext.Game);
            refused.Apply(Em, 1);
            Assert.That(refused.SegmentsCreated, Is.Zero, "a cent short of the card's price");

            budget.Receive("grants:test", 1);
            var built = new BuildRoadGridCommand(grid, null, null, TerraformContext.Game);
            built.Apply(Em, 2);
            Assert.That(built.SegmentsCreated, Is.GreaterThan(0), "the card's price is enough");
        }

        [Test]
        public void TheGridCardPricesFromThePlansItAlreadyMade()
        {
            // The card plans each street once for its preview and prices the grid from those plans.
            var grid = new StreetGrid(0f, 0f, 0f, 2, 2, 100f, 100f);
            CrossSection inner = RoadPresets.Get(RoadPresets.LocalStreet), edge = RoadPresets.Get(RoadPresets.Avenue);
            var plans = new System.Collections.Generic.List<RoadPlan>();
            foreach (StreetGrid.Street street in grid.Streets())
            {
                plans.Add(RoadNetworkEditor.Plan(Em, BuildRoadGridCommand.CurveOf(street), street.Edge ? edge : inner,
                    RoadVerticalMode.FollowTerrain, TerraformContext.Game));
            }

            Assert.That(RoadBills.GridCents(plans, grid, inner, edge, TerraformContext.Game),
                Is.EqualTo(RoadBills.GridCents(Em, grid, inner, edge, TerraformContext.Game)), "the card's price is the command's");
            Assert.That(RoadBills.GridCents(plans, grid, inner, edge, TerraformContext.ScenarioEditor), Is.Zero);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheGridCardAndTheCommandAskTheSameWithTwoSections()
        {
            // The card (RoadTool's grid) prices the grid with the inner and the edge streets as the command does.
            var grid = new StreetGrid(0f, 0f, 0f, 2, 2, 100f, 100f);
            CrossSection inner = RoadPresets.Get(RoadPresets.LocalStreet), edge = RoadPresets.Get(RoadPresets.Avenue);
            long bill = RoadBills.GridCents(Em, grid, inner, edge, TerraformContext.Game);
            Assert.That(bill, Is.GreaterThan(RoadBills.GridCents(Em, grid, inner, inner, TerraformContext.Game)), "the avenues cost more");

            MunicipalBudget budget = BudgetOf(bill - 1);
            var refused = new BuildRoadGridCommand(grid, inner, edge, TerraformContext.Game);
            refused.Apply(Em, 1);
            Assert.That(refused.SegmentsCreated, Is.Zero, "a cent short of the card's price");

            budget.Receive("grants:test", 1);
            var built = new BuildRoadGridCommand(grid, inner, edge, TerraformContext.Game);
            built.Apply(Em, 2);
            Assert.That(built.SegmentsCreated, Is.GreaterThan(0), "the card's price is enough");
        }

        [Test]
        public void TheStateAsksFallbackEstimateIsTheStreetsBareBill()
        {
            // LobbyForWorksCommand's estimate with none given: RoadBills.StreetCents of no plan, the paving alone.
            Bezier3 line = Bezier3.Line(new float3(-150, 20, 0), new float3(150, 60, 0));
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            Bezier3 flat = line;
            flat.A.y = flat.B.y = flat.C.y = flat.D.y = 0f;
            Assert.That(RoadBills.StreetCents(null, street, line), Is.EqualTo(UtilityEditor.RoadBuildCost(street, flat, flat.Length()).Total));
        }

        [Test]
        public void ABuiltGridCanBeUndoneWithinTheMinute()
        {
            BudgetOf(100_000_000_00);
            var grid = new StreetGrid(300f, 300f, 0f, 2, 1, 100f, 100f);
            var built = new BuildRoadGridCommand(grid, null, null, TerraformContext.Game);
            built.Apply(Em, 1);
            Assert.That(built.SegmentsCreated, Is.GreaterThan(0), built.Reason);
            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(built, 0, 1, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.StreetGrid));
            Assert.That(entry.Inverse.Validate(), Is.Null);
        }

        [Test]
        public void TheBulldozeCardsRoadsAreThePriceTheBulldozeGivesBack()
        {
            BudgetOf(100_000_000_00);
            var road = new BuildRoadCommand(Bezier3.Line(new float3(300, 0, 300), new float3(400, 0, 300)), TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));
            road.Apply(Em, 1);
            Assert.That(road.SegmentsCreated, Is.GreaterThan(0), road.Reason);
            var point = new float3(350, 0, 300);
            var item = new AreaBulldoze.Item(DemolitionFilter.Roads, new BulldozeRoadCommand(point, 0.1f), Bezier3.Line(new float3(300, 0, 300), new float3(400, 0, 300)), 4f);

            AreaBill bill = AreaBulldozeBill.Of(Em, new[] { item });
            Assert.That(bill.Roads, Is.EqualTo(1));
            Assert.That(bill.BuyBacks, Is.Zero);
            Assert.That(bill.NetCents, Is.EqualTo(bill.RoadRefundCents), "nothing else to pay");
            MunicipalBudget budget = EconomySession.Current.Budget;
            long before = budget.BalanceCents;
            var bulldoze = new BulldozeRoadCommand(point, 0.1f);
            bulldoze.Apply(Em, 2);
            Assert.That(bulldoze.Removed, Is.True, bulldoze.Reason);
            Assert.That(budget.BalanceCents - before, Is.EqualTo(bill.RoadRefundCents), "the card's sum is the sum paid");
        }

        [Test]
        public void AnAreaBillWithNothingPricedIsEmpty()
        {
            AreaBill none = AreaBulldozeBill.Of(Em, new System.Collections.Generic.List<AreaBulldoze.Item>());
            Assert.That(none.Priced, Is.False);
            Assert.That(none.NetCents, Is.Zero);
            var some = new AreaBill(1, 500, 1, 200, 1, 100);
            Assert.That(some.NetCents, Is.EqualTo(200), "the roads' refund less the buy-back and the survey");
            Assert.That(new AreaBill(1, 500, 1, 200, 1, 100, relayCents: 150).NetCents, Is.EqualTo(50), "and the roads relaid where a canal goes");
        }

        /// <summary>Issue #1786: a neighbour shares the cost of the mains beside its border, so the works say where they are.</summary>
        [Test]
        public void MainsLaidUnderStreetsAreWorksWithAPlace()
        {
            UtilityRules rules = UtilityRules.Current;
            UtilityRules.Current = null;
            try
            {
                new BuildRoadCommand(Bezier3.Line(new float3(-300, 0, 500), new float3(-100, 0, 500)), TerraformContext.ScenarioEditor).Apply(Em, 1);
                MunicipalBudget budget = BudgetOf(5_000_000_00);
                var one = new LayRoadUtilityCommand(new float3(-200, 0, 500), UtilityKind.Power, 4);
                one.Apply(Em, 2);
                Assert.That(one.CostCents, Is.GreaterThan(0));
                var area = new FillAreaMainsCommand(-320, 480, -80, 520, 0f, new[] { UtilityKind.Water }, new ushort[] { 150 }, true, false);
                area.Apply(Em, 3);
                Assert.That(area.Laid, Is.GreaterThan(0), area.Reason);
                Assert.That(budget.Works.Count, Is.EqualTo(2));
                foreach (MonthWork work in budget.Works)
                {
                    Assert.That(work.X, Is.InRange(-300f, -100f));
                    Assert.That(work.Z, Is.EqualTo(500f).Within(1f));
                }
            }
            finally
            {
                UtilityRules.Current = rules;
            }
        }
    }
}
