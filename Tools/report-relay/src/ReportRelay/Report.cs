using System.Buffers.Binary;
using System.Text;

namespace ReportRelay;

/// <summary>What an attachment turned out to be.</summary>
public enum AttachmentKind
{
    None,
    Log,
    Save,
}

/// <summary>A report as received, before any check.</summary>
public sealed class RawReport
{
    public string? Title { get; init; }
    public string? Description { get; init; }
    public string? Contact { get; init; }
    public string? Version { get; init; }
    public string? Platform { get; init; }
    public string? Source { get; init; }
    public ReadOnlyMemory<byte> Attachment { get; init; }
}

/// <summary>A report that passed every check, its text cleaned.</summary>
public sealed class Report
{
    public required string Title { get; init; }
    public required string Description { get; init; }
    public string Contact { get; init; } = "";
    public string Version { get; init; } = "";
    public string Platform { get; init; } = "";

    /// <summary>"game" or "web".</summary>
    public string Source { get; init; } = "web";
    public AttachmentKind AttachmentKind { get; init; }
    public ReadOnlyMemory<byte> Attachment { get; init; }

    /// <summary>The log as text, when the attachment is a log.</summary>
    public string? LogText { get; init; }
}

/// <summary>
/// The checks on a report: lengths, one-line fields, and that an attachment is
/// a text log or a saved city. The game's report form uses the same lengths
/// (Assets/OpenSquare/Core/Reports/ReportDraft.cs): change both together.
/// </summary>
public static class ReportRules
{
    public const int TitleMin = 5;
    public const int TitleMax = 120;
    public const int DescriptionMin = 10;
    public const int DescriptionMax = 10_000;
    public const int ContactMax = 200;
    public const int VersionMax = 64;
    public const int PlatformMax = 200;

    /// <summary>The first bytes of a saved city, "OSSV" (docs/SAVES.md, "The file").</summary>
    static readonly byte[] s_SaveMagic = "OSSV"u8.ToArray();

    /// <summary>The UTF-8 byte order mark, left out of a log's text.</summary>
    static readonly byte[] s_Bom = { 0xEF, 0xBB, 0xBF };

    /// <summary>A save's header is at most 1 MiB (SaveFile).</summary>
    const int MaxSaveHeader = 1024 * 1024;

    /// <summary>Checks and cleans a report; on failure, <paramref name="error"/> names the field.</summary>
    public static Report? Validate(RawReport raw, int maxAttachmentBytes, out string? error) =>
        Validate(raw, maxAttachmentBytes, int.MaxValue, out error);

    /// <param name="logTextBytes">A log up to this size also comes back as text (LogText), to be written into the issue; a larger one is checked without being turned into text (issue #1062).</param>
    public static Report? Validate(RawReport raw, int maxAttachmentBytes, int logTextBytes, out string? error)
    {
        string title = OneLine(raw.Title);
        if (title.Length < TitleMin || title.Length > TitleMax)
        {
            error = "title";
            return null;
        }

        string description = MultiLine(raw.Description);
        if (description.Trim().Length < DescriptionMin || description.Length > DescriptionMax)
        {
            error = "description";
            return null;
        }

        string contact = OneLine(raw.Contact);
        if (contact.Length > ContactMax)
        {
            error = "contact";
            return null;
        }

        string version = OneLine(raw.Version);
        if (version.Length > VersionMax)
        {
            error = "version";
            return null;
        }

        string platform = OneLine(raw.Platform);
        if (platform.Length > PlatformMax)
        {
            error = "platform";
            return null;
        }

        AttachmentKind kind = AttachmentKind.None;
        string? log = null;
        if (!raw.Attachment.IsEmpty)
        {
            ReadOnlySpan<byte> bytes = raw.Attachment.Span;
            if (bytes.Length > maxAttachmentBytes)
            {
                error = "too-large";
                return null;
            }

            kind = Classify(bytes, logTextBytes, out log);
            if (kind == AttachmentKind.None)
            {
                error = "attachment-type";
                return null;
            }
        }

        error = null;
        return new Report
        {
            Title = title,
            Description = description,
            Contact = contact,
            Version = version,
            Platform = platform,
            Source = raw.Source == "game" ? "game" : "web",
            AttachmentKind = kind,
            Attachment = kind == AttachmentKind.None ? default : raw.Attachment,
            LogText = log,
        };
    }

    /// <summary>
    /// A saved city by its header (magic, a sane format version and header
    /// length), or a log: valid UTF-8 text with no control characters but tab,
    /// line feed and carriage return. Anything else is refused.
    /// </summary>
    public static AttachmentKind Classify(ReadOnlySpan<byte> bytes, out string? text) => Classify(bytes, int.MaxValue, out text);

    /// <summary>
    /// As <see cref="Classify(ReadOnlySpan{byte}, out string?)"/>, but a log is turned into
    /// text only when it is at most <paramref name="textBytes"/> long: a larger
    /// one is checked rune by rune with no copy, since a string would take twice
    /// its size again in memory (issue #1062).
    /// </summary>
    public static AttachmentKind Classify(ReadOnlySpan<byte> bytes, int textBytes, out string? text)
    {
        text = null;
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual(s_SaveMagic))
        {
            int format = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
            int header = BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]);
            return format >= 1 && format < 1000 && header >= 0 && header <= MaxSaveHeader && 12L + header <= bytes.Length
                ? AttachmentKind.Save
                : AttachmentKind.None;
        }

        ReadOnlySpan<byte> rest = bytes;
        if (rest.StartsWith(s_Bom))
        {
            rest = rest[s_Bom.Length..];
        }

        ReadOnlySpan<byte> body = rest;
        while (!rest.IsEmpty)
        {
            // Strict UTF-8: anything malformed, cut short or a lone surrogate is not a log.
            if (Rune.DecodeFromUtf8(rest, out Rune rune, out int used) != System.Buffers.OperationStatus.Done)
            {
                return AttachmentKind.None;
            }

            if (Rune.IsControl(rune) && rune.Value != '\n' && rune.Value != '\r' && rune.Value != '\t')
            {
                return AttachmentKind.None;
            }

            rest = rest[used..];
        }

        if (bytes.Length <= textBytes)
        {
            text = Encoding.UTF8.GetString(body);
        }

        return AttachmentKind.Log;
    }

    /// <summary>One line: control characters and line breaks become spaces, runs of space one, trimmed.</summary>
    public static string OneLine(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        var sb = new StringBuilder(value.Length);
        bool space = false;
        foreach (char c in value)
        {
            bool blank = char.IsWhiteSpace(c) || char.IsControl(c) || IsInvisible(c);
            if (blank)
            {
                space = sb.Length > 0;
                continue;
            }

            if (space)
            {
                sb.Append(' ');
                space = false;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    /// <summary>Text with line breaks: CR LF and CR become LF, other control characters are dropped, trimmed at the end.</summary>
    public static string MultiLine(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        string text = value.Replace("\r\n", "\n").Replace('\r', '\n');
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c == '\n' || c == '\t' || (!char.IsControl(c) && !IsInvisible(c)))
            {
                sb.Append(c);
            }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>Direction overrides and other invisible format characters that could disguise text.</summary>
    static bool IsInvisible(char c) =>
        (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069') || c == '\u200E' || c == '\u200F' || c == '\u2028' || c == '\u2029';
}
