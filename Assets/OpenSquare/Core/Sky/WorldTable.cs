using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace OpenSquare.Core.Sky
{
    /// <summary>
    /// The world tables shipped in <c>Resources/Data</c> that say what a place
    /// is like: its climate and hazards (<see cref="WorldClimate"/>) and its
    /// clocks (<see cref="WorldTimeZones"/>). Unity reads resources on its main
    /// thread only, and a map may be built on another, so the packed bytes are
    /// taken in when the game starts and unpacked at the first question.
    /// </summary>
    static class WorldTable
    {
        public const string Climate = "Data/world_climate", TimeZones = "Data/time_zones";

        static byte[] s_Climate, s_TimeZones;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Preload()
        {
            s_Climate = Load(Climate);
            s_TimeZones = Load(TimeZones);
        }

        static byte[] Load(string path) => Resources.Load<TextAsset>(path)?.bytes;

        /// <summary>A table's unpacked bytes, or null when the build has none.</summary>
        public static BinaryReader Open(string path)
        {
            byte[] packed = (path == Climate ? s_Climate : s_TimeZones) ?? Load(path);
            if (packed == null) return null;
            var plain = new MemoryStream(packed.Length * 4);
            using (var input = new MemoryStream(packed))
            using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
            {
                inflate.CopyTo(plain);
            }

            plain.Position = 0;
            return new BinaryReader(plain);
        }
    }
}
