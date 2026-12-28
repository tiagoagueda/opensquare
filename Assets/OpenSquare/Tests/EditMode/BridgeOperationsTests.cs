using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A bridge over its life in a world (#1765): one bridge across its segments and decks, the daily step, its save,
    /// the works and limits a player orders, widening, a new design in its place, second decks, demolition and undo.
    /// </summary>
    public class BridgeOperationsTests
    {
        /// <summary>Ground at 60 m with a valley 40 m deep centred on the origin.</summary>
        sealed class Valley : IHeightSource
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
                    heights[(j << HeightTile.Shift) + i] = 60f - 40f * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);
        static readonly float3 Middle = new float3(0f, 60f, 0f);

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;
        static long Today => Start / GameCalendar.MsPerDay;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Bridge Operations Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Valley()), "Valley");
            BridgeUpkeepSession.Reset();
            Em.SetComponentData(Em.CreateEntity(typeof(SimClock)), SimClock.Create(7, Start));
        }

        [TearDown]
        public void TearDown()
        {
            BridgeUpkeepSession.Reset();
            DisasterDamage.Reset();
            MapSession.Close();
            RoadEngineering.Reset();
            BridgeRules.Current = null;
            BridgeUpkeep.Current = null;
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        Entity Viaduct(BridgeStyle style = BridgeStyle.Viaduct)
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0)), null,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(style)), Is.EqualTo(1));
            Entity road = Segments()[0];
            BridgeUpkeepSystem.Step(Em, Start, 0, null, BridgeUpkeep.Current);
            return road;
        }

        List<Entity> Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return new List<Entity>(all.ToArray());
        }

        BridgeCell State(Entity segment)
        {
            Assert.That(BridgeUpkeepSession.TryGet(segment, out BridgeCell c), Is.True);
            return c;
        }

        void SetDecay(Entity segment, float decay)
        {
            BridgeCell c = State(segment);
            c.Decay = decay;
            BridgeUpkeepSession.Put(segment, c);
        }

        OrderBridgeWorksCommand Order(BridgeOrder order)
        {
            var command = new OrderBridgeWorksCommand(Middle, order);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        /// <summary>The day after the orders: their works begin.</summary>
        void NextDay() => BridgeUpkeepSystem.Step(Em, Start + GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current);

        [Test]
        public void ABridgeCutInTwoIsStillOneBridgeOfTheSameAge()
        {
            Entity road = Viaduct();
            SetDecay(road, 0.25f);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(20f, 0f, 0f), 2f), Is.Not.EqualTo(Entity.Null));
            Assert.That(Segments().Count, Is.EqualTo(2));
            List<BridgeOperations.Bridge> bridges = BridgeOperations.Bridges(Em);
            Assert.That(bridges.Count, Is.EqualTo(1));
            Assert.That(bridges[0].Pieces.Count, Is.EqualTo(2));
            foreach (Entity e in Segments()) Assert.That(State(e).Decay, Is.EqualTo(0.25f), "split, it does not start afresh");
        }

        [Test]
        public void TheDailyStepAgesABridgeAndInspectsIt()
        {
            Entity road = Viaduct();
            BridgeUpkeep rules = BridgeUpkeep.Current;
            BridgeCell c = State(road);
            Assert.That(c.BuiltDay, Is.EqualTo(Today));
            BridgeUpkeepSystem.Step(Em, Start + 10 * GameCalendar.MsPerDay, 10, null, rules);
            Assert.That(State(road).Decay, Is.GreaterThan(0f));

            long due = Start + rules.InspectionYearsHere * 365L * GameCalendar.MsPerDay;
            BridgeUpkeepSystem.Step(Em, due, 1, null, rules);
            Assert.That(State(road).Works, Is.EqualTo(BridgeWorksKind.Inspection));
            Assert.That(Em.GetComponentData<RoadWorks>(road).Kind, Is.EqualTo(RoadWorksKind.BridgeInspection));

            Em.RemoveComponent<RoadWorks>(road);
            BridgeUpkeepSystem.Step(Em, due + GameCalendar.MsPerDay, 1, null, rules);
            Assert.That(State(road).Works, Is.EqualTo(BridgeWorksKind.None));
            Assert.That(State(road).InspectedDay, Is.EqualTo(due / GameCalendar.MsPerDay + 1));
        }

        [Test]
        public void AWornBridgeKeepsLorriesOffAndThenCloses()
        {
            Entity road = Viaduct();
            BridgeUpkeep rules = BridgeUpkeep.Current;
            SetDecay(road, 0.62f);
            BridgeUpkeepSystem.Step(Em, Start, 0, null, rules);
            Assert.That(BridgeOperations.LimitOn(road), Is.EqualTo(BridgeLimit.NoLorries));
            Assert.That(BridgeOperations.BanOn(road, LorryBan.None), Is.EqualTo(LorryBan.All));
            CrossSection section = SegmentCrossSection.Read(Em, road);
            Assert.That(BridgeOperations.WithLimit(road, section.WithSpeedLimit(30f)).SpeedLimit * 3.6f, Is.EqualTo(rules.LimitedKmh).Within(0.1f));

            SetDecay(road, 0.95f);
            BridgeUpkeepSystem.Step(Em, Start, 0, null, rules);
            var closures = new Dictionary<Entity, bool[]>();
            BridgeOperations.AddClosures(Em, closures);
            Assert.That(closures.ContainsKey(road), Is.True);
            Assert.That(closures[road], Is.Null, "the whole road");
        }

        [Test]
        public void ThePlayersWorksAreQuotedThenDone()
        {
            Entity road = Viaduct();
            SetDecay(road, 0.3f);
            BridgeOperations.Bridge bridge = BridgeOperations.Find(Em, Middle, 12f);
            Assert.That(bridge, Is.Not.Null);
            BridgeQuote quote = BridgeOperations.Quote(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Repair, Way = BridgeWorksWay.Full });
            Assert.That(quote.Refusal, Is.Null);
            Assert.That(quote.Cost.Total, Is.GreaterThan(0));

            OrderBridgeWorksCommand repair = Order(new BridgeOrder { Kind = BridgeOrderKind.Repair, Way = BridgeWorksWay.Full });
            Assert.That(repair.Applied, Is.True, repair.Refusal);
            Assert.That(repair.CostCents, Is.EqualTo(quote.Cost.Total));
            Assert.That(repair.WorksDays, Is.EqualTo(quote.Days));
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False, "from tomorrow");
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Inspect, Way = BridgeWorksWay.Full }).Applied, Is.False, "one order at a time");
            NextDay();
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.BridgeRepair));
            Assert.That(works.Phased, Is.False);
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Inspect, Way = BridgeWorksWay.Full }).Applied, Is.False, "one works at a time");

            Em.RemoveComponent<RoadWorks>(road);
            BridgeUpkeepSystem.Step(Em, Start, 0, null, BridgeUpkeep.Current);
            Assert.That(State(road).Decay, Is.Zero);
        }

        [Test]
        public void AnOrderIsCancelledWithItsMoneyBackUntilItsWorksBegin()
        {
            Entity road = Viaduct();
            MunicipalBudget budget = new MunicipalBudget(new FixedFiscalRules(), Start);
            budget.Receive("grants:test", 1_000_000_000_00);
            long had = budget.BalanceCents;
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Cancel }).Applied, Is.False);
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            Assume.That(BridgeOperations.Place(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Arch }, budget, out BridgeQuote replace), Is.Null);
            Assert.That(budget.BalanceCents, Is.LessThan(had), "paid when it is ordered");
            Assert.That(BridgeOperations.Place(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Cancel }, budget, out BridgeQuote cancel), Is.Null);
            Assert.That(cancel.Cost.Total, Is.EqualTo(-replace.Cost.Total));
            Assert.That(budget.BalanceCents, Is.EqualTo(had));
            NextDay();
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);
            Assert.That(BridgeOperations.BridgeOf(Em, road).Type, Is.EqualTo(BridgeType.Viaduct));
            Assert.That(BridgeUpkeepSession.PaidCents, Is.Zero);

            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Arch }).Applied, Is.True);
            NextDay();
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Cancel }).Applied, Is.False, "works under way are not undone");
        }

        [Test]
        public void AnOrderWhoseBridgeIsUnderOtherWorksByThenIsGivenBack()
        {
            Entity road = Viaduct();
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Inspect, Way = BridgeWorksWay.Full }).Applied, Is.True);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(20f, 0f, 0f), 2f), Is.Not.EqualTo(Entity.Null));
            BridgeOperations.Bridge bridge = BridgeOperations.Bridges(Em)[0];
            Assert.That(BridgeOperations.WaitingAt(Em, bridge), Is.Zero, "it follows the bridge through a split");
            RoadWorksSystem.Start(Em, bridge.First, RoadWorksKind.Rebuild, 30, false, TerraformContext.Game);
            NextDay();
            Assert.That(BridgeUpkeepSession.Waiting, Is.Empty);
            Assert.That(State(bridge.First).Works, Is.EqualTo(BridgeWorksKind.None));
        }

        [Test]
        public void ABridgeOfAnOlderSaveHasNoLimitUntilWorksAreOrdered()
        {
            Entity road = Viaduct();
            BridgeOperations.KeepRulesOfOldSaves(Em);
            SetDecay(road, 0.62f);
            NextDay();
            Assert.That(BridgeOperations.LimitOn(road), Is.EqualTo(BridgeLimit.None));
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Inspect, Way = BridgeWorksWay.Full }).Applied, Is.True);
            BridgeUpkeepSystem.Step(Em, Start + 2 * GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current);
            Assert.That(State(road).AsBefore, Is.False);
            Assert.That(BridgeOperations.LimitOn(road), Is.EqualTo(BridgeLimit.NoLorries));
        }

        [Test]
        public void ARenewalCanWaitForItsDay()
        {
            Entity road = Viaduct();
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = BridgeParts.Joints, Days = 5 }).Applied, Is.True);
            Assert.That(State(road).RenewalDay, Is.EqualTo(Today + 5));
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = BridgeParts.Deck, Days = 9 }).Applied, Is.True);
            Assert.That(State(road).Planned, Is.EqualTo(BridgeParts.Deck | BridgeParts.Joints), "done together, on the earlier day");
            Assert.That(State(road).RenewalDay, Is.EqualTo(Today + 5));
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = BridgeParts.Deck, Days = -1 }).Applied, Is.True);
            Assert.That(State(road).Planned, Is.EqualTo(BridgeParts.Joints));

            BridgeUpkeepSystem.Step(Em, Start + 5 * GameCalendar.MsPerDay, 5, null, BridgeUpkeep.Current);
            Assert.That(State(road).Works, Is.EqualTo(BridgeWorksKind.Renewal));
            Em.RemoveComponent<RoadWorks>(road);
            BridgeUpkeepSystem.Step(Em, Start + 9 * GameCalendar.MsPerDay, 4, null, BridgeUpkeep.Current);
            Assert.That(State(road).JointsDay, Is.EqualTo(Today + 9));
            Assert.That(State(road).DeckDay, Is.EqualTo(Today));
        }

        [Test]
        public void ABridgeIsClosedForWorksAndOpenedAgainAndTakesALimit()
        {
            Entity road = Viaduct();
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Open }).Applied, Is.False);
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Close, Days = 7, Way = BridgeWorksWay.Full }).Applied, Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(road).Kind, Is.EqualTo(RoadWorksKind.BridgeClosure));
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Open }).Applied, Is.True);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);

            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Limit, Limit = BridgeLimit.Half }).Applied, Is.True);
            Assert.That(BridgeOperations.LimitOn(road), Is.EqualTo(BridgeLimit.Half));
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Guards }).Refusal, Is.Not.Null, "no pier stands in water here");
            Assert.That(new OrderBridgeWorksCommand(Middle, new BridgeOrder { Kind = BridgeOrderKind.Limit }).PermissionsIn(Em),
                Is.Not.EqualTo(new OrderBridgeWorksCommand(Middle, new BridgeOrder { Kind = BridgeOrderKind.Repair }).PermissionsIn(Em)));
        }

        [Test]
        public void AnotherDesignIsANewBridgeInItsPlace()
        {
            Entity road = Viaduct();
            SetDecay(road, 0.5f);
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            BridgeQuote quote = BridgeOperations.Quote(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Arch });
            Assume.That(quote.Refusal, Is.Null);
            Assert.That(quote.Replacement.Type, Is.EqualTo(BridgeType.Arch));
            Assert.That(quote.Cost.Total, Is.EqualTo(quote.Replacement.Building.Total + quote.Replacement.Removal.Total));
            Assert.That(BridgeOperations.BridgeOf(Em, road).Type, Is.EqualTo(BridgeType.Viaduct), "a quote changes nothing");

            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Arch }).Applied, Is.True);
            NextDay();
            Assert.That(BridgeOperations.BridgeOf(Em, road).Type, Is.EqualTo(BridgeType.Arch));
            Assert.That(Em.GetComponentData<RoadWorks>(road).Kind, Is.EqualTo(RoadWorksKind.BridgeReplacement));
            Em.RemoveComponent<RoadWorks>(road);
            BridgeUpkeepSystem.Step(Em, Start + 900 * GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current);
            Assert.That(State(road).Decay, Is.LessThan(0.01f));
            Assert.That(State(road).BuiltDay, Is.EqualTo(Today + 900));
        }

        [Test]
        public void AWiderDeckIsBridgeWorksAndWideningAgainAfterNarrowingIsNot()
        {
            Entity road = Viaduct();
            CrossSection local = SegmentCrossSection.Read(Em, road), wide = RoadPresets.Get(RoadPresets.Avenue);
            Assume.That(wide, Is.Not.Null);
            Assume.That(wide.TotalWidth, Is.GreaterThan(local.TotalWidth));
            SetDecay(road, 0.6f);
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, road, wide), Is.Not.Null, "too worn");
            SetDecay(road, 0f);

            WideningPlan plan = BridgeBills.Widening(Em, road, wide, TerraformContext.Game, false);
            Assert.That(plan.Refusal, Is.Null);
            Assert.That(plan.BridgeCents, Is.GreaterThan(0));
            Assert.That(plan.BridgeDays, Is.GreaterThan(0));

            Assert.That(RoadNetworkEditor.SetCrossSection(Em, road, wide, TerraformContext.Game, out _, out RoadGrading.StructureResult structures), Is.True);
            Assert.That(structures.Cost, Is.GreaterThan(0.0));
            Assert.That(Em.GetComponentData<RoadWorks>(road).Kind, Is.EqualTo(RoadWorksKind.BridgeWidening));

            Em.RemoveComponent<RoadWorks>(road);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, road, local, TerraformContext.Game, out _, out _), Is.True);
            Assert.That(State(road).BuiltWidth, Is.EqualTo(wide.TotalWidth).Within(0.05f));
            Assert.That(RoadNetworkEditor.PlanCrossSection(Em, road, wide, TerraformContext.Game, out _, out structures), Is.True);
            Assert.That(structures.Bridges.DeckArea, Is.Zero, "the deck is still as wide as it was built");
        }

        [Test]
        public void ASecondDeckIsPartOfTheBridgeAndTheBridgeStaysUnderIt()
        {
            Entity road = Viaduct();
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current));
            var add = new AddStructureDeckCommand(Middle, rail, StructureLevel.Beside, false, TerraformContext.Game);
            add.Apply(Em, 1);
            List<Entity> decks = BridgeOperations.DecksOn(Em, road);
            Assert.That(decks.Count, Is.EqualTo(1), "the command built it");
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            Assert.That(bridge.Has(decks[0]), Is.True);
            Assert.That(bridge.Carries, Is.True);
            Assert.That(BridgeOperations.RemovalRefusal(Em, road), Is.Not.Null);
            Assert.That(RoadNetworkEditor.PlanReplacement(Em, bridge, BridgeStyle.Arch).Refusal, Is.Not.Null);
            Assert.That(BridgeOperations.RemovalRefusal(Em, decks[0]), Is.Null);
        }

        [Test]
        public void AnOldBridgeComesDownAsWorks()
        {
            Entity road = Viaduct();
            Assert.That(BridgeOperations.StartDemolition(Em, road, 30), Is.True);
            Assert.That(BridgeOperations.ComingDown(Em, road), Is.True);
            Assert.That(BridgeOperations.RemovalRefusal(Em, road), Is.Not.Null, "once is enough");
            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Inspect, Way = BridgeWorksWay.Full }).Applied, Is.False);
            RoadWorksSystem.Run(Em, Start + 31 * GameCalendar.MsPerDay, true);
            Assert.That(Segments(), Is.Empty);
        }

        /// <summary>A slide at one end of a long bridge reaches it, though its middle is far from there; one beside it does not (#1765).</summary>
        [Test]
        public void ABlowAtItsEndReachesItsPiersThere()
        {
            Entity road = Viaduct();
            float3 end = Em.GetComponentData<RoadSegment>(road).Curve.Position(Em.GetBuffer<RoadBridgeSpan>(road)[0].T0);
            int Reaches(float x, float z)
            {
                const float r = 20f;
                int At(float px, float pz) => math.abs(px - x) < r && math.abs(pz - z) < r ? 900 : 0;
                return DisasterDamage.Where(Em, At, DisasterHazard.Ground, 1, DamageTargets.Roads, x - r, z - r, x + r, z + r, e => BridgeDamage.AtSupports(Em, e, At)).Roads;
            }

            Assert.That(math.abs(end.x), Is.GreaterThan(60f), "far from its middle");
            Assert.That(Reaches(end.x, end.z + 300f), Is.Zero);
            Assert.That(Reaches(end.x, end.z), Is.EqualTo(1));
        }

        [Test]
        public void StrongWindShutsABridgeUntilItDrops()
        {
            Entity road = Viaduct();
            BridgeOperations.ShutUntil(BridgeOperations.BridgeOf(Em, road), BridgeShut.Wind, Start + GameCalendar.MsPerHour, Today);
            var closures = new Dictionary<Entity, bool[]>();
            BridgeOperations.AddClosures(Em, closures);
            Assert.That(closures.ContainsKey(road), Is.True);
            Assert.That(BridgeOperations.Reopen(Em, Start), Is.Zero);
            Assert.That(BridgeOperations.Reopen(Em, Start + GameCalendar.MsPerHour), Is.EqualTo(1));
            Assert.That(State(road).Shut, Is.EqualTo(BridgeShut.None));
        }

        [Test]
        public void TheStateOfABridgeIsSavedAndLoaded()
        {
            Entity road = Viaduct();
            BridgeCell c = State(road);
            c.Old = c.Frozen = c.Tapped = true;
            (c.Decay, c.DeckDay, c.Planned, c.RenewalDay, c.Posted, c.BuiltWidth, c.GuardsDay, c.Scour) = (0.4f, Today - 9, BridgeParts.Deck, Today + 90, BridgeLimit.NoLorries, 21.5f, Today + 3, 1.25f);
            BridgeUpkeepSession.Put(road, c);
            var sections = new SaveSection[] { new RoadSaveSection(), new BridgeUpkeepSaveSection() };
            BridgeUpkeepSession.Waiting.Add(new WaitingBridgeOrder { Segment = road, At = Middle, Order = new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Arch, Form = BridgeForm.TiedArch, Piers = BridgePierForm.Portal }, Paid = new BridgeOperations.Cents { City = 7, State = 5 }, Day = Today });
            List<SaveChunk> saved = WorldSaver.Capture(Em, sections, new List<string>());
            using var other = new World("Bridge Operations Loaded World");
            WorldSaver.Restore(other.EntityManager, saved, sections, new List<string>());
            Assert.That(BridgeUpkeepSession.Cells.Count, Is.EqualTo(1));
            Assert.That(BridgeUpkeepSession.Waiting.Count, Is.EqualTo(1));
            WaitingBridgeOrder order = BridgeUpkeepSession.Waiting[0];
            Assert.That((order.Order.Kind, order.Order.Style, order.Paid.City, order.Paid.State, order.Day), Is.EqualTo((BridgeOrderKind.Replace, BridgeStyle.Arch, 7L, 5L, Today)));
            Assert.That((order.Order.Form, order.Order.Piers), Is.EqualTo((BridgeForm.TiedArch, BridgePierForm.Portal)));
            Assert.That(other.EntityManager.Exists(order.Segment), Is.True);
            foreach (BridgeCell read in BridgeUpkeepSession.Cells.Values) Assert.That(read, Is.EqualTo(c));
        }

        [Test]
        public void ABridgeOfAnOldSaveCostsNothingUntilItIsLookedAfter()
        {
            Entity road = Viaduct();
            List<BridgeOperations.Bridge> bridges = BridgeOperations.Bridges(Em);
            BridgeCell c = BridgeCell.New(Today);
            c.Old = c.Frozen = true;
            BridgeUpkeepSession.Put(road, c);
            long later = Today + 31;
            BridgeUpkeepSystem.Step(Em, later * GameCalendar.MsPerDay, 31, null, BridgeUpkeep.Current);
            BridgeCell after = State(road);
            Assert.That(BridgeUpkeepSession.MunicipalUpkeepPerYearCents, Is.Zero);
            Assert.That(after.Decay, Is.Zero);
            Assert.That(after.InspectedDay, Is.EqualTo(later));
            Assert.That(bridges.Count, Is.EqualTo(1));

            Assert.That(Order(new BridgeOrder { Kind = BridgeOrderKind.Inspect, Way = BridgeWorksWay.Full }).Applied, Is.True);
            BridgeUpkeepSystem.Step(Em, (later + 1) * GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current);
            Assert.That(State(road).Frozen, Is.False);
            Assert.That(BridgeUpkeepSession.MunicipalUpkeepPerYearCents, Is.GreaterThan(0));
        }

        [Test]
        public void ARulesetSetsTheUpkeepAndTheBuildingTimes()
        {
            using Ruleset r = Ruleset.FromSource("test", "return { id = 'x', bridges = { upkeep = { deck_years = 30, inspection_years = 4, wind_closed = 20.5, per_m2_year = { arch = 50 } } }, "
                + "road_works = { pier_days = 9, bridge_setup_days = { arch = 77 } } }", "x.lua", SimClock.Create(42, GameCalendar.DefaultStartMs));
            Assert.That(r.BridgeUpkeep.DeckYears, Is.EqualTo(30));
            Assert.That(r.BridgeUpkeep.InspectionYears, Is.EqualTo(4));
            Assert.That(r.BridgeUpkeep.WindClosedMs, Is.EqualTo(20.5f));
            Assert.That(r.BridgeUpkeep.UpkeepPerSquareMetreYearCents[(int)BridgeType.Arch], Is.EqualTo(5_000));
            Assert.That(r.BridgeUpkeep.JointYears, Is.EqualTo(new BridgeUpkeep().JointYears));
            Assert.That(r.RoadWorks.PierDays, Is.EqualTo(9));
            Assert.That(r.RoadWorks.StructureSetupDays[(int)BridgeType.Arch], Is.EqualTo(77));
        }

        [Test]
        public void WhatABridgeNoLongerCostsComesBackWhenItsWorksBegin()
        {
            Entity road = Viaduct();
            MunicipalBudget budget = new MunicipalBudget(new FixedFiscalRules(), Start);
            budget.Receive("grants:test", 1_000_000_000_00);
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            Assert.That(BridgeOperations.Place(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = BridgeStyle.Arch }, budget, out BridgeQuote quote), Is.Null);
            long left = budget.BalanceCents, paid = BridgeUpkeepSession.PaidCents;

            // As if it had been dearer that day: a road under it is gone since.
            WaitingBridgeOrder w = BridgeUpkeepSession.Waiting[0];
            w.Paid.City += 5_000_00;
            BridgeUpkeepSession.Waiting[0] = w;
            BridgeOperations.StartWaiting(Em, Start + GameCalendar.MsPerDay, budget);
            Assert.That(Em.GetComponentData<RoadWorks>(road).Kind, Is.EqualTo(RoadWorksKind.BridgeReplacement));
            Assert.That(budget.BalanceCents, Is.EqualTo(left + 5_000_00));
            Assert.That(BridgeUpkeepSession.PaidCents, Is.EqualTo(paid - 5_000_00));
        }
    }
}
