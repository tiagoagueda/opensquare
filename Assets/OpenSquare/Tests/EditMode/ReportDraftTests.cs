using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Reports;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The game's side of reporting without an account (issue #834): the
    /// proof of work the relay asks for, the lengths it takes, and the log
    /// tail sent with a report.
    /// </summary>
    public class ReportDraftTests
    {
        static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("x2"));
            }

            return sb.ToString();
        }

        static string HashOf(string salt, long number)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(salt + number)));
            }
        }

        [Test]
        public void TheSolverFindsTheHiddenNumber()
        {
            const string salt = "0a1b2c3d4e5f60718293a4b5?expires=1999999999";
            foreach (long secret in new long[] { 0, 7, 10, 999, 4321 })
            {
                Assert.That(AltchaSolver.Solve(salt, HashOf(salt, secret), 5000), Is.EqualTo(secret));
            }
        }

        [Test]
        public void TheSolverGivesUpPastTheLargestNumber()
        {
            const string salt = "abc?expires=1";
            Assert.That(AltchaSolver.Solve(salt, HashOf(salt, 600), 500), Is.EqualTo(-1));
            Assert.That(AltchaSolver.Solve(salt, "not hex", 500), Is.EqualTo(-1));
            Assert.That(AltchaSolver.Solve("", HashOf(salt, 1), 500), Is.EqualTo(-1));
        }

        [Test]
        public void ThePayloadIsBase64Json()
        {
            string payload = AltchaSolver.Payload("SHA-256", "ab", 12, "s\"a\\lt?expires=5", "cd");
            string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            Assert.That(json, Is.EqualTo("{\"algorithm\":\"SHA-256\",\"challenge\":\"ab\",\"number\":12,\"salt\":\"s\\\"a\\\\lt?expires=5\",\"signature\":\"cd\"}"));
        }

        [Test]
        public void TheFormTakesWhatTheRelayTakes()
        {
            Assert.That(ReportDraft.CanSend("Crash", "It crashed on load.", ""), Is.True);
            Assert.That(ReportDraft.CanSend("Bug", "It crashed on load.", ""), Is.False, "title too short");
            Assert.That(ReportDraft.CanSend(new string('x', ReportDraft.TitleMax + 1), "It crashed on load.", ""), Is.False);
            Assert.That(ReportDraft.CanSend("Crash", "   short   ", ""), Is.False, "description too short");
            Assert.That(ReportDraft.CanSend("Crash", new string('x', ReportDraft.DescriptionMax + 1), ""), Is.False);
            Assert.That(ReportDraft.CanSend("Crash", "It crashed on load.", new string('x', ReportDraft.ContactMax + 1)), Is.False);
            Assert.That(ReportDraft.Cut("  abcdef  ", 3), Is.EqualTo("abc"));
        }

        [Test]
        public void TheLogHidesTheHomeFolderAndDropsControlCharacters()
        {
            string log = "Loading C:\\Users\\Alice\\AppData\\x.json\nbell\a and nul\0 kept\tthe tab\n/home/alice/.config ok";
            string clean = ReportDraft.CleanLog(log, "C:\\Users\\Alice", 10_000);
            Assert.That(clean, Does.Not.Contain("Alice"));
            Assert.That(clean, Does.Contain("~\\AppData\\x.json"));
            Assert.That(clean, Does.Contain("bell and nul kept\tthe tab"));

            Assert.That(ReportDraft.CleanLog("/home/alice/.config/x", "/home/alice", 10_000), Is.EqualTo("~/.config/x"));
        }

        [Test]
        public void TheLogKeepsItsEndWithinTheSize()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 500; i++)
            {
                sb.Append("line ").Append(i).Append(" \u00E9\n");
            }

            sb.Append("the last line");
            string clean = ReportDraft.CleanLog(sb.ToString(), null, 1000);
            Assert.That(Encoding.UTF8.GetByteCount(clean), Is.LessThanOrEqualTo(1000));
            Assert.That(clean, Does.EndWith("the last line"));
            Assert.That(clean, Does.StartWith("line "), "cut at a line");
        }

        [Test]
        public void TheLogTailReadsTheLastLines()
        {
            string path = Path.Combine(Path.GetTempPath(), "opensquare-report-test-" + Guid.NewGuid().ToString("N") + ".log");
            try
            {
                File.WriteAllText(path, "one\ntwo\nthree\nfour\n");
                Assert.That(ReportDraft.LogTail(path, null, 2), Is.EqualTo("three\nfour"));
                Assert.That(ReportDraft.LogTail(path + ".missing", null), Is.Empty);

                // Seeking back from the end: the line cut in the middle is left out.
                File.WriteAllText(path, "aaaaaaaaaa\nbbbb\ncccc\n");
                Assert.That(ReportDraft.LogTail(path, null, 100, 12), Is.EqualTo("bbbb\ncccc"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        static string LongLog(int lines)
        {
            var sb = new StringBuilder();
            sb.Append("GfxDevice: the graphics card\n");
            for (int i = 1; i < lines; i++)
            {
                sb.Append("line ").Append(i).Append('\n');
            }

            return sb.ToString();
        }

        [Test]
        public void TheLogKeepsItsStartAndItsEnd()
        {
            string path = Path.Combine(Path.GetTempPath(), "opensquare-report-test-" + Guid.NewGuid().ToString("N") + ".log");
            try
            {
                File.WriteAllText(path, LongLog(5000));
                string log = ReportDraft.LogHeadAndTail(path, null, maxLines: 100, maxBytes: 8 * 1024, headLines: 10);
                string[] lines = log.Split('\n');
                Assert.That(lines[0], Is.EqualTo("GfxDevice: the graphics card"), "the start, where the machine is named");
                Assert.That(lines[9], Is.EqualTo("line 9"));
                Assert.That(lines[10], Is.EqualTo(ReportDraft.CutLine));
                Assert.That(lines[lines.Length - 1], Is.EqualTo("line 4999"), "the end");
                Assert.That(lines.Length, Is.EqualTo(10 + 1 + 100));
                Assert.That(Encoding.UTF8.GetByteCount(log), Is.LessThanOrEqualTo(8 * 1024));

                // A short log comes whole, without the cut line.
                File.WriteAllText(path, LongLog(30));
                log = ReportDraft.LogHeadAndTail(path, null, headLines: 10);
                Assert.That(log, Does.Not.Contain(ReportDraft.CutLine));
                Assert.That(log.Split('\n').Length, Is.EqualTo(30));

                // A long log within the bytes but past the lines: cut, with the line saying so.
                File.WriteAllText(path, LongLog(300));
                log = ReportDraft.LogHeadAndTail(path, null, maxLines: 50, headLines: 10);
                Assert.That(log, Does.Contain(ReportDraft.CutLine));
                Assert.That(log.Split('\n').Length, Is.EqualTo(10 + 1 + 50));

                Assert.That(ReportDraft.LogHeadAndTail(path + ".missing", null), Is.Empty);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void TheLastSessionsLogComesAfterACrash()
        {
            Assert.That(ReportDraft.PreviousLogPath(Path.Combine("logs", "Player.log")), Is.EqualTo(Path.Combine("logs", "Player-prev.log")));
            Assert.That(ReportDraft.Attachment("now", null), Is.EqualTo("now"));
            string both = ReportDraft.Attachment("now", "before");
            Assert.That(both, Does.Contain("now"));
            Assert.That(both, Does.Contain("before"));
            Assert.That(both.IndexOf("now", StringComparison.Ordinal), Is.LessThan(both.IndexOf("before", StringComparison.Ordinal)));
            string huge = new string('x', ReportDraft.LogBytes * 2);
            Assert.That(Encoding.UTF8.GetByteCount(ReportDraft.Attachment(huge, huge)), Is.LessThanOrEqualTo(ReportDraft.AttachmentBytes));
            Assert.That(ReportDraft.AttachmentBytes, Is.LessThan(2 * 1024 * 1024), "under the relay's largest attachment");
        }

        [Test]
        public void AMarkerLeftBehindMeansTheLastSessionDidNotEndCleanly()
        {
            string folder = Path.Combine(Path.GetTempPath(), "opensquare-marker-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Assert.That(SessionMarker.Begin(folder), Is.False, "the first session");
                SessionMarker.End(folder);
                Assert.That(SessionMarker.Begin(folder), Is.False, "the last one quit");
                Assert.That(SessionMarker.Begin(folder), Is.True, "the last one never quit");
                SessionMarker.End(folder);
                SessionMarker.End(folder);
                Assert.That(File.Exists(Path.Combine(folder, SessionMarker.FileName)), Is.False);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void TheSameExceptionIsWrittenAFewTimesThenCounted()
        {
            var tally = new ErrorTally();
            Assert.That(tally.TakeNotice(), Is.False, "nothing went wrong yet");
            string key = ErrorTally.KeyOf("System.NullReferenceException", "  at Traffic.Tick () [0x0001]\n  at World.Update ()");
            Assert.That(key, Is.EqualTo(ErrorTally.KeyOf("System.NullReferenceException", "at Traffic.Tick () [0x0001]")), "the first frame names it");
            for (int i = 1; i < ErrorTally.TracesKept; i++)
            {
                Assert.That(tally.Count(key), Is.EqualTo(ErrorTally.Verdict.Write));
            }

            Assert.That(tally.Count(key), Is.EqualTo(ErrorTally.Verdict.WriteThenHide));
            Assert.That(tally.Count(key), Is.EqualTo(ErrorTally.Verdict.Hide));
            Assert.That(tally.Count("another|place"), Is.EqualTo(ErrorTally.Verdict.Write), "another exception is written");
            Assert.That(tally.Total, Is.EqualTo(ErrorTally.TracesKept + 2));
            Assert.That(tally.CountOf(key), Is.EqualTo(ErrorTally.TracesKept + 1));
            Assert.That(tally.TakeNotice(), Is.True, "asked once");
            Assert.That(tally.TakeNotice(), Is.False);

            // A flood of different exceptions cannot grow the table without end.
            for (int i = 0; i < ErrorTally.MaxKinds * 2; i++) tally.Count("kind " + i);
            Assert.That(tally.CountOf("kind " + (ErrorTally.MaxKinds * 2 - 1)), Is.EqualTo(0));
        }
    }
}
