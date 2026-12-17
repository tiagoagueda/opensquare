using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// A small water body (a pond) kept with its outline, so it is drawn to that outline and not as squares of
    /// the 8 m water grid (issue #1117). The grid still holds the pond's water for everything that reads it
    /// (boats, building, flooding); only the picture is drawn from the outline. Plain numbers only (x and z in
    /// metres), so it is tested without Unity.
    /// </summary>
    public sealed class WaterPond
    {
        /// <summary>The level of the water, metres.</summary>
        public float Surface;

        /// <summary>The rings of the outline, each as x, z pairs, filled even-odd: an island is a ring inside another.</summary>
        public readonly List<float[]> Rings = new List<float[]>();

        /// <summary>The box round the rings: min x, min z, max x, max z.</summary>
        public float MinX, MinZ, MaxX, MaxZ;

        /// <summary>Works out the box round the rings.</summary>
        public void UpdateBounds()
        {
            MinX = MinZ = float.MaxValue;
            MaxX = MaxZ = float.MinValue;
            foreach (float[] ring in Rings)
            {
                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    MinX = Math.Min(MinX, ring[i]);
                    MaxX = Math.Max(MaxX, ring[i]);
                    MinZ = Math.Min(MinZ, ring[i + 1]);
                    MaxZ = Math.Max(MaxZ, ring[i + 1]);
                }
            }
        }

        /// <summary>True when the point is in the water of the pond: the same even-odd test the water grid is filled with.</summary>
        public bool Contains(float x, float z)
        {
            if (x < MinX || x > MaxX || z < MinZ || z > MaxZ) return false;
            bool inside = false;
            foreach (float[] ring in Rings)
            {
                int n = ring.Length / 2;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    float ax = ring[2 * i], az = ring[2 * i + 1], cx = ring[2 * j], cz = ring[2 * j + 1];
                    if ((az > z) != (cz > z) && x < (cx - ax) * (z - az) / (cz - az) + ax) inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>The area inside the first ring, square metres (the outside of the pond; islands are not taken off).</summary>
        public float OuterArea => Rings.Count == 0 ? 0f : Math.Abs(WaterPonds.SignedArea(Rings[0]));
    }

    /// <summary>What counts as a pond, how one is cut into triangles, and the file that keeps them with a map.</summary>
    public static class WaterPonds
    {
        /// <summary>A water area no wider than this, metres, is a pond: level at its lowest rim, and drawn to its outline.</summary>
        public const float MaxExtent = 120f;

        /// <summary>A pond smaller than this, square metres, is not drawn: less than about 4 m across is too small to see from a city camera.</summary>
        public const float MinDrawnArea = 16f;

        /// <summary>The most points of one ring that are cut into triangles; a longer ring is thinned to fit.</summary>
        public const int MaxRingPoints = 2000;

        /// <summary>The area inside a ring of x, z pairs, square metres: positive when it runs counter-clockwise on an x-right, z-up plan.</summary>
        public static float SignedArea(float[] ring)
        {
            double sum = 0.0;
            int n = ring.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++) sum += (double)ring[2 * j] * ring[2 * i + 1] - (double)ring[2 * i] * ring[2 * j + 1];
            return (float)(sum * 0.5);
        }

        /// <summary>
        /// Cuts the first ring of a pond into triangles by ear clipping, as indices into the ring's points (the
        /// closing point that repeats the first is not a point of its own). Every triangle runs clockwise seen from
        /// above on an x-right, z-up plan, as the water mesh wants. Returns false when the ring has no area.
        /// </summary>
        public static bool Triangulate(float[] ring, List<int> triangles)
        {
            if (ring == null || ring.Length < 6) return false;
            int count = ring.Length / 2;
            if (ring[0] == ring[2 * count - 2] && ring[1] == ring[2 * count - 1]) count--;
            if (count < 3) return false;

            float area = SignedArea(ring);
            if (Math.Abs(area) < 1e-4f) return false;

            // Points to clip, counter-clockwise; thinned when the ring is longer than the limit.
            int stride = (count + MaxRingPoints - 1) / MaxRingPoints;
            var index = new List<int>();
            for (int i = 0; i < count; i += stride) index.Add(i);
            if (index.Count < 3) return false;
            if (area < 0f) index.Reverse();

            int guard = index.Count * index.Count + 8;
            while (index.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int k = 0; k < index.Count; k++)
                {
                    int ia = index[(k + index.Count - 1) % index.Count], ib = index[k], ic = index[(k + 1) % index.Count];
                    if (!IsEar(ring, index, ia, ib, ic)) continue;
                    AddTriangle(ring, triangles, ia, ib, ic);
                    index.RemoveAt(k);
                    clipped = true;
                    break;
                }

                if (!clipped)
                {
                    // A ring that crosses itself has no ear: drop a point and carry on, rather than stop.
                    index.RemoveAt(0);
                }
            }

            if (index.Count == 3) AddTriangle(ring, triangles, index[0], index[1], index[2]);
            return true;
        }

        static void AddTriangle(float[] ring, List<int> triangles, int a, int b, int c)
        {
            // Counter-clockwise in, so swap two to run clockwise from above.
            if (Cross(ring, a, b, c) <= 0f) return;
            triangles.Add(a);
            triangles.Add(c);
            triangles.Add(b);
        }

        static float Cross(float[] ring, int a, int b, int c) =>
            (ring[2 * b] - ring[2 * a]) * (ring[2 * c + 1] - ring[2 * a + 1]) - (ring[2 * b + 1] - ring[2 * a + 1]) * (ring[2 * c] - ring[2 * a]);

        static bool IsEar(float[] ring, List<int> index, int a, int b, int c)
        {
            if (Cross(ring, a, b, c) <= 1e-6f) return false;
            foreach (int p in index)
            {
                if (p == a || p == b || p == c) continue;
                if ((ring[2 * p] == ring[2 * a] && ring[2 * p + 1] == ring[2 * a + 1])
                    || (ring[2 * p] == ring[2 * b] && ring[2 * p + 1] == ring[2 * b + 1])
                    || (ring[2 * p] == ring[2 * c] && ring[2 * p + 1] == ring[2 * c + 1])) continue;
                if (Cross(ring, a, b, p) >= 0f && Cross(ring, b, c, p) >= 0f && Cross(ring, c, a, p) >= 0f) return false;
            }

            return true;
        }

        // ------------------------------------------------------------------ the file

        /// <summary>The file of ponds, in the map's water folder, beside the lines.</summary>
        public const string FileName = "ponds.bin";

        const uint Magic = 0x5057534F; // "OSWP"
        const int Version = 1;

        /// <summary>The most ponds, rings and points a file may hold: a count the file cannot back is refused.</summary>
        const int MaxPonds = 1000000, MaxRings = 10000, MaxPoints = 1000000;

        /// <summary>Saves ponds into the folder (made if it is not there). With none, no file is written and an old one is removed.</summary>
        public static void Write(string waterFolder, IReadOnlyList<WaterPond> ponds)
        {
            string path = Path.Combine(waterFolder, FileName);
            if (ponds == null || ponds.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }

            Directory.CreateDirectory(waterFolder);
            using var writer = new BinaryWriter(new DeflateStream(File.Create(path), CompressionLevel.Optimal));
            writer.Write(Magic);
            writer.Write(Version);
            writer.Write(ponds.Count);
            foreach (WaterPond pond in ponds)
            {
                writer.Write(pond.Surface);
                writer.Write(pond.Rings.Count);
                foreach (float[] ring in pond.Rings)
                {
                    writer.Write(ring.Length / 2);
                    foreach (float v in ring) writer.Write(v);
                }
            }
        }

        /// <summary>The ponds in a map's water folder; none when it has no file (a map imported before ponds were kept).</summary>
        public static List<WaterPond> Read(string waterFolder)
        {
            var ponds = new List<WaterPond>();
            string path = Path.Combine(waterFolder, FileName);
            if (!File.Exists(path)) return ponds;

            // Unity's Mono reports bad compressed data as a bare IOException where .NET says InvalidDataException:
            // either way the file is not one this version can read.
            try { return ReadFile(path, ponds); }
            catch (IOException e)
            {
                throw new InvalidDataException($"{path} is not a water ponds file this version can read.", e);
            }
        }

        static List<WaterPond> ReadFile(string path, List<WaterPond> ponds)
        {
            using var reader = new BinaryReader(new DeflateStream(File.OpenRead(path), CompressionMode.Decompress));
            if (reader.ReadUInt32() != Magic || reader.ReadInt32() > Version)
            {
                throw new InvalidDataException($"{path} is not a water ponds file this version can read.");
            }

            int count = reader.ReadInt32();
            if (count < 0 || count > MaxPonds) throw new InvalidDataException($"{path} gives {count} ponds.");
            for (int p = 0; p < count; p++)
            {
                var pond = new WaterPond { Surface = reader.ReadSingle() };
                int rings = reader.ReadInt32();
                if (rings < 0 || rings > MaxRings) throw new InvalidDataException($"{path} gives a pond {rings} rings.");
                for (int r = 0; r < rings; r++)
                {
                    int points = reader.ReadInt32();
                    if (points < 0 || points > MaxPoints) throw new InvalidDataException($"{path} gives a ring {points} points.");
                    var ring = new float[points * 2];
                    for (int i = 0; i < ring.Length; i++) ring[i] = reader.ReadSingle();
                    pond.Rings.Add(ring);
                }

                pond.UpdateBounds();
                ponds.Add(pond);
            }

            return ponds;
        }
    }
}
