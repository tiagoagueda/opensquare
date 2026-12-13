using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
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
    /// An undo is proved from state every machine has, never from the
    /// sender's tick (issue #1070): what a modified client makes up is
    /// refused, a proof is its sender's alone and is used once, and a peer's
    /// decoded copy of an honest undo still matches.
    /// </summary>
    public class UndoProofTests
    {
        const int Me = 0, Other = 1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("undo proofs");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            UtilityRules.Current = null;
            UtilityStatus.Clear();
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        SimClock Clock
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>();
            }
        }

        void SetClock(ulong tick, long calendarMs)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            Entity e = q.GetSingletonEntity();
            SimClock c = Em.GetComponentData<SimClock>(e);
            c.Tick = tick;
            c.CalendarMs = calendarMs;
            Em.SetComponentData(e, c);
        }

        /// <summary>A water main changed to a bigger one by <see cref="Me"/>, as every machine applies and notes it.</summary>
        ChangeUtilityLineTypeCommand ABiggerMain(float z)
        {
            var build = new BuildUtilityLineCommand("water.pipe_150", new float3(0f, 0f, z), new float3(200f, 0f, z), editor: true);
            build.Apply(Em, 0);
            Assert.That(build.Built, Is.Not.EqualTo(Entity.Null), build.Reason);
            var change = new ChangeUtilityLineTypeCommand(new float3(100f, 0f, z), "water.pipe_300", editor: true);
            change.Apply(Em, Clock.Tick);
            Assert.That(change.Changed, Is.True, change.Reason);
            UndoLedger.Note(Em, change, Me);
            return change;
        }

        string TypeAt(float z) => Em.GetComponentData<UtilityLine>(UtilityEditor.FindLine(Em, new float3(100f, 0f, z), 5f)).Type.ToString();

        UndoNetworkEditCommand UndoOf(ISimCommand command) =>
            (UndoNetworkEditCommand)BuildUndo.EntryOf(command, Clock.CalendarMs, Clock.Tick, 0.0).Inverse;

        [Test]
        public void AnEditIsUndoneByItsOwnPlayerOnceAndByNobodyElse()
        {
            ChangeUtilityLineTypeCommand change = ABiggerMain(0f);
            UndoNetworkEditCommand undo = UndoOf(change);

            UndoNetworkEditCommand theirs = UndoOf(change);
            theirs.Issuer = Other;
            theirs.Apply(Em, Clock.Tick + 1);
            Assert.That(theirs.Undone, Is.EqualTo(0));
            Assert.That(theirs.Reason, Is.EqualTo(UndoLedger.NotYours), "another player's edit");
            Assert.That(TypeAt(0f), Is.EqualTo("water.pipe_300"));

            // The peer's copy: decoded from the wire, as every other machine gets it.
            var copy = (UndoNetworkEditCommand)CommandCodec.Decode(CommandCodec.Encode(undo));
            copy.Issuer = Me;
            copy.Apply(Em, Clock.Tick + 1);
            Assert.That(copy.Undone, Is.EqualTo(1), copy.Reason);
            Assert.That(TypeAt(0f), Is.EqualTo("water.pipe_150"));

            UndoNetworkEditCommand again = UndoOf(change);
            again.Apply(Em, Clock.Tick + 2);
            Assert.That(again.Undone, Is.EqualTo(0));
            Assert.That(again.Reason, Is.EqualTo(UndoLedger.NotYours), "the proof is used up");
        }

        [Test]
        public void AnUndoOfAnEditNeverMadeIsRefused()
        {
            // F36: a modified client sends a street's "undo" back to a cheaper section, with a large refund asked for.
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 500f), new float3(300f, 0f, 500f)), RoadPresets.Get(RoadPresets.LocalStreetParking),
                TerraformContext.ScenarioEditor, out _);
            var at = new float3(150f, 0f, 500f);
            Entity segment = RoadNetworkEditor.FindSegment(Em, at, RoadSpec.SnapRadius, out _);
            CrossSection now = SegmentCrossSection.Read(Em, segment);
            var forged = UndoNetworkEditCommand.ForSections(Clock.Tick,
                new[] { new SectionEdit(at, RoadPresets.Get(RoadPresets.LocalStreet), now, 1_000_000_000L, 0) }, TerraformContext.Game);
            Assert.That(forged.Validate(), Is.Null, "well formed");
            forged.Apply(Em, Clock.Tick);
            Assert.That(forged.Undone, Is.EqualTo(0));
            Assert.That(forged.RefundCents, Is.EqualTo(0));
            Assert.That(forged.Reason, Is.EqualTo(UndoLedger.NotYours));
            Assert.That(SegmentCrossSection.Read(Em, segment).Id, Is.EqualTo(now.Id), "the street as it was");

            // Making a road the state's again asks the state's permission, as the edit would.
            var toMotorway = UndoNetworkEditCommand.ForSections(Clock.Tick,
                new[] { new SectionEdit(at, RoadPresets.Get(RoadPresets.Motorway), now, 0, 0) }, TerraformContext.Game);
            Assert.That(toMotorway.PermissionsIn(Em), Has.No.Member(Core.Politics.Permissions.RoadsBuild));
        }

        [Test]
        public void AServiceBuildingOrZoningUndoWithNoProofIsRefused()
        {
            // F45 and F97: nothing ties these to a build of the sender's but the proof.
            UndoBuildCommand building = UndoBuildCommand.ForServiceBuilding(Clock.CalendarMs, Clock.Tick, 1);
            building.Apply(Em, Clock.Tick);
            Assert.That(building.Undone, Is.EqualTo(0));
            Assert.That(building.RefundCents, Is.EqualTo(0));
            Assert.That(building.Reason, Is.EqualTo(UndoLedger.NotYours));

            UndoBuildCommand zoning = UndoBuildCommand.ForZoning(Clock.CalendarMs, Clock.Tick, new[] { new int2(3, 4) }, new byte[] { 200 }, 0);
            zoning.Apply(Em, Clock.Tick);
            Assert.That(zoning.Undone, Is.EqualTo(0));
            Assert.That(zoning.Reason, Is.EqualTo(UndoLedger.NotYours));

            // With a proof the check passes (and finds nothing to take back here).
            UndoBuildCommand honest = UndoBuildCommand.ForServiceBuilding(Clock.CalendarMs, Clock.Tick, 1);
            UndoLedger.Keep(Em, Me, Clock.Tick, honest);
            honest.Apply(Em, Clock.Tick + 1);
            Assert.That(honest.Reason, Is.Not.EqualTo(UndoLedger.NotYours));
        }

        [Test]
        public void ARoadUndoNamesARecentStampOnly()
        {
            // F45: a stamp is shared state, so the sender could copy an old one; it must be recent on the calendar.
            long built = Clock.CalendarMs;
            SetClock(Clock.Tick, built + UndoBuildCommand.MaxStampAgeMs + 1);
            UndoBuildCommand old = UndoBuildCommand.ForRoads(UndoKind.Road, built, Clock.Tick, new[] { float3.zero });
            old.Apply(Em, Clock.Tick);
            Assert.That(old.Reason, Does.Contain("Too late"));

            UndoBuildCommand future = UndoBuildCommand.ForRoads(UndoKind.Road, Clock.CalendarMs + 1, Clock.Tick, new[] { float3.zero });
            future.Apply(Em, Clock.Tick);
            Assert.That(future.Reason, Does.Contain("Too late"), "a build from the future is a forged one");
        }

        [Test]
        public void AnAreaRestoreBuildsOnlyWhatItsSenderRemoved()
        {
            // F37: stops listed by a modified client are not built for nothing.
            var restore = new RestoreAreaStopsCommand(Clock.Tick, new[] { "bus-stop" }, new[] { new float3(5f, 0f, 6f) }, new[] { 0f }, new[] { 0 }, new[] { 0 });
            restore.Apply(Em, Clock.Tick);
            Assert.That(restore.Undone, Is.EqualTo(0));
            Assert.That(restore.Reason, Is.EqualTo(UndoLedger.NotYours));

            // A removal of the sender's is the proof: the remake its removal noted.
            UndoLedger.Keep(Em, Me, Clock.Tick, new PlaceTransportFacilityCommand("bus-stop", new float3(5f, 0f, 6f), 0f, 0));
            var theirs = new RestoreAreaStopsCommand(Clock.Tick, new[] { "bus-stop" }, new[] { new float3(5f, 0f, 6f) }, new[] { 0f }, new[] { 0 }, new[] { 0 })
                { Issuer = Other };
            theirs.Apply(Em, Clock.Tick);
            Assert.That(theirs.Reason, Is.EqualTo(UndoLedger.NotYours), "another player's removal");
            var elsewhere = new RestoreAreaStopsCommand(Clock.Tick, new[] { "bus-stop" }, new[] { new float3(50f, 0f, 6f) }, new[] { 0f }, new[] { 0 }, new[] { 0 });
            elsewhere.Apply(Em, Clock.Tick);
            Assert.That(elsewhere.Reason, Is.EqualTo(UndoLedger.NotYours), "not where it stood");
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1), "the proof is still there for its own restore");
        }

        [Test]
        public void ProofsGrowOldAndAreBounded()
        {
            var place = new PlaceTransportFacilityCommand("bus-stop", new float3(5f, 0f, 6f), 0f, 0);
            UndoLedger.Keep(Em, Me, 10, place);
            Assert.That(UndoLedger.Take(Em, Me, 10 + UndoBuildCommand.MaxTicks + 1, place), Is.False, "too old");
            Assert.That(UndoLedger.All(Em), Is.Empty, "and dropped");

            UndoLedger.Keep(Em, Me, 20, place);
            Assert.That(UndoLedger.Take(Em, Me, 19, place), Is.False, "not before it was made");
            Assert.That(UndoLedger.Take(Em, Me, 21, place), Is.True);

            for (int i = 0; i < UndoLedger.MaxProofs + 10; i++)
            {
                UndoLedger.Keep(Em, Me, 30, new PlaceTransportFacilityCommand("bus-stop", new float3(i, 0f, 0f), 0f, 0));
            }

            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(UndoLedger.MaxProofs));
        }
    }
}
