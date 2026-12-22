using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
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
    /// Station parts placed in a world (#1390): on a platform with the clear width kept (refused, not widened), a
    /// footbridge between two platforms joining their station, removed and undone, saved with their detail, and a
    /// platform on the ground bringing no box. The rules themselves are in <see cref="StationPartChecksTests"/>.
    /// </summary>
    public class StationPartTests
    {
        static readonly SaveSection[] Sections =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new StationSaveSection(), new PlatformSaveSection(), new StationPartSaveSection(),
        };

        const float TrackLength = 600f, From = 300f, To = 450f, Width = 8f;
        const sbyte Left = -1, Right = 1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("station parts");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        long Now
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>().CalendarMs;
            }
        }

        static CrossSection MainLine()
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            CrossSection section = RoadPresets.Get(id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            return section;
        }

        Entity Track(float z = 0f)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(TrackLength, 0f, z)), MainLine(),
                TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
            return RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        Entity Platform(float z = 0f, sbyte side = Left)
        {
            Track(z);
            var command = new DrawPlatformCommand(new float3(375f, 0f, z), From, To, side, Width);
            command.Apply(Em, 0);
            Assert.That(command.Platform, Is.Not.EqualTo(Entity.Null), command.Reason);
            return command.Platform;
        }

        PlacePartCommand Place(StationPartKind kind, float3 point, float fromEdge = float.NaN, params float3[] links)
        {
            var request = PartRequest.At(kind, point, links);
            request.FromEdge = fromEdge;
            var command = new PlacePartCommand(kind, request.Point, 0f, request.Along, 0f, 0f, request.FromEdge, request.Links, editor: false);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            return command;
        }

        int Parts()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(StationPart));
            return q.CalculateEntityCount();
        }

        [Test]
        public void ALiftStandsOnItsPlatformAgainstTheBack()
        {
            Entity platform = Platform();
            float3 at = StationPartPlacer.PointOn(Em, platform);
            PlacePartCommand place = Place(StationPartKind.Lift, at, float.NaN, at);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            StationPart part = Em.GetComponentData<StationPart>(place.Placed);
            Assert.That(part.Platform, Is.EqualTo(platform));
            Assert.That(part.Station, Is.EqualTo(Em.GetComponentData<Platform>(platform).Station));
            Assert.That(part.Level, Is.EqualTo(0));
            Assert.That(part.Rise, Is.GreaterThan(4f), "up to a footbridge over the wires");
            StationPartDetail detail = Em.GetComponentData<StationPartDetail>(place.Placed);
            Assert.That(detail.FromEdge + part.Width, Is.EqualTo(Width).Within(0.01f), "against the back");
            Assert.That(place.CostCents, Is.GreaterThan(0));
            Assert.That(Em.GetComponentData<NetworkBuilt>(place.Placed).PaidCents, Is.EqualTo(place.CostCents));
            Assert.That(StationBoxes.BoxOf(Em, platform), Is.EqualTo(Entity.Null), "a platform on the ground brings no box");
            Assert.That(StationPartPlacer.IsOpen(Em, part.Station), Is.True);
        }

        [Test]
        public void StairsTooCloseToTheEdgeAreRefusedNotWidened()
        {
            Entity platform = Platform();
            float3 at = StationPartPlacer.PointOn(Em, platform);
            PlacePartCommand place = Place(StationPartKind.Stairs, at, 0.2f, at);
            Assert.That(place.Placed, Is.EqualTo(Entity.Null));
            Assert.That(place.Reason, Is.Not.Empty);
            Assert.That(Parts(), Is.EqualTo(0));
            StationPartPlan plan = StationPartPlacer.Plan(Em, new PartRequest { Kind = StationPartKind.Stairs, Point = at, Along = float.NaN, FromEdge = 0.2f, Links = new[] { at } });
            Assert.That(plan.Checks.Refusal?.Check, Is.EqualTo(PartCheck.ClearWidth));
        }

        [Test]
        public void AFootbridgeJoinsTwoPlatformsAndTheirStation()
        {
            Entity a = Platform(0f, Left);
            Entity b = Platform(40f, Right);
            float3 pa = StationPartPlacer.PointOn(Em, a), pb = StationPartPlacer.PointOn(Em, b);
            PlacePartCommand place = Place(StationPartKind.Footbridge, (pa + pb) * 0.5f, float.NaN, pa, pb);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            StationPart bridge = Em.GetComponentData<StationPart>(place.Placed);
            Assert.That(bridge.Level, Is.EqualTo(1));
            Assert.That(bridge.Position.y, Is.GreaterThan(4f), "over the wires");
            Assert.That(bridge.Length, Is.EqualTo(math.distance(pa.xz, pb.xz)).Within(0.1f));
            Assert.That(StationEditor.LinksOf(Em, place.Placed), Has.Member(a));
            Assert.That(StationEditor.LinksOf(Em, place.Placed), Has.Member(b));
            Assert.That(Em.GetComponentData<Platform>(a).Station, Is.EqualTo(Em.GetComponentData<Platform>(b).Station));
        }

        [Test]
        public void AFootbridgeNeedsTwoEnds()
        {
            Entity a = Platform();
            float3 pa = StationPartPlacer.PointOn(Em, a);
            PlacePartCommand place = Place(StationPartKind.Footbridge, pa, float.NaN, pa);
            Assert.That(place.Placed, Is.EqualTo(Entity.Null));
            Assert.That(place.Reason, Is.EqualTo(StationPartChecks.NeedsTwoPlatforms));
        }

        [Test]
        public void APartIsRemovedAndUndoneWithItsPriceBack()
        {
            Entity platform = Platform();
            float3 at = StationPartPlacer.PointOn(Em, platform);
            PlacePartCommand place = Place(StationPartKind.Lift, at, float.NaN, at);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);

            UndoEntry<UndoBuildCommand> entry = BuildUndo.EntryFor(place, Now, 100, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.StationPart));
            Assert.That(entry.CostCents, Is.EqualTo(place.CostCents));
            entry.Inverse.Apply(Em, 101);
            Assert.That(entry.Inverse.Undone, Is.EqualTo(1), entry.Inverse.Reason);
            Assert.That(entry.Inverse.RefundCents, Is.EqualTo(place.CostCents));
            Assert.That(Parts(), Is.EqualTo(0));

            PlacePartCommand again = Place(StationPartKind.Bench, at, float.NaN, at);
            Assert.That(again.Placed, Is.Not.EqualTo(Entity.Null), again.Reason);
            var remove = new RemovePartCommand(at);
            Assert.That(remove.Validate(), Is.Null);
            remove.Apply(Em, 0);
            Assert.That(remove.Removed, Is.True, remove.Reason);
            Assert.That(Parts(), Is.EqualTo(0));
        }

        [Test]
        public void APartsDetailIsSaved()
        {
            Entity platform = Platform();
            float3 at = StationPartPlacer.PointOn(Em, platform);
            PlacePartCommand place = Place(StationPartKind.Bench, at, 3f, at);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            long paid = place.CostCents;

            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty);

            using EntityQuery q = Em.CreateEntityQuery(typeof(StationPart));
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
            Entity part = q.GetSingletonEntity();
            Assert.That(Em.GetComponentData<StationPart>(part).Kind, Is.EqualTo(StationPartKind.Bench));
            Assert.That(Em.GetComponentData<StationPartDetail>(part).FromEdge, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(Em.GetComponentData<NetworkBuilt>(part).PaidCents, Is.EqualTo(paid), "it can still be undone");
        }
    }
}
