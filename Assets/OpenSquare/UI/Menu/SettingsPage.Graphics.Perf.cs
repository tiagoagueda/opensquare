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
            scroll.Add(Ui.Text("PERFORMANCE", "os-h3"));
            scroll.Add(Ui.Field("Show frame rate", Ui.Segmented(
                new (int, string)[]
                {
                    (PerfOverlay.Off, Translations.Mark("Off")),
                    (PerfOverlay.FpsOnly, Translations.Mark("FPS")),
                    (PerfOverlay.Detailed, Translations.Mark("Detailed")),
                },
                () => s.PerfOverlay, v => { s.PerfOverlay = v; s.Save(); })));
            scroll.Add(Ui.Text("Detailed shows the frame time, the processor's and the graphics card's share, and the worst recent frame. A dash means this system does not report it.", "os-note"));
        }
    }
}
