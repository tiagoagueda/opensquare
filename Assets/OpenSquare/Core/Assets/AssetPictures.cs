using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// An asset's own picture for the game's menus and cards (issue #466):
    /// <c>picture = "picture.png"</c> in <c>asset.toml</c>, a PNG or JPEG in
    /// the asset's folder, square, <see cref="MinSize"/> to
    /// <see cref="MaxSize"/> pixels a side and at most <see cref="MaxBytes"/>.
    /// An asset without one, or with one the game cannot use, gets a picture
    /// rendered from its model (<c>Presentation/Thumbnails</c>), cached on
    /// disk under <see cref="ContentHash"/> so a changed model is rendered
    /// again. The key is not <c>icon</c>, which names a Lucide pictogram.
    /// </summary>
    public static class AssetPictures
    {
        /// <summary>The key in asset.toml.</summary>
        public const string Key = "picture";

        public const int MinSize = 64, MaxSize = 512;
        public const int MaxBytes = 256 * 1024;

        /// <summary>How far width / height may be from square, as a share of it.</summary>
        public const double AspectTolerance = 0.02;

        /// <summary>The picture's path inside the package, or null when the asset names none.</summary>
        public static string PathInPackage(AssetDefinition asset) =>
            asset == null || string.IsNullOrEmpty(asset.Picture) ? null : $"{AssetDefinition.Folder}/{asset.Id}/{asset.Picture}";

        /// <summary>Every reason the picture cannot be used, in words; empty when it can.</summary>
        public static List<string> Problems(byte[] bytes)
        {
            var problems = new List<string>();
            if (bytes == null || !ModThumbnail.TryReadSize(bytes, out int w, out int h))
            {
                problems.Add(Translations.T("The picture is not a PNG or JPEG picture."));
                return problems;
            }

            if (bytes.Length > MaxBytes)
            {
                // TRANSLATORS: A text in the asset pictures. {0} is a value; {1} is the max bytes
                problems.Add(Translations.T("The picture is {0:N0} KB; the most is {1:N0} KB.", (bytes.Length + 1023) / 1024, MaxBytes / 1024));
            }

            if (Math.Abs(w / (double)h - 1.0) > AspectTolerance)
            {
                // TRANSLATORS: A text in the asset pictures. {0} is a value; {1} is a value; {2} is a number
                problems.Add(Translations.T("The picture is {0}×{1} pixels; it must be square, such as {2}×{2}.", w, h, 256));
            }
            else if (w > MaxSize)
            {
                // TRANSLATORS: A text in the asset pictures. {0} is a value; {1} is a value; {2} is the max size
                problems.Add(Translations.T("The picture is {0}×{1} pixels; the most is {2}×{2}.", w, h, MaxSize));
            }
            else if (w < MinSize)
            {
                // TRANSLATORS: A text in the asset pictures. {0} is a value; {1} is a value; {2} is the min size
                problems.Add(Translations.T("The picture is {0}×{1} pixels; the least is {2}×{2}.", w, h, MinSize));
            }

            return problems;
        }

        /// <summary>
        /// The asset's picture bytes, or null when it names none, the file is
        /// missing or breaks the rules in <see cref="Problems"/>; the game then
        /// renders one from the model.
        /// </summary>
        public static byte[] Read(ModPackage package, AssetDefinition asset)
        {
            string path = PathInPackage(asset);
            if (package == null || path == null || !package.Exists(path))
            {
                return null;
            }

            byte[] bytes;
            try
            {
                bytes = package.ReadBytes(path);
            }
            catch (Exception e) when (e is ModException || e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }

            return Problems(bytes).Count == 0 ? bytes : null;
        }

        /// <summary>
        /// SHA-256 in hex over the files of the asset's folder (its asset.toml,
        /// model, textures and picture), one line per file as in
        /// <see cref="ModContentHash"/>: the same files give the same hash, and
        /// any change to them, or another file added, gives another. Files of
        /// other assets in the package do not count, so changing one asset
        /// renders only its picture again. <paramref name="files"/> is the
        /// package's <see cref="ModPackage.ListFiles"/>, passed in so a caller
        /// asking for many assets lists the package once. A folder package's
        /// files are hashed once while their size and time stay the same.
        /// </summary>
        public static string ContentHash(ModPackage package, string assetId, IReadOnlyList<string> files = null, ModContentHashCache cache = null)
        {
            if (package == null) throw new ArgumentNullException(nameof(package));
            files ??= package.ListFiles();
            cache ??= ModContentHashCache.Shared;
            string prefix = $"{AssetDefinition.Folder}/{assetId}/";
            string root = package.FolderOnDisk($"{AssetDefinition.Folder}/{assetId}");
            var text = new StringBuilder();
            foreach (string path in files)
            {
                if (!path.StartsWith(prefix, StringComparison.Ordinal)) continue;
                byte[] hash = root != null
                    ? cache.Get(Path.Combine(root, path.Substring(prefix.Length).Replace('/', Path.DirectorySeparatorChar)), () => ModSigning.Sha256(package.ReadBytes(path)))
                    : ModSigning.Sha256(package.ReadBytes(path));
                text.Append(ModSigning.Hex(hash)).Append(' ').Append(path).Append('\n');
            }

            return ModSigning.Hex(ModSigning.Sha256(Encoding.UTF8.GetBytes(text.ToString())));
        }

        /// <summary>
        /// The asset editor's check of a named picture: none is fine (the game
        /// renders one); one that is named must exist and follow
        /// <see cref="Problems"/>. Warnings, not errors: the game falls back to
        /// a rendered picture.
        /// </summary>
        public static List<CheckResult> Check(string assetFolder, AssetDefinition asset)
        {
            var results = new List<CheckResult>();
            if (asset == null || string.IsNullOrEmpty(asset.Picture))
            {
                return results;
            }

            string path = Path.Combine(assetFolder, asset.Picture.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                // TRANSLATORS: A text in the asset pictures. {0} is the picture
                results.Add(new CheckResult(CheckSeverity.Warning, Key, Translations.T("The picture {0} is missing; the game renders one from the model.", asset.Picture)));
                return results;
            }

            foreach (string problem in Problems(File.ReadAllBytes(path)))
            {
                results.Add(new CheckResult(CheckSeverity.Warning, Key, problem));
            }

            return results;
        }
    }
}
