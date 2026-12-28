namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The tiles of a bridge's stone, brick and timber (#1765), as <see cref="PavingPatterns"/> has them for streets: grey,
    /// laid upright on walls and piers, x along the wall and y up it.
    /// </summary>
    public static class BridgePatterns
    {
        /// <summary>Squared stone in courses 45 cm high, blocks 90 cm long, each course half a block on.</summary>
        public static class Stone
        {
            public const int Size = 128;
            public const float TileMetres = 1.8f;
            public const int Courses = 4, BlocksPerCourse = 2;

            public static byte Shade(int x, int y) => Laid(x, y, Size, Courses, BlocksPerCourse, 1.1f, 0x2F6E2B1u, 0.80f);

            public static byte[] Pixels() => PavingPatterns.Pixels(Size, Shade);

            public static float Mean() => PavingPatterns.Mean(Size, Shade);
        }

        /// <summary>Bricks 22.5 by 7.5 cm with their joints, each course half a brick on.</summary>
        public static class Brick
        {
            public const int Size = 96;
            public const float TileMetres = 0.9f;
            public const int Courses = 12, BlocksPerCourse = 4;

            public static byte Shade(int x, int y) => Laid(x, y, Size, Courses, BlocksPerCourse, 0.6f, 0x1B873593u, 0.74f);

            public static byte[] Pixels() => PavingPatterns.Pixels(Size, Shade);

            public static float Mean() => PavingPatterns.Mean(Size, Shade);
        }

        /// <summary>Boards 20 cm wide, laid level, with a grain along them.</summary>
        public static class Timber
        {
            public const int Size = 96;
            public const float TileMetres = 1.2f;
            public const int Boards = 6;

            public static byte Shade(int x, int y)
            {
                const int board = Size / Boards;
                x = PavingPatterns.Wrap(x, Size);
                y = PavingPatterns.Wrap(y, Size);
                if (y % board == 0) return 120;
                float tone = 0.72f + 0.14f * PavingPatterns.Hash(y / board, 0, 0x7A3C11u) + 0.14f * PavingPatterns.Hash(y, x / 24, 0x55D1A7u);
                return PavingPatterns.Light(tone, 120, 250);
            }

            public static byte[] Pixels() => PavingPatterns.Pixels(Size, Shade);

            public static float Mean() => PavingPatterns.Mean(Size, Shade);
        }

        /// <summary>Blocks in courses with joints <paramref name="joint"/> pixels wide on each side, each block a little lighter or darker.</summary>
        static byte Laid(int x, int y, int size, int courses, int blocks, float joint, uint salt, float darkest)
        {
            x = PavingPatterns.Wrap(x, size);
            y = PavingPatterns.Wrap(y, size);
            int height = size / courses, length = size / blocks, course = y / height;
            int shifted = PavingPatterns.Wrap(x + course % 2 * (length / 2), size), block = shifted / length;
            float u = shifted % length + 0.5f, v = y % height + 0.5f;
            float edge = System.Math.Min(System.Math.Min(u, length - u), System.Math.Min(v, height - v));
            if (edge < joint) return 150;
            return PavingPatterns.Light(darkest + (1f - darkest) * PavingPatterns.Hash(course, block, salt), 150, 250);
        }
    }
}
