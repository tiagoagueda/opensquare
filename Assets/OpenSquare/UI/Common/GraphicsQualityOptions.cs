using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OpenSquare.UI
{
    /// <summary>
    /// Puts the quality values of issue #1268 in force: texture quality
    /// (the global mipmap limit), texture filtering (anisotropic) and shadow
    /// quality (the URP main light's shadow map size). The steps and the
    /// preset table are <see cref="GraphicsQuality"/>. Run after the quality
    /// level is set, as <c>QualitySettings.SetQualityLevel</c> puts the
    /// level's own mipmap limit and filtering back. A value left at
    /// <see cref="GraphicsQuality.Unset"/> is left to the level (or, for the
    /// shadow map, to the project's asset).
    /// </summary>
    public static class GraphicsQualityOptions
    {
        public static void Apply(UserSettings s)
        {
            if (s.TextureQuality != GraphicsQuality.Unset)
            {
                QualitySettings.globalTextureMipmapLimit = GraphicsQuality.ClampTexture(s.TextureQuality);
            }

            if (s.TextureFiltering != GraphicsQuality.Unset)
            {
                QualitySettings.anisotropicFiltering = GraphicsQuality.ClampFiltering(s.TextureFiltering) switch
                {
                    GraphicsQuality.FilteringOff => AnisotropicFiltering.Disable,
                    GraphicsQuality.FilteringForced => AnisotropicFiltering.ForceEnable,
                    _ => AnisotropicFiltering.Enable,
                };
            }

            if (s.ObjectDetail != GraphicsQuality.Unset)
            {
                QualitySettings.lodBias = GraphicsQuality.LodBias(s.ObjectDetail);
                QualitySettings.meshLodThreshold = GraphicsQuality.MeshLodThreshold(s.ObjectDetail);
            }

            // Pipeline values only in a player build (GraphicsOptions.CanChangePipeline).
            if (s.ShadowQuality != GraphicsQuality.Unset && GraphicsOptions.CanChangePipeline
                && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.mainLightShadowmapResolution = GraphicsQuality.ShadowResolution(s.ShadowQuality);
            }
        }

        /// <summary>A quality preset was chosen: the values are the preset's, stored so they can be changed one by one.</summary>
        public static void FollowPreset(UserSettings s, string preset)
        {
            GraphicsQuality.Values v = GraphicsQuality.ForPreset(preset);
            s.TextureQuality = v.Texture;
            s.TextureFiltering = v.Filtering;
            s.ShadowQuality = v.Shadow;
            s.ObjectDetail = v.Detail;
        }

        /// <summary>The step to show: the stored one, or what the level (or the project's asset) has now.</summary>
        public static int ShownTexture(UserSettings s) =>
            s.TextureQuality != GraphicsQuality.Unset ? s.TextureQuality : GraphicsQuality.ClampTexture(QualitySettings.globalTextureMipmapLimit);

        public static int ShownFiltering(UserSettings s)
        {
            if (s.TextureFiltering != GraphicsQuality.Unset) return s.TextureFiltering;
            switch (QualitySettings.anisotropicFiltering)
            {
                case AnisotropicFiltering.Disable: return GraphicsQuality.FilteringOff;
                case AnisotropicFiltering.ForceEnable: return GraphicsQuality.FilteringForced;
                default: return GraphicsQuality.FilteringOn;
            }
        }

        public static int ShownDetail(UserSettings s) =>
            s.ObjectDetail != GraphicsQuality.Unset ? s.ObjectDetail : GraphicsQuality.NearestDetail(QualitySettings.lodBias);

        public static int ShownShadow(UserSettings s)
        {
            if (s.ShadowQuality != GraphicsQuality.Unset) return s.ShadowQuality;
            return GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp
                ? GraphicsQuality.NearestShadow(urp.mainLightShadowmapResolution)
                : GraphicsQuality.ShadowMedium;
        }
    }
}
