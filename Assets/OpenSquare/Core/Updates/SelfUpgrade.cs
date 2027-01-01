using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Core.Updates
{
    /// <summary>Whether this copy can upgrade itself, or why the notice only links to the download (issue #869).</summary>
    public enum UpgradeRoute
    {
        /// <summary>Download, check and replace from inside the game.</summary>
        InGame,

        /// <summary>No player is built for this system (macOS today), or this is the editor.</summary>
        NoPlayer,

        /// <summary>A development build: it never upgrades itself.</summary>
        DevBuild,

        /// <summary>Installed by the itch.io app, Steam or another store: that app upgrades it.</summary>
        Store,

        /// <summary>Installed by Flatpak, Snap, an AppImage or a system package: that upgrades it.</summary>
        PackageManager,

        /// <summary>The game's folder cannot be written (Program Files, a read-only disk).</summary>
        NotWritable,
    }

    /// <summary>
    /// The self-upgrade (issue #869; docs/UPDATES.md): download the release's
    /// archive, check its SHA-256, unpack it beside the game, and replace the
    /// player through a small helper when the game next starts (or at once,
    /// if the player asks).
    ///
    /// <para>Everything downloaded is hostile until checked. The archive's
    /// SHA-256 must equal both the release's checksum file (from the download
    /// host) and the release notes' line for it (from the release server), so
    /// one server alone cannot change the player, and the archive must be
    /// signed for this version and system with a key the game holds
    /// (<see cref="ReleaseSigning"/>, issue #2050), so both servers together
    /// cannot either; then the archive is
    /// unpacked by <see cref="PlayerArchive"/>, which refuses any name or
    /// entry it does not expect. No downloaded byte is run before these
    /// checks pass, and nothing downloaded is ever run but the new player
    /// itself, by the helper. The helper is the running game's own text, not
    /// downloaded.</para>
    ///
    /// <para>The work folder is <see cref="PlayerArchive.StageFolderName"/>
    /// inside the game's folder, so every move is a rename on one disk and
    /// only that folder needs to be writable. In it: <c>download/</c>,
    /// <c>new/</c> (the unpacked player), <c>pending.txt</c> (ready),
    /// <c>old/</c> (the previous files, kept until the new version has
    /// started), <c>swapped.txt</c>, <c>started.txt</c> and
    /// <c>failed.txt</c>.</para>
    ///
    /// Unity-free; the menu (UI/Menu/UpdateNotice.cs) runs it on a worker
    /// thread and starts the helper.
    /// </summary>
    public static class SelfUpgrade
    {
        public const string PendingFile = "pending.txt";
        public const string SwappedFile = "swapped.txt";
        public const string StartedFile = "started.txt";
        public const string FailedFile = "failed.txt";
        public const string NewFolder = "new";
        public const string OldFolder = "old";
        public const string DownloadFolder = "download";

        /// <summary>How long the checksum file may take; the archive's limit is <see cref="ArchiveTimeoutSeconds"/>.</summary>
        public const int SumsTimeoutSeconds = 30;

        public const int ArchiveTimeoutSeconds = 4 * 60 * 60;

        /// <summary>How many times a start may try the same upgrade before it gives up and says so.</summary>
        public const int MaxAttempts = 2;

        public static string StageOf(string install) => Path.Combine(install, PlayerArchive.StageFolderName);

        // ---------- may it? ----------

        /// <summary>
        /// Whether the copy in <paramref name="install"/> may upgrade itself.
        /// <paramref name="environment"/> reads an environment variable (the
        /// tests give their own); <paramref name="probeWrite"/> false skips the
        /// test write (tests of the other rules).
        /// </summary>
        public static UpgradeRoute Route(PlayerPlatform platform, bool releaseBuild, string install, Func<string, string> environment, bool probeWrite = true)
        {
            if (platform == PlayerPlatform.None || string.IsNullOrEmpty(install)) return UpgradeRoute.NoPlayer;
            if (!releaseBuild) return UpgradeRoute.DevBuild;
            environment ??= _ => null;
            if (!string.IsNullOrEmpty(environment("FLATPAK_ID")) || !string.IsNullOrEmpty(environment("SNAP")) || !string.IsNullOrEmpty(environment("APPIMAGE")))
            {
                return UpgradeRoute.PackageManager;
            }

            if (!string.IsNullOrEmpty(environment("SteamAppId")) || !string.IsNullOrEmpty(environment("SteamGameId"))) return UpgradeRoute.Store;
            try
            {
                // The itch.io app keeps its receipt in .itch beside the game; Steam leaves steam_appid.txt.
                if (Directory.Exists(Path.Combine(install, ".itch")) || File.Exists(Path.Combine(install, "steam_appid.txt"))) return UpgradeRoute.Store;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                return UpgradeRoute.NotWritable;
            }

            string normal = install.Replace('\\', '/');
            if (platform == PlayerPlatform.LinuxX64 && (normal.StartsWith("/usr/", StringComparison.Ordinal) || normal.StartsWith("/nix/", StringComparison.Ordinal)))
            {
                return UpgradeRoute.PackageManager;
            }

            // The helper gets paths through its environment, but a quote in one is never worth the risk.
            if (install.IndexOf('"') >= 0 || install.IndexOf('\n') >= 0) return UpgradeRoute.NotWritable;
            if (probeWrite && !CanWrite(install)) return UpgradeRoute.NotWritable;
            return UpgradeRoute.InGame;
        }

        static bool CanWrite(string install)
        {
            string stage = StageOf(install);
            bool made = !Directory.Exists(stage);
            string probe = Path.Combine(stage, "probe-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(stage);
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                if (made) Directory.Delete(stage);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException)
            {
                return false;
            }
        }

        // ---------- the pending upgrade ----------

        /// <summary>What <c>pending.txt</c> holds: a checked, unpacked player ready to replace this one.</summary>
        public sealed class Pending
        {
            public string Version;
            public PlayerPlatform Platform;
            public string Sha256;
            public int Attempts;

            public string Format() =>
                "version=" + Version + "\nplatform=" + (Platform == PlayerPlatform.WindowsX64 ? "windows-x64" : "linux-x64") +
                "\nsha256=" + Sha256 + "\nattempts=" + Attempts.ToString(CultureInfo.InvariantCulture) + "\n";

            /// <summary>The marker, or null when it is anything but what <see cref="Format"/> writes.</summary>
            public static Pending Parse(string text)
            {
                if (string.IsNullOrEmpty(text) || text.Length > 1024) return null;
                var p = new Pending { Attempts = -1 };
                foreach (string raw in text.Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) return null;
                    string value = line.Substring(eq + 1);
                    switch (line.Substring(0, eq))
                    {
                        case "version": p.Version = ReleaseVersion.Parse(value)?.Text; break;
                        case "platform": p.Platform = value == "windows-x64" ? PlayerPlatform.WindowsX64 : value == "linux-x64" ? PlayerPlatform.LinuxX64 : PlayerPlatform.None; break;
                        case "sha256": p.Sha256 = IsHex64(value) ? value : null; break;
                        case "attempts": p.Attempts = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1; break;
                        default: return null;
                    }
                }

                return p.Version != null && p.Platform != PlayerPlatform.None && p.Sha256 != null && p.Attempts >= 0 ? p : null;
            }
        }

        static bool IsHex64(string s)
        {
            if (s == null || s.Length != 64) return false;
            foreach (char ch in s)
            {
                if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f'))) return false;
            }

            return true;
        }

        /// <summary>The pending upgrade in <paramref name="install"/>, or null.</summary>
        public static Pending ReadPending(string install) => Pending.Parse(ReadSmall(Path.Combine(StageOf(install), PendingFile)));

        static string ReadSmall(string path)
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 4096) return null;
                return File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        // ---------- download, check, unpack ----------

        /// <summary>
        /// Downloads <paramref name="release"/>'s player for
        /// <paramref name="platform"/>, checks it and unpacks it into the work
        /// folder, then writes <c>pending.txt</c>. <paramref name="downloading"/>
        /// is told the archive's file before its transfer starts, so the menu
        /// can show its size growing. Throws <see cref="UpgradeRefused"/> (or
        /// OperationCanceledException) and leaves no download, no unpacked
        /// files and no marker when anything fails. <paramref name="keys"/>
        /// are the public keys a release may be signed with; null is the
        /// game's own (<see cref="ReleaseSigning.Keys"/>), the tests give theirs.
        /// </summary>
        public static Pending Prepare(IHttpTransport http, ReleaseInfo release, string downloads, PlayerPlatform platform, string install,
            CancellationToken cancel, Action<string> downloading = null, Action<string> markExecutable = null,
            IReadOnlyList<string> keys = null)
        {
            if (release?.Version == null) throw new UpgradeRefused("no release to download");
            string archiveName = ReleaseFiles.ArchiveName(release.Version.Text, platform);
            if (archiveName == null) throw new UpgradeRefused("no player is built for this system");
            string stage = StageOf(install);
            if (Directory.Exists(Path.Combine(stage, OldFolder))) throw new UpgradeRefused("an earlier upgrade is not finished; start the game again first");
            PlayerArchive.DeleteFolder(stage); // a download left half-way, or an older pending upgrade
            string download = Path.Combine(stage, DownloadFolder);
            Directory.CreateDirectory(download);
            bool done = false;
            try
            {
                // 1. The checksum file, small and strict.
                string sumsName = ReleaseFiles.SumsName(release.Version.Text);
                string sumsPath = Path.Combine(download, sumsName);
                Get(http, ReleaseFiles.Url(downloads, release.Version, sumsName), sumsPath, SumsTimeoutSeconds, ReleaseFiles.MaxSumsBytes, cancel);
                Dictionary<string, string> sums = ReleaseFiles.ParseSums(File.ReadAllText(sumsPath, Encoding.UTF8), out string why);
                if (sums == null) throw new UpgradeRefused(why);
                string expected = ReleaseFiles.ExpectedDigest(archiveName, sums, release.NoteDigests, out why);
                if (expected == null) throw new UpgradeRefused(why);

                // 2. The signature over the version, the system and that SHA-256, before the large download.
                string signatureName = ReleaseSigning.SignatureName(archiveName);
                string signaturePath = Path.Combine(download, signatureName);
                Get(http, ReleaseFiles.Url(downloads, release.Version, signatureName), signaturePath, SumsTimeoutSeconds, ReleaseSigning.MaxBytes, cancel);
                if (!ReleaseSigning.Verify(File.ReadAllText(signaturePath, Encoding.UTF8), release.Version.Text, platform, expected, keys ?? ReleaseSigning.Keys, out why))
                {
                    throw new UpgradeRefused(why);
                }

                // 3. The archive, then its SHA-256 before anything else reads it.
                string archive = Path.Combine(download, archiveName);
                downloading?.Invoke(archive);
                Get(http, ReleaseFiles.Url(downloads, release.Version, archiveName), archive, ArchiveTimeoutSeconds, ReleaseFiles.MaxArchiveBytes, cancel);
                string actual = Sha256Of(archive, cancel);
                if (actual != expected) throw new UpgradeRefused("the download does not match its SHA-256 (" + actual.Substring(0, 12) + "…, expected " + expected.Substring(0, 12) + "…)");

                // 4. Unpacked by the careful reader, into new/.
                PlayerArchive.Extract(archive, platform, release.Version.Text, Path.Combine(stage, NewFolder), cancel, markExecutable);
                PlayerArchive.DeleteFolder(download);

                var pending = new Pending { Version = release.Version.Text, Platform = platform, Sha256 = expected, Attempts = 0 };
                File.WriteAllText(Path.Combine(stage, PendingFile), pending.Format(), new UTF8Encoding(false));
                done = true;
                return pending;
            }
            catch (Exception e) when (!(e is UpgradeRefused) && !(e is OperationCanceledException) && (e is IOException || e is UnauthorizedAccessException))
            {
                throw new UpgradeRefused(e.Message, e);
            }
            finally
            {
                if (!done) PlayerArchive.DeleteFolder(stage);
            }
        }

        static void Get(IHttpTransport http, string url, string path, int timeoutSeconds, long maxBytes, CancellationToken cancel)
        {
            HttpAnswer answer = http.Send(url, null, path, timeoutSeconds, maxBytes, cancel);
            if (answer.TooLarge) throw new UpgradeRefused(Path.GetFileName(path) + " is larger than allowed");
            if (!answer.Transferred || answer.Status != 200) throw new UpgradeRefused(Path.GetFileName(path) + ": the server answered " + answer.Status + (string.IsNullOrEmpty(answer.Detail) ? string.Empty : " (" + ReleaseInfo.Plain(answer.Detail, 200, true) + ")"));
            if (!File.Exists(path)) throw new UpgradeRefused(Path.GetFileName(path) + " did not arrive");
            if (new FileInfo(path).Length > maxBytes) throw new UpgradeRefused(Path.GetFileName(path) + " is larger than allowed");
        }

        /// <summary>The file's SHA-256 as lowercase hex.</summary>
        public static string Sha256Of(string path, CancellationToken cancel)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream file = File.OpenRead(path))
            {
                var buffer = new byte[1 << 20];
                int n;
                while ((n = file.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer, 0, n, null, 0);
                }

                sha.TransformFinalBlock(buffer, 0, 0);
                var sb = new StringBuilder(64);
                foreach (byte b in sha.Hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        /// <summary>Gives up a pending upgrade: deletes the work folder, unless a swap left old files in it.</summary>
        public static void Cancel(string install)
        {
            string stage = StageOf(install);
            if (HasFiles(Path.Combine(stage, OldFolder))) return;
            PlayerArchive.DeleteFolder(stage);
        }

        static bool HasFiles(string folder)
        {
            try
            {
                return Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length > 0;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return true;
            }
        }

        // ---------- at start ----------

        public enum StartKind
        {
            /// <summary>Nothing to do.</summary>
            None,

            /// <summary>A checked player is waiting: start the helper and quit (<see cref="StartAction.Pending"/>).</summary>
            Apply,

            /// <summary>This start is the new version's first: it has told the helper so, and the old files go.</summary>
            Upgraded,

            /// <summary>The helper put the old version back, or gave up: <see cref="StartAction.Reason"/> says why.</summary>
            Failed,

            /// <summary>Old files are left in the work folder and could not be put back: say where they are.</summary>
            Stuck,
        }

        public struct StartAction
        {
            public StartKind Kind;
            public Pending Pending;
            public string Version;
            public string Reason;
        }

        /// <summary>
        /// What a start of the game in <paramref name="install"/> does about
        /// an upgrade (called once, before the menu, never in a scripted
        /// launch). Tidies as it goes: leftovers of a cancelled download are
        /// deleted, a pending upgrade that is no longer newer is dropped, and
        /// <c>attempts</c> is counted up before an <see cref="StartKind.Apply"/>,
        /// so a helper that keeps failing cannot make the game restart forever.
        /// </summary>
        public static StartAction AtStart(string install, string currentVersion)
        {
            string stage = StageOf(install);
            if (!Directory.Exists(stage)) return new StartAction { Kind = StartKind.None };

            string swapped = ReleaseVersion.Parse((ReadSmall(Path.Combine(stage, SwappedFile)) ?? string.Empty).Trim())?.Text;
            if (swapped != null && swapped == currentVersion)
            {
                // Tell the waiting helper the new version runs; it deletes the work folder (or the next start does).
                try
                {
                    File.WriteAllText(Path.Combine(stage, StartedFile), currentVersion, new UTF8Encoding(false));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                }

                return new StartAction { Kind = StartKind.Upgraded, Version = currentVersion };
            }

            string failed = ReadSmall(Path.Combine(stage, FailedFile));
            if (failed != null)
            {
                string reason = ReleaseInfo.Plain(failed, 300, singleLine: true);
                if (HasFiles(Path.Combine(stage, OldFolder))) return new StartAction { Kind = StartKind.Stuck, Reason = reason };
                PlayerArchive.DeleteFolder(stage);
                return new StartAction { Kind = StartKind.Failed, Reason = reason };
            }

            if (HasFiles(Path.Combine(stage, OldFolder)))
            {
                // A swap that never finished (the machine went off): never delete what may be the only copy.
                return new StartAction { Kind = StartKind.Stuck, Reason = "an upgrade stopped half-way" };
            }

            Pending pending = Pending.Parse(ReadSmall(Path.Combine(stage, PendingFile)));
            if (pending == null || !ReleaseVersion.IsNewer(pending.Version, currentVersion))
            {
                Cancel(install); // a download left half-way, or one this version has caught up with
                return new StartAction { Kind = StartKind.None };
            }

            if (pending.Attempts >= MaxAttempts)
            {
                Cancel(install);
                return new StartAction { Kind = StartKind.Failed, Version = pending.Version, Reason = "the upgrade did not finish after " + MaxAttempts + " tries" };
            }

            if (!File.Exists(Path.Combine(stage, NewFolder, ReleaseFiles.ExecutableName(pending.Platform))))
            {
                Cancel(install);
                return new StartAction { Kind = StartKind.Failed, Version = pending.Version, Reason = "the unpacked player is gone" };
            }

            pending.Attempts++;
            try
            {
                File.WriteAllText(Path.Combine(stage, PendingFile), pending.Format(), new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return new StartAction { Kind = StartKind.None };
            }

            return new StartAction { Kind = StartKind.Apply, Pending = pending, Version = pending.Version };
        }

        /// <summary>After an upgrade has started: deletes the work folder if the helper has not (it may have timed out).</summary>
        public static void TidyAfterUpgrade(string install)
        {
            string stage = StageOf(install);
            if (File.Exists(Path.Combine(stage, StartedFile))) PlayerArchive.DeleteFolder(stage);
        }

        // ---------- the helper ----------

        /// <summary>How to start the helper: the program, its arguments, and the environment that carries every path.</summary>
        public sealed class HelperLaunch
        {
            public string FileName;
            public string Arguments;
            public readonly Dictionary<string, string> Environment = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        /// <summary>
        /// The helper for <paramref name="platform"/>: PowerShell on Windows
        /// (its script given as <c>-EncodedCommand</c>), <c>/bin/sh</c> on
        /// Linux (its script in an environment variable). Paths and numbers
        /// travel only in environment variables, so no quoting of a path can
        /// go wrong. It waits for the game (process <paramref name="gamePid"/>)
        /// to close, moves the game's files into <c>old/</c> and the new ones
        /// in, starts the new player, and waits up to three minutes for it to
        /// write <c>started.txt</c>; if the new player closes first, or a move
        /// fails, it moves everything back, writes <c>failed.txt</c> and starts
        /// the old one.
        /// </summary>
        public static HelperLaunch Helper(PlayerPlatform platform, string install, int gamePid, string version)
        {
            var launch = new HelperLaunch();
            launch.Environment["OS_UPGRADE_INSTALL"] = install;
            launch.Environment["OS_UPGRADE_STAGE"] = StageOf(install);
            launch.Environment["OS_UPGRADE_EXE"] = ReleaseFiles.ExecutableName(platform);
            launch.Environment["OS_UPGRADE_PID"] = gamePid.ToString(CultureInfo.InvariantCulture);
            launch.Environment["OS_UPGRADE_VERSION"] = ReleaseVersion.Parse(version)?.Text ?? "0.0.0";
            if (platform == PlayerPlatform.WindowsX64)
            {
                launch.FileName = "powershell.exe";
                launch.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " +
                    Convert.ToBase64String(Encoding.Unicode.GetBytes(WindowsScript));
            }
            else if (platform == PlayerPlatform.LinuxX64)
            {
                launch.FileName = "/bin/sh";
                launch.Environment["OS_UPGRADE_SCRIPT"] = LinuxScript;
                launch.Arguments = "-c \"eval \\\"$OS_UPGRADE_SCRIPT\\\"\"";
            }
            else
            {
                return null;
            }

            return launch;
        }

        /// <summary>The Windows helper (Windows PowerShell 5.1, which every Windows 10 and 11 has).</summary>
        public const string WindowsScript = @"
$ErrorActionPreference = 'Stop'
$install = $env:OS_UPGRADE_INSTALL
$stage = $env:OS_UPGRADE_STAGE
$exe = $env:OS_UPGRADE_EXE
$old = Join-Path $stage 'old'
$new = Join-Path $stage 'new'
$broken = Join-Path $stage 'broken'
# Never act on anything but the game's own work folder.
if (-not $install -or -not $exe -or $stage -ne (Join-Path $install 'OpenSquare-upgrade')) { exit 2 }
function Write-Note([string]$name, [string]$text) {
  [System.IO.File]::WriteAllText((Join-Path $stage $name), $text)
}
function Move-Children([string]$from, [string]$to) {
  New-Item -ItemType Directory -Force -Path $to | Out-Null
  Get-ChildItem -LiteralPath $from -Force | Where-Object { $_.Name -ne 'OpenSquare-upgrade' } | ForEach-Object {
    Move-Item -LiteralPath $_.FullName -Destination $to
  }
}
function Restore-Old {
  try { Move-Children $install $broken } catch { }
  Move-Children $old $install
}
function Start-Game {
  Start-Process -FilePath (Join-Path $install $exe) -WorkingDirectory $install -PassThru
}
try {
  $game = Get-Process -Id ([int]$env:OS_UPGRADE_PID) -ErrorAction SilentlyContinue
  if ($game -and -not $game.WaitForExit(60000)) { Write-Note 'failed.txt' 'the game did not close'; exit 1 }
  # The crash handler and anything else run from the game's folder close with it; wait for them too.
  $prefix = $install.TrimEnd('\') + '\'
  for ($i = 0; $i -lt 30; $i++) {
    $left = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase) })
    if ($left.Count -eq 0) { break }
    Start-Sleep -Seconds 1
  }
  if (-not (Test-Path -LiteralPath (Join-Path $new $exe))) { Write-Note 'failed.txt' 'the new player is missing'; exit 1 }
  try {
    Move-Children $install $old
    Move-Children $new $install
  } catch {
    $why = $_.Exception.Message
    Restore-Old
    Write-Note 'failed.txt' ('the files could not be swapped: ' + $why)
    Start-Game | Out-Null
    exit 1
  }
  Remove-Item -LiteralPath (Join-Path $stage 'pending.txt') -Force -ErrorAction SilentlyContinue
  Write-Note 'swapped.txt' $env:OS_UPGRADE_VERSION
  $started = Join-Path $stage 'started.txt'
  $next = Start-Game
  for ($i = 0; $i -lt 180; $i++) {
    if (Test-Path -LiteralPath $started) { Start-Sleep -Seconds 2; Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue; exit 0 }
    if ($next.HasExited) {
      if (Test-Path -LiteralPath $started) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue; exit 0 }
      Restore-Old
      Remove-Item -LiteralPath (Join-Path $stage 'swapped.txt') -Force -ErrorAction SilentlyContinue
      Write-Note 'failed.txt' 'the new version closed before it had started'
      Start-Game | Out-Null
      exit 1
    }
    Start-Sleep -Seconds 1
  }
  exit 0
} catch {
  try { Write-Note 'failed.txt' $_.Exception.Message } catch { }
  exit 1
}
";

        /// <summary>The Linux helper (POSIX sh).</summary>
        public const string LinuxScript = @"
trap '' HUP
install=""$OS_UPGRADE_INSTALL""
stage=""$OS_UPGRADE_STAGE""
exe=""$OS_UPGRADE_EXE""
old=""$stage/old""
new=""$stage/new""
# Never act on anything but the game's own work folder.
if [ -z ""$install"" ] || [ -z ""$exe"" ] || [ ""$stage"" != ""$install/OpenSquare-upgrade"" ]; then exit 2; fi
note() { printf '%s\n' ""$2"" > ""$stage/$1""; }
move_children() {
  mkdir -p ""$2"" || return 1
  for f in ""$1""/* ""$1""/.[!.]* ""$1""/..?*; do
    [ -e ""$f"" ] || [ -L ""$f"" ] || continue
    [ ""${f##*/}"" = ""OpenSquare-upgrade"" ] && continue
    mv -f ""$f"" ""$2""/ || return 1
  done
  return 0
}
restore_old() {
  move_children ""$install"" ""$stage/broken""
  move_children ""$old"" ""$install""
}
# A process that has ended but was never reaped (a zombie, as an orphan becomes in a
# container with no init) still answers kill -0: it is not alive.
alive() {
  kill -0 ""$1"" 2>/dev/null || return 1
  [ -r ""/proc/$1/stat"" ] || return 0
  state=$(sed 's/.*) //' ""/proc/$1/stat"" 2>/dev/null | cut -d' ' -f1)
  [ ""$state"" != Z ] && [ ""$state"" != X ]
}
# The work folder goes once the new version has started (#1183); a removal that fails at
# first (#1230) is tried again for a while rather than leaving the folder behind.
clear_stage() {
  n=0
  while [ -e ""$stage"" ] && [ ""$n"" -lt 10 ]; do
    rm -rf ""$stage"" 2>/dev/null
    [ -e ""$stage"" ] && sleep 1
    n=$((n + 1))
  done
}
start_game() {
  ( cd ""$install"" && ""./$exe"" >/dev/null 2>&1 & echo $! > ""$stage/game.pid"" )
}
i=0
while alive ""$OS_UPGRADE_PID""; do
  i=$((i + 1))
  if [ ""$i"" -gt 60 ]; then note failed.txt 'the game did not close'; exit 1; fi
  sleep 1
done
if [ ! -f ""$new/$exe"" ]; then note failed.txt 'the new player is missing'; exit 1; fi
if ! move_children ""$install"" ""$old"" || ! move_children ""$new"" ""$install""; then
  restore_old
  note failed.txt 'the files could not be swapped'
  start_game
  exit 1
fi
chmod +x ""$install/$exe"" 2>/dev/null
rm -f ""$stage/pending.txt""
note swapped.txt ""$OS_UPGRADE_VERSION""
start_game
game=$(cat ""$stage/game.pid"" 2>/dev/null)
i=0
while [ ""$i"" -lt 180 ]; do
  if [ -e ""$stage/started.txt"" ]; then sleep 2; clear_stage; exit 0; fi
  if [ -z ""$game"" ] || ! alive ""$game""; then
    if [ -e ""$stage/started.txt"" ]; then clear_stage; exit 0; fi
    restore_old
    rm -f ""$stage/swapped.txt""
    note failed.txt 'the new version closed before it had started'
    start_game
    exit 1
  fi
  sleep 1
  i=$((i + 1))
done
exit 0
";
    }
}
