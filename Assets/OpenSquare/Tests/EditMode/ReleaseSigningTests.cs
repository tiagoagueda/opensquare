using System;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Updates;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The signatures of the game's own releases (issue #2050): which text
    /// they cover, that only a key the game holds counts, and that the key
    /// in the game is the maintainer's (a line made with it, below).
    /// </summary>
    public class ReleaseSigningTests
    {
        const string Version = "0.2.0";
        static readonly string s_Digest = new string('a', 64);
        static readonly Lazy<ModSigningKey> s_Key = new Lazy<ModSigningKey>(() => ModSigningKey.Generate("Test", 2048));
        static readonly Lazy<ModSigningKey> s_Other = new Lazy<ModSigningKey>(() => ModSigningKey.Generate("Other", 2048));

        /// <summary>Made with the release key, for no release: version 0.0.0-fixture, windows-x64, a SHA-256 of zeros. test_release_publish.py reads it here.</summary>
        public const string FixtureLine = "40d5984126e72a9f00d853983ca59815c7ba2d2e2cc8bab443882897c9a62204 fpsGAQUkGwY1qR6M/5R3bG+e7OTgNVdEbck00o1fxfuiwVUlpVaoXBiltSQsUH2mqDyTC7q8on1B2hA96TwX7ycaot88C8iLTOtIVa7JJJv0TQExjm9fBFaDtrdntKvJQGxtEA2XdhOvHMCMvn7Q5b0lvc+6uAFb7mFCsEup8sZFkG1yYYcEPP7dfvliJ2e0LpbaA8VUsEi3Co7FgrVs1qeLX86+6RlOWDcrJqXBrRYQJoZ2qIYwwiC3E7BnYue7jChtGCc+KilG0YVQmweLcBMhbWbnHidtx+M2dTHInfuDslN8/LMJTjG6UrT6XckAiDHZWei1gHos76auSUvZzaFjf/gd538z9UVFMDQJLOsmRwcXjdhsFOUhIB1vMfzYC2zEFR8poQbOZRLNWAj2dZqeuH1l4AXQiybRgVlENFeN2KwupxpjtIbjd4Bpb3WEba+6aPVjDuNNvlXShZT8opriW3orkJAxcOkn9XMNciGpPNqtZ+3kF9anjtkba6ol";

        static string[] Keys(params ModSigningKey[] keys) => Array.ConvertAll(keys, k => k.PublicKey.Text);

        static bool Good(string file, string[] keys, out string why, string version = Version, PlayerPlatform platform = PlayerPlatform.WindowsX64, string digest = null) =>
            ReleaseSigning.Verify(file, version, platform, digest ?? s_Digest, keys, out why);

        [Test]
        public void TheKeyInTheGameIsTheMaintainers()
        {
            string zeros = new string('0', 64);
            Assert.That(ReleaseSigning.Verify(FixtureLine + "\n", "0.0.0-fixture", PlayerPlatform.WindowsX64, zeros, ReleaseSigning.Keys, out string why), Is.True, why);
            Assert.That(ReleaseSigning.Verify(FixtureLine + "\n", "0.0.0-fixture", PlayerPlatform.LinuxX64, zeros, ReleaseSigning.Keys, out _), Is.False);
            foreach (string text in ReleaseSigning.Keys)
            {
                Assert.That(ModPublicKey.TryParse(text, out ModPublicKey key, out string error), Is.True, error);
                Assert.That(key.Text, Is.EqualTo(text), "as release_publish.py reads it");
                Assert.That(key.Bits, Is.GreaterThanOrEqualTo(3072));
                Assert.That(ModTrust.GameKeys, Does.Not.Contain(key.Fingerprint), "a release key signs no packages");
            }
        }

        [Test]
        public void TheSignedTextIsTheOneTheScriptsWrite() =>
            Assert.That(ReleaseSigning.SignedText("0.1.0-rc.1", PlayerPlatform.LinuxX64, s_Digest),
                Is.EqualTo("OpenSquare release 1\nversion=0.1.0-rc.1\nplatform=linux-x64\nsha256=" + s_Digest + "\n"));

        [Test]
        public void ASignatureFitsItsVersionSystemAndFileOnly()
        {
            string file = ReleaseSigning.Sign(s_Key.Value, Version, PlayerPlatform.WindowsX64, s_Digest);
            string[] keys = Keys(s_Key.Value);
            Assert.That(Good(file, keys, out string why), Is.True, why);
            Assert.That(why, Is.Null);
            Assert.That(Good(file, keys, out why, version: "0.2.1"), Is.False, "another version");
            Assert.That(why, Does.Contain("does not fit"));
            Assert.That(Good(file, keys, out _, version: "0.2.0-rc.1"), Is.False, "its candidate");
            Assert.That(Good(file, keys, out _, platform: PlayerPlatform.LinuxX64), Is.False, "another system");
            Assert.That(Good(file, keys, out _, digest: new string('b', 64)), Is.False, "another file");
        }

        [Test]
        public void OnlyAKeyTheGameHoldsCounts()
        {
            string own = ReleaseSigning.Sign(s_Key.Value, Version, PlayerPlatform.WindowsX64, s_Digest);
            string other = ReleaseSigning.Sign(s_Other.Value, Version, PlayerPlatform.WindowsX64, s_Digest);
            Assert.That(Good(other, Keys(s_Key.Value), out string why), Is.False);
            Assert.That(why, Does.Contain("not signed with a key"));
            Assert.That(Good(own, new string[0], out _), Is.False, "no keys, no upgrade");

            // While a key is replaced, releases carry both lines: the old game and the new one each find theirs.
            Assert.That(Good(own + other, Keys(s_Key.Value), out why), Is.True, why);
            Assert.That(Good(own + other, Keys(s_Other.Value), out why), Is.True, why);

            // Another's signature under a known key's fingerprint.
            string forged = s_Key.Value.PublicKey.Fingerprint + other.Substring(64);
            Assert.That(Good(forged, Keys(s_Key.Value), out _), Is.False);
            Assert.That(Good(own + forged, Keys(s_Key.Value), out _), Is.False, "a good line does not excuse a bad one");
        }

        [Test]
        public void AMissingOrDamagedFileIsRefused()
        {
            string file = ReleaseSigning.Sign(s_Key.Value, Version, PlayerPlatform.WindowsX64, s_Digest);
            string[] keys = Keys(s_Key.Value);
            foreach (string bad in new[] { null, string.Empty, "\n", "<html>not found</html>", file.Substring(0, 80), file.Replace(" ", "  "), "x" + file, file + "more\n", new string('a', (int)ReleaseSigning.MaxBytes + 1) })
            {
                Assert.That(Good(bad, keys, out string why), Is.False, bad);
                Assert.That(why, Is.Not.Empty);
            }

            Assert.That(Good(file.Replace("\n", "\r\n"), keys, out _), Is.True, "Windows line ends");
        }

        [Test]
        public void ADamagedKeyIsNotRepeatedInTheMessage()
        {
            foreach (string name in new[] { "d", "p", "q", "dp", "dq", "qi" })
            {
                string text = s_Key.Value.ToFileText();
                string start = "\n" + name + " = \"";
                int at = text.IndexOf(start, StringComparison.Ordinal);
                Assert.That(at, Is.GreaterThan(0), name);
                string value = text.Substring(at + start.Length, 40);
                var e = Assert.Throws<ModException>(() => ModSigningKey.Parse(text.Remove(at + start.Length - 1, 1)), name);
                Assert.That(e.ToString(), Does.Not.Contain(value.Substring(0, 12)), name);
                Assert.That(e.Message, Does.Contain("cannot be read"));
            }
        }

        [Test]
        public void OnlyAReleasesValuesAreSigned()
        {
            Assert.Throws<ModException>(() => ReleaseSigning.Sign(s_Key.Value, "v0.2.0", PlayerPlatform.WindowsX64, s_Digest), "the tag's v");
            Assert.Throws<ModException>(() => ReleaseSigning.Sign(s_Key.Value, "0.2.0\nplatform=linux-x64", PlayerPlatform.WindowsX64, s_Digest));
            Assert.Throws<ModException>(() => ReleaseSigning.Sign(s_Key.Value, Version, PlayerPlatform.None, s_Digest));
            Assert.Throws<ModException>(() => ReleaseSigning.Sign(s_Key.Value, Version, PlayerPlatform.WindowsX64, s_Digest.ToUpperInvariant()));
        }
    }
}
