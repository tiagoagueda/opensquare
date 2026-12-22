using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>Street lamps and other still instances sorted into map chunks and regions for drawing (issue #1124).</summary>
    public class InstanceChunksTests
    {
        static InstanceChunks Grouped(float[] x, float[] z)
        {
            var chunks = new InstanceChunks();
            chunks.Group(x, z, x.Length);
            return chunks;
        }

        [Test]
        public void EveryInstanceIsInExactlyOneChunkAndOneRegion()
        {
            var x = new List<float>();
            var z = new List<float>();
            for (int i = 0; i < 2000; i++)
            {
                x.Add((i * 37 % 997) * 13.1f - 6000f);
                z.Add((i * 53 % 991) * 11.7f - 4000f);
            }

            var chunks = new InstanceChunks();
            chunks.Group(x, z, x.Count);
            var seen = new HashSet<int>(chunks.Order);
            Assert.AreEqual(x.Count, seen.Count);

            int inChunks = 0;
            foreach (InstanceChunks.Chunk c in chunks.Chunks)
            {
                inChunks += c.Count;
                for (int k = c.Start; k < c.Start + c.Count; k++)
                {
                    int i = chunks.Order[k];
                    Assert.AreEqual(c.X, InstanceChunks.Cell(x[i], chunks.ChunkSize));
                    Assert.AreEqual(c.Z, InstanceChunks.Cell(z[i], chunks.ChunkSize));
                }
            }

            Assert.AreEqual(x.Count, inChunks);
            int inRegions = 0;
            foreach (InstanceChunks.Region r in chunks.Regions)
            {
                inRegions += r.Count;
                int fromChunks = 0;
                for (int c = r.FirstChunk; c < r.FirstChunk + r.ChunkCount; c++)
                {
                    InstanceChunks.Chunk chunk = chunks.Chunks[c];
                    Assert.AreEqual(r.X, InstanceChunks.RegionOf(chunk.X));
                    Assert.AreEqual(r.Z, InstanceChunks.RegionOf(chunk.Z));
                    fromChunks += chunk.Count;
                }

                Assert.AreEqual(r.Count, fromChunks, "a region's run is its chunks' runs");
                Assert.AreEqual(r.Start, chunks.Chunks[r.FirstChunk].Start);
            }

            Assert.AreEqual(x.Count, inRegions);
        }

        [Test]
        public void TheOrderIsTheSameWhateverTheInputOrderOfEqualChunks()
        {
            InstanceChunks a = Grouped(new[] { 10f, 300f, 20f, 5000f }, new[] { 10f, 10f, 30f, -10f });
            Assert.AreEqual(new[] { 3, 0, 2, 1 }, a.Order, "region (1, -1) first, then region (0, 0): its chunk (0, 0) in index order, then (1, 0)");
            InstanceChunks b = Grouped(new[] { 10f, 300f, 20f, 5000f }, new[] { 10f, 10f, 30f, -10f });
            Assert.AreEqual(a.Order, b.Order);
        }

        [Test]
        public void NegativeCoordinatesFallInTheirOwnChunksAndRegions()
        {
            Assert.AreEqual(-1, InstanceChunks.Cell(-0.5f, 256f));
            Assert.AreEqual(0, InstanceChunks.Cell(0f, 256f));
            Assert.AreEqual(-1, InstanceChunks.RegionOf(-1));
            Assert.AreEqual(-1, InstanceChunks.RegionOf(-InstanceChunks.ChunksPerRegion));
            Assert.AreEqual(-2, InstanceChunks.RegionOf(-InstanceChunks.ChunksPerRegion - 1));
            Assert.AreEqual(0, InstanceChunks.RegionOf(InstanceChunks.ChunksPerRegion - 1));
            Assert.AreEqual(1, InstanceChunks.RegionOf(InstanceChunks.ChunksPerRegion));
        }

        [Test]
        public void ABadPositionGoesInTheMiddleChunkRatherThanFailing()
        {
            InstanceChunks c = Grouped(new[] { float.NaN, float.PositiveInfinity }, new[] { 1f, float.NegativeInfinity });
            Assert.AreEqual(1, c.Chunks.Count);
            Assert.AreEqual(0, c.Chunks[0].X);
        }

        [Test]
        public void NothingToGroupLeavesNoChunks()
        {
            InstanceChunks c = Grouped(new float[0], new float[0]);
            Assert.IsEmpty(c.Order);
            Assert.IsEmpty(c.Chunks);
            Assert.IsEmpty(c.Regions);
        }

        [Test]
        public void BatchesSplitARunAtTheBatchSize()
        {
            var batches = new List<(int start, int count)>();
            InstanceChunks.Batches(10, 2500, 1023, batches);
            Assert.AreEqual(new List<(int, int)> { (10, 1023), (1033, 1023), (2056, 454) }, batches);
        }
    }
}
