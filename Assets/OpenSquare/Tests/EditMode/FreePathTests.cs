using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A path drawn freehand (issue #701): the pointer's trail turned into smooth pieces end to end.</summary>
    public class FreePathTests
    {
        static List<float2> Trail(System.Func<float, float2> at, int samples)
        {
            var trail = new List<float2>();
            for (int i = 0; i <= samples; i++) FreePaths.Extend(trail, at(i / (float)samples));
            return trail;
        }

        static void Joined(List<Bezier3> pieces, List<float2> trail)
        {
            Assert.That(pieces, Is.Not.Empty);
            Assert.That(pieces.Count, Is.LessThanOrEqualTo(FreePaths.MaxPieces));
            Assert.That(math.distance(pieces[0].A.xz, trail[0]), Is.LessThan(0.01f));
            Assert.That(math.distance(pieces[pieces.Count - 1].D.xz, trail[trail.Count - 1]), Is.LessThan(0.01f));
            for (int i = 0; i < pieces.Count; i++)
            {
                Assert.That(pieces[i].Length(), Is.GreaterThan(FreePaths.MinPiece * 0.85f), "no piece too short for its two ends");
                Assert.That(pieces[i].Length(), Is.LessThan(FreePaths.MaxPiece * 1.1f));
                if (i == 0) continue;
                Assert.That(math.distance(pieces[i - 1].D, pieces[i].A), Is.LessThan(1e-3f), "end to end");
                Assert.That(math.dot(math.normalize(pieces[i - 1].Direction(1f)), math.normalize(pieces[i].Direction(0f))), Is.GreaterThan(0.999f), "no kink at the join");
            }
        }

        [Test]
        public void AStraightStrokeIsStraight()
        {
            List<float2> trail = Trail(t => new float2(100f * t, 0f), 7);
            Assert.That(trail.Count, Is.EqualTo(51), "a quick stroke's gaps are filled in");
            List<Bezier3> pieces = FreePaths.Fit(trail);
            Joined(pieces, trail);
            Assert.That(pieces.Count, Is.EqualTo(2));
            foreach (Bezier3 piece in pieces) Assert.That(math.abs(piece.Position(0.5f).z), Is.LessThan(0.01f));
        }

        [Test]
        public void AWindingStrokeIsFollowedClosely()
        {
            float2 At(float t) => new float2(300f * t, 25f * math.sin(t * 12f));
            List<float2> trail = Trail(At, 600);
            List<Bezier3> pieces = FreePaths.Fit(trail);
            Joined(pieces, trail);
            Assert.That(FreePaths.LengthOf(pieces), Is.EqualTo(trail.Count * FreePaths.Spacing).Within(25f));
            foreach (Bezier3 piece in pieces)
            {
                for (int k = 0; k <= 10; k++)
                {
                    float nearest = float.MaxValue;
                    foreach (float2 p in trail) nearest = math.min(nearest, math.distance(p, piece.Position(k / 10f).xz));
                    Assert.That(nearest, Is.LessThan(3.5f));
                }
            }
        }

        [Test]
        public void AShakyHandDrawsASmoothPath()
        {
            var random = new System.Random(7);
            var trail = new List<float2>();
            for (int i = 0; i <= 60; i++) trail.Add(new float2(i * 2f, (float)(random.NextDouble() - 0.5) * 0.8f));
            List<Bezier3> pieces = FreePaths.Fit(trail);
            Joined(pieces, trail);
            Assert.That(pieces.Count, Is.LessThanOrEqualTo(8));
            Assert.That(FreePaths.LengthOf(pieces), Is.LessThan(125f));
        }

        [Test]
        public void ASharpCornerIsRoundedOff()
        {
            List<float2> trail = Trail(t => t < 0.5f ? new float2(120f * t, 0f) : new float2(60f, 120f * (t - 0.5f)), 200);
            Joined(FreePaths.Fit(trail), trail);
        }

        [Test]
        public void ADotIsNoPath()
        {
            Assert.That(FreePaths.Fit(null), Is.Empty);
            Assert.That(FreePaths.Fit(new List<float2>()), Is.Empty);
            Assert.That(FreePaths.Fit(Trail(t => new float2(8f * t, 0f), 8)), Is.Empty);
            Assert.That(FreePaths.Fit(new[] { new float2(1f, 1f), new float2(1f, 1f) }), Is.Empty);
        }

        [Test]
        public void ATrailStopsAtTheLongestPath()
        {
            List<float2> trail = Trail(t => new float2(5000f * t, 0f), 50);
            Assert.That(trail.Count * FreePaths.Spacing, Is.LessThanOrEqualTo(FreePaths.MaxLength));
            Assert.That(FreePaths.Fit(trail).Count, Is.LessThanOrEqualTo(FreePaths.MaxPieces));
        }
    }
}
