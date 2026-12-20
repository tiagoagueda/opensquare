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
                    // TRANSLATORS: a choice of 'Texture quality' on the Graphics tab: pictures on surfaces are drawn at half their full size (half the width and height). A short segment button.
                    (GraphicsQuality.TextureHalf, Translations.Mark("Half")),
                    // TRANSLATORS: a choice of 'Texture quality' on the Graphics tab: pictures on surfaces are drawn at a quarter of their full size (a quarter of the width and height). A short segment button.
                    (GraphicsQuality.TextureQuarter, Translations.Mark("Quarter")),
                },
                () => GraphicsQualityOptions.ShownTexture(s), v => { s.TextureQuality = v; Changed(); });
            var filtering = Ui.Segmented(
                new List<(int, string)>
                {
                    (GraphicsQuality.FilteringOff, Translations.Mark("Off")),
                    // TRANSLATORS: A name or label in the settings page. Short text: keep the translation short too
                    (GraphicsQuality.FilteringOn, Translations.Mark("On")),
                    // TRANSLATORS: a choice of 'Texture filtering' on the Graphics tab, after 'Off' and 'On': the game turns smooth filtering on at its highest level whatever the pictures ask for. A short segment button.
                    (GraphicsQuality.FilteringForced, Translations.Mark("Forced")),
                },
                () => GraphicsQualityOptions.ShownFiltering(s), v => { s.TextureFiltering = v; Changed(); });
            var shadow = Ui.Segmented(
                new List<(int, string)>
                {
                    // TRANSLATORS: A name or label in the settings page. Short text: keep the translation short too
                    (GraphicsQuality.ShadowLow, Translations.Mark("Low")),
                    (GraphicsQuality.ShadowMedium, Translations.Mark("Medium")),
                    // TRANSLATORS: A name or label in the settings page. Short text: keep the translation short too
                    (GraphicsQuality.ShadowHigh, Translations.Mark("High")),
                    // TRANSLATORS: A name or label in the settings page. Short text: keep the translation short too
                    (GraphicsQuality.ShadowVeryHigh, Translations.Mark("Very high")),
                },
                () => GraphicsQualityOptions.ShownShadow(s), v => { s.ShadowQuality = v; Changed(); });
            // TRANSLATORS: the label of a setting on the Graphics tab: how sharp the pictures on surfaces (textures) are; the choices are Full, Half and Quarter.
            scroll.Add(Ui.Field("Texture quality", texture));
            // TRANSLATORS: the label of a setting on the Graphics tab: texture filtering, the smoothing that keeps surfaces seen at a slant from looking blurry (anisotropic filtering); the choices are Off, On and Forced.
            scroll.Add(Ui.Field("Texture filtering", filtering));
            // TRANSLATORS: the label of a setting on the Graphics tab: how sharp and how far the shadows are drawn; the choices are Low to Very high.
            scroll.Add(Ui.Field("Shadow quality", shadow));
            var detail = Ui.Segmented(
                new List<(int, string)>
                {
                    // TRANSLATORS: the first choice of the object detail distance setting on the Graphics tab: buildings, trees and other objects show their full detail only close to the camera, so this is the shortest distance and the fastest. Others: Medium, Far, Very far. A short segment button.
                    (GraphicsQuality.DetailNear, Translations.Mark("Near")),
                    (GraphicsQuality.DetailMedium, Translations.Mark("Medium")),
                    // TRANSLATORS: a choice of the object detail distance setting on the Graphics tab: objects keep their full detail out to a long distance from the camera. After Medium, before Very far. A short segment button.
                    (GraphicsQuality.DetailFar, Translations.Mark("Far")),
                    // TRANSLATORS: the last choice of the object detail distance setting on the Graphics tab: objects keep their full detail out to the longest distance from the camera, the slowest. A short segment button.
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
