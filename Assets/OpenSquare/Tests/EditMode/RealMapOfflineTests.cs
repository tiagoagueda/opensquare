using System;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A real map's build with <c>-osoffline</c> (issue #1239): the elevation, which no map can do without,
    /// is refused by name before any connection is made, and nothing is left in the cache. (The street,
    /// Overpass and Geofabrik paths are tested without Unity in <c>OfflineImportTests</c>.)
    /// </summary>
    public class RealMapOfflineTests
    {
        string m_Folder;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "opensquare-offline-build-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
            MapServices.UseDefaults();
        }

        [TearDown]
        public void TearDown()
        {
            MapServices.UseDefaults();
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        [Test]
        public void AnElevationTileMissingFromTheCacheStopsTheBuildWithAReasonAndNoDownload()
        {
            Assert.That(MapServices.UseImportSwitches(true, null, "motorway,trunk", out string error), Is.True, error);
            var builder = new RealMapBuilder(Path.Combine(m_Folder, "Cache"), null);
            OfflineRefusedException e = Assert.Throws<OfflineRefusedException>(() =>
                builder.Build("Test", 38.72, -9.14, 4000f, 4000f, Path.Combine(m_Folder, "Maps", "Test")));
            Assert.That(e.Message, Does.StartWith("-osoffline: not downloading ").And.Contain(".tif"));
            Assert.That(Directory.GetFiles(Path.Combine(m_Folder, "Cache"), "*", SearchOption.AllDirectories), Is.Empty);
            Assert.That(OfflineMode.Refusals, Is.EqualTo(1));
        }
    }
}
