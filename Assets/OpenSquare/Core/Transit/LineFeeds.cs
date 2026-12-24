using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Lines whose vehicles stand for want of electricity (#1338), told once each: after a few checks in a row, so a depot being
    /// connected is not told of, and again only once the line had power for a while, so a grid that comes and goes does not repeat it.
    /// </summary>
    public sealed class FeedWatch
    {
        /// <summary>Checks in a row without power before the line is told of.</summary>
        public const int ChecksBeforeNotice = 3;

        /// <summary>Checks in a row with power before the line may be told of again.</summary>
        public const int ChecksBeforeForgetting = 60;

        readonly Dictionary<int, (int dead, int live)> m_Lines = new Dictionary<int, (int, int)>();

        /// <summary>One check of a line: true when it is to be told of now.</summary>
        public bool Check(int line, bool stands)
        {
            bool known = m_Lines.TryGetValue(line, out (int dead, int live) c);
            if (!stands)
            {
                if (!known) return false;
                // Not told of yet: a check with power starts the count again.
                if (c.dead < ChecksBeforeNotice || c.live + 1 >= ChecksBeforeForgetting) m_Lines.Remove(line);
                else m_Lines[line] = (c.dead, c.live + 1);
                return false;
            }

            m_Lines[line] = (System.Math.Min(c.dead + 1, ChecksBeforeNotice), 0);
            return c.dead == ChecksBeforeNotice - 1;
        }

        /// <summary>Forgets every line: another city was loaded.</summary>
        public void Clear() => m_Lines.Clear();

        /// <summary>Forgets the lines that are not among <paramref name="lines"/>.</summary>
        public void Keep(ICollection<int> lines)
        {
            var gone = new List<int>();
            foreach (int line in m_Lines.Keys)
            {
                if (!lines.Contains(line)) gone.Add(line);
            }

            foreach (int line in gone) m_Lines.Remove(line);
        }
    }

    /// <summary>What is said of a line whose vehicles stand without electricity (#1338).</summary>
    public static class LineFeeds
    {
        /// <summary>On the line's card.</summary>
        public static string Standing(string vehicles) =>
            // TRANSLATORS: On a transit line's card. {0} is what its vehicles are called, such as "trams"
            Translations.T("No electricity: its {0} stand.", vehicles);

        /// <summary>Why the depot that feeds the line has none, and what to do.</summary>
        public static string Cause(PowerService service, double reachMetres)
        {
            switch (service)
            {
                case PowerService.Tripped:
                    // TRANSLATORS: Why a tram or trolleybus line has no electricity
                    return Translations.T("A power line or transformer on the way to its depot was overloaded and switched itself off.");
                case PowerService.Shed:
                    // TRANSLATORS: Why a tram or trolleybus line has no electricity
                    return Translations.T("There is not enough electricity for everyone, so its depot was cut off.");
                default:
                    // TRANSLATORS: What to do about a tram or trolleybus line without electricity. {0} is a distance such as "150 m"
                    return Translations.T("Its depot is not connected to the electricity network: bring a medium-voltage or low-voltage power line within {0} of it.", DisplayUnits.Length(reachMetres));
            }
        }

        /// <summary>The body of the notice that names the lines; one line alone gets its cause too.</summary>
        public static string NoticeBody(IReadOnlyList<string> lines, PowerService service, double reachMetres)
        {
            if (lines.Count == 1)
            {
                // TRANSLATORS: A notice. {0} is a transit line by number and name, such as "12 Harbour"; a sentence with the cause follows
                return Translations.T("The vehicles of line {0} stand.", lines[0]) + " " + Cause(service, reachMetres);
            }

            // TRANSLATORS: A notice. {0} is a list of transit lines by number and name, such as "4, 12 Harbour"
            return Translations.T("The vehicles of these lines stand, because their depots get no electricity: {0}. Open a line to see why.", NoticeLines.List(lines));
        }
    }
}
