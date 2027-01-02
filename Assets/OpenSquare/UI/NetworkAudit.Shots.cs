using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace OpenSquare.UI
{
    /// <summary>The audit's pictures: the worst places, then the whole map in a grid (issue #1098).</summary>
    public sealed partial class NetworkAudit
    {
        /// <summary>Findings are grouped in squares this wide for the pictures, metres.</summary>
        const float ClusterCell = 150f;

        /// <summary>How far the camera stands from a place it pictures, metres.</summary>
        const float ShotDistance = 250f;

        /// <summary>The overview's pictures on each side of the map.</summary>
        const int OverviewPerSide = 4;

        /// <summary>The hour of the day the pictures are taken at, in photo mode's light.</summary>
        const float ShotHour = 13f;

        /// <summary>What each picture shows, for summary.txt.</summary>
        readonly StringBuilder m_Shots = new StringBuilder();

        int ShotCount()
        {
            string value = DevCommandLine.Value("-osnetauditshots");
            return value != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 0 ? n : 60;
        }

        IEnumerator Pictures()
        {
            int wanted = ShotCount();
            if (wanted == 0)
            {
                m_Shots.AppendLine("Pictures: none asked for (-osnetauditshots 0)");
                yield break;
            }

            var camera = FindAnyObjectByType<RtsCameraController>();
            if (camera == null || (Application.isBatchMode && !OffscreenShots.Active))
            {
                m_Shots.AppendLine("Pictures: none, no camera or no graphics device");
                Debug.LogWarning(LogPrefix + "no camera or no graphics: no pictures");
                yield break;
            }

            string folder = Path.Combine(m_Folder, "shots");
            Directory.CreateDirectory(folder);
            List<AuditCluster> clusters = IssueClusters.Rank(m_Points, ClusterCell, wanted);
            Debug.Log(LogPrefix + $"pictures: {clusters.Count} places and {OverviewPerSide * OverviewPerSide} overview pictures");

            bool photo = OpenPhotoMode(ShotHour);
            List<(VisualElement root, StyleEnum<DisplayStyle> display)> hidden = HideInterface();
            camera.Scripted = true;
            m_Shots.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Pictures in shots/: the {0} worst {1:0} m squares (findings weighted info 1, warning 4, error 16), then the map in {2} x {2}",
                clusters.Count, ClusterCell, OverviewPerSide));
            try
            {
                for (int i = 0; i < clusters.Count; i++)
                {
                    AuditCluster cluster = clusters[i];
                    string kind = cluster.Dominant >= 0 ? m_Tally.KindName(cluster.Dominant) : "none";
                    string file = string.Format(CultureInfo.InvariantCulture, "{0:000}-{1}-{2:0}_{3:0}.png", i + 1, kind, cluster.X, cluster.Z);
                    camera.SetView(new float3(cluster.X, 0f, cluster.Z), 30f, ShotDistance);
                    yield return Picture(Path.Combine(folder, file), i == 0 ? 5f : 1.5f);
                    m_Shots.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0}: {1} findings, score {2}, worst {3}: {4}",
                        file, cluster.Count, cluster.Score, AuditTsv.SeverityName(cluster.Worst), cluster.Describe(m_Tally)));
                }

                MapDefinition map = MapSession.Current.Definition;
                List<(float x, float z)> overview = IssueClusters.Overview(map.Min.x, map.Min.y, map.Max.x, map.Max.y, OverviewPerSide);
                float side = math.max(map.Width, map.Length) / OverviewPerSide;
                for (int i = 0; i < overview.Count; i++)
                {
                    string file = string.Format(CultureInfo.InvariantCulture, "overview-{0:00}.png", i + 1);
                    camera.SetView(new float3(overview[i].x, 0f, overview[i].z), 0f, side);
                    yield return Picture(Path.Combine(folder, file), 3f);
                    m_Shots.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0}: centre {1:0},{2:0}, {3:0} m away", file, overview[i].x, overview[i].z, side));
                }
            }
            finally
            {
                camera.Scripted = false;
                if (photo) PhotoMode.Instance.SetOpen(false);
                foreach ((VisualElement root, StyleEnum<DisplayStyle> display) in hidden) root.style.display = display;
            }
        }

        /// <summary>The longest a picture waits for terrain chunks still being built, after its settling time.</summary>
        const float TerrainWaitSeconds = 10f;

        /// <summary>
        /// Waits until every terrain chunk the camera wants is built (#1202): coarse chunks stand in for fine ones not
        /// built yet and cover roads graded into the ground. At most <see cref="TerrainWaitSeconds"/>.
        /// </summary>
        internal static IEnumerator GroundDrawn(string path)
        {
            var terrain = FindAnyObjectByType<Presentation.Terrain.TerrainRenderer>();
            if (terrain != null)
            {
                float until = Time.realtimeSinceStartup + TerrainWaitSeconds;
                for (int f = 0; f < 2; f++) yield return null;
                while (terrain.PendingChunks > 0 && Time.realtimeSinceStartup < until) yield return null;
                if (terrain.PendingChunks > 0) Debug.LogWarning(LogPrefix + $"{path}: {terrain.PendingChunks} terrain chunks still waiting after {TerrainWaitSeconds} s");
            }
        }

        /// <summary>Waits for the place to draw (the terrain and roads stream in), then saves a picture with no interface.</summary>
        IEnumerator Picture(string path, float settle)
        {
            yield return new WaitForSecondsRealtime(settle);
            yield return GroundDrawn(path);

            for (int f = 0; f < 3; f++) yield return null;
            if (OffscreenShots.Active)
            {
                string why = null;
                yield return OffscreenShots.TakePicture(path, (ok, detail) => why = ok ? null : detail);
                if (why != null) Debug.LogWarning(LogPrefix + $"no picture {path}: {why}");
            }
            else
            {
                while (Screenshots.Busy) yield return null;
                if (!Screenshots.Take(false, path))
                {
                    Debug.LogWarning(LogPrefix + $"no picture {path}");
                    yield break;
                }

                yield return null;
                while (Screenshots.Busy) yield return null;
            }

            m_Frame.Restart();
        }

        /// <summary>Photo mode, for daylight whatever the clock says and a clear sky; false when there is none. The junction grid's too.</summary>
        internal static bool OpenPhotoMode(float hour)
        {
            PhotoMode photo = PhotoMode.Instance;
            if (photo == null) return false;
            try
            {
                photo.SetOpen(true);
                if (!photo.IsOpen) return false;
                foreach (PhotoSlider slider in PhotoModeControls.Sliders)
                {
                    if (slider.Id == "time") slider.Set(hour);
                }

                foreach (PhotoChoice choice in PhotoModeControls.Choices)
                {
                    if (choice.Id == "weather") choice.Set(1); // clear
                }

                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning(LogPrefix + "photo mode: " + e.Message);
                return photo.IsOpen;
            }
        }

        /// <summary>Hides every panel on screen and returns them with how they were shown.</summary>
        internal static List<(VisualElement root, StyleEnum<DisplayStyle> display)> HideInterface()
        {
            var hidden = new List<(VisualElement root, StyleEnum<DisplayStyle> display)>();
            foreach (UIDocument document in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                VisualElement root = document.rootVisualElement;
                if (root == null) continue;
                hidden.Add((root, root.style.display));
                root.style.display = DisplayStyle.None;
            }

            return hidden;
        }
    }
}
