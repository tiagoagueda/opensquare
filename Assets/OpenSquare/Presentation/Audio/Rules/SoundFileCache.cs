using System;
using System.IO;
using System.Security.Cryptography;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>The copies of packed sounds on disk, which Unity needs to read them (#1935).</summary>
    public static class SoundFileCache
    {
        /// <summary>
        /// Makes sure a file holds exactly <paramref name="bytes"/> and returns
        /// its path: <paramref name="path"/>, or a name of its own beside it
        /// while the older copy there is still in use.
        /// </summary>
        public static string Put(string path, byte[] bytes)
        {
            try
            {
                Write(path, bytes);
                return path;
            }
            catch (IOException) when (File.Exists(path))
            {
                string own = Path.Combine(Path.GetDirectoryName(path), $"{Path.GetFileNameWithoutExtension(path)}~{Hash(bytes)}{Path.GetExtension(path)}");
                Write(own, bytes);
                return own;
            }
        }

        static void Write(string path, byte[] bytes)
        {
            if (Holds(path, bytes)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, bytes);
        }

        /// <summary>Compared whole: an edited sound often keeps its length.</summary>
        static bool Holds(string path, byte[] bytes)
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length == bytes.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        }

        static string Hash(byte[] bytes)
        {
            using SHA256 sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes), 0, 8).Replace("-", string.Empty).ToLowerInvariant();
        }
    }
}
