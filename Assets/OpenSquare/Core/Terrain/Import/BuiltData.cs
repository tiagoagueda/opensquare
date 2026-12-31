using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// The hash of what a real map was built from beside its ground, as far as
    /// a running game reads it from the map's folder (issue #1819): the climate,
    /// the water's lines, surfaces and coastlines, the rivers' mean flows, the
    /// category layers (land use, cover, protected areas, geology, territory),
    /// the municipalities, the dams and the plots. <c>map.json</c> keeps it as
    /// "Data", so that players who built the same place on different days, or
    /// with different versions of the game, are not taken to have the same map.
    /// Plan positions count to a decimetre and levels not at all: those come
    /// from sums over the elevation whose last digit may differ between
    /// machines. Everything is hashed as read, never as packed on disk, and
    /// what has no order of its own is sorted first.
    /// Unity-free, tested in .NET.
    /// </summary>
    public sealed class BuiltData
    {
        const string Version = "2";

        ulong m_Hash = 14695981039346656037UL;

        void Byte(byte b) => m_Hash = unchecked((m_Hash ^ b) * 1099511628211UL);

        public void Add(int value)
        {
            for (int i = 0; i < 4; i++) Byte((byte)(value >> (8 * i)));
        }

        public void Add(long value)
        {
            Add((int)value);
            Add((int)(value >> 32));
        }

        void Add(ulong value) => Add(unchecked((long)value));

        /// <summary>A length or position, metres, or another figure to a tenth; NaN ("not tagged") is a value of its own.</summary>
        public void Add(float metres) => Add(Tenths(metres));

        // A cast of NaN or of a number too big gives other values on other processors.
        static int Tenths(double value) => double.IsNaN(value) ? int.MinValue : (int)Math.Round(Math.Min(Math.Max(value * 10, -2e9), 2e9));

        /// <summary>A text; its line endings do not count, and none is not the same as an empty one.</summary>
        public void Add(string text)
        {
            if (text == null)
            {
                Add(-1);
                return;
            }

            text = text.Replace("\r", string.Empty);
            Add(text.Length);
            foreach (char c in text)
            {
                Byte((byte)c);
                Byte((byte)(c >> 8));
            }
        }

        /// <summary>The outlines of lakes or ponds.</summary>
        public void Add(IReadOnlyList<WaterPond> ponds)
        {
            Add(ponds.Count);
            foreach (WaterPond pond in ponds)
            {
                Add(pond.Rings.Count);
                foreach (float[] ring in pond.Rings)
                {
                    Add(ring.Length);
                    foreach (float v in ring) Add(v);
                }
            }
        }

        /// <summary>
        /// The water surfaces of the map, whether lakes or rivers, tagged or not. Only the stretches of their outlines
        /// within the box count: a river's surface can go on far beyond the map.
        /// </summary>
        public void Add(IEnumerable<(IReadOnlyList<float[]> Rings, bool Flowing, bool Lake, float Level, bool Covers)> surfaces,
            float minX, float minZ, float maxX, float maxZ)
        {
            var each = new List<ulong>();
            foreach ((IReadOnlyList<float[]> rings, bool flowing, bool lake, float level, bool covers) in surfaces)
            {
                List<ulong> edges = Edges(rings, closed: true, minX, minZ, maxX, maxZ);
                if (edges.Count == 0 && !covers) continue;
                var one = new BuiltData();
                one.Add((flowing ? 1 : 0) + (lake ? 2 : 0) + (covers ? 4 : 0));
                one.Add(level);
                one.AddSorted(edges);
                each.Add(one.m_Hash);
            }

            AddSorted(each);
        }

        /// <summary>Lines whose order and direction do not matter, such as coastlines, each as x, z pairs: their stretches within the box.</summary>
        public void AddLines(IReadOnlyList<float[]> lines, float minX, float minZ, float maxX, float maxZ) =>
            AddSorted(Edges(lines, closed: false, minX, minZ, maxX, maxZ));

        static List<ulong> Edges(IReadOnlyList<float[]> lines, bool closed, float minX, float minZ, float maxX, float maxZ)
        {
            var edges = new List<ulong>();
            foreach (float[] line in lines)
            {
                int points = line.Length / 2;
                for (int i = closed ? 0 : 1; i < points; i++)
                {
                    int from = i == 0 ? points - 1 : i - 1; // an outline closes itself
                    float ax = line[2 * from], az = line[2 * from + 1], bx = line[2 * i], bz = line[2 * i + 1];
                    if (Math.Max(ax, bx) < minX || Math.Min(ax, bx) > maxX || Math.Max(az, bz) < minZ || Math.Min(az, bz) > maxZ) continue;
                    (int x, int z) a = (Tenths(ax), Tenths(az)), b = (Tenths(bx), Tenths(bz));
                    int order = a.CompareTo(b);
                    if (order == 0) continue;
                    if (order > 0) (a, b) = (b, a);
                    var edge = new BuiltData();
                    edge.Add(a.x);
                    edge.Add(a.z);
                    edge.Add(b.x);
                    edge.Add(b.z);
                    edges.Add(edge.m_Hash);
                }
            }

            return edges;
        }

        void AddSorted(List<ulong> hashes)
        {
            hashes.Sort();
            Add(hashes.Count);
            foreach (ulong hash in hashes) Add(hash);
        }

        /// <summary>A category layer's cells at full size, tile by tile; a tile of nothing but the background is as good as none.</summary>
        public void AddLayer(string name, int cellFactor, byte background, IEnumerable<(int X, int Z, byte[] Cells)> tiles)
        {
            Add(name);
            Add(cellFactor);
            Add((int)background);
            var sorted = new List<(int Z, int X, ulong Hash)>();
            foreach ((int x, int z, byte[] cells) in tiles)
            {
                if (Array.TrueForAll(cells, c => c == background)) continue;
                var one = new BuiltData();
                foreach (byte cell in cells) one.Byte(cell);
                sorted.Add((z, x, one.m_Hash));
            }

            sorted.Sort();
            Add(sorted.Count);
            foreach ((int z, int x, ulong hash) in sorted)
            {
                Add(z);
                Add(x);
                Add(hash);
            }
        }

        /// <summary>A river's name and mean flow, m³/s (NaN for none), at a point on it.</summary>
        public void AddRiverMean(string name, float x, float z, double mean)
        {
            Add(name);
            Add(x);
            Add(z);
            Add(double.IsNaN(mean) ? -1L : (long)Math.Round(Math.Min(mean, 1e9) * 1000));
        }

        /// <summary>The dams that hold back water; not their full levels, which come from the elevation.</summary>
        public void Add(IReadOnlyList<MapDamSite> dams)
        {
            Add(dams.Count);
            foreach (MapDamSite dam in dams)
            {
                Add(dam.OsmId);
                Add(dam.Kind);
                Add(dam.ReservoirId);
                Add(dam.HeightM);
                Add(dam.PowerMW);
                Add(dam.Type.HasValue ? (int)dam.Type.Value : -1);
                Add((int)dam.Purposes);
                Add(dam.Xs.Length);
                foreach (float x in dam.Xs) Add(x);
                foreach (float z in dam.Zs) Add(z);
            }
        }

        /// <summary>The land parcels.</summary>
        public void Add(IReadOnlyList<RealPlot> plots)
        {
            Add(plots.Count);
            foreach (RealPlot plot in plots)
            {
                Add(plot.Id);
                Add((int)plot.Source);
                Add(plot.Ring.Length);
                foreach (float v in plot.Ring) Add(v);
            }
        }

        public override string ToString() => Version + "-" + m_Hash.ToString("x16", CultureInfo.InvariantCulture);

        // "Data" is the last of map.json's values, or in a map built before not there at all.
        // A map of 0.1.0-rc.1 far from the few zones it knew has a nautical one ("Etc/GMT-9" for Tokyo), and no "Hazards".
        static readonly Regex s_Field = new Regex(",\\s*(\"Data\"\\s*:\\s*\"[^\"]*\"|\"TimeZone\"\\s*:\\s*\"[^\"]*\"|\"Hazards\"\\s*:\\s*\"\")", RegexOptions.CultureInvariant);

        /// <summary>
        /// Whether two <c>map.json</c> texts are the same place but for what it was built from and with: another climate, other
        /// rivers, or the time zone an older version of the game gave it.
        /// </summary>
        public static bool DiffersInDataOnly(string one, string other) =>
            one != null && other != null && Plain(one) != Plain(other) && Without(one) == Without(other);

        static string Plain(string text) => text.Replace("\r", string.Empty);

        static string Without(string text) => s_Field.Replace(Plain(text), string.Empty);
    }
}
