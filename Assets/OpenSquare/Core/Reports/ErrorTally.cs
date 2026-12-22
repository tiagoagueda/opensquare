using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Reports
{
    /// <summary>
    /// What the game's log handler (UI/Menu/ErrorWatch.cs, issue #1009) does
    /// with each exception: counts it, writes its stack trace the first few
    /// times, says once that it hides the rest, and asks the player once per
    /// session whether to report. An exception is known by its type and the
    /// first line of its stack trace, so one thrown every tick with a changing
    /// message still counts as one. Thread-safe: exceptions come from worker
    /// threads too. Unity-free, tested in .NET.
    /// </summary>
    public sealed class ErrorTally
    {
        /// <summary>How many times the same exception's stack trace is written before it is hidden.</summary>
        public const int TracesKept = 5;

        /// <summary>How many different exceptions are told apart; past it, all count as one.</summary>
        public const int MaxKinds = 512;

        public enum Verdict
        {
            /// <summary>Write it as usual.</summary>
            Write,

            /// <summary>Write it, then one line saying that its next ones are hidden.</summary>
            WriteThenHide,

            /// <summary>Do not write it: it has been written <see cref="TracesKept"/> times.</summary>
            Hide,
        }

        readonly object m_Lock = new object();
        readonly Dictionary<string, int> m_Counts = new Dictionary<string, int>(StringComparer.Ordinal);
        int m_Total;
        bool m_Noticed;

        /// <summary>Exceptions counted this session.</summary>
        public int Total
        {
            get { lock (m_Lock) return m_Total; }
        }

        /// <summary>How often the exception known by <paramref name="key"/> has been counted.</summary>
        public int CountOf(string key)
        {
            lock (m_Lock) return m_Counts.TryGetValue(key ?? string.Empty, out int n) ? n : 0;
        }

        /// <summary>Counts one exception and says whether to write it.</summary>
        public Verdict Count(string key)
        {
            key ??= string.Empty;
            lock (m_Lock)
            {
                m_Total++;
                if (!m_Counts.TryGetValue(key, out int n) && m_Counts.Count >= MaxKinds)
                {
                    key = "(other)";
                    m_Counts.TryGetValue(key, out n);
                }

                n++;
                m_Counts[key] = n;
                return n < TracesKept ? Verdict.Write : n == TracesKept ? Verdict.WriteThenHide : Verdict.Hide;
            }
        }

        /// <summary>True once per session, at the first exception: the moment to ask the player to report.</summary>
        public bool TakeNotice()
        {
            lock (m_Lock)
            {
                if (m_Noticed || m_Total == 0) return false;
                m_Noticed = true;
                return true;
            }
        }

        /// <summary>An exception's key: its type and where it was thrown (the first line of its stack trace).</summary>
        public static string KeyOf(string typeName, string stackTrace)
        {
            string first = string.Empty;
            if (!string.IsNullOrEmpty(stackTrace))
            {
                using var reader = new StringReader(stackTrace);
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length > 0)
                    {
                        first = line;
                        break;
                    }
                }
            }

            string key = (typeName ?? string.Empty) + "|" + first;
            return key.Length <= 512 ? key : key.Substring(0, 512);
        }

        /// <summary>The key of an exception, by its innermost cause's type and the outer one's first frame.</summary>
        public static string KeyOf(Exception e) =>
            e == null ? KeyOf(null, null) : KeyOf(e.GetBaseException().GetType().FullName, e.StackTrace);
    }

    /// <summary>
    /// Whether the last session ended cleanly (issue #1009): a marker file is
    /// written at start and deleted on quit, so one still there at the next
    /// start means the game crashed or was killed, and its log is in
    /// <c>Player-prev.log</c>. Unity-free, tested in .NET.
    /// </summary>
    public static class SessionMarker
    {
        public const string FileName = "session-running";

        /// <summary>
        /// Starts a session in <paramref name="folder"/>: true when the last
        /// one did not end cleanly. Never throws: a folder that cannot be
        /// written only loses the check.
        /// </summary>
        public static bool Begin(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, FileName);
                bool unclean = File.Exists(path);
                File.WriteAllText(path, DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                return unclean;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return false;
            }
        }

        /// <summary>Ends the session cleanly.</summary>
        public static void End(string folder)
        {
            try
            {
                string path = Path.Combine(folder, FileName);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
            }
        }
    }
}
