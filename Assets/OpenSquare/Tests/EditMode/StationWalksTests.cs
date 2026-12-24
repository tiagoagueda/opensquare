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
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Walking inside drawn stations in the world (#1391, plan P5): the walk graph built from a station's platforms and
    /// parts, the graphs handed to the journey planner by stop key, and the accessibility mark on the card as lifts are
    /// added. The rules themselves are tested in plain .NET (<see cref="StationWalkTests"/>).
    /// </summary>
    public class StationWalksTests
    {
        const float TrackLength = 600f;
        const float From = 300f, To = 450f;
        const sbyte Left = -1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("station walks");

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

        StationAccess Mark(Entity station)
        {
            StationWalks.RefreshMarks(Em);
            return Em.GetComponentData<Station>(station).Access;
        }

        Entity Climb(StationPartKind kind, Entity platform, float x, float z, List<Entity> links = null) =>
            StationEditor.AddPart(Em, new StationPart { Kind = kind, Platform = platform, Position = new float3(x, 0f, z), Rise = 6f }, links);

        [Test]
        public void APlatformWithoutAccessIsMarkedNotStepFree()
        {
            Entity platform = Draw(Track(0f), 0f);
            StationWalk walk = StationWalks.Build(Em, StationOf(platform));
            Assert.That(walk.PlatformCount, Is.EqualTo(1));
            Assert.That(walk.Reachable(0), Is.False);
            Assert.That(Mark(StationOf(platform)), Is.EqualTo(StationAccess.Steps));
        }

        [Test]
        public void StairsThenALiftMakeItStepFree()
        {
            Entity platform = Draw(Track(0f), 0f);
            Climb(StationPartKind.Stairs, platform, 340f, 12f);
            Entity station = StationOf(platform);
            Assert.That(StationWalks.Build(Em, station).Reachable(0), Is.True);
            Assert.That(Mark(station), Is.EqualTo(StationAccess.Steps));
            Climb(StationPartKind.Lift, platform, 360f, 12f);
            Assert.That(Mark(station), Is.EqualTo(StationAccess.StepFree));
        }

        /// <summary>#1520: a station's ticket gates take their time while they are checked, none while they stand open.</summary>
        [Test]
        public void ShutTicketGatesTakeTimeOnTheWayIn()
        {
            Entity platform = Draw(Track(0f), 0f);
            Climb(StationPartKind.Stairs, platform, 340f, 12f);
            Entity station = StationOf(platform);
            Assert.That(StationWalks.Build(Em, station).GateSeconds, Is.Zero, "no gates");
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.TicketGate, Station = station, Length = 2f, Width = 2f });
            Station s = Em.GetComponentData<Station>(station);
            s.Staffing = (byte)StationStaffState.Staffed;
            Em.SetComponentData(station, s);
            Assert.That(StationWalks.Build(Em, station).GateSeconds, Is.EqualTo(PlatformRules.Current.Fares.GateSeconds));
            s.Staffing = (byte)StationStaffState.Unstaffed;
            Em.SetComponentData(station, s);
            Assert.That(StationWalks.Build(Em, station).GateSeconds, Is.Zero, "they stand open");
        }

        [Test]
        public void AFootbridgeWithALiftOnOneSideIsPartlyStepFree()
        {
            Entity a = Draw(Track(0f), 0f);
            Entity b = Draw(Track(60f), 60f);
            Entity bridge = StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Footbridge, Position = new float3(375f, 6f, 30f), Level = 1 },
                new List<Entity> { a, b });
            Entity station = StationOf(a);
            Assert.That(StationOf(b), Is.EqualTo(station), "the footbridge joins them into one station");
            Climb(StationPartKind.Stairs, a, 370f, 8f, new List<Entity> { bridge });
            Climb(StationPartKind.Stairs, b, 370f, 68f, new List<Entity> { bridge });
            Climb(StationPartKind.Lift, a, 380f, 8f);
            var platforms = new List<Entity>();
            StationWalk walk = StationWalks.Build(Em, station, platforms);
            int ia = platforms.IndexOf(a), ib = platforms.IndexOf(b);
            Assert.That(walk.Reachable(ib), Is.True, "down the stairs from the footbridge");
            Assert.That(walk.StepFreeRoute(ia), Is.True);
            Assert.That(walk.StepFreeRoute(ib), Is.False);
            Assert.That(Mark(station), Is.EqualTo(StationAccess.Partial));
        }

        [Test]
        public void DrawnStationsAreHandedOnByTheirKey()
        {
            Entity platform = Draw(Track(0f), 0f);
            Climb(StationPartKind.Lift, platform, 360f, 12f);
            var into = new Dictionary<long, StationWalk>();
            StationWalks.AddTo(Em, into);
            long key = (long)PersistentIds.Of(Em, StationOf(platform));
            Assert.That(into.ContainsKey(key), Is.True);
            Assert.That(into[key].StepFreeRoute(0), Is.True);
        }

        /// <summary>#1534: the ways onto a platform along its length, for the crowd round them.</summary>
        [Test]
        public void TheStairsPlacesAlongThePlatformAreFound()
        {
            Entity platform = Draw(Track(0f), 0f);
            Assert.That(StationWalks.AccessesOf(Em, platform), Is.Empty);
            Climb(StationPartKind.Stairs, platform, From + 15f, 5f);
            Climb(StationPartKind.Lift, platform, To - 15f, 5f);
            List<float> at = StationWalks.AccessesOf(Em, platform);
            at.Sort();
            Assert.That(at.Count, Is.EqualTo(2));
            Assert.That(at[0], Is.EqualTo(0.1f).Within(0.02f));
            Assert.That(at[1], Is.EqualTo(0.9f).Within(0.02f));
        }
    }
}
