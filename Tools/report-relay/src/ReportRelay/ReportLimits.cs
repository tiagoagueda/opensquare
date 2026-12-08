using System.Net;
using System.Net.Sockets;

namespace ReportRelay;

/// <summary>
/// The limits against floods: report attempts per address in the last hour
/// (an IPv6 address counts as its /64, the block one home gets), and reports
/// filed per UTC day from everyone together. In memory: a restart forgets
/// them, which is fine for a single small container.
/// </summary>
public sealed class ReportLimits
{
    /// <summary>Addresses tracked at most; past it, the oldest are forgotten first.</summary>
    public const int MaxTracked = 100_000;

    readonly int m_PerHour;
    readonly int m_DailyCap;
    readonly Func<DateTimeOffset> m_Now;
    readonly object m_Lock = new();
    readonly Dictionary<string, Queue<DateTimeOffset>> m_Attempts = new(StringComparer.Ordinal);
    DateOnly m_Day;
    int m_FiledToday;

    public ReportLimits(int perHour, int dailyCap, Func<DateTimeOffset> now)
    {
        m_PerHour = perHour;
        m_DailyCap = dailyCap;
        m_Now = now;
    }

    /// <summary>The key an address is counted under.</summary>
    public static string KeyOf(IPAddress? address)
    {
        if (address == null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        byte[] bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    /// <summary>
    /// Counts one attempt from the address; false when it already made its
    /// hourly share, with how long until the oldest one leaves the window.
    /// </summary>
    public bool TryAttempt(IPAddress? address, out TimeSpan retryAfter)
    {
        string key = KeyOf(address);
        DateTimeOffset now = m_Now();
        DateTimeOffset windowStart = now.AddHours(-1);
        lock (m_Lock)
        {
            if (!m_Attempts.TryGetValue(key, out Queue<DateTimeOffset>? times))
            {
                if (m_Attempts.Count >= MaxTracked)
                {
                    ForgetOld(windowStart);
                }

                times = new Queue<DateTimeOffset>();
                m_Attempts[key] = times;
            }

            while (times.Count > 0 && times.Peek() <= windowStart)
            {
                times.Dequeue();
            }

            if (times.Count >= m_PerHour)
            {
                retryAfter = times.Peek() - windowStart;
                return false;
            }

            times.Enqueue(now);
            retryAfter = TimeSpan.Zero;
            return true;
        }
    }

    /// <summary>Takes one of today's reports; false when the day's cap is reached.</summary>
    public bool TryReserveDaily()
    {
        lock (m_Lock)
        {
            RollDay();
            if (m_FiledToday >= m_DailyCap)
            {
                return false;
            }

            m_FiledToday++;
            return true;
        }
    }

    /// <summary>Gives back a reservation when the report could not be filed after all.</summary>
    public void ReleaseDaily()
    {
        lock (m_Lock)
        {
            RollDay();
            if (m_FiledToday > 0)
            {
                m_FiledToday--;
            }
        }
    }

    /// <summary>Time left until the daily count starts again (UTC midnight).</summary>
    public TimeSpan UntilTomorrow()
    {
        DateTimeOffset now = m_Now().ToUniversalTime();
        return now.Date.AddDays(1) - now.UtcDateTime;
    }

    void RollDay()
    {
        var today = DateOnly.FromDateTime(m_Now().UtcDateTime);
        if (today != m_Day)
        {
            m_Day = today;
            m_FiledToday = 0;
        }
    }

    void ForgetOld(DateTimeOffset windowStart)
    {
        foreach (string key in m_Attempts.Where(p => p.Value.Count == 0 || p.Value.Last() <= windowStart).Select(p => p.Key).ToList())
        {
            m_Attempts.Remove(key);
        }

        // Still full (a flood from many addresses): forget half, the least recent first.
        if (m_Attempts.Count >= MaxTracked)
        {
            foreach (string key in m_Attempts.OrderBy(p => p.Value.Last()).Take(MaxTracked / 2).Select(p => p.Key).ToList())
            {
                m_Attempts.Remove(key);
            }
        }
    }
}
