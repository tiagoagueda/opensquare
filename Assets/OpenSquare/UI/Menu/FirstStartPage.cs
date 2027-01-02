using System;
using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The one screen of the very first start (issue #1997): text size and colours over a live sample. Shown once,
    /// when there was no settings file (<see cref="UserSettings.FirstStartDue"/>); Skip leaves things as they were.
    /// </summary>
    public static class FirstStartPage
    {
        const int SortingOrder = 98; // over the menu and its dialogs, under the splash screen

        /// <summary>Opens the screen over the menu, if this start is the first.</summary>
        public static void OpenIfDue(GameObject menu)
        {
            UserSettings settings = UserSettings.Current;
            if (!UserSettings.FirstStartDue) return;
            UserSettings.FirstStartDue = false;
            var host = new GameObject("First start");
            host.transform.SetParent(menu.transform, false);
            VisualElement root = Ui.CreateDocument(host, SortingOrder);
            root.Add(Build(settings, () => UnityEngine.Object.Destroy(host)));
            Tooltips.Enable(root);
        }

        /// <summary>The screen over a dimmed backdrop; <paramref name="closed"/> is called once the choice is made or skipped.</summary>
        public static VisualElement Build(UserSettings settings, Action closed)
        {
            ColourPalette palette = settings.Palette;
            TextSize size = settings.TextSize;
            var backdrop = Ui.Box("os-modal-backdrop");
            var page = Ui.Box("os-panel", "os-modal", "os-first-start");
            page.name = "first-start";
            backdrop.Add(page);

            var sample = Ui.Box("os-first-sample");
            var sizes = Ui.Box("os-row", "os-first-row");
            var palettes = Ui.Box("os-row", "os-first-row");

            void Show()
            {
                sample.Clear();
                var figures = Ui.Box("os-row", "os-first-figures");
                figures.Add(new Icon(IconKind.Money));
                figures.Add(Ui.Raw(Core.Economy.MunicipalBudget.Money(125_000_000), "os-stat-value", "os-econ-good"));
                figures.Add(Ui.Raw(Core.Economy.MunicipalBudget.Money(-3_200_000), "os-stat-value", "os-econ-bad"));
                figures.Add(new Icon(IconKind.Warning).Classes("os-first-warn"));
                sample.Add(figures);
                sample.Add(Ui.Text("A city builder at real scale, on real places.", "os-note"));
                var strip = Ui.Box("os-row");
                for (int i = 0; i < 12; i++) strip.Add(SettingsPage.Swatch(ColourPalettes.Ramp(settings.Palette, i / 11f)));
                sample.Add(strip);
                for (int i = 0; i < sizes.childCount; i++) sizes[i].EnableInClassList("os-on", SettingsPage.TextSizeChoices[i].Item1 == settings.TextSize);
                for (int i = 0; i < palettes.childCount; i++) palettes[i].EnableInClassList("os-on", SettingsPage.PaletteChoices[i].Item1 == settings.Palette);
            }

            void Apply()
            {
                ColourPalettes.Current = settings.Palette;
                Ui.ApplyAppearance(settings.Palette, settings.TextSize);
                Show();
            }

            for (int i = 0; i < SettingsPage.TextSizeChoices.Length; i++)
            {
                (TextSize value, string english) = SettingsPage.TextSizeChoices[i];
                var button = Ui.Plain(new Button(() => { settings.TextSize = value; Apply(); }) { name = "first-start.size-" + i });
                button.AddToClassList("os-first-choice");
                button.Add(Ui.Raw("A", "os-first-a" + i)); // i18n-ignore: a sample letter
                Ui.LocaliseTooltip(button, english);
                sizes.Add(button);
            }

            for (int i = 0; i < SettingsPage.PaletteChoices.Length; i++)
            {
                (ColourPalette value, string english) = SettingsPage.PaletteChoices[i];
                var button = Ui.Plain(new Button(() => { settings.Palette = value; Apply(); }) { name = "first-start.palette-" + i });
                button.AddToClassList("os-first-choice");
                foreach (UiTone tone in new[] { UiTone.Good, UiTone.Warn, UiTone.Bad })
                {
                    VisualElement swatch = Ui.Box("os-first-swatch");
                    swatch.style.backgroundColor = UiColours.Of(ColourPalettes.Tone(value, tone));
                    button.Add(swatch);
                }

                Ui.LocaliseTooltip(button, english);
                palettes.Add(button);
            }

            page.Add(sample);
            page.Add(sizes);
            page.Add(palettes);
            // TRANSLATORS: A line on the first start screen, under the text size and colour choices
            page.Add(Ui.Text("Both can be changed in Settings.", "os-note"));

            var buttons = Ui.Box("os-row", "os-footer");
            // TRANSLATORS: A button on the first start screen: go on without changing anything. Keep it short
            Button skip = Ui.Button("Skip", () =>
            {
                settings.Palette = palette;
                settings.TextSize = size;
                Apply();
                // Something else may have saved the settings while a choice was only being looked at (the update
                // notice does): the file takes back what was there (#1997).
                settings.Save();
                closed();
            }, "os-big");
            skip.name = "first-start.skip";
            // TRANSLATORS: A button on the first start screen: keep the chosen text size and colours. Keep it short
            Button done = Ui.Button("Done", () =>
            {
                settings.Save();
                closed();
            }, "os-big", "os-primary");
            done.name = "first-start.done";
            buttons.Add(skip);
            buttons.Add(done);
            page.Add(buttons);
            Show();
            return backdrop;
        }
    }
}
