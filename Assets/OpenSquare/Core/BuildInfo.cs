using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenSquare.Core
{
    /// <summary>
    /// Which build this is (issue #1008): its version, the commit it was built
    /// from, when, and whether it is a public release. The player build writes
    /// <see cref="FileName"/> into StreamingAssets (Editor/PlayerBuild.cs,
    /// <c>BuildInfoStep</c>); the editor, which has no such file, reads the
    /// commit from the working tree and calls itself <see cref="DevVersion"/>.
    ///
    /// The build's identity is this, not <c>GameVersion.Current</c>, which
    /// stays the version packages check their <c>game</c> range against. The
    /// menu, the console's <c>version</c>, the report form, the save header,
    /// the multiplayer handshake and every User-Agent use it. Unity-free apart
    /// from the StreamingAssets path, tested in .NET.
    /// </summary>
    public static class BuildInfo
    {
        /// <summary>The file in StreamingAssets: one <c>key=value</c> line each.</summary>
        public const string FileName = "BuildInfo.txt";

        /// <summary>The version of a build made without <c>OPENSQUARE_VERSION</c>: CI's builds on main and the editor.</summary>
        public const string DevVersion = "0.0.0-dev";

        /// <summary>The commit when nobody knows it.</summary>
        public const string UnknownCommit = "unknown";

        /// <summary>
        /// The project's public repository, the address every request the game
        /// makes carries (<see cref="UserAgent"/>), so a service's operator can
        /// see what is asking and where to say so. Never a person's contact.
        /// </summary>
        public const string ProjectUrl = "https://source.tiagoagueda.com/tiagoagueda/opensquare";

        /// <summary>The longest version kept (as <c>OPENSQUARE_VERSION</c> is checked in PlayerBuild).</summary>
        public const int MaxVersionLength = 64;

        static readonly Regex s_Version = new Regex(@"^[0-9A-Za-z.+-]{1,64}$", RegexOptions.CultureInvariant);
        static readonly Regex s_Commit = new Regex(@"^[0-9a-f]{7,64}$", RegexOptions.CultureInvariant);

        /// <summary>What a build is: as written in <see cref="FileName"/>.</summary>
        public sealed class Stamp
        {
            public string Version = DevVersion;
            public string Commit = UnknownCommit;

            /// <summary>When it was built, UTC, ISO 8601; empty when not known.</summary>
            public string Date = string.Empty;

            public bool IsRelease;

            /// <summary>Whether the values came from a build's file (false: the editor or a build without one).</summary>
            public bool Stamped;
        }

        static Stamp s_Current;
        static readonly object s_Lock = new object();

        /// <summary>This build's stamp, read once.</summary>
        public static Stamp Current
        {
            get
            {
                Stamp s = s_Current;
                if (s != null) return s;
                lock (s_Lock)
                {
                    return s_Current ??= Load();
                }
            }
        }

        /// <summary>The build's version: the release tag's (<c>0.1.0-alpha</c>), or <see cref="DevVersion"/>.</summary>
        public static string Version => Current.Version;

        /// <summary>The full commit id, or <see cref="UnknownCommit"/>.</summary>
        public static string Commit => Current.Commit;

        /// <summary>The first seven characters of the commit, or <see cref="UnknownCommit"/>.</summary>
        public static string ShortCommit => ShortOf(Current.Commit);

        /// <summary>Whether this is a public release build (<c>OPENSQUARE_RELEASE=1</c> when it was built).</summary>
        public static bool IsRelease => Current.IsRelease;

        /// <summary>The User-Agent of every request the game makes (issue #1010): <c>OpenSquare/0.1.0-alpha (+https://…)</c>.</summary>
        public static string UserAgent => UserAgentFor(Current.Version);

        /// <summary>The version and commit for people: <c>0.1.0-alpha (1a2b3c4, release)</c>.</summary>
        public static string Describe() => Describe(Current);

        /// <summary>
        /// What two players must share to play together: the version and the
        /// commit (<c>0.1.0-alpha+1a2b3c4</c>). Two builds of different code may
        /// simulate differently, so the multiplayer handshake and the LAN list
        /// compare this, not only <c>GameVersion.Current</c>.
        /// </summary>
        public static string Handshake => HandshakeOf(Current);

        public static string UserAgentFor(string version) =>
            "OpenSquare/" + (IsVersion(version) ? version : DevVersion) + " (+" + ProjectUrl + ")";

        public static string Describe(Stamp s) =>
            s.Version + " (" + ShortOf(s.Commit) + ", " + (s.IsRelease ? "release" : "dev") + ")";

        public static string HandshakeOf(Stamp s)
        {
            string text = s.Commit == UnknownCommit ? s.Version : s.Version + "+" + ShortOf(s.Commit);
            return text.Length <= MaxVersionLength ? text : text.Substring(0, MaxVersionLength);
        }

        public static string ShortOf(string commit) =>
            string.IsNullOrEmpty(commit) || commit == UnknownCommit ? UnknownCommit : commit.Length <= 7 ? commit : commit.Substring(0, 7);

        /// <summary>Whether a version may be shown and sent: letters, digits and <c>.+-</c>, at most 64.</summary>
        public static bool IsVersion(string version) => version != null && s_Version.IsMatch(version);

        /// <summary>Whether a commit id looks like one: lowercase hex, 7 to 64 characters.</summary>
        public static bool IsCommit(string commit) => commit != null && s_Commit.IsMatch(commit);

        /// <summary>
        /// Whether Unity's <c>-buildTarget</c> value <paramref name="asked"/> names the editor's active
        /// target (<c>BuildTarget</c> as text), desktop players only. An editor without the target's
        /// module keeps its own target and would build that instead (issue #2107).
        /// </summary>
        public static bool IsAskedTarget(string asked, string active)
        {
            switch (asked?.ToLowerInvariant())
            {
                case "win64":
                case "standalonewindows64": return active == "StandaloneWindows64";
                case "linux64":
                case "standalonelinux64": return active == "StandaloneLinux64";
                case "osxuniversal":
                case "standaloneosx": return active == "StandaloneOSX";
                default: return false;
            }
        }

        /// <summary>The text of <see cref="FileName"/> for a stamp.</summary>
        public static string Format(string version, string commit, DateTime builtUtc, bool release)
        {
            var sb = new StringBuilder();
            sb.Append("version=").Append(IsVersion(version) ? version : DevVersion).Append('\n');
            sb.Append("commit=").Append(IsCommit(commit) ? commit : UnknownCommit).Append('\n');
            sb.Append("date=").Append(builtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("release=").Append(release ? "1" : "0").Append('\n');
            return sb.ToString();
        }

        /// <summary>
        /// Reads <see cref="FileName"/>'s text. A value that is missing or not
        /// what it should be (the file can be edited) is left at its default, so
        /// nothing odd reaches a User-Agent or a handshake.
        /// </summary>
        public static Stamp Parse(string text)
        {
            var s = new Stamp();
            if (string.IsNullOrEmpty(text)) return s;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "version":
                        if (IsVersion(value)) { s.Version = value; s.Stamped = true; }
                        break;
                    case "commit":
                        if (IsCommit(value)) s.Commit = value;
                        break;
                    case "date":
                        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime d))
                        {
                            s.Date = d.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
                        }
                        break;
                    case "release":
                        s.IsRelease = value == "1";
                        break;
                }
            }

            return s;
        }

        /// <summary>The stamp in <paramref name="folder"/>, or null when there is none to read.</summary>
        public static Stamp ReadFrom(string folder)
        {
            try
            {
                string path = Path.Combine(folder ?? string.Empty, FileName);
                if (!File.Exists(path)) return null;
                var info = new FileInfo(path);
                if (info.Length > 4096) return null;
                return Parse(File.ReadAllText(path));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return null;
            }
        }

        /// <summary>
        /// The commit checked out in the git working tree at or above
        /// <paramref name="folder"/>, or null: reads <c>.git/HEAD</c> and the
        /// ref it names (loose or packed). A linked worktree's <c>.git</c> is a
        /// file naming the real folder. No git program is run.
        /// </summary>
        public static string ReadGitCommit(string folder)
        {
            try
            {
                for (var dir = new DirectoryInfo(folder); dir != null; dir = dir.Parent)
                {
                    string dotGit = Path.Combine(dir.FullName, ".git");
                    string gitDir = null;
                    if (Directory.Exists(dotGit))
                    {
                        gitDir = dotGit;
                    }
                    else if (File.Exists(dotGit))
                    {
                        string pointer = File.ReadAllText(dotGit).Trim();
                        if (!pointer.StartsWith("gitdir:", StringComparison.Ordinal)) return null;
                        gitDir = pointer.Substring("gitdir:".Length).Trim();
                        if (!Path.IsPathRooted(gitDir)) gitDir = Path.GetFullPath(Path.Combine(dir.FullName, gitDir));
                    }

                    if (gitDir == null) continue;
                    return CommitIn(gitDir);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException || e is System.Security.SecurityException)
            {
            }

            return null;
        }

        static string CommitIn(string gitDir)
        {
            string headPath = Path.Combine(gitDir, "HEAD");
            if (!File.Exists(headPath)) return null;
            string head = File.ReadAllText(headPath).Trim();
            if (!head.StartsWith("ref:", StringComparison.Ordinal))
            {
                return IsCommit(head) ? head : null;
            }

            string name = head.Substring(4).Trim();
            if (name.Contains("..")) return null;
            // A linked worktree keeps its HEAD; branches live in the main repository's folder ("commondir").
            var folders = new List<string> { gitDir };
            string common = Path.Combine(gitDir, "commondir");
            if (File.Exists(common))
            {
                string c = File.ReadAllText(common).Trim();
                folders.Add(Path.IsPathRooted(c) ? c : Path.GetFullPath(Path.Combine(gitDir, c)));
            }

            foreach (string f in folders)
            {
                string loose = Path.Combine(f, name.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(loose))
                {
                    string id = File.ReadAllText(loose).Trim();
                    if (IsCommit(id)) return id;
                }

                string packed = Path.Combine(f, "packed-refs");
                if (!File.Exists(packed)) continue;
                foreach (string line in File.ReadAllLines(packed))
                {
                    int space = line.IndexOf(' ');
                    if (space > 0 && line.Substring(space + 1).Trim() == name && IsCommit(line.Substring(0, space)))
                    {
                        return line.Substring(0, space);
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// The build's stamp from StreamingAssets; without one (the editor, or a
        /// build that lost its file), <see cref="DevVersion"/> and the working
        /// tree's commit if there is one.
        /// </summary>
        static Stamp Load()
        {
            string streaming = null;
            try
            {
                streaming = UnityEngine.Application.streamingAssetsPath;
            }
            catch (Exception)
            {
                // Off the main thread before the start-up read: no file, dev values.
            }

            Stamp stamp = streaming == null ? null : ReadFrom(streaming);
            if (stamp != null) return stamp;

            stamp = new Stamp();
#if UNITY_EDITOR
            // The editor builds nothing: the project's working tree is what runs.
            if (streaming != null)
            {
                stamp.Commit = ReadGitCommit(streaming) ?? UnknownCommit;
            }
#endif
            return stamp;
        }

        /// <summary>Read once on the main thread at start, so worker threads (map downloads) find it ready.</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ReadAtStart()
        {
            s_Current = null;
            _ = Current;
        }

        /// <summary>For tests: puts a stamp in force (null reads it again).</summary>
        public static void UseForTests(Stamp stamp) => s_Current = stamp;
    }
}
