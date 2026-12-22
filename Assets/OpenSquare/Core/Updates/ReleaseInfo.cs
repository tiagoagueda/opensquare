using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Updates
{
    /// <summary>
    /// The latest release as the update check reads it (issue #869): the
    /// answer of Forgejo's (or GitHub's, which has the same fields)
    /// <c>releases/latest</c>. The answer is untrusted text from the network:
    /// only the fields used are read, each is checked and cut to a length,
    /// the notes are kept as plain text (never rich text), and a release page
    /// is kept only on the same https host that was asked. Unity-free.
    /// </summary>
    public sealed class ReleaseInfo
    {
        /// <summary>The largest answer read; Forgejo's notes are at most 120,000 characters (release_publish.py).</summary>
        public const long MaxAnswerBytes = 1024 * 1024;

        /// <summary>The most characters of notes kept.</summary>
        public const int MaxNotes = 4000;

        /// <summary>The most characters of a release's name kept.</summary>
        public const int MaxTitle = 120;

        public ReleaseVersion Version;

        /// <summary>The release's name (<c>OpenSquare 0.2.0</c>), plain text.</summary>
        public string Title = string.Empty;

        /// <summary>The release notes, plain text: control characters taken out, cut to <see cref="MaxNotes"/>.</summary>
        public string Notes = string.Empty;

        /// <summary>The release's page, on the host that was asked and over https; null when the answer gave none or another.</summary>
        public string PageUrl;

        /// <summary>
        /// The SHA-256 of each file, from the notes' "SHA-256 of &lt;file&gt;:
        /// `&lt;hex&gt;`" lines (release_publish.py's <c>release_body</c>):
        /// file name to lowercase hex. The self-upgrade checks a download
        /// against these and against the release's checksum file, which come
        /// from two different servers.
        /// </summary>
        public readonly Dictionary<string, string> NoteDigests = new Dictionary<string, string>(StringComparer.Ordinal);

        static readonly Regex s_DigestLine = new Regex(
            @"^SHA-256 of ([A-Za-z0-9._-]{1,128}): `([0-9a-fA-F]{64})`\s*$", RegexOptions.CultureInvariant | RegexOptions.Multiline);

        /// <summary>
        /// Reads an answer. Null, with <paramref name="why"/>, when it is not
        /// JSON, has no tag that is a version, or is a draft or a pre-release
        /// (which are never offered).
        /// </summary>
        /// <param name="asked">The address that was asked, whose host a release page must share.</param>
        public static ReleaseInfo Parse(string json, string asked, out string why)
        {
            why = null;
            object root;
            try
            {
                root = JsonLite.Parse(json);
            }
            catch (JsonLite.ParseException e)
            {
                why = "not JSON: " + e.Message;
                return null;
            }

            if (!(root is Dictionary<string, object> release))
            {
                why = "not a release";
                return null;
            }

            if (Flag(release, "draft") || Flag(release, "prerelease"))
            {
                why = "a draft or a pre-release";
                return null;
            }

            string tag = JsonLite.Str(release, "tag_name");
            // A tag is "v" and a version; the version builds the download's address, so nothing else is taken.
            ReleaseVersion version = tag != null && tag.StartsWith("v", StringComparison.Ordinal) ? ReleaseVersion.Parse(tag) : null;
            if (version == null)
            {
                why = "its tag is not a version";
                return null;
            }

            var info = new ReleaseInfo
            {
                Version = version,
                Title = Plain(JsonLite.Str(release, "name"), MaxTitle, singleLine: true),
                PageUrl = SameHostHttps(JsonLite.Str(release, "html_url"), asked),
            };
            string body = JsonLite.Str(release, "body") ?? string.Empty;
            info.Notes = Plain(body, MaxNotes, singleLine: false);
            // The digests are read from the whole body (they sit near its top, but the cut must not lose them).
            foreach (Match m in s_DigestLine.Matches(body.Replace("\r\n", "\n")))
            {
                string name = m.Groups[1].Value;
                string hex = m.Groups[2].Value.ToLowerInvariant();
                if (info.NoteDigests.TryGetValue(name, out string earlier) && earlier != hex)
                {
                    why = "the notes give two different SHA-256 values for " + name;
                    return null;
                }

                info.NoteDigests[name] = hex;
            }

            return info;
        }

        static bool Flag(Dictionary<string, object> o, string key) => o.TryGetValue(key, out object v) && v is bool b && b;

        /// <summary>
        /// Text safe to show as it is: no control characters but line breaks
        /// (no line breaks at all for <paramref name="singleLine"/>), no rich
        /// text tags acted on (the labels showing it never parse them), cut
        /// at <paramref name="max"/> characters.
        /// </summary>
        public static string Plain(string text, int max, bool singleLine)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new StringBuilder(Math.Min(text.Length, max));
            foreach (char ch in text)
            {
                if (sb.Length >= max) break;
                if (ch == '\n')
                {
                    sb.Append(singleLine ? ' ' : '\n');
                }
                else if (ch == '\t')
                {
                    sb.Append(' ');
                }
                else if (char.IsControl(ch) || ch == '\u2028' || ch == '\u2029' || (ch >= '\u202A' && ch <= '\u202E') || (ch >= '\u2066' && ch <= '\u2069'))
                {
                    // \r, other control characters, and the bidirectional overrides that could disguise text.
                }
                else
                {
                    sb.Append(ch);
                }
            }

            // A cut must not leave half of a surrogate pair.
            if (sb.Length > 0 && char.IsHighSurrogate(sb[sb.Length - 1])) sb.Length--;
            return sb.ToString().Trim();
        }

        /// <summary><paramref name="url"/> when it is https on the host of <paramref name="asked"/>, else null.</summary>
        public static string SameHostHttps(string url, string asked)
        {
            if (string.IsNullOrEmpty(url) || url.Length > 512) return null;
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri page) || page.Scheme != Uri.UriSchemeHttps) return null;
            if (!Uri.TryCreate(asked ?? string.Empty, UriKind.Absolute, out Uri from)) return null;
            if (!string.Equals(page.Host, from.Host, StringComparison.OrdinalIgnoreCase) || page.Port != from.Port) return null;
            if (!string.IsNullOrEmpty(page.UserInfo)) return null;
            return page.AbsoluteUri;
        }

        /// <summary>The first <paramref name="lines"/> lines of the notes with text in them, for the notice's card.</summary>
        public static string FirstLines(string notes, int lines)
        {
            if (string.IsNullOrEmpty(notes)) return string.Empty;
            var kept = new List<string>();
            foreach (string raw in notes.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                kept.Add(line);
                if (kept.Count >= lines) break;
            }

            return string.Join("\n", kept);
        }
    }
}
