using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The station tool's commands (#1389, plan P3): drawing a platform charges what the cursor showed
    /// (<see cref="PlatformBuilds.PriceCents"/>, E3) and is refused when the city cannot pay or another platform stands
    /// there; the width and end handles reshape it, charging only what they add; and each drag is one undo
    /// (<see cref="UndoKind.Platform"/>) that takes it back with what was paid.
    /// </summary>
    public class StationToolCommandTests
    {
        const float TrackLength = 600f, From = 300f, To = 450f;
        const sbyte Left = -1;
        static readonly float3 OnTrack = new float3(375f, 0f, 0f);

        World m_World;
        EntityManager Em => m_World.EntityManager;
        bool m_Editor;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("station tool");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            m_World.Dispose();
        }

        long Now
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
                return q.GetSingleton<Core.SimClock>().CalendarMs;
            }
        }

        static MunicipalBudget BudgetOf(long cents)
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            long over = budget.BalanceCents - cents;
            if (over > 0) budget.Pay("construction:roads", over);
            else if (over < 0) budget.Receive("grants:test", -over);
            return budget;
        }

        Entity Track()
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            CrossSection section = RoadPresets.Get(id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(float3.zero, new float3(TrackLength, 0f, 0f)), section, TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0));
            return RoadNetworkEditor.FindSegment(Em, OnTrack, RoadSpec.SnapRadius, out _);
        }

        /// <summary>The width the tool starts a platform beside this track at: the kind's preferred.</summary>
        float StartWidth(Entity segment) => PlatformDrawing.StartWidth(PlatformKind.Heavy, StationQueries.Track(Em, segment).SpeedKmh);

        DrawPlatformCommand Draw(float width, float from = From, float to = To)
        {
            var command = new DrawPlatformCommand(OnTrack, from, to, Left, width, 0f, 760);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        [Test]
        public void DrawingChargesWhatTheCursorShowed()
        {
            Entity segment = Track();
            float width = StartWidth(segment);
            PlatformPlan plan = StationQueries.Check(Em, segment, From, To, Left, width, new PlatformOptions { HeightMm = 760 });
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            long quoted = PlatformBuilds.PriceCents(Em, segment, plan);
            Assert.That(quoted, Is.GreaterThan(0));

            MunicipalBudget budget = BudgetOf(quoted - 1);
            DrawPlatformCommand refused = Draw(width);
            Assert.That(refused.Platform, Is.EqualTo(Entity.Null), "a cent short");
            Assert.That(refused.Reason, Is.Not.Null);

            budget.Receive("grants:test", 1);
            DrawPlatformCommand built = Draw(width);
            Assert.That(built.Platform, Is.Not.EqualTo(Entity.Null), built.Reason);
            Assert.That(built.CostCents, Is.EqualTo(quoted));
            Assert.That(budget.BalanceCents, Is.Zero);
            Assert.That(Em.GetComponentData<Platform>(built.Platform).CostCents, Is.EqualTo(quoted));
            Assert.That(Em.GetComponentData<Platform>(built.Platform).HeightMm, Is.EqualTo(760));
        }

        [Test]
        public void TheScenarioEditorDrawsForNothing()
        {
            Track();
            MunicipalBudget budget = BudgetOf(0);
            var command = new DrawPlatformCommand(OnTrack, From, To, Left, 4f, 0f, 760, editor: true);
            command.Apply(Em, 1);
            Assert.That(command.Platform, Is.Not.EqualTo(Entity.Null), command.Reason);
            Assert.That(command.CostCents, Is.Zero);
            Assert.That(budget.BalanceCents, Is.Zero);
        }

        [Test]
        public void APlatformCannotOverlapAnotherOnItsSide()
        {
            Entity segment = Track();
            float width = StartWidth(segment);
            Assert.That(Draw(width).Platform, Is.Not.EqualTo(Entity.Null));
            DrawPlatformCommand over = Draw(width, From + 50f, To + 50f);
            Assert.That(over.Platform, Is.EqualTo(Entity.Null));
            Assert.That(over.Reason, Is.EqualTo(PlatformBuilds.Overlaps));

            var across = new DrawPlatformCommand(OnTrack, From, To, (sbyte)-Left, width, 0f, 760);
            across.Apply(Em, 2);
            Assert.That(across.Platform, Is.Not.EqualTo(Entity.Null), "the other side is free: " + across.Reason);
        }

        [Test]
        public void ADragIsOneUndoThatGivesThePriceBack()
        {
            Entity segment = Track();
            MunicipalBudget budget = BudgetOf(100_000_000_00);
            long before = budget.BalanceCents;
            DrawPlatformCommand draw = Draw(StartWidth(segment));
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);

            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(draw, Now, 1, 0.0);
            Assert.That(entry, Is.Not.Null, "the draw is undone as one");
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.Platform));
            Assert.That(entry.CostCents, Is.EqualTo(draw.CostCents));
            var undo = (UndoBuildCommand)entry.Inverse;
            Assert.That(undo.Validate(), Is.Null);
            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(draw.CostCents));
            Assert.That(StationQueries.Any(Em), Is.False, "the platform and its station are gone");
            Assert.That(budget.BalanceCents, Is.EqualTo(before));
        }

        [Test]
        public void TheWidthHandleChargesWhatItAddsAndItsUndoPutsItBack()
        {
            Entity segment = Track();
            MunicipalBudget budget = BudgetOf(100_000_000_00);
            float width = StartWidth(segment);
            DrawPlatformCommand draw = Draw(width);
            Entity platform = draw.Platform;
            float3 deck = PlatformBuilds.DeckMiddle(Em, platform);
            long afterDraw = budget.BalanceCents;

            var wider = new ResizePlatformCommand(deck, From, To, width + 2f);
            Assert.That(wider.Validate(), Is.Null);
            wider.Apply(Em, 3);
            Assert.That(wider.Platform, Is.EqualTo(platform), wider.Reason);
            Assert.That(Em.GetComponentData<Platform>(platform).Width, Is.EqualTo(width + 2f).Within(1e-4f));
            long price = PlatformBuilds.PriceCents(Em, segment, StationQueries.Plan(Em, platform));
            Assert.That(wider.CostCents, Is.EqualTo(price - draw.CostCents), "the difference");
            Assert.That(budget.BalanceCents, Is.EqualTo(afterDraw - wider.CostCents));
            Assert.That(Em.GetComponentData<Platform>(platform).CostCents, Is.EqualTo(price), "all it cost");

            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(wider, Now, 3, 0.0);
            Assert.That(entry?.Kind, Is.EqualTo(UndoKind.Platform));
            var undo = (UndoBuildCommand)entry.Inverse;
            undo.Apply(Em, 4);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(Em.GetComponentData<Platform>(platform).Width, Is.EqualTo(width).Within(1e-4f), "as it was");
            Assert.That(budget.BalanceCents, Is.EqualTo(afterDraw));
            Assert.That(Em.GetComponentData<Platform>(platform).CostCents, Is.EqualTo(draw.CostCents));

            // The draw's own undo still works after.
            var undoDraw = (UndoBuildCommand)BuildUndo.EntryOf(draw, Now, 1, 0.0).Inverse;
            undoDraw.Apply(Em, 5);
            Assert.That(undoDraw.Undone, Is.EqualTo(1), undoDraw.Reason);
            Assert.That(StationQueries.Any(Em), Is.False);
        }

        [Test]
        public void MakingAPlatformShorterGivesNothingBack()
        {
            Entity segment = Track();
            MunicipalBudget budget = BudgetOf(100_000_000_00);
            DrawPlatformCommand draw = Draw(StartWidth(segment));
            long afterDraw = budget.BalanceCents;
            var shorter = new ResizePlatformCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), From, To - 50f, StartWidth(segment));
            shorter.Apply(Em, 2);
            Assert.That(shorter.Platform, Is.EqualTo(draw.Platform), shorter.Reason);
            Assert.That(Em.GetComponentData<Platform>(draw.Platform).To, Is.EqualTo(To - 50f).Within(0.01f));
            Assert.That(shorter.CostCents, Is.Zero);
            Assert.That(budget.BalanceCents, Is.EqualTo(afterDraw));
        }

        [Test]
        public void AResizeIsCheckedAsTheDrawIs()
        {
            Entity segment = Track();
            DrawPlatformCommand draw = Draw(StartWidth(segment));
            var narrow = new ResizePlatformCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), From, To, 0.8f);
            narrow.Apply(Em, 2);
            Assert.That(narrow.Platform, Is.EqualTo(Entity.Null));
            Assert.That(narrow.Reason, Is.EqualTo(PlatformPlan.TooNarrow));
            Assert.That(Em.GetComponentData<Platform>(draw.Platform).Width, Is.EqualTo(StartWidth(segment)).Within(1e-4f), "unchanged");
        }

        [Test]
        public void AnOldStationsPlatformIsNotReshaped()
        {
            Entity segment = Track();
            Entity legacy = StationEditor.CreatePlatform(Em, segment, From, To, Left, 4f, PlatformKind.Heavy, new PlatformOptions { Legacy = true });
            var resize = new ResizePlatformCommand(PlatformBuilds.DeckMiddle(Em, legacy), From, To, 6f);
            resize.Apply(Em, 1);
            Assert.That(resize.Platform, Is.EqualTo(Entity.Null));
            Assert.That(resize.Reason, Is.Not.Null);
            Assert.That(Em.GetComponentData<Platform>(legacy).Width, Is.EqualTo(4f));
        }
    }
}
