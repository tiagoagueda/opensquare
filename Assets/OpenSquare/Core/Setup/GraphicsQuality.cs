using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// The quality values of the graphics page that go beyond the preset
    /// (issue #1268): texture quality, texture filtering and shadow quality.
    /// Each is a small step number; <see cref="Unset"/> (-1) means "follow the
    /// quality level", which is what a settings file from before them gets, so
    /// nothing changes for an existing player until they pick a value or a
    /// preset. Unity-free, tested in .NET; <c>UI/Common/GraphicsQualityOptions.cs</c>
    /// puts the values in force.
    ///
    /// Object detail distance (lodBias, meshLodThreshold) does nothing for the
    /// game's own meshes today, which have no detail levels; it is for models
    /// that have them (see docs/PERFORMANCE.md).
    /// </summary>
    public static class GraphicsQuality
    {
        /// <summary>A value not chosen: leave what the quality level sets.</summary>
        public const int Unset = -1;

        /// <summary>Texture quality steps: Full, Half, Quarter. The step is the mipmap limit.</summary>
        public const int TextureFull = 0, TextureHalf = 1, TextureQuarter = 2;

        /// <summary>Texture filtering steps: Off, On, Forced (anisotropic filtering).</summary>
        public const int FilteringOff = 0, FilteringOn = 1, FilteringForced = 2;

        /// <summary>Shadow quality steps: Low, Medium, High, Very high.</summary>
        public const int ShadowLow = 0, ShadowMedium = 1, ShadowHigh = 2, ShadowVeryHigh = 3;

        /// <summary>Object detail distance steps: Near, Medium, Far, Very far.</summary>
        public const int DetailNear = 0, DetailMedium = 1, DetailFar = 2, DetailVeryFar = 3;

        /// <summary>QualitySettings.lodBias of each object detail step: how far detailed models stay.</summary>
        public static readonly float[] LodBiases = { 0.5f, 1f, 1.5f, 2f };

        /// <summary>QualitySettings.meshLodThreshold of each step (Mesh LOD error threshold; a higher value goes to coarser Mesh LODs sooner, so it falls as the distance grows).</summary>
        public static readonly float[] MeshLodThresholds = { 2f, 1f, 0.5f, 0.25f };

        /// <summary>The main light's shadow map size for each shadow quality step.</summary>
        public static readonly int[] ShadowResolutions = { 1024, 2048, 4096, 8192 };

        /// <summary>The values of one preset.</summary>
        public struct Values
        {
            public int Texture;
            public int Filtering;
            public int Shadow;
            public int Detail;
        }

        /// <summary>
        /// The values a quality preset (ProjectSettings/QualitySettings.asset)
        /// stands for: the mipmap limit and anisotropic setting of the level,
        /// and a shadow map size that grows with it. Unknown names give Medium's.
        /// </summary>
        public static Values ForPreset(string preset)
        {
            switch (preset)
            {
                case "Very Low": return new Values { Detail = DetailNear, Texture = TextureHalf, Filtering = FilteringOff, Shadow = ShadowLow };
                case "Low": return new Values { Detail = DetailNear, Texture = TextureFull, Filtering = FilteringOff, Shadow = ShadowLow };
                case "High": return new Values { Detail = DetailMedium, Texture = TextureFull, Filtering = FilteringOn, Shadow = ShadowMedium };
                case "Very High": return new Values { Detail = DetailFar, Texture = TextureFull, Filtering = FilteringForced, Shadow = ShadowHigh };
                case "Ultra": return new Values { Detail = DetailVeryFar, Texture = TextureFull, Filtering = FilteringForced, Shadow = ShadowHigh };
                default: return new Values { Detail = DetailMedium, Texture = TextureFull, Filtering = FilteringOn, Shadow = ShadowMedium };
            }
        }

        public static int ClampTexture(int v) => v == Unset ? Unset : Math.Max(TextureFull, Math.Min(TextureQuarter, v));
        public static int ClampFiltering(int v) => v == Unset ? Unset : Math.Max(FilteringOff, Math.Min(FilteringForced, v));
        public static int ClampDetail(int v) => v == Unset ? Unset : Math.Max(DetailNear, Math.Min(DetailVeryFar, v));

        /// <summary>The lodBias of a step; <see cref="Unset"/> gives Medium's.</summary>
        public static float LodBias(int step) => LodBiases[step == Unset ? DetailMedium : ClampDetail(step)];

        /// <summary>The meshLodThreshold of a step; <see cref="Unset"/> gives Medium's.</summary>
        public static float MeshLodThreshold(int step) => MeshLodThresholds[step == Unset ? DetailMedium : ClampDetail(step)];

        /// <summary>The step whose lodBias is nearest <paramref name="lodBias"/> (for showing what the quality level has).</summary>
        public static int NearestDetail(float lodBias)
        {
            int best = 0;
            for (int i = 1; i < LodBiases.Length; i++)
            {
                if (Math.Abs(LodBiases[i] - lodBias) < Math.Abs(LodBiases[best] - lodBias)) best = i;
            }

            return best;
        }

        public static int ClampShadow(int v) => v == Unset ? Unset : Math.Max(ShadowLow, Math.Min(ShadowVeryHigh, v));

        /// <summary>The shadow map size of a step; out-of-range steps are clamped, and <see cref="Unset"/> gives Medium's.</summary>
        public static int ShadowResolution(int step) => ShadowResolutions[step == Unset ? ShadowMedium : ClampShadow(step)];

        /// <summary>The step whose shadow map size is nearest <paramref name="resolution"/> (for showing what the project's asset has).</summary>
        public static int NearestShadow(int resolution)
        {
            int best = 0;
            for (int i = 1; i < ShadowResolutions.Length; i++)
            {
                if (Math.Abs(ShadowResolutions[i] - resolution) < Math.Abs(ShadowResolutions[best] - resolution)) best = i;
            }

            return best;
        }
    }
}
