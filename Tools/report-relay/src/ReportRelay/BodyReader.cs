using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace ReportRelay;

/// <summary>Why a report body was refused (the relay's error code follows from it).</summary>
public enum BodyRefusal
{
    None,
    Invalid,
    BadAttachment,
    TooLarge,
}

/// <summary>A report body read: its text fields and the attachment, if any.</summary>
public sealed class ReportBody
{
    public Dictionary<string, string> Fields { get; } = new(StringComparer.Ordinal);

    /// <summary>The attachment, held once: the very buffer it was read into (issue #1168).</summary>
    public ReadOnlyMemory<byte> Attachment { get; set; }

    public string Field(string name) => Fields.TryGetValue(name, out string? value) ? value : "";
}

/// <summary>
/// Reads a multipart report straight off the request, section by section. The
/// attachment goes into one buffer, once: no copy spooled to disk first, and
/// the buffer is then sent on to Forgejo as it is (issue #1168). The buffer is
/// sized from Content-Length when the sender gave one, so it does not grow by
/// copying; a body sent in chunks grows by doubling instead.
/// </summary>
public static class BodyReader
{
    public const int MaxFieldBytes = 64 * 1024;
    public const int MaxSections = 16;
    public const int MaxNameChars = 64;
    const int FirstChunk = 64 * 1024;

    public static async Task<(ReportBody? Body, BodyRefusal Refusal)> ReadAsync(
        string? contentType, long? contentLength, Stream body, int maxAttachmentBytes, CancellationToken cancel)
    {
        string? boundary = BoundaryOf(contentType);
        if (boundary == null)
        {
            return (null, BodyRefusal.Invalid);
        }

        var result = new ReportBody();
        var reader = new MultipartReader(boundary, body) { HeadersCountLimit = 8, HeadersLengthLimit = 8 * 1024 };
        int sections = 0;
        bool haveFile = false;
        while (await reader.ReadNextSectionAsync(cancel) is { } section)
        {
            if (++sections > MaxSections)
            {
                return (null, BodyRefusal.Invalid);
            }

            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out ContentDispositionHeaderValue? disposition) ||
                !disposition.DispositionType.Equals("form-data"))
            {
                return (null, BodyRefusal.Invalid);
            }

            string name = HeaderUtilities.RemoveQuotes(disposition.Name).ToString();
            if (name.Length == 0 || name.Length > MaxNameChars)
            {
                return (null, BodyRefusal.Invalid);
            }

            bool isFile = !StringSegment.IsNullOrEmpty(disposition.FileName) || !StringSegment.IsNullOrEmpty(disposition.FileNameStar);
            if (isFile)
            {
                if (haveFile || name != "attachment")
                {
                    return (null, BodyRefusal.BadAttachment);
                }

                haveFile = true;
                (ReadOnlyMemory<byte> bytes, bool tooLarge) = await ReadFileAsync(section.Body, contentLength, maxAttachmentBytes, cancel);
                if (tooLarge)
                {
                    return (null, BodyRefusal.TooLarge);
                }

                result.Attachment = bytes;
                continue;
            }

            string? text = await ReadTextAsync(section.Body, cancel);
            if (text == null)
            {
                return (null, BodyRefusal.Invalid);
            }

            result.Fields.TryAdd(name, text);
        }

        return (result, BodyRefusal.None);
    }

    static string? BoundaryOf(string? contentType)
    {
        if (string.IsNullOrEmpty(contentType) || !MediaTypeHeaderValue.TryParse(contentType, out MediaTypeHeaderValue? media) ||
            !media.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string boundary = HeaderUtilities.RemoveQuotes(media.Boundary).ToString();
        return boundary.Length is > 0 and <= 70 ? boundary : null;
    }

    static async Task<string?> ReadTextAsync(Stream stream, CancellationToken cancel)
    {
        byte[] buffer = new byte[MaxFieldBytes + 1];
        int used = 0;
        while (used < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(used), cancel);
            if (n == 0)
            {
                break;
            }

            used += n;
        }

        return used > MaxFieldBytes ? null : Encoding.UTF8.GetString(buffer, 0, used);
    }

    static async Task<(ReadOnlyMemory<byte>, bool TooLarge)> ReadFileAsync(Stream stream, long? contentLength, int max, CancellationToken cancel)
    {
        // The file cannot be longer than the whole body, nor than the cap (+1 to see an excess).
        long bound = Math.Min((long)max + 1, contentLength ?? FirstChunk);
        byte[] buffer = new byte[Math.Max(1, bound)];
        int used = 0;
        while (true)
        {
            if (used == buffer.Length)
            {
                if (used > max)
                {
                    return (ReadOnlyMemory<byte>.Empty, true);
                }

                // Only when no usable Content-Length: double, up to the cap + 1.
                Array.Resize(ref buffer, (int)Math.Min((long)max + 1, (long)buffer.Length * 2));
            }

            int n = await stream.ReadAsync(buffer.AsMemory(used), cancel);
            if (n == 0)
            {
                break;
            }

            used += n;
            if (used > max)
            {
                return (ReadOnlyMemory<byte>.Empty, true);
            }
        }

        return (buffer.AsMemory(0, used), false);
    }
}
