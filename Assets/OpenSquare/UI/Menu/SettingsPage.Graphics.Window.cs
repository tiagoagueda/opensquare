using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        // ---------- Graphics: screen (#1220, #1268) ----------

        /// <summary>The window modes in the order the page offers them.</summary>
        static readonly (WindowMode mode, string english)[] s_WindowModes =
        {
            // TRANSLATORS: a choice of 'Window mode' on the Graphics tab: the game runs in an ordinary window with a title bar. A short segment button.
            (WindowMode.Windowed, Translations.Mark("Windowed")),
            // TRANSLATORS: a choice of 'Window mode' on the Graphics tab: the game fills the screen in a window without a border or title bar. A short segment button.
            (WindowMode.Borderless, Translations.Mark("Borderless")),
            // TRANSLATORS: a choice of 'Window mode' on the Graphics tab: exclusive full screen, where the game takes over the monitor and may change its resolution and refresh rate. A short segment button.
            (WindowMode.Exclusive, Translations.Mark("Exclusive")),
            // TRANSLATORS: a choice of 'Window mode' on the Graphics tab: an ordinary window made as large as the screen allows, with its title bar. A short segment button.
            (WindowMode.Maximized, Translations.Mark("Maximized")),
        };

        /// <summary>
        /// The SCREEN group: window mode, monitor (with more than one), resolution (full screen) and refresh rate
        /// (exclusive full screen). Built again when the mode changes or the window lands on another monitor, whose
        /// resolutions differ.
        /// </summary>
        static void BuildGraphicsWindow(VisualElement scroll)
        {
            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("SCREEN", "os-h3"));
            var box = new VisualElement();
            scroll.Add(box);

            void Rebuild()
            {
                box.Clear();
                BuildScreenRows(box, Rebuild);
            }

            Action changed = () => box.schedule.Execute(Rebuild); // after the event, not inside it
            box.RegisterCallback<AttachToPanelEvent>(_ => WindowScreen.Changed += changed);
            box.RegisterCallback<DetachFromPanelEvent>(_ => WindowScreen.Changed -= changed);
            BuildScreenRows(box, Rebuild);
        }

        static void BuildScreenRows(VisualElement box, Action rebuild)
        {
            UserSettings s = UserSettings.Current;
            ScreenPlatform platform = WindowScreen.Platform;
            WindowMode mode = ScreenStart.Effective(s.WindowMode, platform);

            void ApplyScreen()
            {
                s.Apply(window: true);
                s.Save();
            }

            // TRANSLATORS: the label of a setting on the Graphics tab: whether the game runs in a window, borderless, exclusive full screen or maximized.
            box.Add(Ui.Field("Window mode", Ui.Segmented(
                s_WindowModes.Where(m => ScreenStart.Offers(m.mode, platform)).ToList(),
                () => ScreenStart.Effective(s.WindowMode, platform),
                v =>
                {
                    if (v == s.WindowMode) return;
                    s.WindowMode = v;
                    ApplyScreen();
                    rebuild();
                })));

            List<string> monitors = WindowScreen.MonitorNames();
            if (monitors.Count > 1)
            {
                int shown = ScreenStart.PickMonitor(monitors, s.MonitorName, s.MonitorIndex);
                if (shown < 0) shown = Math.Max(0, WindowScreen.CurrentMonitor());
                var labels = Enumerable.Range(0, monitors.Count).Select(i => WindowScreen.MonitorLabel(monitors, i)).ToList();
                var monitor = Ui.PlainChoices(new DropdownField(labels, shown));
                monitor.RegisterValueChangedCallback(_ =>
                {
                    int i = monitor.index;
                    if (i < 0 || i >= monitors.Count) return;
                    s.MonitorName = monitors[i];
                    s.MonitorIndex = i;
                    ApplyScreen(); // the page is built again once the window has moved (WindowScreen.Changed)
                });
                // TRANSLATORS: the label of a dropdown on the Graphics tab, shown when the computer has several screens: which monitor the game appears on.
                box.Add(Ui.Field("Monitor", monitor));
            }

            if (mode != WindowMode.Borderless && mode != WindowMode.Exclusive) return;

            var resolutions = Screen.resolutions
                .Select(r => (r.width, r.height)).Distinct()
                .OrderByDescending(r => r.width * r.height).ToList();
            var sizes = new List<string> { Translations.T("The screen's own") };
            sizes.AddRange(resolutions.Select(r => $"{r.width} × {r.height}"));
            int current = resolutions.FindIndex(r => r.width == s.ResolutionWidth && r.height == s.ResolutionHeight) + 1;
            var resolution = Ui.PlainChoices(new DropdownField(sizes, Math.Max(0, current)));
            resolution.RegisterValueChangedCallback(_ =>
            {
                int i = resolution.index - 1;
                s.ResolutionWidth = i >= 0 ? resolutions[i].width : 0;
                s.ResolutionHeight = i >= 0 ? resolutions[i].height : 0;
                s.RefreshNumerator = s.RefreshDenominator = 0; // the rates differ by size
                ApplyScreen();
                if (mode == WindowMode.Exclusive) rebuild();
            });
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            box.Add(Ui.Field("Resolution", resolution));

            if (mode != WindowMode.Exclusive) return;

            // Refresh rate: only exclusive full screen switches the monitor's mode.
            int width = s.ResolutionWidth, height = s.ResolutionHeight;
            if (width <= 0 || height <= 0)
            {
                Resolution native = WindowScreen.NativeResolution();
                width = native.width;
                height = native.height;
            }

            var rates = Screen.resolutions
                .Where(r => r.width == width && r.height == height)
                .Select(r => r.refreshRateRatio)
                .Where(r => r.numerator > 0 && r.denominator > 0)
                .GroupBy(r => (r.numerator, r.denominator)).Select(g => g.First())
                .OrderByDescending(r => r.value).ToList();
            // TRANSLATORS: the first entry of the 'Refresh rate' dropdown on the Graphics tab: use whatever refresh rate the monitor is set to, instead of a fixed number of Hz. The other entries are numbers such as '60 Hz'.
            var rateLabels = new List<string> { Translations.T("Monitor's own") };
            rateLabels.AddRange(rates.Select(r => $"{r.value:0.##} Hz"));
            int rateNow = rates.FindIndex(r => r.numerator == (uint)Math.Max(0, s.RefreshNumerator) && r.denominator == (uint)Math.Max(0, s.RefreshDenominator)) + 1;
            var rate = Ui.PlainChoices(new DropdownField(rateLabels, Math.Max(0, rateNow)));
            rate.RegisterValueChangedCallback(_ =>
            {
                int i = rate.index - 1;
                s.RefreshNumerator = i >= 0 ? (int)rates[i].numerator : 0;
                s.RefreshDenominator = i >= 0 ? (int)rates[i].denominator : 0;
                ApplyScreen();
            });
            // TRANSLATORS: the label of a dropdown on the Graphics tab: how many times a second the monitor redraws; the entries are the monitor's own setting and numbers in Hz.
            box.Add(Ui.Field("Refresh rate", rate));
            box.Add(Ui.Text("Exclusive full screen switches the monitor to this resolution and refresh rate.", "os-note"));
        }
    }
}
