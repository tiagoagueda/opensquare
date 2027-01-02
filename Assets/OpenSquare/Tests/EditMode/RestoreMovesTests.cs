using System;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The Restore brush is judged by what it moves in both layers of the ground (issue #1808, <see cref="RestoreMoves"/>).</summary>
    public class RestoreMovesTests
    {
        const float Cell = 8f, Radius = 48f, Strength = 0.35f, Centre = 516f; // four metres off a sample of the map

        static float Fade(float distance)
        {
            float t = Math.Max(0f, Math.Min(1f, (distance - Radius * 0.5f) / (Radius * 0.5f)));
            return Strength * (1f - t * t * (3f - 2f * t));
        }

        /// <summary>Ground five metres down, put back by the map's own samples.</summary>
        static MovedGround Coarse()
        {
            var moved = new MovedGround(0f, 0f, Cell);
            for (int j = 0; j <= 128; j++)
            for (int i = 0; i <= 128; i++)
            {
                double dx = i * Cell - Centre, dz = j * Cell - Centre;
                float d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d <= Radius) moved.Set(i, j, 5f * Fade(d));
            }

            return moved;
        }

        [Test]
        public void GroundJustOutsideTheRimMovesWithTheMapsOwnCells()
        {
            var detail = new TerrainDetail(0f, 0f, 1024f, 1024f, Cell);
            detail.SetResidual(TerrainDetail.TwoMetres, 5, 5, 1f); // a road graded far away
            MovedGround coarse = Coarse(), both = RestoreMoves.Both(coarse, detail, Centre, Centre, Radius, Strength);
            Assert.That(both.At(Centre + Radius + 0.5f, Centre + 4f), Is.GreaterThan(0.01f), "outside the ring, and it moves");
            for (float x = Centre + 30f; x < Centre + 62f; x += 0.7f)
            {
                Assert.That(both.At(x, Centre + 3.3f), Is.EqualTo(coarse.At(x, Centre + 3.3f)).Within(1e-3f), $"at {x}");
            }
        }

        [Test]
        public void TheDetailGoesBackAtItsOwnSamples()
        {
            var detail = new TerrainDetail(0f, 0f, 1024f, 1024f, Cell);
            for (int k = 0; k < 60; k++) detail.SetResidual(TerrainDetail.OneMetre, 516 + k, 516, 2f);
            var none = new MovedGround(0f, 0f, Cell);
            MovedGround both = RestoreMoves.Both(none, detail, Centre, Centre, Radius, Strength);
            Assert.That(both.At(520f, 516f), Is.EqualTo(-2f * Strength).Within(1e-4f));
            Assert.That(both.At(556f, 516f), Is.EqualTo(-2f * Fade(40f)).Within(0.02f));
            Assert.That(both.At(570f, 516f), Is.EqualTo(0f), "beyond the brush");
            detail.SetResidual(TerrainDetail.OneMetre, 510, 516, 0.011f);
            Assert.That(RestoreMoves.Fine(detail, 510f, 516f, Centre, Centre, Radius, Strength), Is.EqualTo(-0.011f).Within(1e-6f), "too little left: cleared");
        }
    }
}
