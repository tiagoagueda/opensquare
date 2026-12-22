using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>Under what water a bed lies, for the view without the water surface (issue #1267).</summary>
    public enum WaterBedKind
    {
        /// <summary>No water over the ground here.</summary>
        Dry,

        /// <summary>The sea, or land it covers at this tide: the depth follows the tide.</summary>
        Sea,

        /// <summary>A river, lake, pond or reservoir: the depth is below its own surface.</summary>
        Inland,
    }

    /// <summary>
    /// The depth of a river, lake or sea bed below the water over it, as the
    /// view without the water surface reads it under the cursor (issue #1267).
    /// Display only: nothing here changes the map. Unity-free, tested in .NET.
    /// </summary>
    public static class WaterBed
    {
        /// <summary>Less water than this over the ground is taken for dry ground, metres.</summary>
        public const float WetFrom = 0.05f;

        /// <summary>
        /// What water lies over ground at <paramref name="ground"/>, given the
        /// stored water surface there (NaN where dry), whether that surface is
        /// the sea's (it then rises and falls with the tide) and the sea's level
        /// now. Sea ground the tide has left is dry.
        /// </summary>
        public static WaterBedKind Kind(float ground, float surface, bool tidal, float tideNow)
        {
            if (float.IsNaN(surface)) return WaterBedKind.Dry;
            if (tidal) return tideNow - ground > WetFrom ? WaterBedKind.Sea : WaterBedKind.Dry;
            return surface - ground > WetFrom ? WaterBedKind.Inland : WaterBedKind.Dry;
        }

        /// <summary>
        /// Metres of water over the bed: below the tide's level now on the sea,
        /// below the water's own surface on a river or lake; 0 on dry ground.
        /// </summary>
        public static float Depth(float ground, float surface, bool tidal, float tideNow) =>
            Kind(ground, surface, tidal, tideNow) switch
            {
                WaterBedKind.Sea => tideNow - ground,
                WaterBedKind.Inland => surface - ground,
                _ => 0f,
            };
    }
}
