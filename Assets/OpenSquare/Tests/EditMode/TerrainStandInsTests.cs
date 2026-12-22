using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>Which built terrain chunks stand in for wanted chunks not built yet, so a quick zoom out leaves no black holes.</summary>
    public class TerrainStandInsTests
    {
        const int Top = 4;

        static List<TerrainChunkKey> Draw(List<TerrainChunkKey> wanted, params TerrainChunkKey[] built)
        {
            var chunks = new Dictionary<TerrainChunkKey, int>();
            foreach (TerrainChunkKey key in built)
            {
                chunks[key] = 0;
            }

            var draw = new List<TerrainChunkKey>();
            TerrainStandIns.Collect(wanted, chunks, Top, draw, new HashSet<TerrainChunkKey>(), new HashSet<TerrainChunkKey>());
            return draw;
        }

        static TerrainChunkKey K(int level, int x, int z) => new TerrainChunkKey(level, x, z);

        [Test]
        public void ABuiltChunkDrawsItself()
        {
            Assert.That(Draw(new List<TerrainChunkKey> { K(1, 2, 3) }, K(1, 2, 3), K(2, 1, 1), K(0, 4, 6)), Is.EqualTo(new[] { K(1, 2, 3) }),
                "neither its built parent nor its built children are drawn");
        }

        [Test]
        public void TheNearestBuiltAncestorStandsIn()
        {
            Assert.That(Draw(new List<TerrainChunkKey> { K(0, 5, 6), K(0, 4, 6) }, K(3, 0, 0)), Is.EqualTo(new[] { K(3, 0, 0) }));
        }

        [Test]
        public void AfterAZoomOutTheBuiltDescendantsStandIn()
        {
            // The camera now wants a coarse chunk that was never built; only the close view's fine chunks are.
            var draw = Draw(new List<TerrainChunkKey> { K(3, 1, 1) }, K(0, 8, 8), K(0, 9, 8), K(1, 5, 5), K(0, 10, 10), K(0, 0, 0));
            Assert.That(draw, Is.EquivalentTo(new[] { K(0, 8, 8), K(0, 9, 8), K(1, 5, 5) }),
                "the fine chunks under it are drawn; those under a drawn one (0/10/10 under 1/5/5) and those elsewhere (0/0/0) are not");
        }

        [Test]
        public void DescendantsOfACoarserUncoveredChunkAreFoundBesideAFinerOne()
        {
            var draw = Draw(new List<TerrainChunkKey> { K(4, 0, 0), K(1, 40, 0) }, K(2, 1, 1), K(0, 80, 0));
            Assert.That(draw, Is.EquivalentTo(new[] { K(2, 1, 1), K(0, 80, 0) }));
        }

        [Test]
        public void NothingBuiltDrawsNothing()
        {
            Assert.That(Draw(new List<TerrainChunkKey> { K(4, 0, 0), K(4, 1, 0) }), Is.Empty);
        }
    }
}
