using System;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenSquare.Core.Modding
{
    /// <summary>A git runner that can report a clone's or fetch's progress: the phase ("Receiving objects") and its percentage.</summary>
    public interface IGitProgress
    {
        /// <summary>Hears (phase, percent) while a clone or update downloads and writes files. Null: quiet.</summary>
        Action<string, int> Progress { get; set; }
    }

    /// <summary>
    /// The git the game uses (#586): the client shipped with the game
    /// (<c>LibGit2Runner</c>, libgit2) for https, so installing from git needs
    /// no git on the computer, and the system's git (<see cref="ProcessGitRunner"/>)
    /// for what the shipped client cannot do:
    /// <list type="bullet">
    /// <item>ssh addresses (libgit2 as shipped has no ssh);</item>
    /// <item>everything, when the shipped client cannot start on this computer;</item>
    /// <item>an https repository that wants a login when the player gave no
    /// token: the system's git can ask the player's credential manager, which
    /// the shipped client cannot.</item>
    /// </list>
    /// Local work (the commit checked out, going back to a commit) uses the
    /// shipped client whenever it starts, whoever cloned the folder.
    /// </summary>
    public sealed class DefaultGitRunner : IGitRunner, IGitProgress
    {
        readonly object m_Lock = new object();
        bool? m_BundledWorks;
        Action<string, int> m_Progress;

        /// <param name="bundled">The shipped client; null for none.</param>
        /// <param name="systemGit">The system's git.</param>
        public DefaultGitRunner(IGitRunner bundled, IGitRunner systemGit)
        {
            Bundled = bundled;
            SystemGit = systemGit ?? throw new ArgumentNullException(nameof(systemGit));
        }

        public IGitRunner Bundled { get; }

        public IGitRunner SystemGit { get; }

        public Action<string, int> Progress
        {
            get => m_Progress;
            set
            {
                m_Progress = value;
                if (Bundled is IGitProgress b) b.Progress = value;
                if (SystemGit is IGitProgress s) s.Progress = value;
            }
        }

        /// <summary>Whether the shipped client starts here; asked once.</summary>
        public bool BundledWorks
        {
            get
            {
                lock (m_Lock)
                {
                    return m_BundledWorks ??= Bundled != null && Bundled.IsAvailable(out _);
                }
            }
        }

        /// <summary>Addresses the shipped client reaches: https, and local repositories (tests).</summary>
        public static bool IsBundledAddress(string url)
        {
            string u = url?.Trim() ?? string.Empty;
            return u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || u.StartsWith("file://", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The runner for a repository at <paramref name="url"/> (null: unknown, the shipped client if it starts).</summary>
        public IGitRunner For(string url) => BundledWorks && (url == null || IsBundledAddress(url)) ? Bundled : SystemGit;

        IGitRunner Local => BundledWorks ? Bundled : SystemGit;

        public bool IsAvailable(out string detail) => Local.IsAvailable(out detail);

        public GitResult Clone(string url, string reference, string destination, GitAuth auth)
        {
            IGitRunner runner = For(url);
            GitResult result = runner.Clone(url, reference, destination, auth);
            if (ShouldAskSystemGit(runner, result, auth) && !Directory.Exists(destination))
            {
                return SystemGit.Clone(url, reference, destination, auth);
            }

            return result;
        }

        public GitResult Pull(string folder, string reference, GitAuth auth)
        {
            IGitRunner runner = For(OriginUrlOf(folder));
            GitResult result = runner.Pull(folder, reference, auth);
            return ShouldAskSystemGit(runner, result, auth) ? SystemGit.Pull(folder, reference, auth) : result;
        }

        public GitResult Head(string folder) => Local.Head(folder);

        public GitResult ResetHard(string folder, string commit) => Local.ResetHard(folder, commit);

        /// <summary>A login the shipped client could not give, with no token from the player: the system's git may have one.</summary>
        bool ShouldAskSystemGit(IGitRunner runner, GitResult result, GitAuth auth) =>
            !result.Ok && runner == Bundled && auth?.Credential == null && NeedsLogin(result.Error) && SystemGit.IsAvailable(out _);

        /// <summary>Whether git's error says the server wanted a login.</summary>
        public static bool NeedsLogin(string error) =>
            !string.IsNullOrEmpty(error) && (error.IndexOf("Authentication failed", StringComparison.OrdinalIgnoreCase) >= 0
                                             || error.IndexOf(" 401", StringComparison.Ordinal) >= 0 || error.IndexOf(" 403", StringComparison.Ordinal) >= 0);

        static readonly Regex s_OriginSection = new Regex("^\\[\\s*remote\\s+\"origin\"\\s*\\]$", RegexOptions.CultureInvariant);

        /// <summary>
        /// The address the clone in <paramref name="folder"/> fetches from
        /// (<c>remote.origin.url</c> in its <c>.git/config</c>), or null when
        /// there is none or it cannot be read.
        /// </summary>
        public static string OriginUrlOf(string folder)
        {
            try
            {
                string path = Path.Combine(folder ?? string.Empty, ".git", "config");
                if (!File.Exists(path)) return null;
                bool inOrigin = false;
                foreach (string raw in File.ReadLines(path))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("[", StringComparison.Ordinal))
                    {
                        inOrigin = s_OriginSection.IsMatch(line);
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (inOrigin && eq > 0 && line.Substring(0, eq).Trim().Equals("url", StringComparison.OrdinalIgnoreCase))
                    {
                        return line.Substring(eq + 1).Trim().Trim('"');
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
            }

            return null;
        }
    }
}
