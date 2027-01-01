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

            Clip(ring, index, triangles);
            return true;
        }

        /// <summary>Clips a counter-clockwise run of point indices into triangles (clockwise from above), added to the list.</summary>
        static void Clip(float[] ring, List<int> index, List<int> triangles)
        {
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
        }

        /// <summary>
        /// Cuts a whole pond into triangles with its islands left out (issue #1117): the rings are filled even-odd,
        /// so a ring inside the outline is a hole, a ring inside a hole is water again, and so on. Each hole is bridged
        /// into the outline it lies in, and the joined outline is ear clipped. The points of the triangles are added
        /// to <paramref name="points"/> as x, z pairs (a point at a bridge appears twice) and the triangles are
        /// indices into those pairs, counted from the pairs already in the list. Each ring is thinned to
        /// <see cref="MaxRingPoints"/>, so the work stays bounded. Returns false when no ring has an area.
        /// </summary>
        public static bool Triangulate(WaterPond pond, List<float> points, List<int> triangles)
        {
            if (pond == null || pond.Rings.Count == 0) return false;
            var rings = new List<float[]>();
            foreach (float[] raw in pond.Rings)
            {
                float[] thin = Thin(raw);
                if (thin != null) rings.Add(thin);
            }

            int n = rings.Count;
            if (n == 0) return false;

            // How many other rings each ring lies in: even is an outline of water, odd is an island.
            var depth = new int[n];
            var parent = new int[n];
            for (int i = 0; i < n; i++)
            {
                parent[i] = -1;
                for (int j = 0; j < n; j++)
                {
                    if (i == j || !RingContains(rings[j], rings[i][0], rings[i][1])) continue;
                    depth[i]++;
                }
            }

            for (int i = 0; i < n; i++)
            {
                if ((depth[i] & 1) == 0) continue;
                float best = float.MaxValue;
                for (int j = 0; j < n; j++)
                {
                    if (depth[j] != depth[i] - 1 || !RingContains(rings[j], rings[i][0], rings[i][1])) continue;
                    float area = Math.Abs(SignedArea(rings[j]));
                    if (area < best) { best = area; parent[i] = j; }
                }
            }

            bool any = false;
            var combined = new List<float>();
            var holes = new List<List<int>>();
            for (int o = 0; o < n; o++)
            {
                if ((depth[o] & 1) != 0) continue;
                combined.Clear();
                holes.Clear();
                var poly = new List<int>();
                AddRing(rings[o], combined, poly, counterClockwise: true);
                for (int h = 0; h < n; h++)
                {
                    if (parent[h] != o) continue;
                    var hole = new List<int>();
                    AddRing(rings[h], combined, hole, counterClockwise: false);
                    holes.Add(hole);
                }

                float[] all = combined.ToArray();
                // The rightmost hole first, as each bridge then cannot cross a hole still to come.
                holes.Sort((a, b) => MaxX(all, b).CompareTo(MaxX(all, a)));
                for (int h = 0; h < holes.Count; h++) Bridge(all, poly, holes[h], holes, h);

                int before = triangles.Count, offset = points.Count / 2;
                Clip(all, poly, triangles);
                if (triangles.Count == before) continue;
                for (int t = before; t < triangles.Count; t++) triangles[t] += offset;
                points.AddRange(all);
                any = true;
            }

            return any;
        }

        /// <summary>The ring without its closing point, thinned to the limit; null when it has no area.</summary>
        static float[] Thin(float[] ring)
        {
            if (ring == null || ring.Length < 6) return null;
            int count = ring.Length / 2;
            if (ring[0] == ring[2 * count - 2] && ring[1] == ring[2 * count - 1]) count--;
            if (count < 3 || Math.Abs(SignedArea(ring)) < 1e-4f) return null;
            int stride = (count + MaxRingPoints - 1) / MaxRingPoints;
            var thin = new List<float>();
            for (int i = 0; i < count; i += stride)
            {
                thin.Add(ring[2 * i]);
                thin.Add(ring[2 * i + 1]);
            }

            return thin.Count >= 6 ? thin.ToArray() : null;
        }

        /// <summary>Adds a ring's points, and their indices in the wanted direction (counter-clockwise or clockwise on an x-right, z-up plan).</summary>
        static void AddRing(float[] ring, List<float> combined, List<int> index, bool counterClockwise)
        {
            int start = combined.Count / 2, count = ring.Length / 2;
            combined.AddRange(ring);
            for (int i = 0; i < count; i++) index.Add(start + i);
            if ((SignedArea(ring) > 0f) != counterClockwise) index.Reverse();
        }

        static float MaxX(float[] all, List<int> hole)
        {
            float max = float.MinValue;
            foreach (int i in hole) max = Math.Max(max, all[2 * i]);
            return max;
        }

        /// <summary>True when the point is inside one ring (even-odd with that ring alone).</summary>
        static bool RingContains(float[] ring, float x, float z)
        {
            bool inside = false;
            int n = ring.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float ax = ring[2 * i], az = ring[2 * i + 1], cx = ring[2 * j], cz = ring[2 * j + 1];
                if ((az > z) != (cz > z) && x < (cx - ax) * (z - az) / (cz - az) + ax) inside = !inside;
            }

            return inside;
        }

        /// <summary>
        /// Joins a hole (clockwise) into the outline (counter-clockwise) along a cut from the hole's rightmost point
        /// to the nearest outline point it can see: no edge of the outline or of any hole not yet joined is crossed.
        /// </summary>
        static void Bridge(float[] all, List<int> poly, List<int> hole, List<List<int>> holes, int self)
        {
            int m = 0;
            for (int i = 1; i < hole.Count; i++)
            {
                if (all[2 * hole[i]] > all[2 * hole[m]]) m = i;
            }

            int mi = hole[m];
            float mx = all[2 * mi], mz = all[2 * mi + 1];
            int best = -1, nearest = -1;
            float bestD = float.MaxValue, nearestD = float.MaxValue;
            for (int k = 0; k < poly.Count; k++)
            {
                int v = poly[k];
                float dx = all[2 * v] - mx, dz = all[2 * v + 1] - mz;
                float d = dx * dx + dz * dz;
                if (d < nearestD) { nearestD = d; nearest = k; }
                if (d >= bestD) continue;
                if (CutIsClear(all, poly, holes, self, mx, mz, all[2 * v], all[2 * v + 1])) { bestD = d; best = k; }
            }

            // Nothing seen (a ring that crosses itself): join to the nearest point rather than leave the island filled.
            int at = best >= 0 ? best : nearest;
            if (at < 0) return;
            var joined = new List<int>(hole.Count + 2);
            for (int i = 0; i < hole.Count; i++) joined.Add(hole[(m + i) % hole.Count]);
            joined.Add(mi);
            joined.Add(poly[at]);
            poly.InsertRange(at + 1, joined);
        }

        static bool CutIsClear(float[] all, List<int> poly, List<List<int>> holes, int self, float ax, float az, float bx, float bz)
        {
            if (Crosses(all, poly, ax, az, bx, bz)) return false;
            for (int h = self; h < holes.Count; h++)
            {
                if (Crosses(all, holes[h], ax, az, bx, bz)) return false;
            }

            return true;
        }

        /// <summary>True when the segment a-b properly crosses an edge of the closed run of points (touching at an end does not count).</summary>
        static bool Crosses(float[] all, List<int> run, float ax, float az, float bx, float bz)
        {
            int n = run.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float cx = all[2 * run[j]], cz = all[2 * run[j] + 1], dx = all[2 * run[i]], dz = all[2 * run[i] + 1];
                if ((cx == ax && cz == az) || (cx == bx && cz == bz) || (dx == ax && dz == az) || (dx == bx && dz == bz)) continue;
                float d1 = Side(ax, az, bx, bz, cx, cz), d2 = Side(ax, az, bx, bz, dx, dz);
                float d3 = Side(cx, cz, dx, dz, ax, az), d4 = Side(cx, cz, dx, dz, bx, bz);
                if (((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f))) return true;
            }

            return false;
        }

        static float Side(float ax, float az, float bx, float bz, float px, float pz) => (bx - ax) * (pz - az) - (bz - az) * (px - ax);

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

        /// <summary>The file of the lakes and reservoirs wider than a pond, in the same form (issue #1814): not drawn from their outlines, only known as still water.</summary>
        public const string LakesFileName = "lakes.bin";

        const uint Magic = 0x5057534F; // "OSWP"
        const int Version = 1;

        /// <summary>The most ponds, rings and points a file may hold: a count the file cannot back is refused.</summary>
        const int MaxPonds = 1000000, MaxRings = 10000, MaxPoints = 1000000;

        /// <summary>Saves ponds into the folder (made if it is not there). With none, no file is written and an old one is removed.</summary>
        public static void Write(string waterFolder, IReadOnlyList<WaterPond> ponds, string fileName = FileName)
        {
            string path = Path.Combine(waterFolder, fileName);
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
        public static List<WaterPond> Read(string waterFolder, string fileName = FileName)
        {
            var ponds = new List<WaterPond>();
            string path = Path.Combine(waterFolder, fileName);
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
