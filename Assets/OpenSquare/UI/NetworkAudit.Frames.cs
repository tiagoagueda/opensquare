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
            var counters = new RenderCounters();
            DrawTimings.Reset();
            float since = Time.realtimeSinceStartup;
            while (seconds.Count < FrameCount && (seconds.Count < FrameMin || Time.realtimeSinceStartup - since < FrameSeconds))
            {
                yield return null;
                seconds.Add(Time.unscaledDeltaTime);
                counters.Sample();
            }

            counters.Dispose();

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
            m_Frames.Append(counters.Report());
            m_Frames.Append(RendererCounts());
            Debug.Log(LogPrefix + "frame time paused: " + stats);
        }

        /// <summary>
        /// Unity's own count of what it drew a frame (issue #1124): batches, set-pass calls, draw calls and
        /// vertices, a mean over the frames measured. A player that does not count them says so.
        /// </summary>
        sealed class RenderCounters : System.IDisposable
        {
            static readonly string[] Names = { "Batches Count", "SetPass Calls Count", "Draw Calls Count", "Vertices Count" };
            readonly Unity.Profiling.ProfilerRecorder[] m_Recorders = new Unity.Profiling.ProfilerRecorder[Names.Length];
            readonly double[] m_Sums = new double[Names.Length];
            int m_Samples;

            public RenderCounters()
            {
                for (int i = 0; i < Names.Length; i++)
                {
                    m_Recorders[i] = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, Names[i]);
                }
            }

            public void Sample()
            {
                m_Samples++;
                for (int i = 0; i < Names.Length; i++)
                {
                    if (m_Recorders[i].Valid) m_Sums[i] += m_Recorders[i].LastValue;
                }
            }

            public string Report()
            {
                var text = new StringBuilder("  Unity's drawing a frame (mean):");
                bool any = false;
                for (int i = 0; i < Names.Length; i++)
                {
                    if (!m_Recorders[i].Valid || m_Sums[i] <= 0) continue;
                    any = true;
                    text.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, " {0} {1:0}", Names[i].Replace(" Count", string.Empty).ToLowerInvariant(), m_Sums[i] / System.Math.Max(1, m_Samples)));
                    text.Append(';');
                }

                if (!any) text.Append(" not counted in this player (a development player counts batches and draw calls)");
                text.AppendLine();
                return text.ToString();
            }

            public void Dispose()
            {
                for (int i = 0; i < m_Recorders.Length; i++) m_Recorders[i].Dispose();
            }
        }

        /// <summary>
        /// The renderers in the scene, those Unity drew in the last frame, and the roads' own counts (issue #1124:
        /// the roads were one renderer a segment and a junction; now one a chunk).
        /// </summary>
        static string RendererCounts()
        {
            MeshRenderer[] renderers = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int enabled = 0, visible = 0;
            foreach (MeshRenderer r in renderers)
            {
                if (!r.enabled) continue;
                enabled++;
                if (r.isVisible) visible++;
            }

            var text = new StringBuilder();
            text.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "  Mesh renderers: {0} in the scene, {1} on, {2} drawn in the last frame", renderers.Length, enabled, visible));
            Presentation.Roads.RoadMeshPresenter roads = FindAnyObjectByType<Presentation.Roads.RoadMeshPresenter>();
            if (roads != null)
            {
                text.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "  Roads: {0} segments and {1} junctions drawn in {2} chunks", roads.SegmentViewCount, roads.NodeViewCount, roads.ChunkCount));
            }

            Presentation.Terrain.TerrainRenderer terrain = FindAnyObjectByType<Presentation.Terrain.TerrainRenderer>();
            if (terrain != null)
            {
                text.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "  Terrain: {0} chunks drawn, {1} kept, {2} waiting to be built", terrain.DrawnChunks, terrain.CachedChunks, terrain.PendingChunks));
            }

            return text.ToString();
        }
    }
}
