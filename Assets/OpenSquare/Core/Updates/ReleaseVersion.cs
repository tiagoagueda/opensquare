using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenSquare.Core.Updates
{
    /// <summary>
    /// A release's version (issue #869): <c>major.minor.patch</c> with an
    /// optional suffix, as the release tags are (<c>v0.1.0-alpha.2</c>; see
    /// docs/CI.md, "Releases"), ordered as semantic versioning orders them:
    /// <c>0.1.0-alpha</c> &lt; <c>0.1.0-alpha.2</c> &lt; <c>0.1.0-beta</c>
    /// &lt; <c>0.1.0</c> &lt; <c>0.1.1</c>. Anything else is not a version and
    /// is never offered. Unity-free, tested in .NET.
    /// </summary>
    public sealed class ReleaseVersion : IComparable<ReleaseVersion>
    {
        // As release_notes.py's VERSION_RE: no leading zeros, a suffix of dot-separated letters, digits and hyphens.
        static readonly Regex s_Pattern = new Regex(
            @"^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z",
            RegexOptions.CultureInvariant);

        /// <summary>The longest version text taken, as <see cref="BuildInfo.MaxVersionLength"/>.</summary>
        public const int MaxLength = BuildInfo.MaxVersionLength;

        public int Major { get; }
        public int Minor { get; }
        public int Patch { get; }

        /// <summary>The suffix after the hyphen (<c>alpha.2</c>), or empty for a final release.</summary>
        public string Suffix { get; }

        /// <summary>The version as written (<c>0.1.0-alpha.2</c>), without a <c>v</c>.</summary>
        public string Text { get; }

        ReleaseVersion(int major, int minor, int patch, string suffix, string text)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
            Suffix = suffix;
            Text = text;
        }

        /// <summary>The version, or null when <paramref name="text"/> is not one. A leading <c>v</c> (a tag) is taken off.</summary>
        public static ReleaseVersion Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            if (text[0] == 'v') text = text.Substring(1);
            if (text.Length > MaxLength) return null;
            Match m = s_Pattern.Match(text);
            if (!m.Success) return null;
            return new ReleaseVersion(
                int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                m.Groups[4].Success ? m.Groups[4].Value : string.Empty,
                text);
        }

        /// <summary>Whether <paramref name="candidate"/> is a version newer than <paramref name="current"/>; false when either is not a version.</summary>
        public static bool IsNewer(string candidate, string current)
        {
            ReleaseVersion a = Parse(candidate);
            ReleaseVersion b = Parse(current);
            return a != null && b != null && a.CompareTo(b) > 0;
        }

        public int CompareTo(ReleaseVersion other)
        {
            if (other == null) return 1;
            int c = Major.CompareTo(other.Major);
            if (c != 0) return c;
            c = Minor.CompareTo(other.Minor);
            if (c != 0) return c;
            c = Patch.CompareTo(other.Patch);
            if (c != 0) return c;
            // A version with a suffix comes before the same one without.
            if (Suffix.Length == 0) return other.Suffix.Length == 0 ? 0 : 1;
            if (other.Suffix.Length == 0) return -1;
            string[] mine = Suffix.Split('.');
            string[] theirs = other.Suffix.Split('.');
            for (int i = 0; i < Math.Min(mine.Length, theirs.Length); i++)
            {
                c = CompareIdentifier(mine[i], theirs[i]);
                if (c != 0) return c;
            }

            return mine.Length.CompareTo(theirs.Length);
        }

        /// <summary>Numbers compare as numbers and before words; words compare by their characters (semver 11.4).</summary>
        static int CompareIdentifier(string a, string b)
        {
            bool an = IsNumber(a), bn = IsNumber(b);
            if (an && bn)
            {
                int c = a.Length.CompareTo(b.Length); // no leading zeros to speak of: longer is bigger
                return c != 0 ? c : string.CompareOrdinal(a, b);
            }

            if (an) return -1;
            if (bn) return 1;
            return Math.Sign(string.CompareOrdinal(a, b));
        }

        static bool IsNumber(string s)
        {
            if (s.Length == 0) return false;
            foreach (char ch in s)
            {
                if (ch < '0' || ch > '9') return false;
            }

            return true;
        }

        public override string ToString() => Text;
    }
}
