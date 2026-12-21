using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Undo;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A copy or blueprint put down as one command, and undone as one (issue #688).</summary>
    public class PasteBlueprintCommandTests
    {
        World m_World;
        EntityManager m_Em;
        double m_Roads, m_State, m_Ground;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("paste");
            m_Em = m_World.EntityManager;
            Entity clock = m_Em.CreateEntity(typeof(Core.SimClock));
            m_Em.SetComponentData(clock, Core.SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            m_Roads = Core.GameSession.RoadSpent;
            m_State = Core.GameSession.StateRoadSpent;
            m_Ground = Core.GameSession.TerraformSpent;
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.RoadSpent = m_Roads;
            Core.GameSession.StateRoadSpent = m_State;
            Core.GameSession.TerraformSpent = m_Ground;
            m_World.Dispose();
        }

        long Now
        {
            get
            {
                using EntityQuery q = m_Em.CreateEntityQuery(typeof(Core.SimClock));
                return q.GetSingleton<Core.SimClock>().CalendarMs;
            }
        }

        int Segments()
        {
            using EntityQuery q = m_Em.CreateEntityQuery(typeof(RoadSegment));
            return q.CalculateEntityCount();
        }

        static BuildRoadCommand Road(float3 from, float3 to) =>
            new BuildRoadCommand(Bezier3.Line(from, to), Core.Terrain.TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));

        static PasteBlueprintCommand TwoStreetsAndAnUnknownBench() => new PasteBlueprintCommand(
            new[] { Road(new float3(0, 0, 0), new float3(200, 0, 0)), Road(new float3(0, 0, 100), new float3(200, 0, 100)) },
            null, null, null,
            new[] { new PlaceAssetsCommand("nobody.missing/bench", new[] { new float2(50, 50), new float2(60, 50) }, new[] { 0f, 90f }) });

        [Test]
        public void ThePartsApplyInOrderAndWhatIsRefusedIsCountedAndSaid()
        {
            PasteBlueprintCommand paste = TwoStreetsAndAnUnknownBench();
            Assert.That(paste.Validate(), Is.Null);
            paste.Apply(m_Em, 100);
            Assert.That(Segments(), Is.EqualTo(2));
            Assert.That(paste.Built, Is.EqualTo(2));
            Assert.That(paste.Skipped, Is.EqualTo(2), "both benches: their package is not loaded");
            Assert.That(paste.Reason, Is.Not.Null.And.Not.Empty);
            Assert.That(paste.Done.Count, Is.EqualTo(2), "the two roads, for the undo");
        }

        [Test]
        public void OneUndoTakesBackEverythingThePasteBuilt()
        {
            PasteBlueprintCommand paste = TwoStreetsAndAnUnknownBench();
            paste.Apply(m_Em, 100);
            UndoEntry<ISimCommand> entry = BlueprintUndo.EntryFor(paste, Now, 100, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.Blueprint));
            Assert.That(entry.Count, Is.EqualTo(2));
            Assert.That(entry.CostCents, Is.EqualTo(paste.Roads[0].CostCents + paste.Roads[1].CostCents));
            Assert.That(BuildUndo.EntryOf(paste, Now, 100, 0.0)?.Kind, Is.EqualTo(UndoKind.Blueprint), "the maker is registered");

            var undo = (UndoBlueprintCommand)entry.Inverse;
            Assert.That(undo.Validate(), Is.Null);
            Assert.That(CommandPermissions.AllFor(undo, m_Em), Is.Not.Empty, "a bulldozer's permission");
            undo.Apply(m_Em, 101);
            Assert.That(Segments(), Is.EqualTo(0));
            Assert.That(undo.Undone, Is.EqualTo(2));
            Assert.That(undo.RefundCents, Is.EqualTo(entry.CostCents));
        }

        [Test]
        public void APasteThatBuiltNothingHasNoUndo()
        {
            var paste = new PasteBlueprintCommand(null, null, null, null,
                new[] { new PlaceAssetsCommand("nobody.missing/bench", new float2(1, 1), 0f) });
            paste.Apply(m_Em, 100);
            Assert.That(paste.Built, Is.EqualTo(0));
            Assert.That(BlueprintUndo.EntryFor(paste, Now, 100, 0.0), Is.Null);
        }

        [Test]
        public void ThePasteNeedsEveryPermissionItsPartsNeed()
        {
            PasteBlueprintCommand paste = TwoStreetsAndAnUnknownBench();
            Assert.That(CommandPermissions.AllFor(paste, m_Em), Has.Member(Core.Politics.Permissions.RoadsBuild));
            Assert.That(LandPlaces.Of(paste), Is.Not.Null, "the municipalities' check sees where it builds");
        }

        [Test]
        public void APeersPasteOutOfBoundsIsRefused()
        {
            var tooMany = new BuildRoadCommand[PasteBlueprintCommand.MaxPieces + 1];
            for (int i = 0; i < tooMany.Length; i++) tooMany[i] = Road(new float3(i, 0, 0), new float3(i, 0, 10));
            Assert.That(new PasteBlueprintCommand(tooMany, null, null, null, null).Validate(), Is.Not.Null);
            Assert.That(new PasteBlueprintCommand(new BuildRoadCommand[] { null }, null, null, null, null).Validate(), Is.Not.Null);
            Assert.That(new UndoBlueprintCommand(new UndoBuildCommand[] { null }).Validate(), Is.Not.Null);
        }

        [Test]
        public void APasteTravelsWithEveryPart()
        {
            PasteBlueprintCommand paste = TwoStreetsAndAnUnknownBench();
            var back = (PasteBlueprintCommand)CommandCodec.Decode(CommandCodec.Encode(paste));
            Assert.That(back.Roads.Length, Is.EqualTo(2));
            Assert.That(back.Roads[1].Curve.D.z, Is.EqualTo(100f));
            Assert.That(back.Roads[0].Section?.Id, Is.EqualTo(paste.Roads[0].Section.Id));
            Assert.That(back.Props[0].Positions.Length, Is.EqualTo(2));
            Assert.That(back.Lines, Is.Not.Null);
            Assert.That(back.Validate(), Is.Null);
        }
    }
}
