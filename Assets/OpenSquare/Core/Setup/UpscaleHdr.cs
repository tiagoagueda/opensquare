using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Setup
{
    /// <summary>How the city, drawn below 100 % render scale, is brought up to the screen (issue #1268).</summary>
    public enum Upscaler
    {
        /// <summary>URP's own choice: nearest-pixel at whole-number scales, else bilinear.</summary>
        Automatic = 0,

        /// <summary>Plain bilinear filtering.</summary>
        Bilinear = 1,

        /// <summary>AMD FidelityFX Super Resolution 1: edge-aware upscale and sharpening.</summary>
        Fsr = 2,

        /// <summary>Unity's Spatial-Temporal Post-processing: temporal upscale with its own antialiasing.</summary>
        Stp = 3,
    }

    /// <summary>What the graphics device can do for upscaling, as URP itself tests it.</summary>
    public struct UpscaleMachine
    {
        /// <summary>FSR 1 runs (URP's <c>FSRUtils.IsSupported</c>: shader model 4.5).</summary>
        public bool FsrSupported;

        /// <summary>STP runs (URP's <c>STP.IsSupported</c>: compute shaders, not OpenGL ES).</summary>
        public bool StpSupported;
    }

    /// <summary>The main display's HDR state, as Unity reports it.</summary>
    public struct HdrDisplay
    {
        /// <summary>The display can show HDR and the build allows it (<c>HDROutputSettings.main.available</c>).</summary>
        public bool Available;

        /// <summary>HDR output is on now (<c>HDROutputSettings.main.active</c>).</summary>
        public bool Active;

        /// <summary>HDR can be switched on and off while the game runs (<c>HDRDisplaySupportFlags.RuntimeSwitchable</c>).</summary>
        public bool RuntimeSwitchable;
    }

    /// <summary>
    /// The upscaler and HDR output choices of the Graphics tab (issue #1268): which options a machine
    /// offers, which the pipeline really gets, and when a row shows. Unity-free, tested in .NET;
    /// <c>UI/Common/UpscaleHdrOutput.cs</c> puts them in force.
    /// </summary>
    public static class UpscaleHdr
    {
        /// <summary>URP's own FSR sharpness default (<c>FSRUtils.kDefaultSharpnessLinear</c>).</summary>
        public const float DefaultSharpness = 0.92f;

        /// <summary>Brightness of white on an HDR screen, nits (URP's tonemapping paper white allows 0 to 400).</summary>
        public const float MinPaperWhite = 80f;
        public const float MaxPaperWhite = 400f;
        public const float DefaultPaperWhite = 200f;

        /// <summary>URP draws at full size when the render scale is within this of 100 % (<c>kRenderScaleThreshold</c>).</summary>
        public const float UrpScaleThreshold = 0.05f;

        /// <summary>True when the render scale is low enough for URP to upscale, so the upscaler matters.</summary>
        public static bool Upscales(float renderScale) => renderScale < 1f - UrpScaleThreshold + 0.001f;

        /// <summary>A saved upscaler, or <see cref="Upscaler.Automatic"/> for a value from an edited file.</summary>
        public static Upscaler Clean(Upscaler chosen) => Enum.IsDefined(typeof(Upscaler), chosen) ? chosen : Upscaler.Automatic;

        /// <summary>The upscalers this machine offers, in the page's order.</summary>
        public static IReadOnlyList<Upscaler> Choices(UpscaleMachine machine)
        {
            var list = new List<Upscaler> { Upscaler.Automatic, Upscaler.Bilinear };
            if (machine.FsrSupported) list.Add(Upscaler.Fsr);
            if (machine.StpSupported) list.Add(Upscaler.Stp);
            return list;
        }

        /// <summary>
        /// The upscaler the pipeline gets: the player's choice below 100 %, <see cref="Upscaler.Automatic"/>
        /// at 100 % and above (FSR and STP would otherwise still run there, as sharpening and temporal
        /// antialiasing) and when the machine cannot run the choice.
        /// </summary>
        public static Upscaler Effective(Upscaler chosen, float renderScale, UpscaleMachine machine)
        {
            if (!Upscales(renderScale)) return Upscaler.Automatic;
            chosen = Clean(chosen);
            if (chosen == Upscaler.Fsr && !machine.FsrSupported) return Upscaler.Automatic;
            if (chosen == Upscaler.Stp && !machine.StpSupported) return Upscaler.Automatic;
            return chosen;
        }

        /// <summary>
        /// FSR and STP run in URP's post-processing passes, so the game camera needs post-processing on
        /// while one of them is in use (it is off otherwise).
        /// </summary>
        public static bool NeedsPostProcessing(Upscaler effective) => effective == Upscaler.Fsr || effective == Upscaler.Stp;

        /// <summary>
        /// The antialiasing samples with <paramref name="effective"/>: STP runs on URP's temporal
        /// antialiasing, which does not run with MSAA, so STP turns MSAA off; it smooths edges itself.
        /// </summary>
        public static int MsaaWith(int msaa, Upscaler effective) => effective == Upscaler.Stp ? 1 : msaa;

        /// <summary>The Upscaling row shows below 100 % render scale only.</summary>
        public static bool ShowsUpscaling(float renderScale) => Upscales(renderScale);

        /// <summary>The FSR sharpness slider shows when FSR is chosen and runs.</summary>
        public static bool ShowsSharpness(Upscaler chosen, float renderScale, UpscaleMachine machine) =>
            Effective(chosen, renderScale, machine) == Upscaler.Fsr;

        /// <summary>The line on antialiasing shows when STP is chosen and runs.</summary>
        public static bool ShowsStpNote(Upscaler chosen, float renderScale, UpscaleMachine machine) =>
            Effective(chosen, renderScale, machine) == Upscaler.Stp;

        /// <summary>FSR sharpness from 0 to 1; the default for a missing or damaged value.</summary>
        public static float CleanSharpness(float sharpness) =>
            float.IsNaN(sharpness) || float.IsInfinity(sharpness) ? DefaultSharpness : Math.Max(0f, Math.Min(1f, sharpness));

        /// <summary>Brightness of white within <see cref="MinPaperWhite"/> to <see cref="MaxPaperWhite"/>; the default for a damaged value.</summary>
        public static float CleanPaperWhite(float nits) =>
            float.IsNaN(nits) || float.IsInfinity(nits) || nits <= 0f ? DefaultPaperWhite : Math.Max(MinPaperWhite, Math.Min(MaxPaperWhite, nits));

        /// <summary>
        /// The HDR row shows when the display can show HDR and the game can switch it; where it cannot be
        /// switched at run time it shows only if HDR is already on (so the brightness can be set).
        /// </summary>
        public static bool ShowsHdr(HdrDisplay display) => display.Available && (display.RuntimeSwitchable || display.Active);

        /// <summary>The brightness-of-white slider shows with the HDR row while HDR is chosen or on.</summary>
        public static bool ShowsPaperWhite(bool hdrChosen, HdrDisplay display) => ShowsHdr(display) && (hdrChosen || display.Active);

        /// <summary>
        /// The HDR mode to ask Unity for, or null to leave it: only when the display can switch, the run
        /// may change the display (<paramref name="mayChange"/>), and the choice differs from the state.
        /// </summary>
        public static bool? HdrRequest(bool hdrChosen, HdrDisplay display, bool mayChange)
        {
            if (!mayChange || !display.Available || !display.RuntimeSwitchable) return null;
            if (hdrChosen == display.Active) return null;
            return hdrChosen;
        }

        /// <summary>
        /// False in batch mode and with any of the game's developer or automation switches (<c>-os…</c>:
        /// scripted runs and offscreen shots), which keep the display in SDR as <see cref="ScreenStart"/> keeps its size.
        /// </summary>
        public static bool MayChangeDisplay(string[] arguments, bool batchMode)
        {
            if (batchMode) return false;
            foreach (string a in arguments ?? Array.Empty<string>())
            {
                if (a != null && a.StartsWith("-os", StringComparison.OrdinalIgnoreCase)) return false;
            }

            return true;
        }
    }
}
