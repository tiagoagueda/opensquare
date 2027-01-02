using System;

namespace OpenSquare.Core.Sky
{
    /// <summary>
    /// How thick the fog is drawn for a camera at a height (#2136). Near the
    /// ground it is the weather's own density; as the camera rises it thins, as
    /// if the fog lay in a shallow layer over the ground, so a town seen from
    /// high above stays visible and can still be played. Drawing only: the
    /// weather and the simulation keep their visibility.
    /// </summary>
    public static class FogHeight
    {
        /// <summary>
        /// The most optical depth the fog ever has straight down to the ground,
        /// however high the camera: 3.912 / 6, a fog layer a sixth of the
        /// visibility deep (30 m in 180 m visibility). More than half of the
        /// town's colour then always comes through from straight above.
        /// </summary>
        public const float MaxDepthDown = 0.652f;

        /// <summary>
        /// The exponential fog density to draw with, from the weather's density
        /// at the ground (3.912 / visibility) and the camera's height above the
        /// ground below it, metres. Falls smoothly and never rises with height.
        /// </summary>
        public static float Density(float groundDensity, float heightAboveGround)
        {
            if (!(groundDensity > 0f) || !(heightAboveGround > 0f))
            {
                return groundDensity;
            }

            double r = groundDensity * (double)heightAboveGround / MaxDepthDown;
            return (float)(groundDensity / Math.Sqrt(1 + r * r));
        }
    }
}
