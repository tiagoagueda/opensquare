using System.Collections;
using NUnit.Framework;
using OpenSquare.Presentation.Audio;
using OpenSquare.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace OpenSquare.Tests
{
    /// <summary>The mixer really has the saved volumes once the game runs (#1933). Play mode: an edit-mode test has no start of the game.</summary>
    public class MixerVolumesTests
    {
        float m_Master;

        [SetUp]
        public void Remember() => m_Master = GameAudio.Master;

        [TearDown]
        public void PutBack() => GameAudio.Master = m_Master;

        static float Level(string parameter)
        {
            Assert.That(GameAudio.Mixer.GetFloat(parameter, out float decibels), Is.True, parameter);
            return decibels;
        }

        static IEnumerator Frames()
        {
            for (int i = 0; i < 5; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator TheSavedVolumesAreInForceAfterTheFirstFrames()
        {
            yield return Frames();
            Assert.That(GameAudio.Mixer, Is.Not.Null);
            Assert.That(SoundDucking.Instance, Is.Not.Null, "it makes itself when the game starts");
            UserSettings saved = UserSettings.Current;
            Assert.That(Level("MasterVolume"), Is.EqualTo(AudioMath.LinearToDecibels(saved.MasterVolume)).Within(0.1f));
            Assert.That(Level("EffectsVolume"), Is.EqualTo(AudioMath.LinearToDecibels(saved.EffectsVolume)).Within(0.1f));
            Assert.That(Level("InterfaceVolume"), Is.EqualTo(AudioMath.LinearToDecibels(saved.InterfaceVolume)).Within(0.1f));
            Assert.That(Level("MusicVolume"), Is.EqualTo(AudioMath.LinearToDecibels(saved.MusicVolume)).Within(0.1f));
            Assert.That(Level("WorldVolume"), Is.EqualTo(GameAudio.WorldHeadroom).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator VolumesLostAtTheStartAreSentAgain()
        {
            GameAudio.Master = 0.1f;
            Object.DestroyImmediate(SoundDucking.Instance.gameObject);
            yield return null;
            // What a mixer does that starts after the volumes were set: back to the level in its file.
            GameAudio.Mixer.SetFloat("MasterVolume", 0f);
            SoundDucking.Install();
            yield return Frames();
            Assert.That(Level("MasterVolume"), Is.EqualTo(-20f).Within(0.1f));
        }
    }
}
