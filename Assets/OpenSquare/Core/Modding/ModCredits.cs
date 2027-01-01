using System;
using System.IO;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// A package's CREDITS.md: where its files come from (#1934). Mod authors
    /// write it, so it is shown as plain text, cut to <see cref="MaxShown"/>
    /// characters, and nothing about it ever stops a package from loading.
    /// </summary>
    public static class ModCredits
    {
        public const string FileName = "CREDITS.md";

        /// <summary>The file that makes a package a sound package.</summary>
        const string SoundFile = "audio.toml";

        /// <summary>Characters of a credits file the Content page shows.</summary>
        public const int MaxShown = 8000;

        /// <summary>A larger file is not even read.</summary>
        public const int MaxFileBytes = 256 * 1024;

        /// <summary>The mild warning for a sound package with no credits.</summary>
        // TRANSLATORS: A mild warning about a sound package without a credits file
        public static string MissingText => Translations.T("This package has sounds but does not say where they come from.");

        public static bool SoundsWithoutCredits(ModPackage package) => package.Exists(SoundFile) && !package.Exists(FileName);

        public static bool HasSounds(ModPackage package) => package.Exists(SoundFile);

        /// <summary>The credits to show; null when the package has none, or an empty or unreadable file.</summary>
        public static string Read(ModPackage package)
        {
            try
            {
                if (!package.Exists(FileName))
                {
                    return null;
                }

                if (package.FileSize(FileName) > MaxFileBytes)
                {
                    // TRANSLATORS: Shown instead of a package's credits file when it is very large
                    return Translations.T("The credits of this package are too long to show.");
                }

                string text = package.ReadText(FileName).Trim();
                if (text.Length <= MaxShown)
                {
                    return text.Length == 0 ? null : text;
                }

                int end = char.IsHighSurrogate(text[MaxShown - 1]) ? MaxShown - 1 : MaxShown;
                return text.Substring(0, end) + "\u2026";
            }
            catch (Exception e) when (e is ModException || e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)
            {
                return null;
            }
        }
    }
}
