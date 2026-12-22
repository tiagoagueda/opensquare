using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Licences;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Updates;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The update check (issue #869): versions in order, the latest release
    /// read from a hostile answer, the release's files and checksum file,
    /// when the game asks and when it shows the notice, and the request
    /// itself against a scripted server (never a real one). Also the support
    /// hint's rule (issue #863).
    /// </summary>
    public class UpdateCheckTests
    {
        const string Asked = "https://source.example.org/api/v1/repos/o/r/releases/latest";
        const string Hex = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        string m_Folder;

        [SetUp]
        public void SetUp()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "opensquare-updatecheck-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        // ---------- versions ----------

        [Test]
        public void VersionsAreOrderedAsSemanticVersioningSays()
        {
            string[] ordered = { "0.1.0-alpha", "0.1.0-alpha.2", "0.1.0-alpha.10", "0.1.0-alpha.beta", "0.1.0-beta", "0.1.0-rc.1", "0.1.0", "0.1.1", "0.2.0", "1.0.0", "10.0.0" };
            for (int i = 0; i + 1 < ordered.Length; i++)
            {
                Assert.That(ReleaseVersion.IsNewer(ordered[i + 1], ordered[i]), Is.True, ordered[i + 1] + " > " + ordered[i]);
                Assert.That(ReleaseVersion.IsNewer(ordered[i], ordered[i + 1]), Is.False, ordered[i] + " < " + ordered[i + 1]);
            }

            Assert.That(ReleaseVersion.IsNewer("0.1.0", "0.1.0"), Is.False);
            Assert.That(ReleaseVersion.Parse("v0.2.0").Text, Is.EqualTo("0.2.0"), "a tag's v is taken off");
        }

        [Test]
        public void AnythingButAVersionIsNotOne()
        {
            foreach (string bad in new[] { null, "", "1.2", "01.2.3", "1.2.3-", "1.2.3+build", "1.2.3-a..b", "1.2.3/../x", "v1.2.3\n", " 1.2.3", "1.2.3-ä", "1.2.3-" + new string('a', 80), "99999999999.0.0" })
            {
                Assert.That(ReleaseVersion.Parse(bad), Is.Null, bad ?? "null");
            }

            Assert.That(ReleaseVersion.IsNewer("0.2.0", "0.0.0-dev"), Is.True, "a dev build's version is a version too");
            Assert.That(ReleaseVersion.IsNewer("not", "0.1.0"), Is.False);
        }

        // ---------- the answer ----------

        static string Answer(string tag, string body = "Notes.", bool prerelease = false, bool draft = false, string page = "https://source.example.org/o/r/releases/tag/v0.2.0") =>
            "{\"id\":5,\"tag_name\":" + Json(tag) + ",\"name\":\"OpenSquare 0.2.0\",\"body\":" + Json(body) +
            ",\"draft\":" + (draft ? "true" : "false") + ",\"prerelease\":" + (prerelease ? "true" : "false") +
            ",\"html_url\":" + Json(page) + ",\"assets\":[]}";

        static string Json(string s) => s == null ? "null" : "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";

        [Test]
        public void TheLatestReleaseIsRead()
        {
            string body = "OpenSquare 0.2.0.\n\nSHA-256 of OpenSquare-0.2.0-windows-x64.zip: `" + Hex.ToUpperInvariant() + "`\n" +
                "SHA-256 of OpenSquare-0.2.0-linux-x64.tar.gz: `" + Hex + "`\n\n## Changes since v0.1.0\n\n- a fix\n";
            ReleaseInfo info = ReleaseInfo.Parse(Answer("v0.2.0", body), Asked, out string why);
            Assert.That(info, Is.Not.Null, why);
            Assert.That(info.Version.Text, Is.EqualTo("0.2.0"));
            Assert.That(info.Title, Is.EqualTo("OpenSquare 0.2.0"));
            Assert.That(info.PageUrl, Is.EqualTo("https://source.example.org/o/r/releases/tag/v0.2.0"));
            Assert.That(info.NoteDigests["OpenSquare-0.2.0-windows-x64.zip"], Is.EqualTo(Hex), "lowercased");
            Assert.That(info.NoteDigests["OpenSquare-0.2.0-linux-x64.tar.gz"], Is.EqualTo(Hex));
            Assert.That(ReleaseInfo.FirstLines(info.Notes, 2), Is.EqualTo("OpenSquare 0.2.0.\nSHA-256 of OpenSquare-0.2.0-windows-x64.zip: `" + Hex.ToUpperInvariant() + "`"));
        }

        [Test]
        public void DraftsPreReleasesAndOddTagsAreNeverOffered()
        {
            Assert.That(ReleaseInfo.Parse(Answer("v0.2.0", prerelease: true), Asked, out _), Is.Null);
            Assert.That(ReleaseInfo.Parse(Answer("v0.2.0", draft: true), Asked, out _), Is.Null);
            foreach (string tag in new[] { "0.2.0", "v0.2", "v0.2.0/../../x", "v0.2.0?x=1", "latest", null, "v0.2.0 " })
            {
                Assert.That(ReleaseInfo.Parse(Answer(tag), Asked, out string why), Is.Null, tag ?? "null");
                Assert.That(why, Is.Not.Null);
            }

            Assert.That(ReleaseInfo.Parse("<html>busy</html>", Asked, out _), Is.Null);
            Assert.That(ReleaseInfo.Parse("[1,2]", Asked, out _), Is.Null);
            Assert.That(ReleaseInfo.Parse(new string('[', 5000), Asked, out _), Is.Null, "nesting past the reader's limit");
            Assert.That(ReleaseInfo.Parse("{\"tag_name\":5}", Asked, out _), Is.Null);
        }

        [Test]
        public void HostileNotesAreKeptAsPlainShortText()
        {
            string body = "Line\u202Eevil\u0007\r\n<color=red>big</color>\t" + new string('x', 10000);
            ReleaseInfo info = ReleaseInfo.Parse(Answer("v0.2.0", body), Asked, out string why);
            Assert.That(info, Is.Not.Null, why);
            Assert.That(info.Notes.Length, Is.LessThanOrEqualTo(ReleaseInfo.MaxNotes));
            // By character: a culture's comparison ignores these, so "contains" would find them anywhere.
            Assert.That(info.Notes.IndexOf('\u202E'), Is.EqualTo(-1));
            Assert.That(info.Notes.IndexOf('\u0007'), Is.EqualTo(-1));
            Assert.That(info.Notes.IndexOf('\r'), Is.EqualTo(-1));
            Assert.That(info.Notes, Does.StartWith("Lineevil\n<color=red>big</color> x"), "tags stay as text: the card's labels do not parse them");
            Assert.That(ReleaseInfo.Plain("a\ud83d\ude00", 2, true), Is.EqualTo("a"), "no half of a surrogate pair at a cut");
        }

        [Test]
        public void TheReleasePageIsKeptOnlyOnTheHostAskedOverHttps()
        {
            Assert.That(ReleaseInfo.Parse(Answer("v0.2.0", page: "https://evil.example/o/r"), Asked, out _).PageUrl, Is.Null);
            Assert.That(ReleaseInfo.Parse(Answer("v0.2.0", page: "http://source.example.org/o/r"), Asked, out _).PageUrl, Is.Null);
            Assert.That(ReleaseInfo.Parse(Answer("v0.2.0", page: "https://user:pw@source.example.org/o/r"), Asked, out _).PageUrl, Is.Null);
            Assert.That(ReleaseInfo.Parse(Answer("v0.2.0", page: "javascript:alert(1)"), Asked, out _).PageUrl, Is.Null);
            Assert.That(ReleaseInfo.Parse(Answer("v0.2.0", page: "file:///C:/Windows"), Asked, out _).PageUrl, Is.Null);
        }

        [Test]
        public void NotesThatGiveTwoValuesForOneFileAreRefused()
        {
            string other = new string('f', 64);
            string body = "SHA-256 of OpenSquare-0.2.0-windows-x64.zip: `" + Hex + "`\nSHA-256 of OpenSquare-0.2.0-windows-x64.zip: `" + other + "`\n";
            Assert.That(ReleaseInfo.Parse(Answer("v0.2.0", body), Asked, out string why), Is.Null);
            Assert.That(why, Does.Contain("two different"));
        }

        // ---------- the files ----------

        [Test]
        public void TheFilesAreNamedAsTheReleaseToolsNameThem()
        {
            ReleaseVersion v = ReleaseVersion.Parse("0.2.0-alpha.1");
            Assert.That(ReleaseFiles.ArchiveName(v.Text, PlayerPlatform.WindowsX64), Is.EqualTo("OpenSquare-0.2.0-alpha.1-windows-x64.zip"));
            Assert.That(ReleaseFiles.ArchiveName(v.Text, PlayerPlatform.LinuxX64), Is.EqualTo("OpenSquare-0.2.0-alpha.1-linux-x64.tar.gz"));
            Assert.That(ReleaseFiles.ArchiveName(v.Text, PlayerPlatform.None), Is.Null);
            Assert.That(ReleaseFiles.SumsName(v.Text), Is.EqualTo("OpenSquare-0.2.0-alpha.1-SHA256SUMS.txt"));
            Assert.That(ReleaseFiles.Url(ReleaseFiles.DefaultDownloads + "/", v, ReleaseFiles.SumsName(v.Text)),
                Is.EqualTo("https://github.com/tiagoagueda/opensquare/releases/download/v0.2.0-alpha.1/OpenSquare-0.2.0-alpha.1-SHA256SUMS.txt"));
        }

        [Test]
        public void OnlyAnHttpsAddressIsTakenForTheServers()
        {
            foreach (string bad in new[] { "http://mirror.example/dl", "ftp://x/y", "file:///C:/x", "https://u:p@x.example/dl", "https://x.example/dl?a=1", "https://x.example/dl#f", "not an address", "", null, "https://x.example/\"dl" })
            {
                Assert.That(ReleaseFiles.CleanDownloads(bad), Is.EqualTo(ReleaseFiles.DefaultDownloads), bad ?? "null");
                Assert.That(ReleaseFiles.CleanServer(bad), Is.EqualTo(ReleaseFiles.DefaultServer), bad ?? "null");
            }

            Assert.That(ReleaseFiles.CleanDownloads(" https://mirror.example/dl/ "), Is.EqualTo("https://mirror.example/dl"));
        }

        [Test]
        public void TheChecksumFileIsReadStrictly()
        {
            string other = new string('f', 64);
            Dictionary<string, string> sums = ReleaseFiles.ParseSums(Hex + "  a.zip\n" + other.ToUpperInvariant() + " *b.tar.gz\r\n", out string why);
            Assert.That(sums, Is.Not.Null, why);
            Assert.That(sums["a.zip"], Is.EqualTo(Hex));
            Assert.That(sums["b.tar.gz"], Is.EqualTo(other));

            foreach (string bad in new[]
            {
                "", Hex + "  a.zip\n<html>", Hex + "  ../a.zip", Hex + "  a/b.zip", Hex + "  a.zip\n" + other + "  a.zip",
                Hex.Substring(1) + "  a.zip", Hex + " a.zip", Hex + "  a.zip extra", new string(' ', (int)ReleaseFiles.MaxSumsBytes + 1),
            })
            {
                Assert.That(ReleaseFiles.ParseSums(bad, out why), Is.Null, bad.Length > 100 ? "too long" : bad);
                Assert.That(why, Is.Not.Null);
            }
        }

        [Test]
        public void TheDigestMustBeInBothTheChecksumFileAndTheNotesAndTheSame()
        {
            var sums = new Dictionary<string, string> { ["a.zip"] = Hex };
            var notes = new Dictionary<string, string> { ["a.zip"] = Hex };
            Assert.That(ReleaseFiles.ExpectedDigest("a.zip", sums, notes, out _), Is.EqualTo(Hex));
            Assert.That(ReleaseFiles.ExpectedDigest("a.zip", sums, new Dictionary<string, string>(), out string why), Is.Null);
            Assert.That(why, Does.Contain("release notes"));
            Assert.That(ReleaseFiles.ExpectedDigest("a.zip", new Dictionary<string, string>(), notes, out why), Is.Null);
            Assert.That(why, Does.Contain("checksum file"));
            notes["a.zip"] = new string('f', 64);
            Assert.That(ReleaseFiles.ExpectedDigest("a.zip", sums, notes, out why), Is.Null);
            Assert.That(why, Does.Contain("different"));
        }

        // ---------- when ----------

        [Test]
        public void TheGameAsksAtMostOnceADayAndOnlyWhenAllowed()
        {
            const long now = 1_800_000_000;
            Assert.That(UpdatePolicy.ShouldCheck(true, true, false, 0, now), Is.True, "never asked");
            Assert.That(UpdatePolicy.ShouldCheck(true, true, false, now - 3600, now), Is.False, "asked an hour ago");
            Assert.That(UpdatePolicy.ShouldCheck(true, true, false, now - UpdatePolicy.CheckIntervalSeconds, now), Is.True);
            Assert.That(UpdatePolicy.ShouldCheck(true, true, false, now + 3600, now), Is.True, "a clock set back");
            Assert.That(UpdatePolicy.ShouldCheck(false, true, false, 0, now), Is.False, "turned off");
            Assert.That(UpdatePolicy.ShouldCheck(true, false, false, 0, now), Is.False, "a dev build never asks");
            Assert.That(UpdatePolicy.ShouldCheck(true, true, true, 0, now), Is.False, "a scripted launch never asks");
        }

        [Test]
        public void TheNoticeHonoursLaterAndSkip()
        {
            const long now = 1_800_000_000;
            Assert.That(UpdatePolicy.ShouldShow("0.2.0", "0.1.0", "", 0, now), Is.True);
            Assert.That(UpdatePolicy.ShouldShow("0.1.0", "0.1.0", "", 0, now), Is.False, "not newer");
            Assert.That(UpdatePolicy.ShouldShow("0.1.0", "0.2.0", "", 0, now), Is.False, "older");
            Assert.That(UpdatePolicy.ShouldShow("0.2.0", "0.1.0", "0.2.0", 0, now), Is.False, "skipped");
            Assert.That(UpdatePolicy.ShouldShow("0.3.0", "0.1.0", "0.2.0", 0, now), Is.True, "newer than the skipped one");
            long later = UpdatePolicy.RemindAfter(now);
            Assert.That(UpdatePolicy.ShouldShow("0.2.0", "0.1.0", "", later, now + 3600), Is.False, "later");
            Assert.That(UpdatePolicy.ShouldShow("0.2.0", "0.1.0", "", later, now + UpdatePolicy.RemindDays * 86400L), Is.True, "a week on");
            Assert.That(UpdatePolicy.ShouldShow("<b>9</b>", "0.1.0", "", 0, now), Is.False);
        }

        // ---------- the request ----------

        [Test]
        public void TheCheckSendsOneGetAndReadsTheAnswer()
        {
            var web = new ScriptedWeb();
            web.Pages[Asked] = (200, Answer("v0.2.0"));
            ReleaseInfo info = UpdateCheck.Fetch(web, Asked, m_Folder, CancellationToken.None, out string why);
            Assert.That(info, Is.Not.Null, why);
            Assert.That(info.Version.Text, Is.EqualTo("0.2.0"));
            Assert.That(web.Asked, Is.EqualTo(new List<string> { Asked }));
            Assert.That(web.Posts, Is.EqualTo(0), "nothing is sent but the request");
            Assert.That(web.Timeouts, Is.EqualTo(new List<int> { UpdateCheck.TimeoutSeconds }));
            Assert.That(Directory.GetFiles(m_Folder), Is.Empty, "the answer is not kept");
        }

        [Test]
        public void AnHttpServerSettingIsNotAsked()
        {
            var web = new ScriptedWeb();
            UpdateCheck.Fetch(web, "http://plain.example/latest", m_Folder, CancellationToken.None, out _);
            Assert.That(web.Asked, Is.EqualTo(new List<string> { ReleaseFiles.DefaultServer }), "the default instead (this scripted web answers nothing)");
        }

        [Test]
        public void AFailedCheckIsQuiet()
        {
            var web = new ScriptedWeb();
            Assert.That(UpdateCheck.Fetch(web, Asked, m_Folder, CancellationToken.None, out string why), Is.Null, "no answer");
            Assert.That(why, Is.Not.Null);
            web.Pages[Asked] = (404, "{}");
            Assert.That(UpdateCheck.Fetch(web, Asked, m_Folder, CancellationToken.None, out _), Is.Null, "404");
            web.Pages[Asked] = (200, Answer("v0.2.0"));
            web.TooLarge = true;
            Assert.That(UpdateCheck.Fetch(web, Asked, m_Folder, CancellationToken.None, out why), Is.Null);
            Assert.That(why, Does.Contain("too large"));
        }

        /// <summary>A web of pages kept in memory; an address it does not have is unreachable.</summary>
        internal sealed class ScriptedWeb : IHttpTransport
        {
            public readonly Dictionary<string, (int status, string body)> Pages = new Dictionary<string, (int, string)>();
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public readonly List<string> Asked = new List<string>();
            public readonly List<int> Timeouts = new List<int>();
            public readonly List<long> Limits = new List<long>();
            public int Posts;
            public bool TooLarge;

            public HttpAnswer Send(string url, string postData, string bodyPath, int timeoutSeconds, long maxBytes, CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();
                Asked.Add(url);
                Timeouts.Add(timeoutSeconds);
                Limits.Add(maxBytes);
                if (postData != null) Posts++;
                if (TooLarge) return new HttpAnswer { Status = 200, TooLarge = true };
                if (Files.TryGetValue(url, out byte[] bytes))
                {
                    if (bytes.Length > maxBytes) return new HttpAnswer { Status = 200, TooLarge = true };
                    File.WriteAllBytes(bodyPath, bytes);
                    return new HttpAnswer { Status = 200, Transferred = true };
                }

                if (!Pages.TryGetValue(url, out var page)) throw new IOException(url + ": could not connect");
                File.WriteAllText(bodyPath, page.body);
                return new HttpAnswer { Status = page.status, Transferred = true };
            }
        }

        // ---------- the support hint (#863) ----------

        [Test]
        public void TheSupportHintShowsOncePerVersionAfterHalfAnHour()
        {
            Assert.That(SupportHint.ShouldShow(29, "", "0.2.0"), Is.False, "not yet");
            Assert.That(SupportHint.ShouldShow(30, "", "0.2.0"), Is.True);
            Assert.That(SupportHint.ShouldShow(300, "0.2.0", "0.2.0"), Is.False, "once per version");
            Assert.That(SupportHint.ShouldShow(300, "0.2.0", "0.3.0"), Is.True, "a new version shows it once more");
        }

        [Test]
        public void PlaytimeIsCountedInWholeMinutesWithTheRestCarried()
        {
            double carry = 0;
            int minutes = SupportHint.AddPlay(0, 90, ref carry);
            Assert.That(minutes, Is.EqualTo(1));
            Assert.That(carry, Is.EqualTo(30).Within(1e-9));
            minutes = SupportHint.AddPlay(minutes, 30, ref carry);
            Assert.That(minutes, Is.EqualTo(2));
            Assert.That(SupportHint.AddPlay(minutes, -5, ref carry), Is.EqualTo(2), "nothing for a negative stretch");
            Assert.That(SupportHint.AddPlay(minutes, double.NaN, ref carry), Is.EqualTo(2));
            Assert.That(SupportHint.AddPlay(SupportHint.MaxMinutes, 6000, ref carry), Is.EqualTo(SupportHint.MaxMinutes), "capped");
        }
    }
}
