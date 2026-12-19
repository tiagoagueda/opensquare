using System;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Simulation.Underground;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The view without the water surface (issue #1267): each kind of water hidden and back, the city untouched.</summary>
    public class WaterViewTests
    {
        static readonly WaterSurfaceKind[] s_Kinds = (WaterSurfaceKind[])Enum.GetValues(typeof(WaterSurfaceKind));

        [SetUp]
        public void SetUp() => WaterView.SetHidden(false);

        [TearDown]
        public void TearDown() => WaterView.SetHidden(false);

        [Test]
        public void EveryKindOfWaterIsHiddenAndComesBack()
        {
            foreach (WaterSurfaceKind kind in s_Kinds) Assert.That(WaterView.Draws(kind), Is.True, kind + " is drawn at first");

            WaterView.SetHidden(true);
            foreach (WaterSurfaceKind kind in s_Kinds) Assert.That(WaterView.Draws(kind), Is.False, kind + " is hidden");
            Assert.That(Shader.GetGlobalFloat("_OsWaterHidden"), Is.EqualTo(1f), "the terrain shader shades the beds");
            Assert.That(Shader.GetGlobalFloat("_OsBedBand"), Is.EqualTo(WaterView.BandMetres));

            WaterView.Toggle();
            foreach (WaterSurfaceKind kind in s_Kinds) Assert.That(WaterView.Draws(kind), Is.True, kind + " is back");
            Assert.That(Shader.GetGlobalFloat("_OsWaterHidden"), Is.EqualTo(0f));
        }

        [Test]
        public void ListenersHearEachChangeOnce()
        {
            int heard = 0;
            void Count() => heard++;
            WaterView.Changed += Count;
            try
            {
                WaterView.SetHidden(true);
                WaterView.SetHidden(true);
                WaterView.SetHidden(false);
            }
            finally
            {
                WaterView.Changed -= Count;
            }

            Assert.That(heard, Is.EqualTo(2));
        }

        [Test]
        public void TheCityIsUnchanged()
        {
            // A map half sea (the west, 6 m down) and half land (the east, 12 m up).
            var definition = MapDefinition.Create(2048f, 2048f, 8f);
            using var map = new TerrainMap(definition, new HalfSea(), new SeaWaterSource());
            var points = new[] { new float2(-600f, 0f), new float2(-50f, 300f), new float2(400f, -200f), new float2(900f, 900f) };

            float[] Read()
            {
                var values = new float[points.Length * 4];
                for (int k = 0; k < points.Length; k++)
                {
                    values[k * 4] = map.HeightAt(points[k]);
                    values[k * 4 + 1] = map.WaterSurfaceAt(points[k]);
                    values[k * 4 + 2] = map.WaterDepthAt(points[k]);
                    values[k * 4 + 3] = map.IsWater(points[k]) ? 1f : 0f;
                }

                return values;
            }

            float[] before = Read();
            Assert.That(before[3], Is.EqualTo(1f), "the west is sea");
            Assert.That(before[11], Is.EqualTo(0f), "the east is land");
            WaterView.SetHidden(true);
            Assert.That(Read(), Is.EqualTo(before), "hidden");
            WaterView.SetHidden(false);
            Assert.That(Read(), Is.EqualTo(before), "shown again");
        }

        [Test]
        public void ATunnelsCoverUnderWaterIsTheLeastOfItsRuns()
        {
            var dry = new UndergroundTunnels.Result { Length = 300, CoverUnderWater = float.NaN };
            var river = new UndergroundTunnels.Result { Length = 200, UnderWater = 120, CoverUnderWater = 6f, WaterDepth = 4f };
            var estuary = new UndergroundTunnels.Result { Length = 900, UnderWater = 700, CoverUnderWater = 9f, WaterDepth = 18f };

            UndergroundTunnels.Result one = dry + river;
            Assert.That(one.CoverUnderWater, Is.EqualTo(6f), "a run that is never under water says nothing of the cover");
            UndergroundTunnels.Result all = new UndergroundTunnels.Result() + river + estuary + dry;
            Assert.That(all.CoverUnderWater, Is.EqualTo(6f));
            Assert.That(all.WaterDepth, Is.EqualTo(18f));
            Assert.That(all.UnderWater, Is.EqualTo(820));
        }

        sealed class HalfSea : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                {
                    for (int i = 0; i < HeightTile.Size; i++)
                    {
                        int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                        float x = map.Min.x + gi * map.CellSize;
                        heights[(j << HeightTile.Shift) + i] = x < 0f ? -6f : 12f;
                    }
                }
            }

            public void Dispose()
            {
            }
        }
    }
}
