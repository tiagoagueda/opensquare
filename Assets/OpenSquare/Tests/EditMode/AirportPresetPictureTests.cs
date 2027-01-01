using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Pictures;

namespace OpenSquare.Tests
{
    /// <summary>The dock pictures of the ready-made airports, heliports and seaplane bases (issue #1703).</summary>
    public class AirportPresetPictureTests
    {
        static List<AirportPreset> All() =>
            AirportPresets.All.Concat(AirportPresets.Heliports).Concat(SeaplanePresets.All).ToList();

        /// <summary>The picture as a tile shows it: averaged down to 32 pixels a side.</summary>
        static double[] Tile(byte[] pixels, int size)
        {
            const int side = 32;
            int step = size / side;
            var tile = new double[side * side * 3];
            for (int y = 0; y < side * step; y++)
            {
                for (int x = 0; x < side * step; x++)
                {
                    for (int c = 0; c < 3; c++) tile[(y / step * side + x / step) * 3 + c] += pixels[(y * size + x) * 4 + c] / (double)(step * step);
                }
            }

            return tile;
        }

        [Test]
        public void EveryPresetsPictureTellsItApartAtTileSize()
        {
            var tiles = All().Select(p => (p.Id, tile: Tile(AirportPresetPicture.Pixels(p, 128), 128))).ToList();
            Assert.That(tiles.Count, Is.GreaterThanOrEqualTo(16));
            for (int i = 0; i < tiles.Count; i++)
            {
                for (int j = i + 1; j < tiles.Count; j++)
                {
                    // Pixels that differ to the eye, not by a shade: an eighth of the tile at least.
                    int differ = 0;
                    for (int k = 0; k < tiles[i].tile.Length; k += 3)
                    {
                        double d = 0;
                        for (int c = 0; c < 3; c++) d += Math.Abs(tiles[i].tile[k + c] - tiles[j].tile[k + c]);
                        if (d > 60) differ++;
                    }

                    Assert.That(differ, Is.GreaterThan(32 * 32 / 8), $"{tiles[i].Id} and {tiles[j].Id} look alike");
                }
            }
        }

        [Test]
        public void ThePictureFollowsThePresetsOwnLayout()
        {
            // A package's preset: the same airport but for its stands, or its hall, has another picture.
            AirportPreset With(int stands, int passengers) => new AirportPreset
            {
                Id = "test.strip", TypeId = "airport.regional", MinRunwayM = 1320, DefaultRunwayM = 1800, MaxRunwayM = 2700,
                WalkOutStands = stands, TerminalPassengersPerHour = passengers,
            };
            byte[] four = AirportPresetPicture.Pixels(With(4, 400), 64);
            Assert.That(AirportPresetPicture.Pixels(With(4, 400), 64), Is.EqualTo(four), "the same preset, the same picture");
            Assert.That(AirportPresetPicture.Pixels(With(7, 400), 64), Is.Not.EqualTo(four));
            Assert.That(AirportPresetPicture.Pixels(With(4, 2_000), 64), Is.Not.EqualTo(four));
        }

        [Test]
        public void ThePictureIsARoundedSquareWithClearCorners()
        {
            foreach (AirportPreset p in All())
            {
                byte[] pixels = AirportPresetPicture.Pixels(p, 64);
                Assert.That(pixels.Length, Is.EqualTo(64 * 64 * 4), p.Id);
                Assert.That(pixels[3], Is.EqualTo(0), p.Id);
                Assert.That(pixels[(32 * 64 + 32) * 4 + 3], Is.EqualTo(255), p.Id);
            }
        }
    }
}
