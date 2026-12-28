using System;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The patterns block pavers and calçada are drawn with (#1134), as setts
    /// have theirs (<see cref="SettsPattern"/>, #592): grey tiles the surface's
    /// colour tints, laid along each road in metres. Unity-free; the road
    /// presenter makes the textures from <see cref="Pixels"/>.
    /// </summary>
    public static class PavingPatterns
    {
        /// <summary>Block pavers: 20 by 10 cm blocks in a running bond across the road, thin sand joints, chamfered edges.</summary>
        public static class Pavers
        {
            /// <summary>The tile's pixels a side, and the stretch of road it covers, metres a side.</summary>
            public const int Size = 96;
            public const float TileMetres = 1.2f;

            /// <summary>Rows of blocks along the tile, and blocks across each row.</summary>
            public const int Rows = 12, BlocksPerRow = 6;

            const int RowPixels = Size / Rows, BlockPixels = Size / BlocksPerRow;

            /// <summary>How light a pixel is, 0 to 255 (x across the road, y along it); it repeats every <see cref="Size"/> pixels.</summary>
            public static byte Shade(int x, int y)
            {
                x = Wrap(x, Size);
                y = Wrap(y, Size);
                int row = y / RowPixels;
                int shifted = Wrap(x + (row % 2) * (BlockPixels / 2), Size);
                int block = shifted / BlockPixels;
                float u = (shifted % BlockPixels + 0.5f) / BlockPixels;
                float v = (y % RowPixels + 0.5f) / RowPixels;
                // The joints are as thin across a block as along it, whatever its shape.
                float edge = Math.Min(Math.Min(u, 1f - u) * BlockPixels, Math.Min(v, 1f - v) * RowPixels);
                if (edge < 0.6f)
                {
                    return 150;
                }

                float tone = 0.86f + 0.14f * Hash(row, block, 0x51ED27u);
                float chamfer = Math.Min(1f, (edge - 0.6f) / 1.2f);
                return Light(tone * (0.85f + 0.15f * chamfer), 150, 250);
            }

            public static byte[] Pixels() => PavingPatterns.Pixels(Size, Shade);

            public static float Mean() => PavingPatterns.Mean(Size, Shade);
        }

        /// <summary>
        /// Calçada (Portuguese pavement): small, roughly square cubes of pale
        /// limestone, each a little out of line, with a wave of dark basalt cubes
        /// through them, as on the classic pavements of Lisbon.
        /// </summary>
        public static class Calcada
        {
            public const int Size = 128;
            public const float TileMetres = 0.8f;

            /// <summary>Pixels a side of each cube's cell: about 5 cm cubes.</summary>
            public const int Cell = 8;

            /// <summary>How dark the joints and the basalt cubes are, 0 to 255.</summary>
            public const byte Joint = 90, Basalt = 70;

            const int Cells = Size / Cell;

            public static byte Shade(int x, int y)
            {
                x = Wrap(x, Size);
                y = Wrap(y, Size);
                int cx = x / Cell, cy = y / Cell;
                // Each cube a little smaller than its cell, and a little off its centre: the hand-laid look.
                // Never so big or so far off that two cubes touch: a joint always runs round each.
                float half = Cell * (0.32f + 0.06f * Hash(cx, cy, 0xCA1Cu));
                float ox = (Hash(cx, cy, 0x0FF5u) - 0.5f) * Cell * 0.08f, oy = (Hash(cy, cx, 0x0FF6u) - 0.5f) * Cell * 0.08f;
                float dx = Math.Abs(x % Cell + 0.5f - Cell * 0.5f - ox), dy = Math.Abs(y % Cell + 0.5f - Cell * 0.5f - oy);
                float inside = half - Math.Max(dx, dy);
                if (inside < 0f)
                {
                    return Joint;
                }

                bool basalt = InWave(cx, cy);
                float tone = 0.84f + 0.16f * Hash(cx, cy, 0x57A1u);
                float worn = Math.Min(1f, inside / 1.5f);
                byte top = basalt ? (byte)(Basalt + 40) : (byte)255;
                return Light(tone * (0.85f + 0.15f * worn), basalt ? Basalt : (byte)(Joint + 60), top);
            }

            /// <summary>Whether the cube at a cell is in the dark wave: a band swinging once across the tile and back.</summary>
            public static bool InWave(int cx, int cy)
            {
                float u = (cx + 0.5f) / Cells, v = (cy + 0.5f) / Cells;
                float wave = 0.5f + 0.2f * (float)Math.Sin(2.0 * Math.PI * u);
                float d = Math.Abs(v - wave);
                return Math.Min(d, 1f - d) < 0.09f;
            }

            public static byte[] Pixels() => PavingPatterns.Pixels(Size, Shade);

            public static float Mean() => PavingPatterns.Mean(Size, Shade);
        }

        /// <summary>A tile as RGBA bytes, row by row from y = 0: grey, opaque.</summary>
        public static byte[] Pixels(int size, Func<int, int, byte> shade)
        {
            var bytes = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    byte s = shade(x, y);
                    int i = (y * size + x) * 4;
                    bytes[i] = s;
                    bytes[i + 1] = s;
                    bytes[i + 2] = s;
                    bytes[i + 3] = 255;
                }
            }

            return bytes;
        }

        /// <summary>A tile's mean lightness, 0 to 1: the surface's colour is divided by it so the road keeps its tone from afar.</summary>
        public static float Mean(int size, Func<int, int, byte> shade)
        {
            long sum = 0;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++) sum += shade(x, y);
            }

            return sum / (255f * size * size);
        }

        internal static byte Light(float share, byte low, byte high) =>
            (byte)Math.Round(low + (high - low) * Math.Clamp(share, 0f, 1f));

        internal static int Wrap(int p, int size) => ((p % size) + size) % size;

        /// <summary>0 to 1, the same for a cell every time.</summary>
        internal static float Hash(int a, int b, uint salt)
        {
            uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ salt ^ 0x9E3779B9u;
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            h *= 0x846ca68bu;
            h ^= h >> 16;
            return (h & 0xFFFF) / 65535f;
        }
    }
}
