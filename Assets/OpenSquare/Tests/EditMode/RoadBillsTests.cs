using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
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
        public void TheCardShowsTheRebuildsWholePrice()
        {
            Bezier3 line = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));
            var road = new BuildRoadCommand(line, TerraformContext.ScenarioEditor, RoadPresets.Get(RoadPresets.LocalStreet));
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
    }
}
