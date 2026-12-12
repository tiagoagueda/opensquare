using System.IO;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace OpenSquare.Editor
{
    /// <summary>
    /// The game's own packages live as folders in StreamingAssets/Packages so
    /// they are easy to edit. After every player build, each folder is packed
    /// into a single .osmod file, the same format as a community mod, and the
    /// folder is removed from the build. In a release build
    /// (<see cref="ReleaseHold"/>: OPENSQUARE_RELEASE=1 or
    /// <c>-releaseBuild</c>) the assets that say <c>hold_from_release</c> are
    /// left out first (#917); every other build keeps them.
    /// </summary>
    public sealed class PackBasePackages : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            string streaming = StreamingAssetsFolder(report);
            string packages = streaming == null ? null : Path.Combine(streaming, "Packages");
            if (packages == null || !Directory.Exists(packages))
            {
                Debug.LogWarning("OpenSquare: no StreamingAssets/Packages in the build; base packages not packed.");
                return;
            }

            bool release = ReleaseHold.IsRelease();
            var shipped = new System.Collections.Generic.List<(string, SemVersion)>();
            foreach (string folder in Directory.GetDirectories(packages))
            {
                if (!File.Exists(Path.Combine(folder, ModManifest.FileName)))
                {
                    continue;
                }

                ModManifest manifest = ModManifest.Parse(File.ReadAllText(Path.Combine(folder, ModManifest.FileName)));
                if (release)
                {
                    foreach (string id in ReleaseHold.RemoveHeld(folder))
                    {
                        Debug.Log($"OpenSquare: release build, held {id} of {manifest.Id} out of the player");
                    }
                }

                string file = Path.Combine(packages, $"{manifest.Id}-{manifest.Version}{ModPaths.Extension}");
                ModPackage.Pack(folder, file);
                DeleteFolder(folder);
                shipped.Add((manifest.Id, manifest.Version));
                Debug.Log($"OpenSquare: packed {manifest} into {Path.GetFileName(file)}");
            }

            // What the build ships, so a copy that lost a file says so at start (#1025).
            ShippedPackages.Write(packages, shipped);
        }

        /// <summary>
        /// Removes a packed folder. A virus scanner may hold a file it was just
        /// given for a moment: wait and try again, rather than stop packing the
        /// rest (a build once shipped with half its packages left as folders).
        /// </summary>
        static void DeleteFolder(string folder)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    Directory.Delete(folder, true);
                    return;
                }
                catch (IOException) when (attempt < 20)
                {
                    System.Threading.Thread.Sleep(500);
                }
                catch (System.UnauthorizedAccessException) when (attempt < 20)
                {
                    System.Threading.Thread.Sleep(500);
                }
            }
        }

        /// <summary>The built player's StreamingAssets folder; null for a target that is not a desktop player.</summary>
        internal static string StreamingAssetsFolder(BuildReport report)
        {
            string output = report.summary.outputPath;
            switch (report.summary.platform)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                case BuildTarget.StandaloneLinux64:
                    return Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "_Data", "StreamingAssets");
                case BuildTarget.StandaloneOSX:
                    return Path.Combine(output, "Contents", "Resources", "Data", "StreamingAssets");
                default:
                    return null;
            }
        }
    }
}
