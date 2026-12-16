using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>Roads drawn by chunk (issue #1124), snow in steps, and the terrain's changed cells found by span (issue #1100).</summary>
    public class MeshChunkBookTests
    {
        sealed class Piece
        {
            public readonly string Name;
            public Piece(string name) { Name = name; }
            public override string ToString() => Name;
        }

        [Test]
        public void PiecesGoInTheChunkOfTheirPointAndOnlyTouchedChunksAreDirty()
        {
            var book = new MeshChunkBook<Piece>(256f);
            Piece a = new Piece("a"), b = new Piece("b"), c = new Piece("c");
            long ka = book.Place(a, 10f, 10f);
            long kb = book.Place(b, 200f, 255f);
            long kc = book.Place(c, -1f, 300f);
            Assert.That(kb, Is.EqualTo(ka), "both in chunk (0, 0)");
            MeshChunkBook<Piece>.Unpack(kc, out int x, out int z);
            Assert.That((x, z), Is.EqualTo((-1, 1)));
            Assert.That(book.ChunkCount, Is.EqualTo(2));
            Assert.That(book.Members(ka), Is.EqualTo(new[] { a, b }));

            var dirty = new List<long>();
            book.TakeDirty(dirty);
            Assert.That(dirty, Has.Count.EqualTo(2));
            Assert.That(book.DirtyCount, Is.Zero);

            book.Touch(c);
            book.TakeDirty(dirty);
            Assert.That(dirty, Is.EqualTo(new[] { kc }));
        }

        [Test]
        public void MovingAPieceMarksBothChunksAndRemovingEmptiesItsChunk()
        {
            var book = new MeshChunkBook<Piece>(256f);
            Piece a = new Piece("a"), b = new Piece("b");
            long k0 = book.Place(a, 10f, 10f);
            book.Place(b, 20f, 20f);
            var dirty = new List<long>();
            book.TakeDirty(dirty);

            long k1 = book.Place(a, 600f, 10f);
            Assert.That(k1, Is.Not.EqualTo(k0));
            book.TakeDirty(dirty);
            Assert.That(dirty, Has.Member(k0));
            Assert.That(dirty, Has.Member(k1));
            Assert.That(book.Members(k0), Is.EqualTo(new[] { b }));

            Assert.That(book.Remove(a), Is.True);
            Assert.That(book.Remove(a), Is.False);
            Assert.That(book.Members(k1), Is.Empty);
            Assert.That(book.ChunkCount, Is.EqualTo(1));
            book.TakeDirty(dirty);
            Assert.That(dirty, Is.EqualTo(new[] { k1 }));
            Assert.That(book.Touch(a), Is.False, "a piece in no chunk marks nothing");
        }

        [Test]
        public void ChunksAreHandedOverInKeyOrder()
        {
            var book = new MeshChunkBook<Piece>(100f);
            for (int i = 9; i >= 0; i--) book.Place(new Piece(i.ToString()), i * 150f, -i * 150f);
            var dirty = new List<long>();
            book.TakeDirty(dirty);
            var sorted = new List<long>(dirty);
            sorted.Sort();
            Assert.That(dirty, Is.EqualTo(sorted));
        }

        [Test]
        public void ANaNPointGoesInChunkZero()
        {
            Assert.That(MeshChunkBook<Piece>.KeyOf(float.NaN, float.PositiveInfinity, 256f), Is.EqualTo(MeshChunkBook<Piece>.KeyOf(1f, 1f, 256f)));
        }

        [Test]
        public void SnowStepsAreBareUpToTheOldThresholdAndFullAtFullCover()
        {
            Assert.That(SnowSteps.Of(0f), Is.Zero);
            Assert.That(SnowSteps.Of(0.02f), Is.Zero);
            Assert.That(SnowSteps.Of(float.NaN), Is.Zero);
            Assert.That(SnowSteps.Of(0.021f), Is.EqualTo(1));
            Assert.That(SnowSteps.Of(1f), Is.EqualTo(SnowSteps.Count));
            Assert.That(SnowSteps.Of(5f), Is.EqualTo(SnowSteps.Count));
            Assert.That(SnowSteps.Cover(SnowSteps.Count), Is.EqualTo(1f));
            Assert.That(SnowSteps.Cover(0), Is.Zero);
            for (float c = 0.03f; c <= 1f; c += 0.01f)
            {
                float drawn = SnowSteps.Cover(SnowSteps.Of(c));
                Assert.That(drawn, Is.GreaterThanOrEqualTo(c - 1e-5f).And.LessThan(c + 1f / SnowSteps.Count + 1e-5f), $"cover {c}");
            }
        }

        [Test]
        public void GridSpanFindsTheSameCellsAsTestingEveryCell()
        {
            const float origin = -1000f, size = 64f;
            const int cells = 40;
            var spans = new (float, float)[] { (-1000f, -1000f), (-936f, -936f), (0f, 10f), (-2000f, 5000f), (1559f, 1600f), (-990f, -800f), (1700f, 1800f), (-3000f, -1500f) };
            foreach ((float from, float to) in spans)
            {
                var expected = new List<int>();
                for (int i = 0; i < cells; i++)
                {
                    float lo = origin + i * size, hi = origin + (i + 1) * size;
                    if (lo <= to && hi >= from) expected.Add(i);
                }

                var found = new List<int>();
                if (GridSpan.Of(origin, size, cells, from, to, out int first, out int last))
                {
                    for (int i = first; i <= last; i++)
                    {
                        float lo = origin + i * size, hi = origin + (i + 1) * size;
                        if (lo <= to && hi >= from) found.Add(i);
                    }
                }

                Assert.That(found, Is.EqualTo(expected), $"span {from}..{to}");
            }
        }

        [Test]
        public void GridSpanRefusesNonsense()
        {
            Assert.That(GridSpan.Of(0f, 0f, 10, 0f, 1f, out _, out _), Is.False);
            Assert.That(GridSpan.Of(0f, 1f, 0, 0f, 1f, out _, out _), Is.False);
            Assert.That(GridSpan.Of(0f, 1f, 10, 5f, 1f, out _, out _), Is.False);
            Assert.That(GridSpan.Of(0f, 1f, 10, float.NaN, 1f, out _, out _), Is.False);
        }
    }
}
