using System;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The pattern setts (and calçada) are drawn with (#592): rows of stones
    /// laid across the road in a running bond, each a little lighter or darker
    /// than the next, with darker joints between them and their edges worn
    /// round. A grey tile, the road's setts colour tinting it, laid along each
    /// road (<see cref="RoadMeshBuilder"/>'s texture coordinates, in metres).
    /// Unity-free; the road presenter makes the texture from <see cref="Pixels"/>.
    /// </summary>
    public static class SettsPattern
    {
        /// <summary>The tile's pixels a side, and the stretch of road it covers, metres a side.</summary>
        public const int Size = 96;
        public const float TileMetres = 1.6f;

        /// <summary>Rows of stones along the tile, and stones across each row: setts about 27 cm by 20 cm.</summary>
        public const int Rows = 8, StonesPerRow = 6;

        /// <summary>How dark a joint is, and how light the stones are at most, 0 to 255.</summary>
        public const byte Joint = 110, Stone = 250;

        /// <summary>Half a joint's width and how far a stone's edge is worn round, as shares of a stone's size.</summary>
        const float JointShare = 0.07f, WornShare = 0.22f;

        const int RowPixels = Size / Rows, StonePixels = Size / StonesPerRow;

        /// <summary>
        /// How light the tile is at a pixel (x across the road, y along it),
        /// 0 to 255; it repeats every <see cref="Size"/> pixels both ways.
        /// </summary>
        public static byte Shade(int x, int y)
        {
            x = Wrap(x);
            y = Wrap(y);
            int row = y / RowPixels;
            // Each row is laid half a stone along from the last.
            int shifted = Wrap(x + (row % 2) * (StonePixels / 2));
            int stone = shifted / StonePixels;
            float u = (shifted % StonePixels + 0.5f) / StonePixels;
            float v = (y % RowPixels + 0.5f) / RowPixels;
            float edge = Math.Min(Math.Min(u, 1f - u), Math.Min(v, 1f - v));
            if (edge < JointShare)
            {
                return Joint;
            }

            // Each stone its own tone, worn darker towards its edges.
            float tone = 0.80f + 0.20f * Hash(row, stone);
            float worn = Math.Min(1f, (edge - JointShare) / WornShare);
            float light = tone * (0.78f + 0.22f * worn);
            return (byte)Math.Round(Joint + (Stone - Joint) * light);
        }

        /// <summary>The tile as RGBA bytes, row by row from y = 0: grey, opaque.</summary>
        public static byte[] Pixels()
        {
            var bytes = new byte[Size * Size * 4];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    byte s = Shade(x, y);
                    int i = (y * Size + x) * 4;
                    bytes[i] = s;
                    bytes[i + 1] = s;
                    bytes[i + 2] = s;
                    bytes[i + 3] = 255;
                }
            }

            return bytes;
        }

        /// <summary>The tile's mean lightness, 0 to 1: the road's setts colour is divided by it so the road keeps its tone from afar.</summary>
        public static float Mean()
        {
            long sum = 0;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++) sum += Shade(x, y);
            }

            return sum / (255f * Size * Size);
        }

        static int Wrap(int p) => ((p % Size) + Size) % Size;

        /// <summary>0 to 1, the same for a stone every time.</summary>
        static float Hash(int row, int stone)
        {
            uint h = (uint)(row * 73856093) ^ (uint)(stone * 19349663) ^ 0x9E3779B9u;
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            h *= 0x846ca68bu;
            h ^= h >> 16;
            return (h & 0xFFFF) / 65535f;
        }
    }
}
