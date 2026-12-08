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
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
