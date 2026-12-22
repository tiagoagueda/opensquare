using NUnit.Framework;
using OpenSquare.Core.Reports;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Rolling frame timings for the performance overlay and bug reports (#1268).</summary>
    public class FrameTimingsTests
    {
        [Test]
        public void SteadyFramesGiveTheirRate()
        {
            var stats = new FrameTimings();
            for (int i = 0; i < 120; i++) stats.Add(16.0, 10, 4, 8);
            FrameTimings.Snapshot s = stats.Current();
            Assert.That(s.Fps, Is.EqualTo(62.5).Within(0.01));
            Assert.That(s.AverageMainMs, Is.EqualTo(10).Within(1e-9));
            Assert.That(s.AverageGpuMs, Is.EqualTo(8).Within(1e-9));
            Assert.That(s.WorstFrameMs, Is.EqualTo(16).Within(1e-9));
        }

        [Test]
        public void AverageCoversOnlyTheLastSecond()
        {
            var stats = new FrameTimings();
            for (int i = 0; i < 50; i++) stats.Add(100.0);    // 5 s of 10 fps
            for (int i = 0; i < 100; i++) stats.Add(10.0);    // then 1 s of 100 fps
            Assert.That(stats.Current().Fps, Is.EqualTo(100).Within(0.5));
        }

        [Test]
        public void WorstFrameAndOnePercentLowSeeASpike()
        {
            var stats = new FrameTimings();
            for (int i = 0; i < 300; i++) stats.Add(10.0);
            stats.Add(250.0);
            for (int i = 0; i < 99; i++) stats.Add(10.0);
            FrameTimings.Snapshot s = stats.Current();
            Assert.That(s.WorstFrameMs, Is.EqualTo(250));
            Assert.That(s.OnePercentLowFps, Is.EqualTo(100).Within(0.01), "one spike in 400 frames is under 1 %");
            for (int i = 0; i < 10; i++) stats.Add(100.0);
            Assert.That(stats.Current().OnePercentLowFps, Is.EqualTo(10).Within(0.01));
        }

        [Test]
        public void OldSamplesLeaveTheWindow()
        {
            var stats = new FrameTimings();
            stats.Add(900.0);
            for (int i = 0; i < 1200; i++) stats.Add(10.0);   // 12 s
            Assert.That(stats.Current().WorstFrameMs, Is.EqualTo(10));
        }

        [Test]
        public void UnknownGpuTimeStaysUnknown()
        {
            var stats = new FrameTimings();
            for (int i = 0; i < 10; i++) stats.Add(16.0, 10, 4, 0);
            FrameTimings.Snapshot s = stats.Current();
            Assert.That(s.HasGpu, Is.False);
            string[] lines = FrameTimings.Lines(s, true);
            Assert.That(lines[2], Is.EqualTo("GPU – ms"));
            Assert.That(FrameTimings.ReportLine(s), Does.Contain("GPU n/a ms"));
        }

        [Test]
        public void NoSamplesAndBadSamplesAreSafe()
        {
            var stats = new FrameTimings();
            stats.Add(0);
            stats.Add(-1);
            stats.Add(double.NaN);
            stats.Add(double.PositiveInfinity);
            Assert.That(stats.Current().Samples, Is.EqualTo(0));
            Assert.That(FrameTimings.Lines(stats.Current(), false)[0], Is.EqualTo("– fps"));
            Assert.That(FrameTimings.ReportLine(stats.Current()), Is.Empty);
        }

        [Test]
        public void FpsOnlyIsOneLineAndDetailedFour()
        {
            var stats = new FrameTimings();
            for (int i = 0; i < 20; i++) stats.Add(20.0, 12, 5, 15);
            Assert.That(FrameTimings.Lines(stats.Current(), false), Is.EqualTo(new[] { "50 fps" }));
            Assert.That(FrameTimings.Lines(stats.Current(), true).Length, Is.EqualTo(4));
        }

        [Test]
        public void ReportLineIsShortAndInvariant()
        {
            var stats = new FrameTimings();
            for (int i = 0; i < 20; i++) stats.Add(20.0, 12, 5, 15);
            string line = FrameTimings.ReportLine(stats.Current());
            Assert.That(line, Is.EqualTo("Performance: 50 fps, frame 20.0 ms, CPU main 12.0 / render 5.0 ms, GPU 15.0 ms, 1% low 50 fps"));
            Assert.That(line.Length, Is.LessThan(200));
        }

        [Test]
        public void ReportKeepsTheDescriptionWhenTheLineDoesNotFit()
        {
            Assert.That(ReportDraft.WithPerformance("it broke", "Performance: x"), Is.EqualTo("it broke\n\nPerformance: x"));
            string longText = new string('a', ReportDraft.DescriptionMax - 10);
            Assert.That(ReportDraft.WithPerformance(longText, "Performance: 60 fps, frame 16.0 ms"), Is.EqualTo(longText));
            Assert.That(ReportDraft.WithPerformance("it broke", ""), Is.EqualTo("it broke"));
        }
    }
}
