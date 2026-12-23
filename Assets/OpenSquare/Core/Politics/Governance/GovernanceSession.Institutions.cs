using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// The institutions of one ruleset (issue #1414), as a town of the game uses them:
    /// its offices, its elections and approvals, its taxes and its country. Everything
    /// else a ruleset says (roads, rail, prices, the currency, the calendar) is the
    /// game's one ruleset's, for every town.
    /// </summary>
    public sealed class TownInstitutions
    {
        public TownInstitutions(string rulesetId, string country, GovernanceDefinition governance = null, IFiscalRules fiscal = null, IPoliticalRules politics = null)
        {
            RulesetId = rulesetId ?? string.Empty;
            Country = country ?? string.Empty;
            Governance = governance;
            Fiscal = fiscal;
            Politics = politics;
        }

        /// <summary>The ruleset's full id (<c>core.rules-uk/district</c>).</summary>
        public string RulesetId { get; }

        /// <summary>Its country (ISO 3166 code), or empty.</summary>
        public string Country { get; }

        /// <summary>Its offices, or null (the main municipality's).</summary>
        public GovernanceDefinition Governance { get; }

        /// <summary>Its taxes, fees, state transfers and debt limit, or null (the economy's).</summary>
        public IFiscalRules Fiscal { get; }

        /// <summary>Its elected bodies, elections and approvals, or null (the main municipality's).</summary>
        public IPoliticalRules Politics { get; }

        /// <summary>
        /// Whether towns under these and <paramref name="other"/> institutions have the same region
        /// above them: the same ruleset, or rulesets of the same country.
        /// </summary>
        public bool SharesRegionWith(TownInstitutions other) =>
            other != null &&
            (string.Equals(RulesetId, other.RulesetId, StringComparison.Ordinal) ||
             (Country.Length > 0 && string.Equals(Country, other.Country, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Institutions per neighbour town (issue #1414). A neighbour may name the ruleset its
    /// institutions come from (<see cref="NeighbourRulesets"/>); its government, budget and
    /// politics are then made under that ruleset, its homes and firms pay its own taxes
    /// (<see cref="LandBudget"/>), and it is the region's only when it shares the main
    /// municipality's country or ruleset (<see cref="SharesRegion"/>). A neighbour that names
    /// none, or one whose package is missing, works under the main municipality's rules as
    /// before; the name is kept, so the package can come back. Saved in the
    /// <c>governance</c> section before the neighbours' governments (layout 8).
    /// </summary>
    public static partial class GovernanceSession
    {
        /// <summary>The longest ruleset id kept for a neighbour (a save holding a longer one is refused).</summary>
        public const int MaxRulesetId = 200;

        static readonly SortedDictionary<byte, string> s_Rulesets = new SortedDictionary<byte, string>();
        static readonly Dictionary<byte, TownInstitutions> s_Institutions = new Dictionary<byte, TownInstitutions>();

        /// <summary>
        /// The rulesets the next new game's neighbours take their institutions from, by
        /// neighbour number, or null (none names one). Applied by <see cref="Start"/> before
        /// <see cref="Started"/>, so the lobby seats people in the right offices. A loaded
        /// game keeps its own (but see <see cref="NextRulesetsOverLoad"/>). A scenario's <c>neighbours</c> set it.
        /// </summary>
        public static IReadOnlyDictionary<byte, string> NextNeighbourRulesets { get; set; }

        /// <summary>
        /// Whether <see cref="NextNeighbourRulesets"/> applies to a government read from a save too: a new
        /// scenario game's, whose starting city is a save. For the next <see cref="Start"/> only.
        /// </summary>
        public static bool NextRulesetsOverLoad { get; set; }

        /// <summary>The main municipality's institutions: which ruleset and country the region above it belongs to. Set with the ruleset, null before.</summary>
        public static TownInstitutions HomeInstitutions { get; set; }

        /// <summary>
        /// Finds a ruleset's institutions for a neighbour by the ruleset's full id, or null when
        /// it is not installed. Set by the government system, which can read rulesets.
        /// </summary>
        public static Func<string, byte, TownInstitutions> FindInstitutions;

        /// <summary>The ruleset each neighbour takes its institutions from, by neighbour number; one that is not here follows the main municipality's.</summary>
        public static IReadOnlyDictionary<byte, string> NeighbourRulesets => s_Rulesets;

        /// <summary>
        /// Names the ruleset neighbour <paramref name="number"/> takes its institutions from (null
        /// or empty: the main municipality's). False for a number that is no neighbour's, an id
        /// too long, or a neighbour that already has a government.
        /// </summary>
        public static bool SetNeighbourRuleset(byte number, string rulesetId)
        {
            if (!IsNeighbour(number) || s_Neighbours.ContainsKey(number) || (rulesetId != null && rulesetId.Length > MaxRulesetId))
            {
                return false;
            }

            s_Institutions.Remove(number);
            if (string.IsNullOrEmpty(rulesetId))
            {
                s_Rulesets.Remove(number);
            }
            else
            {
                s_Rulesets[number] = rulesetId;
            }

            return true;
        }

        /// <summary>
        /// The institutions neighbour <paramref name="number"/> has of its own, or null: it names
        /// no ruleset, or names one that is not installed.
        /// </summary>
        public static TownInstitutions InstitutionsOf(byte number)
        {
            if (!s_Rulesets.TryGetValue(number, out string id) || FindInstitutions == null)
            {
                return null;
            }

            if (!s_Institutions.TryGetValue(number, out TownInstitutions found))
            {
                found = FindInstitutions(id, number);
                s_Institutions[number] = found;   // null too: a missing package is looked for once a game
            }

            return found;
        }

        /// <summary>
        /// Whether <paramref name="municipality"/> lies in the main municipality's region: the main
        /// municipality, and a neighbour under its ruleset or one of its country, governed by
        /// players or not. A neighbour without institutions of its own does.
        /// </summary>
        public static bool SharesRegion(byte municipality)
        {
            TownInstitutions own = InstitutionsOf(municipality);
            return own == null || HomeInstitutions == null || own.SharesRegionWith(HomeInstitutions);
        }

        /// <summary>
        /// The budget the property and business taxes at <paramref name="municipality"/>'s land are
        /// charged under and paid to, when that is not the main municipality's: a neighbour's
        /// governed by players under institutions of its own. Null otherwise.
        /// </summary>
        public static MunicipalBudget LandBudget(byte municipality) =>
            s_Neighbours.ContainsKey(municipality) && InstitutionsOf(municipality)?.Fiscal != null ? BudgetOf(municipality) : null;

        /// <summary>True when some neighbour governed by players has institutions of its own.</summary>
        public static bool AnyOwnInstitutions
        {
            get
            {
                foreach (byte n in s_Rulesets.Keys)
                {
                    if (s_Neighbours.ContainsKey(n) && InstitutionsOf(n) != null) return true;
                }

                return false;
            }
        }

        // The offices a neighbour's government is made or read under.
        static GovernanceDefinition DefinitionFor(byte number, GovernanceDefinition home) => InstitutionsOf(number)?.Governance ?? home;

        static void ApplyNextRulesets()
        {
            if (NextNeighbourRulesets == null)
            {
                return;
            }

            foreach (KeyValuePair<byte, string> pair in NextNeighbourRulesets)
            {
                SetNeighbourRuleset(pair.Key, pair.Value);
            }
        }

        static void ClearInstitutions()
        {
            s_Rulesets.Clear();
            s_Institutions.Clear();
        }

        // ---- saving (municipalities layout 3) ----------------------------------------

        static void WriteRulesets(BinaryWriter o)
        {
            o.Write(s_Rulesets.Count);
            foreach (KeyValuePair<byte, string> pair in s_Rulesets)
            {
                o.Write(pair.Key);
                o.Write(pair.Value);
            }
        }

        static void ReadRulesets(BinaryReader i)
        {
            int count = i.ReadInt32();
            if (count < 0 || count > LastNeighbour - HomeMunicipality)
            {
                throw new InvalidDataException($"governance save names rulesets for {count} neighbours");
            }

            for (int k = 0; k < count; k++)
            {
                byte number = i.ReadByte();
                string id = i.ReadString();
                if (!IsNeighbour(number) || s_Rulesets.ContainsKey(number) || id.Length == 0 || id.Length > MaxRulesetId)
                {
                    throw new InvalidDataException($"governance save has a bad or repeated ruleset for neighbour {number}");
                }

                s_Rulesets[number] = id;
            }
        }
    }
}
