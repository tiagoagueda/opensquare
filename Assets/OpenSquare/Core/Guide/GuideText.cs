using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenSquare.Core.Guide
{
    /// <summary>A run of a paragraph: plain, bold, or a link to another page.</summary>
    public readonly struct GuideSpan
    {
        public readonly string Text;
        public readonly bool Bold;

        /// <summary>The page the text links to; null for plain text.</summary>
        public readonly string Link;

        public GuideSpan(string text, bool bold, string link)
        {
            Text = text;
            Bold = bold;
            Link = link;
        }
    }

    /// <summary>
    /// The guide's text markup (issue #673): paragraphs, <c>**bold**</c> and <c>[words](page-id)</c>, and
    /// nothing else. Anything that is not exactly one of those stays as written, so a package's text can
    /// never add a tag, a colour or a link out of the game. Unity-free.
    /// </summary>
    public static class GuideText
    {
        static readonly Regex s_LinkId = new Regex("^[a-z0-9][a-z0-9_./-]*$", RegexOptions.CultureInvariant);

        /// <summary>The paragraphs of a text: one for each line, blank lines dropped.</summary>
        public static List<string> Paragraphs(string text)
        {
            var paragraphs = new List<string>();
            if (string.IsNullOrEmpty(text)) return paragraphs;
            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.Length > 0) paragraphs.Add(trimmed);
            }

            return paragraphs;
        }

        /// <summary>A paragraph's runs, in order.</summary>
        public static List<GuideSpan> Spans(string paragraph)
        {
            var spans = new List<GuideSpan>();
            if (string.IsNullOrEmpty(paragraph)) return spans;
            var plain = new System.Text.StringBuilder();
            void Flush()
            {
                if (plain.Length == 0) return;
                spans.Add(new GuideSpan(plain.ToString(), false, null));
                plain.Clear();
            }

            int i = 0;
            while (i < paragraph.Length)
            {
                if (string.CompareOrdinal(paragraph, i, "**", 0, 2) == 0)
                {
                    int close = paragraph.IndexOf("**", i + 2, StringComparison.Ordinal);
                    if (close > i + 2)
                    {
                        Flush();
                        spans.Add(new GuideSpan(paragraph.Substring(i + 2, close - i - 2), true, null));
                        i = close + 2;
                        continue;
                    }
                }
                else if (paragraph[i] == '[')
                {
                    int end = paragraph.IndexOf(']', i + 1);
                    if (end > i + 1 && end + 1 < paragraph.Length && paragraph[end + 1] == '(')
                    {
                        int close = paragraph.IndexOf(')', end + 2);
                        if (close > end + 2)
                        {
                            string target = paragraph.Substring(end + 2, close - end - 2);
                            if (target.Length <= 100 && s_LinkId.IsMatch(target))
                            {
                                Flush();
                                spans.Add(new GuideSpan(paragraph.Substring(i + 1, end - i - 1), false, target));
                                i = close + 1;
                                continue;
                            }
                        }
                    }
                }

                plain.Append(paragraph[i]);
                i++;
            }

            Flush();
            return spans;
        }

        /// <summary>The text without its markup, to search: bold and link words stay, the page ids go.</summary>
        public static string Plain(string text)
        {
            var sb = new System.Text.StringBuilder();
            foreach (string paragraph in Paragraphs(text))
            {
                foreach (GuideSpan span in Spans(paragraph)) sb.Append(span.Text);
                sb.Append(' ');
            }

            return sb.ToString().Trim();
        }
    }
}
