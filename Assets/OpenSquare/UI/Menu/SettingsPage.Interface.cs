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
        // ---------- Interface ----------

        static void BuildInterface(VisualElement scroll)
        {
            UserSettings settings = UserSettings.Current;

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("INTERFACE", "os-h3"));
            Slider scale = SavedSlider(0.7f, 1.6f, settings.UiScale);
            var scaleValue = Ui.Raw($"{settings.UiScale * 100f:0}%", "os-dim");
            scaleValue.AddToClassList("os-slider-value");
            scale.AddToClassList("os-grow");
            scale.RegisterValueChangedCallback(e =>
            {
                float size = (float)Math.Round(e.newValue * 20f) / 20f;
                if (size == settings.UiScale) return; // between two steps: nothing to do
                settings.UiScale = size;
                scaleValue.text = $"{settings.UiScale * 100f:0}%";
                Ui.ApplyScale(settings.UiScale);
                SaveSoon(scale);
            });
            // TRANSLATORS: A text in the settings page (element os-row). Short text: keep the translation short too
            scroll.Add(Ui.Field("Interface size", Ui.Box("os-row").With(scale, scaleValue)));
            scroll.Add(Ui.Field("Look at achievements", Check(() => settings.AchievementCameraGlance, v => settings.AchievementCameraGlance = v)));
            scroll.Add(Ui.Text("When an achievement is earned somewhere in the city, the camera glances at the place and comes back. Move the camera or press Stay to keep it where you are.", "os-note"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Next-goal card", Check(() => settings.SandboxGoalCard, v => settings.SandboxGoalCard = v)));
            scroll.Add(Ui.Text("In a sandbox, suggests up to three things to try next. Nothing depends on them.", "os-note"));
            scroll.Add(Ui.Field("Year in review", Check(() => settings.YearInReview, v => settings.YearInReview = v)));
            scroll.Add(Ui.Text("When a year ends, one screen shows how it went, with grades. The statistics window opens the last one again.", "os-note"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("News ticker", Check(() => settings.NewsTicker, v => settings.NewsTicker = v)));
            scroll.Add(Ui.Text("One line of news at a time above the toolbar. Click it to look at the place it is about.", "os-note"));
            var tickerAreas = Ui.Box("os-segmented");
            foreach (NotificationArea area in Enum.GetValues(typeof(NotificationArea)))
            {
                NotificationArea a = area;
                Button b = null;
                b = Ui.Button(string.Empty, () =>
                {
                    settings.SetTickerMuted(a, !settings.IsTickerMuted(a));
                    b.EnableInClassList("os-on", !settings.IsTickerMuted(a));
                    Changed();
                });
                b.text = AreaName(area);
                b.EnableInClassList("os-on", !settings.IsTickerMuted(area));
                tickerAreas.Add(b);
            }

            scroll.Add(tickerAreas);
            scroll.Add(Ui.Text("The areas the ticker reads out; a muted area stays on the timeline.", "os-note"));
            scroll.Add(Ui.Field("Surprises and life events", Check(() => settings.SurprisesAndLifeEvents, v => settings.SurprisesAndLifeEvents = v)));
            scroll.Add(Ui.Text("Tells now and then of a family moving in, a new business, a graduate or a rare event in town.", "os-note"));
            scroll.Add(Ui.Field("Summary on loading", Check(() => settings.SinceLastPlayed, v => settings.SinceLastPlayed = v)));
            scroll.Add(Ui.Text("Opening a saved city shows what happened while you last played it.", "os-note"));
            BuildContours(scroll); // the contour lines' spacing, strength and heights (#413)

        }
    }
}
