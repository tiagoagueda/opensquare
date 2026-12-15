using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// Cutting a map's surroundings out of a Geofabrik extract quickly
    /// (#1099 follow-up): blocks decoded on several threads give the same cut
    /// as one; a pass over a sorted file reads only its part; the nodes
    /// outside the box come only from the blocks holding them; tags no part
    /// of the game reads are left out; and a cut kept on disk reads back the
    /// same, and is not used when it is damaged or from another file.
    /// Against files a test helper writes; nothing is downloaded.
    /// </summary>
    public class GeofabrikCutTests
    {
        string m_Folder;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "opensquare-cut-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        /// <summary>A small region in many small blocks, so the threads have something to share.</summary>
        string Region(int streets = 3000, int blockSize = 500)
        {
            OsmPbfFixture f = GeofabrikCutBenchmarks.Region(streets);
            f.BlockSize = blockSize;
            return f.Write(Path.Combine(m_Folder, "region-" + streets + "-" + blockSize + ".osm.pbf"));
        }

        const double W = -8.3, S = 38.7, E = -7.7, N = 39.3;

        [Test]
        public void TheCutIsTheSameOnAnyNumberOfThreads()
        {
            string pbf = Region();
            string one = OsmPbfFixture.Digest(OsmExtract.Clip(new[] { pbf }, W, S, E, N, 1));
            Assert.That(OsmPbfFixture.Digest(OsmExtract.Clip(new[] { pbf }, W, S, E, N, 2)), Is.EqualTo(one));
            Assert.That(OsmPbfFixture.Digest(OsmExtract.Clip(new[] { pbf }, W, S, E, N, 7)), Is.EqualTo(one));
            Assert.That(one, Does.Not.Contain("(0 nodes"), "something was cut");
        }

        [Test]
        public void TwoExtractsSharingNodesGiveEachOnceOnAnyNumberOfThreads()
        {
            string a = new OsmPbfFixture { BlockSize = 2 }
                .Node(1, 38.70, -9.15, "a=b").Node(2, 38.71, -9.15).Node(3, 40.0, -9.0)
                .Way(10, new long[] { 1, 2, 3 }, "highway=residential")
                .Relation(20, new[] { "w10", "n1:stop" }, "type=route", "route=bus")
                .Write(Path.Combine(m_Folder, "a.osm.pbf"));
            string b = new OsmPbfFixture { BlockSize = 2 }
                .Node(2, 38.71, -9.15).Node(4, 38.72, -9.14).Node(5, 41.0, -9.0)
                .Way(10, new long[] { 1, 2, 3 }, "highway=residential").Way(11, new long[] { 4, 5 }, "highway=service")
                .Relation(21, new[] { "r20" }, "type=route_master")
                .Write(Path.Combine(m_Folder, "b.osm.pbf"));
            OsmExtract one = OsmExtract.Clip(new[] { a, b }, -9.2, 38.6, -9.1, 38.8, 1);
            Assert.That(one.NodeCount, Is.EqualTo(5), "1, 2 and 4 in the box; 3 and 5 for the ways leaving it; 2 once");
            Assert.That(one.Ways.Keys, Is.EquivalentTo(new long[] { 10, 11 }));
            Assert.That(one.Relations.Keys, Is.EquivalentTo(new long[] { 20, 21 }), "the master in the other file too");
            Assert.That(OsmPbfFixture.Digest(OsmExtract.Clip(new[] { a, b }, -9.2, 38.6, -9.1, 38.8, 4)), Is.EqualTo(OsmPbfFixture.Digest(one)));
        }

        sealed class Count : IOsmPbfSink
        {
            public readonly List<long> Nodes = new List<long>();
            public int Ways, Relations;

            public void Node(long id, int lat, int lon, KeyValuePair<string, string>[] tags) => Nodes.Add(id);

            public void Way(long id, List<long> refs, KeyValuePair<string, string>[] tags) => Ways++;

            public void Relation(long id, List<OsmMember> members, KeyValuePair<string, string>[] tags) => Relations++;
        }

        [Test]
        public void APassOverASortedFileStopsAfterItsPart()
        {
            string pbf = Region(200, 100);
            using FileStream stream = File.OpenRead(pbf);
            var reader = new OsmPbfReader(stream) { Threads = 3 };
            long reached = 0;
            var nodes = new Count();
            reader.Read(nodes, OsmKinds.Nodes, 0, -1, CancellationToken.None, at => reached = at);
            Assert.That(reader.FirstWayBlob, Is.GreaterThan(0));
            Assert.That(reader.FirstRelationBlob, Is.EqualTo(-1), "no relation block was opened");
            Assert.That(reached, Is.LessThan(stream.Length));
            Assert.That(nodes.Ways, Is.Zero);

            var ways = new Count();
            reader.Read(ways, OsmKinds.Ways, reader.FirstWayBlob);
            Assert.That(ways.Ways, Is.EqualTo(200 + 40));
            Assert.That(reader.FirstRelationBlob, Is.GreaterThan(reader.FirstWayBlob));
        }

        [Test]
        public void OnlyTheBlocksHoldingTheIdsWantedAreRead()
        {
            var f = new OsmPbfFixture { BlockSize = 3 };
            for (long id = 1; id <= 12; id++) f.Node(id, 38.7, -9.1);
            using var stream = new MemoryStream(f.Bytes());
            var reader = new OsmPbfReader(stream) { Threads = 2 };
            reader.Read(new Count(), OsmKinds.Nodes);
            Assert.That(reader.NodeBlocks.Select(b => (b.MinId, b.MaxId)), Is.EqualTo(new[] { (1L, 3L), (4L, 6L), (7L, 9L), (10L, 12L) }));

            var got = new Count();
            reader.ReadBlocks(got, OsmKinds.Nodes, new[] { reader.NodeBlocks[1].Start, reader.NodeBlocks[3].Start });
            Assert.That(got.Nodes, Is.EqualTo(new long[] { 4, 5, 6, 10, 11, 12 }));
        }

        [Test]
        public void TheNodesOutsideTheBoxComeWhole()
        {
            // A way leaving the box whose far nodes sit in blocks of their own.
            var f = new OsmPbfFixture { BlockSize = 2 };
            f.Node(1, 38.70, -9.15).Node(2, 38.71, -9.15);
            for (long id = 3; id <= 20; id++) f.Node(id, 45.0, 2.0);
            f.Node(21, 40.0, -9.0).Node(22, 40.1, -9.0);
            f.Way(30, new long[] { 1, 2, 21, 22 }, "highway=primary");
            string pbf = f.Write(Path.Combine(m_Folder, "far.osm.pbf"));
            OsmExtract data = OsmExtract.Clip(new[] { pbf }, -9.2, 38.6, -9.1, 38.8, 3);
            Assert.That(data.NodeCount, Is.EqualTo(4));
            Assert.That(data.TryNode(22, out int lat, out _), Is.True);
            Assert.That(lat, Is.EqualTo(401_000_000));
            Assert.That(data.Ways[30].MaxLat, Is.EqualTo(401_000_000), "the way's box reaches its far end");
        }

        [Test]
        public void TagsNoPartOfTheGameReadsAreLeftOut()
        {
            string pbf = new OsmPbfFixture()
                .Node(1, 38.70, -9.15, "amenity=bench", "source=survey", "note=old", "name:en=Bench", "fixme=check")
                .Node(2, 38.71, -9.15)
                .Way(10, new long[] { 1, 2 }, "highway=residential", "name=Rua Augusta", "maxspeed=50", "source:maxspeed=PT:urban", "source:geometry=bing", "check_date=2024-01-01")
                .Write(Path.Combine(m_Folder, "tags.osm.pbf"));
            OsmExtract data = OsmExtract.Clip(new[] { pbf }, -9.2, 38.6, -9.1, 38.8);
            Assert.That(data.NodeTags[1].Select(t => t.Key), Is.EqualTo(new[] { "amenity" }));
            Assert.That(data.Ways[10].Tags.Select(t => t.Key), Is.EqualTo(new[] { "highway", "name", "maxspeed", "source:maxspeed" }));
        }

        [Test]
        public void ADamagedBlockAmongManyIsRefusedWithTheReadersOwnException()
        {
            var f = new OsmPbfFixture { BlockSize = 2 };
            for (long id = 1; id <= 40; id++) f.Node(id, 38.7, -9.1, "k=v");
            string path = Path.Combine(m_Folder, "damaged.osm.pbf");
            using (var file = new FileStream(path, FileMode.Create))
            {
                byte[] good = f.Bytes();
                file.Write(good, 0, good.Length);

                // After twenty good blocks, one whose group runs past its end.
                OsmPbfFixture.WriteBlob(file, "OSMData", new byte[] { 0x12, 0x7F, 1, 2, 3 }, true);
            }

            Assert.Throws<OsmPbfException>(() => OsmExtract.Clip(new[] { path }, -9.2, 38.6, -9.0, 38.8, 4));
        }

        [Test]
        public void ACutCancelledStops()
        {
            string pbf = Region(500, 50);
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            Assert.Throws<OperationCanceledException>(() => OsmExtract.Clip(new[] { pbf }, W, S, E, N, 4, null, cancel.Token));
        }

        // ------------------------------------------------------------ kept on disk

        [Test]
        public void ACutKeptOnDiskReadsBackTheSame()
        {
            string pbf = Region();
            OsmExtract data = OsmExtract.Clip(new[] { pbf }, W, S, E, N);
            string path = Path.Combine(m_Folder, "cut.bin");
            data.Save(path, "the key");
            OsmExtract back = OsmExtract.Load(path, "the key");
            Assert.That(back, Is.Not.Null);
            Assert.That(OsmPbfFixture.Digest(back), Is.EqualTo(OsmPbfFixture.Digest(data)));
            Assert.That(back.Covers(W, S, E, N), Is.True);
            Assert.That(File.Exists(path + ".part"), Is.False);
        }

        [Test]
        public void ACutFromAnythingElseIsNotUsed()
        {
            OsmExtract data = OsmExtract.Clip(new[] { Region(300) }, W, S, E, N);
            string path = Path.Combine(m_Folder, "cut.bin");
            data.Save(path, "portugal.osm.pbf:100:1");
            Assert.That(OsmExtract.Load(path, "portugal.osm.pbf:101:1"), Is.Null, "another file");
            Assert.That(OsmExtract.Load(Path.Combine(m_Folder, "none.bin"), "x"), Is.Null, "no cut");
        }

        [TestCase(0.5)]
        [TestCase(0.9)]
        [TestCase(0.999)]
        public void ADamagedCutIsNotUsed(double keep)
        {
            OsmExtract data = OsmExtract.Clip(new[] { Region(300) }, W, S, E, N);
            string path = Path.Combine(m_Folder, "cut.bin");
            data.Save(path, "k");
            byte[] bytes = File.ReadAllBytes(path);
            Array.Resize(ref bytes, (int)(bytes.Length * keep));
            File.WriteAllBytes(path, bytes);
            Assert.That(OsmExtract.Load(path, "k"), Is.Null);
        }

        [Test]
        public void ACutOfNonsenseIsNotUsed()
        {
            string path = Path.Combine(m_Folder, "cut.bin");
            var random = new Benchmark.Seeded(7);
            var bytes = new byte[4096];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)random.Next();
            File.WriteAllBytes(path, bytes);
            Assert.That(OsmExtract.Load(path, "k"), Is.Null);
        }
    }
}
