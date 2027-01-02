using System;
using System.Collections.Generic;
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
        // ---------- Accessibility ----------

        internal static readonly (ColourPalette, string)[] PaletteChoices =
        {
            (ColourPalette.Normal, "Normal"),
            (ColourPalette.Deuteranopia, "Deuteranopia"),
            (ColourPalette.Protanopia, "Protanopia"),
            (ColourPalette.Tritanopia, "Tritanopia"),
            (ColourPalette.HighContrast, "High contrast"),
        };

        internal static readonly (TextSize, string)[] TextSizeChoices =
        {
            (TextSize.Normal, "Normal"),
            (TextSize.Large, "Large"),
            (TextSize.Larger, "Larger"),
        };

        static void BuildAccessibility(VisualElement scroll)
        {
            UserSettings settings = UserSettings.Current;

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("COLOURS", "os-h3"));
            // A strip of the ramp a lens paints with and the colours a chart tells its lines apart by, in the palette chosen.
            var preview = Ui.Box("os-row");
            void Preview()
            {
                preview.Clear();
                for (int i = 0; i < 12; i++)
                {
                    preview.Add(Swatch(ColourPalettes.Ramp(settings.Palette, i / 11f)));
                }

                preview.Add(Ui.Box("os-gap"));
                for (int i = 0; i < ColourPalettes.SeriesCount; i++)
                {
                    preview.Add(Swatch(ColourPalettes.Series(settings.Palette, i)));
                }
            }

            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Palette", Ui.Segmented(new List<(ColourPalette, string)>(PaletteChoices),
                () => settings.Palette, v =>
                {
                    settings.Palette = v;
                    Changed();
                    Preview();
                })));
            Preview();
            scroll.Add(preview);
            scroll.Add(Ui.Text("The colour-blind palettes keep what means good, warning and bad apart, and what a map lens or a chart paints, for red-green (deuteranopia, protanopia) or blue-yellow (tritanopia) colour blindness. High contrast is a black ground with white text and lines.", "os-note"));

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("TEXT", "os-h3"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            VisualElement textSize = Ui.Segmented(new List<(TextSize, string)>(TextSizeChoices),
                () => settings.TextSize, v => { settings.TextSize = v; Changed(); });
            textSize.name = "settings.textsize"; // for scripted runs (-osuiscript): #2 is Larger
            scroll.Add(Ui.Field("Text size", textSize));
            scroll.Add(Ui.Text("Makes the text bigger without making the buttons and panels bigger; Interface size, in the Interface tab, scales everything.", "os-note"));

            scroll.Add(Ui.Text("MOTION AND KEYS", "os-h3"));
            scroll.Add(Ui.Field("Keys on buttons", Check(() => settings.ShowKeyHints, v => settings.ShowKeyHints = v)));
            scroll.Add(Ui.Text("Shows the keyboard key beside each button that has one. The key is always in the button's tooltip.", "os-note"));
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Reduced motion", Check(() => settings.ReducedMotion, v => settings.ReducedMotion = v)));
            scroll.Add(Ui.Text("Lightning glows faintly and rarely instead of flashing, and the camera cuts to a bookmark or a place instead of flying there.", "os-note"));
        }

        internal static VisualElement Swatch(Rgb colour)
        {
            var swatch = Ui.Box();
            swatch.style.width = 18;
            swatch.style.height = 18;
            swatch.style.backgroundColor = UiColours.Of(colour);
            return swatch;
        }
    }
}
