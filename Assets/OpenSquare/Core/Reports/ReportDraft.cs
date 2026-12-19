using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenSquare.Core.Reports
{
    /// <summary>
    /// The rules of a report sent from the game to the report relay (issue
    /// #834): the lengths the relay accepts (Tools/report-relay, ReportRules:
    /// change both together), and the player log sent with it (its start and
    /// its end, and the last session's after a crash, issue #1009), cleaned
    /// so the relay takes it as text and with the home folder hidden.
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

        /// <summary>How much of each log goes with a report: its first and last lines, at most this many bytes.</summary>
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

        /// <summary>
        /// The description with the recent frame timings on a last line (#1268), when they fit under the relay's limit;
        /// a long description is sent as the player wrote it.
        /// </summary>
        public static string WithPerformance(string description, string performanceLine)
        {
            string text = description ?? string.Empty;
            if (string.IsNullOrEmpty(performanceLine)) return text;
            string joined = text + "\n\n" + performanceLine;
            return joined.Length <= DescriptionMax ? joined : text;
        }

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
        /// log or it cannot be read. Read by seeking back from the end, so a
        /// long log costs no more than its tail (issue #1009). The game keeps
        /// the file open, so it is read with sharing.
        /// </summary>
        public static string LogTail(string path, string homeFolder, int maxLines = LogLines, int maxBytes = LogBytes)
        {
            try
            {
                using (FileStream stream = OpenShared(path))
                {
                    if (stream == null) return string.Empty;
                    long start = Math.Max(0, stream.Length - maxBytes);
                    List<string> lines = Lines(ReadRange(stream, start, stream.Length - start), dropFirst: start > 0);
                    if (lines.Count > maxLines) lines.RemoveRange(0, lines.Count - maxLines);
                    return CleanLog(string.Join("\n", lines), homeFolder, maxBytes);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        /// <summary>How much of the start of the log goes with a report: the graphics card, the driver, the build and the packages.</summary>
        public const int HeadLines = 60;
        public const int HeadBytes = 16 * 1024;

        /// <summary>The line put where the middle of a log was left out.</summary>
        public const string CutLine = "[... the middle of the log is left out ...]";

        /// <summary>
        /// The largest attachment a report sends: this session's log and, when
        /// the last session did not end cleanly, that one's. Well under the
        /// relay's <c>MaxAttachmentBytes</c> (2 MiB, Tools/report-relay).
        /// </summary>
        public const int AttachmentBytes = 2 * LogBytes + 1024;

        /// <summary>
        /// The log for a report (issue #1009): its first <see cref="HeadLines"/>
        /// lines, where the game and the machine introduce themselves, and its
        /// end, at most <paramref name="maxLines"/> lines, with
        /// <see cref="CutLine"/> between them when the middle is left out; at
        /// most <paramref name="maxBytes"/> in all, cleaned with
        /// <see cref="CleanLog"/>. Empty when there is no log.
        /// </summary>
        public static string LogHeadAndTail(string path, string homeFolder, int maxLines = LogLines, int maxBytes = LogBytes,
            int headLines = HeadLines, int headBytes = HeadBytes)
        {
            try
            {
                using (FileStream stream = OpenShared(path))
                {
                    if (stream == null) return string.Empty;
                    long length = stream.Length;
                    headBytes = Math.Min(headBytes, maxBytes / 2);

                    // The head: whole lines only, within its bytes.
                    byte[] headRaw = ReadBytes(stream, 0, (int)Math.Min(length, headBytes));
                    int headEnd = 0, taken = 0;
                    for (int i = 0; i < headRaw.Length && taken < headLines; i++)
                    {
                        if (headRaw[i] == (byte)'\n')
                        {
                            headEnd = i + 1;
                            taken++;
                        }
                    }

                    if (headEnd == 0 && length <= headBytes) headEnd = headRaw.Length; // one line, no newline
                    string head = Encoding.UTF8.GetString(headRaw, 0, headEnd).TrimEnd('\n', '\r');

                    // The tail: what fits after the head, never before its end.
                    string cleanHead = CleanLog(head, homeFolder, headBytes);
                    int tailBudget = Math.Max(0, maxBytes - Encoding.UTF8.GetByteCount(cleanHead) - CutLine.Length - 2);
                    long tailStart = Math.Max(headEnd, length - tailBudget);
                    List<string> tail = Lines(ReadRange(stream, tailStart, length - tailStart), dropFirst: tailStart > headEnd);
                    bool cut = tailStart > headEnd || tail.Count > maxLines;
                    if (tail.Count > maxLines) tail.RemoveRange(0, tail.Count - maxLines);
                    string cleanTail = CleanLog(string.Join("\n", tail), homeFolder, tailBudget);

                    if (cleanTail.Length == 0) return cleanHead;
                    if (cleanHead.Length == 0) return cleanTail;
                    return cleanHead + "\n" + (cut ? CutLine + "\n" : string.Empty) + cleanTail;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        /// <summary>The log Unity keeps from the session before (<c>Player-prev.log</c> beside <c>Player.log</c>).</summary>
        public static string PreviousLogPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string folder = Path.GetDirectoryName(path) ?? string.Empty;
            return Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + "-prev" + Path.GetExtension(path));
        }

        /// <summary>
        /// The one file a report attaches: this session's log, then, when
        /// given, the last session's, each under a heading. At most
        /// <see cref="AttachmentBytes"/>.
        /// </summary>
        public static string Attachment(string current, string previous)
        {
            current ??= string.Empty;
            if (string.IsNullOrEmpty(previous)) return current;
            string text = "=== This session (Player.log) ===\n" + current +
                          "\n\n=== The last session, which did not end cleanly (Player-prev.log) ===\n" + previous;
            while (Encoding.UTF8.GetByteCount(text) > AttachmentBytes)
            {
                text = text.Substring(0, text.Length - Math.Max(1, (Encoding.UTF8.GetByteCount(text) - AttachmentBytes) / 4));
            }

            return text;
        }

        static FileStream OpenShared(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        static byte[] ReadBytes(FileStream stream, long start, int count)
        {
            var buffer = new byte[Math.Max(0, count)];
            stream.Seek(start, SeekOrigin.Begin);
            int read = 0;
            while (read < buffer.Length)
            {
                int n = stream.Read(buffer, read, buffer.Length - read);
                if (n <= 0) break;
                read += n;
            }

            if (read < buffer.Length) Array.Resize(ref buffer, read);
            return buffer;
        }

        static string ReadRange(FileStream stream, long start, long count) =>
            count <= 0 ? string.Empty : Encoding.UTF8.GetString(ReadBytes(stream, start, (int)Math.Min(count, int.MaxValue)));

        /// <summary>The lines of a piece of log; with <paramref name="dropFirst"/>, the first is a line cut in the middle and is left out.</summary>
        static List<string> Lines(string text, bool dropFirst)
        {
            var lines = new List<string>(text.Split('\n'));
            if (dropFirst && lines.Count > 0) lines.RemoveAt(0);
            for (int i = 0; i < lines.Count; i++) lines[i] = lines[i].TrimEnd('\r');
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            return lines;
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
