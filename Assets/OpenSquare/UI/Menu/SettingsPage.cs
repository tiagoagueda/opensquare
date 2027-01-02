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
    /// <summary>
    /// The player's own preferences, one tab each. Used by the start menu and
    /// the in-game pause menu. A choice is applied and saved at once; a slider
    /// applies only its own setting while it moves and saves once it rests, a
    /// text field once it is left or Enter is pressed (issue #561).
    ///
    /// <para><b>Adding a setting.</b> Every tab lives in its own file,
    /// <c>SettingsPage.&lt;Tab&gt;.cs</c>, so two people adding settings to two
    /// tabs never touch the same lines. To add one: (1) add the field to
    /// <see cref="UserSettings"/> with its default (an old settings file without
    /// it keeps the default), and put it in force in <c>UserSettings.Apply</c>
    /// if it needs more than being read; (2) in the tab's file, add a row to its
    /// <c>Build&lt;Tab&gt;</c> method with a helper: <see cref="Check"/> for a
    /// yes/no, <c>Ui.Segmented</c> for a few choices, <see cref="Volume"/> or
    /// <see cref="SavedSlider"/> for a number, then a <c>Ui.Text(..., "os-note")</c>
    /// line if it needs words; every visible string is English through
    /// <c>Ui.Field</c>, <c>Ui.Text</c> or <c>Translations.T</c>; (3) add a line to
    /// the tab's entry in docs/UI.md "Settings". A new tab is one value of
    /// <see cref="Tab"/>, one line in <see cref="Tabs"/> and one new
    /// <c>Build&lt;Tab&gt;</c> in its own file.</para>
    /// </summary>
    public static partial class SettingsPage
    {
        public enum Tab
        {
            /// <summary>Language, units, autosave, advisors, notifications, pausing, map servers (SettingsPage.General.cs).</summary>
            General,
            /// <summary>What is on screen and how big: interface size, key hints, ticker, cards (SettingsPage.Interface.cs).</summary>
            Interface,
            /// <summary>Palette, text size, reduced motion (SettingsPage.Accessibility.cs).</summary>
            Accessibility,
            /// <summary>Screen, quality, night lighting (SettingsPage.Graphics.cs).</summary>
            Graphics,
            /// <summary>Camera speeds and mouse (SettingsPage.Camera.cs).</summary>
            Camera,
            /// <summary>Volumes (SettingsPage.Audio.cs).</summary>
            Sound,
            /// <summary>Music and the playlist (SettingsPage.Audio.cs).</summary>
            Music,
            /// <summary>Key bindings: a placeholder until issue #486 (SettingsPage.Keys.cs).</summary>
            Keys,
        }

        /// <summary>The tabs in order, with the English name on the tab; the builder fills the tab's scroll view.</summary>
        static readonly (Tab tab, string english)[] Tabs =
        {
            (Tab.General, "General"),
            (Tab.Interface, "Interface"),
            // TRANSLATORS: The tab of the settings with colours, text size and motion: for people with disabilities. Not the map lens that says how easily places are reached
            (Tab.Accessibility, Translations.Mark("settings tab", "Accessibility")),
            (Tab.Graphics, "Graphics"),
            (Tab.Camera, "Camera"),
            (Tab.Sound, "Sound"),
            (Tab.Music, "Music"),
            (Tab.Keys, "Keys"),
        };

        /// <summary>The areas the news ticker can leave out one by one (issue #829).</summary>
        public static readonly NotificationArea[] TickerAreas =
        {
            NotificationArea.General,
            NotificationArea.Finance,
            NotificationArea.Planning,
            NotificationArea.Transport,
            NotificationArea.Utilities,
            NotificationArea.Services,
            NotificationArea.Politics,
            NotificationArea.Environment,
            NotificationArea.Citizens,
        };

        /// <summary>The advisor areas the player experience design names.</summary>
        public static readonly NotificationArea[] AdvisorAreas =
        {
            NotificationArea.Finance,
            NotificationArea.Planning,
            NotificationArea.Transport,
            NotificationArea.Utilities,
            NotificationArea.Services,
            NotificationArea.Politics,
        };

        static Tab s_LastTab = Tab.General;

        public static string AreaName(NotificationArea area) => area switch
        {
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.General => Translations.T("General"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.Finance => Translations.T("Finance"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.Planning => Translations.T("Planning"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.Transport => Translations.T("Transport"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.Utilities => Translations.T("Utilities"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.Services => Translations.T("Services"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.Politics => Translations.T("Politics"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.Environment => Translations.T("Environment"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            NotificationArea.Citizens => Translations.T("Citizens"),
            _ => area.ToString(),
        };

        public static string ImportanceName(Importance importance) => importance switch
        {
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            Importance.Info => Translations.T("Everything"),
            Importance.Notable => Translations.T("Notable and up"),
            Importance.Warning => Translations.T("Warnings and up"),
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            _ => Translations.T("Critical only"),
        };

        /// <param name="languageChanged">Called after the language changes, so the caller can rebuild its screens.</param>
        /// <param name="tab">Tab to open; by default the one used last.</param>
        public static VisualElement Build(Action languageChanged, Tab? tab = null)
        {
            var page = Ui.Box("os-col", "os-grow");
            // TRANSLATORS: A label in the settings page (element os-h2). Short text: keep the translation short too
            page.Add(Ui.Text("Settings", "os-h2"));
            TabView tabs = Ui.TabView(new List<(Tab, string)>(Tabs),
                tab ?? s_LastTab,
                (t, body) =>
                {
                    var scroll = new ScrollView(ScrollViewMode.Vertical);
                    scroll.verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible; // keeps its width (#1993)
                    switch (t)
                    {
                        case Tab.Interface: BuildInterface(scroll); break;
                        case Tab.Accessibility: BuildAccessibility(scroll); break;
                        case Tab.Graphics: BuildGraphics(scroll); break;
                        case Tab.Camera: BuildCamera(scroll); break;
                        case Tab.Sound: BuildSound(scroll); break;
                        case Tab.Music: BuildMusic(scroll); break;
                        case Tab.Keys: BuildKeys(scroll); break;
                        default: BuildGeneral(scroll, languageChanged); break;
                    }

                    body.Add(scroll);
                },
                t => s_LastTab = t,
                // "Accessibility" is a map lens too, how easily places are reached: the tab has its own context (#1997).
                english => english == "Accessibility" ? Translations.TC("settings tab", english) : Translations.T(english));
            // The tabs' names, for scripted runs (-osuiscript): settings.tab.accessibility...
            foreach (UnityEngine.UIElements.Tab t in tabs.Query<UnityEngine.UIElements.Tab>().ToList())
            {
                t.tabHeader.name = "settings.tab." + ((Tab)t.userData).ToString().ToLowerInvariant();
            }

            page.Add(tabs);
            return page;
        }

        static void Changed()
        {
            s_SaveLater?.Pause();
            s_SaveLater = null;
            UserSettings.Current.Apply();
            UserSettings.Current.Save();
        }

        /// <summary>How long a slider rests before its setting is written.</summary>
        const long SaveDelayMs = 400;

        static IVisualElementScheduledItem s_SaveLater;
        static VisualElement s_SaveOwner;

        /// <summary>
        /// Writes the settings once <paramref name="owner"/> (a slider) has
        /// rested for <see cref="SaveDelayMs"/>, or when it leaves the screen,
        /// rather than on every tick of a drag.
        /// </summary>
        static void SaveSoon(VisualElement owner)
        {
            if (s_SaveLater != null && s_SaveOwner == owner)
            {
                s_SaveLater.ExecuteLater(SaveDelayMs);
                return;
            }

            SaveNow();
            s_SaveOwner = owner;
            s_SaveLater = owner.schedule.Execute(SaveNow);
            s_SaveLater.ExecuteLater(SaveDelayMs);
        }

        /// <summary>Writes a change a slider still holds back, if any.</summary>
        static void SaveNow()
        {
            if (s_SaveLater == null)
            {
                return;
            }

            s_SaveLater.Pause();
            s_SaveLater = null;
            s_SaveOwner = null;
            UserSettings.Current.Save();
        }

        /// <summary>A slider whose change is saved once it rests, and on leaving the page.</summary>
        static Slider SavedSlider(float low, float high, float value)
        {
            var slider = new Slider(low, high) { value = value, fill = true };
            slider.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (s_SaveOwner == slider) SaveNow();
            });
            return slider;
        }

        /// <summary>A 0 to 100% slider bound to a setting; <paramref name="apply"/> puts the new value to work (only it, not every setting).</summary>
        static VisualElement Volume([Localised] string english, Func<float> get, Action<float> set, Action apply)
        {
            Slider slider = SavedSlider(0f, 1f, get());
            var value = Ui.Raw($"{get() * 100f:0}%", "os-dim");
            value.AddToClassList("os-slider-value");
            slider.AddToClassList("os-grow");
            slider.RegisterValueChangedCallback(e =>
            {
                float before = get();
                set((float)Math.Round(e.newValue, 2));
                if (get() == before) return;
                value.text = $"{get() * 100f:0}%";
                apply();
                SaveSoon(slider);
            });
            return Ui.Field(english, Ui.Box("os-row").With(slider, value));
        }

        static Toggle Check(Func<bool> get, Action<bool> set, Action after = null)
        {
            var toggle = Ui.Checkbox(value: get());
            toggle.RegisterValueChangedCallback(e =>
            {
                set(e.newValue);
                if (after != null) after();
                else Changed();
            });
            return toggle;
        }
    }
}
