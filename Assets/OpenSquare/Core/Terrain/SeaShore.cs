using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// How far the look of a beach reaches from the sea (issue #1820): ground near sea level is sand by the sea, and has
    /// its own grass, bare ground and snow further inland, in a polder or on reclaimed land. From a grid of where the sea is.
    /// Unity-free; tested in .NET (<c>SeaShoreTests</c>).
    /// </summary>
    public static class SeaShore
    {
        /// <summary>Low ground is all beach up to this far from the sea, metres.</summary>
        public const float Full = 100f;

        /// <summary>From this far from the sea, metres, it is none.</summary>
        public const float None = 250f;

        /// <summary>
        /// Fills <paramref name="beach"/> (255 a beach, 0 inland) from the cells of the sea, w by h, each
        /// <paramref name="cell"/> metres wide. On a coarse grid the cells next to the sea still count.
        /// </summary>
        public static void Fill(bool[] sea, int w, int h, float cell, byte[] beach)
        {
            // Two passes of a chamfer distance: the way in straight and diagonal steps, some 8 % over the true one at most.
            const float diagonal = 1.4142f;
            var far = new float[w * h];
            for (int j = 0; j < h; j++)
            {
                for (int i = 0; i < w; i++)
                {
                    int at = j * w + i;
                    float d = sea[at] ? 0f : float.MaxValue;
                    if (i > 0) d = Math.Min(d, far[at - 1] + 1f);
                    if (j > 0)
                    {
                        d = Math.Min(d, far[at - w] + 1f);
                        if (i > 0) d = Math.Min(d, far[at - w - 1] + diagonal);
                        if (i < w - 1) d = Math.Min(d, far[at - w + 1] + diagonal);
                    }

                    far[at] = d;
                }
            }

            float full = Math.Max(Full, cell), none = Math.Max(None, cell * 2f);
            for (int j = h - 1; j >= 0; j--)
            {
                for (int i = w - 1; i >= 0; i--)
                {
                    int at = j * w + i;
                    float d = far[at];
                    if (i < w - 1) d = Math.Min(d, far[at + 1] + 1f);
                    if (j < h - 1)
                    {
                        d = Math.Min(d, far[at + w] + 1f);
                        if (i > 0) d = Math.Min(d, far[at + w - 1] + diagonal);
                        if (i < w - 1) d = Math.Min(d, far[at + w + 1] + diagonal);
                    }

                    far[at] = d;
                    beach[at] = (byte)(255f * Math.Max(0f, Math.Min(1f, (none - d * cell) / (none - full))) + 0.5f);
                }
            }
        }
    }
}
