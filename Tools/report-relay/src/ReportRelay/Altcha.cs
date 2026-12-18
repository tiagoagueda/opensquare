using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReportRelay;

/// <summary>
/// A self-hosted proof of work in the ALTCHA format (https://altcha.org, MIT),
/// with no third-party service: the challenge is SHA-256(salt + number) for a
/// secret number up to maxnumber, signed with HMAC so the relay keeps no state
/// until a challenge is answered. The salt carries its expiry ("?expires=unix
/// seconds"), covered by the signature. An answered challenge is remembered
/// until it expires, so one solution files one report. The signature also
/// covers the address that asked for the challenge ("binding", issue #1168),
/// so a solved challenge is no use from another address: a farm cannot solve
/// for others, and a leaked answer cannot be used elsewhere.
/// </summary>
public sealed class Altcha
{
    public const string Algorithm = "SHA-256";

    /// <summary>The largest payload read: a few hundred bytes are enough.</summary>
    public const int MaxPayloadChars = 2048;

    /// <summary>Answered challenges kept at most; past it, new answers are refused until old ones expire.</summary>
    public const int MaxRemembered = 200_000;

    readonly byte[] m_Key;
    readonly int m_MaxNumber;
    readonly TimeSpan m_Ttl;
    readonly Func<DateTimeOffset> m_Now;
    readonly ConcurrentDictionary<string, long> m_Used = new(StringComparer.Ordinal);
    long m_NextPrune;

    public Altcha(byte[] key, int maxNumber, TimeSpan ttl, Func<DateTimeOffset> now)
    {
        m_Key = key;
        m_MaxNumber = maxNumber;
        m_Ttl = ttl;
        m_Now = now;
    }

    public sealed record Challenge(
        [property: JsonPropertyName("algorithm")] string Algorithm,
        [property: JsonPropertyName("challenge")] string Hash,
        [property: JsonPropertyName("maxnumber")] int MaxNumber,
        [property: JsonPropertyName("salt")] string Salt,
        [property: JsonPropertyName("signature")] string Signature);

    sealed class Payload
    {
        [JsonPropertyName("algorithm")] public string? Algorithm { get; set; }
        [JsonPropertyName("challenge")] public string? Challenge { get; set; }
        [JsonPropertyName("number")] public long Number { get; set; }
        [JsonPropertyName("salt")] public string? Salt { get; set; }
        [JsonPropertyName("signature")] public string? Signature { get; set; }
    }

    /// <param name="binding">What the challenge is tied to: the asking address's key.</param>
    public Challenge Create(string binding = "")
    {
        long expires = m_Now().Add(m_Ttl).ToUnixTimeSeconds();
        string salt = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12)) + "?expires=" + expires.ToString(CultureInfo.InvariantCulture);
        int number = RandomNumberGenerator.GetInt32(0, m_MaxNumber + 1);
        string hash = Hash(salt, number);
        return new Challenge(Algorithm, hash, m_MaxNumber, salt, Sign(hash, binding));
    }

    /// <summary>Checks an answer (the base64 JSON payload); true once per challenge.</summary>
    public bool Verify(string? payloadBase64, string binding = "")
    {
        if (string.IsNullOrEmpty(payloadBase64) || payloadBase64.Length > MaxPayloadChars)
        {
            return false;
        }

        Payload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(Convert.FromBase64String(payloadBase64));
        }
        catch (Exception e) when (e is FormatException || e is JsonException)
        {
            return false;
        }

        if (payload?.Algorithm != Algorithm || payload.Challenge == null || payload.Salt == null || payload.Signature == null ||
            payload.Number < 0 || payload.Number > m_MaxNumber)
        {
            return false;
        }

        long now = m_Now().ToUnixTimeSeconds();
        long? expires = Expires(payload.Salt);
        if (expires == null || expires.Value < now || expires.Value > now + (long)m_Ttl.TotalSeconds + 60)
        {
            return false;
        }

        if (!FixedEquals(Hash(payload.Salt, payload.Number), payload.Challenge) || !FixedEquals(Sign(payload.Challenge, binding), payload.Signature))
        {
            return false;
        }

        Prune(now);
        return m_Used.Count < MaxRemembered && m_Used.TryAdd(payload.Challenge, expires.Value);
    }

    /// <summary>Hex SHA-256 of the salt followed by the number in decimal, as ALTCHA computes it.</summary>
    public static string Hash(string salt, long number) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(salt + number.ToString(CultureInfo.InvariantCulture))));

    // The binding follows the hash after a separator no hash contains.
    string Sign(string hash, string binding) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(m_Key, Encoding.UTF8.GetBytes(binding.Length == 0 ? hash : hash + "|" + binding)));

    static long? Expires(string salt)
    {
        int q = salt.IndexOf('?');
        if (q < 0)
        {
            return null;
        }

        foreach (string part in salt[(q + 1)..].Split('&'))
        {
            if (part.StartsWith("expires=", StringComparison.Ordinal) &&
                long.TryParse(part.AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out long t))
            {
                return t;
            }
        }

        return null;
    }

    static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    void Prune(long now)
    {
        if (now < Interlocked.Read(ref m_NextPrune))
        {
            return;
        }

        Interlocked.Exchange(ref m_NextPrune, now + 60);
        foreach (KeyValuePair<string, long> used in m_Used)
        {
            if (used.Value < now)
            {
                m_Used.TryRemove(used.Key, out _);
            }
        }
    }
}
