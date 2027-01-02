using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OpenSquare.Core.Licences;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using BuildInfo = OpenSquare.Core.BuildInfo; // not any editor type of the same name

namespace OpenSquare.Editor
{
    /// <summary>
    /// Command-line player builds, for local checks and CI without the Build Profiles window:
    /// <code>
    /// Unity -batchmode -quit -projectPath . -buildTarget Win64 -executeMethod OpenSquare.Editor.PlayerBuild.BuildWindows64
    /// Unity -batchmode -quit -projectPath . -buildTarget Linux64 -executeMethod OpenSquare.Editor.PlayerBuild.BuildLinux64
    /// Unity -batchmode -quit -projectPath . -buildTarget OSXUniversal -executeMethod OpenSquare.Editor.PlayerBuild.BuildMacOS
    /// </code>
    /// Players go to Build/&lt;target&gt;/ (ignored by git). <see cref="BuildFromCommandLine"/>
    /// builds the active target, optionally to <c>-buildOutput &lt;path&gt;</c>;
    /// Tools/ci/unity.sh and unity.ps1 wrap it (and <see cref="AssetEditorBuild"/>'s). Every build gets a Licences
    /// folder next to the executable (<see cref="BuildLicences"/>); a batch
    /// build without it exits with an error.
    /// </summary>
    public static class PlayerBuild
    {
        public const string ProductFileName = "OpenSquare";

        /// <summary>
        /// Environment variable holding the version a build carries
        /// (<c>Application.version</c> and <see cref="BuildInfo.Version"/>), such
        /// as <c>0.1.0-alpha</c>. The release workflow
        /// (.forgejo/workflows/release.yml, issue #846) sets it from the tag;
        /// unset, the build is <see cref="BuildInfo.DevVersion"/> and keeps the
        /// project's <c>bundleVersion</c>. The project's value is put back after
        /// the build.
        /// </summary>
        public const string VersionVariable = "OPENSQUARE_VERSION";

        /// <summary>
        /// Environment variable the release workflow sets to <c>1</c> for a
        /// public release build (issue #846). Build steps that leave something
        /// out of public releases read <see cref="IsReleaseBuild"/>.
        /// </summary>
        public const string ReleaseVariable = "OPENSQUARE_RELEASE";

        /// <summary>
        /// True in a public release build (<see cref="ReleaseVariable"/> is 1).
        /// HOOK for packages held out of release builds (issue #917): the step
        /// that packs StreamingAssets/Packages reads this. CI's builds on main and
        /// builds from the editor are not release builds.
        /// </summary>
        public static bool IsReleaseBuild => Environment.GetEnvironmentVariable(ReleaseVariable) == "1";

        public static void BuildWindows64() => Build(BuildTarget.StandaloneWindows64, DefaultPath(BuildTarget.StandaloneWindows64));

        public static void BuildLinux64() => Build(BuildTarget.StandaloneLinux64, DefaultPath(BuildTarget.StandaloneLinux64));

        public static void BuildMacOS() => Build(BuildTarget.StandaloneOSX, DefaultPath(BuildTarget.StandaloneOSX));

        /// <summary>
        /// Builds whatever target the editor was started with (<c>-buildTarget</c>),
        /// to <c>-buildOutput &lt;path&gt;</c> if given, else to Build/&lt;target&gt;/.
        /// Builds nothing when the editor did not switch to that target, as on a
        /// machine without its build support module (issue #2107).
        /// </summary>
        public static void BuildFromCommandLine()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            string asked = ArgumentValue("-buildTarget");
            if (asked != null && !BuildInfo.IsAskedTarget(asked, target.ToString()))
            {
                Debug.LogError($"OpenSquare: -buildTarget {asked} was asked for, but the active target is {target}; " +
                               "nothing is built. Is that target's build support module installed?");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
                return;
            }
            string path = ArgumentValue("-buildOutput") ?? DefaultPath(target);
            Build(target, path);
        }

        /// <summary>Default output path of the player executable for a desktop target.</summary>
        public static string DefaultPath(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows64: return $"Build/StandaloneWindows64/{ProductFileName}.exe";
                case BuildTarget.StandaloneLinux64: return $"Build/StandaloneLinux64/{ProductFileName}.x86_64";
                case BuildTarget.StandaloneOSX: return $"Build/StandaloneOSX/{ProductFileName}.app";
                default: throw new ArgumentException($"OpenSquare builds desktop players only, not {target}.");
            }
        }

        /// <summary>The value after <paramref name="name"/> on Unity's command line, or null.</summary>
        internal static string ArgumentValue(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        /// <summary>The game's icon (Branding/Icon/png/icon-1024.png), embedded in every build's executable.</summary>
        public const string AppIconPath = "Assets/OpenSquare/Branding/AppIcon.png";

        /// <summary>
        /// Makes the app icon the player's default icon, so the executable, the
        /// window and the taskbar show it on every platform. Also in the
        /// project settings; set here as well so a build from the command line
        /// or CI never goes out with Unity's icon.
        /// </summary>
        public static void ApplyAppIcon()
        {
            if (AssetImporter.GetAtPath(AppIconPath) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Default || !importer.alphaIsTransparency ||
                 importer.textureCompression != TextureImporterCompression.Uncompressed || importer.mipmapEnabled))
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }

            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
            if (icon == null)
            {
                Debug.LogError($"OpenSquare: no app icon at {AppIconPath}");
                return;
            }

            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, UnityEditor.IconKind.Any);
        }

        /// <summary>
        /// Unity's "Made with Unity" screen off: the game shows its own
        /// (<c>UI/Menu/SplashScreen.cs</c>, issue #830). Also in the project
        /// settings; set here as well, as with the icon.
        /// </summary>
        public static void ApplySplash()
        {
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
        }

        static void Build(BuildTarget target, string path)
        {
            ApplyAppIcon();
            ApplySplash();
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            };

            // Not one left from an earlier build: the check below must see this build's copy.
            string licenceFolder = BuildLicences.BesideExecutable(path);
            if (Directory.Exists(licenceFolder))
            {
                Directory.Delete(licenceFolder, true);
            }

            // The version from the release workflow, for this build only.
            string projectVersion = PlayerSettings.bundleVersion;
            string version = Environment.GetEnvironmentVariable(VersionVariable)?.Trim();
            if (!string.IsNullOrEmpty(version))
            {
                if (!Regex.IsMatch(version, @"^[0-9A-Za-z.+-]{1,64}$"))
                {
                    Debug.LogError($"OpenSquare: {VersionVariable} is not a version: {version}");
                    if (Application.isBatchMode)
                    {
                        EditorApplication.Exit(1);
                    }
                    return;
                }
                PlayerSettings.bundleVersion = version;
            }
            Debug.Log($"OpenSquare: building version {PlayerSettings.bundleVersion}{(IsReleaseBuild ? ", a release build" : "")}");

            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                PlayerSettings.bundleVersion = projectVersion;
            }
            Debug.Log($"OpenSquare: {target} build {report.summary.result}, {report.summary.totalErrors} errors, {report.summary.totalSize / (1024 * 1024)} MB at {path}");

            // BuildLicences copies LICENSE, CREDITS.md and the third-party
            // notices next to the executable; a build without them must not ship.
            bool licences = File.Exists(Path.Combine(licenceFolder, LicenceFiles.GameLicence));
            if (report.summary.result == BuildResult.Succeeded && !licences)
            {
                Debug.LogError($"OpenSquare: the build has no {LicenceFiles.FolderName} folder next to the executable.");
            }

            // BuildInfoStep stamps the build (issue #1008); one without its stamp cannot say which build it is.
            string streaming = PackBasePackages.StreamingAssetsFolder(report);
            bool stamped = streaming != null && File.Exists(Path.Combine(streaming, BuildInfo.FileName));
            if (report.summary.result == BuildResult.Succeeded && !stamped)
            {
                Debug.LogError($"OpenSquare: the build has no {BuildInfo.FileName} in StreamingAssets.");
            }

            if (Application.isBatchMode && (report.summary.result != BuildResult.Succeeded || !licences || !stamped))
            {
                EditorApplication.Exit(1);
            }
        }
    }

    /// <summary>
    /// After every player build, writes <see cref="BuildInfo.FileName"/> into
    /// the player's StreamingAssets (issue #1008): the version
    /// (<see cref="PlayerBuild.VersionVariable"/>, else
    /// <see cref="BuildInfo.DevVersion"/>), the commit (<c>git rev-parse
    /// HEAD</c>, else read from the working tree), the date and whether it is
    /// a release. Every build gets it, from the command line, CI or the Build
    /// Profiles window; <see cref="PlayerBuild"/> refuses a batch build
    /// without it.
    /// </summary>
    public sealed class BuildInfoStep : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            string streaming = PackBasePackages.StreamingAssetsFolder(report);
            if (streaming == null)
            {
                Debug.LogWarning($"OpenSquare: {report.summary.platform} is not a desktop player; no {BuildInfo.FileName} written.");
                return;
            }

            string version = Environment.GetEnvironmentVariable(PlayerBuild.VersionVariable)?.Trim();
            if (string.IsNullOrEmpty(version) || !BuildInfo.IsVersion(version))
            {
                version = BuildInfo.DevVersion;
            }

            string commit = GitHead() ?? BuildInfo.ReadGitCommit(ProjectFolder) ?? BuildInfo.UnknownCommit;
            Directory.CreateDirectory(streaming);
            File.WriteAllText(Path.Combine(streaming, BuildInfo.FileName),
                BuildInfo.Format(version, commit, DateTime.UtcNow, PlayerBuild.IsReleaseBuild));
            Debug.Log($"OpenSquare: stamped the build {version} ({BuildInfo.ShortOf(commit)}, {(PlayerBuild.IsReleaseBuild ? "release" : "dev")}).");
        }

        static string ProjectFolder => Path.GetDirectoryName(Application.dataPath);

        /// <summary>The commit git says is checked out, or null without git.</summary>
        static string GitHead()
        {
            try
            {
                var start = new System.Diagnostics.ProcessStartInfo("git", "rev-parse HEAD")
                {
                    WorkingDirectory = ProjectFolder,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };
                using System.Diagnostics.Process git = System.Diagnostics.Process.Start(start);
                if (git == null) return null;
                string output = git.StandardOutput.ReadToEnd().Trim();
                if (!git.WaitForExit(10_000) || git.ExitCode != 0) return null;
                return BuildInfo.IsCommit(output) ? output : null;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is IOException)
            {
                return null;
            }
        }
    }
}
