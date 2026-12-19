using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        // ---------- Graphics ----------

        static void BuildGraphics(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;

            scroll.Add(Ui.Text("SCREEN", "os-h3"));
            scroll.Add(Ui.Field("Full screen", Check(() => s.Fullscreen, v => s.Fullscreen = v, () => { s.Apply(window: true); s.Save(); })));

            var resolutions = Screen.resolutions
                .Select(r => (r.width, r.height)).Distinct()
                .OrderByDescending(r => r.width * r.height).ToList();
            var labels = new List<string> { Translations.T("The screen's own") };
            labels.AddRange(resolutions.Select(r => $"{r.width} × {r.height}"));
            int current = resolutions.FindIndex(r => r.width == s.ResolutionWidth && r.height == s.ResolutionHeight) + 1;
            var resolution = Ui.PlainChoices(new DropdownField(labels, Math.Max(0, current)));
            resolution.RegisterValueChangedCallback(_ =>
            {
                int i = resolution.index - 1;
                s.ResolutionWidth = i >= 0 ? resolutions[i].width : 0;
                s.ResolutionHeight = i >= 0 ? resolutions[i].height : 0;
                s.Apply(window: true);
                s.Save();
            });
            scroll.Add(Ui.Field("Resolution", resolution));

            scroll.Add(Ui.Field("Vertical sync", Check(() => s.VSync, v => s.VSync = v)));
            scroll.Add(Ui.Field("Frame rate limit", Ui.Segmented(
                GraphicsOptions.FrameCaps.Select(c => (c, c == 0 ? Translations.Mark("None") : c.ToString())).ToList(),
                () => s.FrameRateCap, v => { s.FrameRateCap = v; Changed(); })));

            scroll.Add(Ui.Text("QUALITY", "os-h3"));
            var qualities = QualitySettings.names.ToList();
            string active = string.IsNullOrEmpty(s.Quality) ? QualitySettings.names[QualitySettings.GetQualityLevel()] : s.Quality;
            var quality = Ui.PlainChoices(new DropdownField(qualities, Math.Max(0, qualities.IndexOf(active))));
            quality.RegisterValueChangedCallback(e => { s.Quality = e.newValue; Changed(); });
            scroll.Add(Ui.Field("Quality preset", quality));

            Slider scale = SavedSlider(0.5f, 1.5f, s.RenderScale);
            var scaleValue = Ui.Raw($"{s.RenderScale * 100f:0}%", "os-dim");
            scaleValue.AddToClassList("os-slider-value");
            scale.AddToClassList("os-grow");
            scale.RegisterValueChangedCallback(e =>
            {
                float renderScale = (float)Math.Round(e.newValue * 20f) / 20f;
                if (renderScale == s.RenderScale) return; // between two steps: nothing to do
                s.RenderScale = renderScale;
                scaleValue.text = $"{s.RenderScale * 100f:0}%";
                GraphicsOptions.Apply(s);
                s_RefreshUpscale?.Invoke();
                SaveSoon(scale);
            });
            scroll.Add(Ui.Field("Render scale", Ui.Box("os-row").With(scale, scaleValue)));
            BuildGraphicsUpscale(scroll);

            scroll.Add(Ui.Field("Shadow distance", Ui.Segmented(
                GraphicsOptions.ShadowDistances.Select(d => (d, DisplayUnits.Length(d))).ToList(),
                () => s.ShadowDistance, v => { s.ShadowDistance = v; Changed(); })));
            scroll.Add(Ui.Field("Wall detail distance", Ui.Segmented(
                Presentation.Utilities.NetworkLinesView.DetailDistances.Select(d => (d, DisplayUnits.Length(d))).ToList(),
                () => s.WallDetailDistance, v => { s.WallDetailDistance = v; Changed(); })));
            scroll.Add(Ui.Text("Walls, levees, quays and canal walls nearer than this are drawn in detail; farther ones as a simpler shape.", "os-note"));
            scroll.Add(Ui.Field("Antialiasing", Ui.Segmented(
                GraphicsOptions.MsaaSamples.Select(m => (m, m == 1 ? Translations.Mark("Off") : $"{m}×")).ToList(),
                () => s.Msaa, v => { s.Msaa = v; Changed(); })));

            scroll.Add(Ui.Text(GraphicsOptions.CanChangePipeline
                ? "Render scale draws the city at a lower or higher resolution than the screen; the interface stays sharp."
                : "Render scale, shadow distance and antialiasing are saved here and apply in the built game; the editor keeps the project's settings.", "os-note"));

            scroll.Add(Ui.Text("NIGHT", "os-h3"));
            Slider lift = SavedSlider(0f, Presentation.Sky.NightWork.MaxLift, s.NightLift);
            string LiftText(float v) => v <= 0f ? Translations.T("Off") : $"{v / Presentation.Sky.NightWork.MaxLift * 100f:0}%";
            var liftValue = Ui.Raw(LiftText(s.NightLift), "os-dim");
            liftValue.AddToClassList("os-slider-value");
            lift.AddToClassList("os-grow");
            lift.RegisterValueChangedCallback(e =>
            {
                float v = (float)Math.Round(e.newValue * 20f) / 20f;
                if (v == s.NightLift) return; // between two steps: nothing to do
                s.NightLift = v;
                liftValue.text = LiftText(v);
                GraphicsOptions.Apply(s);
                SaveSoon(lift);
            });
            scroll.Add(Ui.Field("Light while building at night", Ui.Box("os-row").With(lift, liftValue)));
            scroll.Add(Ui.Field("Spotlight under the cursor at night", Check(() => s.NightSpotlight, v => s.NightSpotlight = v)));
            scroll.Add(Ui.Text("With a tool in hand at night the city is lit a little more, so the ground reads for building; the spotlight adds a soft pool of light where you point.", "os-note"));
            BuildGraphicsHdr(scroll);
        }
    }
}
