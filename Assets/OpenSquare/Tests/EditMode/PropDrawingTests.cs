using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>How hand-placed props and trees are drawn by chunk (issue #698). Pure: runs in .NET too.</summary>
    public class PropDrawingTests
    {
        [Test]
        public void FarChunksAreDrawnStill()
        {
            Assert.That(PropDrawing.DrawStill(PropDrawing.StillFrom - 1f), Is.False);
            Assert.That(PropDrawing.DrawStill(PropDrawing.StillFrom + 1f), Is.True);
            Assert.That(PropDrawing.DrawStill(0f), Is.False);
        }

        [Test]
        public void AChunkReachesAsFarAsItsModels()
        {
            Assert.That(PropDrawing.Reach(6, 8, 1f), Is.EqualTo(5f).Within(1e-5f));
            Assert.That(PropDrawing.Reach(6, 8, 1.1f), Is.EqualTo(5.5f).Within(1e-5f));
            Assert.That(PropDrawing.Reach(0.5, 0.5, 1f), Is.EqualTo(2f), "at least 2 m");
            Assert.That(PropDrawing.Height(0, 1f), Is.EqualTo(PropDrawing.DefaultHeight), "a model not yet known");
            Assert.That(PropDrawing.Height(20, 0.9f), Is.EqualTo(18f).Within(1e-5f));
        }

        [Test]
        public void TheStillLookChangesEveryFewDaysAndWithSnow()
        {
            float day = 1f / 365f;
            int a = PropDrawing.LookToken(true, 101 * day, 0, false, false);
            Assert.That(PropDrawing.LookToken(true, 101.5f * day, 0, false, false), Is.EqualTo(a), "the same within a step");
            Assert.That(PropDrawing.LookToken(true, (101 + PropDrawing.LookDays) * day, 0, false, false), Is.Not.EqualTo(a));
            Assert.That(PropDrawing.LookToken(true, 101 * day, 0, false, true), Is.Not.EqualTo(a), "snow");
            Assert.That(PropDrawing.LookToken(false, 0.3f, 0, false, false), Is.EqualTo(PropDrawing.LookToken(false, 0.7f, 5, true, false)), "no sky: one look");
            Assert.That(PropDrawing.LookToken(true, float.NaN, 0, false, false), Is.GreaterThanOrEqualTo(0));
        }
    }
}
