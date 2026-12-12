using System.Net;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Reports;

namespace ReportRelay.Tests;

public class AltchaTests
{
    DateTimeOffset m_Now;
    readonly byte[] m_Key = Encoding.UTF8.GetBytes("a test key that is long enough for HMAC");

    [SetUp]
    public void Reset() => m_Now = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    Altcha Make(int maxNumber = 2000) => new(m_Key, maxNumber, TimeSpan.FromMinutes(10), () => m_Now);

    /// <summary>Answers a challenge with the game's own solver.</summary>
    static string Answer(Altcha.Challenge c, long? number = null)
    {
        long n = number ?? AltchaSolver.Solve(c.Salt, c.Hash, c.MaxNumber);
        Assert.That(n, Is.GreaterThanOrEqualTo(0), "the game's solver finds the number");
        return AltchaSolver.Payload(c.Algorithm, c.Hash, n, c.Salt, c.Signature);
    }

    [Test]
    public void TheGamesAnswerIsTakenOnce()
    {
        Altcha altcha = Make();
        Altcha.Challenge challenge = altcha.Create();
        string answer = Answer(challenge);
        Assert.That(altcha.Verify(answer), Is.True);
        Assert.That(altcha.Verify(answer), Is.False, "a replay is refused");
        Assert.That(altcha.Verify(Answer(altcha.Create())), Is.True, "a new challenge works");
    }

    [Test]
    public void AnExpiredAnswerIsRefused()
    {
        Altcha altcha = Make();
        string answer = Answer(altcha.Create());
        m_Now = m_Now.AddMinutes(11);
        Assert.That(altcha.Verify(answer), Is.False);
    }

    [Test]
    public void AWrongOrForgedAnswerIsRefused()
    {
        Altcha altcha = Make();
        Altcha.Challenge c = altcha.Create();
        long n = AltchaSolver.Solve(c.Salt, c.Hash, c.MaxNumber);
        Assert.That(altcha.Verify(AltchaSolver.Payload(c.Algorithm, c.Hash, n + 1, c.Salt, c.Signature)), Is.False, "wrong number");
        Assert.That(altcha.Verify(AltchaSolver.Payload(c.Algorithm, c.Hash, n, c.Salt, new string('0', 64))), Is.False, "forged signature");

        // A challenge made up by the client, with a far expiry, is not signed by the relay.
        string salt = "00?expires=" + m_Now.AddMinutes(5).ToUnixTimeSeconds();
        string hash = Altcha.Hash(salt, 1);
        Assert.That(altcha.Verify(AltchaSolver.Payload("SHA-256", hash, 1, salt, c.Signature)), Is.False, "unsigned challenge");

        // Another relay's key.
        var other = new Altcha(Encoding.UTF8.GetBytes("another key, long enough for the HMAC too"), 2000, TimeSpan.FromMinutes(10), () => m_Now);
        Assert.That(altcha.Verify(Answer(other.Create())), Is.False, "another key");

        Assert.That(altcha.Verify(null), Is.False);
        Assert.That(altcha.Verify("not base64!"), Is.False);
        Assert.That(altcha.Verify(Convert.ToBase64String(Encoding.UTF8.GetBytes("[1,2]"))), Is.False);
        Assert.That(altcha.Verify(new string('A', Altcha.MaxPayloadChars + 4)), Is.False);
        Assert.That(altcha.Verify(Answer(c, n)), Is.True, "the right answer still works");
    }

    [Test]
    public void AChallengeLastsNoLongerThanItsTtl()
    {
        Altcha altcha = Make();
        Altcha.Challenge c = altcha.Create();
        Assert.That(c.Salt, Does.Contain("?expires=" + m_Now.AddMinutes(10).ToUnixTimeSeconds()));
        Assert.That(c.MaxNumber, Is.EqualTo(2000));
        Assert.That(c.Algorithm, Is.EqualTo("SHA-256"));
    }
}

public class LimitTests
{
    DateTimeOffset m_Now;

    [SetUp]
    public void Reset() => m_Now = new DateTimeOffset(2026, 12, 7, 23, 0, 0, TimeSpan.Zero);

    [Test]
    public void AnAddressGetsItsShareEachHour()
    {
        var limits = new ReportLimits(3, 100, () => m_Now);
        IPAddress a = IPAddress.Parse("203.0.113.7"), b = IPAddress.Parse("203.0.113.8");
        for (int i = 0; i < 3; i++)
        {
            Assert.That(limits.TryAttempt(a, out _), Is.True);
            m_Now = m_Now.AddMinutes(1);
        }

        Assert.That(limits.TryAttempt(a, out TimeSpan retry), Is.False);
        Assert.That(retry, Is.EqualTo(TimeSpan.FromMinutes(57)), "until the first attempt is an hour old");
        Assert.That(limits.TryAttempt(b, out _), Is.True, "another address is counted apart");

        m_Now = m_Now.AddMinutes(58);
        Assert.That(limits.TryAttempt(a, out _), Is.True, "the oldest left the hour");
    }

    [Test]
    public void AnIpv6HomeCountsAsOne()
    {
        var limits = new ReportLimits(1, 100, () => m_Now);
        Assert.That(limits.TryAttempt(IPAddress.Parse("2001:db8:1:2::1"), out _), Is.True);
        Assert.That(limits.TryAttempt(IPAddress.Parse("2001:db8:1:2:ffff::9"), out _), Is.False, "same /64");
        Assert.That(limits.TryAttempt(IPAddress.Parse("2001:db8:1:3::1"), out _), Is.True, "another /64");
        Assert.That(ReportLimits.KeyOf(IPAddress.Parse("::ffff:198.51.100.4")), Is.EqualTo("198.51.100.4"));
    }

    [Test]
    public void TheDailyCapHoldsUntilMidnight()
    {
        var limits = new ReportLimits(100, 2, () => m_Now);
        Assert.That(limits.TryReserveDaily(), Is.True);
        Assert.That(limits.TryReserveDaily(), Is.True);
        Assert.That(limits.TryReserveDaily(), Is.False);
        limits.ReleaseDaily();
        Assert.That(limits.TryReserveDaily(), Is.True, "a report that failed gives its place back");
        Assert.That(limits.TryReserveDaily(), Is.False);
        Assert.That(limits.UntilTomorrow(), Is.EqualTo(TimeSpan.FromHours(1)));

        m_Now = m_Now.AddHours(1);
        Assert.That(limits.TryReserveDaily(), Is.True, "a new UTC day");
    }

    [Test]
    public void OneSenderCannotTakeTheWholeDay()
    {
        // The scan's scenario (issue #1062): just after midnight, 17 addresses
        // post 6 reports each against a cap of 100. Each files its 5, and the
        // last 25 places stay for addresses that have not filed today.
        m_Now = new DateTimeOffset(2026, 12, 8, 0, 0, 1, TimeSpan.Zero);
        var limits = new ReportLimits(6, 100, () => m_Now, perSenderPerDay: 5, keptForNewSenders: 25);
        int filed = 0;
        var refusals = new List<DailyRefusal>();
        for (int a = 0; a < 17; a++)
        {
            IPAddress attacker = IPAddress.Parse("198.51.100." + (a + 1));
            for (int i = 0; i < 6; i++)
            {
                if (limits.TryReserveDaily(attacker, out DailyRefusal refusal)) filed++;
                else refusals.Add(refusal);
            }
        }

        // 15 addresses file 5 each (75); from then on only a sender new today
        // may file, so the last two attackers get one each.
        Assert.That(filed, Is.EqualTo(77));
        Assert.That(refusals, Has.Member(DailyRefusal.Sender));
        Assert.That(refusals, Has.Member(DailyRefusal.Day));
        Assert.That(limits.DayIsFull, Is.False);

        for (int p = 0; p < 23; p++)
        {
            Assert.That(limits.TryReserveDaily(IPAddress.Parse("203.0.113." + (p + 1)), out _), Is.True, "a player who has not filed today");
        }

        Assert.That(limits.DayIsFull, Is.True);
        Assert.That(limits.TryReserveDaily(IPAddress.Parse("203.0.113.200"), out DailyRefusal last), Is.False);
        Assert.That(last, Is.EqualTo(DailyRefusal.Day));
    }

    [Test]
    public void ASendersShareIsGivenBackAndRenewedEachDay()
    {
        var limits = new ReportLimits(100, 100, () => m_Now, perSenderPerDay: 2);
        IPAddress a = IPAddress.Parse("2001:db8:1:2::1");
        Assert.That(limits.TryReserveDaily(a, out _), Is.True);
        Assert.That(limits.TryReserveDaily(IPAddress.Parse("2001:db8:1:2::99"), out _), Is.True, "same /64");
        Assert.That(limits.TryReserveDaily(a, out DailyRefusal refusal), Is.False);
        Assert.That(refusal, Is.EqualTo(DailyRefusal.Sender));
        limits.ReleaseDaily(a);
        Assert.That(limits.TryReserveDaily(a, out _), Is.True, "a report that failed gives its place back");
        m_Now = m_Now.AddHours(1);
        Assert.That(limits.TryReserveDaily(a, out _), Is.True, "a new UTC day");
    }
}

public class RuleTests
{
    const int Max = 1024;

    static RawReport Raw(string title = "The game crashes", string description = "It crashes when I load a city.", string? contact = null, byte[]? attachment = null) =>
        new() { Title = title, Description = description, Contact = contact, Version = "0.1.0", Platform = "WindowsPlayer", Attachment = attachment };

    [Test]
    public void LengthsAreChecked()
    {
        Assert.That(ReportRules.Validate(Raw(), Max, out _), Is.Not.Null);
        string? error;
        Assert.That(ReportRules.Validate(Raw(title: "Bug"), Max, out error), Is.Null);
        Assert.That(error, Is.EqualTo("title"));
        Assert.That(ReportRules.Validate(Raw(title: new string('x', ReportRules.TitleMax + 1)), Max, out error), Is.Null);
        Assert.That(error, Is.EqualTo("title"));
        Assert.That(ReportRules.Validate(Raw(description: "   short\n\n "), Max, out error), Is.Null);
        Assert.That(error, Is.EqualTo("description"));
        Assert.That(ReportRules.Validate(Raw(description: new string('x', ReportRules.DescriptionMax + 1)), Max, out error), Is.Null);
        Assert.That(error, Is.EqualTo("description"));
        Assert.That(ReportRules.Validate(Raw(contact: new string('x', ReportRules.ContactMax + 1)), Max, out error), Is.Null);
        Assert.That(error, Is.EqualTo("contact"));
    }

    [Test]
    public void TheGameUsesTheSameLengths()
    {
        Assert.That(ReportDraftLengths(), Is.EqualTo((ReportRules.TitleMin, ReportRules.TitleMax, ReportRules.DescriptionMin, ReportRules.DescriptionMax, ReportRules.ContactMax, ReportRules.VersionMax, ReportRules.PlatformMax)));
    }

    /// <summary>The game's lengths, read from its source so the relay need not link it.</summary>
    static (int, int, int, int, int, int, int) ReportDraftLengths()
    {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..", "..", "..", "Assets", "OpenSquare", "Core", "Reports", "ReportDraft.cs");
        string source = File.ReadAllText(path);
        int Const(string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(source, $@"const int {name} = (\d+);");
            Assert.That(m.Success, Is.True, name);
            return int.Parse(m.Groups[1].Value);
        }

        return (Const("TitleMin"), Const("TitleMax"), Const("DescriptionMin"), Const("DescriptionMax"), Const("ContactMax"), Const("VersionMax"), Const("PlatformMax"));
    }

    [Test]
    public void TextIsCleaned()
    {
        Report? report = ReportRules.Validate(Raw(title: "  Crash\r\n on\tload \u202Egnp.exe ", description: "Line one\r\nLine two\u0007\u202E\n\n", contact: " me@example.org\n"), Max, out _);
        Assert.That(report, Is.Not.Null);
        Assert.That(report!.Title, Is.EqualTo("Crash on load gnp.exe"));
        Assert.That(report.Description, Is.EqualTo("Line one\nLine two"));
        Assert.That(report.Contact, Is.EqualTo("me@example.org"));
    }

    [Test]
    public void ALogIsText()
    {
        Report? report = ReportRules.Validate(Raw(attachment: Encoding.UTF8.GetBytes("\uFEFFLoaded \u00E9\r\n\tok\n")), Max, out _);
        Assert.That(report!.AttachmentKind, Is.EqualTo(AttachmentKind.Log));
        Assert.That(report.LogText, Is.EqualTo("Loaded \u00E9\r\n\tok\n"));

        string? error;
        Assert.That(ReportRules.Validate(Raw(attachment: new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03 }), Max, out error), Is.Null, "an executable");
        Assert.That(error, Is.EqualTo("attachment-type"));
        Assert.That(ReportRules.Validate(Raw(attachment: new byte[] { 0x61, 0xC3, 0x28 }), Max, out error), Is.Null, "broken UTF-8");
        Assert.That(error, Is.EqualTo("attachment-type"));
        Assert.That(ReportRules.Validate(Raw(attachment: Encoding.UTF8.GetBytes("<html>\u001b[31m")), Max, out error), Is.Null, "escape codes");
        Assert.That(error, Is.EqualTo("attachment-type"));
        Assert.That(ReportRules.Validate(Raw(attachment: new byte[Max + 1]), Max, out error), Is.Null);
        Assert.That(error, Is.EqualTo("too-large"));
    }

    [Test]
    public void ALargeLogIsCheckedWithoutBecomingText()
    {
        byte[] big = Encoding.UTF8.GetBytes(new string('y', 4000) + "\u00E9\n");
        Assert.That(ReportRules.Classify(big, 1024, out string? text), Is.EqualTo(AttachmentKind.Log));
        Assert.That(text, Is.Null, "only logs written into the issue become text");
        Assert.That(ReportRules.Classify(big, big.Length, out text), Is.EqualTo(AttachmentKind.Log));
        Assert.That(text, Has.Length.EqualTo(4002));

        byte[] broken = (byte[])big.Clone();
        broken[2000] = 0xC3;
        broken[2001] = 0x28;
        Assert.That(ReportRules.Classify(broken, 1024, out _), Is.EqualTo(AttachmentKind.None), "broken UTF-8 in the middle");
        byte[] c1 = Encoding.UTF8.GetBytes(new string('y', 3000) + "\u0085");
        Assert.That(ReportRules.Classify(c1, 1024, out _), Is.EqualTo(AttachmentKind.None), "a C1 control character");
        Assert.That(ReportRules.Classify(new byte[] { 0x61, 0xE2, 0x82 }, 1, out _), Is.EqualTo(AttachmentKind.None), "cut short");

        Report? report = ReportRules.Validate(Raw(attachment: big), 8192, 1024, out _);
        Assert.That(report!.AttachmentKind, Is.EqualTo(AttachmentKind.Log));
        Assert.That(report.LogText, Is.Null);
    }

    internal static byte[] Save(int format = 1, int header = 4, int extra = 20)
    {
        var bytes = new List<byte>(Encoding.ASCII.GetBytes("OSSV"));
        bytes.AddRange(BitConverter.GetBytes(format));
        bytes.AddRange(BitConverter.GetBytes(header));
        bytes.AddRange(new byte[Math.Max(0, header) + extra]);
        return bytes.ToArray();
    }

    [Test]
    public void ASaveIsKnownByItsHeader()
    {
        Assert.That(ReportRules.Classify(Save(), out _), Is.EqualTo(AttachmentKind.Save));
        Assert.That(ReportRules.Classify(Save(format: 0), out _), Is.EqualTo(AttachmentKind.None));
        Assert.That(ReportRules.Classify(Save(header: -1), out _), Is.EqualTo(AttachmentKind.None));
        byte[] cut = Save(header: 100, extra: 0)[..50];
        Assert.That(ReportRules.Classify(cut, out _), Is.EqualTo(AttachmentKind.None), "shorter than its header says");
    }
}

public class IssueTextTests
{
    static Report Report(string title = "Crash", string description = "It crashed.", string contact = "", string? log = null) => new()
    {
        Title = title,
        Description = description,
        Contact = contact,
        Version = "0.1.0",
        Platform = "Linux",
        Source = "game",
        AttachmentKind = log == null ? AttachmentKind.None : AttachmentKind.Log,
        LogText = log,
    };

    [Test]
    public void OneLineFieldsCannotBeMarkup()
    {
        string body = IssueText.Body(Report(contact: "<img src=x onerror=alert(1)> [x](javascript:y) **b**"), null, false);
        Assert.That(body, Does.Not.Match(@"(?<!\\)<img"), "every < is escaped");
        Assert.That(body, Does.Contain("\\<img src\\=x onerror\\=alert\\(1\\)\\> \\[x\\]\\(javascript\\:y\\) \\*\\*b\\*\\*"));
    }

    [Test]
    public void MentionsAndReferencesAreBroken()
    {
        Report r = Report(title: "Ping @tiagoagueda about #12", description: "cc @someone, fixes #3 and !4\nmail a@b.c", contact: "@me");
        string title = IssueText.Title(r);
        // Ordinal: NUnit's culture-aware Contain overlooks the zero-width space.
        Assert.That(title.Contains("@tiagoagueda", StringComparison.Ordinal), Is.False);
        Assert.That(title.Contains("@\u200Btiagoagueda", StringComparison.Ordinal), Is.True);
        Assert.That(title.Contains("#\u200B12", StringComparison.Ordinal), Is.True);
        string body = IssueText.Body(r, null, false);
        foreach (string live in new[] { "@someone", "#3", "!4", "@me" })
        {
            Assert.That(body.Contains(live, StringComparison.Ordinal), Is.False, live);
        }

        Assert.That(body.Contains("fixes #\u200B3 and !\u200B4", StringComparison.Ordinal), Is.True);
    }

    [Test]
    public void TheDescriptionCannotCloseItsBlock()
    {
        string description = "before\n````\n</details><script>x</script>\n``` more";
        string body = IssueText.Body(Report(description: description), null, false);
        Assert.That(body, Does.Contain("`````text\n" + description + "\n`````\n"), "the fence is longer than any run inside");
    }

    [Test]
    public void ALogIsWrittenInOrNamed()
    {
        string inline = IssueText.Body(Report(log: "Loaded\n"), "Loaded\n", false);
        Assert.That(inline, Does.Contain("<details><summary>Log</summary>"));
        Assert.That(inline, Does.Contain("```text\nLoaded\n```"));

        Report attached = Report(log: "big");
        Assert.That(IssueText.Body(attached, null, true), Does.Contain("A log is attached."));
        Assert.That(IssueText.Body(attached, null, false), Does.Contain("could not be attached"));
    }
}
