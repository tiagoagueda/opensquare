using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    public class SoundPackagesTests
    {
        string m_Folder;

        [SetUp]
        public void MakeFolder()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "os-sound-packages-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
        }

        [TearDown]
        public void RemoveFolder() => Directory.Delete(m_Folder, true);

        static ModPackage Package(string id, string more = "", Dictionary<string, string> files = null) =>
            ModPackage.FromMemory($"id = \"{id}\"\nversion = \"1.0.0\"\n{more}", files);

        static string[] Ids(IEnumerable<ModPackage> packages) => packages.Select(p => p.Id).ToArray();

        string FolderPackage(string id, string sound)
        {
            string folder = Path.Combine(m_Folder, id);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, ModManifest.FileName), $"id = \"{id}\"\nversion = \"1.0.0\"\n");
            File.WriteAllText(Path.Combine(folder, "a.ogg"), sound);
            return folder;
        }

        [Test]
        public void OnlyPackagesSwitchedOnAreHeard()
        {
            var installed = new List<ModPackage> { Package("someone.on"), Package("someone.off") };
            var errors = new List<string>();
            Assert.That(Ids(SoundPackages.SwitchedOn(installed, new[] { "someone.on", "someone.gone" }, null, errors)), Is.EqualTo(new[] { "someone.on" }));
            Assert.That(Ids(SoundPackages.SwitchedOn(installed, null, null, errors)), Is.Empty);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [Test]
        public void TheChosenWinnerLoadsLast()
        {
            var installed = new List<ModPackage> { Package("someone.a"), Package("someone.b") };
            string[] on = { "someone.a", "someone.b" };
            Assert.That(Ids(SoundPackages.SwitchedOn(installed, on, null, new List<string>())), Is.EqualTo(new[] { "someone.a", "someone.b" }));
            Assert.That(Ids(SoundPackages.SwitchedOn(installed, on, new[] { "someone.a" }, new List<string>())), Is.EqualTo(new[] { "someone.b", "someone.a" }));
        }

        [Test]
        public void ABadlySignedPackageIsLeftOutAndReported()
        {
            var installed = new List<ModPackage>
            {
                Package("someone.changed", files: new Dictionary<string, string> { [ModSigning.FileName] = "[[broken" }),
                Package("someone.plain"),
            };
            var errors = new List<string>();
            Assert.That(Ids(SoundPackages.SwitchedOn(installed, new[] { "someone.changed", "someone.plain" }, null, errors)), Is.EqualTo(new[] { "someone.plain" }));
            Assert.That(errors.Single(), Does.Contain("signature is broken"));
        }

        [Test]
        public void ASetThatCannotBeLoadedLeavesTheGamesOwnSounds()
        {
            var installed = new List<ModPackage> { Package("someone.needy", "[dependencies]\n\"someone.missing\" = \"*\"\n") };
            var errors = new List<string>();
            Assert.That(SoundPackages.SwitchedOn(installed, new[] { "someone.needy" }, null, errors), Is.Empty);
            Assert.That(errors, Is.Not.Empty);
        }

        [Test]
        public void TheFingerprintFollowsTheFilesAndTheirOrder()
        {
            string one = FolderPackage("someone.one", "first"), two = FolderPackage("someone.two", "first");
            using ModPackage a = ModPackage.Open(one), again = ModPackage.Open(one), b = ModPackage.Open(two);
            string Of(params ModPackage[] packages) => SoundPackages.Fingerprint(packages.Select(p => (p, "a.ogg")));

            string before = Of(a, b);
            Assert.That(Of(again, b), Is.EqualTo(before), "opened again, nothing changed");
            Assert.That(Of(b, a), Is.Not.EqualTo(before));
            Assert.That(Of(a), Is.Not.EqualTo(before));

            string file = Path.Combine(one, "a.ogg");
            DateTime written = File.GetLastWriteTimeUtc(file);
            File.WriteAllText(file, "other"); // the same length
            File.SetLastWriteTimeUtc(file, written.AddSeconds(5));
            Assert.That(Of(a, b), Is.Not.EqualTo(before));
        }

        [Test]
        public void PackagesInMemoryAreToldApart()
        {
            ModPackage a = Package("someone.a"), b = Package("someone.a");
            Assert.That(SoundPackages.Stamp(a, "a.ogg"), Is.EqualTo(SoundPackages.Stamp(a, "b.ogg")));
            Assert.That(SoundPackages.Stamp(a, "a.ogg"), Is.Not.EqualTo(SoundPackages.Stamp(b, "a.ogg")));
        }

        [Test]
        public void TheMenusSetInTheMenuAndTheCitysInACity()
        {
            Assert.That(SoundPackages.SetFor(true, false, false), Is.EqualTo(SoundSet.Menu));
            Assert.That(SoundPackages.SetFor(true, true, true), Is.EqualTo(SoundSet.Menu), "the last city is still loaded");
            Assert.That(SoundPackages.SetFor(false, false, false), Is.EqualTo(SoundSet.Menu), "no city yet");
            Assert.That(SoundPackages.SetFor(false, true, false), Is.EqualTo(SoundSet.City));
            Assert.That(SoundPackages.SetFor(false, true, true), Is.EqualTo(SoundSet.CityFromDisk));
        }

        [Test]
        public void ARunningGamesPackagesAreRenewedFromTheSamePlaceOnly()
        {
            string one = FolderPackage("someone.one", "x"), two = FolderPackage("someone.two", "x");
            using ModPackage loaded = ModPackage.Open(one), fresh = ModPackage.Open(one), gone = ModPackage.Open(two), other = Package("someone.two");
            List<ModPackage> renewed = SoundPackages.Renewed(new[] { loaded, gone }, new[] { other, fresh });
            Assert.That(renewed[0], Is.SameAs(fresh));
            Assert.That(renewed[1], Is.SameAs(gone));
        }

        [Test]
        public void AChangedSoundOfTheSameLengthReplacesTheOldCopy()
        {
            string path = Path.Combine(m_Folder, "cache", "a.ogg");
            Assert.That(SoundFileCache.Put(path, new byte[] { 1, 2, 3 }), Is.EqualTo(path));
            Assert.That(SoundFileCache.Put(path, new byte[] { 3, 2, 1 }), Is.EqualTo(path));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(new byte[] { 3, 2, 1 }));
        }

        [Test]
        public void AnOldCopyStillInUseIsLeftAlone()
        {
            string path = Path.Combine(m_Folder, "a.ogg");
            SoundFileCache.Put(path, new byte[] { 1, 2, 3 });
            string beside;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                beside = SoundFileCache.Put(path, new byte[] { 3, 2, 1 });
                Assert.That(beside, Is.Not.EqualTo(path));
                Assert.That(Path.GetExtension(beside), Is.EqualTo(".ogg"), "its ending says how to read it");
                Assert.That(SoundFileCache.Put(path, new byte[] { 3, 2, 1 }), Is.EqualTo(beside));
            }

            Assert.That(File.ReadAllBytes(beside), Is.EqualTo(new byte[] { 3, 2, 1 }));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(new byte[] { 1, 2, 3 }));
        }
    }
}
