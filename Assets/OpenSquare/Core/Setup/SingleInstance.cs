using System;
using System.IO;
using System.Text;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// One copy of the game per player profile (#1026). A plain launch, with none of the game's own
    /// <c>-os...</c> options and not in batch mode, claims a lock file in the profile folder and keeps
    /// it open while the game runs; a second plain launch finds it taken, brings the first window
    /// forward and quits, so two copies never write the same settings file and saves. Launches with
    /// options (HUD scripts, CI checks, a host and a joiner on one machine, a server) are left alone,
    /// as Unity's <c>forceSingleInstance</c> would not. The lock is an open file, not a marker: the
    /// system lets go of it when the game ends, crash included. Unity-free, tested in .NET.
    /// </summary>
    public sealed class SingleInstance : IDisposable
    {
        public const string LockFileName = "instance.lock";
        public const string HolderFileName = "instance.pid";

        FileStream m_Lock;

        SingleInstance(FileStream lockFile)
        {
            m_Lock = lockFile;
        }

        /// <summary>True when a launch with these arguments is held to one copy.</summary>
        public static bool Applies(string[] args, bool batchMode)
        {
            if (batchMode) return false;
            if (args == null) return true;
            // args[0] is the program itself.
            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg != null && arg.StartsWith("-os", StringComparison.OrdinalIgnoreCase)) return false;
            }

            return true;
        }

        /// <summary>
        /// Claims the profile in <paramref name="folder"/> for process <paramref name="processId"/>.
        /// Null when another copy holds it; <paramref name="holder"/> is then that copy's process id,
        /// or 0 when unknown. A folder the claim cannot be made in at all (no right to write there)
        /// gives a claim that holds nothing, so the game still starts.
        /// </summary>
        public static SingleInstance TryClaim(string folder, int processId, out int holder)
        {
            holder = 0;
            string lockPath = Path.Combine(folder, LockFileName);
            FileStream lockFile;
            try
            {
                Directory.CreateDirectory(folder);
                lockFile = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                holder = ReadHolder(folder);
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return new SingleInstance(null);
            }

            try
            {
                File.WriteAllText(Path.Combine(folder, HolderFileName), processId.ToString(System.Globalization.CultureInfo.InvariantCulture), Encoding.ASCII);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // The claim holds without it; a second copy just cannot name this one.
            }

            return new SingleInstance(lockFile);
        }

        static int ReadHolder(string folder)
        {
            try
            {
                string text = File.ReadAllText(Path.Combine(folder, HolderFileName), Encoding.ASCII).Trim();
                return text.Length <= 10 && int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int pid) ? pid : 0;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return 0;
            }
        }

        /// <summary>True when this claim holds the lock (false for one that could not be made).</summary>
        public bool Holds => m_Lock != null;

        public void Dispose()
        {
            m_Lock?.Dispose();
            m_Lock = null;
        }
    }
}
