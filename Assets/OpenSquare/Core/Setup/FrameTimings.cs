using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// Rolling frame-time statistics for the performance overlay and for bug reports (#1268). Unity-free: the
    /// collector feeds it one sample a frame (the frame's wall time and, when the platform has them, Unity's
    /// <c>FrameTiming</c> CPU and GPU times, 0 when unknown). Averages cover the last <see cref="AverageSeconds"/>,
    /// the worst frame and the 1 % low the last <see cref="WindowSeconds"/>.
    /// </summary>
    public sealed class FrameTimings
    {
        public const double AverageSeconds = 1.0;
        public const double WindowSeconds = 10.0;

        readonly struct Sample
        {
            public readonly double FrameMs, MainMs, RenderMs, GpuMs;
            public Sample(double frame, double main, double render, double gpu)
            {
                FrameMs = frame; MainMs = main; RenderMs = render; GpuMs = gpu;
            }
        }

        /// <summary>What the stats say now. A time of 0 is "not known" (the GPU time on some graphics APIs).</summary>
        public readonly struct Snapshot
        {
            public int Samples { get; }
            public double AverageFrameMs { get; }
            public double AverageMainMs { get; }
            public double AverageRenderMs { get; }
            public double AverageGpuMs { get; }
            public double WorstFrameMs { get; }
            /// <summary>The frame time 99 % of the frames beat, over the window.</summary>
            public double P99FrameMs { get; }

            public Snapshot(int samples, double frame, double main, double render, double gpu, double worst, double p99)
            {
                Samples = samples; AverageFrameMs = frame; AverageMainMs = main; AverageRenderMs = render;
                AverageGpuMs = gpu; WorstFrameMs = worst; P99FrameMs = p99;
            }

            public double Fps => AverageFrameMs > 0 ? 1000.0 / AverageFrameMs : 0;
            /// <summary>The "1 % low" frame rate: the rate at the 99th percentile frame time.</summary>
            public double OnePercentLowFps => P99FrameMs > 0 ? 1000.0 / P99FrameMs : 0;
            public bool HasGpu => AverageGpuMs > 0;
            public bool HasCpuSplit => AverageMainMs > 0 || AverageRenderMs > 0;
        }

        readonly Queue<Sample> m_Samples = new Queue<Sample>();
        double m_Total;

        /// <summary>Adds a frame. Frame times at or below 0 are ignored; the others may be 0 when unknown.</summary>
        public void Add(double frameMs, double mainMs = 0, double renderMs = 0, double gpuMs = 0)
        {
            if (!(frameMs > 0) || double.IsInfinity(frameMs)) return;
            m_Samples.Enqueue(new Sample(frameMs, Clean(mainMs), Clean(renderMs), Clean(gpuMs)));
            m_Total += frameMs;
            while (m_Samples.Count > 1 && m_Total - m_Samples.Peek().FrameMs >= WindowSeconds * 1000.0)
            {
                m_Total -= m_Samples.Dequeue().FrameMs;
            }
        }

        static double Clean(double v) => v > 0 && !double.IsInfinity(v) ? v : 0;

        public void Clear()
        {
            m_Samples.Clear();
            m_Total = 0;
        }

        public Snapshot Current()
        {
            if (m_Samples.Count == 0) return default;
            Sample[] all = m_Samples.ToArray();

            // The newest samples that cover the average window.
            double covered = 0, frame = 0, main = 0, render = 0, gpu = 0;
            int n = 0, nMain = 0, nRender = 0, nGpu = 0;
            for (int i = all.Length - 1; i >= 0 && covered < AverageSeconds * 1000.0; i--)
            {
                Sample s = all[i];
                covered += s.FrameMs;
                frame += s.FrameMs; n++;
                if (s.MainMs > 0) { main += s.MainMs; nMain++; }
                if (s.RenderMs > 0) { render += s.RenderMs; nRender++; }
                if (s.GpuMs > 0) { gpu += s.GpuMs; nGpu++; }
            }

            var times = new double[all.Length];
            double worst = 0;
            for (int i = 0; i < all.Length; i++)
            {
                times[i] = all[i].FrameMs;
                if (times[i] > worst) worst = times[i];
            }

            Array.Sort(times);
            int index = Math.Min(times.Length - 1, (int)Math.Ceiling(times.Length * 0.99) - 1);
            double p99 = times[Math.Max(0, index)];

            return new Snapshot(all.Length, frame / n,
                nMain > 0 ? main / nMain : 0, nRender > 0 ? render / nRender : 0, nGpu > 0 ? gpu / nGpu : 0, worst, p99);
        }

        /// <summary>The overlay's text lines. <paramref name="detailed"/> adds the frame time, the CPU and GPU times and the worst frame.</summary>
        public static string[] Lines(Snapshot s, bool detailed)
        {
            string fps = s.Samples == 0 ? "–" : $"{s.Fps:0}";
            if (!detailed) return new[] { $"{fps} fps" };
            string ms(double v) => v > 0 ? $"{v:0.0}" : "–";
            return new[]
            {
                $"{fps} fps  {ms(s.AverageFrameMs)} ms",
                $"CPU main {ms(s.AverageMainMs)}  render {ms(s.AverageRenderMs)} ms",
                $"GPU {ms(s.AverageGpuMs)} ms",
                $"worst {ms(s.WorstFrameMs)} ms  1% low {(s.OnePercentLowFps > 0 ? $"{s.OnePercentLowFps:0}" : "–")} fps",
            };
        }

        /// <summary>One short line for a bug report, in the invariant culture's digits; empty when nothing was measured.</summary>
        public static string ReportLine(Snapshot s)
        {
            if (s.Samples == 0) return string.Empty;
            string ms(double v) => v > 0 ? v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "n/a";
            return $"Performance: {s.Fps.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} fps, frame {ms(s.AverageFrameMs)} ms, "
                + $"CPU main {ms(s.AverageMainMs)} / render {ms(s.AverageRenderMs)} ms, GPU {ms(s.AverageGpuMs)} ms, "
                + $"1% low {s.OnePercentLowFps.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} fps";
        }
    }
}
