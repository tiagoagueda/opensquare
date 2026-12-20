using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using Unity.Mathematics;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The real sea floor in an imported map's elevation (issue #1266): the
    /// sea takes the grid's depth, land and a polder below sea level keep
    /// Copernicus's heights, and without data the sea floor stays flat.
    /// Synthetic GeoTIFFs: one degree of "Copernicus" with the sea in its west
    /// half, land east of it and a walled polder at -3 m; a sea-floor grid
    /// 25 m deep everywhere.
    /// </summary>
    public class SeaFloorImportTests
    {
        const int Pixels = 64;
        const double Lon0 = -10, Lat0 = 38; // the tiles' south-west corner
        string m_Folder;
        string m_Land, m_Sea;
        MapDefinition m_Map;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "OpenSquareSeaFloor_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
            m_Land = Path.Combine(m_Folder, "land.tif");
            var land = new float[Pixels * Pixels];
            for (int y = 0; y < Pixels; y++)
            {
                for (int x = 0; x < Pixels; x++)
                {
                    bool polder = x >= 40 && x <= 44 && y >= 30 && y <= 34;
                    land[y * Pixels + x] = x < 32 ? 0f : polder ? -3f : 10f;
                }
            }

            WriteTiff(m_Land, Pixels, Pixels, Lon0, Lat0 + 1, 1.0 / Pixels, land);
            m_Sea = Path.Combine(m_Folder, "sea.tif");
            var sea = new float[20 * 20];
            Array.Fill(sea, -25f);
            WriteTiff(m_Sea, 20, 20, Lon0, Lat0 + 1, 0.05, sea);

            m_Map = MapDefinition.Create(40000, 40000, 32);
            m_Map.CentreLatitude = 38.5;
            m_Map.CentreLongitude = -9.5;
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        /// <summary>The map point of a pixel's centre in the "Copernicus" tile.</summary>
        float2 AtPixel(int x, int y)
        {
            double lon = Lon0 + (x + 0.5) / Pixels, lat = Lat0 + 1 - (y + 0.5) / Pixels;
            double z = (lat - m_Map.CentreLatitude) * GeoElevationSource.MetresPerDegree;
            double xm = (lon - m_Map.CentreLongitude) * GeoElevationSource.MetresPerDegree * Math.Cos(lat * Math.PI / 180.0);
            return new float2((float)xm, (float)z);
        }

        static SeaFloorRequest Request(params string[] files)
        {
            var request = new SeaFloorRequest();
            SeaFloorService service = SeaFloorServices.Covering(-10, 38, -9, 39)[0];
            foreach (string f in files) request.Files.Add((service, f));
            return request;
        }

        [Test]
        public void TheSeaTakesTheGridsDepthAndLandAndAPolderKeepTheirs()
        {
            using var elevation = new GeoElevationSource(new[] { m_Land });
            string credit = MapImporter.AttachSeaFloor(elevation, m_Map, Request(m_Sea));
            Assert.That(elevation.SeaBed, Is.Not.Null);
            StringAssert.Contains("NOAA", credit);

            float2 openSea = AtPixel(20, 32), land = AtPixel(36, 32), polder = AtPixel(42, 32);
            Assert.That(elevation.IsSea(m_Map, openSea), Is.True);
            Assert.That(elevation.ShoreMetres(openSea), Is.GreaterThan(10000f), "the open sea is far from the coast");
            Assert.That(elevation.HeightAt(m_Map, openSea), Is.EqualTo(m_Map.SeaLevel - 25f).Within(0.05f), "the grid's depth");

            Assert.That(elevation.HeightAt(m_Map, land), Is.EqualTo(m_Map.SeaLevel + 10f).Within(0.05f), "land keeps Copernicus");
            Assert.That(elevation.IsSea(m_Map, polder), Is.False, "the polder is land below sea level");
            Assert.That(elevation.HeightAt(m_Map, polder), Is.EqualTo(m_Map.SeaLevel - 3f).Within(0.05f), "and keeps its height");

            // Towards the coast the floor rises to just under the water: no cliff at the shore.
            float previous = float.NegativeInfinity;
            for (int x = 24; x <= 30; x++)
            {
                float2 p = AtPixel(x, 32);
                if (!elevation.IsSea(m_Map, p)) break;
                float h = elevation.HeightAt(m_Map, p);
                Assert.That(h, Is.LessThanOrEqualTo(m_Map.SeaLevel - SeaFloorModel.BelowLowWater + 1e-3f));
                Assert.That(h, Is.GreaterThanOrEqualTo(previous - 1e-3f), $"the floor rises towards the shore at pixel {x}");
                previous = h;
            }
        }

        [Test]
        public void WithoutSeaFloorDataTheSeaStaysFlatAndTheMapSaysWhy()
        {
            using var elevation = new GeoElevationSource(new[] { m_Land });
            var request = Request();
            request.Problem = "NOAA DEM global mosaic (ETOPO 2022) not reached";
            string credit = MapImporter.AttachSeaFloor(elevation, m_Map, request);

            Assert.That(elevation.SeaBed, Is.Null);
            Assert.That(credit, Is.EqualTo("Sea floor: flat, 4 m deep (no sea-floor data: NOAA DEM global mosaic (ETOPO 2022) not reached)."));
            Assert.That(elevation.HeightAt(m_Map, AtPixel(20, 32)), Is.EqualTo(m_Map.SeaLevel - 4f).Within(1e-4f));
            Assert.That(elevation.HeightAt(m_Map, AtPixel(42, 32)), Is.EqualTo(m_Map.SeaLevel - 3f).Within(0.05f));
        }

        [Test]
        public void AnUnreadableGridIsSkippedForTheFlatFloor()
        {
            string bad = Path.Combine(m_Folder, "bad.tif");
            File.WriteAllText(bad, "II* not really a tiff");
            using var elevation = new GeoElevationSource(new[] { m_Land });
            string credit = MapImporter.AttachSeaFloor(elevation, m_Map, Request(bad));
            Assert.That(elevation.SeaBed, Is.Null);
            StringAssert.StartsWith(SeaFloorServices.FlatNote, credit);
        }

        /// <summary>A little-endian, uncompressed float32 GeoTIFF, one strip, with a pixel scale and a tie point at its north-west corner.</summary>
        static void WriteTiff(string path, int width, int height, double west, double north, double cell, float[] values)
        {
            var entries = new List<(ushort tag, ushort type, uint count, byte[] data)>
            {
                (256, 3, 1, BitConverter.GetBytes((ushort)width)),
                (257, 3, 1, BitConverter.GetBytes((ushort)height)),
                (258, 3, 1, BitConverter.GetBytes((ushort)32)),
                (259, 3, 1, BitConverter.GetBytes((ushort)1)),
                (273, 4, 1, null),
                (277, 3, 1, BitConverter.GetBytes((ushort)1)),
                (278, 3, 1, BitConverter.GetBytes((ushort)height)),
                (279, 4, 1, BitConverter.GetBytes((uint)(values.Length * 4))),
                (339, 3, 1, BitConverter.GetBytes((ushort)3)),
                (33550, 12, 3, Doubles(cell, cell, 0)),
                (33922, 12, 6, Doubles(0, 0, 0, west, north, 0)),
            };

            int extraOffset = 8 + 2 + entries.Count * 12 + 4;
            int pixelOffset = extraOffset + 3 * 8 + 6 * 8;
            var ifd = new List<byte>(BitConverter.GetBytes((ushort)entries.Count));
            var extra = new List<byte>();
            foreach (var e in entries)
            {
                byte[] data = e.tag == 273 ? BitConverter.GetBytes((uint)pixelOffset) : e.data;
                ifd.AddRange(BitConverter.GetBytes(e.tag));
                ifd.AddRange(BitConverter.GetBytes(e.type));
                ifd.AddRange(BitConverter.GetBytes(e.count));
                if (data.Length <= 4)
                {
                    var inline = new byte[4];
                    Array.Copy(data, inline, data.Length);
                    ifd.AddRange(inline);
                }
                else
                {
                    ifd.AddRange(BitConverter.GetBytes((uint)(extraOffset + extra.Count)));
                    extra.AddRange(data);
                }
            }

            ifd.AddRange(BitConverter.GetBytes(0u));
            var file = new List<byte> { (byte)'I', (byte)'I', 42, 0 };
            file.AddRange(BitConverter.GetBytes(8u));
            file.AddRange(ifd);
            file.AddRange(extra);
            Assert.That(file.Count, Is.EqualTo(pixelOffset));
            foreach (float v in values) file.AddRange(BitConverter.GetBytes(v));
            File.WriteAllBytes(path, file.ToArray());
        }

        static byte[] Doubles(params double[] values)
        {
            var bytes = new List<byte>();
            foreach (double v in values) bytes.AddRange(BitConverter.GetBytes(v));
            return bytes.ToArray();
        }
    }
}
