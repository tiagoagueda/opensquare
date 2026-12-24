using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Undo of utility lines and facilities and of car parks, depots and stops (issue #902), by their build day and price.</summary>
    public class UndoNetworkBuildTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("undo networks");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            UtilityRules.Current = null;
            TransportRules.Current = null;
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            TransportRules.Current = null;
        }

        long Now
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>().CalendarMs;
            }
        }

        int Count<T>() where T : unmanaged, IComponentData
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(T));
            return q.CalculateEntityCount();
        }

        BuildUtilityLineCommand Line(float3 a, float3 b)
        {
            var build = new BuildUtilityLineCommand("power.mv_overhead", a, b, editor: true);
            build.Apply(Em, 0);
            Assert.That(build.Built, Is.Not.EqualTo(Entity.Null), build.Reason);
            return build;
        }

        PlaceUtilityFacilityCommand Facility(float3 at)
        {
            var place = new PlaceUtilityFacilityCommand("power.grid_mv", at, 0f, editor: true);
            place.Apply(Em, 0);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            return place;
        }

        /// <summary>Pretends the city paid for it (the editor's builds are free).</summary>
        void Paid(Entity e, long cents)
        {
            NetworkBuilt b = Em.GetComponentData<NetworkBuilt>(e);
            b.PaidCents = cents;
            Em.SetComponentData(e, b);
        }

        [Test]
        public void ALineKeepsItsBuildDayAndUndoingItTakesItAndItsPolesAway()
        {
            BuildUtilityLineCommand build = Line(new float3(0, 0, 30), new float3(40, 0, 30));
            Assert.That(Em.GetComponentData<NetworkBuilt>(build.Built).CalendarMs, Is.EqualTo(Now));
            Paid(build.Built, 50_000);

            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(build, Now, 100, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.UtilityLine));
            Assert.That(entry.Inverse.Validate(), Is.Null);
            Assert.That(entry.Inverse.PermissionsIn(Em), Has.Member(Core.Politics.Permissions.UtilitiesRemove));

            entry.Inverse.Apply(Em, 101);
            Assert.That(entry.Inverse.Undone, Is.EqualTo(1), entry.Inverse.Reason);
            Assert.That(entry.Inverse.RefundCents, Is.EqualTo(50_000), "what was paid");
            Assert.That(Count<UtilityLine>(), Is.EqualTo(0));
            Assert.That(Count<UtilityPoint>(), Is.EqualTo(0), "the poles only it held");
        }

        static BuildParallelCommand Along(params Core.Networks.Parallel.PlanarPoint[] joints)
        {
            var path = Core.Networks.Parallel.RoadVerge.Lines(joints);
            var template = new Core.Networks.Parallel.ParallelTemplate("t", "t",
                new[] { Core.Networks.Parallel.ParallelStrand.Utility("power.mv_overhead", 0.0) });
            return new BuildParallelCommand(path, template, RoadVerticalMode.FollowTerrain, OpenSquare.Core.Terrain.TerraformContext.ScenarioEditor, true, false);
        }

        static Core.Networks.Parallel.PlanarPoint P(double x, double z) => new Core.Networks.Parallel.PlanarPoint(x, z);

        [Test]
        public void ALineThatFollowsARoadIsUndoneWhole()
        {
            BuildParallelCommand build = Along(P(0, 30), P(45, 30), P(90, 30), P(95, 33));
            build.Apply(Em, 0);
            Assert.That(build.LineSpans, Is.EqualTo(3), build.Reason);
            Assert.That(Count<UtilityPoint>(), Is.EqualTo(4), "the spans join each other, short ones too");

            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(build, Now, 100, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.UtilityLine));
            Assert.That(entry.Inverse.Validate(), Is.Null);
            Assert.That(entry.Inverse.PermissionsIn(Em), Is.EqualTo(new[] { Core.Politics.Permissions.UtilitiesRemove }));
            entry.Inverse.Apply(Em, 101);
            Assert.That(entry.Inverse.Undone, Is.EqualTo(3), entry.Inverse.Reason);
            Assert.That(Count<UtilityLine>(), Is.EqualTo(0));
            Assert.That(Count<UtilityPoint>(), Is.EqualTo(0));
        }

        [Test]
        public void OnlyTheEndsOfAFollowedLineJoinWhatIsNear()
        {
            // Another line's poles: one 3 m from where the new line starts, one 3 m from a joint in its middle.
            Line(new float3(0, 0, 27), new float3(45, 0, 27));
            BuildParallelCommand build = Along(P(0, 30), P(45, 30), P(90, 30));
            build.Apply(Em, 0);
            Assert.That(build.LineSpans, Is.EqualTo(2), build.Reason);
            Assert.That(Count<UtilityPoint>(), Is.EqualTo(4), "the start joins, the joint in the middle does not");
        }

        [Test]
        public void ALineBuiltAtAnotherTimeOrBeforeTheRecordStays()
        {
            BuildUtilityLineCommand build = Line(new float3(0, 0, 30), new float3(40, 0, 30));
            UndoBuildCommand other = UndoBuildCommand.ForPlaces(UndoKind.UtilityLine, Now - 1, 100, build.UndoPoints);
            other.Apply(Em, 101);
            Assert.That(other.Undone, Is.EqualTo(0));
            Assert.That(other.Reason, Is.Not.Null);

            Em.RemoveComponent<NetworkBuilt>(build.Built); // as an older save's
            UndoBuildCommand old = UndoBuildCommand.ForPlaces(UndoKind.UtilityLine, Now, 100, build.UndoPoints);
            old.Apply(Em, 101);
            Assert.That(old.Undone, Is.EqualTo(0));
            Assert.That(Count<UtilityLine>(), Is.EqualTo(1));
        }

        [Test]
        public void AFacilityStaysWhileALineJoinsIt()
        {
            PlaceUtilityFacilityCommand place = Facility(new float3(10, 0, 10));
            UndoEntry<UndoBuildCommand> facility = BuildUndo.EntryFor(place, Now, 100, 0.0);
            Assert.That(facility.Kind, Is.EqualTo(UndoKind.UtilityFacility));
            BuildUtilityLineCommand line = Line(new float3(10, 0, 10), new float3(60, 0, 10));
            UndoEntry<UndoBuildCommand> lineUndo = BuildUndo.EntryFor(line, Now, 100, 0.0);

            facility.Inverse.Apply(Em, 101);
            Assert.That(facility.Inverse.Undone, Is.EqualTo(0));
            Assert.That(facility.Inverse.Reason, Is.Not.Null, "a line joins it");
            Assert.That(Count<UtilityFacility>(), Is.EqualTo(1));

            lineUndo.Inverse.Apply(Em, 102);
            Assert.That(lineUndo.Inverse.Undone, Is.EqualTo(1), lineUndo.Inverse.Reason);
            UndoBuildCommand again = UndoBuildCommand.ForPlaces(UndoKind.UtilityFacility, Now, 100, place.UndoPoints);
            again.Apply(Em, 103);
            Assert.That(again.Undone, Is.EqualTo(1), again.Reason);
            Assert.That(Count<UtilityFacility>(), Is.EqualTo(0));
            Assert.That(Count<UtilityPoint>(), Is.EqualTo(0));
        }

        [Test]
        public void ACarParkGoesWithItsPriceBack()
        {
            new BuildRoadCommand(Bezier3.Line(new float3(-300, 0, 0), new float3(300, 0, 0)), Lanes.RoadPresets.Get(Lanes.RoadPresets.LocalStreetParking)).Apply(Em, 0);
            RoadWorksSystem.FinishAll(Em);
            var place = new PlaceTransportFacilityCommand("parking.surface", new float3(0, 0, 25), math.PI, 0, editor: false);
            place.Apply(Em, 0);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            Assert.That(Em.GetComponentData<NetworkBuilt>(place.Placed).PaidCents, Is.EqualTo(place.CostCents));

            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(place, Now, 100, 0.0);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.TransportFacility));
            Assert.That(entry.CostCents, Is.EqualTo(place.CostCents));
            entry.Inverse.Apply(Em, 101);
            Assert.That(entry.Inverse.Undone, Is.EqualTo(1), entry.Inverse.Reason);
            Assert.That(entry.Inverse.RefundCents, Is.EqualTo(place.CostCents));
            Assert.That(Count<TransportFacility>(), Is.EqualTo(0));
        }

        [Test]
        public void TheRecordIsSavedAndAnUnknownOneLoadsAsNone()
        {
            BuildUtilityLineCommand build = Line(new float3(0, 0, 30), new float3(40, 0, 30));
            Paid(build.Built, 1_234);
            Entity copy = Em.CreateEntity();
            Entity bare = Em.CreateEntity();
            using (var stream = new MemoryStream())
            {
                using (var o = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                {
                    NetworkBuilt.Write(o, Em, build.Built);
                    NetworkBuilt.Write(o, Em, bare);
                }

                stream.Position = 0;
                using var i = new BinaryReader(stream);
                NetworkBuilt.Read(i, Em, copy);
                NetworkBuilt.Read(i, Em, bare);
            }

            Assert.That(Em.GetComponentData<NetworkBuilt>(copy).CalendarMs, Is.EqualTo(Now));
            Assert.That(Em.GetComponentData<NetworkBuilt>(copy).PaidCents, Is.EqualTo(1_234));
            Assert.That(Em.HasComponent<NetworkBuilt>(bare), Is.False, "not known: cannot be undone");
        }
    }
}
