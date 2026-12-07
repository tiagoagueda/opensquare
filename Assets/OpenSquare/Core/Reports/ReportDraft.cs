using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenSquare.Core.Reports
{
    /// <summary>
    /// The rules of a report sent from the game to the report relay (issue
    /// #834): the lengths the relay accepts (Tools/report-relay, ReportRules:
    /// change both together), and the tail of the player log, cleaned so the
    /// relay takes it as text and with the home folder hidden.
    /// </summary>
    public static class ReportDraft
    {
        public const int TitleMin = 5;
        public const int TitleMax = 120;
        public const int DescriptionMin = 10;
        public const int DescriptionMax = 10000;
        public const int ContactMax = 200;
        public const int VersionMax = 64;
        public const int PlatformMax = 200;

        /// <summary>How much of the log goes with a report: its last lines, at most this many bytes.</summary>
        public const int LogLines = 1000;
        public const int LogBytes = 192 * 1024;

        public static bool TitleFits(string title)
        {
            int n = (title ?? string.Empty).Trim().Length;
            return n >= TitleMin && n <= TitleMax;
        }

        public static bool DescriptionFits(string description)
        {
            string text = description ?? string.Empty;
            return text.Trim().Length >= DescriptionMin && text.Length <= DescriptionMax;
        }

        public static bool ContactFits(string contact) => (contact ?? string.Empty).Trim().Length <= ContactMax;

        public static bool CanSend(string title, string description, string contact) =>
            TitleFits(title) && DescriptionFits(description) && ContactFits(contact);

        /// <summary>Cuts a one-line field to its length, as the relay would refuse it longer.</summary>
        public static string Cut(string value, int max)
        {
            string text = (value ?? string.Empty).Trim();
            return text.Length <= max ? text : text.Substring(0, max);
        }

        /// <summary>
        /// The last <paramref name="maxLines"/> lines of the log at
        /// <paramref name="path"/>, at most <paramref name="maxBytes"/> in
        /// UTF-8, cleaned with <see cref="CleanLog"/>; empty when there is no
        /// log or it cannot be read. The game keeps the file open, so it is
        /// read with sharing.
        /// </summary>
        public static string LogTail(string path, string homeFolder, int maxLines = LogLines, int maxBytes = LogBytes)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return string.Empty;
            }

            var tail = new Queue<string>();
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        tail.Enqueue(line);
                        if (tail.Count > maxLines)
                        {
                            tail.Dequeue();
                        }
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return string.Empty;
            }

            return CleanLog(string.Join("\n", tail), homeFolder, maxBytes);
        }

        /// <summary>
        /// Log text the relay accepts and that tells no more than it must: the
        /// home folder becomes "~" (it holds the account name), control
        /// characters other than tab and line feed are dropped, and the start is
        /// cut, at a line, to fit <paramref name="maxBytes"/>.
        /// </summary>
        public static string CleanLog(string text, string homeFolder, int maxBytes)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            if (!string.IsNullOrEmpty(homeFolder) && homeFolder.Length > 3)
            {
                string home = homeFolder.TrimEnd('/', '\\');
                text = Replace(text, home, "~");
                text = Replace(text, home.Replace('\\', '/'), "~");
            }

            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '\n' || c == '\t' || (!char.IsControl(c) && !char.IsSurrogate(c)))
                {
                    sb.Append(c);
                }
                else if (char.IsSurrogate(c))
                {
                    sb.Append('?'); // a lone half of a pair would not be valid UTF-8; whole pairs are rare in logs
                }
            }

            string clean = sb.ToString();
            while (Encoding.UTF8.GetByteCount(clean) > maxBytes)
            {
                int cut = clean.IndexOf('\n', Math.Max(0, clean.Length - maxBytes));
                clean = cut < 0 || cut >= clean.Length - 1 ? clean.Substring(clean.Length - maxBytes / 4) : clean.Substring(cut + 1);
            }

            return clean;
        }

        static string Replace(string text, string what, string with)
        {
            var sb = new StringBuilder(text.Length);
            int at = 0;
            while (true)
            {
                int found = text.IndexOf(what, at, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                {
                    break;
                }

                sb.Append(text, at, found - at).Append(with);
                at = found + what.Length;
            }

            return sb.Append(text, at, text.Length - at).ToString();
        }
    }
}
