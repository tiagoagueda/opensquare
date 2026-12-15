using System.Collections;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Rendering;
using OpenSquare.Presentation.Rendering;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The audit's frame time (issue #1124): how fast the paused map draws once the import has
    /// settled, before the audit itself takes any of the frame, and which presenters take it.
    /// Written to the summary, so every audit run shows it.
    /// </summary>
    public sealed partial class NetworkAudit
    {
        /// <summary>The frames measured: at most this many, for at most <see cref="FrameSeconds"/> seconds, and at least <see cref="FrameMin"/>.</summary>
        const int FrameCount = 120, FrameMin = 5;

        const float FrameSeconds = 20f;

        readonly StringBuilder m_Frames = new StringBuilder();

        /// <summary>Times frames of the paused game with nothing of the audit's in them, and the presenters' share of each.</summary>
        IEnumerator MeasureFrames()
        {
            // One frame first, so the pause has taken hold.
            yield return null;
            var seconds = new List<double>(FrameCount);
            DrawTimings.Reset();
            float since = Time.realtimeSinceStartup;
            while (seconds.Count < FrameCount && (seconds.Count < FrameMin || Time.realtimeSinceStartup - since < FrameSeconds))
            {
                yield return null;
                seconds.Add(Time.unscaledDeltaTime);
            }

            FrameStats stats = FrameStats.Of(seconds);
            m_Frames.Clear();
            m_Frames.AppendLine("Frame time, paused, before the audit (#1124): " + stats);
            Camera camera = Camera.main;
            if (camera != null)
            {
                Vector3 at = camera.transform.position;
                m_Frames.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "  camera at {0:0}, {1:0}, {2:0} m, looking {3:0.00}, {4:0.00}, {5:0.00}", at.x, at.y, at.z,
                    camera.transform.forward.x, camera.transform.forward.y, camera.transform.forward.z));
            }

            m_Frames.AppendLine("  Main-thread time of the presenters (the graphics card's own time is not in these):");
            m_Frames.Append(DrawTimings.Report(stats.Frames));
            // What the timed presenters leave: Unity's own culling and drawing, the interface and the views not timed (#1124).
            double timed = DrawTimings.TotalMilliseconds() / System.Math.Max(1, stats.Frames);
            m_Frames.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "  All timed presenters {0:0.00} ms a frame; the rest of the mean frame {1:0.00} ms (Unity's own culling and drawing, the interface, views not timed)",
                timed, System.Math.Max(0.0, stats.MeanMs - timed)));
            Debug.Log(LogPrefix + "frame time paused: " + stats);
        }
    }
}
