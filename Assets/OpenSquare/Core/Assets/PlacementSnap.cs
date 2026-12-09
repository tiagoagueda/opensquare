using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// How finely a placed asset's position and heading are kept: to the
    /// centimetre and to a hundredth of a degree, so every machine stores the
    /// same numbers. A hundredth, not a tenth (issue #945): a real landmark in
    /// pieces 2 km long, turned by up to 0.05 degree about its middle, moved its
    /// ends sideways by a metre and broke the deck at its joins.
    /// </summary>
    public static class PlacementSnap
    {
        /// <summary>Degrees a heading is kept to.</summary>
        public const float YawStep = 0.01f;

        /// <summary>The heading kept for <paramref name="yaw"/> degrees: to a hundredth, in [0, 360).</summary>
        public static float Yaw(float yaw)
        {
            float y = (float)Math.Round(yaw * 100f) / 100f % 360f;
            return y < 0f ? y + 360f : y;
        }
    }
}
