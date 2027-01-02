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
        // ---------- General ----------

        static void BuildGeneral(VisualElement scroll, Action languageChanged)
        {
            UserSettings settings = UserSettings.Current;

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("LANGUAGE", "os-h3"));
            List<TranslationSource> sources = UserSettings.LanguageSources;
            // The made-up test language (console: language qps-ploc) is listed only while it is on. A language
            // less than half translated is greyed, its share on hover (#1509), unless it is the one in use.
            Dictionary<string, double> shares = Translations.Shares(sources);
            List<LanguageChoice> languages = KnownLanguages.Choices(
                Translations.AvailableFrom(shares, includePseudo: settings.Language == Translations.Pseudo, chosen: settings.Language),
                code => Translations.NativeName(code, sources), // a language's own name is never translated
                shares);
            Button language = Ui.Dropdown(
                languages.Select(l => (l.Name, l.Available)).ToList(),
                () => languages.FindIndex(l => l.Code == settings.Language),
                i =>
                {
                    settings.Language = languages[i].Code;
                    Changed();
                    languageChanged?.Invoke();
                },
                i => languages[i].Share < 0
                    ? null
                    // TRANSLATORS: A language's tooltip in the settings' language menu. {0} is a whole number from 0 to 100. Short text: keep the translation short too
                    : Translations.T("{0} % translated", (int)Math.Floor(languages[i].Share * 100)),
                languageNames: true);
            language.name = "language";
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Language", language));
            scroll.Add(Ui.Text("The game is written in British English. Translations are community files in the gettext PO format: put one in the Languages folder of the game's data folder, or install a package that brings one.", "os-note"));

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("UNITS", "os-h3"));
            ToggleButtonGroup units = Ui.ToggleGroup(new List<(UnitSystem, string)>
                {
                    (UnitSystem.Metric, "Metric (m, km)"),
                    (UnitSystem.Imperial, "Imperial (ft, mi)"),
                },
                () => settings.Units, v => { settings.Units = v; Changed(); });
            units.name = "units";
            scroll.Add(units);
            scroll.Add(Ui.Text("Display only: the city is always simulated in metres.", "os-note"));

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("AUTOSAVE", "os-h3"));
            scroll.Add(Ui.Segmented(new List<(int, string)>
                {
                    (0, "Off"),
                    // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
                    (5, "5 min"),
                    // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
                    (10, "10 min"),
                    // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
                    (20, "20 min"),
                    // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
                    (30, "30 min"),
                },
                () => settings.AutosaveMinutes, v => { settings.AutosaveMinutes = v; Changed(); }));
            scroll.Add(Ui.Text("Minutes of play between autosaves. The last three are kept in the saves folder.", "os-note"));

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("ADVISORS", "os-h3"));
            scroll.Add(Ui.Text("Advisors warn about problems in their area and suggest fixes. Switch off the ones you do not want to hear from.", "os-note"));
            var advisors = Ui.Box("os-segmented");
            foreach (NotificationArea area in AdvisorAreas)
            {
                NotificationArea a = area;
                Button b = null;
                b = Ui.Button(string.Empty, () =>
                {
                    settings.SetAdvisorMuted(a, !settings.IsAdvisorMuted(a));
                    b.EnableInClassList("os-on", !settings.IsAdvisorMuted(a));
                    Changed();
                });
                b.text = AreaName(area);
                b.EnableInClassList("os-on", !settings.IsAdvisorMuted(area));
                advisors.Add(b);
            }

            scroll.Add(advisors);

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("NOTIFICATIONS", "os-h3"));
            scroll.Add(Ui.Segmented(new List<(Importance, string)>
                {
                    // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
                    (Importance.Info, "Everything"),
                    (Importance.Notable, "Notable and up"),
                    (Importance.Warning, "Warnings and up"),
                    // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
                    (Importance.Critical, "Critical only"),
                },
                () => settings.TimelineMinimum, v => { settings.TimelineMinimum = v; Changed(); }));
            scroll.Add(Ui.Text("What the timeline shows by default. You can change the filter in the timeline at any time.", "os-note"));

            scroll.Add(Ui.Text("PAUSE THE GAME FOR", "os-h3"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Disaster warnings", Check(() => settings.PauseOnDisasterWarnings, v => settings.PauseOnDisasterWarnings = v)));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Elections", Check(() => settings.PauseOnElections, v => settings.PauseOnElections = v)));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Bankruptcy warnings", Check(() => settings.PauseOnBankruptcyWarnings, v => settings.PauseOnBankruptcyWarnings = v)));
            scroll.Add(Ui.Text("Elections pause when the campaign opens and at the result; a disaster that strikes without a warning pauses as it strikes. In a multiplayer game only the player who may set the shared pace pauses it, for everyone.", "os-note"));

            scroll.Add(Ui.Text("RUN TO THE NEXT NOTIFICATION", "os-h3"));
            scroll.Add(Ui.Segmented(new List<(Importance, string)>
                {
                    // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
                    (Importance.Info, "Everything"),
                    (Importance.Notable, "Notable and up"),
                    (Importance.Warning, "Warnings and up"),
                    // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
                    (Importance.Critical, "Critical only"),
                },
                () => settings.RunUntilMinimum, v => { settings.RunUntilMinimum = v; Changed(); }));
            scroll.Add(Ui.Text("What stops a run started with the button beside the speed button or with the / key. A right-click on that button changes it too.", "os-note"));

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            // M12 w4 H (#451): the desync setting, also followed by a session already running.
            scroll.Add(Ui.Text("MULTIPLAYER", "os-h3"));
            Toggle desyncSave = Check(() => settings.MultiplayerSaveOnDesync, v =>
            {
                settings.MultiplayerSaveOnDesync = v;
                Simulation.Multiplayer.MultiplayerDesync.SaveLocalState = v;
            });
            desyncSave.name = "multiplayer-save-on-desync";
            scroll.Add(Ui.Field("Save this city when it goes out of sync", desyncSave));
            scroll.Add(Ui.Text("Kept beside the desync report, to help find the bug. Off by default: a save can be large.", "os-note"));

            scroll.Add(Ui.Text("MAP DATA SERVERS", "os-h3"));
            // Delayed: the value changes (and is saved) on Enter or on leaving the field, not on every key.
            var tiles = new TextField { value = settings.TileServer, isDelayed = true };
            tiles.RegisterValueChangedCallback(e => { settings.TileServer = e.newValue; settings.Save(); });
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Map tiles", tiles));
            var search = new TextField { value = settings.SearchServer, isDelayed = true };
            search.RegisterValueChangedCallback(e => { settings.SearchServer = e.newValue; settings.Save(); });
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Place search", search));
            // #1010: the real map's sources, so an operator's request needs no new release.
            var elevation = ServerField(settings.ElevationServer);
            elevation.RegisterValueChangedCallback(e =>
            {
                settings.ElevationServer = Core.Terrain.Import.MapServices.CleanElevation(e.newValue);
                elevation.SetValueWithoutNotify(settings.ElevationServer);
                Core.Terrain.Import.MapServices.Use(settings.ElevationServer, settings.OverpassServers);
                settings.Save();
            });
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Elevation", elevation));
            var overpass = ServerField(string.Join(" ", settings.OverpassServers));
            overpass.RegisterValueChangedCallback(e =>
            {
                settings.OverpassServers = Core.Terrain.Import.MapServices.CleanOverpass(Core.Terrain.Import.MapServices.SplitServers(e.newValue));
                overpass.SetValueWithoutNotify(string.Join(" ", settings.OverpassServers));
                Core.Terrain.Import.MapServices.Use(settings.ElevationServer, settings.OverpassServers);
                settings.Save();
            });
            scroll.Add(Ui.Field("OpenStreetMap data (Overpass)", overpass));
            scroll.Add(Ui.Text("Used only to pick and build a real place for a new game. Public servers allow light use; point these at your own servers for heavy use. A wrong address goes back to the default.", "os-note"));

            BuildUpdates(scroll, settings);
        }

        /// <summary>
        /// The update check (#869, docs/UPDATES.md): the switch, exactly what
        /// a check sends, and the two server addresses. A development build
        /// never checks, so its switch is shown off and greyed.
        /// </summary>
        static void BuildUpdates(VisualElement scroll, UserSettings settings)
        {
            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("NEW VERSIONS", "os-h3"));
            bool release = Core.BuildInfo.IsRelease;
            Toggle check = Check(() => release && settings.CheckForUpdates, v => settings.CheckForUpdates = v);
            check.name = "check-for-updates";
            check.SetEnabled(release);
            if (!release) check.tooltip = Translations.T("Development builds never check.");
            scroll.Add(Ui.Field("Check for new versions", check));
            scroll.Add(Ui.Text("At most once a day, at start, the game asks the release server for the latest version: one ordinary request, with the game's version and nothing about you or your cities. An upgrade is downloaded only when you ask, and checked before anything is replaced.", "os-note"));
            var server = ServerField(settings.UpdateServer);
            server.RegisterValueChangedCallback(e =>
            {
                settings.UpdateServer = Core.Updates.ReleaseFiles.CleanServer(e.newValue);
                server.SetValueWithoutNotify(settings.UpdateServer);
                settings.Save();
            });
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Release server", server));
            var downloads = ServerField(settings.UpdateDownloads);
            downloads.RegisterValueChangedCallback(e =>
            {
                settings.UpdateDownloads = Core.Updates.ReleaseFiles.CleanDownloads(e.newValue);
                downloads.SetValueWithoutNotify(settings.UpdateDownloads);
                settings.Save();
            });
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Downloads", downloads));
            scroll.Add(Ui.Text("Addresses must start with https. A wrong address goes back to the default.", "os-note"));
        }

        /// <summary>
        /// A server address field (#1010) that stays inside its row: a long
        /// address (several Overpass servers) scrolls in the field instead of
        /// widening it past the page.
        /// </summary>
        static TextField ServerField(string value)
        {
            var field = new TextField { value = value, isDelayed = true };
            field.style.minWidth = 0;
            field.style.flexShrink = 1;
            field.style.overflow = Overflow.Hidden;
            return field;
        }
    }
}
