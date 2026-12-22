using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>The network audit's frame time (issue #1124).</summary>
    public class FrameStatsTests
    {
        [Test]
        public void MedianPercentileWorstAndMean()
        {
            var seconds = new double[20];
            for (int i = 0; i < seconds.Length; i++) seconds[i] = (i + 1) / 1000.0; // 1 .. 20 ms
            FrameStats s = FrameStats.Of(seconds);
            Assert.AreEqual(20, s.Frames);
            Assert.AreEqual(10.5, s.MedianMs, 1e-9);
            Assert.AreEqual(19.0, s.P95Ms, 1e-9);
            Assert.AreEqual(20.0, s.WorstMs, 1e-9);
            Assert.AreEqual(10.5, s.MeanMs, 1e-9);
            Assert.AreEqual(0.21, s.Seconds, 1e-9);
        }

        [Test]
        public void TheLineIsPlainAndInvariant()
        {
            FrameStats s = FrameStats.Of(new[] { 2.0, 2.0 });
            Assert.AreEqual("2 frames in 4.0 s: median 2000.0 ms, 95th percentile 2000.0 ms, worst 2000.0 ms, mean 2000.0 ms (0.5 frames a second)", s.ToString());
        }

        [Test]
        public void NoFramesIsAllZero()
        {
            Assert.AreEqual(0, FrameStats.Of(new double[0]).Frames);
            Assert.AreEqual(0, FrameStats.Of(null).Frames);
        }
    }
}
