using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The seams between phase 2's lanes of #1346 (glue): the walk graph reads the staff state, a call's platform carries
    /// its place in the walk graph, assisted boarding holds the trains, station edits rebuild the lines, the walk follows
    /// the parts' link rule, and the screen doors are laid for the lowest-numbered line.
    /// </summary>
    public class PlatformSeamTests
    {
        const float TrackLength = 600f;
        const float From = 300f, To = 450f;
        const sbyte Left = -1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("platform seams");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        static CrossSection MainLine()
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            CrossSection section = RoadPresets.Get(id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            return section;
        }

        Entity Track(float z)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(TrackLength, 0f, z)), MainLine(),
                TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
            return RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        Entity Draw(Entity segment, float z)
        {
            for (float w = 3f; w <= 15f; w += 0.5f)
            {
                if (!StationQueries.Check(Em, segment, From, To, Left, w).Allowed) continue;
                var command = new DrawPlatformCommand(new float3(375f, 0f, z), From, To, Left, w);
                Assert.That(command.Validate(), Is.Null);
                command.Apply(Em, 0);
                Assert.That(command.Platform, Is.Not.EqualTo(Entity.Null), command.Reason);
                return command.Platform;
            }

            Assert.Fail("no width fits");
            return Entity.Null;
        }

        Entity StationOf(Entity platform) => Em.GetComponentData<Platform>(platform).Station;

        void SetStaffing(Entity station, StationStaffState state)
        {
            Station s = Em.GetComponentData<Station>(station);
            s.Staffing = (byte)state;
            Em.SetComponentData(station, s);
        }

        [Test]
        public void OnlyAStaffedStationCountsAsStaffedInItsWalk()
        {
            Entity station = StationOf(Draw(Track(0f), 0f));
            foreach (StationStaffState state in new[] { StationStaffState.None, StationStaffState.Unstaffed, StationStaffState.Closed })
            {
                SetStaffing(station, state);
                Assert.That(StationWalks.Build(Em, station).Staffed, Is.False, state.ToString());
            }

            SetStaffing(station, StationStaffState.Staffed);
            Assert.That(StationWalks.Build(Em, station).Staffed, Is.True);
        }

        [Test]
        public void ACallsPlatformKnowsItsPlaceInTheWalkGraph()
        {
            Entity a = Draw(Track(0f), 0f);
            Entity b = Draw(Track(30f), 30f); // two double tracks 30 m apart: their platforms within the merge distance (50 m)
            Entity station = StationOf(a);
            Assume.That(StationOf(b), Is.EqualTo(station), "within the merge distance: one station");
            var order = new List<Entity>();
            StationWalks.Build(Em, station, order);
            Assert.That(LinePlatforms.StopOf(Em, a).Index, Is.EqualTo(order.IndexOf(a)));
            Assert.That(LinePlatforms.StopOf(Em, b).Index, Is.EqualTo(order.IndexOf(b)));
        }

        [Test]
        public void AssistedBoardingHoldsTheTrains()
        {
            Entity platform = Draw(Track(0f), 0f);
            Entity station = StationOf(platform);
            SetStaffing(station, StationStaffState.Staffed);
            long key = (long)PersistentIds.Of(Em, station);
            var walks = new Dictionary<long, StationWalk> { [key] = StationWalks.Build(Em, station) };
            var input = new BusLineInput();
            input.Platforms[key] = (LinePlatforms.StopOf(Em, platform), null);
            // A floor far above the platform: not level, so staff put out the ramp.
            var high = new BoardingVehicle(1400, true);
            BusService.SetAssist(input, walks, new List<BoardingVehicle> { high });
            float expected = StepFreeBoarding.AssistDwellPerBoarding(BoardingAccess.Assisted);
            Assert.That(input.Platforms[key].there.AssistSecondsPerBoarding, Is.EqualTo(expected).Within(1e-4f));
            Assert.That(expected, Is.GreaterThan(0f));
        }

        [Test]
        public void DrawingAndRemovingRebuildTheLines()
        {
            uint before = TransportEditor.Version(Em);
            Entity platform = Draw(Track(0f), 0f);
            uint drawn = TransportEditor.Version(Em);
            Assert.That(drawn, Is.Not.EqualTo(before), "a platform drawn");
            Entity lift = StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Lift, Platform = platform, Position = new float3(360f, 0f, 12f), Rise = 6f });
            uint placed = TransportEditor.Version(Em);
            Assert.That(placed, Is.Not.EqualTo(drawn), "a part placed");
            StationEditor.RemovePart(Em, lift);
            Assert.That(TransportEditor.Version(Em), Is.Not.EqualTo(placed), "a part removed");
        }

        [Test]
        public void AStreetEntranceStandingOnAPlatformReachesItOnlyByALink()
        {
            // The walk follows the parts' routes (StationPartPlacer.WalksFrom): standing on a platform is not a way onto it.
            Entity platform = Draw(Track(0f), 0f);
            Entity station = StationOf(platform);
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.StreetEntrance, Platform = platform, Position = new float3(360f, 0f, 12f) });
            Assert.That(StationWalks.Build(Em, station).Reachable(0), Is.False);
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.StreetEntrance, Position = new float3(380f, 0f, 12f) }, new List<Entity> { platform });
            Assert.That(StationWalks.Build(Em, station).Reachable(0), Is.True);
        }

        [Test]
        public void ScreenDoorsAreLaidOnlyOverAnUnsetLayoutUnlessReplaced()
        {
            Entity platform = Draw(Track(0f), 0f);
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.ScreenDoorsFull, Platform = platform, Position = new float3(375f, 0f, 3f), Length = 100f });
            var first = new DoorLayout(20f, 4, 1300);
            var other = new DoorLayout(25f, 3, 1300);
            Assert.That(StationPartPlacer.SetScreenDoorLayout(Em, platform, first), Is.EqualTo(first));
            Assert.That(StationPartPlacer.SetScreenDoorLayout(Em, platform, other), Is.EqualTo(first), "kept");
            Assert.That(StationPartPlacer.SetScreenDoorLayout(Em, platform, other, replace: true), Is.EqualTo(other), "the lowest-numbered line's now");
            Assert.That(StationPartPlacer.ScreenDoorLayout(Em, platform), Is.EqualTo(other));
        }

        [Test]
        public void ADrawnStationIsKnownByItsOwnKey()
        {
            Entity station = StationOf(Draw(Track(0f), 0f));
            Assert.That(StationWalks.StopKeyOf(Em, station), Is.EqualTo((long)PersistentIds.Of(Em, station)));
        }
    }
}
