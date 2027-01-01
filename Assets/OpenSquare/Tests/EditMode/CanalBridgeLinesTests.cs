using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Economy;
using OpenSquare.Core;
using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Canal bridges in the city (#1765): built between two canals over a valley, in the way of roads and lines, saved, drained and broken.</summary>
    public class CanalBridgeLinesTests
    {
        /// <summary>Ground at 21 m, a valley at 2 m between -100 and 100 m, and a canal's bed at 14 m along the x axis beyond 200 m.</summary>
        sealed class Valley : IHeightSource, IWaterSource
        {
            static float2 At(in MapDefinition map, TileKey key, int i, int j)
            {
                int step = 1 << key.Level;
                return map.Min + new float2(math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1), math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1)) * map.CellSize;
            }

            static bool Canal(float2 p) => math.abs(p.x) > 200f && math.abs(p.y) < 30f;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    float2 p = At(map, key, i, j);
                    heights[(j << HeightTile.Shift) + i] = Canal(p) ? 14f : math.abs(p.x) < 100f ? 2f : 21f;
                }
            }

            public void FillTile(TerrainMap map, TileKey key, float[] surface)
            {
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++) surface[(j << HeightTile.Shift) + i] = Canal(At(map.Definition, key, i, j)) ? 20f : float.NaN;
            }

            public void Dispose()
            {
            }
        }

        static readonly float2[] Ends = { new float2(-240f, 0f), new float2(240f, 0f) };
        static readonly SaveSection[] Sections = { new CanalBridgeSaveSection() };

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Canal bridge world");
            var valley = new Valley();
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), valley, valley), "Valley");
            CanalBridgeLines.Touch();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            BridgeRules.Current = null;
            DisasterDamage.Reset();
            EconomySession.Reset();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        Entity Build(int boat = 3)
        {
            Entity e = CanalBridgeLines.Build(Em, Ends, boat, false, true, BridgeForm.Standard, true, out string reason, out long _);
            Assert.That(reason, Is.Null);
            return e;
        }

        [Test]
        public void ItStandsLevelOverTheValleyOnItsOwnPiersAndFoundations()
        {
            Assert.That(CanalBridgeLines.Check(Em, Ends, 3, false, true, BridgeForm.Standard, true, out CanalBridgePlan plan), Is.Null);
            Assert.That(plan.Days, Is.GreaterThan(0));
            Assert.That(plan.CostCents, Is.EqualTo(plan.ValueCents), "the scenario editor's earthworks are free");
            Assert.That(CanalBridgeLines.Check(Em, Ends, 3, false, true, BridgeForm.Standard, false, out CanalBridgePlan inGame), Is.Null);
            Assert.That(inGame.CostCents, Is.GreaterThan(inGame.ValueCents), "its cuttings are dug");
            Entity e = Build();
            CanalBridgeShape s = CanalBridgeLines.Shape(Em, e);
            Assert.That(s.Level, Is.EqualTo(20f).Within(0.01f));
            Assert.That(s.Spans.Count, Is.GreaterThan(1));
            Assert.That(s.Supports().Count, Is.GreaterThanOrEqualTo(s.Spans.Count + 1));
            Assert.That(UndergroundIndex.Collect(Em).FindAll(v => BridgeUnderground.IsBuilt(v.Owner)).Count, Is.EqualTo(s.Spans.Count + 1));
            Assert.That(MapSession.GroundHeight(-150f, 0f), Is.LessThanOrEqualTo(20f - s.Section.Depth + 0.05f), "the cutting reaches its bed");
            Assert.That(MapSession.GroundHeight(0f, 0f), Is.EqualTo(2f).Within(0.01f), "the valley is left alone");
            Assert.That(CanalBridgeLines.Holds(Em, e, Em.GetComponentData<CanalBridge>(e)), Is.True);
        }

        [Test]
        public void RoadsAndOtherCanalBridgesKeepClearOfIt()
        {
            Build();
            List<OtherLinePart> parts = OtherLines.Near(Em, new float4(-60f, -60f, 60f, 60f));
            Assert.That(parts, Is.Not.Empty);
            foreach (OtherLinePart p in parts) Assert.That(p.Kind, Is.EqualTo(OtherLineKind.CanalBridge));
            Assert.That(OtherLines.RoadMeets(parts, new float3(0f, 2f, 0f), 5f, 5.5f, false), Is.Null, "a road on the valley's floor");
            Assert.That(OtherLines.RoadMeets(parts, new float3(0f, 13f, 0f), 5f, 5.5f, false), Is.EqualTo(OtherLineKind.CanalBridge));
            Assert.That(CanalBridgeLines.Check(Em, Ends, 1, false, false, BridgeForm.Standard, true, out CanalBridgePlan _), Is.Not.Null, "a second one in the same place");
            var beam = new List<OtherLinePart> { new OtherLinePart { Kind = OtherLineKind.Monorail, A = new float3(3f, 19f, -30f), B = new float3(3f, 19f, 30f), Half = 2f, Over = 4f, Below = 1f } };
            Assert.That(OtherLines.RoadRefusal(Em, beam), Is.EqualTo(OtherLines.LineMeetsCanalBridge));
        }

        [Test]
        public void TheGroundUnderItMayNotRiseIntoIt()
        {
            CanalBridgeShape s = CanalBridgeLines.Shape(Em, Build());
            // In the middle of the span nearest the valley's middle, off its piers.
            BridgeSpan span = s.Spans[0];
            foreach (BridgeSpan other in s.Spans)
            {
                if (math.abs(s.Path.PositionAt((other.From + other.To) * 0.5f).x) < math.abs(s.Path.PositionAt((span.From + span.To) * 0.5f).x)) span = other;
            }

            var at = new float2(s.Path.PositionAt((span.From + span.To) * 0.5f).x, 0f);
            List<OtherLinePart> over = OtherLines.BridgesNear(Em, new float4(at - 1f, at + 1f));
            Assert.That(over, Is.Not.Empty);
            float room = over[0].Low - 2f;
            Assert.That(room, Is.GreaterThan(5f));
            var ground = new StandingOnGroundMove(Em, at);
            Assert.That(ground.Judge(room - 1f).Allowed, Is.True, "room is left under its trough");
            Assert.That(ground.Judge(room + 1f).Reason, Is.EqualTo(GroundStanding.BuriesBridge));
            Assert.That(OtherLines.BridgesNear(Em, new float4(at - 1f, at + 1f), PersistentIds.PeekNext(Em)), Is.Empty, "one that stood there before is not in an undo's way");
        }

        /// <summary>The ground raised by so much at one place, as the brush asks for it.</summary>
        readonly struct StandingOnGroundMove
        {
            readonly EntityManager m_Em;
            readonly float2 m_At;

            public StandingOnGroundMove(EntityManager em, float2 at) => (m_Em, m_At) = (em, at);

            public GroundVerdict Judge(float metres)
            {
                float2 at = m_At;
                MovedGround moved = MovedGround.Shaped(at.x - 6f, at.y - 6f, at.x + 6f, at.y + 6f, 2f, (x, z) => math.abs(x - at.x) < 5f && math.abs(z - at.y) < 5f ? metres : 0f);
                GroundStanding standing = Simulation.Utilities.StandingOnGround.Near(m_Em, new float4(at - 6f, at + 6f));
                return standing.Judge(moved, (x, z) => MapSession.GroundHeight(x, z));
            }
        }

        [Test]
        public void ItIsNotBuiltThroughARoad()
        {
            var road = Bezier3.Line(new float3(-150f, 21f, -200f), new float3(-150f, 21f, 200f));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, road, null, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Assert.That(CanalBridgeLines.Check(Em, Ends, 3, false, true, BridgeForm.Standard, true, out CanalBridgePlan _), Is.Not.Null);
        }

        [Test]
        public void BrokenOrShutItIsDryAndMendedItHoldsWaterAgain()
        {
            Entity e = Build();
            Assert.That(CanalBridgeLines.SetGates(Em, 1, true), Is.True);
            Assert.That(CanalBridgeLines.Holds(Em, e, Em.GetComponentData<CanalBridge>(e)), Is.False);
            CanalBridgeLines.SetGates(Em, 1, false);
            Assert.That(CanalBridgeLines.Holds(Em, e, Em.GetComponentData<CanalBridge>(e)), Is.True);
            uint before = CanalBridgeLines.Version;
            DisasterDamage.Hit(Em, e, 800, DisasterHazard.Shaking, 1);
            Assert.That(CanalBridgeLines.Broken(Em, e), Is.True);
            Assert.That(CanalBridgeLines.Version, Is.Not.EqualTo(before), "the boats' network and the drawing hear of it");
            Assert.That(CanalBridgeLines.Holds(Em, e, Em.GetComponentData<CanalBridge>(e)), Is.False);
            Assert.That(CanalBridgeLines.Remove(Em, 1), Is.True);
            Assert.That(CanalBridgeLines.All(Em), Is.Empty);
        }

        /// <summary>A slide at one end of a long bridge reaches it, though its middle is far from there; one beside it does not (#1765).</summary>
        [Test]
        public void ABlowAtItsEndReachesItsPiersThere()
        {
            CanalBridgeShape shape = CanalBridgeLines.Shape(Em, Build());
            float3 end = shape.Path.PositionAt(shape.Spans[0].From);
            int Reaches(float x, float z)
            {
                const float r = 20f;
                int At(float px, float pz) => math.abs(px - x) < r && math.abs(pz - z) < r ? 900 : 0;
                return DisasterDamage.Where(Em, At, DisasterHazard.Ground, 1, DamageTargets.All, x - r, z - r, x + r, z + r, e => BridgeDamage.AtSupports(Em, e, At)).Others;
            }

            Assert.That(math.abs(end.x), Is.GreaterThan(60f), "far from its middle");
            Assert.That(Reaches(end.x, end.z + 300f), Is.Zero);
            Assert.That(Reaches(end.x, end.z), Is.EqualTo(1));
        }

        [Test]
        public void ItIsSavedAsItWasBuilt()
        {
            Entity e = Build();
            CanalBridge b = Em.GetComponentData<CanalBridge>(e);
            b.WorksStartMs = GameCalendar.DefaultStartMs;
            b.WorksDays = 40;
            b.Shut = true;
            b.PaidCents = 123_456_00;
            b.BuiltMs = GameCalendar.DefaultStartMs + 5;
            b.ComingDown = true;
            Em.SetComponentData(e, b);
            var warnings = new List<string>();
            List<SaveChunk> first = WorldSaver.Capture(Em, Sections, warnings);
            WorldSaver.Restore(Em, first, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Entity again = CanalBridgeLines.Find(Em, 1);
            Assert.That(again, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<CanalBridge>(again), Is.EqualTo(b));
            Assert.That(CanalBridgeLines.Shape(Em, again).Spans, Is.Not.Empty);
            List<SaveChunk> second = WorldSaver.Capture(Em, Sections, warnings);
            Assert.That(second.Find(c => c.Id == "water.canal-bridges").Data, Is.EqualTo(first.Find(c => c.Id == "water.canal-bridges").Data));
        }

        // ------------------------------------------------------------------ paid for, undone and taken down

        const long Start = GameCalendar.DefaultStartMs;

        Entity m_Clock;

        /// <summary>A city with money and a calendar, and the bridge ordered at tick 1.</summary>
        BuildCanalBridgeCommand Order(out MunicipalBudget budget)
        {
            m_Clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(m_Clock, SimClock.Create(1, Start));
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            budget = EconomySession.Start(42, Start, false).Budget;
            budget.Receive("grants:test", 10_000_000_000_00);
            var build = new BuildCanalBridgeCommand(Ends, 3, false, true, BridgeForm.Standard, false);
            build.Apply(Em, Tick);
            Assert.That(build.Reason, Is.Null);
            Assert.That(build.CostCents, Is.GreaterThan(0));
            return build;
        }

        ulong Tick => Em.GetComponentData<SimClock>(m_Clock).Tick;

        CanalBridge State => Em.GetComponentData<CanalBridge>(CanalBridgeLines.Find(Em, 1));

        void Later(long days)
        {
            SimClock clock = Em.GetComponentData<SimClock>(m_Clock);
            clock.CalendarMs += days * GameCalendar.MsPerDay;
            Em.SetComponentData(m_Clock, clock);
        }

        [Test]
        public void UndoGivesBackAllThatWasPaidAndOnlyToItsBuilder()
        {
            BuildCanalBridgeCommand build = Order(out MunicipalBudget budget);
            long after = budget.BalanceCents;
            UndoEntry<ISimCommand> entry = CanalBridgeUndo.EntryFor(build, Start, Tick, 0.0);
            Assert.That(entry.CostCents, Is.EqualTo(build.CostCents));
            Assert.That(UndoLedger.NeedsProof(entry.Inverse), Is.True);
            Assert.That(UndoLedger.NeedsProof(new RemoveCanalBridgeCommand(1)), Is.False);

            var undo = (RemoveCanalBridgeCommand)entry.Inverse;
            undo.Apply(Em, Tick + 1);
            Assert.That(undo.Done, Is.False);
            Assert.That(undo.Reason, Is.EqualTo(UndoLedger.NotYours), "nothing was noted");

            UndoLedger.Note(Em, build, Core.Politics.GovernanceActors.LocalPlayer);
            undo.Apply(Em, Tick + 1);
            Assert.That(undo.Done, Is.True);
            Assert.That(CanalBridgeLines.All(Em), Is.Empty);
            Assert.That(budget.BalanceCents, Is.EqualTo(after + build.CostCents));
        }

        [Test]
        public void OnTheDayItWasOrderedItGoesAtOnceAndItsPriceComesBack()
        {
            BuildCanalBridgeCommand build = Order(out MunicipalBudget budget);
            long after = budget.BalanceCents;
            var remove = new RemoveCanalBridgeCommand(1);
            remove.Apply(Em, Tick);
            Assert.That(remove.Done, Is.True, remove.Reason);
            Assert.That(remove.WorksDays, Is.Zero);
            Assert.That(remove.RefundCents, Is.EqualTo(RoadCostRules.Current.DemolitionCents(0, 0, build.CostCents)).And.GreaterThan(0));
            Assert.That(budget.BalanceCents, Is.EqualTo(after + remove.RefundCents));
            Assert.That(CanalBridgeLines.All(Em), Is.Empty);
        }

        [Test]
        public void AnOldOneIsDrainedAndTakenDownByWorksThatArePaidFor()
        {
            Order(out MunicipalBudget budget);
            Assert.That(CanalBridgeLines.Open(Em, Start, atOnce: true), Is.EqualTo(1));
            Later(RoadCostRules.Current.RefundDays + 1);
            Entity e = CanalBridgeLines.Find(Em, 1);
            Assert.That(CanalBridgeLines.Holds(Em, e, State), Is.True);
            long cost = -CanalBridgeLines.RemovalCents(Em, e, out int days), before = budget.BalanceCents;
            Assert.That(cost, Is.GreaterThan(0));
            Assert.That(days, Is.GreaterThan(0));

            var remove = new RemoveCanalBridgeCommand(1);
            remove.Apply(Em, Tick);
            Assert.That(remove.Done, Is.True, remove.Reason);
            Assert.That((remove.WorksDays, remove.RefundCents), Is.EqualTo((days, -cost)), "what was shown");
            Assert.That(budget.BalanceCents, Is.EqualTo(before - cost));
            Assert.That(State.ComingDown, Is.True);
            Assert.That(State.UnderConstruction, Is.False);
            Assert.That(CanalBridgeLines.Holds(Em, e, State), Is.False, "drained");
            Assert.That(CanalBridgeLines.YearCents(Em, e, 0), Is.Zero);
            Assert.That(CanalBridgeLines.SetGates(Em, 1, true), Is.False);

            var again = new RemoveCanalBridgeCommand(1);
            again.Apply(Em, Tick);
            Assert.That(again.Done, Is.False);
            Assert.That(again.Reason, Is.Not.Null);
            Assert.That(CanalBridgeLines.Open(Em, State.WorksEndMs - 1), Is.Zero);
            Assert.That(CanalBridgeLines.Open(Em, State.WorksEndMs), Is.EqualTo(1));
            Assert.That(CanalBridgeLines.All(Em), Is.Empty);
        }

        [Test]
        public void ItsWorksFollowTheConstructionSpeed()
        {
            Order(out MunicipalBudget _);
            Assert.That(GameSetup.Current.ConstructionSpeed, Is.EqualTo(ConstructionSpeed.Realistic));
            Assert.That(State.WorksDays, Is.EqualTo(State.Days).And.GreaterThan(5));
            new SetConstructionSpeedCommand(ConstructionSpeed.Brisk).Apply(Em, Tick);
            Assert.That(State.WorksDays, Is.EqualTo(ConstructionSpeeds.Days(State.Days, ConstructionSpeed.Brisk)));
            Assert.That(CanalBridgeLines.Open(Em, State.WorksEndMs), Is.EqualTo(1));
        }
    }
}
