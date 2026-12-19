using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public static partial class SettingsPage
    {
        // Texture quality, texture filtering and shadow quality (#1268). Choosing a quality preset sets these
        // to the preset's values (GraphicsQualityOptions.FollowPreset); each can then be changed on its own.

        static System.Action s_RefreshQuality;

        /// <summary>A quality preset was chosen: its texture and shadow values are stored and shown.</summary>
        static void QualityPresetChosen(UserSettings s, string preset)
        {
            GraphicsQualityOptions.FollowPreset(s, preset);
            s_RefreshQuality?.Invoke();
        }

        static void BuildGraphicsQuality(VisualElement scroll)
        {
            UserSettings s = UserSettings.Current;

            var texture = Ui.Segmented(
                new List<(int, string)>
                {
                    (GraphicsQuality.TextureFull, Translations.Mark("Full")),
                    (GraphicsQuality.TextureHalf, Translations.Mark("Half")),
                    (GraphicsQuality.TextureQuarter, Translations.Mark("Quarter")),
                },
                () => GraphicsQualityOptions.ShownTexture(s), v => { s.TextureQuality = v; Changed(); });
            var filtering = Ui.Segmented(
                new List<(int, string)>
                {
                    (GraphicsQuality.FilteringOff, Translations.Mark("Off")),
                    (GraphicsQuality.FilteringOn, Translations.Mark("On")),
                    (GraphicsQuality.FilteringForced, Translations.Mark("Forced")),
                },
                () => GraphicsQualityOptions.ShownFiltering(s), v => { s.TextureFiltering = v; Changed(); });
            var shadow = Ui.Segmented(
                new List<(int, string)>
                {
                    (GraphicsQuality.ShadowLow, Translations.Mark("Low")),
                    (GraphicsQuality.ShadowMedium, Translations.Mark("Medium")),
                    (GraphicsQuality.ShadowHigh, Translations.Mark("High")),
                    (GraphicsQuality.ShadowVeryHigh, Translations.Mark("Very high")),
                },
                () => GraphicsQualityOptions.ShownShadow(s), v => { s.ShadowQuality = v; Changed(); });
            scroll.Add(Ui.Field("Texture quality", texture));
            scroll.Add(Ui.Field("Texture filtering", filtering));
            scroll.Add(Ui.Field("Shadow quality", shadow));
            var detail = Ui.Segmented(
                new List<(int, string)>
                {
                    (GraphicsQuality.DetailNear, Translations.Mark("Near")),
                    (GraphicsQuality.DetailMedium, Translations.Mark("Medium")),
                    (GraphicsQuality.DetailFar, Translations.Mark("Far")),
                    (GraphicsQuality.DetailVeryFar, Translations.Mark("Very far")),
                },
                () => GraphicsQualityOptions.ShownDetail(s), v => { s.ObjectDetail = v; Changed(); });
            scroll.Add(Ui.Field("Object detail distance", detail));
            scroll.Add(Ui.Text("How far models with detail levels keep their detail.", "os-note"));
            s_RefreshQuality = () =>
            {
                foreach (VisualElement row in new[] { texture, filtering, shadow, detail })
                {
                    (row.userData as System.Action)?.Invoke();
                }
            };
        }
    }
}
