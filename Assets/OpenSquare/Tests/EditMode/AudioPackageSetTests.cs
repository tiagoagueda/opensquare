using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Presentation.Audio;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>Sounds and music follow the packages in use (#1935). The choice of packages itself is tested in SoundPackagesTests.</summary>
    public class AudioPackageSetTests
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        int m_Reloads;

        [SetUp]
        public void Listen()
        {
            AudioSystem.Load(Array.Empty<ModPackage>());
            m_Reloads = 0;
            AudioSystem.CatalogChanged += Count;
        }

        [TearDown]
        public void PutBack()
        {
            AudioSystem.CatalogChanged -= Count;
            AudioSystem.Load(Array.Empty<ModPackage>());
        }

        void Count() => m_Reloads++;

        static ModPackage Package(string id, string audioToml, string content = "not really audio", string signature = null)
        {
            var files = new Dictionary<string, string>
            {
                [AudioCatalog.FileName] = audioToml, [AudioCatalog.CreditsName] = "Made for the test.", ["a.ogg"] = content, ["b.ogg"] = content,
            };
            if (signature != null) files[ModSigning.FileName] = signature;
            return ModPackage.FromMemory($"id = \"{id}\"\nversion = \"1.0.0\"\n", files);
        }

        const string Click = "[sounds]\n\"ui.click\" = \"a.ogg\"\n", Music = "[music]\n\"a.ogg\" = \"A\"\n\"b.ogg\" = \"B\"\n";

        [Test]
        public void ASwitchedOffPackageReplacesNoSoundAndAddsNoMusic()
        {
            var installed = new List<ModPackage> { Package("someone.base", Click), Package("someone.off", Click + Music) };
            var errors = new List<string>();
            AudioSystem.Use(SoundPackages.SwitchedOn(installed, new[] { "someone.base" }, null, errors), errors);
            Assert.That(AudioSystem.Catalog.Sounds["ui.click"].From, Is.EqualTo("someone.base"));
            Assert.That(AudioSystem.Catalog.Music, Is.Empty);

            AudioSystem.Use(SoundPackages.SwitchedOn(installed, new[] { "someone.base", "someone.off" }, null, errors), errors);
            Assert.That(AudioSystem.Catalog.Sounds["ui.click"].From, Is.EqualTo("someone.off"));
            Assert.That(AudioSystem.Catalog.Music.Count, Is.EqualTo(2));
        }

        [Test]
        public void ABadlySignedPackageIsNotHeardAndIsReported()
        {
            AudioSystem.Use(new[] { Package("someone.base", Click), Package("someone.changed", Click + Music, signature: "[[broken") });
            Assert.That(AudioSystem.Catalog.Sounds["ui.click"].From, Is.EqualTo("someone.base"));
            Assert.That(AudioSystem.Catalog.Music, Is.Empty);
            Assert.That(AudioSystem.Errors.Single(), Does.Contain("signature is broken"));
        }

        [Test]
        public void TheSameSetTwiceIsReadOnce()
        {
            ModPackage sounds = Package("someone.base", Click), other = ModPackage.FromMemory("id = \"someone.trees\"\nversion = \"1.0.0\"\n");
            Assert.That(AudioSystem.Use(new[] { sounds }), Is.True);
            AudioCatalog catalog = AudioSystem.Catalog;
            Assert.That(AudioSystem.Use(new[] { sounds }), Is.False);
            Assert.That(AudioSystem.Use(new[] { sounds, other }), Is.False, "a package without sounds changes nothing");
            Assert.That(AudioSystem.Catalog, Is.SameAs(catalog));
            Assert.That(m_Reloads, Is.EqualTo(1));
            Assert.That(AudioSystem.Use(new[] { other }), Is.True);
            Assert.That(m_Reloads, Is.EqualTo(2));
        }

        [Test]
        public void AChangedSoundOfTheSameLengthIsNotTheOldCopy()
        {
            string id = "someone.repacked" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string cache = Path.Combine(Application.temporaryCachePath, "Audio", id + "-1.0.0");
            try
            {
                string first = AudioSystem.LocalPath(new SoundFile(Package(id, Click, "one"), "a.ogg"));
                Assert.That(File.ReadAllText(first), Is.EqualTo("one"));
                string second = AudioSystem.LocalPath(new SoundFile(Package(id, Click, "two"), "a.ogg"));
                Assert.That(File.ReadAllText(second), Is.EqualTo("two"));
            }
            finally
            {
                if (Directory.Exists(cache)) Directory.Delete(cache, true);
            }
        }

        [Test]
        public void AReloadKeepsTheTrackUnlessItsPackageIsGone()
        {
            ModPackage music = Package("someone.music", Music);
            var host = new GameObject("music test") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                AudioSystem.Use(new[] { music });
                var player = host.AddComponent<MusicPlayer>(); // outside play mode it stays asleep: the test drives it
                FieldInfo current = typeof(MusicPlayer).GetField("m_Current", Private), loading = typeof(MusicPlayer).GetField("m_Loading", Private);
                FieldInfo skipping = typeof(MusicPlayer).GetField("m_Skipping", Private);
                player.Rescan();
                current.SetValue(player, player.Tracks.Single(t => t.Key == "someone.music:b.ogg"));
                loading.SetValue(player, true); // as while its file is read

                AudioSystem.Use(new[] { Package("someone.first", "[music]\n\"a.ogg\" = \"Other\"\n"), Package("someone.music", Music + "[gain]\n\"b.ogg\" = 0.5\n") });
                player.Rescan();
                Assert.That(player.Current?.Key, Is.EqualTo("someone.music:b.ogg"));
                Assert.That(player.Tracks, Does.Contain(player.Current), "the entry of the new list");
                Assert.That(player.Current.Gain, Is.EqualTo(0.5f));
                Assert.That(skipping.GetValue(player), Is.False, "it goes on");

                AudioSystem.Use(Array.Empty<ModPackage>());
                player.Rescan();
                Assert.That(player.Current, Is.Null);
                Assert.That(skipping.GetValue(player), Is.True, "on to the next track");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
