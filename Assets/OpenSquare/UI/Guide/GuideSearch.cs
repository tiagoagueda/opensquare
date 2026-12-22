using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Guide;

namespace OpenSquare.UI
{
    /// <summary>
    /// The guide's search (issue #673), Unity-free so it is tested in .NET (<c>GuideTests</c>). It is the
    /// tool search's matching (<see cref="HudSearch"/>: every word typed must be found, case and accents do
    /// not matter, a title that starts with it comes first) over a page's title, keywords, summary and text,
    /// in the player's language and in English.
    /// </summary>
    public static class GuideSearch
    {
        /// <summary>The pages that match <paramref name="query"/>, best first; none for an empty query.</summary>
        /// <param name="show">A page's English text in the player's language, ready to read (translated, rules filled in).</param>
        public static List<GuidePage> Find(IReadOnlyList<GuidePage> pages, string query, int limit, Func<GuidePage, string, string> show = null)
        {
            show ??= (page, text) => text;
            var entries = new List<HudSearchEntry>(pages.Count);
            foreach (GuidePage page in pages)
            {
                entries.Add(new HudSearchEntry
                {
                    Kind = HudSearchKind.Guide,
                    Id = page.FullId,
                    Name = show(page, page.Title),
                    EnglishName = page.Title,
                    Group = Haystack(page, show),
                    Target = page,
                });
            }

            var found = new List<GuidePage>();
            foreach (HudSearchEntry entry in HudSearch.Find(entries, query, limit)) found.Add((GuidePage)entry.Target);
            return found;
        }

        /// <summary>Everything a page says, as one string to search: both languages, markup left out.</summary>
        public static string Haystack(GuidePage page, Func<GuidePage, string, string> show)
        {
            var sb = new StringBuilder();
            foreach (string english in page.Texts())
            {
                if (string.IsNullOrEmpty(english)) continue;
                sb.Append(GuideText.Plain(english)).Append(' ');
                string shown = show(page, english);
                if (shown != english) sb.Append(GuideText.Plain(shown)).Append(' ');
            }

            return sb.ToString();
        }

        /// <summary>
        /// What the tool search finds a page by: its title, keywords and summary, and nothing of its sections
        /// (the guide's own search has those), so a long page does not crowd out a tool. They ride in the
        /// <see cref="HudSearchEntry.Id"/>, which the matching reads and nothing shows.
        /// </summary>
        public static HudSearchEntry ToolSearchEntry(GuidePage page, string title, string group)
        {
            return new HudSearchEntry
            {
                Kind = HudSearchKind.Guide,
                Id = page.FullId + " " + string.Join(" ", page.Keywords) + " " + page.Summary,
                Name = title,
                EnglishName = page.Title,
                Group = group,
                Target = page,
            };
        }
    }
}
