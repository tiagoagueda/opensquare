using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Updates;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The self-upgrade (issue #869) fed hostile downloads: a wrong SHA-256,
    /// notes and checksum file that disagree, a download cut short, archives
    /// whose names leave their folder or name devices, links and special
    /// entries in a tar, damaged headers. Each must be refused with nothing
    /// left behind and nothing written outside the work folder. Also which
    /// copies may upgrade themselves, the pending marker, what a start does,
    /// and the helper's launch. A scripted web serves the files: no test
    /// reaches a real server, and nothing downloaded is ever run.
    /// </summary>
    public class SelfUpgradeTests
    {
        const string Version = "0.2.0";
        static readonly string Zip = ReleaseFiles.ArchiveName(Version, PlayerPlatform.WindowsX64);
        static readonly string Tar = ReleaseFiles.ArchiveName(Version, PlayerPlatform.LinuxX64);
        static readonly string Sums = ReleaseFiles.SumsName(Version);

        string m_Root;
        string m_Install;

        [SetUp]
        public void SetUp()
        {
            m_Root = Path.Combine(Path.GetTempPath(), "opensquare-upgrade-" + Guid.NewGuid().ToString("N"));
            m_Install = Path.Combine(m_Root, "game");
            Directory.CreateDirectory(Path.Combine(m_Install, "OpenSquare_Data"));
            File.WriteAllText(Path.Combine(m_Install, "OpenSquare.exe"), "the old player");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Root)) Directory.Delete(m_Root, true);
        }

        string Stage => SelfUpgrade.StageOf(m_Install);

        // ---------- archives made here ----------

        static byte[] MakeZip(params (string name, string text)[] entries)
        {
            using var memory = new MemoryStream();
            using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
            {
                foreach (var (name, text) in entries)
                {
                    ZipArchiveEntry entry = zip.CreateEntry(name);
                    if (text == null) continue;
                    using Stream s = entry.Open();
                    byte[] bytes = Encoding.UTF8.GetBytes(text);
                    s.Write(bytes, 0, bytes.Length);
                }
            }

            return memory.ToArray();
        }

        static byte[] GoodZip() => MakeZip(("OpenSquare.exe", "the new player"), ("OpenSquare_Data/", null), ("OpenSquare_Data/data.unity3d", "data"), ("UnityPlayer.dll", "dll"));

        /// <summary>One tar entry: a 512-byte header (GNU magic unless <paramref name="ustar"/>), the data and its padding.</summary>
        static void TarEntry(Stream to, string name, char type, byte[] data, int mode = 420, string link = "", bool ustar = false, string prefix = null, bool badChecksum = false)
        {
            var h = new byte[512];
            Put(h, 0, name, 100);
            Put(h, 100, Convert.ToString(mode, 8).PadLeft(7, '0'), 8);
            Put(h, 108, "0000000", 8);
            Put(h, 116, "0000000", 8);
            Put(h, 124, Convert.ToString(data.Length, 8).PadLeft(11, '0'), 12);
            Put(h, 136, "00000000000", 12);
            h[156] = (byte)type;
            Put(h, 157, link, 100);
            if (ustar)
            {
                Put(h, 257, "ustar", 6);
                h[263] = (byte)'0';
                h[264] = (byte)'0';
                if (prefix != null) Put(h, 345, prefix, 155);
            }
            else
            {
                Put(h, 257, "ustar  ", 8);
            }

            for (int i = 148; i < 156; i++) h[i] = (byte)' ';
            long sum = 0;
            foreach (byte b in h) sum += b;
            if (badChecksum) sum++;
            Put(h, 148, Convert.ToString(sum, 8).PadLeft(6, '0'), 7);
            h[154] = 0;
            h[155] = (byte)' ';
            to.Write(h, 0, 512);
            to.Write(data, 0, data.Length);
            int pad = (512 - data.Length % 512) % 512;
            to.Write(new byte[pad], 0, pad);
        }

        static void Put(byte[] h, int offset, string text, int length)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Array.Copy(bytes, 0, h, offset, Math.Min(bytes.Length, length));
        }

        static void TarEnd(Stream to) => to.Write(new byte[1024], 0, 1024);

        static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

        const string Top = "OpenSquare-" + Version;

        static byte[] GoodTar(bool end = true)
        {
            using var memory = new MemoryStream();
            TarEntry(memory, Top + "/", '5', new byte[0], 493);
            TarEntry(memory, Top + "/OpenSquare.x86_64", '0', B("the new player"), 493);
            TarEntry(memory, Top + "/OpenSquare_Data/", '5', new byte[0], 493);
            TarEntry(memory, Top + "/OpenSquare_Data/data.unity3d", '0', B("data"));
            if (end) TarEnd(memory);
            return memory.ToArray();
        }

        static byte[] Gzip(byte[] data)
        {
            using var memory = new MemoryStream();
            using (var gz = new GZipStream(memory, CompressionMode.Compress, true)) gz.Write(data, 0, data.Length);
            return memory.ToArray();
        }

        static string Sha(byte[] data)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", string.Empty).ToLowerInvariant();
        }

        // ---------- the download ----------

        static readonly Lazy<ModSigningKey> s_Key = new Lazy<ModSigningKey>(() => ModSigningKey.Generate("Test", 2048));

        static PlayerPlatform PlatformOf(string archiveName) => archiveName == Tar ? PlayerPlatform.LinuxX64 : PlayerPlatform.WindowsX64;

        static string SignatureUrl(string archiveName) =>
            ReleaseFiles.Url(ReleaseFiles.DefaultDownloads, ReleaseVersion.Parse(Version), ReleaseSigning.SignatureName(archiveName));

        /// <summary>The upgrade as the game runs it, with the tests' key in place of the game's.</summary>
        static SelfUpgrade.Pending Prepare(IHttpTransport web, ReleaseInfo release, string downloads, PlayerPlatform platform, string install, CancellationToken cancel,
            Action<string> downloading = null, Action<string> markExecutable = null) =>
            SelfUpgrade.Prepare(web, release, downloads, platform, install, cancel, downloading, markExecutable, new[] { s_Key.Value.PublicKey.Text });

        UpdateCheckTests.ScriptedWeb Serve(string archiveName, byte[] archive, out ReleaseInfo release, string sumsDigest = null, string notesDigest = null, byte[] served = null)
        {
            string digest = Sha(archive);
            var web = new UpdateCheckTests.ScriptedWeb();
            ReleaseVersion v = ReleaseVersion.Parse(Version);
            web.Files[ReleaseFiles.Url(ReleaseFiles.DefaultDownloads, v, Sums)] = B((sumsDigest ?? digest) + "  " + archiveName + "\n");
            web.Files[ReleaseFiles.Url(ReleaseFiles.DefaultDownloads, v, archiveName)] = served ?? archive;
            web.Files[SignatureUrl(archiveName)] = B(ReleaseSigning.Sign(s_Key.Value, Version, PlatformOf(archiveName), sumsDigest ?? digest));
            release = new ReleaseInfo { Version = v };
            release.NoteDigests[archiveName] = notesDigest ?? digest;
            return web;
        }

        void AssertNothingLeft()
        {
            Assert.That(Directory.Exists(Stage), Is.False, "no work folder is left");
            Assert.That(File.ReadAllText(Path.Combine(m_Install, "OpenSquare.exe")), Is.EqualTo("the old player"), "the game is untouched");
            Assert.That(Directory.GetFileSystemEntries(m_Root), Is.EqualTo(new[] { m_Install }), "nothing beside the game");
            Assert.That(File.Exists(Path.Combine(m_Install, "evil.txt")), Is.False);
        }

        [Test]
        public void AGoodWindowsPlayerIsCheckedUnpackedAndMadePending()
        {
            byte[] zip = GoodZip(); // once: each build stamps its entries with the time, so a second one can differ
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, zip, out ReleaseInfo release);
            string seen = null;
            SelfUpgrade.Pending pending = Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None, path => seen = path);
            Assert.That(pending.Version, Is.EqualTo(Version));
            Assert.That(pending.Sha256, Is.EqualTo(Sha(zip)));
            Assert.That(seen, Does.EndWith(Zip));
            Assert.That(File.ReadAllText(Path.Combine(Stage, "new", "OpenSquare.exe")), Is.EqualTo("the new player"));
            Assert.That(File.Exists(Path.Combine(Stage, "new", "OpenSquare_Data", "data.unity3d")), Is.True);
            Assert.That(Directory.Exists(Path.Combine(Stage, "download")), Is.False, "the archive is let go once unpacked");
            Assert.That(SelfUpgrade.ReadPending(m_Install).Version, Is.EqualTo(Version));
            Assert.That(File.ReadAllText(Path.Combine(m_Install, "OpenSquare.exe")), Is.EqualTo("the old player"), "nothing is replaced while the game runs");
            Assert.That(web.Asked[0], Does.EndWith(Sums), "the checksum file first, so a bad one costs no download");
            Assert.That(web.Asked[1], Does.EndWith(Zip + ".sig"), "then the signature, for the same reason");
            Assert.That(web.Posts, Is.EqualTo(0));
        }

        [Test]
        public void APlayerWithoutAGoodSignatureIsRefusedBeforeTheDownload()
        {
            byte[] zip = GoodZip();
            string url = SignatureUrl(Zip);
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, zip, out ReleaseInfo release);
            byte[] good = web.Files[url];
            void Refused(string because)
            {
                web.Asked.Clear();
                Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None), because);
                Assert.That(web.Asked, Has.None.EndsWith(Zip), because + ": the archive was never asked for");
                AssertNothingLeft();
            }

            web.Files.Remove(url);
            Refused("no signature");
            web.Files[url] = B(ReleaseSigning.Sign(ModSigningKey.Generate("Other", 2048), Version, PlayerPlatform.WindowsX64, Sha(zip)));
            Refused("another's key");
            web.Files[url] = B(ReleaseSigning.Sign(s_Key.Value, "0.1.0", PlayerPlatform.WindowsX64, Sha(zip)));
            Refused("an older version's");
            web.Files[url] = B(ReleaseSigning.Sign(s_Key.Value, Version, PlayerPlatform.LinuxX64, Sha(zip)));
            Refused("another system's");

            // Both servers in one hand: the notes and the checksum file agree on another player, and only the signature tells.
            byte[] evil = MakeZip(("OpenSquare.exe", "another player"), ("OpenSquare_Data/a", "a"));
            web = Serve(Zip, evil, out release);
            web.Files[url] = good;
            Refused("a changed player");

            // The game's own key is the one asked for when no other is given.
            web = Serve(Zip, zip, out release);
            Assert.Throws<UpgradeRefused>(() => SelfUpgrade.Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None));
            AssertNothingLeft();
        }

        [Test]
        public void AGoodLinuxPlayerIsUnpackedFromItsFolderWithItsExecutableMarked()
        {
            byte[] tgz = Gzip(GoodTar());
            UpdateCheckTests.ScriptedWeb web = Serve(Tar, tgz, out ReleaseInfo release);
            var executables = new List<string>();
            Prepare(web, release, null, PlayerPlatform.LinuxX64, m_Install, CancellationToken.None, null, executables.Add);
            Assert.That(File.ReadAllText(Path.Combine(Stage, "new", "OpenSquare.x86_64")), Is.EqualTo("the new player"));
            Assert.That(executables.Count, Is.EqualTo(1));
            Assert.That(executables[0], Does.EndWith("OpenSquare.x86_64"));
        }

        [Test]
        public void AWrongSha256IsRefused()
        {
            string wrong = new string('0', 64);
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, GoodZip(), out ReleaseInfo release, wrong, wrong);
            var e = Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None));
            Assert.That(e.Message, Does.Contain("does not match"));
            AssertNothingLeft();
        }

        [Test]
        public void NotesAndChecksumFileThatDisagreeAreRefusedBeforeTheDownload()
        {
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, GoodZip(), out ReleaseInfo release, null, new string('f', 64));
            var e = Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None));
            Assert.That(e.Message, Does.Contain("different"));
            Assert.That(web.Asked.Count, Is.EqualTo(1), "the archive was never asked for");
            AssertNothingLeft();

            release.NoteDigests.Clear();
            Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None), "notes without the value");
            AssertNothingLeft();
        }

        [Test]
        public void ADownloadCutShortIsRefused()
        {
            byte[] zip = GoodZip();
            var cut = new byte[zip.Length / 2];
            Array.Copy(zip, cut, cut.Length);
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, zip, out ReleaseInfo release, served: cut);
            Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None));
            AssertNothingLeft();
        }

        [Test]
        public void ADamagedChecksumFileOrAMissingOneIsRefused()
        {
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, GoodZip(), out ReleaseInfo release);
            web.Files[ReleaseFiles.Url(ReleaseFiles.DefaultDownloads, release.Version, Sums)] = B("<html>not found</html>");
            Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None));
            AssertNothingLeft();
            web.Files.Remove(ReleaseFiles.Url(ReleaseFiles.DefaultDownloads, release.Version, Sums));
            Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None),
                "unreachable");
            AssertNothingLeft();
        }

        [Test]
        public void ADownloadTooLargeIsRefused()
        {
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, GoodZip(), out ReleaseInfo release);
            web.TooLarge = true;
            Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None));
            AssertNothingLeft();
        }

        [Test]
        public void ACancelledDownloadLeavesNothing()
        {
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, GoodZip(), out ReleaseInfo release);
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            Assert.Throws<OperationCanceledException>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, cancel.Token));
            AssertNothingLeft();
        }

        // ---------- hostile zips, with a right SHA-256: the archive itself must still be refused ----------

        static readonly string[][] s_HostileZipNames =
        {
            new[] { "../evil.txt" },
            new[] { "..\\evil.txt" },
            new[] { "OpenSquare_Data/../../evil.txt" },
            new[] { "/evil.txt" },
            new[] { "C:/evil.txt" },
            new[] { "C:evil.txt" },
            new[] { "OpenSquare.exe:stream" },
            new[] { "NUL.txt" },
            new[] { "OpenSquare_Data/com1" },
            new[] { "trailing." },
            new[] { "trailing " },
            new[] { "a\u0001b" },
            new[] { "OPENSQ~1/pending.txt" },
            new[] { "OpenSquare-upgrade/pending.txt" },
            new[] { "Same.txt", "same.TXT" },
            new[] { "OpenSquare.exe", "OpenSquare.exe" },
        };

        [Test]
        public void HostileZipsAreRefused([ValueSource(nameof(s_HostileZipNames))] string[] names)
        {
            var entries = new List<(string, string)> { ("OpenSquare.exe", "the new player"), ("OpenSquare_Data/a", "a") };
            foreach (string n in names) entries.Add((n, "evil"));
            if (names[0] == "OpenSquare.exe") entries.RemoveAt(0);
            byte[] zip = MakeZip(entries.ToArray());
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, zip, out ReleaseInfo release);
            Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None), string.Join(", ", names));
            AssertNothingLeft();
        }

        [Test]
        public void AZipWithoutAPlayerIsRefused()
        {
            byte[] zip = MakeZip(("readme.txt", "hello"));
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, zip, out ReleaseInfo release);
            var e = Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None));
            Assert.That(e.Message, Does.Contain("OpenSquare.exe"));
            AssertNothingLeft();
        }

        [Test]
        public void SafeNamesAreKeptAsTheyAre()
        {
            Assert.That(PlayerArchive.SafeRelative("OpenSquare_Data/Managed/a.dll", null), Is.EqualTo("OpenSquare_Data/Managed/a.dll"));
            Assert.That(PlayerArchive.SafeRelative("OpenSquare_Data\\Managed\\a.dll", null), Is.EqualTo("OpenSquare_Data/Managed/a.dll"));
            Assert.That(PlayerArchive.SafeRelative("./x/y", null), Is.EqualTo("x/y"));
            Assert.That(PlayerArchive.SafeRelative("Top/x", "Top"), Is.EqualTo("x"));
            Assert.That(PlayerArchive.SafeRelative("Top/", "Top"), Is.Null, "the archive's own folder");
            Assert.That(PlayerArchive.SafeRelative("v1.2.3.dll", null), Is.EqualTo("v1.2.3.dll"));
            Assert.Throws<UpgradeRefused>(() => PlayerArchive.SafeRelative("Other/x", "Top"));
            Assert.Throws<UpgradeRefused>(() => PlayerArchive.SafeRelative("Top/../x", "Top"));
            Assert.Throws<UpgradeRefused>(() => PlayerArchive.SafeRelative("x//y", null));
            Assert.Throws<UpgradeRefused>(() => PlayerArchive.SafeRelative(new string('a', PlayerArchive.MaxNameLength + 1), null));
        }

        // ---------- hostile tars ----------

        string Unpack(byte[] tar, List<string> executables = null)
        {
            string to = Path.Combine(m_Root, "unpacked");
            using var stream = new MemoryStream(tar);
            PlayerArchive.ExtractTarStream(stream, to, Top, CancellationToken.None, executables == null ? null : (Action<string>)executables.Add);
            return to;
        }

        void AssertRefusedTar(byte[] tar, string because)
        {
            Assert.Throws<UpgradeRefused>(() => Unpack(tar), because);
            Assert.That(Directory.Exists(Path.Combine(m_Root, "unpacked")), Is.False, because + ": nothing left");
            Assert.That(File.Exists(Path.Combine(m_Root, "evil.txt")), Is.False, because + ": nothing outside");
        }

        static byte[] TarWith(Action<Stream> evil, bool end = true)
        {
            using var memory = new MemoryStream();
            TarEntry(memory, Top + "/OpenSquare.x86_64", '0', B("the new player"), 493);
            evil(memory);
            if (end) TarEnd(memory);
            return memory.ToArray();
        }

        [Test]
        public void AGoodTarIsUnpacked()
        {
            var executables = new List<string>();
            string to = Unpack(GoodTar(), executables);
            Assert.That(File.ReadAllText(Path.Combine(to, "OpenSquare.x86_64")), Is.EqualTo("the new player"));
            Assert.That(File.ReadAllText(Path.Combine(to, "OpenSquare_Data", "data.unity3d")), Is.EqualTo("data"));
            Assert.That(executables.Count, Is.EqualTo(1), "only the executable has an x bit");
        }

        [Test]
        public void LongNamesAndUstarPrefixesAreRead()
        {
            // Over the 100 bytes a ustar name holds, yet short enough that the whole path stays
            // under Windows' 260 characters in a temp folder.
            string longName = Top + "/OpenSquare_Data/" + new string('n', 100) + ".bin";
            byte[] tar = TarWith(s =>
            {
                TarEntry(s, "././@LongLink", 'L', B(longName + "\0"));
                TarEntry(s, longName.Substring(0, 99), '0', B("long"));
                TarEntry(s, "b.bin", '0', B("prefixed"), ustar: true, prefix: Top + "/OpenSquare_Data");
                TarEntry(s, "PaxHeader", 'x', B(Pax("path", Top + "/OpenSquare_Data/pax.bin")));
                TarEntry(s, "ignored-name", '0', B("pax"));
            });
            string to = Unpack(tar);
            Assert.That(File.ReadAllText(Path.Combine(to, "OpenSquare_Data", new string('n', 100) + ".bin")), Is.EqualTo("long"));
            Assert.That(File.ReadAllText(Path.Combine(to, "OpenSquare_Data", "b.bin")), Is.EqualTo("prefixed"));
            Assert.That(File.ReadAllText(Path.Combine(to, "OpenSquare_Data", "pax.bin")), Is.EqualTo("pax"));
        }

        /// <summary>One pax record: its length counts itself.</summary>
        static string Pax(string key, string value)
        {
            string body = " " + key + "=" + value + "\n";
            int length = body.Length + 1;
            while ((length.ToString() + body).Length != length) length++;
            return length + body;
        }

        [Test]
        public void TarLinksAndSpecialEntriesAreRefused()
        {
            AssertRefusedTar(TarWith(s => TarEntry(s, Top + "/link", '2', new byte[0], link: "/etc/passwd")), "a symbolic link");
            AssertRefusedTar(TarWith(s => TarEntry(s, Top + "/hard", '1', new byte[0], link: Top + "/OpenSquare.x86_64")), "a hard link");
            AssertRefusedTar(TarWith(s => TarEntry(s, Top + "/dev", '3', new byte[0])), "a device");
            AssertRefusedTar(TarWith(s => TarEntry(s, Top + "/fifo", '6', new byte[0])), "a fifo");
            AssertRefusedTar(TarWith(s => TarEntry(s, "PaxHeader", 'x', B(Pax("linkpath", "/etc/passwd")))), "a pax link");
        }

        [Test]
        public void TarNamesThatLeaveTheFolderAreRefused()
        {
            AssertRefusedTar(TarWith(s => TarEntry(s, Top + "/../evil.txt", '0', B("evil"))), "..");
            AssertRefusedTar(TarWith(s => TarEntry(s, "/tmp/evil.txt", '0', B("evil"))), "rooted");
            AssertRefusedTar(TarWith(s => TarEntry(s, "evil.txt", '0', B("evil"))), "outside the archive's folder");
            AssertRefusedTar(TarWith(s =>
            {
                TarEntry(s, "././@LongLink", 'L', B(Top + "/../../evil.txt\0"));
                TarEntry(s, "harmless", '0', B("evil"));
            }), "a GNU long name");
            AssertRefusedTar(TarWith(s =>
            {
                TarEntry(s, "PaxHeader", 'x', B(Pax("path", Top + "/../evil.txt")));
                TarEntry(s, Top + "/harmless", '0', B("evil"));
            }), "a pax path");
            AssertRefusedTar(TarWith(s => TarEntry(s, "evil.txt", '0', B("evil"), ustar: true, prefix: Top + "/..")), "a ustar prefix");
            AssertRefusedTar(TarWith(s => TarEntry(s, Top + "/OpenSquare.x86_64", '0', B("again"))), "the same name twice");
        }

        [Test]
        public void DamagedOrShortTarsAreRefused()
        {
            AssertRefusedTar(TarWith(s => TarEntry(s, Top + "/x", '0', B("x"), badChecksum: true)), "a damaged header");
            AssertRefusedTar(TarWith(_ => { }, end: false), "no end");
            byte[] good = GoodTar();
            var cut = new byte[700]; // inside the second entry's header
            Array.Copy(good, cut, cut.Length);
            Assert.Throws<UpgradeRefused>(() => Unpack(cut), "cut short");
            Assert.That(Directory.Exists(Path.Combine(m_Root, "unpacked")), Is.False);
            AssertRefusedTar(TarWith(s => TarEntry(s, "PaxHeader", 'x', B("99 path=x\n"))), "a pax record longer than its header");
        }

        [Test]
        public void AGzipThatIsNotOneIsRefused()
        {
            UpdateCheckTests.ScriptedWeb web = Serve(Tar, B("not gzip at all"), out ReleaseInfo release);
            Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.LinuxX64, m_Install, CancellationToken.None));
            AssertNothingLeft();
        }

        // ---------- may it upgrade itself? ----------

        [Test]
        public void OnlyACopyTheGameOwnsUpgradesItself()
        {
            Func<string, string> none = _ => null;
            Assert.That(SelfUpgrade.Route(PlayerPlatform.WindowsX64, true, m_Install, none), Is.EqualTo(UpgradeRoute.InGame));
            Assert.That(Directory.Exists(Stage), Is.False, "the write test leaves nothing");
            Assert.That(SelfUpgrade.Route(PlayerPlatform.None, true, m_Install, none), Is.EqualTo(UpgradeRoute.NoPlayer));
            Assert.That(SelfUpgrade.Route(PlayerPlatform.WindowsX64, false, m_Install, none), Is.EqualTo(UpgradeRoute.DevBuild));
            Assert.That(SelfUpgrade.Route(PlayerPlatform.LinuxX64, true, m_Install, n => n == "FLATPAK_ID" ? "org.example" : null), Is.EqualTo(UpgradeRoute.PackageManager));
            Assert.That(SelfUpgrade.Route(PlayerPlatform.LinuxX64, true, m_Install, n => n == "APPIMAGE" ? "/x.AppImage" : null), Is.EqualTo(UpgradeRoute.PackageManager));
            Assert.That(SelfUpgrade.Route(PlayerPlatform.LinuxX64, true, "/usr/lib/opensquare", none, probeWrite: false), Is.EqualTo(UpgradeRoute.PackageManager));
            Assert.That(SelfUpgrade.Route(PlayerPlatform.WindowsX64, true, m_Install, n => n == "SteamAppId" ? "1" : null), Is.EqualTo(UpgradeRoute.Store));
            Assert.That(SelfUpgrade.Route(PlayerPlatform.WindowsX64, true, m_Install + "\"x", none, probeWrite: false), Is.EqualTo(UpgradeRoute.NotWritable));
            Directory.CreateDirectory(Path.Combine(m_Install, ".itch"));
            Assert.That(SelfUpgrade.Route(PlayerPlatform.WindowsX64, true, m_Install, none), Is.EqualTo(UpgradeRoute.Store), "the itch.io app's copy");
        }

        // ---------- the marker and a start ----------

        [Test]
        public void ThePendingMarkerIsReadStrictly()
        {
            var p = new SelfUpgrade.Pending { Version = Version, Platform = PlayerPlatform.LinuxX64, Sha256 = new string('a', 64), Attempts = 1 };
            SelfUpgrade.Pending back = SelfUpgrade.Pending.Parse(p.Format());
            Assert.That(back.Version, Is.EqualTo(Version));
            Assert.That(back.Platform, Is.EqualTo(PlayerPlatform.LinuxX64));
            Assert.That(back.Attempts, Is.EqualTo(1));
            Assert.That(SelfUpgrade.Pending.Parse(p.Format().Replace(Version, "../0.2.0")), Is.Null);
            Assert.That(SelfUpgrade.Pending.Parse(p.Format() + "run=calc.exe\n"), Is.Null, "an unknown key");
            Assert.That(SelfUpgrade.Pending.Parse(p.Format().Replace("linux-x64", "macos")), Is.Null);
            Assert.That(SelfUpgrade.Pending.Parse(p.Format().Replace(new string('a', 64), new string('A', 64))), Is.Null);
            Assert.That(SelfUpgrade.Pending.Parse(p.Format().Replace("attempts=1", "attempts=-1")), Is.Null);
            Assert.That(SelfUpgrade.Pending.Parse(new string('x', 5000)), Is.Null);
        }

        void MakePending(string version, int attempts = 0, bool withPlayer = true)
        {
            Directory.CreateDirectory(Path.Combine(Stage, "new"));
            if (withPlayer) File.WriteAllText(Path.Combine(Stage, "new", "OpenSquare.exe"), "the new player");
            var p = new SelfUpgrade.Pending { Version = version, Platform = PlayerPlatform.WindowsX64, Sha256 = new string('a', 64), Attempts = attempts };
            File.WriteAllText(Path.Combine(Stage, "pending.txt"), p.Format());
        }

        [Test]
        public void AStartAppliesAPendingUpgradeAndCountsTheTry()
        {
            Assert.That(SelfUpgrade.AtStart(m_Install, "0.1.0").Kind, Is.EqualTo(SelfUpgrade.StartKind.None), "nothing pending");
            MakePending(Version);
            SelfUpgrade.StartAction a = SelfUpgrade.AtStart(m_Install, "0.1.0");
            Assert.That(a.Kind, Is.EqualTo(SelfUpgrade.StartKind.Apply));
            Assert.That(a.Pending.Version, Is.EqualTo(Version));
            Assert.That(SelfUpgrade.ReadPending(m_Install).Attempts, Is.EqualTo(1));
            Assert.That(SelfUpgrade.AtStart(m_Install, "0.1.0").Kind, Is.EqualTo(SelfUpgrade.StartKind.Apply));
            SelfUpgrade.StartAction third = SelfUpgrade.AtStart(m_Install, "0.1.0");
            Assert.That(third.Kind, Is.EqualTo(SelfUpgrade.StartKind.Failed), "no endless restarts");
            Assert.That(Directory.Exists(Stage), Is.False);
        }

        [Test]
        public void APendingUpgradeThatIsNoLongerNewerOrHasNoPlayerIsDropped()
        {
            MakePending("0.1.0");
            Assert.That(SelfUpgrade.AtStart(m_Install, "0.1.0").Kind, Is.EqualTo(SelfUpgrade.StartKind.None));
            Assert.That(Directory.Exists(Stage), Is.False);
            MakePending(Version, withPlayer: false);
            Assert.That(SelfUpgrade.AtStart(m_Install, "0.1.0").Kind, Is.EqualTo(SelfUpgrade.StartKind.Failed));
            Assert.That(Directory.Exists(Stage), Is.False);
            Directory.CreateDirectory(Path.Combine(Stage, "download"));
            Assert.That(SelfUpgrade.AtStart(m_Install, "0.1.0").Kind, Is.EqualTo(SelfUpgrade.StartKind.None), "a download left half-way");
            Assert.That(Directory.Exists(Stage), Is.False);
        }

        [Test]
        public void TheNewVersionsFirstStartTellsTheHelper()
        {
            Directory.CreateDirectory(Path.Combine(Stage, "old"));
            File.WriteAllText(Path.Combine(Stage, "old", "OpenSquare.exe"), "the old player");
            File.WriteAllText(Path.Combine(Stage, "swapped.txt"), Version + "\n");
            SelfUpgrade.StartAction a = SelfUpgrade.AtStart(m_Install, Version);
            Assert.That(a.Kind, Is.EqualTo(SelfUpgrade.StartKind.Upgraded));
            Assert.That(File.Exists(Path.Combine(Stage, "started.txt")), Is.True);
            SelfUpgrade.TidyAfterUpgrade(m_Install);
            Assert.That(Directory.Exists(Stage), Is.False);
        }

        [Test]
        public void AFailedUpgradeIsReportedAndOldFilesAreNeverDeleted()
        {
            Directory.CreateDirectory(Stage);
            File.WriteAllText(Path.Combine(Stage, "failed.txt"), "the new version closed before it had started\u202E");
            SelfUpgrade.StartAction a = SelfUpgrade.AtStart(m_Install, "0.1.0");
            Assert.That(a.Kind, Is.EqualTo(SelfUpgrade.StartKind.Failed));
            Assert.That(a.Reason, Is.EqualTo("the new version closed before it had started"));
            Assert.That(Directory.Exists(Stage), Is.False);

            Directory.CreateDirectory(Path.Combine(Stage, "old"));
            File.WriteAllText(Path.Combine(Stage, "old", "OpenSquare.exe"), "the old player");
            Assert.That(SelfUpgrade.AtStart(m_Install, "0.1.0").Kind, Is.EqualTo(SelfUpgrade.StartKind.Stuck), "a swap that stopped half-way");
            File.WriteAllText(Path.Combine(Stage, "failed.txt"), "could not move");
            Assert.That(SelfUpgrade.AtStart(m_Install, "0.1.0").Kind, Is.EqualTo(SelfUpgrade.StartKind.Stuck));
            SelfUpgrade.Cancel(m_Install);
            Assert.That(File.Exists(Path.Combine(Stage, "old", "OpenSquare.exe")), Is.True, "what may be the only copy stays");
        }

        [Test]
        public void ANewDownloadIsRefusedWhileOldFilesWait()
        {
            Directory.CreateDirectory(Path.Combine(Stage, "old"));
            UpdateCheckTests.ScriptedWeb web = Serve(Zip, GoodZip(), out ReleaseInfo release);
            Assert.Throws<UpgradeRefused>(() => Prepare(web, release, null, PlayerPlatform.WindowsX64, m_Install, CancellationToken.None));
            Assert.That(web.Asked, Is.Empty);
        }

        // ---------- the helper ----------

        [Test]
        public void TheHelperGetsEveryPathThroughItsEnvironment()
        {
            string install = Path.Combine(m_Root, "My Games", "Open Square $(rm -rf) `x` 'q'");
            SelfUpgrade.HelperLaunch windows = SelfUpgrade.Helper(PlayerPlatform.WindowsX64, install, 4242, "0.2.0");
            Assert.That(windows.FileName, Is.EqualTo("powershell.exe"));
            Assert.That(windows.Arguments, Does.Not.Contain(install));
            Assert.That(windows.Arguments, Does.Not.Contain("rm -rf"));
            string encoded = windows.Arguments.Substring(windows.Arguments.LastIndexOf(' ') + 1);
            Assert.That(Encoding.Unicode.GetString(Convert.FromBase64String(encoded)), Is.EqualTo(SelfUpgrade.WindowsScript));
            Assert.That(windows.Environment["OS_UPGRADE_INSTALL"], Is.EqualTo(install));
            Assert.That(windows.Environment["OS_UPGRADE_STAGE"], Is.EqualTo(Path.Combine(install, "OpenSquare-upgrade")));
            Assert.That(windows.Environment["OS_UPGRADE_PID"], Is.EqualTo("4242"));
            Assert.That(windows.Environment["OS_UPGRADE_EXE"], Is.EqualTo("OpenSquare.exe"));

            SelfUpgrade.HelperLaunch linux = SelfUpgrade.Helper(PlayerPlatform.LinuxX64, install, 4242, "0.2.0");
            Assert.That(linux.FileName, Is.EqualTo("/bin/sh"));
            Assert.That(linux.Arguments, Is.EqualTo("-c \"eval \\\"$OS_UPGRADE_SCRIPT\\\"\""));
            Assert.That(linux.Environment["OS_UPGRADE_SCRIPT"], Is.EqualTo(SelfUpgrade.LinuxScript));
            Assert.That(linux.Environment["OS_UPGRADE_EXE"], Is.EqualTo("OpenSquare.x86_64"));
            Assert.That(SelfUpgrade.Helper(PlayerPlatform.WindowsX64, install, 1, "../x").Environment["OS_UPGRADE_VERSION"], Is.EqualTo("0.0.0"));
            Assert.That(SelfUpgrade.Helper(PlayerPlatform.None, install, 1, "0.2.0"), Is.Null);
        }

        /// <summary>
        /// Runs the real Linux helper with /bin/sh in a folder of its own,
        /// where it can exist (the .NET tests in CI run on Linux): a "player"
        /// that is a two-line script stands in for the game. The programs in
        /// <paramref name="tools"/>, if given, come before the system's.
        /// </summary>
        (int exit, string install) RunLinuxHelper(string newPlayer, string tools = null)
        {
            // Ignore, not Assume: Unity's command line fails a run with an inconclusive test.
            if (!File.Exists("/bin/sh") || Path.DirectorySeparatorChar != '/') Assert.Ignore("needs a POSIX shell");
            string install = Path.Combine(m_Root, "linux game");
            string stage = SelfUpgrade.StageOf(install);
            Directory.CreateDirectory(Path.Combine(install, "OpenSquare_Data"));
            Directory.CreateDirectory(Path.Combine(stage, "new", "OpenSquare_Data"));
            File.WriteAllText(Path.Combine(install, "OpenSquare.x86_64"), "#!/bin/sh\necho old > \"$OS_UPGRADE_INSTALL/../ran-old\"\n");
            File.WriteAllText(Path.Combine(install, "OpenSquare_Data", "a"), "old data");
            File.WriteAllText(Path.Combine(stage, "new", "OpenSquare.x86_64"), newPlayer);
            File.WriteAllText(Path.Combine(stage, "new", "OpenSquare_Data", "a"), "new data");
            File.WriteAllText(Path.Combine(stage, "pending.txt"), "x");
            MakeExecutable(Path.Combine(install, "OpenSquare.x86_64"));
            MakeExecutable(Path.Combine(stage, "new", "OpenSquare.x86_64"));

            SelfUpgrade.HelperLaunch launch = SelfUpgrade.Helper(PlayerPlatform.LinuxX64, install, 999999, Version);
            var start = new System.Diagnostics.ProcessStartInfo(launch.FileName, launch.Arguments) { UseShellExecute = false };
            foreach (KeyValuePair<string, string> pair in launch.Environment) start.EnvironmentVariables[pair.Key] = pair.Value;
            if (tools != null) start.EnvironmentVariables["PATH"] = tools + ":" + Environment.GetEnvironmentVariable("PATH");
            using var helper = System.Diagnostics.Process.Start(start);
            Assert.That(helper.WaitForExit(60000), Is.True, "the helper finishes");
            return (helper.ExitCode, install);
        }

        static void MakeExecutable(string file)
        {
            using var chmod = System.Diagnostics.Process.Start("chmod", "+x \"" + file + "\"");
            chmod.WaitForExit();
        }

        /// <summary>What is left in the work folder, for a failure's message (#1230): empty when it is gone.</summary>
        static string Left(string install)
        {
            string stage = SelfUpgrade.StageOf(install);
            if (!Directory.Exists(stage)) return string.Empty;
            var left = new List<string>();
            foreach (string entry in Directory.GetFileSystemEntries(stage, "*", SearchOption.AllDirectories)) left.Add(Path.GetRelativePath(stage, entry));
            left.Sort(StringComparer.Ordinal);
            return "; left in it: " + (left.Count == 0 ? "nothing" : string.Join(", ", left));
        }

        [Test]
        public void TheLinuxHelperSwapsTheFilesAndStartsTheNewPlayer()
        {
            var (exit, install) = RunLinuxHelper("#!/bin/sh\necho new > \"$OS_UPGRADE_INSTALL/../ran-new\"\necho ok > \"$OS_UPGRADE_STAGE/started.txt\"\n");
            Assert.That(exit, Is.EqualTo(0));
            Assert.That(File.ReadAllText(Path.Combine(install, "OpenSquare_Data", "a")), Is.EqualTo("new data"));
            Assert.That(File.Exists(Path.Combine(m_Root, "ran-new")), Is.True);
            Assert.That(File.Exists(Path.Combine(m_Root, "ran-old")), Is.False);
            Assert.That(Directory.Exists(SelfUpgrade.StageOf(install)), Is.False, "the work folder goes once the new player has started" + Left(install));
        }

        [Test]
        public void TheLinuxHelperLeavesNoWorkFolderWhenTheNewPlayerStartsAndClosesAtOnce()
        {
            // #1183: a player that writes started.txt and exits straight away can be seen "exited" by the
            // helper in the same check; that path must clear the work folder as the other one does.
            for (int run = 0; run < 6; run++)
            {
                if (Directory.Exists(Path.Combine(m_Root, "linux game"))) Directory.Delete(Path.Combine(m_Root, "linux game"), true);
                var (exit, install) = RunLinuxHelper("#!/bin/sh\necho ok > \"$OS_UPGRADE_STAGE/started.txt\"\nexit 0\n");
                Assert.That(exit, Is.EqualTo(0), "run " + run);
                Assert.That(File.ReadAllText(Path.Combine(install, "OpenSquare_Data", "a")), Is.EqualTo("new data"), "run " + run);
                Assert.That(Directory.Exists(SelfUpgrade.StageOf(install)), Is.False, "the work folder goes once the new player has started, run " + run + Left(install));
            }
        }

        [Test]
        public void TheLinuxHelperTriesAgainWhenTheWorkFolderCannotBeRemovedAtFirst()
        {
            // #1230: an rm whose first removal of a folder fails, as when another program still has a file in it.
            string tools = Path.Combine(m_Root, "tools");
            string rm = Path.Combine(tools, "rm");
            Directory.CreateDirectory(tools);
            File.WriteAllText(rm, "#!/bin/sh\nfailed=\"$OS_UPGRADE_INSTALL/../rm-failed\"\n"
                                  + "if [ \"$1\" = -rf ] && [ ! -e \"$failed\" ]; then : > \"$failed\"; exit 1; fi\nexec /bin/rm \"$@\"\n");
            if (Path.DirectorySeparatorChar == '/') MakeExecutable(rm);
            var (exit, install) = RunLinuxHelper("#!/bin/sh\necho ok > \"$OS_UPGRADE_STAGE/started.txt\"\n", tools);
            Assert.That(exit, Is.EqualTo(0));
            Assert.That(File.Exists(Path.Combine(m_Root, "rm-failed")), Is.True, "the first removal failed");
            Assert.That(Directory.Exists(SelfUpgrade.StageOf(install)), Is.False, "the second one held" + Left(install));
        }

        [Test]
        public void EveryStartedBranchOfBothHelpersRemovesTheWorkFolder()
        {
            // The Windows helper cannot run here, so check its text: each line that sees started.txt
            // and then exits cleanly must also remove the work folder.
            foreach (var (script, removal) in new[] { (SelfUpgrade.WindowsScript, "Remove-Item -LiteralPath $stage -Recurse"), (SelfUpgrade.LinuxScript, "clear_stage") })
            {
                int seen = 0;
                foreach (string line in script.Split('\n'))
                {
                    if (!line.Contains("started") || !line.Contains("exit 0")) continue;
                    seen++;
                    Assert.That(line, Does.Contain(removal), line.Trim());
                }

                Assert.That(seen, Is.EqualTo(2), "both the 'started' and the 'exited but had started' branches");
            }
        }

        [Test]
        public void TheLinuxHelperPutsTheOldVersionBackWhenTheNewOneCloses()
        {
            var (exit, install) = RunLinuxHelper("#!/bin/sh\nexit 1\n");
            Assert.That(exit, Is.EqualTo(1));
            Assert.That(File.ReadAllText(Path.Combine(install, "OpenSquare_Data", "a")), Is.EqualTo("old data"));
            string stage = SelfUpgrade.StageOf(install);
            Assert.That(File.ReadAllText(Path.Combine(stage, "failed.txt")), Does.Contain("closed before it had started"));
            Assert.That(File.Exists(Path.Combine(stage, "swapped.txt")), Is.False);
            for (int i = 0; i < 50 && !File.Exists(Path.Combine(m_Root, "ran-old")); i++) Thread.Sleep(100);
            Assert.That(File.Exists(Path.Combine(m_Root, "ran-old")), Is.True, "the old version is started again");
            Assert.That(SelfUpgrade.AtStart(install, "0.1.0").Kind, Is.EqualTo(SelfUpgrade.StartKind.Failed), "and its next start says so");
        }

        [Test]
        public void TheHelpersNeverRunAnythingButThePlayer()
        {
            // The scripts start one program: the game's executable in the game's folder. No downloaded
            // script, no shell built from a path.
            foreach (string script in new[] { SelfUpgrade.WindowsScript, SelfUpgrade.LinuxScript })
            {
                Assert.That(script, Does.Not.Contain("Invoke-Expression"));
                Assert.That(script, Does.Not.Contain("iex "));
                Assert.That(script, Does.Not.Contain("curl"));
                Assert.That(script, Does.Not.Contain("wget"));
                Assert.That(script, Does.Not.Contain("eval"));
            }
        }
    }
}
