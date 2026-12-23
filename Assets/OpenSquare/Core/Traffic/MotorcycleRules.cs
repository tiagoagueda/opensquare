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

        /// <summary>
        /// The open map's country (its territory's ISO code), for the rules that hold by country where
        /// nobody passes one (<see cref="BusLanesOpen"/>, <see cref="Parking"/>, <see cref="Filtering"/>):
        /// set by <c>MapSession</c>; null with no map.
        /// </summary>
        public static Func<string> MapCountry { get; set; }

        static CountryRule<bool> s_BusLanes = new CountryRule<bool>(false);
        static CountryRule<MotorcycleParking> s_Parking = new CountryRule<MotorcycleParking>(MotorcycleParking.CarBays);
        static CountryRule<FilteringRule> s_Filtering = new CountryRule<FilteringRule>(FilteringRule.None);
        static int? s_CourierPermille;

        /// <summary>
        /// Sets how motorcycles are treated (issue #935): whether bus lanes are open to them unless a lane says
        /// otherwise, where they park unless a district says otherwise, how they filter between queues, and the
        /// share of small loads that go by motorcycle in thousandths (null: the riders' share). Null for a rule
        /// keeps the game's own: bus lanes closed, motorcycle and car bays, no filtering.
        /// </summary>
        public static void SetTreatment(CountryRule<bool> busLanes, CountryRule<MotorcycleParking> parking, CountryRule<FilteringRule> filtering, int? courierPermille)
        {
            s_BusLanes = busLanes ?? new CountryRule<bool>(false);
            s_Parking = parking ?? new CountryRule<MotorcycleParking>(MotorcycleParking.CarBays);
            s_Filtering = filtering ?? new CountryRule<FilteringRule>(FilteringRule.None);
            s_CourierPermille = courierPermille;
        }

        /// <summary>The country whose rules hold: the ruleset's own, else the open map's; empty when neither is known.</summary>
        public static string Country => s_RulesetCountry.Length > 0 ? s_RulesetCountry : (MapCountry?.Invoke() ?? string.Empty).Trim().ToUpperInvariant();

        /// <summary>The share of drivers that ride here, in thousandths: <see cref="ShareFor"/> the open map's country.</summary>
        public static int ShareHere => ShareFor(MapCountry?.Invoke());

        /// <summary>Whether bus lanes are open to motorcycles here, unless a lane is signed otherwise (<c>traffic.motorcycles_in_bus_lanes</c>).</summary>
        public static bool BusLanesOpen => s_BusLanes.For(Country);

        /// <summary>Where motorcycles may park here, unless a district says otherwise (<c>traffic.motorcycle_parking</c>); never <see cref="MotorcycleParking.Region"/>.</summary>
        public static MotorcycleParking Parking
        {
            get
            {
                MotorcycleParking rule = s_Parking.For(Country);
                return rule == MotorcycleParking.Region ? MotorcycleParking.CarBays : rule;
            }
        }

        /// <summary>How motorcycles filter between queues here (<c>traffic.motorcycle_filtering</c>).</summary>
        public static FilteringRule Filtering => s_Filtering.For(Country);

        /// <summary>The share of loads small enough for one that go by motorcycle here, in thousandths (<c>traffic.courier_motorcycle_share</c>; without it, the riders' share).</summary>
        public static int CourierSharePermille => s_CourierPermille ?? ShareHere;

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
        public static void Clear()
        {
            Set(0, null, null);
            SetTreatment(null, null, null, null);
        }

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

    /// <summary>One rule that differs by country: a default and the countries (ISO codes, any case) that have their own.</summary>
    public sealed class CountryRule<T>
    {
        readonly Dictionary<string, T> m_ByCountry = new Dictionary<string, T>(StringComparer.Ordinal);

        public T Default { get; }

        public CountryRule(T fallback) => Default = fallback;

        /// <summary>Gives a country its own rule. False when it has one already.</summary>
        public bool Add(string country, T rule)
        {
            string code = (country ?? string.Empty).Trim().ToUpperInvariant();
            if (code.Length == 0 || m_ByCountry.ContainsKey(code)) return false;
            m_ByCountry[code] = rule;
            return true;
        }

        public T For(string country) =>
            m_ByCountry.TryGetValue((country ?? string.Empty).Trim().ToUpperInvariant(), out T rule) ? rule : Default;
    }

    /// <summary>Where motorcycles may park in a district (issue #935). Part of the save format: append only.</summary>
    public enum MotorcycleParking : byte
    {
        /// <summary>As the region does (<see cref="MotorcycleRules.Parking"/>).</summary>
        Region,

        /// <summary>Only in bays for motorcycles, on the kerb or set aside in a car park.</summary>
        BaysOnly,

        /// <summary>In bays for motorcycles and in car bays, several to a bay.</summary>
        CarBays,

        /// <summary>As <see cref="CarBays"/>, and on pavements wide enough to leave people room.</summary>
        Pavements,
    }
}
