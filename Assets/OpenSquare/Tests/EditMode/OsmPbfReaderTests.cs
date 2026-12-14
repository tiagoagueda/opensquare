using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The PBF reader of Geofabrik's extracts (issue #1099): nodes, ways,
    /// relations and their tags read back as written, and a damaged or
    /// hostile file refused with <see cref="OsmPbfException"/>, never another
    /// kind of exception and never a huge allocation. Against small files a
    /// test helper writes (<see cref="OsmPbfFixture"/>); nothing is downloaded.
    /// </summary>
    public class OsmPbfReaderTests
    {
        sealed class Collect : IOsmPbfSink
        {
            public readonly List<(long id, int lat, int lon, KeyValuePair<string, string>[] tags)> Nodes = new List<(long, int, int, KeyValuePair<string, string>[])>();
            public readonly List<(long id, long[] refs, KeyValuePair<string, string>[] tags)> Ways = new List<(long, long[], KeyValuePair<string, string>[])>();
            public readonly List<(long id, OsmMember[] members, KeyValuePair<string, string>[] tags)> Relations = new List<(long, OsmMember[], KeyValuePair<string, string>[])>();

            public void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags) => Nodes.Add((id, lat, lon, tags));
            public void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags) => Ways.Add((id, refs.ToArray(), tags));
            public void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags) => Relations.Add((id, members.ToArray(), tags));
        }

        static OsmPbfFixture Sample() => new OsmPbfFixture()
            .Node(1, 38.7071234, -9.1365432, "highway=traffic_signals")
            .Node(2, 38.7080000, -9.1300000)
            .Node(5, -33.8688000, 151.2093000, "name=São Paulo ✓")
            .Way(10, new long[] { 1, 2, 5 }, "highway=residential", "name=Rua Augusta")
            .Way(11, new long[] { 2, 1 })
            .Relation(20, new[] { "w10:outer", "n1:stop", "r21:" }, "type=route", "route=bus");

        static Collect Read(byte[] bytes, OsmKinds kinds = OsmKinds.All)
        {
            var sink = new Collect();
            using var stream = new MemoryStream(bytes);
            new OsmPbfReader(stream).Read(sink, kinds);
            return sink;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WhatIsWrittenIsReadBack(bool compress)
        {
            OsmPbfFixture fixture = Sample();
            fixture.Compress = compress;
            Collect got = Read(fixture.Bytes());

            Assert.That(got.Nodes.Count, Is.EqualTo(3));
            Assert.That(got.Nodes[0].id, Is.EqualTo(1));
            Assert.That(got.Nodes[0].lat, Is.EqualTo(387071234));
            Assert.That(got.Nodes[0].lon, Is.EqualTo(-91365432));
            Assert.That(got.Nodes[0].tags[0], Is.EqualTo(new KeyValuePair<string, string>("highway", "traffic_signals")));
            Assert.That(got.Nodes[1].tags, Is.Empty);
            Assert.That(got.Nodes[2].lat, Is.EqualTo(-338688000));
            Assert.That(got.Nodes[2].lon, Is.EqualTo(1512093000));
            Assert.That(got.Nodes[2].tags[0].Value, Is.EqualTo("São Paulo ✓"));

            Assert.That(got.Ways.Count, Is.EqualTo(2));
            Assert.That(got.Ways[0].refs, Is.EqualTo(new long[] { 1, 2, 5 }));
            Assert.That(got.Ways[0].tags.Length, Is.EqualTo(2));
            Assert.That(got.Ways[1].refs, Is.EqualTo(new long[] { 2, 1 }), "deltas going back");
            Assert.That(got.Ways[1].tags, Is.Empty);

            Assert.That(got.Relations.Count, Is.EqualTo(1));
            OsmMember[] m = got.Relations[0].members;
            Assert.That(m.Length, Is.EqualTo(3));
            Assert.That((m[0].Type, m[0].Ref, m[0].Role), Is.EqualTo((OsmMemberType.Way, 10L, "outer")));
            Assert.That((m[1].Type, m[1].Ref, m[1].Role), Is.EqualTo((OsmMemberType.Node, 1L, "stop")));
            Assert.That((m[2].Type, m[2].Ref, m[2].Role), Is.EqualTo((OsmMemberType.Relation, 21L, "")));
        }

        [Test]
        public void OnlyTheKindsAskedForAreRead()
        {
            Collect got = Read(Sample().Bytes(), OsmKinds.Ways);
            Assert.That(got.Nodes, Is.Empty);
            Assert.That(got.Relations, Is.Empty);
            Assert.That(got.Ways.Count, Is.EqualTo(2));
        }

        [Test]
        public void ASortedFileSaysWhereItsWaysAndRelationsBegin()
        {
            byte[] bytes = Sample().Bytes();
            using var stream = new MemoryStream(bytes);
            var reader = new OsmPbfReader(stream);
            reader.Read(new Collect(), OsmKinds.All);
            Assert.That(reader.Sorted, Is.True);
            Assert.That(reader.FirstWayBlob, Is.GreaterThan(0));
            Assert.That(reader.FirstRelationBlob, Is.GreaterThan(reader.FirstWayBlob));

            // Only the ways' part: no node or relation block is even opened.
            var ways = new Collect();
            reader.Read(ways, OsmKinds.All, reader.FirstWayBlob, reader.FirstRelationBlob);
            Assert.That(ways.Ways.Count, Is.EqualTo(2));
            Assert.That(ways.Nodes, Is.Empty);
            Assert.That(ways.Relations, Is.Empty);
        }

        // ------------------------------------------------------------ hostile and damaged files

        [Test]
        public void AHugeBlockHeaderIsRefusedBeforeAnythingIsAllocated()
        {
            byte[] bytes = { 0x7F, 0xFF, 0xFF, 0xFF, 1, 2, 3 };
            Assert.Throws<OsmPbfException>(() => Read(bytes));
        }

        [Test]
        public void ABlockThatSaysItUnpacksToAGigabyteIsRefused()
        {
            using var file = new MemoryStream();
            var header = new OsmPbfFixture.Proto();
            header.String(4, "OsmSchema-V0.6");
            OsmPbfFixture.WriteBlob(file, "OSMHeader", header.ToArray(), false);
            // A blob whose raw_size claims 1 GiB around a tiny zlib stream.
            var blob = new OsmPbfFixture.Proto();
            blob.Varint(2, 1UL << 30);
            blob.Bytes(3, OsmPbfFixture.Zlib(new byte[10]));
            WriteRawBlob(file, "OSMData", blob.ToArray());

            var e = Assert.Throws<OsmPbfException>(() => Read(file.ToArray()));
            Assert.That(e.Message, Does.Contain("unpacks"));
        }

        [Test]
        public void ABlockLargerThanTheFormatAllowsIsRefused()
        {
            using var file = new MemoryStream();
            var header = new OsmPbfFixture.Proto();
            header.String(1, "OSMData");
            header.Varint(3, (ulong)OsmPbfReader.MaxBlobBytes + 1);
            byte[] head = header.ToArray();
            file.Write(new byte[] { 0, 0, 0, (byte)head.Length }, 0, 4);
            file.Write(head, 0, head.Length);
            Assert.Throws<OsmPbfException>(() => Read(file.ToArray()));
        }

        [Test]
        public void AFileCutShortIsRefused()
        {
            byte[] bytes = Sample().Bytes();
            Array.Resize(ref bytes, bytes.Length - 7);
            Assert.Throws<OsmPbfException>(() => Read(bytes));
        }

        [Test]
        public void AFileNeedingAFeatureTheGameLacksIsRefused()
        {
            OsmPbfFixture fixture = Sample();
            fixture.Required = new[] { "OsmSchema-V0.6", "DenseNodes", "HistoricalInformation" };
            var e = Assert.Throws<OsmPbfException>(() => Read(fixture.Bytes()));
            Assert.That(e.Message, Does.Contain("HistoricalInformation"));
        }

        [Test]
        public void ABlockCompressedAnotherWayIsRefused()
        {
            using var file = new MemoryStream();
            var header = new OsmPbfFixture.Proto();
            header.String(4, "OsmSchema-V0.6");
            OsmPbfFixture.WriteBlob(file, "OSMHeader", header.ToArray(), false);
            var blob = new OsmPbfFixture.Proto();
            blob.Varint(2, 100);
            blob.Bytes(7, new byte[20]); // Zstandard
            WriteRawBlob(file, "OSMData", blob.ToArray());
            var e = Assert.Throws<OsmPbfException>(() => Read(file.ToArray()));
            Assert.That(e.Message, Does.Contain("Zstandard"));
        }

        [Test]
        public void DataBeforeTheHeaderIsRefused()
        {
            using var file = new MemoryStream();
            OsmPbfFixture.WriteBlob(file, "OSMData", new byte[0], false);
            Assert.Throws<OsmPbfException>(() => Read(file.ToArray()));
        }

        [Test]
        public void NotAPbfFileIsRefused()
        {
            string path = Path.Combine(Path.GetTempPath(), "opensquare-pbf-" + Guid.NewGuid().ToString("N") + ".pbf");
            try
            {
                File.WriteAllText(path, "<html><body>Not found</body></html>");
                Assert.Throws<OsmPbfException>(() => OsmPbfReader.CheckHeader(path));
                File.WriteAllBytes(path, Sample().Bytes());
                Assert.DoesNotThrow(() => OsmPbfReader.CheckHeader(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void ADamagedFileFailsOnlyWithTheReadersOwnException()
        {
            OsmPbfFixture fixture = Sample();
            fixture.Compress = false; // damage reaches the protobuf, not only zlib's checks
            byte[] good = fixture.Bytes();
            var random = new Random(1099);
            for (int round = 0; round < 400; round++)
            {
                byte[] bad = (byte[])good.Clone();
                int flips = 1 + random.Next(4);
                for (int i = 0; i < flips; i++) bad[random.Next(bad.Length)] = (byte)random.Next(256);
                try
                {
                    Read(bad);
                }
                catch (OsmPbfException)
                {
                    // Refused: fine.
                }
                catch (Exception e)
                {
                    Assert.Fail($"round {round}: {e.GetType().Name}: {e.Message}");
                }
            }

            fixture.Compress = true;
            good = fixture.Bytes();
            for (int round = 0; round < 200; round++)
            {
                byte[] bad = (byte[])good.Clone();
                bad[random.Next(bad.Length)] ^= (byte)(1 + random.Next(255));
                try
                {
                    Read(bad);
                }
                catch (OsmPbfException)
                {
                }
                catch (Exception e)
                {
                    Assert.Fail($"compressed round {round}: {e.GetType().Name}: {e.Message}");
                }
            }
        }

        static void WriteRawBlob(Stream file, string type, byte[] body)
        {
            var header = new OsmPbfFixture.Proto();
            header.String(1, type);
            header.Varint(3, (ulong)body.Length);
            byte[] head = header.ToArray();
            file.Write(new byte[] { 0, 0, 0, (byte)head.Length }, 0, 4);
            file.Write(head, 0, head.Length);
            file.Write(body, 0, body.Length);
        }
    }
}
