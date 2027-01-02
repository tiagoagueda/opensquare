using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A first launch contacts nobody (#1015): the project settings that could make Unity
    /// send anything are off, and the unused modules stay out of the manifest.
    /// </summary>
    public class FirstLaunchPrivacyTests
    {
        internal static string ProjectFile(params string[] parts)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    if (!Directory.Exists(Path.Combine(d, "ProjectSettings"))) continue;
                    string path = Path.Combine(d, Path.Combine(parts));
                    if (File.Exists(path)) return File.ReadAllText(path);
                }
            }

            Assert.Fail(string.Join("/", parts) + " not found");
            return null;
        }

        [Test]
        public void HardwareStatisticsAreOff()
        {
            Assert.That(ProjectFile("ProjectSettings", "ProjectSettings.asset"), Does.Match(@"(?m)^\s*submitAnalytics: 0\s*$"));
        }

        [Test]
        public void UnityServicesAreAllOff()
        {
            string text = ProjectFile("ProjectSettings", "UnityConnectSettings.asset");
            MatchCollection flags = Regex.Matches(text, @"(?m)^\s*m_(?:Engine\w*|)Enabled: (\d)\s*$");
            Assert.Greater(flags.Count, 0);
            foreach (Match flag in flags) Assert.AreEqual("0", flag.Groups[1].Value, flag.Value.Trim());
            Assert.That(text, Does.Not.Match(@"(?m)^\s*m_ProjectId: \S"));
        }

        [Test]
        public void UnusedModulesStayOut()
        {
            string manifest = ProjectFile("Packages", "manifest.json");
            Assert.That(manifest, Does.Not.Contain("com.unity.modules.ai"));
            Assert.That(manifest, Does.Not.Contain("com.unity.modules.animation"));
        }
    }
}
