using System;
using System.Text;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// The sides an area asks for as words, for a map's <c>territory.json</c> (issue #1729): "road:left, tram:right", with
    /// the names of a ruleset's <c>sides</c> table. A kind of network not named follows the map; none named: empty.
    /// </summary>
    public static class DrivingSidesText
    {
        static readonly string[] s_Networks = { "road", "heavy_rail", "light_rail", "tram", "metro" };

        public static string Write(DrivingSides sides)
        {
            var text = new StringBuilder();
            DrivingSide[] all = { sides.Road, sides.HeavyRail, sides.LightRail, sides.Tram, sides.Metro };
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == DrivingSide.Default) continue;
                if (text.Length > 0) text.Append(", ");
                text.Append(s_Networks[i]).Append(':').Append(all[i].ToString().ToLowerInvariant());
            }

            return text.ToString();
        }

        /// <summary>Reads what <see cref="Write"/> wrote, or a person did; a word it does not know is left out, so a map of a newer game still opens.</summary>
        public static DrivingSides Read(string text)
        {
            var all = new DrivingSide[s_Networks.Length];
            foreach (string part in (text ?? string.Empty).Split(','))
            {
                int colon = part.IndexOf(':');
                if (colon < 0) continue;
                int network = Array.IndexOf(s_Networks, part.Substring(0, colon).Trim().ToLowerInvariant());
                if (network < 0) continue;
                switch (part.Substring(colon + 1).Trim().ToLowerInvariant())
                {
                    case "right": all[network] = DrivingSide.Right; break;
                    case "left": all[network] = DrivingSide.Left; break;
                    case "reverse": all[network] = DrivingSide.Reverse; break;
                }
            }

            return new DrivingSides { Road = all[0], HeavyRail = all[1], LightRail = all[2], Tram = all[3], Metro = all[4] };
        }
    }
}
