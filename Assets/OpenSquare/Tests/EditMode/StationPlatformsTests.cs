using NUnit.Framework;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A surface station's platforms (issue #1121, <see cref="StationPlatforms"/>): one slab along its track at the
    /// track's height, and no section where no track runs beside it.
    /// </summary>
    public class StationPlatformsTests
    {
        const double Edge = 3.7; // two tracks: the outer one 2 m out, the edge 1.7 m beyond

        [Test]
        public void APlatformIsLaidInTwentyMetreSectionsWithCanopiesOverTheMiddleThird()
        {
            Assert.That(StationPlatforms.Sections(120), Is.EqualTo(6));
            Assert.That(StationPlatforms.Sections(5), Is.EqualTo(1));
            Assert.That(StationPlatforms.SectionAlong(0, 6), Is.EqualTo(-50).Within(1e-9));
            Assert.That(StationPlatforms.SectionAlong(5, 6), Is.EqualTo(50).Within(1e-9));
            bool[] canopy = new bool[6];
            for (int i = 0; i < 6; i++) canopy[i] = StationPlatforms.HasCanopy(i, 6);
            Assert.That(canopy, Is.EqualTo(new[] { false, false, true, true, false, false }));
        }

        [Test]
        public void ATrackWhereThePlatformExpectsItServesIt()
        {
            double offset = StationPlatforms.Offset(Edge);
            Assert.That(offset, Is.EqualTo(Edge + TransportFacilityType.PlatformWidth / 2).Within(1e-9));
            Assert.That(StationPlatforms.Serves(offset, 0, Edge), Is.True);
            Assert.That(StationPlatforms.Serves(offset + 2, 1, Edge), Is.True);
        }

        [Test]
        public void ATrackUnderThePlatformOrEndingShortOfItDoesNotServeIt()
        {
            double offset = StationPlatforms.Offset(Edge);
            // A track crossing under the section, or another one laid where the platform would stand.
            Assert.That(StationPlatforms.Serves(0.5, 0, Edge), Is.False);
            Assert.That(StationPlatforms.Serves(offset - 4, 0, Edge), Is.False);
            // The track ends 15 m short of the section (refused or never built beyond).
            Assert.That(StationPlatforms.Serves(offset, 15, Edge), Is.False);
        }

        [Test]
        public void ASectionLiesBesideItsTrackAtTheTracksHeightOnTheBuildingsSide()
        {
            // A track along +X at 12 m, rising 1 %; the building to its north (+Z), facing south (yaw 180).
            Assert.That(StationPlatforms.Beside(100, 12, 50, 10, 0.1, 0, 100, 80, Edge, 180, out StationPlatforms.Placement p), Is.True);
            Assert.That(p.X, Is.EqualTo(100).Within(1e-9));
            Assert.That(p.Z, Is.EqualTo(50 + StationPlatforms.Offset(Edge)).Within(1e-9));
            Assert.That(p.Y, Is.EqualTo(12), "at the track's height, not the ground's");
            // Turned with the building (yaw 180: the model's +X along -X), so its grade reads as falling that way.
            Assert.That(System.Math.Abs(p.YawDegrees), Is.EqualTo(180).Within(1e-6));
            Assert.That(p.RollDegrees, Is.EqualTo(-System.Math.Atan(0.01) * 180 / System.Math.PI).Within(1e-9));
        }

        [Test]
        public void EverySectionOfACurvedTrackIsTurnedTheSameWayAndLevelOnLevelTrack()
        {
            // Two points of a curve, its direction given either way round: the yaw follows the building's.
            Assert.That(StationPlatforms.Beside(0, 5, 0, 1, 0, 0.2, 0, -30, Edge, 0, out StationPlatforms.Placement a), Is.True);
            Assert.That(StationPlatforms.Beside(20, 5, 4, -1, 0, -0.25, 20, -30, Edge, 0, out StationPlatforms.Placement b), Is.True);
            Assert.That(System.Math.Abs(a.YawDegrees), Is.LessThan(20));
            Assert.That(System.Math.Abs(b.YawDegrees), Is.LessThan(20));
            Assert.That(a.RollDegrees, Is.EqualTo(0).Within(1e-9));
            Assert.That(a.Z, Is.LessThan(0), "on the building's side");
            Assert.That(b.Z, Is.LessThan(4));
        }

        [Test]
        public void ATrackWithNoDirectionAcrossTheGroundLaysNothing()
        {
            Assert.That(StationPlatforms.Beside(0, 0, 0, 0, 1, 0, 0, 10, Edge, 0, out _), Is.False);
        }
    }
}
