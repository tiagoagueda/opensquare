using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using OpenSquare.Core.Reports;

namespace ReportRelay.Tests;

/// <summary>The whole relay, from a form post to the calls it makes to a fake Forgejo.</summary>
public class EndpointTests
{
    const string Token = "secret-bot-token-0123456789";

    /// <summary>Forgejo as far as the relay sees it; it records every call.</summary>
    sealed class FakeForgejo : HttpMessageHandler
    {
        public readonly ConcurrentQueue<(HttpMethod Method, string Path, string Auth, string Body)> Calls = new();
        public bool RefuseIssues;
        public bool RefuseAssets;

        /// <summary>When set, filing an issue waits for it: reports stay in flight.</summary>
        public TaskCompletionSource? Hold;
        public int Waiting;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            string path = request.RequestUri!.PathAndQuery;
            Calls.Enqueue((request.Method, path, request.Headers.Authorization?.ToString() ?? "", body));
            if (request.Method == HttpMethod.Get && path.StartsWith("/api/v1/repos/bot-owner/triage/labels", StringComparison.Ordinal))
            {
                string json = path.Contains("page=1&") ? "[{\"id\":11,\"name\":\"source/anonymous\"},{\"id\":12,\"name\":\"needs-triage\"},{\"id\":13,\"name\":\"type/bug\"}]" : "[]";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }

            if (request.Method == HttpMethod.Post && path == "/api/v1/repos/bot-owner/triage/issues")
            {
                if (Hold != null)
                {
                    Interlocked.Increment(ref Waiting);
                    await Hold.Task;
                }

                return RefuseIssues
                    ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    : new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{\"number\":42}", Encoding.UTF8, "application/json") };
            }

            if (request.Method == HttpMethod.Post && path.StartsWith("/api/v1/repos/bot-owner/triage/issues/42/assets", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(RefuseAssets ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.Created) { Content = new StringContent("{}") };
            }

            if (request.Method == HttpMethod.Patch && path == "/api/v1/repos/bot-owner/triage/issues/42")
            {
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{}") };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        public List<(HttpMethod Method, string Path, string Auth, string Body)> Posts(string pathStart) =>
            Calls.Where(c => c.Method != HttpMethod.Get && c.Path.StartsWith(pathStart, StringComparison.Ordinal)).ToList();
    }

    /// <summary>Every log line the relay writes, to check the token never appears.</summary>
    sealed class LogSink : ILoggerProvider
    {
        public readonly ConcurrentQueue<string> Lines = new();
        public ILogger CreateLogger(string categoryName) => new Logger(this);
        public void Dispose() { }

        sealed class Logger(LogSink sink) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                sink.Lines.Enqueue(formatter(state, exception) + " " + exception);
        }
    }

    FakeForgejo m_Forgejo = null!;
    LogSink m_Logs = null!;
    WebApplication m_App = null!;
    HttpClient m_Client = null!;

    async Task Start(int perHour = 50, int dailyCap = 50, int maxAttachment = 64 * 1024, int inlineLog = 1024,
        int perDay = 1000, int keptForNew = 0, int inFlight = 8, double uploadSeconds = 120)
    {
        m_Forgejo = new FakeForgejo();
        m_Logs = new LogSink();
        var options = new RelayOptions
        {
            ForgejoUrl = new Uri("http://forgejo.test:3000/"),
            Owner = "bot-owner",
            Repo = "triage",
            Token = Token,
            AltchaMaxNumber = 2000,
            PerIpPerHour = perHour,
            DailyCap = dailyCap,
            MaxAttachmentBytes = maxAttachment,
            InlineLogBytes = inlineLog,
            PerIpPerDay = perDay,
            DailyKeptForNewSenders = keptForNew,
            MaxConcurrentReports = inFlight,
            UploadTimeout = TimeSpan.FromSeconds(uploadSeconds),
        };
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Trace);
        builder.Logging.AddProvider(m_Logs);
        m_App = RelayApp.Build(builder, options, m_Forgejo);
        await m_App.StartAsync();
        m_Client = m_App.GetTestClient();
    }

    [TearDown]
    public async Task Stop()
    {
        if (m_App != null)
        {
            await m_App.DisposeAsync();
        }

        Assert.That(m_Logs.Lines.Any(l => l.Contains(Token, StringComparison.Ordinal)), Is.False, "the token never reaches the log");
    }

    async Task<string> Solve()
    {
        Altcha.Challenge? c = await m_Client.GetFromJsonAsync<Altcha.Challenge>("/api/challenge");
        long n = AltchaSolver.Solve(c!.Salt, c.Hash, c.MaxNumber);
        return AltchaSolver.Payload(c.Algorithm, c.Hash, n, c.Salt, c.Signature);
    }

    async Task<HttpResponseMessage> Post(string? altcha, string title = "The game crashes", string description = "It crashes when I load my city.", byte[]? attachment = null, string? fetchSite = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(title), "title" },
            { new StringContent(description), "description" },
            { new StringContent("me@example.org"), "contact" },
            { new StringContent("0.1.0 (0.1.0, Unity 6000.0)"), "version" },
            { new StringContent("WindowsPlayer; Windows 11; GPU"), "platform" },
            { new StringContent("game"), "source" },
        };
        if (altcha != null)
        {
            form.Add(new StringContent(altcha), "altcha");
        }

        if (attachment != null)
        {
            form.Add(new ByteArrayContent(attachment), "attachment", "Player.log");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/report") { Content = form };
        if (fetchSite != null)
        {
            request.Headers.Add("Sec-Fetch-Site", fetchSite);
        }

        return await m_Client.SendAsync(request);
    }

    /// <summary>A body that sends its first bytes, then nothing for a long time.</summary>
    sealed class StalledContent : HttpContent
    {
        public StalledContent() => Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=b");

        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes("--b\r\nContent-Disposition: form-data; name=\"title\"\r\n\r\nSlow"));
            await stream.FlushAsync();
            await Task.Delay(TimeSpan.FromSeconds(30));
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    static async Task<string> ErrorOf(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString()!;

    [Test]
    public async Task AReportBecomesALabelledIssue()
    {
        await Start();
        HttpResponseMessage response = await Post(await Solve(), title: "Crash <b>@tiagoagueda</b>");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        JsonElement answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.That(answer.GetProperty("ok").GetBoolean(), Is.True);
        Assert.That(answer.GetProperty("number").GetInt64(), Is.EqualTo(42));

        var issue = m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues").Single();
        Assert.That(issue.Auth, Is.EqualTo("token " + Token));
        JsonElement sent = JsonDocument.Parse(issue.Body).RootElement;
        Assert.That(sent.GetProperty("labels").EnumerateArray().Select(e => e.GetInt64()), Is.EqualTo(new long[] { 11, 12 }));
        Assert.That(sent.GetProperty("title").GetString(), Is.EqualTo("Crash <b>@\u200Btiagoagueda</b>"));
        string body = sent.GetProperty("body").GetString()!;
        Assert.That(body, Does.Contain("It crashes when I load my city."));
        Assert.That(body, Does.Contain("in the game"));
        Assert.That(body, Does.Contain("me\\@\u200Bexample\\.org"));
    }

    [Test]
    public async Task WithoutTheProofOfWorkNothingIsFiled()
    {
        await Start();
        HttpResponseMessage response = await Post(null);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await ErrorOf(response), Is.EqualTo("proof"));

        string answer = await Solve();
        Assert.That((await Post(answer)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await Post(answer)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), "one answer, one report");
        Assert.That(m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task OneAddressIsLimited()
    {
        await Start(perHour: 2);
        Assert.That((await Post(await Solve())).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await Post(null)).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), "a failed attempt counts too");
        HttpResponseMessage third = await Post(await Solve());
        Assert.That(third.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(await ErrorOf(third), Is.EqualTo("rate-limited"));
        Assert.That(third.Headers.RetryAfter, Is.Not.Null);
    }

    [Test]
    public async Task TheDailyCapHolds()
    {
        await Start(dailyCap: 1);
        Assert.That((await Post(await Solve())).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        HttpResponseMessage second = await Post(await Solve());
        Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(await ErrorOf(second), Is.EqualTo("daily-cap"));
    }

    [Test]
    public async Task AFailedFilingGivesItsPlaceBack()
    {
        await Start(dailyCap: 1);
        m_Forgejo.RefuseIssues = true;
        HttpResponseMessage failed = await Post(await Solve());
        Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
        Assert.That(await ErrorOf(failed), Is.EqualTo("upstream"));
        m_Forgejo.RefuseIssues = false;
        Assert.That((await Post(await Solve())).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task InvalidReportsAreRefused()
    {
        await Start();
        HttpResponseMessage shortTitle = await Post(await Solve(), title: "Bug");
        Assert.That(shortTitle.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(JsonDocument.Parse(await shortTitle.Content.ReadAsStringAsync()).RootElement.GetProperty("field").GetString(), Is.EqualTo("title"));

        HttpResponseMessage binary = await Post(await Solve(), attachment: new byte[] { 0x7F, 0x45, 0x4C, 0x46, 0x02, 0x00 });
        Assert.That(binary.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
        Assert.That(await ErrorOf(binary), Is.EqualTo("attachment-type"));

        HttpResponseMessage huge = await Post(await Solve(), attachment: Encoding.UTF8.GetBytes(new string('x', 300 * 1024)));
        Assert.That(huge.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));

        HttpResponseMessage json = await m_Client.PostAsJsonAsync("/api/report", new { title = "Crash on load" });
        Assert.That(json.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues"), Is.Empty);
    }

    [Test]
    public async Task ASmallLogIsWrittenInAndALargeOneAttached()
    {
        await Start(inlineLog: 100);
        Assert.That((await Post(await Solve(), attachment: Encoding.UTF8.GetBytes("Short log\n"))).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        string body = JsonDocument.Parse(m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues").Single().Body).RootElement.GetProperty("body").GetString()!;
        Assert.That(body, Does.Contain("Short log"));
        Assert.That(m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues/42/assets"), Is.Empty);

        Assert.That((await Post(await Solve(), attachment: Encoding.UTF8.GetBytes(new string('y', 500)))).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var asset = m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues/42/assets").Single();
        Assert.That(asset.Path, Does.EndWith("?name=report.log"));
        Assert.That(asset.Auth, Is.EqualTo("token " + Token));
    }

    [Test]
    public async Task ASaveIsAttached()
    {
        await Start();
        Assert.That((await Post(await Solve(), attachment: RuleTests.Save())).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues/42/assets").Single().Path, Does.EndWith("?name=report.ossave"));
    }

    [Test]
    public async Task AnAttachmentThatFailsIsSaidSo()
    {
        await Start();
        m_Forgejo.RefuseAssets = true;
        HttpResponseMessage response = await Post(await Solve(), attachment: RuleTests.Save());
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("attached").GetBoolean(), Is.False);
        var patch = m_Forgejo.Calls.Single(c => c.Method == HttpMethod.Patch);
        Assert.That(patch.Body, Does.Contain("could not be attached"));
    }

    [Test]
    public async Task ReportsInFlightAreCapped()
    {
        // The scan's scenario (issue #1062): many reports at once, each held
        // while Forgejo answers. Past the cap they are refused at once, before
        // their bodies are read, instead of filling the container's memory.
        await Start(inFlight: 2);
        m_Forgejo.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string a = await Solve(), b = await Solve(), c = await Solve();
        Task<HttpResponseMessage> first = Post(a), second = Post(b);
        for (int i = 0; i < 200 && Volatile.Read(ref m_Forgejo.Waiting) < 2; i++)
        {
            await Task.Delay(25);
        }

        Assert.That(m_Forgejo.Waiting, Is.EqualTo(2), "two reports in flight");
        HttpResponseMessage third = await Post(c);
        Assert.That(third.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(await ErrorOf(third), Is.EqualTo("busy"));
        Assert.That(third.Headers.RetryAfter, Is.Not.Null);

        m_Forgejo.Hold.SetResult();
        Assert.That((await first).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await second).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        m_Forgejo.Hold = null;
        Assert.That((await Post(c)).StatusCode, Is.EqualTo(HttpStatusCode.OK), "the busy refusal did not use the answer up, and places come back");
    }

    [Test]
    public async Task ASlowUploadGivesItsPlaceUp()
    {
        await Start(inFlight: 1, uploadSeconds: 0.5);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // Kestrel answers 408; the test server may instead abort the
            // request, since its body was never read to the end.
            HttpResponseMessage slow = await m_Client.PostAsync("/api/report", new StalledContent());
            Assert.That(slow.StatusCode, Is.EqualTo(HttpStatusCode.RequestTimeout));
        }
        catch (OperationCanceledException)
        {
        }

        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(20)), "the relay gave up, not the sender");
        // The relay frees the place when its own request ends, which can be just after the sender saw
        // the abort: give it a moment rather than asking at once.
        HttpStatusCode again = HttpStatusCode.ServiceUnavailable;
        for (var wait = System.Diagnostics.Stopwatch.StartNew(); wait.Elapsed < TimeSpan.FromSeconds(5); await Task.Delay(100))
        {
            again = (await Post(await Solve())).StatusCode;
            if (again != HttpStatusCode.ServiceUnavailable) break;
        }
        Assert.That(again, Is.EqualTo(HttpStatusCode.OK), "the place is free again");
    }

    [Test]
    public async Task OneSenderGetsItsShareOfTheDay()
    {
        await Start(dailyCap: 10, perDay: 2, keptForNew: 3);
        Assert.That((await Post(await Solve())).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await Post(await Solve())).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        HttpResponseMessage third = await Post(await Solve());
        Assert.That(third.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(await ErrorOf(third), Is.EqualTo("daily-cap"), "the game and the form already explain this code");
        Assert.That(m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues"), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task CrossSiteBrowserPostsAreRefused()
    {
        await Start();
        HttpResponseMessage cross = await Post(await Solve(), fetchSite: "cross-site");
        Assert.That(cross.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await ErrorOf(cross), Is.EqualTo("cross-site"));
        Assert.That((await Post(await Solve(), fetchSite: "same-site")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await Post(await Solve(), fetchSite: "same-origin")).StatusCode, Is.EqualTo(HttpStatusCode.OK), "the relay's own form");
        Assert.That(m_Forgejo.Posts("/api/v1/repos/bot-owner/triage/issues"), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TheChallengeIsNotCached()
    {
        await Start();
        HttpResponseMessage response = await m_Client.GetAsync("/api/challenge");
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        Assert.That(response.Headers.GetValues("Content-Security-Policy").Single(), Does.Contain("default-src 'self'"));
    }
}

public class OptionTests
{
    static Func<string, string?> Env(params (string, string)[] values)
    {
        var map = values.ToDictionary(v => v.Item1, v => v.Item2);
        return name => map.TryGetValue(name, out string? v) ? v : null;
    }

    [Test]
    public void TheSettingsAreChecked()
    {
        RelayOptions o = RelayOptions.FromEnvironment(Env(("FORGEJO_URL", "http://forgejo:3000"), ("FORGEJO_REPO", "tiagoagueda/opensquare-reports"), ("FORGEJO_TOKEN", "t"), ("RELAY_TRUSTED_PROXIES", "172.16.0.0/12, 10.0.0.1")));
        Assert.That(o.Owner, Is.EqualTo("tiagoagueda"));
        Assert.That(o.Repo, Is.EqualTo("opensquare-reports"));
        Assert.That(o.Labels, Is.EqualTo(new[] { "source/anonymous", "needs-triage" }));
        Assert.That(o.TrustedProxies, Has.Count.EqualTo(2));

        Assert.Throws<InvalidOperationException>(() => RelayOptions.FromEnvironment(Env(("FORGEJO_URL", "file:///etc/passwd"), ("FORGEJO_REPO", "a/b"), ("FORGEJO_TOKEN", "t"))));
        Assert.Throws<InvalidOperationException>(() => RelayOptions.FromEnvironment(Env(("FORGEJO_URL", "http://f"), ("FORGEJO_REPO", "a/../b"), ("FORGEJO_TOKEN", "t"))));
        Assert.Throws<InvalidOperationException>(() => RelayOptions.FromEnvironment(Env(("FORGEJO_URL", "http://f"), ("FORGEJO_REPO", "a/b"))));
        Assert.Throws<InvalidOperationException>(() => RelayOptions.FromEnvironment(Env(("FORGEJO_URL", "http://f"), ("FORGEJO_REPO", "a/b"), ("FORGEJO_TOKEN", "t"), ("RELAY_DAILY_CAP", "0"))));
        var e = Assert.Throws<InvalidOperationException>(() => RelayOptions.FromEnvironment(Env(("FORGEJO_URL", "http://f"), ("FORGEJO_REPO", "a/b"), ("FORGEJO_TOKEN", "t"), ("ALTCHA_HMAC_KEY", "short"))));
        Assert.That(e!.Message, Does.Not.Contain("short"), "a secret is never echoed");
    }
}
