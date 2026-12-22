using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Core.Roads;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Terrain;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Where a city import's time goes in the player (issue #1100): its frames, the street batches' share of
    /// them, the presenters' share, and the import's own steps (<see cref="ImportPhases"/>, which the audit turns
    /// on), with the terrain's and the roads' redraws counted. Written to the summary after the frame time.
    /// </summary>
    public sealed partial class NetworkAudit
    {
        readonly StringBuilder m_ImportTimes = new StringBuilder();
        readonly System.Diagnostics.Stopwatch m_ImportWatch = new System.Diagnostics.Stopwatch();
        int m_ImportFrames;
        double m_ImportWorstFrame;
        long m_TerrainChangesBefore, m_TerrainChunksBefore, m_RoadChunksBefore;

        /// <summary>The steps of the import listed in the summary, the longest first.</summary>
        const int ImportStepsListed = 40;

        /// <summary>Turns the import's step timings on, before the city opens (from <see cref="Boot"/>).</summary>
        static void TimeImportSteps()
        {
            ImportPhases.Reset();
            ImportPhases.On = true;
        }

        void BeginImportTimes()
        {
            m_ImportFrames = 0;
            m_ImportWorstFrame = 0;
            m_ImportWatch.Restart();
            DrawTimings.Reset();
            TerrainRenderer terrain = FindAnyObjectByType<TerrainRenderer>();
            RoadMeshPresenter roads = FindAnyObjectByType<RoadMeshPresenter>();
            m_TerrainChangesBefore = terrain != null ? terrain.ChangesApplied : 0;
            m_TerrainChunksBefore = terrain != null ? terrain.ChunksThrownAway : 0;
            m_RoadChunksBefore = roads != null ? roads.ChunksBuilt : 0;
        }

        /// <summary>Counts one frame of the import (each frame <see cref="WaitForImport"/> waits).</summary>
        void ImportFrame()
        {
            m_ImportFrames++;
            if (Time.unscaledDeltaTime > m_ImportWorstFrame) m_ImportWorstFrame = Time.unscaledDeltaTime;
        }

        void EndImportTimes()
        {
            m_ImportWatch.Stop();
            m_ImportTimes.Clear();
            CityImportRecord record = CityImport.Last;
            int frames = System.Math.Max(1, m_ImportFrames);
            double wall = m_ImportWatch.Elapsed.TotalSeconds;
            double streets = record != null ? record.StreetSeconds : 0;
            m_ImportTimes.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "Import's build phase in the player (#1100): {0} frames in {1:0.0} s ({2:0} ms a frame, worst {3:0} ms); the street batches took {4:0.0} s of it ({5:0} %)",
                m_ImportFrames, wall, wall * 1000.0 / frames, m_ImportWorstFrame * 1000.0, streets, wall > 0 ? 100.0 * streets / wall : 0));

            TerrainRenderer terrain = FindAnyObjectByType<TerrainRenderer>();
            RoadMeshPresenter roads = FindAnyObjectByType<RoadMeshPresenter>();
            if (terrain != null)
            {
                m_ImportTimes.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "  Ground: {0} changes drawn again, {1} terrain chunks thrown away for them",
                    terrain.ChangesApplied - m_TerrainChangesBefore, terrain.ChunksThrownAway - m_TerrainChunksBefore));
            }

            if (roads != null)
            {
                m_ImportTimes.AppendLine(string.Format(CultureInfo.InvariantCulture, "  Roads: {0} road chunks put together",
                    roads.ChunksBuilt - m_RoadChunksBefore));
            }

            m_ImportTimes.AppendLine("  Main-thread time of the presenters while importing (a frame's mean, over the import's frames):");
            m_ImportTimes.Append(DrawTimings.Report(frames));

            List<ImportPhases.Total> steps = ImportPhases.Since(null);
            if (steps.Count == 0)
            {
                m_ImportTimes.AppendLine("  Steps of the import: none timed");
            }
            else
            {
                m_ImportTimes.AppendLine("  Steps of the import, longest first (seconds in all, times, ms each; steps nest, so they overlap):");
                for (int i = 0; i < steps.Count && i < ImportStepsListed; i++)
                {
                    ImportPhases.Total t = steps[i];
                    m_ImportTimes.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0,-52} {1,9:0.0} s {2,9} x {3,9:0.000} ms",
                        t.Phase, t.Seconds, t.Count, t.Count > 0 ? t.Seconds * 1000.0 / t.Count : 0));
                }
            }

            ImportPhases.On = false;
            Debug.Log(LogPrefix + "import timings:\n" + m_ImportTimes);
        }
    }
}
