using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using OpenSquare.Core.Reports;

namespace ReportRelay.Tests;

/// <summary>Issue #1168: challenges bound to an address, limits kept across a restart, the attachment read once.</summary>
public class BindingTests
{
    readonly DateTimeOffset m_Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    readonly byte[] m_Key = Encoding.UTF8.GetBytes("a test key that is long enough for HMAC");

    string Answer(Altcha.Challenge c)
    {
        long n = AltchaSolver.Solve(c.Salt, c.Hash, c.MaxNumber);
        return AltchaSolver.Payload(c.Algorithm, c.Hash, n, c.Salt, c.Signature);
    }

    [Test]
    public void ASolvedChallengeWorksOnlyFromTheAddressThatAskedForIt()
    {
        var altcha = new Altcha(m_Key, 2000, TimeSpan.FromMinutes(10), () => m_Now);
        string mine = ReportLimits.KeyOf(IPAddress.Parse("203.0.113.5"));
        string other = ReportLimits.KeyOf(IPAddress.Parse("198.51.100.9"));
        string answer = Answer(altcha.Create(mine));
        Assert.That(altcha.Verify(answer, other), Is.False, "from another address");
        Assert.That(altcha.Verify(answer, ""), Is.False, "with no address");
        Assert.That(altcha.Verify(answer, mine), Is.True, "from the asking address; a refusal does not spend it");
        Assert.That(altcha.Verify(answer, mine), Is.False, "once only");
    }

    [Test]
    public void AnAddressInTheSame64BlockCountsAsTheSame()
    {
        var altcha = new Altcha(m_Key, 2000, TimeSpan.FromMinutes(10), () => m_Now);
        string asked = ReportLimits.KeyOf(IPAddress.Parse("2001:db8:1:2:aaaa::1"));
        string answered = ReportLimits.KeyOf(IPAddress.Parse("2001:db8:1:2:bbbb::7"));
        Assert.That(altcha.Verify(Answer(altcha.Create(asked)), answered), Is.True);
    }

    [Test]
    public void AnAddressSmuggledIntoTheSignatureDoesNotHelp()
    {
        var altcha = new Altcha(m_Key, 2000, TimeSpan.FromMinutes(10), () => m_Now);
        Altcha.Challenge c = altcha.Create("203.0.113.5");
        // A hash with the binding appended is not a hash: the answer is refused whoever sends it.
        string forged = AltchaSolver.Payload(c.Algorithm, c.Hash + "|198.51.100.9", 1, c.Salt, c.Signature);
        Assert.That(altcha.Verify(forged, "198.51.100.9"), Is.False);
    }
}

public class LimitsKeptTests
{
    DateTimeOffset m_Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    string m_Dir = "";

    [SetUp]
    public void Make() => m_Dir = Directory.CreateTempSubdirectory("relay-limits").FullName;

    [TearDown]
    public void Clean() => Directory.Delete(m_Dir, true);

    ReportLimits New() => new(2, 3, () => m_Now, perSenderPerDay: 1, keptForNewSenders: 1);

    [Test]
    public void ARestartKeepsTheCountsOfTheHourAndTheDay()
    {
        string file = Path.Combine(m_Dir, "state.json");
        ReportLimits before = New();
        IPAddress a = IPAddress.Parse("203.0.113.5");
        Assert.That(before.TryAttempt(a, out _), Is.True);
        Assert.That(before.TryAttempt(a, out _), Is.True);
        Assert.That(before.TryReserveDaily(a), Is.True);
        Assert.That(new LimitsStore(file, before, NullLogger.Instance).SaveIfChanged(), Is.True);

        ReportLimits after = New();
        Assert.That(new LimitsStore(file, after, NullLogger.Instance).Load(), Is.True);
        Assert.That(after.TryAttempt(a, out _), Is.False, "the hourly share is still used up");
        Assert.That(after.TryReserveDaily(a, out DailyRefusal refusal), Is.False);
        Assert.That(refusal, Is.EqualTo(DailyRefusal.Sender));
        Assert.That(after.TryReserveDaily(IPAddress.Parse("198.51.100.1")), Is.True, "others are not affected");
    }

    [Test]
    public void YesterdaysAndOldAttemptsAreLeftOut()
    {
        string file = Path.Combine(m_Dir, "state.json");
        ReportLimits before = New();
        IPAddress a = IPAddress.Parse("203.0.113.5");
        before.TryAttempt(a, out _);
        before.TryReserveDaily(a);
        new LimitsStore(file, before, NullLogger.Instance).SaveIfChanged();

        m_Now = m_Now.AddDays(1);
        ReportLimits after = New();
        new LimitsStore(file, after, NullLogger.Instance).Load();
        Assert.That(after.TryAttempt(a, out _), Is.True);
        Assert.That(after.TryReserveDaily(a), Is.True);
    }

    [Test]
    public void NothingIsWrittenWhenNothingChanged()
    {
        string file = Path.Combine(m_Dir, "state.json");
        ReportLimits limits = New();
        var store = new LimitsStore(file, limits, NullLogger.Instance);
        limits.TryAttempt(IPAddress.Loopback, out _);
        Assert.That(store.SaveIfChanged(), Is.True);
        Assert.That(store.SaveIfChanged(), Is.False);
        Assert.That(File.Exists(file + ".tmp"), Is.False, "the temporary file is moved over the real one");
    }

    [Test]
    public void ADamagedOrHostileFileIsIgnored()
    {
        string file = Path.Combine(m_Dir, "state.json");
        foreach (string text in new[] { "", "not json", "[1,2]", "{\"Format\":9}", "{\"Format\":1,\"Day\":\"2026-12-07\",\"FiledToday\":-5,\"FiledBySender\":{\"x\":-1,\"y\":2000000000},\"Attempts\":{\"z\":[-1,99999999999999999]}}" })
        {
            File.WriteAllText(file, text);
            ReportLimits limits = New();
            new LimitsStore(file, limits, NullLogger.Instance).Load();
            Assert.That(limits.TryAttempt(IPAddress.Loopback, out _), Is.True, text);
            Assert.That(limits.TryReserveDaily(IPAddress.Loopback), Is.True, text);
        }

        // Counts past what a limit allows are cut to it, never trusted.
        File.WriteAllText(file, "{\"Format\":1,\"Day\":\"2026-12-07\",\"FiledToday\":999999,\"FiledBySender\":{\"y\":2000000000},\"Attempts\":{}}");
        ReportLimits capped = New();
        new LimitsStore(file, capped, NullLogger.Instance).Load();
        Assert.That(capped.TryReserveDaily(IPAddress.Parse("198.51.100.1")), Is.False, "the day's cap holds");
    }

    [Test]
    public void AnOversizeFileIsNotRead()
    {
        string file = Path.Combine(m_Dir, "state.json");
        using (FileStream f = File.Create(file))
        {
            f.SetLength(LimitsStore.MaxFileBytes + 1);
        }

        Assert.That(new LimitsStore(file, New(), NullLogger.Instance).Load(), Is.False);
    }

    [Test]
    public void ANoWritableFolderLeavesTheLimitsInMemory()
    {
        ReportLimits limits = New();
        limits.TryAttempt(IPAddress.Loopback, out _);
        var store = new LimitsStore(Path.Combine(m_Dir, "no-such-folder", "state.json"), limits, NullLogger.Instance);
        Assert.That(store.SaveIfChanged(), Is.False);
        Assert.That(limits.TryAttempt(IPAddress.Loopback, out _), Is.True);
        Assert.That(limits.TryAttempt(IPAddress.Loopback, out _), Is.False, "still counted in memory");
    }
}

public class BodyReaderTests
{
    const string Type = "multipart/form-data; boundary=b";

    static MemoryStream Body(params string[] parts) =>
        new(Encoding.UTF8.GetBytes(string.Concat(parts) + "--b--\r\n"));

    static string Field(string name, string value) =>
        $"--b\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n";

    static string File(string name, string content) =>
        $"--b\r\nContent-Disposition: form-data; name=\"{name}\"; filename=\"f.log\"\r\nContent-Type: application/octet-stream\r\n\r\n{content}\r\n";

    [Test]
    public async Task TheAttachmentIsReadOnceWhetherOrNotTheLengthIsKnown()
    {
        string content = new('x', 5000);
        foreach (bool known in new[] { true, false })
        {
            MemoryStream body = Body(Field("title", "t"), File("attachment", content), Field("altcha", "a"));
            (ReportBody? result, BodyRefusal refusal) = await BodyReader.ReadAsync(Type, known ? body.Length : null, body, 10_000, default);
            Assert.That(refusal, Is.EqualTo(BodyRefusal.None));
            Assert.That(Encoding.UTF8.GetString(result!.Attachment.Span), Is.EqualTo(content));
            Assert.That(result.Field("title"), Is.EqualTo("t"));
            Assert.That(result.Field("altcha"), Is.EqualTo("a"), "fields after the file are read too");
        }
    }

    [Test]
    public async Task ALargeAttachmentWithNoLengthGrowsToTheCapAndNoFurther()
    {
        string big = new('y', 300_000);
        (ReportBody? ok, _) = await BodyReader.ReadAsync(Type, null, Body(File("attachment", big)), 300_000, default);
        Assert.That(ok!.Attachment.Length, Is.EqualTo(300_000));
        (ReportBody? none, BodyRefusal refusal) = await BodyReader.ReadAsync(Type, null, Body(File("attachment", big)), 299_999, default);
        Assert.That(none, Is.Null);
        Assert.That(refusal, Is.EqualTo(BodyRefusal.TooLarge));
    }

    [Test]
    public async Task HostileBodiesAreRefused()
    {
        (_, BodyRefusal r) = await BodyReader.ReadAsync(Type, null, Body(File("attachment", "a"), File("attachment", "b")), 100, default);
        Assert.That(r, Is.EqualTo(BodyRefusal.BadAttachment), "two files");
        (_, r) = await BodyReader.ReadAsync(Type, null, Body(File("other", "a")), 100, default);
        Assert.That(r, Is.EqualTo(BodyRefusal.BadAttachment), "a file under another name");
        (_, r) = await BodyReader.ReadAsync(Type, null, Body(Field("title", new string('t', BodyReader.MaxFieldBytes + 1))), 100, default);
        Assert.That(r, Is.EqualTo(BodyRefusal.Invalid), "a text field over its limit");
        (_, r) = await BodyReader.ReadAsync(Type, null, Body(Enumerable.Range(0, BodyReader.MaxSections + 1).Select(i => Field("f" + i, "v")).ToArray()), 100, default);
        Assert.That(r, Is.EqualTo(BodyRefusal.Invalid), "too many sections");
        (_, r) = await BodyReader.ReadAsync(Type, null, Body(Field(new string('n', BodyReader.MaxNameChars + 1), "v")), 100, default);
        Assert.That(r, Is.EqualTo(BodyRefusal.Invalid), "a long name");
        (_, r) = await BodyReader.ReadAsync("application/x-www-form-urlencoded", null, Body(), 100, default);
        Assert.That(r, Is.EqualTo(BodyRefusal.Invalid), "not multipart");
        (_, r) = await BodyReader.ReadAsync("multipart/form-data; boundary=" + new string('b', 200), null, Body(), 100, default);
        Assert.That(r, Is.EqualTo(BodyRefusal.Invalid), "a boundary too long");
        // A Content-Length far over the cap never sizes the buffer past the cap.
        (ReportBody? small, _) = await BodyReader.ReadAsync(Type, long.MaxValue, Body(File("attachment", "abc")), 100, default);
        Assert.That(small!.Attachment.Length, Is.EqualTo(3));
    }
}
