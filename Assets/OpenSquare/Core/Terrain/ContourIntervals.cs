using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The heights the contour lines are drawn at (issue #413): a minor line every <c>Minor</c> metres and a
    /// thicker major line every <c>MajorEvery</c> minor lines. The interval follows the camera, so the lines stay
    /// readable from street level to the whole map. Unity-free, tested in .NET (<c>ContourIntervalTests</c>).
    /// </summary>
    public static class ContourIntervals
    {
        /// <summary>The intervals offered, in metres: 1, 2, 5, 10, 20, 50 ... as on a printed map.</summary>
        static readonly float[] s_Steps =
        {
            0.5f, 1f, 2f, 5f, 10f, 20f, 50f, 100f, 200f, 500f, 1000f,
        };

        /// <summary>A major line every this many minor ones.</summary>
        public const int MajorEvery = 5;

        /// <summary>About this many minor lines fit between the camera's height and the ground.</summary>
        const float LinesBelowCamera = 40f;

        /// <summary>
        /// The minor interval for a camera <paramref name="heightAboveGround"/> metres up: the nearest round step
        /// at or above a fortieth of the height. <paramref name="overrideMetres"/>, when above zero, is the
        /// player's own interval and wins.
        /// </summary>
        public static float Minor(float heightAboveGround, float overrideMetres = 0f)
        {
            if (overrideMetres > 0f && !float.IsNaN(overrideMetres)) return overrideMetres;
            float wanted = float.IsNaN(heightAboveGround) ? 1f : Math.Max(0f, heightAboveGround) / LinesBelowCamera;
            foreach (float step in s_Steps)
            {
                if (step >= wanted) return step;
            }

            return s_Steps[s_Steps.Length - 1];
        }

        /// <summary>Whether a contour at <paramref name="height"/> is a major one for a minor interval.</summary>
        public static bool IsMajor(float height, float minor)
        {
            if (minor <= 0f) return false;
            double n = Math.Round(height / minor);
            return Math.Abs(height - n * minor) < minor * 0.01f && (long)n % MajorEvery == 0;
        }

        /// <summary>The player's opacity setting brought within 0.1 and 1.</summary>
        public static float ClampOpacity(float opacity) =>
            float.IsNaN(opacity) ? DefaultOpacity : Math.Min(1f, Math.Max(0.1f, opacity));

        /// <summary>The opacity of a new settings file.</summary>
        public const float DefaultOpacity = 0.6f;

        /// <summary>The player's interval override brought to zero (automatic) or a sane number of metres.</summary>
        public static float ClampOverride(float metres) =>
            float.IsNaN(metres) || metres <= 0f ? 0f : Math.Min(1000f, Math.Max(0.25f, metres));
    }
}
