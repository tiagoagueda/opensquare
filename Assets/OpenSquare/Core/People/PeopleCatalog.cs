using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.People
{
    /// <summary>Some of the figures of <see cref="PeopleFigures"/>, by key: a country's, the world's or a ruleset's own.</summary>
    public sealed class PeopleTable
    {
        readonly SortedDictionary<string, int[]> m_Values = new SortedDictionary<string, int[]>(StringComparer.Ordinal);

        public int Count => m_Values.Count;

        /// <summary>The numbers of a key, or null where the table does not give it.</summary>
        public int[] Get(string key) => m_Values.TryGetValue(key, out int[] v) ? (int[])v.Clone() : null;

        /// <summary>Gives a key its numbers, over any it had; returns why not when they are not sound, else null.</summary>
        public string Set(string name, int[] values)
        {
            PeopleKey key = PeopleKeys.Find(name);
            if (key == null) return $"unknown key '{name}'";
            string problem = key.Problem(values);
            if (problem == null) m_Values[name] = (int[])values.Clone();
            return problem;
        }

        /// <summary>
        /// Puts the table's figures over those in <paramref name="figures"/>; the keys it does not give stay.
        /// Homes of one person are counted in two keys, often from different years. They then agree: the sizes'
        /// share stands, as the sizes are mostly the newer count, and the kinds' only where the table has no sizes.
        /// </summary>
        public void Over(ref PeopleFigures figures)
        {
            foreach (KeyValuePair<string, int[]> v in m_Values) PeopleKeys.Find(v.Key).Put(ref figures, v.Value);

            PeopleKey sizes = PeopleKeys.Find("household_sizes"), kinds = PeopleKeys.Find("household_kinds");
            if (m_Values.ContainsKey(sizes.Name)) kinds.Put(ref figures, WithFirst(kinds.Of(figures), figures.Size1));
            else if (m_Values.ContainsKey(kinds.Name)) sizes.Put(ref figures, WithFirst(sizes.Of(figures), figures.KindOnePerson));
        }

        /// <summary>
        /// Whole percents with the first one given and the others sharing what it leaves in their own proportion, 100 in
        /// all: rounded down, then one more to those that lost most, the earlier first. Others that are all zero share evenly.
        /// </summary>
        public static int[] WithFirst(int[] percents, int first)
        {
            if (percents[0] == first) return (int[])percents.Clone();
            int n = percents.Length, others = 0, left = 100 - first;
            for (int i = 1; i < n; i++) others += percents[i];
            var result = new int[n];
            var lost = new int[n];
            result[0] = first;
            for (int i = 1; i < n; i++)
            {
                int share = left * (others == 0 ? 1 : percents[i]), of = others == 0 ? n - 1 : others;
                result[i] = share / of;
                lost[i] = share % of;
            }

            int rest = left;
            for (int i = 1; i < n; i++) rest -= result[i];
            for (; rest > 0; rest--)
            {
                int most = 1;
                for (int i = 2; i < n; i++)
                {
                    if (lost[i] > lost[most]) most = i;
                }

                result[most]++;
                lost[most] = -1;
            }

            return result;
        }
    }

    /// <summary>
    /// The figures of people by country (issue #1870): every package's
    /// <c>people/*.toml</c>, a table for each ISO 3166 code and one named
    /// <c>world</c>. A later package's keys replace an earlier one's, country by
    /// country and key by key. Read once as the packages load; a game takes its
    /// own copy when it starts (<see cref="For"/>) and never looks here again.
    /// Pure.
    /// </summary>
    public sealed class PeopleCatalog
    {
        public const string Folder = "people/";

        /// <summary>The table for invented maps and countries without one.</summary>
        public const string World = "world";

        readonly Dictionary<string, PeopleTable> m_Tables = new Dictionary<string, PeopleTable>(StringComparer.Ordinal);

        /// <summary>The running game's tables; empty until its packages are loaded.</summary>
        public static PeopleCatalog Current { get; set; } = new PeopleCatalog();

        /// <summary>The <c>people</c> table of the ruleset in force, which goes over the country's key by key; null when it has none.</summary>
        public static PeopleTable OfRuleset { get; set; }

        /// <summary>Tables held, the world's among them.</summary>
        public int Count => m_Tables.Count;

        /// <summary>The table of a country (ISO 3166 code, any case) or <see cref="World"/>; null when no package has one.</summary>
        public PeopleTable Get(string place)
        {
            string key = place?.Trim();
            if (string.IsNullOrEmpty(key)) return null;
            return m_Tables.TryGetValue(key == World ? key : key.ToUpperInvariant(), out PeopleTable table) ? table : null;
        }

        /// <summary>
        /// The figures a new game in a country starts with, key by key: the
        /// ruleset's, the country's, the world's, the game's own. With no table
        /// at all (no packages) they are the built-in ones and rules.
        /// </summary>
        public PeopleFigures For(string country, PeopleTable ruleset = null)
        {
            PeopleFigures figures = PeopleFigures.Default;
            if (m_Tables.Count == 0 && (ruleset == null || ruleset.Count == 0)) return figures;
            figures.BuiltIn = 0;
            Get(World)?.Over(ref figures);
            PeopleTable own = string.Equals(country?.Trim(), World, StringComparison.OrdinalIgnoreCase) ? null : Get(country);
            if (own != null)
            {
                own.Over(ref figures);
                figures.Country = country.Trim().ToUpperInvariant();
            }

            ruleset?.Over(ref figures);
            return figures;
        }

        /// <summary>Every <c>people/*.toml</c> of the packages in load order. What is not sound is left out and reported.</summary>
        public static PeopleCatalog Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var catalog = new PeopleCatalog();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.ListFiles())
                {
                    if (!path.StartsWith(Folder, StringComparison.Ordinal) || !path.EndsWith(".toml", StringComparison.Ordinal)) continue;
                    catalog.Read($"{package.Id}: {path}", package.ReadText(path), errors);
                }
            }

            return catalog;
        }

        /// <summary>Adds one file's tables, over what is there. A figure that is not sound is left out, so the world's is used.</summary>
        public void Read(string where, string text, List<string> errors)
        {
            Dictionary<string, object> root;
            try
            {
                root = TomlLite.Parse(text);
            }
            catch (TomlLite.ParseException e)
            {
                errors?.Add($"{where}: {e.Message}");
                return;
            }

            foreach (KeyValuePair<string, object> place in root)
            {
                if (place.Key == "source") continue; // the sources are for readers of the file
                if (place.Key != World && !PeopleKeys.IsCountry(place.Key))
                {
                    errors?.Add($"{where}: '{place.Key}' is not an ISO 3166 code of two capitals, nor 'world'");
                    continue;
                }

                if (!(place.Value is Dictionary<string, object> keys))
                {
                    errors?.Add($"{where}: [{place.Key}] must be a table");
                    continue;
                }

                if (!m_Tables.TryGetValue(place.Key, out PeopleTable table)) table = new PeopleTable();
                foreach (KeyValuePair<string, object> key in keys)
                {
                    string problem = table.Set(key.Key, Numbers(key.Value));
                    if (problem != null) errors?.Add($"{where}: [{place.Key}] {problem}");
                }

                if (table.Count > 0) m_Tables[place.Key] = table;
            }
        }

        /// <summary>The numbers of <c>{ v = [1, 2], source = "..." }</c>, or of a plain list; null when it is neither.</summary>
        static int[] Numbers(object value)
        {
            if (value is Dictionary<string, object> entry && !entry.TryGetValue("v", out value)) return null;
            if (!(value is List<object> list)) return null;
            var numbers = new int[list.Count];
            for (int i = 0; i < numbers.Length; i++)
            {
                if (!(list[i] is long n) || n < int.MinValue || n > int.MaxValue) return null;
                numbers[i] = (int)n;
            }

            return numbers;
        }
    }
}
