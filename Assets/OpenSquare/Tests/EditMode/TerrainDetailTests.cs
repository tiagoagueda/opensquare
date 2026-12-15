using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The terrain detail layer on its own (issue #127): tiles, blocks inside them (issue #1084), the 0.5 m level
    /// (issue #1083), refining, shared edges, planning a writer's samples, saving. Spacings are in half-metres.
    /// </summary>
    public class TerrainDetailTests
    {
        // A 1000 m by 600 m map with 8 m cells, centred on the origin: not a whole number of 64 m tiles.
        static TerrainDetail Detail(float cell = 8f) => new TerrainDetail(-500f, -300f, 1000f, 600f, cell);

        const int Half = TerrainDetail.HalfMetre, One = TerrainDetail.OneMetre, Two = TerrainDetail.TwoMetres, Four = TerrainDetail.FourMetres;

        [Test]
        public void EmptyReadsZeroEverywhere()
        {
            TerrainDetail d = Detail();
            Assert.That(d.TilesX, Is.EqualTo(16));
            Assert.That(d.TilesZ, Is.EqualTo(10));
            Assert.That(d.ResidualAt(12.3f, -45.6f), Is.EqualTo(0f));
            Assert.That(d.SpacingAt(0f, 0f), Is.EqualTo(0));
            Assert.That(d.FinestSpacingIn(-500f, -300f, 500f, 300f), Is.EqualTo(0));
        }

        [Test]
        public void SpacingsAreHalfMetresFinerThanTheMapsCells()
        {
            Assert.That(TerrainDetail.Metres(Half), Is.EqualTo(0.5f));
            Assert.That(TerrainDetail.Metres(Four), Is.EqualTo(4f));
            Assert.That(Detail(8f).Allows(Four), Is.True);
            Assert.That(Detail(8f).Allows(Half), Is.True, "the 0.5 m level");
            Assert.That(Detail(8f).Allows(3), Is.False);
            Assert.That(Detail(4f).Allows(Four), Is.False, "a 4 m map gets only 2, 1 and 0.5 m detail");
            Assert.That(Detail(4f).Allows(Two), Is.True);
            Assert.That(Detail(8f).SpacingFor(3f), Is.EqualTo(Two));
            Assert.That(Detail(4f).SpacingFor(10f), Is.EqualTo(Two));
            Assert.That(Detail(16f).SpacingFor(0.7f), Is.EqualTo(Half));
            Assert.That(Detail(16f).SpacingFor(0.3f), Is.EqualTo(Half), "never finer than 0.5 m");
            Assert.Throws<ArgumentOutOfRangeException>(() => Detail().SetResidual(3, 0, 0, 1f));
            Assert.That(TerrainDetail.BlockSizeFor(Four), Is.EqualTo(128), "4 m: a whole 64 m tile");
            Assert.That(TerrainDetail.BlockSizeFor(Two), Is.EqualTo(64));
            Assert.That(TerrainDetail.BlockSizeFor(One), Is.EqualTo(32));
            Assert.That(TerrainDetail.BlockSizeFor(Half), Is.EqualTo(16), "0.5 m: 8 m blocks");
        }

        [Test]
        public void TheBrushPicksItsResolutionFromItsSize()
        {
            Assert.That(Detail(8f).SpacingForBrush(16f), Is.EqualTo(Two), "the smallest brush: about 8 samples across its radius");
            Assert.That(Detail(8f).SpacingForBrush(48f), Is.EqualTo(Four));
            Assert.That(Detail(8f).SpacingForBrush(64f), Is.EqualTo(0), "the map's own 8 m cells are fine enough");
            Assert.That(Detail(8f).SpacingForBrush(400f), Is.EqualTo(0));
            Assert.That(Detail(8f).SpacingForBrush(4f), Is.EqualTo(One));
            Assert.That(Detail(8f).SpacingForBrush(2f), Is.EqualTo(One), "a brush never goes below 1 m: 0.5 m is for kerbs and edges");
            Assert.That(Detail(4f).SpacingForBrush(24f), Is.EqualTo(Two), "a 4 m map has no 4 m detail");
            Assert.That(Detail(4f).SpacingForBrush(32f), Is.EqualTo(0));
            Assert.That(Detail(16f).SpacingForBrush(120f), Is.EqualTo(Four));
            Assert.That(Detail(16f).SpacingForBrush(128f), Is.EqualTo(0));
        }

        [Test]
        public void ASampleIsReadBackAndInterpolatedAround()
        {
            TerrainDetail d = Detail();
            // Sample (510, 310) at 1 m is world (10, 10), inside tile (7, 4).
            d.SetResidual(One, 510, 310, 2f);
            d.Commit();
            Assert.That(d.TileCount, Is.EqualTo(1));
            Assert.That(d.GetTile(7, 4), Is.Not.Null);
            Assert.That(d.BlockAt(10f, 10f).Size, Is.EqualTo(32), "a 1 m write makes a 16 m block, not a 1 m tile");
            Assert.That(d.ResidualAt(10f, 10f), Is.EqualTo(2f));
            Assert.That(d.ResidualAt(10.5f, 10f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(d.ResidualAt(11f, 10f), Is.EqualTo(0f));
            Assert.That(d.Residual(One, 510, 310), Is.EqualTo(2f));
            Assert.That(d.SpacingAt(10f, 10f), Is.EqualTo(One));
            Assert.That(d.FinestSpacingIn(0f, 0f, 20f, 20f), Is.EqualTo(One));
            Assert.That(d.FinestSpacingIn(200f, 0f, 300f, 20f), Is.EqualTo(0));
        }

        [Test]
        public void AHalfMetreSampleIsReadBack()
        {
            TerrainDetail d = Detail();
            // Sample (1021, 621) at 0.5 m is world (10.5, 10.5).
            d.SetResidual(Half, 1021, 621, 0.3f);
            d.Commit();
            Assert.That(d.SpacingAt(10.5f, 10.5f), Is.EqualTo(Half));
            Assert.That(d.BlockAt(10.5f, 10.5f).Size, Is.EqualTo(16), "an 8 m block");
            Assert.That(d.ResidualAt(10.5f, 10.5f), Is.EqualTo(0.3f));
            Assert.That(d.ResidualAt(10.75f, 10.5f), Is.EqualTo(0.15f).Within(1e-6f));
            Assert.That(d.ResidualAt(11f, 10.5f), Is.EqualTo(0f), "half a metre away: a sharp edge");
        }

        [Test]
        public void RefiningKeepsTheSurfaceAndOnlyTheBlockAroundTheWrite()
        {
            TerrainDetail d = Detail();
            // A 4 m bump at world (12, 12): sample (128, 78) at 4 m.
            d.SetResidual(Four, 128, 78, 4f);
            float before = d.ResidualAt(13f, 11f);
            Assert.That(before, Is.EqualTo(4f * 0.75f * 0.75f).Within(1e-5f));

            // Writing one 1 m sample elsewhere in the tile refines only the 16 m block holding it (issue #1084).
            d.SetResidual(One, 540, 300, 0.5f);
            Assert.That(d.SpacingAt(40f, 0f), Is.EqualTo(One));
            Assert.That(d.SpacingAt(13f, 11f), Is.EqualTo(Four), "the bump's corner of the tile stays at 4 m");
            Assert.That(d.ResidualAt(13f, 11f), Is.EqualTo(before).Within(1e-5f));
            Assert.That(d.ResidualAt(12f, 12f), Is.EqualTo(4f));
        }

        [Test]
        public void EdgeSamplesGoIntoEveryTileThatHoldsThem()
        {
            TerrainDetail d = Detail();
            // World (-52, 20) is 448 m and 320 m from the map's corner: a corner of four tiles.
            d.SetResidual(Two, 224, 160, 3f);
            d.Commit();
            Assert.That(d.TileCount, Is.EqualTo(4));
            foreach ((int x, int z, float wx, float wz) in new[] { (6, 4, -53f, 19f), (7, 4, -51f, 19f), (6, 5, -53f, 21f), (7, 5, -51f, 21f) })
            {
                Assert.That(d.GetTile(x, z), Is.Not.Null, $"tile {x},{z}");
                Assert.That(d.SpacingAt(wx, wz), Is.EqualTo(Two));
            }

            // Either side of the edge reads the same: no step between tiles.
            Assert.That(d.ResidualAt(-52.001f, 20f), Is.EqualTo(d.ResidualAt(-51.999f, 20f)).Within(1e-3f));
            Assert.That(d.ResidualAt(-52f, 21f), Is.EqualTo(1.5f).Within(1e-5f));
        }

        [Test]
        public void NeighboursAgreeAlongTheirEdgeAfterRefiningOne()
        {
            TerrainDetail d = Detail();
            // A 4 m sample on the edge between tiles (7,4) and (8,4) (world x = 12, z = -20).
            d.SetResidual(Four, 128, 70, 2f);
            // Refine only a block of tile (8,4) by writing inside it, away from the edge.
            d.SetResidual(One, 540, 300, 1f);
            Assert.That(d.SpacingAt(11f, -20f), Is.EqualTo(Four));
            Assert.That(d.SpacingAt(40f, 0f), Is.EqualTo(One));
            Assert.That(d.ResidualAt(12f, -20f), Is.EqualTo(2f));
            for (float v = 0f; v <= 64f; v += 0.5f)
            {
                float left = d.GetTile(7, 4).Sample(64f, v);
                float right = d.GetTile(8, 4).Sample(0f, v);
                Assert.That(right, Is.EqualTo(left).Within(1e-5f), $"v {v}");
            }
        }

        [Test]
        public void BlocksOfEverySpacingAgreeAlongEveryEdge()
        {
            // Many writes at every spacing over nine tiles: wherever two blocks meet (in a tile or across tiles,
            // at a T-junction or not), both read the same along their shared edge (issue #1084).
            TerrainDetail d = Detail();
            var random = new Random(1084);
            for (int k = 0; k < 400; k++)
            {
                int spacing = TerrainDetail.Spacings[random.Next(4)];
                // World -60 to 60 m on both axes (half-metres 880 to 1120 and 480 to 720 from the map's corner).
                int sx = (880 + random.Next(240)) / spacing, sz = (480 + random.Next(240)) / spacing;
                d.SetResidual(spacing, sx, sz, (float)Math.Round(random.NextDouble() * 4.0 - 2.0, 2));
                if (k % 50 == 49) d.Commit();
            }

            d.Commit();
            int edges = 0;
            foreach (DetailBlock block in d.SortedBlocks())
            {
                for (float t = 0f; t <= block.SizeMetres; t += 0.25f)
                {
                    foreach ((float u, float v, float ox, float oz) in new[]
                             {
                                 (0f, t, -0.01f, 0f), (block.SizeMetres, t, 0.01f, 0f), (t, 0f, 0f, -0.01f), (t, block.SizeMetres, 0f, 0.01f),
                             })
                    {
                        float x = d.MinX + block.MinU + u, z = d.MinZ + block.MinV + v;
                        DetailBlock other = d.BlockAt(x + ox, z + oz);
                        if (other == null || other == block) continue;
                        float mine = block.Sample(u, v);
                        float theirs = other.Sample(x - d.MinX - other.MinU, z - d.MinZ - other.MinV);
                        Assert.That(theirs, Is.EqualTo(mine).Within(1e-4f), $"block {block.X},{block.Z} ({block.Size}) at {u},{v}");
                        edges++;
                    }
                }
            }

            Assert.That(edges, Is.GreaterThan(100), "the test met some edges");
        }

        [Test]
        public void AKerbCostsItsBlocksNotTheWholeTile()
        {
            // A 0.5 m line across tile (8, 4) (issue #1083) holds a small part of the 129 x 129 samples a whole 0.5 m tile would.
            TerrainDetail d = Detail();
            for (int hz = 513; hz < 640; hz++) d.SetResidual(Half, 1050, hz, 0.15f); // world x = 25 m
            d.Commit();
            DetailTile tile = d.GetTile(8, 4);
            Assert.That(tile, Is.Not.Null);
            Assert.That(tile.SampleCount, Is.LessThan(129 * 129 / 3), $"{tile.BlockCount} blocks");
            Assert.That(tile.FinestSpacing, Is.EqualTo(Half));
        }

        [Test]
        public void FlatTilesAreDroppedAndFlatBlocksMerged()
        {
            TerrainDetail d = Detail();
            d.SetResidual(One, 510, 310, 2f);
            d.Commit();
            uint revision = d.Revision;
            d.SetResidual(One, 510, 310, 0f);
            d.Commit();
            Assert.That(d.TileCount, Is.EqualTo(0));
            Assert.That(d.Revision, Is.GreaterThan(revision));

            // Zero into a missing tile makes nothing.
            d.SetResidual(One, 700, 400, 0f);
            Assert.That(d.TileCount, Is.EqualTo(0));

            // Two fine samples in a tile; one goes back to zero and its blocks merge back into coarse ones.
            d.SetResidual(Half, 1021, 621, 1f); // world (10.5, 10.5)
            d.SetResidual(Half, 919, 621, 1f); // world (-40.5, 10.5), the same tile
            d.Commit();
            int split = d.GetTile(7, 4).BlockCount;
            d.SetResidual(Half, 919, 621, 0f);
            d.Commit();
            Assert.That(d.GetTile(7, 4).BlockCount, Is.LessThan(split));
            Assert.That(d.SpacingAt(-40.5f, 10.5f), Is.EqualTo(Four));
            Assert.That(d.ResidualAt(10.5f, 10.5f), Is.EqualTo(1f));
        }

        [Test]
        public void ACommitDropsEveryFlatTileTouchedSinceTheLastOneAndKeepsTheRest()
        {
            // A commit tests only the tiles touched since the last (issue #1100); the result is a full scan's.
            TerrainDetail d = Detail();
            d.SetResidual(One, 10, 10, 1f);     // a tile kept throughout
            d.Refine(5, 3, Two);                // a flat tile made by refining
            d.SetResidual(One, 700, 400, 3f);   // set, then back to zero before the commit
            d.SetResidual(One, 700, 400, 0f);
            d.Commit();
            Assert.That(d.TileCount, Is.EqualTo(1));
            Assert.That(d.ResidualAt(-490f, -290f), Is.EqualTo(1f));

            d.SetResidual(One, 10, 10, 0f);     // the kept tile goes flat later
            d.Commit();
            Assert.That(d.TileCount, Is.EqualTo(0));

            // Flat tiles read from a save are dropped at the next commit, as before.
            d.Refine(1, 1, Four);
            var stream = new MemoryStream();
            d.Write(new BinaryWriter(stream));
            stream.Position = 0;
            TerrainDetail loaded = Detail();
            loaded.Read(new BinaryReader(stream));
            Assert.That(loaded.TileCount, Is.EqualTo(1));
            loaded.Commit();
            Assert.That(loaded.TileCount, Is.EqualTo(0));
        }

        [Test]
        public void SamplesOffTheMapAreIgnored()
        {
            TerrainDetail d = Detail();
            d.SetResidual(One, 1001, 10, 5f);
            d.SetResidual(One, -1, 10, 5f);
            Assert.That(d.TileCount, Is.EqualTo(0));
            // The last sample, on the map's far edge (x = 500 m), is in the partial last tile.
            d.SetResidual(One, 1000, 600, 5f);
            Assert.That(d.TileCount, Is.EqualTo(1));
            Assert.That(d.ResidualAt(500f, 300f), Is.EqualTo(5f));
            Assert.That(d.ResidualAt(900f, 900f), Is.EqualTo(5f), "outside the map reads its edge");
        }

        [Test]
        public void SampleRangeIsClippedToTheMap()
        {
            TerrainDetail d = Detail();
            Assert.That(d.SampleRange(Two, -600f, 10.5f, -490f, 13f, out int sx0, out int sz0, out int sx1, out int sz1), Is.True);
            Assert.That((sx0, sx1), Is.EqualTo((0, 5)));
            Assert.That((sz0, sz1), Is.EqualTo((156, 156)));
            Assert.That(d.SampleRange(One, 600f, 0f, 700f, 1f, out _, out _, out _, out _), Is.False);
        }

        [Test]
        public void APlanVisitsEverySampleOnceAtTheFinestOfItsCell()
        {
            TerrainDetail d = Detail();
            d.SetResidual(Half, 1007, 607, 1f); // world (3.5, 3.5): an 8 m block at 0.5 m
            d.Commit();
            DetailBlock fine = d.BlockAt(3.5f, 3.5f);
            Assert.That(fine.Spacing, Is.EqualTo(Half));

            // A writer at 2 m over world (0..32, 0..32), asking 1 m in the 8 m cell holding world (20, 20).
            float minX = 0f, minZ = 0f, maxX = 32f, maxZ = 32f;
            int cx = (int)Math.Floor((20f - d.MinX) * 2f / TerrainDetail.CellHalves) * TerrainDetail.CellHalves;
            int cz = (int)Math.Floor((20f - d.MinZ) * 2f / TerrainDetail.CellHalves) * TerrainDetail.CellHalves;
            var points = new List<DetailPoint>();
            d.Plan(minX, minZ, maxX, maxZ, Two, points.Add,
                (x, z) => (int)Math.Round((x - d.MinX) * 2f) == cx && (int)Math.Round((z - d.MinZ) * 2f) == cz ? One : 0);

            var seen = new HashSet<(int, int)>();
            foreach (DetailPoint p in points)
            {
                int hx = p.Sx * p.Grid, hz = p.Sz * p.Grid;
                Assert.That(seen.Add((hx, hz)), Is.True, $"({hx}, {hz}) visited once");
                Assert.That(TerrainDetail.GridOf(hx, hz), Is.EqualTo(p.Grid));
            }

            // Expected: the 2 m grid over the area, every 0.5 m sample of the fine block and every 1 m one of the asked cell.
            int ax0 = (int)((minX - d.MinX) * 2f), az0 = (int)((minZ - d.MinZ) * 2f), ax1 = (int)((maxX - d.MinX) * 2f), az1 = (int)((maxZ - d.MinZ) * 2f);
            int expected = 0;
            for (int hz = az0; hz <= az1; hz++)
            {
                for (int hx = ax0; hx <= ax1; hx++)
                {
                    bool want = (hx % Two == 0 && hz % Two == 0) || fine.Contains(hx, hz)
                        || (hx % One == 0 && hz % One == 0 && hx >= cx && hx <= cx + 16 && hz >= cz && hz <= cz + 16);
                    if (!want) continue;
                    expected++;
                    Assert.That(seen.Contains((hx, hz)), Is.True, $"({hx}, {hz}) visited");
                }
            }

            Assert.That(points.Count, Is.EqualTo(expected), "nothing else visited");

            // Written coarse grids first.
            List<DetailPoint> ordered = TerrainDetail.CoarseFirst(points, p => p.Grid);
            for (int i = 1; i < ordered.Count; i++) Assert.That(ordered[i].Grid, Is.LessThanOrEqualTo(ordered[i - 1].Grid));
        }

        [Test]
        public void SurvivesASaveRoundTripInAFixedOrder()
        {
            TerrainDetail d = Detail();
            d.SetResidual(One, 510, 310, 2f);
            d.SetResidual(Four, 10, 10, -1.25f);
            d.SetResidual(Two, 224, 160, 3f);
            d.SetResidual(Half, 1021, 621, 0.4f);
            d.Commit();

            var stream = new MemoryStream();
            d.Write(new BinaryWriter(stream));
            byte[] first = stream.ToArray();

            TerrainDetail loaded = Detail();
            loaded.SetResidual(One, 100, 100, 9f); // replaced by the read
            loaded.Read(new BinaryReader(new MemoryStream(first)));
            Assert.That(loaded.TileCount, Is.EqualTo(d.TileCount));
            Assert.That(loaded.ResidualAt(10f, 10f), Is.EqualTo(2f));
            Assert.That(loaded.ResidualAt(-460f, -260f), Is.EqualTo(-1.25f));
            Assert.That(loaded.ResidualAt(-52f, 20f), Is.EqualTo(3f));
            Assert.That(loaded.ResidualAt(10.5f, 10.5f), Is.EqualTo(0.4f));
            Assert.That(loaded.ResidualAt(-400f, -200f), Is.EqualTo(0f));
            Assert.That(loaded.SpacingAt(10.5f, 10.5f), Is.EqualTo(Half));

            var again = new MemoryStream();
            loaded.Write(new BinaryWriter(again));
            Assert.That(again.ToArray(), Is.EqualTo(first), "the same layer always writes the same bytes");
        }

        [Test]
        public void AnOldSaveLoadsAsOneBlockPerTile()
        {
            // Version 1: one spacing a tile, in metres. Tile (7, 4) at 1 m, with its sample (62, 54) at 2 (world 10, 10).
            var stream = new MemoryStream();
            var writer = new BinaryWriter(stream);
            writer.Write(0x444C534Fu);
            writer.Write(1);
            writer.Write(1);
            writer.Write(7);
            writer.Write(4);
            writer.Write((byte)1);
            for (int i = 0; i < 65 * 65; i++) writer.Write(i == 54 * 65 + 62 ? 2f : 0f);
            stream.Position = 0;

            TerrainDetail d = Detail();
            d.Read(new BinaryReader(stream));
            Assert.That(d.TileCount, Is.EqualTo(1));
            Assert.That(d.GetTile(7, 4).BlockCount, Is.EqualTo(1));
            Assert.That(d.BlockAt(10f, 10f).Size, Is.EqualTo(TerrainDetail.TileHalves));
            Assert.That(d.SpacingAt(10f, 10f), Is.EqualTo(One));
            Assert.That(d.ResidualAt(10f, 10f), Is.EqualTo(2f));
            Assert.That(d.ResidualAt(10.5f, 10f), Is.EqualTo(1f).Within(1e-6f));

            // A 0.5 m write into the old tile splits it, and the surface stays put.
            d.SetResidual(Half, 919, 621, 0.25f); // world (-40.5, 10.5)
            Assert.That(d.ResidualAt(10.5f, 10f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(d.GetTile(7, 4).BlockCount, Is.GreaterThan(1));
        }

        [Test]
        public void ReadingRefusesSomethingElse()
        {
            var stream = new MemoryStream();
            new BinaryWriter(stream).Write(0x12345678u);
            stream.Position = 0;
            Assert.Throws<InvalidDataException>(() => Detail().Read(new BinaryReader(stream)));
        }

        [Test]
        public void ReadingRefusesABlockSplitBelowEightMetresOrAnUnknownSpacing()
        {
            foreach (byte[] tree in new[] { new byte[] { 0, 0, 0, 0, 0 }, new byte[] { 3 } })
            {
                var stream = new MemoryStream();
                var writer = new BinaryWriter(stream);
                writer.Write(0x444C534Fu);
                writer.Write(2);
                writer.Write(1);
                writer.Write(0);
                writer.Write(0);
                writer.Write(tree); // 64, 32, 16 and 8 m split, then a split of an 8 m block; or a spacing of 1.5 m
                writer.Write(new byte[2000]);
                stream.Position = 0;
                Assert.Throws<InvalidDataException>(() => Detail().Read(new BinaryReader(stream)));
            }
        }
    }
}
