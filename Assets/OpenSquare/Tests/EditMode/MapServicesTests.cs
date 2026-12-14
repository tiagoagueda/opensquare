using System;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The map services a real map is made from (issue #1010): addresses as
    /// settings that fall back to the defaults when wrong, the pause between
    /// Overpass requests, and the place-search cache's keys and lifetime.
    /// </summary>
    public class MapServicesTests
    {
        [TearDown]
        public void TearDown() => MapServices.UseDefaults();

        [Test]
        public void TheDefaultsAreInForceUntilTheSettingsSayOtherwise()
        {
            Assert.That(MapServices.Elevation, Is.EqualTo(MapServices.DefaultElevation));
            Assert.That(MapServices.Overpass, Is.EqualTo(MapServices.DefaultOverpass));

            MapServices.Use("https://dem.example.org/{0}.tif", new[] { "https://overpass.example.org/api/interpreter" });
            Assert.That(MapServices.Elevation, Is.EqualTo("https://dem.example.org/{0}.tif"));
            Assert.That(MapServices.Overpass, Is.EqualTo(new[] { "https://overpass.example.org/api/interpreter" }));

            // The copy handed out cannot change the servers in force.
            MapServices.Overpass[0] = "https://elsewhere.example.org";
            Assert.That(MapServices.Overpass[0], Is.EqualTo("https://overpass.example.org/api/interpreter"));
        }

        [Test]
        public void RealMapsUseGeofabriksExtractsUnlessTheSettingsSayOverpass()
        {
            // Issue #1099: the public Overpass servers ban a computer that builds many maps.
            Assert.That(MapServices.UseOverpass, Is.False);
            Assert.That(MapServices.ExtractIndex, Is.EqualTo(MapServices.DefaultExtractIndex));
            Assert.That(MapServices.OsmSourceFor("cache", -9.2, 38.7, -9.1, 38.8), Is.InstanceOf<GeofabrikSource>());

            MapServices.UseExtracts("https://mirror.example.org/index-v1.json", true);
            Assert.That(MapServices.ExtractIndex, Is.EqualTo("https://mirror.example.org/index-v1.json"));
            Assert.That(MapServices.OsmSourceFor("cache", -9.2, 38.7, -9.1, 38.8), Is.InstanceOf<OverpassClient>());

            MapServices.UseExtracts("not an address", false);
            Assert.That(MapServices.ExtractIndex, Is.EqualTo(MapServices.DefaultExtractIndex));
            Assert.That(MapServices.UseOverpass, Is.False);
        }

        [Test]
        public void AWrongAddressFallsBackToTheDefault()
        {
            Assert.That(MapServices.CleanElevation("https://dem.example.org/tile.tif"), Is.EqualTo(MapServices.DefaultElevation), "no {0}");
            Assert.That(MapServices.CleanElevation("https://dem.example.org/{0}/{1}.tif"), Is.EqualTo(MapServices.DefaultElevation), "another placeholder would throw in string.Format");
            Assert.That(MapServices.CleanElevation("file:///etc/{0}"), Is.EqualTo(MapServices.DefaultElevation), "only the web");
            Assert.That(MapServices.CleanElevation("not an address {0}"), Is.EqualTo(MapServices.DefaultElevation));
            Assert.That(MapServices.CleanElevation(null), Is.EqualTo(MapServices.DefaultElevation));

            string[] kept = MapServices.CleanOverpass(new[] { "ftp://x", " https://a.example.org/api ", "https://a.example.org/api", "", null, "http://b.example.org/api" });
            Assert.That(kept, Is.EqualTo(new[] { "https://a.example.org/api", "http://b.example.org/api" }));
            Assert.That(MapServices.CleanOverpass(new[] { "nonsense" }), Is.EqualTo(MapServices.DefaultOverpass));
            Assert.That(MapServices.CleanOverpass(null), Is.EqualTo(MapServices.DefaultOverpass));

            var many = new string[20];
            for (int i = 0; i < many.Length; i++) many[i] = "https://s" + i + ".example.org/api";
            Assert.That(MapServices.CleanOverpass(many).Length, Is.EqualTo(MapServices.MaxOverpassServers));

            Assert.That(MapServices.SplitServers("https://a.example.org, https://b.example.org;https://c.example.org"),
                Is.EqualTo(new[] { "https://a.example.org", "https://b.example.org", "https://c.example.org" }));
        }

        [Test]
        public void OverpassIsAskedAfterAFewRandomSeconds()
        {
            Assert.That(MapServices.PauseBetweenRequests(0).TotalSeconds, Is.EqualTo(MapServices.MinPauseSeconds));
            Assert.That(MapServices.PauseBetweenRequests(1).TotalSeconds, Is.EqualTo(MapServices.MaxPauseSeconds));
            Assert.That(MapServices.PauseBetweenRequests(0.5).TotalSeconds, Is.InRange(MapServices.MinPauseSeconds, MapServices.MaxPauseSeconds));
            Assert.That(MapServices.PauseBetweenRequests(double.NaN).TotalSeconds, Is.EqualTo(MapServices.MinPauseSeconds));
            Assert.That(MapServices.PauseBetweenRequests(7).TotalSeconds, Is.EqualTo(MapServices.MaxPauseSeconds));
        }

        [Test]
        public void TheSameWordsFindTheSameCachedSearch()
        {
            const string server = "https://nominatim.openstreetmap.org/search";
            Assert.That(MapServices.SearchKey("  Porto   Alegre "), Is.EqualTo("porto alegre"));
            Assert.That(MapServices.SearchCacheFileName(server, "Porto Alegre"), Is.EqualTo(MapServices.SearchCacheFileName(server, " porto  ALEGRE")));
            Assert.That(MapServices.SearchCacheFileName(server, "Porto"), Is.Not.EqualTo(MapServices.SearchCacheFileName(server, "Porto Alegre")));
            Assert.That(MapServices.SearchCacheFileName("https://other.example.org/search", "Porto"), Is.Not.EqualTo(MapServices.SearchCacheFileName(server, "Porto")));

            string name = MapServices.SearchCacheFileName(server, "../../etc/passwd");
            Assert.That(name, Does.Match("^[0-9a-f]{32}\\.json$"), "the words never make a path");

            var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
            Assert.That(MapServices.SearchIsFresh(now.AddDays(-1), now), Is.True);
            Assert.That(MapServices.SearchIsFresh(now - MapServices.SearchCacheLifetime, now), Is.False);
            Assert.That(MapServices.SearchIsFresh(now.AddDays(2), now), Is.False, "a date from the future is not trusted");
        }
    }
}
