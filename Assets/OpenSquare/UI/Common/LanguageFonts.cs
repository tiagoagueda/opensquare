using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The fonts for the languages the interface's own font (Unity's, from the
    /// default theme) has no letters for (#1997). Each is asked only for the
    /// letters that font lacks, before the fonts of the player's computer, and
    /// is loaded when its language is chosen. A small font with just the
    /// languages' own names is given only to what shows them (the settings'
    /// list): anywhere else a few of its letters would stand among those of
    /// the computer's own fonts, in a street's Chinese name for one.
    ///
    /// Languages whose letters join or move are drawn by Unity's Advanced Text
    /// Generator, every other by the standard one. The advanced one works in a
    /// built game only on a panel that holds Unity's text data, which a panel
    /// made by code does not: <see cref="CreatePanel"/> copies one that does.
    /// Without that data, or without a font, the text is drawn as before.
    /// </summary>
    public static class LanguageFonts
    {
        /// <summary>The folder of the fonts, in Assets/ThirdParty/NotoFonts/Resources.</summary>
        public const string Folder = "OpenSquareFonts/";

        /// <summary>The font with only the letters of <see cref="KnownLanguages"/>'s names, made by Tools/fonts/build_language_names.py.</summary>
        public const string NamesFont = "LanguageNames";

        /// <summary>The panel asset that brings Unity's text data into the build.</summary>
        public const string PanelAsset = Ui.ResourceFolder + "Panel";

        // One for each font used since the start, kept: text already drawn points to its letters.
        // A new one each, since a font remembers where it found a letter, and 骨 is not the same in Japanese and in Chinese.
        static readonly Dictionary<string, PanelTextSettings> s_Settings = new Dictionary<string, PanelTextSettings>();
        static FontAsset s_Names;
        static readonly Dictionary<Font, FontAsset> s_WithNames = new Dictionary<Font, FontAsset>();
        static LanguageScript s_Script;

        /// <summary>A new panel, with what the advanced generator needs when the asset is there.</summary>
        public static PanelSettings CreatePanel()
        {
            var asset = Resources.Load<PanelSettings>(PanelAsset);
            return asset != null ? UnityEngine.Object.Instantiate(asset) : ScriptableObject.CreateInstance<PanelSettings>();
        }

        /// <summary>Gives <paramref name="panel"/> the font of <paramref name="language"/>; true when that changed it.</summary>
        public static bool Choose(PanelSettings panel, string language)
        {
            s_Script = LanguageScript.Of(language);
            PanelTextSettings settings = SettingsFor(s_Script);
            if (panel == null || panel.textSettings == settings) return false;
            panel.textSettings = settings;
            return true;
        }

        /// <summary>
        /// Sets how text is drawn, and its direction, for everything in the panel <paramref name="root"/> is in,
        /// Unity's menus included; nothing is mirrored (#775).
        /// </summary>
        public static void ApplyTo(VisualElement root)
        {
            VisualElement top = root?.panel?.visualTree;
            if (top == null) return;
            top.style.unityTextGenerator = s_Script.Shaped
                ? new StyleEnum<TextGeneratorType>(TextGeneratorType.Advanced)
                : new StyleEnum<TextGeneratorType>(StyleKeyword.Null);
            top.languageDirection = s_Script.RightToLeft ? LanguageDirection.RTL : LanguageDirection.Inherit;
        }

        /// <summary>Measures and draws again every text in the panel of <paramref name="root"/>, after <see cref="Choose"/> changed the font.</summary>
        public static void Redraw(VisualElement root)
        {
            root?.panel?.visualTree.Query<UnityEngine.UIElements.TextElement>().ForEach(t => t.MarkDirtyText());
        }

        /// <summary>For an element that shows languages' own names: each drawn right whatever the language in use.</summary>
        public static void ShowNames(VisualElement element)
        {
            if (element == null) return;
            element.style.unityTextGenerator = new StyleEnum<TextGeneratorType>(TextGeneratorType.Advanced);
            element.languageDirection = LanguageDirection.LTR; // "Português (Brasil)" keeps its bracket at the end
            // Its font is known once it is laid out.
            element.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                FontDefinition now = element.resolvedStyle.unityFontDefinition;
                Font font = now.fontAsset != null ? now.fontAsset.sourceFontFile : now.font != null ? now.font : element.resolvedStyle.unityFont;
                FontAsset asset = WithNames(font);
                if (asset != null && asset != now.fontAsset) element.style.unityFontDefinition = new StyleFontDefinition(asset);
            });
        }

        /// <summary>
        /// <paramref name="font"/> as an asset of its own that looks for what it lacks in the names' font first,
        /// then where the panel's text does; null without either.
        /// </summary>
        public static FontAsset WithNames(Font font)
        {
            if (font == null) return null;
            if (s_WithNames.TryGetValue(font, out FontAsset made) && made != null) return made;
            if (s_Names == null) s_Names = Load(NamesFont, 90, 512);
            if (s_Names == null) return null;
            FontAsset asset = FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024); // as Unity makes the panel's
            if (asset == null) return null;
            asset.name = font.name + " and " + NamesFont;
            asset.fallbackFontAssetTable = new List<FontAsset> { s_Names };
            s_WithNames[font] = asset;
            return asset;
        }

        static PanelTextSettings SettingsFor(LanguageScript script)
        {
            string key = script.Font ?? string.Empty;
            if (s_Settings.TryGetValue(key, out PanelTextSettings settings) && settings != null) return settings;

            var fonts = new List<FontAsset>();
            FontAsset own = script.Font == null ? null : Load(script.Font, script.ManyCharacters ? 60 : 90, script.ManyCharacters ? 2048 : 1024);
            if (own != null) fonts.Add(own);

            settings = ScriptableObject.CreateInstance<PanelTextSettings>();
            settings.name = "OpenSquare text " + key;
            settings.fallbackFontAssets = fonts;
            s_Settings[key] = settings;
            return settings;
        }

        // The margin is a tenth of the letter size, as in the font assets Unity makes itself: text of both looks equally bold.
        static FontAsset Load(string name, int letterSize, int textureSize)
        {
            var font = Resources.Load<Font>(Folder + name);
            if (font == null) return null;
            FontAsset asset = FontAsset.CreateFontAsset(font, letterSize, letterSize / 10, GlyphRenderMode.SDFAA, textureSize, textureSize);
            if (asset != null) asset.name = name;
            return asset;
        }
    }
}
