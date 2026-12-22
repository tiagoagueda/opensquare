using System;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        // ---------- Graphics: upscaler and HDR output (#1268) ----------

        /// <summary>Shows or hides the upscaling rows for the render scale now; the render scale slider calls it.</summary>
        static Action s_RefreshUpscale;

        /// <summary>Upscaling (below 100 % render scale only) and FSR sharpness, under the Render scale row.</summary>
        static void BuildGraphicsUpscale(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;
            UpscaleMachine machine = UpscaleHdrOutput.Machine;

            var choices = UpscaleHdr.Choices(machine).Select(u => (u, UpscalerLabel(u))).ToList();
            // TRANSLATORS: the label of a setting on the Graphics tab: the method that enlarges the picture to the screen when the render scale is below 100 %; choices are Automatic, Bilinear, FSR 1 and STP.
            VisualElement upscaling = Ui.Field("Upscaling", Ui.Segmented(choices,
                () => UpscaleHdr.Clean(s.Upscaler), v => { s.Upscaler = v; Changed(); s_RefreshUpscale?.Invoke(); }));
            scroll.Add(upscaling);

            Slider sharpness = SavedSlider(0f, 1f, UpscaleHdr.CleanSharpness(s.FsrSharpness));
            var sharpnessValue = Ui.Raw($"{UpscaleHdr.CleanSharpness(s.FsrSharpness) * 100f:0}%", "os-dim");
            sharpnessValue.AddToClassList("os-slider-value");
            sharpness.AddToClassList("os-grow");
            sharpness.RegisterValueChangedCallback(e =>
            {
                float v = (float)Math.Round(e.newValue * 20f) / 20f;
                if (v == s.FsrSharpness) return; // between two steps: nothing to do
                s.FsrSharpness = v;
                sharpnessValue.text = $"{v * 100f:0}%";
                GraphicsOptions.Apply(s);
                SaveSoon(sharpness);
            });
            // TRANSLATORS: the label of a slider on the Graphics tab: how much the FSR upscaler sharpens the picture; its value shows beside it as a percentage.
            VisualElement sharpnessRow = Ui.Field("Sharpness", Ui.Box("os-row").With(sharpness, sharpnessValue));
            scroll.Add(sharpnessRow);

            Label stpNote = Ui.Text("STP smooths edges itself: antialiasing is off while it runs.", "os-note");
            scroll.Add(stpNote);

            s_RefreshUpscale = () =>
            {
                upscaling.SetShown(UpscaleHdr.ShowsUpscaling(s.RenderScale));
                sharpnessRow.SetShown(UpscaleHdr.ShowsSharpness(s.Upscaler, s.RenderScale, machine));
                stpNote.SetShown(UpscaleHdr.ShowsStpNote(s.Upscaler, s.RenderScale, machine));
            };
            s_RefreshUpscale();
        }

        static string UpscalerLabel(Upscaler u) => u switch
        {
            // TRANSLATORS: a choice of 'Upscaling' on the Graphics tab: the plain, fast way to enlarge the picture (bilinear interpolation). The name of a technique; often kept as it is.
            Upscaler.Bilinear => Translations.Mark("Bilinear"),
            Upscaler.Fsr => "FSR 1",
            Upscaler.Stp => "STP",
            // TRANSLATORS: A name or label in the settings page. Short text: keep the translation short too
            _ => Translations.Mark("Automatic"),
        };

        /// <summary>HDR output and the brightness of white, on an HDR screen only; at the end of the tab.</summary>
        static void BuildGraphicsHdr(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;
            HdrDisplay display = UpscaleHdrOutput.HdrState;
            if (!UpscaleHdr.ShowsHdr(display)) return;

            // TRANSLATORS: a section heading on the Graphics tab, shown only on a screen that supports high dynamic range. HDR is the usual abbreviation for high dynamic range.
            scroll.Add(Ui.Text("HDR", "os-h3"));
            VisualElement whiteRow = null;
            // TRANSLATORS: the label of a checkbox on the Graphics tab, shown only on an HDR screen: the game sends a high dynamic range picture to the screen.
            scroll.Add(Ui.Field("HDR output", Check(() => s.HdrOutput, v => s.HdrOutput = v, () =>
            {
                Changed();
                whiteRow?.SetShown(UpscaleHdr.ShowsPaperWhite(s.HdrOutput, display));
            })));

            float start = UpscaleHdr.CleanPaperWhite(s.HdrPaperWhite);
            Slider white = SavedSlider(UpscaleHdr.MinPaperWhite, UpscaleHdr.MaxPaperWhite, start);
            var whiteValue = Ui.Raw($"{start:0} nits", "os-dim");
            whiteValue.AddToClassList("os-slider-value");
            white.AddToClassList("os-grow");
            white.RegisterValueChangedCallback(e =>
            {
                float v = UpscaleHdr.CleanPaperWhite((float)Math.Round(e.newValue / 10f) * 10f);
                if (v == s.HdrPaperWhite) return; // between two steps: nothing to do
                s.HdrPaperWhite = v;
                whiteValue.text = $"{v:0} nits";
                GraphicsOptions.Apply(s);
                SaveSoon(white);
            });
            whiteRow = Ui.Field("Brightness of white", Ui.Box("os-row").With(white, whiteValue));
            scroll.Add(whiteRow);
            whiteRow.SetShown(UpscaleHdr.ShowsPaperWhite(s.HdrOutput, display));
        }
    }
}
