using System.Text.Json;

namespace ReportRelay;

/// <summary>
/// Keeps <see cref="ReportLimits"/> across a restart in one small JSON file on
/// a volume (RELAY_STATE_FILE; the container's own file system is read-only).
/// The file holds addresses (an IPv4 address or an IPv6 /64) with counts, only
/// for today and the last hour, so it never holds anything older than a day.
/// A missing, damaged or oversize file is ignored: the limits start empty.
/// </summary>
public sealed class LimitsStore
{
    /// <summary>A state file larger than this is not read.</summary>
    public const long MaxFileBytes = 32 * 1024 * 1024;

    readonly string m_Path;
    readonly ReportLimits m_Limits;
    readonly ILogger m_Log;
    long m_Saved = -1;

    public LimitsStore(string path, ReportLimits limits, ILogger log)
    {
        m_Path = path;
        m_Limits = limits;
        m_Log = log;
    }

    /// <summary>Reads the file back into the limits; true when anything was taken.</summary>
    public bool Load()
    {
        try
        {
            var info = new FileInfo(m_Path);
            if (!info.Exists || info.Length > MaxFileBytes)
            {
                return false;
            }

            ReportLimits.State? state = JsonSerializer.Deserialize<ReportLimits.State>(File.ReadAllBytes(m_Path));
            if (state == null)
            {
                return false;
            }

            m_Limits.Restore(state);
            m_Saved = m_Limits.Changes;
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException || e is NotSupportedException)
        {
            m_Log.LogWarning("The limits file could not be read ({Error}): starting with empty limits", e.GetType().Name);
            return false;
        }
    }

    /// <summary>Writes the file if anything changed since the last write (to a temporary file first, then moved over it).</summary>
    public bool SaveIfChanged()
    {
        long changes = m_Limits.Changes;
        if (changes == m_Saved)
        {
            return false;
        }

        try
        {
            string temp = m_Path + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(m_Limits.Snapshot()));
            File.Move(temp, m_Path, overwrite: true);
            m_Saved = changes;
            return true;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            m_Log.LogWarning("The limits file could not be written ({Error}): limits are kept in memory only", e.GetType().Name);
            return false;
        }
    }
}
