using System.IO;
using NUnit.Framework;
using OpenSquare.Presentation.Audio;
using OpenSquare.UI;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>The sound settings of #1933 and #1935.</summary>
    public class AudioSettingsTests
    {
        static UserSettings Read(string json)
        {
            string path = Path.Combine(Application.temporaryCachePath, "audio-settings-test.json");
            File.WriteAllText(path, json);
            try { return UserSettings.ReadFile(path); }
            finally { File.Delete(path); }
        }

        [Test]
        public void AnOldSettingsFileLowersForWarningsAndHasSoundInTheAssetEditor()
        {
            UserSettings old = Read("{\"MasterVolume\": 0.5}");
            Assert.That(old.LowerSoundsForWarnings, Is.True);
            Assert.That(old.AssetEditorSound, Is.True);
        }

        [Test]
        public void BothChoicesAreKept()
        {
            UserSettings read = Read(JsonUtility.ToJson(new UserSettings { LowerSoundsForWarnings = false, AssetEditorSound = false }));
            Assert.That(read.LowerSoundsForWarnings, Is.False);
            Assert.That(read.AssetEditorSound, Is.False);
        }

        [TestCase("Assets/Scenes/AssetEditor.unity", "")]
        [TestCase("Assets/Scenes/MainMenu.unity", UserSettings.AssetEditorScene)]
        public void NoMusicPlayerIsMadeForTheAssetEditor(string firstScene, string openScene)
        {
            int before = Resources.FindObjectsOfTypeAll<MusicPlayer>().Length;
            bool had = MusicPlayer.HasInstance;
            UserSettings.StartMusic(firstScene, openScene);
            Assert.That(Resources.FindObjectsOfTypeAll<MusicPlayer>().Length, Is.EqualTo(before));
            Assert.That(MusicPlayer.HasInstance, Is.EqualTo(had));
        }

        [Test]
        public void AnyOtherSceneMakesTheMusicPlayer()
        {
            bool had = MusicPlayer.HasInstance;
            try
            {
                UserSettings.StartMusic("Assets/Scenes/MainMenu.unity", "MainMenu");
                Assert.That(MusicPlayer.HasInstance, Is.True);
            }
            finally
            {
                if (!had && MusicPlayer.HasInstance) Object.DestroyImmediate(MusicPlayer.Instance.gameObject);
            }
        }
    }
}
