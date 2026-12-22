using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Guide
{
    /// <summary>
    /// What the city's ruleset says, for the guide's <c>{rule:name}</c> placeholders (issue #673): a page
    /// says this city's election term, debt limit and tax approver, not a number of some other place.
    /// The names are the fixed list <see cref="Names"/>; an unknown name stays as written, and the package
    /// check reports it. Built from the same facts the loading tips read (<see cref="TipRuleset"/>).
    /// Unity-free.
    /// </summary>
    public sealed class GuideFacts
    {
        public const string ElectionTerm = "election_term";
        public const string DebtLimit = "debt_limit";
        public const string TaxApprover = "tax_approver";
        public const string HeavyRailOwner = "heavy_rail_owner";
        public const string PowerGridOwner = "power_grid_owner";
        public const string RulesetName = "ruleset_name";

        /// <summary>Every placeholder a page may use: <c>{rule:election_term}</c>...</summary>
        public static readonly IReadOnlyList<string> Names = new[]
        {
            ElectionTerm, DebtLimit, TaxApprover, HeavyRailOwner, PowerGridOwner, RulesetName,
        };

        static readonly HashSet<string> s_Known = new HashSet<string>(Names, StringComparer.Ordinal);

        const string Open = "{rule:";

        /// <summary>No ruleset (the main menu): every placeholder reads as the ruleset's own.</summary>
        public static readonly GuideFacts None = new GuideFacts(new Dictionary<string, string>());

        readonly Dictionary<string, string> m_Values;

        public GuideFacts(Dictionary<string, string> values)
        {
            m_Values = values ?? new Dictionary<string, string>();
        }

        /// <summary>The facts of a ruleset (<see cref="TipRuleset"/>), in the player's language; <see cref="None"/> for null.</summary>
        public static GuideFacts From(TipRuleset rules)
        {
            if (rules == null) return None;
            // TRANSLATORS: "the state": A text in the guide facts. Short text: keep the translation short too | "the city": A text in the guide facts. Short text: keep the translation short too
            string State(bool state) => state ? Translations.T("the state") : Translations.T("the city");
            return new GuideFacts(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [ElectionTerm] = rules.ElectionTermYears > 0
                    // TRANSLATORS: A text in the guide facts. {0} is the count
                    ? Translations.N(rules.ElectionTermYears, "{0} year", "{0} years")
                    : Translations.T("no fixed term"),
                [DebtLimit] = rules.DebtMultipleMilli > 0
                    // TRANSLATORS: A text in the guide facts. {0} is the debt multiple milli
                    ? Translations.T("{0:0.##} times a year's revenue", rules.DebtMultipleMilli / 1000.0)
                    // TRANSLATORS: A text in the guide facts. Short text: keep the translation short too
                    : Translations.T("no limit"),
                // TRANSLATORS: A text in the guide facts. Short text: keep the translation short too
                [TaxApprover] = rules.TaxNeedsAssembly ? Translations.T("the assembly's vote") : Translations.T("the mayor"),
                [HeavyRailOwner] = State(rules.StateOwnsHeavyRail),
                [PowerGridOwner] = State(rules.StateOwnsPowerGrid),
                [RulesetName] = rules.Name ?? string.Empty,
            });
        }

        /// <summary>The value of a placeholder, or null when <paramref name="name"/> is not one.</summary>
        public string Value(string name)
        {
            if (!s_Known.Contains(name)) return null;
            return m_Values.TryGetValue(name, out string value) ? value : Translations.T("set by the ruleset");
        }

        /// <summary>The text with each known placeholder filled in; unknown ones stay as written.</summary>
        public string Resolve(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(Open, StringComparison.Ordinal) < 0) return text;
            var sb = new System.Text.StringBuilder(text.Length + 16);
            int at = 0;
            while (at < text.Length)
            {
                int start = text.IndexOf(Open, at, StringComparison.Ordinal);
                if (start < 0)
                {
                    sb.Append(text, at, text.Length - at);
                    break;
                }

                int end = text.IndexOf('}', start);
                if (end < 0)
                {
                    sb.Append(text, at, text.Length - at);
                    break;
                }

                sb.Append(text, at, start - at);
                string name = text.Substring(start + Open.Length, end - start - Open.Length);
                string value = Value(name);
                sb.Append(value ?? text.Substring(start, end - start + 1));
                at = end + 1;
            }

            return sb.ToString();
        }

        /// <summary>The names in <paramref name="text"/>'s placeholders that are not in <see cref="Names"/>.</summary>
        public static IEnumerable<string> Unknown(string text)
        {
            if (string.IsNullOrEmpty(text)) yield break;
            int at = 0;
            while (true)
            {
                int start = text.IndexOf(Open, at, StringComparison.Ordinal);
                if (start < 0) yield break;
                int end = text.IndexOf('}', start);
                if (end < 0) yield break;
                string name = text.Substring(start + Open.Length, end - start - Open.Length);
                if (!s_Known.Contains(name)) yield return name;
                at = end + 1;
            }
        }
    }
}
