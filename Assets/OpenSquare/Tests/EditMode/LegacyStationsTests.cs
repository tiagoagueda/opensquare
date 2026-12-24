using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Old stations as drawn platforms (#1396, plan P10): a pre-modelled station gets a station standing for its facility
    /// and legacy, exempt platforms from today's geometry; track under them stays free to change (as it always was); they go
    /// with the facility; an imported station's platform is its train's length; nothing is made twice.
    /// </summary>
    public class LegacyStationsTests
    {
        const float TrackLength = 600f;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("legacy stations");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        static CrossSection MainLine()
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            CrossSection section = RoadPresets.Get(id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            return section;
        }

        Entity Track()
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(TrackLength, 0f, 0f)), MainLine(),
                TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
            return RoadNetworkEditor.FindSegment(Em, new float3(300f, 0f, 0f), RoadSpec.SnapRadius, out _);
        }

        /// <summary>The shortest surface station, standing so that its sections lie where the track serves them (its front faces +z, the track is at z = 0).</summary>
        Entity OldStation(out TransportFacilityType type)
        {
            type = RailStations.Surface()[0];
            double edge = RailSections.PlatformEdge(MainLine());
            // The sections lie near m in front of the station's middle: put it so they lie where the track serves them.
            float z = (float)(StationPlatforms.Offset(edge) - LegacyPlatforms.Near(type.Depth));
            Entity e = Em.CreateEntity(typeof(TransportFacility));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, new TransportFacility { Type = new Unity.Collections.FixedString64Bytes(type.Id), Position = new float3(300f, 0f, z), Yaw = 0f });
            return e;
        }

        [Test]
        public void AnOldStationBesideTrackGetsAStationAndLegacyExemptPlatformsOnBothSidesOfTheLine()
        {
            Entity track = Track();
            Entity facility = OldStation(out TransportFacilityType type);
            Entity station = LegacyStations.Adopt(Em, facility);
            Assert.That(station, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<Station>(station).Facility, Is.EqualTo(facility));
            List<Entity> platforms = StationQueries.PlatformsOf(Em, station);
            Assert.That(platforms.Count, Is.EqualTo(2), "the building's side and its twin across the line");
            var sides = new HashSet<int>();
            foreach (Entity e in platforms)
            {
                Platform p = Em.GetComponentData<Platform>(e);
                Assert.That(p.Legacy && p.Exempt, Is.True);
                Assert.That(p.Segment, Is.EqualTo(track));
                Assert.That(p.Length, Is.EqualTo(StationPlatforms.Sections(type.PlatformMetres) * 20f).Within(1.5f));
                sides.Add(p.Side);
            }

            Assert.That(sides.Count, Is.EqualTo(2));
            Assert.That(LinePlatforms.StationOfStop(Em, facility), Is.EqualTo(station), "a line's stop finds the station");
        }

        [Test]
        public void NothingIsMadeTwiceAndAStationWithNoTrackBesideItGetsNothing()
        {
            Entity facility = OldStation(out _);
            Assert.That(LegacyStations.Adopt(Em, facility), Is.EqualTo(Entity.Null), "no track yet");
            Track();
            Assert.That(LegacyStations.AdoptAll(Em), Is.EqualTo(1));
            Assert.That(LegacyStations.AdoptAll(Em), Is.EqualTo(0));
            Assert.That(LegacyStations.Adopt(Em, facility), Is.EqualTo(Entity.Null));
            Assert.That(StationQueries.Stations(Em).Count, Is.EqualTo(1));
        }

        [Test]
        public void TrackUnderAnOldStationCanStillBeChangedAsItAlwaysWas()
        {
            Entity track = Track();
            LegacyStations.Adopt(Em, OldStation(out _));
            Assert.That(PlatformGuard.RemovalRefusal(Em, track), Is.Null);
            Assert.That(PlatformGuard.SplitRefusal(Em, track, 0.5f), Is.Null);
            Assert.That(StationQueries.TooNarrowAt(Em, track, 400f), Is.Empty);
        }

        [Test]
        public void RemovingTheStationTakesItsLegacyPlatformsAndItsStationWithIt()
        {
            Track();
            Entity facility = OldStation(out _);
            LegacyStations.Adopt(Em, facility);
            Assert.That(StationQueries.Platforms(Em).Count, Is.EqualTo(2));
            LegacyStations.FacilityRemoved(Em, facility);
            Assert.That(StationQueries.Platforms(Em), Is.Empty);
            Assert.That(StationQueries.Stations(Em), Is.Empty);
        }

        [Test]
        public void AnImportedStationsPlatformsAreItsLinesTrainLength()
        {
            Track();
            Entity station = LegacyStations.Adopt(Em, OldStation(out _), 100f);
            foreach (Entity e in StationQueries.PlatformsOf(Em, station))
            {
                Assert.That(Em.GetComponentData<Platform>(e).Length, Is.EqualTo(100f).Within(0.01f));
            }
        }

        [Test]
        public void AnOldStationsPlatformsCarryTheFlagsTheSaveKeeps()
        {
            Track();
            LegacyStations.Adopt(Em, OldStation(out _));
            Assert.That(Em.GetComponentData<Platform>(StationQueries.Platforms(Em)[0]).Flags,
                Is.EqualTo(PlatformFlags.Exempt | PlatformFlags.Legacy), "the flags the save section keeps (transport.platforms v1)");
        }

        [Test]
        public void AnOldStationIsNotConvertedAndItsBuildingIsCountedUntilAPresetRebuildsIt()
        {
            Track();
            Entity facility = OldStation(out _);
            Entity station = LegacyStations.Adopt(Em, facility);
            Assert.That(LegacyStations.IsConverted(Em, station), Is.False, "its platforms are legacy ones");
            Assert.That(LegacyStations.ConvertedFacilities(Em), Is.Empty);
            // A station standing for the facility with a drawn (not legacy) platform is a converted one.
            foreach (Entity p in StationQueries.PlatformsOf(Em, station))
            {
                Platform data = Em.GetComponentData<Platform>(p);
                data.Flags = PlatformFlags.None;
                Em.SetComponentData(p, data);
            }

            Assert.That(LegacyStations.IsConverted(Em, station), Is.True);
            Assert.That(LegacyStations.ConvertedFacilities(Em), Has.Member(facility));
            Assert.That(LegacyStations.AdoptAll(Em), Is.EqualTo(0), "a converted station is not given legacy platforms again");
        }
    }
}
