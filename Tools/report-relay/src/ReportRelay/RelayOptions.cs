using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ReportRelay;

/// <summary>
/// The relay's settings, read once from environment variables (see the README).
/// The token is kept here only; it is never logged or echoed.
/// </summary>
public sealed class RelayOptions
{
    /// <summary>Base address of Forgejo, such as http://forgejo:3000 inside the compose network.</summary>
    public Uri ForgejoUrl { get; init; } = new("http://localhost:3000");

    /// <summary>The triage repository's owner and name.</summary>
    public string Owner { get; init; } = "";
    public string Repo { get; init; } = "";

    /// <summary>The bot's token. Never logged.</summary>
    public string Token { get; init; } = "";

    /// <summary>Labels every report gets, by name; their ids are looked up at start.</summary>
    public IReadOnlyList<string> Labels { get; init; } = new[] { "source/anonymous", "needs-triage" };

    /// <summary>Key that signs the proof-of-work challenges. Random per start when not given.</summary>
    public byte[] AltchaKey { get; init; } = RandomNumberGenerator.GetBytes(32);

    /// <summary>The largest number a challenge hides; the work is on average half of it in SHA-256 hashes.</summary>
    public int AltchaMaxNumber { get; init; } = 100_000;

    /// <summary>How long a challenge can be answered.</summary>
    public TimeSpan AltchaTtl { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Report attempts allowed from one address (an IPv6 /64) in an hour.</summary>
    public int PerIpPerHour { get; init; } = 6;

    /// <summary>Reports filed in one UTC day, from everyone together.</summary>
    public int DailyCap { get; init; } = 100;

    /// <summary>Reports one address (an IPv6 /64) may file in a UTC day (issue #1062).</summary>
    public int PerIpPerDay { get; init; } = 5;

    /// <summary>Of the daily cap, how many only addresses that have not filed that day may take (issue #1062).</summary>
    public int DailyKeptForNewSenders { get; init; } = 25;

    /// <summary>
    /// Reports handled at once; more wait for none and get 503 "busy". Each
    /// can hold its attachment about twice (the spooled upload and a copy),
    /// so this times twice the largest attachment must fit the container's
    /// memory with room to spare (issue #1062).
    /// </summary>
    public int MaxConcurrentReports { get; init; } = 8;

    /// <summary>How long a sender has to upload a report; a slower one gives its place up.</summary>
    public TimeSpan UploadTimeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Largest attachment (log or save) taken.</summary>
    public int MaxAttachmentBytes { get; init; } = 2 * 1024 * 1024;

    /// <summary>Logs up to this size are written into the issue; larger ones are attached.</summary>
    public int InlineLogBytes { get; init; } = 48 * 1024;

    /// <summary>
    /// A file on a volume where the limits are kept across a restart (issue #1168);
    /// empty keeps them in memory only, and a restart clears them.
    /// </summary>
    public string StateFile { get; init; } = "";

    /// <summary>How often changed limits are written to the state file.</summary>
    public TimeSpan StateSaveEvery { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Reverse proxies whose X-Forwarded-For is believed (addresses or CIDR ranges).</summary>
    public IReadOnlyList<string> TrustedProxies { get; init; } = Array.Empty<string>();

    static readonly Regex s_Name = new("^[A-Za-z0-9_.-]{1,100}$", RegexOptions.CultureInvariant);

    /// <summary>Reads the settings; throws with a readable message (never containing a secret) when one is wrong.</summary>
    public static RelayOptions FromEnvironment(Func<string, string?> env)
    {
        string url = Required(env, "FORGEJO_URL");
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? forgejo) || (forgejo.Scheme != Uri.UriSchemeHttp && forgejo.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("FORGEJO_URL must be an absolute http or https address.");
        }

        string[] repo = Required(env, "FORGEJO_REPO").Split('/');
        if (repo.Length != 2 || !s_Name.IsMatch(repo[0]) || !s_Name.IsMatch(repo[1]) || repo[1].StartsWith('.'))
        {
            throw new InvalidOperationException("FORGEJO_REPO must be owner/name.");
        }

        string token = Secret(env, "FORGEJO_TOKEN") ?? throw new InvalidOperationException("Set FORGEJO_TOKEN or FORGEJO_TOKEN_FILE.");
        string? key = Secret(env, "ALTCHA_HMAC_KEY");
        if (key != null && key.Length < 32)
        {
            throw new InvalidOperationException("ALTCHA_HMAC_KEY must be at least 32 characters.");
        }

        var defaults = new RelayOptions();
        string? labels = env("RELAY_LABELS");
        string? proxies = env("RELAY_TRUSTED_PROXIES");
        var options = new RelayOptions
        {
            ForgejoUrl = forgejo,
            Owner = repo[0],
            Repo = repo[1],
            Token = token,
            Labels = string.IsNullOrWhiteSpace(labels) ? defaults.Labels : Split(labels),
            AltchaKey = key != null ? System.Text.Encoding.UTF8.GetBytes(key) : defaults.AltchaKey,
            AltchaMaxNumber = Int(env, "ALTCHA_MAX_NUMBER", defaults.AltchaMaxNumber, 1_000, 10_000_000),
            AltchaTtl = TimeSpan.FromSeconds(Int(env, "ALTCHA_TTL_SECONDS", (int)defaults.AltchaTtl.TotalSeconds, 30, 3600)),
            PerIpPerHour = Int(env, "RELAY_PER_IP_PER_HOUR", defaults.PerIpPerHour, 1, 1000),
            DailyCap = Int(env, "RELAY_DAILY_CAP", defaults.DailyCap, 1, 100_000),
            PerIpPerDay = Int(env, "RELAY_PER_IP_PER_DAY", defaults.PerIpPerDay, 1, 100_000),
            DailyKeptForNewSenders = Int(env, "RELAY_DAILY_KEPT_FOR_NEW", defaults.DailyKeptForNewSenders, 0, 100_000),
            MaxConcurrentReports = Int(env, "RELAY_MAX_CONCURRENT_REPORTS", defaults.MaxConcurrentReports, 1, 256),
            MaxAttachmentBytes = Int(env, "RELAY_MAX_ATTACHMENT_BYTES", defaults.MaxAttachmentBytes, 0, 20 * 1024 * 1024),
            InlineLogBytes = Int(env, "RELAY_INLINE_LOG_BYTES", defaults.InlineLogBytes, 0, 256 * 1024),
            StateFile = env("RELAY_STATE_FILE")?.Trim() ?? "",
            TrustedProxies = string.IsNullOrWhiteSpace(proxies) ? Array.Empty<string>() : Split(proxies),
        };
        foreach (string proxy in options.TrustedProxies)
        {
            if (!IPNetwork.TryParse(proxy, out _) && !IPAddress.TryParse(proxy, out _))
            {
                throw new InvalidOperationException("RELAY_TRUSTED_PROXIES holds something that is not an address or a CIDR range.");
            }
        }

        return options;
    }

    static string[] Split(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static string Required(Func<string, string?> env, string name)
    {
        string? value = env(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Set {name}.");
        }

        return value.Trim();
    }

    /// <summary>A secret from NAME or from the file named by NAME_FILE (Docker secrets).</summary>
    static string? Secret(Func<string, string?> env, string name)
    {
        string? value = env(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            string? file = env(name + "_FILE");
            if (!string.IsNullOrWhiteSpace(file))
            {
                value = File.ReadAllText(file);
            }
        }

        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    static int Int(Func<string, string?> env, string name, int fallback, int min, int max)
    {
        string? value = env(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (!int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n) || n < min || n > max)
        {
            throw new InvalidOperationException($"{name} must be a whole number from {min} to {max}.");
        }

        return n;
    }
}
