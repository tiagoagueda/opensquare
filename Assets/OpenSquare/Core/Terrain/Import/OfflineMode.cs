using System;
using System.IO;
using System.Threading;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// A download was refused because the game runs with <c>-osoffline</c>
    /// (issue #1239). It is an IOException that is not an
    /// <see cref="OverpassUnavailableException"/>: the part of the build that
    /// wanted the download loses only that part (a street square, the
    /// buildings), as when a server fails, and the import goes on with what is
    /// cached. A part nothing can do without (the elevation, the water) stops
    /// the build with this message.
    /// </summary>
    public sealed class OfflineRefusedException : IOException
    {
        public OfflineRefusedException(string wanted)
            : base(OfflineMode.Message(wanted))
        {
            Wanted = wanted;
        }

        /// <summary>What was asked for (an address, or a name and an address).</summary>
        public string Wanted { get; }
    }

    /// <summary>
    /// The developer switch <c>-osoffline</c> (issue #1239): while it is on,
    /// nothing opens a connection during a map build. Every download path
    /// (<see cref="SystemHttp"/> for elevation, Overpass, geology and plots,
    /// <see cref="ResumableDownload"/> for Geofabrik, the place picker's map
    /// tiles and place search) asks here first and is refused with one
    /// message naming what it wanted. Unity-free; set by
    /// <see cref="MapServices.UseImportSwitches"/>.
    /// </summary>
    public static class OfflineMode
    {
        static volatile bool s_Enabled;
        static int s_Refusals;

        /// <summary>Whether downloads are refused.</summary>
        public static bool Enabled => s_Enabled;

        /// <summary>How many downloads were refused since the switch was set.</summary>
        public static int Refusals => Volatile.Read(ref s_Refusals);

        /// <summary>Turns the switch on or off, and counts again from none.</summary>
        public static void Use(bool offline)
        {
            s_Enabled = offline;
            Interlocked.Exchange(ref s_Refusals, 0);
        }

        /// <summary>The one line a refusal gives, in English, for the log.</summary>
        public static string Message(string wanted) => "-osoffline: not downloading " + wanted;

        /// <summary>Throws <see cref="OfflineRefusedException"/> when offline; else nothing.</summary>
        /// <param name="wanted">What the caller would have downloaded: its address, with a name when that helps.</param>
        public static void ThrowIfOffline(string wanted)
        {
            if (!s_Enabled) return;
            Interlocked.Increment(ref s_Refusals);
            throw new OfflineRefusedException(wanted);
        }

        /// <summary>For callers that do not throw (the menu's tiles and place search): true, with the line to log, when offline.</summary>
        public static bool TryRefuse(string wanted, out string message)
        {
            message = null;
            if (!s_Enabled) return false;
            Interlocked.Increment(ref s_Refusals);
            message = Message(wanted);
            return true;
        }
    }
}
