using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using OpenSquare.Core;
using OpenSquare.Core.Licences;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Updates;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace OpenSquare.UI
{
    /// <summary>
    /// The main menu's corner beside the version line (issues #869, #863;
    /// docs/UPDATES.md): an arrow when a newer version is out, which opens a
    /// small card (the version, the first lines of its notes, and icon
    /// buttons: upgrade or open the release page, later, skip this version),
    /// and, once per version after half an hour of play, a heart that opens
    /// the Credits' Support tab.
    ///
    /// The check and the download run on a worker thread; this class only
    /// starts them and reads their results on later frames. All the rules
    /// live in <c>Core/Updates</c> and <see cref="SupportHint"/>, tested in
    /// .NET. Nothing here runs in a scripted or batch launch, in the editor,
    /// or (the check) in a development build.
    /// </summary>
    public static class UpdateNotice
    {
        enum Phase
        {
            Idle,
            Downloading,
            Ready,
            Failed,
        }

        static readonly object s_Lock = new object();
        static bool s_StartDone;
        static bool s_CheckStarted;
        static ReleaseInfo s_Fetched;
        static bool s_FetchDone;
        static Phase s_Phase;
        static string s_Detail;
        static string s_DownloadFile;
        static string s_ReadyVersion;
        static CancellationTokenSource s_Cancel;
        static string s_StartNotice;
        static string s_StartNoticeDetail;
        static bool s_SupportShown;

        /// <summary>The game's folder: the one that holds the executable and OpenSquare_Data.</summary>
        static string Install
        {
            get
            {
                string data = Application.dataPath;
                return string.IsNullOrEmpty(data) ? null : Path.GetDirectoryName(data.TrimEnd('/', '\\'));
            }
        }

        static PlayerPlatform Platform =>
            Application.isEditor ? PlayerPlatform.None
            : Application.platform == RuntimePlatform.WindowsPlayer ? PlayerPlatform.WindowsX64
            : Application.platform == RuntimePlatform.LinuxPlayer ? PlayerPlatform.LinuxX64
            : PlayerPlatform.None;

        /// <summary>A scripted, CI or batch launch: never a check, a download or an upgrade.</summary>
        static bool Scripted
        {
            get
            {
                if (UserSettings.Fresh || Application.isBatchMode) return true;
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i] != null && args[i].StartsWith("-os", StringComparison.OrdinalIgnoreCase)) return true;
                }

                return false;
            }
        }

        static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // ---------- at start ----------

        /// <summary>
        /// Called first by the menu, once per run: applies a pending upgrade
        /// (starts the helper and quits: true), or notes how the last one
        /// went, for the corner to say.
        /// </summary>
        public static bool AtStart()
        {
            if (s_StartDone) return false;
            s_StartDone = true;
            string install = Install;
            if (Scripted || Platform == PlayerPlatform.None || install == null) return false;
            SelfUpgrade.StartAction action;
            try
            {
                action = SelfUpgrade.AtStart(install, BuildInfo.Version);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"OpenSquare: could not read the upgrade folder ({e.Message})");
                return false;
            }

            switch (action.Kind)
            {
                case SelfUpgrade.StartKind.Apply:
                    if (StartHelper(action.Version))
                    {
                        Debug.Log($"OpenSquare: upgrading to {action.Version}; the helper replaces the game once it has closed");
                        GameFlow.Quit();
                        return true;
                    }

                    break;
                case SelfUpgrade.StartKind.Upgraded:
                    // TRANSLATORS: A text in the update notice. {0} is the version
                    s_StartNotice = Translations.T("Upgraded to version {0}.", action.Version);
                    // The helper deletes the work folder; if it has given up waiting, this does, a little later.
                    Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => SelfUpgrade.TidyAfterUpgrade(install));
                    break;
                case SelfUpgrade.StartKind.Failed:
                    s_StartNotice = Translations.T("The upgrade did not finish, so this version stays.");
                    s_StartNoticeDetail = action.Reason;
                    Debug.LogWarning($"OpenSquare: the upgrade did not finish: {action.Reason}");
                    break;
                case SelfUpgrade.StartKind.Stuck:
                    s_StartNotice = Translations.T("An upgrade stopped half-way. The previous version's files are in the OpenSquare-upgrade folder in the game's folder.");
                    s_StartNoticeDetail = action.Reason;
                    Debug.LogWarning($"OpenSquare: an upgrade stopped half-way: {action.Reason}");
                    break;
            }

            return false;
        }

        /// <summary>Starts the helper that replaces the game once this process has closed; false (and logged) when it cannot.</summary>
        static bool StartHelper(string version)
        {
            try
            {
                SelfUpgrade.HelperLaunch launch = SelfUpgrade.Helper(Platform, Install, Process.GetCurrentProcess().Id, version);
                if (launch == null) return false;
                var start = new ProcessStartInfo(launch.FileName, launch.Arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    // Not inside the game's folder, whose files it moves.
                    WorkingDirectory = Path.GetTempPath(),
                };
                foreach (var pair in launch.Environment) start.EnvironmentVariables[pair.Key] = pair.Value;
                Process.Start(start)?.Dispose();
                return true;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is IOException)
            {
                Debug.LogWarning($"OpenSquare: could not start the upgrade helper ({e.Message})");
                lock (s_Lock)
                {
                    s_Phase = Phase.Failed;
                    s_Detail = e.Message;
                }

                return false;
            }
        }

        // ---------- the check ----------

        /// <summary>Asks for the latest release in the background, if the rules allow (at most once a day; release builds; not turned off).</summary>
        public static void CheckInBackground()
        {
            if (s_CheckStarted) return;
            UserSettings settings = UserSettings.Current;
            if (!UpdatePolicy.ShouldCheck(settings.CheckForUpdates, BuildInfo.IsRelease, Scripted, settings.UpdateLastCheckUnix, Now)) return;
            s_CheckStarted = true;
            string server = settings.UpdateServer;
            string temp = Application.temporaryCachePath;
            Task.Run(() =>
            {
                ReleaseInfo info = null;
                try
                {
                    info = UpdateCheck.Fetch(SystemHttp.Shared, server, temp, CancellationToken.None, out string why);
                    if (info == null) Debug.Log($"OpenSquare: no update information ({why})");
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"OpenSquare: the update check failed ({e.Message})");
                }

                lock (s_Lock)
                {
                    s_Fetched = info;
                    s_FetchDone = true;
                }
            });
        }

        /// <summary>On the main thread: a finished check's answer goes into the settings, so the next launches need not ask.</summary>
        static void TakeCheck()
        {
            ReleaseInfo info;
            lock (s_Lock)
            {
                if (!s_FetchDone) return;
                s_FetchDone = false;
                info = s_Fetched;
            }

            if (info == null) return;
            UserSettings settings = UserSettings.Current;
            settings.UpdateLastCheckUnix = Now;
            settings.UpdateLatestVersion = info.Version.Text;
            settings.UpdateLatestNotes = ReleaseInfo.Plain(ReleaseInfo.FirstLines(info.Notes, 6), UserSettings.MaxCachedNotes, singleLine: false);
            settings.UpdateLatestPage = info.PageUrl ?? string.Empty;
            settings.Save();
        }

        // ---------- the corner ----------

        /// <summary>The row beside the version line: the update arrow and card, the support heart, and any notice from the start.</summary>
        public static VisualElement Build(Action openSupport)
        {
            var column = Ui.Box("os-col");
            var row = Ui.Box("os-row");
            var card = Ui.Box("os-col", "os-card");
            card.SetShown(false);
            Label notice = Ui.Raw(s_StartNotice ?? string.Empty, "os-note", "os-wrap");
            notice.tooltip = s_StartNoticeDetail ?? string.Empty;
            notice.SetShown(!string.IsNullOrEmpty(s_StartNotice));

            Button arrow = GlyphButton("arrow-big-up", () => card.SetShown(card.ClassListContains("os-hidden")));
            arrow.SetShown(false);
            row.Add(arrow);
            row.Add(BuildSupport(openSupport));
            column.With(notice, row, card);

            string shownFor = null;
            Phase shownPhase = Phase.Idle;
            column.schedule.Execute(() =>
            {
                TakeCheck();
                UserSettings settings = UserSettings.Current;
                Phase phase;
                lock (s_Lock) phase = s_Phase;
                bool show = phase != Phase.Idle || UpdatePolicy.ShouldShow(settings.UpdateLatestVersion, BuildInfo.Version,
                    settings.UpdateSkippedVersion, settings.UpdateRemindAfterUnix, Now);
                arrow.SetShown(show);
                if (!show) card.SetShown(false);
                // TRANSLATORS: A tooltip in the update notice. {0} is the update latest version
                arrow.tooltip = Translations.T("Version {0} is out", settings.UpdateLatestVersion);
                if (phase == Phase.Downloading)
                {
                    FillProgress(card);
                    shownPhase = phase; // so a stopped download draws the card again
                }
                else if (shownFor != settings.UpdateLatestVersion || shownPhase != phase)
                {
                    shownFor = settings.UpdateLatestVersion;
                    shownPhase = phase;
                    FillCard(card);
                }
            }).Every(500);
            return column;
        }

        static Label s_Progress;

        static void FillCard(VisualElement card)
        {
            card.Clear();
            s_Progress = null;
            UserSettings settings = UserSettings.Current;
            Phase phase;
            string detail, ready;
            lock (s_Lock)
            {
                phase = s_Phase;
                detail = s_Detail;
                ready = s_ReadyVersion;
            }

            string version = settings.UpdateLatestVersion;
            card.Add(Ui.Raw("OpenSquare " + (phase == Phase.Ready ? ready : version), "os-h3")); // i18n-ignore: the name and a version
            var buttons = Ui.Box("os-row");
            switch (phase)
            {
                case Phase.Ready:
                    card.Add(Ui.Text("Downloaded and checked. It replaces this version when the game next starts.", "os-note", "os-wrap"));
                    buttons.Add(GlyphButton("refresh-ccw", RestartNow, Translations.T("Restart now and upgrade")));
                    buttons.Add(Ui.IconButton(IconKind.Remove, "Cancel the upgrade", CancelUpgrade));
                    break;
                case Phase.Failed:
                    Label failed = Ui.Text("The upgrade was refused, and nothing was changed.", "os-error", "os-wrap");
                    failed.tooltip = detail ?? string.Empty;
                    card.Add(failed);
                    if (!string.IsNullOrEmpty(detail)) card.Add(Ui.Raw(detail, "os-note", "os-wrap"));
                    buttons.Add(Ui.IconButton(IconKind.Link, "Open the release page", OpenPage));
                    // TRANSLATORS: A button label in the update notice, beside the restore icon. Short text: keep the translation short too
                    buttons.Add(Ui.IconButton(IconKind.Restore, "Try again", Upgrade));
                    break;
                default:
                    if (!string.IsNullOrEmpty(settings.UpdateLatestNotes)) card.Add(Ui.Raw(settings.UpdateLatestNotes, "os-note", "os-wrap"));
                    UpgradeRoute route = SelfUpgrade.Route(Platform, BuildInfo.IsRelease, Install, Environment.GetEnvironmentVariable);
                    if (route == UpgradeRoute.InGame)
                    {
                        Button upgrade = GlyphButton("arrow-big-up", Upgrade, Translations.T("Upgrade: download and check it now, install it at the next start"));
                        buttons.Add(upgrade);
                    }
                    else
                    {
                        // Every refusal gives its reason: why this copy only links to the download.
                        Button page = Ui.IconButton(IconKind.Link, null, OpenPage);
                        page.tooltip = Translations.T("Open the release page") + "\n" + RouteReason(route);
                        buttons.Add(page);
                    }

                    buttons.Add(Ui.IconButton(IconKind.Clock, "Later: ask again in a week", Later));
                    buttons.Add(Ui.IconButton(IconKind.Ban, "Skip this version", Skip));
                    break;
            }

            card.Add(buttons);
        }

        static void FillProgress(VisualElement card)
        {
            if (s_Progress == null || s_Progress.parent != card)
            {
                card.Clear();
                // TRANSLATORS: A label in the update notice (element os-h3). Short text: keep the translation short too
                card.Add(Ui.Text("Downloading", "os-h3"));
                s_Progress = Ui.Raw(string.Empty, "os-note");
                card.Add(s_Progress);
                card.Add(Ui.Box("os-row").With(Ui.IconButton(IconKind.Close, "Stop the download", CancelDownload)));
            }

            string file;
            lock (s_Lock) file = s_DownloadFile;
            long bytes = 0;
            try
            {
                if (file != null && File.Exists(file)) bytes = new FileInfo(file).Length;
            }
            catch (IOException)
            {
            }

            // TRANSLATORS: A label in the update notice. {0} is a value
            s_Progress.text = Translations.T("{0} MB so far", (bytes / (1024 * 1024)).ToString(System.Globalization.CultureInfo.CurrentCulture));
        }

        static string RouteReason(UpgradeRoute route)
        {
            switch (route)
            {
                case UpgradeRoute.Store: return Translations.T("This copy came from a store or the itch.io app: upgrade it there.");
                case UpgradeRoute.PackageManager: return Translations.T("This copy came from Flatpak, Snap, an AppImage or a system package: upgrade it there.");
                case UpgradeRoute.NotWritable: return Translations.T("The game's folder cannot be written to, so the game cannot replace itself.");
                case UpgradeRoute.DevBuild: return Translations.T("Development builds do not upgrade themselves.");
                default: return Translations.T("The game upgrades itself only on Windows and Linux.");
            }
        }

        static Button GlyphButton(string glyph, Action clicked, string tooltip = null)
        {
            Button button = Ui.IconButton(IconKind.None, null, clicked);
            button.Clear();
            button.Add(new Icon(glyph));
            if (tooltip != null) button.tooltip = tooltip;
            return button;
        }

        // ---------- the card's actions ----------

        static void OpenPage()
        {
            string page = UserSettings.Current.UpdateLatestPage;
            // The page the answer gave (same host, https) or the project's releases.
            Application.OpenURL(string.IsNullOrEmpty(page) ? BuildInfo.ProjectUrl + "/releases" : page);
        }

        static void Later()
        {
            UserSettings settings = UserSettings.Current;
            settings.UpdateRemindAfterUnix = UpdatePolicy.RemindAfter(Now);
            settings.Save();
        }

        static void Skip()
        {
            UserSettings settings = UserSettings.Current;
            settings.UpdateSkippedVersion = settings.UpdateLatestVersion;
            settings.Save();
        }

        /// <summary>Asks the release server again (for the notes' checksums), then downloads, checks and unpacks, all on a worker thread.</summary>
        static void Upgrade()
        {
            string install = Install;
            PlayerPlatform platform = Platform;
            UserSettings settings = UserSettings.Current;
            string server = settings.UpdateServer;
            string downloads = settings.UpdateDownloads;
            string temp = Application.temporaryCachePath;
            bool linux = platform == PlayerPlatform.LinuxX64;
            var cancel = new CancellationTokenSource();
            lock (s_Lock)
            {
                if (s_Phase == Phase.Downloading) return;
                s_Phase = Phase.Downloading;
                s_Detail = null;
                s_DownloadFile = null;
                s_Cancel = cancel;
            }

            Task.Run(() =>
            {
                Phase result = Phase.Failed;
                string detail = null;
                string version = null;
                try
                {
                    ReleaseInfo release = UpdateCheck.Fetch(SystemHttp.Shared, server, temp, cancel.Token, out string why);
                    if (release == null) throw new UpgradeRefused("the release server did not answer: " + why);
                    if (!ReleaseVersion.IsNewer(release.Version.Text, BuildInfo.Version)) throw new UpgradeRefused("the release server offers no newer version");
                    SelfUpgrade.Pending pending = SelfUpgrade.Prepare(SystemHttp.Shared, release, downloads, platform, install, cancel.Token,
                        file => { lock (s_Lock) s_DownloadFile = file; },
                        linux ? (Action<string>)MarkExecutable : null);
                    version = pending.Version;
                    result = Phase.Ready;
                }
                catch (OperationCanceledException)
                {
                    result = Phase.Idle;
                }
                catch (UpgradeRefused e)
                {
                    detail = e.Message;
                }
                catch (Exception e)
                {
                    detail = e.Message;
                }

                if (detail != null) Debug.LogWarning($"OpenSquare: upgrade refused: {detail}");
                lock (s_Lock)
                {
                    s_Phase = result;
                    s_Detail = detail;
                    s_ReadyVersion = version;
                    s_DownloadFile = null;
                }
            });
        }

        static void CancelDownload()
        {
            lock (s_Lock) s_Cancel?.Cancel();
        }

        static void CancelUpgrade()
        {
            SelfUpgrade.Cancel(Install);
            lock (s_Lock) s_Phase = Phase.Idle;
        }

        static void RestartNow()
        {
            string version;
            lock (s_Lock) version = s_ReadyVersion;
            SelfUpgrade.Pending pending = SelfUpgrade.ReadPending(Install);
            if (pending == null || pending.Version != version) return;
            // The helper is started here, so the next start does not have to; the pending marker counts it as one try.
            pending.Attempts++;
            try
            {
                File.WriteAllText(Path.Combine(SelfUpgrade.StageOf(Install), SelfUpgrade.PendingFile), pending.Format());
            }
            catch (IOException)
            {
                return;
            }

            if (StartHelper(version)) GameFlow.Quit();
        }

        [DllImport("libc", EntryPoint = "chmod", SetLastError = true)]
        static extern int Chmod(string path, uint mode);

        /// <summary>The Linux player's executable bit, as the tar gave it (rwxr-xr-x).</summary>
        static void MarkExecutable(string path)
        {
            try
            {
                Chmod(path, 0x1ED); // 0755
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
            }
        }

        // ---------- the support heart (#863) ----------

        /// <summary>
        /// The heart: shown on the menu once per version after
        /// <see cref="SupportHint.MinutesBeforeHint"/> minutes of play, never
        /// during play. Its "x" hides it; a click opens the Support tab.
        /// </summary>
        static VisualElement BuildSupport(Action openSupport)
        {
            UserSettings settings = UserSettings.Current;
            if (!s_SupportShown && !Scripted && SupportHint.ShouldShow(settings.PlayMinutes, settings.SupportHintVersion, BuildInfo.Version))
            {
                // Shown once for this version: marked now, and kept for the rest of this run's menu visits.
                s_SupportShown = true;
                settings.SupportHintVersion = BuildInfo.Version;
                settings.Save();
            }

            var box = Ui.Box("os-row");
            box.SetShown(s_SupportShown);
            if (!s_SupportShown) return box;
            Button heart = GlyphButton("hand-heart", () =>
            {
                s_SupportShown = false;
                box.SetShown(false);
                openSupport?.Invoke();
            }, Translations.T("Enjoying OpenSquare? Support it.") + "\n" + Translations.T("Free, and it stays free."));
            // TRANSLATORS: A button label in the update notice, beside the close icon. Short text: keep the translation short too
            Button close = Ui.IconButton(IconKind.Close, "Hide", () =>
            {
                s_SupportShown = false;
                box.SetShown(false);
            }, "os-small");
            return box.With(heart, close);
        }
    }
}
