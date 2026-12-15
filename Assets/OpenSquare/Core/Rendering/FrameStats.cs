using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Rendering
{
    /// <summary>
    /// Frame times measured over a stretch of frames (issue #1124: the network audit's summary
    /// says how fast the paused map draws): the median, the 95th percentile, the worst and the
    /// mean, milliseconds. Unity-free.
    /// </summary>
    public readonly struct FrameStats
    {
        public readonly int Frames;
        public readonly double MedianMs, P95Ms, WorstMs, MeanMs, Seconds;

        FrameStats(int frames, double median, double p95, double worst, double mean, double seconds)
        {
            Frames = frames;
            MedianMs = median;
            P95Ms = p95;
            WorstMs = worst;
            MeanMs = mean;
            Seconds = seconds;
        }

        /// <summary>The statistics of these frame times, seconds each; all zero for none.</summary>
        public static FrameStats Of(IReadOnlyList<double> frameSeconds)
        {
            int n = frameSeconds?.Count ?? 0;
            if (n == 0) return default;
            var ms = new double[n];
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                ms[i] = frameSeconds[i] * 1000.0;
                sum += frameSeconds[i];
            }

            Array.Sort(ms);
            double median = n % 2 == 1 ? ms[n / 2] : (ms[n / 2 - 1] + ms[n / 2]) * 0.5;
            double p95 = ms[Math.Min(n - 1, (int)Math.Ceiling(0.95 * n) - 1)];
            return new FrameStats(n, median, p95, ms[n - 1], sum * 1000.0 / n, sum);
        }

        /// <summary>One line in plain English, invariant numbers: "120 frames in 2.1 s: median 16.7 ms, ...".</summary>
        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "{0} frames in {1:0.0} s: median {2:0.0} ms, 95th percentile {3:0.0} ms, worst {4:0.0} ms, mean {5:0.0} ms ({6:0.#} frames a second)",
            Frames, Seconds, MedianMs, P95Ms, WorstMs, MeanMs, MeanMs > 0 ? 1000.0 / MeanMs : 0.0);
    }
}
