using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Island platforms built (#1397): between two single tracks far enough apart the island fills the gap, its two faces
    /// name each other, are saved and go together; between two that are too close the tracks are moved apart first; on
    /// a double track laid as one segment it is split; and an island is resized, its tracks moved again.
    /// The geometry and the refusals are in <see cref="IslandPlanTests"/> (.NET).
    /// </summary>
    public class IslandCommandTests
    {
        static readonly SaveSection[] Sections =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new StationSaveSection(), new PlatformSaveSection(), new StationPartSaveSection(),
        };

        const float TrackLength = 600f, From = 280f, To = 400f;
        /// <summary>Right of a track drawn towards +x: −z, where the other track is.</summary>
        const sbyte Right = 1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("islands");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        /// <summary>A single main-line track at 80 km/h along +x at <paramref name="z"/>.</summary>
        static CrossSection Single()
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current));
            section.SpeedLimit = 80f / 3.6f;
            return section;
        }

        /// <summary>
        /// Centre lines of two single tracks laid as close as the road builder lets them (their sections side by side, a
        /// metre between): too close for an 8 m island, so it moves them apart.
        /// </summary>
        static float Close => Single().TotalWidth + 1f;

        void Track(float z)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(TrackLength, 0f, z)), Single(), TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), $"the track at z {z} was laid: {RoadNetworkEditor.LastRefusal} {RoadNetworkEditor.LastRefusalDetail}");
        }

        /// <summary>A double main-line track at 80 km/h along +x at z 0, one segment.</summary>
        void DoubleTrack()
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 2, Electrification.None, RailRules.Current));
            section.SpeedLimit = 80f / 3.6f;
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(float3.zero, new float3(TrackLength, 0f, 0f)), section, TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0));
        }

        int TracksAt(float3 p)
        {
            Entity segment = RoadNetworkEditor.FindSegment(Em, p, RoadSpec.SnapRadius, out _);
            return segment == Entity.Null ? 0 : TrackSpread.TracksOf(SegmentCrossSection.Read(Em, segment));
        }

        DrawIslandCommand Draw(float farZ, float width)
        {
            var command = new DrawIslandCommand(new float3(340f, 0f, 0f), new float3(340f, 0f, farZ), From, To, Right, width, 0,
                TerraformContext.ScenarioEditor, editor: true);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        Platform P(Entity e) => Em.GetComponentData<Platform>(e);

        [Test]
        public void AnIslandBetweenTwoTracksHasTwoFacesSavedAndRemovedTogether()
        {
            Track(0f);
            Track(-14f);
            DrawIslandCommand draw = Draw(-14f, 6f);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Entity far = IslandFaces.Other(Em, draw.Platform);
            Assert.That(far, Is.Not.EqualTo(Entity.Null), "the faces name each other");
            Assert.That(P(draw.Platform).Side, Is.EqualTo(1));
            Assert.That(P(far).Side, Is.EqualTo(-1), "the far face looks back across");
            Assert.That(P(far).Station, Is.EqualTo(P(draw.Platform).Station));
            Assert.That(P(far).Width, Is.EqualTo(P(draw.Platform).Width));
            Assert.That(P(draw.Platform).Width * 2f, Is.GreaterThan(6f), "far apart: the island fills the gap");

            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty);
            List<Entity> platforms = StationQueries.Platforms(Em);
            Assert.That(platforms.Count, Is.EqualTo(2));
            Assert.That(IslandFaces.Other(Em, platforms[0]), Is.EqualTo(platforms[1]), "still one island after a load");

            var remove = new RemovePlatformCommand(new float3(340f, 0f, -7f), 8f);
            remove.Apply(Em, 1);
            Assert.That(remove.Removed, Is.True, remove.Reason);
            Assert.That(StationQueries.Platforms(Em), Is.Empty, "both faces went");
        }

        [Test]
        public void PartsOnTheTwoFacesDoNotStandOnEachOther()
        {
            Track(0f);
            Track(-14f);
            DrawIslandCommand draw = Draw(-14f, 6f);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Entity far = IslandFaces.Other(Em, draw.Platform);

            PlacePartCommand Lift(Entity face, float x)
            {
                float3 at = StationPartPlacer.PointOn(Em, face);
                at.x = x;
                var request = PartRequest.At(StationPartKind.Lift, at);
                var command = new PlacePartCommand(request.Kind, request.Point, 0f, request.Along, 0f, 0f, request.FromEdge, request.Links, editor: true);
                command.Apply(Em, 1);
                return command;
            }

            PlacePartCommand first = Lift(draw.Platform, 340f);
            Assert.That(first.Placed, Is.Not.EqualTo(Entity.Null), first.Reason);
            Assert.That(Em.GetComponentData<StationPart>(first.Placed).Platform, Is.EqualTo(draw.Platform));
            PlacePartCommand onIt = Lift(far, 341f);
            Assert.That(onIt.Placed, Is.EqualTo(Entity.Null), "a lift stands there, on the other face");
            Assert.That(onIt.Reason, Is.EqualTo(StationPartChecks.SomethingThere));
            PlacePartCommand beyond = Lift(far, 370f);
            Assert.That(beyond.Placed, Is.Not.EqualTo(Entity.Null), beyond.Reason);
            Assert.That(Em.GetComponentData<StationPart>(beyond.Placed).Platform, Is.EqualTo(far));
        }

        [Test]
        public void AnIslandOnADoubleTrackSplitsItIntoTwoSingleTracks()
        {
            DoubleTrack();
            var command = new DrawIslandCommand(new float3(340f, 0f, 0f), new float3(340f, 0f, 0f), From, To, Right, 8f, 0,
                TerraformContext.ScenarioEditor, editor: true);
            command.Apply(Em, 1);
            Assert.That(command.Platform, Is.Not.EqualTo(Entity.Null), command.Reason);
            Entity far = IslandFaces.Other(Em, command.Platform);
            Assert.That(far, Is.Not.EqualTo(Entity.Null));
            Assert.That(TrackSpread.TracksOf(SegmentCrossSection.Read(Em, P(command.Platform).Segment)), Is.EqualTo(1), "a single track each");
            Assert.That(TrackSpread.TracksOf(SegmentCrossSection.Read(Em, P(far).Segment)), Is.EqualTo(1));
            Assert.That(P(command.Platform).IslandMade & IslandFaces.Split, Is.Not.Zero);
            Assert.That(TracksAt(new float3(40f, 0f, 0f)), Is.EqualTo(2), "the double track before the island stays double");
            Assert.That(TracksAt(new float3(560f, 0f, 0f)), Is.EqualTo(2), "and after it");
            Assert.That(P(command.Platform).Width * 2f, Is.EqualTo(8f).Within(0.05f));
            Assert.That(WayAlongX(P(command.Platform).Segment), Is.EqualTo(TrackDirection.Forward), "the right-hand track keeps its direction");
            Assert.That(WayAlongX(P(far).Segment), Is.EqualTo(TrackDirection.Backward), "and the left-hand one its own");
        }

        /// <summary>Which way trains run on a single track's segment, looking towards +x.</summary>
        TrackDirection WayAlongX(Entity segment)
        {
            List<TrackDirection> ways = TrackSplit.TrackDirections(SegmentCrossSection.Read(Em, segment));
            Assert.That(ways.Count, Is.EqualTo(1));
            bool towardsX = Em.GetComponentData<RoadSegment>(segment).Curve.Direction(0.5f).x >= 0f;
            return towardsX ? ways[0] : TrackSplit.Reversed(ways[0]);
        }

        [Test]
        public void AnIslandBetweenTracksAsTheyLieIsMadeShorter()
        {
            Track(0f);
            Track(-14f);
            DrawIslandCommand draw = Draw(-14f, 6f);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            float width = P(draw.Platform).Width * 2f;
            var resize = new ResizeIslandCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), 300f, 380f, width, TerraformContext.ScenarioEditor, editor: true);
            Assert.That(resize.Validate(), Is.Null);
            resize.Apply(Em, 1);
            Assert.That(resize.Platform, Is.Not.EqualTo(Entity.Null), resize.Reason);
            Assert.That(P(draw.Platform).From, Is.EqualTo(300f).Within(0.5f));
            Assert.That(P(draw.Platform).To, Is.EqualTo(380f).Within(0.5f));
            Entity far = IslandFaces.Other(Em, draw.Platform);
            Assert.That(P(far).Length, Is.EqualTo(80f).Within(1f), "both faces together");
        }

        [Test]
        public void AnIslandWhoseTracksWereMovedIsMadeLongerAndWider()
        {
            Track(0f);
            Track(-Close);
            DrawIslandCommand draw = Draw(-Close, 8f);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            IslandBase before = IslandBuilds.BaseOf(Em, draw.Platform);
            Assert.That(before.Refusal, Is.Null);
            Assert.That(before.Relays, Is.True, "its track was moved");
            Assert.That(before.NearTrack.Length, Is.EqualTo(TrackLength).Within(1f), "the track before the island, end to end");

            float from = before.From - 20f, to = before.To + 20f;
            var resize = new ResizeIslandCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), from, to, 9f, TerraformContext.ScenarioEditor, editor: true);
            resize.Apply(Em, 1);
            Assert.That(resize.Platform, Is.Not.EqualTo(Entity.Null), resize.Reason);
            Entity near = resize.Platform, far = IslandFaces.Other(Em, near);
            Assert.That(far, Is.Not.EqualTo(Entity.Null), "still one island");
            Assert.That(P(near).Length, Is.EqualTo(to - from).Within(1f));
            Assert.That(P(near).Width * 2f, Is.EqualTo(9f).Within(0.05f));
            Assert.That(StationQueries.Platforms(Em).Count, Is.EqualTo(2));
        }

        [Test]
        public void TheJunctionsAtTheTracksEndsKeepTheirSettingsWhenTheIslandIsResized([Values] bool doubleTrack)
        {
            // #1653: a branch at the west end; the east end is a dead end, whose node goes with the track and is made again.
            if (doubleTrack) DoubleTrack();
            else
            {
                Track(0f);
                Track(-Close);
            }

            Entity whole = RoadNetworkEditor.FindSegment(Em, new float3(340f, 0f, 0f), RoadSpec.SnapRadius, out _);
            CrossSection same = SegmentCrossSection.Read(Em, whole);
            int branch = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-300f, 0f, 0f), float3.zero), same, TerraformContext.ScenarioEditor, out _);
            Assert.That(branch, Is.EqualTo(1), RoadNetworkEditor.LastRefusal.ToString());
            DrawIslandCommand draw = doubleTrack ? Draw(0f, 8f) : Draw(-Close, 8f);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);

            float3 west = float3.zero, east = new float3(TrackLength, 0f, 0f), middle = new float3(340f, 0f, 0f);
            Entity Node(float3 p) => RoadNetworkEditor.FindNode(Em, p, 0.5f);
            Entity Track0(float3 end) => JunctionEditor.ArmTowards(Em, Node(end), middle);
            Assert.That(JunctionEditor.SetArm(Em, Node(west), Track0(west), new ArmSettings { StopBack = 4 }), Is.True);
            Assert.That(JunctionEditor.SetArm(Em, Node(east), Track0(east), new ArmSettings { StopBack = 7 }), Is.True);
            Entity westTrack = Track0(west), eastTrack = Track0(east);

            IslandBase b = IslandBuilds.BaseOf(Em, draw.Platform);
            Assert.That(b.Relays, Is.True);
            var resize = new ResizeIslandCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), b.From - 10f, b.To + 10f, 9f, TerraformContext.ScenarioEditor, editor: true);
            resize.Apply(Em, 1);
            Assert.That(resize.Platform, Is.Not.EqualTo(Entity.Null), resize.Reason);
            Assert.That(Em.Exists(westTrack), Is.False, "laid again");
            Assert.That(Em.Exists(eastTrack), Is.False);
            foreach ((float3 end, int back) in new[] { (west, 4), (east, 7) })
            {
                DynamicBuffer<JunctionArmSetting> arms = Em.GetBuffer<JunctionArmSetting>(Node(end), isReadOnly: true);
                Assert.That(arms.Length, Is.EqualTo(1));
                Assert.That(arms[0].Segment, Is.EqualTo(Track0(end)));
                Assert.That((int)arms[0].Arm.StopBack, Is.EqualTo(back));
            }
        }

        /// <summary>The speed restriction signed at x on the track nearest <paramref name="z"/>, km/h.</summary>
        int RestrictedAt(float x, float z) =>
            TrackRestrictions.Of(SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, z), RoadSpec.SnapRadius, out _)));

        [Test]
        public void ATracksSpeedRestrictionAndNameStayWhenItIsSplitOrMovedAndWhenTheIslandIsResized()
        {
            // #1545: on a double track split for the island.
            DoubleTrack();
            Entity whole = RoadNetworkEditor.FindSegment(Em, new float3(340f, 0f, 0f), RoadSpec.SnapRadius, out _);
            RoadNetworkEditor.SetTrackRestrictions(Em, new[] { (whole, 50f) });
            StreetNameEditor.Set(Em, whole, "North line");
            var draw = new DrawIslandCommand(new float3(340f, 0f, 0f), new float3(340f, 0f, 0f), From, To, Right, 8f, 0, TerraformContext.ScenarioEditor, editor: true);
            draw.Apply(Em, 1);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            foreach (Entity face in new[] { draw.Platform, IslandFaces.Other(Em, draw.Platform) })
            {
                Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(Em, P(face).Segment)), Is.EqualTo(50));
                Assert.That(StreetNameEditor.Get(Em, P(face).Segment), Is.EqualTo("North line"));
            }

            // The stretch before the island restricted harder: each keeps its own when the tracks are laid again.
            Entity before = RoadNetworkEditor.FindSegment(Em, new float3(40f, 0f, 0f), RoadSpec.SnapRadius, out _);
            RoadNetworkEditor.SetTrackRestrictions(Em, new[] { (before, 30f) });
            IslandBase b = IslandBuilds.BaseOf(Em, draw.Platform);
            var resize = new ResizeIslandCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), b.From, b.To, 9f, TerraformContext.ScenarioEditor, editor: true);
            resize.Apply(Em, 1);
            Assert.That(resize.Platform, Is.Not.EqualTo(Entity.Null), resize.Reason);
            Assert.That(RestrictedAt(40f, 0f), Is.EqualTo(30));
            Assert.That(RestrictedAt(560f, 0f), Is.EqualTo(50));
            foreach (Entity face in new[] { resize.Platform, IslandFaces.Other(Em, resize.Platform) })
            {
                Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(Em, P(face).Segment)), Is.EqualTo(50));
                Assert.That(StreetNameEditor.Get(Em, P(face).Segment), Is.EqualTo("North line"));
            }
        }

        [Test]
        public void ATrackMovedApartKeepsItsSpeedRestrictionAndTheOtherTrackHasNone()
        {
            Track(0f);
            Track(-Close);
            RoadNetworkEditor.SetTrackRestrictions(Em, new[] { (RoadNetworkEditor.FindSegment(Em, new float3(340f, 0f, 0f), 1f, out _), 40f) });
            DrawIslandCommand draw = Draw(-Close, 8f);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(Em, P(draw.Platform).Segment)), Is.EqualTo(40));
            Assert.That(TrackRestrictions.Of(SegmentCrossSection.Read(Em, P(IslandFaces.Other(Em, draw.Platform)).Segment)), Is.Zero);
        }

        Entity SegmentAt(float x, float z = 0f) => RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, z), RoadSpec.SnapRadius, out _);

        /// <summary>Two tracks a kilometre and more long at 40 km/h, too close for an island, with room for a loading place well away from it.</summary>
        void SlowTracks()
        {
            FreightFixtures.ResetRules();
            CrossSection section = Single();
            section.SpeedLimit = 40f / 3.6f;
            foreach (float z in new[] { 0f, -Close })
            {
                Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(1200f, 0f, z)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            }
        }

        /// <summary>A container pad left of the near track, away from the other one.</summary>
        Entity Pad(float from, float to) => Pad(SegmentAt((from + to) * 0.5f), from, to, -1);

        Entity Pad(Entity track, float from, float to, sbyte side)
        {
            var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.ContainerPad, Host = LoadingHost.Track, From = from, To = to, Side = side, Width = 20f };
            LoadingPlacePlan plan = FreightQueries.Check(Em, track, request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            return FreightEditor.AddPlace(Em, track, plan, 1_000_00, 1_000_00);
        }

        DrawIslandCommand DrawFarAlong()
        {
            var draw = new DrawIslandCommand(new float3(860f, 0f, 0f), new float3(860f, 0f, -Close), 800f, 920f, Right, 8f, 0, TerraformContext.ScenarioEditor, editor: true);
            draw.Apply(Em, 1);
            return draw;
        }

        [Test]
        public void ATrackMovedApartKeepsItsFreightRole()
        {
            SlowTracks();
            Assert.That(FreightEditor.RestoreRole(Em, SegmentAt(860f), FreightTrackRole.Holding, out string reason), Is.True, reason);
            DrawIslandCommand draw = DrawFarAlong();
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Assert.That(FreightQueries.RoleOf(Em, P(draw.Platform).Segment), Is.EqualTo(FreightTrackRole.Holding), "#1363: the stretch laid again");
            Assert.That(FreightQueries.RoleOf(Em, SegmentAt(40f)), Is.EqualTo(FreightTrackRole.Holding));
            Assert.That(FreightQueries.RoleOf(Em, P(IslandFaces.Other(Em, draw.Platform)).Segment), Is.EqualTo(FreightTrackRole.None), "the other track had none");
        }

        [Test]
        public void ATrackWithALoadingPlaceStaysAndTheOtherMovesTheWholeWay()
        {
            SlowTracks();
            Entity pad = Pad(785f, 935f), track = SegmentAt(860f);
            DrawIslandCommand draw = DrawFarAlong();
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Assert.That(P(draw.Platform).Segment, Is.EqualTo(track), "the track with the loading place was not laid again");
            Assert.That(Em.Exists(pad), Is.True);
            Assert.That(Em.GetComponentData<LoadingPlace>(pad).Segment, Is.EqualTo(track));
            RoadSegment far = Em.GetComponentData<RoadSegment>(P(IslandFaces.Other(Em, draw.Platform)).Segment);
            Assert.That(far.Curve.Position(far.Curve.ClosestT(new float3(860f, 0f, -Close))).z, Is.LessThan(-Close - 0.5f), "the other one moved");
        }

        [Test]
        public void LoadingPlacesBesideBothTracksRefuseTheIsland()
        {
            SlowTracks();
            Entity farTrack = RoadNetworkEditor.FindSegment(Em, new float3(860f, 0f, -Close), 1f, out _);
            Entity nearPad = Pad(785f, 935f), farPad = Pad(farTrack, 785f, 935f, Right);
            DrawIslandCommand draw = DrawFarAlong();
            Assert.That(draw.Platform, Is.EqualTo(Entity.Null));
            Assert.That(draw.Reason, Is.EqualTo(FreightGuard.PlaceOnTrack));
            Assert.That(Em.Exists(nearPad) && Em.Exists(farPad), Is.True);
        }

        [Test]
        public void ALoadingPlaceFurtherAlongStaysWhenTheIslandIsBuiltAndResized()
        {
            SlowTracks();
            Entity pad = Pad(300f, 450f);
            ulong id = PersistentIds.Of(Em, pad);
            DrawIslandCommand draw = DrawFarAlong();
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Assert.That(Em.GetComponentData<LoadingPlace>(pad).Segment, Is.EqualTo(SegmentAt(375f)));

            IslandBase b = IslandBuilds.BaseOf(Em, draw.Platform);
            var resize = new ResizeIslandCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), b.From, b.To, 9f, TerraformContext.ScenarioEditor, editor: true);
            resize.Apply(Em, 1);
            Assert.That(resize.Platform, Is.Not.EqualTo(Entity.Null), resize.Reason);
            Assert.That(Em.Exists(pad), Is.True, "the track beside it was laid again");
            LoadingPlace now = Em.GetComponentData<LoadingPlace>(pad);
            Assert.That(PersistentIds.Of(Em, pad), Is.EqualTo(id));
            Assert.That(now.Segment, Is.EqualTo(SegmentAt(375f)));
            Assert.That((float)now.Side, Is.EqualTo(-1f));
            Assert.That(now.From, Is.EqualTo(300f).Within(0.5f));
            Assert.That(now.To, Is.EqualTo(450f).Within(0.5f));
            Assert.That(FreightQueries.RoleOf(Em, now.Segment), Is.EqualTo(FreightTrackRole.Loading));
        }

        [Test]
        public void TracksTooCloseAreMovedApartForTheIsland()
        {
            Track(0f);
            Track(-Close);
            DrawIslandCommand draw = Draw(-Close, 8f);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Entity far = IslandFaces.Other(Em, draw.Platform);
            Assert.That(far, Is.Not.EqualTo(Entity.Null));

            float3 NearTrackAt(Entity face)
            {
                RoadSegment s = Em.GetComponentData<RoadSegment>(P(face).Segment);
                return s.Curve.Position(s.Curve.ClosestT(new float3(340f, 0f, -Close / 2f)));
            }

            float apart = math.abs(NearTrackAt(draw.Platform).z - NearTrackAt(far).z);
            Assert.That(apart, Is.GreaterThan(Close + 0.5f), "the tracks run further apart along the island");
            Assert.That(P(draw.Platform).Width * 2f, Is.EqualTo(8f).Within(0.05f), "the island as wide as asked");
        }
    }
}
