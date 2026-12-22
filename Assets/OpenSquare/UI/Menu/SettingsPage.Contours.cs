using System;
using System.Collections.Generic;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Terrain;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        // ---------- Interface: contour lines (#413) ----------

        /// <summary>The spacings offered for the contour lines, in metres; 0 follows the camera.</summary>
        static readonly float[] s_ContourIntervals = { 0f, 1f, 2f, 5f, 10f, 20f, 50f };

        /// <summary>The contour lines' spacing, strength and heights, on the Interface tab.</summary>
        static void BuildContours(VisualElement scroll)
        {
            UserSettings settings = UserSettings.Current;

            // TRANSLATORS: A label in the settings page (element os-h3). Short text: keep the translation short too
            scroll.Add(Ui.Text("CONTOUR LINES", "os-h3"));

            var intervals = Ui.Box("os-segmented");
            var buttons = new List<(Button button, float metres)>();

            void Refresh()
            {
                foreach ((Button button, float metres) in buttons)
                {
                    button.SetSelected(Math.Abs(settings.ContourInterval - metres) < 0.001f);
                }
            }

            foreach (float interval in s_ContourIntervals)
            {
                float metres = interval;
                void Pick()
                {
                    settings.ContourInterval = ContourIntervals.ClampOverride(metres);
                    Refresh();
                    Changed();
                }

                // TRANSLATORS: A button label in the settings page. Short text: keep the translation short too
                Button b = metres > 0f ? Ui.Button(string.Empty, Pick) : Ui.Button("Automatic", Pick);
                if (metres > 0f) b.text = DisplayUnits.Height(metres);
                intervals.Add(b);
                buttons.Add((b, metres));
            }

            Refresh();
            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Ui.Field("Spacing", intervals));
            scroll.Add(Ui.Text("Automatic spaces the lines by the camera's height. Every fifth line is thicker.", "os-note"));

            // TRANSLATORS: A text in the settings page. Short text: keep the translation short too
            scroll.Add(Volume("Strength",
                () => settings.ContourOpacity,
                v => settings.ContourOpacity = ContourIntervals.ClampOpacity(v),
                () => TerrainContours.Opacity = settings.ContourOpacity));

            scroll.Add(Ui.Field("Heights on the lines", Check(() => settings.ContourHeights, v => settings.ContourHeights = v)));
            scroll.Add(Ui.Text("Under water, the depth too.", "os-note"));
        }
    }
}
