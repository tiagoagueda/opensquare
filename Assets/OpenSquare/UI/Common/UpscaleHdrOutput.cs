using System;
using System.Collections.Generic;
using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OpenSquare.UI
{
    /// <summary>
    /// Puts the upscaler and HDR output settings in force (issue #1268); the choices themselves are
    /// <see cref="UpscaleHdr"/>'s.
    ///
    /// Upscaling: the URP asset's upscaling filter and FSR sharpness. FSR and STP run in URP's
    /// post-processing passes, and the game camera draws without post-processing, so while one of them
    /// is in use this turns post-processing on for the game cameras that draw to the screen, and off
    /// again for those it turned on. STP runs on URP's temporal antialiasing, which does not run with
    /// MSAA, so with STP the asset's MSAA is 1.
    ///
    /// HDR: <c>HDROutputSettings.main.RequestHDRModeChange</c> switches the display (the build starts
    /// in SDR). URP takes the brightness of white (paper white) from the Tonemapping volume, not from
    /// <c>HDROutputSettings.paperWhiteNits</c>, unless the volume asks to detect it; so a global volume of
    /// our own overrides the tonemapping's paper white. URP draws the interface at paper white in HDR.
    /// </summary>
    public static class UpscaleHdrOutput
    {
        /// <summary>What the device can run, by URP's own tests.</summary>
        public static UpscaleMachine Machine => new UpscaleMachine
        {
            FsrSupported = FSRUtils.IsSupported(),
            StpSupported = STP.IsSupported(),
        };

        /// <summary>The main display's HDR state. Some members of HDROutputSettings throw where HDR is not available, so they are read only when it is.</summary>
        public static HdrDisplay HdrState
        {
            get
            {
                HDROutputSettings main = HDROutputSettings.main;
                bool available = main != null && main.available;
                return new HdrDisplay
                {
                    Available = available,
                    Active = available && main.active,
                    RuntimeSwitchable = SystemInfo.hdrDisplaySupportFlags.HasFlag(HDRDisplaySupportFlags.RuntimeSwitchable),
                };
            }
        }

        static bool s_WantPost;
        static bool s_Hooked;
        static readonly List<UniversalAdditionalCameraData> s_PostTurnedOn = new List<UniversalAdditionalCameraData>();

        static Volume s_Volume;
        static Tonemapping s_Tonemapping;

        /// <summary>The upscaler, FSR sharpness and (with STP) MSAA on the player build's own URP asset.</summary>
        public static void ApplyPipeline(UniversalRenderPipelineAsset urp, UserSettings s)
        {
            Upscaler effective = UpscaleHdr.Effective(s.Upscaler, urp.renderScale, Machine);
            urp.upscalingFilter = effective switch
            {
                Upscaler.Bilinear => UpscalingFilterSelection.Linear,
                Upscaler.Fsr => UpscalingFilterSelection.FSR,
                Upscaler.Stp => UpscalingFilterSelection.STP,
                _ => UpscalingFilterSelection.Auto,
            };
            urp.fsrOverrideSharpness = true;
            urp.fsrSharpness = UpscaleHdr.CleanSharpness(s.FsrSharpness);
            urp.msaaSampleCount = UpscaleHdr.MsaaWith(urp.msaaSampleCount, effective);
            SetPostProcessing(UpscaleHdr.NeedsPostProcessing(effective));
        }

        /// <summary>HDR on or off as chosen, and the brightness of white.</summary>
        public static void ApplyHdr(UserSettings s)
        {
            if (!Application.isPlaying) return;
            HdrDisplay display = HdrState;
            bool? request = UpscaleHdr.HdrRequest(s.HdrOutput, display, UpscaleHdr.MayChangeDisplay(Environment.GetCommandLineArgs(), Application.isBatchMode));
            if (request.HasValue)
            {
                HDROutputSettings.main.RequestHDRModeChange(request.Value);
            }

            // The volume only matters on an HDR screen; none is made on the others.
            if (s_Volume == null && !(display.Available && (s.HdrOutput || display.Active))) return;
            EnsureVolume();
            s_Tonemapping.detectPaperWhite.Override(false);
            s_Tonemapping.paperWhite.Override(UpscaleHdr.CleanPaperWhite(s.HdrPaperWhite));
        }

        static void EnsureVolume()
        {
            if (s_Volume != null) return;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "HDR brightness";
            s_Tonemapping = profile.Add<Tonemapping>(false); // only paper white is overridden: the mode and the rest stay the project's
            var host = new GameObject("HDR brightness volume");
            UnityEngine.Object.DontDestroyOnLoad(host);
            s_Volume = host.AddComponent<Volume>();
            s_Volume.isGlobal = true;
            s_Volume.priority = 50f; // above the default profile; photo mode's volume (100) overrides no tonemapping
            s_Volume.sharedProfile = profile;
        }

        static void SetPostProcessing(bool want)
        {
            s_WantPost = want;
            if (want && !s_Hooked)
            {
                RenderPipelineManager.beginContextRendering += TurnPostOn;
                s_Hooked = true;
            }

            if (want) return;
            foreach (UniversalAdditionalCameraData data in s_PostTurnedOn)
            {
                if (data != null) data.renderPostProcessing = false;
            }

            s_PostTurnedOn.Clear();
        }

        // Before URP draws a frame: post-processing on for the game cameras that draw to the screen.
        // Done per frame rather than once, as each scene brings its own camera.
        static void TurnPostOn(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!s_WantPost) return;
            foreach (Camera camera in cameras)
            {
                if (camera == null || camera.cameraType != CameraType.Game || camera.targetTexture != null) continue;
                if (!camera.TryGetComponent(out UniversalAdditionalCameraData data) || data.renderType != CameraRenderType.Base) continue;
                if (data.renderPostProcessing) continue;
                data.renderPostProcessing = true;
                s_PostTurnedOn.RemoveAll(d => d == null); // cameras of scenes gone
                s_PostTurnedOn.Add(data);
            }
        }
    }
}
