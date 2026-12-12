using System.Net;
using System.Net.Sockets;

namespace ReportRelay;

/// <summary>Why a report found no place in today's count.</summary>
public enum DailyRefusal
{
    None,

    /// <summary>The address already filed its share of reports today.</summary>
    Sender,

    /// <summary>The day's reports are all taken (for this sender: the part kept for new senders is left).</summary>
    Day,
}

/// <summary>
/// The limits against floods: report attempts per address in the last hour
/// (an IPv6 address counts as its /64, the block one home gets), reports
/// filed per address per UTC day, and reports filed per UTC day from everyone
/// together, of which a part is kept for addresses that have not filed that
/// day (issue #1062), so one sender cannot take the whole day. In memory: a
/// restart forgets them, which is fine for a single small container whose
/// requests in flight are capped so that a flood cannot make it restart.
/// </summary>
public sealed class ReportLimits
{
    /// <summary>Addresses tracked at most; past it, the oldest are forgotten first.</summary>
    public const int MaxTracked = 100_000;

    readonly int m_PerHour;
    readonly int m_DailyCap;
    readonly int m_PerSenderPerDay;
    readonly int m_KeptForNewSenders;
    readonly Func<DateTimeOffset> m_Now;
    readonly object m_Lock = new();
    readonly Dictionary<string, Queue<DateTimeOffset>> m_Attempts = new(StringComparer.Ordinal);
    readonly Dictionary<string, int> m_FiledBySender = new(StringComparer.Ordinal);
    DateOnly m_Day;
    int m_FiledToday;

    /// <param name="perSenderPerDay">Reports one address may file in a UTC day.</param>
    /// <param name="keptForNewSenders">Of the daily cap, how many only addresses that have not filed today may take.</param>
    public ReportLimits(int perHour, int dailyCap, Func<DateTimeOffset> now, int perSenderPerDay = int.MaxValue, int keptForNewSenders = 0)
    {
        m_PerHour = perHour;
        m_DailyCap = dailyCap;
        m_Now = now;
        m_PerSenderPerDay = Math.Max(1, perSenderPerDay);
        m_KeptForNewSenders = Math.Clamp(keptForNewSenders, 0, Math.Max(0, dailyCap - 1));
    }

    /// <summary>True once today's count has reached the cap (for the log: tell the maintainer once).</summary>
    public bool DayIsFull
    {
        get
        {
            lock (m_Lock)
            {
                RollDay();
                return m_FiledToday >= m_DailyCap;
            }
        }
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
    public bool TryReserveDaily(IPAddress? address = null) => TryReserveDaily(address, out _);

    /// <summary>
    /// Takes one of today's reports for the address; false, with the reason,
    /// when it already filed its share today, or when the day is full for it
    /// (an address that already filed today cannot take the part kept for new senders).
    /// </summary>
    public bool TryReserveDaily(IPAddress? address, out DailyRefusal refusal)
    {
        string key = KeyOf(address);
        lock (m_Lock)
        {
            RollDay();
            m_FiledBySender.TryGetValue(key, out int mine);
            if (mine >= m_PerSenderPerDay)
            {
                refusal = DailyRefusal.Sender;
                return false;
            }

            int open = mine == 0 ? m_DailyCap : m_DailyCap - m_KeptForNewSenders;
            if (m_FiledToday >= open)
            {
                refusal = DailyRefusal.Day;
                return false;
            }

            if (mine == 0 && m_FiledBySender.Count >= MaxTracked)
            {
                // More senders in a day than are tracked: the cap still holds;
                // the per-sender share starts again for the forgotten ones.
                m_FiledBySender.Clear();
            }

            m_FiledToday++;
            m_FiledBySender[key] = mine + 1;
            refusal = DailyRefusal.None;
            return true;
        }
    }

    /// <summary>Gives back a reservation when the report could not be filed after all.</summary>
    public void ReleaseDaily(IPAddress? address = null)
    {
        string key = KeyOf(address);
        lock (m_Lock)
        {
            RollDay();
            if (m_FiledToday > 0)
            {
                m_FiledToday--;
            }

            if (m_FiledBySender.TryGetValue(key, out int mine))
            {
                if (mine <= 1)
                {
                    m_FiledBySender.Remove(key);
                }
                else
                {
                    m_FiledBySender[key] = mine - 1;
                }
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
            m_FiledBySender.Clear();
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
