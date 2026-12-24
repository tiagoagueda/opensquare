using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Git LFS for git content (#416): pointers, the endpoint, downloads from
    /// a fake LFS server (happy path, hash mismatch, foreign host, oversize,
    /// missing object, ssh remote, resume) and the installer filling LFS
    /// files before its checks.
    /// </summary>
    public class GitLfsTests
    {
        const string Url = "https://example.org/someone/station-props.git";

        string m_Root;

        [SetUp]
        public void SetUp()
        {
            m_Root = Path.Combine(Path.GetTempPath(), "os-lfs-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Root);
        }

        [TearDown]
        public void TearDown()
        {
            if (!Directory.Exists(m_Root)) return;
            foreach (string f in Directory.GetFiles(m_Root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(m_Root, true);
        }

        static string Oid(byte[] data)
        {
            using SHA256 sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
        }

        static byte[] Bytes(int n, int seed)
        {
            var b = new byte[n];
            new Random(seed).NextBytes(b);
            return b;
        }

        static string Pointer(byte[] data) => new GitLfsPointer(Oid(data), data.Length).Text;

        /// <summary>A checkout with a manifest, a plain file and the pointers of <paramref name="objects"/> under models/.</summary>
        string Checkout(params byte[][] objects)
        {
            string folder = Path.Combine(m_Root, "checkout");
            Directory.CreateDirectory(Path.Combine(folder, ".git"));
            Directory.CreateDirectory(Path.Combine(folder, "models"));
            File.WriteAllText(Path.Combine(folder, ModManifest.FileName), "id = \"someone.station-props\"\nversion = \"1.0.0\"\n");
            for (int i = 0; i < objects.Length; i++)
            {
                File.WriteAllText(Path.Combine(folder, "models", $"m{i}.glb"), Pointer(objects[i]));
            }

            return folder;
        }

        [Test]
        public void ReadsPointersAndRefusesOtherText()
        {
            byte[] data = Bytes(100, 1);
            Assert.That(GitLfsPointer.TryParse(Encoding.UTF8.GetBytes(Pointer(data)), out GitLfsPointer p), Is.True);
            Assert.That(p.Oid, Is.EqualTo(Oid(data)));
            Assert.That(p.Size, Is.EqualTo(100));
            Assert.That(GitLfsPointer.TryParse(Encoding.UTF8.GetBytes("hello"), out _), Is.False);
            Assert.That(GitLfsPointer.TryParse(Encoding.UTF8.GetBytes(GitLfsPointer.Version + "\noid sha1:abc\nsize 3\n"), out _), Is.False);
            Assert.That(GitLfsPointer.TryParse(Encoding.UTF8.GetBytes(GitLfsPointer.Version + "\noid sha256:" + new string('a', 64) + "\nsize -3\n"), out _), Is.False);
            Assert.That(GitLfsPointer.TryParse(Encoding.UTF8.GetBytes(GitLfsPointer.Version + "\noid sha256:" + new string('a', 64) + "\n"), out _), Is.False, "no size");
        }

        [TestCase("https://example.org/someone/props.git", "https://example.org/someone/props.git/info/lfs")]
        [TestCase("https://example.org/someone/props", "https://example.org/someone/props.git/info/lfs")]
        [TestCase("https://example.org:8443/someone/props/", "https://example.org:8443/someone/props.git/info/lfs")]
        [TestCase("git@example.org:someone/props.git", "https://example.org/someone/props.git/info/lfs")]
        [TestCase("ssh://git@example.org:2222/someone/props.git", "https://example.org/someone/props.git/info/lfs")]
        public void EndpointIsTheRepositorysOwnHost(string url, string expected)
        {
            Assert.That(GitLfs.Endpoint(url)?.AbsoluteUri, Is.EqualTo(expected));
        }

        [Test]
        public void EndpointRefusesWhatGitWouldRefuse()
        {
            Assert.That(GitLfs.Endpoint("http://example.org/a/b.git"), Is.Null);
            Assert.That(GitLfs.Endpoint("file:///tmp/x"), Is.Null);
        }

        [Test]
        public void FillsPointersWithVerifiedFilesAndKeepsThemForUpdates()
        {
            byte[] a = Bytes(3000, 2), b = Bytes(5000, 3);
            var server = new FakeLfsServer(a, b);
            string folder = Checkout(a, b, a); // the same object at two paths
            var lfs = new GitLfs(server);

            GitLfsResult r = lfs.Fill(folder, Url, null, GitPackageCheck.MaxBytes);
            Assert.That(r.Error, Is.Null);
            Assert.That(r.Files, Is.EqualTo(3));
            Assert.That(r.Downloaded, Is.EqualTo(8000), "each object once");
            Assert.That(File.ReadAllBytes(Path.Combine(folder, "models", "m0.glb")), Is.EqualTo(a));
            Assert.That(File.ReadAllBytes(Path.Combine(folder, "models", "m1.glb")), Is.EqualTo(b));
            Assert.That(File.ReadAllBytes(Path.Combine(folder, "models", "m2.glb")), Is.EqualTo(a));
            Assert.That(GitPackageCheck.Check(folder, out _), Is.Null, "the checks see files, not pointers");

            // Before git updates the checkout: pointers back, files kept.
            GitLfs.Park(folder);
            Assert.That(File.ReadAllText(Path.Combine(folder, "models", "m0.glb")), Is.EqualTo(Pointer(a)));
            int requests = server.Requests.Count;
            GitLfsResult again = lfs.Fill(folder, Url, null, GitPackageCheck.MaxBytes);
            Assert.That(again.Error, Is.Null);
            Assert.That(again.Downloaded, Is.EqualTo(0), "an update only downloads what changed");
            Assert.That(server.Requests.Count, Is.EqualTo(requests));
            Assert.That(File.ReadAllBytes(Path.Combine(folder, "models", "m2.glb")), Is.EqualTo(a));
        }

        [Test]
        public void RefusesAFileThatDoesNotMatchItsHash()
        {
            byte[] a = Bytes(2000, 4);
            var server = new FakeLfsServer(a) { Corrupt = true };
            string folder = Checkout(a);
            GitLfsResult r = new GitLfs(server).Fill(folder, Url, null, GitPackageCheck.MaxBytes);
            StringAssert.Contains("hash", r.Error);
            Assert.That(File.ReadAllText(Path.Combine(folder, "models", "m0.glb")), Is.EqualTo(Pointer(a)), "the pointer stays");
            Assert.That(GitPackageCheck.Check(folder, out _), Is.Not.Null, "and the package is still refused");
        }

        [Test]
        public void RefusesALargerFileThanItsPointerSays()
        {
            byte[] a = Bytes(2000, 5);
            var server = new FakeLfsServer(a) { Append = 10 };
            GitLfsResult r = new GitLfs(server).Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes);
            StringAssert.Contains("larger than its pointer", r.Error);
        }

        [Test]
        public void RefusesOversizeBeforeDownloading()
        {
            byte[] a = Bytes(2000, 6);
            var server = new FakeLfsServer(a);
            GitLfsResult r = new GitLfs(server).Fill(Checkout(a), Url, null, 1500);
            Assert.That(r.Error, Is.Not.Null);
            Assert.That(server.Requests, Is.Empty, "the sizes in the pointers are counted first");
        }

        [Test]
        public void FollowsRedirectsOnlyToHttpsAndDeclaredHosts()
        {
            byte[] a = Bytes(1000, 7);

            var foreign = new FakeLfsServer(a) { RedirectTo = "https://elsewhere.example.com/x" };
            StringAssert.Contains("elsewhere.example.com", new GitLfs(foreign).Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes).Error);

            TearDown();
            SetUp();
            var plain = new FakeLfsServer(a) { RedirectTo = "http://example.org/lfs/" + Oid(a) };
            StringAssert.Contains("not https", new GitLfs(plain).Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes).Error);

            TearDown();
            SetUp();
            // Signed storage on another host, as the batch answer declares it: allowed, and shown.
            var storage = new FakeLfsServer(a) { StorageHost = "storage.example.net" };
            GitLfsResult r = new GitLfs(storage).Fill(Checkout(a), Url, new GitCredential("me", "s3cret"), GitPackageCheck.MaxBytes);
            Assert.That(r.Error, Is.Null);
            Assert.That(r.OtherHosts, Is.EqualTo(new[] { "storage.example.net" }));
            Assert.That(storage.Requests.Single(q => q.Method == "POST").Headers.ContainsKey("Authorization"), Is.True, "the login goes to the LFS server");
            Assert.That(storage.Requests.Where(q => q.Uri.Host == "storage.example.net").All(q => !q.Headers.ContainsKey("Authorization")), Is.True,
                "but never to another host");
        }

        [Test]
        public void RefusesAnHttpDownloadAddress()
        {
            byte[] a = Bytes(1000, 8);
            var server = new FakeLfsServer(a) { HrefScheme = "http" };
            StringAssert.Contains("not https", new GitLfs(server).Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes).Error);
        }

        [Test]
        public void SaysWhenAnObjectIsMissingOrALoginIsNeeded()
        {
            byte[] a = Bytes(1000, 9);
            var missing = new FakeLfsServer(); // knows no objects
            StringAssert.Contains("missing on the server", new GitLfs(missing).Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes).Error);

            TearDown();
            SetUp();
            var locked = new FakeLfsServer(a) { BatchStatus = 401 };
            StringAssert.Contains("login", new GitLfs(locked).Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes).Error);

            TearDown();
            SetUp();
            var quota = new FakeLfsServer(a) { BatchStatus = 509 };
            StringAssert.Contains("quota", new GitLfs(quota).Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes).Error);
        }

        [Test]
        public void SshRemoteUsesHttpsOnTheSameHost()
        {
            byte[] a = Bytes(1000, 10);
            var server = new FakeLfsServer(a);
            GitLfsResult r = new GitLfs(server).Fill(Checkout(a), "git@example.org:someone/station-props.git", null, GitPackageCheck.MaxBytes);
            Assert.That(r.Error, Is.Null);
            Assert.That(server.Requests.All(q => q.Uri.Scheme == "https" && q.Uri.Host == "example.org"), Is.True);
        }

        [Test]
        public void ResumesAnInterruptedDownload()
        {
            byte[] a = Bytes(4000, 11);
            var server = new FakeLfsServer(a) { CutAfter = 1500 };
            string folder = Checkout(a);
            var lfs = new GitLfs(server);
            GitLfsResult first = lfs.Fill(folder, Url, null, GitPackageCheck.MaxBytes);
            StringAssert.Contains("ended early", first.Error);

            server.CutAfter = -1;
            GitLfsResult second = lfs.Fill(folder, Url, null, GitPackageCheck.MaxBytes);
            Assert.That(second.Error, Is.Null);
            Assert.That(server.Requests.Last(q => q.Method == "GET").RangeFrom, Is.EqualTo(1500), "it goes on from where it stopped");
            Assert.That(File.ReadAllBytes(Path.Combine(folder, "models", "m0.glb")), Is.EqualTo(a));
        }

        [Test]
        public void InstallerFillsLfsFilesBeforeItsChecks()
        {
            byte[] a = Bytes(3000, 12);
            string mods = Path.Combine(m_Root, "Mods");
            var git = new OneCommitGit(new Dictionary<string, string>
            {
                [ModManifest.FileName] = "id = \"someone.station-props\"\nversion = \"1.0.0\"\n",
                ["models/m0.glb"] = Pointer(a),
            });

            GitInstallResult without = new GitInstaller(mods, git).Install(Url, string.Empty);
            StringAssert.Contains("Git LFS", without.Error, "LFS off: refused as before");

            var installer = new GitInstaller(mods, git) { Lfs = new GitLfs(new FakeLfsServer(a)) };
            GitInstallResult with = installer.Install(Url, string.Empty);
            Assert.That(with.Error, Is.Null);
            Assert.That(File.ReadAllBytes(Path.Combine(mods, with.Source.Folder, "models", "m0.glb")), Is.EqualTo(a));
        }

        [Test]
        public void ThePlayerSeesTheSizeBeforeAnythingDownloads()
        {
            byte[] a = Bytes(3000, 13), b = Bytes(2000, 14);
            var server = new FakeLfsServer(a, b);
            GitLfsPlan? seen = null;
            var lfs = new GitLfs(server) { Approve = plan => { seen = plan; return false; } };
            string folder = Checkout(a, b);
            GitLfsResult r = lfs.Fill(folder, Url, null, GitPackageCheck.MaxBytes);
            Assert.That(r.Error, Is.Not.Null);
            Assert.That(seen.Value.Files, Is.EqualTo(2));
            Assert.That(seen.Value.DownloadBytes, Is.EqualTo(5000));
            Assert.That(server.Requests, Is.Empty, "declined: nothing downloaded");

            lfs.Approve = plan => true;
            Assert.That(lfs.Fill(folder, Url, null, GitPackageCheck.MaxBytes).Error, Is.Null);
        }

        [Test]
        public void AsksTheCredentialHelpersWhenLfsWantsALogin()
        {
            byte[] a = Bytes(1000, 15);
            string basic = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("me:helper-token"));
            var server = new FakeLfsServer(a) { RequireLogin = basic };
            Uri asked = null;
            var lfs = new GitLfs(server) { CredentialHelper = endpoint => { asked = endpoint; return new GitCredential("me", "helper-token"); } };
            GitLfsResult r = lfs.Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes);
            Assert.That(r.Error, Is.Null);
            Assert.That(asked.AbsoluteUri, Is.EqualTo("https://example.org/someone/station-props.git/info/lfs"));

            TearDown();
            SetUp();
            var none = new GitLfs(new FakeLfsServer(a) { RequireLogin = basic }) { CredentialHelper = endpoint => null };
            StringAssert.Contains("login", none.Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes).Error);
        }

        [Test]
        public void SshRemotesUseGitLfsAuthenticate()
        {
            byte[] a = Bytes(1000, 16);
            var server = new FakeLfsServer(a) { RequireLogin = "RemoteAuth abc" };
            var auth = GitLfsLogin.ParseAuthenticate("{\"href\":\"https://example.org/lfs-from-ssh/someone/station-props.git/info/lfs\",\"header\":{\"Authorization\":\"RemoteAuth abc\"},\"expires_in\":600}");
            var lfs = new GitLfs(server) { SshAuthenticate = url => auth };
            GitLfsResult r = lfs.Fill(Checkout(a), "git@example.org:someone/station-props.git", null, GitPackageCheck.MaxBytes);
            Assert.That(r.Error, Is.Null);
            Assert.That(server.Requests.First().Uri.AbsolutePath, Does.StartWith("/lfs-from-ssh/"));

            // An answer naming another host is not followed.
            TearDown();
            SetUp();
            var elsewhere = GitLfsLogin.ParseAuthenticate("{\"href\":\"https://evil.example.com/lfs\",\"header\":{\"Authorization\":\"RemoteAuth abc\"}}");
            var plain = new FakeLfsServer(a);
            Assert.That(new GitLfs(plain) { SshAuthenticate = url => elsewhere }.Fill(Checkout(a), "git@example.org:someone/station-props.git", null, GitPackageCheck.MaxBytes).Error, Is.Null);
            Assert.That(plain.Requests.All(q => q.Uri.Host == "example.org"), Is.True);
        }

        [Test]
        public void ReadsWhatTheLoginHelpersAnswerSafely()
        {
            Assert.That(GitLfsLogin.ParseAuthenticate("{\"href\":\"http://example.org/lfs\"}"), Is.Null, "not https");
            Assert.That(GitLfsLogin.ParseAuthenticate("not json"), Is.Null);
            LfsSshAuth h = GitLfsLogin.ParseAuthenticate("{\"href\":\"https://example.org/lfs\",\"header\":{\"Authorization\":\"x\\r\\nEvil: 1\",\"Ok\":\"y\"}}");
            Assert.That(h.Header.ContainsKey("Authorization"), Is.False, "no header injection");
            Assert.That(h.Header["Ok"], Is.EqualTo("y"));

            GitCredential c = GitLfsLogin.ParseCredential("protocol=https\nhost=example.org\nusername=me\npassword=s3cret\n");
            Assert.That(c.Username, Is.EqualTo("me"));
            Assert.That(c.Secret, Is.EqualTo("s3cret"));
            Assert.That(GitLfsLogin.ParseCredential("username=me\n"), Is.Null, "no password");
            Assert.That(GitLfsLogin.CredentialRequest(new Uri("https://example.org/a/b.git/info/lfs")),
                Is.EqualTo("protocol=https\nhost=example.org\npath=a/b.git/info/lfs\n\n"));
        }

        [TestCase("git@example.org:someone/props.git", "git", "example.org", 22, "someone/props.git")]
        [TestCase("ssh://deploy@example.org:2222/someone/props.git", "deploy", "example.org", 2222, "someone/props.git")]
        [TestCase("ssh://example.org/someone/props", "git", "example.org", 22, "someone/props")]
        public void SplitsSshAddresses(string url, string user, string host, int port, string path)
        {
            Assert.That(GitLfsLogin.TryParseSsh(url, out string u, out string h, out int p, out string pa), Is.True);
            Assert.That((u, h, p, pa), Is.EqualTo((user, host, port, path)));
            string[] args = GitLfsLogin.SshArguments(u, h, p, pa);
            Assert.That(args.Last(), Is.EqualTo("git-lfs-authenticate '" + path + "' download"));
            Assert.That(args[args.Length - 2], Is.EqualTo(user + "@" + host));
            Assert.That(args, Has.Member("BatchMode=yes"));
        }

        [Test]
        public void RefusesToSshAnywhereOdd()
        {
            Assert.That(GitLfsLogin.TryParseSsh("https://example.org/a/b.git", out _, out _, out _, out _), Is.False);
            Assert.That(GitLfsLogin.TryParseSsh("-oProxyCommand=calc@host:repo", out _, out _, out _, out _), Is.False);
            Assert.That(GitLfsLogin.TryParseSsh("git@example.org:../etc/passwd", out _, out _, out _, out _), Is.False);
        }

        // ---------- #1066: sizes that overflow, and downloads that never end ----------

        static string HugePointer(char fill) => GitLfsPointer.Version + "\noid sha256:" + new string(fill, 64) + "\nsize " + long.MaxValue + "\n";

        [Test]
        public void PointerSizesThatWouldOverflowOrWrapAreRefusedBeforeDownloading()
        {
            // F29: two pointers of long.MaxValue made Enumerable.Sum throw out of Fill, past the installer's checks.
            string folder = Checkout();
            File.WriteAllText(Path.Combine(folder, "models", "a.glb"), HugePointer('a'));
            File.WriteAllText(Path.Combine(folder, "models", "b.glb"), HugePointer('b'));
            var server = new FakeLfsServer();
            GitLfsResult r = null;
            Assert.DoesNotThrow(() => r = new GitLfs(server).Fill(folder, Url, null, GitPackageCheck.MaxBytes));
            StringAssert.Contains("larger than", r.Error);
            Assert.That(server.Requests, Is.Empty);

            // F30: one of long.MaxValue plus the manifest's bytes wrapped negative and passed the limit.
            TearDown();
            SetUp();
            folder = Checkout();
            File.WriteAllText(Path.Combine(folder, "models", "a.glb"), HugePointer('c'));
            server = new FakeLfsServer();
            r = new GitLfs(server).Fill(folder, Url, null, GitPackageCheck.MaxBytes);
            StringAssert.Contains("larger than", r.Error);
            Assert.That(server.Requests, Is.Empty, "nothing downloads");

            // Exactly at the limit is fine; one byte over is not.
            byte[] a = Bytes(1000, 20);
            folder = Path.Combine(m_Root, "exact");
            Directory.CreateDirectory(Path.Combine(folder, ".git"));
            File.WriteAllText(Path.Combine(folder, "m.glb"), Pointer(a));
            Assert.That(new GitLfs(new FakeLfsServer(a)).Fill(folder, Url, null, 1000).Error, Is.Null);
            GitLfs.Park(folder);
            File.WriteAllText(Path.Combine(folder, "extra.txt"), "x");
            Assert.That(new GitLfs(new FakeLfsServer(a)).Fill(folder, Url, null, 1000).Error, Is.Not.Null);
        }

        [Test]
        public void FillCheckedNeverThrows()
        {
            byte[] a = Bytes(1000, 21);
            var lfs = new GitLfs(new FakeLfsServer(a)) { Approve = plan => throw new InvalidOperationException("boom") };
            string error = null;
            Assert.DoesNotThrow(() => error = GitLfs.FillChecked(lfs, Checkout(a), Url, null));
            StringAssert.Contains("boom", error);
        }

        [Test]
        public void ADownloadThatStallsIsStoppedAndResumesLater()
        {
            byte[] a = Bytes(4000, 22);
            string folder = Checkout(a);
            var server = new StallingServer(new FakeLfsServer(a)) { StallBodyAfter = 1000 };
            var lfs = new GitLfs(server) { StallLimit = TimeSpan.FromSeconds(1) };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            GitLfsResult r = lfs.Fill(folder, Url, null, GitPackageCheck.MaxBytes);
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(20), "the wait has a limit");
            StringAssert.Contains("sent nothing", r.Error);
            Assert.That(server.BodiesClosed, Is.GreaterThan(0), "the stalled body is closed, so the read ends too");

            // Served normally now: a busy machine's own pauses are no stall (#1526).
            server.StallBodyAfter = -1;
            lfs.StallLimit = TimeSpan.FromMinutes(5);
            Assert.That(lfs.Fill(folder, Url, null, GitPackageCheck.MaxBytes).Error, Is.Null);
            Assert.That(File.ReadAllBytes(Path.Combine(folder, "models", "m0.glb")), Is.EqualTo(a));
        }

        [Test]
        public void AServerThatNeverAnswersIsStopped()
        {
            byte[] a = Bytes(1000, 23);
            var server = new StallingServer(new FakeLfsServer(a)) { HangRequests = true };
            var lfs = new GitLfs(server) { StallLimit = TimeSpan.FromSeconds(1) };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            GitLfsResult r = lfs.Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes);
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(20));
            StringAssert.Contains("sent nothing", r.Error);
            server.Release();
        }

        [Test]
        public void ADownloadThatTricklesIsStoppedAtTheDeadline()
        {
            // A byte now and then defeats any wait for the next bytes: the whole download has a deadline too.
            byte[] a = Bytes(100_000, 24);
            var server = new StallingServer(new FakeLfsServer(a)) { TrickleMs = 20 };
            var lfs = new GitLfs(server) { Deadline = TimeSpan.FromSeconds(1), StallLimit = TimeSpan.FromMinutes(5) };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            GitLfsResult r = lfs.Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes);
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(20));
            StringAssert.Contains("took longer", r.Error);
        }

        [Test]
        public void StopTheDownloadEndsAWaitAtOnce()
        {
            byte[] a = Bytes(4000, 25);
            var server = new StallingServer(new FakeLfsServer(a)) { StallBodyAfter = 0 };
            var lfs = new GitLfs(server) { StallLimit = TimeSpan.FromMinutes(5) };
            var fill = System.Threading.Tasks.Task.Run(() => lfs.Fill(Checkout(a), Url, null, GitPackageCheck.MaxBytes));
            Assert.That(server.Stalled.Wait(TimeSpan.FromSeconds(20)), Is.True, "the download started");
            lfs.Cancel();
            Assert.That(fill.Wait(TimeSpan.FromSeconds(20)), Is.True, "\"Stop the download\" works while the server is silent");
            StringAssert.Contains("stopped", fill.Result.Error);
        }

        [Test]
        public void PartialDownloadsOfOtherObjectsAreDropped()
        {
            // F30: a refused or abandoned version's partial download stayed for ever, and grew at every start.
            byte[] a = Bytes(1000, 26);
            string folder = Checkout(a);
            string cache = Path.Combine(folder, ".git", GitLfs.CacheFolder);
            Directory.CreateDirectory(cache);
            string stale = Path.Combine(cache, new string('d', 64) + ".part");
            File.WriteAllBytes(stale, new byte[500]);
            Assert.That(new GitLfs(new FakeLfsServer(a)).Fill(folder, Url, null, GitPackageCheck.MaxBytes).Error, Is.Null);
            Assert.That(File.Exists(stale), Is.False);
        }

        /// <summary>A server in front of <see cref="FakeLfsServer"/> that stops sending, or never answers, or sends a byte at a time.</summary>
        sealed class StallingServer : ILfsTransport
        {
            readonly FakeLfsServer m_Inner;
            readonly System.Threading.ManualResetEventSlim m_Release = new System.Threading.ManualResetEventSlim(false);

            /// <summary>Bytes of a download body sent before it goes silent; -1: all of it.</summary>
            public int StallBodyAfter = -1;

            /// <summary>Every request waits until <see cref="Release"/>.</summary>
            public bool HangRequests;

            /// <summary>Milliseconds between bytes of a download body; 0: no trickle.</summary>
            public int TrickleMs;

            public int BodiesClosed;
            public readonly System.Threading.ManualResetEventSlim Stalled = new System.Threading.ManualResetEventSlim(false);

            public StallingServer(FakeLfsServer inner) => m_Inner = inner;

            public void Release() => m_Release.Set();

            public LfsHttpResponse Send(LfsHttpRequest request)
            {
                if (HangRequests) m_Release.Wait();
                LfsHttpResponse response = m_Inner.Send(request);
                if (request.Method == "GET" && (StallBodyAfter >= 0 || TrickleMs > 0))
                {
                    response.Body = new SlowStream(this, response.Body, StallBodyAfter, TrickleMs);
                }

                return response;
            }

            sealed class SlowStream : Stream
            {
                readonly StallingServer m_Server;
                readonly Stream m_Inner;
                readonly System.Threading.ManualResetEventSlim m_Closed = new System.Threading.ManualResetEventSlim(false);
                readonly int m_StallAfter;
                readonly int m_Trickle;
                int m_Sent;

                public SlowStream(StallingServer server, Stream inner, int stallAfter, int trickle)
                {
                    m_Server = server;
                    m_Inner = inner;
                    m_StallAfter = stallAfter;
                    m_Trickle = trickle;
                }

                public override int Read(byte[] buffer, int offset, int count)
                {
                    if (m_StallAfter >= 0 && m_Sent >= m_StallAfter)
                    {
                        m_Server.Stalled.Set();
                        m_Closed.Wait();
                        throw new IOException("the connection was closed");
                    }

                    if (m_Trickle > 0)
                    {
                        if (m_Closed.Wait(m_Trickle)) throw new IOException("the connection was closed");
                        count = 1;
                    }

                    if (m_StallAfter >= 0) count = Math.Min(count, m_StallAfter - m_Sent);
                    int read = m_Inner.Read(buffer, offset, count);
                    m_Sent += read;
                    return read;
                }

                protected override void Dispose(bool disposing)
                {
                    if (disposing && !m_Closed.IsSet)
                    {
                        System.Threading.Interlocked.Increment(ref m_Server.BodiesClosed);
                        m_Closed.Set();
                    }

                    base.Dispose(disposing);
                }

                public override bool CanRead => true;
                public override bool CanSeek => false;
                public override bool CanWrite => false;
                public override long Length => throw new NotSupportedException();
                public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
                public override void Flush() { }
                public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
                public override void SetLength(long value) => throw new NotSupportedException();
                public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            }
        }

        /// <summary>A git with one commit, enough for an install.</summary>
        sealed class OneCommitGit : IGitRunner
        {
            readonly Dictionary<string, string> m_Files;

            public OneCommitGit(Dictionary<string, string> files)
            {
                m_Files = files;
            }

            public bool IsAvailable(out string detail)
            {
                detail = "fake";
                return true;
            }

            public GitResult Clone(string url, string reference, string destination, GitAuth auth)
            {
                Directory.CreateDirectory(Path.Combine(destination, ".git"));
                foreach (KeyValuePair<string, string> f in m_Files)
                {
                    string path = Path.Combine(destination, f.Key.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, f.Value);
                }

                return GitResult.Success();
            }

            public GitResult Pull(string folder, string reference, GitAuth auth) => GitResult.Success();
            public GitResult Head(string folder) => GitResult.Success(new string('1', 40));
            public GitResult ResetHard(string folder, string commit) => GitResult.Success();
        }

        /// <summary>An LFS server at example.org that knows some objects; switches make it misbehave.</summary>
        sealed class FakeLfsServer : ILfsTransport
        {
            readonly Dictionary<string, byte[]> m_Objects;

            public readonly List<LfsHttpRequest> Requests = new List<LfsHttpRequest>();
            public bool Corrupt;
            public int Append;
            public string RedirectTo;
            public string StorageHost;
            public string HrefScheme = "https";
            public int BatchStatus = 200;
            public int CutAfter = -1;

            /// <summary>The Authorization header the batch call needs; null: none.</summary>
            public string RequireLogin;

            public FakeLfsServer(params byte[][] objects)
            {
                m_Objects = objects.ToDictionary(Oid, o => o);
            }

            static LfsHttpResponse Answer(int status, byte[] body, string location = null) =>
                new LfsHttpResponse { Status = status, Body = new MemoryStream(body ?? new byte[0]), Location = location };

            public LfsHttpResponse Send(LfsHttpRequest request)
            {
                Requests.Add(request);
                if (request.Method == "POST")
                {
                    Assert.That(request.Uri.AbsoluteUri, Does.EndWith("/objects/batch"));
                    if (RequireLogin != null && (!request.Headers.TryGetValue("Authorization", out string given) || given != RequireLogin))
                    {
                        return Answer(401, Encoding.UTF8.GetBytes("{\"message\":\"Credentials needed\"}"));
                    }

                    if (BatchStatus != 200) return Answer(BatchStatus, Encoding.UTF8.GetBytes("{\"message\":\"no\"}"));
                    string body = Encoding.UTF8.GetString(request.Body);
                    var sb = new StringBuilder("{\"transfer\":\"basic\",\"objects\":[");
                    bool first = true;
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(body, "\"oid\":\"([0-9a-f]{64})\",\"size\":([0-9]+)"))
                    {
                        string oid = m.Groups[1].Value;
                        if (!first) sb.Append(',');
                        first = false;
                        if (!m_Objects.ContainsKey(oid))
                        {
                            sb.Append("{\"oid\":\"").Append(oid).Append("\",\"size\":").Append(m.Groups[2].Value).Append(",\"error\":{\"code\":404,\"message\":\"Object does not exist\"}}");
                            continue;
                        }

                        string host = StorageHost ?? "example.org";
                        sb.Append("{\"oid\":\"").Append(oid).Append("\",\"size\":").Append(m.Groups[2].Value)
                            .Append(",\"actions\":{\"download\":{\"href\":\"").Append(HrefScheme).Append("://").Append(host).Append("/lfs/").Append(oid)
                            .Append("\",\"header\":{\"X-Signed\":\"yes\"}}}}");
                    }

                    sb.Append("]}");
                    return Answer(200, Encoding.UTF8.GetBytes(sb.ToString()));
                }

                if (RedirectTo != null && !request.Uri.AbsoluteUri.StartsWith(RedirectTo, StringComparison.Ordinal))
                {
                    return Answer(302, null, RedirectTo);
                }

                string id = request.Uri.AbsolutePath.Split('/').Last();
                if (!m_Objects.TryGetValue(id, out byte[] data)) return Answer(404, null);
                byte[] served = data.ToArray();
                if (Corrupt) served[0] ^= 0xff;
                if (Append > 0) served = served.Concat(new byte[Append]).ToArray();
                int from = (int)request.RangeFrom;
                byte[] part = served.Skip(from).ToArray();
                if (CutAfter >= 0) part = part.Take(Math.Max(0, CutAfter - from)).ToArray();
                return Answer(from > 0 ? 206 : 200, part);
            }
        }
    }
}
