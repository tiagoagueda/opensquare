using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Net
{
    /// <summary>
    /// The last few hundred state-hash lines of a multiplayer game, kept in
    /// memory for the desync report instead of being written to the player
    /// log once a second for every player (#1024). Written from the main
    /// thread; read when a report is made.
    /// </summary>
    public static class HashTrace
    {
        /// <summary>How many lines are kept; older ones are dropped.</summary>
        public const int Capacity = 400;

        static readonly Queue<string> s_Lines = new Queue<string>();

        /// <summary>When true each line is also written to the player log (the -osnetlog switch).</summary>
        public static bool Verbose;

        /// <summary>Raised with each line when <see cref="Verbose"/> is set.</summary>
        public static event System.Action<string> Logged;

        public static int Count
        {
            get { lock (s_Lines) { return s_Lines.Count; } }
        }

        /// <summary>Keeps one line, dropping the oldest past <see cref="Capacity"/>.</summary>
        public static void Add(string line)
        {
            if (line == null)
            {
                return;
            }

            lock (s_Lines)
            {
                s_Lines.Enqueue(line);
                while (s_Lines.Count > Capacity)
                {
                    s_Lines.Dequeue();
                }
            }

            if (Verbose)
            {
                Logged?.Invoke(line);
            }
        }

        /// <summary>A hash another player reported.</summary>
        public static void Reported(int player, long turn, ulong hash) =>
            Add("player " + player.ToString(CultureInfo.InvariantCulture) + " reports turn " + turn.ToString(CultureInfo.InvariantCulture)
                + " hash " + hash.ToString("x16", CultureInfo.InvariantCulture));

        /// <summary>This machine's own hash.</summary>
        public static void Local(long turn, ulong tick, ulong hash) =>
            Add("turn " + turn.ToString(CultureInfo.InvariantCulture) + " tick " + tick.ToString(CultureInfo.InvariantCulture)
                + " hash " + hash.ToString("x16", CultureInfo.InvariantCulture));

        /// <summary>The kept lines, oldest first.</summary>
        public static string[] Snapshot()
        {
            lock (s_Lines)
            {
                return s_Lines.ToArray();
            }
        }

        public static void Clear()
        {
            lock (s_Lines)
            {
                s_Lines.Clear();
            }
        }
    }
}
