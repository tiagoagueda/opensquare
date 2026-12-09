using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// Who rides a motorcycle (issue #926; see docs/design/TRAFFIC.md, "Motorcycles"). The ruleset's
    /// <c>traffic.motorcycle_share</c> gives the share of the people who drive that ride a motorcycle
    /// or moped instead of a car: a number, or a table by country (<c>default</c>, then regions with a
    /// <c>share</c> and their <c>countries</c>), as most of South-East Asia rides and most of Europe drives.
    /// The country is the ruleset's own (<c>country = "FR"</c>), or for a ruleset with none the map's
    /// (its territory's ISO code, <see cref="ShareFor"/>). Which people ride is fixed by their household
    /// and their own id, so the same person always rides the same vehicle and every machine picks alike.
    /// No share, no one, before a game starts and in tests, so such a city runs as it did before motorcycles.
    /// </summary>
    public static class MotorcycleRules
    {
        static Dictionary<string, int> s_ByCountry;
        static string s_RulesetCountry = string.Empty;

        /// <summary>The share of drivers that ride a motorcycle, in thousandths (0 to 1000), where no country of the ruleset's table applies.</summary>
        public static int SharePermille { get; set; }

        /// <summary>Sets the rules in force: the default share, the shares by ISO country code (null for none) and the ruleset's own country (empty for none).</summary>
        public static void Set(int defaultPermille, IReadOnlyDictionary<string, int> byCountry, string rulesetCountry)
        {
            SharePermille = defaultPermille;
            s_RulesetCountry = (rulesetCountry ?? string.Empty).Trim().ToUpperInvariant();
            s_ByCountry = null;
            if (byCountry != null && byCountry.Count > 0)
            {
                s_ByCountry = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, int> kv in byCountry) s_ByCountry[kv.Key.Trim().ToUpperInvariant()] = kv.Value;
            }
        }

        /// <summary>No rules: no one rides.</summary>
        public static void Clear() => Set(0, null, null);

        /// <summary>
        /// The share in thousandths for a city on a map of <paramref name="mapCountry"/> (ISO code, empty when
        /// unknown): the ruleset's country's when it has one, else the map's, from the table; else the default.
        /// </summary>
        public static int ShareFor(string mapCountry)
        {
            string country = s_RulesetCountry.Length > 0 ? s_RulesetCountry : (mapCountry ?? string.Empty).Trim().ToUpperInvariant();
            return s_ByCountry != null && country.Length > 0 && s_ByCountry.TryGetValue(country, out int share) ? share : SharePermille;
        }

        /// <summary>Whether the person <paramref name="person"/> of household <paramref name="household"/> rides a motorcycle when the share is <paramref name="sharePermille"/>.</summary>
        public static bool Rides(int sharePermille, uint household, ulong person)
        {
            if (sharePermille <= 0)
            {
                return false;
            }

            if (sharePermille >= 1000)
            {
                return true;
            }

            ulong z = (household * 0x9E3779B97F4A7C15UL) ^ (person + 0xD1B54A32D192ED03UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (int)(z % 1000UL) < sharePermille;
        }

        /// <summary><see cref="Rides(int, uint, ulong)"/> with the default share in force.</summary>
        public static bool Rides(uint household, ulong person) => Rides(SharePermille, household, person);
    }
}
