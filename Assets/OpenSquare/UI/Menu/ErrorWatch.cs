using System;
using System.IO;
using System.Threading.Tasks;
using OpenSquare.Core;
using OpenSquare.Core.Reports;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The game's one log handler (issue #1009), installed before the first
    /// scene:
    /// <list type="bullet">
    /// <item>writes first, in every log, which build runs on what:
    /// <c>OpenSquare &lt;version&gt; (&lt;commit&gt;, release|dev), Unity …, &lt;OS&gt;, &lt;GPU&gt;</c>
    /// (issue #1008);</item>
    /// <item>counts exceptions (<see cref="ErrorTally"/>): the same one's stack
    /// trace is written <see cref="ErrorTally.TracesKept"/> times, then only
    /// counted, so a system that throws every tick does not fill the log;</item>
    /// <item>at the first exception of a session, shows one notice that offers
    /// the report form (<see cref="ReportDialog"/>); not in batch mode or a
    /// scripted launch;</item>
    /// <item>logs exceptions of tasks nobody waited for, which .NET would
    /// otherwise drop;</item>
    /// <item>marks the session as running (<see cref="SessionMarker"/>), so the
    /// next start knows when this one did not end cleanly and the report form
    /// offers its log (<c>Player-prev.log</c>).</item>
    /// </list>
    /// </summary>
    public sealed class ErrorWatch : MonoBehaviour
    {
        static readonly ErrorTally s_Tally = new ErrorTally();
        static ILogHandler s_Inner;
        static Filter s_Filter;
        static volatile bool s_NoticeWanted;
        static ErrorWatch s_Instance;

        /// <summary>True when the last session of this player did not end cleanly (a crash, or the game was killed).</summary>
        public static bool LastSessionUnclean { get; private set; }

        /// <summary>Exceptions counted this session.</summary>
        public static int Exceptions => s_Tally.Total;

        /// <summary>The line written first in every log.</summary>
        public static string StartLine() =>
            $"OpenSquare {BuildInfo.Version} ({BuildInfo.Commit}, {(BuildInfo.IsRelease ? "release" : "dev")}), Unity {Application.unityVersion}, " +
            $"{SystemInfo.operatingSystem}, {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} MB)";

        static string MarkerFolder => Application.persistentDataPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            Debug.Log(StartLine());
            if (s_Filter != null)
            {
                return; // already watching (play mode entered again without a domain reload)
            }

            // The editor shares the persistent folder with players: only a player marks its sessions.
            if (!Application.isEditor)
            {
                LastSessionUnclean = SessionMarker.Begin(MarkerFolder);
                if (LastSessionUnclean)
                {
                    Debug.Log("OpenSquare: the last session did not end cleanly; its log is Player-prev.log.");
                }
            }

            s_Inner = Debug.unityLogger.logHandler;
            s_Filter = new Filter();
            Debug.unityLogger.logHandler = s_Filter;
            TaskScheduler.UnobservedTaskException += OnUnobservedTask;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
            Application.quitting += OnQuitting;

            var go = new GameObject("Error watch") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<ErrorWatch>();
        }

        static void OnQuitting()
        {
            if (!Application.isEditor)
            {
                SessionMarker.End(MarkerFolder);
            }

            TaskScheduler.UnobservedTaskException -= OnUnobservedTask;
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;
            Application.quitting -= OnQuitting;
            if (s_Filter != null && Debug.unityLogger.logHandler == s_Filter)
            {
                Debug.unityLogger.logHandler = s_Inner;
            }

            s_Filter = null;
        }

        static void OnUnobservedTask(object sender, UnobservedTaskExceptionEventArgs e)
        {
            e.SetObserved();
            Debug.LogException(e.Exception);
        }

        // Unity writes these itself; they are only counted, so the notice shows.
        static void OnUnhandled(object sender, UnhandledExceptionEventArgs e)
        {
            s_Tally.Count(ErrorTally.KeyOf(e.ExceptionObject as Exception));
            s_NoticeWanted = true;
        }

        /// <summary>Whether the notice may show: a person is playing, not a script or CI.</summary>
        static bool MayAsk => !Application.isBatchMode && !UserSettings.Fresh;

        void Update()
        {
            if (!s_NoticeWanted) return;
            s_NoticeWanted = false;
            if (MayAsk && s_Tally.TakeNotice())
            {
                ReportDialog.Notice();
            }
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }

        /// <summary>Passes everything to Unity's own handler, but exceptions only as <see cref="ErrorTally"/> says.</summary>
        sealed class Filter : ILogHandler
        {
            public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args) =>
                s_Inner.LogFormat(logType, context, format, args);

            public void LogException(Exception exception, UnityEngine.Object context)
            {
                ErrorTally.Verdict verdict;
                try
                {
                    verdict = s_Tally.Count(ErrorTally.KeyOf(exception));
                }
                catch (Exception)
                {
                    verdict = ErrorTally.Verdict.Write;
                }

                s_NoticeWanted = true;
                if (verdict == ErrorTally.Verdict.Hide)
                {
                    return;
                }

                s_Inner.LogException(exception, context);
                if (verdict == ErrorTally.Verdict.WriteThenHide)
                {
                    s_Inner.LogFormat(LogType.Warning, context, "{0}",
                        $"OpenSquare: {exception?.GetType().Name} has been thrown {ErrorTally.TracesKept} times from the same place; from now on it is counted, not written.");
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            // With domain reload off, the editor keeps statics between plays: put Unity's handler back first.
            if (s_Filter != null && Debug.unityLogger.logHandler == s_Filter && s_Inner != null)
            {
                Debug.unityLogger.logHandler = s_Inner;
            }

            s_Filter = null;
            s_Inner = null;
            s_NoticeWanted = false;
            s_Instance = null;
        }
    }
}
