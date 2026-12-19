using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        /// <summary>Fewer frames when nobody is looking (#1268, <see cref="BackgroundFrameCap"/>): rows under the frame rate limit.</summary>
        static void BuildGraphicsPacing(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;

            scroll.Add(Ui.Field("In the background", Ui.Segmented(
                FramePacing.BackgroundRates.Select(r => (r, r == 0 ? Translations.Mark("Off") : r.ToString())).ToList(),
                () => FramePacing.CleanBackgroundRate(s.BackgroundFrameRate), v => { s.BackgroundFrameRate = v; Changed(); })));
            scroll.Add(Ui.Field("When paused and idle", Ui.Segmented(
                // TRANSLATORS: a choice of the frame-rate setting 'When paused and idle' on the Graphics tab, next to 'Off': the game draws fewer frames while it is paused and nothing moves. A short segment button; at most 8 characters.
                new List<(bool, string)> { (false, Translations.Mark("Off")), (true, Translations.Mark("Reduce")) },
                () => s.ReduceIdleFrames, v => { s.ReduceIdleFrames = v; Changed(); })));
            scroll.Add(Ui.Text("Frames a second while another window is in front, and fewer frames while the game is paused and nothing moves.", "os-note"));
        }
    }
}
