using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OpenSquare.Core.Localization;

namespace OpenSquare.I18n
{
    /// <summary>
    /// What a translator needs beside a text (issue #870): a note, where the English alone does
    /// not say what the text is. "lint-notes" lists the short texts and the texts with a
    /// placeholder that have none, and the texts whose English is already longer than the room
    /// a "max-length" note gives them. The texts without a note today are kept in a baseline
    /// file, so a new one fails the tests while the old ones are worked off.
    /// </summary>
    public static class NoteLint
    {
        /// <summary>Where the baseline is, from the repository's root.</summary>
        public const string BaselinePath = "DotNet/OpenSquare.I18n/notes-baseline.txt";

        /// <summary>A text this many words long, or shorter, needs a note.</summary>
        public const int ShortWords = 2;

        static readonly Regex s_Placeholder = new Regex(@"\{[0-9]+(?::[^}]*)?\}", RegexOptions.CultureInvariant);
        static readonly Regex s_MaxLength = new Regex(@"\bmax-length\s+([0-9]+)", RegexOptions.CultureInvariant);

        /// <summary>The room a "max-length N" note asks for, or 0 when the notes say none (the smallest, when several do).</summary>
        public static int MaxLength(IEnumerable<string> notes)
        {
            int best = 0;
            foreach (string note in notes)
            {
                foreach (Match m in s_MaxLength.Matches(note ?? string.Empty))
                {
                    if (int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0 && (best == 0 || n < best))
                    {
                        best = n;
                    }
                }
            }

            return best;
        }

        /// <summary>The PO flag Weblate checks the length with, "max-length:14".</summary>
        public static string LengthFlag(int length) => "max-length:" + length.ToString(CultureInfo.InvariantCulture);

        /// <summary>The words of a text: its letters-bearing pieces apart from the placeholders.</summary>
        public static int Words(string text)
        {
            string rest = s_Placeholder.Replace(text ?? string.Empty, " ");
            return rest.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetter));
        }

        /// <summary>
        /// Whether a message wants a note and has none: it holds a placeholder, or is at most
        /// <see cref="ShortWords"/> words, and carries no note and no context. A context says
        /// what the text is, so it stands in for a note. Texts with no letter and no
        /// placeholder (a dash, a symbol) are left alone.
        /// </summary>
        public static bool NeedsNote(PoEntry e)
        {
            if (e.IsHeader || e.ExtractedComments.Count > 0 || !string.IsNullOrEmpty(e.Context))
            {
                return false;
            }

            bool placeholder = s_Placeholder.IsMatch(e.Id) || (e.IdPlural != null && s_Placeholder.IsMatch(e.IdPlural));
            bool letters = e.Id.Any(char.IsLetter);
            return placeholder || (letters && Words(e.Id) <= ShortWords);
        }

        /// <summary>The keys of the template's messages that need a note and have none, in key order.</summary>
        public static List<string> Missing(PoFile template) =>
            template.Messages.Where(NeedsNote).Select(e => e.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();

        /// <summary>A line per message whose English is longer than its "max-length" note allows.</summary>
        public static List<string> TooLong(PoFile template)
        {
            var problems = new List<string>();
            foreach (PoEntry e in template.Messages)
            {
                int limit = MaxLength(e.ExtractedComments);
                if (limit > 0 && e.Id.Length > limit)
                {
                    problems.Add($"\"{Escape(e.Id)}\" is {e.Id.Length} characters, its note allows {limit}");
                }
            }

            return problems;
        }

        // ---------- The baseline ----------

        /// <summary>A key as one line of the baseline: backslash, new line, carriage return and the context separator are escaped, and a leading # (a comment otherwise).</summary>
        public static string Escape(string key)
        {
            string line = key.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\u0004", "\\x04");
            return line.StartsWith("#", StringComparison.Ordinal) ? "\\" + line : line;
        }

        public static string Unescape(string line)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c != '\\' || i + 1 >= line.Length)
                {
                    sb.Append(c);
                    continue;
                }

                char next = line[++i];
                if (next == 'n') sb.Append('\n');
                else if (next == 'r') sb.Append('\r');
                else if (next == 'x' && i + 2 < line.Length && line[i + 1] == '0' && line[i + 2] == '4')
                {
                    sb.Append('\u0004');
                    i += 2;
                }
                else sb.Append(next);
            }

            return sb.ToString();
        }

        /// <summary>The baseline's keys (none when the file is missing). Lines starting with # are comments.</summary>
        public static HashSet<string> ReadBaseline(string path)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (File.Exists(path))
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.TrimEnd('\r');
                    if (line.Length > 0 && line[0] != '#')
                    {
                        set.Add(Unescape(line));
                    }
                }
            }

            return set;
        }

        public static void WriteBaseline(string path, IEnumerable<string> keys)
        {
            var sb = new StringBuilder();
            sb.Append("# Texts that want a translator note and have none (osi18n lint-notes, issue #870).\n");
            sb.Append("# One per line, escaped. A new text must come with a note; this list only shrinks.\n");
            sb.Append("# Regenerate it after writing notes:  dotnet run --project DotNet/OpenSquare.I18n -- lint-notes --write-baseline\n");
            foreach (string key in keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                sb.Append(Escape(key)).Append('\n');
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        /// <summary>The problems to fail on, one line each: a text with no note that the baseline does not list, and a text longer than its limit.</summary>
        public static List<string> Problems(PoFile template, ISet<string> baseline)
        {
            var problems = new List<string>();
            foreach (string key in Missing(template))
            {
                if (!baseline.Contains(key))
                {
                    problems.Add($"no translator note: \"{Escape(key)}\" (add a // TRANSLATORS: note above it, see docs/TRANSLATING.md)");
                }
            }

            problems.AddRange(TooLong(template));
            return problems;
        }
    }
}
