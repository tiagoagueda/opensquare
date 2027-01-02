namespace OpenSquare.Core.Localization
{
    /// <summary>
    /// What a language's writing needs to be drawn (#1997): a font besides the
    /// interface's own, which has the Latin, Greek and Cyrillic letters only,
    /// letters that join or move (<see cref="Shaped"/>), and the reading direction.
    /// The fonts are under Assets/ThirdParty/NotoFonts; <c>UI/Common/LanguageFonts.cs</c> loads them.
    /// </summary>
    public readonly struct LanguageScript
    {
        /// <summary>The font file's name without its extension, or null when the interface's own font is enough.</summary>
        public readonly string Font;

        /// <summary>The letters join, stack or change order, or lines break inside words that have no spaces between them.</summary>
        public readonly bool Shaped;

        /// <summary>Written from right to left.</summary>
        public readonly bool RightToLeft;

        /// <summary>Thousands of different characters, so the font's pictures of them need more room.</summary>
        public readonly bool ManyCharacters;

        LanguageScript(string font, bool shaped = false, bool rightToLeft = false, bool manyCharacters = false)
        {
            Font = font;
            Shaped = shaped;
            RightToLeft = rightToLeft;
            ManyCharacters = manyCharacters;
        }

        /// <summary>
        /// What <paramref name="code"/> needs; nothing for a language this does not know. Chinese, Japanese and
        /// Korean have a font each, since they draw many of the same characters differently.
        /// </summary>
        public static LanguageScript Of(string code)
        {
            string[] parts = LanguageCode.Normalise(code).Split('-');
            string script = string.Empty, region = string.Empty;
            for (int i = 1; i < parts.Length; i++)
            {
                if (parts[i].Length == 4) script = parts[i];
                else if (parts[i].Length == 2) region = parts[i];
            }

            if (script == "Latn" || script == "Cyrl") return default;
            switch (parts[0])
            {
                case "ar":
                case "fa":
                case "ur":
                case "ps":
                case "ckb":
                case "ug":
                    return new LanguageScript("NotoSansArabic-Regular", shaped: true, rightToLeft: true);
                case "he":
                case "yi":
                    return new LanguageScript("NotoSansHebrew-Regular", shaped: true, rightToLeft: true);
                case "hi":
                case "mr":
                case "ne":
                case "sa":
                    return new LanguageScript("NotoSansDevanagari-Regular", shaped: true);
                case "bn":
                case "as":
                    return new LanguageScript("NotoSansBengali-Regular", shaped: true);
                case "th":
                    return new LanguageScript("NotoSansThai-Regular", shaped: true);
                case "ja":
                    return new LanguageScript("NotoSansJP-Regular", manyCharacters: true);
                case "ko":
                    return new LanguageScript("NotoSansKR-Regular", manyCharacters: true);
                case "zh":
                case "yue":
                    bool traditional = script == "Hant" || (script != "Hans" && (region == "TW" || region == "HK" || region == "MO" || parts[0] == "yue"));
                    return new LanguageScript(traditional ? "NotoSansTC-Regular" : "NotoSansSC-Regular", manyCharacters: true);
                default:
                    return default;
            }
        }
    }
}
