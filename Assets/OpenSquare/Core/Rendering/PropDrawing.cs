using System;

namespace OpenSquare.Core.Rendering
{
    /// <summary>
    /// How the hand-placed props and trees are drawn (issue #698: a painted wood is tens of
    /// thousands of trees), Unity-free so it can be tested. They are kept in map chunks
    /// (<see cref="InstanceChunks"/>): a chunk no camera sees is skipped whole, and a chunk
    /// farther than <see cref="StillFrom"/> is drawn from batches made once, its trees standing
    /// still (no sway at that distance) in the look of the season they had when made, made
    /// again when the look may have changed (<see cref="LookToken"/>). Near chunks are drawn
    /// tree by tree, swaying, each in its own look of the day.
    /// </summary>
    public static class PropDrawing
    {
        /// <summary>The side of a chunk, metres (the same as the asset models' batching chunks).</summary>
        public const float ChunkSize = InstanceChunks.DefaultChunkSize;

        /// <summary>Farther than this from every camera a chunk is drawn still from its batches, metres.</summary>
        public const float StillFrom = 700f;

        /// <summary>How many days of the year the still batches' seasonal look stays the same: they are made again no more often.</summary>
        public const int LookDays = 4;

        /// <summary>A model's height when it is not known yet, metres (a tall tree).</summary>
        public const float DefaultHeight = 30f;

        /// <summary>Whether a chunk this far from the nearest camera is drawn still from its batches.</summary>
        public static bool DrawStill(float distance) => distance > StillFrom;

        /// <summary>
        /// How far past its place a model of this footprint (metres; 0 when not known) reaches
        /// sideways at a size, for a chunk's bounds: half its diagonal, at least 2 m.
        /// </summary>
        public static float Reach(double width, double depth, float size)
        {
            double w = width > 0 ? width : 4, d = depth > 0 ? depth : 4;
            float s = size > 0f ? size : 1f;
            return Math.Max(2f, (float)(0.5 * Math.Sqrt(w * w + d * d)) * s);
        }

        /// <summary>A model's height at a size, metres; <see cref="DefaultHeight"/> when not known.</summary>
        public static float Height(double height, float size) => (height > 0 ? (float)height : DefaultHeight) * (size > 0f ? size : 1f);

        /// <summary>
        /// What the still batches' look depends on: whether the sky runs, the day of the year in
        /// steps of <see cref="LookDays"/>, the climate's shift, a tropical climate, and whether
        /// snow shows. Batches made under another token are made again.
        /// </summary>
        public static int LookToken(bool active, float yearFraction, int shiftDays, bool tropical, bool snow)
        {
            if (!active) return snow ? -2 : -1;
            double f = float.IsNaN(yearFraction) ? 0.5 : yearFraction - Math.Floor(yearFraction);
            int step = (int)Math.Floor(f * 365.0 / LookDays);
            unchecked
            {
                int h = step;
                h = h * 397 ^ shiftDays;
                h = h * 397 ^ (tropical ? 1 : 0);
                h = h * 397 ^ (snow ? 1 : 0);
                return h & 0x7fffffff;
            }
        }
    }
}
