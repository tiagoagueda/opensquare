using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Simulation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace OpenSquare.UI
{
    /// <summary>
    /// The road and rail network audit (issue #1098): a stress test for a big
    /// imported city, run from the command line with nobody at the keyboard.
    ///
    ///   -osnetaudit folder         once the city import is done (or at once, with no import), audit every
    ///                              road and rail node, segment and lane, and write folder/audit.tsv,
    ///                              folder/summary.txt and screenshots in folder/shots
    ///   -osnetauditshots n         pictures of the n worst places (60 by default; 0 for none), and 16 overview pictures
    ///   -osnetauditwait minutes    give up waiting for the import after this long (2880, two days, by default)
    ///   -osnetauditquit            quit the player when the audit is written
    ///   -osnetauditjunctions [n]   then a pass over every junction (at most n): turn coverage, routes through it, pictures (#1188)
    ///   -osnetauditjunctionsample n  routes between n motorway exits and entries (200 by default; 0 for none)
    ///   -osnetauditjunctionsize WxH  the junction pictures' size (1280x720 by default; 0 for none)
    ///
    /// Everything it writes is developer output in plain English: never
    /// translated. Its progress goes to the player log as "OpenSquare: audit ...".
    /// The checks themselves are Unity-free (<see cref="Core.Roads.Audit"/>);
    /// this reads the world and the camera. docs/ROADS.md, "The network audit".
    /// </summary>
    public sealed partial class NetworkAudit : MonoBehaviour
    {
        const string LogPrefix = "OpenSquare: audit: ";

        /// <summary>How long one frame of auditing may run before it yields, seconds: the window stays alive.</summary>
        const double FrameBudget = 0.08;

        string m_Folder;
        StreamWriter m_Tsv;
        readonly AuditTally m_Tally = new AuditTally();
        readonly List<AuditPoint> m_Points = new List<AuditPoint>();
        readonly Stopwatch m_Frame = new Stopwatch();
        int m_FrameNumber = -1;
        readonly Stopwatch m_Total = new Stopwatch();
        readonly List<(string phase, double seconds)> m_Timings = new List<(string phase, double seconds)>();
        readonly StringBuilder m_Summary = new StringBuilder();
        long m_PeakManaged;

        // A heartbeat while auditing: which phase, how far, and how much of the frame time the audit gets.
        readonly Stopwatch m_Beat = new Stopwatch();
        string m_Phase = "starting";
        int m_PhaseDone, m_PhaseTotal, m_BeatFrames;
        double m_BeatAudit;

        // Of the audit's time, how much went on reading the ground and the water under the segments.
        readonly Stopwatch m_GroundWatch = new Stopwatch();

        /// <summary>How often the heartbeat writes to the log, seconds.</summary>
        const double BeatEvery = 60.0;

        // The process's memory in use: Process.WorkingSet64 reads 0 under Unity's Mono.
        static Unity.Profiling.ProfilerRecorder s_SystemMemory;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string folder = DevCommandLine.Value("-osnetaudit");
            if (folder == null || FindAnyObjectByType<NetworkAudit>() != null)
            {
                return;
            }

            // Before the city scene opens and its import begins: keep each refused piece and the OSM pieces.
            CityImport.KeepForAudit = true;
            TimeImportSteps(); // where the import's time goes (#1100)
            var go = new GameObject("NetworkAudit");
            DontDestroyOnLoad(go);
            go.AddComponent<NetworkAudit>().m_Folder = Path.GetFullPath(folder);
            Debug.Log(LogPrefix + "will write to " + Path.GetFullPath(folder));
        }

        IEnumerator Start()
        {
            // A long unattended run goes on when the window is behind another.
            Application.runInBackground = true;
            m_Total.Start();
            yield return WaitForCity();
            if (!MapSession.HasMap)
            {
                Debug.LogError(LogPrefix + "no city opened; nothing to audit");
                Finish(2);
                yield break;
            }

            yield return WaitForImport();
            if (JunctionGrid.Busy)
            {
                Debug.Log(LogPrefix + "waiting for the junction grid");
                while (JunctionGrid.Busy) yield return null;
            }

            yield return Settle();

            bool pausedBefore = GameSpeed.Paused;
            GameSpeed.Paused = true; // the network must not change under the audit
            yield return MeasureFrames();
            Exception failure = null;
            yield return Guard(Audit(), e => failure = e);
            if (failure != null)
            {
                Debug.LogError(LogPrefix + "failed: " + failure);
                Line("The audit failed: " + failure.GetType().Name + ": " + failure.Message);
            }
            else if (JunctionPassWanted)
            {
                yield return Guard(Junctions(), e => failure = e);
                if (failure != null)
                {
                    Debug.LogError(LogPrefix + "junction pass failed: " + failure);
                    m_JunctionText.AppendLine("The junction pass failed: " + failure.GetType().Name + ": " + failure.Message);
                }
            }

            // The drive pass (#1240, -osnetauditdrive, NetworkAudit.Drive.cs) runs here, after the route pass: the exits and
            // entries it sampled are in m_ExitSamples and its routes in m_RouteSamples (NetworkAudit.Routes.cs).

            if (failure == null && DrivePassWanted) yield return Guard(DrivePass(), e => Debug.LogError(LogPrefix + "drive pass failed: " + e)); // #1240: NetworkAudit.Drive.cs
            yield return Guard(Pictures(), e => Debug.LogError(LogPrefix + "pictures failed: " + e));
            if (JunctionPassWanted) yield return Guard(JunctionPictures(), e => Debug.LogError(LogPrefix + "junction pictures failed: " + e));
            WriteSummary();
            GameSpeed.Paused = pausedBefore;
            Debug.Log(LogPrefix + $"done in {m_Total.Elapsed.TotalMinutes:0.0} min: {m_Tally.Total} findings in {Path.Combine(m_Folder, "audit.tsv")}");
            Finish(failure == null ? 0 : 1);
        }

        /// <summary>Runs a coroutine to its end, handing any exception it throws to <paramref name="failed"/> instead of stopping the audit.</summary>
        static IEnumerator Guard(IEnumerator routine, Action<Exception> failed)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            while (stack.Count > 0)
            {
                object current;
                try
                {
                    if (!stack.Peek().MoveNext())
                    {
                        stack.Pop();
                        continue;
                    }

                    current = stack.Peek().Current;
                }
                catch (Exception e)
                {
                    // Their finally blocks put the camera and the panels back.
                    while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
                    failed(e);
                    yield break;
                }

                if (current is IEnumerator nested) stack.Push(nested);
                else yield return current;
            }
        }

        void Finish(int code)
        {
            m_Tsv?.Dispose();
            m_Tsv = null;
            if (!DevCommandLine.Has("-osnetauditquit"))
            {
                return;
            }

            Debug.Log(LogPrefix + "quitting (-osnetauditquit)");
            if (code == 0) GameFlow.Quit();
            else Application.Quit(code);
        }

        // ---------- Waiting ----------

        IEnumerator WaitForCity()
        {
            Debug.Log(LogPrefix + "waiting for the city to open");
            float since = Time.realtimeSinceStartup;
            while (GameFlow.InMenu || !MapSession.HasMap || Unity.Entities.World.DefaultGameObjectInjectionWorld == null ||
                   FindAnyObjectByType<Presentation.Cameras.RtsCameraController>() == null)
            {
                if (Time.realtimeSinceStartup - since > 3600f) yield break;
                yield return null;
            }

            Debug.Log(LogPrefix + $"city '{MapSession.Name}' open");
        }

        IEnumerator WaitForImport()
        {
            float limit = float.TryParse(DevCommandLine.Value("-osnetauditwait"), NumberStyles.Float, CultureInfo.InvariantCulture, out float minutes) && minutes > 0f
                ? minutes * 60f
                : 2880f * 60f;
            float since = Time.realtimeSinceStartup;
            if (DevCommandLine.Has("-osimportcity"))
            {
                // Begun on the first frame of the city; give it a moment.
                while (CityImport.Last == null && Time.realtimeSinceStartup - since < 60f) yield return null;
                if (CityImport.Last == null) Debug.LogWarning(LogPrefix + "-osimportcity is given, but no import began");
            }

            if (!CityImport.Active)
            {
                Debug.Log(LogPrefix + "no import running");
                yield break;
            }

            Debug.Log(LogPrefix + "waiting for the city import");
            float nextLog = 0f;
            BeginImportTimes();
            while (CityImport.Active)
            {
                ImportFrame();
                // The import waits while the game is paused (the menu, a dialog): keep time running.
                if (GameSpeed.Paused) GameSpeed.Paused = false;
                float waited = Time.realtimeSinceStartup - since;
                if (waited >= nextLog)
                {
                    nextLog = waited + 60f;
                    CityImport running = CityImport.Running;
                    Core.Setup.CityImportProgress progress = running != null ? running.Progress : null;
                    string stage = progress == null ? "?" : progress.IsFinished ? "finishing (lanes, junctions, lines)" : progress.Current.ToString();
                    string counts = progress == null || progress.IsFinished ? string.Empty
                        : $" {progress.Done(progress.Current)} of {progress.Total(progress.Current)}";
                    Debug.Log(LogPrefix + string.Format(CultureInfo.InvariantCulture, "import {0}{1}, {2:0.0} % after {3:0.0} min; {4}",
                        stage, counts, (progress?.Fraction ?? 0f) * 100f, waited / 60f, Memory()));
                }

                if (waited > limit)
                {
                    Debug.LogWarning(LogPrefix + $"the import is still running after {limit / 60f:0} min (-osnetauditwait): auditing what stands");
                    EndImportTimes();
                    yield break;
                }

                yield return null;
            }

            EndImportTimes();
            Debug.Log(LogPrefix + string.Format(CultureInfo.InvariantCulture, "import done after {0:0.0} min", (Time.realtimeSinceStartup - since) / 60f));
        }

        /// <summary>A few seconds of running time, with nothing left in the command queue, so the lanes and meshes catch up.</summary>
        IEnumerator Settle()
        {
            GameSpeed.Paused = false;
            float since = Time.realtimeSinceStartup;
            int quiet = 0;
            while (quiet < 150 && Time.realtimeSinceStartup - since < 600f)
            {
                quiet = CommandQueue.PendingCount == 0 ? quiet + 1 : 0;
                yield return null;
            }

            // At least ten seconds in all: the import's bar goes away six seconds after it is done.
            while (Time.realtimeSinceStartup - since < 10f) yield return null;
            Debug.Log(LogPrefix + "settled; auditing");
        }

        /// <summary>Whether this frame's share of time is used up: the caller yields null when it is.</summary>
        bool OutOfTime()
        {
            // Counted from when the audit got the frame back, not from when it gave it away: the rest of the game's
            // frame is not the audit's, and on a big map one frame alone can take two seconds.
            if (Time.frameCount != m_FrameNumber)
            {
                m_FrameNumber = Time.frameCount;
                m_Frame.Restart();
            }

            if (m_Frame.Elapsed.TotalSeconds < FrameBudget) return false;
            m_BeatAudit += m_Frame.Elapsed.TotalSeconds;
            m_BeatFrames++;
            m_Frame.Restart();
            if (!m_Beat.IsRunning) m_Beat.Start();
            if (m_Beat.Elapsed.TotalSeconds >= BeatEvery)
            {
                double wall = m_Beat.Elapsed.TotalSeconds;
                Debug.Log(LogPrefix + string.Format(CultureInfo.InvariantCulture,
                    "{0}: {1} of {2}; {3} findings; {4} frames in {5:0} s ({6:0} ms a frame), the audit ran {7:0.0} s of it ({8:0} %), {9:0.0} s reading the ground and water; {10}",
                    m_Phase, m_PhaseDone, m_PhaseTotal, m_Tally.Total, m_BeatFrames, wall, wall * 1000.0 / Math.Max(1, m_BeatFrames),
                    m_BeatAudit, 100.0 * m_BeatAudit / wall, m_GroundWatch.Elapsed.TotalSeconds, Memory()));
                m_GroundWatch.Reset();
                m_Beat.Restart();
                m_BeatFrames = 0;
                m_BeatAudit = 0;
            }

            return true;
        }

        /// <summary>Names the phase the heartbeat reports, and how many items it has.</summary>
        void Phase(string name, int total)
        {
            m_Phase = name;
            m_PhaseTotal = total;
            m_PhaseDone = 0;
        }

        // ---------- Writing ----------

        void OpenTsv()
        {
            Directory.CreateDirectory(m_Folder);
            m_Tsv = new StreamWriter(Path.Combine(m_Folder, "audit.tsv"), false, new UTF8Encoding(false), 1 << 16);
            m_Tsv.WriteLine(AuditTsv.Header);
        }

        /// <summary>Writes one finding to audit.tsv and counts it.</summary>
        void Report(string kind, AuditSeverity severity, int entity, float x, float y, float z, string detail)
        {
            m_Tsv.WriteLine(AuditTsv.Line(new AuditIssue(kind, severity, entity, x, y, z, detail)));
            int id = m_Tally.Add(kind, severity);
            m_Points.Add(new AuditPoint(id, severity, x, z));
        }

        void Line(string text) => m_Summary.AppendLine(text);

        void Line(string format, params object[] args) => m_Summary.AppendLine(string.Format(CultureInfo.InvariantCulture, format, args));

        void Timed(string phase, Stopwatch watch)
        {
            m_Timings.Add((phase, watch.Elapsed.TotalSeconds));
            m_PeakManaged = Math.Max(m_PeakManaged, GC.GetTotalMemory(false));
            Debug.Log(LogPrefix + string.Format(CultureInfo.InvariantCulture, "{0} in {1:0.0} s; {2} findings so far; {3}", phase, watch.Elapsed.TotalSeconds, m_Tally.Total, Memory()));
        }

        /// <summary>The process's memory now, for the log and the summary.</summary>
        static string Memory()
        {
            string process = "system used ?";
            try
            {
                if (!s_SystemMemory.Valid) s_SystemMemory = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "System Used Memory");
                if (s_SystemMemory.Valid && s_SystemMemory.LastValue > 0)
                {
                    process = string.Format(CultureInfo.InvariantCulture, "system used {0:0} MB", s_SystemMemory.LastValue / 1048576.0);
                }
            }
            catch (Exception)
            {
                // Not every platform tells.
            }

            return string.Format(CultureInfo.InvariantCulture, "managed {0:0} MB, Unity reserved {1:0} MB, {2}",
                GC.GetTotalMemory(false) / 1048576.0, UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1048576.0, process);
        }

        void WriteSummary()
        {
            var text = new StringBuilder();
            text.AppendLine("OpenSquare road and rail network audit (#1098)");
            text.AppendLine("Written " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " by build " + Core.BuildInfo.Version);
            text.AppendLine();
            if (MapSession.HasMap)
            {
                MapDefinition d = MapSession.Current.Definition;
                text.AppendLine(string.Format(CultureInfo.InvariantCulture, "Map: {0} ({1}), {2:0.#} x {3:0.#} km, grid {4} m, centre {5:0.#####},{6:0.#####}",
                    MapSession.Name, MapSession.Folder, d.Width / 1000f, d.Length / 1000f, d.CellSize, d.CentreLatitude, d.CentreLongitude));
            }

            text.AppendLine(string.Format(CultureInfo.InvariantCulture, "Time: {0:0.0} min since the audit began; the player has run {1:0.0} min",
                m_Total.Elapsed.TotalMinutes, Time.realtimeSinceStartup / 60f));
            text.AppendLine("Memory: " + Memory() + string.Format(CultureInfo.InvariantCulture, "; managed peak seen {0:0} MB", m_PeakManaged / 1048576.0));
            text.Append(m_Frames);
            text.Append(m_ImportTimes);
            text.AppendLine();
            text.AppendLine("Timings:");
            foreach ((string phase, double seconds) in m_Timings)
            {
                text.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,-28} {1,10:0.0} s", phase, seconds));
            }

            text.AppendLine();
            text.Append(m_Summary);
            text.AppendLine();
            text.AppendLine(string.Format(CultureInfo.InvariantCulture, "Findings: {0} (kind, info, warning, error, total)", m_Tally.Total));
            foreach ((string kind, int info, int warning, int error) in m_Tally.Rows())
            {
                text.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,-36} {1,8} {2,8} {3,8} {4,9}", kind, info, warning, error, info + warning + error));
            }

            text.AppendLine();
            if (m_JunctionText.Length > 0)
            {
                text.Append(m_JunctionText);
                text.AppendLine();
            }

            text.Append(m_Shots);
            try
            {
                Directory.CreateDirectory(m_Folder);
                File.WriteAllText(Path.Combine(m_Folder, "summary.txt"), text.ToString(), new UTF8Encoding(false));
                Debug.Log(LogPrefix + "summary written to " + Path.Combine(m_Folder, "summary.txt"));
            }
            catch (Exception e)
            {
                Debug.LogError(LogPrefix + "cannot write the summary: " + e.Message);
            }
        }
    }
}
