using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The real sea floor (issue #1266), Unity-free: how sea-floor grids are
    /// merged (a finer one over the global one, chart datum, the shore
    /// blend, the low-tide ceiling, the flat fallback), the shore distance,
    /// and the services' addresses, boxes and cache names.
    /// </summary>
    public class SeaFloorTests
    {
        [TearDown]
        public void TearDown() => SeaFloorServices.Use(null, null);

        /// <summary>A synthetic grid: a function of longitude and latitude over a box.</summary>
        sealed class FunctionGrid : IDepthGrid, ICellSize
        {
            readonly Func<double, double, float> m_Height;

            public FunctionGrid(double west, double south, double east, double north, double cell, Func<double, double, float> height)
            {
                West = west;
                South = south;
                East = east;
                North = north;
                CellDegrees = cell;
                m_Height = height;
            }

            public double West { get; }
            public double South { get; }
            public double East { get; }
            public double North { get; }
            public double CellDegrees { get; }

            public float Sample(double lon, double lat) =>
                lon < West || lon > East || lat < South || lat > North ? float.NaN : m_Height(lon, lat);
        }

        static FunctionGrid Flat(float height, double west = -10, double south = 30, double east = 10, double north = 50, double cell = 0.004) =>
            new FunctionGrid(west, south, east, north, cell, (lon, lat) => height);

        [Test]
        public void ADeepChannelBesideLandKeepsItsDepthAndRisesToTheShore()
        {
            // A channel 20 m deep along the coast, from a grid of 115 m cells; no tide.
            var model = new SeaFloorModel(new[] { new SeaFloorLayer(Flat(-20f), 115f) }, lowWaterFall: 0f);

            Assert.That(model.Floor(0, 40, shoreMetres: 1000f), Is.EqualTo(-20f).Within(1e-4), "the channel, away from the shore");
            Assert.That(model.Floor(0, 40, shoreMetres: 0f), Is.EqualTo(-SeaFloorModel.BelowLowWater).Within(1e-4),
                "at the shore, just under the water: no cliff at the coast");

            float last = model.Floor(0, 40, 0f);
            for (float d = 5f; d <= 200f; d += 5f)
            {
                float f = model.Floor(0, 40, d);
                Assert.That(f, Is.LessThanOrEqualTo(last + 1e-5f), $"the floor falls away from the shore ({d} m)");
                last = f;
            }

            Assert.That(model.Floor(0, 40, 60f), Is.LessThan(-10f), "half way into the blend the channel is already deep");
        }

        [Test]
        public void TheFloorIsNeverAboveTheLowTideLine()
        {
            // A grid that says the flats are dry at mean sea level, on a coast with a 2 m fall at low water.
            var model = new SeaFloorModel(new[] { new SeaFloorLayer(Flat(0.8f), 460f) }, lowWaterFall: 2f);
            Assert.That(model.Ceiling, Is.EqualTo(-2.5f).Within(1e-5));
            for (float d = 0f; d <= 2000f; d += 100f)
            {
                Assert.That(model.Floor(0, 40, d), Is.LessThanOrEqualTo(model.Ceiling + 1e-5f));
            }
        }

        [Test]
        public void AFinerRegionalGridOverridesTheGlobalOneAndFadesAtItsEdge()
        {
            var global = new SeaFloorLayer(Flat(-30f), 460f, name: "global");
            // The regional grid covers only from 0 degrees east, in cells of 0.001 degrees.
            var regional = new SeaFloorLayer(Flat(-12f, west: 0, east: 10, cell: 0.001), 115f, name: "regional");
            var model = new SeaFloorModel(new[] { global, regional }, lowWaterFall: 0f);

            Assert.That(model.GridHeight(5, 40, out float cell), Is.EqualTo(-12f).Within(1e-4), "inside the regional grid");
            Assert.That(cell, Is.EqualTo(115f), "the blend at the shore follows the finer grid");
            Assert.That(model.GridHeight(-5, 40, out cell), Is.EqualTo(-30f).Within(1e-4), "outside it, the global grid");
            Assert.That(cell, Is.EqualTo(460f));

            // Within three of its cells of its edge it fades into the global grid: no step.
            float atEdge = model.GridHeight(0.0, 40, out _);
            float halfWay = model.GridHeight(0.0015, 40, out _);
            Assert.That(atEdge, Is.EqualTo(-30f).Within(1e-3));
            Assert.That(halfWay, Is.EqualTo(-21f).Within(1e-3));

            // Where the regional grid has no data (a hole), the global grid stays.
            var holed = new SeaFloorLayer(new FunctionGrid(0, 30, 10, 50, 0.001, (lon, lat) => lon < 6 ? float.NaN : -12f), 115f);
            var withHole = new SeaFloorModel(new[] { global, holed }, 0f);
            Assert.That(withHole.GridHeight(5, 40, out _), Is.EqualTo(-30f).Within(1e-4));
        }

        [Test]
        public void ChartDatumDepthsAreLoweredToMeanSeaLevel()
        {
            // EMODnet's depths are below the lowest tide where the tide is large: 10 m there is 11.5 m below mean sea level.
            var model = new SeaFloorModel(new[] { new SeaFloorLayer(Flat(-10f), 115f, chartDatum: true) }, lowWaterFall: 1.5f);
            Assert.That(model.GridHeight(0, 40, out _), Is.EqualTo(-11.5f).Within(1e-4));
            var meanSea = new SeaFloorModel(new[] { new SeaFloorLayer(Flat(-10f), 460f) }, lowWaterFall: 1.5f);
            Assert.That(meanSea.GridHeight(0, 40, out _), Is.EqualTo(-10f).Within(1e-4));
        }

        [Test]
        public void WithoutDataTheFloorIsFlat()
        {
            var none = new SeaFloorModel(new SeaFloorLayer[0], lowWaterFall: 0f);
            Assert.That(none.Floor(0, 40, 500f), Is.EqualTo(-4f));

            // Off the grids, too; on a big tide the flat floor still lies under low water.
            var off = new SeaFloorModel(new[] { new SeaFloorLayer(Flat(-20f, west: 0, east: 1), 460f) }, lowWaterFall: 4f);
            Assert.That(off.Floor(-5, 40, 500f), Is.EqualTo(-4.5f));

            Assert.That(SeaFloorServices.FlatAttribution("NOAA not reached"), Is.EqualTo("Sea floor: flat, 4 m deep (no sea-floor data: NOAA not reached)."));
            Assert.That(SeaFloorServices.FlatAttribution(null), Is.EqualTo("Sea floor: flat, 4 m deep (no sea-floor data)."));
        }

        [Test]
        public void ShoreDistanceCountsFromTheNearestLand()
        {
            // A 6 x 3 grid of 32 m cells, land in the first column.
            const int w = 6, h = 3;
            var sea = new bool[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 1; i < w; i++)
                    sea[j * w + i] = true;

            float[] d = SeaFloorModel.ShoreDistance(sea, w, h, 32f);
            for (int j = 0; j < h; j++)
            {
                Assert.That(d[j * w], Is.EqualTo(0f));
                for (int i = 1; i < w; i++) Assert.That(d[j * w + i], Is.EqualTo(32f * i).Within(1e-3), $"cell {i},{j}");
            }

            Assert.That(SeaFloorModel.Bilinear(d, w, h, 2.5f, 1f), Is.EqualTo(80f).Within(1e-3));

            var open = SeaFloorModel.ShoreDistance(new[] { true, true, true, true }, 2, 2, 32f);
            Assert.That(open, Is.All.EqualTo(SeaFloorModel.NoShore), "no land in sight");
        }

        [Test]
        public void TheGlobalGridIsAlwaysAskedAndEuropesOnlyWhereItCovers()
        {
            List<SeaFloorService> lisbon = SeaFloorServices.Covering(-9.3, 38.6, -9.0, 38.8);
            Assert.That(lisbon.ConvertAll(s => s.Id), Is.EqualTo(new[] { "noaa", "emodnet" }), "global first, finer after");
            Assert.That(lisbon[1].ChartDatum, Is.True);
            Assert.That(lisbon[0].CellMetres, Is.EqualTo(463.8f).Within(0.5f));

            List<SeaFloorService> sydney = SeaFloorServices.Covering(151.0, -34.0, 151.4, -33.7);
            Assert.That(sydney.ConvertAll(s => s.Id), Is.EqualTo(new[] { "noaa" }));
        }

        [Test]
        public void AddressesFillTheBoxAndThePixels()
        {
            SeaFloorService noaa = SeaFloorServices.Covering(-9.3, 38.6, -9.0, 38.8)[0];
            string url = SeaFloorServices.Url(noaa, -9.3, 38.6, -9.0, 38.8);
            StringAssert.StartsWith("https://gis.ngdc.noaa.gov/", url);
            StringAssert.Contains("bbox=-9.3,38.6,-9,38.8&", url);
            Assert.That(url, Does.Not.Contain("{"));

            // About 60 m a pixel for a small map; never more than 2048 along a side for a big one.
            (int w, int h) = SeaFloorServices.Pixels(-9.3, 38.6, -9.0, 38.8);
            Assert.That(w, Is.InRange(430, 440));
            Assert.That(h, Is.InRange(370, 372));
            (w, h) = SeaFloorServices.Pixels(-12, 36, -6, 42);
            Assert.That(Math.Max(w, h), Is.EqualTo(SeaFloorServices.MaxPixels));

            // The cache name changes with the address, so a new server's grid is fetched anew.
            string before = SeaFloorServices.CacheFileName(noaa, -9.3, 38.6, -9.0, 38.8);
            StringAssert.StartsWith("noaa_-9.3000_38.6000_-9.0000_38.8000_", before);
            SeaFloorServices.Use("https://mirror.example.org/sea?b={west},{south},{east},{north}", null);
            SeaFloorService mirror = SeaFloorServices.Covering(-9.3, 38.6, -9.0, 38.8)[0];
            Assert.That(SeaFloorServices.CacheFileName(mirror, -9.3, 38.6, -9.0, 38.8), Is.Not.EqualTo(before));
        }

        [Test]
        public void AnAddressThatIsNotUsableFallsBackToTheDefault()
        {
            string d = SeaFloorServices.DefaultGlobal;
            Assert.That(SeaFloorServices.CleanAddress(null, d), Is.EqualTo(d));
            Assert.That(SeaFloorServices.CleanAddress("not an address", d), Is.EqualTo(d));
            Assert.That(SeaFloorServices.CleanAddress("https://x.example.org/{west},{south},{east}", d), Is.EqualTo(d), "a side missing");
            Assert.That(SeaFloorServices.CleanAddress("https://x.example.org/{west},{south},{east},{north}/{zoom}", d), Is.EqualTo(d), "an unknown placeholder");
            Assert.That(SeaFloorServices.CleanAddress("ftp://x.example.org/{west},{south},{east},{north}", d), Is.EqualTo(d));
            const string good = " https://x.example.org/{west},{south},{east},{north}?s={width}x{height} ";
            Assert.That(SeaFloorServices.CleanAddress(good, d), Is.EqualTo(good.Trim()));

            SeaFloorServices.Use("nonsense", "https://eu.example.org/{west},{south},{east},{north}");
            Assert.That(SeaFloorServices.Global, Is.EqualTo(SeaFloorServices.DefaultGlobal));
            Assert.That(SeaFloorServices.European, Is.EqualTo("https://eu.example.org/{west},{south},{east},{north}"));
            MapServices.UseDefaults();
            Assert.That(SeaFloorServices.European, Is.EqualTo(SeaFloorServices.DefaultEuropean));
        }

        [Test]
        public void AnEmptySubsetIsTheServicesOwnNoButAFirewallIsNot()
        {
            const string wcs = "<?xml version=\"1.0\"?><ows:ExceptionReport><ows:Exception exceptionCode=\"InvalidSubsetting\">" +
                               "<ows:ExceptionText>Empty intersection after subsetting</ows:ExceptionText></ows:Exception></ows:ExceptionReport>";
            Assert.That(DownloadChecks.IsNoCoverage(404, wcs), Is.True);
            Assert.That(DownloadChecks.IsNoCoverage(404, "<html>Blocked by policy</html>"), Is.False);
            Assert.That(DownloadChecks.IsNoCoverage(500, wcs), Is.False);
            Assert.That(DownloadChecks.IsNoCoverage(404, null), Is.False);
        }

        [Test]
        public void TheSeaFloorIsALayerARealMapRecords()
        {
            Assert.That(RealMapLayers.All.SeaFloor, Is.True);
            StringAssert.EndsWith(",seafloor", RealMapLayers.All.ToString());
            Assert.That(RealMapLayers.TryParse("water,sea-floor", out RealMapLayers layers, out string error), Is.True, error);
            Assert.That(layers.SeaFloor && layers.Water && !layers.Streets, Is.True);
            Assert.That(layers.ToString(), Is.EqualTo("water,seafloor"));
        }

        [Test]
        public void ReadsAGridGeoreferencedByAModelTransformation()
        {
            // EMODnet's WCS answers with a ModelTransformation, big-endian: 4 x 2 pixels of 0.25 degrees from (-9.5, 39).
            string path = Path.Combine(Path.GetTempPath(), "OpenSquareSeaFloor_" + Guid.NewGuid().ToString("N") + ".tif");
            try
            {
                WriteBigEndianTransformTiff(path, 4, 2, -9.5, 39.0, 0.25, new float[] { -1, -2, -3, -4, -5, -6, -7, -8 });
                using var grid = new TiffDepthGrid(path);
                Assert.That(grid.West, Is.EqualTo(-9.5).Within(1e-9));
                Assert.That(grid.East, Is.EqualTo(-8.5).Within(1e-9));
                Assert.That(grid.North, Is.EqualTo(39.0).Within(1e-9));
                Assert.That(grid.South, Is.EqualTo(38.5).Within(1e-9));
                Assert.That(grid.CellDegrees, Is.EqualTo(0.25).Within(1e-12));
                Assert.That(grid.Sample(-9.375, 38.875), Is.EqualTo(-1f).Within(1e-4), "the first pixel's centre");
                Assert.That(grid.Sample(-8.625, 38.625), Is.EqualTo(-8f).Within(1e-4), "the last pixel's centre");
                Assert.That(grid.Sample(-10, 38.7), Is.NaN, "outside the grid");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        /// <summary>A big-endian, uncompressed float32 TIFF, one strip, georeferenced by a ModelTransformation only.</summary>
        static void WriteBigEndianTransformTiff(string path, int width, int height, double west, double north, double cell, float[] values)
        {
            var entries = new List<(ushort tag, ushort type, uint count, byte[] data)>
            {
                (256, 3, 1, U16(width)),
                (257, 3, 1, U16(height)),
                (258, 3, 1, U16(32)),
                (259, 3, 1, U16(1)),
                (273, 4, 1, null),
                (277, 3, 1, U16(1)),
                (278, 3, 1, U16(height)),
                (279, 4, 1, U32((uint)(values.Length * 4))),
                (339, 3, 1, U16(3)),
                (34264, 12, 16, Doubles(cell, 0, 0, west, 0, -cell, 0, north, 0, 0, 0, 0, 0, 0, 0, 1)),
            };

            int ifdSize = 2 + entries.Count * 12 + 4;
            int extraOffset = 8 + ifdSize;
            int pixelOffset = extraOffset + 16 * 8;
            var ifd = new List<byte>(U16(entries.Count));
            var extra = new List<byte>();
            foreach (var e in entries)
            {
                byte[] data = e.tag == 273 ? U32((uint)pixelOffset) : e.data;
                ifd.AddRange(U16(e.tag));
                ifd.AddRange(U16(e.type));
                ifd.AddRange(U32(e.count));
                if (data.Length <= 4)
                {
                    var inline = new byte[4];
                    Array.Copy(data, inline, data.Length); // big-endian SHORTs sit in the first two bytes
                    ifd.AddRange(inline);
                }
                else
                {
                    ifd.AddRange(U32((uint)(extraOffset + extra.Count)));
                    extra.AddRange(data);
                }
            }

            ifd.AddRange(U32(0));
            var file = new List<byte> { (byte)'M', (byte)'M', 0, 42 };
            file.AddRange(U32(8));
            file.AddRange(ifd);
            file.AddRange(extra);
            Assert.That(file.Count, Is.EqualTo(pixelOffset));
            foreach (float v in values) file.AddRange(Big(BitConverter.GetBytes(v)));
            File.WriteAllBytes(path, file.ToArray());
        }

        static byte[] Big(byte[] little)
        {
            if (BitConverter.IsLittleEndian) Array.Reverse(little);
            return little;
        }

        static byte[] U16(int v) => Big(BitConverter.GetBytes((ushort)v));
        static byte[] U32(uint v) => Big(BitConverter.GetBytes(v));

        static byte[] Doubles(params double[] values)
        {
            var bytes = new List<byte>();
            foreach (double v in values) bytes.AddRange(Big(BitConverter.GetBytes(v)));
            return bytes.ToArray();
        }
    }
}
