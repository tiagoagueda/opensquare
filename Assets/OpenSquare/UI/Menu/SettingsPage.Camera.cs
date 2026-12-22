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
        // ---------- Camera ----------

        static void BuildCamera(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;
            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("SPEED", "os-h3"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(CameraSpeed("Pan speed", () => s.CameraPanSpeed, v => s.CameraPanSpeed = v));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(CameraSpeed("Turn sensitivity", () => s.CameraTurnSpeed, v => s.CameraTurnSpeed = v));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(CameraSpeed("Zoom speed", () => s.CameraZoomSpeed, v => s.CameraZoomSpeed = v));
            scroll.Add(Ui.Text("Pan speed is for the keys and the screen edges; a middle-drag always keeps the ground under the pointer.", "os-note"));

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("MOUSE", "os-h3"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Edge scrolling", Check(() => s.EdgeScrolling, v => s.EdgeScrolling = v)));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Invert turning", Check(() => s.InvertTurn, v => s.InvertTurn = v)));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Invert tilt", Check(() => s.InvertTilt, v => s.InvertTilt = v)));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Invert zoom", Check(() => s.InvertZoom, v => s.InvertZoom = v)));
        }

        /// <summary>A camera speed slider, as a percentage of the normal speed, in steps of 5.</summary>
        static VisualElement CameraSpeed([Localised] string english, Func<float> get, Action<float> set)
        {
            Slider slider = SavedSlider(CameraPreferences.MinSpeed, CameraPreferences.MaxSpeed, get());
            var value = Ui.Raw($"{get() * 100f:0}%", "os-dim");
            value.AddToClassList("os-slider-value");
            slider.AddToClassList("os-grow");
            slider.RegisterValueChangedCallback(e =>
            {
                float speed = (float)Math.Round(e.newValue * 20f) / 20f;
                if (speed == get()) return; // between two steps: nothing to do
                set(speed);
                value.text = $"{speed * 100f:0}%";
                UserSettings.Current.ApplyCamera();
                SaveSoon(slider);
            });
            return Ui.Field(english, Ui.Box("os-row").With(slider, value));
        }
    }
}
