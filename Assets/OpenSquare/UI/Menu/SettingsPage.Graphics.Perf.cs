using OpenSquare.Core.Localization;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        /// <summary>PERFORMANCE: the frame-rate overlay (#1268, docs/PERFORMANCE.md).</summary>
        static void BuildGraphicsPerf(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;
            // TRANSLATORS: a section heading on the Graphics tab, above the setting that shows the frame rate on screen. Written in capitals in English; keep it short.
            scroll.Add(Ui.Text("PERFORMANCE", "os-h3"));
            scroll.Add(Ui.Field("Show frame rate", Ui.Segmented(
                new (int, string)[]
                {
                    (PerfOverlay.Off, Translations.Mark("Off")),
                    // TRANSLATORS: a choice of 'Show frame rate' on the Graphics tab: show only the frames per second, a number in a corner of the screen. Usually the abbreviation for frames per second; a short segment button.
                    (PerfOverlay.FpsOnly, Translations.Mark("FPS")),
                    // TRANSLATORS: a choice of 'Show frame rate' on the Graphics tab: show the frame rate with more figures (frame time, memory), not only the number of frames a second. A short segment button.
                    (PerfOverlay.Detailed, Translations.Mark("Detailed")),
                },
                () => s.PerfOverlay, v => { s.PerfOverlay = v; s.Save(); })));
            scroll.Add(Ui.Text("Detailed shows the frame time, the processor's and the graphics card's share, and the worst recent frame. A dash means this system does not report it.", "os-note"));
        }
    }
}
