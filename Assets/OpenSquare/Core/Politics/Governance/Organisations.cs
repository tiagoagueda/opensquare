using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    /// <summary>What an organisation beside the government is (issue #1410).</summary>
    public enum OrganisationKind : byte
    {
        /// <summary>A private company: a bus or rail operator, a water or power concessionaire.</summary>
        Company,

        /// <summary>A company a government owns (a municipal transport company, a national railway).</summary>
        PublicCompany,

        /// <summary>A company its members or workers own.</summary>
        Cooperative,
    }

    /// <summary>
    /// An organisation beside the government's levels (issue #1410): a
    /// company with offices of its own (a CEO, a head of operations), whose
    /// permissions count only on what it owns (<see cref="Owns"/>), as a
    /// district manager's count only in their district. Read from a
    /// governance file's <c>organisations</c> (docs/GOVERNANCE.md, "Organisations").
    /// </summary>
    public sealed class OrganisationDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Its name, as the file gives it (a proper name: not translated).</summary>
        public string Name { get; internal set; }

        /// <summary>Lucide icon name.</summary>
        public string Icon { get; internal set; }

        public OrganisationKind Kind { get; internal set; }

        /// <summary>What it owns, as owner patterns (<see cref="Owners"/>): <c>transit_operator:concession</c>, <c>utility_concession:*</c>.</summary>
        public IReadOnlyList<string> Owns { get; internal set; } = Array.Empty<string>();

        /// <summary>
        /// What its owners start its books with, cents (issue #1411, <c>capital</c>
        /// in whole money units): its cash on the first day, and again after an
        /// insolvency. <see cref="DefaultCapitalCents"/> when the file names none.
        /// </summary>
        public long CapitalCents { get; internal set; } = DefaultCapitalCents;

        /// <summary>A company's capital when its file names none: 2 000 000 in money units.</summary>
        public const long DefaultCapitalCents = 200_000_000;

        /// <summary>
        /// How deep its overdraft may go, cents (issue #1411, <c>debt_limit</c>
        /// in whole money units): a private company overdrawn by more than this
        /// when a month is settled is insolvent at once, grace or not. Its
        /// <see cref="CapitalCents"/> when the file names none.
        /// </summary>
        public long DebtLimitCents
        {
            get => m_DebtLimitCents >= 0 ? m_DebtLimitCents : CapitalCents;
            internal set => m_DebtLimitCents = value;
        }

        long m_DebtLimitCents = -1;

        /// <summary>True when <paramref name="owner"/> (an owner key, <see cref="Owners"/>) is this organisation's.</summary>
        public bool OwnsKey(string owner) => owner != null && Owns.Any(p => Owners.Matches(p, owner));
    }

    /// <summary>
    /// Owner keys (issue #1410): who a line, a vehicle or a facility belongs
    /// to, as <c>kind:id</c>. A command that touches something owned reports
    /// its owners (<c>IOwnedCommand</c>), and an organisation's offices may
    /// act on it when the organisation <see cref="OrganisationDefinition.Owns"/>
    /// the key. A pattern in <c>owns</c> may end in <c>*</c> for every id of a kind.
    /// </summary>
    public static class Owners
    {
        /// <summary>A transit operator's (<c>TransitOperator.Id</c>): its lines and its fleet.</summary>
        public const string TransitOperatorKind = "transit_operator";

        /// <summary>A utility layer handed to a concessionaire (the layer's name in snake_case: <c>water</c>, <c>power</c>): what is built on it while the concession runs.</summary>
        public const string UtilityConcessionKind = "utility_concession";

        /// <summary>A private telecom operator's (issue #1412): the masts and fibre cables it built.</summary>
        public const string TelecomOperatorKind = "telecom_operator";

        /// <summary>A private company's direct-current power links (issue #1756): the converter stations and cables it owns.</summary>
        public const string PowerLinkKind = "power_link";

        /// <summary>The kinds of owner the game knows.</summary>
        public static readonly IReadOnlyList<string> Kinds = new[] { TransitOperatorKind, UtilityConcessionKind, TelecomOperatorKind, PowerLinkKind };

        /// <summary>The owner key of transit operator <paramref name="operatorId"/>.</summary>
        public static string TransitOperator(string operatorId) => TransitOperatorKind + ":" + operatorId;

        /// <summary>The owner key of the concession of utility layer <paramref name="layer"/> (snake_case: <c>water</c>).</summary>
        public static string UtilityConcession(string layer) => UtilityConcessionKind + ":" + layer;

        /// <summary>The owner key of private telecom operator <paramref name="operatorId"/>.</summary>
        public static string TelecomOperator(string operatorId) => TelecomOperatorKind + ":" + operatorId;

        /// <summary>The owner key of the direct-current links of company <paramref name="id"/>.</summary>
        public static string PowerLink(string id) => PowerLinkKind + ":" + id;

        /// <summary>True when <paramref name="pattern"/> is a known kind, a colon, and an id or <c>*</c>.</summary>
        public static bool IsWellFormed(string pattern)
        {
            if (string.IsNullOrEmpty(pattern))
            {
                return false;
            }

            int colon = pattern.IndexOf(':');
            if (colon <= 0 || !Kinds.Contains(pattern.Substring(0, colon)))
            {
                return false;
            }

            string id = pattern.Substring(colon + 1);
            return id == "*" || (id.Length > 0 && id.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.'));
        }

        /// <summary>True when <paramref name="pattern"/> covers owner key <paramref name="owner"/>.</summary>
        public static bool Matches(string pattern, string owner)
        {
            if (pattern == null || owner == null)
            {
                return false;
            }

            if (pattern.EndsWith(":*", StringComparison.Ordinal))
            {
                return owner.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal);
            }

            return string.Equals(pattern, owner, StringComparison.Ordinal);
        }

        /// <summary>True when some owner key would match both patterns.</summary>
        public static bool Overlap(string a, string b) => Matches(a, b) || Matches(b, a);
    }
}
