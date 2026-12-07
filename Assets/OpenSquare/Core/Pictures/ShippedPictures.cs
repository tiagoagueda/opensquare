using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Pictures
{
    /// <summary>
    /// Pictures that packages ship for the dock, the managers, the lenses, the
    /// advisors and the tools (issue #468): <c>pictures/&lt;kind&gt;/&lt;key&gt;.png</c>
    /// (or <c>.jpg</c>) in any package, read by the rules of an asset's
    /// <c>picture</c> (<see cref="AssetPictures.Problems"/>: square, 64 to 512
    /// pixels, at most 256 KB). A later package in the load order replaces an
    /// earlier one's picture of the same id, so a mod can restyle the dock.
    /// A picture that breaks the rules is skipped, as if it were not shipped.
    /// <para>
    /// The order a menu follows: the shipped picture, else one the game
    /// renders (roads, zones and lenses; <c>Presentation/Thumbnails</c>), else
    /// the icon's glyph. Unity-free.
    /// </para>
    /// </summary>
    public static class ShippedPictures
    {
        static readonly string[] s_Extensions = { ".png", ".jpg" };
        static IReadOnlyList<ModPackage> s_Packages = Array.Empty<ModPackage>();
        static readonly Dictionary<string, byte[]> s_Cache = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        /// <summary>Changes whenever the packages are set, so sources know to look again.</summary>
        public static int Generation { get; private set; }

        /// <summary>Puts the packages of a game in force, in load order.</summary>
        public static void Use(IReadOnlyList<ModPackage> loadOrder)
        {
            s_Packages = loadOrder ?? Array.Empty<ModPackage>();
            s_Cache.Clear();
            Generation++;
        }

        /// <summary>The picture the packages ship for <paramref name="id"/>, or null for none.</summary>
        public static byte[] Read(string id)
        {
            string path = PictureIds.ShippedPath(id);
            if (path == null) return null;
            if (s_Cache.TryGetValue(path, out byte[] cached)) return cached;
            byte[] found = Find(s_Packages, path);
            s_Cache[path] = found;
            return found;
        }

        public static bool Has(string id) => Read(id) != null;

        /// <summary>The picture in the last of <paramref name="packages"/> that has a usable one at <paramref name="pathWithoutExtension"/>.</summary>
        public static byte[] Find(IReadOnlyList<ModPackage> packages, string pathWithoutExtension)
        {
            for (int i = packages.Count - 1; i >= 0; i--)
            {
                foreach (string extension in s_Extensions)
                {
                    string path = pathWithoutExtension + extension;
                    if (!packages[i].Exists(path)) continue;
                    byte[] bytes;
                    try
                    {
                        bytes = packages[i].ReadBytes(path);
                    }
                    catch (Exception e) when (e is ModException || e is IOException || e is UnauthorizedAccessException)
                    {
                        continue;
                    }

                    if (AssetPictures.Problems(bytes).Count == 0) return bytes;
                }
            }

            return null;
        }

        /// <summary>
        /// The files under <c>pictures/</c> in the packages that name no valid
        /// id or break the picture rules, in words: for the asset editor and
        /// the load log.
        /// </summary>
        public static List<string> Problems(IReadOnlyList<ModPackage> packages)
        {
            var problems = new List<string>();
            foreach (ModPackage package in packages)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!path.StartsWith(PictureIds.Folder + "/", StringComparison.Ordinal)) continue;
                    string extension = Path.GetExtension(path).ToLowerInvariant();
                    if (Array.IndexOf(s_Extensions, extension) < 0) continue;
                    string withoutExtension = path.Substring(0, path.Length - extension.Length);
                    string[] parts = withoutExtension.Split('/');
                    if (parts.Length < 3 || !PictureIds.IsKind(parts[1]) || PictureIds.ShippedPath(parts[1] + ":" + string.Join("/", parts, 2, parts.Length - 2)) == null)
                    {
                        problems.Add($"{package.Id}: {path} does not name a picture the game asks for.");
                        continue;
                    }

                    byte[] bytes;
                    try
                    {
                        bytes = package.ReadBytes(path);
                    }
                    catch (Exception e) when (e is ModException || e is IOException || e is UnauthorizedAccessException)
                    {
                        problems.Add($"{package.Id}: {path} cannot be read.");
                        continue;
                    }

                    foreach (string problem in AssetPictures.Problems(bytes)) problems.Add($"{package.Id}: {path}: {problem}");
                }
            }

            return problems;
        }
    }
}
