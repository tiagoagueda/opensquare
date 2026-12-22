using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The ground beside a graded road or railway (issue #1121): along the track, at any distance from it, the ground is
    /// at one height, whichever way the track runs across the map's cells. It used to come out in teeth: a block of
    /// detail refined to 0.5 m by a finer neighbour kept the 2 m samples it was graded at and nothing between them.
    /// </summary>
    public class CorridorEdgeTests
    {
        /// <summary>A plane that rises evenly across the track: gradient <c>Slope</c> metres per metre along (Gx, Gz).</summary>
        sealed class Hillside : IHeightSource
        {
            readonly float m_Gx, m_Gz;

            public Hillside(float2 gradient)
            {
                m_Gx = gradient.x;
                m_Gz = gradient.y;
            }

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    heights[(j << HeightTile.Shift) + i] = 100f + m_Gx * gi * map.CellSize + m_Gz * gj * map.CellSize;
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>
        /// Grades a straight, level track across a hillside that rises across it, then reads the ground along the track at
        /// each distance from it. Returns the greatest spread along the track, and the greatest gap to the ideal ground
        /// (the hillside, held to the track's level by 1:1.5 slopes), over every distance.
        /// </summary>
        static void Grade(float cell, float angleDegrees, float hillGrade, float halfWidth, out float spread, out float gap)
        {
            var definition = MapDefinition.Create(1024f, 1024f, cell);
            float angle = math.radians(angleDegrees);
            float2 along = new float2(math.cos(angle), math.sin(angle)), across = new float2(-along.y, along.x);
            using var map = new TerrainMap(definition, new Hillside(across * hillGrade));
            float2 centre = definition.Min + new float2(512f, 512f);
            float level = map.HeightAt(centre);
            var path = new float3[61];
            for (int k = 0; k < path.Length; k++)
            {
                float2 p = centre + along * (k * 4f - 120f);
                path[k] = new float3(p.x, level, p.y);
            }

            TerraformResult result = Terraformer.GradeRoadBed(map, path, null, 0f, halfWidth, TerraformContext.ScenarioEditor);
            Assert.That(result.Applied, Is.True);

            float flat = halfWidth + TerrainDetail.Metres(Terraformer.GradingSpacing(map)) * 0.5f;
            spread = 0f;
            gap = 0f;
            for (float offset = -30f; offset <= 30f; offset += 1.5f)
            {
                float low = float.MaxValue, high = float.MinValue;
                for (float s = -40f; s <= 40f; s += 0.37f)
                {
                    float2 p = centre + along * s + across * offset;
                    float height = map.HeightAt(p);
                    float ground = 100f + hillGrade * math.dot(p - definition.Min, across);
                    float slack = math.max(0f, math.abs(offset) - flat) * Terraformer.EmbankmentSlope;
                    float ideal = math.clamp(ground, level - slack, level + slack);
                    low = math.min(low, height);
                    high = math.max(high, height);
                    gap = math.max(gap, math.abs(height - ideal));
                }

                spread = math.max(spread, high - low);
            }
        }

        // A hair under a quarter of a metre: the crease where the cut meets the flat strip is the most one sample can miss.
        const float Smooth = 0.25f;

        [TestCase(8f, 0f)]
        [TestCase(8f, 30f)]
        [TestCase(8f, 45f)]
        [TestCase(8f, 70f)]
        [TestCase(16f, 30f)]
        [TestCase(16f, 45f)]
        public void TheCutBesideATrackIsAsHighEverywhereAlongIt(float cell, float angle)
        {
            Grade(cell, angle, 0.2f, 3f, out float spread, out float gap);
            Assert.That(spread, Is.LessThan(Smooth), $"cells of {cell} m, track at {angle} degrees: the ground beside it is toothed");
            Assert.That(gap, Is.LessThan(Smooth), $"cells of {cell} m, track at {angle} degrees: the ground is not the slope it was graded to");
        }

        [TestCase(8f, 30f)]
        [TestCase(16f, 30f)]
        public void ASteepHillsideIsNotToothedEither(float cell, float angle)
        {
            Grade(cell, angle, 0.4f, 3f, out float spread, out float gap);
            Assert.That(spread, Is.LessThan(Smooth));
            Assert.That(gap, Is.LessThan(Smooth));
        }

        /// <summary>The planned samples say which cell they were planned in, and lie in it or on its edge.</summary>
        [Test]
        public void EveryPlannedSampleKnowsItsCell()
        {
            var detail = new TerrainDetail(-100f, -100f, 200f, 200f, 8f);
            float cellMetres = TerrainDetail.Metres(TerrainDetail.CellHalves);
            var seen = new List<DetailPoint>();
            detail.Plan(-30f, -20f, 40f, 33f, TerrainDetail.TwoMetres, seen.Add, (x, z) => x > 0f && z > 0f ? TerrainDetail.HalfMetre : 0);
            Assert.That(seen, Is.Not.Empty);
            foreach (DetailPoint point in seen)
            {
                detail.SamplePosition(point.Grid, point.Sx, point.Sz, out float x, out float z);
                float cellX = detail.MinX + point.CellX * 0.5f, cellZ = detail.MinZ + point.CellZ * 0.5f;
                Assert.That(x >= cellX - 1e-3f && x <= cellX + cellMetres + 1e-3f, Is.True, $"x {x} outside the cell from {cellX}");
                Assert.That(z >= cellZ - 1e-3f && z <= cellZ + cellMetres + 1e-3f, Is.True, $"z {z} outside the cell from {cellZ}");
                Assert.That(point.CellX % TerrainDetail.CellHalves, Is.EqualTo(0));
                Assert.That(point.CellZ % TerrainDetail.CellHalves, Is.EqualTo(0));
            }
        }
    }
}
