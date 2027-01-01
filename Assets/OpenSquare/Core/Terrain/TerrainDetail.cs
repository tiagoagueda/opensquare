using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// One block of the detail layer (issue #1084): a leaf of a tile's
    /// quadtree, a square of <see cref="Size"/> half-metres holding residual
    /// heights every <see cref="Spacing"/> half-metres, row-major
    /// (index = z * SamplesPerSide + x). Edge samples are shared with the
    /// neighbouring blocks and always agree with them.
    /// Every length here is in <em>half-metres</em> (issue #1083), the detail
    /// layer's one unit, so a 0.5 m spacing is a whole number.
    /// </summary>
    public sealed class DetailBlock
    {
        /// <summary>The block's minimum corner, in half-metres from the map's minimum corner.</summary>
        public readonly int X;
        public readonly int Z;

        /// <summary>Side in half-metres: 128 (a whole 64 m tile), 64, 32 or 16 (8 m).</summary>
        public readonly int Size;

        /// <summary>Half-metres between samples: 8, 4, 2 or 1 (4 m to 0.5 m).</summary>
        public int Spacing { get; private set; }

        /// <summary>Residuals in metres, added to layers 0 and 1 interpolated.</summary>
        public float[] Residuals { get; private set; }

        float m_Min, m_Max;
        bool m_RangeKnown;

        /// <summary>A flat block (all zeros).</summary>
        public DetailBlock(int x, int z, int size, int spacing)
        {
            X = x;
            Z = z;
            Size = size;
            Spacing = spacing;
            int n = SamplesFor(size, spacing);
            Residuals = new float[n * n];
            m_RangeKnown = true;
        }

        public DetailBlock(int x, int z, int size, int spacing, float[] residuals)
        {
            X = x;
            Z = z;
            Size = size;
            Spacing = spacing;
            Residuals = residuals;
        }

        /// <summary>Samples along each side: Size / Spacing + 1.</summary>
        public int SamplesPerSide => Size / Spacing + 1;

        public static int SamplesFor(int size, int spacing) => size / spacing + 1;

        /// <summary>The block's corner and side in metres from the map's minimum corner.</summary>
        public float MinU => X * 0.5f;
        public float MinV => Z * 0.5f;
        public float SizeMetres => Size * 0.5f;

        /// <summary>Residual at local sample (x, z).</summary>
        public float this[int x, int z] => Residuals[z * SamplesPerSide + x];

        /// <summary>Whether a point in half-metres from the map's corner is in the block, edges included.</summary>
        public bool Contains(int hx, int hz) => hx >= X && hx <= X + Size && hz >= Z && hz <= Z + Size;

        /// <summary>Residual at a point given in metres from the block's corner (0 to Size / 2), bilinear.</summary>
        public float Sample(float u, float v)
        {
            int n = SamplesPerSide;
            float step = Spacing * 0.5f;
            float gx = Clamp(u / step, 0f, n - 1);
            float gz = Clamp(v / step, 0f, n - 1);
            int i = Math.Min((int)Math.Floor(gx), n - 2);
            int j = Math.Min((int)Math.Floor(gz), n - 2);
            float fx = gx - i, fz = gz - j;
            int row = j * n + i;
            float a = Residuals[row] + (Residuals[row + 1] - Residuals[row]) * fx;
            float b = Residuals[row + n] + (Residuals[row + n + 1] - Residuals[row + n]) * fx;
            return a + (b - a) * fz;
        }

        /// <summary>Lowest and highest residual, for bounds (the renderer's culling, grading's quiet cells).</summary>
        public void Range(out float min, out float max)
        {
            if (!m_RangeKnown)
            {
                m_Min = float.MaxValue;
                m_Max = float.MinValue;
                foreach (float r in Residuals)
                {
                    if (r < m_Min) m_Min = r;
                    if (r > m_Max) m_Max = r;
                }

                m_RangeKnown = true;
            }

            min = m_Min;
            max = m_Max;
        }

        /// <summary>True when every residual is zero: the block adds nothing.</summary>
        public bool IsFlat
        {
            get
            {
                Range(out float min, out float max);
                return min == 0f && max == 0f;
            }
        }

        /// <summary>
        /// Resamples the block to a finer spacing. The finer grid holds every
        /// old sample, and the new ones are interpolated between them, so the
        /// surface does not move.
        /// </summary>
        public void Refine(int spacing)
        {
            if (spacing >= Spacing)
            {
                return;
            }

            int n = SamplesFor(Size, spacing);
            var finer = new float[n * n];
            float step = spacing * 0.5f;
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    finer[z * n + x] = Sample(x * step, z * step);
                }
            }

            Spacing = spacing;
            Residuals = finer;
            m_RangeKnown = false;
        }

        /// <summary>Resamples the block to a coarser spacing where that moves the surface by less than <paramref name="within"/> m; false where it would move more.</summary>
        internal bool Coarsen(int spacing, float within)
        {
            if (spacing <= Spacing) return true;
            int n = SamplesFor(Size, spacing), step = spacing / Spacing;
            var coarser = new float[n * n];
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++) coarser[z * n + x] = this[x * step, z * step];
            var block = new DetailBlock(X, Z, Size, spacing, coarser);
            int m = SamplesPerSide;
            float metres = Spacing * 0.5f;
            for (int z = 0; z < m; z++)
            for (int x = 0; x < m; x++)
            {
                if (Math.Abs(this[x, z] - block.Sample(x * metres, z * metres)) > within) return false;
            }

            Spacing = spacing;
            Residuals = coarser;
            m_RangeKnown = false;
            return true;
        }

        /// <summary>The four quarters of the block at its own spacing (exact copies), in the order (0,0), (1,0), (0,1), (1,1).</summary>
        internal DetailBlock[] Split()
        {
            int half = Size / 2, n = SamplesPerSide, m = SamplesFor(half, Spacing), offset = half / Spacing;
            var quarters = new DetailBlock[4];
            for (int q = 0; q < 4; q++)
            {
                int qx = q & 1, qz = q >> 1;
                var values = new float[m * m];
                for (int z = 0; z < m; z++)
                {
                    Array.Copy(Residuals, (qz * offset + z) * n + qx * offset, values, z * m, m);
                }

                quarters[q] = new DetailBlock(X + qx * half, Z + qz * half, half, Spacing, values);
            }

            return quarters;
        }

        /// <summary>Sets local sample (x, z). Write residuals only through this (or <see cref="Refine"/>): it keeps the range.</summary>
        public void Set(int x, int z, float value)
        {
            Residuals[z * SamplesPerSide + x] = value;
            m_RangeKnown = false;
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }

    /// <summary>One detail sample a writer visits (<see cref="TerrainDetail.Plan"/>), on the coarsest grid that holds it.</summary>
    public struct DetailPoint
    {
        /// <summary>The coarsest grid (half-metres) that holds the sample: the spacing it is written at.</summary>
        public int Grid;

        /// <summary>Its index on that grid, from the map's minimum corner.</summary>
        public int Sx, Sz;

        /// <summary>The spacing (half-metres) of the cell it was planned in: it stands for Spacing² / 4 square metres of ground.</summary>
        public int Spacing;

        /// <summary>The cell it was planned in (issue #1121): its minimum corner in half-metres from the map's corner, so a writer refines that cell's block, not the neighbour's, for a sample on their shared edge.</summary>
        public int CellX, CellZ;

        /// <summary>The ground it stands for, in square metres (what earthworks are priced by).</summary>
        public float Footprint => Spacing * Spacing * 0.25f;
    }

    /// <summary>
    /// One tile of the detail layer: <see cref="TerrainDetail.TileSize"/>
    /// metres square, split unevenly into blocks as H.265 splits a picture
    /// (issue #1084): a quadtree of 64, 32, 16 and 8 m blocks, each only as
    /// fine as what is in it, so one kerb in a corner refines its corner, not
    /// the whole tile.
    /// </summary>
    public sealed class DetailTile
    {
        /// <summary>Tile coordinate: the tile's corner is the map's minimum corner plus (X, Z) * TileSize.</summary>
        public readonly int X;
        public readonly int Z;

        internal Node Root;
        int m_Finest = -1;

        /// <summary>A node of the quadtree: a block, or four quarters (0,0), (1,0), (0,1), (1,1). Corner and side in half-metres.</summary>
        internal sealed class Node
        {
            public DetailBlock Leaf;
            public Node[] Children;
            public readonly int X, Z, Size;

            public Node(int x, int z, int size, DetailBlock leaf)
            {
                X = x;
                Z = z;
                Size = size;
                Leaf = leaf;
            }

            public bool Touches(float minX, float minZ, float maxX, float maxZ) =>
                X <= maxX && X + Size >= minX && Z <= maxZ && Z + Size >= minZ;

            /// <summary>The child holding a point (half-metres); on a line between children, the one after it.</summary>
            public Node Child(float hx, float hz) => Children[(hz >= Z + Size / 2 ? 2 : 0) + (hx >= X + Size / 2 ? 1 : 0)];

            public void Split()
            {
                DetailBlock[] quarters = Leaf.Split();
                Children = new Node[4];
                for (int q = 0; q < 4; q++) Children[q] = new Node(quarters[q].X, quarters[q].Z, quarters[q].Size, quarters[q]);
                Leaf = null;
            }
        }

        internal DetailTile(int x, int z, Node root)
        {
            X = x;
            Z = z;
            Root = root;
        }

        /// <summary>A flat tile: one 64 m block at 4 m.</summary>
        internal DetailTile(int x, int z) : this(x, z, null)
        {
            int size = TerrainDetail.TileHalves, hx = x * size, hz = z * size;
            Root = new Node(hx, hz, size, new DetailBlock(hx, hz, size, TerrainDetail.CoarsestSpacing));
        }

        /// <summary>The tile's blocks in a fixed order (depth first, quarters in order).</summary>
        public List<DetailBlock> Blocks
        {
            get
            {
                var blocks = new List<DetailBlock>();
                Collect(Root, blocks);
                return blocks;
            }
        }

        static void Collect(Node node, List<DetailBlock> into)
        {
            if (node.Leaf != null)
            {
                into.Add(node.Leaf);
                return;
            }

            foreach (Node child in node.Children) Collect(child, into);
        }

        public int BlockCount => Blocks.Count;

        /// <summary>Residual samples held, over every block.</summary>
        public int SampleCount
        {
            get
            {
                int count = 0;
                foreach (DetailBlock block in Blocks) count += block.Residuals.Length;
                return count;
            }
        }

        /// <summary>The finest spacing of any of its blocks, in half-metres.</summary>
        public int FinestSpacing
        {
            get
            {
                if (m_Finest < 0)
                {
                    m_Finest = int.MaxValue;
                    foreach (DetailBlock block in Blocks) m_Finest = Math.Min(m_Finest, block.Spacing);
                }

                return m_Finest;
            }
        }

        internal void Changed() => m_Finest = -1;

        /// <summary>The block holding a point in half-metres from the map's corner (clamped into the tile).</summary>
        public DetailBlock BlockAt(float hx, float hz)
        {
            Node node = Root;
            while (node.Leaf == null) node = node.Child(hx, hz);
            return node.Leaf;
        }

        /// <summary>Residual at a point given in metres from the tile's corner (0 to TileSize), bilinear in its block.</summary>
        public float Sample(float u, float v)
        {
            int corner = TerrainDetail.TileHalves;
            DetailBlock block = BlockAt(X * corner + u * 2f, Z * corner + v * 2f);
            return block.Sample(u - (block.X - X * corner) * 0.5f, v - (block.Z - Z * corner) * 0.5f);
        }

        /// <summary>Lowest and highest residual of its blocks.</summary>
        public void Range(out float min, out float max)
        {
            min = float.MaxValue;
            max = float.MinValue;
            foreach (DetailBlock block in Blocks)
            {
                block.Range(out float low, out float high);
                if (low < min) min = low;
                if (high > max) max = high;
            }
        }

        public bool IsFlat => Root.Leaf != null && Root.Leaf.IsFlat;
    }

    /// <summary>
    /// The detail layer of the ground (issue #127; "Adaptive terrain
    /// resolution" in docs/ROADMAP.md): sparse tiles of
    /// <see cref="TileSize"/> metres that split the map's cells into 4, 2, 1
    /// or 0.5 m only where something is built. Each tile holds
    /// <em>residuals</em>, heights added to layers 0 and 1 interpolated, so a
    /// new tile (all zeros) starts exactly as the coarse surface and nothing
    /// jumps, and a later coarse edit (the terraform brush) still shows through it.
    ///
    /// A tile is split unevenly into blocks (issue #1084): a quadtree of 64,
    /// 32, 16 and 8 m blocks, each with its own spacing. Writing finer
    /// splits a block down to the size that holds 16 cells a side at that
    /// spacing (a 2 m write makes 32 m blocks, a 0.5 m write 8 m ones) and
    /// refines it, interpolating, so the surface stays put. A sample on a
    /// block's edge is written into every block that holds it, refining them
    /// all, so neighbouring blocks (in a tile or across tiles) always agree
    /// along their shared edge and the surface has no steps.
    ///
    /// Spacings are in <em>half-metres</em> (issue #1083): 8, 4, 2 and 1 are
    /// 4, 2, 1 and 0.5 m. Samples at a spacing are numbered from the map's
    /// minimum corner.
    ///
    /// Only player actions and the map builders write it (through
    /// <c>Terraformer</c>, the waterworks and <c>ShoreDetail</c>), and it is
    /// saved with the game (core.map), so it is deterministic. Pure C#: no
    /// Unity types, so it is tested in .NET.
    /// </summary>
    public sealed class TerrainDetail
    {
        /// <summary>Side of a detail tile in metres. A multiple of every map spacing (4, 8, 16 m).</summary>
        public const int TileSize = 64;

        /// <summary>Half-metres in a metre: the detail layer's unit (issue #1083).</summary>
        public const int HalvesPerMetre = 2;

        /// <summary>Side of a detail tile in half-metres.</summary>
        public const int TileHalves = TileSize * HalvesPerMetre;

        /// <summary>Side of the smallest block in half-metres (8 m).</summary>
        public const int MinBlockHalves = 16;

        /// <summary>Cells a block holds along a side at the spacing it is split for (16 cells, 17 samples).</summary>
        public const int CellsPerBlock = 16;

        /// <summary>The detail spacings, coarsest first, in half-metres: 4, 2, 1 and 0.5 m.</summary>
        public static readonly int[] Spacings = { 8, 4, 2, 1 };

        public const int FourMetres = 8;
        public const int TwoMetres = 4;
        public const int OneMetre = 2;
        public const int HalfMetre = 1;

        public const int CoarsestSpacing = FourMetres;
        public const int FinestSpacing = HalfMetre;

        /// <summary>Metres in a spacing of half-metres.</summary>
        public static float Metres(int halves) => halves * 0.5f;

        /// <summary>Whether a number is one of the detail spacings (half-metres).</summary>
        public static bool IsSpacing(int halves) => halves == 8 || halves == 4 || halves == 2 || halves == 1;

        /// <summary>The block side (half-metres) a spacing splits down to: 16 cells a side, from 64 m at 4 m to 8 m at 0.5 m.</summary>
        public static int BlockSizeFor(int spacing) => Math.Max(MinBlockHalves, Math.Min(TileHalves, spacing * CellsPerBlock));

        const uint Magic = 0x444C534F; // "OSLD"

        /// <summary>Version 2 (issues #1083, #1084): each tile is a quadtree of blocks, spacings in half-metres. Version 1 had one spacing a tile, in metres.</summary>
        const int FormatVersion = 2;

        /// <summary>The fewest bytes a saved tile takes: its coordinate and one 64 m block at 4 m.</summary>
        const int MinTileBytes = 8 + 1 + 4 * 17 * 17;

        readonly Dictionary<long, DetailTile> m_Tiles = new Dictionary<long, DetailTile>();

        /// <summary>
        /// Tiles made, refined, written or read since the last <see cref="Commit"/> (issue #1100): only they can
        /// have gone flat, so a commit tests them alone instead of every tile of the map, which made each road
        /// of a city import cost as much as all the ground graded before it.
        /// </summary>
        readonly HashSet<long> m_Touched = new HashSet<long>();

        /// <summary>The map's minimum corner and extent, in metres.</summary>
        public readonly float MinX, MinZ, Width, Length;

        /// <summary>The map's grid spacing; detail must be finer.</summary>
        public readonly float CellSize;

        public readonly int TilesX, TilesZ;

        public TerrainDetail(float minX, float minZ, float width, float length, float cellSize)
        {
            MinX = minX;
            MinZ = minZ;
            Width = width;
            Length = length;
            CellSize = cellSize;
            TilesX = Math.Max(1, (int)Math.Ceiling(width / TileSize));
            TilesZ = Math.Max(1, (int)Math.Ceiling(length / TileSize));
        }

        public int TileCount => m_Tiles.Count;

        /// <summary>Counts changes, so views can tell they are stale.</summary>
        public uint Revision { get; private set; }

        /// <summary>The tiles in a fixed order (by Z, then X).</summary>
        public List<DetailTile> SortedTiles()
        {
            var tiles = new List<DetailTile>(m_Tiles.Values);
            tiles.Sort((a, b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
            return tiles;
        }

        /// <summary>Every block, tile by tile in <see cref="SortedTiles"/> order.</summary>
        public List<DetailBlock> SortedBlocks()
        {
            var blocks = new List<DetailBlock>();
            foreach (DetailTile tile in SortedTiles()) blocks.AddRange(tile.Blocks);
            return blocks;
        }

        /// <summary>Blocks and residual samples held, over every tile: what the layer costs in memory (4 bytes a sample).</summary>
        public void Count(out int blocks, out long samples)
        {
            blocks = 0;
            samples = 0;
            foreach (DetailTile tile in m_Tiles.Values)
            {
                foreach (DetailBlock block in tile.Blocks)
                {
                    blocks++;
                    samples += block.Residuals.Length;
                }
            }
        }

        public IEnumerable<DetailTile> Tiles => m_Tiles.Values;

        /// <summary>The tile at a tile coordinate; null where there is no detail.</summary>
        public DetailTile GetTile(int tx, int tz) => m_Tiles.TryGetValue(Key(tx, tz), out DetailTile tile) ? tile : null;

        // ------------------------------------------------------------------ spacing

        /// <summary>Whether detail can be written at this spacing (half-metres) on this map: 4, 2, 1 or 0.5 m, finer than the map's cells.</summary>
        public bool Allows(int spacing) => IsSpacing(spacing) && Metres(spacing) < CellSize;

        /// <summary>
        /// The coarsest allowed spacing (half-metres) no coarser than
        /// <paramref name="wanted"/> metres (at least 0.5 m): what a tool asks
        /// for when it needs about that much detail.
        /// </summary>
        public int SpacingFor(float wanted)
        {
            foreach (int s in Spacings)
            {
                if (Metres(s) <= wanted && Allows(s)) return s;
            }

            return FinestSpacing;
        }

        /// <summary>Samples across a terraform brush's radius that it works at (issue #130).</summary>
        public const float BrushSamplesPerRadius = 8f;

        /// <summary>
        /// The detail spacing (half-metres) a terraform brush of this radius
        /// works at (issue #130): about <see cref="BrushSamplesPerRadius"/>
        /// samples across its radius, so a small brush shapes the ground finer
        /// than the map's cells, but never below 1 m (0.5 m is for kerbs,
        /// plinths and quay edges, issue #1083); 0 when the map's own cells are
        /// fine enough (a large brush, which paints layer 1).
        /// </summary>
        public int SpacingForBrush(float radius)
        {
            float wanted = radius / BrushSamplesPerRadius;
            if (!(wanted < CellSize)) return 0;
            int spacing = Math.Max(OneMetre, SpacingFor(wanted));
            return Allows(spacing) ? spacing : 0;
        }

        // ------------------------------------------------------------------ reading

        /// <summary>
        /// Residual at a world position (bilinear in its block); 0 where there
        /// is no detail. Positions outside the map read the nearest edge.
        /// </summary>
        public float ResidualAt(float x, float z)
        {
            if (m_Tiles.Count == 0)
            {
                return 0f;
            }

            float ox = Clamp(x - MinX, 0f, Width), oz = Clamp(z - MinZ, 0f, Length);
            int tx = Math.Min((int)Math.Floor(ox / TileSize), TilesX - 1);
            int tz = Math.Min((int)Math.Floor(oz / TileSize), TilesZ - 1);
            if (!m_Tiles.TryGetValue(Key(tx, tz), out DetailTile tile)) return 0f;
            DetailBlock block = tile.BlockAt(ox * 2f, oz * 2f);
            return block.Sample(ox - block.MinU, oz - block.MinV);
        }

        /// <summary>The block under a world position; null where there is no detail.</summary>
        public DetailBlock BlockAt(float x, float z)
        {
            if (m_Tiles.Count == 0) return null;
            float ox = Clamp(x - MinX, 0f, Width), oz = Clamp(z - MinZ, 0f, Length);
            DetailTile tile = GetTile(Math.Min((int)Math.Floor(ox / TileSize), TilesX - 1), Math.Min((int)Math.Floor(oz / TileSize), TilesZ - 1));
            return tile?.BlockAt(ox * 2f, oz * 2f);
        }

        /// <summary>
        /// The lowest and highest residual <see cref="ResidualAt"/> can give anywhere in a world rectangle (issue #1100):
        /// those of the blocks over it, and 0 (where no tile is, or the blocks' own zeros).
        /// </summary>
        public void ResidualRangeIn(float minX, float minZ, float maxX, float maxZ, out float min, out float max)
        {
            min = 0f;
            max = 0f;
            if (m_Tiles.Count == 0) return;
            int tx0 = TileX(minX), tx1 = TileX(maxX), tz0 = TileZ(minZ), tz1 = TileZ(maxZ);
            float hx0 = (minX - MinX) * 2f, hz0 = (minZ - MinZ) * 2f, hx1 = (maxX - MinX) * 2f, hz1 = (maxZ - MinZ) * 2f;
            for (int tz = tz0; tz <= tz1; tz++)
            {
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    DetailTile tile = GetTile(tx, tz);
                    if (tile != null) RangeIn(tile.Root, hx0, hz0, hx1, hz1, ref min, ref max);
                }
            }
        }

        static void RangeIn(DetailTile.Node node, float hx0, float hz0, float hx1, float hz1, ref float min, ref float max)
        {
            if (!node.Touches(hx0, hz0, hx1, hz1)) return;
            if (node.Leaf != null)
            {
                node.Leaf.Range(out float low, out float high);
                if (low < min) min = low;
                if (high > max) max = high;
                return;
            }

            foreach (DetailTile.Node child in node.Children) RangeIn(child, hx0, hz0, hx1, hz1, ref min, ref max);
        }

        /// <summary>The detail spacing (half-metres) at a world position, 0 where there is none (the map's own cells).</summary>
        public int SpacingAt(float x, float z) => BlockAt(x, z)?.Spacing ?? 0;

        /// <summary>
        /// The finest detail spacing (half-metres) in a world rectangle, edges
        /// included, 0 when it has no detail: what the renderer asks to know
        /// whether to go below the map's cells.
        /// </summary>
        public int FinestSpacingIn(float minX, float minZ, float maxX, float maxZ)
        {
            if (m_Tiles.Count == 0)
            {
                return 0;
            }

            int tx0 = TileX(minX), tx1 = TileX(maxX), tz0 = TileZ(minZ), tz1 = TileZ(maxZ);
            float hx0 = (minX - MinX) * 2f, hz0 = (minZ - MinZ) * 2f, hx1 = (maxX - MinX) * 2f, hz1 = (maxZ - MinZ) * 2f;
            int finest = 0;
            if ((long)(tx1 - tx0 + 1) * (tz1 - tz0 + 1) > m_Tiles.Count)
            {
                foreach (DetailTile tile in m_Tiles.Values)
                {
                    if (tile.X >= tx0 && tile.X <= tx1 && tile.Z >= tz0 && tile.Z <= tz1) FinestInTile(tile, hx0, hz0, hx1, hz1, ref finest);
                }

                return finest;
            }

            for (int tz = tz0; tz <= tz1; tz++)
            {
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    DetailTile tile = GetTile(tx, tz);
                    if (tile != null) FinestInTile(tile, hx0, hz0, hx1, hz1, ref finest);
                }
            }

            return finest;
        }

        static void FinestInTile(DetailTile tile, float hx0, float hz0, float hx1, float hz1, ref int finest)
        {
            int whole = tile.FinestSpacing;
            if (finest != 0 && whole >= finest) return; // nothing in it can be finer
            int corner = TileHalves;
            if (hx0 <= tile.X * corner && hz0 <= tile.Z * corner && hx1 >= (tile.X + 1) * corner && hz1 >= (tile.Z + 1) * corner)
            {
                finest = whole;
                return;
            }

            FinestIn(tile.Root, hx0, hz0, hx1, hz1, ref finest);
        }

        static void FinestIn(DetailTile.Node node, float hx0, float hz0, float hx1, float hz1, ref int finest)
        {
            if (!node.Touches(hx0, hz0, hx1, hz1)) return;
            if (node.Leaf != null)
            {
                if (finest == 0 || node.Leaf.Spacing < finest) finest = node.Leaf.Spacing;
                return;
            }

            foreach (DetailTile.Node child in node.Children) FinestIn(child, hx0, hz0, hx1, hz1, ref finest);
        }

        /// <summary>Adds every block touching a world rectangle (edges included) to a list, tile by tile (by Z, then X), each in its tile's order.</summary>
        public void BlocksIn(float minX, float minZ, float maxX, float maxZ, List<DetailBlock> into)
        {
            if (m_Tiles.Count == 0) return;
            int tx0 = TileX(minX), tx1 = TileX(maxX), tz0 = TileZ(minZ), tz1 = TileZ(maxZ);
            float hx0 = (minX - MinX) * 2f, hz0 = (minZ - MinZ) * 2f, hx1 = (maxX - MinX) * 2f, hz1 = (maxZ - MinZ) * 2f;
            for (int tz = tz0; tz <= tz1; tz++)
            {
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    DetailTile tile = GetTile(tx, tz);
                    if (tile != null) BlocksIn(tile.Root, hx0, hz0, hx1, hz1, into);
                }
            }
        }

        static void BlocksIn(DetailTile.Node node, float hx0, float hz0, float hx1, float hz1, List<DetailBlock> into)
        {
            if (!node.Touches(hx0, hz0, hx1, hz1)) return;
            if (node.Leaf != null)
            {
                into.Add(node.Leaf);
                return;
            }

            foreach (DetailTile.Node child in node.Children) BlocksIn(child, hx0, hz0, hx1, hz1, into);
        }

        int TileX(float x) => Math.Min((int)Math.Floor(Clamp(x - MinX, 0f, Width) / TileSize), TilesX - 1);
        int TileZ(float z) => Math.Min((int)Math.Floor(Clamp(z - MinZ, 0f, Length) / TileSize), TilesZ - 1);

        // ------------------------------------------------------------------ samples

        /// <summary>
        /// Samples at a spacing (half-metres) are numbered from the map's
        /// minimum corner: sample (sx, sz) is at MinX + sx * spacing / 2, MinZ + sz * spacing / 2.
        /// </summary>
        public void SamplePosition(int spacing, int sx, int sz, out float x, out float z)
        {
            x = MinX + sx * Metres(spacing);
            z = MinZ + sz * Metres(spacing);
        }

        /// <summary>Number of samples along X and Z at a spacing in half-metres (both map edges included).</summary>
        public int SamplesX(int spacing) => (int)Math.Round(Width * HalvesPerMetre / spacing) + 1;
        public int SamplesZ(int spacing) => (int)Math.Round(Length * HalvesPerMetre / spacing) + 1;

        /// <summary>
        /// The samples at a spacing (half-metres) inside a world rectangle,
        /// clipped to the map; false when none are.
        /// </summary>
        public bool SampleRange(int spacing, float minX, float minZ, float maxX, float maxZ,
            out int sx0, out int sz0, out int sx1, out int sz1)
        {
            float step = Metres(spacing);
            sx0 = Math.Max(0, (int)Math.Ceiling((minX - MinX) / step));
            sz0 = Math.Max(0, (int)Math.Ceiling((minZ - MinZ) / step));
            sx1 = Math.Min(SamplesX(spacing) - 1, (int)Math.Floor((maxX - MinX) / step));
            sz1 = Math.Min(SamplesZ(spacing) - 1, (int)Math.Floor((maxZ - MinZ) / step));
            return sx0 <= sx1 && sz0 <= sz1;
        }

        /// <summary>Residual at sample (sx, sz) of a spacing: exact where the block is that fine, interpolated where it is coarser.</summary>
        public float Residual(int spacing, int sx, int sz)
        {
            SamplePosition(spacing, sx, sz, out float x, out float z);
            return ResidualAt(x, z);
        }

        /// <summary>The coarsest spacing (half-metres) whose grid holds a point given in half-metres from the map's corner.</summary>
        public static int GridOf(int hx, int hz)
        {
            foreach (int s in Spacings)
            {
                if (hx % s == 0 && hz % s == 0) return s;
            }

            return HalfMetre;
        }

        // ------------------------------------------------------------------ planning

        /// <summary>Side of a planning cell in half-metres: the smallest block, 8 m.</summary>
        public const int CellHalves = MinBlockHalves;

        /// <summary>
        /// The detail samples a writer visits over a world rectangle (issue
        /// #1084), so it reads and writes blocks rather than one spacing for
        /// the whole area: each 8 m cell of the area at the finest of
        /// <paramref name="spacing"/>, the block already there (so none of a
        /// finer block's samples is skipped and left behind), and what
        /// <paramref name="finer"/> asks for the cell (given its world minimum
        /// corner; 0 for nothing finer). <paramref name="visit"/> gets each
        /// sample once, inside the area and the map, with the coarsest grid
        /// that holds it, in a fixed order (cell rows, then cells, then
        /// samples). A sample on an edge between cells belongs to the cell
        /// after it when that cell's grid holds it, so nothing is visited
        /// twice and nothing is missed. Write what comes of it coarse grids
        /// first (<see cref="CoarseFirst{T}"/>), so a write that refines a block
        /// always interpolates the block's new coarse samples, never its old ones.
        /// <paramref name="rows"/>, when given, fills the inclusive ranges of
        /// cells (column indices from the map's corner, in order, not
        /// overlapping) to visit in a row; otherwise every cell over the area is.
        /// </summary>
        public void Plan(float minX, float minZ, float maxX, float maxZ, int spacing, Action<DetailPoint> visit,
            Func<float, float, int> finer = null, Action<int, List<(int first, int last)>> rows = null)
        {
            if (!IsSpacing(spacing)) throw new ArgumentOutOfRangeException(nameof(spacing));
            if (!(minX <= maxX) || !(minZ <= maxZ)) return; // also NaN

            // The area in half-metres from the map's corner, clipped to the map.
            int widthHalves = (int)Math.Round(Width * HalvesPerMetre), lengthHalves = (int)Math.Round(Length * HalvesPerMetre);
            double ax0 = Math.Max(0.0, Math.Ceiling((minX - MinX) * (double)HalvesPerMetre)), az0 = Math.Max(0.0, Math.Ceiling((minZ - MinZ) * (double)HalvesPerMetre));
            double ax1 = Math.Min(widthHalves, Math.Floor((maxX - MinX) * (double)HalvesPerMetre)), az1 = Math.Min(lengthHalves, Math.Floor((maxZ - MinZ) * (double)HalvesPerMetre));
            if (ax0 > ax1 || az0 > az1) return;
            int hx0 = (int)ax0, hz0 = (int)az0, hx1 = (int)ax1, hz1 = (int)az1;
            int lastCellX = Math.Max(0, (widthHalves - 1) / CellHalves), lastCellZ = Math.Max(0, (lengthHalves - 1) / CellHalves);
            int ci0 = Math.Min(hx0 / CellHalves, lastCellX), ci1 = Math.Min(hx1 / CellHalves, lastCellX);
            int cj0 = Math.Min(hz0 / CellHalves, lastCellZ), cj1 = Math.Min(hz1 / CellHalves, lastCellZ);
            // A cell ending on the area's first line holds samples of it too (on its far edge): visit it, for them.
            if (ci0 > 0 && hx0 % CellHalves == 0 && hx0 / CellHalves <= lastCellX) ci0--;
            if (cj0 > 0 && hz0 % CellHalves == 0 && hz0 / CellHalves <= lastCellZ) cj0--;

            // Each row's visited cells and their spacings, the row above made one step ahead.
            var spans = new List<(int first, int last)>();
            Dictionary<int, int> Row(int cj)
            {
                var cells = new Dictionary<int, int>();
                if (cj > cj1) return cells;
                spans.Clear();
                if (rows != null) rows(cj, spans);
                else spans.Add((ci0, ci1));
                foreach ((int first, int last) in spans)
                {
                    for (int ci = Math.Max(first, ci0); ci <= Math.Min(last, ci1); ci++)
                    {
                        if (cells.ContainsKey(ci)) continue;
                        float wx = MinX + ci * CellHalves * 0.5f, wz = MinZ + cj * CellHalves * 0.5f;
                        int s = spacing;
                        DetailBlock block = BlockAt(wx + CellHalves * 0.25f, wz + CellHalves * 0.25f);
                        if (block != null && block.Spacing < s) s = block.Spacing;
                        int asked = finer?.Invoke(wx, wz) ?? 0;
                        if (IsSpacing(asked) && asked < s) s = asked;
                        cells.Add(ci, s);
                    }
                }

                return cells;
            }

            int cellX = 0, cellZ = 0;
            var order = new List<int>();
            Dictionary<int, int> row = Row(cj0);
            for (int cj = cj0; cj <= cj1; cj++)
            {
                Dictionary<int, int> above = Row(cj + 1);
                order.Clear();
                order.AddRange(row.Keys);
                order.Sort();
                foreach (int ci in order)
                {
                    int s = row[ci];
                    int cx = ci * CellHalves, cz = cj * CellHalves, ex = cx + CellHalves, ez = cz + CellHalves;
                    cellX = cx;
                    cellZ = cz;
                    bool right = row.TryGetValue(ci + 1, out int sRight);
                    bool top = above.TryGetValue(ci, out int sTop);
                    bool diagonal = above.ContainsKey(ci + 1);
                    int x0 = Math.Max(cx, hx0), z0 = Math.Max(cz, hz0);
                    x0 = (x0 + s - 1) / s * s;
                    z0 = (z0 + s - 1) / s * s;

                    // The half-open square [cx, ex) x [cz, ez).
                    for (int hz = z0; hz < ez && hz <= hz1; hz += s)
                    {
                        for (int hx = x0; hx < ex && hx <= hx1; hx += s) Visit(hx, hz, s);
                    }

                    // The far edges, where the cell beyond (if any) does not hold them.
                    if (ex <= hx1)
                    {
                        for (int hz = z0; hz < ez && hz <= hz1; hz += s)
                        {
                            if (!right || hz % sRight != 0) Visit(ex, hz, s);
                        }
                    }

                    if (ez <= hz1)
                    {
                        for (int hx = x0; hx < ex && hx <= hx1; hx += s)
                        {
                            if (!top || hx % sTop != 0) Visit(hx, ez, s);
                        }
                    }

                    if (ex <= hx1 && ez <= hz1 && !right && !top && !diagonal) Visit(ex, ez, s);
                }

                row = above;
            }

            void Visit(int hx, int hz, int s)
            {
                int grid = GridOf(hx, hz);
                visit(new DetailPoint { Grid = grid, Sx = hx / grid, Sz = hz / grid, Spacing = s, CellX = cellX, CellZ = cellZ });
            }
        }

        /// <summary>
        /// The same items with those on coarser grids first, in their order
        /// otherwise (a stable sort): the order to write detail samples in.
        /// </summary>
        public static List<T> CoarseFirst<T>(List<T> items, Func<T, int> grid)
        {
            var ordered = new List<T>(items.Count);
            foreach (int g in Spacings)
            {
                foreach (T item in items)
                {
                    if (grid(item) == g) ordered.Add(item);
                }
            }

            return ordered;
        }

        // ------------------------------------------------------------------ writing

        /// <summary>
        /// Sets the residual at sample (sx, sz) of a spacing (half-metres), in
        /// every block that holds it (in up to four tiles, and up to four
        /// blocks in each, on their edges and corners), making, splitting or
        /// refining those blocks as needed. A block coarser than the spacing
        /// that already reads that value there is left as it is. Samples off
        /// the map are ignored. Only <c>Terraformer</c>, the waterworks, the
        /// map builders and loading call this; follow with <c>TerrainMap.CommitDeltas</c>.
        /// </summary>
        internal void SetResidual(int spacing, int sx, int sz, float value)
        {
            if (!IsSpacing(spacing))
            {
                throw new ArgumentOutOfRangeException(nameof(spacing), spacing, "Detail spacing is 8, 4, 2 or 1 half-metres.");
            }

            if (sx < 0 || sz < 0 || sx >= SamplesX(spacing) || sz >= SamplesZ(spacing))
            {
                return;
            }

            int hx = sx * spacing, hz = sz * spacing;
            int tx = hx / TileHalves, tz = hz / TileHalves;
            bool onX = hx % TileHalves == 0 && tx > 0, onZ = hz % TileHalves == 0 && tz > 0;
            for (int dz = onZ ? -1 : 0; dz <= 0; dz++)
            {
                for (int dx = onX ? -1 : 0; dx <= 0; dx++)
                {
                    int x = tx + dx, z = tz + dz;
                    if (x >= TilesX || z >= TilesZ) continue;
                    long key = Key(x, z);
                    if (!m_Tiles.TryGetValue(key, out DetailTile tile))
                    {
                        if (value == 0f) continue; // no tile reads as zero already
                        tile = new DetailTile(x, z);
                        m_Tiles.Add(key, tile);
                    }

                    m_Touched.Add(key);
                    tile.Changed();
                    SetIn(tile.Root, hx, hz, spacing, value);
                }
            }

            KeepEdgesAround(hx, hz);
        }

        /// <summary>
        /// Where blocks of different spacings meet along a line through a
        /// sample just written (half-metres from the map's corner), the finer
        /// block's samples on that line next to it follow the coarser block's
        /// straight line between its own samples: a T-junction, kept so both
        /// blocks read the same along their shared edge. (Where the finer block's
        /// own in-between sample is written, the coarser one is refined instead.)
        /// </summary>
        void KeepEdgesAround(int hx, int hz)
        {
            // The blocks just beyond the point in each quarter: (-,-), (+,-), (-,+), (+,+).
            DetailBlock a = BlockAtHalves(hx - 0.25f, hz - 0.25f), b = BlockAtHalves(hx + 0.25f, hz - 0.25f);
            DetailBlock c = BlockAtHalves(hx - 0.25f, hz + 0.25f), d = BlockAtHalves(hx + 0.25f, hz + 0.25f);
            Follow(c, d, hx, hz, 0, 1);  // the line x = hx, above
            Follow(a, b, hx, hz, 0, -1); // the line x = hx, below
            Follow(b, d, hx, hz, 1, 0);  // the line z = hz, to the right
            Follow(a, c, hx, hz, -1, 0); // the line z = hz, to the left
        }

        static void Follow(DetailBlock one, DetailBlock other, int hx, int hz, int dx, int dz)
        {
            if (one == null || other == null || one == other || one.Spacing == other.Spacing) return;
            DetailBlock coarse = one.Spacing > other.Spacing ? one : other, fine = coarse == one ? other : one;
            if ((hx - fine.X) % fine.Spacing != 0 || (hz - fine.Z) % fine.Spacing != 0) return; // neither was written here
            for (int k = fine.Spacing; k < coarse.Spacing; k += fine.Spacing)
            {
                int qx = hx + dx * k, qz = hz + dz * k;
                if (!fine.Contains(qx, qz) || !coarse.Contains(qx, qz)) break;
                fine.Set((qx - fine.X) / fine.Spacing, (qz - fine.Z) / fine.Spacing, coarse.Sample((qx - coarse.X) * 0.5f, (qz - coarse.Z) * 0.5f));
            }
        }

        /// <summary>The block holding a point in half-metres from the map's corner; null off the map or where there is no tile.</summary>
        DetailBlock BlockAtHalves(float hx, float hz)
        {
            if (hx < 0f || hz < 0f || hx > Width * HalvesPerMetre || hz > Length * HalvesPerMetre) return null;
            int tx = Math.Min((int)Math.Floor(hx / TileHalves), TilesX - 1), tz = Math.Min((int)Math.Floor(hz / TileHalves), TilesZ - 1);
            return GetTile(tx, tz)?.BlockAt(hx, hz);
        }

        static void SetIn(DetailTile.Node node, int hx, int hz, int spacing, float value)
        {
            if (node.Leaf == null)
            {
                foreach (DetailTile.Node child in node.Children)
                {
                    if (hx >= child.X && hx <= child.X + child.Size && hz >= child.Z && hz <= child.Z + child.Size) SetIn(child, hx, hz, spacing, value);
                }

                return;
            }

            DetailBlock block = node.Leaf;
            if (block.Spacing > spacing)
            {
                // Already reads that value: a finer sample here would change nothing.
                if (block.Sample((hx - block.X) * 0.5f, (hz - block.Z) * 0.5f) == value) return;
                if (block.Size > BlockSizeFor(spacing))
                {
                    node.Split();
                    SetIn(node, hx, hz, spacing, value);
                    return;
                }

                block.Refine(spacing);
            }

            block.Set((hx - block.X) / block.Spacing, (hz - block.Z) / block.Spacing, value);
        }

        /// <summary>
        /// Makes the block under a world point at least as fine as a spacing
        /// (half-metres), splitting it down to <see cref="BlockSizeFor"/> and
        /// making its tile (flat) if it is missing; the surface does not move.
        /// Returns that block.
        /// </summary>
        internal DetailBlock RefineAt(float x, float z, int spacing)
        {
            if (!IsSpacing(spacing)) throw new ArgumentOutOfRangeException(nameof(spacing));
            float ox = Clamp(x - MinX, 0f, Width), oz = Clamp(z - MinZ, 0f, Length);
            int tx = Math.Min((int)Math.Floor(ox / TileSize), TilesX - 1), tz = Math.Min((int)Math.Floor(oz / TileSize), TilesZ - 1);
            long key = Key(tx, tz);
            if (!m_Tiles.TryGetValue(key, out DetailTile tile))
            {
                tile = new DetailTile(tx, tz);
                m_Tiles.Add(key, tile);
            }

            m_Touched.Add(key);
            tile.Changed();
            float hx = ox * 2f, hz = oz * 2f;
            DetailTile.Node node = tile.Root;
            while (true)
            {
                if (node.Leaf == null)
                {
                    node = node.Child(hx, hz);
                    continue;
                }

                if (node.Leaf.Spacing <= spacing) return node.Leaf;
                if (node.Size > BlockSizeFor(spacing))
                {
                    node.Split();
                    continue;
                }

                node.Leaf.Refine(spacing);
                return node.Leaf;
            }
        }

        /// <summary>
        /// Gives one cell (<see cref="CellHalves"/>; its corner in half-metres from the map's) a spacing of its own, finer or
        /// coarser, splitting its block down to it; the surface does not move, so a cell stays finer where it must.
        /// Follow with <c>TerrainMap.CommitDeltas</c>.
        /// </summary>
        internal void SetCellSpacing(int hx, int hz, int spacing)
        {
            if (!IsSpacing(spacing)) throw new ArgumentOutOfRangeException(nameof(spacing));
            int tx = hx / TileHalves, tz = hz / TileHalves;
            if (hx < 0 || hz < 0 || tx >= TilesX || tz >= TilesZ) return;
            long key = Key(tx, tz);
            if (!m_Tiles.TryGetValue(key, out DetailTile tile))
            {
                tile = new DetailTile(tx, tz);
                m_Tiles.Add(key, tile);
            }

            m_Touched.Add(key);
            tile.Changed();
            DetailTile.Node node = tile.Root;
            while (node.Leaf == null || node.Size > CellHalves)
            {
                if (node.Leaf != null)
                {
                    if (node.Leaf.Spacing == spacing) return;
                    node.Split();
                }

                node = node.Child(hx + CellHalves * 0.5f, hz + CellHalves * 0.5f);
            }

            if (node.Leaf.Spacing > spacing) node.Leaf.Refine(spacing);
            else node.Leaf.Coarsen(spacing, 1e-4f);
        }

        /// <summary>Refines the whole tile at a tile coordinate to a spacing (half-metres), making it (flat) if it is missing.</summary>
        internal DetailTile Refine(int tx, int tz, int spacing)
        {
            if (!IsSpacing(spacing)) throw new ArgumentOutOfRangeException(nameof(spacing));
            int step = BlockSizeFor(spacing);
            float x0 = MinX + tx * TileSize, z0 = MinZ + tz * TileSize;
            for (int z = 0; z < TileHalves; z += step)
            {
                for (int x = 0; x < TileHalves; x += step)
                {
                    RefineAt(x0 + (x + step * 0.5f) * 0.5f, z0 + (z + step * 0.5f) * 0.5f, spacing);
                }
            }

            return GetTile(tx, tz);
        }

        /// <summary>
        /// Drops tiles that went back to all zeros, merges the flat blocks of
        /// the tiles touched since the last commit back into coarse ones (a
        /// flat block reads zero whatever its spacing, so its neighbours still
        /// agree with it), and counts a change.
        /// </summary>
        internal void Commit()
        {
            foreach (long key in m_Touched)
            {
                if (!m_Tiles.TryGetValue(key, out DetailTile tile)) continue;
                Simplify(tile.Root);
                tile.Changed();
                if (tile.IsFlat) m_Tiles.Remove(key);
            }

            m_Touched.Clear();
            Revision++;
        }

        static void Simplify(DetailTile.Node node)
        {
            if (node.Leaf != null)
            {
                if (node.Leaf.Spacing != CoarsestSpacing && node.Leaf.IsFlat) node.Leaf = new DetailBlock(node.X, node.Z, node.Size, CoarsestSpacing);
                return;
            }

            bool flat = true;
            foreach (DetailTile.Node child in node.Children)
            {
                Simplify(child);
                flat &= child.Leaf != null && child.Leaf.IsFlat;
            }

            if (flat)
            {
                node.Children = null;
                node.Leaf = new DetailBlock(node.X, node.Z, node.Size, CoarsestSpacing);
            }
        }

        internal void Clear()
        {
            if (m_Tiles.Count == 0) return;
            m_Tiles.Clear();
            m_Touched.Clear();
            Revision++;
        }

        /// <summary>A layer of its own with copies of these tiles (those there are), to try works on without moving the map's ground (<see cref="TrialGround"/>).</summary>
        internal TerrainDetail Copy(IEnumerable<(int x, int z)> tiles)
        {
            var copy = new TerrainDetail(MinX, MinZ, Width, Length, CellSize);
            foreach ((int x, int z) in tiles)
            {
                if (GetTile(x, z) is DetailTile tile) copy.m_Tiles[Key(x, z)] = new DetailTile(x, z, CopyOf(tile.Root));
            }

            return copy;
        }

        static DetailTile.Node CopyOf(DetailTile.Node node)
        {
            DetailBlock leaf = node.Leaf == null ? null : new DetailBlock(node.Leaf.X, node.Leaf.Z, node.Leaf.Size, node.Leaf.Spacing, (float[])node.Leaf.Residuals.Clone());
            var copy = new DetailTile.Node(node.X, node.Z, node.Size, leaf);
            if (node.Children != null) copy.Children = Array.ConvertAll(node.Children, child => CopyOf(child));
            return copy;
        }

        /// <summary>Puts a whole tile in the place of the one there (<see cref="GroundKept"/>); follow with <see cref="TerrainMap.CommitDeltas"/>.</summary>
        internal void PutTile(DetailTile tile)
        {
            m_Tiles[Key(tile.X, tile.Z)] = tile;
            m_Touched.Add(Key(tile.X, tile.Z));
        }

        // ------------------------------------------------------------------ saving

        /// <summary>
        /// Writes every tile (by Z, then X): its coordinate, then its quadtree
        /// depth first: for a block, its spacing (half-metres, 1 to 8) and
        /// residuals; for a split, 0 and its four quarters.
        /// </summary>
        public void Write(BinaryWriter writer)
        {
            List<DetailTile> tiles = SortedTiles();
            writer.Write(Magic);
            writer.Write(FormatVersion);
            writer.Write(tiles.Count);
            foreach (DetailTile tile in tiles)
            {
                writer.Write(tile.X);
                writer.Write(tile.Z);
                WriteNode(writer, tile.Root);
            }
        }

        static void WriteNode(BinaryWriter writer, DetailTile.Node node)
        {
            if (node.Leaf == null)
            {
                writer.Write((byte)0);
                foreach (DetailTile.Node child in node.Children) WriteNode(writer, child);
                return;
            }

            writer.Write((byte)node.Leaf.Spacing);
            foreach (float r in node.Leaf.Residuals) writer.Write(r);
        }

        /// <summary>
        /// Replaces every tile with those written by <see cref="Write"/>. A
        /// version 1 layer (one spacing a tile, in metres) loads as one block per tile.
        /// </summary>
        public void Read(BinaryReader reader)
        {
            if (reader.ReadUInt32() != Magic)
            {
                throw new InvalidDataException("Not a terrain detail layer.");
            }

            int version = reader.ReadInt32();
            if (version > FormatVersion)
            {
                throw new InvalidDataException($"Terrain detail layer version {version} is newer than this game.");
            }

            // The smallest tile is one 64 m block at 4 m: a count the bytes cannot hold even so is refused (#444).
            int count = Saving.BoundedRead.Count(reader, MinTileBytes, what: "the terrain detail tiles");
            m_Tiles.Clear();
            m_Touched.Clear();
            for (int t = 0; t < count; t++)
            {
                int x = reader.ReadInt32(), z = reader.ReadInt32();
                DetailTile.Node root;
                if (version < 2)
                {
                    int metres = reader.ReadByte();
                    if (metres != 4 && metres != 2 && metres != 1)
                    {
                        throw new InvalidDataException($"Terrain detail tile {x},{z} has spacing {metres} m.");
                    }

                    int spacing = metres * HalvesPerMetre, n = DetailBlock.SamplesFor(TileHalves, spacing);
                    var residuals = new float[n * n];
                    for (int i = 0; i < residuals.Length; i++) residuals[i] = reader.ReadSingle();
                    root = new DetailTile.Node(x * TileHalves, z * TileHalves, TileHalves, new DetailBlock(x * TileHalves, z * TileHalves, TileHalves, spacing, residuals));
                }
                else
                {
                    root = ReadNode(reader, x * TileHalves, z * TileHalves, TileHalves, x, z);
                }

                if (x < 0 || z < 0 || x >= TilesX || z >= TilesZ) continue; // off this map
                m_Tiles[Key(x, z)] = new DetailTile(x, z, root);
                m_Touched.Add(Key(x, z));
            }

            Revision++;
        }

        static DetailTile.Node ReadNode(BinaryReader reader, int hx, int hz, int size, int tx, int tz)
        {
            int spacing = reader.ReadByte();
            if (spacing == 0)
            {
                if (size <= MinBlockHalves)
                {
                    throw new InvalidDataException($"Terrain detail tile {tx},{tz} splits a block smaller than 8 m.");
                }

                int half = size / 2;
                var node = new DetailTile.Node(hx, hz, size, null) { Children = new DetailTile.Node[4] };
                for (int q = 0; q < 4; q++) node.Children[q] = ReadNode(reader, hx + (q & 1) * half, hz + (q >> 1) * half, half, tx, tz);
                return node;
            }

            if (!IsSpacing(spacing))
            {
                throw new InvalidDataException($"Terrain detail tile {tx},{tz} has a block at spacing {spacing} half-metres.");
            }

            int n = DetailBlock.SamplesFor(size, spacing);
            Saving.BoundedRead.Check(reader, (long)n * n, 4, what: "a terrain detail block");
            var residuals = new float[n * n];
            for (int i = 0; i < residuals.Length; i++) residuals[i] = reader.ReadSingle();
            return new DetailTile.Node(hx, hz, size, new DetailBlock(hx, hz, size, spacing, residuals));
        }

        static long Key(int tx, int tz) => ((long)tz << 32) | (uint)tx;

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
