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

        static List<TerrainChunkKey> Order(List<TerrainChunkKey> wanted, params (TerrainChunkKey key, long since)[] built)
        {
            var chunks = new Dictionary<TerrainChunkKey, long>();
            foreach ((TerrainChunkKey key, long since) in built) chunks[key] = since;
            var order = new List<TerrainChunkKey>();
            TerrainStandIns.BuildOrder(wanted, chunks, since => since, order);
            return order;
        }

        [Test]
        public void GroundNotBuiltComesFirstThenTheChangedGroundThatWaitedLongest()
        {
            var wanted = new List<TerrainChunkKey> { K(0, 1, 1), K(0, 2, 1), K(2, 3, 3), K(1, 4, 4), K(0, 9, 9) };
            Assert.That(Order(wanted, (K(0, 1, 1), 7L), (K(2, 3, 3), 9L), (K(0, 9, 9), 0L), (K(3, 0, 0), 1L)),
                Is.EqualTo(new[] { K(1, 4, 4), K(0, 2, 1), K(0, 1, 1), K(2, 3, 3) }),
                "not built: coarse first; changed: the longest waiting first; up to date (0/9/9) or not wanted (3/0/0): not at all");
        }

        [Test]
        public void GroundThatChangesEveryFrameIsAllBuiltInTurn()
        {
            var wanted = new List<TerrainChunkKey>();
            var built = new Dictionary<TerrainChunkKey, long>();
            for (int x = 0; x < 10; x++)
            {
                wanted.Add(K(x % 3, x, 0));
                built[wanted[x]] = 0;
            }

            var done = new HashSet<TerrainChunkKey>();
            var order = new List<TerrainChunkKey>();
            for (int frame = 1; frame <= 10; frame++)
            {
                foreach (TerrainChunkKey key in wanted) if (built[key] == 0) built[key] = frame;   // a flood changes it all; what waits keeps its place
                TerrainStandIns.BuildOrder(wanted, built, since => since, order);
                built[order[0]] = 0;   // time for one a frame
                done.Add(order[0]);
            }

            Assert.That(done, Is.EquivalentTo(wanted));
        }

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
