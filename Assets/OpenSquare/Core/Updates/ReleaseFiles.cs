using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenSquare.Core.Updates
{
    /// <summary>Which player a self-upgrade downloads (issue #869). Only these two are built (docs/CI.md, "Releases").</summary>
    public enum PlayerPlatform
    {
        None,
        WindowsX64,
        LinuxX64,
    }

    /// <summary>
    /// The files of a release and where they are (issue #869), named as
    /// <c>Tools/ci/release_notes.py</c> and <c>release_publish.py</c> name
    /// them: <c>OpenSquare-&lt;version&gt;-windows-x64.zip</c>,
    /// <c>OpenSquare-&lt;version&gt;-linux-x64.tar.gz</c> and the checksum file
    /// <c>OpenSquare-&lt;version&gt;-SHA256SUMS.txt</c>, with a signature
    /// beside each archive (<see cref="ReleaseSigning"/>), under
    /// <c>&lt;downloads&gt;/v&lt;version&gt;/</c>. Addresses are built here from a
    /// checked version and the player's own setting, never taken from an
    /// answer. Unity-free.
    /// </summary>
    public static class ReleaseFiles
    {
        /// <summary>GitHub's downloads of the mirror's releases (release_notes.py's <c>download_url</c>).</summary>
        public const string DefaultDownloads = "https://github.com/tiagoagueda/opensquare/releases/download";

        /// <summary>Forgejo's latest release: a normal release, never a draft or a pre-release.</summary>
        public const string DefaultServer = "https://source.tiagoagueda.com/api/v1/repos/tiagoagueda/opensquare/releases/latest";

        /// <summary>The largest checksum file read.</summary>
        public const long MaxSumsBytes = 16 * 1024;

        /// <summary>The largest archive downloaded. Today's players are well under it.</summary>
        public const long MaxArchiveBytes = 8L * 1024 * 1024 * 1024;

        static readonly Regex s_SumsLine = new Regex(@"^([0-9a-fA-F]{64}) [ *]([A-Za-z0-9._-]{1,128})\z", RegexOptions.CultureInvariant);

        public static string ArchiveName(string version, PlayerPlatform platform)
        {
            switch (platform)
            {
                case PlayerPlatform.WindowsX64: return "OpenSquare-" + version + "-windows-x64.zip";
                case PlayerPlatform.LinuxX64: return "OpenSquare-" + version + "-linux-x64.tar.gz";
                default: return null;
            }
        }

        public static string SumsName(string version) => "OpenSquare-" + version + "-SHA256SUMS.txt";

        /// <summary>The player's executable in the archive's folder.</summary>
        public static string ExecutableName(PlayerPlatform platform) =>
            platform == PlayerPlatform.WindowsX64 ? "OpenSquare.exe" : platform == PlayerPlatform.LinuxX64 ? "OpenSquare.x86_64" : null;

        /// <summary>
        /// The Linux archive has one folder inside, <c>OpenSquare-&lt;version&gt;</c>
        /// (release.yml's <c>tar --transform</c>); the Windows zip has the
        /// player's files at its top. Null for no folder.
        /// </summary>
        public static string ArchiveFolder(string version, PlayerPlatform platform) =>
            platform == PlayerPlatform.LinuxX64 ? "OpenSquare-" + version : null;

        /// <summary>The address of one file of a release: <c>&lt;downloads&gt;/v&lt;version&gt;/&lt;name&gt;</c>.</summary>
        public static string Url(string downloads, ReleaseVersion version, string name)
        {
            if (version == null || string.IsNullOrEmpty(name)) return null;
            return CleanDownloads(downloads) + "/v" + version.Text + "/" + Uri.EscapeDataString(name);
        }

        /// <summary>
        /// The downloads setting as it is used: an https address with no
        /// query, fragment or login, without a closing slash; anything else
        /// (http included: a player is code) is the default.
        /// </summary>
        public static string CleanDownloads(string value) => CleanHttps(value, DefaultDownloads);

        /// <summary>The release server setting as it is used: https, as <see cref="CleanDownloads"/>; else the default.</summary>
        public static string CleanServer(string value) => CleanHttps(value, DefaultServer);

        static string CleanHttps(string value, string fallback)
        {
            string v = (value ?? string.Empty).Trim();
            if (v.Length == 0 || v.Length > 512) return fallback;
            if (!Uri.TryCreate(v, UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttps) return fallback;
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo)) return fallback;
            if (v.IndexOf('"') >= 0 || v.IndexOf(' ') >= 0) return fallback;
            return v.TrimEnd('/');
        }

        /// <summary>
        /// Reads a checksum file in sha256sum's format (<c>&lt;hex&gt;  &lt;name&gt;</c>,
        /// or <c>&lt;hex&gt; *&lt;name&gt;</c>), file name to lowercase hex.
        /// Null, with <paramref name="why"/>, when any line is something else
        /// or a name is given twice: a file that is not exactly that is
        /// refused, not read in part.
        /// </summary>
        public static Dictionary<string, string> ParseSums(string text, out string why)
        {
            why = null;
            var sums = new Dictionary<string, string>(StringComparer.Ordinal);
            if (text == null || text.Length > MaxSumsBytes)
            {
                why = "the checksum file is missing or too large";
                return null;
            }

            int lineNumber = 0;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                lineNumber++;
                if (raw.Length == 0) continue;
                Match m = s_SumsLine.Match(raw);
                if (!m.Success)
                {
                    why = "line " + lineNumber + " of the checksum file is not a checksum";
                    return null;
                }

                string name = m.Groups[2].Value;
                if (sums.ContainsKey(name))
                {
                    why = "the checksum file names " + name + " twice";
                    return null;
                }

                sums[name] = m.Groups[1].Value.ToLowerInvariant();
            }

            if (sums.Count == 0)
            {
                why = "the checksum file is empty";
                return null;
            }

            return sums;
        }

        /// <summary>
        /// The SHA-256 an archive must have: the checksum file's value, which
        /// the release notes (from the release server, not the download host)
        /// must give too and the same. Null, with <paramref name="why"/>, when
        /// either lacks it or they differ.
        /// </summary>
        public static string ExpectedDigest(string archive, Dictionary<string, string> sums, Dictionary<string, string> noteDigests, out string why)
        {
            why = null;
            if (sums == null || !sums.TryGetValue(archive, out string fromSums))
            {
                why = "the checksum file has no value for " + archive;
                return null;
            }

            if (noteDigests == null || !noteDigests.TryGetValue(archive, out string fromNotes))
            {
                why = "the release notes have no SHA-256 for " + archive;
                return null;
            }

            if (!string.Equals(fromSums, fromNotes, StringComparison.Ordinal))
            {
                why = "the checksum file and the release notes give different SHA-256 values for " + archive;
                return null;
            }

            return fromSums;
        }
    }
}
