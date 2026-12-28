using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests
{
    /// <summary>The 90 m elevation tiles where no 30 m one is public, and the seam between the two (issue #1820), Unity-free.</summary>
    public class ElevationTilesTests
    {
        const string Tile = "Copernicus_DSM_COG_10_N40_00_E044_00_DEM", Coarse = "Copernicus_DSM_COG_30_N40_00_E044_00_DEM";
        static readonly DateTime Now = DateTime.UtcNow;
        string m_Folder;
        List<string> m_Asked;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "OpenSquareTiles_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
            m_Asked = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            OfflineMode.Use(false);
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        // A server that has these tiles only.
        Func<string, string, bool> Server(params string[] tiles) => (url, path) =>
        {
            m_Asked.Add(url);
            foreach (string t in tiles)
            {
                if (!url.EndsWith(t + ".tif", StringComparison.Ordinal)) continue;
                File.WriteAllBytes(path, new byte[] { (byte)'I', (byte)'I', 42, 0 });
                return true;
            }

            return false;
        };

        string Get(Func<string, string, bool> server) => ElevationTiles.Get(m_Folder, Tile, MapServices.DefaultElevation, Now, server);

        [Test]
        public void YerevanGetsThe90MetreTile()
        {
            Assert.That(Get(Server(Coarse)), Is.EqualTo(Path.Combine(m_Folder, Coarse + ".tif")));
            Assert.That(m_Asked, Is.EqualTo(new[]
            {
                "https://copernicus-dem-30m.s3.amazonaws.com/" + Tile + "/" + Tile + ".tif",
                "https://copernicus-dem-90m.s3.amazonaws.com/" + Coarse + "/" + Coarse + ".tif",
            }));
            Assert.That(ElevationTiles.IsCoarseFile(Get(Server())), Is.True, "from the cache");
            Assert.That(m_Asked.Count, Is.EqualTo(2), "asked once");
        }

        [Test]
        public void The30MetreTileIsTakenWhereThereIsOneAndTheOpenSeaHasNeither()
        {
            Assert.That(Get(Server(Tile, Coarse)), Is.EqualTo(Path.Combine(m_Folder, Tile + ".tif")));
            Assert.That(m_Asked.Count, Is.EqualTo(1));
            File.Delete(Path.Combine(m_Folder, Tile + ".tif"));
            Assert.That(Get(Server()), Is.Null);
            Assert.That(Get(Server()), Is.Null);
            Assert.That(m_Asked.Count, Is.EqualTo(3), "both remembered as missing");
        }

        [Test]
        public void ASquareMarkedAsSeaByAnOlderBuildIsAskedForAt90Metres()
        {
            string mark = Path.Combine(m_Folder, Tile + ".tif.missing");
            File.WriteAllText(mark, "");
            Assert.That(Get(Server(Coarse)), Is.Not.Null);
            Assert.That(m_Asked.Count, Is.EqualTo(1), "the 30 m tile is known not to exist");

            File.SetLastWriteTimeUtc(mark, Now.AddDays(-DownloadChecks.MissingMarkerDays - 1));
            Assert.That(Get(Server(Tile, Coarse)), Is.EqualTo(Path.Combine(m_Folder, Tile + ".tif")), "asked again once the mark is old");
        }

        [Test]
        public void OfflineAnOldMarkStaysTheSeaAsBefore()
        {
            File.WriteAllText(Path.Combine(m_Folder, Tile + ".tif.missing"), "");
            OfflineMode.Use(true);
            Assert.That(Get(Server(Coarse)), Is.Null);
            Assert.That(m_Asked, Is.Empty);
        }

        [Test]
        public void ABrokenDownloadIsNotTheSea()
        {
            Assert.Throws<IOException>(() => Get((url, path) => throw new IOException("a proxy")));
            Assert.That(Directory.GetFiles(m_Folder), Is.Empty);
        }

        const string OpenSea = "Copernicus_DSM_COG_10_N41_00_W011_00_DEM";

        [Test]
        public void AnOpenSeaSquareNeedsNoAnswerFromThe90MetreServer()
        {
            // The player's mirror answers, the 90 m server is blocked.
            const string mirror = "https://dem.example.org/{0}/{0}.tif";
            Func<string, string, bool> server = (url, path) => url.StartsWith("https://dem.example.org/", StringComparison.Ordinal) ? false : throw new IOException("blocked");
            var said = new List<string>();
            Assert.That(ElevationTiles.Get(m_Folder, OpenSea, mirror, Now, server, said.Add), Is.Null);
            Assert.That(said[said.Count - 1], Does.Contain("blocked"));
            Assert.That(Directory.GetFiles(m_Folder), Is.EqualTo(new[] { Path.Combine(m_Folder, OpenSea + ".tif.missing") }), "the 90 m tile is asked for again next time");
            Assert.Throws<IOException>(() => ElevationTiles.Get(m_Folder, Tile, mirror, Now, server), "Yerevan is land and never becomes the sea");
        }

        [Test]
        public void TwentyFiveSquaresAreKnownToBeLandWithOnlyA90MetreTile()
        {
            int count = 0;
            for (int north = 0; north < 90; north++)
            {
                for (int east = 0; east < 180; east++)
                {
                    if (ElevationTiles.OnlyCoarse($"Copernicus_DSM_COG_10_N{north:00}_00_E{east:000}_00_DEM")) count++;
                }
            }

            Assert.That(count, Is.EqualTo(25));
            Assert.That(ElevationTiles.OnlyCoarse(Tile), Is.True, "Yerevan");
            Assert.That(ElevationTiles.OnlyCoarse("Copernicus_DSM_COG_10_N40_00_W044_00_DEM"), Is.False);
            Assert.That(ElevationTiles.OnlyCoarse("Copernicus_DSM_COG_10_N38_00_E047_00_DEM"), Is.False);
            Assert.That(ElevationTiles.OnlyCoarse("other"), Is.False);
        }

        // ---------------------------------------------------------------- the seam

        GeoTiff Open(string name, int pixels, double west, double north, bool point, Func<double, double, float> height)
        {
            string path = Path.Combine(m_Folder, name);
            File.WriteAllBytes(path, Tiff(pixels, west, north, point, height));
            return new GeoTiff(path);
        }

        [Test]
        public void AFileSaysWhetherItsSamplesArePoints()
        {
            using GeoTiff point = Open("p.tif", 20, 44, 41, true, (lon, lat) => 1f), cell = Open("c.tif", 20, 44, 41, false, (lon, lat) => 1f);
            Assert.That(point.PixelIsPoint, Is.True);
            Assert.That(cell.PixelIsPoint, Is.False);
        }

        [Test]
        public void ACoarseTilesPointsLieAtTheirGridLines()
        {
            using GeoTiff tile = Open("p.tif", 100, 44, 41, true, (lon, lat) => (float)((lon - 44) * 1000 + (41 - lat) * 500));
            var tiles = new[] { tile };
            Assert.That(ElevationSeams.Sample(tile, tiles, 44.5, 40.5), Is.EqualTo(750f).Within(0.01f), "not half a sample off");
        }

        [Test]
        public void TheSeamBetween30And90MetresIsNoStep()
        {
            // The same slope, measured 6 m higher by the coarse tile.
            float Slope(double lon, double lat) => (float)(1000 + (lon - 44) * 800 + (lat - 40) * 300);
            using GeoTiff coarse = Open("east.tif", 200, 44, 41, true, (lon, lat) => Slope(lon, lat) + 6f);
            using GeoTiff fine = Open("west.tif", 2400, 43, 41, false, Slope);
            var tiles = new[] { fine, coarse };
            Assert.That(ElevationSeams.IsCoarse(coarse), Is.True);
            Assert.That(ElevationSeams.IsCoarse(fine), Is.False);

            const double lat = 40.43;
            float edge = ElevationSeams.Sample(fine, tiles, 44, lat);
            Assert.That(ElevationSeams.Sample(coarse, tiles, 44, lat), Is.EqualTo(edge).Within(0.01f), "one height at the seam");
            float before = edge;
            for (int k = 1; k <= 60; k++)
            {
                float h = ElevationSeams.Sample(coarse, tiles, 44 + k * 0.0005, lat);
                Assert.That(Math.Abs(h - before), Is.LessThan(1.2f), "no step " + k);
                before = h;
            }

            Assert.That(before, Is.EqualTo(Slope(44.03, lat) + 6f).Within(0.05f), "its own heights a little further in");
            Assert.That(ElevationSeams.Sample(fine, tiles, 43.999, lat), Is.EqualTo(fine.Sample(43.999, lat)), "the fine tile is left alone");
        }

        [Test]
        public void TwoCoarseTilesMeetWithoutAStep()
        {
            float Slope(double lon, double lat) => (float)((lon - 44) * 2000);
            using GeoTiff west = Open("w.tif", 200, 44, 41, true, Slope), east = Open("e.tif", 200, 45, 41, true, Slope);
            var tiles = new[] { west, east };
            Assert.That(ElevationSeams.Sample(west, tiles, 45, 40.5), Is.EqualTo(2000f).Within(0.1f));
            Assert.That(ElevationSeams.Sample(east, tiles, 45, 40.5), Is.EqualTo(2000f).Within(0.1f));
        }

        /// <summary>A square degree as a little-endian, uncompressed float32 GeoTIFF, one strip, with its raster type.</summary>
        static byte[] Tiff(int pixels, double west, double north, bool point, Func<double, double, float> height)
        {
            double cell = 1.0 / pixels, shift = point ? 0 : 0.5;
            var entries = new List<(ushort tag, ushort type, uint count, byte[] data)>
            {
                (256, 3, 1, BitConverter.GetBytes((ushort)pixels)), (257, 3, 1, BitConverter.GetBytes((ushort)pixels)),
                (258, 3, 1, BitConverter.GetBytes((ushort)32)), (259, 3, 1, BitConverter.GetBytes((ushort)1)), (273, 4, 1, null),
                (277, 3, 1, BitConverter.GetBytes((ushort)1)), (278, 3, 1, BitConverter.GetBytes((ushort)pixels)),
                (279, 4, 1, BitConverter.GetBytes((uint)(pixels * pixels * 4))), (339, 3, 1, BitConverter.GetBytes((ushort)3)),
                (33550, 12, 3, Doubles(cell, cell, 0)), (33922, 12, 6, Doubles(0, 0, 0, west, north, 0)),
                (34735, 3, 8, Shorts(1, 1, 0, 1, 1025, 0, 1, point ? 2 : 1)),
            };
            int extraAt = 8 + 2 + entries.Count * 12 + 4, pixelsAt = extraAt + 9 * 8 + 8 * 2;
            var file = new List<byte> { (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0 };
            file.AddRange(BitConverter.GetBytes((ushort)entries.Count));
            var extra = new List<byte>();
            foreach ((ushort tag, ushort type, uint count, byte[] data) in entries)
            {
                byte[] value = data ?? BitConverter.GetBytes((uint)pixelsAt);
                file.AddRange(BitConverter.GetBytes(tag));
                file.AddRange(BitConverter.GetBytes(type));
                file.AddRange(BitConverter.GetBytes(count));
                var inline = new byte[4];
                if (value.Length <= 4)
                {
                    Array.Copy(value, inline, value.Length);
                }
                else
                {
                    inline = BitConverter.GetBytes((uint)(extraAt + extra.Count));
                    extra.AddRange(value);
                }

                file.AddRange(inline);
            }

            file.AddRange(new byte[4]);
            file.AddRange(extra);
            Assert.That(file.Count, Is.EqualTo(pixelsAt));
            for (int y = 0; y < pixels; y++)
                for (int x = 0; x < pixels; x++)
                    file.AddRange(BitConverter.GetBytes(height(west + (x + shift) * cell, north - (y + shift) * cell)));
            return file.ToArray();
        }

        static byte[] Doubles(params double[] values)
        {
            var bytes = new List<byte>();
            foreach (double v in values) bytes.AddRange(BitConverter.GetBytes(v));
            return bytes.ToArray();
        }

        static byte[] Shorts(params int[] values)
        {
            var bytes = new List<byte>();
            foreach (int v in values) bytes.AddRange(BitConverter.GetBytes((ushort)v));
            return bytes.ToArray();
        }
    }
}
