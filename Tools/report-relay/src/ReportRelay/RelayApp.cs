using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace ReportRelay;

/// <summary>
/// The relay's web application: the web form (wwwroot), GET /api/challenge
/// for the proof of work, POST /api/report for a report, and GET /healthz.
/// </summary>
public static class RelayApp
{
    /// <summary>Room for the text fields and the multipart framing on top of the attachment.</summary>
    const int FormOverheadBytes = 128 * 1024;

    public static WebApplication Build(WebApplicationBuilder builder, RelayOptions options, HttpMessageHandler? forgejoHandler = null, Func<DateTimeOffset>? clock = null)
    {
        clock ??= () => DateTimeOffset.UtcNow;
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = options.MaxAttachmentBytes + FormOverheadBytes;
            k.Limits.MaxRequestHeadersTotalSize = 16 * 1024;
        });
        builder.Services.Configure<ForwardedHeadersOptions>(f =>
        {
            f.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            f.ForwardLimit = 1;
            if (options.TrustedProxies.Count > 0)
            {
                f.KnownProxies.Clear();
                f.KnownIPNetworks.Clear();
                foreach (string proxy in options.TrustedProxies)
                {
                    if (IPAddress.TryParse(proxy, out IPAddress? address))
                    {
                        f.KnownProxies.Add(address);
                    }
                    else
                    {
                        f.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(proxy));
                    }
                }
            }
        });

        WebApplication app = builder.Build();
        ILogger log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ReportRelay");
        var altcha = new Altcha(options.AltchaKey, options.AltchaMaxNumber, options.AltchaTtl, clock);
        var limits = new ReportLimits(options.PerIpPerHour, options.DailyCap, clock, options.PerIpPerDay, options.DailyKeptForNewSenders);
        LimitsStore? store = options.StateFile.Length > 0 ? new LimitsStore(options.StateFile, limits, log) : null;
        if (store != null && store.Load())
        {
            log.LogInformation("Limits read back from the state file");
        }

        var slots = new SemaphoreSlim(options.MaxConcurrentReports, options.MaxConcurrentReports);
        var forgejo = new ForgejoClient(options, forgejoHandler, log);

        app.UseForwardedHeaders();
        app.Use(async (context, next) =>
        {
            IHeaderDictionary headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers["X-Frame-Options"] = "DENY";
            headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";
            await next();
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();

        app.MapGet("/healthz", () => Results.Text("ok"));

        app.MapGet("/api/challenge", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Json(altcha.Create(ReportLimits.KeyOf(context.Connection.RemoteIpAddress)));
        });

        app.MapPost("/api/report", (Func<HttpContext, Task<IResult>>)(async context =>
        {
            context.Response.Headers.CacheControl = "no-store";
            // A page on another site must not make its visitors' browsers send
            // reports (issue #1062). Browsers say where a request comes from;
            // the game and the relay's own form are not cross-site.
            string fetchSite = context.Request.Headers["Sec-Fetch-Site"].ToString();
            if (fetchSite.Length > 0 && fetchSite != "same-origin" && fetchSite != "none")
            {
                return Error(StatusCodes.Status403Forbidden, "cross-site");
            }

            // A cap on reports in flight, so that many uploads at once cannot
            // use up the container's memory and restart it, which would also
            // forget every limit (issue #1062). A sender that finds it full is
            // not counted against its hourly share.
            if (!slots.Wait(0))
            {
                context.Response.Headers.RetryAfter = "30";
                return Error(StatusCodes.Status503ServiceUnavailable, "busy");
            }

            try
            {
                return await Receive(context, options, altcha, limits, forgejo, log);
            }
            finally
            {
                slots.Release();
            }
        }));

        if (store != null)
        {
            var saving = new CancellationTokenSource();
            app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(options.StateSaveEvery);
                try
                {
                    while (await timer.WaitForNextTickAsync(saving.Token))
                    {
                        store.SaveIfChanged();
                    }
                }
                catch (OperationCanceledException)
                {
                }
            }));
            app.Lifetime.ApplicationStopping.Register(() =>
            {
                saving.Cancel();
                store.SaveIfChanged();
            });
        }

        // Look the labels up at start; a failure is retried on the first report.
        app.Lifetime.ApplicationStarted.Register(() => _ = forgejo.LabelIdsAsync(CancellationToken.None));
        return app;
    }

    static IResult Error(int status, string code, string? field = null) =>
        Results.Json(field == null ? new { error = code } : new { error = code, field }, statusCode: status);

    static async Task<IResult> Receive(HttpContext context, RelayOptions options, Altcha altcha, ReportLimits limits, ForgejoClient forgejo, ILogger log)
    {
        if (!limits.TryAttempt(context.Connection.RemoteIpAddress, out TimeSpan retry))
        {
            context.Response.Headers.RetryAfter = ((int)Math.Ceiling(retry.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Error(StatusCodes.Status429TooManyRequests, "rate-limited");
        }

        if (!context.Request.HasFormContentType)
        {
            return Error(StatusCodes.Status400BadRequest, "invalid");
        }

        ReportBody? form;
        BodyRefusal refused;
        // A slow upload must not hold its place for long.
        using var upload = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        upload.CancelAfter(options.UploadTimeout);
        try
        {
            // The attachment is read once, into one buffer (issue #1168).
            (form, refused) = await BodyReader.ReadAsync(context.Request.ContentType, context.Request.ContentLength,
                context.Request.Body, options.MaxAttachmentBytes, upload.Token);
        }
        catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            return Error(StatusCodes.Status408RequestTimeout, "timeout");
        }
        catch (InvalidDataException)
        {
            return Error(StatusCodes.Status400BadRequest, "invalid");
        }
        catch (BadHttpRequestException e)
        {
            return Error(e.StatusCode == StatusCodes.Status413PayloadTooLarge ? e.StatusCode : StatusCodes.Status400BadRequest,
                e.StatusCode == StatusCodes.Status413PayloadTooLarge ? "too-large" : "invalid");
        }

        if (form == null)
        {
            return refused switch
            {
                BodyRefusal.TooLarge => Error(StatusCodes.Status413PayloadTooLarge, "too-large"),
                BodyRefusal.BadAttachment => Error(StatusCodes.Status400BadRequest, "invalid", "attachment"),
                _ => Error(StatusCodes.Status400BadRequest, "invalid"),
            };
        }

        if (!altcha.Verify(form.Field("altcha"), ReportLimits.KeyOf(context.Connection.RemoteIpAddress)))
        {
            return Error(StatusCodes.Status403Forbidden, "proof");
        }

        Report? report = ReportRules.Validate(new RawReport
        {
            Title = form.Field("title"),
            Description = form.Field("description"),
            Contact = form.Field("contact"),
            Version = form.Field("version"),
            Platform = form.Field("platform"),
            Source = form.Field("source"),
            Attachment = form.Attachment,
        }, options.MaxAttachmentBytes, options.InlineLogBytes, out string? error);
        if (report == null)
        {
            return error switch
            {
                "too-large" => Error(StatusCodes.Status413PayloadTooLarge, "too-large"),
                "attachment-type" => Error(StatusCodes.Status415UnsupportedMediaType, "attachment-type"),
                _ => Error(StatusCodes.Status400BadRequest, "invalid", error),
            };
        }

        IPAddress? sender = context.Connection.RemoteIpAddress;
        if (!limits.TryReserveDaily(sender, out DailyRefusal refusal))
        {
            // The sender's own share used up reads the same to it as a full
            // day: try again tomorrow (the game and the form know "daily-cap").
            context.Response.Headers.RetryAfter = ((int)Math.Ceiling(limits.UntilTomorrow().TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (refusal == DailyRefusal.Sender)
            {
                log.LogInformation("Refused a report: its address filed its {PerDay} reports today", options.PerIpPerDay);
            }

            return Error(StatusCodes.Status429TooManyRequests, "daily-cap");
        }

        if (limits.DayIsFull)
        {
            log.LogWarning("The day's cap of {Cap} reports is reached: anonymous reports are refused until midnight UTC", options.DailyCap);
        }

        // Filing goes on even if the player closes the form, so it is not tied to the request.
        CancellationToken cancel = CancellationToken.None;
        bool inline = report.AttachmentKind == AttachmentKind.Log && report.Attachment.Length <= options.InlineLogBytes;
        bool attach = report.AttachmentKind != AttachmentKind.None && !inline;
        long[] labels = await forgejo.LabelIdsAsync(cancel) ?? Array.Empty<long>();

        long? number = await forgejo.CreateIssueAsync(IssueText.Title(report), IssueText.Body(report, inline ? report.LogText : null, attach), labels, cancel);
        if (number == null)
        {
            limits.ReleaseDaily(sender);
            return Error(StatusCodes.Status502BadGateway, "upstream");
        }

        bool attached = true;
        if (attach)
        {
            string name = report.AttachmentKind == AttachmentKind.Save ? "report.ossave" : "report.log";
            attached = await forgejo.AttachAsync(number.Value, name, report.Attachment, cancel);
            if (!attached)
            {
                // The body said it is attached: say it is not.
                await forgejo.UpdateBodyAsync(number.Value, IssueText.Body(report, null, false), cancel);
            }
        }

        log.LogInformation("Filed report as issue {Issue} ({Source}, attachment {Kind}{Attached})", number, report.Source, report.AttachmentKind, attach && !attached ? ", not attached" : "");
        return Results.Json(new { ok = true, number, attached });
    }
}
