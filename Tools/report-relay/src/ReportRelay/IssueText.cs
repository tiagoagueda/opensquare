using System.Text;

namespace ReportRelay;

/// <summary>
/// Turns a report into the issue's title and Markdown body without letting
/// the reporter's text act as markup: one-line fields have every ASCII
/// punctuation mark backslash-escaped (so no HTML, links or images), and
/// longer text sits in a fenced code block longer than any run of backticks in
/// it. In all of it, "@name", "#123" and "!123" get an invisible zero-width
/// space after the sign, so a report cannot mention people or reference other
/// issues and pull requests.
/// </summary>
public static class IssueText
{
    const char ZeroWidthSpace = '\u200B';

    public static string Title(Report report) => Neutralise(report.Title);

    /// <summary>The body; <paramref name="inlineLog"/> is the log text written in, or null when attached or absent.</summary>
    public static string Body(Report report, string? inlineLog, bool attachmentUploaded)
    {
        var sb = new StringBuilder();
        sb.Append("Reported without an account through the report relay (")
            .Append(report.Source == "game" ? "in the game" : "web form")
            .Append("). Remove the contact before moving it to the public repository.\n\n");
        Field(sb, "Version", report.Version);
        Field(sb, "Platform", report.Platform);
        Field(sb, "Contact", report.Contact);
        sb.Append("\n**Description**\n\n");
        Block(sb, report.Description);

        if (inlineLog != null)
        {
            sb.Append("\n<details><summary>Log</summary>\n\n");
            Block(sb, inlineLog);
            sb.Append("\n</details>\n");
        }
        else if (report.AttachmentKind != AttachmentKind.None)
        {
            string what = report.AttachmentKind == AttachmentKind.Save ? "A saved city" : "A log";
            sb.Append('\n').Append(what).Append(attachmentUploaded ? " is attached." : " came with the report, but could not be attached.").Append('\n');
        }

        return sb.ToString();
    }

    static void Field(StringBuilder sb, string name, string value)
    {
        sb.Append("- ").Append(name).Append(": ");
        sb.Append(value.Length == 0 ? "(none)" : Escape(value));
        sb.Append('\n');
    }

    /// <summary>A fenced code block holding the text as written.</summary>
    public static void Block(StringBuilder sb, string text)
    {
        string fence = new('`', Math.Max(3, LongestRun(text, '`') + 1));
        sb.Append(fence).Append("text\n").Append(Neutralise(text));
        if (text.Length == 0 || text[^1] != '\n')
        {
            sb.Append('\n');
        }

        sb.Append(fence).Append('\n');
    }

    /// <summary>One line of plain text: ASCII punctuation escaped with a backslash, then neutralised.</summary>
    public static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length * 2);
        foreach (char c in text)
        {
            if (c < 128 && char.IsPunctuation(c) || c < 128 && char.IsSymbol(c))
            {
                sb.Append('\\');
            }

            sb.Append(c);
        }

        return Neutralise(sb.ToString());
    }

    /// <summary>Breaks mentions (@name) and references (#1, !1) with a zero-width space after the sign.</summary>
    public static string Neutralise(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            sb.Append(c);
            if (i + 1 >= text.Length)
            {
                continue;
            }

            char next = text[i + 1];
            if (next == '\\' && i + 2 < text.Length)
            {
                next = text[i + 2]; // an escaped sign, as in "\@\#1"
            }

            bool mention = c == '@' && (char.IsLetterOrDigit(next) || next == '_' || next == '-' || next == '.');
            bool reference = (c == '#' || c == '!') && char.IsDigit(next);
            if (mention || reference)
            {
                sb.Append(ZeroWidthSpace);
            }
        }

        return sb.ToString();
    }

    static int LongestRun(string text, char c)
    {
        int best = 0, run = 0;
        foreach (char x in text)
        {
            run = x == c ? run + 1 : 0;
            best = Math.Max(best, run);
        }

        return best;
    }
}
