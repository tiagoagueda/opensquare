using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The settings file (#1026): a damaged file gives the defaults and is kept as a <c>.bad</c> copy,
    /// and a failed write leaves the old file whole. The place names from the map search are bounded (#1078).
    /// </summary>
    public class SettingsFileTests
    {
        string m_Folder;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "os-settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        [Test]
        public void ATruncatedFileGivesDefaultsAndABadCopy()
        {
            string path = Path.Combine(m_Folder, UserSettings.FileName);
            const string truncated = "{\"Language\":\"pt-PT\",\"UiScale\":1.2";
            File.WriteAllText(path, truncated);

            UserSettings back = UserSettings.ReadFile(path);

            Assert.That(back.UiScale, Is.EqualTo(new UserSettings().UiScale));
            Assert.That(File.Exists(path + ".bad"), Is.True, "the damaged file is kept aside");
            Assert.That(File.ReadAllText(path + ".bad"), Is.EqualTo(truncated));
        }

        [Test]
        public void AGoodFileIsReadWithoutABadCopy()
        {
            string path = Path.Combine(m_Folder, UserSettings.FileName);
            File.WriteAllText(path, "{\"UiScale\":1.25}");

            UserSettings back = UserSettings.ReadFile(path);

            Assert.That(back.UiScale, Is.EqualTo(1.25f));
            Assert.That(File.Exists(path + ".bad"), Is.False);
        }

        [Test]
        public void AWriteReplacesTheFileAndLeavesNoTemporaryOne()
        {
            string path = Path.Combine(m_Folder, UserSettings.FileName);
            File.WriteAllText(path, "{\"UiScale\":1.5}");

            UserSettings.WriteFile(path, "{\"UiScale\":2}");

            Assert.That(File.ReadAllText(path), Is.EqualTo("{\"UiScale\":2}"));
            Assert.That(File.Exists(path + ".tmp"), Is.False);
        }

        [Test]
        public void AFailedWriteLeavesTheOldFileWhole()
        {
            string path = Path.Combine(m_Folder, UserSettings.FileName);
            File.WriteAllText(path, "{\"UiScale\":1.5}");
            Directory.CreateDirectory(path + ".tmp"); // the temporary file cannot be made

            Assert.That(() => UserSettings.WriteFile(path, "{\"UiScale\":2}"), Throws.Exception);
            Assert.That(File.ReadAllText(path), Is.EqualTo("{\"UiScale\":1.5}"));
        }

        [Test]
        public void AHostileLongPlaceNameIsCut()
        {
            string json = "[{\"display_name\":\"" + new string('x', 5000) + "\",\"lat\":\"38.7\",\"lon\":\"-9.1\"}]";

            List<PlaceSearch.Result> results = PlaceSearch.Parse(json);

            Assert.That(results.Count, Is.EqualTo(1));
            Assert.That(results[0].Name.Length, Is.LessThanOrEqualTo(PlaceSearch.MaxNameLength));
            Assert.That(results[0].Name, Does.EndWith("..."));
        }
    }
}
