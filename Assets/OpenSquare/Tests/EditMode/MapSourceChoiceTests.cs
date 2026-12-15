using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// Choosing a real map's OpenStreetMap source by its size (issue #1158):
    /// no address built in, the own server for small maps, the extract for big
    /// ones and when the server is busy, and never a public Overpass server
    /// (issue #1099). Fakes only: nothing here touches the web.
    /// </summary>
    public class MapSourceChoiceTests
    {
        const string Own = "https://maps.example.org/api/interpreter";

        [TearDown]
        public void TearDown() => MapServices.UseDefaults();

        [Test]
        public void NoServerAddressIsBuiltIn()
        {
            Assert.That(MapServices.OwnOverpass, Is.Empty);
            Assert.That(MapServices.OwnOverpassMaxKm2, Is.EqualTo(MapSourceChoice.DefaultMaxAreaKm2));
            Assert.That(MapServices.OsmSourceFor("cache", -9.2, 38.7, -9.1, 38.75), Is.InstanceOf<GeofabrikSource>());
            Assert.That(MapSourceChoice.Choose(string.Empty, 1, 100), Is.EqualTo(OsmSourceKind.Extract));
            Assert.That(MapSourceChoice.Choose(null, 1, 100), Is.EqualTo(OsmSourceKind.Extract));
        }

        [Test]
        public void SmallMapsUseTheOwnServerAndBigOnesTheExtract()
        {
            MapServices.UseOwnOverpass(Own, 100);
            // About 5 km by 5 km.
            Assert.That(MapServices.OsmSourceFor("cache", -9.20, 38.70, -9.15, 38.745), Is.InstanceOf<FallbackOsmSource>());
            // About 50 km by 50 km.
            Assert.That(MapServices.OsmSourceFor("cache", -9.5, 38.5, -9.0, 38.95), Is.InstanceOf<GeofabrikSource>());

            Assert.That(MapSourceChoice.Choose(Own, 100, 100), Is.EqualTo(OsmSourceKind.OwnOverpass), "the limit itself is small");
            Assert.That(MapSourceChoice.Choose(Own, 100.5, 100), Is.EqualTo(OsmSourceKind.Extract));
            Assert.That(MapSourceChoice.Choose(Own, double.NaN, 100), Is.EqualTo(OsmSourceKind.Extract));
        }

        [Test]
        public void AreaIsKilometresWhereverTheMapIs()
        {
            // 0.1 degree of latitude is 11.06 km; of longitude, 11.13 km at the equator and half that at 60 degrees.
            Assert.That(MapSourceChoice.AreaKm2(0, 0, 0.1, 0.1), Is.EqualTo(11.06 * 11.13).Within(0.5));
            Assert.That(MapSourceChoice.AreaKm2(10, 59.95, 10.1, 60.05), Is.EqualTo(11.06 * 5.57).Within(0.5));
            Assert.That(MapSourceChoice.AreaKm2(double.NaN, 0, 1, 1), Is.EqualTo(double.MaxValue));
        }

        [Test]
        public void APublicOverpassServerIsNeverTheOwnServer()
        {
            foreach (string address in new[]
                     {
                         "https://overpass-api.de/api/interpreter",
                         "https://lz4.overpass-api.de/api/interpreter",
                         "https://overpass.kumi.systems/api/interpreter",
                         "https://overpass.private.coffee/api/interpreter",
                         "https://OVERPASS-API.DE/api/interpreter",
                     })
            {
                Assert.That(MapSourceChoice.CleanOwn(address), Is.Empty, address);
                MapServices.UseOwnOverpass(address, 100);
                Assert.That(MapServices.OwnOverpass, Is.Empty, address);
                Assert.That(MapServices.OsmSourceFor("cache", -9.20, 38.70, -9.15, 38.745), Is.InstanceOf<GeofabrikSource>(), address);
            }

            Assert.That(MapSourceChoice.CleanOwn("not an address"), Is.Empty);
            Assert.That(MapSourceChoice.CleanOwn("ftp://maps.example.org/x"), Is.Empty);
            Assert.That(MapSourceChoice.CleanOwn("  " + Own + " "), Is.EqualTo(Own));
        }

        [Test]
        public void TheSizeLimitStaysWithinItsBounds()
        {
            MapServices.UseOwnOverpass(Own, 0);
            Assert.That(MapServices.OwnOverpassMaxKm2, Is.EqualTo(MapSourceChoice.LeastMaxAreaKm2));
            MapServices.UseOwnOverpass(Own, int.MaxValue);
            Assert.That(MapServices.OwnOverpassMaxKm2, Is.EqualTo(MapSourceChoice.MostMaxAreaKm2));
            MapServices.UseDefaults();
            Assert.That(MapServices.OwnOverpass, Is.Empty);
            Assert.That(MapServices.OwnOverpassMaxKm2, Is.EqualTo(MapSourceChoice.DefaultMaxAreaKm2));
        }

        [Test]
        public void ABusyServerFallsBackToTheExtractForTheRestOfTheBatch()
        {
            var own = new FakeSource { Throw = () => new OverpassUnavailableException("HTTP 429") };
            var extract = new FakeSource();
            var said = new List<string>();
            var source = new FallbackOsmSource(own, () => extract);
            source.Status += said.Add;
            source.BeginBatch();

            source.Fetch("one", "a", CancellationToken.None);
            source.Fetch("two", "b", CancellationToken.None);

            Assert.That(own.Asked, Is.EqualTo(new[] { "one" }), "a busy server is not asked again");
            Assert.That(extract.Asked, Is.EqualTo(new[] { "one", "two" }));
            Assert.That(source.UsingFallback, Is.True);
            Assert.That(said.Count, Is.EqualTo(1));

            // The next map tries the own server again.
            own.Throw = null;
            source.BeginBatch();
            source.Fetch("three", "c", CancellationToken.None);
            Assert.That(own.Asked, Is.EqualTo(new[] { "one", "three" }));
            Assert.That(source.UsingFallback, Is.False);
        }

        [Test]
        public void AnAnsweringServerIsUsedAndTheExtractNeverMade()
        {
            var own = new FakeSource();
            bool made = false;
            var source = new FallbackOsmSource(own, () =>
            {
                made = true;
                return new FakeSource();
            });
            source.BeginBatch();
            source.Fetch("q", "p", CancellationToken.None);
            Assert.That(own.Asked, Is.EqualTo(new[] { "q" }));
            Assert.That(made, Is.False);
        }

        [Test]
        public void AQueryTheServerCannotRunGoesToTheExtractAlone()
        {
            var own = new FakeSource { Throw = () => new IOException("could not run it") };
            var extract = new FakeSource();
            var source = new FallbackOsmSource(own, () => extract);
            source.BeginBatch();
            source.Fetch("one", "a", CancellationToken.None);
            own.Throw = null;
            source.Fetch("two", "b", CancellationToken.None);

            Assert.That(own.Asked, Is.EqualTo(new[] { "one", "two" }));
            Assert.That(extract.Asked, Is.EqualTo(new[] { "one" }));
            Assert.That(source.UsingFallback, Is.False);
        }

        [Test]
        public void CancellingIsNotAFallback()
        {
            var own = new FakeSource { Throw = () => new OperationCanceledException() };
            var extract = new FakeSource();
            var source = new FallbackOsmSource(own, () => extract);
            source.BeginBatch();
            Assert.Throws<OperationCanceledException>(() => source.Fetch("q", "p", CancellationToken.None));
            Assert.That(extract.Asked, Is.Empty);
        }

        [Test]
        public void TheExtractsOwnFailureReachesTheCaller()
        {
            var own = new FakeSource { Throw = () => new OverpassUnavailableException("busy") };
            var extract = new FakeSource { Throw = () => new IOException("no extract") };
            var source = new FallbackOsmSource(own, () => extract);
            source.BeginBatch();
            Assert.Throws<IOException>(() => source.Fetch("q", "p", CancellationToken.None));
        }

        sealed class FakeSource : IOsmSource
        {
            public readonly List<string> Asked = new List<string>();
            public Func<Exception> Throw;

            public event Action<string> Status
            {
                add { }
                remove { }
            }

            public event Action<int> Waiting
            {
                add { }
                remove { }
            }

            public void BeginBatch()
            {
            }

            public void Fetch(string query, string path, CancellationToken cancel)
            {
                Asked.Add(query);
                if (Throw != null) throw Throw();
            }
        }
    }
}
