using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OpenSquare.UI
{
    /// <summary>
    /// Puts the graphics settings in force: quality level, vertical sync,
    /// frame cap, how near walls are drawn in detail, and the render
    /// pipeline's scale, shadow distance and antialiasing.
    ///
    /// The pipeline values live in the project's URP asset. In the editor
    /// that asset is a project file, and changing it at play time would
    /// change the project, so there the pipeline values are left alone; a
    /// player build works on its own copy.
    /// </summary>
    public static class GraphicsOptions
    {
        public static readonly int[] FrameCaps = { 0, 30, 60, 120, 144 };
        public static readonly int[] MsaaSamples = { 1, 2, 4, 8 };
        public static readonly float[] ShadowDistances = { 500f, 1000f, 1500f, 3000f };

        /// <summary>Whether render scale, shadows and antialiasing can change here (a player build).</summary>
        public static bool CanChangePipeline => !Application.isEditor;

        public static void Apply(UserSettings s)
        {
            if (!string.IsNullOrEmpty(s.Quality))
            {
                int level = Array.IndexOf(QualitySettings.names, s.Quality);
                if (level >= 0 && level != QualitySettings.GetQualityLevel())
                {
                    QualitySettings.SetQualityLevel(level, true);
                }
            }

            // After the quality level: SetQualityLevel puts the level's own mipmap limit and filtering back (#1268).
            GraphicsQualityOptions.Apply(s);

            QualitySettings.vSyncCount = s.VSync ? 1 : 0;
            Presentation.Sky.NightWork.Spotlight = s.NightSpotlight;
            Presentation.Sky.NightWork.LiftStrength = s.NightLift;
            Presentation.Utilities.NetworkLinesView.DetailDistanceM = s.WallDetailDistance;
            Application.targetFrameRate = s.FrameRateCap > 0 ? s.FrameRateCap : -1;
            BackgroundFrameCap.SettingsApplied(); // in the background or idle, its pace again; the new settings when it ends (#1268)

            if (CanChangePipeline && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = Mathf.Clamp(s.RenderScale, 0.5f, 2f);
                urp.shadowDistance = Mathf.Clamp(s.ShadowDistance, 100f, 5000f);
                urp.shadowCascadeCount = Core.Setup.GraphicsPresets.CascadesFor(s.ShadowDistance); // two for the short distance (#1013)
                urp.msaaSampleCount = Array.IndexOf(MsaaSamples, s.Msaa) >= 0 ? s.Msaa : 1;
                UpscaleHdrOutput.ApplyPipeline(urp, s); // upscaler, after the scale and antialiasing it depends on (#1268)
            }

            UpscaleHdrOutput.ApplyHdr(s);
        }
    }
}
