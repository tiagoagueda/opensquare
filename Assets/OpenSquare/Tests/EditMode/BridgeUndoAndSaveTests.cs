using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using OpenSquare.UI;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What an undo leaves of a bridge's works and width, what a save keeps of its state, the rules a bridge of an older save
    /// keeps, and what the player is told before works are ordered (#1765). A pond 70 m across lies in the middle: its
    /// boats keep 40 m of it free of piers, which a viaduct spans, and a pier stands in the water on each side of them.
    /// </summary>
    public class BridgeUndoAndSaveTests
    {
        sealed class Hollow : IHeightSource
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
                    heights[(j << HeightTile.Shift) + i] = 44f - 6f * math.exp(-math.lengthsq(p) / (55f * 55f));
                }
            }

            public void Dispose()
            {
            }
        }

        const float Up = 14f;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);
        static readonly float3 Middle = new float3(0f, 44f + Up, 0f);
        static long Today => Start / GameCalendar.MsPerDay;

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Bridge Undo Test World");
            MapDefinition map = MapDefinition.Create(2048f, 2048f, 8f);
            map.SeaLevel = 40f;
            MapSession.Open(new TerrainMap(map, new Hollow()), "Hollow");
            BridgeUpkeepSession.Reset();
            Em.SetComponentData(Em.CreateEntity(typeof(SimClock)), SimClock.Create(7, Start));
        }

        [TearDown]
        public void TearDown()
        {
            BridgeUpkeepSession.Reset();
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
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(style, Up, Up)), Is.EqualTo(1));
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

        RoadWorks Works(Entity segment) => Em.GetComponentData<RoadWorks>(segment);

        /// <summary>Makes the road wider in the game, and gives the undo of it with its proof.</summary>
        UndoNetworkEditCommand Widen(Entity road, CrossSection wide, long paidCents)
        {
            CrossSection was = SegmentCrossSection.Read(Em, road);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, road, wide, TerraformContext.Game, out _, out _), Is.True);
            var undo = UndoNetworkEditCommand.ForSections(1, new[] { new SectionEdit(Middle, was, SegmentCrossSection.Read(Em, road), paidCents, 0) }, TerraformContext.Game, Start);
            UndoLedger.Keep(Em, GovernanceActors.LocalPlayer, 1, undo);
            return undo;
        }

        static CrossSection Wide => RoadPresets.Get(RoadPresets.Avenue);

        [Test]
        public void AnUndoneWideningLeavesNoWorksAndNoWiderDeck()
        {
            Entity road = Viaduct();
            UndoNetworkEditCommand undo = Widen(road, Wide, 0); // nothing paid: what it built is forgotten all the same
            Assert.That(Works(road).Kind, Is.EqualTo(RoadWorksKind.BridgeWidening));
            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);
            Assert.That(State(road).BuiltWidth, Is.Zero, "its price is back, so the deck is not there to widen onto for nothing");
            Assert.That(RoadNetworkEditor.PlanCrossSection(Em, road, Wide, TerraformContext.Game, out _, out RoadGrading.StructureResult again), Is.True);
            Assert.That(again.Bridges.DeckArea, Is.GreaterThan(0.0));
        }

        [Test]
        public void AnUndoneWideningLeavesTheWorksItJoinedAndTheDeckBuiltBeforeIt()
        {
            Entity road = Viaduct();
            BridgeCell c = State(road);
            float before = SegmentCrossSection.HalfWidth(Em, road) * 2f + 1f;
            c.BuiltWidth = before;
            BridgeUpkeepSession.Put(road, c);
            RoadWorksSystem.Start(Em, road, RoadWorksKind.BridgeRepair, 10, true, TerraformContext.Game);
            RoadWorks repair = Works(road);
            UndoNetworkEditCommand undo = Widen(road, Wide, 0);
            Assert.That(Works(road).EndMs, Is.GreaterThan(repair.EndMs));
            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(Works(road), Is.EqualTo(repair));
            Assert.That(State(road).BuiltWidth, Is.EqualTo(before));
        }

        [Test]
        public void AnUndoneSecondDeckGivesTheBridgeUnderItItsOwnWorksBack()
        {
            Entity road = Viaduct();
            RoadWorksSystem.Start(Em, road, RoadWorksKind.Construction, 100, false, TerraformContext.Game);
            RoadWorks built = Works(road);
            RoadWorksSystem.Start(Em, road, RoadWorksKind.BridgeWidening, 300, true, TerraformContext.Game);
            Assert.That(Works(road).Days, Is.EqualTo(300));
            BridgeOperations.EndDeckWorks(Em, road, Start - 1);
            Assert.That(Works(road).Days, Is.EqualTo(300), "another deck's");
            BridgeOperations.EndDeckWorks(Em, road, Start);
            Assert.That(Works(road), Is.EqualTo(built));

            // Works that join the widening later stay when it goes.
            Em.RemoveComponent<RoadWorks>(road);
            RoadWorksSystem.Start(Em, road, RoadWorksKind.BridgeWidening, 300, true, TerraformContext.Game);
            RoadWorksSystem.Start(Em, road, RoadWorksKind.BridgeRepair, 10, true, TerraformContext.Game);
            BridgeOperations.EndDeckWorks(Em, road, Start);
            Assert.That((Works(road).Kind, Works(road).Days), Is.EqualTo((RoadWorksKind.BridgeRepair, 10)));
        }

        [Test]
        public void ABridgeThatComesDownIsNotMadeWider()
        {
            Entity road = Viaduct();
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, road, Wide), Is.Null);
            Assert.That(BridgeOperations.StartDemolition(Em, road, 30), Is.True);
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, road, Wide), Is.Not.Null);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, road, Wide, TerraformContext.Game, out _), Is.False);
            Assert.That(Works(road).Days, Is.EqualTo(30));
        }

        [Test]
        public void AWiderDeckForTrainsCostsWhatTrainsAskOfIt()
        {
            Entity road = Viaduct();
            CrossSection Track(int tracks) => RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, tracks, Electrification.Overhead, RailRules.Current));
            long Cents(double factor)
            {
                BridgeRules.Current = new BridgeRules { RailFactor = factor };
                return RoadNetworkEditor.WiderDeckCents(Em, road, Track(1), Track(2));
            }

            long plain = Cents(1.0);
            Assume.That(plain, Is.GreaterThan(0));
            Assert.That(Cents(1.5), Is.GreaterThan(plain));
        }

        [Test]
        public void ARenewalForLaterIsDoneAndPaidAsItWasShown()
        {
            GameSetup.Current = new GameSetup { ConstructionSpeed = ConstructionSpeed.Brisk };
            Entity road = Viaduct();
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            Assert.That(BridgeOperations.Place(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = BridgeParts.Joints, Days = 9 }, null, out _), Is.Null);
            var order = new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = BridgeParts.Deck, Days = 5, Way = BridgeWorksWay.Full };
            BridgeQuote all = BridgeOperations.Quote(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = BridgeParts.Deck | BridgeParts.Joints, Way = BridgeWorksWay.Full });
            Assert.That(BridgeOperations.Place(Em, bridge, order, null, out BridgeQuote shown), Is.Null);
            Assert.That((shown.Cost.Total, shown.Days), Is.EqualTo((all.Cost.Total, all.Days)), "with the joints, which are done with it");
            Assert.That(State(road).PlannedWay, Is.EqualTo(BridgeWorksWay.Full));

            var budget = new MunicipalBudget(new FixedFiscalRules(), Start);
            budget.Receive("grants:test", 1_000_000_000_00);
            long had = budget.BalanceCents;
            BridgeUpkeepSystem.Step(Em, Start + 5 * GameCalendar.MsPerDay, 5, budget, BridgeUpkeep.Current);
            Assert.That(had - budget.BalanceCents, Is.EqualTo(shown.Cost.City));
            Assert.That((Works(road).Kind, Works(road).Days, Works(road).Phased), Is.EqualTo((RoadWorksKind.BridgeRenewal, shown.Days, false)));
        }

        [Test]
        public void RenewingOnePartNowLeavesTheOthersPlanned()
        {
            Entity road = Viaduct();
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            Assert.That(BridgeOperations.Place(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = BridgeParts.Deck, Days = 90, Way = BridgeWorksWay.Full }, null, out _), Is.Null);
            Assert.That(BridgeOperations.Place(Em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = BridgeParts.Joints, Way = BridgeWorksWay.Full }, null, out _), Is.Null);
            BridgeUpkeepSystem.Step(Em, Start + GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current); // works begin the next day
            Assert.That((State(road).Renewing, State(road).Planned, State(road).RenewalDay), Is.EqualTo((BridgeParts.Joints, BridgeParts.Deck, Today + 90)));
        }

        [Test]
        public void PiersBuiltSinceTheGuardsAreGuardedToo()
        {
            Entity road = Viaduct();
            Assume.That(MapSession.Current.IsWater(float2.zero), Is.True);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(5f, 0f, 0f), 2f), Is.Not.EqualTo(Entity.Null));
            BridgeOperations.Bridge bridge = BridgeOperations.Bridges(Em)[0];
            Assume.That(bridge.Pieces.Count, Is.EqualTo(2));
            int wet = 0, between = 0;
            foreach (BridgeOperations.Piece p in bridge.Pieces)
            {
                Assume.That(BridgeOperations.WetPiers(Em, p), Is.GreaterThan(0));
                wet += BridgeOperations.WetPiers(Em, p);
                for (int k = 1; k < p.Spans.Count; k++) between += MapSession.Current.IsWater(Em.GetComponentData<RoadSegment>(p.Segment).Curve.Position(p.Spans[k].T0).xz) ? 1 : 0;
            }

            Assert.That(wet, Is.EqualTo(between + 1), "the pier the two pieces share is one of them, once");
            var guards = new BridgeOrder { Kind = BridgeOrderKind.Guards };
            long both = BridgeOperations.Quote(Em, bridge, guards).Cost.Total;

            // One piece is as old as the guards, the other was built since.
            Entity first = bridge.Pieces[0].Segment, second = bridge.Pieces[1].Segment;
            BridgeCell c = State(first);
            c.GuardsDay = Today - 30;
            BridgeUpkeepSession.Put(first, c);
            BridgeOperations.Measures water = BridgeOperations.Measure(Em, bridge);
            Assert.That(water.UnguardedPiers, Is.InRange(1, water.WetPiers - 1));
            BridgeQuote quote = BridgeOperations.Quote(Em, bridge, guards);
            Assert.That(quote.Refusal, Is.Null);
            Assert.That(quote.Cost.Total, Is.EqualTo(BridgeUpkeep.Current.GuardCents(water.UnguardedPiers)).And.LessThan(both));
            Assert.That(BridgeOperations.Place(Em, bridge, guards, null, out _), Is.Null);
            BridgeUpkeepSystem.Step(Em, Start + GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current); // works begin the next day
            Assert.That(State(first).GuardsDay, Is.EqualTo(Today - 30), "those that stand stay ready");
            Assert.That(State(second).GuardsDay, Is.GreaterThan(Today));
            Assert.That(BridgeOperations.Quote(Em, bridge, guards).Refusal, Is.Not.Null);
        }

        [Test]
        public void ABridgeOfAnOlderSaveKeepsItsInspectionsAndHasNoLimitUntilWorksAreOrdered()
        {
            Entity road = Viaduct();
            BridgeOperations.KeepRulesOfOldSaves(Em);
            BridgeDamage.Mended(Em, road, new DamageRecord { Before = 380, PeakPermille = 300 });
            // Half of it rebuilt from nothing (#1818) leaves the other half as worn as it was.
            var half = new LengthSpans();
            half.Add(0f, 0.5f);
            BridgeDamage.Mended(Em, road, new DamageRecord { Before = 380, PeakPermille = 1000, Reached = half });
            Assert.That(State(road).Decay, Is.EqualTo(0.31f).Within(1e-4f));
            BridgeDamage.Mended(Em, road, new DamageRecord { Before = 380, PeakPermille = 300 });
            Assert.That(State(road).InspectedDay, Is.EqualTo(Today), "no inspection of the new rules is called for");
            Assert.That(State(road).Decay, Is.EqualTo(0.62f).Within(1e-4f));
            BridgeUpkeepSystem.Step(Em, Start + GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current);
            Assert.That(BridgeOperations.LimitOn(road), Is.EqualTo(BridgeLimit.None));
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);

            Assert.That(BridgeOperations.Place(Em, BridgeOperations.BridgeOf(Em, road), new BridgeOrder { Kind = BridgeOrderKind.Inspect, Way = BridgeWorksWay.Full }, null, out _), Is.Null);
            BridgeUpkeepSystem.Step(Em, Start + 2 * GameCalendar.MsPerDay, 1, null, BridgeUpkeep.Current);
            Assert.That(State(road).AsBefore, Is.False);
            Assert.That(BridgeOperations.LimitOn(road), Is.EqualTo(BridgeLimit.NoLorries));
        }

        [Test]
        public void ASecondDeckOfAnOlderSavePaysAsBefore()
        {
            Entity road = Viaduct(BridgeStyle.Girder);
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current));
            var add = new AddStructureDeckCommand(Middle, rail, StructureLevel.Beside, false, TerraformContext.ScenarioEditor);
            add.Apply(Em, 1);
            List<Entity> decks = BridgeOperations.DecksOn(Em, road);
            Assume.That(decks.Count, Is.EqualTo(1), add.Reason);
            Assume.That(Em.GetBuffer<RoadBridgeSpan>(decks[0], true)[0].Type, Is.EqualTo(BridgeType.Girder));
            Assert.That(BridgeOperations.PieceOf(Em, decks[0]).Decks.TrueForAll(d => d.type == BridgeType.Viaduct), Is.True, "a plain deck's");
            BridgeCell c = BridgeCell.New(Today);
            c.Old = true;
            BridgeUpkeepSession.Put(decks[0], c);
            Assert.That(BridgeOperations.PieceOf(Em, decks[0]).Decks.TrueForAll(d => d.type == BridgeType.Girder), Is.True);
        }

        [Test]
        public void ASaveKeepsWhatIsStillToBeLookedAtAndWhatAnUndoNeeds()
        {
            Entity road = Viaduct();
            RoadWorksSystem.Start(Em, road, RoadWorksKind.BridgeRepair, 10, true, TerraformContext.Game);
            RoadWorksSystem.Start(Em, road, RoadWorksKind.BridgeWidening, 300, true, TerraformContext.Game);
            RoadWorks works = Works(road);
            Assume.That(works.Widened && works.Before.Days == 10, Is.True);
            BridgeCell c = State(road);
            c.Old = true;
            (c.Planned, c.RenewalDay, c.PlannedWay, c.WidenedTo, c.BuiltBefore) = (BridgeParts.Deck, Today + 9, BridgeWorksWay.Nights, 21f, 14f);
            BridgeUpkeepSession.Put(road, c);
            BridgeUpkeepSession.CheckOldSpans = true;
            BridgeUpkeepSession.WindHour = 77;

            var sections = new SaveSection[] { new RoadSaveSection(), new RoadWorksSaveSection(), new BridgeUpkeepSaveSection() };
            List<SaveChunk> saved = WorldSaver.Capture(Em, sections, new List<string>());
            using var other = new World("Bridge Undo Loaded World");
            WorldSaver.Restore(other.EntityManager, saved, sections, new List<string>());
            Assert.That(BridgeUpkeepSession.CheckOldSpans, Is.True, "the first day had not come when it was saved");
            Assert.That(BridgeUpkeepSession.WindHour, Is.EqualTo(77));
            foreach (BridgeCell read in BridgeUpkeepSession.Cells.Values) Assert.That(read, Is.EqualTo(c));
            using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadWorks));
            Assert.That(q.GetSingleton<RoadWorks>(), Is.EqualTo(works));
        }

        [Test]
        public void ASaveFromBeforeBridgesHadStateKeepsTheirRules()
        {
            Viaduct();
            List<SaveChunk> saved = WorldSaver.Capture(Em, new SaveSection[] { new RoadSaveSection() }, new List<string>());
            using var other = new World("Bridge Undo Loaded World");
            WorldSaver.Restore(other.EntityManager, saved, new SaveSection[] { new RoadSaveSection(), new BridgeUpkeepSaveSection() }, new List<string>());
            Assert.That(BridgeUpkeepSession.CheckOldSpans, Is.True);
            Assert.That(BridgeUpkeepSession.Cells.Count, Is.EqualTo(1));
            foreach (BridgeCell read in BridgeUpkeepSession.Cells.Values) Assert.That(read.AsBefore && read.Tapped, Is.True);
        }

        [Test]
        public void RemovingAnOldBridgeSaysHowLongItIsClosed()
        {
            Entity road = Viaduct();
            RoadBuilt built = Em.HasComponent<RoadBuilt>(road) ? Em.GetComponentData<RoadBuilt>(road) : default;
            built.CalendarMs = Start - 4000 * GameCalendar.MsPerDay;
            if (Em.HasComponent<RoadBuilt>(road)) Em.SetComponentData(road, built);
            else Em.AddComponentData(road, built);
            long cents = BulldozeRoadCommand.PreviewRefundCents(Em, road, out int days);
            Assert.That(days, Is.GreaterThan(0));
            Assert.That(cents, Is.EqualTo(BulldozeRoadCommand.PreviewRefundCents(Em, road)));
            var remove = new BulldozeRoadCommand(Middle);
            AreaBill bill = AreaBulldozeBill.Of(Em, new[] { new AreaBulldoze.Item(DemolitionFilter.Roads, remove, default, 5f) });
            Assert.That((bill.Roads, bill.Bridges, bill.BridgeDays), Is.EqualTo((1, 1, days)));
            remove.Apply(Em, 1);
            Assert.That(remove.WorksDays, Is.EqualTo(days), remove.Reason);
        }

        [Test]
        public void ARoadsEndOnABridgeIsPickedOnItsDeck()
        {
            Entity road = Viaduct();
            RoadSegment s = Em.GetComponentData<RoadSegment>(road);
            float3 end = Em.GetComponentData<RoadNode>(s.End).Position;
            Assume.That(end.y - MapSession.GroundHeight(end.x, end.z), Is.GreaterThan(10f), "it ends in the air");

            // From the side at 45 degrees: the ground behind the deck is as far off as the deck is high.
            float3 at = end - new float3(1f, 0f, 0f);
            var ray = new Ray(new Vector3(at.x, at.y + 100f, at.z - 100f), new Vector3(0f, -1f, 1f).normalized);
            float ground = (at.y + 100f - 44f) * math.sqrt(2f), deck = 100f * math.sqrt(2f);
            Assert.That(JunctionInspector.Instance.TryPick(Em, ray, ground, out InspectTarget target, out float distance), Is.True);
            Assert.That(target.Entity, Is.EqualTo(s.End));
            Assert.That(distance, Is.EqualTo(deck + 0.25f).Within(0.5f));
            Assert.That(RoadInspector.Instance.TryPick(Em, ray, ground, out _, out float under), Is.True);
            Assert.That(under, Is.GreaterThan(distance), "before the road it ends");
        }
    }
}
