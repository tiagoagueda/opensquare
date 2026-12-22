using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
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
    /// Island platforms built (#1397): between two single tracks far enough apart the island fills the gap, its two faces
    /// name each other, are saved and go together; between two that are too close the tracks are moved apart first.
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
        void Track(float z)
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current));
            section.SpeedLimit = 80f / 3.6f;
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(TrackLength, 0f, z)), section, TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0));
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
        public void TracksTooCloseAreMovedApartForTheIsland()
        {
            Track(0f);
            Track(-7f);
            DrawIslandCommand draw = Draw(-7f, 8f);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Entity far = IslandFaces.Other(Em, draw.Platform);
            Assert.That(far, Is.Not.EqualTo(Entity.Null));

            float3 NearTrackAt(Entity face)
            {
                RoadSegment s = Em.GetComponentData<RoadSegment>(P(face).Segment);
                return s.Curve.Position(s.Curve.ClosestT(new float3(340f, 0f, -3.5f)));
            }

            float apart = math.abs(NearTrackAt(draw.Platform).z - NearTrackAt(far).z);
            Assert.That(apart, Is.GreaterThan(7.5f), "the tracks run further apart along the island");
            Assert.That(P(draw.Platform).Width * 2f, Is.EqualTo(8f).Within(0.05f), "the island as wide as asked");
        }
    }
}
